using System.Text.Json.Serialization;

namespace LivenCenter.Module.AppHub.Models;

public enum AppInstallSource
{
    Winget = 0,
    GitHubRelease = 1,
    OfficialWebPage = 2
}

public enum AppCategory
{
    Browsers = 0,
    SocialGaming = 1,
    VpnProxy = 2,
    Creative = 3,
    Music = 4
}

public enum AppInstallStatus
{
    Idle = 0,
    Queued = 1,
    Resolving = 2,
    Downloading = 3,
    Verifying = 4,
    Installing = 5,
    Installed = 6,
    OpenedWebsite = 7,
    Failed = 8,
    Cancelled = 9
}

public enum AppHubSection
{
    Install = 0,
    Uninstall = 1,
    Presets = 2
}

public sealed record InstallProgressInfo(
    AppInstallStatus Status,
    double Percent,
    bool IsIndeterminate,
    string DetailRu,
    string DetailEn);

public sealed record WingetManifestInfo(
    string Version,
    string InstallerType,
    string InstallerUrl,
    string Sha256Hex);

public sealed record ApprovedAppEntry(
    string Id,
    string Name,
    AppCategory Category,
    AppInstallSource Source,
    bool SupportsCustomPath,
    string? WingetId = null,
    string? GitHubRepo = null,
    string? GitHubSetupAsset = null,
    string? GitHubPortableAsset = null,
    string? OfficialWebUrl = null,
    string? PathNoteRu = null,
    string? PathNoteEn = null,
    string? PreferredFolderName = null,
    string? SilentArgs = null,
    string? CustomPathArgTemplate = null);

public sealed record AppCatalogRowDefinition(
    string RowId,
    AppCategory Category,
    IReadOnlyList<ApprovedAppEntry> Variants,
    string? GroupLabelRu = null,
    string? GroupLabelEn = null);

public sealed class AppHubConfig
{
    /// <summary>
    /// OFF by default for security: each app triggers Windows' own UAC prompt when needed.
    /// Opt-in risky option allows a single elevated batch session for downloaded verified installers.
    /// </summary>
    public bool SingleElevationMode { get; set; } = false;

    /// <summary>
    /// Optional default root folder for apps that support custom install locations (e.g. D:\Apps).
    /// </summary>
    public string DefaultInstallRoot { get; set; } = string.Empty;

    /// <summary>
    /// Use LivenCenter's global proxy when downloading installers.
    /// </summary>
    public bool UseGlobalProxy { get; set; } = true;
}

public sealed class PresetAppEntry
{
    [JsonPropertyName("appId")]
    public string AppId { get; set; } = string.Empty;

    [JsonPropertyName("customPath")]
    public string? CustomPath { get; set; }
}

public sealed class AppPresetFile
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("name")]
    public string Name { get; set; } = "My Preset";

    [JsonPropertyName("createdAtUtc")]
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    [JsonPropertyName("apps")]
    public List<PresetAppEntry> Apps { get; set; } = new();
}
