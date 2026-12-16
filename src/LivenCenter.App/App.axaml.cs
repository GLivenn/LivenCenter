using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using LivenCenter.App.Services;
using LivenCenter.App.ViewModels;
using LivenCenter.App.Views;
using LivenCenter.Core.Localization;
using LivenCenter.Core.Logging;
using LivenCenter.Core.Modules;
using LivenCenter.Core.Paths;
using LivenCenter.Core.Settings;

namespace LivenCenter.App;

public partial class App : Application
{
    private ModuleManager? _moduleManager;
    private TrayIcon? _trayIcon;
    private MainWindow? _mainWindow;
    private ThemeManager? _themeManager;
    private LocalizationService? _localization;
    private bool _disposed;

    public static EventWaitHandle? SingleInstanceWakeEvent { get; set; }
    public static Mutex? SingleInstanceMutex { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var appVersion = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)
                ?? "1.0.0";
            var plusIdx = appVersion.IndexOf('+');
            if (plusIdx > 0)
                appVersion = appVersion[..plusIdx];

            var paths = new AppPaths();
            var logger = new AppLogger(paths);
            var settingsStore = new SettingsStore(paths);
            _localization = new LocalizationService(settingsStore.Current.Language);
            _themeManager = new ThemeManager();
            _moduleManager = new ModuleManager(paths, settingsStore, _localization, logger, appVersion);

            // Apply initial theme & react dynamically to Windows system theme changes
            _themeManager.Apply(settingsStore.Current);
            ActualThemeVariantChanged += (_, _) => _themeManager.OnActualThemeVariantChanged();

            // Discover & load installed dynamic module DLLs from Modules/
            _moduleManager.DiscoverLocalModules();

            var settingsVm = new SettingsViewModel(settingsStore, _themeManager, _localization, _moduleManager, appVersion);
            var mainVm = new MainWindowViewModel(_moduleManager, _localization, settingsVm, () => RestartApplication(desktop));

            _mainWindow = new MainWindow
            {
                DataContext = mainVm,
                ShouldMinimizeToTrayOnClose = () => settingsStore.Current.MinimizeToTrayOnClose,
                OnRequestExplicitExit = () => ShutdownCleanly(desktop)
            };
            _themeManager.BackdropChanged += (_, state) => Dispatcher.UIThread.Post(() => _mainWindow?.ApplyBackdrop(state));
            _mainWindow.ApplyBackdrop(_themeManager.GetCurrentBackdropState());

            desktop.MainWindow = _mainWindow;
            SetupTrayIcon(desktop);
            StartSingleInstanceListener();

            // Background non-blocking refresh of signed GitHub module registry
            _ = Task.Run(async () =>
            {
                try { await _moduleManager.RefreshRegistryAsync(); }
                catch (Exception ex) { logger.Error("Startup", "Background registry refresh failed", ex); }
            });

            // Optional CLI screenshot/test mode for automated verification
            var args = desktop.Args ?? Array.Empty<string>();
            if (args.Contains("--smoke-test", StringComparer.OrdinalIgnoreCase))
            {
                _ = RunSmokeVerifyAsync(args, mainVm, settingsVm, desktop, logger);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void SetupTrayIcon(IClassicDesktopStyleApplicationLifetime desktop)
    {
        try
        {
            using var iconStream = AssetLoader.Open(new Uri("avares://LivenCenter/Assets/livn.ico"));
            var openItem = new NativeMenuItem(_localization!["TrayOpen"]);
            openItem.Click += (_, _) => _mainWindow?.RestoreFromTray();

            var exitItem = new NativeMenuItem(_localization!["TrayExit"]);
            exitItem.Click += (_, _) => ShutdownCleanly(desktop);

            _localization.LanguageChanged += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                openItem.Header = _localization["TrayOpen"];
                exitItem.Header = _localization["TrayExit"];
            });

            var menu = new NativeMenu();
            menu.Items.Add(openItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new TrayIcon
            {
                Icon = new WindowIcon(iconStream),
                ToolTipText = "LivenCenter",
                Menu = menu,
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) => _mainWindow?.RestoreFromTray();

            var icons = new TrayIcons { _trayIcon };
            TrayIcon.SetIcons(this, icons);
        }
        catch
        {
            // Continue gracefully if tray icon cannot initialize in headless environments
        }
    }

    private void StartSingleInstanceListener()
    {
        if (SingleInstanceWakeEvent == null)
            return;

        var wake = SingleInstanceWakeEvent;
        var thread = new Thread(() =>
        {
            while (!_disposed)
            {
                try
                {
                    if (wake.WaitOne(500))
                        Dispatcher.UIThread.Post(() => _mainWindow?.RestoreFromTray());
                }
                catch { break; }
            }
        })
        {
            IsBackground = true,
            Name = "LivenCenter.SingleInstanceWake"
        };
        thread.Start();
    }

    private void RestartApplication(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var exePath = Environment.ProcessPath;
        ShutdownCleanly(desktop);

        try
        {
            SingleInstanceMutex?.ReleaseMutex();
            SingleInstanceMutex?.Dispose();
            SingleInstanceMutex = null;
        }
        catch { }

        try
        {
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = true });
            }
        }
        catch { }
    }

    private void ShutdownCleanly(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (_disposed)
            return;
        _disposed = true;

        try { _moduleManager?.Dispose(); } catch { }
        try
        {
            if (_trayIcon != null)
                _trayIcon.IsVisible = false;
            _trayIcon?.Dispose();
        }
        catch { }

        _mainWindow?.ForceCloseWindow();
        desktop.Shutdown(0);
    }

    private async Task RunSmokeVerifyAsync(
        string[] args,
        MainWindowViewModel mainVm,
        SettingsViewModel settingsVm,
        IClassicDesktopStyleApplicationLifetime desktop,
        AppLogger logger)
    {
        try
        {
            string? outDir = null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i].Equals("--capture-dir", StringComparison.OrdinalIgnoreCase))
                    outDir = args[i + 1];
            }

            logger.Info("Smoke", $"Starting smoke verify. capture-dir={outDir}");
            await Task.Delay(1000);
            if (!string.IsNullOrWhiteSpace(outDir) && _mainWindow != null)
            {
                Directory.CreateDirectory(outDir);

                // 1. Dark theme with default Gradient ("prism")
                await CaptureAsync(Path.Combine(outDir, "01_home_dark_gradient.png"), () =>
                {
                    settingsVm.SetThemeCommand.Execute("Dark");
                    settingsVm.SelectAccentCommand.Execute("prism");
                    mainVm.IsSidebarExpanded = true;
                    mainVm.NavigateHomeCommand.Execute(null);
                }, logger);

                // 2. Light theme with Emerald color accent (verifies Light accents!)
                await CaptureAsync(Path.Combine(outDir, "02_home_light_emerald.png"), () =>
                {
                    settingsVm.SetThemeCommand.Execute("Light");
                    settingsVm.SelectAccentCommand.Execute("emerald");
                }, logger);

                // 3. Settings page in Dark Liquid Glass (55% default density)
                await CaptureAsync(Path.Combine(outDir, "03_settings_liquid_glass_dark_55.png"), () =>
                {
                    settingsVm.SetThemeCommand.Execute("LiquidGlass");
                    settingsVm.SetGlassToneCommand.Execute("Dark");
                    settingsVm.SelectAccentCommand.Execute("prism");
                    settingsVm.GlassDensityPercent = 55;
                    mainVm.NavigateSettingsCommand.Execute(null);
                }, logger);

                // 4. Home in Dark Liquid Glass (55% default density)
                await CaptureAsync(Path.Combine(outDir, "04_home_liquid_glass_dark_55.png"), () =>
                {
                    mainVm.NavigateHomeCommand.Execute(null);
                }, logger);

                // 5. Home in Dark Liquid Glass PEAK (100% density — deep dark obsidian glass!)
                await CaptureAsync(Path.Combine(outDir, "05_home_liquid_glass_dark_100.png"), () =>
                {
                    settingsVm.GlassDensityPercent = 100;
                }, logger);

                // 6. Settings in Dark Liquid Glass (scrolled / checking bottom About + Telegram & GitHub!)
                await CaptureAsync(Path.Combine(outDir, "06_settings_bottom_v11.png"), () =>
                {
                    settingsVm.SetThemeCommand.Execute("Dark");
                    mainVm.NavigateSettingsCommand.Execute(null);
                }, logger);

                // 7. AppHub v1.1.0 with new Gaming (Steam/Epic/Riot), Music (Spotify/Yandex/SoundCloud), Opera & OBS!
                await CaptureAsync(Path.Combine(outDir, "07_apphub_v11_dark.png"), () =>
                {
                    settingsVm.SetThemeCommand.Execute("Dark");
                    settingsVm.SelectAccentCommand.Execute("prism");
                    mainVm.OpenModuleCommand.Execute("AppHub");
                }, logger);

                // 8. AppHub in Liquid Glass
                await CaptureAsync(Path.Combine(outDir, "08_apphub_v11_glass.png"), () =>
                {
                    settingsVm.SetThemeCommand.Execute("LiquidGlass");
                    settingsVm.SetGlassToneCommand.Execute("Dark");
                    settingsVm.GlassDensityPercent = 55;
                }, logger);

                // 9. Boost Overview with BOTH sidebars expanded (exact narrow-canvas stress test!)
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    settingsVm.SetThemeCommand.Execute("Dark");
                    settingsVm.SelectAccentCommand.Execute("emerald");
                    settingsVm.AccentIntensityPercent = 60;
                    mainVm.OpenModuleCommand.Execute("Boost");
                    mainVm.IsSidebarExpanded = true;
                });
                await Task.Delay(1600);
                await CaptureAsync(Path.Combine(outDir, "09_boost_both_sidebars_dark.png"), () => { }, logger);

                // 10. Boost Gaming tweaks (BoosterX icons + inline chevron + 1 expanded + 1 queued + borderless amber text!)
                await CaptureAsync(Path.Combine(outDir, "10_boost_gaming_tweaks.png"), () =>
                {
                    if (mainVm.ActiveModuleView is Avalonia.Controls.Control ctrl && ctrl.DataContext is object bvm)
                    {
                        var t = bvm.GetType();
                        var setSec = t.GetProperty("SetSectionCommand")?.GetValue(bvm) as System.Windows.Input.ICommand;
                        setSec?.Execute("gaming");
                        if (t.GetProperty("VisibleTweaks")?.GetValue(bvm) is System.Collections.IEnumerable items)
                        {
                            var idx = 0;
                            foreach (var item in items)
                            {
                                var it = item.GetType();
                                if (idx == 0)
                                    it.GetProperty("IsExpanded")?.SetValue(item, true);
                                if (idx == 1 && (bool)(it.GetProperty("IsSupportedOnThisPc")?.GetValue(item) ?? false))
                                {
                                    var cur = (bool)(it.GetProperty("IsSelected")?.GetValue(item) ?? false);
                                    it.GetProperty("IsSelected")?.SetValue(item, !cur);
                                }
                                idx++;
                            }
                        }
                    }
                }, logger);

                // 11. Boost Telemetry (new dedicated section!)
                await CaptureAsync(Path.Combine(outDir, "11_boost_telemetry.png"), () =>
                {
                    if (mainVm.ActiveModuleView is Avalonia.Controls.Control ctrl && ctrl.DataContext is object bvm)
                    {
                        var setSec = bvm.GetType().GetProperty("SetSectionCommand")?.GetValue(bvm) as System.Windows.Input.ICommand;
                        setSec?.Execute("telemetry");
                    }
                }, logger);

                // 12. Boost Windows Defender (new dedicated section with Quiet Mode + Exclusions + 4-step manual guide!)
                await CaptureAsync(Path.Combine(outDir, "12_boost_defender.png"), () =>
                {
                    if (mainVm.ActiveModuleView is Avalonia.Controls.Control ctrl && ctrl.DataContext is object bvm)
                    {
                        var setSec = bvm.GetType().GetProperty("SetSectionCommand")?.GetValue(bvm) as System.Windows.Input.ICommand;
                        setSec?.Execute("defender");
                    }
                }, logger);

                // 13. Boost Collapsed Inner Sidebar + Cleanup & Debloat (verifies dead-center icons & borderless amber text!)
                await CaptureAsync(Path.Combine(outDir, "13_boost_collapsed_cleanup.png"), () =>
                {
                    if (mainVm.ActiveModuleView is Avalonia.Controls.Control ctrl && ctrl.DataContext is object bvm)
                    {
                        var t = bvm.GetType();
                        t.GetProperty("IsInnerSidebarExpanded")?.SetValue(bvm, false);
                        var setSec = t.GetProperty("SetSectionCommand")?.GetValue(bvm) as System.Windows.Input.ICommand;
                        setSec?.Execute("cleanup");
                    }
                }, logger);

                // 14. Boost Overview in Calm Light theme (verifies soft non-blinding light palette & stage rim!)
                await CaptureAsync(Path.Combine(outDir, "14_boost_calm_light.png"), () =>
                {
                    settingsVm.SetThemeCommand.Execute("Light");
                    settingsVm.SelectAccentCommand.Execute("blue");
                    settingsVm.AccentIntensityPercent = 60;
                    if (mainVm.ActiveModuleView is Avalonia.Controls.Control ctrl && ctrl.DataContext is object bvm)
                    {
                        var t = bvm.GetType();
                        t.GetProperty("IsInnerSidebarExpanded")?.SetValue(bvm, true);
                        var setSec = t.GetProperty("SetSectionCommand")?.GetValue(bvm) as System.Windows.Input.ICommand;
                        setSec?.Execute("overview");
                    }
                }, logger);

                // 15. Boost Fixes (BoosterX-grade 2-column category rail + expandable real fixes!)
                await CaptureAsync(Path.Combine(outDir, "15_boost_fixes.png"), () =>
                {
                    settingsVm.SetThemeCommand.Execute("Dark");
                    settingsVm.SelectAccentCommand.Execute("emerald");
                    settingsVm.AccentIntensityPercent = 60;
                    if (mainVm.ActiveModuleView is Avalonia.Controls.Control ctrl && ctrl.DataContext is object bvm)
                    {
                        var t = bvm.GetType();
                        t.GetProperty("IsInnerSidebarExpanded")?.SetValue(bvm, true);
                        var setSec = t.GetProperty("SetSectionCommand")?.GetValue(bvm) as System.Windows.Input.ICommand;
                        setSec?.Execute("fixes");
                        if (t.GetProperty("VisibleFixes")?.GetValue(bvm) is System.Collections.IEnumerable fixes)
                        {
                            foreach (var f in fixes)
                            {
                                f.GetType().GetProperty("IsExpanded")?.SetValue(f, true);
                                break;
                            }
                        }
                    }
                }, logger);

                // 16. Boost Unavailable tab (unsupported parameters cleanly isolated here!)
                await CaptureAsync(Path.Combine(outDir, "16_boost_unavailable.png"), () =>
                {
                    if (mainVm.ActiveModuleView is Avalonia.Controls.Control ctrl && ctrl.DataContext is object bvm)
                    {
                        var setSec = bvm.GetType().GetProperty("SetSectionCommand")?.GetValue(bvm) as System.Windows.Input.ICommand;
                        setSec?.Execute("unavailable");
                    }
                }, logger);

                // 17. Boost Global Cross-Tab Search (search box below Boost title + highlighted tab badges + inline results!)
                await CaptureAsync(Path.Combine(outDir, "17_boost_global_search.png"), () =>
                {
                    if (mainVm.ActiveModuleView is Avalonia.Controls.Control ctrl && ctrl.DataContext is object bvm)
                    {
                        var t = bvm.GetType();
                        t.GetProperty("GlobalSearchQuery")?.SetValue(bvm, "Обновлен");
                    }
                }, logger);

                // 18. Boost Overview scrolled down (verifies Temp Disk card + 2x2 Hardware specs + fixed Power Plan parentheses!)
                await CaptureAsync(Path.Combine(outDir, "18_boost_overview_bottom.png"), () =>
                {
                    if (mainVm.ActiveModuleView is Avalonia.Controls.Control ctrl && ctrl.DataContext is object bvm)
                    {
                        var t = bvm.GetType();
                        t.GetProperty("GlobalSearchQuery")?.SetValue(bvm, string.Empty);
                        var setSec = t.GetProperty("SetSectionCommand")?.GetValue(bvm) as System.Windows.Input.ICommand;
                        setSec?.Execute("overview");
                        var sv = ctrl.FindControl<Avalonia.Controls.ScrollViewer>("OverviewScrollViewer");
                        if (sv != null) sv.Offset = new Vector(0, 600);
                    }
                }, logger);

                // 19. Boost Interface -> Colors tab (Settings -> Personalization -> Colors!)
                await CaptureAsync(Path.Combine(outDir, "19_boost_interface_colors.png"), () =>
                {
                    if (mainVm.ActiveModuleView is Avalonia.Controls.Control ctrl && ctrl.DataContext is object bvm)
                    {
                        var t = bvm.GetType();
                        var setSec = t.GetProperty("SetSectionCommand")?.GetValue(bvm) as System.Windows.Input.ICommand;
                        setSec?.Execute("interface");
                        var setTab = t.GetProperty("SetInterfaceTabCommand")?.GetValue(bvm) as System.Windows.Input.ICommand;
                        setTab?.Execute("colors");
                    }
                }, logger);

                // 20. Boost Interface -> Taskbar tab (with Live System Tray Icons Manager!)
                await CaptureAsync(Path.Combine(outDir, "20_boost_interface_taskbar.png"), () =>
                {
                    if (mainVm.ActiveModuleView is Avalonia.Controls.Control ctrl && ctrl.DataContext is object bvm)
                    {
                        var setTab = bvm.GetType().GetProperty("SetInterfaceTabCommand")?.GetValue(bvm) as System.Windows.Input.ICommand;
                        setTab?.Execute("taskbar");
                    }
                }, logger);

                // 21. Boost Interface -> Start Menu tab (complete Win11 Start settings + 9 folders!)
                await CaptureAsync(Path.Combine(outDir, "21_boost_interface_start.png"), () =>
                {
                    if (mainVm.ActiveModuleView is Avalonia.Controls.Control ctrl && ctrl.DataContext is object bvm)
                    {
                        var setTab = bvm.GetType().GetProperty("SetInterfaceTabCommand")?.GetValue(bvm) as System.Windows.Input.ICommand;
                        setTab?.Execute("start");
                    }
                }, logger);
            }
        }
        catch (Exception ex)
        {
            logger.Error("Smoke", "Smoke verification failed", ex);
        }
        finally
        {
            await Dispatcher.UIThread.InvokeAsync(() => ShutdownCleanly(desktop));
        }
    }

    private async Task CaptureAsync(string filePath, Action setup, AppLogger logger)
    {
        await Dispatcher.UIThread.InvokeAsync(setup);
        await Task.Delay(500);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (_mainWindow == null) return;
            var w = Math.Max(840, (int)Math.Ceiling(_mainWindow.Bounds.Width));
            var h = Math.Max(560, (int)Math.Ceiling(_mainWindow.Bounds.Height));
            var pxSize = new PixelSize(w, h);
            using var rtb = new Avalonia.Media.Imaging.RenderTargetBitmap(pxSize, new Vector(96, 96));
            rtb.Render(_mainWindow);
            rtb.Save(filePath);
            logger.Info("Smoke", $"Captured {Path.GetFileName(filePath)} ({w}x{h})");
        });
    }
}
