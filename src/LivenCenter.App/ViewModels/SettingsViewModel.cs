using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Threading;
using LivenCenter.App.Services;
using LivenCenter.Core.Localization;
using LivenCenter.Core.Modules;
using LivenCenter.Core.Settings;
using LivenCenter.SDK;

namespace LivenCenter.App.ViewModels;

public sealed class AccentSwatchViewModel : ViewModelBase
{
    private bool _isSelected;
    private bool _isEnglish;

    public AccentPalette Palette { get; }
    public IBrush SwatchBrush { get; }
    public string DisplayName => _isEnglish ? Palette.NameEn : Palette.NameRu;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public AccentSwatchViewModel(AccentPalette palette, bool selected, bool isEnglish)
    {
        Palette = palette;
        SwatchBrush = ThemeManager.CreateSwatchBrush(palette);
        _isSelected = selected;
        _isEnglish = isEnglish;
    }

    public void SetLanguage(bool isEnglish)
    {
        if (_isEnglish != isEnglish)
        {
            _isEnglish = isEnglish;
            OnPropertyChanged(nameof(DisplayName));
        }
    }
}

public sealed class SettingsViewModel : ViewModelBase
{
    private readonly SettingsStore _store;
    private readonly ThemeManager _theme;
    private readonly LocalizationService _loc;
    private readonly ModuleManager _moduleManager;
    private readonly string _initialStartupLanguage;

    public event EventHandler<bool>? RestartRequiredChanged;

    private AppThemeMode _themeMode;
    private LiquidGlassTone _glassTone;
    private double _glassDensityPercent;
    private double _accentIntensityPercent;
    private string _language;
    private ProxyProtocol _proxyProtocol;
    private string _proxyHost;
    private string _proxyPort;
    private string _proxyUsername;
    private string _proxyPassword;
    private bool _minimizeToTrayOnClose;
    private string _proxyStatusMessage = string.Empty;
    private bool _proxyStatusSuccess;
    private bool _isCheckingUpdates;
    private string _updateStatusText = string.Empty;

    public const string TelegramUrl = "https://t.me/LivenCenter";
    public const string GitHubUrl = "https://github.com/GLivenn/LivenCenter";

    public LocalizationService Loc => _loc;
    public string AppVersionText { get; }
    public bool HasCoreUpdate => _moduleManager.HasCoreUpdate;
    public bool IsCheckingUpdates
    {
        get => _isCheckingUpdates;
        private set => SetProperty(ref _isCheckingUpdates, value);
    }
    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set
        {
            if (SetProperty(ref _updateStatusText, value))
                OnPropertyChanged(nameof(HasUpdateStatus));
        }
    }
    public bool HasUpdateStatus => !string.IsNullOrWhiteSpace(_updateStatusText);

    public ObservableCollection<AccentSwatchViewModel> AccentSwatches { get; } = new();

    public bool IsThemeSystem => _themeMode == AppThemeMode.System;
    public bool IsThemeLight => _themeMode == AppThemeMode.Light;
    public bool IsThemeDark => _themeMode == AppThemeMode.Dark;
    public bool IsThemeLiquidGlass => _themeMode == AppThemeMode.LiquidGlass;

    public bool IsGlassToneLight => _glassTone == LiquidGlassTone.Light;
    public bool IsGlassToneDark => _glassTone == LiquidGlassTone.Dark;

    public double GlassDensityPercent
    {
        get => _glassDensityPercent;
        set
        {
            var clamped = Math.Clamp(Math.Round(value), 0, 100);
            if (Math.Abs(_glassDensityPercent - clamped) > 0.01)
            {
                _glassDensityPercent = clamped;
                OnPropertyChanged();
                OnPropertyChanged(nameof(GlassDensityDisplay));
                _store.Current.GlassDensity = clamped / 100.0;
                _store.Save();
                _theme.Apply(_store.Current);
            }
        }
    }

    public string GlassDensityDisplay => $"{(int)Math.Round(_glassDensityPercent)}%";

    public double AccentIntensityPercent
    {
        get => _accentIntensityPercent;
        set
        {
            var clamped = Math.Clamp(Math.Round(value), 0, 100);
            if (Math.Abs(_accentIntensityPercent - clamped) > 0.01)
            {
                _accentIntensityPercent = clamped;
                OnPropertyChanged();
                OnPropertyChanged(nameof(AccentIntensityDisplay));
                _store.Current.AccentIntensity = clamped / 100.0;
                _store.Save();
                _theme.Apply(_store.Current);
            }
        }
    }

    public string AccentIntensityDisplay => $"{(int)Math.Round(_accentIntensityPercent)}%";

    public bool IsLangRu => _language == "ru";
    public bool IsLangEn => _language == "en";

    public bool IsProxyOff => _proxyProtocol == ProxyProtocol.Off;
    public bool IsProxyHttp => _proxyProtocol == ProxyProtocol.Http;
    public bool IsProxyHttps => _proxyProtocol == ProxyProtocol.Https;
    public bool IsProxySocks5 => _proxyProtocol == ProxyProtocol.Socks5;
    public bool IsProxyFieldsEnabled => _proxyProtocol != ProxyProtocol.Off;
    public double ProxyFieldsOpacity => IsProxyFieldsEnabled ? 1.0 : 0.48;

    public string ProxyHost
    {
        get => _proxyHost;
        set { if (SetProperty(ref _proxyHost, value)) ClearProxyStatus(); }
    }

    public string ProxyPort
    {
        get => _proxyPort;
        set { if (SetProperty(ref _proxyPort, value)) ClearProxyStatus(); }
    }

    public string ProxyUsername
    {
        get => _proxyUsername;
        set { if (SetProperty(ref _proxyUsername, value)) ClearProxyStatus(); }
    }

    public string ProxyPassword
    {
        get => _proxyPassword;
        set { if (SetProperty(ref _proxyPassword, value)) ClearProxyStatus(); }
    }

    public bool MinimizeToTrayOnClose
    {
        get => _minimizeToTrayOnClose;
        set
        {
            if (SetProperty(ref _minimizeToTrayOnClose, value))
            {
                _store.Current.MinimizeToTrayOnClose = value;
                _store.Save();
            }
        }
    }

    public string ProxyStatusMessage
    {
        get => _proxyStatusMessage;
        set
        {
            if (SetProperty(ref _proxyStatusMessage, value))
                OnPropertyChanged(nameof(HasProxyStatus));
        }
    }

    public bool HasProxyStatus => !string.IsNullOrWhiteSpace(_proxyStatusMessage);

    public bool ProxyStatusSuccess
    {
        get => _proxyStatusSuccess;
        set => SetProperty(ref _proxyStatusSuccess, value);
    }

    public ICommand SetThemeCommand { get; }
    public ICommand SetGlassToneCommand { get; }
    public ICommand SelectAccentCommand { get; }
    public ICommand SetLanguageCommand { get; }
    public ICommand SetProxyProtocolCommand { get; }
    public ICommand SaveProxyCommand { get; }
    public ICommand TestProxyCommand { get; }
    public ICommand CheckUpdatesCommand { get; }
    public ICommand OpenCoreReleaseCommand { get; }
    public ICommand OpenTelegramCommand { get; }
    public ICommand OpenGitHubCommand { get; }

    public SettingsViewModel(
        SettingsStore store,
        ThemeManager theme,
        LocalizationService loc,
        ModuleManager moduleManager,
        string appVersion)
    {
        _store = store;
        _theme = theme;
        _loc = loc;
        _moduleManager = moduleManager;
        AppVersionText = $"v{appVersion}";

        var s = _store.Current;
        var activeProxy = _store.GetActiveProxy();
        _themeMode = s.ThemeMode;
        _glassTone = s.GlassTone;
        _glassDensityPercent = Math.Clamp(Math.Round(s.GlassDensity * 100.0), 0, 100);
        _accentIntensityPercent = Math.Clamp(Math.Round(s.AccentIntensity * 100.0), 0, 100);
        _language = _loc.CurrentLanguage;
        _initialStartupLanguage = _language;
        _proxyProtocol = activeProxy.Protocol;
        _proxyHost = activeProxy.Host;
        _proxyPort = activeProxy.Port > 0 ? activeProxy.Port.ToString() : "10808";
        _proxyUsername = activeProxy.Username;
        _proxyPassword = activeProxy.Password;
        _minimizeToTrayOnClose = s.MinimizeToTrayOnClose;

        var isEn = string.Equals(_language, "en", StringComparison.OrdinalIgnoreCase);
        foreach (var palette in ThemeManager.Accents)
            AccentSwatches.Add(new AccentSwatchViewModel(palette, palette.Id.Equals(s.AccentId, StringComparison.OrdinalIgnoreCase), isEn));

        SetThemeCommand = new RelayCommand(p =>
        {
            if (Enum.TryParse<AppThemeMode>(p?.ToString(), true, out var mode))
                ApplyTheme(mode);
        });

        SetGlassToneCommand = new RelayCommand(p =>
        {
            if (Enum.TryParse<LiquidGlassTone>(p?.ToString(), true, out var tone))
                ApplyGlassTone(tone);
        });

        SelectAccentCommand = new RelayCommand(p =>
        {
            if (p is string accentId)
                ApplyAccent(accentId);
        });

        SetLanguageCommand = new RelayCommand(p =>
        {
            var lang = p?.ToString() ?? "ru";
            ApplyLanguage(lang);
        });

        SetProxyProtocolCommand = new RelayCommand(p =>
        {
            if (Enum.TryParse<ProxyProtocol>(p?.ToString(), true, out var proto))
            {
                _proxyProtocol = proto;
                OnPropertyChanged(nameof(IsProxyOff));
                OnPropertyChanged(nameof(IsProxyHttp));
                OnPropertyChanged(nameof(IsProxyHttps));
                OnPropertyChanged(nameof(IsProxySocks5));
                OnPropertyChanged(nameof(IsProxyFieldsEnabled));
                OnPropertyChanged(nameof(ProxyFieldsOpacity));
                SaveProxyInternal(showSaved: false);
            }
        });

        SaveProxyCommand = new RelayCommand(() => SaveProxyInternal(showSaved: true));
        TestProxyCommand = new AsyncRelayCommand(TestProxyAsync);
        CheckUpdatesCommand = new AsyncRelayCommand(CheckUpdatesManuallyAsync);
        OpenCoreReleaseCommand = new RelayCommand(() => OpenExternalUrl(_moduleManager.CoreReleaseUrl ?? $"{GitHubUrl}/releases/latest"));
        OpenTelegramCommand = new RelayCommand(() => OpenExternalUrl(TelegramUrl));
        OpenGitHubCommand = new RelayCommand(() => OpenExternalUrl(GitHubUrl));

        _moduleManager.UpdateStatusChanged += (_, _) => Dispatcher.UIThread.Post(RefreshUpdateStatus);
        RefreshUpdateStatus();
    }

    private async Task CheckUpdatesManuallyAsync()
    {
        if (IsCheckingUpdates) return;
        IsCheckingUpdates = true;
        UpdateStatusText = _loc["CheckingUpdates"];
        try
        {
            await _moduleManager.RefreshRegistryAsync();
            RefreshUpdateStatus(showUpToDate: true);
        }
        finally
        {
            IsCheckingUpdates = false;
        }
    }

    private void RefreshUpdateStatus() => RefreshUpdateStatus(showUpToDate: false);

    private void RefreshUpdateStatus(bool showUpToDate)
    {
        OnPropertyChanged(nameof(HasCoreUpdate));
        if (_moduleManager.HasCoreUpdate && !string.IsNullOrWhiteSpace(_moduleManager.LatestCoreVersion))
        {
            UpdateStatusText = $"{_loc["CoreUpdateAvailable"]} v{_moduleManager.LatestCoreVersion}";
        }
        else if (_moduleManager.ModuleUpdatesCount > 0)
        {
            UpdateStatusText = $"{_loc["ModuleUpdatesAvailable"]}: {_moduleManager.ModuleUpdatesCount}";
        }
        else if (showUpToDate)
        {
            UpdateStatusText = _loc["AppUpToDate"];
        }
    }

    private static void OpenExternalUrl(string url)
    {
        try
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch { }
    }

    private void ApplyTheme(AppThemeMode mode)
    {
        _themeMode = mode;
        _store.Current.ThemeMode = mode;
        _store.Save();
        _theme.Apply(_store.Current);

        OnPropertyChanged(nameof(IsThemeSystem));
        OnPropertyChanged(nameof(IsThemeLight));
        OnPropertyChanged(nameof(IsThemeDark));
        OnPropertyChanged(nameof(IsThemeLiquidGlass));
    }

    private void ApplyGlassTone(LiquidGlassTone tone)
    {
        _glassTone = tone;
        _store.Current.GlassTone = tone;
        _store.Save();
        _theme.Apply(_store.Current);

        OnPropertyChanged(nameof(IsGlassToneLight));
        OnPropertyChanged(nameof(IsGlassToneDark));
    }

    private void ApplyAccent(string accentId)
    {
        _store.Current.AccentId = accentId;
        foreach (var sw in AccentSwatches)
            sw.IsSelected = sw.Palette.Id.Equals(accentId, StringComparison.OrdinalIgnoreCase);

        _store.Save();
        _theme.Apply(_store.Current);
    }

    private void ApplyLanguage(string lang)
    {
        _language = lang;
        _store.Current.Language = lang;
        _store.Save();
        _loc.SetLanguage(lang);

        var isEn = string.Equals(_language, "en", StringComparison.OrdinalIgnoreCase);
        foreach (var sw in AccentSwatches)
            sw.SetLanguage(isEn);

        OnPropertyChanged(nameof(IsLangRu));
        OnPropertyChanged(nameof(IsLangEn));
        RestartRequiredChanged?.Invoke(this, !string.Equals(_language, _initialStartupLanguage, StringComparison.OrdinalIgnoreCase));
    }

    private ProxySettings BuildProxySettings()
    {
        int.TryParse(_proxyPort?.Trim(), out var port);
        return new ProxySettings
        {
            Protocol = _proxyProtocol,
            Host = _proxyHost?.Trim() ?? string.Empty,
            Port = port > 0 ? port : 10808,
            Username = _proxyUsername?.Trim() ?? string.Empty,
            Password = _proxyPassword ?? string.Empty
        };
    }

    private void SaveProxyInternal(bool showSaved)
    {
        var proxy = BuildProxySettings();
        _store.UpdateProxy(proxy);
        _moduleManager.NotifyProxyChanged(proxy);
        if (showSaved)
        {
            ProxyStatusSuccess = true;
            ProxyStatusMessage = _loc["ProxySaved"];
        }
        else
        {
            ClearProxyStatus();
        }
    }

    private async Task TestProxyAsync()
    {
        var proxy = BuildProxySettings();
        _store.UpdateProxy(proxy);
        _moduleManager.NotifyProxyChanged(proxy);

        if (!proxy.IsEnabled)
        {
            ProxyStatusSuccess = false;
            ProxyStatusMessage = _loc["ProxyFail"];
            return;
        }

        ProxyStatusSuccess = true;
        ProxyStatusMessage = _loc["ProxyTesting"];

        try
        {
            using var handler = proxy.CreateHttpHandler(useProxy: true);
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("LivenCenter/1.0");
            var sw = Stopwatch.StartNew();
            using var resp = await client.GetAsync("https://api.github.com/zen");
            sw.Stop();

            if (resp.IsSuccessStatusCode)
            {
                ProxyStatusSuccess = true;
                ProxyStatusMessage = $"{_loc["ProxyOk"]} · {sw.ElapsedMilliseconds} ms";
            }
            else
            {
                ProxyStatusSuccess = false;
                ProxyStatusMessage = $"{_loc["ProxyFail"]} ({(int)resp.StatusCode})";
            }
        }
        catch
        {
            ProxyStatusSuccess = false;
            ProxyStatusMessage = _loc["ProxyFail"];
        }
    }

    private void ClearProxyStatus()
    {
        if (!string.IsNullOrEmpty(_proxyStatusMessage))
            ProxyStatusMessage = string.Empty;
    }
}
