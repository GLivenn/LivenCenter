using System.Runtime.Versioning;
using Avalonia.Controls;
using LivenCenter.Module.Boost.ViewModels;
using LivenCenter.Module.Boost.Views;
using LivenCenter.SDK;

[assembly: SupportedOSPlatform("windows")]

namespace LivenCenter.Module.Boost;

public sealed class BoostModule : ILivenModule
{
    private IHostContext? _context;
    private BoostViewModel? _viewModel;

    public string Id => "Boost";
    public string DisplayName => "Boost";
    public string Version => "1.0.0";
    public string IconPathData => "M13 2L4.5 13.5H11.5L10.5 22L19.5 10.5H12.5L13 2Z";
    public bool HasSettings => true;

    public void Initialize(IHostContext context)
    {
        _context = context;
    }

    public Control CreateView()
    {
        EnsureViewModel();
        return new BoostView { DataContext = _viewModel };
    }

    public Control? CreateSettingsView()
    {
        EnsureViewModel();
        return new BoostSettingsView { DataContext = _viewModel };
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
        _viewModel ??= new BoostViewModel(_context);
    }
}
