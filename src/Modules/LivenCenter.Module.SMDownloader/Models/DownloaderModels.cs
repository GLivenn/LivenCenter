using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using LivenCenter.SDK;

namespace LivenCenter.Module.SMDownloader.Models;

public enum ModuleProxyMode
{
    Global = 0,
    Direct = 1,
    Custom = 2
}

public enum TikTokDownloadMethod
{
    TikWmHd = 0,
    Auto = 1,
    YtDlp = 2
}

public enum YouTubeDownloadMethod
{
    YtDlpDefault = 0,
    YtDlpAndroid = 1
}

public enum TwitchDownloadMethod
{
    YtDlpDefault = 0
}

public static class PlatformPalette
{
    private static readonly IBrush YouTubeBrush = new SolidColorBrush(Color.Parse("#EF4444"));
    private static readonly IBrush TwitchBrush = new SolidColorBrush(Color.Parse("#A855F7"));
    private static readonly IBrush TikTokBrush = new SolidColorBrush(Color.Parse("#14B8A6"));
    private static readonly IBrush DefaultBrush = new SolidColorBrush(Color.Parse("#8B92A5"));

    public static IBrush GetBrush(string? platform)
    {
        if (string.IsNullOrWhiteSpace(platform)) return DefaultBrush;
        if (platform.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase)) return YouTubeBrush;
        if (platform.StartsWith("Twitch", StringComparison.OrdinalIgnoreCase)) return TwitchBrush;
        if (platform.StartsWith("TikTok", StringComparison.OrdinalIgnoreCase)) return TikTokBrush;
        return DefaultBrush;
    }
}

public sealed class DownloaderConfig
{
    public string OutputDirectory { get; set; } = GetDefaultDownloadsFolder();
    public string DefaultMode { get; set; } = "video"; // "video" | "audio"
    public string DefaultVideoQuality { get; set; } = "1080p";
    public string DefaultAudioFormat { get; set; } = "MP3 320k";
    public int MaxConcurrentDownloads { get; set; } = 2;

    // UI mode: Normal (false) vs Compact (true)
    public bool CompactMode { get; set; } = false;

    // Per-platform download methods (TikWM HD is default for TikTok)
    public TikTokDownloadMethod TikTokMethod { get; set; } = TikTokDownloadMethod.TikWmHd;
    public YouTubeDownloadMethod YouTubeMethod { get; set; } = YouTubeDownloadMethod.YtDlpDefault;
    public TwitchDownloadMethod TwitchMethod { get; set; } = TwitchDownloadMethod.YtDlpDefault;

    // Per-module proxy settings
    public ModuleProxyMode ProxyMode { get; set; } = ModuleProxyMode.Global;
    public ProxyProtocol CustomProxyProtocol { get; set; } = ProxyProtocol.Socks5;
    public string CustomProxyHost { get; set; } = string.Empty;
    public int CustomProxyPort { get; set; } = 10808;
    public string CustomProxyUsername { get; set; } = string.Empty;
    public string CustomProxyProtectedPassword { get; set; } = string.Empty;

    // Auto-clear history after 1 hour and on full app exit
    public bool AutoClearHistory { get; set; } = true;

    public static string GetDefaultDownloadsFolder()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(userProfile, "Downloads", "LivenCenter");
    }
}

public sealed class MediaInfo
{
    public string Url { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Uploader { get; set; } = string.Empty;
    public string Platform { get; set; } = "Media";
    public string DurationText { get; set; } = "--:--";
    public string? ThumbnailUrl { get; set; }
    public bool IsPlaylist { get; set; }
    public int PlaylistCount { get; set; }
    public bool IsTikTok { get; set; }

    [JsonIgnore]
    public IBrush PlatformBrush => PlatformPalette.GetBrush(Platform);
}

public enum DownloadStatus
{
    Pending,      // Added to queue, waiting for user to press "Загрузить"
    Queued,       // Started, waiting for per-platform slot
    Downloading,
    Processing,
    Completed,
    Failed,
    Cancelled
}

public sealed class DownloadJob : INotifyPropertyChanged
{
    private string _title = string.Empty;
    private DownloadStatus _status = DownloadStatus.Pending;
    private double _progress;
    private string _speedText = string.Empty;
    private string _errorMessage = string.Empty;
    private string? _outputFilePath;
    private string? _thumbnailUrl;
    private Bitmap? _thumbnailBitmap;
    private bool _isEnglish;
    private bool _isFileDeleted;

    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Url { get; set; } = string.Empty;
    public string Platform { get; set; } = "Media";
    public string Mode { get; set; } = "video"; // "video" | "audio"
    public string QualityPreset { get; set; } = "1080p";
    public string OutputDirectory { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }

    public bool IsFileDeleted
    {
        get => _isFileDeleted;
        set
        {
            if (_isFileDeleted != value)
            {
                _isFileDeleted = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasOutputFile));
                OnPropertyChanged(nameof(FileDeletedBadgeText));
            }
        }
    }

    public string? ThumbnailUrl
    {
        get => _thumbnailUrl;
        set { if (_thumbnailUrl != value) { _thumbnailUrl = value; OnPropertyChanged(); } }
    }

    [JsonIgnore]
    public Bitmap? ThumbnailBitmap
    {
        get => _thumbnailBitmap;
        set
        {
            if (_thumbnailBitmap == value) return;
            _thumbnailBitmap = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasThumbnail));
        }
    }

    [JsonIgnore]
    public bool HasThumbnail => _thumbnailBitmap != null;

    [JsonIgnore]
    public IBrush PlatformBrush => PlatformPalette.GetBrush(Platform);

    public string Title
    {
        get => _title;
        set { if (_title != value) { _title = value; OnPropertyChanged(); } }
    }

    public DownloadStatus Status
    {
        get => _status;
        set
        {
            if (_status != value)
            {
                _status = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsPending));
                OnPropertyChanged(nameof(IsRunning));
                OnPropertyChanged(nameof(CanStartSingle));
                OnPropertyChanged(nameof(CanCancel));
                OnPropertyChanged(nameof(CanRetry));
                OnPropertyChanged(nameof(IsCompleted));
                OnPropertyChanged(nameof(ShowProgressBar));
                OnPropertyChanged(nameof(ProgressLabel));
            }
        }
    }

    public double Progress
    {
        get => _progress;
        set
        {
            if (Math.Abs(_progress - value) > 0.05)
            {
                _progress = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ProgressLabel));
            }
        }
    }

    public string SpeedText
    {
        get => _speedText;
        set
        {
            if (_speedText != value)
            {
                _speedText = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ProgressLabel));
            }
        }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set
        {
            if (_errorMessage != value)
            {
                _errorMessage = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public string? OutputFilePath
    {
        get => _outputFilePath;
        set
        {
            if (_outputFilePath != value)
            {
                _outputFilePath = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasOutputFile));
            }
        }
    }

    [JsonIgnore] public bool IsPending => Status == DownloadStatus.Pending;
    [JsonIgnore] public bool IsRunning => Status is DownloadStatus.Queued or DownloadStatus.Downloading or DownloadStatus.Processing;
    [JsonIgnore] public bool CanStartSingle => Status == DownloadStatus.Pending;
    [JsonIgnore] public bool CanCancel => Status is DownloadStatus.Queued or DownloadStatus.Downloading or DownloadStatus.Processing;
    [JsonIgnore] public bool CanRetry => Status is DownloadStatus.Failed or DownloadStatus.Cancelled;
    [JsonIgnore] public bool IsCompleted => Status == DownloadStatus.Completed;
    [JsonIgnore] public bool ShowProgressBar => Status is DownloadStatus.Downloading or DownloadStatus.Processing;
    [JsonIgnore] public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    [JsonIgnore] public bool HasOutputFile => !_isFileDeleted && !string.IsNullOrWhiteSpace(OutputFilePath) && File.Exists(OutputFilePath);

    [JsonIgnore]
    public string MetaSuffix => $"· {QualityPreset} · {(Mode == "audio" ? (_isEnglish ? "Audio" : "Аудио") : (_isEnglish ? "Video" : "Видео"))}";

    [JsonIgnore]
    public string FileDeletedBadgeText => _isEnglish ? "Deleted from PC" : "Файл удалён";

    [JsonIgnore]
    public string ProgressLabel => Status switch
    {
        DownloadStatus.Pending => _isEnglish ? "Ready" : "Ожидает",
        DownloadStatus.Queued => _isEnglish ? "Queued" : "В очереди",
        DownloadStatus.Processing => _isEnglish ? "Merging · 99%" : "Обработка · 99%",
        DownloadStatus.Downloading => string.IsNullOrWhiteSpace(SpeedText) ? $"{Progress:0}%" : $"{SpeedText} · {Progress:0}%",
        DownloadStatus.Completed => _isEnglish ? "Done" : "Готово",
        DownloadStatus.Cancelled => _isEnglish ? "Cancelled" : "Отменено",
        DownloadStatus.Failed => _isEnglish ? "Failed" : "Ошибка",
        _ => string.Empty
    };

    public void SetLanguage(bool isEnglish)
    {
        if (_isEnglish != isEnglish)
        {
            _isEnglish = isEnglish;
            OnPropertyChanged(nameof(ProgressLabel));
            OnPropertyChanged(nameof(MetaSuffix));
            OnPropertyChanged(nameof(FileDeletedBadgeText));
        }
    }

    [JsonIgnore]
    internal CancellationTokenSource? Cts { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
