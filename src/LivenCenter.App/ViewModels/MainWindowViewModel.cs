using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using LivenCenter.App.Services;
using LivenCenter.Core.Localization;
using LivenCenter.Core.Modules;
using LivenCenter.Core.Navigation;

namespace LivenCenter.App.ViewModels;

public sealed class SidebarModuleItemViewModel : ViewModelBase
{
    private bool _isActive;
    public string Id { get; }
    public string Name { get; }
    public Geometry IconGeometry { get; }

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }

    public SidebarModuleItemViewModel(string id, string name, string iconPathData, bool isActive)
    {
        Id = id;
        Name = name;
        IconGeometry = Geometry.Parse(string.IsNullOrWhiteSpace(iconPathData) ? VectorIcons.DownloadPath : iconPathData);
        _isActive = isActive;
    }
}

public sealed class MainWindowViewModel : ViewModelBase
{
    private readonly ModuleManager _moduleManager;
    private readonly LocalizationService _loc;
    private readonly Dictionary<string, Control> _moduleViewCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly SidebarStateMachine _sidebarState = new(initialExpanded: false);

    private bool _isRestartBannerVisible;
    private bool _isUpdateBannerDismissed;
    private string _updateBannerMessage = string.Empty;
    private string _updateBannerActionLabel = string.Empty;
    private bool _updateBannerIsCore;
    private string _activeRoute = "home"; // "home" | "settings" | "module:<id>"
    private Control? _activeModuleView;
    private Control? _activeModuleSettingsView;
    private string _activeModuleSettingsTitle = string.Empty;

    public LocalizationService Loc => _loc;
    public HomeViewModel Home { get; }
    public SettingsViewModel Settings { get; }

    public ObservableCollection<SidebarModuleItemViewModel> ActiveModules { get; } = new();

    public bool IsSidebarExpanded
    {
        get => _sidebarState.IsExpanded;
        set
        {
            if (_sidebarState.IsExpanded != value)
            {
                _sidebarState.SetManual(value);
                OnPropertyChanged();
                OnPropertyChanged(nameof(SidebarWidth));
            }
        }
    }

    public double SidebarWidth => _sidebarState.IsExpanded ? 224 : 68;
    public bool HasActiveModules => ActiveModules.Count > 0;

    public bool IsRestartBannerVisible
    {
        get => _isRestartBannerVisible;
        set
        {
            if (SetProperty(ref _isRestartBannerVisible, value))
                OnPropertyChanged(nameof(IsUpdateBannerVisible));
        }
    }

    public bool IsUpdateBannerVisible =>
        !_isRestartBannerVisible && !_isUpdateBannerDismissed && !string.IsNullOrWhiteSpace(_updateBannerMessage);

    public string UpdateBannerMessage
    {
        get => _updateBannerMessage;
        private set
        {
            if (SetProperty(ref _updateBannerMessage, value))
                OnPropertyChanged(nameof(IsUpdateBannerVisible));
        }
    }

    public string UpdateBannerActionLabel
    {
        get => _updateBannerActionLabel;
        private set => SetProperty(ref _updateBannerActionLabel, value);
    }

    public bool IsHomeActive => _activeRoute == "home";
    public bool IsSettingsActive => _activeRoute == "settings";
    public bool IsModuleActive => _activeRoute.StartsWith("module:", StringComparison.OrdinalIgnoreCase);

    public Control? ActiveModuleView
    {
        get => _activeModuleView;
        private set => SetProperty(ref _activeModuleView, value);
    }

    public Control? ActiveModuleSettingsView
    {
        get => _activeModuleSettingsView;
        private set
        {
            if (SetProperty(ref _activeModuleSettingsView, value))
                OnPropertyChanged(nameof(IsModuleSettingsModalOpen));
        }
    }

    public string ActiveModuleSettingsTitle
    {
        get => _activeModuleSettingsTitle;
        private set => SetProperty(ref _activeModuleSettingsTitle, value);
    }

    public bool IsModuleSettingsModalOpen => _activeModuleSettingsView != null;

    public ICommand ToggleSidebarCommand { get; }
    public ICommand NavigateHomeCommand { get; }
    public ICommand NavigateSettingsCommand { get; }
    public ICommand OpenModuleCommand { get; }
    public ICommand CloseModuleSettingsModalCommand { get; }
    public ICommand RestartAppCommand { get; }
    public ICommand ExecuteUpdateBannerActionCommand { get; }
    public ICommand DismissUpdateBannerCommand { get; }

    public MainWindowViewModel(
        ModuleManager moduleManager,
        LocalizationService loc,
        SettingsViewModel settingsVm,
        Action restartApplication)
    {
        _moduleManager = moduleManager;
        _loc = loc;
        Settings = settingsVm;
        Home = new HomeViewModel(moduleManager, loc, OpenModule, OpenModuleSettingsModal);

        Settings.RestartRequiredChanged += (_, needsRestart) => IsRestartBannerVisible = needsRestart;

        ToggleSidebarCommand = new RelayCommand(() =>
        {
            _sidebarState.ToggleManual();
            OnPropertyChanged(nameof(IsSidebarExpanded));
            OnPropertyChanged(nameof(SidebarWidth));
        });
        NavigateHomeCommand = new RelayCommand(() => Navigate("home"));
        NavigateSettingsCommand = new RelayCommand(() => Navigate("settings"));
        OpenModuleCommand = new RelayCommand(p =>
        {
            if (p is string id)
                OpenModule(id);
        });
        CloseModuleSettingsModalCommand = new RelayCommand(CloseModuleSettingsModal);
        RestartAppCommand = new RelayCommand(restartApplication);
        ExecuteUpdateBannerActionCommand = new RelayCommand(ExecuteUpdateBannerAction);
        DismissUpdateBannerCommand = new RelayCommand(() =>
        {
            _isUpdateBannerDismissed = true;
            OnPropertyChanged(nameof(IsUpdateBannerVisible));
        });

        _moduleManager.ModulesChanged += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            RebuildSidebarModules();
            RefreshAutoUpdateBanner();
        });
        _moduleManager.UpdateStatusChanged += (_, _) => Dispatcher.UIThread.Post(RefreshAutoUpdateBanner);
        _loc.LanguageChanged += (_, _) => Dispatcher.UIThread.Post(RefreshAutoUpdateBanner);
        _moduleManager.ModuleSettingsModalRequested += (_, moduleId) => Dispatcher.UIThread.Post(() => OpenModuleSettingsModal(moduleId));
        RebuildSidebarModules();
    }

    private void RefreshAutoUpdateBanner()
    {
        if (_moduleManager.HasCoreUpdate && !string.IsNullOrWhiteSpace(_moduleManager.LatestCoreVersion))
        {
            _updateBannerIsCore = true;
            UpdateBannerMessage = $"{_loc["CoreUpdateAvailable"]} v{_moduleManager.LatestCoreVersion}";
            UpdateBannerActionLabel = _loc["DownloadUpdate"];
        }
        else if (_moduleManager.ModuleUpdatesCount > 0)
        {
            _updateBannerIsCore = false;
            UpdateBannerMessage = $"{_loc["ModuleUpdatesAvailable"]}: {_moduleManager.ModuleUpdatesCount}";
            UpdateBannerActionLabel = _loc["ViewUpdates"];
        }
        else
        {
            UpdateBannerMessage = string.Empty;
        }
    }

    private void ExecuteUpdateBannerAction()
    {
        if (_updateBannerIsCore)
        {
            var url = _moduleManager.CoreReleaseUrl ?? "https://github.com/GLivenn/LivenCenter/releases/latest";
            try
            {
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
                    Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch { }
        }
        else
        {
            Navigate("home");
            Home.SetFilterCommand.Execute("updates");
            _isUpdateBannerDismissed = true;
            OnPropertyChanged(nameof(IsUpdateBannerVisible));
        }
    }

    public void OpenModule(string moduleId)
    {
        var entry = _moduleManager.GetModule(moduleId);
        if (entry == null || !entry.IsInstalled || !entry.IsEnabled || entry.Instance == null)
        {
            Navigate("home");
            return;
        }

        if (!_moduleViewCache.TryGetValue(moduleId, out var view))
        {
            view = entry.Instance.CreateView();
            _moduleViewCache[moduleId] = view;
        }

        ActiveModuleView = view;
        Navigate("module:" + moduleId);
    }

    public void OpenModuleSettingsModal(string moduleId)
    {
        var entry = _moduleManager.GetModule(moduleId);
        if (entry == null || !entry.IsInstalled || !entry.IsEnabled || entry.Instance == null || !entry.Instance.HasSettings)
            return;

        // Ensure module view/viewmodel is initialized so settings share live state with workspace
        if (!_moduleViewCache.TryGetValue(moduleId, out var view))
        {
            view = entry.Instance.CreateView();
            _moduleViewCache[moduleId] = view;
        }

        var settingsView = entry.Instance.CreateSettingsView();
        if (settingsView == null)
            return;

        ActiveModuleSettingsTitle = $"{_loc["Settings"]} · {entry.Manifest.Name}";
        ActiveModuleSettingsView = settingsView;
    }

    public void CloseModuleSettingsModal()
    {
        ActiveModuleSettingsView = null;
    }

    private void Navigate(string route)
    {
        var prevExpanded = _sidebarState.IsExpanded;
        _activeRoute = route;
        if (IsModuleActive)
        {
            _sidebarState.OnEnterModule();
        }
        else
        {
            ActiveModuleView = null;
            _sidebarState.OnLeaveModule();
        }

        if (_sidebarState.IsExpanded != prevExpanded)
        {
            OnPropertyChanged(nameof(IsSidebarExpanded));
            OnPropertyChanged(nameof(SidebarWidth));
        }

        foreach (var item in ActiveModules)
            item.IsActive = _activeRoute.Equals("module:" + item.Id, StringComparison.OrdinalIgnoreCase);

        OnPropertyChanged(nameof(IsHomeActive));
        OnPropertyChanged(nameof(IsSettingsActive));
        OnPropertyChanged(nameof(IsModuleActive));
    }

    private void RebuildSidebarModules()
    {
        var enabled = _moduleManager.Modules
            .Where(m => m.IsInstalled && m.IsEnabled && m.Instance != null)
            .OrderBy(m => m.Manifest.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Evict cached views for disabled/uninstalled modules
        var enabledIds = enabled.Select(e => e.Manifest.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var cachedKey in _moduleViewCache.Keys.ToList())
        {
            if (!enabledIds.Contains(cachedKey))
                _moduleViewCache.Remove(cachedKey);
        }

        ActiveModules.Clear();
        foreach (var m in enabled)
        {
            var iconPath = !string.IsNullOrWhiteSpace(m.Instance?.IconPathData)
                ? m.Instance!.IconPathData
                : m.Manifest.IconPathData;
            ActiveModules.Add(new SidebarModuleItemViewModel(
                m.Manifest.Id,
                m.Manifest.Name,
                iconPath,
                _activeRoute.Equals("module:" + m.Manifest.Id, StringComparison.OrdinalIgnoreCase)));
        }

        // If the currently viewed module was disabled, jump cleanly back to Home
        if (IsModuleActive)
        {
            var currentId = _activeRoute["module:".Length..];
            if (!enabledIds.Contains(currentId))
                Navigate("home");
        }

        OnPropertyChanged(nameof(HasActiveModules));
    }
}
