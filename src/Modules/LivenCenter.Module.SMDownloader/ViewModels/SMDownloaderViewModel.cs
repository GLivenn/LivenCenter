using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using LivenCenter.Module.SMDownloader.Models;
using LivenCenter.Module.SMDownloader.Services;
using LivenCenter.SDK;

namespace LivenCenter.Module.SMDownloader.ViewModels;

public sealed class SMDownloaderViewModel : INotifyPropertyChanged, IDisposable
{
    private static readonly string[] AudioPresets = { "MP3 320k", "M4A 256k", "OPUS 160k" };

    private readonly IHostContext _host;
    private readonly ModuleConfigStore _configStore;
    private readonly EngineManager _engineManager;
    private readonly DownloadEngine _engine;
    private readonly PlatformDownloadScheduler _scheduler = new();
    private readonly CancellationTokenSource _moduleCts = new();

    private string _singleUrl = string.Empty;
    private string _batchUrlsText = string.Empty;
    private bool _isBatchMode;
    private bool _isFetching;
    private bool _isUpdatingEngine;
    private string _mode; // "video" | "audio"
    private string _selectedQuality;
    private string _activeTab = "queue"; // "queue" | "history"
    private MediaInfo? _preview;
    private Bitmap? _previewThumbnail;
    private string _statusMessage = string.Empty;
    private string _engineVersionText = "yt-dlp";
    private string _engineUpdateStateText = string.Empty;
    private int _detectedBatchCount;

    // Module proxy form backing fields
    private string _customProxyHost;
    private string _customProxyPort;
    private string _customProxyUsername;
    private string _customProxyPassword;
    private string _moduleProxySavedMsg = string.Empty;

    public ObservableCollection<string> QualityPresets { get; } = new();
    public ObservableCollection<DownloadJob> QueueJobs { get; } = new();
    public ObservableCollection<DownloadJob> HistoryJobs { get; } = new();

    private bool IsEn => string.Equals(_host.CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);
    private string BestQualityLabel => IsEn ? "Best" : "Лучшее";
    private string[] GetVideoPresets() => new[] { BestQualityLabel, "2160p 4K", "1440p", "1080p", "720p", "480p" };

    // Main Workspace Labels
    public string TitleText => "SMDownloader";
    public string SettingsTitleText => IsEn ? "SMDownloader Settings" : "Настройки SMDownloader";
    public string SingleModeLabel => IsEn ? "Single" : "Одна ссылка";
    public string BatchModeLabel => IsEn ? "Pack" : "Паком";
    public string UrlWatermark => IsEn ? "Paste YouTube, Twitch or TikTok link..." : "Вставьте ссылку YouTube, Twitch или TikTok...";
    public string BatchWatermark => IsEn ? "Paste multiple links (one per line)..." : "Вставьте список ссылок (по одной в строке)...";
    public string FetchLabel => IsEn ? "Fetch" : "Найти";
    public string AddToQueueLabel => IsEn ? "Add" : "В очередь";
    public string VideoLabel => IsEn ? "Video" : "Видео";
    public string AudioLabel => IsEn ? "Audio" : "Аудио";
    public string PickFolderLabel => IsEn ? "Folder..." : "Папка...";
    public string OpenDownloadsLabel => IsEn ? "Open folder" : "Открыть папку";
    public string ShowInFolderLabel => IsEn ? "Show file" : "В папке";
    public string EnqueuePackLabel => _detectedBatchCount > 0
        ? (IsEn ? $"Add to queue ({_detectedBatchCount})" : $"В очередь ({_detectedBatchCount})")
        : (IsEn ? "Add pack" : "В очередь");

    public int PendingCount => QueueJobs.Count(j => j.Status == DownloadStatus.Pending);
    public bool CanStartQueue => PendingCount > 0;
    public string StartQueueLabel => PendingCount > 0
        ? (IsEn ? $"Download ({PendingCount})" : $"Загрузить ({PendingCount})")
        : (IsEn ? "Download" : "Загрузить");

    public string QueueTabLabel => IsEn ? "Queue" : "Очередь";
    public string HistoryTabLabel => IsEn ? "History" : "История";
    public string ClearHistoryLabel => IsEn ? "Clear" : "Очистить";
    public string NoWatermarkLabel => IsEn ? "No watermark" : "Без водяного знака";
    public string EmptyQueueText => IsEn ? "Queue is empty" : "Очередь пуста";
    public string EmptyHistoryText => IsEn ? "No downloads yet" : "История пуста";
    public string OutputDirectory => _configStore.Config.OutputDirectory;

    // Queue item popup menu labels
    public string MenuDownloadNowLabel => IsEn ? "Download now" : "Загрузить сейчас";
    public string MenuRetryLabel => IsEn ? "Retry" : "Повторить";
    public string MenuCancelLabel => IsEn ? "Cancel" : "Отменить";
    public string MenuCopyLinkLabel => IsEn ? "Copy link" : "Копировать ссылку";
    public string MenuRemoveLabel => IsEn ? "Remove" : "Удалить";

    // History item popup menu labels (2 explicit options per spec!)
    public string HistoryRemoveEntryLabel => IsEn ? "Remove" : "Удалить";
    public string HistoryDeleteFromPcLabel => IsEn ? "Delete from PC" : "Удалить с ПК";

    // Module Settings Labels
    public string UiSectionLabel => IsEn ? "Interface" : "Интерфейс";
    public string UiDensityLabel => IsEn ? "List layout" : "Вид списка загрузок";
    public string UiNormalLabel => IsEn ? "Normal" : "Обычный";
    public string UiCompactLabel => IsEn ? "Compact" : "Компактно";
    public string MethodsSectionLabel => IsEn ? "Download Methods" : "Методы загрузки";
    public string TikTokMethodLabel => "TikTok";
    public string YouTubeMethodLabel => "YouTube";
    public string TwitchMethodLabel => "Twitch";
    public string ProxySectionLabel => IsEn ? "Module Proxy" : "Прокси модуля";
    public string ProxySourceLabel => IsEn ? "Mode" : "Режим";
    public string ProxyGlobalLabel => IsEn ? "Global" : "Глобальный";
    public string ProxyDirectLabel => IsEn ? "Direct (Off)" : "Без прокси";
    public string ProxyCustomLabel => IsEn ? "Custom" : "Свой";
    public string ProxyHostWatermark => IsEn ? "Host" : "Адрес сервера";
    public string ProxyPortWatermark => IsEn ? "Port" : "Порт";
    public string ProxyUserWatermark => IsEn ? "Username (optional)" : "Логин (необязательно)";
    public string ProxyPassWatermark => IsEn ? "Password (DPAPI)" : "Пароль (DPAPI)";
    public string SaveLabel => IsEn ? "Apply" : "Применить";
    public string HistorySectionLabel => IsEn ? "History" : "История";
    public string AutoClearHistoryLabel => IsEn ? "Auto-clear history (1 hour / on exit)" : "Автоочистка истории (через 1 час и при выходе)";
    public string EngineSectionLabel => IsEn ? "Download Engine" : "Движок загрузки";
    public string EngineVersionLabel => IsEn ? "Installed engine" : "Установленный движок";
    public string UpdateEngineLabel => _isUpdatingEngine
        ? (string.IsNullOrWhiteSpace(_engineUpdateStateText) ? "SHA-256..." : _engineUpdateStateText)
        : (IsEn ? "Update engine" : "Обновить движок");

    public string EngineVersionDisplay => _engineVersionText;

    // Effective proxy badge on workspace header
    public bool IsEffectiveProxyActive => ResolveEffectiveProxy().IsEnabled;
    public string ProxyBadgeText
    {
        get
        {
            var p = ResolveEffectiveProxy();
            return IsEn
                ? $"Proxy: {p.Scheme.ToUpperInvariant()}"
                : $"Прокси: {p.Scheme.ToUpperInvariant()}";
        }
    }

    // Compact vs Normal UI density
    public bool CompactMode
    {
        get => _configStore.Config.CompactMode;
        set
        {
            if (_configStore.Config.CompactMode != value)
            {
                _configStore.Config.CompactMode = value;
                _configStore.SaveConfig();
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsNormalMode));
                OnPropertyChanged(nameof(ShowListThumbnails));
            }
        }
    }
    public bool IsNormalMode => !CompactMode;
    public bool ShowListThumbnails => !CompactMode;

    // Auto-clear history toggle
    public bool AutoClearHistory
    {
        get => _configStore.Config.AutoClearHistory;
        set
        {
            if (_configStore.Config.AutoClearHistory != value)
            {
                _configStore.Config.AutoClearHistory = value;
                _configStore.SaveConfig();
                OnPropertyChanged();
            }
        }
    }

    // Per-platform method selections
    public bool IsTikTokTikWm => _configStore.Config.TikTokMethod == TikTokDownloadMethod.TikWmHd;
    public bool IsTikTokAuto => _configStore.Config.TikTokMethod == TikTokDownloadMethod.Auto;
    public bool IsTikTokYtDlp => _configStore.Config.TikTokMethod == TikTokDownloadMethod.YtDlp;

    public bool IsYouTubeDefault => _configStore.Config.YouTubeMethod == YouTubeDownloadMethod.YtDlpDefault;
    public bool IsYouTubeAndroid => _configStore.Config.YouTubeMethod == YouTubeDownloadMethod.YtDlpAndroid;

    public bool IsTwitchDefault => _configStore.Config.TwitchMethod == TwitchDownloadMethod.YtDlpDefault;

    // Per-module proxy settings
    public bool IsModuleProxyGlobal => _configStore.Config.ProxyMode == ModuleProxyMode.Global;
    public bool IsModuleProxyDirect => _configStore.Config.ProxyMode == ModuleProxyMode.Direct;
    public bool IsModuleProxyCustom => _configStore.Config.ProxyMode == ModuleProxyMode.Custom;

    public bool IsCustomProtoHttp => _configStore.Config.CustomProxyProtocol == ProxyProtocol.Http;
    public bool IsCustomProtoHttps => _configStore.Config.CustomProxyProtocol == ProxyProtocol.Https;
    public bool IsCustomProtoSocks5 => _configStore.Config.CustomProxyProtocol == ProxyProtocol.Socks5;

    public string CustomProxyHost
    {
        get => _customProxyHost;
        set { if (_customProxyHost != value) { _customProxyHost = value; OnPropertyChanged(); ModuleProxySavedMsg = string.Empty; } }
    }
    public string CustomProxyPort
    {
        get => _customProxyPort;
        set { if (_customProxyPort != value) { _customProxyPort = value; OnPropertyChanged(); ModuleProxySavedMsg = string.Empty; } }
    }
    public string CustomProxyUsername
    {
        get => _customProxyUsername;
        set { if (_customProxyUsername != value) { _customProxyUsername = value; OnPropertyChanged(); ModuleProxySavedMsg = string.Empty; } }
    }
    public string CustomProxyPassword
    {
        get => _customProxyPassword;
        set { if (_customProxyPassword != value) { _customProxyPassword = value; OnPropertyChanged(); ModuleProxySavedMsg = string.Empty; } }
    }
    public string ModuleProxySavedMsg
    {
        get => _moduleProxySavedMsg;
        set { if (_moduleProxySavedMsg != value) { _moduleProxySavedMsg = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasModuleProxySavedMsg)); } }
    }
    public bool HasModuleProxySavedMsg => !string.IsNullOrWhiteSpace(_moduleProxySavedMsg);

    // Input & Format states
    public bool IsSingleMode => !_isBatchMode;
    public bool IsBatchMode
    {
        get => _isBatchMode;
        set
        {
            if (_isBatchMode != value)
            {
                _isBatchMode = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsSingleMode));
            }
        }
    }

    public string SingleUrl
    {
        get => _singleUrl;
        set { if (_singleUrl != value) { _singleUrl = value; OnPropertyChanged(); } }
    }

    public string BatchUrlsText
    {
        get => _batchUrlsText;
        set
        {
            if (_batchUrlsText != value)
            {
                _batchUrlsText = value;
                _detectedBatchCount = DownloadEngine.ExtractBatchUrls(value).Count;
                OnPropertyChanged();
                OnPropertyChanged(nameof(EnqueuePackLabel));
                OnPropertyChanged(nameof(CanEnqueueBatch));
            }
        }
    }

    public bool CanEnqueueBatch => _detectedBatchCount > 0;

    public bool IsFetching
    {
        get => _isFetching;
        set { if (_isFetching != value) { _isFetching = value; OnPropertyChanged(); } }
    }

    public bool IsVideoMode => _mode == "video";
    public bool IsAudioMode => _mode == "audio";

    public string SelectedQuality
    {
        get => _selectedQuality;
        set
        {
            if (!string.IsNullOrWhiteSpace(value) && _selectedQuality != value)
            {
                _selectedQuality = value;
                if (_mode == "audio")
                    _configStore.Config.DefaultAudioFormat = value;
                else
                    _configStore.Config.DefaultVideoQuality = NormalizeStoredQuality(value);
                _configStore.SaveConfig();
                OnPropertyChanged();
            }
        }
    }

    public bool IsQueueTab => _activeTab == "queue";
    public bool IsHistoryTab => _activeTab == "history";
    public bool HasQueueItems => QueueJobs.Count > 0;
    public bool HasHistoryItems => HistoryJobs.Count > 0;

    public MediaInfo? Preview
    {
        get => _preview;
        private set
        {
            _preview = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasPreview));
        }
    }
    public bool HasPreview => _preview != null;

    public Bitmap? PreviewThumbnail
    {
        get => _previewThumbnail;
        private set { _previewThumbnail?.Dispose(); _previewThumbnail = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasThumbnail)); }
    }
    public bool HasThumbnail => _previewThumbnail != null;

    public string StatusMessage
    {
        get => _statusMessage;
        set { if (_statusMessage != value) { _statusMessage = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasStatusMessage)); } }
    }
    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(_statusMessage);

    // Commands
    public ICommand OpenSettingsModalCommand { get; }
    public ICommand SetInputModeCommand { get; }
    public ICommand FetchCommand { get; }
    public ICommand SetMediaModeCommand { get; }
    public ICommand EnqueueSingleCommand { get; }
    public ICommand EnqueueBatchCommand { get; }
    public ICommand StartQueueCommand { get; }
    public ICommand SetTabCommand { get; }
    public ICommand UpdateEngineCommand { get; }
    public ICommand StartSingleJobCommand { get; }
    public ICommand CancelJobCommand { get; }
    public ICommand RetryJobCommand { get; }
    public ICommand RemoveJobCommand { get; }
    public ICommand OpenJobFileCommand { get; }
    public ICommand RemoveHistoryItemCommand { get; }
    public ICommand DeleteHistoryFileCommand { get; }
    public ICommand OpenOutputFolderCommand { get; }
    public ICommand ClearHistoryCommand { get; }
    public ICommand SetUiDensityCommand { get; }
    public ICommand SetTikTokMethodCommand { get; }
    public ICommand SetYouTubeMethodCommand { get; }
    public ICommand SetTwitchMethodCommand { get; }
    public ICommand SetModuleProxyModeCommand { get; }
    public ICommand SetCustomProxyProtocolCommand { get; }
    public ICommand SaveModuleProxyCommand { get; }

    public SMDownloaderViewModel(IHostContext host)
    {
        _host = host;
        _configStore = new ModuleConfigStore(host.ModuleDirectory);
        _engineManager = new EngineManager(host);
        _engine = new DownloadEngine(host, _engineManager);

        _mode = _configStore.Config.DefaultMode == "audio" ? "audio" : "video";
        _selectedQuality = _mode == "audio"
            ? _configStore.Config.DefaultAudioFormat
            : LocalizeQualityLabel(_configStore.Config.DefaultVideoQuality);
        RebuildQualityPresets();

        _customProxyHost = _configStore.Config.CustomProxyHost ?? string.Empty;
        _customProxyPort = _configStore.Config.CustomProxyPort > 0 ? _configStore.Config.CustomProxyPort.ToString() : "10808";
        _customProxyUsername = _configStore.Config.CustomProxyUsername ?? string.Empty;
        _customProxyPassword = _host.UnprotectSecret(_configStore.Config.CustomProxyProtectedPassword);

        // Load history and immediately drop entries older than 1 hour if AutoClearHistory is on
        foreach (var item in _configStore.LoadHistory())
        {
            item.SetLanguage(IsEn);
            if (_configStore.Config.AutoClearHistory && IsExpired(item))
                continue;
            if (!item.IsFileDeleted && !string.IsNullOrWhiteSpace(item.OutputFilePath) && !File.Exists(item.OutputFilePath))
                item.IsFileDeleted = true;
            HistoryJobs.Add(item);
            if (!string.IsNullOrWhiteSpace(item.ThumbnailUrl))
                _ = LoadJobThumbnailAsync(item);
        }
        if (_configStore.Config.AutoClearHistory)
            _configStore.SaveHistory(HistoryJobs);

        QueueJobs.CollectionChanged += (_, _) => NotifyQueueCounts();
        HistoryJobs.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasHistoryItems));

        OpenSettingsModalCommand = new SimpleCommand(_ => _host.RequestOpenModuleSettings());
        SetInputModeCommand = new SimpleCommand(p => IsBatchMode = string.Equals(p?.ToString(), "batch", StringComparison.OrdinalIgnoreCase));
        FetchCommand = new SimpleCommand(_ => _ = FetchSingleAsync());
        SetMediaModeCommand = new SimpleCommand(p => SetMediaMode(p?.ToString() ?? "video"));
        EnqueueSingleCommand = new SimpleCommand(_ => EnqueueSingle());
        EnqueueBatchCommand = new SimpleCommand(_ => EnqueueBatch());
        StartQueueCommand = new SimpleCommand(_ => StartAllPending());
        SetTabCommand = new SimpleCommand(p =>
        {
            _activeTab = p?.ToString() == "history" ? "history" : "queue";
            OnPropertyChanged(nameof(IsQueueTab));
            OnPropertyChanged(nameof(IsHistoryTab));
        });
        UpdateEngineCommand = new SimpleCommand(_ => _ = UpdateEngineAsync());
        StartSingleJobCommand = new SimpleCommand(p => { if (p is DownloadJob j) StartJobDownload(j); });
        CancelJobCommand = new SimpleCommand(p => { if (p is DownloadJob j) CancelJob(j); });
        RetryJobCommand = new SimpleCommand(p => { if (p is DownloadJob j) StartJobDownload(j); });
        RemoveJobCommand = new SimpleCommand(p => { if (p is DownloadJob j) RemoveJob(j); });
        OpenJobFileCommand = new SimpleCommand(p => { if (p is DownloadJob j) OpenJobLocation(j); });
        RemoveHistoryItemCommand = new SimpleCommand(p => { if (p is DownloadJob j) RemoveHistoryEntry(j); });
        DeleteHistoryFileCommand = new SimpleCommand(p => { if (p is DownloadJob j) DeleteHistoryFileFromPc(j); });
        OpenOutputFolderCommand = new SimpleCommand(_ => OpenFolder(_configStore.Config.OutputDirectory));
        ClearHistoryCommand = new SimpleCommand(_ => ClearHistory());

        SetUiDensityCommand = new SimpleCommand(p => CompactMode = string.Equals(p?.ToString(), "compact", StringComparison.OrdinalIgnoreCase));
        SetTikTokMethodCommand = new SimpleCommand(p =>
        {
            if (Enum.TryParse<TikTokDownloadMethod>(p?.ToString(), true, out var m))
            {
                _configStore.Config.TikTokMethod = m;
                _configStore.SaveConfig();
                OnPropertyChanged(nameof(IsTikTokTikWm));
                OnPropertyChanged(nameof(IsTikTokAuto));
                OnPropertyChanged(nameof(IsTikTokYtDlp));
            }
        });
        SetYouTubeMethodCommand = new SimpleCommand(p =>
        {
            if (Enum.TryParse<YouTubeDownloadMethod>(p?.ToString(), true, out var m))
            {
                _configStore.Config.YouTubeMethod = m;
                _configStore.SaveConfig();
                OnPropertyChanged(nameof(IsYouTubeDefault));
                OnPropertyChanged(nameof(IsYouTubeAndroid));
            }
        });
        SetTwitchMethodCommand = new SimpleCommand(p =>
        {
            if (Enum.TryParse<TwitchDownloadMethod>(p?.ToString(), true, out var m))
            {
                _configStore.Config.TwitchMethod = m;
                _configStore.SaveConfig();
                OnPropertyChanged(nameof(IsTwitchDefault));
            }
        });
        SetModuleProxyModeCommand = new SimpleCommand(p =>
        {
            if (Enum.TryParse<ModuleProxyMode>(p?.ToString(), true, out var pm))
            {
                _configStore.Config.ProxyMode = pm;
                _configStore.SaveConfig();
                OnPropertyChanged(nameof(IsModuleProxyGlobal));
                OnPropertyChanged(nameof(IsModuleProxyDirect));
                OnPropertyChanged(nameof(IsModuleProxyCustom));
                OnPropertyChanged(nameof(IsEffectiveProxyActive));
                OnPropertyChanged(nameof(ProxyBadgeText));
            }
        });
        SetCustomProxyProtocolCommand = new SimpleCommand(p =>
        {
            if (Enum.TryParse<ProxyProtocol>(p?.ToString(), true, out var proto))
            {
                _configStore.Config.CustomProxyProtocol = proto;
                _configStore.SaveConfig();
                OnPropertyChanged(nameof(IsCustomProtoHttp));
                OnPropertyChanged(nameof(IsCustomProtoHttps));
                OnPropertyChanged(nameof(IsCustomProtoSocks5));
                OnPropertyChanged(nameof(IsEffectiveProxyActive));
                OnPropertyChanged(nameof(ProxyBadgeText));
            }
        });
        SaveModuleProxyCommand = new SimpleCommand(_ => SaveCustomProxy());

        _host.LanguageChanged += (_, _) => Dispatcher.UIThread.Post(RefreshLocalizedStrings);
        _host.ProxyChanged += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            OnPropertyChanged(nameof(IsEffectiveProxyActive));
            OnPropertyChanged(nameof(ProxyBadgeText));
        });

        _ = Task.Run(async () =>
        {
            var ver = await _engineManager.GetYtDlpVersionAsync(_moduleCts.Token);
            if (!string.IsNullOrEmpty(ver))
                Dispatcher.UIThread.Post(() =>
                {
                    _engineVersionText = $"yt-dlp {ver}";
                    OnPropertyChanged(nameof(EngineVersionDisplay));
                });
        });

        _ = RunHistoryExpirationLoopAsync(_moduleCts.Token);
    }

    public ProxySettings ResolveEffectiveProxy()
    {
        return _configStore.Config.ProxyMode switch
        {
            ModuleProxyMode.Direct => new ProxySettings { Protocol = ProxyProtocol.Off },
            ModuleProxyMode.Custom => new ProxySettings
            {
                Protocol = _configStore.Config.CustomProxyProtocol,
                Host = _configStore.Config.CustomProxyHost ?? string.Empty,
                Port = _configStore.Config.CustomProxyPort > 0 ? _configStore.Config.CustomProxyPort : 10808,
                Username = _configStore.Config.CustomProxyUsername ?? string.Empty,
                Password = _host.UnprotectSecret(_configStore.Config.CustomProxyProtectedPassword)
            },
            _ => _host.CurrentProxy
        };
    }

    public void SetOutputDirectory(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath)) return;
        _configStore.Config.OutputDirectory = folderPath;
        _configStore.SaveConfig();
        OnPropertyChanged(nameof(OutputDirectory));
    }

    private string LocalizeQualityLabel(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
            return "1080p";
        if (stored.Equals("Best", StringComparison.OrdinalIgnoreCase) || stored.Equals("Лучшее", StringComparison.OrdinalIgnoreCase))
            return BestQualityLabel;
        return stored;
    }

    private static string NormalizeStoredQuality(string label)
        => label.Equals("Лучшее", StringComparison.OrdinalIgnoreCase) ? "Best" : label;

    private void SaveCustomProxy()
    {
        int.TryParse(_customProxyPort?.Trim(), out var port);
        _configStore.Config.CustomProxyHost = _customProxyHost?.Trim() ?? string.Empty;
        _configStore.Config.CustomProxyPort = port > 0 ? port : 10808;
        _configStore.Config.CustomProxyUsername = _customProxyUsername?.Trim() ?? string.Empty;
        _configStore.Config.CustomProxyProtectedPassword = _host.ProtectSecret(_customProxyPassword);
        _configStore.SaveConfig();
        ModuleProxySavedMsg = IsEn ? "Saved" : "Сохранено";
        OnPropertyChanged(nameof(IsEffectiveProxyActive));
        OnPropertyChanged(nameof(ProxyBadgeText));
    }

    private void SetMediaMode(string mode)
    {
        _mode = mode == "audio" ? "audio" : "video";
        _configStore.Config.DefaultMode = _mode;
        _selectedQuality = _mode == "audio"
            ? _configStore.Config.DefaultAudioFormat
            : LocalizeQualityLabel(_configStore.Config.DefaultVideoQuality);
        RebuildQualityPresets();
        _configStore.SaveConfig();
        OnPropertyChanged(nameof(IsVideoMode));
        OnPropertyChanged(nameof(IsAudioMode));
        OnPropertyChanged(nameof(SelectedQuality));
    }

    private void RebuildQualityPresets()
    {
        var list = _mode == "audio" ? AudioPresets : GetVideoPresets();
        var mapped = _mode == "audio" ? _selectedQuality : LocalizeQualityLabel(_selectedQuality);
        if (!list.Contains(mapped))
            mapped = list[0];

        QualityPresets.Clear();
        foreach (var q in list)
            QualityPresets.Add(q);

        _selectedQuality = mapped;
        OnPropertyChanged(nameof(SelectedQuality));
    }

    private async Task FetchSingleAsync()
    {
        StatusMessage = string.Empty;
        if (!DownloadEngine.TryValidateUrl(_singleUrl, out var cleanUrl))
        {
            StatusMessage = IsEn ? "Enter a valid HTTP/HTTPS link." : "Введите корректную ссылку HTTP/HTTPS.";
            return;
        }

        IsFetching = true;
        try
        {
            var proxy = ResolveEffectiveProxy();
            var info = await _engine.FetchMetadataAsync(cleanUrl, _configStore.Config, proxy, _moduleCts.Token);
            Preview = info;
            PreviewThumbnail = null;

            if (!string.IsNullOrWhiteSpace(info.ThumbnailUrl))
                _ = LoadPreviewThumbnailAsync(info.ThumbnailUrl, proxy);
        }
        catch (Exception ex)
        {
            StatusMessage = FormatUserError(ex);
            _host.LogError("SMDownloader", "Metadata fetch failed", ex);
        }
        finally
        {
            IsFetching = false;
        }
    }

    private async Task LoadPreviewThumbnailAsync(string url, ProxySettings proxy)
    {
        try
        {
            var bmp = await DownloadBitmapAsync(url, proxy, _moduleCts.Token);
            if (bmp != null)
                Dispatcher.UIThread.Post(() => PreviewThumbnail = bmp);
        }
        catch { }
    }

    private async Task LoadJobThumbnailAsync(DownloadJob job)
    {
        if (string.IsNullOrWhiteSpace(job.ThumbnailUrl))
            return;
        try
        {
            var bmp = await DownloadBitmapAsync(job.ThumbnailUrl, ResolveEffectiveProxy(), _moduleCts.Token);
            if (bmp != null)
                Dispatcher.UIThread.Post(() => job.ThumbnailBitmap = bmp);
        }
        catch { }
    }

    private async Task EnrichJobMetadataAsync(DownloadJob job)
    {
        try
        {
            await _scheduler.WaitSpacingOnlyAsync(job.Platform, _moduleCts.Token).ConfigureAwait(false);
            var proxy = ResolveEffectiveProxy();
            var info = await _engine.FetchMetadataAsync(job.Url, _configStore.Config, proxy, _moduleCts.Token).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                if (!string.IsNullOrWhiteSpace(info.Title) && job.Title.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    job.Title = info.Title;
                if (!string.IsNullOrWhiteSpace(info.ThumbnailUrl))
                    job.ThumbnailUrl = info.ThumbnailUrl;
            });

            if (!string.IsNullOrWhiteSpace(info.ThumbnailUrl))
                await LoadJobThumbnailAsync(job);
        }
        catch
        {
            // Non-fatal: job still downloads cleanly when user presses Download
        }
    }

    private static async Task<Bitmap?> DownloadBitmapAsync(string url, ProxySettings proxy, CancellationToken ct)
    {
        using var handler = proxy.CreateHttpHandler(useProxy: proxy.IsEnabled);
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LivenCenter/1.0");
        var bytes = await client.GetByteArrayAsync(url, ct).ConfigureAwait(false);
        using var ms = new MemoryStream(bytes);
        return new Bitmap(ms);
    }

    private void EnqueueSingle()
    {
        StatusMessage = string.Empty;
        var raw = !string.IsNullOrWhiteSpace(SingleUrl) ? SingleUrl : Preview?.Url;
        if (!DownloadEngine.TryValidateUrl(raw, out var cleanUrl))
        {
            StatusMessage = IsEn ? "Paste a valid link first." : "Сначала вставьте корректную ссылку.";
            return;
        }

        var hasMatchingPreview = Preview != null && string.Equals(Preview.Url, cleanUrl, StringComparison.OrdinalIgnoreCase);
        var job = new DownloadJob
        {
            Url = cleanUrl,
            Title = hasMatchingPreview && !string.IsNullOrWhiteSpace(Preview!.Title) ? Preview.Title : cleanUrl,
            Platform = DownloadEngine.DetectPlatform(cleanUrl),
            Mode = _mode,
            QualityPreset = _selectedQuality,
            OutputDirectory = _configStore.Config.OutputDirectory,
            ThumbnailUrl = hasMatchingPreview ? Preview!.ThumbnailUrl : null,
            Status = DownloadStatus.Pending
        };
        job.SetLanguage(IsEn);

        QueueJobs.Insert(0, job);
        SingleUrl = string.Empty;
        _activeTab = "queue";
        OnPropertyChanged(nameof(IsQueueTab));
        OnPropertyChanged(nameof(IsHistoryTab));
        NotifyQueueCounts();

        if (!string.IsNullOrWhiteSpace(job.ThumbnailUrl))
            _ = LoadJobThumbnailAsync(job);
        else
            _ = EnrichJobMetadataAsync(job);
    }

    private void EnqueueBatch()
    {
        StatusMessage = string.Empty;
        var urls = DownloadEngine.ExtractBatchUrls(BatchUrlsText);
        if (urls.Count == 0)
        {
            StatusMessage = IsEn ? "No valid links found in the list." : "В списке не найдено корректных ссылок.";
            return;
        }

        var added = new List<DownloadJob>();
        foreach (var url in urls)
        {
            var job = new DownloadJob
            {
                Url = url,
                Title = url,
                Platform = DownloadEngine.DetectPlatform(url),
                Mode = _mode,
                QualityPreset = _selectedQuality,
                OutputDirectory = _configStore.Config.OutputDirectory,
                Status = DownloadStatus.Pending
            };
            job.SetLanguage(IsEn);
            QueueJobs.Add(job);
            added.Add(job);
        }

        BatchUrlsText = string.Empty;
        _activeTab = "queue";
        OnPropertyChanged(nameof(IsQueueTab));
        OnPropertyChanged(nameof(IsHistoryTab));
        NotifyQueueCounts();

        // Enrich metadata per platform smoothly without hitting TikWM rate limits
        foreach (var group in added.GroupBy(j => PlatformDownloadScheduler.NormalizePlatformKey(j.Platform)))
        {
            var items = group.ToList();
            _ = Task.Run(async () =>
            {
                foreach (var j in items)
                {
                    if (_moduleCts.IsCancellationRequested) break;
                    await EnrichJobMetadataAsync(j).ConfigureAwait(false);
                }
            });
        }
    }

    private void StartAllPending()
    {
        var pending = QueueJobs.Where(j => j.Status == DownloadStatus.Pending).ToList();
        foreach (var job in pending)
            StartJobDownload(job);
        NotifyQueueCounts();
    }

    private void StartJobDownload(DownloadJob job)
    {
        if (job.IsRunning)
            return;

        job.Status = DownloadStatus.Queued;
        job.Progress = 0;
        job.ErrorMessage = string.Empty;
        job.Cts = CancellationTokenSource.CreateLinkedTokenSource(_moduleCts.Token);
        NotifyQueueCounts();

        _ = RunJobAsync(job);
    }

    private async Task RunJobAsync(DownloadJob job)
    {
        var ct = job.Cts!.Token;
        try
        {
            // Independent per-platform slot + request spacing (e.g. 2 YT + 2 Twitch + 2 TikTok run in parallel!)
            var finalFile = await _scheduler.RunAsync(job.Platform, async innerCt =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    job.Status = DownloadStatus.Downloading;
                    NotifyQueueCounts();
                });

                var progress = new Progress<ProgressUpdate>(u =>
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        job.Progress = u.Percent;
                        if (!string.IsNullOrEmpty(u.SpeedText))
                            job.SpeedText = u.SpeedText;
                        if (u.IsPostProcessing)
                            job.Status = DownloadStatus.Processing;
                        if (!string.IsNullOrEmpty(u.DestinationPath))
                        {
                            job.OutputFilePath = u.DestinationPath;
                            var fileName = Path.GetFileNameWithoutExtension(u.DestinationPath);
                            if (!string.IsNullOrWhiteSpace(fileName) && job.Title.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                                job.Title = fileName;
                        }
                    });
                });

                Exception? lastErr = null;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    if (attempt > 0)
                        await Task.Delay(1800, innerCt).ConfigureAwait(false);
                    try
                    {
                        return await _engine.ExecuteDownloadAsync(
                            job,
                            _configStore.Config,
                            ResolveEffectiveProxy(),
                            progress,
                            innerCt).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex) when (attempt == 0 && IsTransientError(ex))
                    {
                        lastErr = ex;
                        _host.LogInfo("SMDownloader", $"Transient error for {job.Platform}, retrying once: {ex.Message}");
                    }
                }

                throw lastErr ?? new InvalidOperationException("Download failed.");
            }, ct).ConfigureAwait(false);

            Dispatcher.UIThread.Post(() =>
            {
                if (!string.IsNullOrEmpty(finalFile))
                {
                    job.OutputFilePath = finalFile;
                    var fileName = Path.GetFileNameWithoutExtension(finalFile);
                    if (!string.IsNullOrWhiteSpace(fileName) && job.Title.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                        job.Title = fileName;
                }
                job.Progress = 100;
                job.CompletedAtUtc = DateTime.UtcNow;
                job.IsFileDeleted = false;
                job.Status = DownloadStatus.Completed;
                QueueJobs.Remove(job);
                HistoryJobs.Insert(0, job);
                _configStore.SaveHistory(HistoryJobs);
                NotifyQueueCounts();
            });
        }
        catch (OperationCanceledException)
        {
            Dispatcher.UIThread.Post(() =>
            {
                job.Status = DownloadStatus.Cancelled;
                job.SpeedText = string.Empty;
                NotifyQueueCounts();
            });
        }
        catch (Exception ex)
        {
            _host.LogError("SMDownloader", $"Download failed for {job.Url}", ex);
            Dispatcher.UIThread.Post(() =>
            {
                job.Status = DownloadStatus.Failed;
                job.ErrorMessage = FormatUserError(ex);
                job.SpeedText = string.Empty;
                NotifyQueueCounts();
            });
        }
    }

    private static bool IsTransientError(Exception ex)
    {
        var m = ex.Message ?? string.Empty;
        return m.Contains("429", StringComparison.OrdinalIgnoreCase) ||
               m.Contains("Limit", StringComparison.OrdinalIgnoreCase) ||
               m.Contains("timed out", StringComparison.OrdinalIgnoreCase) ||
               m.Contains("temporarily", StringComparison.OrdinalIgnoreCase);
    }

    private string FormatUserError(Exception ex)
    {
        var msg = ex.Message ?? string.Empty;
        if (msg.Contains("429", StringComparison.OrdinalIgnoreCase) || msg.Contains("Limit", StringComparison.OrdinalIgnoreCase))
            return IsEn ? "Rate limit reached — please retry in a few seconds." : "Слишком много запросов к площадке — повторите через пару секунд.";
        if (msg.Contains("10054") || msg.Contains("Connection aborted", StringComparison.OrdinalIgnoreCase))
            return IsEn ? "Connection reset by network. Try TikWM HD or enable Proxy in settings." : "Соединение сброшено сетью. Попробуйте TikWM HD или включите прокси в настройках.";
        if (msg.Contains("Video unavailable", StringComparison.OrdinalIgnoreCase))
            return IsEn ? "Video is unavailable or private." : "Видео недоступно или скрыто автором.";
        return msg;
    }

    private void CancelJob(DownloadJob job)
    {
        try { job.Cts?.Cancel(); } catch { }
    }

    private void RemoveJob(DownloadJob job)
    {
        if (job.IsRunning)
            CancelJob(job);
        QueueJobs.Remove(job);
        NotifyQueueCounts();
    }

    /// <summary>
    /// Removes an item from the History list ONLY (does not touch the downloaded file on PC).
    /// </summary>
    private void RemoveHistoryEntry(DownloadJob job)
    {
        job.ThumbnailBitmap?.Dispose();
        HistoryJobs.Remove(job);
        _configStore.SaveHistory(HistoryJobs);
    }

    /// <summary>
    /// Deletes the downloaded video/audio file from disk while keeping the item visible in History.
    /// </summary>
    private void DeleteHistoryFileFromPc(DownloadJob job)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(job.OutputFilePath) && File.Exists(job.OutputFilePath))
                File.Delete(job.OutputFilePath);
            job.IsFileDeleted = true;
            _configStore.SaveHistory(HistoryJobs);
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
            _host.LogError("SMDownloader", "Failed deleting file from PC", ex);
        }
    }

    public async Task<string?> CheckAndUpdateEnginesSmartAsync(IProgress<string>? status = null, CancellationToken ct = default)
    {
        if (_isUpdatingEngine)
            return null;

        _isUpdatingEngine = true;
        Dispatcher.UIThread.Post(() => OnPropertyChanged(nameof(UpdateEngineLabel)));
        try
        {
            var proxy = ResolveEffectiveProxy();
            var progress = new Progress<string>(step =>
            {
                status?.Report(step);
                Dispatcher.UIThread.Post(() =>
                {
                    _engineUpdateStateText = step;
                    OnPropertyChanged(nameof(UpdateEngineLabel));
                });
            });

            var result = await _engineManager.CheckAndUpdateEnginesSmartAsync(proxy, IsEn, progress, ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(result.YtDlpVersion))
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _engineVersionText = $"yt-dlp {result.YtDlpVersion}";
                    OnPropertyChanged(nameof(EngineVersionDisplay));
                });
            }

            return result.UpdatedAny ? result.Summary : null;
        }
        finally
        {
            _isUpdatingEngine = false;
            _engineUpdateStateText = string.Empty;
            Dispatcher.UIThread.Post(() => OnPropertyChanged(nameof(UpdateEngineLabel)));
        }
    }

    private async Task UpdateEngineAsync()
    {
        if (_isUpdatingEngine) return;
        _isUpdatingEngine = true;
        StatusMessage = string.Empty;
        OnPropertyChanged(nameof(UpdateEngineLabel));

        try
        {
            var proxy = ResolveEffectiveProxy();
            var progress = new Progress<string>(step =>
            {
                _engineUpdateStateText = step;
                OnPropertyChanged(nameof(UpdateEngineLabel));
            });
            var ver = await _engineManager.DownloadOrUpdateYtDlpAsync(proxy, progress, _moduleCts.Token);
            await _engineManager.EnsureFfmpegAsync(proxy, progress, _moduleCts.Token);
            _engineVersionText = $"yt-dlp {ver}";
            OnPropertyChanged(nameof(EngineVersionDisplay));
        }
        catch (Exception ex)
        {
            StatusMessage = FormatUserError(ex);
            _host.LogError("SMDownloader", "Engine update failed", ex);
        }
        finally
        {
            _isUpdatingEngine = false;
            _engineUpdateStateText = string.Empty;
            OnPropertyChanged(nameof(UpdateEngineLabel));
        }
    }

    private async Task RunHistoryExpirationLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                if (!_configStore.Config.AutoClearHistory)
                    continue;

                Dispatcher.UIThread.Post(() =>
                {
                    var expired = HistoryJobs.Where(IsExpired).ToList();
                    if (expired.Count > 0)
                    {
                        foreach (var item in expired)
                        {
                            item.ThumbnailBitmap?.Dispose();
                            HistoryJobs.Remove(item);
                        }
                        _configStore.SaveHistory(HistoryJobs);
                    }
                });
            }
        }
        catch (OperationCanceledException) { }
    }

    private static bool IsExpired(DownloadJob item)
    {
        var stamp = item.CompletedAtUtc ?? item.CreatedAtUtc;
        return DateTime.UtcNow - stamp >= TimeSpan.FromHours(1);
    }

    private static void OpenJobLocation(DownloadJob job)
    {
        try
        {
            if (!job.IsFileDeleted && !string.IsNullOrEmpty(job.OutputFilePath) && File.Exists(job.OutputFilePath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe")
                {
                    ArgumentList = { "/select,", job.OutputFilePath },
                    UseShellExecute = false
                });
                return;
            }
            OpenFolder(job.OutputDirectory);
        }
        catch { }
    }

    private static void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe")
            {
                ArgumentList = { folder },
                UseShellExecute = false
            });
        }
        catch { }
    }

    private void ClearHistory()
    {
        foreach (var item in HistoryJobs)
            item.ThumbnailBitmap?.Dispose();
        HistoryJobs.Clear();
        _configStore.ClearHistoryFile();
    }

    private void NotifyQueueCounts()
    {
        OnPropertyChanged(nameof(HasQueueItems));
        OnPropertyChanged(nameof(PendingCount));
        OnPropertyChanged(nameof(CanStartQueue));
        OnPropertyChanged(nameof(StartQueueLabel));
    }

    private void RefreshLocalizedStrings()
    {
        foreach (var j in QueueJobs) j.SetLanguage(IsEn);
        foreach (var j in HistoryJobs) j.SetLanguage(IsEn);
        RebuildQualityPresets();
        OnPropertyChanged(string.Empty);
    }

    public void Dispose()
    {
        try { _moduleCts.Cancel(); } catch { }

        if (_configStore.Config.AutoClearHistory)
        {
            try { _configStore.ClearHistoryFile(); } catch { }
        }

        _previewThumbnail?.Dispose();
        foreach (var j in QueueJobs) j.ThumbnailBitmap?.Dispose();
        foreach (var j in HistoryJobs) j.ThumbnailBitmap?.Dispose();
        _scheduler.Dispose();
        _moduleCts.Dispose();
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
