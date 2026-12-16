using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LivenCenter.Module.AppHub.ViewModels;

namespace LivenCenter.Module.AppHub.Views;

public partial class AppHubSettingsView : UserControl
{
    public AppHubSettingsView()
    {
        InitializeComponent();
    }

    private async void OnPickDefaultRootClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not AppHubViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top?.StorageProvider == null) return;

        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            AllowMultiple = false,
            Title = vm.PathsSectionLabel
        });

        var localPath = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(localPath))
            vm.SetDefaultInstallRoot(localPath);
    }
}
