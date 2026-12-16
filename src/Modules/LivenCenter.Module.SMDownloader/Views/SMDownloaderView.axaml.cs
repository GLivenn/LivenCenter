using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LivenCenter.Module.SMDownloader.ViewModels;

namespace LivenCenter.Module.SMDownloader.Views;

public partial class SMDownloaderView : UserControl
{
    public SMDownloaderView()
    {
        InitializeComponent();
    }

    private void OnSingleUrlKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is SMDownloaderViewModel vm)
            vm.EnqueueSingleCommand.Execute(null);
    }

    private async void OnPickFolderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SMDownloaderViewModel vm)
            return;

        var top = TopLevel.GetTopLevel(this);
        if (top?.StorageProvider == null)
            return;

        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            AllowMultiple = false,
            Title = "Downloads Folder"
        });

        var localPath = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(localPath))
            vm.SetOutputDirectory(localPath);
    }

    private async void OnCopyJobLinkClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string url } && !string.IsNullOrWhiteSpace(url))
        {
            var top = TopLevel.GetTopLevel(this);
            if (top?.Clipboard != null)
                await top.Clipboard.SetTextAsync(url);
        }
    }
}
