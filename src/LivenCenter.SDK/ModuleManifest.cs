using System.Text.Json.Serialization;

namespace LivenCenter.SDK;

public sealed class ModuleManifest
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = "1.0.0";

    [JsonPropertyName("descriptionRu")]
    public string DescriptionRu { get; set; } = string.Empty;

    [JsonPropertyName("descriptionEn")]
    public string DescriptionEn { get; set; } = string.Empty;

    [JsonPropertyName("longDescriptionRu")]
    public string LongDescriptionRu { get; set; } = string.Empty;

    [JsonPropertyName("longDescriptionEn")]
    public string LongDescriptionEn { get; set; } = string.Empty;

    [JsonPropertyName("entryAssembly")]
    public string EntryAssembly { get; set; } = string.Empty;

    [JsonPropertyName("entryType")]
    public string EntryType { get; set; } = string.Empty;

    [JsonPropertyName("artworkKey")]
    public string ArtworkKey { get; set; } = "default";

    [JsonPropertyName("iconPathData")]
    public string IconPathData { get; set; } = string.Empty;

    [JsonPropertyName("permissionsRu")]
    public List<string> PermissionsRu { get; set; } = new();

    [JsonPropertyName("permissionsEn")]
    public List<string> PermissionsEn { get; set; } = new();

    [JsonPropertyName("githubBranch")]
    public string GitHubBranch { get; set; } = string.Empty;

    [JsonPropertyName("downloadUrl")]
    public string? DownloadUrl { get; set; }

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; set; }

    [JsonPropertyName("minHostVersion")]
    public string MinHostVersion { get; set; } = "1.0.0";

    public string GetDescription(string lang)
        => string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(DescriptionEn)
            ? DescriptionEn
            : DescriptionRu;

    public string GetLongDescription(string lang)
    {
        if (string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase))
            return !string.IsNullOrWhiteSpace(LongDescriptionEn) ? LongDescriptionEn : GetDescription(lang);
        return !string.IsNullOrWhiteSpace(LongDescriptionRu) ? LongDescriptionRu : GetDescription(lang);
    }

    public IReadOnlyList<string> GetPermissions(string lang)
        => string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) && PermissionsEn.Count > 0
            ? PermissionsEn
            : PermissionsRu;
}
