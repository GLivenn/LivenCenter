using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LivenCenter.Core.Logging;
using LivenCenter.Core.Security;
using LivenCenter.SDK;

namespace LivenCenter.Core.Modules;

public sealed class ModuleRegistryDocument
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("repository")]
    public string Repository { get; set; } = "https://github.com/GLivenn/LivenCenter";

    [JsonPropertyName("latestCoreVersion")]
    public string? LatestCoreVersion { get; set; }

    [JsonPropertyName("coreReleaseUrl")]
    public string? CoreReleaseUrl { get; set; }

    [JsonPropertyName("modules")]
    public List<ModuleManifest> Modules { get; set; } = new();
}

public sealed record RegistryFetchResult(
    ModuleRegistryDocument Document,
    bool IsRemoteVerified,
    string? ErrorMessage = null);

public sealed class ModuleRegistryClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly AppLogger _logger;
    private readonly string _publicKeyBase64;

    public ModuleRegistryClient(AppLogger logger, string? publicKeyOverride = null)
    {
        _logger = logger;
        _publicKeyBase64 = string.IsNullOrWhiteSpace(publicKeyOverride)
            ? IntegrityVerifier.OfficialRegistryPublicKeyBase64
            : publicKeyOverride;
    }

    public async Task<RegistryFetchResult> FetchAsync(
        string registryUrl,
        ProxySettings proxy,
        CancellationToken ct = default)
    {
        if (!UrlSafety.IsTrustedGitHubDownloadUrl(registryUrl))
        {
            _logger.Warn("Registry", $"Blocked untrusted registry URL: {registryUrl}");
            return new RegistryFetchResult(CreateBuiltInCatalog(), false, "Untrusted registry domain");
        }

        try
        {
            using var handler = proxy.CreateHttpHandler(useProxy: true);
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("LivenCenter/1.0");

            var sigUrl = registryUrl + ".sig";
            using var jsonResp = await client.GetAsync(registryUrl, ct).ConfigureAwait(false);
            jsonResp.EnsureSuccessStatusCode();
            if (!UrlSafety.IsTrustedGitHubDownloadUrl(jsonResp.RequestMessage?.RequestUri?.ToString()))
                return new RegistryFetchResult(CreateBuiltInCatalog(), false, "Untrusted registry redirect");
            var jsonBytes = await jsonResp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);

            using var sigResp = await client.GetAsync(sigUrl, ct).ConfigureAwait(false);
            sigResp.EnsureSuccessStatusCode();
            if (!UrlSafety.IsTrustedGitHubDownloadUrl(sigResp.RequestMessage?.RequestUri?.ToString()))
                return new RegistryFetchResult(CreateBuiltInCatalog(), false, "Untrusted signature redirect");
            var sigText = (await sigResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false)).Trim();

            // Strict Ed25519 signature check against embedded public key
            if (!IntegrityVerifier.VerifyEd25519(jsonBytes, sigText, _publicKeyBase64))
            {
                _logger.Error("Registry", "Ed25519 signature verification FAILED for remote registry.json — rejecting untrusted manifest!");
                return new RegistryFetchResult(CreateBuiltInCatalog(), false, "Signature verification failed");
            }

            var doc = JsonSerializer.Deserialize<ModuleRegistryDocument>(Encoding.UTF8.GetString(jsonBytes), JsonOptions);
            if (doc == null || doc.Modules.Count == 0)
                return new RegistryFetchResult(CreateBuiltInCatalog(), false, "Empty registry");

            // Filter out any unsafe module ids or untrusted download URLs
            doc.Modules = doc.Modules
                .Where(m => UrlSafety.IsSafeModuleId(m.Id) &&
                            (string.IsNullOrEmpty(m.DownloadUrl) || UrlSafety.IsTrustedGitHubDownloadUrl(m.DownloadUrl)))
                .ToList();

            _logger.Info("Registry", $"Verified remote registry ({doc.Modules.Count} modules).");
            return new RegistryFetchResult(doc, true);
        }
        catch (Exception ex)
        {
            _logger.Info("Registry", $"Remote registry unavailable, using local/built-in catalog: {ex.Message}");
            return new RegistryFetchResult(CreateBuiltInCatalog(), false, ex.Message);
        }
    }

    /// <summary>
    /// Returns an empty catalog so modules are never hardcoded into the core UI:
    /// they appear strictly when installed locally in Modules/ or published in the signed GitHub registry.
    /// </summary>
    public static ModuleRegistryDocument CreateBuiltInCatalog() => new()
    {
        SchemaVersion = 1,
        Repository = "https://github.com/GLivenn/LivenCenter",
        Modules = new List<ModuleManifest>()
    };
}
