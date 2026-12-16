using Avalonia.Controls;

namespace LivenCenter.SDK;

/// <summary>
/// Core contract implemented by every dynamically loaded LivenCenter module DLL.
/// </summary>
public interface ILivenModule
{
    string Id { get; }
    string DisplayName { get; }
    string Version { get; }

    /// <summary>
    /// SVG Path geometry string used in the sidebar navigation rail.
    /// </summary>
    string IconPathData { get; }

    /// <summary>
    /// True if this module exposes its own settings screen reachable from the Home card gear button.
    /// </summary>
    bool HasSettings => false;

    void Initialize(IHostContext context);

    /// <summary>
    /// Returns the root Avalonia Control for this module's UI.
    /// </summary>
    Control CreateView();

    /// <summary>
    /// Returns a standalone Avalonia Control to render inside a modal overlay over the app.
    /// </summary>
    Control? CreateSettingsView() => null;

    /// <summary>
    /// Optional hook to check and update external open-source runtime engines (e.g., yt-dlp, FFmpeg)
    /// directly from their official upstream releases without needing a new LivenCenter module release.
    /// Returns a short localized summary if an engine was updated, or null if already up to date.
    /// </summary>
    Task<string?> CheckAndUpdateEnginesAsync(IProgress<string>? status = null, CancellationToken ct = default)
        => Task.FromResult<string?>(null);

    /// <summary>
    /// Called when the module is disabled or when LivenCenter exits completely.
    /// </summary>
    void Shutdown();
}
