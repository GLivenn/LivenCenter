using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Threading;
using LivenCenter.Module.AppHub.Models;
using LivenCenter.Module.AppHub.Services;
using LivenCenter.SDK;

namespace LivenCenter.Module.AppHub.ViewModels;

public sealed class UninstallSortOption : INotifyPropertyChanged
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

    public UninstallSortOption(string key, string label)
    {
        Key = key;
        _label = label;
    }

    public override string ToString() => Label;
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class InstalledAppItemViewModel : INotifyPropertyChanged
{
    private IImage? _cachedIcon;
    private bool _isEnglish;

    public InstalledAppRecord Record { get; }
    public string KeyId => Record.KeyId;
    public string DisplayName => Record.DisplayName;
    public string Publisher => Record.Publisher;
    public string VersionText => string.IsNullOrWhiteSpace(Record.DisplayVersion) ? string.Empty : $"v{Record.DisplayVersion.TrimStart('v', 'V')}";
    public bool HasVersion => !string.IsNullOrWhiteSpace(Record.DisplayVersion);
    public string InstallLocation => Record.InstallLocation;
    public bool HasInstallLocation => !string.IsNullOrWhiteSpace(Record.InstallLocation);
    public long EstimatedSizeKb => Record.EstimatedSizeKb;
    public string InstallDateRaw => Record.InstallDateRaw;

    public IImage AppIcon => _cachedIcon ??= AppLogoProvider.GetInstalledAppIcon(
        Record.DisplayName, Record.DisplayIcon, Record.InstallLocation);

    public string SizeText => Record.EstimatedSizeKb > 0
        ? FormatBytes(Record.EstimatedSizeKb * 1024L, _isEnglish)
        : string.Empty;

    public string MetaLine
    {
        get
        {
            var parts = new List<string>(2);
            if (!string.IsNullOrWhiteSpace(Record.Publisher))
                parts.Add(Record.Publisher);
            if (!string.IsNullOrWhiteSpace(SizeText))
                parts.Add(SizeText);
            return string.Join(" · ", parts);
        }
    }

    public bool HasMetaLine => !string.IsNullOrWhiteSpace(MetaLine);
    public string UninstallButtonLabel => _isEnglish ? "Uninstall" : "Удалить";

    public InstalledAppItemViewModel(InstalledAppRecord record, bool isEnglish)
    {
        Record = record;
        _isEnglish = isEnglish;
    }

    public void SetLanguage(bool isEnglish)
    {
        if (_isEnglish != isEnglish)
        {
            _isEnglish = isEnglish;
            OnPropertyChanged(nameof(SizeText));
            OnPropertyChanged(nameof(MetaLine));
            OnPropertyChanged(nameof(UninstallButtonLabel));
        }
    }

    public static string FormatBytes(long bytes, bool isEnglish)
    {
        if (bytes <= 0) return isEnglish ? "0 B" : "0 Б";
        string[] units = isEnglish
            ? ["B", "KB", "MB", "GB"]
            : ["Б", "КБ", "МБ", "ГБ"];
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

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class LeftoverItemViewModel : INotifyPropertyChanged
{
    private bool _isChecked;
    private bool _isEnglish;

    public LeftoverCandidate Candidate { get; }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked != value)
            {
                _isChecked = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public string KindBadgeText => Candidate.Kind switch
    {
        LeftoverKind.Directory => _isEnglish ? "Folder" : "Папка",
        LeftoverKind.File => _isEnglish ? "File" : "Файл",
        LeftoverKind.RegistryKey => _isEnglish ? "Registry" : "Реестр",
        LeftoverKind.RegistryValue => _isEnglish ? "Autostart" : "Автозагрузка",
        _ => string.Empty
    };

    public string DisplayTarget => Candidate.Kind == LeftoverKind.RegistryValue && !string.IsNullOrWhiteSpace(Candidate.RegistryValueName)
        ? $"{Candidate.TargetPath} → {Candidate.RegistryValueName}"
        : Candidate.TargetPath;

    public string ReasonText => _isEnglish ? Candidate.ReasonEn : Candidate.ReasonRu;
    public bool HasSize => Candidate.SizeBytes > 0;
    public string SizeText => HasSize ? InstalledAppItemViewModel.FormatBytes(Candidate.SizeBytes, _isEnglish) : string.Empty;

    public LeftoverItemViewModel(LeftoverCandidate candidate, bool isEnglish)
    {
        Candidate = candidate;
        _isChecked = candidate.RecommendedChecked;
        _isEnglish = isEnglish;
    }

    public event EventHandler? CheckedChanged;
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class UninstallerViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IHostContext _host;
    private readonly AppUninstallerEngine _engine;
    private readonly List<InstalledAppItemViewModel> _allInstalled = new();
    private readonly List<LeftoverCandidate> _lastAccessDenied = new();
    private CancellationTokenSource? _opCts;

    private bool _hasLoadedOnce;
    private bool _isLoading;
    private string _searchQuery = string.Empty;
    private UninstallSortOption _selectedSortOption;

    private InstalledAppItemViewModel? _activeApp;
    private UninstallModalStage _modalStage = UninstallModalStage.Hidden;
    private bool _isDeepMode;
    private string _busyStatusText = string.Empty;
    private string _completedTitle = string.Empty;
    private string _completedDetails = string.Empty;
    private string _errorMessage = string.Empty;

    public ObservableCollection<InstalledAppItemViewModel> VisibleInstalledApps { get; } = new();
    public ObservableCollection<UninstallSortOption> SortOptions { get; } = new();
    public ObservableCollection<LeftoverItemViewModel> FoundLeftovers { get; } = new();

    private bool IsEn => string.Equals(_host.CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);

    public string SearchWatermark => IsEn ? "Search installed programs..." : "Поиск установленных программ...";
    public string RefreshTooltip => IsEn ? "Refresh list" : "Обновить список";
    public string LoadingText => IsEn ? "Scanning installed programs..." : "Сканирование установленных программ...";
    public string EmptyListText => IsEn ? "No installed programs found" : "Программы не найдены";

    public string CountSummaryText => IsEn
        ? $"Installed programs: {VisibleInstalledApps.Count}"
        : $"Установлено программ: {VisibleInstalledApps.Count}";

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
                RebuildVisibleList();
            }
        }
    }
    public bool HasSearchQuery => !string.IsNullOrWhiteSpace(_searchQuery);

    public UninstallSortOption SelectedSortOption
    {
        get => _selectedSortOption;
        set
        {
            if (value != null && !ReferenceEquals(_selectedSortOption, value))
            {
                _selectedSortOption = value;
                OnPropertyChanged();
                RebuildVisibleList();
            }
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (_isLoading != value)
            {
                _isLoading = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ShowEmptyList));
            }
        }
    }

    public bool ShowEmptyList => !IsLoading && VisibleInstalledApps.Count == 0;

    // Modal state & localization
    public InstalledAppItemViewModel? ActiveApp
    {
        get => _activeApp;
        private set
        {
            if (!ReferenceEquals(_activeApp, value))
            {
                _activeApp = value;
                OnPropertyChanged();
            }
        }
    }

    public UninstallModalStage ModalStage
    {
        get => _modalStage;
        private set
        {
            if (_modalStage != value)
            {
                _modalStage = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsModalOpen));
                OnPropertyChanged(nameof(IsStageChooseMode));
                OnPropertyChanged(nameof(IsStageBusy));
                OnPropertyChanged(nameof(CanSkipWaitToScan));
                OnPropertyChanged(nameof(IsStageReviewLeftovers));
                OnPropertyChanged(nameof(IsStageCompleted));
            }
        }
    }

    public bool IsModalOpen => _modalStage != UninstallModalStage.Hidden;
    public bool IsStageChooseMode => _modalStage == UninstallModalStage.ChooseMode;
    public bool IsStageBusy => _modalStage is UninstallModalStage.RunningUninstaller or UninstallModalStage.ScanningLeftovers or UninstallModalStage.DeletingLeftovers;
    public bool CanSkipWaitToScan => _modalStage == UninstallModalStage.RunningUninstaller && _isDeepMode;
    public bool IsStageReviewLeftovers => _modalStage == UninstallModalStage.ReviewLeftovers;
    public bool IsStageCompleted => _modalStage == UninstallModalStage.Completed;

    public string BusyStatusText
    {
        get => _busyStatusText;
        private set { if (_busyStatusText != value) { _busyStatusText = value; OnPropertyChanged(); } }
    }

    public string CompletedTitle
    {
        get => _completedTitle;
        private set { if (_completedTitle != value) { _completedTitle = value; OnPropertyChanged(); } }
    }

    public string CompletedDetails
    {
        get => _completedDetails;
        private set { if (_completedDetails != value) { _completedDetails = value; OnPropertyChanged(); } }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (_errorMessage != value)
            {
                _errorMessage = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasErrorMessage));
            }
        }
    }
    public bool HasErrorMessage => !string.IsNullOrWhiteSpace(_errorMessage);

    // Choose Mode Modal labels
    public string ModalTitle => IsEn ? "Uninstall Application" : "Удаление приложения";
    public string SimpleModeTitle => IsEn ? "Standard Uninstall" : "Простое удаление";
    public string SimpleModeDesc => IsEn
        ? "Run the application's built-in uninstaller only."
        : "Запустить только штатный деинсталлятор приложения.";
    public string DeepModeTitle => IsEn ? "Deep Cleanup" : "Глубокая очистка";
    public string DeepModeBadge => IsEn ? "Recommended" : "Рекомендуется";
    public string DeepModeDesc => IsEn
        ? "Run the built-in uninstaller, then scan and clean leftover folders, shortcuts, autostart, and registry keys."
        : "Штатное удаление + поиск и очистка остаточных папок, ярлыков, автозагрузки и ключей реестра.";
    public string ScanOnlyButtonLabel => IsEn ? "Scan leftovers only" : "Только поиск остатков";
    public string CancelLabel => IsEn ? "Cancel" : "Отмена";
    public string SkipWaitButtonLabel => IsEn ? "Scan leftovers now" : "Перейти к поиску остатков";
    public string DoneLabel => IsEn ? "Done" : "Готово";

    // Review Leftovers labels
    public bool HasFoundLeftovers => FoundLeftovers.Count > 0;
    public bool NoLeftoversFound => FoundLeftovers.Count == 0;
    public int CheckedLeftoverCount => FoundLeftovers.Count(x => x.IsChecked);
    public bool CanDeleteSelectedLeftovers => CheckedLeftoverCount > 0;

    public string LeftoversHeading
    {
        get
        {
            if (FoundLeftovers.Count == 0)
                return IsEn ? "No leftovers found" : "Остатков не найдено";
            var totalBytes = FoundLeftovers.Sum(x => x.Candidate.SizeBytes);
            var sizeStr = totalBytes > 0 ? $" ({InstalledAppItemViewModel.FormatBytes(totalBytes, IsEn)})" : string.Empty;
            return IsEn
                ? $"Leftovers found: {FoundLeftovers.Count}{sizeStr}"
                : $"Найдено остатков: {FoundLeftovers.Count}{sizeStr}";
        }
    }

    public string CleanSystemNote => IsEn
        ? "This application left no residual folders, shortcuts, or registry keys."
        : "После удаления не осталось лишних папок, ярлыков или ключей реестра.";
    public string RecycleBinHint => IsEn
        ? "Files and folders are moved safely to the Windows Recycle Bin."
        : "Файлы и папки безопасно перемещаются в Корзину Windows.";
    public string ToggleAllLeftoversLabel => CheckedLeftoverCount == FoundLeftovers.Count && FoundLeftovers.Count > 0
        ? (IsEn ? "Deselect all" : "Снять все")
        : (IsEn ? "Select all" : "Выбрать все");
    public string SkipCleanupLabel => IsEn ? "Skip" : "Пропустить";
    public string DeleteLeftoversButtonLabel => CheckedLeftoverCount > 0
        ? (IsEn ? $"Clean selected ({CheckedLeftoverCount})" : $"Очистить выбранное ({CheckedLeftoverCount})")
        : (IsEn ? "Clean selected" : "Очистить выбранное");

    public bool HasAccessDeniedLeftovers => _lastAccessDenied.Count > 0;
    public string ElevateCleanupLabel => IsEn
        ? $"Clean remaining ({_lastAccessDenied.Count}) as Administrator"
        : $"Удалить оставшееся ({_lastAccessDenied.Count}) от администратора";

    public ICommand RefreshCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand OpenUninstallModalCommand { get; }
    public ICommand CloseModalCommand { get; }
    public ICommand StartSimpleUninstallCommand { get; }
    public ICommand StartDeepUninstallCommand { get; }
    public ICommand ScanLeftoversOnlyCommand { get; }
    public ICommand SkipWaitToScanCommand { get; }
    public ICommand ToggleAllLeftoversCommand { get; }
    public ICommand ConfirmDeleteLeftoversCommand { get; }
    public ICommand ElevateAccessDeniedCommand { get; }

    public UninstallerViewModel(IHostContext host)
    {
        _host = host;
        _engine = new AppUninstallerEngine(host);

        SortOptions.Add(new UninstallSortOption("name", IsEn ? "By name" : "По имени"));
        SortOptions.Add(new UninstallSortOption("size", IsEn ? "By size" : "По размеру"));
        SortOptions.Add(new UninstallSortOption("date", IsEn ? "By date" : "По дате"));
        _selectedSortOption = SortOptions[0];

        RefreshCommand = new SimpleCommand(_ => _ = LoadInstalledAppsAsync(force: true));
        ClearSearchCommand = new SimpleCommand(_ => SearchQuery = string.Empty);
        OpenUninstallModalCommand = new SimpleCommand(p => { if (p is InstalledAppItemViewModel item) OpenModal(item); });
        CloseModalCommand = new SimpleCommand(_ => CloseModal());
        StartSimpleUninstallCommand = new SimpleCommand(_ => _ = RunUninstallFlowAsync(deep: false));
        StartDeepUninstallCommand = new SimpleCommand(_ => _ = RunUninstallFlowAsync(deep: true));
        ScanLeftoversOnlyCommand = new SimpleCommand(_ => _ = RunLeftoverScanOnlyAsync());
        SkipWaitToScanCommand = new SimpleCommand(_ => SkipWaitingAndScan());
        ToggleAllLeftoversCommand = new SimpleCommand(_ => ToggleAllLeftovers());
        ConfirmDeleteLeftoversCommand = new SimpleCommand(_ => _ = ExecuteDeleteLeftoversAsync());
        ElevateAccessDeniedCommand = new SimpleCommand(_ => _ = ExecuteElevatedCleanupAsync());
    }

    public void EnsureLoaded()
    {
        if (!_hasLoadedOnce && !IsLoading)
            _ = LoadInstalledAppsAsync(force: false);
    }

    public async Task LoadInstalledAppsAsync(bool force = false)
    {
        if (IsLoading) return;
        if (_hasLoadedOnce && !force) return;

        IsLoading = true;
        try
        {
            var records = await InstalledAppsScanner.ScanInstalledAppsAsync().ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                _allInstalled.Clear();
                foreach (var rec in records)
                    _allInstalled.Add(new InstalledAppItemViewModel(rec, IsEn));
                _hasLoadedOnce = true;
                RebuildVisibleList();
                IsLoading = false;
            });
        }
        catch (Exception ex)
        {
            _host.LogError("AppHub.Uninstaller", "Installed apps scan failed", ex);
            Dispatcher.UIThread.Post(() => IsLoading = false);
        }
    }

    public void OpenModal(InstalledAppItemViewModel app)
    {
        CancelPendingOperation();
        ActiveApp = app;
        ErrorMessage = string.Empty;
        _lastAccessDenied.Clear();
        FoundLeftovers.Clear();
        NotifyLeftoversChanged();
        OnPropertyChanged(nameof(HasAccessDeniedLeftovers));
        ModalStage = UninstallModalStage.ChooseMode;
    }

    public void CloseModal()
    {
        CancelPendingOperation();
        ModalStage = UninstallModalStage.Hidden;
        ActiveApp = null;
        ErrorMessage = string.Empty;
        _lastAccessDenied.Clear();
        FoundLeftovers.Clear();
    }

    private async Task RunUninstallFlowAsync(bool deep)
    {
        var target = ActiveApp;
        if (target == null) return;

        CancelPendingOperation();
        _opCts = new CancellationTokenSource();
        var ct = _opCts.Token;

        _isDeepMode = deep;
        ErrorMessage = string.Empty;
        BusyStatusText = IsEn
            ? $"Running {target.DisplayName} uninstaller..."
            : $"Выполняется деинсталлятор «{target.DisplayName}»...";
        ModalStage = UninstallModalStage.RunningUninstaller;

        try
        {
            await _engine.RunStandardUninstallAsync(target.Record, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // User clicked "Scan leftovers now" or closed modal
            if (ModalStage == UninstallModalStage.Hidden)
                return;
        }
        catch (Exception ex)
        {
            _host.LogError("AppHub.Uninstaller", $"Uninstaller failed for {target.DisplayName}", ex);
            Dispatcher.UIThread.Post(() =>
            {
                ErrorMessage = ex.Message;
                if (!deep)
                {
                    CompletedTitle = IsEn ? "Uninstaller did not finish" : "Деинсталлятор завершился с ошибкой";
                    CompletedDetails = ex.Message;
                    ModalStage = UninstallModalStage.Completed;
                }
            });
            if (!deep)
                return;
        }

        if (deep)
        {
            // Small pause so child uninstaller cleanup processes release locks
            try { await Task.Delay(700).ConfigureAwait(false); } catch { }
            await ScanLeftoversInternalAsync(target).ConfigureAwait(false);
        }
        else
        {
            Dispatcher.UIThread.Post(() =>
            {
                CompletedTitle = IsEn ? "Uninstall finished" : "Удаление завершено";
                CompletedDetails = IsEn
                    ? $"Standard uninstaller for {target.DisplayName} has completed."
                    : $"Штатный деинсталлятор «{target.DisplayName}» завершил работу.";
                ModalStage = UninstallModalStage.Completed;
            });
            _ = LoadInstalledAppsAsync(force: true);
        }
    }

    private async Task RunLeftoverScanOnlyAsync()
    {
        var target = ActiveApp;
        if (target == null) return;
        _isDeepMode = true;
        ErrorMessage = string.Empty;
        await ScanLeftoversInternalAsync(target).ConfigureAwait(false);
    }

    private async Task ScanLeftoversInternalAsync(InstalledAppItemViewModel target)
    {
        Dispatcher.UIThread.Post(() =>
        {
            BusyStatusText = IsEn
                ? $"Scanning leftovers for {target.DisplayName}..."
                : $"Поиск остатков «{target.DisplayName}» в папках и реестре...";
            ModalStage = UninstallModalStage.ScanningLeftovers;
        });

        try
        {
            var candidates = await _engine.ScanLeftoversAsync(target.Record).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                FoundLeftovers.Clear();
                foreach (var c in candidates)
                {
                    var item = new LeftoverItemViewModel(c, IsEn);
                    item.CheckedChanged += (_, _) => NotifyLeftoversChanged();
                    FoundLeftovers.Add(item);
                }
                NotifyLeftoversChanged();
                ModalStage = UninstallModalStage.ReviewLeftovers;
            });
        }
        catch (Exception ex)
        {
            _host.LogError("AppHub.Uninstaller", "Leftover scan failed", ex);
            Dispatcher.UIThread.Post(() =>
            {
                CompletedTitle = IsEn ? "Scan failed" : "Ошибка сканирования";
                CompletedDetails = ex.Message;
                ModalStage = UninstallModalStage.Completed;
            });
        }
    }

    private async Task ExecuteDeleteLeftoversAsync()
    {
        var selected = FoundLeftovers.Where(f => f.IsChecked).Select(f => f.Candidate).ToList();
        if (selected.Count == 0) return;

        BusyStatusText = IsEn ? "Cleaning selected leftovers..." : "Удаление выбранных остатков...";
        ModalStage = UninstallModalStage.DeletingLeftovers;

        try
        {
            var result = await _engine.DeleteLeftoversAsync(selected).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                _lastAccessDenied.Clear();
                _lastAccessDenied.AddRange(result.AccessDeniedItems);

                var freedText = result.FreedBytes > 0
                    ? (IsEn
                        ? $", freed {InstalledAppItemViewModel.FormatBytes(result.FreedBytes, true)}"
                        : $", освобождено {InstalledAppItemViewModel.FormatBytes(result.FreedBytes, false)}")
                    : string.Empty;

                CompletedTitle = result.AccessDeniedItems.Count == 0
                    ? (IsEn ? "Deep cleanup complete" : "Глубокая очистка завершена")
                    : (IsEn ? "Cleanup partially completed" : "Очистка выполнена частично");

                var detail = IsEn
                    ? $"Cleaned items: {result.DeletedCount}{freedText}."
                    : $"Удалено объектов: {result.DeletedCount}{freedText}.";

                if (result.AccessDeniedItems.Count > 0)
                {
                    detail += IsEn
                        ? $" {result.AccessDeniedItems.Count} item(s) require Administrator rights."
                        : $" Для ещё {result.AccessDeniedItems.Count} объектов требуются права администратора.";
                }

                CompletedDetails = detail;
                OnPropertyChanged(nameof(HasAccessDeniedLeftovers));
                OnPropertyChanged(nameof(ElevateCleanupLabel));
                ModalStage = UninstallModalStage.Completed;
            });

            _ = LoadInstalledAppsAsync(force: true);
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                CompletedTitle = IsEn ? "Cleanup failed" : "Ошибка очистки";
                CompletedDetails = ex.Message;
                ModalStage = UninstallModalStage.Completed;
            });
        }
    }

    private async Task ExecuteElevatedCleanupAsync()
    {
        if (_lastAccessDenied.Count == 0) return;
        var items = _lastAccessDenied.ToList();

        BusyStatusText = IsEn ? "Waiting for Administrator cleanup..." : "Удаление оставшихся объектов от администратора...";
        ModalStage = UninstallModalStage.DeletingLeftovers;

        try
        {
            var cleaned = await _engine.DeleteAccessDeniedElevatedAsync(items).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                _lastAccessDenied.Clear();
                CompletedTitle = IsEn ? "Deep cleanup complete" : "Глубокая очистка завершена";
                CompletedDetails = IsEn
                    ? $"Elevated cleanup completed for {cleaned} item(s)."
                    : $"Удаление от имени администратора завершено (объектов: {cleaned}).";
                OnPropertyChanged(nameof(HasAccessDeniedLeftovers));
                ModalStage = UninstallModalStage.Completed;
            });
            _ = LoadInstalledAppsAsync(force: true);
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                CompletedTitle = IsEn ? "Administrator cleanup cancelled" : "Удаление от администратора отменено";
                CompletedDetails = ex.Message;
                ModalStage = UninstallModalStage.Completed;
            });
        }
    }

    private void SkipWaitingAndScan()
    {
        try { _opCts?.Cancel(); } catch { }
    }

    private void ToggleAllLeftovers()
    {
        var shouldCheck = CheckedLeftoverCount < FoundLeftovers.Count;
        foreach (var item in FoundLeftovers)
            item.IsChecked = shouldCheck;
        NotifyLeftoversChanged();
    }

    private void NotifyLeftoversChanged()
    {
        OnPropertyChanged(nameof(HasFoundLeftovers));
        OnPropertyChanged(nameof(NoLeftoversFound));
        OnPropertyChanged(nameof(CheckedLeftoverCount));
        OnPropertyChanged(nameof(CanDeleteSelectedLeftovers));
        OnPropertyChanged(nameof(LeftoversHeading));
        OnPropertyChanged(nameof(ToggleAllLeftoversLabel));
        OnPropertyChanged(nameof(DeleteLeftoversButtonLabel));
    }

    private void RebuildVisibleList()
    {
        IEnumerable<InstalledAppItemViewModel> query = _allInstalled;

        if (!string.IsNullOrWhiteSpace(_searchQuery))
        {
            var q = _searchQuery.Trim();
            query = query.Where(a =>
                a.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                a.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        query = (_selectedSortOption?.Key ?? "name") switch
        {
            "size" => query.OrderByDescending(a => a.EstimatedSizeKb).ThenBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            "date" => query.OrderByDescending(a => a.InstallDateRaw, StringComparer.Ordinal).ThenBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            _ => query.OrderBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase)
        };

        VisibleInstalledApps.Clear();
        foreach (var item in query)
            VisibleInstalledApps.Add(item);

        OnPropertyChanged(nameof(CountSummaryText));
        OnPropertyChanged(nameof(ShowEmptyList));
    }

    public void RefreshLocalization()
    {
        foreach (var app in _allInstalled)
            app.SetLanguage(IsEn);

        foreach (var opt in SortOptions)
        {
            opt.Label = opt.Key switch
            {
                "size" => IsEn ? "By size" : "По размеру",
                "date" => IsEn ? "By date" : "По дате",
                _ => IsEn ? "By name" : "По имени"
            };
        }
        OnPropertyChanged(string.Empty);
    }

    private void CancelPendingOperation()
    {
        try { _opCts?.Cancel(); } catch { }
        _opCts?.Dispose();
        _opCts = null;
    }

    public void Dispose()
    {
        CancelPendingOperation();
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
