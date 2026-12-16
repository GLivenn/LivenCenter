using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LivenCenter.Module.Boost.ViewModels;

namespace LivenCenter.Module.Boost.Views;

public partial class BoostView : UserControl
{
    public BoostView()
    {
        InitializeComponent();
    }

    private void OnTweakHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (sender is Control { DataContext: TweakItemViewModel item })
        {
            item.IsExpanded = !item.IsExpanded;
            e.Handled = true;
        }
    }

    private void OnFixHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (sender is Control { DataContext: FixItemViewModel fix })
        {
            fix.IsExpanded = !fix.IsExpanded;
            e.Handled = true;
        }
    }

    private async void OnAddDefenderExclusionClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not BoostViewModel vm) return;
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider == null) return;

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select folder to exclude from Windows Defender",
            AllowMultiple = false
        });

        var path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
            await vm.AddDefenderExclusionFolderAsync(path);
    }

    private async void OnExportPresetClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not BoostViewModel vm) return;
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider == null) return;

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export Boost Preset",
            SuggestedFileName = $"LivenBoost_{DateTime.Now:yyyyMMdd}.livenboost.json",
            DefaultExtension = "json",
            FileTypeChoices = new[]
            {
                new FilePickerFileType("LivenCenter Boost Preset") { Patterns = new[] { "*.livenboost.json", "*.json" } }
            }
        });

        var path = file?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
            vm.ExportCurrentPreset(path);
    }

    private async void OnImportPresetClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not BoostViewModel vm) return;
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import Boost Preset",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("LivenCenter Boost Preset") { Patterns = new[] { "*.livenboost.json", "*.json" } }
            }
        });

        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
            vm.ImportPresetFile(path);
    }
}
