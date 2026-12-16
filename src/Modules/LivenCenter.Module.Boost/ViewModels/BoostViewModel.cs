using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using LivenCenter.Module.Boost.Models;
using LivenCenter.Module.Boost.Services;
using LivenCenter.SDK;

namespace LivenCenter.Module.Boost.ViewModels;

public sealed record WuPauseDurationOption(int Days, string Label)
{
    public override string ToString() => Label;
}

public sealed class WinAccentSwatchViewModel : INotifyPropertyChanged
{
    private bool _isSelected;
    private readonly bool _isEn;
    public WindowsAccentSwatch Swatch { get; }
    public string Hex => Swatch.Hex;
    public string Name => _isEn ? Swatch.NameEn : Swatch.NameRu;
    public IBrush SwatchBrush { get; }
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BorderThickness)));
            }
        }
    }
    public Avalonia.Thickness BorderThickness => _isSelected ? new Avalonia.Thickness(2.5) : new Avalonia.Thickness(1);
    public event PropertyChangedEventHandler? PropertyChanged;

    public WinAccentSwatchViewModel(WindowsAccentSwatch swatch, bool selected, bool isEn)
    {
        Swatch = swatch;
        _isSelected = selected;
        _isEn = isEn;
        SwatchBrush = new SolidColorBrush(Color.Parse(swatch.Hex));
    }
}

public sealed class StartFolderItemViewModel : INotifyPropertyChanged
{
    private bool _isEnabled;
    private bool _suppress;
    private readonly Action _onChanged;
    private bool _isEn;

    public StartFolderDefinition Def { get; }
    public Guid FolderGuid => Def.FolderGuid;
    public string Title => _isEn ? Def.TitleEn : Def.TitleRu;

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled != value)
            {
                _isEnabled = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnabled)));
                if (!_suppress) _onChanged();
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public StartFolderItemViewModel(StartFolderDefinition def, bool enabled, bool isEn, Action onChanged)
    {
        Def = def;
        _isEnabled = enabled;
        _isEn = isEn;
        _onChanged = onChanged;
    }

    public void SetSilent(bool val)
    {
        _suppress = true;
        _isEnabled = val;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnabled)));
        _suppress = false;
    }

    public void SetLanguage(bool isEn)
    {
        _isEn = isEn;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
    }
}

public sealed class TrayIconItemViewModel : INotifyPropertyChanged
{
    private bool _isPromoted;
    private bool _suppress;
    private readonly Action<TrayIconItemViewModel, bool> _onToggle;

    public TrayIconGroupInfo Info { get; }
    public string DisplayName => Info.DisplayName;
    public string FileName => Path.GetFileName(Info.ExecutablePath);
    public string FullPath => Info.ExecutablePath;
    public List<string> SubKeys => Info.RegistrySubKeys;

    public bool IsPromoted
    {
        get => _isPromoted;
        set
        {
            if (_isPromoted != value)
            {
                _isPromoted = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPromoted)));
                if (!_suppress) _onToggle(this, value);
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public TrayIconItemViewModel(TrayIconGroupInfo info, Action<TrayIconItemViewModel, bool> onToggle)
    {
        Info = info;
        _isPromoted = info.IsPromoted;
        _onToggle = onToggle;
    }

    public void SetSilent(bool val)
    {
        _suppress = true;
        _isPromoted = val;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPromoted)));
        _suppress = false;
    }
}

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

    private static readonly Geometry ChevronDownGeom = Geometry.Parse("M6 9L12 15L18 9");
    private static readonly Geometry ChevronUpGeom = Geometry.Parse("M6 15L12 9L18 15");

    private static readonly Dictionary<string, Geometry> IconGeometries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gamepad"] = Geometry.Parse("M6 12H10M8 10V14M15 13H15.01M18 11H18.01M6.5 6H17.5A4.5 4.5 0 0 1 22 10.5V13.5A4.5 4.5 0 0 1 17.5 18H16L14 15.5H10L8 18H6.5A4.5 4.5 0 0 1 2 13.5V10.5A4.5 4.5 0 0 1 6.5 6Z"),
        ["video-off"] = Geometry.Parse("M15 10L21 7V17L15 14M3 7A2 2 0 0 1 5 5H13A2 2 0 0 1 15 7V17A2 2 0 0 1 13 19H5A2 2 0 0 1 3 17V7ZM2 2L22 22"),
        ["overlay"] = Geometry.Parse("M3 5A2 2 0 0 1 5 3H19A2 2 0 0 1 21 5V15A2 2 0 0 1 19 17H5A2 2 0 0 1 3 15V5ZM8 21H16M12 17V21M7 9H13M7 12H11"),
        ["cpu"] = Geometry.Parse("M7 7H17V17H7ZM9 2V5M15 2V5M9 19V22M15 19V22M2 9H5M2 15H5M19 9H22M19 15H22M10 10H14V14H10Z"),
        ["gpu"] = Geometry.Parse("M3 7H21V16H3ZM7 11.5A2.5 2.5 0 1 0 12 11.5A2.5 2.5 0 1 0 7 11.5M16 10V13M18.5 10V13M6 16V19M11 16V19M16 16V19"),
        ["monitor"] = Geometry.Parse("M3 5A2 2 0 0 1 5 3H19A2 2 0 0 1 21 5V14A2 2 0 0 1 19 16H5A2 2 0 0 1 3 14V5ZM8 20H16M12 16V20"),
        ["timer"] = Geometry.Parse("M10 2H14M12 14L15 11M12 6A7 7 0 1 0 12 20A7 7 0 1 0 12 6"),
        ["mouse"] = Geometry.Parse("M12 2C8.7 2 6 4.7 6 8V15C6 18.3 8.7 21 12 21C15.3 21 18 18.3 18 15V8C18 4.7 15.3 2 12 2ZM12 6V10M6 10H18"),
        ["keyboard"] = Geometry.Parse("M3 7A2 2 0 0 1 5 5H19A2 2 0 0 1 21 7V17A2 2 0 0 1 19 19H5A2 2 0 0 1 3 17V7ZM7 9H7.01M10 9H10.01M13 9H13.01M16 9H16.01M7 12H7.01M10 12H10.01M13 12H13.01M16 12H16.01M8 15H16"),
        ["sparkles"] = Geometry.Parse("M12 3L14 9L20 11L14 13L12 19L10 13L4 11L10 9L12 3ZM19 3V7M17 5H21M5 17V21M3 19H7"),
        ["zap"] = Geometry.Parse("M13 2L4.5 13.5H11.5L10.5 22L19.5 10.5H12.5L13 2Z"),
        ["bolt"] = Geometry.Parse("M13 2L4.5 13.5H11.5L10.5 22L19.5 10.5H12.5L13 2Z"),
        ["menu"] = Geometry.Parse("M4 6H20M4 12H20M4 18H14"),
        ["widget"] = Geometry.Parse("M3 3H10V10H3ZM14 3H21V10H14ZM3 14H10V21H3ZM14 14H21V21H14Z"),
        ["megaphone"] = Geometry.Parse("M3 11V13A2 2 0 0 0 5 15H7L12 19V5L7 9H5A2 2 0 0 0 3 11ZM16 8.5A5 5 0 0 1 16 15.5M19 6A9 9 0 0 1 19 18"),
        ["bot"] = Geometry.Parse("M12 3V6M5 9A2 2 0 0 1 7 7H17A2 2 0 0 1 19 9V17A2 2 0 0 1 17 19H7A2 2 0 0 1 5 17V9ZM9 12H9.01M15 12H15.01M9 15.5H15"),
        ["usb"] = Geometry.Parse("M12 3V17M12 3L9 6M12 3L15 6M7 10V13L12 16M17 11V14L12 17M10 19A2 2 0 1 0 14 19A2 2 0 1 0 10 19"),
        ["moon"] = Geometry.Parse("M20 14.5A8 8 0 0 1 9.5 4A8 8 0 1 0 20 14.5Z"),
        ["power"] = Geometry.Parse("M12 3V11M6.3 6.3A8 8 0 1 0 17.7 6.3"),
        ["harddrive"] = Geometry.Parse("M3 13L5.5 6A2 2 0 0 1 7.4 4.5H16.6A2 2 0 0 1 18.5 6L21 13M3 13H21V18A2 2 0 0 1 19 20H5A2 2 0 0 1 3 18V13ZM7 16.5H7.01M10 16.5H10.01"),
        ["eye-off"] = Geometry.Parse("M3 3L21 21M10.6 10.6A2 2 0 0 0 13.4 13.4M9.9 5.2A10.4 10.4 0 0 1 12 5C17 5 20.3 9.3 21.5 12C20.9 13.3 19.9 14.8 18.6 16M6.5 6.6C4.6 8 3.2 10 2.5 12C3.7 14.7 7 19 12 19C13.6 19 15 18.6 16.3 17.9"),
        ["bug"] = Geometry.Parse("M8 6A4 4 0 0 1 16 6V14A4 4 0 0 1 8 14V6ZM4 10H8M16 10H20M4 15H8M16 15H20M9 3L10.5 5M15 3L13.5 5M12 10V18"),
        ["map-pin"] = Geometry.Parse("M12 21C12 21 18 15.2 18 10A6 6 0 0 0 6 10C6 15.2 12 21 12 21ZM12 8A2 2 0 1 0 12 12A2 2 0 1 0 12 8"),
        ["cloud-off"] = Geometry.Parse("M3 3L21 21M17.5 18H7A4.5 4.5 0 0 1 6.5 9.1M10 6.2A5.5 5.5 0 0 1 19.3 10.5A3.5 3.5 0 0 1 20.8 15.8"),
        ["globe"] = Geometry.Parse("M12 2A10 10 0 1 0 12 22A10 10 0 1 0 12 2ZM2 12H22M12 2A15 15 0 0 1 16 12A15 15 0 0 1 12 22A15 15 0 0 1 8 12A15 15 0 0 1 12 2Z"),
        ["search"] = Geometry.Parse("M11 4A7 7 0 1 0 11 18A7 7 0 1 0 11 4ZM16.5 16.5L21 21"),
        ["layers"] = Geometry.Parse("M12 3L2 8L12 13L22 8L12 3ZM2 13L12 18L22 13M2 17L12 22L22 17"),
        ["refresh-cw"] = Geometry.Parse("M21 4V10H15M3 20V14H9M20.4 14A8.5 8.5 0 0 1 5.6 17.4L3 14M3.6 10A8.5 8.5 0 0 1 18.4 6.6L21 10"),
        ["pause-circle"] = Geometry.Parse("M12 3A9 9 0 1 0 12 21A9 9 0 1 0 12 3ZM10 9V15M14 9V15"),
        ["download"] = Geometry.Parse("M12 3V15M7 10L12 15L17 10M4 19H20"),
        ["share"] = Geometry.Parse("M18 5A2.5 2.5 0 1 0 18 10A2.5 2.5 0 1 0 18 5M6 10A2.5 2.5 0 1 0 6 15A2.5 2.5 0 1 0 6 10M18 15A2.5 2.5 0 1 0 18 20A2.5 2.5 0 1 0 18 15M8.3 11.4L15.7 8.4M8.3 13.6L15.7 16.6"),
        ["shield"] = Geometry.Parse("M12 3L19 6V12C19 16.5 16 19.8 12 21C8 19.8 5 16.5 5 12V6L12 3ZM9.5 12L11.2 13.7L14.8 10"),
        ["shield-alert"] = Geometry.Parse("M12 3L19 6V12C19 16.5 16 19.8 12 21C8 19.8 5 16.5 5 12V6L12 3ZM12 8.5V12.5M12 15.5V15.6"),
        ["wrench"] = Geometry.Parse("M14.7 6.3A1 1 0 0 0 14.7 7.7L16.3 9.3A1 1 0 0 0 17.7 9.3L21.5 5.5A6 6 0 0 1 13.5 13.5L6.6 20.4A2.1 2.1 0 0 1 3.6 17.4L10.5 10.5A6 6 0 0 1 18.5 2.5L14.7 6.3Z"),
        ["database"] = Geometry.Parse("M5 6A7 3 0 1 0 19 6A7 3 0 1 0 5 6M5 6V18A7 3 0 0 0 19 18V6M5 12A7 3 0 0 0 19 12"),
        ["printer"] = Geometry.Parse("M6 9V4H18V9M6 15H4A2 2 0 0 1 2 13V11A2 2 0 0 1 4 9H20A2 2 0 0 1 22 11V13A2 2 0 0 1 20 15H18M6 13H18V20H6V13Z"),
        ["disc"] = Geometry.Parse("M12 3A9 9 0 1 0 12 21A9 9 0 1 0 12 3ZM12 9A3 3 0 1 0 12 15A3 3 0 1 0 12 9"),
        ["wifi"] = Geometry.Parse("M5 12.5A10 10 0 0 1 19 12.5M8.5 16A5 5 0 0 1 15.5 16M2 9A14.5 14.5 0 0 1 22 9M12 19.5H12.01"),
        ["lock"] = Geometry.Parse("M6 11H18V20H6V11ZM8 11V7A4 4 0 0 1 16 7V11"),
        ["bell-off"] = Geometry.Parse("M8.7 3A6 6 0 0 1 18 8C18 11.5 19.3 13.7 20 15H18M6.3 6.3A6 6 0 0 0 6 8C6 12 4 14 3 15H15M10 19A2 2 0 0 0 14 19M3 3L21 21"),
        ["layout"] = Geometry.Parse("M3 5A2 2 0 0 1 5 3H19A2 2 0 0 1 21 5V19A2 2 0 0 1 19 21H5A2 2 0 0 1 3 19V5ZM3 15H21M9 15V21"),
        ["clock"] = Geometry.Parse("M12 3A9 9 0 1 0 12 21A9 9 0 1 0 12 3ZM12 7V12L15.5 14"),
        ["folder"] = Geometry.Parse("M3 7A2 2 0 0 1 5 5H9.5L11.5 7H19A2 2 0 0 1 21 9V17A2 2 0 0 1 19 19H5A2 2 0 0 1 3 17V7Z"),
        ["alert"] = Geometry.Parse("M12 3L21 19H3L12 3ZM12 9V13M12 16.5V16.6"),
        ["sliders"] = Geometry.Parse("M4 7H20M4 12H20M4 17H20M9 5V9M15 10V14M10 15V19")
    };

    internal static Geometry ResolveIcon(string key)
        => IconGeometries.TryGetValue(key, out var g) ? g : IconGeometries["sliders"];

    public TweakDefinition Def { get; }
    public string Id => Def.Id;
    public BoostSectionGroup Group => Def.Group;
    public BoostRiskLevel Risk => Def.Risk;
    public BoostImpactLevel Impact => Def.Impact;
    public Geometry IconGeometry => ResolveIcon(Def.IconKey);
    public string SectionKey => Group switch
    {
        BoostSectionGroup.GamingInput => "gaming",
        BoostSectionGroup.SystemPower => "system",
        BoostSectionGroup.Interface => "interface",
        BoostSectionGroup.Telemetry => "telemetry",
        BoostSectionGroup.ServicesNetwork => "services",
        BoostSectionGroup.Defender => "defender",
        _ => "expert"
    };
    public string SectionBadgeText => Group switch
    {
        BoostSectionGroup.GamingInput => _isEn ? "Gaming & Input" : "Игры и ввод",
        BoostSectionGroup.SystemPower => _isEn ? "System & Power" : "Система и питание",
        BoostSectionGroup.Interface => _isEn ? "Interface" : "Интерфейс",
        BoostSectionGroup.Telemetry => _isEn ? "Telemetry" : "Телеметрия",
        BoostSectionGroup.ServicesNetwork => _isEn ? "Services & Net" : "Службы и сеть",
        BoostSectionGroup.Defender => "Windows Defender",
        _ => _isEn ? "Expert" : "Эксперт"
    };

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
    public Geometry ChevronGeometry => _isExpanded ? ChevronUpGeom : ChevronDownGeom;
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
                    ? (_isEn ? "Queued" : "В очереди")
                    : (_isEn ? "Will revert" : "Будет сброшено");
            return _isCurrentlyApplied
                ? (_isEn ? "Applied" : "Применено")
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

    public bool IsWindowsUpdatePauseTweak => Def.Id == "pause-windows-updates";
    public bool ShowWuPauseRenewButton => IsWindowsUpdatePauseTweak && _isSupported && _isCurrentlyApplied;
    public bool HasWuPauseRemainingBadge => IsWindowsUpdatePauseTweak && _isCurrentlyApplied;
    public bool IsWuPauseActiveWithDate => _env.WindowsUpdatePauseExpiryUtc.HasValue && _env.WindowsUpdatePauseExpiryUtc.Value > DateTime.UtcNow;

    public string WuPauseRemainingText
    {
        get
        {
            if (IsWuPauseActiveWithDate)
            {
                var expUtc = _env.WindowsUpdatePauseExpiryUtc!.Value;
                var expLocal = expUtc.ToLocalTime();
                var daysLeft = Math.Max(1, (int)Math.Ceiling((expUtc - DateTime.UtcNow).TotalDays));
                return _isEn
                    ? $"{daysLeft} d left (until {expLocal:yyyy-MM-dd})"
                    : $"Осталось: {daysLeft} дн. (до {expLocal:dd.MM.yyyy})";
            }
            return _isEn
                ? "Pause date expired — renew below"
                : "Срок паузы истёк — можно продлить";
        }
    }

    public IBrush WuPauseRemainingBgBrush => IsWuPauseActiveWithDate
        ? new SolidColorBrush(Color.Parse("#1A10B981"))
        : new SolidColorBrush(Color.Parse("#1FF59E0B"));

    public IBrush WuPauseRemainingFgBrush => IsWuPauseActiveWithDate
        ? new SolidColorBrush(Color.Parse("#10B981"))
        : new SolidColorBrush(Color.Parse("#F59E0B"));

    public string WuPauseDurationLabel => _isEn ? "Pause duration:" : "Срок паузы:";
    public string WuPauseRenewLabel => _isEn ? "Renew" : "Продлить";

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
                OnPropertyChanged(nameof(ShowWuPauseRenewButton));
                OnPropertyChanged(nameof(HasWuPauseRemainingBadge));
                OnPropertyChanged(nameof(WuPauseRemainingText));
                OnPropertyChanged(nameof(WuPauseRemainingBgBrush));
                OnPropertyChanged(nameof(WuPauseRemainingFgBrush));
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
        ? (_isEn ? "Enable" : "Включить")
        : (_isEn ? "Revert" : "Сбросить");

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

public sealed class FixItemViewModel : INotifyPropertyChanged
{
    private static readonly Geometry ChevronDownGeom = Geometry.Parse("M6 9L12 15L18 9");
    private static readonly Geometry ChevronUpGeom = Geometry.Parse("M6 15L12 9L18 15");

    private bool _isExpanded;
    private bool _isEn;

    public BoostFixDefinition Def { get; }
    public string Id => Def.Id;
    public BoostFixCategory Category => Def.Category;
    public Geometry IconGeometry => TweakItemViewModel.ResolveIcon(Def.IconKey);
    public string Title => _isEn ? Def.TitleEn : Def.TitleRu;
    public string Description => _isEn ? Def.DescriptionEn : Def.DescriptionRu;
    public bool ShowRebootBadge => Def.RebootRecommended;
    public string RebootBadgeText => _isEn ? "Reboot" : "Перезагрузка";
    public string FixButtonLabel => _isEn ? "Fix" : "Исправить";
    public string CategoryLabel => Def.Category switch
    {
        BoostFixCategory.System => _isEn ? "System" : "Система",
        BoostFixCategory.Network => _isEn ? "Network" : "Сеть",
        BoostFixCategory.UpdatesStore => _isEn ? "Updates & Store" : "Обновления и Store",
        BoostFixCategory.GamingDisplay => _isEn ? "Gaming & Display" : "Игры и дисплей",
        BoostFixCategory.AudioDevices => _isEn ? "Audio & Devices" : "Звук и устройства",
        _ => _isEn ? "Security & Services" : "Безопасность и службы"
    };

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
            }
        }
    }
    public Geometry ChevronGeometry => _isExpanded ? ChevronUpGeom : ChevronDownGeom;

    public FixItemViewModel(BoostFixDefinition def, bool isEn)
    {
        Def = def;
        _isEn = isEn;
    }

    public void SetLanguage(bool isEn)
    {
        _isEn = isEn;
        OnPropertyChanged(string.Empty);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class GlobalSearchShortcutItem
{
    public required string Title { get; init; }
    public required string Subtitle { get; init; }
    public required string SectionKey { get; init; }
    public required string SectionBadge { get; init; }
    public required string ActionLabel { get; init; }
}

public sealed class SnapshotItemViewModel
{
    public RollbackSnapshot Snapshot { get; }
    public string Id => Snapshot.Id;
    public string Label => Snapshot.Label;
    public string Title => $"{Snapshot.Label} · {DateDisplay}";
    public string Subtitle => DetailsDisplay;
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
    private readonly List<FixItemViewModel> _allFixes = new();
    private readonly List<StartupItemViewModel> _allStartupItems = new();
    private readonly List<AppxItemViewModel> _allAppxItems = new();
    private DispatcherTimer? _liveRamTimer;
    private LiveMemorySnapshot _liveRam;

    private SystemEnvironmentInfo _env = new();
    private bool _isInnerSidebarExpanded = true;
    private string _activeSection = "overview";
    private string _globalSearchQuery = string.Empty;
    private string _searchQuery = string.Empty;
    private string _riskFilter = "all";
    private string _interfaceTab = "colors";
    private string _activeFixCategory = "all";
    private WindowsColorsState _winColors = new();
    private WindowsStartState _winStart = new();
    private bool _suppressPersonalizationEvents;
    private bool _isTrayListExpanded;
    private string _fixSearchQuery = string.Empty;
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

    // BoosterX-style Live Apply Progress & Revert Overlay
    private bool _isApplyOverlayOpen;
    private bool _isApplyInProgress;
    private bool _isApplyFinished;
    private bool _applyHasErrors;
    private int _applyOverlayProgress;
    private string _applyOverlayTitle = string.Empty;
    private string _applyOverlaySubtitle = string.Empty;
    private RollbackSnapshot? _lastAppliedSnapshot;
    private bool _lastApplyReverted;

    // Step-by-step Questionnaire Answers (auto-initialized from live PC state!)
    private bool _qIsLaptopBattery;
    private bool _qKeepAnimations = true;
    private bool _qUsesXbox;
    private bool _qUsesPrinter;
    private bool _qPauseUpdates;
    private bool _qUsesAntiCheats = true;

    public ObservableCollection<TweakItemViewModel> VisibleTweaks { get; } = new();
    public ObservableCollection<TweakItemViewModel> DefenderTweaks { get; } = new();
    public ObservableCollection<TweakItemViewModel> UnavailableTweaks { get; } = new();
    public ObservableCollection<FixItemViewModel> VisibleFixes { get; } = new();
    public ObservableCollection<TweakItemViewModel> GlobalSearchTweaks { get; } = new();
    public ObservableCollection<FixItemViewModel> GlobalSearchFixes { get; } = new();
    public ObservableCollection<TweakItemViewModel> GlobalSearchUnavailable { get; } = new();
    public ObservableCollection<GlobalSearchShortcutItem> GlobalSearchShortcuts { get; } = new();
    public ObservableCollection<TweakItemViewModel> PendingSummaryItems { get; } = new();
    public ObservableCollection<string> ApplyLogLines { get; } = new();
    public ObservableCollection<StartupItemViewModel> VisibleStartupItems { get; } = new();
    public ObservableCollection<CleanupCategoryViewModel> CleanupCategories { get; } = new();
    public ObservableCollection<AppxItemViewModel> VisibleAppxItems { get; } = new();
    public ObservableCollection<string> DefenderExclusions { get; } = new();
    public ObservableCollection<SnapshotItemViewModel> Snapshots { get; } = new();
    public ObservableCollection<WinAccentSwatchViewModel> WinAccentSwatches { get; } = new();
    public ObservableCollection<StartFolderItemViewModel> StartFolders { get; } = new();
    public ObservableCollection<TrayIconItemViewModel> TrayIcons { get; } = new();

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
                OnPropertyChanged(nameof(ShowUnavailableBadgeExpanded));
                OnPropertyChanged(nameof(HasMatchGaming));
                OnPropertyChanged(nameof(HasMatchSystem));
                OnPropertyChanged(nameof(HasMatchInterface));
                OnPropertyChanged(nameof(HasMatchTelemetry));
                OnPropertyChanged(nameof(HasMatchServices));
                OnPropertyChanged(nameof(HasMatchDefender));
                OnPropertyChanged(nameof(HasMatchStartup));
                OnPropertyChanged(nameof(HasMatchCleanup));
                OnPropertyChanged(nameof(HasMatchFixes));
                OnPropertyChanged(nameof(HasMatchExpert));
                OnPropertyChanged(nameof(HasMatchUnavailable));
            }
        }
    }
    public double InnerSidebarWidth => _isInnerSidebarExpanded ? 228 : 62;

    // Global Cross-Tab Search (sits right under "Boost" title above the nav tabs!)
    public string GlobalSearchQuery
    {
        get => _globalSearchQuery;
        set
        {
            if (_globalSearchQuery != value)
            {
                _globalSearchQuery = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsGlobalSearchActive));
                RebuildGlobalSearch();
                NotifySectionVisibilities();
            }
        }
    }
    public bool IsGlobalSearchActive => !string.IsNullOrWhiteSpace(_globalSearchQuery);
    public string GlobalSearchWatermark => IsEn ? "Search all Boost..." : "Поиск по всему Boost...";
    public int GlobalSearchTotalCount => GlobalSearchTweaks.Count + GlobalSearchFixes.Count + GlobalSearchUnavailable.Count + GlobalSearchShortcuts.Count;
    public bool HasGlobalSearchTweaks => GlobalSearchTweaks.Count > 0;
    public bool HasGlobalSearchFixes => GlobalSearchFixes.Count > 0;
    public bool HasGlobalSearchUnavailable => GlobalSearchUnavailable.Count > 0;
    public bool HasGlobalSearchShortcuts => GlobalSearchShortcuts.Count > 0;
    public bool HasNoGlobalSearchResults => IsGlobalSearchActive && GlobalSearchTotalCount == 0;
    public string GlobalSearchSummaryText => IsEn
        ? $"Found {GlobalSearchTotalCount} result(s) across all sections for «{_globalSearchQuery.Trim()}»"
        : $"Найдено результатов во всех разделах: {GlobalSearchTotalCount} по запросу «{_globalSearchQuery.Trim()}»";

    // Live Sidebar Match Badges during Global Search
    public int MatchGaming { get; private set; }
    public int MatchSystem { get; private set; }
    public int MatchInterface { get; private set; }
    public int MatchTelemetry { get; private set; }
    public int MatchServices { get; private set; }
    public int MatchDefender { get; private set; }
    public int MatchStartup { get; private set; }
    public int MatchCleanup { get; private set; }
    public int MatchFixes { get; private set; }
    public int MatchExpert { get; private set; }
    public int MatchUnavailable { get; private set; }
    public bool HasMatchGaming => _isInnerSidebarExpanded && IsGlobalSearchActive && MatchGaming > 0;
    public bool HasMatchSystem => _isInnerSidebarExpanded && IsGlobalSearchActive && MatchSystem > 0;
    public bool HasMatchInterface => _isInnerSidebarExpanded && IsGlobalSearchActive && MatchInterface > 0;
    public bool HasMatchTelemetry => _isInnerSidebarExpanded && IsGlobalSearchActive && MatchTelemetry > 0;
    public bool HasMatchServices => _isInnerSidebarExpanded && IsGlobalSearchActive && MatchServices > 0;
    public bool HasMatchDefender => _isInnerSidebarExpanded && IsGlobalSearchActive && MatchDefender > 0;
    public bool HasMatchStartup => _isInnerSidebarExpanded && IsGlobalSearchActive && MatchStartup > 0;
    public bool HasMatchCleanup => _isInnerSidebarExpanded && IsGlobalSearchActive && MatchCleanup > 0;
    public bool HasMatchFixes => _isInnerSidebarExpanded && IsGlobalSearchActive && MatchFixes > 0;
    public bool HasMatchExpert => _isInnerSidebarExpanded && IsGlobalSearchActive && MatchExpert > 0;
    public bool HasMatchUnavailable => _isInnerSidebarExpanded && IsGlobalSearchActive && MatchUnavailable > 0;

    // Active nav highlight (always reflects selected tab)
    public bool IsOverviewActive => _activeSection == "overview";
    public bool IsGamingActive => _activeSection == "gaming";
    public bool IsSystemActive => _activeSection == "system";
    public bool IsInterfaceActive => _activeSection == "interface";
    public bool IsTelemetryActive => _activeSection == "telemetry";
    public bool IsServicesActive => _activeSection == "services";
    public bool IsDefenderActive => _activeSection == "defender";
    public bool IsStartupActive => _activeSection == "startup";
    public bool IsCleanupActive => _activeSection == "cleanup";
    public bool IsFixesActive => _activeSection == "fixes";
    public bool IsExpertActive => _activeSection == "expert";
    public bool IsUnavailableActive => _activeSection == "unavailable";
    public bool IsRollbackActive => _activeSection == "rollback";
    public bool IsTweakListSection => _activeSection is "gaming" or "system" or "interface" or "telemetry" or "services" or "expert";
    public bool ShowRiskFilterPill => !IsExpertActive && !IsInterfaceActive;

    // Interface Category Sub-Tabs (Colors / Taskbar / Start Menu / Explorer / Desktop)
    public string ActiveInterfaceTab
    {
        get => _interfaceTab;
        set
        {
            if (_interfaceTab != value)
            {
                _interfaceTab = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsUiTabColors));
                OnPropertyChanged(nameof(IsUiTabTaskbar));
                OnPropertyChanged(nameof(IsUiTabStart));
                OnPropertyChanged(nameof(IsUiTabExplorer));
                OnPropertyChanged(nameof(IsUiTabDesktop));
                OnPropertyChanged(nameof(ShowInterfaceColorsPanel));
                OnPropertyChanged(nameof(ShowInterfaceStartPanel));
                OnPropertyChanged(nameof(ShowInterfaceTrayCard));
                OnPropertyChanged(nameof(ShowStandardTweakControls));
                RebuildVisibleTweaks();
            }
        }
    }
    public bool IsUiTabColors => _interfaceTab == "colors";
    public bool IsUiTabTaskbar => _interfaceTab == "taskbar";
    public bool IsUiTabStart => _interfaceTab == "start";
    public bool IsUiTabExplorer => _interfaceTab == "explorer";
    public bool IsUiTabDesktop => _interfaceTab == "desktop";

    public bool ShowInterfaceColorsPanel => IsInterfaceActive && IsUiTabColors;
    public bool ShowInterfaceStartPanel => IsInterfaceActive && IsUiTabStart;
    public bool ShowInterfaceTrayCard => IsInterfaceActive && IsUiTabTaskbar;
    public bool ShowStandardTweakControls => !IsInterfaceActive || IsUiTabTaskbar || IsUiTabExplorer || IsUiTabDesktop;

    public string UiTabColorsLabel => IsEn ? "Colors" : "Цвета";
    public string UiTabTaskbarLabel => IsEn ? "Taskbar" : "Панель задач";
    public string UiTabStartLabel => IsEn ? "Start Menu" : "Меню Пуск";
    public string UiTabExplorerLabel => IsEn ? "Explorer" : "Проводник";
    public string UiTabDesktopLabel => IsEn ? "Desktop & Windows" : "Окна и стол";
    public string RestartExplorerBtnLabel => IsEn ? "Restart Explorer" : "Перезапустить Проводник";

    // Live Windows Colors (Settings -> Personalization -> Colors)
    public bool IsWinModeDark => _winColors.SystemDark && _winColors.AppsDark;
    public bool IsWinModeLight => !_winColors.SystemDark && !_winColors.AppsDark;
    public bool IsWinModeCustom => _winColors.SystemDark != _winColors.AppsDark;
    public bool IsWinSystemDark => _winColors.SystemDark;
    public bool IsWinSystemLight => !_winColors.SystemDark;
    public bool IsWinAppsDark => _winColors.AppsDark;
    public bool IsWinAppsLight => !_winColors.AppsDark;
    public string WinAccentHexDisplay => _winColors.AccentHex;
    public IBrush WinAccentPreviewBrush
    {
        get
        {
            try { return new SolidColorBrush(Color.Parse(_winColors.AccentHex)); }
            catch { return new SolidColorBrush(Color.Parse("#0078D4")); }
        }
    }

    public bool WinTransparencyEnabled
    {
        get => _winColors.TransparencyEnabled;
        set
        {
            if (_winColors.TransparencyEnabled != value)
            {
                _winColors.TransparencyEnabled = value;
                OnPropertyChanged();
                if (!_suppressPersonalizationEvents && OperatingSystem.IsWindows())
                    WindowsPersonalizationService.ApplyTransparency(value);
            }
        }
    }

    public bool WinAutoAccentFromWallpaper
    {
        get => _winColors.AutoAccentFromWallpaper;
        set
        {
            if (_winColors.AutoAccentFromWallpaper != value)
            {
                _winColors.AutoAccentFromWallpaper = value;
                OnPropertyChanged();
                if (!_suppressPersonalizationEvents && OperatingSystem.IsWindows())
                    WindowsPersonalizationService.ApplyAutoColorization(value);
            }
        }
    }

    public bool CanToggleAccentOnTaskbar => _winColors.SystemDark;
    public bool WinAccentOnStartAndTaskbar
    {
        get => _winColors.AccentOnStartAndTaskbar;
        set
        {
            if (!_winColors.SystemDark && value) return;
            if (_winColors.AccentOnStartAndTaskbar != value)
            {
                _winColors.AccentOnStartAndTaskbar = value;
                OnPropertyChanged();
                if (!_suppressPersonalizationEvents && OperatingSystem.IsWindows())
                    WindowsPersonalizationService.ApplyColorPrevalence(value, _winColors.AccentOnTitleBarsAndBorders);
            }
        }
    }

    public bool WinAccentOnTitleBars
    {
        get => _winColors.AccentOnTitleBarsAndBorders;
        set
        {
            if (_winColors.AccentOnTitleBarsAndBorders != value)
            {
                _winColors.AccentOnTitleBarsAndBorders = value;
                OnPropertyChanged();
                if (!_suppressPersonalizationEvents && OperatingSystem.IsWindows())
                    WindowsPersonalizationService.ApplyColorPrevalence(_winColors.AccentOnStartAndTaskbar, value);
            }
        }
    }

    // Live Windows Start Menu (Settings -> Personalization -> Start)
    public bool IsStartLayoutMorePins => _winStart.Layout == 1;
    public bool IsStartLayoutDefault => _winStart.Layout == 0;
    public bool IsStartLayoutMoreRecs => _winStart.Layout == 2;
    public bool IsWin11ForStart => _env.BuildNumber == 0 || _env.IsWindows11;

    public bool StartShowMostUsedApps
    {
        get => _winStart.ShowMostUsedApps;
        set
        {
            if (_winStart.ShowMostUsedApps != value)
            {
                _winStart.ShowMostUsedApps = value;
                OnPropertyChanged();
                if (!_suppressPersonalizationEvents && OperatingSystem.IsWindows())
                    WindowsPersonalizationService.ApplyStartToggle("most_used", value);
            }
        }
    }

    public bool StartShowRecentItems
    {
        get => _winStart.ShowRecentItems;
        set
        {
            if (_winStart.ShowRecentItems != value)
            {
                _winStart.ShowRecentItems = value;
                OnPropertyChanged();
                if (!_suppressPersonalizationEvents && OperatingSystem.IsWindows())
                    WindowsPersonalizationService.ApplyStartToggle("recent_items", value);
            }
        }
    }

    public bool StartShowRecommendations
    {
        get => _winStart.ShowRecommendations;
        set
        {
            if (_winStart.ShowRecommendations != value)
            {
                _winStart.ShowRecommendations = value;
                OnPropertyChanged();
                if (!_suppressPersonalizationEvents && OperatingSystem.IsWindows())
                    WindowsPersonalizationService.ApplyStartToggle("recommendations", value);
            }
        }
    }

    public bool StartShowAccountNotifications
    {
        get => _winStart.ShowAccountNotifications;
        set
        {
            if (_winStart.ShowAccountNotifications != value)
            {
                _winStart.ShowAccountNotifications = value;
                OnPropertyChanged();
                if (!_suppressPersonalizationEvents && OperatingSystem.IsWindows())
                    WindowsPersonalizationService.ApplyStartToggle("account_notifications", value);
            }
        }
    }

    public bool StartShowSearchHighlights
    {
        get => _winStart.ShowSearchHighlights;
        set
        {
            if (_winStart.ShowSearchHighlights != value)
            {
                _winStart.ShowSearchHighlights = value;
                OnPropertyChanged();
                if (!_suppressPersonalizationEvents && OperatingSystem.IsWindows())
                    WindowsPersonalizationService.ApplyStartToggle("search_highlights", value);
            }
        }
    }

    // Live System Tray Icons Manager (Win11 22H2+ NotifyIconSettings OR Win10/Win11-21H2 EnableAutoTray!)
    private bool _win10ShowAllTrayIcons;
    public bool SupportsPerAppWin11Tray => _env.BuildNumber == 0 || _env.BuildNumber >= 22621;
    public bool ShowPerAppTrayList => SupportsPerAppWin11Tray && _isTrayListExpanded;
    public bool IsTrayListExpanded
    {
        get => _isTrayListExpanded;
        set
        {
            if (_isTrayListExpanded != value)
            {
                _isTrayListExpanded = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ShowPerAppTrayList));
                OnPropertyChanged(nameof(TrayToggleExpandLabel));
            }
        }
    }
    public bool HasTrayIcons => TrayIcons.Count > 0;
    public int PromotedTrayCount => TrayIcons.Count(x => x.IsPromoted);
    public string TraySummaryText
    {
        get
        {
            if (!SupportsPerAppWin11Tray)
            {
                return _win10ShowAllTrayIcons
                    ? (IsEn ? "Mode: Always show all icons in notification area (EnableAutoTray=0)" : "Режим: Всегда показывать все значки в трее")
                    : (IsEn ? "Mode: Hide inactive icons into overflow menu (^)" : "Режим: Скрывать неактивные значки в «^»");
            }
            return IsEn
                ? $"Pinned in taskbar tray: {PromotedTrayCount} of {TrayIcons.Count}"
                : $"Закреплено в трее: {PromotedTrayCount} из {TrayIcons.Count}";
        }
    }
    public string TrayToggleExpandLabel => _isTrayListExpanded
        ? (IsEn ? "Hide app list" : "Свернуть список")
        : (IsEn ? $"Manage apps ({TrayIcons.Count})" : $"Настроить по программам ({TrayIcons.Count})");

    // Effective stage panel visibility (hidden cleanly while Global Search results are displayed!)
    public bool ShowOverviewPanel => !IsGlobalSearchActive && IsOverviewActive;
    public bool ShowTweakListPanel => !IsGlobalSearchActive && IsTweakListSection;
    public bool ShowDefenderPanel => !IsGlobalSearchActive && IsDefenderActive;
    public bool ShowStartupPanel => !IsGlobalSearchActive && IsStartupActive;
    public bool ShowCleanupPanel => !IsGlobalSearchActive && IsCleanupActive;
    public bool ShowFixesPanel => !IsGlobalSearchActive && IsFixesActive;
    public bool ShowUnavailablePanel => !IsGlobalSearchActive && IsUnavailableActive;
    public bool ShowRollbackPanel => !IsGlobalSearchActive && IsRollbackActive;

    // Unavailable Tab Metrics
    public int UnavailableCount => UnavailableTweaks.Count;
    public bool HasUnavailableTweaks => UnavailableTweaks.Count > 0;
    public bool ShowUnavailableBadgeExpanded => _isInnerSidebarExpanded && UnavailableTweaks.Count > 0;
    public string NavUnavailableLabel => IsEn ? "Unavailable" : "Недоступные";
    public string UnavailableSubtitle => IsEn
        ? "Parameters automatically excluded because your current OS edition, driver, or hardware does not support them."
        : "Параметры, которые автоматически скрыты из основных вкладок из-за особенностей вашего железа, драйвера или редакции Windows.";
    public string EmptyUnavailableText => IsEn
        ? "Every Boost parameter is supported on this PC!"
        : "Все параметры Boost поддерживаются на этом ПК!";

    // Defender Quiet Mode availability indicator inside Defender tab
    public bool HasSupportedDefenderTweaks => DefenderTweaks.Count > 0;
    public string DefenderUnavailableReason => _allTweaks.FirstOrDefault(t => t.Group == BoostSectionGroup.Defender && !t.IsSupportedOnThisPc)?.UnsupportedReason ?? string.Empty;
    public bool HasDefenderUnavailableNotice => !string.IsNullOrWhiteSpace(DefenderUnavailableReason);

    // Fixes Category Filter (BoosterX-style!)
    public string ActiveFixCategory
    {
        get => _activeFixCategory;
        set
        {
            if (_activeFixCategory != value)
            {
                _activeFixCategory = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsFixCatAll));
                OnPropertyChanged(nameof(IsFixCatSystem));
                OnPropertyChanged(nameof(IsFixCatNetwork));
                OnPropertyChanged(nameof(IsFixCatUpdates));
                OnPropertyChanged(nameof(IsFixCatGaming));
                OnPropertyChanged(nameof(IsFixCatAudio));
                OnPropertyChanged(nameof(IsFixCatSecurity));
                RebuildVisibleFixes();
            }
        }
    }
    public string FixSearchQuery
    {
        get => _fixSearchQuery;
        set { if (_fixSearchQuery != value) { _fixSearchQuery = value; OnPropertyChanged(); RebuildVisibleFixes(); } }
    }
    public bool IsFixCatAll => _activeFixCategory == "all";
    public bool IsFixCatSystem => _activeFixCategory == "system";
    public bool IsFixCatNetwork => _activeFixCategory == "network";
    public bool IsFixCatUpdates => _activeFixCategory == "updates";
    public bool IsFixCatGaming => _activeFixCategory == "gaming";
    public bool IsFixCatAudio => _activeFixCategory == "audio";
    public bool IsFixCatSecurity => _activeFixCategory == "security";
    public string FixCatAllLabel => IsEn ? "All fixes" : "Все исправления";
    public string FixCatSystemLabel => IsEn ? "System" : "Система";
    public string FixCatNetworkLabel => IsEn ? "Network" : "Сеть";
    public string FixCatUpdatesLabel => IsEn ? "Updates & Store" : "Обновления и Store";
    public string FixCatGamingLabel => IsEn ? "Gaming & Display" : "Игры и дисплей";
    public string FixCatAudioLabel => IsEn ? "Audio & Devices" : "Звук и устройства";
    public string FixCatSecurityLabel => IsEn ? "Security" : "Безопасность";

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

    // Overview Real-Time RAM Telemetry (BoosterX-grade 3-segment live memory bar!)
    public int RamUsagePercent => _liveRam.TotalMb > 0
        ? (int)Math.Clamp(Math.Round(100.0 * _liveRam.UsedMb / _liveRam.TotalMb), 0, 100)
        : _env.RamUsagePercent;
    public string RamTotalMbText => $"{(_liveRam.TotalMb > 0 ? _liveRam.TotalMb : _env.TotalRamMb):N0} MB";
    public string RamUsedMbText => $"{(_liveRam.TotalMb > 0 ? _liveRam.UsedMb : _env.UsedRamMb):N0} MB";
    public string RamCachedMbText => $"{(_liveRam.TotalMb > 0 ? _liveRam.CachedMb : _env.CachedRamMb):N0} MB";
    public string RamAvailableMbText => $"{(_liveRam.TotalMb > 0 ? _liveRam.AvailableMb : _env.AvailableRamMb):N0} MB";
    public string RamFreeMbText => $"{(_liveRam.TotalMb > 0 ? _liveRam.FreeMb : _env.FreeRamMb):N0} MB";

    public double RamUsedPercent
    {
        get
        {
            var tot = Math.Max(1.0, _liveRam.TotalMb > 0 ? _liveRam.TotalMb : _env.TotalRamMb);
            var used = _liveRam.TotalMb > 0 ? _liveRam.UsedMb : _env.UsedRamMb;
            return Math.Clamp(100.0 * used / tot, 1.0, 100.0);
        }
    }

    public double RamUsedPlusCachedPercent
    {
        get
        {
            var tot = Math.Max(1.0, _liveRam.TotalMb > 0 ? _liveRam.TotalMb : _env.TotalRamMb);
            var used = _liveRam.TotalMb > 0 ? _liveRam.UsedMb : _env.UsedRamMb;
            var cached = _liveRam.TotalMb > 0 ? _liveRam.CachedMb : _env.CachedRamMb;
            return Math.Clamp(100.0 * (used + cached) / tot, RamUsedPercent, 100.0);
        }
    }

    public GridLength RamUsedStar
    {
        get
        {
            var tot = Math.Max(1.0, _liveRam.TotalMb > 0 ? _liveRam.TotalMb : _env.TotalRamMb);
            var used = _liveRam.TotalMb > 0 ? _liveRam.UsedMb : _env.UsedRamMb;
            return new GridLength(Math.Max(0.02, used / tot), GridUnitType.Star);
        }
    }
    public GridLength RamCachedStar
    {
        get
        {
            var tot = Math.Max(1.0, _liveRam.TotalMb > 0 ? _liveRam.TotalMb : _env.TotalRamMb);
            var cached = _liveRam.TotalMb > 0 ? _liveRam.CachedMb : _env.CachedRamMb;
            return new GridLength(Math.Max(0.02, cached / tot), GridUnitType.Star);
        }
    }
    public GridLength RamFreeStar
    {
        get
        {
            var tot = Math.Max(1.0, _liveRam.TotalMb > 0 ? _liveRam.TotalMb : _env.TotalRamMb);
            var free = _liveRam.TotalMb > 0 ? _liveRam.FreeMb : _env.FreeRamMb;
            return new GridLength(Math.Max(0.02, free / tot), GridUnitType.Star);
        }
    }

    public string RamLiveSummary => IsEn
        ? $"Used {_env.UsedRamGb:0.0} / {_env.TotalRamGb:0.0} GB · Free {_env.AvailableRamGb:0.0} GB ({RamUsagePercent}%)"
        : $"Занято {_env.UsedRamGb:0.0} / {_env.TotalRamGb:0.0} ГБ · Свободно {_env.AvailableRamGb:0.0} ГБ ({RamUsagePercent}%)";

    public string QuickTempUserDisplay => StartupAndCleanupService.FormatBytes(
        CleanupCategories.FirstOrDefault(c => c.Id == "user_temp")?.Info.SizeBytes ?? 0, IsEn);
    public string QuickTempWinDisplay => StartupAndCleanupService.FormatBytes(
        CleanupCategories.FirstOrDefault(c => c.Id == "win_temp")?.Info.SizeBytes ?? 0, IsEn);
    public string QuickTempWerDisplay => StartupAndCleanupService.FormatBytes(
        CleanupCategories.FirstOrDefault(c => c.Id == "minidumps")?.Info.SizeBytes ?? 0, IsEn);
    public long QuickSafeDiskJunkBytes => CleanupCategories.Where(c => c.Info.IsSafeQuickClean).Sum(c => c.Info.SizeBytes);
    public string QuickSafeDiskJunkDisplay => StartupAndCleanupService.FormatBytes(QuickSafeDiskJunkBytes, IsEn);
    public string QuickCleanSectionTitle => IsEn ? "Live Memory & Safe Disk Cleanup" : "Память и быстрая очистка";
    public string QuickCleanDiskNote => IsEn
        ? "Only temporary files & crash dumps (%TEMP%, Windows\\Temp, WER). Recycle Bin, shader cache & personal files are never touched."
        : "Только временные файлы и дампы (%TEMP%, Windows\\Temp, WER). Корзина, кэш шейдеров и личные файлы не затрагиваются.";
    public string QuickCleanRamBtnLabel => IsEn ? "Clear cache" : "Очистить кэш";
    public string QuickCleanRamFullBtnLabel => IsEn ? "Full clean" : "Полная очистка";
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
            ? "Applies official AUOptions=2 + Update Pause + blocks driver overwrites. Zero service breakage — resume anytime to install future Windows updates."
            : "Включит ручной режим уведомлений (AUOptions=2) + официальную паузу обновлений + запрет подмены драйверов. Службы не ломаются — при необходимости всегда можно обновиться до новой версии Windows.",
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

    // BoosterX-style Live Apply Overlay properties
    public bool IsApplyOverlayOpen
    {
        get => _isApplyOverlayOpen;
        private set { if (_isApplyOverlayOpen != value) { _isApplyOverlayOpen = value; OnPropertyChanged(); } }
    }
    public bool IsApplyInProgress
    {
        get => _isApplyInProgress;
        private set
        {
            if (_isApplyInProgress != value)
            {
                _isApplyInProgress = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanRevertLastApply));
            }
        }
    }
    public bool IsApplyFinished
    {
        get => _isApplyFinished;
        private set
        {
            if (_isApplyFinished != value)
            {
                _isApplyFinished = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ApplySucceeded));
                OnPropertyChanged(nameof(CanRevertLastApply));
            }
        }
    }
    public bool ApplyHasErrors
    {
        get => _applyHasErrors;
        private set
        {
            if (_applyHasErrors != value)
            {
                _applyHasErrors = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ApplySucceeded));
            }
        }
    }
    public bool ApplySucceeded => _isApplyFinished && !_applyHasErrors;
    public int ApplyOverlayProgress
    {
        get => _applyOverlayProgress;
        private set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (_applyOverlayProgress != clamped)
            {
                _applyOverlayProgress = clamped;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ApplyOverlayPercentText));
            }
        }
    }
    public string ApplyOverlayPercentText => $"{_applyOverlayProgress}%";
    public string ApplyOverlayTitle
    {
        get => _applyOverlayTitle;
        private set { if (_applyOverlayTitle != value) { _applyOverlayTitle = value; OnPropertyChanged(); } }
    }
    public string ApplyOverlaySubtitle
    {
        get => _applyOverlaySubtitle;
        private set { if (_applyOverlaySubtitle != value) { _applyOverlaySubtitle = value; OnPropertyChanged(); } }
    }
    public bool CanRevertLastApply => _isApplyFinished && !_isApplyInProgress && _lastAppliedSnapshot != null && !_lastApplyReverted;
    public string RevertLastApplyLabel => IsEn ? "Revert" : "Вернуть";
    public string ContinueAfterApplyLabel => IsEn ? "Continue" : "Продолжить";
    public string ApplyLogHeading => IsEn ? "LIVE EXECUTION LOG" : "ЖУРНАЛ ВЫПОЛНЕНИЯ";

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
        set
        {
            var c = Math.Clamp(value, 7, 365);
            if (_configStore.Config.WindowsUpdatePauseDays != c)
            {
                _configStore.Config.WindowsUpdatePauseDays = c;
                _configStore.SaveConfig();
                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedWuPauseDuration));
            }
        }
    }

    public ObservableCollection<WuPauseDurationOption> WuPauseDurationOptions { get; } = new();

    public WuPauseDurationOption? SelectedWuPauseDuration
    {
        get => WuPauseDurationOptions.FirstOrDefault(o => o.Days == WindowsUpdatePauseDays)
               ?? WuPauseDurationOptions.LastOrDefault();
        set
        {
            if (value != null && value.Days != WindowsUpdatePauseDays)
            {
                WindowsUpdatePauseDays = value.Days;
            }
        }
    }

    private void RebuildWuPauseOptions()
    {
        WuPauseDurationOptions.Clear();
        WuPauseDurationOptions.Add(new WuPauseDurationOption(30, IsEn ? "30 days" : "30 дней"));
        WuPauseDurationOptions.Add(new WuPauseDurationOption(90, IsEn ? "90 days" : "90 дней"));
        WuPauseDurationOptions.Add(new WuPauseDurationOption(180, IsEn ? "180 days" : "180 дней"));
        WuPauseDurationOptions.Add(new WuPauseDurationOption(365, IsEn ? "365 days" : "365 дней"));
        if (!WuPauseDurationOptions.Any(o => o.Days == WindowsUpdatePauseDays))
            _configStore.Config.WindowsUpdatePauseDays = 365;
        OnPropertyChanged(nameof(SelectedWuPauseDuration));
    }

    // Sidebar Section Group Eyebrows (Hick's Law grouping: 9 items -> 3 clear mental buckets)
    public string SidebarGroupCore => IsEn ? "OPTIMIZATION" : "ОПТИМИЗАЦИЯ";
    public string SidebarGroupMaint => IsEn ? "MAINTENANCE" : "ОБСЛУЖИВАНИЕ";
    public string SidebarGroupAdvanced => IsEn ? "ADVANCED" : "СИСТЕМА";

    public string ActiveSectionTitle => _activeSection switch
    {
        "gaming" => NavGamingLabel,
        "system" => NavSystemLabel,
        "interface" => NavInterfaceLabel,
        "telemetry" => NavTelemetryLabel,
        "services" => NavServicesLabel,
        "defender" => NavDefenderLabel,
        "expert" => NavExpertLabel,
        _ => NavOverviewLabel
    };

    public string ActiveSectionSubtitle => _activeSection switch
    {
        "gaming" => IsEn
            ? "Frame pacing, input latency, Game Mode, GPU scheduler, mouse & visual effects."
            : "Плавность кадров, задержка ввода, Игровой режим, планировщик GPU, мышь и анимации.",
        "system" => IsEn
            ? "Power plans, SSD health, Windows Update pause, Microsoft Store and background apps."
            : "Питание, ресурс SSD, безопасная пауза обновлений Windows, Store и фоновые приложения.",
        "interface" => IsEn
            ? "Clean native Windows appearance: Taskbar, Start Menu, File Explorer, context menu and desktop."
            : "Базовая настройка интерфейса Windows: панель задач, меню «Пуск», Проводник, контекстное меню и рабочий стол.",
        "telemetry" => IsEn
            ? "Diagnostics, advertising ID, location, Bing search, widgets, ads, Copilot and Recall."
            : "Диагностика Microsoft, рекламный ID, геолокация, поиск Bing, виджеты, реклама, Copilot и Recall.",
        "services" => IsEn
            ? "Background Windows services, Fault Tolerant Heap (FTH) and network adapter stability."
            : "Фоновые службы Windows, фикс статтеров FTH и стабильность сетевого адаптера.",
        "defender" => IsEn
            ? "Safe CPU limits, game folder exclusions, and a transparent manual guide if you want full control."
            : "Тихий режим без детектов антивируса, исключения папок игр и ручная инструкция по полному отключению.",
        "expert" => IsEn
            ? "Kernel isolation (VBS/HVCI), GPU MSI interrupts, DWM MPO and CPU scheduler quantums."
            : "Изоляция ядра (VBS/HVCI), прерывания GPU MSI, DWM MPO и кванты планировщика ЦП.",
        _ => string.Empty
    };

    // Labels
    public string NavOverviewLabel => IsEn ? "Overview" : "Обзор";
    public string NavGamingLabel => IsEn ? "Gaming & Input" : "Игры и ввод";
    public string NavSystemLabel => IsEn ? "System & Power" : "Система и питание";
    public string NavInterfaceLabel => IsEn ? "Interface" : "Интерфейс";
    public string NavTelemetryLabel => IsEn ? "Telemetry" : "Телеметрия";
    public string NavServicesLabel => IsEn ? "Services & Net" : "Службы и сеть";
    public string NavDefenderLabel => "Windows Defender";
    public string NavStartupLabel => IsEn ? "Startup" : "Автозагрузка";
    public string NavCleanupLabel => IsEn ? "Cleanup & Debloat" : "Очистка и Debloat";
    public string NavFixesLabel => IsEn ? "Fixes" : "Исправления";
    public string NavExpertLabel => IsEn ? "Expert" : "Эксперт";
    public string NavRollbackLabel => IsEn ? "Rollback & Presets" : "Откат и пресеты";

    // Windows Defender Dedicated Section Labels
    public string DefenderSubtitle => IsEn
        ? "Safe CPU limits, game folder exclusions, and a transparent manual guide if you want full control."
        : "Тихий режим без детектов антивируса, исключения папок игр и ручная инструкция по полному отключению.";
    public string DefenderSoftSectionTitle => IsEn ? "Safe Built-In Tuning (Zero AV False Positives)" : "Мягкая настройка (0 ложных срабатываний)";
    public string DefenderManualTitle => IsEn ? "Full Manual Disable Guide (Windows Security)" : "Полное ручное отключение Windows Defender";
    public string DefenderManualIntro => IsEn
        ? "Boost intentionally never patches Defender services or Tamper Protection programmatically — doing so flags apps as trojans and can break future Windows feature updates. If you specifically want Defender off, follow these 4 official steps:"
        : "Boost намеренно не изменяет службы Defender и Tamper Protection программно — иначе приложение начинает определяться как угроза, а будущие крупные обновления Windows могут работать нестабильно. Если вам нужно полностью выключить Defender, сделайте это вручную за 4 шага:";
    public string DefenderStep1 => IsEn ? "1. Click «Open Windows Security» below → open «Virus & threat protection»." : "1. Нажмите «Открыть Безопасность Windows» ниже → перейдите в «Защита от вирусов и угроз».";
    public string DefenderStep2 => IsEn ? "2. Under «Virus & threat protection settings» click «Manage settings»." : "2. В блоке «Параметры защиты от вирусов и других угроз» нажмите «Управление настройками».";
    public string DefenderStep3 => IsEn ? "3. Toggle off: Real-time protection, Cloud-delivered protection, Automatic sample submission, and Tamper Protection." : "3. Выключите по очереди: «Защита в режиме реального времени», «Облачная защита», «Автоматическая отправка образцов» и «Защита от подделки».";
    public string DefenderStep4 => IsEn ? "4. Keep in mind: Windows may re-enable Real-time protection after a reboot or major feature update — add game folders above if you just want zero FPS stutters permanently." : "4. Важно: после перезагрузки или крупного обновления Windows защита может включиться обратно. Если ваша цель — просто убрать фризы в играх навсегда, достаточно тихого режима и исключений папок выше.";
    public string DefenderManualCaution => IsEn
        ? "Disabling Real-time protection leaves Windows without built-in antivirus protection unless you install a third-party antivirus."
        : "Отключение защиты в реальном времени оставляет Windows без встроенного антивируса, если у вас не установлен сторонний.";

    public string RollbackHeading => IsEn ? "Saved Rollback Snapshots" : "Сохранённые снимки отката";
    public string NoSnapshotsText => EmptySnapshotsText;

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
    public ICommand ClearGlobalSearchCommand { get; }
    public ICommand JumpToSectionFromSearchCommand { get; }
    public ICommand SetFixCategoryCommand { get; }
    public ICommand RunFixItemCommand { get; }
    public ICommand PurgeFullMemoryCommand { get; }
    public ICommand AcceptModuleWarningCommand { get; }
    public ICommand UnlockExpertCommand { get; }
    public ICommand SetRiskFilterCommand { get; }
    public ICommand SetInterfaceTabCommand { get; }
    public ICommand SetWinColorModeCommand { get; }
    public ICommand SetWinSystemModeCommand { get; }
    public ICommand SetWinAppsModeCommand { get; }
    public ICommand SelectWinAccentCommand { get; }
    public ICommand SetStartLayoutCommand { get; }
    public ICommand SetAllTrayIconsCommand { get; }
    public ICommand ToggleTrayListExpandedCommand { get; }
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
    public ICommand RevertLastApplyCommand { get; }
    public ICommand ContinueAfterApplyCommand { get; }
    public ICommand SetWin32PriorityCommand { get; }
    public ICommand OpenDefenderSettingsCommand { get; }
    public ICommand RemoveDefenderExclusionCommand { get; }
    public ICommand RunQuickSafeDiskCleanupCommand { get; }
    public ICommand RunCleanupCommand { get; }
    public ICommand PurgeStandbyRamCommand { get; }
    public ICommand SelectOptimalAppxCommand { get; }
    public ICommand RemoveSelectedAppxCommand { get; }
    public ICommand RunFixCommand { get; }
    public ICommand RenewWindowsUpdatePauseCommand { get; }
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
        ClearGlobalSearchCommand = new SimpleCommand(_ => GlobalSearchQuery = string.Empty);
        JumpToSectionFromSearchCommand = new SimpleCommand(p =>
        {
            var sec = p?.ToString();
            GlobalSearchQuery = string.Empty;
            if (!string.IsNullOrWhiteSpace(sec))
                SetSection(sec);
        });
        SetFixCategoryCommand = new SimpleCommand(p => ActiveFixCategory = p?.ToString() ?? "all");
        RunFixItemCommand = new SimpleCommand(p => { if (p is FixItemViewModel fixVm) _ = RunFixItemAsync(fixVm); });
        PurgeFullMemoryCommand = new SimpleCommand(_ => _ = PurgeMemoryAsync(full: true));
        AcceptModuleWarningCommand = new SimpleCommand(_ =>
        {
            _configStore.Config.HasAcceptedModuleWarning = true;
            _configStore.SaveConfig();
            OnPropertyChanged(nameof(ShowModuleWarningOverlay));
        });
        UnlockExpertCommand = new SimpleCommand(_ => IsExpertUnlocked = true);
        SetRiskFilterCommand = new SimpleCommand(p => RiskFilter = p?.ToString() ?? "all");
        SetInterfaceTabCommand = new SimpleCommand(p => ActiveInterfaceTab = p?.ToString() ?? "colors");
        SetWinColorModeCommand = new SimpleCommand(p => ApplyWinColorPresetMode(p?.ToString() ?? "dark"));
        SetWinSystemModeCommand = new SimpleCommand(p => ApplyWinSplitMode(systemDark: p?.ToString() == "dark", appsDark: _winColors.AppsDark));
        SetWinAppsModeCommand = new SimpleCommand(p => ApplyWinSplitMode(systemDark: _winColors.SystemDark, appsDark: p?.ToString() == "dark"));
        SelectWinAccentCommand = new SimpleCommand(p => ApplyWinAccentSwatch(p?.ToString()));
        SetStartLayoutCommand = new SimpleCommand(p =>
        {
            if (int.TryParse(p?.ToString(), out var layout) && layout is 0 or 1 or 2)
                ApplyStartLayoutChoice(layout);
        });
        SetAllTrayIconsCommand = new SimpleCommand(p => SetAllTrayIcons(p?.ToString() == "show"));
        ToggleTrayListExpandedCommand = new SimpleCommand(_ => IsTrayListExpanded = !IsTrayListExpanded);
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
        RevertLastApplyCommand = new SimpleCommand(_ => _ = RevertLastApplyAsync());
        ContinueAfterApplyCommand = new SimpleCommand(_ =>
        {
            if (!IsApplyInProgress)
                IsApplyOverlayOpen = false;
        });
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
        RenewWindowsUpdatePauseCommand = new SimpleCommand(_ => _ = RenewWindowsUpdatePauseAsync());
        CreateRestorePointCommand = new SimpleCommand(_ => _ = CreateRestorePointNowAsync());
        RollbackSnapshotCommand = new SimpleCommand(p => { if (p is SnapshotItemViewModel snapVm) _ = RollbackSnapshotAsync(snapVm); });
        DeleteSnapshotCommand = new SimpleCommand(p => { if (p is SnapshotItemViewModel snapVm) { _configStore.DeleteSnapshot(snapVm.Id); ReloadSnapshots(); } });
        OpenModuleSettingsCommand = new SimpleCommand(_ => _host.RequestOpenModuleSettings());

        _host.LanguageChanged += (_, _) => Dispatcher.UIThread.Post(() => { RebuildWuPauseOptions(); RefreshLocalization(); });

        RebuildWuPauseOptions();
        foreach (var f in TweakCatalog.AllFixes)
            _allFixes.Add(new FixItemViewModel(f, IsEn));
        RebuildVisibleFixes();

        UpdateLiveMemory();
        if (probeOnInit)
        {
            _liveRamTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _liveRamTimer.Tick += (_, _) =>
            {
                if (ShowOverviewPanel)
                    UpdateLiveMemory();
            };
            _liveRamTimer.Start();
            _ = RefreshAllAsync();
        }
        else
        {
            BuildTweaksFromCurrentEnv();
        }
    }

    private void UpdateLiveMemory()
    {
        var snap = SystemInspector.ReadLiveMemoryInfo();
        if (snap.TotalMb <= 0) return;
        _liveRam = snap;
        _env.TotalRamMb = snap.TotalMb;
        _env.AvailableRamMb = snap.AvailableMb;
        _env.CachedRamMb = snap.CachedMb;
        _env.TotalRamGb = Math.Round(snap.TotalMb / 1024.0, 1);
        _env.AvailableRamGb = Math.Round(snap.AvailableMb / 1024.0, 1);

        OnPropertyChanged(nameof(RamUsagePercent));
        OnPropertyChanged(nameof(RamTotalMbText));
        OnPropertyChanged(nameof(RamUsedMbText));
        OnPropertyChanged(nameof(RamCachedMbText));
        OnPropertyChanged(nameof(RamAvailableMbText));
        OnPropertyChanged(nameof(RamFreeMbText));
        OnPropertyChanged(nameof(RamUsedPercent));
        OnPropertyChanged(nameof(RamUsedPlusCachedPercent));
        OnPropertyChanged(nameof(RamUsedStar));
        OnPropertyChanged(nameof(RamCachedStar));
        OnPropertyChanged(nameof(RamFreeStar));
        OnPropertyChanged(nameof(RamLiveSummary));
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

    public async Task RefreshAllAsync(bool manageBusy = true)
    {
        if (manageBusy)
            await Dispatcher.UIThread.InvokeAsync(() => IsBusy = true);
        try
        {
            var env = await Task.Run(() => _inspector.Inspect()).ConfigureAwait(false);
            var startup = await Task.Run(() => _maintService.ScanStartupEntries()).ConfigureAwait(false);
            var cleanup = await Task.Run(() => _maintService.ScanCleanupCategories()).ConfigureAwait(false);
            var appx = await _maintService.ScanInstalledBloatwareAsync().ConfigureAwait(false);
            var exclusions = await _maintService.GetDefenderExclusionsAsync().ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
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
                OnPropertyChanged(nameof(QuickTempUserDisplay));
                OnPropertyChanged(nameof(QuickTempWinDisplay));
                OnPropertyChanged(nameof(QuickTempWerDisplay));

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

                LoadPersonalizationLiveState();

                ReloadSnapshots();
                NotifyEnvProperties();
                UpdateLiveMemory();
                if (IsGlobalSearchActive)
                    RebuildGlobalSearch();
            });
        }
        finally
        {
            if (manageBusy)
                await Dispatcher.UIThread.InvokeAsync(() => IsBusy = false);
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

        DefenderTweaks.Clear();
        foreach (var dt in _allTweaks.Where(t => t.Group == BoostSectionGroup.Defender && t.IsSupportedOnThisPc))
            DefenderTweaks.Add(dt);
        OnPropertyChanged(nameof(HasSupportedDefenderTweaks));
        OnPropertyChanged(nameof(DefenderUnavailableReason));
        OnPropertyChanged(nameof(HasDefenderUnavailableNotice));

        UnavailableTweaks.Clear();
        foreach (var ut in _allTweaks.Where(t => !t.IsSupportedOnThisPc))
            UnavailableTweaks.Add(ut);
        OnPropertyChanged(nameof(UnavailableCount));
        OnPropertyChanged(nameof(HasUnavailableTweaks));
        OnPropertyChanged(nameof(ShowUnavailableBadgeExpanded));

        NotifyPendingCounts();
    }

    private void NotifySectionVisibilities()
    {
        OnPropertyChanged(nameof(IsOverviewActive));
        OnPropertyChanged(nameof(IsGamingActive));
        OnPropertyChanged(nameof(IsSystemActive));
        OnPropertyChanged(nameof(IsInterfaceActive));
        OnPropertyChanged(nameof(IsTelemetryActive));
        OnPropertyChanged(nameof(IsServicesActive));
        OnPropertyChanged(nameof(IsDefenderActive));
        OnPropertyChanged(nameof(IsStartupActive));
        OnPropertyChanged(nameof(IsCleanupActive));
        OnPropertyChanged(nameof(IsFixesActive));
        OnPropertyChanged(nameof(IsExpertActive));
        OnPropertyChanged(nameof(IsUnavailableActive));
        OnPropertyChanged(nameof(IsRollbackActive));
        OnPropertyChanged(nameof(IsTweakListSection));
        OnPropertyChanged(nameof(ShowRiskFilterPill));
        OnPropertyChanged(nameof(ShowInterfaceColorsPanel));
        OnPropertyChanged(nameof(ShowInterfaceStartPanel));
        OnPropertyChanged(nameof(ShowInterfaceTrayCard));
        OnPropertyChanged(nameof(ShowStandardTweakControls));
        OnPropertyChanged(nameof(ShowOverviewPanel));
        OnPropertyChanged(nameof(ShowTweakListPanel));
        OnPropertyChanged(nameof(ShowDefenderPanel));
        OnPropertyChanged(nameof(ShowStartupPanel));
        OnPropertyChanged(nameof(ShowCleanupPanel));
        OnPropertyChanged(nameof(ShowFixesPanel));
        OnPropertyChanged(nameof(ShowUnavailablePanel));
        OnPropertyChanged(nameof(ShowRollbackPanel));
        OnPropertyChanged(nameof(ShowExpertGate));
        OnPropertyChanged(nameof(ShowExpertContent));
        OnPropertyChanged(nameof(ActiveSectionTitle));
        OnPropertyChanged(nameof(ActiveSectionSubtitle));
    }

    private void SetSection(string section)
    {
        if (IsGlobalSearchActive)
            _globalSearchQuery = string.Empty;
        _activeSection = section;
        OnPropertyChanged(nameof(GlobalSearchQuery));
        OnPropertyChanged(nameof(IsGlobalSearchActive));
        NotifySectionVisibilities();
        RebuildVisibleTweaks();
        if (section == "overview")
            UpdateLiveMemory();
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
            "interface" => BoostSectionGroup.Interface,
            "telemetry" => BoostSectionGroup.Telemetry,
            "services" => BoostSectionGroup.ServicesNetwork,
            _ => BoostSectionGroup.Expert
        };

        var q = _searchQuery.Trim();
        // Unsupported tweaks live cleanly in the dedicated "Недоступные" section!
        foreach (var item in _allTweaks.Where(t => t.Group == targetGroup && t.IsSupportedOnThisPc))
        {
            if (_activeSection == "interface")
            {
                var tabMatch = _interfaceTab switch
                {
                    "taskbar" => item.Def.SubGroupEn.Equals("Taskbar", StringComparison.OrdinalIgnoreCase),
                    "explorer" => item.Def.SubGroupEn.Equals("File Explorer", StringComparison.OrdinalIgnoreCase),
                    "desktop" => item.Def.SubGroupEn.Equals("Desktop & Windows", StringComparison.OrdinalIgnoreCase),
                    _ => false
                };
                if (!tabMatch) continue;
            }
            else if (_activeSection != "expert")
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

    private void RebuildVisibleFixes()
    {
        VisibleFixes.Clear();
        var q = _fixSearchQuery.Trim();
        foreach (var fix in _allFixes)
        {
            var catOk = _activeFixCategory switch
            {
                "system" => fix.Category == BoostFixCategory.System,
                "network" => fix.Category == BoostFixCategory.Network,
                "updates" => fix.Category == BoostFixCategory.UpdatesStore,
                "gaming" => fix.Category == BoostFixCategory.GamingDisplay,
                "audio" => fix.Category == BoostFixCategory.AudioDevices,
                "security" => fix.Category == BoostFixCategory.SecurityServices,
                _ => true
            };
            if (!catOk) continue;

            if (!string.IsNullOrWhiteSpace(q) &&
                !fix.Title.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !fix.Description.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !fix.CategoryLabel.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;

            VisibleFixes.Add(fix);
        }
    }

    private void RebuildGlobalSearch()
    {
        GlobalSearchTweaks.Clear();
        GlobalSearchFixes.Clear();
        GlobalSearchUnavailable.Clear();
        GlobalSearchShortcuts.Clear();

        MatchGaming = MatchSystem = MatchInterface = MatchTelemetry = MatchServices = MatchDefender =
            MatchStartup = MatchCleanup = MatchFixes = MatchExpert = MatchUnavailable = 0;

        var q = _globalSearchQuery.Trim();
        if (!string.IsNullOrWhiteSpace(q))
        {
            bool Matches(params string?[] fields)
                => fields.Any(f => !string.IsNullOrWhiteSpace(f) && f.Contains(q, StringComparison.OrdinalIgnoreCase));

            foreach (var t in _allTweaks)
            {
                if (!Matches(t.Title, t.Description, t.WhatBreaks, t.SubGroup, t.SectionBadgeText, t.UnsupportedReason))
                    continue;

                if (!t.IsSupportedOnThisPc)
                {
                    GlobalSearchUnavailable.Add(t);
                    MatchUnavailable++;
                    continue;
                }

                if (t.Group == BoostSectionGroup.Expert && !IsExpertUnlocked)
                {
                    MatchExpert++;
                    GlobalSearchShortcuts.Add(new GlobalSearchShortcutItem
                    {
                        Title = t.Title,
                        Subtitle = IsEn ? "Unlock Expert tab to configure" : "Откройте раздел «Эксперт» для настройки",
                        SectionKey = "expert",
                        SectionBadge = NavExpertLabel,
                        ActionLabel = IsEn ? "Open tab" : "Перейти"
                    });
                    continue;
                }

                GlobalSearchTweaks.Add(t);
                switch (t.Group)
                {
                    case BoostSectionGroup.GamingInput: MatchGaming++; break;
                    case BoostSectionGroup.SystemPower: MatchSystem++; break;
                    case BoostSectionGroup.Interface: MatchInterface++; break;
                    case BoostSectionGroup.Telemetry: MatchTelemetry++; break;
                    case BoostSectionGroup.ServicesNetwork: MatchServices++; break;
                    case BoostSectionGroup.Defender: MatchDefender++; break;
                    case BoostSectionGroup.Expert: MatchExpert++; break;
                }
            }

            foreach (var fix in _allFixes)
            {
                if (!Matches(fix.Title, fix.Description, fix.CategoryLabel))
                    continue;
                GlobalSearchFixes.Add(fix);
                MatchFixes++;
            }

            foreach (var s in _allStartupItems)
            {
                if (!Matches(s.Name, s.Command, s.SourceLabel)) continue;
                MatchStartup++;
                GlobalSearchShortcuts.Add(new GlobalSearchShortcutItem
                {
                    Title = s.Name,
                    Subtitle = s.Command,
                    SectionKey = "startup",
                    SectionBadge = NavStartupLabel,
                    ActionLabel = IsEn ? "Open tab" : "Перейти"
                });
            }

            foreach (var c in CleanupCategories)
            {
                if (!Matches(c.Title, c.Description, c.WarningText)) continue;
                MatchCleanup++;
                GlobalSearchShortcuts.Add(new GlobalSearchShortcutItem
                {
                    Title = c.Title,
                    Subtitle = $"{c.SizeDisplay} · {c.Description}",
                    SectionKey = "cleanup",
                    SectionBadge = NavCleanupLabel,
                    ActionLabel = IsEn ? "Open tab" : "Перейти"
                });
            }

            foreach (var a in _allAppxItems.Where(x => x.IsInstalled))
            {
                if (!Matches(a.DisplayName, a.Description, a.Pattern)) continue;
                MatchCleanup++;
                GlobalSearchShortcuts.Add(new GlobalSearchShortcutItem
                {
                    Title = a.DisplayName,
                    Subtitle = a.Description,
                    SectionKey = "cleanup",
                    SectionBadge = NavCleanupLabel,
                    ActionLabel = IsEn ? "Open tab" : "Перейти"
                });
            }
        }

        OnPropertyChanged(nameof(GlobalSearchTotalCount));
        OnPropertyChanged(nameof(HasGlobalSearchTweaks));
        OnPropertyChanged(nameof(HasGlobalSearchFixes));
        OnPropertyChanged(nameof(HasGlobalSearchUnavailable));
        OnPropertyChanged(nameof(HasGlobalSearchShortcuts));
        OnPropertyChanged(nameof(HasNoGlobalSearchResults));
        OnPropertyChanged(nameof(GlobalSearchSummaryText));
        OnPropertyChanged(nameof(MatchGaming));
        OnPropertyChanged(nameof(MatchSystem));
        OnPropertyChanged(nameof(MatchInterface));
        OnPropertyChanged(nameof(MatchTelemetry));
        OnPropertyChanged(nameof(MatchServices));
        OnPropertyChanged(nameof(MatchDefender));
        OnPropertyChanged(nameof(MatchStartup));
        OnPropertyChanged(nameof(MatchCleanup));
        OnPropertyChanged(nameof(MatchFixes));
        OnPropertyChanged(nameof(MatchExpert));
        OnPropertyChanged(nameof(MatchUnavailable));
        OnPropertyChanged(nameof(HasMatchGaming));
        OnPropertyChanged(nameof(HasMatchSystem));
        OnPropertyChanged(nameof(HasMatchInterface));
        OnPropertyChanged(nameof(HasMatchTelemetry));
        OnPropertyChanged(nameof(HasMatchServices));
        OnPropertyChanged(nameof(HasMatchDefender));
        OnPropertyChanged(nameof(HasMatchStartup));
        OnPropertyChanged(nameof(HasMatchCleanup));
        OnPropertyChanged(nameof(HasMatchFixes));
        OnPropertyChanged(nameof(HasMatchExpert));
        OnPropertyChanged(nameof(HasMatchUnavailable));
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

    private void AppendApplyLog(int progress, string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (progress >= 0)
                ApplyOverlayProgress = progress;
            if (!string.IsNullOrWhiteSpace(message))
                ApplyLogLines.Add($"[{DateTime.Now:HH:mm:ss}]  {message}");
        });
    }

    private async Task ExecuteApplyChangesAsync()
    {
        if (IsBusy) return;
        IsSummaryModalOpen = false;
        IsBusy = true;

        var changes = _allTweaks
            .Where(t => t.HasPendingChange)
            .Select(t => (t.Def, t.IsSelected))
            .ToList();
        int? win32Prio = HasPendingWin32Priority ? _selectedWin32Priority : null;
        var totalChangeCount = changes.Count + (win32Prio.HasValue ? 1 : 0);

        _lastAppliedSnapshot = null;
        _lastApplyReverted = false;
        ApplyLogLines.Clear();
        ApplyHasErrors = false;
        IsApplyFinished = false;
        IsApplyInProgress = true;
        ApplyOverlayProgress = 2;
        ApplyOverlayTitle = IsEn ? "Applying optimizations..." : "Применение изменений...";
        ApplyOverlaySubtitle = IsEn
            ? $"Processing {totalChangeCount} selected change(s). Please keep this window open."
            : $"Выполняется изменений: {totalChangeCount}. Не закрывайте окно до завершения.";
        IsApplyOverlayOpen = true;

        try
        {
            var (result, savedSnap) = await _engine.ApplyChangesAsync(
                changes,
                _env,
                win32Prio,
                CreateRestorePointOnApply,
                _configStore.Config.AutoBackupBeforeApply,
                _configStore.Config.WindowsUpdatePauseDays,
                isEn: IsEn,
                onProgress: AppendApplyLog).ConfigureAwait(false);

            if (result.WasCancelledByUser)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    IsApplyInProgress = false;
                    IsApplyOverlayOpen = false;
                    SetStatus(IsEn ? "Operation cancelled (UAC declined)." : "Отменено пользователем (UAC отклонён).", isError: false);
                });
                return;
            }

            AppendApplyLog(95, IsEn ? "Verifying applied parameters on live system..." : "Проверка применённых параметров в системе...");
            await RefreshAllAsync(manageBusy: false).ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                _lastAppliedSnapshot = savedSnap;
                _lastApplyReverted = false;
                ApplyOverlayProgress = 100;
                IsApplyInProgress = false;

                if (result.Success)
                {
                    ApplyHasErrors = false;
                    var rpNote = result.RestorePointCreated ? (IsEn ? " · Restore point created" : " · Точка восстановления создана") : "";
                    var rebootNote = result.RequiresReboot ? (IsEn ? " · Reboot recommended" : " · Рекомендуется перезагрузка") : "";
                    var summaryLine = (IsEn ? $"Applied cleanly ({totalChangeCount})" : $"Успешно применено параметров: {totalChangeCount}") + rpNote + rebootNote;

                    ApplyLogLines.Add($"[{DateTime.Now:HH:mm:ss}]  ✓ {summaryLine}");
                    ApplyOverlayTitle = IsEn ? "Applied" : "Применено";
                    ApplyOverlaySubtitle = summaryLine;
                    SetStatus(summaryLine, isError: false);
                }
                else
                {
                    ApplyHasErrors = true;
                    if (result.Errors.Count > 0)
                    {
                        foreach (var err in result.Errors)
                            ApplyLogLines.Add($"[{DateTime.Now:HH:mm:ss}]  ! {err}");
                    }
                    else if (!string.IsNullOrWhiteSpace(result.Message))
                    {
                        ApplyLogLines.Add($"[{DateTime.Now:HH:mm:ss}]  ! {result.Message}");
                    }
                    ApplyOverlayTitle = result.AppliedCount == 0
                        ? (IsEn ? "Execution failed" : "Ошибка применения")
                        : (IsEn ? "Applied with warnings" : "Выполнено с замечаниями");
                    ApplyOverlaySubtitle = result.Message;
                    SetStatus(result.Message, isError: true);
                }

                IsApplyFinished = true;
                OnPropertyChanged(nameof(CanRevertLastApply));
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(() =>
            {
                IsApplyInProgress = false;
                IsBusy = false;
                OnPropertyChanged(nameof(CanRevertLastApply));
            });
        }
    }

    private async Task RevertLastApplyAsync()
    {
        if (IsBusy || _lastAppliedSnapshot == null || _lastApplyReverted) return;
        var snap = _lastAppliedSnapshot;
        IsBusy = true;

        ApplyHasErrors = false;
        IsApplyFinished = false;
        IsApplyInProgress = true;
        ApplyOverlayProgress = 4;
        ApplyOverlayTitle = IsEn ? "Reverting changes..." : "Возврат изменений...";
        ApplyOverlaySubtitle = IsEn
            ? $"Restoring previous system state from snapshot #{snap.Id}."
            : $"Восстанавливаем исходные параметры из снимка #{snap.Id}.";
        ApplyLogLines.Add($"[{DateTime.Now:HH:mm:ss}]  — {(IsEn ? "Starting rollback..." : "Запуск возврата изменений...")}");

        try
        {
            var res = await _engine.RollbackSnapshotAsync(snap, isEn: IsEn, onProgress: AppendApplyLog).ConfigureAwait(false);
            if (res.WasCancelledByUser)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    IsApplyInProgress = false;
                    IsApplyFinished = true;
                    ApplyOverlayTitle = IsEn ? "Applied" : "Применено";
                    ApplyOverlaySubtitle = IsEn ? "Rollback cancelled (UAC declined)." : "Возврат отменён (UAC отклонён).";
                    ApplyLogLines.Add($"[{DateTime.Now:HH:mm:ss}]  • {(IsEn ? "Rollback cancelled (UAC)." : "Возврат отменён (UAC).")}");
                    OnPropertyChanged(nameof(CanRevertLastApply));
                });
                return;
            }

            AppendApplyLog(95, IsEn ? "Verifying restored values..." : "Проверка восстановленных значений...");
            await RefreshAllAsync(manageBusy: false).ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                ApplyOverlayProgress = 100;
                IsApplyInProgress = false;
                if (res.Success)
                {
                    _lastApplyReverted = true;
                    ApplyHasErrors = false;
                    var msg = IsEn ? "All previous values have been restored." : "Все исходные параметры успешно возвращены.";
                    ApplyLogLines.Add($"[{DateTime.Now:HH:mm:ss}]  ✓ {msg}");
                    ApplyOverlayTitle = IsEn ? "Reverted" : "Изменения возвращены";
                    ApplyOverlaySubtitle = msg;
                    SetStatus(msg, isError: false);
                }
                else
                {
                    ApplyHasErrors = true;
                    ApplyOverlayTitle = IsEn ? "Rollback warning" : "Возврат с замечаниями";
                    ApplyOverlaySubtitle = res.Message;
                    SetStatus(res.Message, isError: true);
                }
                IsApplyFinished = true;
                OnPropertyChanged(nameof(CanRevertLastApply));
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(() =>
            {
                IsApplyInProgress = false;
                IsBusy = false;
                OnPropertyChanged(nameof(CanRevertLastApply));
            });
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
                OnPropertyChanged(nameof(QuickTempUserDisplay));
                OnPropertyChanged(nameof(QuickTempWinDisplay));
                OnPropertyChanged(nameof(QuickTempWerDisplay));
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
                OnPropertyChanged(nameof(QuickTempUserDisplay));
                OnPropertyChanged(nameof(QuickTempWinDisplay));
                OnPropertyChanged(nameof(QuickTempWerDisplay));
                var freedTxt = StartupAndCleanupService.FormatBytes(freedUser, IsEn);
                SetStatus(IsEn ? $"Cleanup finished (freed {freedTxt} + system caches)." : $"Очистка завершена (освобождено {freedTxt} + системные кэши).", isError: false);
            });
        }
        finally { Dispatcher.UIThread.Post(() => IsBusy = false); }
    }

    private Task PurgeStandbyRamAsync() => PurgeMemoryAsync(full: false);

    private async Task PurgeMemoryAsync(bool full)
    {
        if (IsBusy) return;
        IsBusy = true;
        var beforeAvail = SystemInspector.ReadLiveMemoryInfo().AvailableMb;
        try
        {
            var action = full ? "purge_memory_full" : "purge_standby";
            var label = full
                ? (IsEn ? "Full memory cleanup (Working Sets + Modified + Standby)..." : "Полная очистка памяти (Working Sets + Modified + Кэш)...")
                : (IsEn ? "Clearing Standby RAM cache..." : "Очистка кэша ОЗУ (Standby List)...");
            var res = await _engine.ExecuteSingleActionAsync(
                new BoostPlanStep { Action = action, DisplayLabel = label },
                isEn: IsEn).ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                UpdateLiveMemory();
                var afterAvail = _liveRam.AvailableMb;
                var delta = Math.Max(0, afterAvail - beforeAvail);
                var deltaTxt = delta > 0 ? $" (+{delta:N0} MB)" : string.Empty;
                SetStatus(res.Success
                    ? (IsEn
                        ? $"{(full ? "Full RAM cleanup" : "RAM cache cleared")} finished{deltaTxt}. Available: {afterAvail:N0} MB."
                        : $"{(full ? "Полная очистка памяти" : "Кэш ОЗУ очищен")} выполнена{deltaTxt}. Доступно: {afterAvail:N0} МБ.")
                    : (res.WasCancelledByUser ? (IsEn ? "Cancelled." : "Отменено.") : res.Message),
                    isError: !res.Success && !res.WasCancelledByUser);
            });
        }
        finally { await Dispatcher.UIThread.InvokeAsync(() => IsBusy = false); }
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
        var found = _allFixes.FirstOrDefault(f => f.Id.Equals(fixAction, StringComparison.OrdinalIgnoreCase));
        if (found != null)
        {
            await RunFixItemAsync(found);
            return;
        }
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var res = await _engine.ExecuteSingleActionAsync(new BoostPlanStep { Action = fixAction }, isEn: IsEn).ConfigureAwait(false);
            await Dispatcher.UIThread.InvokeAsync(() => SetStatus(
                res.Success ? (IsEn ? "Fix executed successfully." : "Исправление успешно выполнено.") : (res.WasCancelledByUser ? (IsEn ? "Cancelled." : "Отменено.") : res.Message),
                isError: !res.Success && !res.WasCancelledByUser));
        }
        finally { await Dispatcher.UIThread.InvokeAsync(() => IsBusy = false); }
    }

    private async Task RunFixItemAsync(FixItemViewModel fix)
    {
        if (IsBusy) return;
        IsBusy = true;

        _lastAppliedSnapshot = null;
        _lastApplyReverted = false;
        ApplyLogLines.Clear();
        ApplyHasErrors = false;
        IsApplyFinished = false;
        IsApplyInProgress = true;
        ApplyOverlayProgress = 10;
        ApplyOverlayTitle = IsEn ? "Running repair..." : "Выполнение исправления...";
        ApplyOverlaySubtitle = fix.Title;
        IsApplyOverlayOpen = true;
        AppendApplyLog(12, $"{(IsEn ? "Running" : "Запуск")}: {fix.Title}");

        try
        {
            var res = await _engine.ExecuteSingleActionAsync(
                new BoostPlanStep { Action = fix.Id, DisplayLabel = fix.Title },
                isEn: IsEn,
                onProgress: AppendApplyLog).ConfigureAwait(false);

            if (res.WasCancelledByUser)
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    IsApplyInProgress = false;
                    IsApplyOverlayOpen = false;
                    SetStatus(IsEn ? "Cancelled (UAC declined)." : "Отменено (UAC отклонён).", isError: false);
                });
                return;
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                ApplyOverlayProgress = 100;
                IsApplyInProgress = false;
                if (res.Success)
                {
                    ApplyHasErrors = false;
                    var note = fix.Def.RebootRecommended
                        ? (IsEn ? "Repair completed · Reboot recommended" : "Исправление выполнено · Рекомендуется перезагрузка")
                        : (IsEn ? "Repair completed cleanly" : "Исправление успешно выполнено");
                    ApplyLogLines.Add($"[{DateTime.Now:HH:mm:ss}]  ✓ {note}");
                    ApplyOverlayTitle = IsEn ? "Fixed" : "Исправлено";
                    ApplyOverlaySubtitle = note;
                    SetStatus($"{fix.Title}: {note}", isError: false);
                }
                else
                {
                    ApplyHasErrors = true;
                    ApplyLogLines.Add($"[{DateTime.Now:HH:mm:ss}]  ! {res.Message}");
                    ApplyOverlayTitle = IsEn ? "Repair warning" : "Ошибка выполнения";
                    ApplyOverlaySubtitle = res.Message;
                    SetStatus(res.Message, isError: true);
                }
                IsApplyFinished = true;
                OnPropertyChanged(nameof(CanRevertLastApply));
            });
        }
        finally
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                IsApplyInProgress = false;
                IsBusy = false;
            });
        }
    }

    private async Task RenewWindowsUpdatePauseAsync()
    {
        if (IsBusy) return;
        var pauseDef = TweakCatalog.All.FirstOrDefault(t => t.Id == "pause-windows-updates");
        if (pauseDef == null) return;

        IsBusy = true;
        _lastAppliedSnapshot = null;
        _lastApplyReverted = false;
        ApplyLogLines.Clear();
        ApplyHasErrors = false;
        IsApplyFinished = false;
        IsApplyInProgress = true;
        ApplyOverlayProgress = 10;
        var days = WindowsUpdatePauseDays;
        ApplyOverlayTitle = IsEn ? "Renewing Windows Update pause..." : "Продление паузы обновлений Windows...";
        ApplyOverlaySubtitle = IsEn ? $"Extending official pause for {days} days" : $"Обновление срока официальной паузы на {days} дн.";
        IsApplyOverlayOpen = true;
        AppendApplyLog(12, ApplyOverlaySubtitle);

        try
        {
            var (res, _) = await _engine.ApplyChangesAsync(
                new[] { (pauseDef, true) },
                _env,
                newWin32PrioritySeparation: null,
                createRestorePoint: false,
                saveRollbackSnapshot: false,
                wuPauseDays: days,
                isEn: IsEn,
                onProgress: AppendApplyLog).ConfigureAwait(false);

            if (res.WasCancelledByUser)
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    IsApplyInProgress = false;
                    IsApplyOverlayOpen = false;
                    SetStatus(IsEn ? "Cancelled (UAC declined)." : "Отменено (UAC отклонён).", isError: false);
                });
                return;
            }

            await RefreshAllAsync(manageBusy: false).ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                ApplyOverlayProgress = 100;
                IsApplyInProgress = false;
                if (res.Success)
                {
                    ApplyHasErrors = false;
                    var expText = _env.WindowsUpdatePauseExpiryUtc.HasValue
                        ? _env.WindowsUpdatePauseExpiryUtc.Value.ToLocalTime().ToString(IsEn ? "yyyy-MM-dd" : "dd.MM.yyyy")
                        : $"+{days}d";
                    var okMsg = IsEn
                        ? $"Windows Update pause renewed until {expText}"
                        : $"Пауза обновлений продлена до {expText}";
                    ApplyLogLines.Add($"[{DateTime.Now:HH:mm:ss}]  ✓ {okMsg}");
                    ApplyOverlayTitle = IsEn ? "Applied" : "Применено";
                    ApplyOverlaySubtitle = okMsg;
                    SetStatus(okMsg, isError: false);
                }
                else
                {
                    ApplyHasErrors = true;
                    ApplyLogLines.Add($"[{DateTime.Now:HH:mm:ss}]  ! {res.Message}");
                    ApplyOverlayTitle = IsEn ? "Completed with warnings" : "Выполнено с замечаниями";
                    ApplyOverlaySubtitle = res.Message;
                    SetStatus(res.Message, isError: true);
                }
                IsApplyFinished = true;
                OnPropertyChanged(nameof(CanRevertLastApply));
            });
        }
        finally
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                IsApplyInProgress = false;
                IsBusy = false;
            });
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

    private void LoadPersonalizationLiveState()
    {
        if (!OperatingSystem.IsWindows())
            return;

        _suppressPersonalizationEvents = true;
        try
        {
            _winColors = WindowsPersonalizationService.ReadColorsState();
            _winStart = WindowsPersonalizationService.ReadStartMenuState();

            WinAccentSwatches.Clear();
            foreach (var sw in WindowsPersonalizationService.AccentSwatches)
                WinAccentSwatches.Add(new WinAccentSwatchViewModel(sw, sw.Hex.Equals(_winColors.AccentHex, StringComparison.OrdinalIgnoreCase), IsEn));

            StartFolders.Clear();
            foreach (var folder in WindowsPersonalizationService.StartFolders)
                StartFolders.Add(new StartFolderItemViewModel(folder, _winStart.VisibleFolders.Contains(folder.FolderGuid), IsEn, SaveStartVisibleFolders));

            TrayIcons.Clear();
            if (SupportsPerAppWin11Tray)
            {
                foreach (var tr in WindowsPersonalizationService.ReadTrayIconGroups())
                    TrayIcons.Add(new TrayIconItemViewModel(tr, OnTrayIconToggled));
            }
            else
            {
                _win10ShowAllTrayIcons = WindowsPersonalizationService.ReadWin10ShowAllTrayIcons();
            }

            NotifyPersonalizationProperties();
        }
        finally
        {
            _suppressPersonalizationEvents = false;
        }
    }

    private void NotifyPersonalizationProperties()
    {
        OnPropertyChanged(nameof(IsWinModeDark));
        OnPropertyChanged(nameof(IsWinModeLight));
        OnPropertyChanged(nameof(IsWinModeCustom));
        OnPropertyChanged(nameof(IsWinSystemDark));
        OnPropertyChanged(nameof(IsWinSystemLight));
        OnPropertyChanged(nameof(IsWinAppsDark));
        OnPropertyChanged(nameof(IsWinAppsLight));
        OnPropertyChanged(nameof(WinAccentHexDisplay));
        OnPropertyChanged(nameof(WinAccentPreviewBrush));
        OnPropertyChanged(nameof(WinTransparencyEnabled));
        OnPropertyChanged(nameof(WinAutoAccentFromWallpaper));
        OnPropertyChanged(nameof(CanToggleAccentOnTaskbar));
        OnPropertyChanged(nameof(WinAccentOnStartAndTaskbar));
        OnPropertyChanged(nameof(WinAccentOnTitleBars));
        OnPropertyChanged(nameof(IsStartLayoutMorePins));
        OnPropertyChanged(nameof(IsStartLayoutDefault));
        OnPropertyChanged(nameof(IsStartLayoutMoreRecs));
        OnPropertyChanged(nameof(IsWin11ForStart));
        OnPropertyChanged(nameof(StartShowMostUsedApps));
        OnPropertyChanged(nameof(StartShowRecentItems));
        OnPropertyChanged(nameof(StartShowRecommendations));
        OnPropertyChanged(nameof(StartShowAccountNotifications));
        OnPropertyChanged(nameof(StartShowSearchHighlights));
        OnPropertyChanged(nameof(SupportsPerAppWin11Tray));
        OnPropertyChanged(nameof(ShowPerAppTrayList));
        OnPropertyChanged(nameof(HasTrayIcons));
        OnPropertyChanged(nameof(PromotedTrayCount));
        OnPropertyChanged(nameof(TraySummaryText));
        OnPropertyChanged(nameof(TrayToggleExpandLabel));
    }

    private void ApplyWinColorPresetMode(string mode)
    {
        if (mode == "dark")
            ApplyWinSplitMode(systemDark: true, appsDark: true);
        else if (mode == "light")
            ApplyWinSplitMode(systemDark: false, appsDark: false);
        else
            ApplyWinSplitMode(systemDark: true, appsDark: false); // Custom default: Dark shell + Light apps
    }

    private void ApplyWinSplitMode(bool systemDark, bool appsDark)
    {
        _winColors.SystemDark = systemDark;
        _winColors.AppsDark = appsDark;
        if (!systemDark)
            _winColors.AccentOnStartAndTaskbar = false;

        if (OperatingSystem.IsWindows())
            WindowsPersonalizationService.ApplyThemeModes(systemDark, appsDark);

        NotifyPersonalizationProperties();
    }

    private void ApplyWinAccentSwatch(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return;
        _winColors.AccentHex = hex;
        _winColors.AutoAccentFromWallpaper = false;
        foreach (var sw in WinAccentSwatches)
            sw.IsSelected = sw.Hex.Equals(hex, StringComparison.OrdinalIgnoreCase);

        if (OperatingSystem.IsWindows())
            WindowsPersonalizationService.ApplyAccentColorHex(hex);

        NotifyPersonalizationProperties();
    }

    private void ApplyStartLayoutChoice(int layout)
    {
        _winStart.Layout = layout;
        if (OperatingSystem.IsWindows())
            WindowsPersonalizationService.ApplyStartLayout(layout);
        OnPropertyChanged(nameof(IsStartLayoutMorePins));
        OnPropertyChanged(nameof(IsStartLayoutDefault));
        OnPropertyChanged(nameof(IsStartLayoutMoreRecs));
    }

    private void SaveStartVisibleFolders()
    {
        if (_suppressPersonalizationEvents || !OperatingSystem.IsWindows()) return;
        var enabled = StartFolders.Where(f => f.IsEnabled).Select(f => f.FolderGuid).ToList();
        _winStart.VisibleFolders = enabled.ToHashSet();
        WindowsPersonalizationService.SetStartVisibleFolders(enabled);
    }

    private void OnTrayIconToggled(TrayIconItemViewModel item, bool promoted)
    {
        if (!OperatingSystem.IsWindows()) return;
        WindowsPersonalizationService.SetTrayIconPromoted(item.SubKeys, promoted);
        OnPropertyChanged(nameof(PromotedTrayCount));
        OnPropertyChanged(nameof(TraySummaryText));
    }

    private void SetAllTrayIcons(bool showAll)
    {
        if (!OperatingSystem.IsWindows()) return;
        if (SupportsPerAppWin11Tray)
        {
            WindowsPersonalizationService.SetAllTrayIconsPromoted(showAll);
            foreach (var item in TrayIcons)
                item.SetSilent(showAll);
        }
        else
        {
            WindowsPersonalizationService.SetWin10ShowAllTrayIcons(showAll);
            _win10ShowAllTrayIcons = showAll;
        }
        OnPropertyChanged(nameof(PromotedTrayCount));
        OnPropertyChanged(nameof(TraySummaryText));
        SetStatus(showAll
            ? (IsEn ? "All system tray icons pinned to taskbar." : "Все значки трея закреплены на панели задач.")
            : (IsEn ? "All system tray icons moved to overflow menu (^)." : "Все значки трея скрыты в выпадающее меню «^»."),
            isError: false);
    }

    public void ExportCurrentPreset(string filePath)
    {
        var preset = new BoostPresetFile
        {
            Name = $"LivenBoost_{DateTime.Now:yyyyMMdd}",
            EnabledTweakIds = _allTweaks.Where(t => t.IsSupportedOnThisPc && t.IsSelected).Select(t => t.Id).ToList(),
            Win32PrioritySeparation = _selectedWin32Priority,
            Personalization = new BoostPersonalizationPreset
            {
                SystemDark = _winColors.SystemDark,
                AppsDark = _winColors.AppsDark,
                TransparencyEnabled = _winColors.TransparencyEnabled,
                AutoAccentFromWallpaper = _winColors.AutoAccentFromWallpaper,
                AccentHex = _winColors.AccentHex,
                AccentOnStartAndTaskbar = _winColors.AccentOnStartAndTaskbar,
                AccentOnTitleBarsAndBorders = _winColors.AccentOnTitleBarsAndBorders,
                StartLayout = _winStart.Layout,
                StartShowMostUsedApps = _winStart.ShowMostUsedApps,
                StartShowRecentItems = _winStart.ShowRecentItems,
                StartShowRecommendations = _winStart.ShowRecommendations,
                StartShowAccountNotifications = _winStart.ShowAccountNotifications,
                StartShowSearchHighlights = _winStart.ShowSearchHighlights,
                StartVisibleFolders = _winStart.VisibleFolders.ToList()
            }
        };
        BoostConfigStore.ExportPreset(filePath, preset);
        SetStatus(IsEn ? $"Exported preset ({preset.EnabledTweakIds.Count} tweaks + Windows UI)." : $"Пресет сохранён (твиков: {preset.EnabledTweakIds.Count} + оформление Windows).", isError: false);
    }

    public void ImportPresetFile(string filePath)
    {
        try
        {
            var preset = BoostConfigStore.ImportPreset(filePath);
            if (preset.Personalization != null && OperatingSystem.IsWindows())
            {
                var p = preset.Personalization;
                WindowsPersonalizationService.ApplyThemeModes(p.SystemDark, p.AppsDark);
                WindowsPersonalizationService.ApplyTransparency(p.TransparencyEnabled);
                if (p.AutoAccentFromWallpaper)
                    WindowsPersonalizationService.ApplyAutoColorization(true);
                else
                    WindowsPersonalizationService.ApplyAccentColorHex(p.AccentHex);
                WindowsPersonalizationService.ApplyColorPrevalence(p.SystemDark && p.AccentOnStartAndTaskbar, p.AccentOnTitleBarsAndBorders);
                WindowsPersonalizationService.ApplyStartToggle("most_used", p.StartShowMostUsedApps);
                WindowsPersonalizationService.ApplyStartToggle("recent_items", p.StartShowRecentItems);
                WindowsPersonalizationService.ApplyStartToggle("search_highlights", p.StartShowSearchHighlights);
                if (_env.IsWindows11)
                {
                    WindowsPersonalizationService.ApplyStartLayout(p.StartLayout);
                    WindowsPersonalizationService.ApplyStartToggle("recommendations", p.StartShowRecommendations);
                    WindowsPersonalizationService.ApplyStartToggle("account_notifications", p.StartShowAccountNotifications);
                    WindowsPersonalizationService.SetStartVisibleFolders(p.StartVisibleFolders);
                }
                LoadPersonalizationLiveState();
            }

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
                SetStatus(IsEn ? $"Imported '{preset.Name}': Windows UI & settings applied." : $"Пресет «{preset.Name}» применён.", isError: false);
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
        foreach (var f in _allFixes) f.SetLanguage(IsEn);
        foreach (var c in CleanupCategories) c.SetLanguage(IsEn);
        foreach (var a in _allAppxItems) a.SetLanguage(IsEn);
        ReloadSnapshots();
        NotifyWizardStepChanged();
        OnPropertyChanged(string.Empty);
    }

    public void Dispose()
    {
        if (_liveRamTimer != null)
        {
            _liveRamTimer.Stop();
            _liveRamTimer = null;
        }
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
