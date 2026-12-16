using Avalonia.Controls;
using LivenCenter.Module.AppHub.ViewModels;
using LivenCenter.Module.AppHub.Views;
using LivenCenter.SDK;

namespace LivenCenter.Module.AppHub;

public sealed class AppHubModule : ILivenModule
{
    private IHostContext? _context;
    private AppHubViewModel? _viewModel;

    public string Id => "AppHub";
    public string DisplayName => "AppHub";
    public string Version => "1.1.0";
    public string IconPathData => "M4 4H10V10H4ZM14 4H20V10H14ZM4 14H10V20H4ZM14 14H20V20H14Z";
    public bool HasSettings => true;

    public void Initialize(IHostContext context)
    {
        _context = context;
    }

    public Control CreateView()
    {
        EnsureViewModel();
        return new AppHubView { DataContext = _viewModel };
    }

    public Control? CreateSettingsView()
    {
        EnsureViewModel();
        return new AppHubSettingsView { DataContext = _viewModel };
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
        _viewModel ??= new AppHubViewModel(_context);
    }
}
