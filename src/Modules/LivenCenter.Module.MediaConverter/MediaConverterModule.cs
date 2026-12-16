using Avalonia.Controls;
using LivenCenter.Module.MediaConverter.ViewModels;
using LivenCenter.Module.MediaConverter.Views;
using LivenCenter.SDK;

namespace LivenCenter.Module.MediaConverter;

public sealed class MediaConverterModule : ILivenModule
{
    private IHostContext? _context;
    private MediaConverterViewModel? _viewModel;

    public string Id => "MediaConverter";
    public string DisplayName => "MediaConverter";
    public string Version => "1.1.0";
    public string IconPathData => "M17 4L21 8L17 12M21 8H3M7 20L3 16L7 12M3 16H21";
    public bool HasSettings => true;

    public void Initialize(IHostContext context)
    {
        _context = context;
    }

    public Control CreateView()
    {
        EnsureViewModel();
        return new MediaConverterView { DataContext = _viewModel };
    }

    public Control? CreateSettingsView()
    {
        EnsureViewModel();
        return new MediaConverterSettingsView { DataContext = _viewModel };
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
        _viewModel ??= new MediaConverterViewModel(_context);
    }
}
