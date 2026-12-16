using System.Diagnostics;
using System.Text.Json;
using LivenCenter.Module.Boost.Models;
using Microsoft.Win32;

namespace LivenCenter.Module.Boost.Services;

/// <summary>
/// Manages ALL Windows Startup sources (HKCU/HKLM Run, WOW6432Node Run32, User & Common Startup Folders,
/// Store/UWP StartupTasks, and 3rd-party Logon Scheduled Tasks), safe disk cleanup, curated BoosterX-aligned
/// APPX bloatware list, and Windows Defender folder exclusions.
/// </summary>
public sealed class StartupAndCleanupService
{
    private const string RunPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32Path = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupApprovedRunPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string StartupApprovedRun32Path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
    private const string UwpStartupTasksRoot = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

    public static readonly IReadOnlyList<(string Pattern, string DisplayName, string DescRu, string DescEn, bool InOptimal, string? CautionRu, string? CautionEn)> CuratedBloatwareList =
    [
        // === Optimal Safe Junk (checked by "Select Optimal" preset) ===
        ("Clipchamp.Clipchamp", "Microsoft Clipchamp", "Встроенный онлайн-видеоредактор", "Built-in web video editor", true, null, null),
        ("Microsoft.MicrosoftSolitaireCollection", "Microsoft Solitaire", "Коллекция пасьянсов с рекламой", "Pre-installed ad-supported Solitaire", true, null, null),
        ("Microsoft.BingNews", "Microsoft News", "Новостной агрегатор Bing", "Bing News feed app", true, null, null),
        ("Microsoft.BingWeather", "MSN Weather", "Приложение погоды Bing", "Bing Weather app", true, null, null),
        ("Microsoft.BingSearch", "Bing Web Search", "Модуль веб-поиска Bing", "Bing web search module", true, null, null),
        ("Microsoft.GetHelp", "Get Help (Поддержка)", "Справочник техподдержки Microsoft", "Microsoft Get Help assistant", true, null, null),
        ("Microsoft.Getstarted", "Tips (Советы)", "Обучающие карточки Windows", "Windows Tips & onboarding", true, null, null),
        ("Microsoft.WindowsFeedbackHub", "Feedback Hub", "Центр отзывов и телеметрии Microsoft", "Microsoft Feedback Hub", true, null, null),
        ("Microsoft.MicrosoftOfficeHub", "Microsoft 365 (Office Hub)", "Рекламный ярлык подписки Office 365", "Office 365 promo launcher", true, null, null),
        ("Microsoft.OutlookForWindows", "Новый Outlook (веб-клиент)", "Предустановленный веб-почтовик Win11 24H2+", "Preinstalled web Outlook client", true, null, null),
        ("Microsoft.WindowsCommunicationsApps", "Почта и Календарь", "Классическая почта Windows", "Windows Mail & Calendar", true, null, null),
        ("Microsoft.WindowsMaps", "Карты Windows", "Офлайн-карты Windows", "Windows Maps", true, null, null),
        ("Microsoft.People", "Люди (People)", "Старая адресная книга Microsoft", "Legacy People contacts hub", true, null, null),
        ("Microsoft.YourPhone", "Связь с телефоном (Phone Link)", "Фоновая синхронизация со смартфоном", "Background Phone Link sync", true, null, null),
        ("Microsoft.Todos", "Microsoft To Do", "Список задач Microsoft", "Microsoft To Do app", true, null, null),
        ("Microsoft.PowerAutomateDesktop", "Power Automate Desktop", "Корпоративная автоматизация потоков", "Enterprise workflow automator", true, null, null),
        ("Microsoft.QuickAssist", "Быстрая помощь", "Удалённый помощник Microsoft", "Remote assistance app", true, null, null),
        ("MicrosoftCorporationII.MicrosoftFamily", "Microsoft Family", "Родительский контроль Microsoft", "Microsoft Family Safety", true, null, null),
        ("Microsoft.549981C3F5F10", "Cortana", "Устаревший голосовой помощник", "Legacy Cortana assistant", true, null, null),
        ("Microsoft.Windows.DevHome", "Dev Home", "Панель разработчика Microsoft", "Microsoft Dev Home dashboard", true, null, null),
        ("Microsoft.Copilot", "Microsoft Copilot", "Приложение ИИ-ассистента Copilot", "Microsoft Copilot app", true, null, null),
        ("MicrosoftWindows.Client.WebExperience", "Панель Виджетов (WebExperience)", "Пакет виджетов панели задач Windows 11", "Windows 11 Taskbar Widgets package", true, "Скроет виджеты погоды/новостей на панели задач.", "Removes Windows 11 taskbar widgets."),

        // === Optional Standard Windows Apps (NEVER auto-selected by Optimal; explicit user choice with warning!) ===
        ("Microsoft.GamingApp", "Приложение Xbox (GamingApp)", "Клиент Xbox и подписки Game Pass", "Xbox App & Game Pass client", false, "Нужно для Xbox Game Pass, Minecraft Bedrock, Forza и Halo.", "Required for Xbox Game Pass, Minecraft Bedrock & Forza."),
        ("Microsoft.Xbox.TCUI", "Xbox Live TCUI", "Компонент входа в Xbox Live", "Xbox Live UI component", false, "Нужно для входа в игры Xbox / Microsoft Store.", "Required for Xbox / Microsoft Store game sign-in."),
        ("Microsoft.XboxSpeechToTextOverlay", "Xbox Speech-to-Text", "Голосовой оверлей Xbox", "Xbox voice transcription overlay", false, "Нужно только для голосового чата Xbox.", "Only needed for Xbox Party chat."),
        ("Microsoft.ZuneMusic", "Медиаплеер (Media Player)", "Встроенный аудио/видеоплеер Windows", "Built-in Windows Media Player", false, "Если пользуетесь VLC / PotPlayer — можно удалить.", "Safe to remove if you use VLC / PotPlayer."),
        ("Microsoft.ZuneVideo", "Кино и ТВ", "Встроенный видеоплеер Microsoft", "Movies & TV player", false, "Если пользуетесь VLC / PotPlayer — можно удалить.", "Safe to remove if you use VLC / PotPlayer."),
        ("Microsoft.WindowsSoundRecorder", "Звукозапись", "Встроенный диктофон Windows", "Windows Sound Recorder", false, "Удалит встроенный диктофон.", "Removes built-in voice recorder."),
        ("Microsoft.WindowsAlarms", "Часы и будильник", "Таймер, секундомер и будильник", "Windows Clock & Alarms", false, "Удалит системный таймер и будильник.", "Removes Windows Clock & Alarms."),
        ("Microsoft.WindowsCamera", "Камера Windows", "Встроенное приложение для веб-камеры", "Built-in Camera app", false, "Веб-камера в Discord/OBS/браузере продолжит работать.", "Webcams still work normally in Discord/OBS/browsers."),
        ("Microsoft.MicrosoftStickyNotes", "Записки (Sticky Notes)", "Стикеры на рабочем столе", "Desktop Sticky Notes", false, "Удалит сохранённые локальные записки.", "Removes Sticky Notes app."),
        ("Microsoft.Paint", "Paint", "Графический редактор Paint", "Microsoft Paint editor", false, "Стандартное приложение — удаляйте только если не пользуетесь.", "Standard Windows app — remove only if unused."),
        ("Microsoft.WindowsNotepad", "Блокнот (Notepad)", "Текстовый редактор Windows", "Windows Notepad", false, "Стандартное приложение — удаляйте только если используете Notepad++/VS Code.", "Standard app — remove only if you use another editor."),
        ("Microsoft.Windows.Photos", "Фотографии (Photos)", "Встроенный просмотрщик изображений", "Built-in Photos viewer", false, "Потребуется сторонний просмотрщик (ImageGlass / IrfanView).", "Requires another image viewer if removed."),
        ("Microsoft.ScreenSketch", "Ножницы (Snipping Tool)", "Инструмент скриншотов Win+Shift+S", "Win+Shift+S Snipping Tool", false, "Перестанет работать системный скриншот Win+Shift+S (если нет ShareX/Lightshot).", "Disables Win+Shift+S screenshots unless you use ShareX/Lightshot.")
    ];

    public List<StartupEntryInfo> ScanStartupEntries()
    {
        var list = new List<StartupEntryInfo>();

        // 1. Registry Run keys (HKCU, HKLM 64-bit, HKLM 32-bit WOW6432Node)
        ReadRunKey(Registry.CurrentUser, RunPath, StartupApprovedRunPath, "HKCU Run", "hkcu-run", list);
        ReadRunKey(Registry.LocalMachine, RunPath, StartupApprovedRunPath, "HKLM Run", "hklm-run", list);
        ReadRunKey(Registry.LocalMachine, Run32Path, StartupApprovedRun32Path, "HKLM Run32", "hklm-run32", list);

        // 2. Startup folders (Current user + All users CommonStartup)
        ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Startup (User)", "folder", list);
        ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "Startup (All Users)", "folder-common", list);

        // 3. UWP / Microsoft Store StartupTasks (HKCU\...\AppModel\SystemAppData\*\*\State)
        ReadUwpStartupTasks(list);

        // 4. 3rd-party Logon Scheduled Tasks (outside \Microsoft\*)
        ReadNonMicrosoftLogonTasks(list);

        return list
            .GroupBy(e => e.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderByDescending(e => e.IsEnabled)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void ReadRunKey(RegistryKey root, string runPath, string approvedPath, string sourceLabel, string sourceKind, List<StartupEntryInfo> target)
    {
        try
        {
            using var runKey = root.OpenSubKey(runPath, writable: false);
            if (runKey == null) return;
            using var approvedKey = root.OpenSubKey(approvedPath, writable: false);

            foreach (var name in runKey.GetValueNames())
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                var cmd = runKey.GetValue(name)?.ToString() ?? string.Empty;
                var isEnabled = true;

                if (approvedKey?.GetValue(name) is byte[] raw && raw.Length >= 4)
                    isEnabled = (raw[0] & 0x01) == 0;

                target.Add(new StartupEntryInfo
                {
                    Id = $"{sourceKind}:{name}",
                    Name = name,
                    Command = cmd,
                    SourceLabel = sourceLabel,
                    SourceKind = sourceKind,
                    IsEnabled = isEnabled,
                    RegSubKey = approvedPath
                });
            }
        }
        catch { }
    }

    private static void ReadStartupFolder(string? folder, string sourceLabel, string sourceKind, List<StartupEntryInfo> target)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return;

        try
        {
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var name = Path.GetFileName(file);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                var isDisabled = name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);
                var displayName = isDisabled ? name[..^".disabled".Length] : name;
                target.Add(new StartupEntryInfo
                {
                    Id = $"{sourceKind}:{file}",
                    Name = Path.GetFileNameWithoutExtension(displayName),
                    Command = file,
                    SourceLabel = sourceLabel,
                    SourceKind = sourceKind,
                    IsEnabled = !isDisabled,
                    FilePath = file
                });
            }
        }
        catch { }
    }

    private static void ReadUwpStartupTasks(List<StartupEntryInfo> target)
    {
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(UwpStartupTasksRoot, writable: false);
            if (root == null) return;

            foreach (var pkgName in root.GetSubKeyNames())
            {
                using var pkgKey = root.OpenSubKey(pkgName, writable: false);
                if (pkgKey == null) continue;
                foreach (var taskName in pkgKey.GetSubKeyNames())
                {
                    using var taskKey = pkgKey.OpenSubKey(taskName, writable: false);
                    var stateObj = taskKey?.GetValue("State");
                    if (stateObj is not int state) continue;

                    // Windows UWP StartupTask State: 0=Disabled, 1=DisabledByUser, 2=Enabled, 3=DisabledByPolicy, 4=EnabledByPolicy
                    var isEnabled = state is 2 or 4;
                    var cleanName = pkgName.Split('_')[0];
                    if (cleanName.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase))
                        cleanName = cleanName["Microsoft.".Length..];

                    target.Add(new StartupEntryInfo
                    {
                        Id = $"uwp-task:{pkgName}\\{taskName}",
                        Name = $"{cleanName} ({taskName})",
                        Command = $"Store StartupTask · {pkgName}",
                        SourceLabel = "Store App",
                        SourceKind = "uwp-task",
                        IsEnabled = isEnabled,
                        RegSubKey = $@"{UwpStartupTasksRoot}\{pkgName}\{taskName}"
                    });
                }
            }
        }
        catch { }
    }

    private static void ReadNonMicrosoftLogonTasks(List<StartupEntryInfo> target)
    {
        try
        {
            var psCmd =
                "Get-ScheduledTask -ErrorAction SilentlyContinue | " +
                "Where-Object { $_.TaskPath -notlike '\\Microsoft\\*' -and ($_.Triggers | Where-Object { $_.CimClass.CimClassName -in @('MSFT_TaskLogonTrigger','MSFT_TaskBootTrigger') }) } | " +
                "Select-Object TaskName, TaskPath, @{N='Enabled';E={$_.State -ne 'Disabled'}}, @{N='Cmd';E={($_.Actions | Select-Object -First 1).Execute}} | " +
                "ConvertTo-Json -Compress";

            var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -Command \"{psCmd}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return;
            var json = proc.StandardOutput.ReadToEnd().Trim();
            proc.WaitForExit(3500);
            if (string.IsNullOrWhiteSpace(json)) return;

            using var doc = JsonDocument.Parse(json);
            void AddObj(JsonElement el)
            {
                var name = el.TryGetProperty("TaskName", out var n) ? n.GetString() : null;
                if (string.IsNullOrWhiteSpace(name)) return;
                var taskPath = el.TryGetProperty("TaskPath", out var tp) ? tp.GetString() : "\\";
                var enabled = el.TryGetProperty("Enabled", out var en) && en.ValueKind == JsonValueKind.True;
                var cmd = el.TryGetProperty("Cmd", out var c) ? c.GetString() : string.Empty;

                target.Add(new StartupEntryInfo
                {
                    Id = $"sched-task:{taskPath}{name}",
                    Name = name,
                    Command = string.IsNullOrWhiteSpace(cmd) ? $"Scheduled Task ({taskPath}{name})" : cmd,
                    SourceLabel = "Task Scheduler",
                    SourceKind = "sched-task",
                    IsEnabled = enabled,
                    TaskPath = taskPath
                });
            }

            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in doc.RootElement.EnumerateArray())
                    AddObj(el);
            }
            else if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                AddObj(doc.RootElement);
            }
        }
        catch { }
    }

    public (bool AppliedDirectly, BoostPlanStep? ElevatedStep, string? Error) ToggleStartupEntry(StartupEntryInfo entry, bool enable)
    {
        try
        {
            if (entry.SourceKind == "uwp-task" && !string.IsNullOrWhiteSpace(entry.RegSubKey))
            {
                using var key = Registry.CurrentUser.OpenSubKey(entry.RegSubKey, writable: true);
                if (key == null) return (false, null, "Cannot open UWP startup key.");
                key.SetValue("State", enable ? 2 : 1, RegistryValueKind.DWord);
                return (true, null, null);
            }

            if (entry.SourceKind == "sched-task")
            {
                return (false, new BoostPlanStep
                {
                    Action = "sched_task_toggle",
                    StringArg = entry.Name,
                    IntArg = enable ? 1 : 0
                }, null);
            }

            if (entry.SourceKind is "folder" or "folder-common" && !string.IsNullOrWhiteSpace(entry.FilePath) && File.Exists(entry.FilePath))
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

            var bytes = new byte[12];
            bytes[0] = enable ? (byte)0x02 : (byte)0x03;
            var approvedSubKey = entry.SourceKind == "hklm-run32" ? StartupApprovedRun32Path : StartupApprovedRunPath;

            if (entry.SourceKind == "hkcu-run")
            {
                using var key = Registry.CurrentUser.CreateSubKey(approvedSubKey, writable: true);
                key?.SetValue(entry.Name, bytes, RegistryValueKind.Binary);
                return (true, null, null);
            }

            if (entry.SourceKind is "hklm-run" or "hklm-run32")
            {
                if (SystemInspector.CheckIsAdministrator())
                {
                    using var key = Registry.LocalMachine.CreateSubKey(approvedSubKey, writable: true);
                    key?.SetValue(entry.Name, bytes, RegistryValueKind.Binary);
                    return (true, null, null);
                }

                return (false, new BoostPlanStep
                {
                    Action = "reg_set",
                    Hive = "HKLM",
                    SubKey = approvedSubKey,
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

        return new List<CleanupCategoryInfo>
        {
            MeasureCategory("user_temp",
                "Временные файлы пользователя (%TEMP%)", "User Temporary Files (%TEMP%)",
                "Остатки установщиков, архивов и программ в профиле пользователя.",
                "Leftover installer and app temp files in your user profile.",
                requiresAdmin: false,
                isSafeQuickClean: true,
                warningRu: null,
                warningEn: null,
                [userTemp]),

            MeasureCategory("win_temp",
                "Системные временные файлы (Windows\\Temp)", "System Temporary Files (Windows\\Temp)",
                "Системные логи и временные файлы Windows.",
                "System-level temporary files and setup logs.",
                requiresAdmin: true,
                isSafeQuickClean: true,
                warningRu: null,
                warningEn: null,
                [Path.Combine(winDir, "Temp")]),

            MeasureCategory("minidumps",
                "Минидампы и отчёты о сбоях (WER)", "Crash Minidumps & Error Reports (WER)",
                "Старые файлы дампов синих экранов и вылетов программ.",
                "Old crash dump files and Windows Error Reporting archives.",
                requiresAdmin: true,
                isSafeQuickClean: true,
                warningRu: null,
                warningEn: null,
                [
                    Path.Combine(winDir, "Minidump"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "WER", "ReportArchive")
                ]),

            MeasureCategory("wu_cache",
                "Кэш скачанных обновлений Windows", "Windows Update Download Cache",
                "Архивы уже установленных патчей в SoftwareDistribution\\Download.",
                "Already-installed update downloads inside SoftwareDistribution\\Download.",
                requiresAdmin: true,
                isSafeQuickClean: false,
                warningRu: null,
                warningEn: null,
                [Path.Combine(winDir, "SoftwareDistribution", "Download")]),

            MeasureCategory("shader_cache",
                "Кэш шейдеров GPU (DirectX / NVIDIA / AMD)", "GPU Shader Cache (DirectX / NVIDIA / AMD)",
                "Накопленный кэш шейдеров видеокарты — помогает при статтерах после смены видеодрайвера.",
                "Accumulated GPU shader caches — useful for clearing stutters after driver updates.",
                requiresAdmin: false,
                isSafeQuickClean: false,
                warningRu: "Безопасно для Windows, но в играх пройдёт повторная компиляция шейдеров (временные микрофризы 2–10 мин при первом запуске). Чистите только при статтерах или после обновления драйвера.",
                warningEn: "Safe for Windows, but games will recompile shaders on first launch (temporary stutters for 2–10 min). Clean only after GPU driver updates or when troubleshooting stutters.",
                [
                    Path.Combine(localApp, "D3DSCache"),
                    Path.Combine(localApp, "NVIDIA", "DXCache"),
                    Path.Combine(localApp, "NVIDIA", "GLCache"),
                    Path.Combine(localApp, "AMD", "DxCache")
                ]),

            new CleanupCategoryInfo
            {
                Id = "recycle_bin",
                TitleRu = "Очистить Корзину",
                TitleEn = "Empty Recycle Bin",
                DescriptionRu = "Окончательно удаляет файлы из системной Корзины (НЕ входит в быструю очистку на Обзоре!).",
                DescriptionEn = "Permanently deletes files in the Recycle Bin (excluded from Quick Clean on Overview!).",
                WarningRu = "Удалённые из Корзины файлы невозможно восстановить стандартным откатом.",
                WarningEn = "Files emptied from the Recycle Bin cannot be restored by Boost rollback.",
                IsSafeQuickClean = false,
                RequiresAdmin = true
            }
        };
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
            DescriptionEn = b.DescEn,
            InOptimalPreset = b.InOptimal,
            CautionRu = b.CautionRu,
            CautionEn = b.CautionEn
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
        bool isSafeQuickClean,
        string? warningRu,
        string? warningEn,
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
            WarningRu = warningRu,
            WarningEn = warningEn,
            IsSafeQuickClean = isSafeQuickClean,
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
        if (bytes < 1024L * 1024)
        {
            var kb = Math.Max(1, (int)Math.Round(bytes / 1024.0));
            return isEn ? $"{kb} KB" : $"{kb} КБ";
        }
        double mb = bytes / (1024.0 * 1024.0);
        if (mb < 1024)
            return isEn ? $"{mb:F1} MB" : $"{mb:F1} МБ";
        double gb = mb / 1024.0;
        return isEn ? $"{gb:F2} GB" : $"{gb:F2} ГБ";
    }
}
