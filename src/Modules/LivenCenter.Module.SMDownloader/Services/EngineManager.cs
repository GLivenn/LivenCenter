using System.Diagnostics;
using System.IO.Compression;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using LivenCenter.SDK;

namespace LivenCenter.Module.SMDownloader.Services;

/// <summary>
/// Manages official open-source yt-dlp and ffmpeg binaries inside Modules/SMDownloader/bin/.
/// Downloads STRICTLY from hardcoded official GitHub Release URLs with mandatory SHA-256 verification.
/// Never falls back to random mirrors if GitHub is unavailable or a hash mismatches.
/// </summary>
public sealed class EngineManager
{
    private const string YtDlpOfficialExeUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
    private const string YtDlpOfficialSumsUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/SHA2-256SUMS";
    private const string FfmpegLatestApiUrl = "https://api.github.com/repos/BtbN/FFmpeg-Builds/releases/latest";

    private static readonly HashSet<string> AllowedDownloadHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "github.com",
        "api.github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com"
    };

    private readonly IHostContext _host;
    private readonly string _binDir;

    public string LocalYtDlpPath => Path.Combine(_binDir, "yt-dlp.exe");
    public string LocalFfmpegPath => Path.Combine(_binDir, "ffmpeg.exe");

    public EngineManager(IHostContext host)
    {
        _host = host;
        _binDir = Path.Combine(host.ModuleDirectory, "bin");
        Directory.CreateDirectory(_binDir);
    }

    public string? ResolveYtDlpPath()
    {
        if (File.Exists(LocalYtDlpPath))
            return LocalYtDlpPath;
        return FindOnPath("yt-dlp.exe");
    }

    public string? ResolveFfmpegPath()
    {
        if (File.Exists(LocalFfmpegPath))
            return LocalFfmpegPath;
        return FindOnPath("ffmpeg.exe");
    }

    public async Task<string?> GetYtDlpVersionAsync(CancellationToken ct = default)
    {
        var path = ResolveYtDlpPath();
        if (string.IsNullOrEmpty(path))
            return null;

        try
        {
            var psi = new ProcessStartInfo(path)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("--version");

            using var proc = Process.Start(psi);
            if (proc == null) return null;
            var output = (await proc.StandardOutput.ReadToEndAsync(ct).ConfigureAwait(false)).Trim();
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            return proc.ExitCode == 0 && !string.IsNullOrWhiteSpace(output) ? output : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Downloads official yt-dlp.exe and verifies its SHA-256 against yt-dlp's official SHA2-256SUMS release asset.
    /// Aborts strictly on any network failure, untrusted redirect, or hash mismatch.
    /// </summary>
    public async Task<string> DownloadOrUpdateYtDlpAsync(ProxySettings proxy, IProgress<string>? status = null, CancellationToken ct = default)
    {
        EnsureAllowedUrl(YtDlpOfficialExeUrl);
        EnsureAllowedUrl(YtDlpOfficialSumsUrl);

        using var handler = proxy.CreateHttpHandler(useProxy: proxy.IsEnabled);
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LivenCenter/1.0");
        status?.Report("SHA2-256SUMS...");

        var sumsResp = await client.GetAsync(YtDlpOfficialSumsUrl, ct).ConfigureAwait(false);
        sumsResp.EnsureSuccessStatusCode();
        EnsureAllowedUrl(sumsResp.RequestMessage?.RequestUri?.ToString());

        var sumsText = await sumsResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var expectedHash = ParseChecksumLine(sumsText, "yt-dlp.exe");
        if (string.IsNullOrEmpty(expectedHash))
            throw new SecurityException("Official SHA2-256SUMS did not contain a valid hash for yt-dlp.exe. Aborting.");

        status?.Report("yt-dlp.exe...");
        var tmpFile = Path.Combine(_binDir, $"yt-dlp_{Guid.NewGuid():N}.tmp");
        try
        {
            using var resp = await client.GetAsync(YtDlpOfficialExeUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            EnsureAllowedUrl(resp.RequestMessage?.RequestUri?.ToString());

            await using (var remote = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var fs = File.Create(tmpFile))
            {
                await remote.CopyToAsync(fs, ct).ConfigureAwait(false);
            }

            status?.Report("SHA-256...");
            var actualHash = await ComputeSha256Async(tmpFile, ct).ConfigureAwait(false);
            if (!FixedTimeEqualsHex(actualHash, expectedHash))
                throw new SecurityException($"yt-dlp.exe SHA-256 mismatch! Expected {expectedHash}, got {actualHash}. Rejected.");

            File.Move(tmpFile, LocalYtDlpPath, overwrite: true);
            _host.LogInfo("SMDownloader", $"Updated yt-dlp.exe cleanly (SHA-256 verified: {actualHash[..12]}...).");
            return await GetYtDlpVersionAsync(ct).ConfigureAwait(false) ?? "updated";
        }
        finally
        {
            try { if (File.Exists(tmpFile)) File.Delete(tmpFile); } catch { }
        }
    }

    /// <summary>
    /// Ensures ffmpeg.exe is available (downloads official BtbN GitHub release with SHA-256 verification if missing).
    /// </summary>
    public async Task EnsureFfmpegAsync(ProxySettings proxy, IProgress<string>? status = null, CancellationToken ct = default)
    {
        if (ResolveFfmpegPath() != null)
            return;

        EnsureAllowedUrl(FfmpegLatestApiUrl);
        using var handler = proxy.CreateHttpHandler(useProxy: proxy.IsEnabled);
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(6) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LivenCenter/1.0");
        status?.Report("ffmpeg release...");

        var releaseJson = await client.GetStringAsync(FfmpegLatestApiUrl, ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(releaseJson);
        var assets = doc.RootElement.GetProperty("assets");

        string? zipUrl = null;
        string? zipName = null;
        string? sumsUrl = null;

        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            var url = asset.GetProperty("browser_download_url").GetString() ?? "";
            if (name.Equals("checksums.sha256", StringComparison.OrdinalIgnoreCase))
                sumsUrl = url;
            else if (name.Equals("ffmpeg-master-latest-win64-gpl.zip", StringComparison.OrdinalIgnoreCase))
            {
                zipName = name;
                zipUrl = url;
            }
        }

        if (string.IsNullOrEmpty(zipUrl) || string.IsNullOrEmpty(sumsUrl) || string.IsNullOrEmpty(zipName))
            throw new InvalidOperationException("Official BtbN FFmpeg release asset or checksums.sha256 not found.");

        EnsureAllowedUrl(zipUrl);
        EnsureAllowedUrl(sumsUrl);

        var sumsText = await client.GetStringAsync(sumsUrl, ct).ConfigureAwait(false);
        var expectedHash = ParseChecksumLine(sumsText, zipName);
        if (string.IsNullOrEmpty(expectedHash))
            throw new SecurityException("Official FFmpeg checksums.sha256 missing target hash. Aborting.");

        var tmpZip = Path.Combine(_binDir, $"ffmpeg_{Guid.NewGuid():N}.zip");
        try
        {
            status?.Report("ffmpeg.zip...");
            using var resp = await client.GetAsync(zipUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            EnsureAllowedUrl(resp.RequestMessage?.RequestUri?.ToString());

            await using (var remote = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var fs = File.Create(tmpZip))
            {
                await remote.CopyToAsync(fs, ct).ConfigureAwait(false);
            }

            status?.Report("ffmpeg SHA-256...");
            var actualHash = await ComputeSha256Async(tmpZip, ct).ConfigureAwait(false);
            if (!FixedTimeEqualsHex(actualHash, expectedHash))
                throw new SecurityException("FFmpeg archive SHA-256 mismatch! Rejected.");

            using var archive = ZipFile.OpenRead(tmpZip);
            foreach (var entry in archive.Entries)
            {
                if (entry.Name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                    entry.ExtractToFile(LocalFfmpegPath, overwrite: true);
                else if (entry.Name.Equals("ffprobe.exe", StringComparison.OrdinalIgnoreCase))
                    entry.ExtractToFile(Path.Combine(_binDir, "ffprobe.exe"), overwrite: true);
            }

            _host.LogInfo("SMDownloader", "Installed official ffmpeg.exe (SHA-256 verified).");
        }
        finally
        {
            try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
        }
    }

    public static string? ParseChecksumLine(string sumsContent, string targetFileName)
    {
        foreach (var rawLine in sumsContent.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = rawLine.Trim().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            var hash = parts[0].Trim().ToLowerInvariant();
            var name = parts[^1].Trim().TrimStart('*');
            if (hash.Length == 64 && name.EndsWith(targetFileName, StringComparison.OrdinalIgnoreCase))
                return hash;
        }
        return null;
    }

    private static void EnsureAllowedUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !AllowedDownloadHosts.Contains(uri.Host))
        {
            throw new SecurityException($"Blocked download from untrusted host: {url}");
        }
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        var hash = await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static bool FixedTimeEqualsHex(string aHex, string bHex)
    {
        try
        {
            var a = Convert.FromHexString(aHex);
            var b = Convert.FromHexString(bHex);
            return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
        }
        catch { return false; }
    }

    private static string? FindOnPath(string exeName)
    {
        var pathVar = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathVar)) return null;
        foreach (var dir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), exeName);
                if (File.Exists(candidate))
                    return candidate;
            }
            catch { }
        }
        return null;
    }
}
