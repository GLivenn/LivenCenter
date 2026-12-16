using Avalonia.Controls;
using LivenCenter.Module.SMDownloader.ViewModels;
using LivenCenter.Module.SMDownloader.Views;
using LivenCenter.SDK;

namespace LivenCenter.Module.SMDownloader;

public sealed class SMDownloaderModule : ILivenModule
{
    private IHostContext? _context;
    private SMDownloaderViewModel? _viewModel;

    public string Id => "SMDownloader";
    public string DisplayName => "SMDownloader";
    public string Version => "1.1.0";
    public string IconPathData => "M12 3.5V16M7.5 11.5L12 16L16.5 11.5M4.5 19.5H19.5";
    public bool HasSettings => true;

    public void Initialize(IHostContext context)
    {
        _context = context;
    }

    public Control CreateView()
    {
        EnsureViewModel();
        return new SMDownloaderView { DataContext = _viewModel };
    }

    public Control? CreateSettingsView()
    {
        EnsureViewModel();
        return new SMDownloaderSettingsView { DataContext = _viewModel };
    }

    public Task<string?> CheckAndUpdateEnginesAsync(IProgress<string>? status = null, CancellationToken ct = default)
    {
        EnsureViewModel();
        return _viewModel!.CheckAndUpdateEnginesSmartAsync(status, ct);
    }

    public void Shutdown()
    {
        _viewModel?.Dispose();
        _viewModel = null;
    }

    private void EnsureViewModel()
    {
        if (_context == null)
            throw new InvalidOperationException("Module has not been initialized.");
        _viewModel ??= new SMDownloaderViewModel(_context);
    }
}
