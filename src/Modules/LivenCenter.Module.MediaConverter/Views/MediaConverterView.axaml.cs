using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LivenCenter.Module.MediaConverter.Services;
using LivenCenter.Module.MediaConverter.ViewModels;

namespace LivenCenter.Module.MediaConverter.Views;

public partial class MediaConverterView : UserControl
{
    public MediaConverterView()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (e.Data.Contains(DataFormats.Files))
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not MediaConverterViewModel vm) return;
        var files = e.Data.GetFiles();
        if (files == null) return;

        var localPaths = files
            .Select(f => f.TryGetLocalPath())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!)
            .ToList();

        if (localPaths.Count > 0)
        {
            vm.AddFiles(localPaths);
            e.Handled = true;
        }
    }

    private async void OnDropZonePressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Button)
            return;
        await PickFilesAsync();
    }

    private async void OnPickFilesClick(object? sender, RoutedEventArgs e)
    {
        await PickFilesAsync();
    }

    private async Task PickFilesAsync()
    {
        if (DataContext is not MediaConverterViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top?.StorageProvider == null) return;

        var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = vm.AddFilesLabel,
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Media files (Photo, Video, Audio)")
                {
                    Patterns = FormatCatalog.AllSupportedFilePatterns
                },
                FilePickerFileTypes.All
            }
        });

        var paths = picked
            .Select(f => f.TryGetLocalPath())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!)
            .ToList();

        if (paths.Count > 0)
            vm.AddFiles(paths);
    }
}
