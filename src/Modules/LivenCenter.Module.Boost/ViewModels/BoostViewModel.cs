using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Threading;
using LivenCenter.Module.Boost.Models;
using LivenCenter.Module.Boost.Services;
using LivenCenter.SDK;

namespace LivenCenter.Module.Boost.ViewModels;

public sealed class TweakItemViewModel : INotifyPropertyChanged
{
    private bool _isCurrentlyApplied;
    private bool _isSelected;
    private bool _isEn;
    private readonly SystemEnvironmentInfo _env;
    private readonly bool _isSupported;
    private readonly string _unsupportedRu;
    private readonly string _unsupportedEn;

    public TweakDefinition Def { get; }
    public string Id => Def.Id;
    public BoostSectionGroup Group => Def.Group;
    public BoostRiskLevel Risk => Def.Risk;
    public BoostImpactLevel Impact => Def.Impact;

    public string SubGroup => _isEn ? Def.SubGroupEn : Def.SubGroupRu;
    public string Title => _isEn ? Def.TitleEn : Def.TitleRu;
    public string Description => _isEn ? Def.DescriptionEn : Def.DescriptionRu;
    public string WhatBreaks => _isEn ? Def.WhatBreaksEn : Def.WhatBreaksRu;
    public string WhatBreaksLabel => _isEn ? "Side effects:" : "Что изменится / отключится:";
    public string SourceTag => Def.SourceTag;

    public bool IsSupportedOnThisPc => _isSupported;
    public string UnsupportedReason => _isSupported
        ? string.Empty
        : (_isEn ? $"Unavailable: {_unsupportedEn}" : $"Недоступно: {_unsupportedRu}");

    public string HardwareNotice
    {
        get
        {
            if (Def.IsDualCcdX3dWarning && _env.IsDualCcdRyzenX3d)
                return _isEn
                    ? "⚠ AMD Ryzen Dual-CCD X3D detected: DO NOT disable Game Bar (needed for 3D V-Cache core parking)!"
                    : "⚠ Обнаружен AMD Ryzen X3D (Dual-CCD): НЕ отключайте Game Bar — он нужен драйверу AMD для парковки ядер!";
            if (Def.LaptopSensitive && _env.IsLaptop)
                return _isEn
                    ? "⚠ Laptop detected: may increase battery drain."
                    : "⚠ Обнаружен ноутбук: может увеличить расход батареи.";
            return string.Empty;
        }
    }
    public bool HasHardwareNotice => !string.IsNullOrWhiteSpace(HardwareNotice);

    public string RiskBadgeText => Risk switch
    {
        BoostRiskLevel.Safe => _isEn ? "Safe" : "Безопасно",
        BoostRiskLevel.Moderate => _isEn ? "Trade-off" : "Компромисс",
        _ => _isEn ? "Expert" : "Риск"
    };

    public IBrush RiskBadgeBgBrush => Risk switch
    {
        BoostRiskLevel.Safe => new SolidColorBrush(Color.Parse("#223B82F6")),
        BoostRiskLevel.Moderate => new SolidColorBrush(Color.Parse("#24F59E0B")),
        _ => new SolidColorBrush(Color.Parse("#26EF4444"))
    };

    public IBrush RiskBadgeFgBrush => Risk switch
    {
        BoostRiskLevel.Safe => new SolidColorBrush(Color.Parse("#3B82F6")),
        BoostRiskLevel.Moderate => new SolidColorBrush(Color.Parse("#F59E0B")),
        _ => new SolidColorBrush(Color.Parse("#EF4444"))
    };

    public string ImpactBadgeText
    {
        get
        {
            var lvl = Impact switch
            {
                BoostImpactLevel.High => _isEn ? "High" : "Высокое",
                BoostImpactLevel.Medium => _isEn ? "Medium" : "Среднее",
                _ => _isEn ? "Low" : "Низкое"
            };
            var tag = _isEn ? Def.ImpactTagEn : Def.ImpactTagRu;
            return $"{lvl} · {tag}";
        }
    }

    public string RebootBadgeText => _isEn ? "Reboot" : "Перезагрузка";
    public bool ShowRebootBadge => Def.RequiresReboot;

    public string CurrentStatusText => !_isSupported
        ? (_isEn ? "Unavailable" : "Недоступно")
        : _isCurrentlyApplied
            ? (_isEn ? "✓ Applied" : "✓ Применено")
            : (_isEn ? "Default" : "По умолчанию");

    public bool ShowAppliedBadge => _isSupported && _isCurrentlyApplied;
    public string AppliedBadgeText => _isEn ? "✓ Already applied" : "✓ Уже применено";

    public bool IsCurrentlyApplied
    {
        get => _isCurrentlyApplied;
        set
        {
            if (_isCurrentlyApplied != value)
            {
                _isCurrentlyApplied = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CurrentStatusText));
                OnPropertyChanged(nameof(ShowAppliedBadge));
                OnPropertyChanged(nameof(HasPendingChange));
                OnPropertyChanged(nameof(PendingActionText));
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasPendingChange));
                OnPropertyChanged(nameof(PendingActionText));
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool HasPendingChange => _isSelected != _isCurrentlyApplied;

    public string PendingActionText => _isSelected
        ? (_isEn ? "Will enable" : "Будет применено")
        : (_isEn ? "Will revert" : "Будет отключено");

    public event EventHandler? SelectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public TweakItemViewModel(TweakDefinition def, SystemEnvironmentInfo env, bool applied, bool isSupported, string unsupportedRu, string unsupportedEn, bool isEn)
    {
        Def = def;
        _env = env;
        _isSupported = isSupported;
        _unsupportedRu = unsupportedRu;
        _unsupportedEn = unsupportedEn;
        _isCurrentlyApplied = isSupported && applied;
        _isSelected = _isCurrentlyApplied;
        _isEn = isEn;
    }

    public void SetSelectedSilent(bool val)
    {
        if (!IsSupportedOnThisPc && val)
            return;
        if (_isSelected != val)
        {
            _isSelected = val;
            OnPropertyChanged(nameof(IsSelected));
            OnPropertyChanged(nameof(HasPendingChange));
            OnPropertyChanged(nameof(PendingActionText));
        }
    }

    public void SyncAppliedState(bool applied)
    {
        _isCurrentlyApplied = applied;
        _isSelected = applied;
        OnPropertyChanged(nameof(IsCurrentlyApplied));
        OnPropertyChanged(nameof(IsSelected));
        OnPropertyChanged(nameof(CurrentStatusText));
        OnPropertyChanged(nameof(HasPendingChange));
        OnPropertyChanged(nameof(PendingActionText));
    }

    public void SetLanguage(bool isEn)
    {
        _isEn = isEn;
        OnPropertyChanged(string.Empty);
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class StartupItemViewModel : INotifyPropertyChanged
{
    private bool _isEnabled;
    private readonly Func<StartupItemViewModel, bool, Task> _onToggle;
    private bool _suppress;

    public StartupEntryInfo Info { get; }
    public string Name => Info.Name;
    public string Command => Info.Command;
    public string SourceLabel => Info.SourceLabel;

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled != value)
            {
                _isEnabled = value;
                OnPropertyChanged();
                if (!_suppress)
                    _ = _onToggle(this, value);
            }
        }
    }

    public StartupItemViewModel(StartupEntryInfo info, Func<StartupItemViewModel, bool, Task> onToggle)
    {
        Info = info;
        _isEnabled = info.IsEnabled;
        _onToggle = onToggle;
    }

    public void SetStateSilent(bool enabled)
    {
        _suppress = true;
        IsEnabled = enabled;
        _suppress = false;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class CleanupCategoryViewModel : INotifyPropertyChanged
{
    private bool _isSelected;
    private bool _isEn;
    public CleanupCategoryInfo Info { get; }

    public string Id => Info.Id;
    public string Title => _isEn ? Info.TitleEn : Info.TitleRu;
    public string Description => _isEn ? Info.DescriptionEn : Info.DescriptionRu;
    public string SizeDisplay => Info.Id == "recycle_bin"
        ? (_isEn ? "System bin" : "Корзина")
        : $"{StartupAndCleanupService.FormatBytes(Info.SizeBytes, _isEn)} ({Info.FileCount})";
    public string AdminBadge => Info.RequiresAdmin ? "UAC" : string.Empty;
    public bool HasAdminBadge => Info.RequiresAdmin;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public event EventHandler? SelectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public CleanupCategoryViewModel(CleanupCategoryInfo info, bool isEn)
    {
        Info = info;
        _isEn = isEn;
        _isSelected = info.Id is "user_temp" or "win_temp" or "minidumps";
    }

    public void SetLanguage(bool isEn)
    {
        _isEn = isEn;
        OnPropertyChanged(string.Empty);
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class AppxItemViewModel : INotifyPropertyChanged
{
    private bool _isSelected;
    private bool _isEn;
    public AppxDebloatInfo Info { get; }

    public string Pattern => Info.Pattern;
    public string DisplayName => Info.DisplayName;
    public string Description => _isEn ? Info.DescriptionEn : Info.DescriptionRu;
    public bool IsInstalled => Info.IsInstalled;
    public string StatusText => IsInstalled
        ? (_isEn ? "Installed" : "Установлено")
        : (_isEn ? "Not installed" : "Не установлено");

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public event EventHandler? SelectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public AppxItemViewModel(AppxDebloatInfo info, bool isEn)
    {
        Info = info;
        _isEn = isEn;
    }

    public void SetLanguage(bool isEn)
    {
        _isEn = isEn;
        OnPropertyChanged(string.Empty);
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class SnapshotItemViewModel
{
    public RollbackSnapshot Snapshot { get; }
    public string Id => Snapshot.Id;
    public string Label => Snapshot.Label;
    public string DateDisplay => Snapshot.CreatedAtUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
    public string DetailsDisplay { get; }

    public SnapshotItemViewModel(RollbackSnapshot snap, bool isEn)
    {
        Snapshot = snap;
        DetailsDisplay = isEn
            ? $"{snap.RegistryBackups.Count} registry keys · {snap.ServiceBackups.Count} services"
            : $"Ключей реестра: {snap.RegistryBackups.Count} · Служб: {snap.ServiceBackups.Count}";
    }
}

public sealed class BoostViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IHostContext _host;
    private readonly BoostConfigStore _configStore;
    private readonly SystemInspector _inspector = new();
    private readonly BoostEngine _engine;
    private readonly StartupAndCleanupService _maintService = new();
    private readonly List<TweakItemViewModel> _allTweaks = new();

    private SystemEnvironmentInfo _env = new();
    private bool _isInnerSidebarExpanded = true;
    private string _activeSection = "overview"; // overview | gaming | system | services | startup | cleanup | fixes | expert | rollback
    private string _searchQuery = string.Empty;
    private string _riskFilter = "all"; // all | safe | moderate
    private bool _isBusy;
    private string _statusBanner = string.Empty;
    private bool _isStatusError;
    private bool _isQuestionnaireOpen;
    private bool _isSummaryModalOpen;
    private bool _createRestorePointOnApply;
    private int _selectedWin32Priority;
    private string _startupSearchQuery = string.Empty;

    // Questionnaire answers
    private bool _qUsesPrinter;
    private bool _qUsesXbox;
    private bool _qUsesOneDrive;
    private bool _qUsesAntiCheats = true;
    private bool _qIsLaptopBattery;
    private bool _qPauseUpdates;
    private bool _qKeepAnimations;

    public ObservableCollection<TweakItemViewModel> VisibleTweaks { get; } = new();
    public ObservableCollection<TweakItemViewModel> PendingSummaryItems { get; } = new();
    public ObservableCollection<StartupItemViewModel> VisibleStartupItems { get; } = new();
    private readonly List<StartupItemViewModel> _allStartupItems = new();
    public ObservableCollection<CleanupCategoryViewModel> CleanupCategories { get; } = new();
    public ObservableCollection<AppxItemViewModel> AppxItems { get; } = new();
    public ObservableCollection<string> DefenderExclusions { get; } = new();
    public ObservableCollection<SnapshotItemViewModel> Snapshots { get; } = new();

    private bool IsEn => string.Equals(_host.CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);

    // Sidebar & Sections
    public string TitleText => "Boost";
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
            }
        }
    }
    public double InnerSidebarWidth => _isInnerSidebarExpanded ? 218 : 62;

    public bool IsOverviewActive => _activeSection == "overview";
    public bool IsGamingActive => _activeSection == "gaming";
    public bool IsSystemActive => _activeSection == "system";
    public bool IsServicesActive => _activeSection == "services";
    public bool IsStartupActive => _activeSection == "startup";
    public bool IsCleanupActive => _activeSection == "cleanup";
    public bool IsFixesActive => _activeSection == "fixes";
    public bool IsExpertActive => _activeSection == "expert";
    public bool IsRollbackActive => _activeSection == "rollback";
    public bool IsTweakListSection => _activeSection is "gaming" or "system" or "services" or "expert";

    // Warning Gate (Module-level + Expert-level)
    public bool ShowModuleWarningOverlay => !_configStore.Config.HasAcceptedModuleWarning;
    public bool IsExpertUnlocked
    {
        get => _configStore.Config.ExpertUnlocked;
        set
        {
            if (_configStore.Config.ExpertUnlocked != value)
            {
                _configStore.Config.ExpertUnlocked = value;
                _configStore.SaveConfig();
                OnPropertyChanged();
                OnPropertyChanged(nameof(ShowExpertGate));
                OnPropertyChanged(nameof(ShowExpertContent));
            }
        }
    }
    public bool ShowExpertGate => IsExpertActive && !IsExpertUnlocked;
    public bool ShowExpertContent => IsExpertActive && IsExpertUnlocked;

    // Environment metrics
    public string OsDisplay => _env.OsDisplayName;
    public string CpuDisplay => _env.CpuName;
    public string GpuDisplay => _env.GpuName;
    public string RamDisplay => $"{_env.TotalRamGb:0.#} GB";
    public string PowerPlanDisplay => _env.ActivePowerPlanName;
    public string DeviceFormDisplay => _env.IsLaptop
        ? (IsEn ? "Laptop (Battery detected)" : "Ноутбук (обнаружена батарея)")
        : (IsEn ? "Desktop PC (AC Power)" : "Стационарный ПК (от сети)");
    public bool ShowX3dBanner => _env.IsDualCcdRyzenX3d;
    public string X3dBannerText => IsEn
        ? "AMD Ryzen Dual-CCD X3D CPU detected! Boost automatically protects Xbox Game Bar so AMD 3D V-Cache core parking keeps working at full FPS."
        : "Обнаружен процессор AMD Ryzen X3D (Dual-CCD)! Boost автоматически защищает Xbox Game Bar, чтобы драйвер AMD правильно парковал ядра в играх.";
    public bool ShowLaptopBanner => _env.IsLaptop;
    public string LaptopBannerText => IsEn
        ? "Laptop detected: battery-draining tweaks (Ultimate Power Plan, Core Parking, Hibernation) are marked with warnings and excluded from Safe Preset."
        : "Обнаружен ноутбук: твики с повышенным расходом батареи (Ultimate-схема, парковка ядер, гибернация) помечены предупреждением и исключены из безопасного пресета.";

    public int AppliedSafeCount => _allTweaks.Count(t => t.Def.InSafePreset && t.IsCurrentlyApplied);
    public int TotalSafeCount => _allTweaks.Count(t => t.Def.InSafePreset && t.IsSupportedOnThisPc);
    public int OptimizationPercent => TotalSafeCount > 0 ? (int)Math.Round(100.0 * AppliedSafeCount / TotalSafeCount) : 0;
    public string OptimizationScoreText => $"{OptimizationPercent}%";
    public string OptimizationSubText => IsEn
        ? $"{AppliedSafeCount} of {TotalSafeCount} safe optimizations active"
        : $"Активно {AppliedSafeCount} из {TotalSafeCount} безопасных оптимизаций";

    public string QuickStatusGameMode => _env.IsGameModeEnabled ? (IsEn ? "On" : "Вкл") : (IsEn ? "Off" : "Выкл");
    public string QuickStatusHags => _env.IsHagsEnabled ? (IsEn ? "On" : "Вкл") : (IsEn ? "Off" : "Выкл");
    public string QuickStatusVbs => _env.IsVbsEnabled ? (IsEn ? "Enabled" : "Включён") : (IsEn ? "Off" : "Выкл");
    public string QuickStatusGpuMsi => _env.IsGpuMsiEnabled ? (IsEn ? "MSI Active" : "MSI активен") : (IsEn ? "Line-based" : "Обычный");

    // Search & Filters
    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (_searchQuery != value)
            {
                _searchQuery = value;
                OnPropertyChanged();
                RebuildVisibleTweaks();
            }
        }
    }

    public string RiskFilter
    {
        get => _riskFilter;
        set
        {
            if (_riskFilter != value)
            {
                _riskFilter = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsRiskAll));
                OnPropertyChanged(nameof(IsRiskSafe));
                OnPropertyChanged(nameof(IsRiskModerate));
                RebuildVisibleTweaks();
            }
        }
    }
    public bool IsRiskAll => _riskFilter == "all";
    public bool IsRiskSafe => _riskFilter == "safe";
    public bool IsRiskModerate => _riskFilter == "moderate";

    public string StartupSearchQuery
    {
        get => _startupSearchQuery;
        set
        {
            if (_startupSearchQuery != value)
            {
                _startupSearchQuery = value;
                OnPropertyChanged();
                RebuildVisibleStartup();
            }
        }
    }

    // Pending Changes Bar
    public int PendingChangesCount => _allTweaks.Count(t => t.HasPendingChange) + (HasPendingWin32Priority ? 1 : 0);
    public bool HasPendingChanges => PendingChangesCount > 0;
    public bool HasPendingWin32Priority => _selectedWin32Priority != _env.Win32PrioritySeparationValue && _selectedWin32Priority is 0x02 or 0x26 or 0x1A;
    public string ApplyBarLabel => IsEn
        ? $"Review & Apply ({PendingChangesCount})"
        : $"Проверить и применить ({PendingChangesCount})";

    // Win32PrioritySeparation selector in Expert tab
    public bool IsWin32Default => _selectedWin32Priority == 0x02;
    public bool IsWin32Short => _selectedWin32Priority == 0x26;
    public bool IsWin32Long => _selectedWin32Priority == 0x1A;

    // Modals & Busy
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (_isBusy != value)
            {
                _isBusy = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanInteract));
            }
        }
    }
    public bool CanInteract => !_isBusy;

    public string StatusBanner
    {
        get => _statusBanner;
        private set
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
    public bool IsStatusError
    {
        get => _isStatusError;
        private set
        {
            if (_isStatusError != value)
            {
                _isStatusError = value;
                OnPropertyChanged();
            }
        }
    }

    public bool IsQuestionnaireOpen
    {
        get => _isQuestionnaireOpen;
        set
        {
            if (_isQuestionnaireOpen != value)
            {
                _isQuestionnaireOpen = value;
                OnPropertyChanged();
            }
        }
    }

    public bool IsSummaryModalOpen
    {
        get => _isSummaryModalOpen;
        set
        {
            if (_isSummaryModalOpen != value)
            {
                _isSummaryModalOpen = value;
                OnPropertyChanged();
            }
        }
    }

    public bool CreateRestorePointOnApply
    {
        get => _createRestorePointOnApply;
        set
        {
            if (_createRestorePointOnApply != value)
            {
                _createRestorePointOnApply = value;
                OnPropertyChanged();
            }
        }
    }

    public bool SummaryNeedsReboot => PendingSummaryItems.Any(i => i.Def.RequiresReboot);
    public bool HasRedSummaryItems => PendingSummaryItems.Any(i => i.Risk == BoostRiskLevel.Expert);

    // Cleanup totals
    public long TotalDetectedJunkBytes => CleanupCategories.Sum(c => c.Info.SizeBytes);
    public string TotalDetectedJunkDisplay => StartupAndCleanupService.FormatBytes(TotalDetectedJunkBytes, IsEn);
    public int SelectedAppxCount => AppxItems.Count(a => a.IsInstalled && a.IsSelected);
    public bool HasSelectedAppx => SelectedAppxCount > 0;
    public bool HasDefenderExclusions => DefenderExclusions.Count > 0;
    public bool HasSnapshots => Snapshots.Count > 0;

    // Questionnaire properties
    public bool QUsesPrinter { get => _qUsesPrinter; set { _qUsesPrinter = value; OnPropertyChanged(); } }
    public bool QUsesXbox { get => _qUsesXbox; set { _qUsesXbox = value; OnPropertyChanged(); } }
    public bool QUsesOneDrive { get => _qUsesOneDrive; set { _qUsesOneDrive = value; OnPropertyChanged(); } }
    public bool QUsesAntiCheats { get => _qUsesAntiCheats; set { _qUsesAntiCheats = value; OnPropertyChanged(); } }
    public bool QIsLaptopBattery { get => _qIsLaptopBattery; set { _qIsLaptopBattery = value; OnPropertyChanged(); } }
    public bool QPauseUpdates { get => _qPauseUpdates; set { _qPauseUpdates = value; OnPropertyChanged(); } }
    public bool QKeepAnimations { get => _qKeepAnimations; set { _qKeepAnimations = value; OnPropertyChanged(); } }

    // Settings properties
    public bool CreateRestorePointByDefault
    {
        get => _configStore.Config.CreateRestorePointByDefault;
        set
        {
            if (_configStore.Config.CreateRestorePointByDefault != value)
            {
                _configStore.Config.CreateRestorePointByDefault = value;
                _createRestorePointOnApply = value;
                _configStore.SaveConfig();
                OnPropertyChanged();
                OnPropertyChanged(nameof(CreateRestorePointOnApply));
            }
        }
    }
    public bool AutoBackupBeforeApply
    {
        get => _configStore.Config.AutoBackupBeforeApply;
        set
        {
            if (_configStore.Config.AutoBackupBeforeApply != value)
            {
                _configStore.Config.AutoBackupBeforeApply = value;
                _configStore.SaveConfig();
                OnPropertyChanged();
            }
        }
    }
    public int WindowsUpdatePauseDays
    {
        get => _configStore.Config.WindowsUpdatePauseDays;
        set
        {
            var clamped = Math.Clamp(value, 7, 365);
            if (_configStore.Config.WindowsUpdatePauseDays != clamped)
            {
                _configStore.Config.WindowsUpdatePauseDays = clamped;
                _configStore.SaveConfig();
                OnPropertyChanged();
            }
        }
    }

    // Localized Labels
    public string NavOverviewLabel => IsEn ? "Overview" : "Обзор";
    public string NavGamingLabel => IsEn ? "Gaming & Input" : "Игры и ввод";
    public string NavSystemLabel => IsEn ? "System & Power" : "Система и питание";
    public string NavServicesLabel => IsEn ? "Services & Net" : "Службы и сеть";
    public string NavStartupLabel => IsEn ? "Startup" : "Автозагрузка";
    public string NavCleanupLabel => IsEn ? "Cleanup & Debloat" : "Очистка и Debloat";
    public string NavFixesLabel => IsEn ? "Fixes" : "Исправления";
    public string NavExpertLabel => IsEn ? "Expert" : "Эксперт";
    public string NavRollbackLabel => IsEn ? "Rollback & Presets" : "Откат и пресеты";

    public string ModuleWarningTitle => IsEn ? "Windows System Tweaker — Read Before Use" : "Твикер Windows (Boost) — важно перед началом";
    public string ModuleWarningBody => IsEn
        ? "Boost modifies real Windows registry keys, services, and power plans. Every tweak shows its impact level, risk badge, and exact side effects. Before applying changes, Boost automatically saves a JSON snapshot of your exact current values and offers to create a Windows System Restore Point. Administrator rights (UAC) are requested only once when you click Apply."
        : "Boost изменяет реальные параметры реестра, службы и схемы питания Windows. У каждого пункта указана степень влияния, цветовой риск и что именно может перестать работать. Перед применением Boost автоматически сохраняет JSON-снимок ваших исходных значений и предлагает создать Точку восстановления Windows. Права администратора (UAC) запрашиваются только один раз в момент нажатия «Применить».";
    public string ModuleWarningAcceptLabel => IsEn ? "I understand, open Boost" : "Понятно, открыть Boost";

    public string ExpertGateTitle => IsEn ? "Expert Section — Proceed With Caution" : "Экспертный раздел — повышенный риск";
    public string ExpertGateBody => IsEn
        ? "Tweaks in this section affect Windows kernel isolation (VBS/HVCI), GPU interrupts (MSI Mode), DWM overlays (MPO), and scheduler timings. Disabling VBS/HVCI lowers OS security and may be required by strict anti-cheats (Valorant Vanguard on Win11, FACEIT AC). Everything here is OFF by default and fully reversible."
        : "Параметры в этом разделе затрагивают изоляцию ядра Windows (VBS/HVCI), прерывания видеокарты (MSI Mode), оверлей DWM (MPO) и планировщик ЦП. Отключение VBS/HVCI снижает защиту ОС и может потребоваться строгим античитам (Valorant Vanguard на Win11, FACEIT AC). Всё здесь выключено по умолчанию и откатывается.";
    public string ExpertGateUnlockLabel => IsEn ? "I understand the risks — unlock Expert" : "Я понимаю риски — открыть Эксперт";

    public string StartQuestionnaireLabel => IsEn ? "Run Setup Wizard" : "Пройти опросник";
    public string ApplySafePresetLabel => IsEn ? "Select Safe Preset" : "Выбрать безопасный пресет";
    public string RescanSystemLabel => IsEn ? "Rescan" : "Обновить статус";
    public string SearchTweaksWatermark => IsEn ? "Search tweaks..." : "Поиск твиков...";
    public string FilterAllLabel => IsEn ? "All" : "Все";
    public string FilterSafeLabel => IsEn ? "Safe" : "Безопасно";
    public string FilterModerateLabel => IsEn ? "Trade-off" : "Компромисс";
    public string ResetPendingLabel => IsEn ? "Reset selection" : "Сбросить";
    public string ConfirmApplyLabel => IsEn ? "Apply changes (UAC)" : "Применить (UAC)";
    public string CancelLabel => IsEn ? "Cancel" : "Отмена";
    public string SummaryTitle => IsEn ? "Review consequences before applying" : "Проверка последствий перед применением";
    public string SummaryCreateRpLabel => IsEn ? "Create Windows System Restore Point before applying (recommended)" : "Создать Точку восстановления Windows перед применением (рекомендуется)";
    public string SummaryRebootNote => IsEn ? "Some selected tweaks require a Windows restart to take full effect." : "Часть выбранных параметров вступит в полную силу после перезагрузки ПК.";
    public string QuestionnaireTitle => IsEn ? "Smart Optimization Wizard" : "Умный опросник настройки";
    public string QuestionnaireSubtitle => IsEn ? "Answer a few quick questions so Boost never disables features you actually use." : "Ответьте на пару вопросов, чтобы Boost не отключил нужные вам функции Windows.";
    public string QuestionnaireApplyLabel => IsEn ? "Build recommended plan" : "Подобрать настройки";

    public string DefenderExclTitle => IsEn ? "Windows Defender — Game Folder Exclusions & Settings" : "Windows Defender — Исключения папок игр и настройки";
    public string DefenderExclHint => IsEn
        ? "Adding game folders removes ~95% of Defender stutters without weakening OS security or triggering antivirus false positives."
        : "Добавление папок игр убирает ~95% микрофризов Defender без ослабления защиты всей ОС и с 0 ложных срабатываний антивирусов.";
    public string AddExclusionLabel => IsEn ? "Add folder..." : "Добавить папку...";
    public string OpenDefenderUiLabel => IsEn ? "Open Windows Security" : "Открыть Безопасность Windows";

    public string CleanupRunLabel => IsEn ? "Clean selected" : "Очистить выбранное";
    public string PurgeStandbyLabel => IsEn ? "Purge Standby RAM" : "Очистить Standby RAM";
    public string AppxRemoveLabel => IsEn ? $"Remove selected apps ({SelectedAppxCount})" : $"Удалить выбранные ({SelectedAppxCount})";
    public string AppxWarningText => IsEn
        ? "Only safe pre-installed bloatware is listed (Store, Calculator, Photos & Snipping Tool are protected). Removed apps are not restored by rollback profiles — re-download anytime from Microsoft Store."
        : "В списке только безопасный предустановленный мусор (Store, Калькулятор, Фото и Ножницы защищены). Удалённые приложения не возвращаются бэкапом, но их всегда можно скачать из Microsoft Store.";
    public string CreateRestorePointLabel => IsEn ? "Create Restore Point now" : "Создать точку восстановления";
    public string ExportPresetLabel => IsEn ? "Export preset (.json)" : "Экспорт пресета";
    public string ImportPresetLabel => IsEn ? "Import preset (.json)" : "Импорт пресета";
    public string RollbackBtnLabel => IsEn ? "Rollback" : "Откатить";
    public string EmptySnapshotsText => IsEn ? "No rollback snapshots saved yet. A snapshot is created automatically whenever you apply tweaks." : "Снимков отката пока нет. Снимок сохраняется автоматически при каждом применении твиков.";

    // Commands
    public ICommand ToggleInnerSidebarCommand { get; }
    public ICommand SetSectionCommand { get; }
    public ICommand AcceptModuleWarningCommand { get; }
    public ICommand UnlockExpertCommand { get; }
    public ICommand SetRiskFilterCommand { get; }
    public ICommand RescanAllCommand { get; }
    public ICommand OpenQuestionnaireCommand { get; }
    public ICommand CloseQuestionnaireCommand { get; }
    public ICommand ApplyQuestionnaireCommand { get; }
    public ICommand SelectSafePresetCommand { get; }
    public ICommand ResetPendingCommand { get; }
    public ICommand OpenSummaryModalCommand { get; }
    public ICommand CloseSummaryModalCommand { get; }
    public ICommand ConfirmApplyChangesCommand { get; }
    public ICommand SetWin32PriorityCommand { get; }
    public ICommand OpenDefenderSettingsCommand { get; }
    public ICommand RemoveDefenderExclusionCommand { get; }
    public ICommand RunCleanupCommand { get; }
    public ICommand PurgeStandbyRamCommand { get; }
    public ICommand RemoveSelectedAppxCommand { get; }
    public ICommand RunFixCommand { get; }
    public ICommand CreateRestorePointCommand { get; }
    public ICommand RollbackSnapshotCommand { get; }
    public ICommand DeleteSnapshotCommand { get; }
    public ICommand OpenModuleSettingsCommand { get; }

    public BoostViewModel(IHostContext host, bool probeOnInit = true)
    {
        _host = host;
        _configStore = new BoostConfigStore(host.ModuleDirectory);
        _engine = new BoostEngine(host, _configStore);
        _createRestorePointOnApply = _configStore.Config.CreateRestorePointByDefault;

        ToggleInnerSidebarCommand = new SimpleCommand(_ => IsInnerSidebarExpanded = !IsInnerSidebarExpanded);
        SetSectionCommand = new SimpleCommand(p => SetSection(p?.ToString() ?? "overview"));
        AcceptModuleWarningCommand = new SimpleCommand(_ =>
        {
            _configStore.Config.HasAcceptedModuleWarning = true;
            _configStore.SaveConfig();
            OnPropertyChanged(nameof(ShowModuleWarningOverlay));
        });
        UnlockExpertCommand = new SimpleCommand(_ => IsExpertUnlocked = true);
        SetRiskFilterCommand = new SimpleCommand(p => RiskFilter = p?.ToString() ?? "all");
        RescanAllCommand = new SimpleCommand(_ => _ = RefreshAllAsync());
        OpenQuestionnaireCommand = new SimpleCommand(_ =>
        {
            QIsLaptopBattery = _env.IsLaptop;
            IsQuestionnaireOpen = true;
        });
        CloseQuestionnaireCommand = new SimpleCommand(_ => IsQuestionnaireOpen = false);
        ApplyQuestionnaireCommand = new SimpleCommand(_ => ApplyQuestionnairePlan());
        SelectSafePresetCommand = new SimpleCommand(_ => SelectSafePreset());
        ResetPendingCommand = new SimpleCommand(_ => ResetPendingSelections());
        OpenSummaryModalCommand = new SimpleCommand(_ => OpenSummaryModal());
        CloseSummaryModalCommand = new SimpleCommand(_ => IsSummaryModalOpen = false);
        ConfirmApplyChangesCommand = new SimpleCommand(_ => _ = ExecuteApplyChangesAsync());
        SetWin32PriorityCommand = new SimpleCommand(p =>
        {
            if (int.TryParse(p?.ToString(), out var val) && val is 0x02 or 0x26 or 0x1A)
            {
                _selectedWin32Priority = val;
                OnPropertyChanged(nameof(IsWin32Default));
                OnPropertyChanged(nameof(IsWin32Short));
                OnPropertyChanged(nameof(IsWin32Long));
                NotifyPendingCounts();
            }
        });
        OpenDefenderSettingsCommand = new SimpleCommand(_ => StartupAndCleanupService.OpenWindowsDefenderSettings());
        RemoveDefenderExclusionCommand = new SimpleCommand(p =>
        {
            if (p is string path && !string.IsNullOrWhiteSpace(path))
                _ = RemoveDefenderExclusionAsync(path);
        });
        RunCleanupCommand = new SimpleCommand(_ => _ = RunSelectedCleanupAsync());
        PurgeStandbyRamCommand = new SimpleCommand(_ => _ = PurgeStandbyRamAsync());
        RemoveSelectedAppxCommand = new SimpleCommand(_ => _ = RemoveSelectedAppxAsync());
        RunFixCommand = new SimpleCommand(p =>
        {
            if (p is string fixId)
                _ = RunFixAsync(fixId);
        });
        CreateRestorePointCommand = new SimpleCommand(_ => _ = CreateRestorePointNowAsync());
        RollbackSnapshotCommand = new SimpleCommand(p =>
        {
            if (p is SnapshotItemViewModel snapVm)
                _ = RollbackSnapshotAsync(snapVm);
        });
        DeleteSnapshotCommand = new SimpleCommand(p =>
        {
            if (p is SnapshotItemViewModel snapVm)
            {
                _configStore.DeleteSnapshot(snapVm.Id);
                ReloadSnapshots();
            }
        });
        OpenModuleSettingsCommand = new SimpleCommand(_ => _host.RequestOpenModuleSettings());

        _host.LanguageChanged += (_, _) => Dispatcher.UIThread.Post(RefreshLocalization);

        if (probeOnInit)
            _ = RefreshAllAsync();
        else
            BuildTweaksFromCurrentEnv();
    }

    public async Task RefreshAllAsync()
    {
        IsBusy = true;
        try
        {
            var env = await Task.Run(() => _inspector.Inspect()).ConfigureAwait(false);
            var startup = await Task.Run(() => _maintService.ScanStartupEntries()).ConfigureAwait(false);
            var cleanup = await Task.Run(() => _maintService.ScanCleanupCategories()).ConfigureAwait(false);
            var appx = await _maintService.ScanInstalledBloatwareAsync().ConfigureAwait(false);
            var exclusions = await _maintService.GetDefenderExclusionsAsync().ConfigureAwait(false);

            Dispatcher.UIThread.Post(() =>
            {
                _env = env;
                _selectedWin32Priority = env.Win32PrioritySeparationValue is 0x02 or 0x26 or 0x1A
                    ? env.Win32PrioritySeparationValue
                    : 0x02;

                BuildTweaksFromCurrentEnv();

                _allStartupItems.Clear();
                foreach (var s in startup)
                    _allStartupItems.Add(new StartupItemViewModel(s, ToggleStartupItemAsync));
                RebuildVisibleStartup();

                CleanupCategories.Clear();
                foreach (var c in cleanup)
                    CleanupCategories.Add(new CleanupCategoryViewModel(c, IsEn));
                OnPropertyChanged(nameof(TotalDetectedJunkDisplay));

                AppxItems.Clear();
                foreach (var a in appx)
                {
                    var vm = new AppxItemViewModel(a, IsEn);
                    vm.SelectionChanged += (_, _) =>
                    {
                        OnPropertyChanged(nameof(SelectedAppxCount));
                        OnPropertyChanged(nameof(HasSelectedAppx));
                        OnPropertyChanged(nameof(AppxRemoveLabel));
                    };
                    AppxItems.Add(vm);
                }
                OnPropertyChanged(nameof(SelectedAppxCount));
                OnPropertyChanged(nameof(HasSelectedAppx));
                OnPropertyChanged(nameof(AppxRemoveLabel));

                DefenderExclusions.Clear();
                foreach (var ex in exclusions)
                    DefenderExclusions.Add(ex);
                OnPropertyChanged(nameof(HasDefenderExclusions));

                ReloadSnapshots();
                NotifyEnvProperties();
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsBusy = false);
        }
    }

    private void BuildTweaksFromCurrentEnv()
    {
        _allTweaks.Clear();
        foreach (var def in TweakCatalog.All)
        {
            var (supported, reasonRu, reasonEn) = _inspector.EvaluateSupport(def, _env);
            var applied = supported && _inspector.IsTweakCurrentlyApplied(def, _env);
            var vm = new TweakItemViewModel(def, _env, applied, supported, reasonRu, reasonEn, IsEn);
            vm.SelectionChanged += (_, _) => NotifyPendingCounts();
            _allTweaks.Add(vm);
        }

        RebuildVisibleTweaks();
        NotifyPendingCounts();
    }

    private void SetSection(string section)
    {
        _activeSection = section;
        OnPropertyChanged(nameof(IsOverviewActive));
        OnPropertyChanged(nameof(IsGamingActive));
        OnPropertyChanged(nameof(IsSystemActive));
        OnPropertyChanged(nameof(IsServicesActive));
        OnPropertyChanged(nameof(IsStartupActive));
        OnPropertyChanged(nameof(IsCleanupActive));
        OnPropertyChanged(nameof(IsFixesActive));
        OnPropertyChanged(nameof(IsExpertActive));
        OnPropertyChanged(nameof(IsRollbackActive));
        OnPropertyChanged(nameof(IsTweakListSection));
        OnPropertyChanged(nameof(ShowExpertGate));
        OnPropertyChanged(nameof(ShowExpertContent));
        RebuildVisibleTweaks();
    }

    private void RebuildVisibleTweaks()
    {
        VisibleTweaks.Clear();
        if (!IsTweakListSection)
            return;

        var targetGroup = _activeSection switch
        {
            "gaming" => BoostSectionGroup.GamingInput,
            "system" => BoostSectionGroup.SystemPower,
            "services" => BoostSectionGroup.ServicesNetwork,
            _ => BoostSectionGroup.Expert
        };

        var q = _searchQuery.Trim();
        foreach (var item in _allTweaks.Where(t => t.Group == targetGroup))
        {
            if (_activeSection != "expert")
            {
                if (_riskFilter == "safe" && item.Risk != BoostRiskLevel.Safe) continue;
                if (_riskFilter == "moderate" && item.Risk != BoostRiskLevel.Moderate) continue;
            }

            if (!string.IsNullOrWhiteSpace(q))
            {
                var match = item.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                            item.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                            item.SubGroup.Contains(q, StringComparison.OrdinalIgnoreCase);
                if (!match) continue;
            }

            VisibleTweaks.Add(item);
        }
    }

    private void RebuildVisibleStartup()
    {
        VisibleStartupItems.Clear();
        var q = _startupSearchQuery.Trim();
        foreach (var item in _allStartupItems)
        {
            if (!string.IsNullOrWhiteSpace(q) &&
                !item.Name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !item.Command.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            VisibleStartupItems.Add(item);
        }
    }

    public void SelectSafePreset()
    {
        foreach (var t in _allTweaks)
        {
            if (t.Risk == BoostRiskLevel.Expert) continue;
            if (t.Def.InSafePreset && t.IsSupportedOnThisPc)
            {
                // Auto-protect laptops from power-heavy tweaks & Dual-CCD X3D from Game Bar disable
                if (_env.IsLaptop && t.Def.LaptopSensitive) continue;
                if (_env.IsDualCcdRyzenX3d && t.Def.IsDualCcdX3dWarning) continue;
                t.SetSelectedSilent(true);
            }
        }
        NotifyPendingCounts();
        if (HasPendingChanges)
            OpenSummaryModal();
        else
            SetStatus(IsEn ? "All Safe Preset optimizations are already active!" : "Все оптимизации безопасного пресета уже активны!", isError: false);
    }

    private void ApplyQuestionnairePlan()
    {
        var answers = new QuestionnaireAnswers
        {
            UsesPrinter = QUsesPrinter,
            UsesXboxOrGamePass = QUsesXbox,
            UsesOneDrive = QUsesOneDrive,
            UsesStrictAntiCheats = QUsesAntiCheats,
            IsLaptopOnBattery = QIsLaptopBattery,
            PauseWindowsUpdates = QPauseUpdates,
            KeepVisualAnimations = QKeepAnimations
        };

        var recommended = TweakCatalog.EvaluateQuestionnaire(answers, _env);
        foreach (var t in _allTweaks)
        {
            if (t.Risk == BoostRiskLevel.Expert) continue;
            if (recommended.Contains(t.Id))
                t.SetSelectedSilent(true);
        }

        IsQuestionnaireOpen = false;
        NotifyPendingCounts();
        if (HasPendingChanges)
            OpenSummaryModal();
        else
            SetStatus(IsEn ? "Your PC already matches the recommended wizard settings!" : "Ваш ПК уже соответствует рекомендациям опросника!", isError: false);
    }

    private void ResetPendingSelections()
    {
        foreach (var t in _allTweaks)
            t.SetSelectedSilent(t.IsCurrentlyApplied);
        _selectedWin32Priority = _env.Win32PrioritySeparationValue is 0x02 or 0x26 or 0x1A
            ? _env.Win32PrioritySeparationValue
            : 0x02;
        OnPropertyChanged(nameof(IsWin32Default));
        OnPropertyChanged(nameof(IsWin32Short));
        OnPropertyChanged(nameof(IsWin32Long));
        NotifyPendingCounts();
    }

    private void OpenSummaryModal()
    {
        PendingSummaryItems.Clear();
        var pending = _allTweaks
            .Where(t => t.HasPendingChange)
            .OrderByDescending(t => t.Risk) // Red -> Yellow -> Blue (just like BoosterX!)
            .ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase);

        foreach (var item in pending)
            PendingSummaryItems.Add(item);

        if (PendingSummaryItems.Count == 0 && !HasPendingWin32Priority)
            return;

        OnPropertyChanged(nameof(SummaryNeedsReboot));
        OnPropertyChanged(nameof(HasRedSummaryItems));
        IsSummaryModalOpen = true;
    }

    private async Task ExecuteApplyChangesAsync()
    {
        if (IsBusy) return;
        IsSummaryModalOpen = false;
        IsBusy = true;
        SetStatus(IsEn ? "Applying changes (waiting for UAC)..." : "Применение настроек (ожидание UAC)...", isError: false);

        try
        {
            var changes = _allTweaks
                .Where(t => t.HasPendingChange)
                .Select(t => (t.Def, t.IsSelected))
                .ToList();
            int? win32Prio = HasPendingWin32Priority ? _selectedWin32Priority : null;

            var (result, _) = await _engine.ApplyChangesAsync(
                changes,
                _env,
                win32Prio,
                CreateRestorePointOnApply,
                _configStore.Config.AutoBackupBeforeApply,
                _configStore.Config.WindowsUpdatePauseDays).ConfigureAwait(false);

            if (result.WasCancelledByUser)
            {
                Dispatcher.UIThread.Post(() => SetStatus(IsEn ? "Operation cancelled (UAC declined)." : "Отменено пользователем (UAC отклонён).", isError: false));
                return;
            }

            await RefreshAllAsync().ConfigureAwait(false);

            Dispatcher.UIThread.Post(() =>
            {
                if (result.Success)
                {
                    var rpNote = result.RestorePointCreated ? (IsEn ? " · Restore point created" : " · Точка восстановления создана") : "";
                    var rebootNote = result.RequiresReboot ? (IsEn ? " · Reboot recommended" : " · Рекомендуется перезагрузка") : "";
                    SetStatus((IsEn ? $"Applied cleanly ({changes.Count} tweaks)" : $"Успешно применено ({changes.Count})") + rpNote + rebootNote, isError: false);
                }
                else
                {
                    SetStatus(result.Message, isError: true);
                }
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsBusy = false);
        }
    }

    private async Task ToggleStartupItemAsync(StartupItemViewModel item, bool enable)
    {
        var (appliedDirectly, elevatedStep, error) = _maintService.ToggleStartupEntry(item.Info, enable);
        if (appliedDirectly)
        {
            item.Info.IsEnabled = enable;
            SetStatus(IsEn ? $"Updated startup: {item.Name}" : $"Автозагрузка обновлена: {item.Name}", isError: false);
            return;
        }

        if (elevatedStep != null)
        {
            IsBusy = true;
            try
            {
                var res = await _engine.ExecuteSingleActionAsync(elevatedStep).ConfigureAwait(false);
                Dispatcher.UIThread.Post(() =>
                {
                    if (res.Success)
                    {
                        item.Info.IsEnabled = enable;
                        SetStatus(IsEn ? $"Updated system startup: {item.Name}" : $"Системная автозагрузка обновлена: {item.Name}", isError: false);
                    }
                    else
                    {
                        item.SetStateSilent(!enable);
                        SetStatus(res.WasCancelledByUser
                            ? (IsEn ? "Cancelled (UAC declined)." : "Отменено (UAC отклонён).")
                            : res.Message, isError: !res.WasCancelledByUser);
                    }
                });
            }
            finally
            {
                Dispatcher.UIThread.Post(() => IsBusy = false);
            }
            return;
        }

        item.SetStateSilent(!enable);
        if (!string.IsNullOrWhiteSpace(error))
            SetStatus(error, isError: true);
    }

    public async Task AddDefenderExclusionFolderAsync(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath) || IsBusy)
            return;

        IsBusy = true;
        try
        {
            var res = await _engine.ExecuteSingleActionAsync(new BoostPlanStep
            {
                Action = "defender_add_excl",
                StringArg = Path.GetFullPath(folderPath)
            }).ConfigureAwait(false);

            var updated = await _maintService.GetDefenderExclusionsAsync().ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                DefenderExclusions.Clear();
                foreach (var p in updated) DefenderExclusions.Add(p);
                OnPropertyChanged(nameof(HasDefenderExclusions));
                SetStatus(res.Success
                    ? (IsEn ? $"Added exclusion: {folderPath}" : $"Добавлено в исключения Defender: {folderPath}")
                    : (res.WasCancelledByUser ? (IsEn ? "Cancelled." : "Отменено.") : res.Message),
                    isError: !res.Success && !res.WasCancelledByUser);
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsBusy = false);
        }
    }

    private async Task RemoveDefenderExclusionAsync(string folderPath)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var res = await _engine.ExecuteSingleActionAsync(new BoostPlanStep
            {
                Action = "defender_remove_excl",
                StringArg = folderPath
            }).ConfigureAwait(false);

            var updated = await _maintService.GetDefenderExclusionsAsync().ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                DefenderExclusions.Clear();
                foreach (var p in updated) DefenderExclusions.Add(p);
                OnPropertyChanged(nameof(HasDefenderExclusions));
                SetStatus(res.Success
                    ? (IsEn ? $"Removed exclusion: {folderPath}" : $"Исключение удалено: {folderPath}")
                    : res.Message, isError: !res.Success && !res.WasCancelledByUser);
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsBusy = false);
        }
    }

    private async Task RunSelectedCleanupAsync()
    {
        if (IsBusy) return;
        var selectedIds = CleanupCategories.Where(c => c.IsSelected).Select(c => c.Id).ToHashSet();
        if (selectedIds.Count == 0) return;

        IsBusy = true;
        SetStatus(IsEn ? "Cleaning temporary files..." : "Очистка временных файлов...", isError: false);
        try
        {
            var (freedUser, elevatedSteps) = await Task.Run(() => _maintService.RunCleanup(selectedIds)).ConfigureAwait(false);
            if (elevatedSteps.Count > 0)
                await _engine.ExecuteStepsAsync(elevatedSteps).ConfigureAwait(false);

            var rescanned = await Task.Run(() => _maintService.ScanCleanupCategories()).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                CleanupCategories.Clear();
                foreach (var c in rescanned)
                    CleanupCategories.Add(new CleanupCategoryViewModel(c, IsEn));
                OnPropertyChanged(nameof(TotalDetectedJunkDisplay));
                var freedTxt = StartupAndCleanupService.FormatBytes(freedUser, IsEn);
                SetStatus(IsEn ? $"Cleanup finished (freed {freedTxt} in user caches + system caches cleared)." : $"Очистка завершена (освобождено {freedTxt} в кэшах + системные папки).", isError: false);
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsBusy = false);
        }
    }

    private async Task PurgeStandbyRamAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var res = await _engine.ExecuteSingleActionAsync(new BoostPlanStep { Action = "purge_standby" }).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() => SetStatus(
                res.Success
                    ? (IsEn ? "Standby RAM cache purged cleanly." : "Standby-кэш ОЗУ успешно очищен.")
                    : (res.WasCancelledByUser ? (IsEn ? "Cancelled." : "Отменено.") : res.Message),
                isError: !res.Success && !res.WasCancelledByUser));
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsBusy = false);
        }
    }

    private async Task RemoveSelectedAppxAsync()
    {
        if (IsBusy) return;
        var targets = AppxItems.Where(a => a.IsInstalled && a.IsSelected).ToList();
        if (targets.Count == 0) return;

        IsBusy = true;
        SetStatus(IsEn ? $"Removing {targets.Count} Store app(s)..." : $"Удаление {targets.Count} приложений...", isError: false);
        try
        {
            var steps = targets.Select(t => new BoostPlanStep
            {
                Action = "appx_remove",
                StringArg = t.Pattern
            });
            var res = await _engine.ExecuteStepsAsync(steps).ConfigureAwait(false);
            var rescanned = await _maintService.ScanInstalledBloatwareAsync().ConfigureAwait(false);

            Dispatcher.UIThread.Post(() =>
            {
                AppxItems.Clear();
                foreach (var a in rescanned)
                {
                    var vm = new AppxItemViewModel(a, IsEn);
                    vm.SelectionChanged += (_, _) =>
                    {
                        OnPropertyChanged(nameof(SelectedAppxCount));
                        OnPropertyChanged(nameof(HasSelectedAppx));
                        OnPropertyChanged(nameof(AppxRemoveLabel));
                    };
                    AppxItems.Add(vm);
                }
                OnPropertyChanged(nameof(SelectedAppxCount));
                OnPropertyChanged(nameof(HasSelectedAppx));
                OnPropertyChanged(nameof(AppxRemoveLabel));
                SetStatus(res.Success
                    ? (IsEn ? $"Removed {targets.Count} selected app(s)." : $"Удалено приложений: {targets.Count}.")
                    : (res.WasCancelledByUser ? (IsEn ? "Cancelled." : "Отменено.") : res.Message),
                    isError: !res.Success && !res.WasCancelledByUser);
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsBusy = false);
        }
    }

    private async Task RunFixAsync(string fixAction)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var res = await _engine.ExecuteSingleActionAsync(new BoostPlanStep { Action = fixAction }).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() => SetStatus(
                res.Success
                    ? (IsEn ? "Fix executed successfully." : "Исправление успешно выполнено.")
                    : (res.WasCancelledByUser ? (IsEn ? "Cancelled." : "Отменено.") : res.Message),
                isError: !res.Success && !res.WasCancelledByUser));
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsBusy = false);
        }
    }

    private async Task CreateRestorePointNowAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        SetStatus(IsEn ? "Creating Windows System Restore Point..." : "Создание Точки восстановления Windows...", isError: false);
        try
        {
            var res = await _engine.CreateRestorePointOnlyAsync($"LivenCenter Boost ({DateTime.Now:yyyy-MM-dd HH:mm})").ConfigureAwait(false);
            Dispatcher.UIThread.Post(() => SetStatus(
                res.RestorePointCreated
                    ? (IsEn ? "Windows System Restore Point created." : "Точка восстановления Windows успешно создана.")
                    : (res.WasCancelledByUser
                        ? (IsEn ? "Cancelled (UAC declined)." : "Отменено (UAC отклонён).")
                        : (IsEn ? "Could not create restore point (check System Protection on C:)." : "Не удалось создать точку восстановления (проверьте Защиту системы на диске C:).")),
                isError: !res.RestorePointCreated && !res.WasCancelledByUser));
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsBusy = false);
        }
    }

    private async Task RollbackSnapshotAsync(SnapshotItemViewModel snapVm)
    {
        if (IsBusy) return;
        IsBusy = true;
        SetStatus(IsEn ? "Restoring saved snapshot..." : "Откат к сохранённому снимку...", isError: false);
        try
        {
            var res = await _engine.RollbackSnapshotAsync(snapVm.Snapshot).ConfigureAwait(false);
            if (!res.WasCancelledByUser)
                await RefreshAllAsync().ConfigureAwait(false);

            Dispatcher.UIThread.Post(() => SetStatus(
                res.Success
                    ? (IsEn ? $"Rolled back snapshot ({snapVm.DateDisplay}). Reboot recommended." : $"Откат снимка ({snapVm.DateDisplay}) выполнен. Рекомендуется перезагрузка.")
                    : (res.WasCancelledByUser ? (IsEn ? "Cancelled." : "Отменено.") : res.Message),
                isError: !res.Success && !res.WasCancelledByUser));
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsBusy = false);
        }
    }

    public void ExportCurrentPreset(string filePath)
    {
        var preset = new BoostPresetFile
        {
            Name = $"LivenBoost_{DateTime.Now:yyyyMMdd}",
            EnabledTweakIds = _allTweaks.Where(t => t.IsSelected).Select(t => t.Id).ToList(),
            Win32PrioritySeparation = _selectedWin32Priority
        };
        BoostConfigStore.ExportPreset(filePath, preset);
        SetStatus(IsEn ? $"Exported preset ({preset.EnabledTweakIds.Count} tweaks)." : $"Пресет сохранён (твиков: {preset.EnabledTweakIds.Count}).", isError: false);
    }

    public void ImportPresetFile(string filePath)
    {
        try
        {
            var preset = BoostConfigStore.ImportPreset(filePath);
            var set = preset.EnabledTweakIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var t in _allTweaks)
            {
                if (t.Risk == BoostRiskLevel.Expert && !IsExpertUnlocked) continue;
                t.SetSelectedSilent(set.Contains(t.Id));
            }
            if (IsExpertUnlocked && preset.Win32PrioritySeparation is 0x02 or 0x26 or 0x1A)
            {
                _selectedWin32Priority = preset.Win32PrioritySeparation.Value;
                OnPropertyChanged(nameof(IsWin32Default));
                OnPropertyChanged(nameof(IsWin32Short));
                OnPropertyChanged(nameof(IsWin32Long));
            }
            NotifyPendingCounts();
            if (HasPendingChanges)
                OpenSummaryModal();
            else
                SetStatus(IsEn ? $"Imported '{preset.Name}': all settings already match." : $"Пресет «{preset.Name}» уже совпадает с текущими настройками.", isError: false);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    private void ReloadSnapshots()
    {
        Snapshots.Clear();
        foreach (var s in _configStore.LoadSnapshots())
            Snapshots.Add(new SnapshotItemViewModel(s, IsEn));
        OnPropertyChanged(nameof(HasSnapshots));
    }

    private void NotifyPendingCounts()
    {
        OnPropertyChanged(nameof(PendingChangesCount));
        OnPropertyChanged(nameof(HasPendingChanges));
        OnPropertyChanged(nameof(HasPendingWin32Priority));
        OnPropertyChanged(nameof(ApplyBarLabel));
        OnPropertyChanged(nameof(AppliedSafeCount));
        OnPropertyChanged(nameof(TotalSafeCount));
        OnPropertyChanged(nameof(OptimizationPercent));
        OnPropertyChanged(nameof(OptimizationScoreText));
        OnPropertyChanged(nameof(OptimizationSubText));
    }

    private void NotifyEnvProperties()
    {
        OnPropertyChanged(nameof(OsDisplay));
        OnPropertyChanged(nameof(CpuDisplay));
        OnPropertyChanged(nameof(GpuDisplay));
        OnPropertyChanged(nameof(RamDisplay));
        OnPropertyChanged(nameof(PowerPlanDisplay));
        OnPropertyChanged(nameof(DeviceFormDisplay));
        OnPropertyChanged(nameof(ShowX3dBanner));
        OnPropertyChanged(nameof(X3dBannerText));
        OnPropertyChanged(nameof(ShowLaptopBanner));
        OnPropertyChanged(nameof(LaptopBannerText));
        OnPropertyChanged(nameof(QuickStatusGameMode));
        OnPropertyChanged(nameof(QuickStatusHags));
        OnPropertyChanged(nameof(QuickStatusVbs));
        OnPropertyChanged(nameof(QuickStatusGpuMsi));
        OnPropertyChanged(nameof(IsWin32Default));
        OnPropertyChanged(nameof(IsWin32Short));
        OnPropertyChanged(nameof(IsWin32Long));
    }

    private void SetStatus(string message, bool isError)
    {
        IsStatusError = isError;
        StatusBanner = message;
    }

    private void RefreshLocalization()
    {
        foreach (var t in _allTweaks) t.SetLanguage(IsEn);
        foreach (var c in CleanupCategories) c.SetLanguage(IsEn);
        foreach (var a in AppxItems) a.SetLanguage(IsEn);
        ReloadSnapshots();
        OnPropertyChanged(string.Empty);
    }

    public void Dispose() { }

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
