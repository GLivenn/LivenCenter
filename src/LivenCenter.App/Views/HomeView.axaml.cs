using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using LivenCenter.App.ViewModels;

namespace LivenCenter.App.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
    }

    private void OnModuleCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        // Ignore clicks on buttons or toggles inside the card so they handle their own actions
        if (e.Source is Visual v)
        {
            Visual? cur = v;
            while (cur != null && cur != sender)
            {
                if (cur is Button || cur is ToggleButton)
                    return;
                cur = cur.GetVisualParent();
            }
        }

        if (sender is Control { DataContext: ModuleCardViewModel card } && card.OpenCommand.CanExecute(null))
        {
            card.OpenCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is HomeViewModel vm)
            vm.InspectedModule = null;
    }

    private void OnModalCardPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }
}
