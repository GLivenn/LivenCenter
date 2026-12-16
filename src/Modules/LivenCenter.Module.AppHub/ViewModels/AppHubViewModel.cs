using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Threading;
using LivenCenter.Module.AppHub.Models;
using LivenCenter.Module.AppHub.Services;
using LivenCenter.SDK;

namespace LivenCenter.Module.AppHub.ViewModels;

public sealed class AppVariantOption
{
    public ApprovedAppEntry Entry { get; }
    public string Id => Entry.Id;
    public string Name => Entry.Name;
    public IImage LogoImage => AppLogoProvider.GetLogo(Entry.Id);

    public AppVariantOption(ApprovedAppEntry entry)
    {
        Entry = entry;
    }

    public override string ToString() => Name;
}

public sealed class CategoryFilterOption : INotifyPropertyChanged
{
    private string _label;

    public string Key { get; }
    public string Label
    {
        get => _label;
        set
        {
            if (_label != value)
            {
                _label = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
            }
        }
    }

    public CategoryFilterOption(string key, string label)
    {
        Key = key;
        _label = label;
    }

    public override string ToString() => Label;
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class SavedPresetItemViewModel
{
    public StoredPresetInfo Info { get; }
    public string FilePath => Info.FilePath;
    public string Name => Info.Preset.Name;
    public int AppCount => Info.Preset.Apps.Count;
    public string AppCountText { get; }
    public string ApplyLabel { get; }

    public SavedPresetItemViewModel(StoredPresetInfo info, bool isEnglish)
    {
        Info = info;
        AppCountText = isEnglish ? $"{AppCount} apps" : $"Приложений: {AppCount}";
        ApplyLabel = isEnglish ? "Load" : "Загрузить";
    }
}

public sealed class AppEntryItemViewModel : INotifyPropertyChanged
{
    private readonly AppCatalogRowDefinition _row;
    private readonly Dictionary<string, string> _customPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AppInstallStatus> _statuses = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _progressValues = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _progressIndeterminate = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Ru, string En)> _stageDetails = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _errors = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _installedVariantIds = new(StringComparer.OrdinalIgnoreCase);

    private AppVariantOption _selectedVariant;
    private bool _isSelected;
    private bool _isEnglish;

    public string RowId => _row.RowId;
    public AppCategory Category => _row.Category;
    public ObservableCollection<AppVariantOption> Variants { get; } = new();
    public bool HasVariants => Variants.Count > 1;
    public bool IsSingleApp => Variants.Count == 1;

    public string GroupLabel => _isEnglish
        ? (_row.GroupLabelEn ?? string.Empty)
        : (_row.GroupLabelRu ?? string.Empty);

    public bool HasGroupLabel => HasVariants && !string.IsNullOrWhiteSpace(GroupLabel);

    public AppVariantOption SelectedVariant
    {
        get => _selectedVariant;
        set
        {
            if (value == null || ReferenceEquals(_selectedVariant, value))
                return;

            _selectedVariant = value;
            NotifyActiveVariantChanged();
            VariantOrSelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ApprovedAppEntry Entry => _selectedVariant.Entry;
    public string Id => Entry.Id;
    public string Name => Entry.Name;
    public IImage LogoImage => AppLogoProvider.GetLogo(Entry.Id);
    public bool SupportsCustomPath => Entry.SupportsCustomPath;

    public string SourceBadgeText => Entry.Source switch
    {
        AppInstallSource.Winget => "winget",
        AppInstallSource.GitHubRelease => "GitHub SHA-256",
        AppInstallSource.OfficialWebPage => _isEnglish ? "Official site" : "Оф. сайт",
        _ => string.Empty
    };

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
                VariantOrSelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool IsAlreadyInstalled
    {
        get => _installedVariantIds.Contains(Id);
        set
        {
            var changed = value ? _installedVariantIds.Add(Id) : _installedVariantIds.Remove(Id);
            if (changed)
                OnPropertyChanged();
        }
    }

    public string CustomInstallPath
    {
        get => _customPaths.TryGetValue(Id, out var path) ? path : string.Empty;
        set
        {
            var clean = string.IsNullOrWhiteSpace(value)
                ? string.Empty
                : (AppInstallerEngine.ResolveSafeInstallDirectory(Entry, value) ?? value.Trim());

            var prev = CustomInstallPath;
            if (prev != clean)
            {
                if (string.IsNullOrEmpty(clean))
                    _customPaths.Remove(Id);
                else
                    _customPaths[Id] = clean;

                OnPropertyChanged();
                OnPropertyChanged(nameof(HasCustomPath));
                OnPropertyChanged(nameof(SublineText));
                OnPropertyChanged(nameof(HasSubline));
            }
        }
    }

    public bool HasCustomPath => SupportsCustomPath && !string.IsNullOrWhiteSpace(CustomInstallPath);

    public string SublineText
    {
        get
        {
            if (!SupportsCustomPath)
                return _isEnglish ? (Entry.PathNoteEn ?? "Fixed install path") : (Entry.PathNoteRu ?? "Путь фиксирован установщиком");
            if (HasCustomPath)
                return CustomInstallPath;
            return string.Empty;
        }
    }

    public bool HasSubline => !string.IsNullOrWhiteSpace(SublineText);

    public AppInstallStatus Status
    {
        get => _statuses.TryGetValue(Id, out var st) ? st : AppInstallStatus.Idle;
        set
        {
            if (Status != value)
            {
                _statuses[Id] = value;
                NotifyProgressAndStatusChanged();
            }
        }
    }

    public double ProgressPercent => _progressValues.TryGetValue(Id, out var pct) ? pct : 0;
    public bool IsProgressIndeterminate => _progressIndeterminate.TryGetValue(Id, out var ind) && ind;

    public string StageDetailText
    {
        get
        {
            if (_stageDetails.TryGetValue(Id, out var d))
            {
                var txt = _isEnglish ? d.En : d.Ru;
                if (!string.IsNullOrWhiteSpace(txt))
                    return txt;
            }
            return StatusText;
        }
    }

    public string ErrorMessage
    {
        get => _errors.TryGetValue(Id, out var msg) ? msg : string.Empty;
        set
        {
            var clean = value ?? string.Empty;
            if (ErrorMessage != clean)
            {
                _errors[Id] = clean;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasStatusText => Status != AppInstallStatus.Idle && !IsBusyStatus;
    public bool IsErrorStatus => Status == AppInstallStatus.Failed;
    public bool IsBusyStatus => Status is AppInstallStatus.Queued
        or AppInstallStatus.Resolving
        or AppInstallStatus.Downloading
        or AppInstallStatus.Verifying
        or AppInstallStatus.Installing;

    public bool ShowProgressSection => IsBusyStatus;
    public bool ShowRetryButton => IsErrorStatus;

    public string StatusText => Status switch
    {
        AppInstallStatus.Queued => _isEnglish ? "Queued..." : "В очереди...",
        AppInstallStatus.Resolving => _isEnglish ? "Resolving package..." : "Поиск пакета...",
        AppInstallStatus.Downloading => _isEnglish ? "Downloading..." : "Загрузка...",
        AppInstallStatus.Verifying => "SHA-256...",
        AppInstallStatus.Installing => _isEnglish ? "Installing..." : "Установка...",
        AppInstallStatus.Installed => _isEnglish ? "Installed" : "Установлено",
        AppInstallStatus.OpenedWebsite => _isEnglish ? "Site opened" : "Открыт сайт",
        AppInstallStatus.Cancelled => _isEnglish ? "Cancelled" : "Отменено",
        AppInstallStatus.Failed => _isEnglish ? "Error" : "Ошибка",
        _ => string.Empty
    };

    public string InstalledPillText => _isEnglish ? "Installed" : "Установлено";
    public string FolderButtonText => _isEnglish ? "Path..." : "Папка...";
    public string RetryButtonText => _isEnglish ? "Retry" : "Повторить";

    public event EventHandler? VariantOrSelectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public AppEntryItemViewModel(AppCatalogRowDefinition row, bool isEnglish)
    {
        _row = row;
        _isEnglish = isEnglish;
        foreach (var variant in row.Variants)
            Variants.Add(new AppVariantOption(variant));
        _selectedVariant = Variants[0];
    }

    public void ApplyProgress(string variantId, InstallProgressInfo info)
    {
        _statuses[variantId] = info.Status;
        _progressValues[variantId] = info.Percent;
        _progressIndeterminate[variantId] = info.IsIndeterminate;
        _stageDetails[variantId] = (info.DetailRu, info.DetailEn);

        if (variantId.Equals(Id, StringComparison.OrdinalIgnoreCase))
            NotifyProgressAndStatusChanged();
    }

    public void SetVariantError(string variantId, AppInstallStatus status, string errorMessage)
    {
        _statuses[variantId] = status;
        _progressValues[variantId] = 0;
        _progressIndeterminate[variantId] = false;
        _stageDetails.Remove(variantId);
        _errors[variantId] = errorMessage ?? string.Empty;

        if (variantId.Equals(Id, StringComparison.OrdinalIgnoreCase))
        {
            NotifyProgressAndStatusChanged();
            OnPropertyChanged(nameof(ErrorMessage));
            OnPropertyChanged(nameof(HasError));
        }
    }

    public void ClearVariantProgress(string variantId)
    {
        _errors[variantId] = string.Empty;
        _progressValues[variantId] = 0;
        _progressIndeterminate[variantId] = true;
        _stageDetails.Remove(variantId);
        _statuses[variantId] = AppInstallStatus.Queued;

        if (variantId.Equals(Id, StringComparison.OrdinalIgnoreCase))
        {
            NotifyProgressAndStatusChanged();
            OnPropertyChanged(nameof(ErrorMessage));
            OnPropertyChanged(nameof(HasError));
        }
    }

    public void UpdateInstalledSet(HashSet<string> detectedIds)
    {
        _installedVariantIds.Clear();
        foreach (var v in Variants)
        {
            if (detectedIds.Contains(v.Id))
                _installedVariantIds.Add(v.Id);
        }
        OnPropertyChanged(nameof(IsAlreadyInstalled));
    }

    public void ApplyDefaultInstallRoot(string defaultRoot)
    {
        foreach (var v in Variants)
        {
            if (!v.Entry.SupportsCustomPath) continue;
            if (string.IsNullOrWhiteSpace(defaultRoot))
                _customPaths.Remove(v.Id);
            else
                _customPaths[v.Id] = AppInstallerEngine.ResolveSafeInstallDirectory(v.Entry, defaultRoot) ?? string.Empty;
        }
        OnPropertyChanged(nameof(CustomInstallPath));
        OnPropertyChanged(nameof(HasCustomPath));
        OnPropertyChanged(nameof(SublineText));
        OnPropertyChanged(nameof(HasSubline));
    }

    public bool TrySelectVariantById(string appId)
    {
        var match = Variants.FirstOrDefault(v => v.Id.Equals(appId, StringComparison.OrdinalIgnoreCase));
        if (match == null)
            return false;
        SelectedVariant = match;
        return true;
    }

    public bool MatchesQuery(string query, bool autoSelectMatchingVariant = true)
    {
        if (string.IsNullOrWhiteSpace(query))
            return true;

        var q = query.Trim();
        if (Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            Id.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            GroupLabel.Contains(q, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var variantMatch = Variants.FirstOrDefault(v =>
            v.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            v.Id.Contains(q, StringComparison.OrdinalIgnoreCase));

        if (variantMatch != null)
        {
            if (autoSelectMatchingVariant && !ReferenceEquals(_selectedVariant, variantMatch))
                SelectedVariant = variantMatch;
            return true;
        }

        return false;
    }

    public void SetLanguage(bool isEnglish)
    {
        if (_isEnglish != isEnglish)
        {
            _isEnglish = isEnglish;
            OnPropertyChanged(nameof(GroupLabel));
            OnPropertyChanged(nameof(HasGroupLabel));
            OnPropertyChanged(nameof(SourceBadgeText));
            OnPropertyChanged(nameof(SublineText));
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(StageDetailText));
            OnPropertyChanged(nameof(InstalledPillText));
            OnPropertyChanged(nameof(FolderButtonText));
            OnPropertyChanged(nameof(RetryButtonText));
        }
    }

    private void NotifyProgressAndStatusChanged()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(IsProgressIndeterminate));
        OnPropertyChanged(nameof(StageDetailText));
        OnPropertyChanged(nameof(HasStatusText));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(IsErrorStatus));
        OnPropertyChanged(nameof(IsBusyStatus));
        OnPropertyChanged(nameof(ShowProgressSection));
        OnPropertyChanged(nameof(ShowRetryButton));
    }

    private void NotifyActiveVariantChanged()
    {
        OnPropertyChanged(nameof(SelectedVariant));
        OnPropertyChanged(nameof(Entry));
        OnPropertyChanged(nameof(Id));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(LogoImage));
        OnPropertyChanged(nameof(SupportsCustomPath));
        OnPropertyChanged(nameof(SourceBadgeText));
        OnPropertyChanged(nameof(IsAlreadyInstalled));
        OnPropertyChanged(nameof(CustomInstallPath));
        OnPropertyChanged(nameof(HasCustomPath));
        OnPropertyChanged(nameof(SublineText));
        OnPropertyChanged(nameof(HasSubline));
        NotifyProgressAndStatusChanged();
        OnPropertyChanged(nameof(ErrorMessage));
        OnPropertyChanged(nameof(HasError));
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class AppHubViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IHostContext _host;
    private readonly AppHubConfigStore _configStore;
    private readonly AppInstallerEngine _engine;

    // Two completely independent row sets: Install tab rows vs Preset tab rows!
    private readonly List<AppEntryItemViewModel> _installRows = new();
    private readonly List<AppEntryItemViewModel> _presetRows = new();
    private CancellationTokenSource? _batchCts;

    private AppHubSection _activeSection = AppHubSection.Install;
    private bool _isInnerSidebarExpanded = true;
    private string _searchQuery = string.Empty;
    private CategoryFilterOption _selectedCategoryOption;
    private string _presetNameInput = string.Empty;
    private bool _isInstalling;
    private bool _isInstallConfirmOpen;
    private bool _confirmTargetIsPreset;
    private string _statusBanner = string.Empty;
    private string _presetStatusBanner = string.Empty;

    public ObservableCollection<AppEntryItemViewModel> VisibleApps { get; } = new();
    public ObservableCollection<AppEntryItemViewModel> PresetRows { get; } = new();
    public ObservableCollection<SavedPresetItemViewModel> SavedPresets { get; } = new();
    public ObservableCollection<CategoryFilterOption> CategoryOptions { get; } = new();
    public ObservableCollection<string> ConfirmAppNames { get; } = new();
    public UninstallerViewModel Uninstaller { get; }

    private bool IsEn => string.Equals(_host.CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);

    // Inner Sidebar properties
    public bool IsInnerSidebarExpanded
    {
        get => _isInnerSidebarExpanded;
        set
        {
            if (_isInnerSidebarExpanded != value)
            {
                _isInnerSidebarExpanded = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(InnerSidebarWidth));
                OnPropertyChanged(nameof(ShowPresetsCountBadge));
            }
        }
    }

    public double InnerSidebarWidth => _isInnerSidebarExpanded ? 204 : 64;

    public AppHubSection ActiveSection
    {
        get => _activeSection;
        set
        {
            if (_activeSection != value)
            {
                _activeSection = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsInstallTabActive));
                OnPropertyChanged(nameof(IsUninstallTabActive));
                OnPropertyChanged(nameof(IsPresetsTabActive));
                if (_activeSection == AppHubSection.Uninstall)
                    Uninstaller.EnsureLoaded();
            }
        }
    }

    public bool IsInstallTabActive => _activeSection == AppHubSection.Install;
    public bool IsUninstallTabActive => _activeSection == AppHubSection.Uninstall;
    public bool IsPresetsTabActive => _activeSection == AppHubSection.Presets;

    // Sidebar Labels
    public string TitleText => "AppHub";
    public string NavInstallLabel => IsEn ? "Install" : "Установка";
    public string NavUninstallLabel => IsEn ? "Uninstall" : "Удаление";
    public string NavPresetsLabel => IsEn ? "Presets" : "Пресет";
    public string SettingsTooltip => IsEn ? "AppHub Settings" : "Настройки AppHub";
    public string ToggleSidebarTooltip => IsEn ? "Toggle AppHub menu" : "Свернуть/развернуть меню";

    // Install Tab Search & Category Dropdown
    public string SearchWatermark => IsEn ? "Search apps..." : "Поиск приложений...";
    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            var clean = value ?? string.Empty;
            if (_searchQuery != clean)
            {
                _searchQuery = clean;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasSearchQuery));
                RebuildVisibleApps();
            }
        }
    }
    public bool HasSearchQuery => !string.IsNullOrWhiteSpace(_searchQuery);

    public CategoryFilterOption SelectedCategoryOption
    {
        get => _selectedCategoryOption;
        set
        {
            if (value != null && !ReferenceEquals(_selectedCategoryOption, value))
            {
                _selectedCategoryOption = value;
                OnPropertyChanged();
                RebuildVisibleApps();
            }
        }
    }

    public bool HasNoVisibleApps => VisibleApps.Count == 0;
    public string EmptySearchText => IsEn ? "No matching applications" : "Ничего не найдено";

    // Install Tab Selection State (independent of Presets!)
    public int SelectedCount => _installRows.Count(a => a.IsSelected);
    public bool CanInstallSelected => !IsInstalling && SelectedCount > 0;
    public string InstallButtonLabel => SelectedCount > 0
        ? (IsEn ? $"Install ({SelectedCount})" : $"Установить ({SelectedCount})")
        : (IsEn ? "Install" : "Установить");

    // Presets Tab Independent State!
    public string PresetsTitle => IsEn ? "Installation Preset" : "Пресет установки";
    public string PresetNameWatermark => IsEn ? "Preset name (e.g. Clean Win11)..." : "Название пресета (например, Мой ПК)...";
    public string PresetNameInput
    {
        get => _presetNameInput;
        set
        {
            if (_presetNameInput != value)
            {
                _presetNameInput = value ?? string.Empty;
                OnPropertyChanged();
            }
        }
    }

    public int PresetSelectedCount => _presetRows.Count(a => a.IsSelected);
    public bool HasPresetSelection => PresetSelectedCount > 0;
    public bool ShowPresetsCountBadge => IsInnerSidebarExpanded && HasPresetSelection;
    public bool CanSavePreset => PresetSelectedCount > 0;
    public bool CanInstallPreset => !IsInstalling && PresetSelectedCount > 0;
    public bool HasSavedPresets => SavedPresets.Count > 0;

    public string SaveLocalPresetLabel => IsEn ? "Save" : "Сохранить";
    public string ExportPresetLabel => IsEn ? "Export .json" : "Экспорт .json";
    public string ImportPresetLabel => IsEn ? "Import .json" : "Импорт .json";
    public string ClearPresetLabel => IsEn ? "Clear" : "Сбросить";
    public string SavedPresetsHeading => IsEn ? "Saved presets" : "Сохранённые пресеты";
    public string PresetAppsHeading => IsEn
        ? $"Preset apps ({PresetSelectedCount} selected)"
        : $"Состав пресета (выбрано: {PresetSelectedCount})";
    public string InstallPresetButtonLabel => PresetSelectedCount > 0
        ? (IsEn ? $"Install preset ({PresetSelectedCount})" : $"Установить пресет ({PresetSelectedCount})")
        : (IsEn ? "Install preset" : "Установить пресет");
    public string CancelInstallLabel => IsEn ? "Stop" : "Остановить";

    // UAC Confirmation Modal labels
    public string ConfirmTitle => IsEn ? "Confirm Installation" : "Подтверждение установки";
    public string ConfirmUacMessage => SingleElevationMode
        ? (IsEn
            ? "Single UAC mode is enabled (risk): Windows will ask for Administrator permission once after all verified installers are downloaded."
            : "Включён режим единого подтверждения UAC (риск): после загрузки и проверки SHA-256 Windows запросит права администратора один раз для всей очереди.")
        : (IsEn
            ? "Over the next minute you will need to confirm installation of the selected applications in Windows UAC prompts."
            : "В течение минуты вам потребуется подтвердить установку выбранных приложений в окнах Windows.");
    public string ConfirmCancelLabel => IsEn ? "Cancel" : "Отмена";
    public string ConfirmStartLabel => IsEn ? "Start installation" : "Начать установку";

    // Settings Modal labels
    public string SecuritySectionLabel => IsEn ? "Installation Security (UAC)" : "Безопасность установки (UAC)";
    public string SingleElevationLabel => IsEn ? "Single UAC prompt (risk)" : "Единое подтверждение UAC (риск)";
    public string SingleElevationWarning => IsEn
        ? "Disabled by default for your security. Each app normally prompts Windows UAC individually so you can verify every publisher. Enabling this runs all downloaded verified installers inside one elevated session."
        : "По умолчанию выключено ради безопасности: каждое приложение запрашивает подтверждение Windows отдельно. Включение этой опции запускает всю очередь с правами администратора без отдельных запросов — используйте на свой риск.";
    public string PathsSectionLabel => IsEn ? "Default Install Folder" : "Папка установки по умолчанию";
    public string DefaultRootHint => IsEn
        ? "A dedicated subfolder is automatically created for each app inside this folder"
        : "Внутри этой папки автоматически создаётся отдельная папка для каждого приложения";
    public string DefaultRootDisplay => string.IsNullOrWhiteSpace(_configStore.Config.DefaultInstallRoot)
        ? (IsEn ? "System default" : "По умолчанию (система)")
        : _configStore.Config.DefaultInstallRoot;
    public string PickRootLabel => IsEn ? "Choose..." : "Выбрать...";
    public string ResetRootLabel => IsEn ? "Reset" : "Сбросить";
    public string NetworkSectionLabel => IsEn ? "Network & Downloads" : "Сеть и загрузка установщиков";
    public string UseGlobalProxyLabel => IsEn ? "Use LivenCenter global proxy" : "Использовать глобальный прокси LivenCenter";

    public bool IsInstalling
    {
        get => _isInstalling;
        private set
        {
            if (_isInstalling != value)
            {
                _isInstalling = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanInstallSelected));
                OnPropertyChanged(nameof(CanInstallPreset));
            }
        }
    }

    public bool IsInstallConfirmOpen
    {
        get => _isInstallConfirmOpen;
        set
        {
            if (_isInstallConfirmOpen != value)
            {
                _isInstallConfirmOpen = value;
                OnPropertyChanged();
            }
        }
    }

    public bool SingleElevationMode
    {
        get => _configStore.Config.SingleElevationMode;
        set
        {
            if (_configStore.Config.SingleElevationMode != value)
            {
                _configStore.Config.SingleElevationMode = value;
                _configStore.SaveConfig();
                OnPropertyChanged();
                OnPropertyChanged(nameof(ConfirmUacMessage));
            }
        }
    }

    public bool UseGlobalProxy
    {
        get => _configStore.Config.UseGlobalProxy;
        set
        {
            if (_configStore.Config.UseGlobalProxy != value)
            {
                _configStore.Config.UseGlobalProxy = value;
                _configStore.SaveConfig();
                OnPropertyChanged();
            }
        }
    }

    public string StatusBanner
    {
        get => _statusBanner;
        set
        {
            if (_statusBanner != value)
            {
                _statusBanner = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasStatusBanner));
            }
        }
    }
    public bool HasStatusBanner => !string.IsNullOrWhiteSpace(_statusBanner);

    public string PresetStatusBanner
    {
        get => _presetStatusBanner;
        set
        {
            if (_presetStatusBanner != value)
            {
                _presetStatusBanner = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasPresetStatusBanner));
            }
        }
    }
    public bool HasPresetStatusBanner => !string.IsNullOrWhiteSpace(_presetStatusBanner);

    public ICommand ToggleInnerSidebarCommand { get; }
    public ICommand SetSectionCommand { get; }
    public ICommand OpenSettingsModalCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand ClearPresetSelectionCommand { get; }
    public ICommand SaveLocalPresetCommand { get; }
    public ICommand ApplySavedPresetCommand { get; }
    public ICommand DeleteSavedPresetCommand { get; }
    public ICommand RequestInstallCommand { get; }
    public ICommand RequestPresetInstallCommand { get; }
    public ICommand RetrySingleItemCommand { get; }
    public ICommand CancelConfirmCommand { get; }
    public ICommand ConfirmStartInstallCommand { get; }
    public ICommand CancelInstallCommand { get; }
    public ICommand ClearItemPathCommand { get; }
    public ICommand ResetDefaultRootCommand { get; }

    public AppHubViewModel(IHostContext host, bool probeInstalledOnStart = true)
    {
        _host = host;
        _configStore = new AppHubConfigStore(host.ModuleDirectory);
        _engine = new AppInstallerEngine(host);
        Uninstaller = new UninstallerViewModel(host);

        CategoryOptions.Add(new CategoryFilterOption("all", IsEn ? "All" : "Все"));
        CategoryOptions.Add(new CategoryFilterOption("browsers", IsEn ? "Browsers" : "Браузеры"));
        CategoryOptions.Add(new CategoryFilterOption("social", IsEn ? "Social & Games" : "Общение и игры"));
        CategoryOptions.Add(new CategoryFilterOption("music", IsEn ? "Music" : "Музыка"));
        CategoryOptions.Add(new CategoryFilterOption("vpn", "VPN"));
        CategoryOptions.Add(new CategoryFilterOption("creative", IsEn ? "Creative" : "Креатив"));
        _selectedCategoryOption = CategoryOptions[0];

        // Build completely independent Install tab rows & Preset tab rows
        foreach (var rowDef in ApprovedCatalog.Rows)
        {
            var installRow = new AppEntryItemViewModel(rowDef, IsEn);
            if (!string.IsNullOrWhiteSpace(_configStore.Config.DefaultInstallRoot))
                installRow.ApplyDefaultInstallRoot(_configStore.Config.DefaultInstallRoot);
            installRow.VariantOrSelectionChanged += (_, _) => NotifyInstallSelectionChanged();
            _installRows.Add(installRow);

            var presetRow = new AppEntryItemViewModel(rowDef, IsEn);
            if (!string.IsNullOrWhiteSpace(_configStore.Config.DefaultInstallRoot))
                presetRow.ApplyDefaultInstallRoot(_configStore.Config.DefaultInstallRoot);
            presetRow.VariantOrSelectionChanged += (_, _) => NotifyPresetSelectionChanged();
            _presetRows.Add(presetRow);
            PresetRows.Add(presetRow);
        }

        ToggleInnerSidebarCommand = new SimpleCommand(_ => IsInnerSidebarExpanded = !IsInnerSidebarExpanded);
        SetSectionCommand = new SimpleCommand(p => SetSection(p?.ToString() ?? "install"));
        OpenSettingsModalCommand = new SimpleCommand(_ => _host.RequestOpenModuleSettings());
        ClearSearchCommand = new SimpleCommand(_ => SearchQuery = string.Empty);
        ClearPresetSelectionCommand = new SimpleCommand(_ => ClearPresetSelection());
        SaveLocalPresetCommand = new SimpleCommand(_ => SaveCurrentAsLocalPreset());
        ApplySavedPresetCommand = new SimpleCommand(p => { if (p is SavedPresetItemViewModel sp) ApplyImportedPreset(sp.Info.Preset); });
        DeleteSavedPresetCommand = new SimpleCommand(p =>
        {
            if (p is SavedPresetItemViewModel sp)
            {
                _configStore.DeleteLocalPreset(sp.FilePath);
                ReloadSavedPresets();
            }
        });
        RequestInstallCommand = new SimpleCommand(_ => OpenConfirmDialog(forPreset: false));
        RequestPresetInstallCommand = new SimpleCommand(_ => OpenConfirmDialog(forPreset: true));
        RetrySingleItemCommand = new SimpleCommand(p => { if (p is AppEntryItemViewModel item && !IsInstalling) _ = RetrySingleItemAsync(item); });
        CancelConfirmCommand = new SimpleCommand(_ => IsInstallConfirmOpen = false);
        ConfirmStartInstallCommand = new SimpleCommand(_ => _ = ExecuteSelectedInstallsAsync());
        CancelInstallCommand = new SimpleCommand(_ => CancelActiveInstall());
        ClearItemPathCommand = new SimpleCommand(p => { if (p is AppEntryItemViewModel item) item.CustomInstallPath = string.Empty; });
        ResetDefaultRootCommand = new SimpleCommand(_ => SetDefaultInstallRoot(string.Empty));

        _host.LanguageChanged += (_, _) => Dispatcher.UIThread.Post(RefreshLocalization);

        RebuildVisibleApps();
        ReloadSavedPresets();
        if (probeInstalledOnStart)
            _ = ProbeInstalledAppsAsync();
    }

    public IReadOnlyList<AppEntryItemViewModel> AllRows => _installRows;
    public IReadOnlyList<AppEntryItemViewModel> AllPresetRows => _presetRows;

    public void SetSection(string key)
    {
        ActiveSection = key.ToLowerInvariant() switch
        {
            "uninstall" => AppHubSection.Uninstall,
            "presets" => AppHubSection.Presets,
            _ => AppHubSection.Install
        };
    }

    public void SetDefaultInstallRoot(string rootDir)
    {
        _configStore.Config.DefaultInstallRoot = rootDir?.Trim() ?? string.Empty;
        _configStore.SaveConfig();
        foreach (var row in _installRows)
            row.ApplyDefaultInstallRoot(_configStore.Config.DefaultInstallRoot);
        foreach (var row in _presetRows)
            row.ApplyDefaultInstallRoot(_configStore.Config.DefaultInstallRoot);
        OnPropertyChanged(nameof(DefaultRootDisplay));
    }

    /// <summary>
    /// Builds a preset strictly from the independent Preset tab rows (never touches Install tab!).
    /// </summary>
    public AppPresetFile BuildPresetFromSelection(string? name = null)
    {
        var finalName = string.IsNullOrWhiteSpace(name)
            ? (string.IsNullOrWhiteSpace(_presetNameInput) ? "LivenCenter Preset" : _presetNameInput.Trim())
            : name.Trim();

        var preset = new AppPresetFile
        {
            SchemaVersion = 1,
            Name = finalName,
            CreatedAtUtc = DateTime.UtcNow
        };
        foreach (var app in _presetRows.Where(a => a.IsSelected))
        {
            preset.Apps.Add(new PresetAppEntry
            {
                AppId = app.Id,
                CustomPath = app.SupportsCustomPath && app.HasCustomPath ? app.CustomInstallPath : null
            });
        }
        return preset;
    }

    public void SaveCurrentAsLocalPreset()
    {
        if (PresetSelectedCount == 0) return;
        var preset = BuildPresetFromSelection();
        _configStore.SaveLocalPreset(preset);
        ReloadSavedPresets();
        PresetStatusBanner = IsEn
            ? $"Preset \"{preset.Name}\" saved ({preset.Apps.Count} apps)."
            : $"Пресет «{preset.Name}» сохранён (приложений: {preset.Apps.Count}).";
    }

    /// <summary>
    /// Applies an imported or saved preset strictly to the independent Preset tab rows (Install tab stays untouched!).
    /// </summary>
    public void ApplyImportedPreset(AppPresetFile preset)
    {
        PresetStatusBanner = string.Empty;
        var map = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in preset.Apps)
        {
            if (!string.IsNullOrWhiteSpace(entry.AppId))
                map[entry.AppId] = entry.CustomPath;
        }

        var matched = 0;
        foreach (var row in _presetRows)
        {
            var matchedVariant = row.Variants.FirstOrDefault(v => map.ContainsKey(v.Id));
            if (matchedVariant != null)
            {
                row.SelectedVariant = matchedVariant;
                row.IsSelected = true;
                var customPath = map[matchedVariant.Id];
                row.CustomInstallPath = row.SupportsCustomPath && !string.IsNullOrWhiteSpace(customPath)
                    ? customPath
                    : string.Empty;
                matched++;
            }
            else
            {
                row.IsSelected = false;
            }
        }

        if (!string.IsNullOrWhiteSpace(preset.Name))
            PresetNameInput = preset.Name;

        NotifyPresetSelectionChanged();
        PresetStatusBanner = IsEn
            ? $"Preset \"{preset.Name}\" loaded: {matched} app(s) selected."
            : $"Пресет «{preset.Name}» загружен: выбрано приложений — {matched}.";
    }

    private void ReloadSavedPresets()
    {
        SavedPresets.Clear();
        foreach (var info in _configStore.ListLocalPresets())
            SavedPresets.Add(new SavedPresetItemViewModel(info, IsEn));
        OnPropertyChanged(nameof(HasSavedPresets));
    }

    private void RebuildVisibleApps()
    {
        VisibleApps.Clear();
        var catKey = _selectedCategoryOption?.Key ?? "all";
        foreach (var row in _installRows)
        {
            var catMatch = catKey switch
            {
                "browsers" => row.Category == AppCategory.Browsers,
                "social" => row.Category == AppCategory.SocialGaming,
                "music" => row.Category == AppCategory.Music,
                "vpn" => row.Category == AppCategory.VpnProxy,
                "creative" => row.Category == AppCategory.Creative,
                _ => true
            };
            if (!catMatch)
                continue;

            if (!row.MatchesQuery(_searchQuery, autoSelectMatchingVariant: true))
                continue;

            VisibleApps.Add(row);
        }
        OnPropertyChanged(nameof(HasNoVisibleApps));
    }

    private void ClearPresetSelection()
    {
        PresetStatusBanner = string.Empty;
        foreach (var row in _presetRows)
            row.IsSelected = false;
        NotifyPresetSelectionChanged();
    }

    private void OpenConfirmDialog(bool forPreset)
    {
        _confirmTargetIsPreset = forPreset;
        var sourceRows = forPreset ? _presetRows : _installRows;
        var selected = sourceRows.Where(a => a.IsSelected).ToList();
        if (selected.Count == 0)
            return;

        if (forPreset) PresetStatusBanner = string.Empty;
        else StatusBanner = string.Empty;

        ConfirmAppNames.Clear();
        foreach (var s in selected)
            ConfirmAppNames.Add(s.Name);

        OnPropertyChanged(nameof(ConfirmUacMessage));
        IsInstallConfirmOpen = true;
    }

    private async Task RetrySingleItemAsync(AppEntryItemViewModel item)
    {
        if (IsInstalling) return;
        IsInstalling = true;
        _batchCts = new CancellationTokenSource();
        try
        {
            item.ClearVariantProgress(item.Id);
            await InstallOneItemAsync(item, _batchCts.Token);
        }
        finally
        {
            IsInstalling = false;
            _batchCts?.Dispose();
            _batchCts = null;
        }
    }

    private async Task ExecuteSelectedInstallsAsync()
    {
        IsInstallConfirmOpen = false;
        if (IsInstalling) return;

        var sourceRows = _confirmTargetIsPreset ? _presetRows : _installRows;
        var selected = sourceRows.Where(a => a.IsSelected).ToList();
        if (selected.Count == 0)
            return;

        IsInstalling = true;
        if (_confirmTargetIsPreset) PresetStatusBanner = string.Empty;
        else StatusBanner = string.Empty;

        _batchCts = new CancellationTokenSource();
        var ct = _batchCts.Token;

        foreach (var item in selected)
            item.ClearVariantProgress(item.Id);

        try
        {
            if (_configStore.Config.SingleElevationMode)
            {
                var wingetItems = selected.Where(s => s.Entry.Source == AppInstallSource.Winget).ToList();
                var otherItems = selected.Where(s => s.Entry.Source != AppInstallSource.Winget).ToList();

                var prepared = new List<(AppEntryItemViewModel Row, ApprovedAppEntry Entry, string InstallerPath, string InstallerType, string? SafeDir)>();
                foreach (var w in wingetItems)
                {
                    if (ct.IsCancellationRequested)
                    {
                        w.SetVariantError(w.Id, AppInstallStatus.Cancelled, string.Empty);
                        continue;
                    }
                    var targetEntry = w.Entry;
                    try
                    {
                        var prog = new Progress<InstallProgressInfo>(info => Dispatcher.UIThread.Post(() => w.ApplyProgress(targetEntry.Id, info)));
                        var (path, type, safeDir) = await _engine.PrepareVerifiedInstallerAsync(targetEntry, w.CustomInstallPath, _configStore.Config, prog, ct).ConfigureAwait(false);
                        prepared.Add((w, targetEntry, path, type, safeDir));
                    }
                    catch (OperationCanceledException)
                    {
                        Dispatcher.UIThread.Post(() => w.SetVariantError(targetEntry.Id, AppInstallStatus.Cancelled, string.Empty));
                    }
                    catch (Exception ex)
                    {
                        _host.LogError("AppHub", $"Download/verify failed for {targetEntry.Name}", ex);
                        Dispatcher.UIThread.Post(() => w.SetVariantError(targetEntry.Id, AppInstallStatus.Failed, FormatFriendlyError(ex)));
                    }
                }

                if (prepared.Count > 0)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        foreach (var p in prepared)
                            p.Row.ApplyProgress(p.Entry.Id, new InstallProgressInfo(AppInstallStatus.Installing, 90, true, "Установка (единый UAC)...", "Installing (single UAC)..."));
                    });

                    try
                    {
                        var batchPayload = prepared.Select(p => (p.Entry, p.InstallerPath, p.InstallerType, p.SafeDir)).ToList();
                        await _engine.RunElevatedVerifiedBatchAsync(batchPayload, ct).ConfigureAwait(false);
                        var detected = await _engine.DetectInstalledAppIdsAsync(ct).ConfigureAwait(false);
                        Dispatcher.UIThread.Post(() =>
                        {
                            foreach (var p in prepared)
                            {
                                p.Row.ApplyProgress(p.Entry.Id, new InstallProgressInfo(AppInstallStatus.Installed, 100, false, "Установлено", "Installed"));
                                SyncInstalledBadge(p.Entry.Id, detected.Contains(p.Entry.Id) || true);
                            }
                        });
                    }
                    catch (Exception ex)
                    {
                        var msg = FormatFriendlyError(ex);
                        Dispatcher.UIThread.Post(() =>
                        {
                            foreach (var p in prepared)
                                p.Row.SetVariantError(p.Entry.Id, AppInstallStatus.Failed, msg);
                        });
                    }
                }

                foreach (var item in otherItems)
                    await InstallOneItemAsync(item, ct);
            }
            else
            {
                foreach (var item in selected)
                {
                    if (ct.IsCancellationRequested)
                    {
                        item.SetVariantError(item.Id, AppInstallStatus.Cancelled, string.Empty);
                        continue;
                    }
                    await InstallOneItemAsync(item, ct);
                }
            }
        }
        finally
        {
            IsInstalling = false;
            _batchCts?.Dispose();
            _batchCts = null;
        }
    }

    private async Task InstallOneItemAsync(AppEntryItemViewModel item, CancellationToken ct)
    {
        var targetEntry = item.Entry;
        var targetPath = item.CustomInstallPath;
        try
        {
            var progress = new Progress<InstallProgressInfo>(info =>
                Dispatcher.UIThread.Post(() => item.ApplyProgress(targetEntry.Id, info)));

            var result = await _engine.InstallSingleAsync(targetEntry, targetPath, _configStore.Config, progress, ct).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                if (result == AppInstallStatus.Installed)
                {
                    item.ApplyProgress(targetEntry.Id, new InstallProgressInfo(AppInstallStatus.Installed, 100, false, "Установлено", "Installed"));
                    SyncInstalledBadge(targetEntry.Id, true);
                }
                else if (result == AppInstallStatus.OpenedWebsite)
                {
                    item.ApplyProgress(targetEntry.Id, new InstallProgressInfo(AppInstallStatus.OpenedWebsite, 100, false, "Открыт сайт", "Site opened"));
                }
            });
        }
        catch (UserCancelledUacException ex)
        {
            Dispatcher.UIThread.Post(() => item.SetVariantError(targetEntry.Id, AppInstallStatus.Failed, FormatFriendlyError(ex)));
        }
        catch (OperationCanceledException)
        {
            Dispatcher.UIThread.Post(() => item.SetVariantError(targetEntry.Id, AppInstallStatus.Cancelled, string.Empty));
        }
        catch (Exception ex)
        {
            _host.LogError("AppHub", $"Install failed for {targetEntry.Name}", ex);
            Dispatcher.UIThread.Post(() => item.SetVariantError(targetEntry.Id, AppInstallStatus.Failed, FormatFriendlyError(ex)));
        }
    }

    private string FormatFriendlyError(Exception ex)
    {
        if (ex is UserCancelledUacException)
            return IsEn ? "Cancelled in Windows UAC prompt." : "Установка отменена в окне подтверждения Windows (UAC).";
        if (ex is TimeoutException)
            return ex.Message;
        if (ex is HttpRequestException httpEx)
            return IsEn ? $"Network error: {httpEx.Message}" : $"Ошибка сети при загрузке: {httpEx.Message}";
        return ex.Message;
    }

    private void SyncInstalledBadge(string appId, bool installed)
    {
        foreach (var row in _installRows.Concat(_presetRows))
        {
            if (row.Id.Equals(appId, StringComparison.OrdinalIgnoreCase))
                row.IsAlreadyInstalled = installed;
        }
    }

    private void CancelActiveInstall()
    {
        try { _batchCts?.Cancel(); } catch { }
    }

    private async Task ProbeInstalledAppsAsync()
    {
        var ids = await _engine.DetectInstalledAppIdsAsync().ConfigureAwait(false);
        if (ids.Count == 0) return;

        Dispatcher.UIThread.Post(() =>
        {
            foreach (var row in _installRows)
                row.UpdateInstalledSet(ids);
            foreach (var row in _presetRows)
                row.UpdateInstalledSet(ids);
        });
    }

    private void NotifyInstallSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(CanInstallSelected));
        OnPropertyChanged(nameof(InstallButtonLabel));
    }

    private void NotifyPresetSelectionChanged()
    {
        OnPropertyChanged(nameof(PresetSelectedCount));
        OnPropertyChanged(nameof(HasPresetSelection));
        OnPropertyChanged(nameof(ShowPresetsCountBadge));
        OnPropertyChanged(nameof(CanSavePreset));
        OnPropertyChanged(nameof(CanInstallPreset));
        OnPropertyChanged(nameof(PresetAppsHeading));
        OnPropertyChanged(nameof(InstallPresetButtonLabel));
    }

    private void RefreshLocalization()
    {
        foreach (var row in _installRows)
            row.SetLanguage(IsEn);
        foreach (var row in _presetRows)
            row.SetLanguage(IsEn);

        foreach (var opt in CategoryOptions)
        {
            opt.Label = opt.Key switch
            {
                "browsers" => IsEn ? "Browsers" : "Браузеры",
                "social" => IsEn ? "Social & Games" : "Общение и игры",
                "music" => IsEn ? "Music" : "Музыка",
                "vpn" => "VPN",
                "creative" => IsEn ? "Creative" : "Креатив",
                _ => IsEn ? "All" : "Все"
            };
        }

        ReloadSavedPresets();
        Uninstaller.RefreshLocalization();
        OnPropertyChanged(string.Empty);
    }

    public void Dispose()
    {
        Uninstaller.Dispose();
        try { _batchCts?.Cancel(); } catch { }
        _batchCts?.Dispose();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private sealed class SimpleCommand : ICommand
    {
        private readonly Action<object?> _run;
        public SimpleCommand(Action<object?> run) => _run = run;
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => _run(parameter);
    }
}
