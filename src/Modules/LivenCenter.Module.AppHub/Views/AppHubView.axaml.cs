using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using LivenCenter.Module.AppHub.Services;
using LivenCenter.Module.AppHub.ViewModels;

namespace LivenCenter.Module.AppHub.Views;

public partial class AppHubView : UserControl
{
    public AppHubView()
    {
        InitializeComponent();
    }

    private void OnAppRowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (e.Source is Visual v)
        {
            Visual? cur = v;
            while (cur != null && cur != sender)
            {
                if (cur is Button || cur is CheckBox || cur is ToggleButton || cur is ComboBox || cur is ComboBoxItem)
                    return;
                cur = cur.GetVisualParent();
            }
        }

        if (sender is Control { DataContext: AppEntryItemViewModel item })
        {
            item.IsSelected = !item.IsSelected;
            e.Handled = true;
        }
    }

    private async void OnPickItemPathClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: AppEntryItemViewModel item } || !item.SupportsCustomPath)
            return;

        var top = TopLevel.GetTopLevel(this);
        if (top?.StorageProvider == null) return;

        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            AllowMultiple = false,
            Title = item.Name
        });

        var localPath = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(localPath))
            item.CustomInstallPath = localPath;
    }

    private async void OnExportPresetClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not AppHubViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top?.StorageProvider == null) return;

        var suggested = string.IsNullOrWhiteSpace(vm.PresetNameInput)
            ? "my-apps.livenpreset.json"
            : $"{vm.PresetNameInput.Trim()}.livenpreset.json";

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = vm.ExportPresetLabel,
            SuggestedFileName = suggested,
            DefaultExtension = "json",
            FileTypeChoices = new[]
            {
                new FilePickerFileType("LivenCenter Preset") { Patterns = new[] { "*.livenpreset.json", "*.json" } }
            }
        });

        var path = file?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
        {
            var preset = vm.BuildPresetFromSelection(
                string.IsNullOrWhiteSpace(vm.PresetNameInput)
                    ? Path.GetFileNameWithoutExtension(path)
                    : vm.PresetNameInput.Trim());
            AppHubConfigStore.ExportPreset(path, preset);
            vm.PresetStatusBanner = $"Saved: {Path.GetFileName(path)}";
        }
    }

    private async void OnImportPresetClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not AppHubViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top?.StorageProvider == null) return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = vm.ImportPresetLabel,
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("LivenCenter Preset") { Patterns = new[] { "*.livenpreset.json", "*.json" } }
            }
        });

        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
        {
            try
            {
                var preset = AppHubConfigStore.ImportPreset(path);
                vm.ApplyImportedPreset(preset);
            }
            catch (Exception ex)
            {
                vm.PresetStatusBanner = ex.Message;
            }
        }
    }

    private void OnConfirmBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is AppHubViewModel vm)
            vm.IsInstallConfirmOpen = false;
    }

    private void OnUninstallBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is AppHubViewModel vm && !vm.Uninstaller.IsStageBusy)
            vm.Uninstaller.CloseModal();
    }

    private void OnModalCardPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }
}
