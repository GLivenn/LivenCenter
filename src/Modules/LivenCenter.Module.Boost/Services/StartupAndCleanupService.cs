using System.Diagnostics;
using LivenCenter.Module.Boost.Models;
using Microsoft.Win32;

namespace LivenCenter.Module.Boost.Services;

/// <summary>
/// Manages Windows Startup entries (using official Task Manager StartupApproved format),
/// safe disk cleanup scanning/purging, curated safe APPX bloatware list, and Windows Defender exclusions.
/// </summary>
public sealed class StartupAndCleanupService
{
    private const string HkcuRunPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string HklmRunPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupApprovedRunPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    // Curated safe bloatware allowlist — NEVER includes Store, Snipping Tool, Calculator, Photos, or system runtimes!
    public static readonly IReadOnlyList<(string Pattern, string DisplayName, string DescRu, string DescEn)> CuratedBloatwareList =
    [
        ("Clipchamp.Clipchamp", "Microsoft Clipchamp", "Встроенный онлайн-видеоредактор", "Built-in web video editor"),
        ("Microsoft.MicrosoftSolitaireCollection", "Microsoft Solitaire", "Коллекция пасьянсов с рекламой", "Pre-installed ad-supported Solitaire"),
        ("Microsoft.BingNews", "Microsoft News", "Новостной агрегатор Bing", "Bing News feed app"),
        ("Microsoft.BingWeather", "MSN Weather", "Приложение погоды Bing", "Bing Weather app"),
        ("Microsoft.GetHelp", "Get Help (Поддержка)", "Справочник техподдержки Microsoft", "Microsoft Get Help assistant"),
        ("Microsoft.Getstarted", "Tips (Советы)", "Обучающие карточки Windows", "Windows Tips & onboarding"),
        ("Microsoft.WindowsFeedbackHub", "Feedback Hub", "Центр отзывов и телеметрии Microsoft", "Microsoft Feedback Hub"),
        ("Microsoft.MicrosoftOfficeHub", "Microsoft 365 (Office Hub)", "Рекламный ярлык подписки Office 365", "Office 365 promo launcher"),
        ("Microsoft.WindowsMaps", "Карты Windows", "Офлайн-карты Windows", "Windows Maps"),
        ("Microsoft.People", "Люди (People)", "Старая адресная книга Microsoft", "Legacy People contacts hub"),
        ("Microsoft.YourPhone", "Связь с телефоном (Phone Link)", "Фоновая синхронизация со смартфоном", "Background Phone Link sync"),
        ("Microsoft.Todos", "Microsoft To Do", "Список задач Microsoft", "Microsoft To Do app"),
        ("Microsoft.PowerAutomateDesktop", "Power Automate Desktop", "Корпоративная автоматизация потоков", "Enterprise workflow automator"),
        ("Microsoft.QuickAssist", "Быстрая помощь", "Удалённый помощник Microsoft", "Remote assistance app"),
        ("MicrosoftCorporationII.MicrosoftFamily", "Microsoft Family", "Родительский контроль Microsoft", "Microsoft Family Safety"),
        ("Microsoft.549981C3F5F10", "Cortana", "Устаревший голосовой помощник", "Legacy Cortana assistant")
    ];

    public List<StartupEntryInfo> ScanStartupEntries()
    {
        var list = new List<StartupEntryInfo>();
        ReadRunKey(Registry.CurrentUser, HkcuRunPath, "HKCU Run", "hkcu-run", list);
        ReadRunKey(Registry.LocalMachine, HklmRunPath, "HKLM Run", "hklm-run", list);

        try
        {
            var startupFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            if (!string.IsNullOrWhiteSpace(startupFolder) && Directory.Exists(startupFolder))
            {
                foreach (var file in Directory.EnumerateFiles(startupFolder))
                {
                    var name = Path.GetFileName(file);
                    if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    var isDisabled = name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);
                    var displayName = isDisabled ? name[..^".disabled".Length] : name;
                    list.Add(new StartupEntryInfo
                    {
                        Id = $"folder:{file}",
                        Name = Path.GetFileNameWithoutExtension(displayName),
                        Command = file,
                        SourceLabel = "Startup Folder",
                        SourceKind = "folder",
                        IsEnabled = !isDisabled,
                        FilePath = file
                    });
                }
            }
        }
        catch { }

        return list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void ReadRunKey(RegistryKey root, string runPath, string sourceLabel, string sourceKind, List<StartupEntryInfo> target)
    {
        try
        {
            using var runKey = root.OpenSubKey(runPath, writable: false);
            if (runKey == null) return;
            using var approvedKey = root.OpenSubKey(StartupApprovedRunPath, writable: false);

            foreach (var name in runKey.GetValueNames())
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                var cmd = runKey.GetValue(name)?.ToString() ?? string.Empty;
                var isEnabled = true;

                if (approvedKey?.GetValue(name) is byte[] raw && raw.Length >= 4)
                {
                    // Official Windows Task Manager StartupApproved format:
                    // First byte 0x02 or 0x06 => Enabled; odd/0x03 => Disabled
                    isEnabled = (raw[0] & 0x01) == 0;
                }

                target.Add(new StartupEntryInfo
                {
                    Id = $"{sourceKind}:{name}",
                    Name = name,
                    Command = cmd,
                    SourceLabel = sourceLabel,
                    SourceKind = sourceKind,
                    IsEnabled = isEnabled
                });
            }
        }
        catch { }
    }

    /// <summary>
    /// Soft-toggles a startup item without deleting it (uses official Windows StartupApproved\Run format for registry items).
    /// Returns true if applied directly without UAC, or returns an elevated BoostPlanStep if HKLM requires UAC.
    /// </summary>
    public (bool AppliedDirectly, BoostPlanStep? ElevatedStep, string? Error) ToggleStartupEntry(StartupEntryInfo entry, bool enable)
    {
        try
        {
            if (entry.SourceKind == "folder" && !string.IsNullOrWhiteSpace(entry.FilePath) && File.Exists(entry.FilePath))
            {
                string dest;
                if (enable && entry.FilePath.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
                    dest = entry.FilePath[..^".disabled".Length];
                else if (!enable && !entry.FilePath.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
                    dest = entry.FilePath + ".disabled";
                else
                    return (true, null, null);

                File.Move(entry.FilePath, dest, overwrite: false);
                return (true, null, null);
            }

            // Standard 12-byte StartupApproved binary: 02 00.. = Enabled, 03 00.. = Disabled
            var bytes = new byte[12];
            bytes[0] = enable ? (byte)0x02 : (byte)0x03;

            if (entry.SourceKind == "hkcu-run")
            {
                using var key = Registry.CurrentUser.CreateSubKey(StartupApprovedRunPath, writable: true);
                key?.SetValue(entry.Name, bytes, RegistryValueKind.Binary);
                return (true, null, null);
            }

            if (entry.SourceKind == "hklm-run")
            {
                if (SystemInspector.CheckIsAdministrator())
                {
                    using var key = Registry.LocalMachine.CreateSubKey(StartupApprovedRunPath, writable: true);
                    key?.SetValue(entry.Name, bytes, RegistryValueKind.Binary);
                    return (true, null, null);
                }

                return (false, new BoostPlanStep
                {
                    Action = "reg_set",
                    Hive = "HKLM",
                    SubKey = StartupApprovedRunPath,
                    ValueName = entry.Name,
                    ValueKind = "Binary",
                    ValueData = Convert.ToHexString(bytes)
                }, null);
            }
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }

        return (false, null, "Unsupported startup source.");
    }

    public List<CleanupCategoryInfo> ScanCleanupCategories()
    {
        var userTemp = Path.GetTempPath();
        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var categories = new List<CleanupCategoryInfo>
        {
            MeasureCategory("user_temp",
                "Временные файлы пользователя (%TEMP%)", "User Temporary Files (%TEMP%)",
                "Остатки установщиков, архивов и программ в профиле пользователя.",
                "Leftover installer and app temp files in your user profile.",
                requiresAdmin: false,
                [userTemp]),

            MeasureCategory("win_temp",
                "Системные временные файлы (Windows\\Temp)", "System Temporary Files (Windows\\Temp)",
                "Системные логи и временные файлы Windows.",
                "System-level temporary files and setup logs.",
                requiresAdmin: true,
                [Path.Combine(winDir, "Temp")]),

            MeasureCategory("shader_cache",
                "Кэш шейдеров (DirectX / NVIDIA / AMD)", "GPU Shader Cache (DirectX / NVIDIA / AMD)",
                "Старый кэш шейдеров видеокарты — помогает при статтерах после обновления драйвера.",
                "Old GPU shader caches — useful for clearing stutters after GPU driver updates.",
                requiresAdmin: false,
                [
                    Path.Combine(localApp, "D3DSCache"),
                    Path.Combine(localApp, "NVIDIA", "DXCache"),
                    Path.Combine(localApp, "NVIDIA", "GLCache"),
                    Path.Combine(localApp, "AMD", "DxCache")
                ]),

            MeasureCategory("wu_cache",
                "Кэш скачанных обновлений Windows", "Windows Update Download Cache",
                "Архивы уже установленных патчей в SoftwareDistribution\\Download.",
                "Already-installed update downloads inside SoftwareDistribution\\Download.",
                requiresAdmin: true,
                [Path.Combine(winDir, "SoftwareDistribution", "Download")]),

            MeasureCategory("minidumps",
                "Минидампы и отчёты о сбоях (WER)", "Crash Minidumps & Error Reports (WER)",
                "Старые файлы дампов синих экранов и вылетов программ.",
                "Old crash dump files and Windows Error Reporting archives.",
                requiresAdmin: true,
                [
                    Path.Combine(winDir, "Minidump"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "WER", "ReportArchive")
                ]),

            new CleanupCategoryInfo
            {
                Id = "recycle_bin",
                TitleRu = "Очистить Корзину",
                TitleEn = "Empty Recycle Bin",
                DescriptionRu = "Окончательно удаляет файлы из системной Корзины.",
                DescriptionEn = "Permanently deletes files currently in the Windows Recycle Bin.",
                RequiresAdmin = true
            }
        };

        return categories;
    }

    public (long FreedBytes, List<BoostPlanStep> ElevatedSteps) RunCleanup(IReadOnlyCollection<string> selectedCategoryIds)
    {
        long freed = 0;
        var elevated = new List<BoostPlanStep>();
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        if (selectedCategoryIds.Contains("user_temp"))
            freed += SafeDeleteDirectoryContents(Path.GetTempPath());

        if (selectedCategoryIds.Contains("shader_cache"))
        {
            freed += SafeDeleteDirectoryContents(Path.Combine(localApp, "D3DSCache"));
            freed += SafeDeleteDirectoryContents(Path.Combine(localApp, "NVIDIA", "DXCache"));
            freed += SafeDeleteDirectoryContents(Path.Combine(localApp, "NVIDIA", "GLCache"));
            freed += SafeDeleteDirectoryContents(Path.Combine(localApp, "AMD", "DxCache"));
        }

        foreach (var adminCat in new[] { "win_temp", "wu_cache", "minidumps", "recycle_bin" })
        {
            if (selectedCategoryIds.Contains(adminCat))
            {
                elevated.Add(new BoostPlanStep
                {
                    Action = "cleanup_system",
                    StringArg = adminCat
                });
            }
        }

        return (freed, elevated);
    }

    public async Task<List<AppxDebloatInfo>> ScanInstalledBloatwareAsync(CancellationToken ct = default)
    {
        var results = CuratedBloatwareList.Select(b => new AppxDebloatInfo
        {
            Pattern = b.Pattern,
            DisplayName = b.DisplayName,
            DescriptionRu = b.DescRu,
            DescriptionEn = b.DescEn
        }).ToList();

        try
        {
            var psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -Command \"Get-AppxPackage | Select-Object -ExpandProperty PackageFullName\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return results;

            var output = await proc.StandardOutput.ReadToEndAsync(ct).ConfigureAwait(false);
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);

            var installedNames = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            foreach (var item in results)
            {
                item.InstalledPackageFullName = installedNames.FirstOrDefault(n =>
                    n.Contains(item.Pattern, StringComparison.OrdinalIgnoreCase));
            }
        }
        catch { }

        return results;
    }

    public async Task<List<string>> GetDefenderExclusionsAsync(CancellationToken ct = default)
    {
        var paths = new List<string>();
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows Defender\Exclusions\Paths", writable: false);
            if (key != null)
            {
                foreach (var name in key.GetValueNames())
                {
                    if (!string.IsNullOrWhiteSpace(name))
                        paths.Add(name);
                }
                return paths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }
        catch { }

        // Fallback via PowerShell (works when user has permission or elevated)
        try
        {
            var psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -Command \"(Get-MpPreference -ErrorAction SilentlyContinue).ExclusionPath\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc != null)
            {
                var output = await proc.StandardOutput.ReadToEndAsync(ct).ConfigureAwait(false);
                await proc.WaitForExitAsync(ct).ConfigureAwait(false);
                foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
                {
                    var trimmed = line.Trim();
                    if (!string.IsNullOrWhiteSpace(trimmed))
                        paths.Add(trimmed);
                }
            }
        }
        catch { }

        return paths.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static void OpenWindowsDefenderSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("windowsdefender://threatsettings") { UseShellExecute = true });
        }
        catch
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:windowsdefender") { UseShellExecute = true });
            }
            catch { }
        }
    }

    private static CleanupCategoryInfo MeasureCategory(
        string id,
        string titleRu,
        string titleEn,
        string descRu,
        string descEn,
        bool requiresAdmin,
        string[] directories)
    {
        long bytes = 0;
        int count = 0;

        foreach (var dir in directories)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) continue;
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir, "*", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.ReparsePoint
                }))
                {
                    try
                    {
                        bytes += new FileInfo(file).Length;
                        count++;
                    }
                    catch { }
                }
            }
            catch { }
        }

        return new CleanupCategoryInfo
        {
            Id = id,
            TitleRu = titleRu,
            TitleEn = titleEn,
            DescriptionRu = descRu,
            DescriptionEn = descEn,
            SizeBytes = bytes,
            FileCount = count,
            RequiresAdmin = requiresAdmin
        };
    }

    private static long SafeDeleteDirectoryContents(string dir)
    {
        long freed = 0;
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            return 0;

        try
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*", new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            }))
            {
                try
                {
                    var len = new FileInfo(file).Length;
                    File.Delete(file);
                    freed += len;
                }
                catch { }
            }

            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                try { Directory.Delete(sub, recursive: true); } catch { }
            }
        }
        catch { }

        return freed;
    }

    public static string FormatBytes(long bytes, bool isEn)
    {
        if (bytes <= 0) return isEn ? "0 MB" : "0 МБ";
        double mb = bytes / (1024.0 * 1024.0);
        if (mb < 1024)
            return isEn ? $"{mb:0.1} MB" : $"{mb:0.1} МБ";
        double gb = mb / 1024.0;
        return isEn ? $"{gb:0.2} GB" : $"{gb:0.2} ГБ";
    }
}
