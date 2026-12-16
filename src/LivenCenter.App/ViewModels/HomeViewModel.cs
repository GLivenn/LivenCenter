using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Threading;
using LivenCenter.Core.Localization;
using LivenCenter.Core.Modules;
using LivenCenter.SDK;

namespace LivenCenter.App.ViewModels;

public sealed class ModuleCardViewModel : ViewModelBase
{
    private readonly ManagedModuleEntry _entry;
    private readonly LocalizationService _loc;
    private readonly Action<string, bool> _onToggle;
    private readonly Action<string> _onOpen;
    private readonly Action<string> _onOpenSettings;
    private readonly Func<string, Task> _onInstallOrUpdate;
    private readonly Action<ModuleCardViewModel> _onShowInfo;

    private bool _isBusy;
    private bool _isEnabled;

    public string Id => _entry.Manifest.Id;
    public string Name => _entry.Manifest.Name;
    public string VersionText => $"v{_entry.Manifest.Version}";
    public string ArtworkKey => _entry.Manifest.ArtworkKey;
    public bool IsInstalled => _entry.IsInstalled;
    public bool HasUpdate => _entry.HasUpdate;
    public bool ShowSettingsButton => IsInstalled;
    public bool ShowInstallButton => !IsInstalled && !IsBusy;
    public bool ShowUpdateButton => IsInstalled && HasUpdate && !IsBusy;
    public bool ShowOpenButton => IsInstalled && !HasUpdate && !IsBusy;

    public string Description => _entry.Manifest.GetDescription(_loc.CurrentLanguage);
    public string LongDescription => _entry.Manifest.GetLongDescription(_loc.CurrentLanguage);
    public IReadOnlyList<string> Permissions => _entry.Manifest.GetPermissions(_loc.CurrentLanguage);
    public string SourceSummary
    {
        get
        {
            var branch = string.IsNullOrWhiteSpace(_entry.Manifest.GitHubBranch) ? "main" : _entry.Manifest.GitHubBranch;
            var sha = string.IsNullOrWhiteSpace(_entry.Manifest.Sha256) ? "local" : _entry.Manifest.Sha256[..Math.Min(12, _entry.Manifest.Sha256.Length)] + "...";
            return $"GitHub · {branch} · SHA-256: {sha}";
        }
    }

    public bool HasStatusBadge => IsInstalled || HasUpdate;
    public string StatusText => HasUpdate
        ? _loc["UpdateReady"]
        : IsInstalled
            ? (IsEnabled ? _loc["Installed"] : _loc["Disabled"])
            : string.Empty;

    public bool IsStatusActive => IsInstalled && IsEnabled && !HasUpdate;
    public bool IsStatusMuted => IsInstalled && !IsEnabled && !HasUpdate;

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (SetProperty(ref _isEnabled, value))
            {
                _onToggle(Id, value);
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(IsStatusActive));
                OnPropertyChanged(nameof(IsStatusMuted));
                OnPropertyChanged(nameof(ShowSettingsButton));
                OpenCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(ShowInstallButton));
                OnPropertyChanged(nameof(ShowUpdateButton));
                OnPropertyChanged(nameof(ShowOpenButton));
            }
        }
    }

    public string OpenLabel => _loc["Open"];
    public string InstallLabel => _loc["Install"];
    public string UpdateLabel => _loc["Update"];
    public string InstallingLabel => _loc["Installing"];

    public RelayCommand OpenCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand InstallOrUpdateCommand { get; }
    public ICommand ShowInfoCommand { get; }

    public ModuleCardViewModel(
        ManagedModuleEntry entry,
        LocalizationService loc,
        Action<string, bool> onToggle,
        Action<string> onOpen,
        Action<string> onOpenSettings,
        Func<string, Task> onInstallOrUpdate,
        Action<ModuleCardViewModel> onShowInfo)
    {
        _entry = entry;
        _loc = loc;
        _onToggle = onToggle;
        _onOpen = onOpen;
        _onOpenSettings = onOpenSettings;
        _onInstallOrUpdate = onInstallOrUpdate;
        _onShowInfo = onShowInfo;
        _isEnabled = entry.IsEnabled;

        OpenCommand = new RelayCommand(() => _onOpen(Id), () => IsInstalled && IsEnabled);
        OpenSettingsCommand = new RelayCommand(() => _onOpenSettings(Id), () => ShowSettingsButton);
        InstallOrUpdateCommand = new AsyncRelayCommand(RunInstallAsync);
        ShowInfoCommand = new RelayCommand(() => _onShowInfo(this));
    }

    private async Task RunInstallAsync()
    {
        IsBusy = true;
        try
        {
            await _onInstallOrUpdate(Id);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(LongDescription));
        OnPropertyChanged(nameof(Permissions));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(OpenLabel));
        OnPropertyChanged(nameof(InstallLabel));
        OnPropertyChanged(nameof(UpdateLabel));
        OnPropertyChanged(nameof(InstallingLabel));
    }
}

public sealed class HomeViewModel : ViewModelBase
{
    private readonly ModuleManager _moduleManager;
    private readonly LocalizationService _loc;
    private readonly Action<string> _openModuleCallback;
    private readonly Action<string> _openModuleSettingsCallback;

    private string _searchQuery = string.Empty;
    private string _selectedFilter = "all"; // "all" | "installed" | "updates"
    private ModuleCardViewModel? _inspectedModule;
    private string? _statusBanner;

    public LocalizationService Loc => _loc;
    public ObservableCollection<ModuleCardViewModel> FilteredModules { get; } = new();

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
                RebuildFilteredList();
        }
    }

    public string SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (SetProperty(ref _selectedFilter, value))
            {
                OnPropertyChanged(nameof(IsFilterAll));
                OnPropertyChanged(nameof(IsFilterInstalled));
                OnPropertyChanged(nameof(IsFilterUpdates));
                RebuildFilteredList();
            }
        }
    }

    public bool IsFilterAll => _selectedFilter == "all";
    public bool IsFilterInstalled => _selectedFilter == "installed";
    public bool IsFilterUpdates => _selectedFilter == "updates";
    public bool HasNoModules => FilteredModules.Count == 0;

    public int UpdatesCount => _moduleManager.Modules.Count(m => m.HasUpdate);
    public bool HasUpdatesCount => UpdatesCount > 0;

    public ModuleCardViewModel? InspectedModule
    {
        get => _inspectedModule;
        set
        {
            if (SetProperty(ref _inspectedModule, value))
                OnPropertyChanged(nameof(IsInfoModalOpen));
        }
    }

    public bool IsInfoModalOpen => _inspectedModule != null;

    public string? StatusBanner
    {
        get => _statusBanner;
        set
        {
            if (SetProperty(ref _statusBanner, value))
                OnPropertyChanged(nameof(HasStatusBanner));
        }
    }
    public bool HasStatusBanner => !string.IsNullOrWhiteSpace(_statusBanner);

    public ICommand SetFilterCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand CloseInfoModalCommand { get; }

    public HomeViewModel(
        ModuleManager moduleManager,
        LocalizationService loc,
        Action<string> openModuleCallback,
        Action<string> openModuleSettingsCallback)
    {
        _moduleManager = moduleManager;
        _loc = loc;
        _openModuleCallback = openModuleCallback;
        _openModuleSettingsCallback = openModuleSettingsCallback;

        SetFilterCommand = new RelayCommand(p => SelectedFilter = p?.ToString() ?? "all");
        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
        CloseInfoModalCommand = new RelayCommand(() => InspectedModule = null);

        _moduleManager.ModulesChanged += (_, _) => Dispatcher.UIThread.Post(RebuildFilteredList);
        _loc.LanguageChanged += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            foreach (var c in FilteredModules)
                c.RefreshLocalization();
        });

        RebuildFilteredList();
    }

    private async Task RefreshAsync()
    {
        StatusBanner = null;
        await _moduleManager.RefreshRegistryAsync();
        RebuildFilteredList();
    }

    private async Task InstallOrUpdateAsync(string moduleId)
    {
        StatusBanner = null;
        try
        {
            await _moduleManager.InstallOrUpdateModuleAsync(moduleId);
        }
        catch (Exception ex)
        {
            StatusBanner = ex.Message;
        }
    }

    public void RebuildFilteredList()
    {
        var query = _searchQuery.Trim();
        var items = _moduleManager.Modules
            .OrderByDescending(m => m.IsInstalled)
            .ThenBy(m => m.Manifest.Name, StringComparer.OrdinalIgnoreCase)
            .Where(m =>
            {
                if (_selectedFilter == "installed" && !m.IsInstalled) return false;
                if (_selectedFilter == "updates" && !m.HasUpdate) return false;
                if (!string.IsNullOrEmpty(query))
                {
                    var desc = m.Manifest.GetDescription(_loc.CurrentLanguage);
                    return m.Manifest.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                           desc.Contains(query, StringComparison.OrdinalIgnoreCase);
                }
                return true;
            })
            .ToList();

        FilteredModules.Clear();
        foreach (var entry in items)
        {
            FilteredModules.Add(new ModuleCardViewModel(
                entry,
                _loc,
                (id, enabled) => _moduleManager.SetModuleEnabled(id, enabled),
                _openModuleCallback,
                _openModuleSettingsCallback,
                InstallOrUpdateAsync,
                card => InspectedModule = card));
        }

        OnPropertyChanged(nameof(HasNoModules));
        OnPropertyChanged(nameof(UpdatesCount));
        OnPropertyChanged(nameof(HasUpdatesCount));
    }
}
