using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LivenCenter.Module.AppHub.Models;
using LivenCenter.SDK;

namespace LivenCenter.Module.AppHub.Services;

/// <summary>
/// Fast, mutex-free, verified installation engine:
/// - Queries Microsoft's official winget manifest metadata (read-only `winget show`, never blocks on WinGet's global install mutex)
///   or official GitHub Releases API.
/// - Streams installers via LivenCenter's HttpClient with real byte-level progress, speed, proxy support, and 45s stall detection.
/// - Enforces mandatory SHA-256 verification before extracting or executing any installer.
/// - Auto-guards custom install paths by appending an app-specific subfolder when the user selects a shared directory (e.g. C:\Software).
/// </summary>
public sealed partial class AppInstallerEngine
{
    private const int Win32ErrorCancelled = 1223;
    private static readonly TimeSpan WingetShowTimeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan DownloadReadStallTimeout = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan InstallerRunTimeout = TimeSpan.FromMinutes(6);

    private static readonly HashSet<string> AllowedGitHubHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "api.github.com",
        "github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com"
    };

    private static readonly HashSet<string> SharedContainerFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "software", "programs", "program files", "program files (x86)", "apps", "applications",
        "games", "tools", "utilities", "install", "installed", "downloads", "desktop",
        "documents", "work", "soft", "программы", "игры", "софт"
    };

    private readonly IHostContext _host;

    public AppInstallerEngine(IHostContext host)
    {
        _host = host;
    }

    public static bool IsWingetAvailable() => ResolveWingetPath() != null;

    public static string? ResolveWingetPath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var defaultPath = Path.Combine(localAppData, "Microsoft", "WindowsApps", "winget.exe");
        if (File.Exists(defaultPath))
            return defaultPath;

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir.Trim(), "winget.exe");
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }

    /// <summary>
    /// Ensures an installer never dumps files loose into a shared parent folder (e.g. C:\Software or D:\Apps).
    /// If the chosen folder does not already end with this app's name AND is a drive root, shared container,
    /// or non-empty existing directory, automatically appends the app's dedicated subfolder name.
    /// </summary>
    public static string? ResolveSafeInstallDirectory(ApprovedAppEntry app, string? chosenPath)
    {
        if (!app.SupportsCustomPath || string.IsNullOrWhiteSpace(chosenPath))
            return null;

        var trimmed = chosenPath.Trim();
        // Block CLI/quote/shell injection or remote SMB/UNC shares from untrusted imported preset files
        if (trimmed.StartsWith(@"\\", StringComparison.Ordinal) ||
            trimmed.StartsWith("//", StringComparison.Ordinal) ||
            trimmed.IndexOfAny(['"', '\'', '\r', '\n', '\0', ';', '|', '&', '<', '>']) >= 0)
        {
            return null;
        }

        string full;
        try
        {
            full = Path.GetFullPath(trimmed).TrimEnd('\\', '/');
        }
        catch
        {
            return null;
        }

        // Require a local Windows drive letter path (e.g. C:\... or D:\...)
        if (full.Length < 2 || !char.IsAsciiLetter(full[0]) || full[1] != ':')
            return null;

        var appFolder = string.IsNullOrWhiteSpace(app.PreferredFolderName) ? app.Name : app.PreferredFolderName!;

        // Check if drive root (e.g. "D:" or "C:\")
        if (full.Length <= 3 || !full.Contains('\\'))
            return Path.Combine(full + "\\", appFolder);

        var leaf = Path.GetFileName(full);
        if (IsLeafAlreadyDedicatedToApp(leaf, app, appFolder))
            return full;

        var needsSubfolder = SharedContainerFolderNames.Contains(leaf);
        if (!needsSubfolder && Directory.Exists(full))
        {
            try
            {
                needsSubfolder = Directory.EnumerateFileSystemEntries(full).Any();
            }
            catch
            {
                needsSubfolder = true;
            }
        }

        return needsSubfolder ? Path.Combine(full, appFolder) : full;
    }

    private static bool IsLeafAlreadyDedicatedToApp(string leaf, ApprovedAppEntry app, string appFolder)
    {
        if (string.IsNullOrWhiteSpace(leaf)) return false;
        var normLeaf = CompactAlphaNum(leaf);
        if (normLeaf.Length < 3) return false;

        var candidates = new[]
        {
            CompactAlphaNum(appFolder),
            CompactAlphaNum(app.Name),
            CompactAlphaNum(app.Id),
            CompactAlphaNum(app.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "")
        };

        foreach (var cand in candidates)
        {
            if (cand.Length >= 3 &&
                (normLeaf.Equals(cand, StringComparison.OrdinalIgnoreCase) ||
                 normLeaf.Contains(cand, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }
        return false;
    }

    private static string CompactAlphaNum(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch))
                sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Fast, non-blocking detection of which curated apps are already installed using Windows Registry (fast!) + winget list fallback.
    /// </summary>
    public async Task<HashSet<string>> DetectInstalledAppIdsAsync(CancellationToken ct = default)
    {
        var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Instant local Registry detection (~50ms, never stalls)
        try
        {
            var regApps = await InstalledAppsScanner.ScanInstalledAppsAsync(ct).ConfigureAwait(false);
            foreach (var rec in regApps)
            {
                foreach (var entry in ApprovedCatalog.All)
                {
                    if (MatchesInstalledRecord(entry, rec.DisplayName))
                        installed.Add(entry.Id);
                }
            }
        }
        catch { }

        return installed;
    }

    private static bool MatchesInstalledRecord(ApprovedAppEntry app, string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName)) return false;
        return app.Id switch
        {
            "zen-browser" => displayName.Contains("Zen Browser", StringComparison.OrdinalIgnoreCase) || displayName.Equals("Zen", StringComparison.OrdinalIgnoreCase),
            "firefox" => displayName.Contains("Mozilla Firefox", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("Firefox", StringComparison.OrdinalIgnoreCase),
            "chrome" => displayName.Contains("Google Chrome", StringComparison.OrdinalIgnoreCase),
            "opera" => displayName.StartsWith("Opera", StringComparison.OrdinalIgnoreCase),
            "telegram" => displayName.Contains("Telegram", StringComparison.OrdinalIgnoreCase),
            "discord" => displayName.Equals("Discord", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("Discord ", StringComparison.OrdinalIgnoreCase),
            "steam" => displayName.Equals("Steam", StringComparison.OrdinalIgnoreCase),
            "epic-games" => displayName.Contains("Epic Games", StringComparison.OrdinalIgnoreCase),
            "riot-games" => displayName.Contains("Riot Client", StringComparison.OrdinalIgnoreCase) || displayName.Contains("VALORANT", StringComparison.OrdinalIgnoreCase),
            "spotify" => displayName.Equals("Spotify", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("Spotify ", StringComparison.OrdinalIgnoreCase),
            "yandex-music" => displayName.Contains("Яндекс Музыка", StringComparison.OrdinalIgnoreCase) || displayName.Contains("Yandex Music", StringComparison.OrdinalIgnoreCase),
            "soundcloud" => displayName.Contains("SoundCloud", StringComparison.OrdinalIgnoreCase),
            "happ" => displayName.Equals("Happ", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("Happ ", StringComparison.OrdinalIgnoreCase),
            "incy" => displayName.Equals("INCY", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("INCY ", StringComparison.OrdinalIgnoreCase),
            "obs-studio" => displayName.Contains("OBS Studio", StringComparison.OrdinalIgnoreCase),
            "figma" => displayName.Equals("Figma", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("Figma ", StringComparison.OrdinalIgnoreCase),
            "capcut" => displayName.Contains("CapCut", StringComparison.OrdinalIgnoreCase),
            "davinci-resolve" => displayName.Contains("DaVinci Resolve", StringComparison.OrdinalIgnoreCase),
            _ => displayName.Equals(app.Name, StringComparison.OrdinalIgnoreCase)
        };
    }

    /// <summary>
    /// Downloads, SHA-256 verifies, and installs a single curated app with live stage + percentage reporting.
    /// </summary>
    public async Task<AppInstallStatus> InstallSingleAsync(
        ApprovedAppEntry app,
        string? customPath,
        AppHubConfig config,
        IProgress<InstallProgressInfo>? progress,
        CancellationToken ct = default)
    {
        var safeDir = ResolveSafeInstallDirectory(app, customPath);

        switch (app.Source)
        {
            case AppInstallSource.OfficialWebPage:
                progress?.Report(new InstallProgressInfo(AppInstallStatus.OpenedWebsite, 100, false, "Открыта страница загрузки", "Download page opened"));
                return OpenOfficialWebsite(app);

            case AppInstallSource.GitHubRelease:
                return await InstallFromGitHubReleaseAsync(app, safeDir, config, progress, ct).ConfigureAwait(false);

            case AppInstallSource.Winget:
            default:
                return await InstallViaVerifiedManifestAsync(app, safeDir, config, progress, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Downloads & verifies a curated app installer without executing it yet (used by optional SingleElevationMode).
    /// </summary>
    public async Task<(string InstallerPath, string InstallerType, string? SafeDir)> PrepareVerifiedInstallerAsync(
        ApprovedAppEntry app,
        string? customPath,
        AppHubConfig config,
        IProgress<InstallProgressInfo>? progress,
        CancellationToken ct = default)
    {
        var safeDir = ResolveSafeInstallDirectory(app, customPath);
        if (app.Source != AppInstallSource.Winget || string.IsNullOrWhiteSpace(app.WingetId))
            throw new InvalidOperationException($"{app.Name} is not a winget manifest package.");

        progress?.Report(new InstallProgressInfo(AppInstallStatus.Resolving, 5, true, "Получение манифеста winget...", "Resolving winget manifest..."));
        var manifest = await ResolveWingetManifestAsync(app.WingetId, ct).ConfigureAwait(false);

        var filePath = await DownloadAndVerifyInstallerAsync(
            app.Id, manifest.InstallerUrl, manifest.Sha256Hex, config, progress, ct).ConfigureAwait(false);

        return (filePath, manifest.InstallerType, safeDir);
    }

    /// <summary>
    /// Executes already-downloaded, SHA-256-verified installers sequentially inside ONE elevated session
    /// (ONLY when user explicitly opted into risky SingleElevationMode).
    /// </summary>
    public async Task RunElevatedVerifiedBatchAsync(
        IReadOnlyList<(ApprovedAppEntry App, string InstallerPath, string InstallerType, string? SafeDir)> prepared,
        CancellationToken ct = default)
    {
        if (prepared.Count == 0) return;

        var scriptPath = Path.Combine(Path.GetTempPath(), $"liven_apphub_batch_{Guid.NewGuid():N}.ps1");
        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Continue'");

        foreach (var (app, installerPath, installerType, safeDir) in prepared)
        {
            if (!string.IsNullOrWhiteSpace(safeDir))
                sb.AppendLine($"New-Item -ItemType Directory -Force -Path {EscapePowerShellSingleQuoted(safeDir)} | Out-Null");

            var (exe, args) = BuildInstallerExecutionSpec(app, installerPath, installerType, safeDir);
            if (string.IsNullOrWhiteSpace(args))
                sb.AppendLine($"Start-Process -FilePath {EscapePowerShellSingleQuoted(exe)} -Wait");
            else
                sb.AppendLine($"Start-Process -FilePath {EscapePowerShellSingleQuoted(exe)} -ArgumentList {EscapePowerShellSingleQuoted(args)} -Wait");
        }

        try
        {
            await File.WriteAllTextAsync(scriptPath, sb.ToString(), new UTF8Encoding(true), ct).ConfigureAwait(false);
            var psi = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(scriptPath);

            using var proc = Process.Start(psi) ?? throw new OperationCanceledException("UAC elevation was cancelled.");
            using var reg = ct.Register(() => TryKill(proc));
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == Win32ErrorCancelled)
        {
            throw new UserCancelledUacException();
        }
        finally
        {
            try { if (File.Exists(scriptPath)) File.Delete(scriptPath); } catch { }
            foreach (var item in prepared)
                TryDeleteTempFile(item.InstallerPath);
        }
    }

    private async Task<AppInstallStatus> InstallViaVerifiedManifestAsync(
        ApprovedAppEntry app,
        string? safeDir,
        AppHubConfig config,
        IProgress<InstallProgressInfo>? progress,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(app.WingetId) || !SafeWingetIdRegex().IsMatch(app.WingetId))
            throw new SecurityException($"Invalid winget ID for {app.Name}.");

        progress?.Report(new InstallProgressInfo(AppInstallStatus.Resolving, 5, true, "Поиск пакета и хеша SHA-256...", "Resolving official manifest & SHA-256..."));

        var manifest = await ResolveWingetManifestAsync(app.WingetId, ct).ConfigureAwait(false);
        _host.LogInfo("AppHub", $"Resolved {app.Name} v{manifest.Version} ({manifest.InstallerType}) -> {manifest.InstallerUrl}");

        var installerPath = await DownloadAndVerifyInstallerAsync(
            app.Id, manifest.InstallerUrl, manifest.Sha256Hex, config, progress, ct).ConfigureAwait(false);

        try
        {
            if (!string.IsNullOrWhiteSpace(safeDir))
                Directory.CreateDirectory(safeDir);

            progress?.Report(new InstallProgressInfo(
                AppInstallStatus.Installing, 90, true,
                "Установка (подтвердите окно UAC, если появится)...",
                "Installing (confirm Windows UAC prompt if shown)..."));

            var (exe, args) = BuildInstallerExecutionSpec(app, installerPath, manifest.InstallerType, safeDir);
            await ExecuteVerifiedInstallerAsync(app.Name, exe, args, ct).ConfigureAwait(false);

            progress?.Report(new InstallProgressInfo(AppInstallStatus.Installed, 100, false, "Установлено", "Installed"));
            _host.LogInfo("AppHub", $"Installed {app.Name} v{manifest.Version} cleanly (SHA-256 verified).");
            TryDeleteTempFile(installerPath);
            return AppInstallStatus.Installed;
        }
        catch
        {
            // Keep verified cache file on UAC cancel / error so immediate Retry doesn't re-download 100MB!
            throw;
        }
    }

    public static (string FileName, string Arguments) BuildInstallerExecutionSpec(
        ApprovedAppEntry app,
        string installerPath,
        string installerType,
        string? safeInstallDir)
    {
        var lowerType = (installerType ?? string.Empty).Trim().ToLowerInvariant();
        var isMsi = lowerType is "msi" or "wix" || installerPath.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);

        if (isMsi)
            return ("msiexec.exe", $"/i \"{installerPath}\" /qb-! /norestart");

        var argsParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(app.SilentArgs))
        {
            argsParts.Add(app.SilentArgs.Trim());
        }
        else
        {
            argsParts.Add(lowerType switch
            {
                "inno" => "/VERYSILENT /NORESTART /SP-",
                "nullsoft" => "/S",
                _ => "/S"
            });
        }

        if (app.SupportsCustomPath && !string.IsNullOrWhiteSpace(safeInstallDir))
        {
            var cleanDir = safeInstallDir.Trim().TrimEnd('\\', '/');
            if (cleanDir.IndexOfAny(['"', '\'', '\r', '\n', '\0', ';', '|', '&', '<', '>']) >= 0 ||
                cleanDir.StartsWith(@"\\", StringComparison.Ordinal))
            {
                throw new SecurityException("Blocked unsafe custom install path.");
            }
            if (!string.IsNullOrWhiteSpace(app.CustomPathArgTemplate))
            {
                argsParts.Add(app.CustomPathArgTemplate.Replace("{PATH}", cleanDir, StringComparison.Ordinal));
            }
            else if (lowerType == "inno")
            {
                argsParts.Add($"/DIR=\"{cleanDir}\"");
            }
            else if (lowerType == "nullsoft")
            {
                argsParts.Add($"/D={cleanDir}");
            }
        }

        return (installerPath, string.Join(" ", argsParts));
    }

    private async Task ExecuteVerifiedInstallerAsync(string appName, string fileName, string arguments, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = true // Ensures Windows foreground UAC prompt works reliably!
        };

        Process? proc;
        try
        {
            proc = Process.Start(psi);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == Win32ErrorCancelled)
        {
            throw new UserCancelledUacException();
        }

        if (proc == null)
            throw new InvalidOperationException($"Не удалось запустить установщик {appName}.");

        using (proc)
        using (var timeoutCts = new CancellationTokenSource(InstallerRunTimeout))
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token))
        using (var killReg = ct.Register(() => TryKill(proc)))
        {
            try
            {
                await proc.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                TryKill(proc);
                throw new TimeoutException($"Установщик {appName} превысил лимит ожидания (6 мин) и был остановлен.");
            }

            // Exit code 0 = success; 3010 = success (reboot recommended); 1641 = reboot initiated
            if (proc.ExitCode is not (0 or 3010 or 1641))
            {
                if (proc.ExitCode == 1602) // MSI user cancelled
                    throw new UserCancelledUacException();

                throw new InvalidOperationException($"Установщик {appName} завершился с кодом ошибки {proc.ExitCode}.");
            }
        }
    }

    /// <summary>
    /// Queries `winget show --exact --disable-interactivity` (read-only; never touches WinGet's global install mutex).
    /// </summary>
    public async Task<WingetManifestInfo> ResolveWingetManifestAsync(string wingetId, CancellationToken ct)
    {
        var winget = ResolveWingetPath()
            ?? throw new InvalidOperationException("winget.exe не найден в системе Windows.");

        var psi = new ProcessStartInfo(winget)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        psi.ArgumentList.Add("show");
        psi.ArgumentList.Add("--id");
        psi.ArgumentList.Add(wingetId);
        psi.ArgumentList.Add("--exact");
        psi.ArgumentList.Add("--accept-source-agreements");
        psi.ArgumentList.Add("--disable-interactivity");

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Не удалось запустить winget show.");
        using var timeoutCts = new CancellationTokenSource(WingetShowTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
        using var reg = linked.Token.Register(() => TryKill(proc));

        var stdoutTask = proc.StandardOutput.ReadToEndAsync(linked.Token);
        var stderrTask = proc.StandardError.ReadToEndAsync(linked.Token);

        try
        {
            await proc.WaitForExitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new TimeoutException($"Превышено время ожидания ответа winget для {wingetId} (25 сек).");
        }

        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);

        var parsed = ParseWingetShowOutput(stdout);
        if (parsed == null)
        {
            var errLine = ExtractLastMeaningfulLine(string.IsNullOrWhiteSpace(stderr) ? stdout : stderr);
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(errLine)
                ? $"Не удалось получить ссылку и SHA-256 пакета {wingetId} из winget."
                : errLine);
        }

        return parsed;
    }

    public static WingetManifestInfo? ParseWingetShowOutput(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return null;

        string version = string.Empty;
        string installerType = string.Empty;
        string installerUrl = string.Empty;
        string sha256 = string.Empty;

        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;

            var key = line[..colon].Trim();
            var val = line[(colon + 1)..].Trim();
            if (string.IsNullOrEmpty(val)) continue;

            if (key.Equals("Version", StringComparison.OrdinalIgnoreCase) || key.Equals("Версия", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(version)) version = val;
            }
            else if (key.Equals("Installer Type", StringComparison.OrdinalIgnoreCase) || key.Equals("Тип установщика", StringComparison.OrdinalIgnoreCase))
            {
                installerType = val;
            }
            else if (key.Equals("Installer Url", StringComparison.OrdinalIgnoreCase) || key.Equals("URL-адрес установщика", StringComparison.OrdinalIgnoreCase))
            {
                installerUrl = val;
            }
            else if (key.Equals("Installer SHA256", StringComparison.OrdinalIgnoreCase) || key.Equals("SHA256 установщика", StringComparison.OrdinalIgnoreCase))
            {
                sha256 = val.ToLowerInvariant();
            }
        }

        if (string.IsNullOrWhiteSpace(installerUrl) ||
            !Uri.TryCreate(installerUrl, UriKind.Absolute, out var uri) ||
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (sha256.Length != 64 || !sha256.All(Uri.IsHexDigit))
            return null;

        return new WingetManifestInfo(version, installerType, installerUrl, sha256);
    }

    private async Task<string> DownloadAndVerifyInstallerAsync(
        string appId,
        string downloadUrl,
        string expectedSha256,
        AppHubConfig config,
        IProgress<InstallProgressInfo>? progress,
        CancellationToken ct)
    {
        var uri = new Uri(downloadUrl);
        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            throw new SecurityException($"Разрешены только HTTPS-ссылки: {downloadUrl}");

        var cacheDir = Path.Combine(Path.GetTempPath(), "LivenCenter_AppHub");
        Directory.CreateDirectory(cacheDir);

        var fileName = Path.GetFileName(uri.LocalPath);
        if (string.IsNullOrWhiteSpace(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            fileName = $"{appId}_setup.exe";

        var finalPath = Path.Combine(cacheDir, $"{appId}_{expectedSha256[..8]}_{fileName}");
        var partPath = finalPath + ".part";

        // Fast path: reuse already downloaded verified installer if exact SHA-256 matches!
        if (File.Exists(finalPath))
        {
            progress?.Report(new InstallProgressInfo(AppInstallStatus.Verifying, 85, true, "Проверка кэша SHA-256...", "Verifying cached SHA-256..."));
            var cachedSha = await ComputeSha256Async(finalPath, ct).ConfigureAwait(false);
            if (FixedTimeEqualsHex(cachedSha, expectedSha256))
                return finalPath;
            TryDeleteTempFile(finalPath);
        }

        using var client = _host.CreateHttpClient(useProxy: config.UseGlobalProxy, timeout: Timeout.InfiniteTimeSpan);
        using var reqTimeoutCts = new CancellationTokenSource(DownloadReadStallTimeout);
        using var connectLinked = CancellationTokenSource.CreateLinkedTokenSource(ct, reqTimeoutCts.Token);

        progress?.Report(new InstallProgressInfo(AppInstallStatus.Downloading, 10, true, "Подключение к серверу...", "Connecting to download server..."));

        HttpResponseMessage resp;
        try
        {
            resp = await client.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, connectLinked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (reqTimeoutCts.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new TimeoutException("Сервер загрузки не ответил за 45 сек. Проверьте сеть или настройки прокси.");
        }

        using (resp)
        {
            if (!resp.IsSuccessStatusCode)
                throw new HttpRequestException($"Ошибка загрузки HTTP {(int)resp.StatusCode} ({resp.ReasonPhrase}).");

            var totalBytes = resp.Content.Headers.ContentLength ?? -1L;
            await using var remote = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using (var fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
            {
                var buffer = new byte[65536];
                long received = 0;
                var sw = Stopwatch.StartNew();
                var lastReportMs = 0L;

                while (true)
                {
                    using var readTimeoutCts = new CancellationTokenSource(DownloadReadStallTimeout);
                    using var readLinked = CancellationTokenSource.CreateLinkedTokenSource(ct, readTimeoutCts.Token);

                    int read;
                    try
                    {
                        read = await remote.ReadAsync(buffer, readLinked.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (readTimeoutCts.IsCancellationRequested && !ct.IsCancellationRequested)
                    {
                        throw new TimeoutException("Загрузка зависла (нет данных 45 сек). Попробуйте снова или включите прокси.");
                    }

                    if (read == 0) break;

                    await fs.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    received += read;

                    var elapsedMs = sw.ElapsedMilliseconds;
                    if (elapsedMs - lastReportMs >= 120 || (totalBytes > 0 && received >= totalBytes))
                    {
                        lastReportMs = elapsedMs;
                        var secs = Math.Max(0.1, sw.Elapsed.TotalSeconds);
                        var mbPerSec = (received / 1048576.0) / secs;

                        if (totalBytes > 0)
                        {
                            var dlRatio = Math.Clamp((double)received / totalBytes, 0, 1);
                            var pct = 10.0 + dlRatio * 72.0; // 10%..82%
                            var recMb = received / 1048576.0;
                            var totMb = totalBytes / 1048576.0;
                            var dlPctInt = (int)Math.Round(dlRatio * 100);
                            progress?.Report(new InstallProgressInfo(
                                AppInstallStatus.Downloading,
                                pct,
                                false,
                                string.Format(CultureInfo.InvariantCulture, "Загрузка · {0}% · {1:0.1} / {2:0.1} МБ · {3:0.1} МБ/с", dlPctInt, recMb, totMb, mbPerSec),
                                string.Format(CultureInfo.InvariantCulture, "Downloading · {0}% · {1:0.1} / {2:0.1} MB · {3:0.1} MB/s", dlPctInt, recMb, totMb, mbPerSec)));
                        }
                        else
                        {
                            var recMb = received / 1048576.0;
                            progress?.Report(new InstallProgressInfo(
                                AppInstallStatus.Downloading,
                                45,
                                true,
                                string.Format(CultureInfo.InvariantCulture, "Загрузка · {0:0.1} МБ · {1:0.1} МБ/с", recMb, mbPerSec),
                                string.Format(CultureInfo.InvariantCulture, "Downloading · {0:0.1} MB · {1:0.1} MB/s", recMb, mbPerSec)));
                        }
                    }
                }
            }
        }

        progress?.Report(new InstallProgressInfo(AppInstallStatus.Verifying, 85, true, "Проверка целостности SHA-256...", "Verifying SHA-256 checksum..."));
        var actualSha = await ComputeSha256Async(partPath, ct).ConfigureAwait(false);
        if (!FixedTimeEqualsHex(actualSha, expectedSha256))
        {
            TryDeleteTempFile(partPath);
            throw new SecurityException($"Контрольная сумма SHA-256 не совпала! Файл удалён ради безопасности.");
        }

        File.Move(partPath, finalPath, overwrite: true);
        return finalPath;
    }

    private async Task<AppInstallStatus> InstallFromGitHubReleaseAsync(
        ApprovedAppEntry app,
        string? safeDir,
        AppHubConfig config,
        IProgress<InstallProgressInfo>? progress,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(app.GitHubRepo))
            throw new InvalidOperationException("GitHub repository is not configured.");

        var apiUrl = $"https://api.github.com/repos/{app.GitHubRepo}/releases/latest";
        EnsureTrustedGitHubUrl(apiUrl);

        progress?.Report(new InstallProgressInfo(AppInstallStatus.Resolving, 5, true, "Поиск последнего релиза GitHub...", "Checking latest GitHub release..."));

        var usePortable = app.SupportsCustomPath &&
                          !string.IsNullOrWhiteSpace(safeDir) &&
                          !string.IsNullOrWhiteSpace(app.GitHubPortableAsset);
        var targetAssetName = usePortable ? app.GitHubPortableAsset! : app.GitHubSetupAsset!;

        using var client = _host.CreateHttpClient(useProxy: config.UseGlobalProxy, timeout: TimeSpan.FromSeconds(30));
        var releaseJson = await client.GetStringAsync(apiUrl, ct).ConfigureAwait(false);
        var (downloadUrl, expectedSha256, sumsUrl) = ParseGitHubReleaseAsset(releaseJson, targetAssetName);

        if (string.IsNullOrEmpty(downloadUrl))
            throw new InvalidOperationException($"Файл релиза '{targetAssetName}' не найден на GitHub.");

        EnsureTrustedGitHubUrl(downloadUrl);

        if (string.IsNullOrEmpty(expectedSha256) && !string.IsNullOrEmpty(sumsUrl))
        {
            EnsureTrustedGitHubUrl(sumsUrl);
            var sumsText = await client.GetStringAsync(sumsUrl, ct).ConfigureAwait(false);
            expectedSha256 = ParseChecksumFromSums(sumsText, targetAssetName);
        }

        if (string.IsNullOrEmpty(expectedSha256))
            throw new SecurityException($"Отсутствует SHA-256 для {targetAssetName}. Установка прервана.");

        var verifiedFile = await DownloadAndVerifyInstallerAsync(
            app.Id, downloadUrl, expectedSha256, config, progress, ct).ConfigureAwait(false);

        if (usePortable)
        {
            progress?.Report(new InstallProgressInfo(AppInstallStatus.Installing, 92, true, "Распаковка в выбранную папку...", "Extracting portable build..."));
            SafeExtractZip(verifiedFile, safeDir!);
            TryDeleteTempFile(verifiedFile);
            progress?.Report(new InstallProgressInfo(AppInstallStatus.Installed, 100, false, "Установлено", "Installed"));
            _host.LogInfo("AppHub", $"Extracted verified portable {app.Name} to {safeDir}");
            return AppInstallStatus.Installed;
        }

        progress?.Report(new InstallProgressInfo(AppInstallStatus.Installing, 90, true, "Установка (подтвердите UAC, если появится)...", "Installing (confirm UAC if shown)..."));
        await ExecuteVerifiedInstallerAsync(app.Name, verifiedFile, app.SilentArgs ?? "/S", ct).ConfigureAwait(false);
        TryDeleteTempFile(verifiedFile);
        progress?.Report(new InstallProgressInfo(AppInstallStatus.Installed, 100, false, "Установлено", "Installed"));
        return AppInstallStatus.Installed;
    }

    private static AppInstallStatus OpenOfficialWebsite(ApprovedAppEntry app)
    {
        if (string.IsNullOrWhiteSpace(app.OfficialWebUrl) ||
            !Uri.TryCreate(app.OfficialWebUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new SecurityException("Invalid official download URL.");
        }

        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        return AppInstallStatus.OpenedWebsite;
    }

    public static (string? DownloadUrl, string? Sha256Hex, string? SumsUrl) ParseGitHubReleaseAsset(string releaseJson, string assetName)
    {
        using var doc = JsonDocument.Parse(releaseJson);
        if (!doc.RootElement.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return (null, null, null);

        string? downloadUrl = null;
        string? sha256 = null;
        string? sumsUrl = null;

        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";

            if (name.Equals("SHA256SUMS", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("SHA2-256SUMS", StringComparison.OrdinalIgnoreCase))
            {
                sumsUrl = url;
            }

            if (name.Equals(assetName, StringComparison.OrdinalIgnoreCase))
            {
                downloadUrl = url;
                if (asset.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String)
                {
                    var rawDigest = d.GetString()?.Trim() ?? "";
                    if (rawDigest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                        sha256 = rawDigest["sha256:".Length..].Trim().ToLowerInvariant();
                }
            }
        }

        return (downloadUrl, sha256, sumsUrl);
    }

    public static string? ParseChecksumFromSums(string sumsContent, string fileName)
    {
        foreach (var line in sumsContent.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Trim().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            var hash = parts[0].Trim().ToLowerInvariant();
            var name = parts[^1].Trim().TrimStart('*');
            if (hash.Length == 64 && name.EndsWith(fileName, StringComparison.OrdinalIgnoreCase))
                return hash;
        }
        return null;
    }

    private static void EnsureTrustedGitHubUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !AllowedGitHubHosts.Contains(uri.Host))
        {
            throw new SecurityException($"Blocked untrusted download host: {url}");
        }
    }

    private static void SafeExtractZip(string zipPath, string destDir)
    {
        var fullRoot = Path.GetFullPath(destDir);
        if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
            fullRoot += Path.DirectorySeparatorChar;
        Directory.CreateDirectory(fullRoot);

        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.FullName)) continue;
            var dest = Path.GetFullPath(Path.Combine(fullRoot, entry.FullName));
            if (!dest.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Blocked Zip-Slip entry: {entry.FullName}");

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(dest);
                continue;
            }

            var parent = Path.GetDirectoryName(dest);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);
            entry.ExtractToFile(dest, overwrite: true);
        }
    }

    private static async Task<string> ComputeSha256Async(string filePath, CancellationToken ct)
    {
        await using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        var hash = await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static bool FixedTimeEqualsHex(string aHex, string bHex)
    {
        try
        {
            var a = Convert.FromHexString(aHex);
            var b = Convert.FromHexString(bHex);
            return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
        }
        catch { return false; }
    }

    private static string EscapePowerShellSingleQuoted(string value)
        => "'" + value.Replace("'", "''") + "'";

    private static string ExtractLastMeaningfulLine(string text)
    {
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 3 && !l.All(c => c is '-' or '\\' or '|' or '/' or '█' or '▒'))
            .ToArray();
        return lines.Length > 0 ? lines[^1] : string.Empty;
    }

    private static void TryKill(Process proc)
    {
        try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
    }

    private static void TryDeleteTempFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9.\-_]{2,120}$")]
    private static partial Regex SafeWingetIdRegex();
}

public sealed class UserCancelledUacException : Exception
{
    public UserCancelledUacException() : base("Установка отменена пользователем в окне подтверждения Windows (UAC).") { }
}
