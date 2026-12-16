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
    private bool _isExpanded;
    private bool _isEn;
    private readonly SystemEnvironmentInfo _env;
    private readonly bool _isSupported;
    private readonly string _unsupportedRu;
    private readonly string _unsupportedEn;

    private static readonly Geometry ChevronRightGeom = Geometry.Parse("M9 6L15 12L9 18");
    private static readonly Geometry ChevronDownGeom = Geometry.Parse("M6 9L12 15L18 9");

    public TweakDefinition Def { get; }
    public string Id => Def.Id;
    public BoostSectionGroup Group => Def.Group;
    public BoostRiskLevel Risk => Def.Risk;
    public BoostImpactLevel Impact => Def.Impact;

    public string SubGroup => _isEn ? Def.SubGroupEn : Def.SubGroupRu;
    public string Title => _isEn ? Def.TitleEn : Def.TitleRu;
    public string Description => _isEn ? Def.DescriptionEn : Def.DescriptionRu;
    public string WhatBreaks => _isEn ? Def.WhatBreaksEn : Def.WhatBreaksRu;
    public string DescriptionHeaderLabel => _isEn ? "WHAT IT DOES" : "ЧТО ДЕЛАЕТ";
    public string ConsequenceHeaderLabel => _isEn ? "SIDE EFFECTS & IMPACT" : "ЧТО ИЗМЕНИТСЯ / ПОСЛЕДСТВИЯ";
    public string WhatBreaksLabel => _isEn ? "Side effects:" : "Что изменится:";
    public string SourceTag => Def.SourceTag;

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded != value)
            {
                _isExpanded = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ChevronGeometry));
                OnPropertyChanged(nameof(ExpandToggleTooltip));
            }
        }
    }
    public Geometry ChevronGeometry => _isExpanded ? ChevronDownGeom : ChevronRightGeom;
    public string ExpandToggleTooltip => _isExpanded
        ? (_isEn ? "Hide details" : "Свернуть описание")
        : (_isEn ? "Show details" : "Показать описание");
    public ICommand ToggleExpandCommand { get; }

    public IBrush ConsequenceBarBrush => Risk switch
    {
        BoostRiskLevel.Safe => new SolidColorBrush(Color.Parse("#10B981")),
        BoostRiskLevel.Moderate => new SolidColorBrush(Color.Parse("#F59E0B")),
        _ => new SolidColorBrush(Color.Parse("#EF4444"))
    };

    public bool IsSupportedOnThisPc => _isSupported;
    public bool ShowUnavailableBadge => !_isSupported;
    public double ContentOpacity => _isSupported ? 1.0 : 0.92;
    public string UnavailableBadgeText => _isEn ? "Unavailable" : "Недоступно";
    public string UnsupportedReason => _isSupported
        ? string.Empty
        : (_isEn ? $"Cannot be applied: {_unsupportedEn}" : $"Нельзя применить на этой системе: {_unsupportedRu}");

    public string HardwareNotice
    {
        get
        {
            if (!_isSupported)
                return string.Empty;
            if (Def.IsDualCcdX3dWarning && _env.IsDualCcdRyzenX3d)
                return _isEn
                    ? "AMD Ryzen Dual-CCD X3D detected: DO NOT disable Game Bar (needed for 3D V-Cache core parking)!"
                    : "Обнаружен AMD Ryzen X3D (Dual-CCD): НЕ отключайте Game Bar — он нужен драйверу AMD для парковки ядер!";
            if (Def.LaptopSensitive && _env.IsLaptop)
                return _isEn
                    ? "Laptop detected: may increase battery drain."
                    : "Обнаружен ноутбук: может увеличить расход батареи.";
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

    public string CurrentStatusText
    {
        get
        {
            if (!_isSupported)
                return _isEn ? "Unavailable" : "Недоступно";
            if (HasPendingChange)
                return _isSelected
                    ? (_isEn ? "+ Will apply" : "+ Включит")
                    : (_isEn ? "− Will revert" : "− Отключит");
            return _isCurrentlyApplied
                ? (_isEn ? "✓ Applied" : "✓ Применено")
                : (_isEn ? "Default" : "По умолчанию");
        }
    }

    public IBrush CurrentStatusBrush
    {
        get
        {
            if (!_isSupported)
                return new SolidColorBrush(Color.Parse("#F59E0B"));
            if (HasPendingChange)
                return _isSelected
                    ? new SolidColorBrush(Color.Parse("#3B82F6"))
                    : new SolidColorBrush(Color.Parse("#F59E0B"));
            return _isCurrentlyApplied
                ? new SolidColorBrush(Color.Parse("#10B981"))
                : new SolidColorBrush(Color.Parse("#8A93A6"));
        }
    }

    public bool ShowAppliedBadge => false; // Status is shown cleanly once on the right under the switch (no duplicate!)
    public string AppliedBadgeText => _isEn ? "✓ Applied" : "✓ Применено";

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
                OnPropertyChanged(nameof(CurrentStatusBrush));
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
            if (!_isSupported)
                return;
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasPendingChange));
                OnPropertyChanged(nameof(PendingActionText));
                OnPropertyChanged(nameof(CurrentStatusText));
                OnPropertyChanged(nameof(CurrentStatusBrush));
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool HasPendingChange => _isSupported && _isSelected != _isCurrentlyApplied;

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
        ToggleExpandCommand = new ItemRelayCommand(() => IsExpanded = !IsExpanded);
    }

    private sealed class ItemRelayCommand : ICommand
    {
        private readonly Action _run;
        public ItemRelayCommand(Action run) => _run = run;
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => _run();
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }

    public void SetSelectedSilent(bool val)
    {
        if (!_isSupported)
            return;
        if (_isSelected != val)
        {
            _isSelected = val;
            OnPropertyChanged(nameof(IsSelected));
            OnPropertyChanged(nameof(HasPendingChange));
            OnPropertyChanged(nameof(PendingActionText));
            OnPropertyChanged(nameof(CurrentStatusText));
            OnPropertyChanged(nameof(CurrentStatusBrush));
        }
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
    public string WarningText => _isEn ? (Info.WarningEn ?? string.Empty) : (Info.WarningRu ?? string.Empty);
    public bool HasWarning => !string.IsNullOrWhiteSpace(WarningText);
    public string SizeDisplay => Info.Id == "recycle_bin"
        ? (_isEn ? "System bin" : "Корзина")
        : $"{StartupAndCleanupService.FormatBytes(Info.SizeBytes, _isEn)} ({Info.FileCount})";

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
        // Only genuinely safe temp caches selected by default; NEVER Shader Cache or Recycle Bin!
        _isSelected = info.IsSafeQuickClean;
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
    public string CautionText => _isEn ? (Info.CautionEn ?? string.Empty) : (Info.CautionRu ?? string.Empty);
    public bool HasCaution => !string.IsNullOrWhiteSpace(CautionText);
    public bool InOptimalPreset => Info.InOptimalPreset;
    public bool IsInstalled => Info.IsInstalled;
    public double ContentOpacity => IsInstalled ? 1.0 : 0.86;
    public string GroupBadgeText => InOptimalPreset
        ? (_isEn ? "Optimal junk" : "Безопасно удалить")
        : (_isEn ? "Built-in app" : "Базовое Windows");
    public IBrush GroupBadgeBg => InOptimalPreset
        ? new SolidColorBrush(Color.Parse("#223B82F6"))
        : new SolidColorBrush(Color.Parse("#26F59E0B"));
    public IBrush GroupBadgeFg => InOptimalPreset
        ? new SolidColorBrush(Color.Parse("#3B82F6"))
        : new SolidColorBrush(Color.Parse("#F59E0B"));

    public string StatusText => IsInstalled
        ? (_isEn ? "Installed" : "Установлено")
        : (_isEn ? "⚠ Not installed" : "⚠ Не установлено");
    public IBrush StatusBrush => IsInstalled
        ? new SolidColorBrush(Color.Parse("#10B981"))
        : new SolidColorBrush(Color.Parse("#F59E0B"));

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!IsInstalled) return;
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
    private readonly List<StartupItemViewModel> _allStartupItems = new();
    private readonly List<AppxItemViewModel> _allAppxItems = new();

    private SystemEnvironmentInfo _env = new();
    private bool _isInnerSidebarExpanded = true;
    private string _activeSection = "overview";
    private string _searchQuery = string.Empty;
    private string _riskFilter = "all";
    private bool _isBusy;
    private string _statusBanner = string.Empty;
    private bool _isStatusError;
    private bool _isQuestionnaireOpen;
    private int _wizardStep = 1; // 1..6 step-by-step wizard like BoosterX
    private bool _isSummaryModalOpen;
    private bool _createRestorePointOnApply;
    private int _selectedWin32Priority;
    private string _startupSearchQuery = string.Empty;
    private bool _showOnlyInstalledAppx = true;

    // Step-by-step Questionnaire Answers (auto-initialized from live PC state!)
    private bool _qIsLaptopBattery;
    private bool _qKeepAnimations = true;
    private bool _qUsesXbox;
    private bool _qUsesPrinter;
    private bool _qPauseUpdates;
    private bool _qUsesAntiCheats = true;

    public ObservableCollection<TweakItemViewModel> VisibleTweaks { get; } = new();
    public ObservableCollection<TweakItemViewModel> PendingSummaryItems { get; } = new();
    public ObservableCollection<StartupItemViewModel> VisibleStartupItems { get; } = new();
    public ObservableCollection<CleanupCategoryViewModel> CleanupCategories { get; } = new();
    public ObservableCollection<AppxItemViewModel> VisibleAppxItems { get; } = new();
    public ObservableCollection<string> DefenderExclusions { get; } = new();
    public ObservableCollection<SnapshotItemViewModel> Snapshots { get; } = new();

    private bool IsEn => string.Equals(_host.CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);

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

    // Warning Gates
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

    // Hardware & Overview Metrics
    public string OsDisplay => _env.OsDisplayName;
    public string CpuDisplay => _env.CpuName;
    public string GpuDisplay => $"{_env.GpuName} ({_env.GpuVendor})";
    public string RamDisplay => $"{_env.TotalRamGb:0.#} GB";
    public string PowerPlanDisplay => _env.ActivePowerPlanName;
    public string DeviceFormDisplay => _env.IsLaptop
        ? (IsEn ? "Laptop (Battery)" : "Ноутбук (батарея)")
        : (IsEn ? "Desktop PC (AC)" : "Стационарный ПК");

    // Overview Quick Clean (RAM + Safe Disk Junk ONLY — zero Recycle Bin, zero Shader Cache!)
    public int RamUsagePercent => _env.RamUsagePercent;
    public string RamLiveSummary => IsEn
        ? $"Used {_env.UsedRamGb:0.0} / {_env.TotalRamGb:0.0} GB · Free {_env.AvailableRamGb:0.0} GB ({_env.RamUsagePercent}%)"
        : $"Занято {_env.UsedRamGb:0.0} / {_env.TotalRamGb:0.0} ГБ · Свободно {_env.AvailableRamGb:0.0} ГБ ({_env.RamUsagePercent}%)";
    public long QuickSafeDiskJunkBytes => CleanupCategories.Where(c => c.Info.IsSafeQuickClean).Sum(c => c.Info.SizeBytes);
    public string QuickSafeDiskJunkDisplay => StartupAndCleanupService.FormatBytes(QuickSafeDiskJunkBytes, IsEn);
    public string QuickCleanSectionTitle => IsEn ? "Quick Safe Cleanup (No Recycle Bin / No Shaders)" : "Быстрая безопасная очистка";
    public string QuickCleanDiskNote => IsEn
        ? "Only temporary files & crash dumps (%TEMP%, Windows\\Temp, WER). Recycle Bin, shader cache & personal files are never touched."
        : "Только временные файлы и дампы (%TEMP%, Windows\\Temp, WER). Корзина, кэш шейдеров и личные файлы не затрагиваются.";
    public string QuickCleanRamBtnLabel => IsEn ? "Free Standby RAM" : "Очистить ОЗУ";
    public string QuickCleanDiskBtnLabel => IsEn ? "Clean temp files" : "Очистить мусор";

    // Human-readable Overview Status Indicators (Point 7!)
    public string StatusGameModeTitle => IsEn ? "Game Mode" : "Игровой режим";
    public string StatusGameModeHint => IsEn ? "Prioritizes active games in Windows" : "Приоритет активной игре в Windows";
    public string QuickStatusGameMode => _env.IsGameModeEnabled ? (IsEn ? "✓ On" : "✓ Включён") : (IsEn ? "Off" : "Выключен");
    public IBrush QuickStatusGameModeBrush => _env.IsGameModeEnabled ? GreenBrush : AmberBrush;

    public string StatusHagsTitle => IsEn ? "GPU Scheduler (HAGS)" : "Планировщик GPU (HAGS)";
    public string StatusHagsHint => IsEn ? "Hardware-accelerated GPU queue" : "Очередь кадров силами видеокарты";
    public string QuickStatusHags => !_env.IsHagsSupported
        ? (IsEn ? "Unsupported" : "Не поддерживается")
        : _env.IsHagsEnabled ? (IsEn ? "✓ On" : "✓ Включён") : (IsEn ? "Off" : "Выключен");
    public IBrush QuickStatusHagsBrush => !_env.IsHagsSupported ? AmberBrush : (_env.IsHagsEnabled ? GreenBrush : MutedBrush);

    public string StatusVbsTitle => IsEn ? "Core Isolation (VBS)" : "Изоляция ядра (VBS)";
    public string StatusVbsHint => IsEn ? "Kernel security (affects CPU FPS & anti-cheats)" : "Защита ядра (влияет на CPU FPS и античиты)";
    public string QuickStatusVbs => _env.IsVbsEnabled ? (IsEn ? "Enabled" : "Включена") : (IsEn ? "Off" : "Выключена");
    public IBrush QuickStatusVbsBrush => _env.IsVbsEnabled ? BlueBrush : MutedBrush;

    public string StatusMsiTitle => IsEn ? "GPU Interrupts (MSI)" : "Прерывания GPU (MSI)";
    public string StatusMsiHint => IsEn ? "Low-latency message interrupts on GPU" : "Быстрый режим обработки прерываний GPU";
    public string QuickStatusGpuMsi => !_env.HasGpuMsiCapability
        ? (IsEn ? "Unavailable" : "Недоступно")
        : _env.IsGpuMsiEnabled ? (IsEn ? "✓ MSI Active" : "✓ MSI активен") : (IsEn ? "Legacy (Line)" : "Устаревший");
    public IBrush QuickStatusGpuMsiBrush => !_env.HasGpuMsiCapability ? AmberBrush : (_env.IsGpuMsiEnabled ? GreenBrush : AmberBrush);

    private static readonly IBrush GreenBrush = new SolidColorBrush(Color.Parse("#10B981"));
    private static readonly IBrush AmberBrush = new SolidColorBrush(Color.Parse("#F59E0B"));
    private static readonly IBrush BlueBrush = new SolidColorBrush(Color.Parse("#3B82F6"));
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#94A3B8"));

    public bool ShowX3dBanner => _env.IsDualCcdRyzenX3d;
    public string X3dBannerText => IsEn
        ? "AMD Ryzen Dual-CCD X3D CPU detected! Boost protects Xbox Game Bar so AMD 3D V-Cache core parking keeps working."
        : "Обнаружен процессор AMD Ryzen X3D (Dual-CCD)! Boost защищает Xbox Game Bar, чтобы драйвер AMD правильно парковал ядра в играх.";
    public bool ShowLaptopBanner => _env.IsLaptop;
    public string LaptopBannerText => IsEn
        ? "Laptop detected: battery-draining tweaks (Ultimate Plan, Core Parking, Hibernation) are marked with warnings and excluded from Safe Preset."
        : "Обнаружен ноутбук: твики с повышенным расходом батареи (Ultimate-схема, парковка ядер, гибернация) помечены предупреждением и исключены из безопасного пресета.";

    public int AppliedSafeCount => _allTweaks.Count(t => t.Def.InSafePreset && t.IsSupportedOnThisPc && t.IsCurrentlyApplied);
    public int SelectedSafeCount => _allTweaks.Count(t => t.Def.InSafePreset && t.IsSupportedOnThisPc && t.IsSelected);
    public int TotalSafeCount => _allTweaks.Count(t => t.Def.InSafePreset && t.IsSupportedOnThisPc);
    public int OptimizationPercent => TotalSafeCount > 0 ? (int)Math.Round(100.0 * AppliedSafeCount / TotalSafeCount) : 0;
    public int ProjectedOptimizationPercent => TotalSafeCount > 0 ? (int)Math.Round(100.0 * SelectedSafeCount / TotalSafeCount) : 0;
    public bool HasProjectedDelta => ProjectedOptimizationPercent != OptimizationPercent || HasPendingChanges;
    public string OptimizationScoreText => $"{OptimizationPercent}%";
    public string OptimizationDeltaText => HasProjectedDelta
        ? (IsEn ? $"→ {ProjectedOptimizationPercent}% ({PendingChangesCount} pending)" : $"→ {ProjectedOptimizationPercent}% (изм.: {PendingChangesCount})")
        : string.Empty;
    public string OptimizationSubText => IsEn
        ? $"{AppliedSafeCount} of {TotalSafeCount} safe optimizations active"
        : $"Применено {AppliedSafeCount} из {TotalSafeCount} безопасных оптимизаций";

    // Live Section Change-Tracking Progress Bar (BoosterX style!)
    public int SectionSupportedCount => VisibleTweaks.Count(t => t.IsSupportedOnThisPc);
    public int SectionAppliedCount => VisibleTweaks.Count(t => t.IsSupportedOnThisPc && t.IsCurrentlyApplied);
    public int SectionSelectedCount => VisibleTweaks.Count(t => t.IsSupportedOnThisPc && t.IsSelected);
    public int SectionPendingCount => VisibleTweaks.Count(t => t.HasPendingChange);
    public int SectionAppliedPercent => SectionSupportedCount > 0 ? (int)Math.Round(100.0 * SectionAppliedCount / SectionSupportedCount) : 0;
    public int SectionProjectedPercent => SectionSupportedCount > 0 ? (int)Math.Round(100.0 * SectionSelectedCount / SectionSupportedCount) : 0;
    public string SectionProgressLabel
    {
        get
        {
            if (SectionSupportedCount == 0)
                return IsEn ? "No configurable items in current filter" : "Нет доступных параметров в фильтре";
            if (SectionPendingCount > 0)
                return IsEn
                    ? $"Section progress: {SectionAppliedCount} → {SectionSelectedCount} of {SectionSupportedCount} ({SectionAppliedPercent}% → {SectionProjectedPercent}%)"
                    : $"Прогресс раздела: {SectionAppliedCount} → {SectionSelectedCount} из {SectionSupportedCount} ({SectionAppliedPercent}% → {SectionProjectedPercent}%)";
            return IsEn
                ? $"Section progress: {SectionAppliedCount} of {SectionSupportedCount} active ({SectionAppliedPercent}%)"
                : $"Прогресс раздела: активно {SectionAppliedCount} из {SectionSupportedCount} ({SectionAppliedPercent}%)";
        }
    }
    public string SectionPendingBadgeText => SectionPendingCount > 0
        ? (IsEn ? $"{SectionPendingCount} pending" : $"Изменений: {SectionPendingCount}")
        : (IsEn ? "Synced" : "Актуально");

    // Select All / Deselect All visible supported tweaks in current filter (non-Expert only!)
    public bool ShowSelectAllVisibleButton => !IsExpertActive && SectionSupportedCount > 0;
    public bool AreAllVisibleSupportedSelected => SectionSupportedCount > 0 && VisibleTweaks.Where(t => t.IsSupportedOnThisPc).All(t => t.IsSelected);
    public string SelectAllVisibleLabel => AreAllVisibleSupportedSelected
        ? (IsEn ? "Deselect all" : "Снять все")
        : (IsEn ? $"Select all ({SectionSupportedCount})" : $"Выбрать все ({SectionSupportedCount})");

    // Search & Filters
    public string SearchQuery
    {
        get => _searchQuery;
        set { if (_searchQuery != value) { _searchQuery = value; OnPropertyChanged(); RebuildVisibleTweaks(); } }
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
        set { if (_startupSearchQuery != value) { _startupSearchQuery = value; OnPropertyChanged(); RebuildVisibleStartup(); } }
    }
    public string StartupCountSummary => IsEn
        ? $"Found {_allStartupItems.Count} entries (Registry Run, Run32, Startup folders, Store apps & Task Scheduler)"
        : $"Найдено элементов: {_allStartupItems.Count} (Run, Run32, папки автозагрузки, Store-приложения и Планировщик задач)";

    public bool ShowOnlyInstalledAppx
    {
        get => _showOnlyInstalledAppx;
        set { if (_showOnlyInstalledAppx != value) { _showOnlyInstalledAppx = value; OnPropertyChanged(); RebuildVisibleAppx(); } }
    }

    // Pending Changes
    public int PendingChangesCount => _allTweaks.Count(t => t.HasPendingChange) + (HasPendingWin32Priority ? 1 : 0);
    public bool HasPendingChanges => PendingChangesCount > 0;
    public bool HasPendingWin32Priority => _selectedWin32Priority != _env.Win32PrioritySeparationValue && _selectedWin32Priority is 0x02 or 0x26 or 0x1A;
    public string ApplyBarLabel => IsEn ? $"Review & Apply ({PendingChangesCount})" : $"Проверить и применить ({PendingChangesCount})";

    public bool IsWin32Default => _selectedWin32Priority == 0x02;
    public bool IsWin32Short => _selectedWin32Priority == 0x26;
    public bool IsWin32Long => _selectedWin32Priority == 0x1A;

    // Busy & Banner
    public bool IsBusy
    {
        get => _isBusy;
        private set { if (_isBusy != value) { _isBusy = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanInteract)); } }
    }
    public bool CanInteract => !_isBusy;
    public string StatusBanner
    {
        get => _statusBanner;
        private set { if (_statusBanner != value) { _statusBanner = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasStatusBanner)); } }
    }
    public bool HasStatusBanner => !string.IsNullOrWhiteSpace(_statusBanner);
    public bool IsStatusError
    {
        get => _isStatusError;
        private set { if (_isStatusError != value) { _isStatusError = value; OnPropertyChanged(); } }
    }

    // Step-by-step Wizard (1..6)
    public bool IsQuestionnaireOpen
    {
        get => _isQuestionnaireOpen;
        set { if (_isQuestionnaireOpen != value) { _isQuestionnaireOpen = value; OnPropertyChanged(); } }
    }
    public int WizardStep
    {
        get => _wizardStep;
        set
        {
            var clamped = Math.Clamp(value, 1, 6);
            if (_wizardStep != clamped)
            {
                _wizardStep = clamped;
                NotifyWizardStepChanged();
            }
        }
    }
    public int WizardProgressPercent => (int)Math.Round(_wizardStep * 100.0 / 6.0);
    public string WizardStepCounter => IsEn ? $"Step {_wizardStep} of 6" : $"Шаг {_wizardStep} из 6";
    public bool CanWizardGoBack => _wizardStep > 1;
    public bool IsWizardLastStep => _wizardStep == 6;
    public bool IsWizardNotLastStep => _wizardStep < 6;

    public string WizardStepTitle => _wizardStep switch
    {
        1 => IsEn ? "Power & Device Form Factor" : "Питание и тип устройства",
        2 => IsEn ? "Window Animations & Visual Effects" : "Плавные анимации и визуальные эффекты",
        3 => IsEn ? "Xbox Game Bar & Background Recording" : "Xbox Game Bar и запись клипов (Win+G)",
        4 => IsEn ? "Printers & Print to PDF" : "Принтеры и «Печать в PDF»",
        5 => IsEn ? "Windows Automatic Updates" : "Автоматические обновления Windows",
        _ => IsEn ? "Anti-Cheats & System Security" : "Античиты и безопасность системы"
    };

    public string WizardLiveStatusText => _wizardStep switch
    {
        1 => IsEn ? $"Detected on your PC: {DeviceFormDisplay} · Plan: {PowerPlanDisplay}" : $"Сейчас на вашем ПК: {DeviceFormDisplay} · Схема: {PowerPlanDisplay}",
        2 => _env.AreWindowAnimationsEnabled
            ? (IsEn ? "Currently on your PC: Smooth window animations are ENABLED" : "Сейчас на вашем ПК: Плавные анимации окон ВКЛЮЧЕНЫ")
            : (IsEn ? "Currently on your PC: Extra window animations are DISABLED" : "Сейчас на вашем ПК: Лишние анимации окон уже ВЫКЛЮЧЕНЫ"),
        3 => !_env.IsXboxGameBarInstalled
            ? (IsEn ? "Currently on your PC: Xbox Game Bar app is NOT installed (Win+G is already off)" : "Сейчас на вашем ПК: Приложение Xbox Game Bar НЕ установлено (Win+G уже не открывается)")
            : _env.IsDualCcdRyzenX3d
                ? (IsEn ? "Currently on your PC: AMD Ryzen X3D Dual-CCD detected — keeping Game Bar is recommended!" : "Сейчас на вашем ПК: AMD Ryzen X3D (Dual-CCD) — рекомендуется оставить Game Bar!")
                : (IsEn ? "Currently on your PC: Xbox Game Bar is installed" : "Сейчас на вашем ПК: Xbox Game Bar установлен в системе"),
        4 => SystemInspector.ReadServiceStartType("Spooler") == 4
            ? (IsEn ? "Currently on your PC: Print Spooler service is already DISABLED" : "Сейчас на вашем ПК: Служба печати (Spooler) уже ВЫКЛЮЧЕНА")
            : (IsEn ? "Currently on your PC: Print Spooler service is ENABLED" : "Сейчас на вашем ПК: Служба печати (Spooler) ВКЛЮЧЕНА"),
        5 => _env.IsWindowsUpdatePaused
            ? (IsEn ? "Currently on your PC: Automatic Windows updates are PAUSED / Notify-only" : "Сейчас на вашем ПК: Автообновления Windows уже на паузе / в ручном режиме")
            : (IsEn ? "Currently on your PC: Automatic Windows updates are ENABLED" : "Сейчас на вашем ПК: Автообновления Windows ВКЛЮЧЕНЫ"),
        _ => _env.IsVbsEnabled
            ? (IsEn ? "Currently on your PC: Core Isolation (VBS/HVCI) is ENABLED · Safe for Vanguard & FACEIT" : "Сейчас на вашем ПК: Изоляция ядра (VBS) ВКЛЮЧЕНА · Совместимо с Vanguard и FACEIT")
            : (IsEn ? "Currently on your PC: Core Isolation (VBS/HVCI) is OFF" : "Сейчас на вашем ПК: Изоляция ядра (VBS) ВЫКЛЮЧЕНА")
    };

    public string WizardOptionATitle => _wizardStep switch
    {
        1 => IsEn ? "Maximum PC Performance (Plugged In)" : "Максимум производительности (ПК от сети)",
        2 => IsEn ? "Keep Smooth Window Animations" : "Оставить плавные анимации окон",
        3 => IsEn ? "I use Xbox Game Pass / Win+G" : "Пользуюсь Xbox Game Pass / Win+G",
        4 => IsEn ? "I use a Printer or Print to PDF" : "Пользуюсь принтером или «Печатью в PDF»",
        5 => IsEn ? "Safe Pause for Automatic Updates" : "Поставить автообновления на безопасную паузу",
        _ => IsEn ? "Strict Anti-Cheats & Maximum Safety (Recommended)" : "Играю с античитами (Valorant / FACEIT) — максимум безопасности"
    };

    public string WizardOptionADesc => _wizardStep switch
    {
        1 => IsEn
            ? "Enables: Ultimate Performance plan, disables CPU Core Parking, disables Hibernation (frees 4–16 GB), disables PCIe/USB & NIC power saving."
            : "Включит: схему «Максимальная производительность», отключение парковки ядер ЦП, отключение гибернации (освободит 4–16 ГБ), отключение энергосбережения PCIe/USB и сетевой карты.",
        2 => IsEn
            ? "Leaves Windows animations untouched (only disables Start ads, Widgets, Bing Search & Copilot)."
            : "Сохранит плавное сворачивание/разворачивание окон и панели задач. Отключит только рекламу, виджеты, Bing-поиск и Copilot.",
        3 => IsEn
            ? "Keeps Xbox Game Bar and Game DVR active so Xbox Game Pass overlays and clips keep working."
            : "Не тронет Xbox Game Bar и фоновую запись Game DVR — оверлей Win+G и Game Pass будут работать как раньше.",
        4 => IsEn
            ? "Keeps Print Spooler service active so physical printers and Microsoft Print to PDF work normally."
            : "Оставит службу печати (Spooler) включённой — принтеры и системная «Печать в PDF» продолжат работать.",
        5 => IsEn
            ? "Applies official AUOptions=2 + Update Pause + blocks driver overwrites. Zero service breakage — resume anytime for 26H2+."
            : "Включит ручной режим уведомлений (AUOptions=2) + официальную паузу обновлений + запрет подмены драйверов. Службы не ломаются — всегда можно обновиться до 26H2.",
        _ => IsEn
            ? "Never touches VBS/HVCI or Defender protection. Enables only Safe Quiet Defender (15% CPU cap) + Game Mode + MMCSS + FTH fix."
            : "Не трогает VBS/HVCI и защиту Defender. Применит только тихий режим Defender (лимит 15% ЦП), Игровой режим, MMCSS и фикс статтеров FTH."
    };

    public string WizardOptionBTitle => _wizardStep switch
    {
        1 => IsEn ? "Laptop / Save Battery Life" : "У меня ноутбук — беречь батарею и нагрев",
        2 => IsEn ? "Disable Extra Animations (Snappier UI)" : "Отключить лишние анимации (быстрее интерфейс)",
        3 => IsEn ? "I don't use Xbox — disable DVR & Overlay" : "Не пользуюсь Xbox — отключить DVR и оверлей",
        4 => IsEn ? "No Printer — disable Print Spooler" : "Принтера нет — отключить службу печати",
        5 => IsEn ? "Keep Automatic Windows Updates On" : "Оставить автообновления Windows включёнными",
        _ => IsEn ? "Standard Gaming (no strict kernel anti-cheats)" : "Обычные игры (без жёстких античитов)"
    };

    public string WizardOptionBDesc => _wizardStep switch
    {
        1 => IsEn
            ? "Skips Ultimate Power Plan, Core Parking, Hibernation & NIC power tweaks so battery life and Sleep stay intact."
            : "НЕ включает Ultimate-схему, парковку ядер и отключение гибернации — автономность, сон и тихие температуры ноутбука полностью сохраняются.",
        2 => IsEn
            ? "Disables window minimize/taskbar animations and Aero Peek while keeping crisp font smoothing and image thumbnails."
            : "Отключит анимации сворачивания окон, панели задач и Aero Peek, но сохранит чёткое сглаживание шрифтов и превью картинок.",
        3 => IsEn
            ? "Disables background Game DVR recording & Game Bar popups (automatically skipped on Dual-CCD AMD Ryzen X3D!)."
            : "Отключит фоновую запись Game DVR и всплывающий оверлей (на AMD Ryzen X3D Dual-CCD Game Bar автоматически защищён!).",
        4 => IsEn
            ? "Disables Print Spooler service in background (saves RAM & closes print spooler attack surface; reversible in 1 click)."
            : "Отключит фоновую службу Print Spooler (экономит ОЗУ и закрывает лишнюю службу; печать и Print to PDF перестанут работать до включения).",
        5 => IsEn
            ? "Keeps automatic security patches active, but still blocks Windows Update from silently overwriting your GPU drivers."
            : "Автообновления безопасности Windows продолжат приходить, но запрет автоподмены драйверов видеокарты всё равно будет включён.",
        _ => IsEn
            ? "Applies all safe & moderate gaming optimizations. Red Expert tweaks (VBS/MSI/MPO) still remain optional in the Expert tab."
            : "Применит все безопасные игровые оптимизации. Красные экспертные параметры (VBS/MPO/MSI) всё равно останутся на ваше усмотрение во вкладке «Эксперт»."
    };

    public bool IsWizardOptionASelected => _wizardStep switch
    {
        1 => !_qIsLaptopBattery,
        2 => _qKeepAnimations,
        3 => _qUsesXbox,
        4 => _qUsesPrinter,
        5 => _qPauseUpdates,
        _ => _qUsesAntiCheats
    };
    public bool IsWizardOptionBSelected => !IsWizardOptionASelected;
    public IBrush WizardOptionABorderBrush => IsWizardOptionASelected ? WizardSelectedBorderBrush : WizardUnselectedBorderBrush;
    public IBrush WizardOptionBBorderBrush => IsWizardOptionBSelected ? WizardSelectedBorderBrush : WizardUnselectedBorderBrush;

    private static readonly IBrush WizardSelectedBorderBrush = new SolidColorBrush(Color.Parse("#3B82F6"));
    private static readonly IBrush WizardUnselectedBorderBrush = new SolidColorBrush(Color.Parse("#33888888"));

    public bool IsSummaryModalOpen
    {
        get => _isSummaryModalOpen;
        set { if (_isSummaryModalOpen != value) { _isSummaryModalOpen = value; OnPropertyChanged(); } }
    }
    public bool CreateRestorePointOnApply
    {
        get => _createRestorePointOnApply;
        set { if (_createRestorePointOnApply != value) { _createRestorePointOnApply = value; OnPropertyChanged(); } }
    }
    public bool SummaryNeedsReboot => PendingSummaryItems.Any(i => i.Def.RequiresReboot);

    public long TotalDetectedJunkBytes => CleanupCategories.Sum(c => c.Info.SizeBytes);
    public string TotalDetectedJunkDisplay => StartupAndCleanupService.FormatBytes(TotalDetectedJunkBytes, IsEn);
    public int SelectedAppxCount => _allAppxItems.Count(a => a.IsInstalled && a.IsSelected);
    public bool HasSelectedAppx => SelectedAppxCount > 0;
    public int InstalledAppxCount => _allAppxItems.Count(a => a.IsInstalled);
    public bool HasDefenderExclusions => DefenderExclusions.Count > 0;
    public bool HasSnapshots => Snapshots.Count > 0;

    // Settings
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
        set { if (_configStore.Config.AutoBackupBeforeApply != value) { _configStore.Config.AutoBackupBeforeApply = value; _configStore.SaveConfig(); OnPropertyChanged(); } }
    }
    public int WindowsUpdatePauseDays
    {
        get => _configStore.Config.WindowsUpdatePauseDays;
        set { var c = Math.Clamp(value, 7, 365); if (_configStore.Config.WindowsUpdatePauseDays != c) { _configStore.Config.WindowsUpdatePauseDays = c; _configStore.SaveConfig(); OnPropertyChanged(); } }
    }

    // Sidebar Section Group Eyebrows (Hick's Law grouping: 9 items -> 3 clear mental buckets)
    public string SidebarGroupCore => IsEn ? "OPTIMIZATION" : "ОПТИМИЗАЦИЯ";
    public string SidebarGroupMaint => IsEn ? "MAINTENANCE" : "ОБСЛУЖИВАНИЕ";
    public string SidebarGroupAdvanced => IsEn ? "ADVANCED" : "СИСТЕМА";

    public string ActiveSectionTitle => _activeSection switch
    {
        "gaming" => NavGamingLabel,
        "system" => NavSystemLabel,
        "services" => NavServicesLabel,
        "expert" => NavExpertLabel,
        _ => NavOverviewLabel
    };

    public string ActiveSectionSubtitle => _activeSection switch
    {
        "gaming" => IsEn
            ? "Frame pacing, input latency, Game Mode, GPU scheduler and overlay settings."
            : "Плавность кадров, задержка ввода, Игровой режим, планировщик GPU и оверлеи.",
        "system" => IsEn
            ? "Power plans, Windows Update pause, telemetry reduction, UI responsiveness and Defender exclusions."
            : "Питание, пауза обновлений Windows, снижение телеметрии, отклик интерфейса и исключения Defender.",
        "services" => IsEn
            ? "Background Windows services and network adapter latency optimizations."
            : "Фоновые службы Windows и сетевые параметры для стабильного отклика.",
        "expert" => IsEn
            ? "Kernel isolation (VBS/HVCI), GPU MSI interrupts, DWM MPO and CPU scheduler quantums."
            : "Изоляция ядра (VBS/HVCI), прерывания GPU MSI, DWM MPO и кванты планировщика ЦП.",
        _ => string.Empty
    };

    // Labels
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
        ? "Boost modifies real Windows registry keys, services, and power plans. Every tweak displays its impact, risk level, current live state, and exact side effects. Before applying changes, Boost automatically saves a JSON snapshot of your exact current values and offers a Windows System Restore Point. UAC elevation is requested only once when you click Apply."
        : "Boost изменяет реальные параметры реестра, службы и схемы питания Windows. У каждого пункта показаны реальный статус, влияние, цветовой риск и что именно может измениться. Перед применением Boost автоматически сохраняет JSON-снимок ваших исходных значений и предлагает создать Точку восстановления Windows. Права администратора (UAC) запрашиваются один раз при нажатии «Применить».";
    public string ModuleWarningAcceptLabel => IsEn ? "I understand, open Boost" : "Понятно, открыть Boost";

    public string ExpertGateTitle => IsEn ? "Expert Section — Proceed With Caution" : "Экспертный раздел — повышенный риск";
    public string ExpertGateBody => IsEn
        ? "Tweaks here affect kernel isolation (VBS/HVCI), GPU interrupts (MSI Mode), DWM overlays (MPO), and scheduler timings. Disabling VBS/HVCI lowers OS security and may be required by strict anti-cheats (Valorant Vanguard on Win11, FACEIT AC). Everything here is OFF by default and fully reversible."
        : "Параметры здесь затрагивают изоляцию ядра (VBS/HVCI), прерывания GPU (MSI Mode), оверлей DWM (MPO) и планировщик ЦП. Отключение VBS/HVCI снижает защиту ОС и может потребоваться строгим античитам (Valorant Vanguard на Win11, FACEIT AC). Всё здесь выключено по умолчанию и откатывается.";
    public string ExpertGateUnlockLabel => IsEn ? "I understand the risks — unlock Expert" : "Я понимаю риски — открыть Эксперт";

    public string StartQuestionnaireLabel => IsEn ? "Run Setup Wizard (6 steps)" : "Пройти опросник (6 шагов)";
    public string ApplySafePresetLabel => IsEn ? "Select Safe Preset" : "Безопасный пресет";
    public string RescanSystemLabel => IsEn ? "Rescan" : "Обновить статус";
    public string SearchTweaksWatermark => IsEn ? "Search..." : "Поиск...";
    public string FilterAllLabel => IsEn ? "All" : "Все";
    public string FilterSafeLabel => IsEn ? "Safe" : "Безопасно";
    public string FilterModerateLabel => IsEn ? "Trade-off" : "Компромисс";
    public string ResetPendingLabel => IsEn ? "Reset selection" : "Сбросить";
    public string ConfirmApplyLabel => IsEn ? "Apply changes (UAC)" : "Применить (UAC)";
    public string CancelLabel => IsEn ? "Cancel" : "Отмена";
    public string BackLabel => IsEn ? "Back" : "Назад";
    public string NextLabel => IsEn ? "Next" : "Далее";
    public string SummaryTitle => IsEn ? "Review consequences before applying" : "Проверка последствий перед применением";
    public string SummaryCreateRpLabel => IsEn ? "Create Windows System Restore Point before applying (recommended)" : "Создать Точку восстановления Windows перед применением (рекомендуется)";
    public string SummaryRebootNote => IsEn ? "Some selected tweaks require a Windows restart to take full effect." : "Часть выбранных параметров вступит в полную силу после перезагрузки ПК.";
    public string QuestionnaireTitle => IsEn ? "Smart Optimization Wizard" : "Пошаговый опросник настройки";
    public string QuestionnaireFinishLabel => IsEn ? "Review recommended plan" : "Показать итог изменений";

    public string DefenderExclTitle => IsEn ? "Windows Defender — Game Folder Exclusions & Settings" : "Windows Defender — Исключения папок игр и настройки";
    public string DefenderExclHint => IsEn
        ? "Adding game folders removes ~95% of Defender stutters without weakening OS security or triggering antivirus false positives."
        : "Добавление папок игр убирает ~95% микрофризов Defender без ослабления защиты всей ОС и с 0 ложных срабатываний антивирусов.";
    public string AddExclusionLabel => IsEn ? "Add folder..." : "Добавить папку...";
    public string OpenDefenderUiLabel => IsEn ? "Open Windows Security" : "Открыть Безопасность Windows";

    public string CleanupRunLabel => IsEn ? "Clean selected" : "Очистить выбранное";
    public string PurgeStandbyLabel => IsEn ? "Purge Standby RAM" : "Очистить ОЗУ";
    public string AppxSelectOptimalLabel => IsEn ? "Select optimal junk" : "Выбрать оптимальный мусор";
    public string AppxOnlyInstalledLabel => IsEn ? $"Installed only ({InstalledAppxCount})" : $"Только установленные ({InstalledAppxCount})";
    public string AppxRemoveLabel => IsEn ? $"Remove selected ({SelectedAppxCount})" : $"Удалить выбранные ({SelectedAppxCount})";
    public string AppxWarningText => IsEn
        ? "Store & Calculator are protected. Optimal preset selects only safe bloatware (never Xbox/Paint/Photos/Snipping Tool). Removed apps can be reinstalled anytime from Microsoft Store."
        : "Microsoft Store и Калькулятор защищены. Кнопка «Оптимальный мусор» выбирает только безопасный хлам (НЕ трогает Xbox, Paint, Фото и Ножницы). Удалённое можно вернуть из Microsoft Store.";
    public string CreateRestorePointLabel => IsEn ? "Create Restore Point" : "Создать точку восстановления";
    public string ExportPresetLabel => IsEn ? "Export preset" : "Экспорт пресета";
    public string ImportPresetLabel => IsEn ? "Import preset" : "Импорт пресета";
    public string RollbackBtnLabel => IsEn ? "Rollback" : "Откатить";
    public string EmptySnapshotsText => IsEn ? "No rollback snapshots saved yet. A snapshot is saved automatically whenever you apply tweaks." : "Снимков отката пока нет. Снимок сохраняется автоматически при каждом применении твиков.";

    // Commands
    public ICommand ToggleInnerSidebarCommand { get; }
    public ICommand SetSectionCommand { get; }
    public ICommand AcceptModuleWarningCommand { get; }
    public ICommand UnlockExpertCommand { get; }
    public ICommand SetRiskFilterCommand { get; }
    public ICommand ToggleSelectAllVisibleCommand { get; }
    public ICommand RescanAllCommand { get; }
    public ICommand OpenQuestionnaireCommand { get; }
    public ICommand CloseQuestionnaireCommand { get; }
    public ICommand WizardSelectOptionCommand { get; }
    public ICommand WizardPrevCommand { get; }
    public ICommand WizardNextCommand { get; }
    public ICommand ApplyQuestionnaireCommand { get; }
    public ICommand SelectSafePresetCommand { get; }
    public ICommand ResetPendingCommand { get; }
    public ICommand OpenSummaryModalCommand { get; }
    public ICommand CloseSummaryModalCommand { get; }
    public ICommand ConfirmApplyChangesCommand { get; }
    public ICommand SetWin32PriorityCommand { get; }
    public ICommand OpenDefenderSettingsCommand { get; }
    public ICommand RemoveDefenderExclusionCommand { get; }
    public ICommand RunQuickSafeDiskCleanupCommand { get; }
    public ICommand RunCleanupCommand { get; }
    public ICommand PurgeStandbyRamCommand { get; }
    public ICommand SelectOptimalAppxCommand { get; }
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
        ToggleSelectAllVisibleCommand = new SimpleCommand(_ => ToggleSelectAllVisible());
        RescanAllCommand = new SimpleCommand(_ => _ = RefreshAllAsync());
        OpenQuestionnaireCommand = new SimpleCommand(_ => OpenWizardInitializedFromLiveState());
        CloseQuestionnaireCommand = new SimpleCommand(_ => IsQuestionnaireOpen = false);
        WizardSelectOptionCommand = new SimpleCommand(p => SelectWizardOption(p?.ToString() == "A"));
        WizardPrevCommand = new SimpleCommand(_ => { if (_wizardStep > 1) WizardStep--; });
        WizardNextCommand = new SimpleCommand(_ => { if (_wizardStep < 6) WizardStep++; });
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
        RemoveDefenderExclusionCommand = new SimpleCommand(p => { if (p is string path && !string.IsNullOrWhiteSpace(path)) _ = RemoveDefenderExclusionAsync(path); });
        RunQuickSafeDiskCleanupCommand = new SimpleCommand(_ => _ = RunQuickSafeDiskCleanupAsync());
        RunCleanupCommand = new SimpleCommand(_ => _ = RunSelectedCleanupAsync());
        PurgeStandbyRamCommand = new SimpleCommand(_ => _ = PurgeStandbyRamAsync());
        SelectOptimalAppxCommand = new SimpleCommand(_ => SelectOptimalAppx());
        RemoveSelectedAppxCommand = new SimpleCommand(_ => _ = RemoveSelectedAppxAsync());
        RunFixCommand = new SimpleCommand(p => { if (p is string fixId) _ = RunFixAsync(fixId); });
        CreateRestorePointCommand = new SimpleCommand(_ => _ = CreateRestorePointNowAsync());
        RollbackSnapshotCommand = new SimpleCommand(p => { if (p is SnapshotItemViewModel snapVm) _ = RollbackSnapshotAsync(snapVm); });
        DeleteSnapshotCommand = new SimpleCommand(p => { if (p is SnapshotItemViewModel snapVm) { _configStore.DeleteSnapshot(snapVm.Id); ReloadSnapshots(); } });
        OpenModuleSettingsCommand = new SimpleCommand(_ => _host.RequestOpenModuleSettings());

        _host.LanguageChanged += (_, _) => Dispatcher.UIThread.Post(RefreshLocalization);

        if (probeOnInit)
            _ = RefreshAllAsync();
        else
            BuildTweaksFromCurrentEnv();
    }

    private void OpenWizardInitializedFromLiveState()
    {
        // Initialize EVERY wizard question from actual live PC state so switches never contradict reality!
        _qIsLaptopBattery = _env.IsLaptop;
        _qKeepAnimations = _env.AreWindowAnimationsEnabled;
        _qUsesXbox = _env.IsDualCcdRyzenX3d;
        _qUsesPrinter = SystemInspector.ReadServiceStartType("Spooler") != 4;
        _qPauseUpdates = _env.IsWindowsUpdatePaused;
        _qUsesAntiCheats = true;
        _wizardStep = 1;
        NotifyWizardStepChanged();
        IsQuestionnaireOpen = true;
    }

    private void SelectWizardOption(bool optionA)
    {
        switch (_wizardStep)
        {
            case 1: _qIsLaptopBattery = !optionA; break;
            case 2: _qKeepAnimations = optionA; break;
            case 3: _qUsesXbox = optionA; break;
            case 4: _qUsesPrinter = optionA; break;
            case 5: _qPauseUpdates = optionA; break;
            case 6: _qUsesAntiCheats = optionA; break;
        }
        NotifyWizardStepChanged();
    }

    private void NotifyWizardStepChanged()
    {
        OnPropertyChanged(nameof(WizardStep));
        OnPropertyChanged(nameof(WizardProgressPercent));
        OnPropertyChanged(nameof(WizardStepCounter));
        OnPropertyChanged(nameof(CanWizardGoBack));
        OnPropertyChanged(nameof(IsWizardLastStep));
        OnPropertyChanged(nameof(IsWizardNotLastStep));
        OnPropertyChanged(nameof(WizardStepTitle));
        OnPropertyChanged(nameof(WizardLiveStatusText));
        OnPropertyChanged(nameof(WizardOptionATitle));
        OnPropertyChanged(nameof(WizardOptionADesc));
        OnPropertyChanged(nameof(WizardOptionBTitle));
        OnPropertyChanged(nameof(WizardOptionBDesc));
        OnPropertyChanged(nameof(IsWizardOptionASelected));
        OnPropertyChanged(nameof(IsWizardOptionBSelected));
        OnPropertyChanged(nameof(WizardOptionABorderBrush));
        OnPropertyChanged(nameof(WizardOptionBBorderBrush));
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
                OnPropertyChanged(nameof(StartupCountSummary));

                CleanupCategories.Clear();
                foreach (var c in cleanup)
                    CleanupCategories.Add(new CleanupCategoryViewModel(c, IsEn));
                OnPropertyChanged(nameof(TotalDetectedJunkDisplay));
                OnPropertyChanged(nameof(QuickSafeDiskJunkDisplay));

                _allAppxItems.Clear();
                foreach (var a in appx)
                {
                    var vm = new AppxItemViewModel(a, IsEn);
                    vm.SelectionChanged += (_, _) =>
                    {
                        OnPropertyChanged(nameof(SelectedAppxCount));
                        OnPropertyChanged(nameof(HasSelectedAppx));
                        OnPropertyChanged(nameof(AppxRemoveLabel));
                    };
                    _allAppxItems.Add(vm);
                }
                RebuildVisibleAppx();
                OnPropertyChanged(nameof(InstalledAppxCount));
                OnPropertyChanged(nameof(AppxOnlyInstalledLabel));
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
        OnPropertyChanged(nameof(ActiveSectionTitle));
        OnPropertyChanged(nameof(ActiveSectionSubtitle));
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

        NotifySectionProgress();
    }

    private void ToggleSelectAllVisible()
    {
        if (IsExpertActive) return;
        var supported = VisibleTweaks.Where(t => t.IsSupportedOnThisPc).ToList();
        if (supported.Count == 0) return;

        var targetState = !supported.All(t => t.IsSelected);
        foreach (var item in supported)
        {
            // Respect AMD Dual-CCD X3D protection on bulk select
            if (targetState && _env.IsDualCcdRyzenX3d && item.Def.IsDualCcdX3dWarning)
                continue;
            item.SetSelectedSilent(targetState);
        }
        NotifyPendingCounts();
    }

    private void NotifySectionProgress()
    {
        OnPropertyChanged(nameof(SectionSupportedCount));
        OnPropertyChanged(nameof(SectionAppliedCount));
        OnPropertyChanged(nameof(SectionSelectedCount));
        OnPropertyChanged(nameof(SectionPendingCount));
        OnPropertyChanged(nameof(SectionAppliedPercent));
        OnPropertyChanged(nameof(SectionProjectedPercent));
        OnPropertyChanged(nameof(SectionProgressLabel));
        OnPropertyChanged(nameof(SectionPendingBadgeText));
        OnPropertyChanged(nameof(ShowSelectAllVisibleButton));
        OnPropertyChanged(nameof(AreAllVisibleSupportedSelected));
        OnPropertyChanged(nameof(SelectAllVisibleLabel));
    }

    private void RebuildVisibleStartup()
    {
        VisibleStartupItems.Clear();
        var q = _startupSearchQuery.Trim();
        foreach (var item in _allStartupItems)
        {
            if (!string.IsNullOrWhiteSpace(q) &&
                !item.Name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !item.Command.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !item.SourceLabel.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            VisibleStartupItems.Add(item);
        }
    }

    private void RebuildVisibleAppx()
    {
        VisibleAppxItems.Clear();
        foreach (var item in _allAppxItems)
        {
            if (_showOnlyInstalledAppx && !item.IsInstalled)
                continue;
            VisibleAppxItems.Add(item);
        }
    }

    private void SelectOptimalAppx()
    {
        var count = 0;
        foreach (var item in _allAppxItems)
        {
            if (item.IsInstalled && item.InOptimalPreset)
            {
                item.IsSelected = true;
                count++;
            }
        }
        SetStatus(count > 0
            ? (IsEn ? $"Selected {count} optimal bloatware app(s) for removal." : $"Выбрано оптимального мусора: {count}.")
            : (IsEn ? "No optimal bloatware apps found on your PC — system is already clean!" : "На вашем ПК не найдено лишнего мусора из оптимального списка — система уже чистая!"),
            isError: false);
    }

    public void SelectSafePreset()
    {
        foreach (var t in _allTweaks)
        {
            if (t.Risk == BoostRiskLevel.Expert || !t.IsSupportedOnThisPc) continue;
            if (t.Def.InSafePreset)
            {
                if (_env.IsLaptop && t.Def.LaptopSensitive) continue;
                if (_env.IsDualCcdRyzenX3d && t.Def.IsDualCcdX3dWarning) continue;
                t.SetSelectedSilent(true);
            }
        }
        NotifyPendingCounts();
        if (HasPendingChanges)
            OpenSummaryModal();
        else
            SetStatus(IsEn ? "All available Safe Preset optimizations are already active!" : "Все доступные оптимизации безопасного пресета уже активны!", isError: false);
    }

    private void ApplyQuestionnairePlan()
    {
        var answers = new QuestionnaireAnswers
        {
            UsesPrinter = _qUsesPrinter,
            UsesXboxOrGamePass = _qUsesXbox,
            UsesStrictAntiCheats = _qUsesAntiCheats,
            IsLaptopOnBattery = _qIsLaptopBattery,
            PauseWindowsUpdates = _qPauseUpdates,
            KeepVisualAnimations = _qKeepAnimations
        };

        var recommended = TweakCatalog.EvaluateQuestionnaire(answers, _env);
        foreach (var t in _allTweaks)
        {
            if (t.Risk == BoostRiskLevel.Expert || !t.IsSupportedOnThisPc) continue;
            if (recommended.Contains(t.Id))
                t.SetSelectedSilent(true);
        }

        IsQuestionnaireOpen = false;
        NotifyPendingCounts();
        if (HasPendingChanges)
            OpenSummaryModal();
        else
            SetStatus(IsEn ? "Your PC already matches every recommendation from the wizard!" : "Ваш ПК уже соответствует всем рекомендациям опросника!", isError: false);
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
            .OrderByDescending(t => t.Risk)
            .ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase);

        foreach (var item in pending)
            PendingSummaryItems.Add(item);

        if (PendingSummaryItems.Count == 0 && !HasPendingWin32Priority)
            return;

        OnPropertyChanged(nameof(SummaryNeedsReboot));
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
                changes, _env, win32Prio, CreateRestorePointOnApply,
                _configStore.Config.AutoBackupBeforeApply, _configStore.Config.WindowsUpdatePauseDays).ConfigureAwait(false);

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
                        SetStatus(IsEn ? $"Updated startup: {item.Name}" : $"Автозагрузка обновлена: {item.Name}", isError: false);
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
            finally { Dispatcher.UIThread.Post(() => IsBusy = false); }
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
        finally { Dispatcher.UIThread.Post(() => IsBusy = false); }
    }

    private async Task RemoveDefenderExclusionAsync(string folderPath)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var res = await _engine.ExecuteSingleActionAsync(new BoostPlanStep { Action = "defender_remove_excl", StringArg = folderPath }).ConfigureAwait(false);
            var updated = await _maintService.GetDefenderExclusionsAsync().ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                DefenderExclusions.Clear();
                foreach (var p in updated) DefenderExclusions.Add(p);
                OnPropertyChanged(nameof(HasDefenderExclusions));
                SetStatus(res.Success ? (IsEn ? $"Removed exclusion: {folderPath}" : $"Исключение удалено: {folderPath}") : res.Message, isError: !res.Success && !res.WasCancelledByUser);
            });
        }
        finally { Dispatcher.UIThread.Post(() => IsBusy = false); }
    }

    /// <summary>
    /// Overview 1-click safe disk cleanup: ONLY %TEMP%, Windows\Temp and crash minidumps.
    /// NEVER empties Recycle Bin and NEVER deletes GPU Shader Cache!
    /// </summary>
    private async Task RunQuickSafeDiskCleanupAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        SetStatus(IsEn ? "Cleaning safe temporary files..." : "Очистка безопасных временных файлов...", isError: false);
        try
        {
            var safeIds = new HashSet<string> { "user_temp", "win_temp", "minidumps" };
            var (freedUser, elevatedSteps) = await Task.Run(() => _maintService.RunCleanup(safeIds)).ConfigureAwait(false);
            if (elevatedSteps.Count > 0)
                await _engine.ExecuteStepsAsync(elevatedSteps).ConfigureAwait(false);

            var rescanned = await Task.Run(() => _maintService.ScanCleanupCategories()).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                CleanupCategories.Clear();
                foreach (var c in rescanned) CleanupCategories.Add(new CleanupCategoryViewModel(c, IsEn));
                OnPropertyChanged(nameof(TotalDetectedJunkDisplay));
                OnPropertyChanged(nameof(QuickSafeDiskJunkDisplay));
                var freedTxt = StartupAndCleanupService.FormatBytes(freedUser, IsEn);
                SetStatus(IsEn
                    ? $"Safe quick clean done (freed {freedTxt} in temp + system temp). Recycle Bin untouched."
                    : $"Быстрая очистка завершена (освобождено {freedTxt} + системный Temp). Корзина и шейдеры не тронуты.", isError: false);
            });
        }
        finally { Dispatcher.UIThread.Post(() => IsBusy = false); }
    }

    private async Task RunSelectedCleanupAsync()
    {
        if (IsBusy) return;
        var selectedIds = CleanupCategories.Where(c => c.IsSelected).Select(c => c.Id).ToHashSet();
        if (selectedIds.Count == 0) return;
        IsBusy = true;
        SetStatus(IsEn ? "Cleaning selected categories..." : "Очистка выбранных категорий...", isError: false);
        try
        {
            var (freedUser, elevatedSteps) = await Task.Run(() => _maintService.RunCleanup(selectedIds)).ConfigureAwait(false);
            if (elevatedSteps.Count > 0)
                await _engine.ExecuteStepsAsync(elevatedSteps).ConfigureAwait(false);

            var rescanned = await Task.Run(() => _maintService.ScanCleanupCategories()).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                CleanupCategories.Clear();
                foreach (var c in rescanned) CleanupCategories.Add(new CleanupCategoryViewModel(c, IsEn));
                OnPropertyChanged(nameof(TotalDetectedJunkDisplay));
                OnPropertyChanged(nameof(QuickSafeDiskJunkDisplay));
                var freedTxt = StartupAndCleanupService.FormatBytes(freedUser, IsEn);
                SetStatus(IsEn ? $"Cleanup finished (freed {freedTxt} + system caches)." : $"Очистка завершена (освобождено {freedTxt} + системные кэши).", isError: false);
            });
        }
        finally { Dispatcher.UIThread.Post(() => IsBusy = false); }
    }

    private async Task PurgeStandbyRamAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var res = await _engine.ExecuteSingleActionAsync(new BoostPlanStep { Action = "purge_standby" }).ConfigureAwait(false);
            var env = await Task.Run(() => _inspector.Inspect()).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                _env = env;
                NotifyEnvProperties();
                SetStatus(res.Success
                    ? (IsEn ? $"Standby RAM purged cleanly. Free RAM: {env.AvailableRamGb:F1} GB." : $"Standby-кэш ОЗУ очищен. Свободно ОЗУ: {env.AvailableRamGb:F1} ГБ.")
                    : (res.WasCancelledByUser ? (IsEn ? "Cancelled." : "Отменено.") : res.Message),
                    isError: !res.Success && !res.WasCancelledByUser);
            });
        }
        finally { Dispatcher.UIThread.Post(() => IsBusy = false); }
    }

    private async Task RemoveSelectedAppxAsync()
    {
        if (IsBusy) return;
        var targets = _allAppxItems.Where(a => a.IsInstalled && a.IsSelected).ToList();
        if (targets.Count == 0) return;

        IsBusy = true;
        SetStatus(IsEn ? $"Removing {targets.Count} Store app(s)..." : $"Удаление {targets.Count} приложений...", isError: false);
        try
        {
            var steps = targets.Select(t => new BoostPlanStep { Action = "appx_remove", StringArg = t.Pattern });
            var res = await _engine.ExecuteStepsAsync(steps).ConfigureAwait(false);
            var rescanned = await _maintService.ScanInstalledBloatwareAsync().ConfigureAwait(false);

            Dispatcher.UIThread.Post(() =>
            {
                _allAppxItems.Clear();
                foreach (var a in rescanned)
                {
                    var vm = new AppxItemViewModel(a, IsEn);
                    vm.SelectionChanged += (_, _) =>
                    {
                        OnPropertyChanged(nameof(SelectedAppxCount));
                        OnPropertyChanged(nameof(HasSelectedAppx));
                        OnPropertyChanged(nameof(AppxRemoveLabel));
                    };
                    _allAppxItems.Add(vm);
                }
                RebuildVisibleAppx();
                OnPropertyChanged(nameof(InstalledAppxCount));
                OnPropertyChanged(nameof(AppxOnlyInstalledLabel));
                OnPropertyChanged(nameof(SelectedAppxCount));
                OnPropertyChanged(nameof(HasSelectedAppx));
                OnPropertyChanged(nameof(AppxRemoveLabel));
                SetStatus(res.Success
                    ? (IsEn ? $"Removed {targets.Count} selected app(s)." : $"Удалено приложений: {targets.Count}.")
                    : (res.WasCancelledByUser ? (IsEn ? "Cancelled." : "Отменено.") : res.Message),
                    isError: !res.Success && !res.WasCancelledByUser);
            });
        }
        finally { Dispatcher.UIThread.Post(() => IsBusy = false); }
    }

    private async Task RunFixAsync(string fixAction)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var res = await _engine.ExecuteSingleActionAsync(new BoostPlanStep { Action = fixAction }).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() => SetStatus(
                res.Success ? (IsEn ? "Fix executed successfully." : "Исправление успешно выполнено.") : (res.WasCancelledByUser ? (IsEn ? "Cancelled." : "Отменено.") : res.Message),
                isError: !res.Success && !res.WasCancelledByUser));
        }
        finally { Dispatcher.UIThread.Post(() => IsBusy = false); }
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
                        : (IsEn ? "Could not create restore point (check System Protection on C:)." : "Не удалось создать точку восстановления (проверьте Защиту системы на C:).")),
                isError: !res.RestorePointCreated && !res.WasCancelledByUser));
        }
        finally { Dispatcher.UIThread.Post(() => IsBusy = false); }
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
        finally { Dispatcher.UIThread.Post(() => IsBusy = false); }
    }

    public void ExportCurrentPreset(string filePath)
    {
        var preset = new BoostPresetFile
        {
            Name = $"LivenBoost_{DateTime.Now:yyyyMMdd}",
            EnabledTweakIds = _allTweaks.Where(t => t.IsSupportedOnThisPc && t.IsSelected).Select(t => t.Id).ToList(),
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
                if (!t.IsSupportedOnThisPc) continue;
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
        catch (Exception ex) { SetStatus(ex.Message, isError: true); }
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
        OnPropertyChanged(nameof(SelectedSafeCount));
        OnPropertyChanged(nameof(TotalSafeCount));
        OnPropertyChanged(nameof(OptimizationPercent));
        OnPropertyChanged(nameof(ProjectedOptimizationPercent));
        OnPropertyChanged(nameof(HasProjectedDelta));
        OnPropertyChanged(nameof(OptimizationScoreText));
        OnPropertyChanged(nameof(OptimizationDeltaText));
        OnPropertyChanged(nameof(OptimizationSubText));
        NotifySectionProgress();
    }

    private void NotifyEnvProperties()
    {
        OnPropertyChanged(nameof(OsDisplay));
        OnPropertyChanged(nameof(CpuDisplay));
        OnPropertyChanged(nameof(GpuDisplay));
        OnPropertyChanged(nameof(RamDisplay));
        OnPropertyChanged(nameof(RamUsagePercent));
        OnPropertyChanged(nameof(RamLiveSummary));
        OnPropertyChanged(nameof(PowerPlanDisplay));
        OnPropertyChanged(nameof(DeviceFormDisplay));
        OnPropertyChanged(nameof(ShowX3dBanner));
        OnPropertyChanged(nameof(X3dBannerText));
        OnPropertyChanged(nameof(ShowLaptopBanner));
        OnPropertyChanged(nameof(LaptopBannerText));
        OnPropertyChanged(nameof(QuickStatusGameMode));
        OnPropertyChanged(nameof(QuickStatusGameModeBrush));
        OnPropertyChanged(nameof(QuickStatusHags));
        OnPropertyChanged(nameof(QuickStatusHagsBrush));
        OnPropertyChanged(nameof(QuickStatusVbs));
        OnPropertyChanged(nameof(QuickStatusVbsBrush));
        OnPropertyChanged(nameof(QuickStatusGpuMsi));
        OnPropertyChanged(nameof(QuickStatusGpuMsiBrush));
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
        foreach (var a in _allAppxItems) a.SetLanguage(IsEn);
        ReloadSnapshots();
        NotifyWizardStepChanged();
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
