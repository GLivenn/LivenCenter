using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using LivenCenter.App.Services;
using LivenCenter.App.ViewModels;

namespace LivenCenter.App.Views;

public partial class MainWindow : Window
{
    public Func<bool>? ShouldMinimizeToTrayOnClose { get; set; }
    public Action? OnRequestExplicitExit { get; set; }

    private bool _allowRealClose;

    public MainWindow()
    {
        InitializeComponent();
        RenderOptions.SetBitmapInterpolationMode(this, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        Closing += OnWindowClosing;
    }

    public void ApplyBackdrop(BackdropState state)
    {
        Classes.Set("liquid-glass", state.IsLiquidGlass);
        Classes.Set("liquid-glass-dark", state.IsLiquidGlass && state.IsDarkGlass);
        Classes.Set("liquid-glass-light", state.IsLiquidGlass && !state.IsDarkGlass);

        // Standard opaque themes: native Windows ClearType subpixel AA for razor-sharp text.
        // Liquid Glass AcrylicBlur: grayscale AA avoids colored RGB fringes over live DWM translucency.
        RenderOptions.SetTextRenderingMode(
            this,
            state.IsLiquidGlass ? TextRenderingMode.Antialias : TextRenderingMode.SubpixelAntialias);

        if (state.IsLiquidGlass)
        {
            TransparencyLevelHint = new[]
            {
                WindowTransparencyLevel.AcrylicBlur,
                WindowTransparencyLevel.Blur,
                WindowTransparencyLevel.Transparent
            };
            TransparencyBackgroundFallback = state.IsDarkGlass
                ? new SolidColorBrush(Color.Parse("#EA090C14"))
                : new SolidColorBrush(Color.Parse("#EAF2F6FD"));
        }
        else
        {
            TransparencyLevelHint = new[] { WindowTransparencyLevel.None };
            TransparencyBackgroundFallback = Brushes.Transparent;
        }
    }

    public void ForceCloseWindow()
    {
        _allowRealClose = true;
        Close();
    }

    public void RestoreFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!_allowRealClose && (ShouldMinimizeToTrayOnClose?.Invoke() ?? false))
        {
            e.Cancel = true;
            Hide();
            return;
        }

        OnRequestExplicitExit?.Invoke();
    }

    private static bool IsInteractiveSource(object? source)
    {
        if (source is not Visual visual)
            return false;

        Visual? current = visual;
        while (current != null)
        {
            if (current is Button)
                return true;
            current = current.GetVisualParent();
        }
        return false;
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsInteractiveSource(e.Source))
            return;

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void OnTitleBarDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (IsInteractiveSource(e.Source))
            return;

        ToggleMaximize();
    }

    private void OnSettingsModalBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.CloseModuleSettingsModal();
    }

    private void OnSettingsModalCardPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object? sender, RoutedEventArgs e) => ToggleMaximize();

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }
}
