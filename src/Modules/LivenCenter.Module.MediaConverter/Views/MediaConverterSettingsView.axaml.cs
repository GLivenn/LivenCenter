using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LivenCenter.Module.MediaConverter.ViewModels;

namespace LivenCenter.Module.MediaConverter.Views;

public partial class MediaConverterSettingsView : UserControl
{
    public MediaConverterSettingsView()
    {
        InitializeComponent();
    }

    private async void OnPickOutputFolderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MediaConverterViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top?.StorageProvider == null) return;

        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            AllowMultiple = false,
            Title = vm.OutputSectionLabel
        });

        var path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
            vm.SetCustomOutputDirectory(path);
    }
}
