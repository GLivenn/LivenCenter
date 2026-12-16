using System.Reflection;
using System.Security;
using System.Text.Json;
using LivenCenter.Core.Localization;
using LivenCenter.Core.Logging;
using LivenCenter.Core.Paths;
using LivenCenter.Core.Security;
using LivenCenter.Core.Settings;
using LivenCenter.SDK;

namespace LivenCenter.Core.Modules;

public sealed class ManagedModuleEntry
{
    public required ModuleManifest Manifest { get; set; }
    public ModuleManifest? RemoteManifest { get; set; }
    public string? LocalDirectory { get; set; }
    public bool IsInstalled { get; set; }
    public bool IsEnabled { get; set; }
    public bool HasUpdate =>
        IsInstalled &&
        RemoteManifest != null &&
        TryParseVersion(RemoteManifest.Version, out var remoteV) &&
        TryParseVersion(Manifest.Version, out var localV) &&
        remoteV > localV;

    public ILivenModule? Instance { get; set; }
    public ModuleLoadContext? LoadContext { get; set; }

    private static bool TryParseVersion(string? raw, out Version version)
    {
        if (!string.IsNullOrWhiteSpace(raw) && Version.TryParse(raw.TrimStart('v', 'V'), out var parsed))
        {
            version = parsed;
            return true;
        }
        version = new Version(0, 0, 0);
        return false;
    }
}

public sealed class ModuleManager : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly HashSet<string> PreservedUserFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "config.json",
        "history.json"
    };

    private readonly AppPaths _paths;
    private readonly SettingsStore _settings;
    private readonly LocalizationService _localization;
    private readonly AppLogger _logger;
    private readonly ModuleRegistryClient _registryClient;
    private readonly string _hostVersion;
    private readonly Dictionary<string, ManagedModuleEntry> _modules = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ModuleHostContext> _contexts = new();

    public bool IsRemoteRegistryVerified { get; private set; }
    public string HostVersion => _hostVersion;
    public string? LatestCoreVersion { get; private set; }
    public string? CoreReleaseUrl { get; private set; }
    public bool HasCoreUpdate =>
        IsRemoteRegistryVerified &&
        TryParseSemVer(LatestCoreVersion, out var remoteV) &&
        TryParseSemVer(_hostVersion, out var localV) &&
        remoteV > localV;
    public int ModuleUpdatesCount => _modules.Values.Count(m => m.HasUpdate);
    public IReadOnlyCollection<ManagedModuleEntry> Modules => _modules.Values;

    public event EventHandler? ModulesChanged;
    public event EventHandler? UpdateStatusChanged;
    public event EventHandler<string>? ModuleSettingsModalRequested;

    private static bool TryParseSemVer(string? raw, out Version version)
    {
        if (!string.IsNullOrWhiteSpace(raw) && Version.TryParse(raw.Trim().TrimStart('v', 'V'), out var parsed))
        {
            version = parsed;
            return true;
        }
        version = new Version(0, 0, 0);
        return false;
    }

    public ModuleManager(
        AppPaths paths,
        SettingsStore settings,
        LocalizationService localization,
        AppLogger logger,
        string hostVersion,
        string? publicKeyOverride = null)
    {
        _paths = paths;
        _settings = settings;
        _localization = localization;
        _logger = logger;
        _hostVersion = hostVersion;
        _registryClient = new ModuleRegistryClient(logger, publicKeyOverride);

        _localization.LanguageChanged += (_, lang) =>
        {
            foreach (var ctx in _contexts)
                ctx.NotifyLanguageChanged(lang);
        };
    }

    public void NotifyProxyChanged(ProxySettings proxy)
    {
        foreach (var ctx in _contexts)
            ctx.NotifyProxyChanged(proxy);
    }

    /// <summary>
    /// Scans Modules/ directory for installed plugins and dynamically loads enabled ones.
    /// </summary>
    public void DiscoverLocalModules()
    {
        Directory.CreateDirectory(_paths.ModulesDirectory);

        foreach (var dir in Directory.EnumerateDirectories(_paths.ModulesDirectory))
        {
            var manifestPath = Path.Combine(dir, "module.json");
            if (!File.Exists(manifestPath))
                continue;

            try
            {
                var manifest = JsonSerializer.Deserialize<ModuleManifest>(File.ReadAllText(manifestPath), JsonOptions);
                if (manifest == null || !UrlSafety.IsSafeModuleId(manifest.Id))
                {
                    _logger.Warn("Modules", $"Skipping invalid module manifest in {dir}");
                    continue;
                }

                var isDisabled = _settings.Current.DisabledModules.Contains(manifest.Id);
                if (_modules.TryGetValue(manifest.Id, out var existing))
                {
                    existing.Manifest = manifest;
                    existing.LocalDirectory = dir;
                    existing.IsInstalled = true;
                    existing.IsEnabled = !isDisabled;
                }
                else
                {
                    existing = new ManagedModuleEntry
                    {
                        Manifest = manifest,
                        LocalDirectory = dir,
                        IsInstalled = true,
                        IsEnabled = !isDisabled
                    };
                    _modules[manifest.Id] = existing;
                }

                if (existing.IsEnabled && existing.Instance == null)
                    LoadModuleInstance(existing);
            }
            catch (Exception ex)
            {
                _logger.Error("Modules", $"Failed reading module manifest at {manifestPath}", ex);
            }
        }

        // Ensure built-in catalog entries appear even if not yet installed locally
        foreach (var builtIn in ModuleRegistryClient.CreateBuiltInCatalog().Modules)
        {
            if (!_modules.ContainsKey(builtIn.Id))
            {
                _modules[builtIn.Id] = new ManagedModuleEntry
                {
                    Manifest = builtIn,
                    RemoteManifest = builtIn,
                    IsInstalled = false,
                    IsEnabled = false
                };
            }
        }

        ModulesChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task RefreshRegistryAsync(CancellationToken ct = default)
    {
        var result = await _registryClient.FetchAsync(
            _settings.Current.RegistryUrl,
            _settings.GetActiveProxy(),
            ct).ConfigureAwait(false);

        IsRemoteRegistryVerified = result.IsRemoteVerified;

        if (result.IsRemoteVerified)
        {
            LatestCoreVersion = result.Document.LatestCoreVersion?.Trim();
            CoreReleaseUrl = UrlSafety.IsTrustedGitHubDownloadUrl(result.Document.CoreReleaseUrl)
                ? result.Document.CoreReleaseUrl!.Trim()
                : "https://github.com/GLivenn/LivenCenter/releases/latest";

            var remoteIds = new HashSet<string>(result.Document.Modules.Select(m => m.Id), StringComparer.OrdinalIgnoreCase);
            var staleUninstalled = _modules.Values
                .Where(m => !m.IsInstalled && !remoteIds.Contains(m.Manifest.Id))
                .Select(m => m.Manifest.Id)
                .ToList();
            foreach (var staleId in staleUninstalled)
                _modules.Remove(staleId);
        }

        foreach (var remote in result.Document.Modules)
        {
            if (_modules.TryGetValue(remote.Id, out var existing))
            {
                existing.RemoteManifest = remote;
            }
            else
            {
                _modules[remote.Id] = new ManagedModuleEntry
                {
                    Manifest = remote,
                    RemoteManifest = remote,
                    IsInstalled = false,
                    IsEnabled = false
                };
            }
        }

        ModulesChanged?.Invoke(this, EventArgs.Empty);
        UpdateStatusChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool SetModuleEnabled(string moduleId, bool enabled)
    {
        if (!_modules.TryGetValue(moduleId, out var entry) || !entry.IsInstalled)
            return false;

        entry.IsEnabled = enabled;
        if (enabled)
        {
            _settings.Current.DisabledModules.Remove(moduleId);
            if (entry.Instance == null)
                LoadModuleInstance(entry);
        }
        else
        {
            _settings.Current.DisabledModules.Add(moduleId);
            UnloadModuleInstance(entry);
        }

        _settings.Save();
        ModulesChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public async Task InstallOrUpdateModuleAsync(string moduleId, CancellationToken ct = default)
    {
        if (!_modules.TryGetValue(moduleId, out var entry))
            throw new InvalidOperationException($"Module not found: {moduleId}");

        var source = entry.RemoteManifest ?? entry.Manifest;
        if (string.IsNullOrWhiteSpace(source.DownloadUrl) || string.IsNullOrWhiteSpace(source.Sha256))
            throw new InvalidOperationException("Module package URL or SHA-256 checksum is not published in the signed registry yet.");

        if (!UrlSafety.IsTrustedGitHubDownloadUrl(source.DownloadUrl))
            throw new SecurityException($"Blocked untrusted module download URL: {source.DownloadUrl}");

        var tmpZip = Path.Combine(_paths.DataDirectory, $"pkg_{moduleId}_{Guid.NewGuid():N}.zip");
        try
        {
            using var handler = _settings.GetActiveProxy().CreateHttpHandler(useProxy: true);
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(3) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("LivenCenter/1.0");

            using (var resp = await client.GetAsync(source.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                var finalUrl = resp.RequestMessage?.RequestUri?.ToString();
                if (!UrlSafety.IsTrustedGitHubDownloadUrl(finalUrl))
                    throw new SecurityException($"Blocked untrusted redirect host during module download: {finalUrl}");

                await using var respStream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var fileStream = File.Create(tmpZip);
                await respStream.CopyToAsync(fileStream, ct).ConfigureAwait(false);
            }

            // Mandatory SHA-256 integrity verification before touching Modules/
            var hashOk = await IntegrityVerifier.VerifyFileSha256Async(tmpZip, source.Sha256, ct).ConfigureAwait(false);
            if (!hashOk)
                throw new SecurityException($"SHA-256 verification failed for module {moduleId}. Download rejected.");

            // Unload running instance cleanly prior to replacing DLLs
            UnloadModuleInstance(entry);

            var targetDir = Path.Combine(_paths.ModulesDirectory, source.Id);
            UrlSafety.SafeExtractZip(tmpZip, targetDir, PreservedUserFiles);

            entry.LocalDirectory = targetDir;
            entry.IsInstalled = true;
            entry.IsEnabled = true;
            _settings.Current.DisabledModules.Remove(source.Id);
            _settings.Save();

            var manifestPath = Path.Combine(targetDir, "module.json");
            if (File.Exists(manifestPath))
            {
                var updatedManifest = JsonSerializer.Deserialize<ModuleManifest>(await File.ReadAllTextAsync(manifestPath, ct).ConfigureAwait(false), JsonOptions);
                if (updatedManifest != null)
                    entry.Manifest = updatedManifest;
            }

            LoadModuleInstance(entry);
            if (entry.Manifest.Id != null)
                _logger.Info("Modules", $"Installed/updated module {moduleId} v{entry.Manifest.Version} (SHA-256 verified).");
            ModulesChanged?.Invoke(this, EventArgs.Empty);
            UpdateStatusChanged?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
        }
    }

    /// <summary>
    /// Cleanly shuts down, unloads, and deletes an installed module directory from Modules/.
    /// Keeps the module visible in the catalog as uninstalled if it exists in the remote registry.
    /// </summary>
    public async Task UninstallModuleAsync(string moduleId, CancellationToken ct = default)
    {
        if (!UrlSafety.IsSafeModuleId(moduleId))
            throw new SecurityException($"Blocked unsafe module id during uninstall: {moduleId}");

        if (!_modules.TryGetValue(moduleId, out var entry) || !entry.IsInstalled)
            return;

        var targetDir = !string.IsNullOrWhiteSpace(entry.LocalDirectory)
            ? entry.LocalDirectory
            : Path.Combine(_paths.ModulesDirectory, entry.Manifest.Id);

        var fullModulesRoot = Path.GetFullPath(_paths.ModulesDirectory);
        if (!fullModulesRoot.EndsWith(Path.DirectorySeparatorChar))
            fullModulesRoot += Path.DirectorySeparatorChar;

        var fullTargetDir = Path.GetFullPath(targetDir);
        if (!fullTargetDir.StartsWith(fullModulesRoot, StringComparison.OrdinalIgnoreCase) ||
            fullTargetDir.TrimEnd(Path.DirectorySeparatorChar)
                .Equals(fullModulesRoot.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
        {
            throw new SecurityException($"Blocked uninstall path outside Modules directory: {fullTargetDir}");
        }

        UnloadModuleInstance(entry);

        // Give Windows & GC a brief chance to finalize any module handles before removing files
        GC.Collect();
        GC.WaitForPendingFinalizers();

        if (Directory.Exists(fullTargetDir))
        {
            Exception? lastEx = null;
            for (var attempt = 0; attempt < 4; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    Directory.Delete(fullTargetDir, recursive: true);
                    lastEx = null;
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    lastEx = ex;
                    await Task.Delay(140 * (attempt + 1), ct).ConfigureAwait(false);
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }
            }

            if (lastEx != null && Directory.Exists(fullTargetDir))
                throw new IOException($"Could not remove module folder '{entry.Manifest.Id}': {lastEx.Message}", lastEx);
        }

        _settings.Current.DisabledModules.Remove(entry.Manifest.Id);
        _settings.Save();

        if (entry.RemoteManifest != null)
        {
            entry.Manifest = entry.RemoteManifest;
            entry.LocalDirectory = null;
            entry.IsInstalled = false;
            entry.IsEnabled = false;
        }
        else
        {
            _modules.Remove(entry.Manifest.Id);
        }

        _logger.Info("Modules", $"Uninstalled module '{moduleId}' cleanly.");
        ModulesChanged?.Invoke(this, EventArgs.Empty);
        UpdateStatusChanged?.Invoke(this, EventArgs.Empty);
    }

    public ManagedModuleEntry? GetModule(string moduleId)
        => _modules.TryGetValue(moduleId, out var entry) ? entry : null;

    private void LoadModuleInstance(ManagedModuleEntry entry)
    {
        if (string.IsNullOrEmpty(entry.LocalDirectory) || string.IsNullOrWhiteSpace(entry.Manifest.EntryAssembly))
            return;

        // Enforce strict path confinement so a tampered local module.json cannot load DLLs outside Modules/<Id>/
        var fullModuleRoot = Path.GetFullPath(entry.LocalDirectory);
        if (!fullModuleRoot.EndsWith(Path.DirectorySeparatorChar))
            fullModuleRoot += Path.DirectorySeparatorChar;

        var dllPath = Path.GetFullPath(Path.Combine(fullModuleRoot, entry.Manifest.EntryAssembly));
        if (!dllPath.StartsWith(fullModuleRoot, StringComparison.OrdinalIgnoreCase) ||
            !dllPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            _logger.Error("Modules", $"Blocked unsafe EntryAssembly path for {entry.Manifest.Id}: {entry.Manifest.EntryAssembly}");
            return;
        }
        if (!File.Exists(dllPath))
        {
            _logger.Error("Modules", $"Entry assembly missing for {entry.Manifest.Id}: {dllPath}");
            return;
        }

        try
        {
            var alc = new ModuleLoadContext(dllPath);
            var asm = alc.LoadAssemblyFromBytes(Path.GetFullPath(dllPath));
            var moduleType = !string.IsNullOrWhiteSpace(entry.Manifest.EntryType)
                ? asm.GetType(entry.Manifest.EntryType, throwOnError: false)
                : asm.GetTypes().FirstOrDefault(t => typeof(ILivenModule).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);

            if (moduleType == null || Activator.CreateInstance(moduleType) is not ILivenModule instance)
            {
                alc.Unload();
                _logger.Error("Modules", $"Could not instantiate ILivenModule in {dllPath}");
                return;
            }

            var hostContext = new ModuleHostContext(
                entry.Manifest.Id,
                entry.LocalDirectory,
                _settings,
                _localization,
                _logger,
                _hostVersion,
                id => ModuleSettingsModalRequested?.Invoke(this, id));

            instance.Initialize(hostContext);
            _contexts.Add(hostContext);
            entry.LoadContext = alc;
            entry.Instance = instance;

            _logger.Info("Modules", $"Loaded dynamic module '{instance.DisplayName}' v{instance.Version} from {dllPath}");
        }
        catch (Exception ex)
        {
            _logger.Error("Modules", $"Error loading module {entry.Manifest.Id}", ex);
        }
    }

    private void UnloadModuleInstance(ManagedModuleEntry entry)
    {
        if (entry.Instance != null)
        {
            try { entry.Instance.Shutdown(); }
            catch (Exception ex) { _logger.Error("Modules", $"Shutdown error for {entry.Manifest.Id}", ex); }
            entry.Instance = null;
        }

        _contexts.RemoveAll(c => c.ModuleId.Equals(entry.Manifest.Id, StringComparison.OrdinalIgnoreCase));

        if (entry.LoadContext != null)
        {
            try { entry.LoadContext.Unload(); } catch { }
            entry.LoadContext = null;
        }
    }

    public void Dispose()
    {
        foreach (var entry in _modules.Values)
            UnloadModuleInstance(entry);
    }

    private sealed class ModuleHostContext : IHostContext
    {
        private readonly string _moduleId;
        private readonly SettingsStore _settings;
        private readonly LocalizationService _localization;
        private readonly AppLogger _logger;
        private readonly Action<string> _requestSettings;

        public string ModuleId => _moduleId;
        public string ModuleDirectory { get; }
        public string HostVersion { get; }
        public ProxySettings CurrentProxy => _settings.GetActiveProxy();
        public string CurrentLanguage => _localization.CurrentLanguage;

        public event EventHandler<ProxySettings>? ProxyChanged;
        public event EventHandler<string>? LanguageChanged;

        public ModuleHostContext(
            string moduleId,
            string moduleDirectory,
            SettingsStore settings,
            LocalizationService localization,
            AppLogger logger,
            string hostVersion,
            Action<string> requestSettings)
        {
            _moduleId = moduleId;
            ModuleDirectory = moduleDirectory;
            _settings = settings;
            _localization = localization;
            _logger = logger;
            HostVersion = hostVersion;
            _requestSettings = requestSettings;
        }

        public HttpClient CreateHttpClient(bool useProxy = true, TimeSpan? timeout = null)
        {
            var handler = CurrentProxy.CreateHttpHandler(useProxy);
            var client = new HttpClient(handler)
            {
                Timeout = timeout ?? TimeSpan.FromSeconds(30)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"LivenCenter/{HostVersion}");
            return client;
        }

        public string ProtectSecret(string? plainText) => SecretProtector.Protect(plainText);
        public string UnprotectSecret(string? storedValue) => SecretProtector.Unprotect(storedValue);
        public void RequestOpenModuleSettings() => _requestSettings(_moduleId);

        public void LogInfo(string source, string message) => _logger.Info(source, message);
        public void LogError(string source, string message, Exception? ex = null) => _logger.Error(source, message, ex);

        internal void NotifyProxyChanged(ProxySettings proxy) => ProxyChanged?.Invoke(this, proxy);
        internal void NotifyLanguageChanged(string lang) => LanguageChanged?.Invoke(this, lang);
    }
}
