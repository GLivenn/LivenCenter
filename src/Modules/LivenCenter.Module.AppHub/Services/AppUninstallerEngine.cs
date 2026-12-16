using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using LivenCenter.Module.AppHub.Models;
using LivenCenter.SDK;
using Microsoft.Win32;

namespace LivenCenter.Module.AppHub.Services;

/// <summary>
/// Revo-Uninstaller-inspired two-mode uninstallation engine:
/// 1) Standard uninstall via the application's native uninstaller (no cmd.exe shell injection).
/// 2) Deep cleanup scanning AppData/LocalAppData/ProgramData/InstallDir/Shortcuts/Registry/Run keys
///    with strict protected-path guardrails and safe Recycle Bin removal.
/// </summary>
public sealed partial class AppUninstallerEngine
{
    private static readonly HashSet<string> GenericTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "microsoft", "microsoftcorporation", "google", "googlellc", "adobe", "apple", "intel",
        "nvidia", "nvidiacorporation", "amd", "valve", "oracle", "mozilla", "bytedance", "meta",
        "windows", "system", "system32", "common", "commonfiles", "program", "programs",
        "programfiles", "programdata", "appdata", "local", "locallow", "roaming", "users",
        "desktop", "documents", "downloads", "temp", "cache", "logs", "data", "client",
        "app", "apps", "software", "update", "updater", "runtime", "driver", "drivers",
        "tools", "setup", "installer", "uninstall", "uninstaller", "default", "public",
        "livencenter", "packages", "microsoftedge", "dotnet", "steamapps"
    };

    private static readonly string[] ProtectedDirPrefixes = BuildProtectedPrefixes();
    private static readonly HashSet<string> ProtectedExactDirs = BuildProtectedExactDirs();

    private readonly IHostContext? _host;

    public AppUninstallerEngine(IHostContext? host = null)
    {
        _host = host;
    }

    /// <summary>
    /// Safely parses a Windows Registry UninstallString into (FileName, Arguments) without using cmd.exe.
    /// Converts MsiExec /I{GUID} to /X{GUID} automatically so MSI uninstallers run in uninstall mode.
    /// </summary>
    public static (string FileName, string Arguments) ParseUninstallCommand(string rawCommand, bool isWindowsInstaller = false)
    {
        if (string.IsNullOrWhiteSpace(rawCommand))
            throw new InvalidOperationException("Uninstall command is empty.");

        var cmd = Environment.ExpandEnvironmentVariables(rawCommand.Trim());

        // Handle MSI packages cleanly (always enforce /X for uninstall instead of /I modify)
        if (cmd.StartsWith("msiexec", StringComparison.OrdinalIgnoreCase) ||
            cmd.Contains("msiexec.exe", StringComparison.OrdinalIgnoreCase))
        {
            var m = MsiGuidRegex().Match(cmd);
            if (m.Success)
                return ("msiexec.exe", $"/X{m.Value}");
        }

        string file;
        string args;

        if (cmd.StartsWith('"'))
        {
            var endQuote = cmd.IndexOf('"', 1);
            if (endQuote > 1)
            {
                file = cmd[1..endQuote].Trim();
                args = cmd[(endQuote + 1)..].Trim();
            }
            else
            {
                file = cmd.Trim('"');
                args = string.Empty;
            }
        }
        else
        {
            // Unquoted command possibly containing spaces in path (e.g. C:\Program Files\App\unins000.exe /SILENT)
            var exeMatch = UnquotedExecutableRegex().Match(cmd);
            if (exeMatch.Success)
            {
                file = exeMatch.Groups[1].Value.Trim();
                args = cmd[exeMatch.Length..].Trim();
            }
            else
            {
                var firstSpace = cmd.IndexOf(' ');
                if (firstSpace > 0)
                {
                    file = cmd[..firstSpace].Trim();
                    args = cmd[(firstSpace + 1)..].Trim();
                }
                else
                {
                    file = cmd;
                    args = string.Empty;
                }
            }
        }

        if (isWindowsInstaller && file.EndsWith("msiexec.exe", StringComparison.OrdinalIgnoreCase))
            args = Regex.Replace(args, @"(^|\s)/[iI](\s*\{)", "$1/X$2");

        return (file, args);
    }

    /// <summary>
    /// Runs the application's built-in uninstaller and waits for it to finish (or cancellation).
    /// </summary>
    public async Task<int> RunStandardUninstallAsync(InstalledAppRecord app, CancellationToken ct = default)
    {
        var raw = !string.IsNullOrWhiteSpace(app.UninstallString) ? app.UninstallString : app.QuietUninstallString;
        var (fileName, arguments) = ParseUninstallCommand(raw, app.IsWindowsInstaller);

        if (string.IsNullOrWhiteSpace(fileName))
            throw new InvalidOperationException($"No uninstaller executable found for {app.DisplayName}.");

        // Block suspicious shell/LOLBin wrappers if someone tampered with registry
        var lowerExe = Path.GetFileName(fileName).ToLowerInvariant();
        if (lowerExe is "powershell.exe" or "pwsh.exe" or "wscript.exe" or "cscript.exe" or "cmd.exe" or "mshta.exe" or "regsvr32.exe")
            throw new SecurityException($"Refused to run script host uninstaller: {fileName}");

        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = true
        };

        if (!string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation))
            psi.WorkingDirectory = app.InstallLocation;

        _host?.LogInfo("AppHub.Uninstaller", $"Launching uninstaller for '{app.DisplayName}': {fileName}");

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to launch uninstaller for {app.DisplayName}.");

        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        return proc.ExitCode;
    }

    /// <summary>
    /// Scans Windows folders, shortcuts, and Registry hives for safe, high-confidence leftovers of an uninstalled app.
    /// </summary>
    public Task<List<LeftoverCandidate>> ScanLeftoversAsync(InstalledAppRecord app, CancellationToken ct = default)
        => Task.Run(() => ScanLeftovers(app, ct), ct);

    public List<LeftoverCandidate> ScanLeftovers(InstalledAppRecord app, CancellationToken ct = default)
    {
        var found = new List<LeftoverCandidate>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var tokens = BuildSafeMatchTokens(app);
        var publisherDirToken = NormalizePublisherFolder(app.Publisher);

        void AddDir(string dirPath, string reasonRu, string reasonEn, bool recommended = true)
        {
            if (string.IsNullOrWhiteSpace(dirPath)) return;
            string full;
            try { full = Path.GetFullPath(dirPath).TrimEnd('\\', '/'); }
            catch { return; }

            if (!Directory.Exists(full) || !IsSafeToDeleteDirectory(full) || !seenPaths.Add("DIR:" + full))
                return;

            var bytes = ComputeDirectorySizeSafe(full, ct);
            found.Add(new LeftoverCandidate(LeftoverKind.Directory, full, null, bytes, reasonRu, reasonEn, recommended));
        }

        void AddFile(string filePath, string reasonRu, string reasonEn, bool recommended = true)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            string full;
            try { full = Path.GetFullPath(filePath); }
            catch { return; }

            if (!File.Exists(full) || IsProtectedFile(full) || !seenPaths.Add("FILE:" + full))
                return;

            long len = 0;
            try { len = new FileInfo(full).Length; } catch { }
            found.Add(new LeftoverCandidate(LeftoverKind.File, full, null, len, reasonRu, reasonEn, recommended));
        }

        // 1. Original InstallLocation (if still left behind on disk)
        if (!string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation))
        {
            AddDir(app.InstallLocation, "Остаточная папка установки", "Leftover installation directory");
        }

        // 2. AppData / LocalAppData / LocalAppData\Programs / ProgramData
        var searchRoots = new (string Path, string Ru, string En)[]
        {
            (Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Данные приложения (AppData\\Roaming)", "Application data (AppData\\Roaming)"),
            (Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Локальные данные (AppData\\Local)", "Local application data (AppData\\Local)"),
            (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"), "Пользовательская папка программ", "User Programs directory"),
            (Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Общие данные (ProgramData)", "Common application data (ProgramData)")
        };

        foreach (var root in searchRoots)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(root.Path) || !Directory.Exists(root.Path))
                continue;

            ScanSubfoldersForTokens(root.Path, tokens, publisherDirToken, (matchDir) =>
                AddDir(matchDir, root.Ru, root.En));
        }

        // 3. Start Menu & Desktop Shortcuts (.lnk & Start Menu app folder)
        var startMenuRoots = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs")
        };

        foreach (var smRoot in startMenuRoots)
        {
            ct.ThrowIfCancellationRequested();
            if (!Directory.Exists(smRoot)) continue;

            ScanSubfoldersForTokens(smRoot, tokens, publisherDirToken, (matchDir) =>
                AddDir(matchDir, "Папка ярлыков меню «Пуск»", "Start Menu folder"));

            ScanShortcutsInFolder(smRoot, tokens, (lnk) =>
                AddFile(lnk, "Ярлык в меню «Пуск»", "Start Menu shortcut"));
        }

        var desktopRoots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
        };
        foreach (var desk in desktopRoots)
        {
            ct.ThrowIfCancellationRequested();
            if (Directory.Exists(desk))
            {
                ScanShortcutsInFolder(desk, tokens, (lnk) =>
                    AddFile(lnk, "Ярлык на рабочем столе", "Desktop shortcut"));
            }
        }

        // 4. Windows Registry Leftovers (Software keys, Run autostart values, orphaned Uninstall key)
        if (OperatingSystem.IsWindows())
        {
            ScanRegistryLeftovers(app, tokens, publisherDirToken, found, seenPaths, ct);
        }

        return found
            .OrderBy(i => i.Kind)
            .ThenByDescending(i => i.SizeBytes)
            .ThenBy(i => i.TargetPath, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Safely deletes user-selected leftovers (files/folders -> Windows Recycle Bin; Registry keys/values -> deleted).
    /// Returns any items that require Administrator elevation in AccessDeniedItems.
    /// </summary>
    public Task<LeftoverCleanupResult> DeleteLeftoversAsync(
        IReadOnlyList<LeftoverCandidate> selectedItems,
        CancellationToken ct = default)
        => Task.Run(() => DeleteLeftovers(selectedItems, ct), ct);

    public LeftoverCleanupResult DeleteLeftovers(
        IReadOnlyList<LeftoverCandidate> selectedItems,
        CancellationToken ct = default)
    {
        var deleted = 0;
        long freedBytes = 0;
        var denied = new List<LeftoverCandidate>();
        var errors = new List<string>();

        foreach (var item in selectedItems)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                switch (item.Kind)
                {
                    case LeftoverKind.Directory:
                        if (!IsSafeToDeleteDirectory(item.TargetPath))
                            throw new SecurityException($"Blocked protected path: {item.TargetPath}");
                        if (!Directory.Exists(item.TargetPath))
                        {
                            deleted++;
                            break;
                        }
                        if (NativeWin32Helpers.TryMoveToRecycleBin(item.TargetPath, out var dirErr))
                        {
                            deleted++;
                            freedBytes += item.SizeBytes;
                        }
                        else if (dirErr == 5 || dirErr == 120 || dirErr == 124) // Access denied / elevation needed
                        {
                            denied.Add(item);
                        }
                        else
                        {
                            try
                            {
                                Directory.Delete(item.TargetPath, recursive: true);
                                deleted++;
                                freedBytes += item.SizeBytes;
                            }
                            catch (UnauthorizedAccessException)
                            {
                                denied.Add(item);
                            }
                        }
                        break;

                    case LeftoverKind.File:
                        if (IsProtectedFile(item.TargetPath))
                            throw new SecurityException($"Blocked protected file: {item.TargetPath}");
                        if (!File.Exists(item.TargetPath))
                        {
                            deleted++;
                            break;
                        }
                        if (NativeWin32Helpers.TryMoveToRecycleBin(item.TargetPath, out var fileErr))
                        {
                            deleted++;
                            freedBytes += item.SizeBytes;
                        }
                        else if (fileErr == 5)
                        {
                            denied.Add(item);
                        }
                        else
                        {
                            try
                            {
                                File.Delete(item.TargetPath);
                                deleted++;
                                freedBytes += item.SizeBytes;
                            }
                            catch (UnauthorizedAccessException)
                            {
                                denied.Add(item);
                            }
                        }
                        break;

                    case LeftoverKind.RegistryKey:
                        if (!OperatingSystem.IsWindows()) break;
                        if (TryDeleteRegistryKey(item.TargetPath, out var regKeyDenied))
                            deleted++;
                        else if (regKeyDenied)
                            denied.Add(item);
                        break;

                    case LeftoverKind.RegistryValue:
                        if (!OperatingSystem.IsWindows()) break;
                        if (TryDeleteRegistryValue(item.TargetPath, item.RegistryValueName ?? string.Empty, out var regValDenied))
                            deleted++;
                        else if (regValDenied)
                            denied.Add(item);
                        break;
                }
            }
            catch (UnauthorizedAccessException)
            {
                denied.Add(item);
            }
            catch (SecurityException ex)
            {
                errors.Add(ex.Message);
            }
            catch (Exception ex)
            {
                _host?.LogError("AppHub.Uninstaller", $"Failed to delete leftover {item.TargetPath}", ex);
                errors.Add($"{item.TargetPath}: {ex.Message}");
            }
        }

        return new LeftoverCleanupResult(deleted, freedBytes, denied, errors);
    }

    /// <summary>
    /// Runs a one-shot elevated cleanup ONLY for the exact user-confirmed items that returned AccessDenied (e.g. HKLM or Program Files).
    /// </summary>
    public async Task<int> DeleteAccessDeniedElevatedAsync(
        IReadOnlyList<LeftoverCandidate> items,
        CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows() || items.Count == 0)
            return 0;

        var scriptPath = Path.Combine(Path.GetTempPath(), $"liven_clean_{Guid.NewGuid():N}.ps1");
        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'SilentlyContinue'");

        var validatedCount = 0;
        foreach (var item in items)
        {
            switch (item.Kind)
            {
                case LeftoverKind.Directory when IsSafeToDeleteDirectory(item.TargetPath):
                    sb.AppendLine($"if (Test-Path -LiteralPath {PsQuote(item.TargetPath)}) {{ Remove-Item -LiteralPath {PsQuote(item.TargetPath)} -Recurse -Force }}");
                    validatedCount++;
                    break;
                case LeftoverKind.File when !IsProtectedFile(item.TargetPath):
                    sb.AppendLine($"if (Test-Path -LiteralPath {PsQuote(item.TargetPath)}) {{ Remove-Item -LiteralPath {PsQuote(item.TargetPath)} -Force }}");
                    validatedCount++;
                    break;
                case LeftoverKind.RegistryKey when IsSafeRegistryPath(item.TargetPath):
                    var psReg = ToPowerShellRegistryPath(item.TargetPath);
                    if (!string.IsNullOrEmpty(psReg))
                    {
                        sb.AppendLine($"if (Test-Path -LiteralPath {PsQuote(psReg)}) {{ Remove-Item -LiteralPath {PsQuote(psReg)} -Recurse -Force }}");
                        validatedCount++;
                    }
                    break;
                case LeftoverKind.RegistryValue when IsSafeRegistryPath(item.TargetPath) && !string.IsNullOrWhiteSpace(item.RegistryValueName):
                    var psRegVal = ToPowerShellRegistryPath(item.TargetPath);
                    if (!string.IsNullOrEmpty(psRegVal))
                    {
                        sb.AppendLine($"Remove-ItemProperty -LiteralPath {PsQuote(psRegVal)} -Name {PsQuote(item.RegistryValueName!)} -Force");
                        validatedCount++;
                    }
                    break;
            }
        }

        if (validatedCount == 0)
            return 0;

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

            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Elevation cancelled.");
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            return validatedCount;
        }
        finally
        {
            try { if (File.Exists(scriptPath)) File.Delete(scriptPath); } catch { }
        }
    }

    // =========================================================================
    // SAFETY GUARDRAILS (Public for direct unit-testing!)
    // =========================================================================

    public static bool IsProtectedDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return true;

        string full;
        try { full = Path.GetFullPath(path).TrimEnd('\\', '/'); }
        catch { return true; }

        // Drive root (e.g. C: or C:\)
        if (full.Length <= 3 || !full.Contains('\\'))
            return true;

        if (ProtectedExactDirs.Contains(full))
            return true;

        foreach (var prefix in ProtectedDirPrefixes)
        {
            if (full.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                full.StartsWith(prefix + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        // Never allow deleting LivenCenter's own folder
        var selfRoot = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\', '/');
        if (full.Equals(selfRoot, StringComparison.OrdinalIgnoreCase) ||
            selfRoot.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase) ||
            full.StartsWith(selfRoot + "\\", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    public static bool IsSafeToDeleteDirectory(string path)
    {
        if (IsProtectedDirectory(path))
            return false;

        try
        {
            var full = Path.GetFullPath(path).TrimEnd('\\', '/');
            var leaf = Path.GetFileName(full);
            if (string.IsNullOrWhiteSpace(leaf) || GenericTokens.Contains(CompactToken(leaf)))
                return false;

            // Block deleting an entire top-level user profile directory or 1st-level Program Files\Microsoft etc.
            var segments = full.Split('\\', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 2)
                return false;

            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsProtectedFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        try
        {
            var dir = Path.GetDirectoryName(path) ?? string.Empty;
            if (string.IsNullOrWhiteSpace(dir)) return true;
            var fullDir = Path.GetFullPath(dir).TrimEnd('\\', '/');
            // Never touch anything inside C:\Windows
            var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\', '/');
            if (!string.IsNullOrEmpty(winDir) &&
                (fullDir.Equals(winDir, StringComparison.OrdinalIgnoreCase) ||
                 fullDir.StartsWith(winDir + "\\", StringComparison.OrdinalIgnoreCase)))
                return true;

            return false;
        }
        catch
        {
            return true;
        }
    }

    public static bool IsSafeRegistryPath(string fullRegPath)
    {
        if (string.IsNullOrWhiteSpace(fullRegPath)) return false;
        var norm = fullRegPath.Trim().TrimEnd('\\');

        // Only allow specific app subkeys under Software\<App>, Software\WOW6432Node\<App>, Uninstall\<Key>, or CurrentVersion\Run
        var validPrefixes = new[]
        {
            @"HKCU\SOFTWARE\",
            @"HKLM\SOFTWARE\",
            @"HKLM64\SOFTWARE\",
            @"HKLM32\SOFTWARE\"
        };

        var matchedPrefix = validPrefixes.FirstOrDefault(p => norm.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        if (matchedPrefix == null)
            return false;

        var remainder = norm[matchedPrefix.Length..];
        if (string.IsNullOrWhiteSpace(remainder))
            return false;

        var parts = remainder.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return false;

        // Protect critical top-level Microsoft / Classes / Policies / RegisteredApplications branches
        var first = parts[0];
        if (first.Equals("Classes", StringComparison.OrdinalIgnoreCase) ||
            first.Equals("Policies", StringComparison.OrdinalIgnoreCase) ||
            first.Equals("Clients", StringComparison.OrdinalIgnoreCase))
            return false;

        if (first.Equals("Microsoft", StringComparison.OrdinalIgnoreCase))
        {
            // Only allow specific Uninstall\<Key> or CurrentVersion\Run (for value deletion)
            return norm.Contains(@"\Windows\CurrentVersion\Uninstall\", StringComparison.OrdinalIgnoreCase) ||
                   norm.EndsWith(@"\Windows\CurrentVersion\Run", StringComparison.OrdinalIgnoreCase);
        }

        if (first.Equals("WOW6432Node", StringComparison.OrdinalIgnoreCase))
        {
            if (parts.Length < 2) return false;
            var second = parts[1];
            if (second.Equals("Microsoft", StringComparison.OrdinalIgnoreCase))
                return norm.Contains(@"\Windows\CurrentVersion\Uninstall\", StringComparison.OrdinalIgnoreCase);
            return !GenericTokens.Contains(CompactToken(parts[^1]));
        }

        // Never delete a generic vendor root like HKCU\Software\Google or HKLM\Software\Adobe
        if (parts.Length == 1 && GenericTokens.Contains(CompactToken(first)))
            return false;

        return true;
    }

    public static HashSet<string> BuildSafeMatchTokens(InstalledAppRecord app)
    {
        var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            var cleaned = StripVersionAndArch(raw).Trim();
            if (cleaned.Length >= 4 && !GenericTokens.Contains(CompactToken(cleaned)))
                tokens.Add(cleaned);

            var compact = CompactToken(cleaned);
            if (compact.Length >= 4 && !GenericTokens.Contains(compact))
                tokens.Add(compact);
        }

        TryAdd(app.DisplayName);

        // Also add leaf folder of InstallLocation if distinct & non-generic
        if (!string.IsNullOrWhiteSpace(app.InstallLocation))
        {
            var leaf = Path.GetFileName(app.InstallLocation.TrimEnd('\\', '/'));
            TryAdd(leaf);
        }

        return tokens;
    }

    // =========================================================================
    // INTERNAL SCANNERS & HELPERS
    // =========================================================================

    private static void ScanSubfoldersForTokens(
        string rootDir,
        HashSet<string> tokens,
        string? publisherDirToken,
        Action<string> onMatch)
    {
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(rootDir))
            {
                var leaf = Path.GetFileName(dir);
                if (IsNameMatchingTokens(leaf, tokens))
                {
                    onMatch(dir);
                    continue;
                }

                // Check one level deeper inside Publisher directory (e.g. AppData\Roaming\Mozilla\Firefox)
                if (!string.IsNullOrEmpty(publisherDirToken) &&
                    CompactToken(leaf).Equals(publisherDirToken, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        foreach (var sub in Directory.EnumerateDirectories(dir))
                        {
                            var subLeaf = Path.GetFileName(sub);
                            if (IsNameMatchingTokens(subLeaf, tokens))
                                onMatch(sub);
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }
    }

    private static void ScanShortcutsInFolder(string folder, HashSet<string> tokens, Action<string> onMatch)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.lnk"))
            {
                var stem = Path.GetFileNameWithoutExtension(file);
                if (IsNameMatchingTokens(stem, tokens))
                    onMatch(file);
            }
        }
        catch { }
    }

    [SupportedOSPlatform("windows")]
    private static void ScanRegistryLeftovers(
        InstalledAppRecord app,
        HashSet<string> tokens,
        string? publisherDirToken,
        List<LeftoverCandidate> found,
        HashSet<string> seenPaths,
        CancellationToken ct)
    {
        void AddRegKey(string displayPath, string reasonRu, string reasonEn, bool recommended = true)
        {
            if (!IsSafeRegistryPath(displayPath) || !seenPaths.Add("REGKEY:" + displayPath))
                return;
            found.Add(new LeftoverCandidate(LeftoverKind.RegistryKey, displayPath, null, 0, reasonRu, reasonEn, recommended));
        }

        // 1. Check Software subkeys across HKCU, HKLM64, HKLM32
        var softwareHives = new (RegistryHive Hive, RegistryView View, string Prefix)[]
        {
            (RegistryHive.CurrentUser, RegistryView.Registry64, "HKCU"),
            (RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM64"),
            (RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM32")
        };

        foreach (var (hive, view, prefix) in softwareHives)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var sw = baseKey.OpenSubKey("SOFTWARE", writable: false);
                if (sw == null) continue;

                foreach (var name in sw.GetSubKeyNames())
                {
                    if (IsNameMatchingTokens(name, tokens))
                    {
                        AddRegKey($@"{prefix}\SOFTWARE\{name}", "Ключ настроек в реестре", "Registry settings key");
                        continue;
                    }

                    if (!string.IsNullOrEmpty(publisherDirToken) &&
                        CompactToken(name).Equals(publisherDirToken, StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            using var pubKey = sw.OpenSubKey(name, writable: false);
                            if (pubKey == null) continue;
                            foreach (var child in pubKey.GetSubKeyNames())
                            {
                                if (IsNameMatchingTokens(child, tokens))
                                    AddRegKey($@"{prefix}\SOFTWARE\{name}\{child}", "Ключ настроек в реестре", "Registry settings key");
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        // 2. Check HKCU\...\Run for stale autostart entries pointing inside app's InstallLocation or matching app token
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", writable: false);
            if (runKey != null)
            {
                foreach (var valName in runKey.GetValueNames())
                {
                    var valData = runKey.GetValue(valName)?.ToString() ?? string.Empty;
                    var matchesLoc = !string.IsNullOrWhiteSpace(app.InstallLocation) &&
                                     valData.Contains(app.InstallLocation, StringComparison.OrdinalIgnoreCase);
                    var matchesToken = IsNameMatchingTokens(valName, tokens);
                    if (matchesLoc || matchesToken)
                    {
                        var regPath = @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
                        if (seenPaths.Add($"REGVAL:{regPath}|{valName}"))
                        {
                            found.Add(new LeftoverCandidate(
                                LeftoverKind.RegistryValue,
                                regPath,
                                valName,
                                0,
                                $"Запись автозагрузки ({valName})",
                                $"Autostart entry ({valName})"));
                        }
                    }
                }
            }
        }
        catch { }

        // 3. Check if the Uninstall key itself is still orphaned after uninstall
        try
        {
            var (uHive, uView) = ParseHiveTag(app.RegistryHiveName);
            using var baseKey = RegistryKey.OpenBaseKey(uHive, uView);
            using var existingKey = baseKey.OpenSubKey(app.RegistrySubKeyPath, writable: false);
            if (existingKey != null)
            {
                var installStillExists = !string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation);
                // Only check it by default if the app directory is already gone (truly orphaned entry)
                AddRegKey(
                    $@"{app.RegistryHiveName}\{app.RegistrySubKeyPath}",
                    "Запись удаления в реестре",
                    "Uninstall registry entry",
                    recommended: !installStillExists);
            }
        }
        catch { }
    }

    [SupportedOSPlatform("windows")]
    private static bool TryDeleteRegistryKey(string fullRegPath, out bool accessDenied)
    {
        accessDenied = false;
        if (!IsSafeRegistryPath(fullRegPath))
            throw new SecurityException($"Blocked unsafe registry key deletion: {fullRegPath}");

        var slash = fullRegPath.IndexOf('\\');
        if (slash <= 0) return false;

        var hiveTag = fullRegPath[..slash];
        var subPath = fullRegPath[(slash + 1)..];
        var (hive, view) = ParseHiveTag(hiveTag);

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            baseKey.DeleteSubKeyTree(subPath, throwOnMissingSubKey: false);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            accessDenied = true;
            return false;
        }
        catch (SecurityException)
        {
            accessDenied = true;
            return false;
        }
    }

    [SupportedOSPlatform("windows")]
    private static bool TryDeleteRegistryValue(string fullRegPath, string valueName, out bool accessDenied)
    {
        accessDenied = false;
        if (!IsSafeRegistryPath(fullRegPath) || string.IsNullOrWhiteSpace(valueName))
            throw new SecurityException($"Blocked unsafe registry value deletion: {fullRegPath}\\{valueName}");

        var slash = fullRegPath.IndexOf('\\');
        if (slash <= 0) return false;

        var hiveTag = fullRegPath[..slash];
        var subPath = fullRegPath[(slash + 1)..];
        var (hive, view) = ParseHiveTag(hiveTag);

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subPath, writable: true);
            key?.DeleteValue(valueName, throwOnMissingValue: false);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            accessDenied = true;
            return false;
        }
        catch (SecurityException)
        {
            accessDenied = true;
            return false;
        }
    }

    [SupportedOSPlatform("windows")]
    private static (RegistryHive Hive, RegistryView View) ParseHiveTag(string tag) => tag.ToUpperInvariant() switch
    {
        "HKCU" => (RegistryHive.CurrentUser, RegistryView.Registry64),
        "HKLM32" => (RegistryHive.LocalMachine, RegistryView.Registry32),
        _ => (RegistryHive.LocalMachine, RegistryView.Registry64)
    };

    private static string ToPowerShellRegistryPath(string fullRegPath)
    {
        var slash = fullRegPath.IndexOf('\\');
        if (slash <= 0) return string.Empty;
        var hiveTag = fullRegPath[..slash].ToUpperInvariant();
        var sub = fullRegPath[(slash + 1)..];
        return hiveTag switch
        {
            "HKCU" => $@"Registry::HKEY_CURRENT_USER\{sub}",
            "HKLM32" => sub.StartsWith("SOFTWARE\\", StringComparison.OrdinalIgnoreCase)
                ? $@"Registry::HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\{sub["SOFTWARE\\".Length..]}"
                : $@"Registry::HKEY_LOCAL_MACHINE\{sub}",
            "HKLM64" or "HKLM" => $@"Registry::HKEY_LOCAL_MACHINE\{sub}",
            _ => string.Empty
        };
    }

    private static bool IsNameMatchingTokens(string candidateName, HashSet<string> tokens)
    {
        if (string.IsNullOrWhiteSpace(candidateName)) return false;
        var clean = StripVersionAndArch(candidateName).Trim();
        var compact = CompactToken(clean);
        if (compact.Length < 4 || GenericTokens.Contains(compact))
            return false;

        return tokens.Contains(candidateName.Trim()) ||
               tokens.Contains(clean) ||
               tokens.Contains(compact);
    }

    private static string? NormalizePublisherFolder(string publisher)
    {
        if (string.IsNullOrWhiteSpace(publisher)) return null;
        var clean = Regex.Replace(publisher, @"\b(Inc\.?|LLC\.?|Ltd\.?|Corp\.?|Corporation|GmbH|Co\.?|S\.A\.?)\b", "", RegexOptions.IgnoreCase).Trim(' ', ',', '.');
        var compact = CompactToken(clean);
        return compact.Length >= 3 ? compact : null;
    }

    private static string StripVersionAndArch(string name)
    {
        var s = TrailingVersionArchRegex().Replace(name, string.Empty);
        return s.Trim(' ', '-', '_', '.', '(', ')');
    }

    private static string CompactToken(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch))
                sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }

    private static long ComputeDirectorySizeSafe(string dirPath, CancellationToken ct)
    {
        long total = 0;
        var visitedFiles = 0;
        const int MaxFiles = 10000;
        var stack = new Stack<string>();
        stack.Push(dirPath);

        while (stack.Count > 0 && visitedFiles < MaxFiles)
        {
            ct.ThrowIfCancellationRequested();
            var cur = stack.Pop();
            try
            {
                var attrs = File.GetAttributes(cur);
                if ((attrs & FileAttributes.ReparsePoint) != 0)
                    continue; // Never traverse junctions/symlinks

                foreach (var file in Directory.EnumerateFiles(cur))
                {
                    if (++visitedFiles > MaxFiles) break;
                    try { total += new FileInfo(file).Length; } catch { }
                }

                foreach (var sub in Directory.EnumerateDirectories(cur))
                    stack.Push(sub);
            }
            catch { }
        }

        return total;
    }

    private static string[] BuildProtectedPrefixes()
    {
        var list = new List<string>();
        void Add(string? p)
        {
            if (!string.IsNullOrWhiteSpace(p))
            {
                try { list.Add(Path.GetFullPath(p).TrimEnd('\\', '/')); } catch { }
            }
        }

        Add(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.System));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Common Files"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Common Files"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft"));
        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static HashSet<string> BuildProtectedExactDirs()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? p)
        {
            if (!string.IsNullOrWhiteSpace(p))
            {
                try { set.Add(Path.GetFullPath(p).TrimEnd('\\', '/')); } catch { }
            }
        }

        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs"));
        Add(@"C:\Users");
        return set;
    }

    private static string PsQuote(string s) => "'" + s.Replace("'", "''") + "'";

    [GeneratedRegex(@"\{[0-9A-Fa-f\-]{36}\}")]
    private static partial Regex MsiGuidRegex();

    [GeneratedRegex(@"^(.+?\.(?:exe|msi|bat|cmd))(?=\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex UnquotedExecutableRegex();

    [GeneratedRegex(@"(\s+(v?\d+(\.\d+)+|\(x64\)|\(x86\)|\(64-bit\)|\(32-bit\)|x64|x86|64-bit|32-bit))+$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingVersionArchRegex();
}
