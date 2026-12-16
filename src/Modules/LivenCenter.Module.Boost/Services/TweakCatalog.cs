using LivenCenter.Module.Boost.Models;

namespace LivenCenter.Module.Boost.Services;

/// <summary>
/// Curated, transparent, 22H2–26H2+ safe catalog of Windows 10/11 tweaks distilled from BoosterX + LLC audit.
/// Zero Defender/UAC tampering, zero IFEO hacks, zero TrustedInstaller/SystemApps patching.
/// </summary>
public static class TweakCatalog
{
    public static IReadOnlyList<TweakDefinition> All { get; } = BuildCatalog();

    private static IReadOnlyList<TweakDefinition> BuildCatalog()
    {
        return new List<TweakDefinition>
        {
            // =========================================================================
            // BLOCK 1 — GAMING & GRAPHICS
            // =========================================================================
            new()
            {
                Id = "game-mode",
                Group = BoostSectionGroup.GamingInput,
                IconKey = "gamepad",
                SubGroupRu = "Игры и графика",
                SubGroupEn = "Gaming & Graphics",
                TitleRu = "Игровой режим Windows (Game Mode)",
                TitleEn = "Windows Game Mode",
                DescriptionRu = "Включает встроенный игровой режим: Windows отдаёт приоритет активной игре и приостанавливает фоновые задачи и уведомления во время игровой сессии.",
                DescriptionEn = "Enables built-in Game Mode so Windows prioritizes active games and pauses background tasks during gameplay.",
                WhatBreaksRu = "Ничего — полностью безопасная штатная функция Windows.",
                WhatBreaksEn = "Nothing — completely safe built-in Windows feature.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "1% Low",
                ImpactTagEn = "1% Low",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX",
                CustomProbe = env => env.IsGameModeEnabled,
                Operations = new[]
                {
                    RegDword("HKCU", @"SOFTWARE\Microsoft\GameBar", "AutoGameModeEnabled", 1, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\GameBar", "AllowAutoGameMode", 1, 1)
                }
            },
            new()
            {
                Id = "disable-game-dvr",
                Group = BoostSectionGroup.GamingInput,
                IconKey = "video-off",
                SubGroupRu = "Игры и графика",
                SubGroupEn = "Gaming & Graphics",
                TitleRu = "Отключить фоновую запись Game DVR",
                TitleEn = "Disable Game DVR Background Recording",
                DescriptionRu = "Отключает постоянную фоновую буферизацию видео экрана Xbox Game DVR, снижая лишнюю нагрузку на GPU, VRAM и ОЗУ без удаления самого Game Bar.",
                DescriptionEn = "Disables continuous Xbox Game DVR background screen capture, reducing GPU/VRAM/RAM overhead without removing Game Bar.",
                WhatBreaksRu = "Перестанет работать фоновая запись последних 30 сек и клипов через Win+G (NVIDIA App, AMD ReLive и OBS работают без изменений).",
                WhatBreaksEn = "Background clip capture via Win+G stops working (NVIDIA App, AMD ReLive, and OBS remain unaffected).",
                Impact = BoostImpactLevel.High,
                ImpactTagRu = "FPS / 1% Low",
                ImpactTagEn = "FPS / 1% Low",
                Risk = BoostRiskLevel.Moderate,
                InSafePreset = true,
                SourceTag = "BoosterX + LLC",
                Operations = new[]
                {
                    RegDword("HKCU", @"System\GameConfigStore", "GameDVR_Enabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, 1),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0, null, revertDelete: true)
                }
            },
            new()
            {
                Id = "disable-game-bar",
                Group = BoostSectionGroup.GamingInput,
                IconKey = "overlay",
                SubGroupRu = "Игры и графика",
                SubGroupEn = "Gaming & Graphics",
                TitleRu = "Отключить оверлей Xbox Game Bar",
                TitleEn = "Disable Xbox Game Bar Overlay",
                DescriptionRu = "Отключает всплывающую панель Xbox Game Bar и системные подсказки при запуске игр (без вырезания системных пакетов).",
                DescriptionEn = "Disables the Xbox Game Bar overlay and startup game popups without forcibly stripping system packages.",
                WhatBreaksRu = "Не будет открываться панель Win+G. На Dual-CCD AMD Ryzen 7900X3D/7950X3D/9900X3D/9950X3D НЕ рекомендуется — может ухудшить парковку ядер!",
                WhatBreaksEn = "Win+G overlay will not open. NOT recommended on Dual-CCD AMD Ryzen 7900X3D/7950X3D/9900X3D/9950X3D — breaks CCD core parking!",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "ОЗУ / Оверлей",
                ImpactTagEn = "RAM / Overlay",
                Risk = BoostRiskLevel.Moderate,
                IsDualCcdX3dWarning = true,
                SourceTag = "BoosterX + LLC",
                CustomProbe = env => !env.IsXboxGameBarInstalled ||
                    SystemInspector.ReadRegistryDWord("HKCU", @"SOFTWARE\Microsoft\GameBar", "UseNexusForGameBarEnabled") == 0 ||
                    SystemInspector.ReadRegistryDWord("HKCU", @"SOFTWARE\Microsoft\GameBar", "ShowStartupPanel") == 0,
                CapabilityCheck = env => env.IsXboxGameBarInstalled
                    ? (true, string.Empty, string.Empty)
                    : (false, "Приложение Xbox Game Bar не установлено в системе (Win+G уже отключён)", "Xbox Game Bar app is not installed on this PC (Win+G is already off)"),
                Operations = new[]
                {
                    RegDword("HKCU", @"SOFTWARE\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\GameBar", "ShowStartupPanel", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\GameBar", "GamePanelStartupTipIndex", 3, 0)
                }
            },
            new()
            {
                Id = "mmcss-gaming",
                Group = BoostSectionGroup.GamingInput,
                IconKey = "cpu",
                SubGroupRu = "Игры и графика",
                SubGroupEn = "Gaming & Graphics",
                TitleRu = "Настройка MMCSS (Приоритет игр и сети)",
                TitleEn = "MMCSS Gaming & Network Priority",
                DescriptionRu = "Оптимизирует Multimedia Class Scheduler: выделяет максимум приоритета GPU/CPU задачам категории Games и снимает искусственный лимит NetworkThrottlingIndex на стационарных ПК.",
                DescriptionEn = "Tunes Multimedia Class Scheduler for High GPU/CPU game priority and removes NetworkThrottlingIndex limits on desktop PCs.",
                WhatBreaksRu = "Ничего — стандартные документированные параметры планировщика мультимедиа Windows.",
                WhatBreaksEn = "Nothing — standard documented Windows Multimedia Class Scheduler parameters.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "1% Low / Плавность",
                ImpactTagEn = "1% Low / Smoothness",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                RequiresReboot = true,
                SourceTag = "BoosterX + LLC",
                Operations = new[]
                {
                    RegDword("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness", 10, 20),
                    RegDword("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF), 10, desktopOnly: true),
                    RegDword("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "GPU Priority", 8, 8),
                    RegDword("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Priority", 6, 2),
                    RegString("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Scheduling Category", "High", "Medium"),
                    RegString("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "SFIO Priority", "High", "Normal")
                }
            },
            new()
            {
                Id = "enable-hags",
                Group = BoostSectionGroup.GamingInput,
                IconKey = "gpu",
                SubGroupRu = "Игры и графика",
                SubGroupEn = "Gaming & Graphics",
                TitleRu = "Аппаратное планирование GPU (HAGS)",
                TitleEn = "Hardware-Accelerated GPU Scheduling (HAGS)",
                DescriptionRu = "Передаёт управление видеопамятью и очередью кадров самой видеокарте. На NVIDIA RTX 40/50 нужен для DLSS Frame Generation; на AMD поддерживается не всеми картами/драйверами.",
                DescriptionEn = "Offloads GPU frame scheduling directly to the graphics card. Required for NVIDIA DLSS Frame Gen; only supported on select AMD drivers/cards.",
                WhatBreaksRu = "На старых видеокартах (GTX 16 / RTX 20) при одновременном стриме через OBS иногда вызывает статтеры (легко выключить обратно).",
                WhatBreaksEn = "On older GPUs (GTX 16 / RTX 20) while streaming in OBS it can occasionally cause stutters (easily reversible).",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "FPS / Latency",
                ImpactTagEn = "FPS / Latency",
                Risk = BoostRiskLevel.Moderate,
                MinBuild = 19041,
                RequiresReboot = true,
                SourceTag = "BoosterX",
                CustomProbe = env => env.IsHagsEnabled,
                CapabilityCheck = env => env.IsHagsSupported
                    ? (true, string.Empty, string.Empty)
                    : (false, $"Драйвер вашей видеокарты ({env.GpuName}) не активировал поддержку HAGS в Windows — параметр недоступен на этой системе",
                              $"Your GPU driver ({env.GpuName}) does not expose HAGS support to Windows on this system"),
                Operations = new[]
                {
                    RegDword("HKLM", @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, 1)
                }
            },
            new()
            {
                Id = "disable-fso",
                Group = BoostSectionGroup.GamingInput,
                IconKey = "monitor",
                SubGroupRu = "Игры и графика",
                SubGroupEn = "Gaming & Graphics",
                TitleRu = "Отключить глобальные Fullscreen Optimizations (FSO)",
                TitleEn = "Disable Global Fullscreen Optimizations (FSO)",
                DescriptionRu = "Выключает промежуточный слой оптимизации во весь экран, позволяя старым DX11-играм работать в классическом эксклюзивном полноэкранном режиме.",
                DescriptionEn = "Disables Windows Fullscreen Optimizations layer so legacy DX11 games can use classic exclusive fullscreen.",
                WhatBreaksRu = "В некоторых играх Alt+Tab станет чуть медленнее, а системные ползунки громкости перестанут показываться поверх игры.",
                WhatBreaksEn = "Alt+Tab may take slightly longer in some titles, and Windows volume HUD won't draw over exclusive fullscreen games.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Input Lag",
                ImpactTagEn = "Input Lag",
                Risk = BoostRiskLevel.Moderate,
                SourceTag = "BoosterX",
                Operations = new[]
                {
                    RegDword("HKCU", @"System\GameConfigStore", "GameDVR_FSEBehaviorMode", 2, 0),
                    RegDword("HKCU", @"System\GameConfigStore", "GameDVR_HonorUserFSEBehaviorMode", 1, 0),
                    RegDword("HKCU", @"System\GameConfigStore", "GameDVR_DXGIHonorFSEWindowsCompatible", 1, 0)
                }
            },
            new()
            {
                Id = "win11-global-timer",
                Group = BoostSectionGroup.GamingInput,
                IconKey = "timer",
                SubGroupRu = "Игры и графика",
                SubGroupEn = "Gaming & Graphics",
                TitleRu = "Глобальное разрешение таймера Win11",
                TitleEn = "Win11 Global Timer Resolution Requests",
                DescriptionRu = "Включает GlobalTimerResolutionRequests=1 (Windows 11 22H2+): запросы высокого разрешения системного таймера от игр действуют стабильно для всех процессов.",
                DescriptionEn = "Sets GlobalTimerResolutionRequests=1 on Windows 11 22H2+ so high-resolution timer requests remain consistent across processes.",
                WhatBreaksRu = "На ноутбуках может незначительно увеличить энергопотребление (~1–2%). Требуется перезагрузка.",
                WhatBreaksEn = "May slightly increase battery draw (~1–2%) on laptops. Requires reboot.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Input Lag",
                ImpactTagEn = "Input Lag",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                MinBuild = 22621,
                RequiresReboot = true,
                SourceTag = "BoosterX",
                Operations = new[]
                {
                    RegDword("HKLM", @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "GlobalTimerResolutionRequests", 1, null, revertDelete: true)
                }
            },

            // =========================================================================
            // BLOCK 3 — MOUSE, INPUT & INTERFACE
            // =========================================================================
            new()
            {
                Id = "disable-mouse-accel",
                Group = BoostSectionGroup.GamingInput,
                IconKey = "mouse",
                SubGroupRu = "Мышь, ввод и интерфейс",
                SubGroupEn = "Mouse, Input & Interface",
                TitleRu = "Отключить акселерацию мыши (1:1 Raw)",
                TitleEn = "Disable Mouse Acceleration (1:1 Raw)",
                DescriptionRu = "Отключает «Повышенную точность указателя» (MouseSpeed=0) — курсор и прицел двигаются строго пропорционально движению руки.",
                DescriptionEn = "Disables 'Enhance pointer precision' (MouseSpeed=0) for strict 1:1 cursor movement without speed distortion.",
                WhatBreaksRu = "Если ранее вы пользовались ускорением на рабочем столе, потребуется 1 день на привыкание.",
                WhatBreaksEn = "If you previously used desktop mouse acceleration, cursor speed may feel different for a day.",
                Impact = BoostImpactLevel.High,
                ImpactTagRu = "Аим / Input Lag",
                ImpactTagEn = "Aim / Input Lag",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX + LLC",
                Operations = new[]
                {
                    RegString("HKCU", @"Control Panel\Mouse", "MouseSpeed", "0", "1"),
                    RegString("HKCU", @"Control Panel\Mouse", "MouseThreshold1", "0", "6"),
                    RegString("HKCU", @"Control Panel\Mouse", "MouseThreshold2", "0", "10")
                }
            },
            new()
            {
                Id = "disable-sticky-keys",
                Group = BoostSectionGroup.GamingInput,
                IconKey = "keyboard",
                SubGroupRu = "Мышь, ввод и интерфейс",
                SubGroupEn = "Mouse, Input & Interface",
                TitleRu = "Отключить залипание и фильтрацию клавиш",
                TitleEn = "Disable Sticky, Filter & Toggle Keys",
                DescriptionRu = "Отключает всплывающие окна залипания клавиш (5×Shift), фильтрации (удержание Shift 8 сек) и озвучки Caps/Num Lock, сворачивающие игры.",
                DescriptionEn = "Stops Sticky Keys (5×Shift), Filter Keys, and Toggle Keys popups from interrupting fullscreen games.",
                WhatBreaksRu = "Отключаются горячие вызовы специальных возможностей клавиатуры (легко вернуть в 1 клик).",
                WhatBreaksEn = "Keyboard accessibility shortcut popups are disabled (easily reverted in 1 click).",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Комфорт",
                ImpactTagEn = "Comfort",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX",
                Operations = new[]
                {
                    RegString("HKCU", @"Control Panel\Accessibility\StickyKeys", "Flags", "506", "510"),
                    RegString("HKCU", @"Control Panel\Accessibility\Keyboard Response", "Flags", "122", "126"),
                    RegString("HKCU", @"Control Panel\Accessibility\ToggleKeys", "Flags", "58", "62")
                }
            },
            new()
            {
                Id = "optimize-visual-fx",
                Group = BoostSectionGroup.GamingInput,
                IconKey = "sparkles",
                SubGroupRu = "Мышь, ввод и интерфейс",
                SubGroupEn = "Mouse, Input & Interface",
                TitleRu = "Оптимизация визуальных эффектов",
                TitleEn = "Optimize Visual Effects (Keep Sharp Fonts)",
                DescriptionRu = "Отключает лишние анимации окон, панели задач и теней, сохраняя чёткое сглаживание шрифтов, эскизы фото и отображение содержимого окна при перетаскивании.",
                DescriptionEn = "Disables heavy window & taskbar animations while preserving smooth fonts, thumbnails, and live window dragging.",
                WhatBreaksRu = "Отключатся плавные анимации сворачивания/разворачивания окон и Aero Peek.",
                WhatBreaksEn = "Window minimize/maximize animations and Aero Peek previews will be turned off.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Отзывчивость UI",
                ImpactTagEn = "UI Snappiness",
                Risk = BoostRiskLevel.Safe,
                SourceTag = "BoosterX + LLC",
                CustomProbe = env => !env.AreWindowAnimationsEnabled,
                Operations = new[]
                {
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 3, 0),
                    RegBinary("HKCU", @"Control Panel\Desktop", "UserPreferencesMask", "9012038010000000", "9E3E078012000000"),
                    RegString("HKCU", @"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0", "1"),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAnimations", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\DWM", "EnableAeroPeek", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\DWM", "AlwaysHibernateThumbnails", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ListviewShadow", 0, 1),
                    RegString("HKCU", @"Control Panel\Desktop", "FontSmoothing", "2", "2"),
                    RegString("HKCU", @"Control Panel\Desktop", "DragFullWindows", "1", "1"),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "IconsOnly", 0, 0)
                }
            },
            new()
            {
                Id = "disable-transparency",
                Group = BoostSectionGroup.GamingInput,
                IconKey = "layers",
                SubGroupRu = "Мышь, ввод и интерфейс",
                SubGroupEn = "Mouse, Input & Interface",
                TitleRu = "Отключить системную прозрачность (Acrylic / Mica)",
                TitleEn = "Disable Windows Transparency Effects (Acrylic / Mica)",
                DescriptionRu = "Отключает фоновое размытие панели задач, меню «Пуск» и системных окон Windows, снижая нагрузку на композитор DWM и GPU.",
                DescriptionEn = "Turns off background blur on the taskbar, Start menu, and Windows panels to reduce DWM compositor GPU overhead.",
                WhatBreaksRu = "Панель задач и меню «Пуск» станут непрозрачными без эффекта размытия.",
                WhatBreaksEn = "Taskbar and Start menu become solid without blur effects.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "GPU / UI",
                ImpactTagEn = "GPU / UI",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0, 1)
                }
            },
            new()
            {
                Id = "disable-notifications",
                Group = BoostSectionGroup.GamingInput,
                IconKey = "bell-off",
                SubGroupRu = "Мышь, ввод и интерфейс",
                SubGroupEn = "Mouse, Input & Interface",
                TitleRu = "Отключить системные уведомления и Центр действий",
                TitleEn = "Disable System Notifications & Action Center",
                DescriptionRu = "Отключает всплывающие баннеры уведомлений Windows и панель Центра уведомлений, чтобы они не отвлекали во время работы и игр.",
                DescriptionEn = "Disables Windows toast notification banners and the Action Center notification panel.",
                WhatBreaksRu = "Перестанут появляться системные всплывающие уведомления в правом нижнем углу экрана.",
                WhatBreaksEn = "System toast popups in the bottom-right corner will no longer appear.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Комфорт / Фон",
                ImpactTagEn = "Focus / Idle",
                Risk = BoostRiskLevel.Moderate,
                Operations = new[]
                {
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\PushNotifications", "ToastEnabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableNotificationCenter", 1, null, revertDelete: true)
                }
            },
            new()
            {
                Id = "fast-menu-delay",
                Group = BoostSectionGroup.Interface,
                IconKey = "zap",
                SubGroupRu = "Рабочий стол и окна",
                SubGroupEn = "Desktop & Windows",
                TitleRu = "Убрать задержку раскрытия меню",
                TitleEn = "Remove Menu Show Delay",
                DescriptionRu = "Уменьшает стандартную искусственную задержку раскрытия подменю Windows с 400 мс до 20 мс.",
                DescriptionEn = "Reduces artificial Windows submenu delay from 400ms to 20ms for instant navigation.",
                WhatBreaksRu = "Ничего.",
                WhatBreaksEn = "Nothing.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Отклик UI",
                ImpactTagEn = "UI Speed",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "Boost",
                Operations = new[]
                {
                    RegString("HKCU", @"Control Panel\Desktop", "MenuShowDelay", "20", "400")
                }
            },
            new()
            {
                Id = "classic-context-menu",
                Group = BoostSectionGroup.Interface,
                IconKey = "menu",
                SubGroupRu = "Проводник",
                SubGroupEn = "File Explorer",
                TitleRu = "Классическое контекстное меню ПКМ (Win11)",
                TitleEn = "Classic Right-Click Context Menu (Win11)",
                DescriptionRu = "Возвращает полное классическое меню по правой кнопке мыши на Windows 11 без лишнего клика «Показать дополнительные параметры».",
                DescriptionEn = "Restores the full classic right-click context menu on Windows 11 without clicking 'Show more options'.",
                WhatBreaksRu = "Скрывается компактное современное меню Win11 (возвращается в 1 клик после перезапуска Проводника).",
                WhatBreaksEn = "Hides the compact Win11 menu (reverts cleanly in 1 click after Explorer restart).",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Проводник",
                ImpactTagEn = "Explorer",
                Risk = BoostRiskLevel.Safe,
                MinBuild = 22000,
                SourceTag = "Boost",
                Operations = new[]
                {
                    new TweakOperation
                    {
                        Kind = BoostOperationKind.RegistrySet,
                        Hive = "HKCU",
                        SubKey = @"SOFTWARE\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32",
                        ValueName = "",
                        ValueKind = BoostRegValueKind.String,
                        ApplyValue = "",
                        RevertDeleteSubKey = @"SOFTWARE\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}"
                    }
                }
            },
            new()
            {
                Id = "disable-widgets",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "widget",
                SubGroupRu = "Телеметрия и реклама",
                SubGroupEn = "Telemetry & Ads",
                TitleRu = "Отключить Виджеты и Новости",
                TitleEn = "Disable Widgets & News Feed",
                DescriptionRu = "Через официальные групповые политики отключает панель виджетов и ленту «Новости и интересы», освобождая ОЗУ без вмешательства в защитные драйверы.",
                DescriptionEn = "Disables Windows Widgets and News & Interests via official policies, freeing background RAM without touching system drivers.",
                WhatBreaksRu = "Исчезнет кнопка погоды/новостей на панели задач.",
                WhatBreaksEn = "Weather and news widget icon will be removed from the taskbar.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "ОЗУ / Фон",
                ImpactTagEn = "RAM / Idle",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX + LLC",
                Operations = new[]
                {
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds", 0, null, revertDelete: true)
                }
            },
            new()
            {
                Id = "disable-ads-spotlight",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "megaphone",
                SubGroupRu = "Телеметрия и реклама",
                SubGroupEn = "Telemetry & Ads",
                TitleRu = "Отключить рекламу, советы и Spotlight",
                TitleEn = "Disable Ads, Tips & Spotlight",
                DescriptionRu = "Отключает рекламные предложения в «Пуске», Проводнике, на экране блокировки, советы Windows и скрытую автоустановку рекламных приложений.",
                DescriptionEn = "Disables Start menu ads, Explorer promos, lock screen tips, Windows Spotlight promos, and silent sponsored app installs.",
                WhatBreaksRu = "На экране блокировки перестанут автоматически меняться обои Bing Spotlight.",
                WhatBreaksEn = "Bing Spotlight rotating lock screen wallpapers will stop updating automatically.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Комфорт / Фон",
                ImpactTagEn = "Clean UI",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX + LLC",
                Operations = new[]
                {
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-310093Enabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338387Enabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338393Enabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353694Enabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353696Enabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SoftLandingEnabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "RotatingLockScreenEnabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "RotatingLockScreenOverlayEnabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSyncProviderNotifications", 0, 1),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "HideRecommendedSection", 1, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 1, null, revertDelete: true),
                    RegDword("HKCU", @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsSpotlightFeatures", 1, null, revertDelete: true)
                }
            },
            new()
            {
                Id = "disable-copilot-recall",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "bot",
                SubGroupRu = "Телеметрия и ИИ",
                SubGroupEn = "Telemetry & AI",
                TitleRu = "Отключить Windows Copilot и Recall (AI)",
                TitleEn = "Disable Windows Copilot & Recall (AI)",
                DescriptionRu = "Через официальные политики Windows 11 отключает встроенного ИИ-ассистента Copilot и фоновый сбор снимков экрана Windows Recall.",
                DescriptionEn = "Uses official Windows 11 policies to disable Windows Copilot and background Windows Recall snapshots.",
                WhatBreaksRu = "Скроется кнопка Copilot на панели задач и отключится история снимков Recall.",
                WhatBreaksEn = "Copilot button is hidden and Windows Recall snapshot history is disabled.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Приватность / ОЗУ",
                ImpactTagEn = "Privacy / RAM",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                MinBuild = 22000,
                SourceTag = "BoosterX + LLC",
                Operations = new[]
                {
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowCopilotButton", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, null, revertDelete: true)
                }
            },

            // =========================================================================
            // BLOCK 2 — POWER & STORAGE
            // =========================================================================
            new()
            {
                Id = "power-ultimate",
                Group = BoostSectionGroup.SystemPower,
                IconKey = "bolt",
                SubGroupRu = "Электропитание и накопители",
                SubGroupEn = "Power & Storage",
                TitleRu = "Схема «Максимальная производительность»",
                TitleEn = "Ultimate Performance Power Plan",
                DescriptionRu = "Разблокирует и включает встроенную схему питания Windows Ultimate Performance для мгновенного отклика CPU без энергосберегающих задержек.",
                DescriptionEn = "Unlocks and activates Windows built-in Ultimate Performance power plan to eliminate CPU wake latency.",
                WhatBreaksRu = "Выше энергопотребление и нагрев в простое. На ноутбуке заметно сокращает работу от батареи.",
                WhatBreaksEn = "Higher idle power draw and temperatures. Significantly reduces battery life on laptops.",
                Impact = BoostImpactLevel.High,
                ImpactTagRu = "1% Low / Отклик",
                ImpactTagEn = "1% Low / Speed",
                Risk = BoostRiskLevel.Moderate,
                LaptopSensitive = true,
                SourceTag = "BoosterX",
                CustomProbe = env => env.IsUltimatePowerPlanActive,
                Operations = new[]
                {
                    new TweakOperation { Kind = BoostOperationKind.PowerSchemeUltimate }
                }
            },
            new()
            {
                Id = "disable-core-parking",
                Group = BoostSectionGroup.SystemPower,
                IconKey = "cpu",
                SubGroupRu = "Электропитание и накопители",
                SubGroupEn = "Power & Storage",
                TitleRu = "Отключить парковку ядер CPU",
                TitleEn = "Disable CPU Core Parking",
                DescriptionRu = "Выставляет минимум активных ядер процессора в 100% (CPMINCORES) от сети в текущей схеме питания — убирает микрофризы при резких скачках нагрузки.",
                DescriptionEn = "Sets minimum active CPU cores to 100% (AC power) in the active power plan to eliminate micro-stutters during load spikes.",
                WhatBreaksRu = "Небольшой рост потребления процессора в простое (применяется к питанию от сети).",
                WhatBreaksEn = "Slightly higher idle CPU power consumption (applied to AC power profile).",
                Impact = BoostImpactLevel.High,
                ImpactTagRu = "Микрофризы",
                ImpactTagEn = "Micro-stutters",
                Risk = BoostRiskLevel.Moderate,
                LaptopSensitive = true,
                SourceTag = "BoosterX",
                CustomProbe = env => env.IsCoreParkingDisabled,
                Operations = new[]
                {
                    new TweakOperation { Kind = BoostOperationKind.PowerCoreParkingDisable }
                }
            },
            new()
            {
                Id = "disable-power-throttling",
                Group = BoostSectionGroup.SystemPower,
                IconKey = "bolt",
                SubGroupRu = "Электропитание и накопители",
                SubGroupEn = "Power & Storage",
                TitleRu = "Отключить Power Throttling процессора",
                TitleEn = "Disable Windows CPU Power Throttling",
                DescriptionRu = "Запрещает Windows искусственно снижать частоты и приоритет фоновых потоков (голос в Discord, OBS, аудио-обработка, игровые клиенты).",
                DescriptionEn = "Prevents Windows from artificially downclocking background threads (Discord voice, OBS, audio processing, launchers).",
                WhatBreaksRu = "На ноутбуках от батареи увеличит энергопотребление; на стационарных ПК побочных эффектов нет. Требуется перезагрузка.",
                WhatBreaksEn = "Increases battery draw on laptops; zero side effects on desktop PCs. Requires reboot.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "1% Low / Стабильность",
                ImpactTagEn = "1% Low / Stability",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                LaptopSensitive = true,
                RequiresReboot = true,
                Operations = new[]
                {
                    RegDword("HKLM", @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1, 0)
                }
            },
            new()
            {
                Id = "disable-pcie-usb-saving",
                Group = BoostSectionGroup.SystemPower,
                IconKey = "usb",
                SubGroupRu = "Электропитание и накопители",
                SubGroupEn = "Power & Storage",
                TitleRu = "Отключить энергосбережение PCIe и USB",
                TitleEn = "Disable PCIe ASPM & USB Selective Suspend",
                DescriptionRu = "Отключает засыпание шины PCI Express и USB-портов в активной схеме питания — устраняет микрозадержки мыши, ЦАП/наушников и видеокарты.",
                DescriptionEn = "Disables PCI Express Link State Power Management and USB Selective Suspend to prevent mouse, audio DAC, and GPU wake hiccups.",
                WhatBreaksRu = "На ноутбуках от батареи USB-порты и шина PCIe не будут уходить в сон.",
                WhatBreaksEn = "On laptops, USB ports and PCIe bus won't enter low-power sleep states.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Input Lag",
                ImpactTagEn = "Input Lag",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                LaptopSensitive = true,
                SourceTag = "BoosterX",
                CustomProbe = env => env.IsPcieUsbPowerSavingDisabled,
                Operations = new[]
                {
                    new TweakOperation { Kind = BoostOperationKind.PowerPcieUsbDisableSaving }
                }
            },
            new()
            {
                Id = "disable-hibernation",
                Group = BoostSectionGroup.SystemPower,
                IconKey = "moon",
                SubGroupRu = "Электропитание и накопители",
                SubGroupEn = "Power & Storage",
                TitleRu = "Отключить гибернацию (освободить 4–16 ГБ)",
                TitleEn = "Disable Hibernation (Free 4–16 GB)",
                DescriptionRu = "Отключает файл гибернации hiberfil.sys (powercfg /h off), освобождая гигабайты на диске C: и снижая фоновую запись на SSD.",
                DescriptionEn = "Disables hiberfil.sys (powercfg /h off), reclaiming 4–16 GB on C: and reducing unnecessary SSD writes.",
                WhatBreaksRu = "Пропадёт режим «Гибернация» и «Быстрый запуск» (обычный режим «Сон» продолжает работать). На ноутбуках обычно лучше оставить гибернацию.",
                WhatBreaksEn = "Removes Hibernation & Fast Startup (regular Sleep still works). Usually better kept enabled on laptops.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Место на SSD",
                ImpactTagEn = "SSD Space",
                Risk = BoostRiskLevel.Moderate,
                LaptopSensitive = true,
                SourceTag = "BoosterX + LLC",
                CustomProbe = env => !env.IsHibernationEnabled,
                Operations = new[]
                {
                    new TweakOperation { Kind = BoostOperationKind.HibernationDisable }
                }
            },
            new()
            {
                Id = "disable-fast-startup",
                Group = BoostSectionGroup.SystemPower,
                IconKey = "power",
                SubGroupRu = "Электропитание и накопители",
                SubGroupEn = "Power & Storage",
                TitleRu = "Отключить Быстрый запуск (Fast Startup)",
                TitleEn = "Disable Fast Startup (Clean Shutdown)",
                DescriptionRu = "Отключает гибридное сохранение ядра при выключении — после каждого выключения Windows и драйверы стартуют с чистого листа без накопленных лагов.",
                DescriptionEn = "Disables hybrid kernel shutdown so drivers and Windows kernel start completely fresh after every power-off.",
                WhatBreaksRu = "Включение ПК станет дольше на 2–4 секунды (на NVMe SSD практически незаметно).",
                WhatBreaksEn = "Cold boot takes ~2–4 seconds longer (barely noticeable on NVMe SSDs).",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Стабильность",
                ImpactTagEn = "Stability",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX + LLC",
                Operations = new[]
                {
                    RegDword("HKLM", @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0, 1)
                }
            },
            new()
            {
                Id = "optimize-ssd-ntfs",
                Group = BoostSectionGroup.SystemPower,
                IconKey = "harddrive",
                SubGroupRu = "Электропитание и накопители",
                SubGroupEn = "Power & Storage",
                TitleRu = "Оптимизация SSD (TRIM + NTFS Last Access + 8.3)",
                TitleEn = "SSD Optimization (TRIM + NTFS Last Access + 8.3)",
                DescriptionRu = "Включает TRIM (disabledeletenotify=0), отключает постоянную перезапись метки последнего доступа к каждому файлу и генерацию устаревших DOS-имён 8.3.",
                DescriptionEn = "Ensures TRIM is active and disables NTFS last-access timestamp writes and legacy 8.3 DOS filename creation.",
                WhatBreaksRu = "Перестанет обновляться поле «Дата последнего доступа» у файлов (дата создания и изменения работают как обычно).",
                WhatBreaksEn = "File 'Last Accessed' timestamp stops updating (Created and Modified dates work normally).",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Ресурс SSD",
                ImpactTagEn = "SSD Health",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX + LLC",
                CustomProbe = _ =>
                {
                    var lastAccess = SystemInspector.ReadRegistryDWord("HKLM", @"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisableLastAccessUpdate");
                    var eightDotThree = SystemInspector.ReadRegistryDWord("HKLM", @"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisable8dot3NameCreation");
                    // Bit 0 == 1 means Last Access updates are disabled (both 0x80000001 User Managed & 0x80000003 System Managed)
                    return lastAccess.HasValue && (lastAccess.Value & 1) == 1 && eightDotThree == 1;
                },
                Operations = new[]
                {
                    new TweakOperation { Kind = BoostOperationKind.SsdTrimEnable },
                    RegDword("HKLM", @"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisableLastAccessUpdate", unchecked((int)0x80000001), unchecked((int)0x80000002)),
                    RegDword("HKLM", @"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisable8dot3NameCreation", 1, 2)
                }
            },

            // =========================================================================
            // BLOCK 4 — PRIVACY, TELEMETRY & BACKGROUND
            // =========================================================================
            new()
            {
                Id = "disable-telemetry",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "eye-off",
                SubGroupRu = "Приватность и телеметрия",
                SubGroupEn = "Privacy & Telemetry",
                TitleRu = "Телеметрия, диагностика и рекламный ID",
                TitleEn = "Disable Telemetry, Diagnostics & Ad ID",
                DescriptionRu = "Снижает сбор диагностических данных Microsoft до минимума, отключает рекламный ID, историю активности и службы телеметрии (DiagTrack / dmwappushservice).",
                DescriptionEn = "Reduces Microsoft diagnostic data to minimum, disables Advertising ID, Activity History, and telemetry services (DiagTrack).",
                WhatBreaksRu = "Участие в программе Windows Insider (для обычных пользователей не нужно).",
                WhatBreaksEn = "Windows Insider Preview enrollment (unnecessary for regular users).",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Приватность / Фон",
                ImpactTagEn = "Privacy / Idle",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX + LLC",
                Operations = new[]
                {
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", 0, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "MaxTelemetryAllowed", 0, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DisableOneSettingsDownloads", 1, null, revertDelete: true),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0, 1),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed", 0, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "AITEnable", 0, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\SQMClient\Windows", "CEIPEnable", 0, null, revertDelete: true),
                    Svc("DiagTrack", 4, 2),
                    Svc("dmwappushservice", 4, 3)
                }
            },
            new()
            {
                Id = "disable-wer",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "bug",
                SubGroupRu = "Приватность и телеметрия",
                SubGroupEn = "Privacy & Telemetry",
                TitleRu = "Отключить отчёты об ошибках (WER)",
                TitleEn = "Disable Windows Error Reporting (WER)",
                DescriptionRu = "Отключает фоновую службу сбора и отправки дампов вылетов приложений в Microsoft.",
                DescriptionEn = "Disables background crash dump collection and sending to Microsoft.",
                WhatBreaksRu = "Windows не будет предлагать «Поиск решения в интернете» при вылете программы.",
                WhatBreaksEn = "Windows won't prompt to search online for solutions when an app crashes.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Фон / Диск",
                ImpactTagEn = "Idle / Disk",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX + LLC",
                Operations = new[]
                {
                    RegDword("HKLM", @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled", 1, 0),
                    Svc("WerSvc", 4, 3)
                }
            },
            new()
            {
                Id = "disable-location",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "map-pin",
                SubGroupRu = "Приватность и телеметрия",
                SubGroupEn = "Privacy & Telemetry",
                TitleRu = "Отключить геолокацию Windows",
                TitleEn = "Disable Windows Location Tracking",
                DescriptionRu = "Запрещает системе и приложениям отслеживать ваше географическое положение через системные политики.",
                DescriptionEn = "Blocks OS and app location tracking using standard Windows privacy policies.",
                WhatBreaksRu = "Не будет автоопределения города в погоде/картах и функции «Найти моё устройство» (на ноутбуке).",
                WhatBreaksEn = "Auto-city detection in Weather/Maps and 'Find My Device' (on laptops) won't work.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Приватность",
                ImpactTagEn = "Privacy",
                Risk = BoostRiskLevel.Moderate,
                SourceTag = "BoosterX + LLC",
                Operations = new[]
                {
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors", "DisableLocation", 1, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors", "DisableWindowsLocationProvider", 1, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors", "DisableLocationScripting", 1, null, revertDelete: true),
                    RegString("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value", "Deny", "Allow"),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "ShowGlobalPrompts", 0, 1),
                    RegString("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value", "Deny", "Allow"),
                    Svc("lfsvc", 4, 3)
                }
            },
            new()
            {
                Id = "disable-cloud-sync",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "cloud-off",
                SubGroupRu = "Приватность и телеметрия",
                SubGroupEn = "Privacy & Telemetry",
                TitleRu = "Отключить облачную синхронизацию Microsoft",
                TitleEn = "Disable Microsoft Cloud Sync",
                DescriptionRu = "Отключает фоновую синхронизацию настроек, тем, буфера обмена между устройствами и Cross-Device Resume через официальные параметры Windows.",
                DescriptionEn = "Disables background settings sync, themes, cross-device clipboard, and Cross-Device Resume via official Windows settings.",
                WhatBreaksRu = "Темы, обои и буфер обмена перестанут синхронизироваться между несколькими ПК с одним Microsoft-аккаунтом.",
                WhatBreaksEn = "Themes, wallpapers, and clipboard won't sync across multiple PCs using the same Microsoft account.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Приватность / Фон",
                ImpactTagEn = "Privacy / Idle",
                Risk = BoostRiskLevel.Moderate,
                Operations = new[]
                {
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\SettingSync", "SyncPolicy", 5, null, revertDelete: true),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\SettingSync\Groups\Personalization", "Enabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\SettingSync\Groups\BrowserSettings", "Enabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\SettingSync\Groups\Credentials", "Enabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\SettingSync\Groups\Language", "Enabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\SettingSync\Groups\Accessibility", "Enabled", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\SettingSync\Groups\Windows", "Enabled", 0, 1),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\System", "AllowCrossDeviceClipboard", 0, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\Messaging", "AllowMessageSync", 0, null, revertDelete: true),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\CrossDeviceResume\Configuration", "IsResumeAllowed", 0, 1),
                    RegDword("HKLM", @"SOFTWARE\Microsoft\PolicyManager\default\Connectivity\DisableCrossDeviceResume", "value", 1, null, revertDelete: true)
                }
            },
            new()
            {
                Id = "disable-edge-background",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "globe",
                SubGroupRu = "Приватность и телеметрия",
                SubGroupEn = "Privacy & Telemetry",
                TitleRu = "Отключить фон и Startup Boost для Edge",
                TitleEn = "Disable Edge Background & Startup Boost",
                DescriptionRu = "Запрещает Microsoft Edge автозапускаться в фоне при входе в систему и продолжать висеть в памяти после закрытия окна.",
                DescriptionEn = "Prevents Microsoft Edge from pre-launching on boot or staying resident in memory after closing.",
                WhatBreaksRu = "Если вы пользуетесь Edge, первый запуск браузера станет на долю секунды медленнее.",
                WhatBreaksEn = "If you use Edge, its first cold launch will take a fraction of a second longer.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "ОЗУ / Фон",
                ImpactTagEn = "RAM / Idle",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX",
                Operations = new[]
                {
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0, null, revertDelete: true)
                }
            },
            new()
            {
                Id = "disable-bing-search",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "search",
                SubGroupRu = "Приватность и телеметрия",
                SubGroupEn = "Privacy & Telemetry",
                TitleRu = "Убрать веб-поиск Bing из меню «Пуск»",
                TitleEn = "Disable Bing Web Search in Start Menu",
                DescriptionRu = "Запрещает меню «Пуск» отправлять каждый ваш запрос в Bing — локальный поиск программ и файлов становится мгновенным.",
                DescriptionEn = "Stops Start menu from sending every keystroke to Bing so local file and app search responds instantly.",
                WhatBreaksRu = "В меню «Пуск» больше не будет результатов из интернета (только локальные приложения, файлы и настройки).",
                WhatBreaksEn = "Start menu will only show local apps, files, and settings (no web suggestions).",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Отклик / Приватность",
                ImpactTagEn = "Speed / Privacy",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX",
                Operations = new[]
                {
                    RegDword("HKCU", @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, null, revertDelete: true),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0, 1)
                }
            },
            new()
            {
                Id = "disable-telemetry-tasks",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "timer",
                SubGroupRu = "Приватность и телеметрия",
                SubGroupEn = "Privacy & Telemetry",
                TitleRu = "Отключить задачи телеметрии в Планировщике (CompatTelRunner / CEIP)",
                TitleEn = "Disable Telemetry Scheduled Tasks (CompatTelRunner / CEIP)",
                DescriptionRu = "Отключает тяжёлые фоновые задания Windows в Планировщике: Microsoft Compatibility Appraiser (CompatTelRunner), ProgramDataUpdater, Consolidator, UsbCeip, DiskDiagnosticDataCollector, Feedback Siuf и MapsUpdate.",
                DescriptionEn = "Disables heavy scheduled telemetry jobs: Microsoft Compatibility Appraiser (CompatTelRunner), ProgramDataUpdater, Consolidator, UsbCeip, DiskDiagnosticDataCollector, Feedback Siuf & MapsUpdate.",
                WhatBreaksRu = "Ничего — устраняет внезапные всплески нагрузки диска/ЦП от CompatTelRunner. Полностью обратимо в 1 клик.",
                WhatBreaksEn = "Nothing — stops sudden CompatTelRunner CPU/disk spikes. 100% reversible in 1 click.",
                Impact = BoostImpactLevel.High,
                ImpactTagRu = "Диск / ЦП / Фон",
                ImpactTagEn = "Disk / CPU / Idle",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX + LLC",
                CustomProbe = env => env.AreTelemetryTasksDisabled,
                Operations = new[]
                {
                    new TweakOperation
                    {
                        Kind = BoostOperationKind.ScheduledTasksDisable,
                        TaskPaths = new[]
                        {
                            @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser",
                            @"\Microsoft\Windows\Application Experience\ProgramDataUpdater",
                            @"\Microsoft\Windows\Application Experience\StartupAppTask",
                            @"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator",
                            @"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip",
                            @"\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector",
                            @"\Microsoft\Windows\Feedback\Siuf\DmClient",
                            @"\Microsoft\Windows\Feedback\Siuf\DmClientOnScenarioDownload",
                            @"\Microsoft\Windows\Maps\MapsToastTask",
                            @"\Microsoft\Windows\Maps\MapsUpdateTask",
                            @"\Microsoft\Windows\Autochk\Proxy"
                        }
                    }
                }
            },
            new()
            {
                Id = "disable-tailored-inking",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "keyboard",
                SubGroupRu = "Приватность и телеметрия",
                SubGroupEn = "Privacy & Telemetry",
                TitleRu = "Отключить персонализацию, запросы отзывов и сбор ввода",
                TitleEn = "Disable Tailored Experiences, Feedback & Typing Collection",
                DescriptionRu = "Запрещает Windows собирать статистику нажатий клавиш и рукописного ввода (Inking & Typing), отключает персонализированные рекомендации на базе диагностики и всплывающие окна «Оцените Windows».",
                DescriptionEn = "Stops Windows from collecting typing/inking data, disables diagnostic-based tailored experiences, and silences 'Rate Windows' feedback prompts.",
                WhatBreaksRu = "Не будет персонализированных подсказок ввода/рукописного текста от Microsoft.",
                WhatBreaksEn = "Microsoft personalized typing/inking suggestions will be disabled.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Приватность",
                ImpactTagEn = "Privacy",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX",
                Operations = new[]
                {
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0, 1),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableTailoredExperiencesWithDiagnosticData", 1, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DoNotShowFeedbackNotifications", 1, null, revertDelete: true),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", 0, null, revertDelete: true),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", 1, 0),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 1, 0),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts", 0, 1),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy", 0, 1)
                }
            },
            new()
            {
                Id = "disable-app-diagnostics",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "lock",
                SubGroupRu = "Приватность и телеметрия",
                SubGroupEn = "Privacy & Telemetry",
                TitleRu = "Запретить трекинг запусков и диагностику приложений",
                TitleEn = "Disable App Launch Tracking & App Diagnostics",
                DescriptionRu = "Отключает отслеживание запускаемых программ для меню «Пуск» (Start_TrackProgs=0) и запрещает Store-приложениям читать диагностическую информацию о других запущенных программах.",
                DescriptionEn = "Stops Windows from tracking app launches for Start suggestions (Start_TrackProgs=0) and blocks apps from reading diagnostics about your other running apps.",
                WhatBreaksRu = "В меню «Пуск» перестанет формироваться список «Часто используемые».",
                WhatBreaksEn = "Start menu will no longer generate a 'Most used' app list.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Приватность",
                ImpactTagEn = "Privacy",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX",
                Operations = new[]
                {
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackProgs", 0, 1),
                    RegString("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\appDiagnostics", "Value", "Deny", "Allow"),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsGetDiagnosticInfo", 2, null, revertDelete: true)
                }
            },
            new()
            {
                Id = "disable-maps-autoupdate",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "map-pin",
                SubGroupRu = "Приватность и телеметрия",
                SubGroupEn = "Privacy & Telemetry",
                TitleRu = "Отключить автообновление автономных карт (MapsBroker)",
                TitleEn = "Disable Offline Maps Auto-Update (MapsBroker)",
                DescriptionRu = "Отключает фоновую службу диспетчера скачанных карт (MapsBroker) и политику автообновления карт Windows в фоне.",
                DescriptionEn = "Disables the background Downloaded Maps Manager service (MapsBroker) and automatic background offline map downloads.",
                WhatBreaksRu = "Встроенное приложение «Карты Windows» не сможет само обновлять офлайн-карты в фоне (Google/Яндекс Карты в браузере работают без изменений).",
                WhatBreaksEn = "Built-in Windows Maps app won't auto-download offline map updates (web maps in browsers are unaffected).",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Фон / Трафик",
                ImpactTagEn = "Idle / Traffic",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX",
                Operations = new[]
                {
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\Maps", "AutoDownloadAndUpdateMapData", 0, null, revertDelete: true),
                    Svc("MapsBroker", 4, 2)
                }
            },
            new()
            {
                Id = "disable-nvidia-telemetry",
                Group = BoostSectionGroup.Telemetry,
                IconKey = "gpu",
                SubGroupRu = "Приватность и телеметрия",
                SubGroupEn = "Privacy & Telemetry",
                TitleRu = "Отключить телеметрию драйвера NVIDIA",
                TitleEn = "Disable NVIDIA Driver Telemetry",
                DescriptionRu = "Отключает фоновую службу NVIDIA Telemetry Container (NvTelemetryContainer) и задачи отчётности драйвера NVIDIA в Планировщике.",
                DescriptionEn = "Disables the background NVIDIA Telemetry Container service and NVIDIA crash/telemetry scheduled tasks.",
                WhatBreaksRu = "Драйвер видеокарты и игры работают без изменений; перестанет отправляться диагностика NVIDIA.",
                WhatBreaksEn = "GPU driver and games work normally; NVIDIA telemetry reporting stops.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Приватность / Фон",
                ImpactTagEn = "Privacy / Idle",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX",
                CustomProbe = env => env.IsNvidiaTelemetryDisabled,
                CapabilityCheck = env => env.HasNvidiaTelemetry
                    ? (true, string.Empty, string.Empty)
                    : (false, $"Служба телеметрии NVIDIA не найдена (обнаружена видеокарта: {env.GpuName})",
                              $"NVIDIA telemetry service not found (detected GPU: {env.GpuName})"),
                Operations = new[]
                {
                    Svc("NvTelemetryContainer", 4, 2),
                    new TweakOperation
                    {
                        Kind = BoostOperationKind.ScheduledTasksDisable,
                        TaskPaths = new[]
                        {
                            @"\NvTmRep_CrashReport1_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}",
                            @"\NvTmRep_CrashReport2_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}",
                            @"\NvTmRep_CrashReport3_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}",
                            @"\NvTmRep_CrashReport4_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}",
                            @"\NvTmMon_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}"
                        }
                    }
                }
            },
            new()
            {
                Id = "disable-uwp-background",
                Group = BoostSectionGroup.SystemPower,
                IconKey = "layers",
                SubGroupRu = "Фоновая активность",
                SubGroupEn = "Background Activity",
                TitleRu = "Ограничить фоновую работу UWP-приложений",
                TitleEn = "Restrict Background UWP Store Apps",
                DescriptionRu = "Запрещает приложениям из Microsoft Store работать в фоне, пока вы их не откроете вручную.",
                DescriptionEn = "Prevents Microsoft Store UWP apps from running in the background until opened manually.",
                WhatBreaksRu = "Уведомления от приложений из Microsoft Store (Почта, Будильник) будут приходить только при их открытии. Обычные .exe программы не затрагиваются.",
                WhatBreaksEn = "Notifications from Microsoft Store apps (Mail, Alarms) only arrive while open. Regular .exe desktop apps are unaffected.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "ОЗУ / ЦП",
                ImpactTagEn = "RAM / CPU",
                Risk = BoostRiskLevel.Moderate,
                Operations = new[]
                {
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1, 0),
                    RegDword("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 0, 1)
                }
            },

            // =========================================================================
            // BLOCK 5 — WINDOWS UPDATES, DRIVERS & DEFENDER (SAFE & AV-CLEAN!)
            // =========================================================================
            new()
            {
                Id = "disable-wu-drivers",
                Group = BoostSectionGroup.SystemPower,
                IconKey = "refresh-cw",
                SubGroupRu = "Обновления и драйверы",
                SubGroupEn = "Updates & Drivers",
                TitleRu = "Запретить автоподмену драйверов через Windows Update",
                TitleEn = "Block Driver Overwrites via Windows Update",
                DescriptionRu = "Официальные политики запрещают Центру обновлений втихую перезатирать ваши свежие драйверы видеокарты и чипсета старыми версиями и скачивать метаданные устройств из сети.",
                DescriptionEn = "Official policies stop Windows Update from silently overwriting your GPU and chipset drivers or downloading device metadata automatically.",
                WhatBreaksRu = "При подключении нового специфического оборудования драйвер может понадобиться скачать вручную с сайта производителя.",
                WhatBreaksEn = "New specialized hardware may require manually installing its driver from the manufacturer's website.",
                Impact = BoostImpactLevel.High,
                ImpactTagRu = "Стабильность GPU",
                ImpactTagEn = "GPU Stability",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                Operations = new[]
                {
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "ExcludeWUDriversInQualityUpdate", 1, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\DriverSearching", "DontSearchWindowsUpdate", 1, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\DriverSearching", "DriverUpdateWizardWuSearchEnabled", 0, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\DriverSearching", "DontPromptForWindowsUpdate", 1, null, revertDelete: true),
                    RegDword("HKCU", @"SOFTWARE\Policies\Microsoft\Windows\DriverSearching", "DontPromptForWindowsUpdate", 1, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\DriverSearching", "SearchOrderConfig", 0, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\Device Metadata", "PreventDeviceMetadataFromNetwork", 1, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Device Metadata", "PreventDeviceMetadataFromNetwork", 1, null, revertDelete: true)
                }
            },
            new()
            {
                Id = "pause-windows-updates",
                Group = BoostSectionGroup.SystemPower,
                IconKey = "pause-circle",
                SubGroupRu = "Обновления и драйверы",
                SubGroupEn = "Updates & Drivers",
                TitleRu = "Безопасная пауза автообновлений Windows",
                TitleEn = "Safe Pause for Automatic Windows Updates",
                DescriptionRu = "Переводит Центр обновлений в ручной режим уведомлений (AUOptions=2) и ставит официальную паузу без повреждения системных служб — полностью совместимо со следующими версиями Windows.",
                DescriptionEn = "Switches Windows Update to notify-only (AUOptions=2) with an official update pause without breaking system services — fully compatible with future Windows releases.",
                WhatBreaksRu = "Windows перестанет сама скачивать патчи и внезапно перезагружать ПК. Когда понадобится обновиться до новой версии ОС — просто снимите этот тумблер.",
                WhatBreaksEn = "Windows won't auto-download patches or force restarts. Whenever you want to upgrade Windows later, simply toggle this off.",
                Impact = BoostImpactLevel.High,
                ImpactTagRu = "Комфорт / Фон",
                ImpactTagEn = "No Forced Reboots",
                Risk = BoostRiskLevel.Moderate,
                CustomProbe = env => env.IsWindowsUpdatePaused,
                CapabilityCheck = env => env.PresentServices.Count == 0 || env.PresentServices.Contains("wuauserv")
                    ? (true, string.Empty, string.Empty)
                    : (false, "Служба Windows Update (wuauserv) отсутствует в этой системе", "Windows Update service (wuauserv) is missing on this system"),
                Operations = new[]
                {
                    new TweakOperation { Kind = BoostOperationKind.WindowsUpdatePause },
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "AUOptions", 2, null, revertDelete: true),
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", 1, null, revertDelete: true)
                }
            },
            new()
            {
                Id = "disable-store-autoupdates",
                Group = BoostSectionGroup.SystemPower,
                IconKey = "download",
                SubGroupRu = "Обновления и драйверы",
                SubGroupEn = "Updates & Drivers",
                TitleRu = "Отключить автообновления Microsoft Store",
                TitleEn = "Disable Microsoft Store Auto-Updates",
                DescriptionRu = "Запрещает Microsoft Store внезапно выкачивать гигабайты обновлений в фоне во время онлайн-игры.",
                DescriptionEn = "Stops Microsoft Store from silently downloading large app updates while you're gaming.",
                WhatBreaksRu = "Приложения из Store придётся обновлять вручную кнопкой «Получить обновления» внутри Store.",
                WhatBreaksEn = "Store apps will need manual updates via 'Get updates' inside Microsoft Store.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Сеть / Пинг",
                ImpactTagEn = "Network / Ping",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX + LLC",
                Operations = new[]
                {
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\WindowsStore", "AutoDownload", 2, null, revertDelete: true)
                }
            },
            new()
            {
                Id = "disable-delivery-opt",
                Group = BoostSectionGroup.SystemPower,
                IconKey = "share",
                SubGroupRu = "Обновления и драйверы",
                SubGroupEn = "Updates & Drivers",
                TitleRu = "Отключить P2P-раздачу обновлений (Delivery Optimization)",
                TitleEn = "Disable Delivery Optimization P2P Uploads",
                DescriptionRu = "Запрещает Windows использовать ваш интернет-канал для фоновой раздачи обновлений другим ПК (DODownloadMode=0).",
                DescriptionEn = "Stops Windows from uploading update chunks peer-to-peer using your bandwidth (DODownloadMode=0).",
                WhatBreaksRu = "Ничего.",
                WhatBreaksEn = "Nothing.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Сеть / Пинг",
                ImpactTagEn = "Network / Ping",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "BoosterX",
                Operations = new[]
                {
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0, null, revertDelete: true)
                }
            },
            new()
            {
                Id = "defender-quiet-mode",
                Group = BoostSectionGroup.Defender,
                IconKey = "shield",
                SubGroupRu = "Windows Defender",
                SubGroupEn = "Windows Defender",
                TitleRu = "Тихий режим Windows Defender (лимит 15% CPU)",
                TitleEn = "Quiet Windows Defender (15% CPU Cap)",
                DescriptionRu = "Через официальный Set-MpPreference ограничивает фоновое сканирование до 15% ЦП, отключает догоняющие сканы и облачную телеметрию MAPS. Не выключает защиту и имеет 0 детектов антивируса!",
                DescriptionEn = "Uses official Set-MpPreference to cap background scan CPU at 15%, disable catchup scans, and stop MAPS cloud telemetry. Zero AV false positives!",
                WhatBreaksRu = "Плановые фоновые сканирования будут идти тише и медленнее (защита в реальном времени остаётся активной).",
                WhatBreaksEn = "Scheduled background scans run slower and quieter (real-time protection stays active).",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "ЦП / Микрофризы",
                ImpactTagEn = "CPU / Stutters",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "Boost",
                CustomProbe = env => env.IsDefenderQuietApplied,
                CapabilityCheck = env => env.IsDefenderServicePresent
                    ? (true, string.Empty, string.Empty)
                    : (false, "Служба Windows Defender отключена или отсутствует в этой сборке Windows", "Windows Defender service is disabled or not present on this PC"),
                Operations = new[]
                {
                    new TweakOperation { Kind = BoostOperationKind.DefenderQuietTuning }
                }
            },

            // =========================================================================
            // BLOCK 6 & 7 — SERVICES, FTH & NETWORK
            // =========================================================================
            new()
            {
                Id = "disable-fth",
                Group = BoostSectionGroup.ServicesNetwork,
                IconKey = "wrench",
                SubGroupRu = "Службы и стабильность",
                SubGroupEn = "Services & Stability",
                TitleRu = "Отключить Fault Tolerant Heap (FTH)",
                TitleEn = "Disable Fault Tolerant Heap (FTH)",
                DescriptionRu = "Отключает скрытый механизм Windows (FTH=0, только x64), который после 2–3 вылетов навсегда добавляет игру в чёрный список и замедляет её работу с памятью, вызывая тяжёлые статтеры.",
                DescriptionEn = "Disables Windows Fault Tolerant Heap (x64 only), which silently throttles apps/games after crashes causing severe persistent stutters.",
                WhatBreaksRu = "Старые программы с багами работы с памятью будут закрываться с ошибкой вместо тихого замедления в 2 раза.",
                WhatBreaksEn = "Buggy legacy apps with memory errors may crash directly instead of silently running at half speed.",
                Impact = BoostImpactLevel.High,
                ImpactTagRu = "Статтеры / FPS",
                ImpactTagEn = "Stutters / FPS",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SkipOnArm64 = true,
                RequiresReboot = true,
                SourceTag = "LLC",
                Operations = new[]
                {
                    RegDword("HKLM", @"SOFTWARE\Microsoft\FTH", "Enabled", 0, 1)
                }
            },
            new()
            {
                Id = "disable-sysmain",
                Group = BoostSectionGroup.ServicesNetwork,
                IconKey = "database",
                SubGroupRu = "Службы и стабильность",
                SubGroupEn = "Services & Stability",
                TitleRu = "Отключить SysMain (Superfetch)",
                TitleEn = "Disable SysMain (Superfetch)",
                DescriptionRu = "Останавливает службу фонового предкеширования файлов в ОЗУ. Снижает лишнюю активность диска на SSD и спасает слабые HDD от 100% загрузки.",
                DescriptionEn = "Stops background file pre-caching into RAM. Reduces unnecessary disk activity on SSDs and fixes 100% disk spikes on HDDs.",
                WhatBreaksRu = "Редко используемые крупные программы могут запускаться на ~0.5 сек дольше (особенно на HDD).",
                WhatBreaksEn = "Infrequently used heavy apps may launch ~0.5s slower (mainly on HDDs).",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Диск / ОЗУ",
                ImpactTagEn = "Disk / RAM",
                Risk = BoostRiskLevel.Moderate,
                SourceTag = "BoosterX",
                Operations = new[]
                {
                    Svc("SysMain", 4, 2)
                }
            },
            new()
            {
                Id = "disable-search-indexing",
                Group = BoostSectionGroup.ServicesNetwork,
                IconKey = "search",
                SubGroupRu = "Службы и стабильность",
                SubGroupEn = "Services & Stability",
                TitleRu = "Отключить индексирование поиска (WSearch)",
                TitleEn = "Disable Windows Search Indexing (WSearch)",
                DescriptionRu = "Останавливает службу постоянного фонового сканирования диска для поискового индекса.",
                DescriptionEn = "Stops constant background disk crawling for Windows Search indexing.",
                WhatBreaksRu = "Поиск файлов внутри Проводника и поиск писем в классическом Outlook станет заметно медленнее.",
                WhatBreaksEn = "File search inside File Explorer and classic Outlook email search will become slower.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Диск / ЦП",
                ImpactTagEn = "Disk / CPU",
                Risk = BoostRiskLevel.Moderate,
                SourceTag = "BoosterX + LLC",
                Operations = new[]
                {
                    Svc("WSearch", 4, 2)
                }
            },
            new()
            {
                Id = "disable-print-spooler",
                Group = BoostSectionGroup.ServicesNetwork,
                IconKey = "printer",
                SubGroupRu = "Службы и стабильность",
                SubGroupEn = "Services & Stability",
                TitleRu = "Отключить службу печати (Print Spooler)",
                TitleEn = "Disable Print Spooler Service",
                DescriptionRu = "Отключает фоновый диспетчер печати (рекомендуется, только если у вас нет принтера и вы не пользуетесь «Печать в PDF»).",
                DescriptionEn = "Disables background Print Spooler service (only recommended if you don't use printers or Print to PDF).",
                WhatBreaksRu = "Перестанет работать печать на физические принтеры и системный «Microsoft Print to PDF».",
                WhatBreaksEn = "Physical printing and 'Microsoft Print to PDF' stop working until re-enabled.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "ОЗУ / Безопасность",
                ImpactTagEn = "RAM / Security",
                Risk = BoostRiskLevel.Moderate,
                SourceTag = "BoosterX",
                Operations = new[]
                {
                    Svc("Spooler", 4, 2)
                }
            },
            new()
            {
                Id = "disable-shell-autorun",
                Group = BoostSectionGroup.ServicesNetwork,
                IconKey = "disc",
                SubGroupRu = "Службы и стабильность",
                SubGroupEn = "Services & Stability",
                TitleRu = "Отключить автозапуск съёмных носителей",
                TitleEn = "Disable Removable Media AutoPlay Service",
                DescriptionRu = "Отключает службу ShellHWDetection, убирая всплывающие окна автозапуска при подключении флешек и дисков.",
                DescriptionEn = "Disables ShellHWDetection to prevent AutoPlay popups when plugging in USB drives.",
                WhatBreaksRu = "При подключении флешки не появится всплывающее окно «Выберите действие» (сама флешка в Проводнике работает как обычно).",
                WhatBreaksEn = "AutoPlay prompt won't appear when inserting USB drives (drives still open normally in Explorer).",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Безопасность / Фон",
                ImpactTagEn = "Security / Idle",
                Risk = BoostRiskLevel.Moderate,
                SourceTag = "LLC",
                Operations = new[]
                {
                    Svc("ShellHWDetection", 4, 2)
                }
            },
            new()
            {
                Id = "network-disable-powersaving",
                Group = BoostSectionGroup.ServicesNetwork,
                IconKey = "wifi",
                SubGroupRu = "Сеть (без плацебо)",
                SubGroupEn = "Network (No Placebo)",
                TitleRu = "Отключить энергосбережение сетевой карты",
                TitleEn = "Disable Network Adapter Power Saving (EEE)",
                DescriptionRu = "Через официальный Set-NetAdapterAdvancedProperty отключает только энергосбережение адаптера (EEE, Green Ethernet, Selective Suspend) — убирает скачки пинга и микро-обрывы, не трогая RSS/LSO/MTU.",
                DescriptionEn = "Uses official Set-NetAdapterAdvancedProperty to turn off EEE / Green Ethernet / Selective Suspend — prevents ping spikes without breaking RSS/LSO throughput.",
                WhatBreaksRu = "Во время применения интернет пропадёт на 2–3 секунды. На ноутбуке чуть выше расход Wi-Fi от батареи.",
                WhatBreaksEn = "Network briefly reconnects for 2–3 seconds during apply. Slightly higher Wi-Fi battery use on laptops.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Стабильность пинга",
                ImpactTagEn = "Ping Stability",
                Risk = BoostRiskLevel.Moderate,
                LaptopSensitive = true,
                SourceTag = "BoosterX + LLC (чистая)",
                CustomProbe = env => env.IsNicPowerSavingDisabled,
                CapabilityCheck = env => env.HasPhysicalNicPowerSavingProps
                    ? (true, string.Empty, string.Empty)
                    : (false, "Нет физического сетевого адаптера с параметрами энергосбережения", "No physical network adapter with power-saving properties found"),
                Operations = new[]
                {
                    new TweakOperation { Kind = BoostOperationKind.NetworkAdapterDisablePowerSaving }
                }
            },
            new()
            {
                Id = "network-harden-legacy",
                Group = BoostSectionGroup.ServicesNetwork,
                IconKey = "lock",
                SubGroupRu = "Сеть (без плацебо)",
                SubGroupEn = "Network (No Placebo)",
                TitleRu = "Отключить устаревшие дырявые протоколы (SMBv1 / LLMNR / WPAD / WDigest)",
                TitleEn = "Disable Legacy Insecure Protocols (SMBv1 / LLMNR / WPAD / WDigest)",
                DescriptionRu = "Закрывает древние ненужные домашнему ПК векторы атак: SMBv1, LLMNR, автопоиск прокси WPAD и хранение паролей WDigest в открытом виде.",
                DescriptionEn = "Closes outdated attack vectors unneeded at home: SMBv1, LLMNR, WPAD auto-proxy, and plaintext WDigest credential caching.",
                WhatBreaksRu = "Доступ к очень старым роутерам/NAS 2005–2010 годов, работающим только по древнему SMBv1.",
                WhatBreaksEn = "File sharing with very old 2005–2010 NAS/routers that only support legacy SMBv1.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Безопасность",
                ImpactTagEn = "Security",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                SourceTag = "LLC (чистая часть)",
                Operations = new[]
                {
                    new TweakOperation { Kind = BoostOperationKind.NetworkSecurityHarden },
                    RegDword("HKLM", @"SOFTWARE\Policies\Microsoft\Windows NT\DNSClient", "EnableMulticast", 0, null, revertDelete: true),
                    RegDword("HKLM", @"SYSTEM\CurrentControlSet\Control\SecurityProviders\WDigest", "UseLogonCredential", 0, 0),
                    RegDword("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Internet Settings\Wpad", "WpadOverride", 1, null, revertDelete: true)
                }
            },
            new()
            {
                Id = "disable-remote-assistance",
                Group = BoostSectionGroup.ServicesNetwork,
                IconKey = "shield",
                SubGroupRu = "Сеть и безопасность",
                SubGroupEn = "Network & Security",
                TitleRu = "Отключить Удалённого помощника (Remote Assistance)",
                TitleEn = "Disable Windows Remote Assistance",
                DescriptionRu = "Запрещает входящие подключения через встроенную функцию «Удалённый помощник Windows» (fAllowToGetHelp=0), закрывая лишнюю поверхность удалённого доступа.",
                DescriptionEn = "Blocks incoming Windows Remote Assistance sessions (fAllowToGetHelp=0) to reduce unnecessary remote access surface.",
                WhatBreaksRu = "Встроенная функция Windows «Пригласить помощника» перестанет принимать подключения (TeamViewer / AnyDesk / RustDesk работают как обычно).",
                WhatBreaksEn = "Built-in Windows Remote Assistance won't accept invites (TeamViewer / AnyDesk / RustDesk are unaffected).",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Безопасность",
                ImpactTagEn = "Security",
                Risk = BoostRiskLevel.Safe,
                InSafePreset = true,
                Operations = new[]
                {
                    RegDword("HKLM", @"SYSTEM\CurrentControlSet\Control\Remote Assistance", "fAllowToGetHelp", 0, 1)
                }
            },

            // =========================================================================
            // BLOCK 9 — EXPERT 🔴 (BEHIND WARNING & OFF BY DEFAULT)
            // =========================================================================
            new()
            {
                Id = "expert-disable-vbs",
                Group = BoostSectionGroup.Expert,
                IconKey = "shield-alert",
                SubGroupRu = "Экспертный блок (с риском)",
                SubGroupEn = "Expert Tweaks (Use With Caution)",
                TitleRu = "Отключить VBS и Изоляцию ядра (HVCI)",
                TitleEn = "Disable VBS & Core Isolation (HVCI)",
                DescriptionRu = "Отключает виртуализацию защиты ядра Windows (EnableVirtualizationBasedSecurity=0 / HVCI=0) — может дать +5–15% CPU FPS в играх с упором в процессор.",
                DescriptionEn = "Disables Virtualization-Based Security & Memory Integrity — can yield +5–15% CPU-bound gaming FPS.",
                WhatBreaksRu = "СНИЖАЕТ защиту ядра ОС! Строгие античиты (Valorant Vanguard на Win11, FACEIT AC) могут ПОТРЕБОВАТЬ включённый HVCI для запуска! Требуется перезагрузка.",
                WhatBreaksEn = "LOWERS kernel security! Strict anti-cheats (Valorant Vanguard on Win11, FACEIT AC) may REQUIRE HVCI enabled to launch! Requires reboot.",
                Impact = BoostImpactLevel.High,
                ImpactTagRu = "+5–15% CPU FPS",
                ImpactTagEn = "+5–15% CPU FPS",
                Risk = BoostRiskLevel.Expert,
                RequiresReboot = true,
                SourceTag = "BoosterX + LLC",
                CustomProbe = env => !env.IsVbsEnabled,
                Operations = new[]
                {
                    RegDword("HKLM", @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", 0, 1),
                    RegDword("HKLM", @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0, 1)
                }
            },
            new()
            {
                Id = "expert-gpu-msi-mode",
                Group = BoostSectionGroup.Expert,
                IconKey = "gpu",
                SubGroupRu = "Экспертный блок (с риском)",
                SubGroupEn = "Expert Tweaks (Use With Caution)",
                TitleRu = "Включить MSI Mode (ТОЛЬКО для видеокарты)",
                TitleEn = "Enable MSI Mode (GPU Only)",
                DescriptionRu = "Переводит прерывания основной видеокарты на Message Signaled Interrupts (снижает DPC Latency). Audio/USB/SATA намеренно не трогаются ради стабильности.",
                DescriptionEn = "Switches primary GPU interrupts to Message Signaled Interrupts (lowers DPC Latency). Audio/USB/SATA are intentionally left untouched.",
                WhatBreaksRu = "На ~95% современных карт уже включён. На редких старых материнских платах возможна нестабильность видеодрайвера. Требуется перезагрузка.",
                WhatBreaksEn = "Already active on ~95% of modern GPUs. Rare older motherboards may show display driver instability. Requires reboot.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "DPC Latency",
                ImpactTagEn = "DPC Latency",
                Risk = BoostRiskLevel.Expert,
                RequiresReboot = true,
                SourceTag = "BoosterX + LLC",
                CustomProbe = env => env.IsGpuMsiEnabled,
                CapabilityCheck = env => !string.IsNullOrWhiteSpace(env.PrimaryGpuPciRegistrySubKey) && env.HasGpuMsiCapability
                    ? (true, string.Empty, string.Empty)
                    : (false, "Основная видеокарта PCI с поддержкой MSI не обнаружена", "No PCI GPU supporting MSI Mode was detected"),
                Operations = new[]
                {
                    new TweakOperation { Kind = BoostOperationKind.GpuMsiModeEnable }
                }
            },
            new()
            {
                Id = "expert-disable-mpo",
                Group = BoostSectionGroup.Expert,
                IconKey = "monitor",
                SubGroupRu = "Экспертный блок (с риском)",
                SubGroupEn = "Expert Tweaks (Use With Caution)",
                TitleRu = "Отключить Multi-Plane Overlay (MPO)",
                TitleEn = "Disable Multi-Plane Overlay (MPO)",
                DescriptionRu = "Задаёт Dwm\\OverlayTestMode=5. Помогает устранить чёрные экраны, мерцания в браузере и микрофризы при Alt+Tab на проблемных драйверах NVIDIA/AMD.",
                DescriptionEn = "Sets Dwm\\OverlayTestMode=5 to fix flickering, black screens, and Alt+Tab stutters on affected NVIDIA/AMD drivers.",
                WhatBreaksRu = "В новых сборках Windows 11 может слегка увеличить задержку вывода в оконном/безрамочном режиме. Включайте, только если реально есть мерцания или статтеры.",
                WhatBreaksEn = "On modern Windows 11 builds it may slightly increase borderless windowed latency. Enable only if experiencing flicker or stutters.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Фикс мерцаний",
                ImpactTagEn = "Flicker Fix",
                Risk = BoostRiskLevel.Expert,
                RequiresReboot = true,
                SourceTag = "LLC",
                Operations = new[]
                {
                    RegDword("HKLM", @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5, null, revertDelete: true)
                }
            },
            new()
            {
                Id = "expert-uac-no-dim",
                Group = BoostSectionGroup.Expert,
                IconKey = "alert",
                SubGroupRu = "Экспертный блок (с риском)",
                SubGroupEn = "Expert Tweaks (Use With Caution)",
                TitleRu = "UAC без затемнения экрана (Secure Desktop Off)",
                TitleEn = "UAC Without Screen Dimming (No Secure Desktop)",
                DescriptionRu = "Оставляет сам контроль учётных записей (UAC) включённым, но убирает раздражающее мигание монитора при запросе прав администратора (PromptOnSecureDesktop=0).",
                DescriptionEn = "Keeps UAC protection active while disabling the jarring screen dimming/switching on elevation prompts.",
                WhatBreaksRu = "Немного снижает изоляцию самого окна UAC от теоретического поддельного клика вредоносным софтом, но подтверждение администратора сохраняется.",
                WhatBreaksEn = "Slightly lowers UAC prompt isolation against simulated clicks from malware, while keeping admin prompts intact.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Комфорт",
                ImpactTagEn = "Comfort",
                Risk = BoostRiskLevel.Expert,
                SourceTag = "LLC",
                Operations = new[]
                {
                    RegDword("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "PromptOnSecureDesktop", 0, 1)
                }
            },

            // =====================================================================
            // SECTION: INTERFACE & PERSONALIZATION (Taskbar, Start, Explorer, Desktop)
            // =====================================================================
            new()
            {
                Id = "ui-taskbar-align-left",
                Group = BoostSectionGroup.Interface,
                IconKey = "layout",
                SubGroupRu = "Панель задач",
                SubGroupEn = "Taskbar",
                TitleRu = "Выравнивание панели задач по левому краю",
                TitleEn = "Align Taskbar Icons to the Left",
                DescriptionRu = "Смещает кнопку «Пуск» и значки панели задач Windows 11 в привычный левый угол экрана вместо выравнивания по центру.",
                DescriptionEn = "Moves the Start button and taskbar icons to the classic left edge instead of centered.",
                WhatBreaksRu = "Ничего — чисто визуальное положение значков на панели задач.",
                WhatBreaksEn = "Nothing — pure visual taskbar alignment.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Панель задач",
                ImpactTagEn = "Taskbar",
                Risk = BoostRiskLevel.Safe,
                MinBuild = 22000,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAl", 0, 1)
                }
            },
            new()
            {
                Id = "ui-taskbar-hide-search",
                Group = BoostSectionGroup.Interface,
                IconKey = "layout",
                SubGroupRu = "Панель задач",
                SubGroupEn = "Taskbar",
                TitleRu = "Скрыть кнопку Поиска на панели задач",
                TitleEn = "Hide Search Box / Button on Taskbar",
                DescriptionRu = "Убирает поле или значок Поиска с панели задач, освобождая место для закреплённых программ. Сам поиск по-прежнему мгновенно открывается по Win+S или при вводе в «Пуске».",
                DescriptionEn = "Removes the Search bar/icon from the taskbar while keeping Win+S and typing in Start fully working.",
                WhatBreaksRu = "Исчезнет отдельная кнопка поиска на панели задач (горячая клавиша Win+S продолжает работать).",
                WhatBreaksEn = "Removes the dedicated search button on the taskbar (Win+S still works).",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Панель задач",
                ImpactTagEn = "Taskbar",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode", 0, 1)
                }
            },
            new()
            {
                Id = "ui-taskbar-hide-taskview",
                Group = BoostSectionGroup.Interface,
                IconKey = "layout",
                SubGroupRu = "Панель задач",
                SubGroupEn = "Taskbar",
                TitleRu = "Скрыть кнопку «Представление задач»",
                TitleEn = "Hide Task View Button on Taskbar",
                DescriptionRu = "Убирает иконку виртуальных рабочих столов с панели задач. Переключение по Win+Tab продолжает работать в штатном режиме.",
                DescriptionEn = "Hides the Task View icon from the taskbar. Win+Tab shortcut remains fully functional.",
                WhatBreaksRu = "Исчезнет иконка «Представление задач» на панели задач (доступно по Win+Tab).",
                WhatBreaksEn = "Hides the Task View icon on the taskbar (still accessible via Win+Tab).",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Панель задач",
                ImpactTagEn = "Taskbar",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowTaskViewButton", 0, 1)
                }
            },
            new()
            {
                Id = "ui-taskbar-clock-seconds",
                Group = BoostSectionGroup.Interface,
                IconKey = "clock",
                SubGroupRu = "Панель задач",
                SubGroupEn = "Taskbar",
                TitleRu = "Показывать секунды в часах на панели задач",
                TitleEn = "Show Seconds in System Tray Clock",
                DescriptionRu = "Включает отображение секунд в системных часах в правом нижнем углу экрана.",
                DescriptionEn = "Displays seconds in the taskbar clock in the bottom-right corner.",
                WhatBreaksRu = "Ничего (на ноутбуках может незначительно увеличить частоту пробуждения отрисовки трея).",
                WhatBreaksEn = "Nothing (negligible wake frequency increase on laptops).",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Панель задач",
                ImpactTagEn = "Taskbar",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSecondsInSystemClock", 1, 0)
                }
            },
            new()
            {
                Id = "ui-taskbar-end-task",
                Group = BoostSectionGroup.Interface,
                IconKey = "zap",
                SubGroupRu = "Панель задач",
                SubGroupEn = "Taskbar",
                TitleRu = "Кнопка «Завершить задачу» по ПКМ на панели задач",
                TitleEn = "Add 'End Task' to Taskbar Right-Click Menu",
                DescriptionRu = "Добавляет пункт «Завершить задачу» прямо в контекстное меню любой программы на панели задач — позволяет принудительно закрыть зависшее приложение без открытия Диспетчера задач.",
                DescriptionEn = "Adds an 'End task' option when right-clicking apps on the taskbar to kill frozen apps without opening Task Manager.",
                WhatBreaksRu = "Ничего — официальная встроенная функция Windows 11.",
                WhatBreaksEn = "Nothing — official built-in Windows 11 developer option.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Удобство",
                ImpactTagEn = "Usability",
                Risk = BoostRiskLevel.Safe,
                MinBuild = 22621,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarDeveloperSettings", "TaskbarEndTask", 1, 0)
                }
            },
            new()
            {
                Id = "ui-taskbar-never-combine",
                Group = BoostSectionGroup.Interface,
                IconKey = "layout",
                SubGroupRu = "Панель задач",
                SubGroupEn = "Taskbar",
                TitleRu = "Не объединять кнопки окон на панели задач",
                TitleEn = "Never Combine Taskbar Buttons (Show Labels)",
                DescriptionRu = "Отображает каждое открытое окно отдельной кнопкой с текстовым заголовком вместо группировки под одной иконкой.",
                DescriptionEn = "Shows each open window as a separate taskbar button with its title label instead of grouping icons.",
                WhatBreaksRu = "При большом количестве открытых окон панель задач заполняется быстрее.",
                WhatBreaksEn = "Taskbar fills up faster when many windows are open.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Панель задач",
                ImpactTagEn = "Taskbar",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarGlomLevel", 2, 0)
                }
            },
            new()
            {
                Id = "ui-start-more-pins",
                Group = BoostSectionGroup.Interface,
                IconKey = "menu",
                SubGroupRu = "Меню Пуск",
                SubGroupEn = "Start Menu",
                TitleRu = "Режим «Больше закреплений» в меню «Пуск»",
                TitleEn = "Start Menu Layout: More Pins",
                DescriptionRu = "Увеличивает область закреплённых приложений в меню «Пуск» Windows 11 и сжимает блок рекомендаций.",
                DescriptionEn = "Expands the pinned apps area in Windows 11 Start Menu and shrinks the recommendations area.",
                WhatBreaksRu = "Ничего — штатный режим компоновки меню «Пуск».",
                WhatBreaksEn = "Nothing — standard Windows 11 Start layout option.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Меню Пуск",
                ImpactTagEn = "Start Menu",
                Risk = BoostRiskLevel.Safe,
                MinBuild = 22000,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_Layout", 1, 0)
                }
            },
            new()
            {
                Id = "ui-start-hide-recent",
                Group = BoostSectionGroup.Interface,
                IconKey = "menu",
                SubGroupRu = "Меню Пуск",
                SubGroupEn = "Start Menu",
                TitleRu = "Скрыть недавние файлы и рекомендации в «Пуске»",
                TitleEn = "Hide Recent Files & Recommendations in Start",
                DescriptionRu = "Отключает отображение недавно открытых документов, списков переходов и рекламных рекомендаций в меню «Пуск».",
                DescriptionEn = "Disables recently opened documents, jump list history, and recommendations in the Start Menu.",
                WhatBreaksRu = "В меню «Пуск» перестанут появляться недавно открытые файлы и часто запускаемые программы.",
                WhatBreaksEn = "Recently opened files and frequent apps will no longer appear in Start.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Меню Пуск",
                ImpactTagEn = "Start Menu",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackDocs", 0, 1),
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackProgs", 0, 1),
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations", 0, 1)
                }
            },
            new()
            {
                Id = "ui-start-hide-account-tips",
                Group = BoostSectionGroup.Interface,
                IconKey = "bell-off",
                SubGroupRu = "Меню Пуск",
                SubGroupEn = "Start Menu",
                TitleRu = "Убрать бейджи и уведомления аккаунта в «Пуске»",
                TitleEn = "Hide Account Badges & Tips in Start Menu",
                DescriptionRu = "Убирает навязчивые точки-напоминания «Войдите в Microsoft / включите OneDrive» на иконке профиля в меню «Пуск».",
                DescriptionEn = "Removes account nag badges ('Sign in to Microsoft / Back up with OneDrive') on the Start profile icon.",
                WhatBreaksRu = "Ничего.",
                WhatBreaksEn = "Nothing.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Меню Пуск",
                ImpactTagEn = "Start Menu",
                Risk = BoostRiskLevel.Safe,
                MinBuild = 22000,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_AccountNotifications", 0, 1),
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled", 0, 1)
                }
            },
            new()
            {
                Id = "ui-start-search-highlights",
                Group = BoostSectionGroup.Interface,
                IconKey = "menu",
                SubGroupRu = "Меню Пуск",
                SubGroupEn = "Start Menu",
                TitleRu = "Отключить «Главное в поиске» (картинки и тренды)",
                TitleEn = "Disable Search Highlights (Daily Images & Trends)",
                DescriptionRu = "Убирает ежедневные иллюстрации, новости и тренды из панели поиска Windows, делая окно поиска чистым и быстрым.",
                DescriptionEn = "Removes daily illustrations, news cards, and trends from the Windows Search flyout.",
                WhatBreaksRu = "Ничего — локальный поиск файлов и приложений продолжает работать.",
                WhatBreaksEn = "Nothing — local file and app search works normally.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Меню Пуск",
                ImpactTagEn = "Start Menu",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\SearchSettings", "IsDynamicSearchBoxEnabled", 0, 1)
                }
            },
            new()
            {
                Id = "ui-explorer-file-extensions",
                Group = BoostSectionGroup.Interface,
                IconKey = "folder",
                SubGroupRu = "Проводник",
                SubGroupEn = "File Explorer",
                TitleRu = "Показывать расширения имён файлов",
                TitleEn = "Show File Name Extensions",
                DescriptionRu = "Показывает полные расширения файлов (.exe, .zip, .png, .pdf) в Проводнике — удобно для работы и помогает сразу отличать настоящие файлы от замаскированных .exe.",
                DescriptionEn = "Shows file extensions (.exe, .zip, .png) in File Explorer — useful for daily work and spotting disguised executables.",
                WhatBreaksRu = "Ничего (при переименовании файла нужно оставлять его расширение).",
                WhatBreaksEn = "Nothing (keep the extension intact when renaming files).",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Проводник",
                ImpactTagEn = "Explorer",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 0, 1)
                }
            },
            new()
            {
                Id = "ui-explorer-hidden-files",
                Group = BoostSectionGroup.Interface,
                IconKey = "folder",
                SubGroupRu = "Проводник",
                SubGroupEn = "File Explorer",
                TitleRu = "Показывать скрытые файлы и папки",
                TitleEn = "Show Hidden Files and Folders",
                DescriptionRu = "Отображает скрытые каталоги вроде AppData, ProgramData и конфигурационных файлов прямо в Проводнике.",
                DescriptionEn = "Makes hidden folders like AppData, ProgramData, and config files visible in File Explorer.",
                WhatBreaksRu = "В папках станут видны полупрозрачные служебные файлы (например desktop.ini).",
                WhatBreaksEn = "Translucent hidden files (such as desktop.ini) will become visible.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Проводник",
                ImpactTagEn = "Explorer",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", 1, 2)
                }
            },
            new()
            {
                Id = "ui-explorer-open-this-pc",
                Group = BoostSectionGroup.Interface,
                IconKey = "folder",
                SubGroupRu = "Проводник",
                SubGroupEn = "File Explorer",
                TitleRu = "Открывать Проводник сразу на «Этот компьютер»",
                TitleEn = "Open File Explorer to 'This PC'",
                DescriptionRu = "При открытии Проводника (Win+E) сразу показывает ваши диски и основные папки вместо вкладки «Главная» с недавними файлами.",
                DescriptionEn = "Opens File Explorer (Win+E) directly to 'This PC' drives view instead of Home / Quick Access.",
                WhatBreaksRu = "Ничего — вкладка «Главная» по-прежнему доступна в левом меню.",
                WhatBreaksEn = "Nothing — Home remains accessible in the left navigation pane.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Проводник",
                ImpactTagEn = "Explorer",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo", 1, 2)
                }
            },
            new()
            {
                Id = "ui-explorer-compact-mode",
                Group = BoostSectionGroup.Interface,
                IconKey = "folder",
                SubGroupRu = "Проводник",
                SubGroupEn = "File Explorer",
                TitleRu = "Компактный режим Проводника",
                TitleEn = "Compact Mode in File Explorer",
                DescriptionRu = "Уменьшает широкие сенсорные отступы между строками в Проводнике Windows 11, позволяя видеть больше файлов на одном экране.",
                DescriptionEn = "Tightens vertical row spacing in Windows 11 File Explorer so more files fit on screen.",
                WhatBreaksRu = "Ничего — стандартный компактный режим Проводника.",
                WhatBreaksEn = "Nothing — built-in File Explorer compact view.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Проводник",
                ImpactTagEn = "Explorer",
                Risk = BoostRiskLevel.Safe,
                MinBuild = 22000,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "UseCompactMode", 1, 0)
                }
            },
            new()
            {
                Id = "ui-explorer-hide-recent",
                Group = BoostSectionGroup.Interface,
                IconKey = "folder",
                SubGroupRu = "Проводник",
                SubGroupEn = "File Explorer",
                TitleRu = "Скрыть недавние и частые файлы в Проводнике",
                TitleEn = "Hide Recent & Frequent Items in Explorer",
                DescriptionRu = "Убирает автоматические списки недавно открытых файлов и часто посещаемых папок из Проводника для приватности и чистоты.",
                DescriptionEn = "Disables automatic recently used files and frequently visited folders in File Explorer.",
                WhatBreaksRu = "В быстром доступе останутся только папки, которые вы закрепили вручную.",
                WhatBreaksEn = "Quick Access will only show folders you pinned manually.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Проводник",
                ImpactTagEn = "Explorer",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowRecent", 0, 1),
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowFrequent", 0, 1)
                }
            },
            new()
            {
                Id = "ui-dark-mode",
                Group = BoostSectionGroup.Interface,
                IconKey = "sparkles",
                SubGroupRu = "Рабочий стол и окна",
                SubGroupEn = "Desktop & Windows",
                TitleRu = "Тёмная тема Windows (Система + Приложения)",
                TitleEn = "Windows Dark Mode (System + Apps)",
                DescriptionRu = "Включает тёмную тему одновременно для интерфейса Windows (панель задач, Пуск, Проводник) и поддерживаемых приложений.",
                DescriptionEn = "Enables Dark Mode for both Windows shell (taskbar, Start, Explorer) and supported applications.",
                WhatBreaksRu = "Снятие тумблера переключит Windows обратно в светлую тему.",
                WhatBreaksEn = "Toggling this off switches Windows back to Light Mode.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Оформление",
                ImpactTagEn = "Appearance",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0, 1),
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0, 1)
                }
            },
            new()
            {
                Id = "ui-accent-titlebars",
                Group = BoostSectionGroup.Interface,
                IconKey = "sparkles",
                SubGroupRu = "Рабочий стол и окна",
                SubGroupEn = "Desktop & Windows",
                TitleRu = "Цвет акцента на заголовках и рамках окон",
                TitleEn = "Show Accent Color on Title Bars & Borders",
                DescriptionRu = "Окрашивает верхнюю полоску и рамку активного окна в выбранный цвет акцента Windows — проще мгновенно видеть активное окно.",
                DescriptionEn = "Applies your Windows accent color to active window title bars and borders for instant visual focus.",
                WhatBreaksRu = "Ничего — чисто декоративный параметр DWM.",
                WhatBreaksEn = "Nothing — pure DWM appearance setting.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Оформление",
                ImpactTagEn = "Appearance",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\DWM", "ColorPrevalence", 1, 0)
                }
            },
            new()
            {
                Id = "ui-desktop-this-pc",
                Group = BoostSectionGroup.Interface,
                IconKey = "monitor",
                SubGroupRu = "Рабочий стол и окна",
                SubGroupEn = "Desktop & Windows",
                TitleRu = "Показать значок «Этот компьютер» на рабочем столе",
                TitleEn = "Show 'This PC' Icon on Desktop",
                DescriptionRu = "Возвращает системный ярлык «Этот компьютер» на рабочий стол (как на классической Windows).",
                DescriptionEn = "Restores the classic 'This PC' system icon on your desktop.",
                WhatBreaksRu = "Ничего.",
                WhatBreaksEn = "Nothing.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Рабочий стол",
                ImpactTagEn = "Desktop",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", "{20D04FE0-3AEA-1069-A2D8-08002B30309D}", 0, 1)
                }
            },
            new()
            {
                Id = "ui-alttab-windows-only",
                Group = BoostSectionGroup.Interface,
                IconKey = "monitor",
                SubGroupRu = "Рабочий стол и окна",
                SubGroupEn = "Desktop & Windows",
                TitleRu = "Alt+Tab — только открытые окна (без вкладок Edge)",
                TitleEn = "Alt+Tab: Open Windows Only (No Browser Tabs)",
                DescriptionRu = "Запрещает Windows захламлять переключатель Alt+Tab десятками вкладок браузера Microsoft Edge — показываются только реальные окна программ.",
                DescriptionEn = "Stops Windows from cluttering Alt+Tab with Microsoft Edge tabs — shows only actual application windows.",
                WhatBreaksRu = "Вкладки Edge больше не будут отображаться отдельными карточками в Alt+Tab.",
                WhatBreaksEn = "Individual Edge tabs will no longer appear inside Alt+Tab.",
                Impact = BoostImpactLevel.Medium,
                ImpactTagRu = "Окна / Alt+Tab",
                ImpactTagEn = "Windows",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "MultiTaskingAltTabFilter", 3, 0)
                }
            },
            new()
            {
                Id = "ui-disable-aero-shake",
                Group = BoostSectionGroup.Interface,
                IconKey = "monitor",
                SubGroupRu = "Рабочий стол и окна",
                SubGroupEn = "Desktop & Windows",
                TitleRu = "Отключить Aero Shake (сворачивание при встряхивании)",
                TitleEn = "Disable Aero Shake (Title Bar Window Shake)",
                DescriptionRu = "Отключает случайное сворачивание всех фоновых окон, если резко перетащить окно мышью за заголовок.",
                DescriptionEn = "Prevents Windows from minimizing all other windows when dragging a title bar back and forth.",
                WhatBreaksRu = "Ничего.",
                WhatBreaksEn = "Nothing.",
                Impact = BoostImpactLevel.Low,
                ImpactTagRu = "Окна",
                ImpactTagEn = "Windows",
                Risk = BoostRiskLevel.Safe,
                Operations = new[]
                {
                    RegDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "DisallowShaking", 1, 0)
                }
            }
        };
    }

    /// <summary>
    /// Computes recommended tweak IDs from the interactive questionnaire + detected hardware environment.
    /// </summary>
    public static HashSet<string> EvaluateQuestionnaire(QuestionnaireAnswers answers, SystemEnvironmentInfo env)
    {
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var t in All)
        {
            // Never auto-enable red Expert tweaks in questionnaire
            if (t.Risk == BoostRiskLevel.Expert)
                continue;
            if (t.MinBuild > 0 && env.BuildNumber > 0 && env.BuildNumber < t.MinBuild)
                continue;
            if (t.SkipOnArm64 && env.IsArm64)
                continue;

            if (t.InSafePreset)
                selected.Add(t.Id);
        }

        // Laptop / battery protection
        if (answers.IsLaptopOnBattery || env.IsLaptop)
        {
            selected.Remove("power-ultimate");
            selected.Remove("disable-core-parking");
            selected.Remove("disable-power-throttling");
            selected.Remove("disable-hibernation");
            selected.Remove("disable-pcie-usb-saving");
            selected.Remove("network-disable-powersaving");
        }
        else
        {
            selected.Add("power-ultimate");
            selected.Add("disable-core-parking");
            selected.Add("disable-power-throttling");
            selected.Add("disable-hibernation");
            selected.Add("network-disable-powersaving");
        }

        // Printer
        if (!answers.UsesPrinter)
            selected.Add("disable-print-spooler");
        else
            selected.Remove("disable-print-spooler");

        // Xbox / Game Bar (protect AMD Dual-CCD X3D automatically!)
        if (answers.UsesXboxOrGamePass || env.IsDualCcdRyzenX3d)
        {
            selected.Remove("disable-game-bar");
            if (answers.UsesXboxOrGamePass)
                selected.Remove("disable-game-dvr");
        }
        else
        {
            selected.Add("disable-game-bar");
        }

        // Visual animations preference
        if (!answers.KeepVisualAnimations)
            selected.Add("optimize-visual-fx");
        else
            selected.Remove("optimize-visual-fx");

        // Windows updates preference
        if (answers.PauseWindowsUpdates)
            selected.Add("pause-windows-updates");
        else
            selected.Remove("pause-windows-updates");

        // SysMain on SSD
        if (env.IsSystemSsd)
            selected.Add("disable-sysmain");

        return selected;
    }

    private static TweakOperation RegDword(string hive, string subKey, string name, int applyVal, int? revertVal, bool revertDelete = false, bool desktopOnly = false)
        => new()
        {
            Kind = BoostOperationKind.RegistrySet,
            Hive = hive,
            SubKey = subKey,
            ValueName = name,
            ValueKind = BoostRegValueKind.DWord,
            ApplyValue = applyVal.ToString(),
            RevertValue = revertVal?.ToString(),
            RevertDeleteValue = revertDelete,
            DesktopOnly = desktopOnly
        };

    private static TweakOperation RegString(string hive, string subKey, string name, string applyVal, string? revertVal, bool revertDelete = false)
        => new()
        {
            Kind = BoostOperationKind.RegistrySet,
            Hive = hive,
            SubKey = subKey,
            ValueName = name,
            ValueKind = BoostRegValueKind.String,
            ApplyValue = applyVal,
            RevertValue = revertVal,
            RevertDeleteValue = revertDelete
        };

    private static TweakOperation RegBinary(string hive, string subKey, string name, string applyHex, string? revertHex, bool revertDelete = false)
        => new()
        {
            Kind = BoostOperationKind.RegistrySet,
            Hive = hive,
            SubKey = subKey,
            ValueName = name,
            ValueKind = BoostRegValueKind.Binary,
            ApplyValue = applyHex,
            RevertValue = revertHex,
            RevertDeleteValue = revertDelete
        };

    private static TweakOperation Svc(string name, int applyStart, int revertStart)
        => new()
        {
            Kind = BoostOperationKind.ServiceStartType,
            ServiceName = name,
            ApplyStartType = applyStart,
            RevertStartType = revertStart
        };

    public static IReadOnlyList<BoostFixDefinition> AllFixes { get; } = new List<BoostFixDefinition>
    {
        // === NETWORK ===
        new()
        {
            Id = "fix_network",
            Category = BoostFixCategory.Network,
            IconKey = "wifi",
            TitleRu = "Сброс сети (Winsock + IP + DNS)",
            TitleEn = "Reset Network Stack (Winsock + IP + DNS)",
            DescriptionRu = "Очищает DNS-кэш и сбрасывает каталоги Winsock и TCP/IP. Помогает при обрывах интернета, ошибках подключения и повисших сокетах.",
            DescriptionEn = "Flushes DNS cache and resets Winsock & TCP/IP stacks. Fixes connection drops, DNS errors, and stuck sockets.",
            RebootRecommended = true
        },
        new()
        {
            Id = "fix_ipv6",
            Category = BoostFixCategory.Network,
            IconKey = "globe",
            TitleRu = "Восстановление IPv6",
            TitleEn = "Restore IPv6 Connectivity",
            DescriptionRu = "Возвращает DisabledComponents=0, сбрасывает стек IPv6 и включает привязку ms_tcpip6 на сетевых адаптерах (исправляет проблемы с VPN, Xbox и современными сервисами).",
            DescriptionEn = "Resets DisabledComponents=0, repairs IPv6 stack, and re-enables ms_tcpip6 adapter bindings (fixes VPN, Xbox, and modern apps).",
            RebootRecommended = true
        },
        new()
        {
            Id = "fix_winhttp_proxy",
            Category = BoostFixCategory.Network,
            IconKey = "share",
            TitleRu = "Сброс системного прокси WinHTTP",
            TitleEn = "Reset System WinHTTP Proxy",
            DescriptionRu = "Очищает зависшие системные настройки прокси после VPN-клиентов или утилит обхода, восстанавливая работу Microsoft Store и обновлений.",
            DescriptionEn = "Clears stuck WinHTTP proxy entries left behind by VPNs or tunneling tools so Windows services and Store connect normally."
        },

        // === UPDATES & STORE ===
        new()
        {
            Id = "fix_wu_services",
            Category = BoostFixCategory.UpdatesStore,
            IconKey = "refresh-cw",
            TitleRu = "Возобновить и починить Центр обновлений Windows",
            TitleEn = "Resume & Repair Windows Update Services",
            DescriptionRu = "Снимает паузу обновлений, убирает ограничивающую политику AUOptions и возвращает штатный запуск служб wuauserv, BITS, CryptSvc и msiserver.",
            DescriptionEn = "Clears update pauses and AUOptions policies, restoring normal startup for wuauserv, BITS, CryptSvc, and msiserver."
        },
        new()
        {
            Id = "fix_wu_deep",
            Category = BoostFixCategory.UpdatesStore,
            IconKey = "download",
            TitleRu = "Глубокий сброс кэша обновлений (SoftwareDistribution + catroot2)",
            TitleEn = "Deep Reset Windows Update Cache (SoftwareDistribution + catroot2)",
            DescriptionRu = "Останавливает службы обновлений, очищает повреждённые папки SoftwareDistribution\\Download и catroot2, затем перезапускает службы. Лечит зависшие патчи и ошибки 0x8007xxxx.",
            DescriptionEn = "Stops update services, clears corrupted SoftwareDistribution\\Download and catroot2 caches, and restarts services to fix stuck updates."
        },
        new()
        {
            Id = "fix_store",
            Category = BoostFixCategory.UpdatesStore,
            IconKey = "layers",
            TitleRu = "Сброс и перерегистрация Microsoft Store",
            TitleEn = "Reset & Re-register Microsoft Store",
            DescriptionRu = "Запускает штатный wsreset.exe и перерегистрирует пакет Microsoft.WindowsStore, если магазин не открывается или бесконечно крутится загрузка.",
            DescriptionEn = "Runs wsreset.exe and re-registers Microsoft.WindowsStore when Store fails to open or hangs on downloads."
        },

        // === SYSTEM ===
        new()
        {
            Id = "fix_explorer",
            Category = BoostFixCategory.System,
            IconKey = "monitor",
            TitleRu = "Перезапуск Проводника (Explorer)",
            TitleEn = "Restart File Explorer",
            DescriptionRu = "Перезапускает процесс explorer.exe — мгновенно применяет изменения панели задач и контекстного меню, лечит зависший рабочий стол.",
            DescriptionEn = "Restarts explorer.exe to instantly apply taskbar/context-menu tweaks and recover a frozen desktop.",
            RequiresAdmin = false
        },
        new()
        {
            Id = "fix_iconcache",
            Category = BoostFixCategory.System,
            IconKey = "sparkles",
            TitleRu = "Пересборка кэша иконок и эскизов",
            TitleEn = "Rebuild Icon & Thumbnail Cache",
            DescriptionRu = "Удаляет повреждённые базы iconcache_*.db и thumbcache_*.db и перезапускает Проводник. Исправляет белые сломанные ярлыки и чёрные превью.",
            DescriptionEn = "Clears corrupted iconcache_*.db and thumbcache_*.db files and restarts Explorer to fix blank icons and broken thumbnails."
        },
        new()
        {
            Id = "fix_sfc_dism",
            Category = BoostFixCategory.System,
            IconKey = "wrench",
            TitleRu = "Проверка и ремонт системных файлов (DISM + SFC)",
            TitleEn = "Repair System Files (DISM + SFC)",
            DescriptionRu = "Открывает терминал с официальными командами DISM /RestoreHealth и sfc /scannow для восстановления повреждённых файлов Windows.",
            DescriptionEn = "Launches DISM /RestoreHealth followed by sfc /scannow in a visible terminal to repair corrupted Windows system files."
        },
        new()
        {
            Id = "fix_search",
            Category = BoostFixCategory.System,
            IconKey = "search",
            TitleRu = "Восстановление поиска Windows",
            TitleEn = "Repair Windows Search",
            DescriptionRu = "Возвращает автоматический запуск службы WSearch и перезапускает процесс SearchHost, если перестал работать поиск в меню «Пуск» или Проводнике.",
            DescriptionEn = "Restores WSearch service startup and restarts SearchHost when Start menu or Explorer search stops responding."
        },
        new()
        {
            Id = "fix_fontcache",
            Category = BoostFixCategory.System,
            IconKey = "keyboard",
            TitleRu = "Сброс кэша системных шрифтов (FontCache)",
            TitleEn = "Rebuild Windows Font Cache",
            DescriptionRu = "Очищает повреждённый системный кэш шрифтов и перезапускает службу FontCache — лечит артефакты текста, квадраты вместо букв и зависания приложений.",
            DescriptionEn = "Clears corrupted Windows font cache files and restarts FontCache to fix garbled text or missing glyphs."
        },

        // === GAMING & DISPLAY ===
        new()
        {
            Id = "fix_directx_cache",
            Category = BoostFixCategory.GamingDisplay,
            IconKey = "gpu",
            TitleRu = "Очистка кэша DirectX и шейдеров GPU",
            TitleEn = "Reset DirectX & GPU Shader Cache",
            DescriptionRu = "Очищает кэш шейдеров DirectX, NVIDIA и AMD — помогает убрать статтеры, вылеты и графические артефакты после обновления видеодрайвера.",
            DescriptionEn = "Clears DirectX, NVIDIA, and AMD shader caches to resolve stutters, crashes, and artifacts after driver updates."
        },
        new()
        {
            Id = "fix_xbox_services",
            Category = BoostFixCategory.GamingDisplay,
            IconKey = "gamepad",
            TitleRu = "Восстановление служб Xbox и Game Pass",
            TitleEn = "Restore Xbox & Game Pass Services",
            DescriptionRu = "Возвращает штатный запуск служб XboxGipSvc, XblAuthManager, XblGameSave и XboxNetApiSvc — исправляет ошибки входа и синхронизации сохранений в Xbox / Minecraft / Forza.",
            DescriptionEn = "Restores normal startup for XboxGipSvc, XblAuthManager, XblGameSave, and XboxNetApiSvc to fix Game Pass sign-in and cloud saves."
        },
        new()
        {
            Id = "fix_display_cache",
            Category = BoostFixCategory.GamingDisplay,
            IconKey = "overlay",
            TitleRu = "Сброс конфигурации мониторов и масштабирования",
            TitleEn = "Reset Monitor Configuration & Scaling Cache",
            DescriptionRu = "Очищает сохранённую топологию дисплеев в GraphicsDrivers — исправляет «пропавший» второй монитор, сбитую герцовку и баги масштабирования DPI.",
            DescriptionEn = "Clears saved GraphicsDrivers display topology to fix phantom monitors, stuck refresh rates, and DPI scaling glitches.",
            RebootRecommended = true
        },

        // === AUDIO & DEVICES ===
        new()
        {
            Id = "fix_audio",
            Category = BoostFixCategory.AudioDevices,
            IconKey = "megaphone",
            TitleRu = "Перезапуск и восстановление звука Windows",
            TitleEn = "Restart & Repair Windows Audio Services",
            DescriptionRu = "Переводит службы AudioEndpointBuilder и Audiosrv в автозапуск и перезапускает их — быстро возвращает пропавший звук без перезагрузки ПК.",
            DescriptionEn = "Ensures AudioEndpointBuilder and Audiosrv are set to automatic and restarts them to recover missing audio immediately."
        },
        new()
        {
            Id = "fix_bluetooth",
            Category = BoostFixCategory.AudioDevices,
            IconKey = "usb",
            TitleRu = "Восстановление служб Bluetooth",
            TitleEn = "Restore Bluetooth Services",
            DescriptionRu = "Возвращает штатный запуск служб bthserv и BTAGService — помогает, если пропал переключатель Bluetooth или не подключаются наушники и геймпад.",
            DescriptionEn = "Restores startup for bthserv and BTAGService when Bluetooth disappears or fails to pair headphones and controllers."
        },
        new()
        {
            Id = "fix_print_spooler",
            Category = BoostFixCategory.AudioDevices,
            IconKey = "printer",
            TitleRu = "Восстановление печати и «Печать в PDF»",
            TitleEn = "Restore Print Spooler & Print to PDF",
            DescriptionRu = "Возвращает автоматический запуск службы Spooler — исправляет неработающие принтеры и пропавший виртуальный принтер Microsoft Print to PDF.",
            DescriptionEn = "Re-enables and starts the Print Spooler service to restore physical printers and Microsoft Print to PDF."
        },

        // === SECURITY & SERVICES ===
        new()
        {
            Id = "fix_clipboard_sync",
            Category = BoostFixCategory.SecurityServices,
            IconKey = "cloud-off",
            TitleRu = "Восстановление истории буфера обмена (Win+V)",
            TitleEn = "Restore Clipboard History & Sync (Win+V)",
            DescriptionRu = "Снимает блокирующую политику буфера, включает историю Win+V и перезапускает службу cbdhsvc.",
            DescriptionEn = "Clears restrictive clipboard policies, re-enables Win+V history, and restarts the clipboard user service."
        },
        new()
        {
            Id = "fix_security_center",
            Category = BoostFixCategory.SecurityServices,
            IconKey = "shield",
            TitleRu = "Восстановление Центра безопасности Windows",
            TitleEn = "Restore Windows Security Center Services",
            DescriptionRu = "Возвращает автозапуск служб wscsvc и SecurityHealthService, если окно «Безопасность Windows» открывается пустым.",
            DescriptionEn = "Restores automatic startup for wscsvc and SecurityHealthService when Windows Security shows a blank page."
        },
        new()
        {
            Id = "fix_wmi",
            Category = BoostFixCategory.SecurityServices,
            IconKey = "database",
            TitleRu = "Проверка и восстановление WMI-репозитория",
            TitleEn = "Verify & Salvage WMI Repository",
            DescriptionRu = "Выполняет winmgmt /verifyrepository и /salvagerepository и перезапускает службу Winmgmt — чинит ошибки мониторинга железа и системных утилит.",
            DescriptionEn = "Runs winmgmt /verifyrepository & /salvagerepository and restarts Winmgmt to fix broken hardware monitoring tools."
        }
    };
}
