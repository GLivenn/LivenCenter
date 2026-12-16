using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using LivenCenter.Module.MediaConverter.Models;
using LivenCenter.Module.MediaConverter.Services;
using LivenCenter.SDK;

namespace LivenCenter.Module.MediaConverter.ViewModels;

public sealed class QualityOption : INotifyPropertyChanged
{
    private string _label;
    public ConversionQuality Quality { get; }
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

    public QualityOption(ConversionQuality quality, string label)
    {
        Quality = quality;
        _label = label;
    }

    public override string ToString() => Label;
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class ConversionItemViewModel : INotifyPropertyChanged, IDisposable
{
    private TargetFormatOption _selectedTarget;
    private ConversionStatus _status = ConversionStatus.Pending;
    private double _progressPercent;
    private bool _isIndeterminate;
    private string _stageDetailRu = string.Empty;
    private string _stageDetailEn = string.Empty;
    private string _errorMessage = string.Empty;
    private string _outputPath = string.Empty;
    private long _outputSizeBytes;
    private bool _isEnglish;
    private Bitmap? _thumbnail;

    public string InputPath { get; }
    public string FileName { get; }
    public string SourceExtBadge { get; }
    public MediaKind InputKind { get; }
    public long InputSizeBytes { get; }

    public ObservableCollection<TargetFormatOption> AvailableTargets { get; } = new();

    public Bitmap? Thumbnail => _thumbnail;
    public bool HasThumbnail => _thumbnail != null;
    public bool IsVideoIcon => !HasThumbnail && InputKind == MediaKind.Video;
    public bool IsAudioIcon => !HasThumbnail && InputKind == MediaKind.Audio;
    public bool IsImageIcon => !HasThumbnail && InputKind == MediaKind.Image;

    public IBrush KindAccentBrush { get; }
    public IBrush KindTintBrush { get; }

    public TargetFormatOption SelectedTarget
    {
        get => _selectedTarget;
        set
        {
            if (value != null && !ReferenceEquals(_selectedTarget, value))
            {
                _selectedTarget = value;
                OnPropertyChanged();
                // Changing target on a completed/failed item makes it ready to convert again
                if (_status is ConversionStatus.Completed or ConversionStatus.Failed or ConversionStatus.Cancelled)
                {
                    Status = ConversionStatus.Pending;
                    ErrorMessage = string.Empty;
                    OutputPath = string.Empty;
                    OutputSizeBytes = 0;
                    StatusChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }
    }

    public ConversionStatus Status
    {
        get => _status;
        set
        {
            if (_status != value)
            {
                _status = value;
                NotifyStatusProps();
                StatusChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public double ProgressPercent
    {
        get => _progressPercent;
        private set { if (Math.Abs(_progressPercent - value) > 0.05) { _progressPercent = value; OnPropertyChanged(); } }
    }

    public bool IsIndeterminate
    {
        get => _isIndeterminate;
        private set { if (_isIndeterminate != value) { _isIndeterminate = value; OnPropertyChanged(); } }
    }

    public string StageDetailText => _isEnglish ? _stageDetailEn : _stageDetailRu;

    public string ErrorMessage
    {
        get => _errorMessage;
        set
        {
            var clean = value ?? string.Empty;
            if (_errorMessage != clean)
            {
                _errorMessage = clean;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public string OutputPath
    {
        get => _outputPath;
        set
        {
            if (_outputPath != value)
            {
                _outputPath = value ?? string.Empty;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasOutputFile));
                OnPropertyChanged(nameof(OutputFileName));
            }
        }
    }

    public long OutputSizeBytes
    {
        get => _outputSizeBytes;
        set
        {
            if (_outputSizeBytes != value)
            {
                _outputSizeBytes = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SizeMetaText));
            }
        }
    }

    public string OutputFileName => string.IsNullOrWhiteSpace(_outputPath) ? string.Empty : Path.GetFileName(_outputPath);
    public bool HasOutputFile => !string.IsNullOrWhiteSpace(_outputPath) && _status == ConversionStatus.Completed;
    public bool HasError => !string.IsNullOrWhiteSpace(_errorMessage);
    public bool IsBusy => _status is ConversionStatus.Queued or ConversionStatus.Converting;
    public bool IsCompleted => _status == ConversionStatus.Completed;
    public bool IsFailed => _status == ConversionStatus.Failed;
    public bool CanEditFormat => !IsBusy;
    public bool CanConvertSingle => _status is ConversionStatus.Pending or ConversionStatus.Cancelled;
    public bool ShowProgressSection => IsBusy;

    public string SizeMetaText
    {
        get
        {
            var src = FormatBytes(InputSizeBytes, _isEnglish);
            if (_status == ConversionStatus.Completed && OutputSizeBytes > 0)
                return $"{src} → {FormatBytes(OutputSizeBytes, _isEnglish)} · {OutputFileName}";
            return src;
        }
    }

    public string DoneBadgeText => _isEnglish ? "Done" : "Готово";
    public string OpenFolderTooltip => _isEnglish ? "Show in Explorer" : "Показать в папке";
    public string ConvertOneTooltip => _isEnglish ? "Convert this file" : "Конвертировать файл";
    public string RetryLabel => _isEnglish ? "Retry" : "Повторить";

    public event EventHandler? StatusChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public ConversionItemViewModel(string inputPath, MediaKind kind, bool isEnglish, bool loadThumbnail = true)
    {
        InputPath = inputPath;
        FileName = Path.GetFileName(inputPath);
        SourceExtBadge = Path.GetExtension(inputPath).TrimStart('.').ToUpperInvariant();
        InputKind = kind;
        _isEnglish = isEnglish;

        try { InputSizeBytes = File.Exists(inputPath) ? new FileInfo(inputPath).Length : 0; }
        catch { InputSizeBytes = 0; }

        var accentHex = kind switch
        {
            MediaKind.Image => "#10B981",
            MediaKind.Audio => "#A855F7",
            _ => "#3B82F6"
        };
        var accent = Color.Parse(accentHex);
        KindAccentBrush = new SolidColorBrush(accent);
        KindTintBrush = new SolidColorBrush(Color.FromArgb(30, accent.R, accent.G, accent.B));

        foreach (var t in FormatCatalog.GetTargetsFor(kind))
            AvailableTargets.Add(t);
        _selectedTarget = FormatCatalog.GetSmartDefaultTarget(inputPath, kind);

        if (loadThumbnail && kind == MediaKind.Image && FormatCatalog.IsImageThumbnailSupported(inputPath))
            TryLoadThumbnail(inputPath);
    }

    public void ApplyProgress(ConversionProgressInfo info)
    {
        ProgressPercent = info.Percent;
        IsIndeterminate = info.IsIndeterminate;
        _stageDetailRu = info.DetailRu;
        _stageDetailEn = info.DetailEn;
        OnPropertyChanged(nameof(StageDetailText));
    }

    public void MarkQueued()
    {
        ErrorMessage = string.Empty;
        ProgressPercent = 0;
        IsIndeterminate = true;
        _stageDetailRu = "В очереди...";
        _stageDetailEn = "Queued...";
        Status = ConversionStatus.Queued;
        OnPropertyChanged(nameof(StageDetailText));
    }

    public void MarkCompleted(string outputPath)
    {
        OutputPath = outputPath;
        try { OutputSizeBytes = File.Exists(outputPath) ? new FileInfo(outputPath).Length : 0; } catch { }
        ProgressPercent = 100;
        IsIndeterminate = false;
        ErrorMessage = string.Empty;
        Status = ConversionStatus.Completed;
        OnPropertyChanged(nameof(SizeMetaText));
    }

    public void MarkFailed(string error)
    {
        ProgressPercent = 0;
        IsIndeterminate = false;
        ErrorMessage = error;
        Status = ConversionStatus.Failed;
    }

    public void SetLanguage(bool isEnglish)
    {
        if (_isEnglish != isEnglish)
        {
            _isEnglish = isEnglish;
            OnPropertyChanged(nameof(StageDetailText));
            OnPropertyChanged(nameof(SizeMetaText));
            OnPropertyChanged(nameof(DoneBadgeText));
            OnPropertyChanged(nameof(OpenFolderTooltip));
            OnPropertyChanged(nameof(ConvertOneTooltip));
            OnPropertyChanged(nameof(RetryLabel));
        }
    }

    private void TryLoadThumbnail(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            _thumbnail = Bitmap.DecodeToWidth(fs, 96);
        }
        catch
        {
            _thumbnail = null;
        }
    }

    private void NotifyStatusProps()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsCompleted));
        OnPropertyChanged(nameof(IsFailed));
        OnPropertyChanged(nameof(CanEditFormat));
        OnPropertyChanged(nameof(CanConvertSingle));
        OnPropertyChanged(nameof(ShowProgressSection));
        OnPropertyChanged(nameof(HasOutputFile));
        OnPropertyChanged(nameof(SizeMetaText));
    }

    public static string FormatBytes(long bytes, bool isEnglish)
    {
        if (bytes <= 0) return isEnglish ? "0 B" : "0 Б";
        string[] units = isEnglish ? ["B", "KB", "MB", "GB"] : ["Б", "КБ", "МБ", "ГБ"];
        double val = bytes;
        var idx = 0;
        while (val >= 1024 && idx < units.Length - 1)
        {
            val /= 1024;
            idx++;
        }
        return idx >= 2
            ? string.Format(CultureInfo.InvariantCulture, "{0:0.#} {1}", val, units[idx])
            : string.Format(CultureInfo.InvariantCulture, "{0:0} {1}", val, units[idx]);
    }

    public void Dispose()
    {
        try { _thumbnail?.Dispose(); } catch { }
        _thumbnail = null;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class MediaConverterViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IHostContext _host;
    private readonly ConverterConfigStore _configStore;
    private readonly FfmpegEngineLocator _locator;
    private readonly MediaConversionEngine _engine;
    private CancellationTokenSource? _batchCts;

    private QualityOption _selectedQuality;
    private bool _isConverting;
    private bool _isDownloadingFfmpeg;
    private double _ffmpegDownloadPercent;
    private bool _ffmpegDownloadIndeterminate;
    private string _ffmpegDownloadStatus = string.Empty;
    private string _statusBanner = string.Empty;
    private bool _isFfmpegReady;
    private string _ffmpegSourceTag = "missing";

    public ObservableCollection<ConversionItemViewModel> Items { get; } = new();
    public ObservableCollection<QualityOption> QualityOptions { get; } = new();

    private bool IsEn => string.Equals(_host.CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);

    // Header & Actions
    public string TitleText => "MediaConverter";
    public string SettingsTooltip => IsEn ? "MediaConverter Settings" : "Настройки MediaConverter";
    public string AddFilesLabel => IsEn ? "Add files" : "Добавить файлы";
    public string DropHintTitle => IsEn ? "Drop photos, videos, or audio here" : "Перетащите фото, видео или аудио сюда";
    public string DropHintSubtitle => IsEn
        ? "MP4 → MP3, JPEG → PNG, WebP, GIF, WAV, FLAC, MKV, ICO and more — 100% locally"
        : "MP4 → MP3, JPEG → PNG, WebP, GIF, WAV, FLAC, MKV, ICO и другие — локально без лимитов";
    public string DropCompactHint => IsEn ? "Drop more files here or click Add" : "Перетащите ещё файлы или нажмите «Добавить»";
    public string ClearDoneLabel => IsEn ? "Clear done" : "Очистить готовые";
    public string ClearAllLabel => IsEn ? "Clear all" : "Очистить всё";
    public string StopLabel => IsEn ? "Stop" : "Остановить";

    public int PendingCount => Items.Count(i => i.Status is ConversionStatus.Pending or ConversionStatus.Failed or ConversionStatus.Cancelled);
    public bool HasItems => Items.Count > 0;
    public bool IsQueueEmpty => Items.Count == 0;
    public bool HasCompletedItems => Items.Any(i => i.IsCompleted);
    public bool CanConvertAll => !IsConverting && !IsDownloadingFfmpeg && PendingCount > 0;

    public string QueueCountText => IsEn ? $"Files: {Items.Count}" : $"Файлов: {Items.Count}";
    public string ConvertAllButtonLabel => PendingCount > 0
        ? (IsEn ? $"Convert ({PendingCount})" : $"Конвертировать ({PendingCount})")
        : (IsEn ? "Convert" : "Конвертировать");

    public QualityOption SelectedQuality
    {
        get => _selectedQuality;
        set
        {
            if (value != null && !ReferenceEquals(_selectedQuality, value))
            {
                _selectedQuality = value;
                _configStore.Config.DefaultQuality = value.Quality;
                _configStore.Save();
                OnPropertyChanged();
            }
        }
    }

    public bool IsConverting
    {
        get => _isConverting;
        private set
        {
            if (_isConverting != value)
            {
                _isConverting = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanConvertAll));
            }
        }
    }

    // FFmpeg Engine status (inline banner shown ONLY if missing, or inside Settings!)
    public bool IsFfmpegReady
    {
        get => _isFfmpegReady;
        private set
        {
            if (_isFfmpegReady != value)
            {
                _isFfmpegReady = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(NeedsFfmpegBanner));
                OnPropertyChanged(nameof(FfmpegStatusDisplay));
            }
        }
    }

    public bool NeedsFfmpegBanner => !IsFfmpegReady || IsDownloadingFfmpeg;

    public bool IsDownloadingFfmpeg
    {
        get => _isDownloadingFfmpeg;
        private set
        {
            if (_isDownloadingFfmpeg != value)
            {
                _isDownloadingFfmpeg = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(NeedsFfmpegBanner));
                OnPropertyChanged(nameof(CanConvertAll));
                OnPropertyChanged(nameof(CanDownloadFfmpeg));
            }
        }
    }

    public bool CanDownloadFfmpeg => !IsDownloadingFfmpeg && !IsConverting;
    public double FfmpegDownloadPercent
    {
        get => _ffmpegDownloadPercent;
        private set { if (Math.Abs(_ffmpegDownloadPercent - value) > 0.05) { _ffmpegDownloadPercent = value; OnPropertyChanged(); } }
    }
    public bool FfmpegDownloadIndeterminate
    {
        get => _ffmpegDownloadIndeterminate;
        private set { if (_ffmpegDownloadIndeterminate != value) { _ffmpegDownloadIndeterminate = value; OnPropertyChanged(); } }
    }
    public string FfmpegDownloadStatus
    {
        get => _ffmpegDownloadStatus;
        private set { if (_ffmpegDownloadStatus != value) { _ffmpegDownloadStatus = value; OnPropertyChanged(); } }
    }

    public string FfmpegBannerText => IsEn
        ? "FFmpeg engine is required for local conversion (~130 MB, verified via SHA-256)."
        : "Для локальной конвертации нужен движок FFmpeg (~130 МБ, проверка SHA-256).";
    public string InstallFfmpegLabel => IsEn ? "Download FFmpeg" : "Скачать FFmpeg";

    public string FfmpegStatusDisplay => _ffmpegSourceTag switch
    {
        "local" => IsEn ? "Ready (local binary)" : "Установлен (локально)",
        "SMDownloader" => IsEn ? "Ready (shared from SMDownloader)" : "Готов (общий с SMDownloader)",
        "PATH" => IsEn ? "Ready (system PATH)" : "Готов (системный PATH)",
        _ => IsEn ? "Not installed" : "Не установлен"
    };

    // Settings Modal properties
    public string OutputSectionLabel => IsEn ? "Output Folder" : "Папка сохранения";
    public string SaveNextToSourceLabel => IsEn ? "Save next to source file" : "Сохранять рядом с исходным файлом";
    public string CustomFolderDisplay => string.IsNullOrWhiteSpace(_configStore.Config.CustomOutputDirectory)
        ? (IsEn ? "Not selected" : "Не выбрана")
        : _configStore.Config.CustomOutputDirectory;
    public string ChooseFolderLabel => IsEn ? "Choose..." : "Выбрать...";
    public string BehaviorSectionLabel => IsEn ? "File Handling" : "Обработка файлов";
    public string OverwriteExistingLabel => IsEn ? "Overwrite existing output files" : "Перезаписывать существующие файлы";
    public string OverwriteHint => IsEn
        ? "When disabled, automatically appends _1, _2 to prevent accidental overwrites"
        : "Когда выключено, автоматически добавляет _1, _2, чтобы не затереть существующие файлы";
    public string EngineSectionLabel => IsEn ? "FFmpeg Engine" : "Движок FFmpeg";
    public string UseGlobalProxyLabel => IsEn ? "Use LivenCenter global proxy when downloading FFmpeg" : "Использовать глобальный прокси LivenCenter для загрузки FFmpeg";

    public bool SaveNextToSource
    {
        get => _configStore.Config.SaveNextToSource;
        set
        {
            if (_configStore.Config.SaveNextToSource != value)
            {
                _configStore.Config.SaveNextToSource = value;
                _configStore.Save();
                OnPropertyChanged();
                OnPropertyChanged(nameof(ShowCustomFolderPicker));
            }
        }
    }

    public bool ShowCustomFolderPicker => !SaveNextToSource;

    public bool OverwriteExisting
    {
        get => _configStore.Config.OverwriteExisting;
        set
        {
            if (_configStore.Config.OverwriteExisting != value)
            {
                _configStore.Config.OverwriteExisting = value;
                _configStore.Save();
                OnPropertyChanged();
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
                _configStore.Save();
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
                _statusBanner = value ?? string.Empty;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasStatusBanner));
            }
        }
    }
    public bool HasStatusBanner => !string.IsNullOrWhiteSpace(_statusBanner);

    public ICommand OpenSettingsModalCommand { get; }
    public ICommand ConvertAllCommand { get; }
    public ICommand ConvertSingleCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand RemoveItemCommand { get; }
    public ICommand ClearDoneCommand { get; }
    public ICommand ClearAllCommand { get; }
    public ICommand OpenOutputFolderCommand { get; }
    public ICommand DownloadFfmpegCommand { get; }

    public MediaConverterViewModel(IHostContext host)
    {
        _host = host;
        _configStore = new ConverterConfigStore(host.ModuleDirectory);
        _locator = new FfmpegEngineLocator(host);
        _engine = new MediaConversionEngine(host, _locator);

        QualityOptions.Add(new QualityOption(ConversionQuality.High, IsEn ? "High quality" : "Высокое"));
        QualityOptions.Add(new QualityOption(ConversionQuality.Balanced, IsEn ? "Balanced" : "Сбалансированное"));
        QualityOptions.Add(new QualityOption(ConversionQuality.Compact, IsEn ? "Compact" : "Компактное"));
        _selectedQuality = QualityOptions.FirstOrDefault(q => q.Quality == _configStore.Config.DefaultQuality) ?? QualityOptions[0];

        RefreshFfmpegStatus();

        OpenSettingsModalCommand = new SimpleCommand(_ => _host.RequestOpenModuleSettings());
        ConvertAllCommand = new SimpleCommand(_ => _ = ConvertPendingAsync());
        ConvertSingleCommand = new SimpleCommand(p => { if (p is ConversionItemViewModel item && !IsConverting) _ = ConvertSingleAsync(item); });
        StopCommand = new SimpleCommand(_ => CancelActive());
        RemoveItemCommand = new SimpleCommand(p => { if (p is ConversionItemViewModel item && !item.IsBusy) RemoveItem(item); });
        ClearDoneCommand = new SimpleCommand(_ => ClearDone());
        ClearAllCommand = new SimpleCommand(_ => ClearAll());
        OpenOutputFolderCommand = new SimpleCommand(p => { if (p is ConversionItemViewModel item) RevealInExplorer(item.OutputPath); });
        DownloadFfmpegCommand = new SimpleCommand(_ => _ = DownloadFfmpegAsync());

        _host.LanguageChanged += (_, _) => Dispatcher.UIThread.Post(RefreshLocalization);
    }

    public void RefreshFfmpegStatus()
    {
        var (path, tag) = _locator.ResolveFfmpeg();
        _ffmpegSourceTag = tag;
        IsFfmpegReady = !string.IsNullOrEmpty(path);
        OnPropertyChanged(nameof(FfmpegStatusDisplay));
    }

    public void SetCustomOutputDirectory(string dir)
    {
        _configStore.Config.CustomOutputDirectory = dir?.Trim() ?? string.Empty;
        _configStore.Config.SaveNextToSource = string.IsNullOrWhiteSpace(_configStore.Config.CustomOutputDirectory);
        _configStore.Save();
        OnPropertyChanged(nameof(CustomFolderDisplay));
        OnPropertyChanged(nameof(SaveNextToSource));
        OnPropertyChanged(nameof(ShowCustomFolderPicker));
    }

    public int AddFiles(IEnumerable<string> paths, bool loadThumbnails = true)
    {
        StatusBanner = string.Empty;
        var added = 0;
        var skippedUnsupported = 0;
        var existingPaths = Items.Select(i => i.InputPath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw) || !File.Exists(raw))
                continue;

            var full = Path.GetFullPath(raw);
            if (existingPaths.Contains(full))
                continue;

            var kind = FormatCatalog.DetectKind(full);
            if (kind == MediaKind.Unknown)
            {
                skippedUnsupported++;
                continue;
            }

            var vm = new ConversionItemViewModel(full, kind, IsEn, loadThumbnails);
            vm.StatusChanged += (_, _) => NotifyQueueCounts();
            Items.Add(vm);
            existingPaths.Add(full);
            added++;
        }

        if (skippedUnsupported > 0)
        {
            StatusBanner = IsEn
                ? $"Skipped {skippedUnsupported} unsupported file(s)."
                : $"Пропущено неподдерживаемых файлов: {skippedUnsupported}.";
        }

        NotifyQueueCounts();
        return added;
    }

    public async Task<string?> CheckAndUpdateEnginesSmartAsync(IProgress<string>? status = null, CancellationToken ct = default)
    {
        if (IsDownloadingFfmpeg || IsConverting)
            return null;

        var updated = await _locator.CheckAndUpdateFfmpegSmartAsync(_configStore.Config.UseGlobalProxy, IsEn, status, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(updated))
            Dispatcher.UIThread.Post(RefreshFfmpegStatus);
        return updated;
    }

    private async Task DownloadFfmpegAsync()
    {
        if (IsDownloadingFfmpeg || IsConverting) return;
        StatusBanner = string.Empty;
        IsDownloadingFfmpeg = true;
        FfmpegDownloadPercent = 0;
        FfmpegDownloadIndeterminate = true;
        _batchCts = new CancellationTokenSource();

        try
        {
            var progress = new Progress<ConversionProgressInfo>(info => Dispatcher.UIThread.Post(() =>
            {
                FfmpegDownloadPercent = info.Percent;
                FfmpegDownloadIndeterminate = info.IsIndeterminate;
                FfmpegDownloadStatus = IsEn ? info.DetailEn : info.DetailRu;
            }));

            await _locator.EnsureFfmpegInstalledAsync(_configStore.Config.UseGlobalProxy, progress, _batchCts.Token).ConfigureAwait(false);
            Dispatcher.UIThread.Post(RefreshFfmpegStatus);
        }
        catch (OperationCanceledException)
        {
            Dispatcher.UIThread.Post(() => StatusBanner = IsEn ? "FFmpeg download cancelled." : "Загрузка FFmpeg отменена.");
        }
        catch (Exception ex)
        {
            _host.LogError("MediaConverter", "FFmpeg download failed", ex);
            Dispatcher.UIThread.Post(() => StatusBanner = ex.Message);
        }
        finally
        {
            Dispatcher.UIThread.Post(() =>
            {
                IsDownloadingFfmpeg = false;
                RefreshFfmpegStatus();
            });
            _batchCts?.Dispose();
            _batchCts = null;
        }
    }

    private async Task ConvertPendingAsync()
    {
        var targets = Items.Where(i => i.Status is ConversionStatus.Pending or ConversionStatus.Failed or ConversionStatus.Cancelled).ToList();
        if (targets.Count == 0 || IsConverting) return;

        await RunConversionsAsync(targets);
    }

    private async Task ConvertSingleAsync(ConversionItemViewModel item)
    {
        if (IsConverting) return;
        await RunConversionsAsync([item]);
    }

    private async Task RunConversionsAsync(List<ConversionItemViewModel> targets)
    {
        StatusBanner = string.Empty;
        IsConverting = true;
        _batchCts = new CancellationTokenSource();
        var ct = _batchCts.Token;

        foreach (var t in targets)
            t.MarkQueued();

        try
        {
            var quality = _selectedQuality.Quality;
            foreach (var item in targets)
            {
                if (ct.IsCancellationRequested)
                {
                    item.Status = ConversionStatus.Cancelled;
                    continue;
                }

                item.Status = ConversionStatus.Converting;
                var chosenTarget = item.SelectedTarget;

                try
                {
                    var progress = new Progress<ConversionProgressInfo>(info =>
                        Dispatcher.UIThread.Post(() => item.ApplyProgress(info)));

                    var outputPath = await _engine.ConvertFileAsync(
                        item.InputPath, item.InputKind, chosenTarget, quality, _configStore.Config, progress, ct).ConfigureAwait(false);

                    Dispatcher.UIThread.Post(() =>
                    {
                        item.MarkCompleted(outputPath);
                        RefreshFfmpegStatus();
                    });
                }
                catch (OperationCanceledException)
                {
                    Dispatcher.UIThread.Post(() => item.Status = ConversionStatus.Cancelled);
                }
                catch (Exception ex)
                {
                    _host.LogError("MediaConverter", $"Conversion failed for {item.FileName}", ex);
                    Dispatcher.UIThread.Post(() => item.MarkFailed(ex.Message));
                }
            }
        }
        finally
        {
            IsConverting = false;
            _batchCts?.Dispose();
            _batchCts = null;
            NotifyQueueCounts();
        }
    }

    private void RemoveItem(ConversionItemViewModel item)
    {
        Items.Remove(item);
        item.Dispose();
        NotifyQueueCounts();
    }

    private void ClearDone()
    {
        var done = Items.Where(i => i.IsCompleted).ToList();
        foreach (var d in done)
        {
            Items.Remove(d);
            d.Dispose();
        }
        NotifyQueueCounts();
    }

    private void ClearAll()
    {
        var removable = Items.Where(i => !i.IsBusy).ToList();
        foreach (var r in removable)
        {
            Items.Remove(r);
            r.Dispose();
        }
        StatusBanner = string.Empty;
        NotifyQueueCounts();
    }

    private static void RevealInExplorer(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        try
        {
            if (File.Exists(filePath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"") { UseShellExecute = true });
            }
            else
            {
                var dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                    Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
            }
        }
        catch { }
    }

    private void CancelActive()
    {
        try { _batchCts?.Cancel(); } catch { }
    }

    private void NotifyQueueCounts()
    {
        OnPropertyChanged(nameof(PendingCount));
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(IsQueueEmpty));
        OnPropertyChanged(nameof(HasCompletedItems));
        OnPropertyChanged(nameof(CanConvertAll));
        OnPropertyChanged(nameof(QueueCountText));
        OnPropertyChanged(nameof(ConvertAllButtonLabel));
    }

    private void RefreshLocalization()
    {
        foreach (var item in Items)
            item.SetLanguage(IsEn);

        foreach (var q in QualityOptions)
        {
            q.Label = q.Quality switch
            {
                ConversionQuality.Balanced => IsEn ? "Balanced" : "Сбалансированное",
                ConversionQuality.Compact => IsEn ? "Compact" : "Компактное",
                _ => IsEn ? "High quality" : "Высокое"
            };
        }
        OnPropertyChanged(string.Empty);
    }

    public void Dispose()
    {
        CancelActive();
        foreach (var item in Items)
            item.Dispose();
        Items.Clear();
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
