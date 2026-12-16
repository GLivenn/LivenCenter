using System.Runtime.Versioning;
using LivenCenter.Module.AppHub.Models;
using Microsoft.Win32;

namespace LivenCenter.Module.AppHub.Services;

/// <summary>
/// Fast, read-only Windows Registry scanner that discovers installed desktop applications
/// across HKLM (64-bit & 32-bit WOW6432Node) and HKCU uninstall hives.
/// </summary>
public static class InstalledAppsScanner
{
    private const string UninstallSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public static Task<List<InstalledAppRecord>> ScanInstalledAppsAsync(CancellationToken ct = default)
        => Task.Run(() => ScanInstalledApps(ct), ct);

    public static List<InstalledAppRecord> ScanInstalledApps(CancellationToken ct = default)
    {
        var results = new List<InstalledAppRecord>();
        if (!OperatingSystem.IsWindows())
            return results;

        ScanHive(RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM64", results, ct);
        ScanHive(RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM32", results, ct);
        ScanHive(RegistryHive.CurrentUser, RegistryView.Registry64, "HKCU", results, ct);

        // Deduplicate by DisplayName + DisplayVersion (prefer richer entry with UninstallString + InstallLocation)
        var deduped = new Dictionary<string, InstalledAppRecord>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in results)
        {
            var key = $"{app.DisplayName.Trim()}|{app.DisplayVersion.Trim()}";
            if (!deduped.TryGetValue(key, out var existing) || ScoreRecord(app) > ScoreRecord(existing))
                deduped[key] = app;
        }

        return deduped.Values
            .OrderBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    [SupportedOSPlatform("windows")]
    private static void ScanHive(
        RegistryHive hive,
        RegistryView view,
        string hiveTag,
        List<InstalledAppRecord> output,
        CancellationToken ct)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var uninstallKey = baseKey.OpenSubKey(UninstallSubKey, writable: false);
            if (uninstallKey == null)
                return;

            foreach (var subName in uninstallKey.GetSubKeyNames())
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    using var appKey = uninstallKey.OpenSubKey(subName, writable: false);
                    if (appKey == null) continue;

                    var displayName = ReadString(appKey, "DisplayName");
                    if (string.IsNullOrWhiteSpace(displayName))
                        continue;

                    // Skip hidden OS system components & Windows hotfix/patch sub-entries
                    if (ReadInt(appKey, "SystemComponent") == 1)
                        continue;
                    if (!string.IsNullOrWhiteSpace(ReadString(appKey, "ParentKeyName")))
                        continue;
                    var releaseType = ReadString(appKey, "ReleaseType");
                    if (releaseType.Equals("Update", StringComparison.OrdinalIgnoreCase) ||
                        releaseType.Equals("Hotfix", StringComparison.OrdinalIgnoreCase) ||
                        releaseType.Equals("Security Update", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var uninstallStr = ReadString(appKey, "UninstallString");
                    var quietUninstallStr = ReadString(appKey, "QuietUninstallString");
                    if (string.IsNullOrWhiteSpace(uninstallStr) && string.IsNullOrWhiteSpace(quietUninstallStr))
                        continue;

                    var version = ReadString(appKey, "DisplayVersion");
                    var publisher = ReadString(appKey, "Publisher");
                    var installLocation = NormalizePath(ReadString(appKey, "InstallLocation"));
                    var displayIcon = ReadString(appKey, "DisplayIcon");
                    var installDate = ReadString(appKey, "InstallDate");
                    var isMsi = ReadInt(appKey, "WindowsInstaller") == 1;
                    var estSizeKb = Math.Max(0, ReadLong(appKey, "EstimatedSize"));

                    // If InstallLocation is missing, try inferring safely from DisplayIcon or UninstallString directory
                    if (string.IsNullOrWhiteSpace(installLocation))
                        installLocation = InferInstallDirFromIcon(displayIcon);

                    var fullSubKeyPath = $@"{UninstallSubKey}\{subName}";
                    output.Add(new InstalledAppRecord(
                        KeyId: $"{hiveTag}:{subName}",
                        DisplayName: displayName.Trim(),
                        DisplayVersion: version.Trim(),
                        Publisher: publisher.Trim(),
                        InstallLocation: installLocation,
                        DisplayIcon: displayIcon.Trim(),
                        UninstallString: uninstallStr.Trim(),
                        QuietUninstallString: quietUninstallStr.Trim(),
                        IsWindowsInstaller: isMsi,
                        EstimatedSizeKb: estSizeKb,
                        InstallDateRaw: installDate.Trim(),
                        RegistryHiveName: hiveTag,
                        RegistrySubKeyPath: fullSubKeyPath));
                }
                catch { }
            }
        }
        catch { }
    }

    private static int ScoreRecord(InstalledAppRecord r)
    {
        var score = 0;
        if (!string.IsNullOrWhiteSpace(r.UninstallString)) score += 4;
        if (!string.IsNullOrWhiteSpace(r.InstallLocation)) score += 3;
        if (!string.IsNullOrWhiteSpace(r.DisplayIcon)) score += 2;
        if (r.EstimatedSizeKb > 0) score += 1;
        return score;
    }

    private static string InferInstallDirFromIcon(string displayIcon)
    {
        if (string.IsNullOrWhiteSpace(displayIcon))
            return string.Empty;
        try
        {
            var cleaned = displayIcon.Trim();
            if (cleaned.StartsWith('"'))
            {
                var q = cleaned.IndexOf('"', 1);
                if (q > 1) cleaned = cleaned[1..q];
            }
            else
            {
                var comma = cleaned.LastIndexOf(',');
                if (comma > 2) cleaned = cleaned[..comma];
            }

            cleaned = Environment.ExpandEnvironmentVariables(cleaned.Trim().Trim('"'));
            if (!File.Exists(cleaned))
                return string.Empty;

            var dir = Path.GetDirectoryName(cleaned);
            if (string.IsNullOrWhiteSpace(dir))
                return string.Empty;

            // Never infer Windows/System32 or installer cache folders as app install location
            if (AppUninstallerEngine.IsProtectedDirectory(dir) ||
                dir.Contains(@"\Windows\Installer", StringComparison.OrdinalIgnoreCase) ||
                dir.Contains(@"\Package Cache", StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }
            return dir;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string NormalizePath(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var clean = Environment.ExpandEnvironmentVariables(raw.Trim().Trim('"')).TrimEnd('\\', '/');
        return clean;
    }

    [SupportedOSPlatform("windows")]
    private static string ReadString(RegistryKey key, string name)
        => key.GetValue(name)?.ToString() ?? string.Empty;

    [SupportedOSPlatform("windows")]
    private static int ReadInt(RegistryKey key, string name)
    {
        var val = key.GetValue(name);
        if (val is int i) return i;
        return int.TryParse(val?.ToString(), out var parsed) ? parsed : 0;
    }

    [SupportedOSPlatform("windows")]
    private static long ReadLong(RegistryKey key, string name)
    {
        var val = key.GetValue(name);
        if (val is int i) return i;
        if (val is long l) return l;
        return long.TryParse(val?.ToString(), out var parsed) ? parsed : 0;
    }
}
