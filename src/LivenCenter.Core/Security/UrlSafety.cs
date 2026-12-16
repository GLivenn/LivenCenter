using System.IO.Compression;
using System.Text.RegularExpressions;

namespace LivenCenter.Core.Security;

public static partial class UrlSafety
{
    private static readonly HashSet<string> TrustedGitHubHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "github.com",
        "api.github.com",
        "raw.githubusercontent.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com",
        "codeload.github.com"
    };

    public static bool IsTrustedGitHubDownloadUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
            return false;

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return false;

        return TrustedGitHubHosts.Contains(uri.Host);
    }

    /// <summary>
    /// Validates user-supplied media URLs (YouTube, Twitch, TikTok, etc.).
    /// Blocks shell/flag injection (e.g. URLs starting with '-' or non-http schemes).
    /// </summary>
    public static bool TryNormalizeMediaUrl(string? raw, out string normalizedUrl)
    {
        normalizedUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var trimmed = raw.Trim();
        if (trimmed.StartsWith('-') || trimmed.IndexOfAny(['\r', '\n', '\0']) >= 0)
            return false;

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return false;

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return false;

        if (string.IsNullOrWhiteSpace(uri.Host))
            return false;

        normalizedUrl = uri.AbsoluteUri;
        return true;
    }

    public static bool IsSafeModuleId(string? id)
        => !string.IsNullOrWhiteSpace(id) && SafeIdRegex().IsMatch(id);

    /// <summary>
    /// Extracts a ZIP archive into targetDirectory while strictly blocking Zip-Slip path traversal
    /// and preserving user config files if requested.
    /// </summary>
    public static void SafeExtractZip(string zipPath, string targetDirectory, IReadOnlySet<string>? preserveFileNames = null)
    {
        var fullTargetDir = Path.GetFullPath(targetDirectory);
        if (!fullTargetDir.EndsWith(Path.DirectorySeparatorChar))
            fullTargetDir += Path.DirectorySeparatorChar;

        Directory.CreateDirectory(fullTargetDir);

        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.FullName))
                continue;

            var destPath = Path.GetFullPath(Path.Combine(fullTargetDir, entry.FullName));
            if (!destPath.StartsWith(fullTargetDir, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Blocked unsafe archive entry (Zip-Slip): {entry.FullName}");

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(destPath);
                continue;
            }

            if (preserveFileNames != null && File.Exists(destPath))
            {
                var fileName = Path.GetFileName(destPath);
                if (preserveFileNames.Contains(fileName))
                    continue;
            }

            var parent = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);

            entry.ExtractToFile(destPath, overwrite: true);
        }
    }

    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9_-]{1,47}$")]
    private static partial Regex SafeIdRegex();
}
