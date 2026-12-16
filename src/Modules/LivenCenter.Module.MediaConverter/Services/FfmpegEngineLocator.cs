using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using LivenCenter.Module.MediaConverter.Models;
using LivenCenter.SDK;

namespace LivenCenter.Module.MediaConverter.Services;

/// <summary>
/// Locates FFmpeg (reusing SMDownloader's verified binary if already installed to avoid duplicate 130MB downloads!)
/// or downloads official BtbN/FFmpeg-Builds from GitHub Releases with live progress and mandatory SHA-256 verification.
/// </summary>
public sealed class FfmpegEngineLocator
{
    private const string FfmpegLatestApiUrl = "https://api.github.com/repos/BtbN/FFmpeg-Builds/releases/latest";
    private static readonly TimeSpan ReadStallTimeout = TimeSpan.FromSeconds(45);

    private static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "github.com",
        "api.github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com"
    };

    private readonly IHostContext _host;
    private readonly string _binDir;

    public string LocalFfmpegPath => Path.Combine(_binDir, "ffmpeg.exe");
    public string LocalFfprobePath => Path.Combine(_binDir, "ffprobe.exe");
    private string LocalFfmpegStampPath => Path.Combine(_binDir, "ffmpeg.release.txt");

    public FfmpegEngineLocator(IHostContext host)
    {
        _host = host;
        _binDir = Path.Combine(host.ModuleDirectory, "bin");
        Directory.CreateDirectory(_binDir);
    }

    public (string? Path, string SourceTag) ResolveFfmpeg()
    {
        if (File.Exists(LocalFfmpegPath))
            return (LocalFfmpegPath, "local");

        // Reuse verified FFmpeg from sibling SMDownloader module if present!
        try
        {
            var modulesRoot = Path.GetDirectoryName(_host.ModuleDirectory);
            if (!string.IsNullOrWhiteSpace(modulesRoot))
            {
                var smdFfmpeg = System.IO.Path.Combine(modulesRoot, "SMDownloader", "bin", "ffmpeg.exe");
                if (File.Exists(smdFfmpeg))
                    return (smdFfmpeg, "SMDownloader");
            }
        }
        catch { }

        var onPath = FindOnPath("ffmpeg.exe");
        if (!string.IsNullOrEmpty(onPath))
            return (onPath, "PATH");

        return (null, "missing");
    }

    public string? ResolveFfprobe()
    {
        var (ffmpegPath, _) = ResolveFfmpeg();
        if (!string.IsNullOrEmpty(ffmpegPath))
        {
            var dir = Path.GetDirectoryName(ffmpegPath);
            if (!string.IsNullOrEmpty(dir))
            {
                var sibling = Path.Combine(dir, "ffprobe.exe");
                if (File.Exists(sibling))
                    return sibling;
            }
        }
        return FindOnPath("ffprobe.exe");
    }

    /// <summary>
    /// Checks upstream BtbN/FFmpeg-Builds release if a local ffmpeg.exe is already installed
    /// and updates it with SHA-256 verification only when a newer build exists.
    /// </summary>
    public async Task<string?> CheckAndUpdateFfmpegSmartAsync(
        bool useGlobalProxy,
        bool isEn,
        IProgress<string>? status = null,
        CancellationToken ct = default)
    {
        if (!File.Exists(LocalFfmpegPath))
            return null;

        status?.Report(isEn ? "Checking FFmpeg..." : "Проверка FFmpeg...");
        var remoteStamp = await FetchLatestFfmpegStampAsync(useGlobalProxy, ct).ConfigureAwait(false);
        var localStamp = File.Exists(LocalFfmpegStampPath)
            ? (await File.ReadAllTextAsync(LocalFfmpegStampPath, ct).ConfigureAwait(false)).Trim()
            : string.Empty;

        if (string.IsNullOrWhiteSpace(remoteStamp) ||
            string.Equals(localStamp, remoteStamp, StringComparison.Ordinal))
        {
            return null;
        }

        var convProgress = new Progress<ConversionProgressInfo>(info =>
            status?.Report(isEn ? info.DetailEn : info.DetailRu));

        await EnsureFfmpegInstalledAsync(useGlobalProxy, convProgress, ct, forceUpdate: true).ConfigureAwait(false);
        return "FFmpeg";
    }

    private async Task<string?> FetchLatestFfmpegStampAsync(bool useGlobalProxy, CancellationToken ct)
    {
        try
        {
            EnsureAllowedUrl(FfmpegLatestApiUrl);
            using var client = _host.CreateHttpClient(useProxy: useGlobalProxy, timeout: TimeSpan.FromSeconds(15));
            var json = await client.GetStringAsync(FfmpegLatestApiUrl, ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("assets", out var assets))
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                    if (string.Equals(name, "ffmpeg-master-latest-win64-gpl.zip", StringComparison.OrdinalIgnoreCase) &&
                        asset.TryGetProperty("updated_at", out var upd))
                    {
                        var stamp = upd.GetString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(stamp))
                            return stamp;
                    }
                }
            }
            return doc.RootElement.TryGetProperty("published_at", out var pub) ? pub.GetString()?.Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    public async Task<string> EnsureFfmpegInstalledAsync(
        bool useGlobalProxy,
        IProgress<ConversionProgressInfo>? progress = null,
        CancellationToken ct = default,
        bool forceUpdate = false)
    {
        var (existing, _) = ResolveFfmpeg();
        if (!forceUpdate && !string.IsNullOrEmpty(existing))
            return existing;

        EnsureAllowedUrl(FfmpegLatestApiUrl);
        using var client = _host.CreateHttpClient(useProxy: useGlobalProxy, timeout: Timeout.InfiniteTimeSpan);

        progress?.Report(new ConversionProgressInfo(5, true, "Поиск релиза FFmpeg на GitHub...", "Checking FFmpeg GitHub release..."));

        string releaseJson;
        using (var apiTimeout = new CancellationTokenSource(ReadStallTimeout))
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, apiTimeout.Token))
        {
            releaseJson = await client.GetStringAsync(FfmpegLatestApiUrl, linked.Token).ConfigureAwait(false);
        }

        using var doc = JsonDocument.Parse(releaseJson);
        var assets = doc.RootElement.GetProperty("assets");

        string? zipUrl = null;
        string? zipName = null;
        string? sumsUrl = null;
        string? releaseStamp = doc.RootElement.TryGetProperty("published_at", out var pubEl) ? pubEl.GetString()?.Trim() : null;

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
                if (asset.TryGetProperty("updated_at", out var updEl) && !string.IsNullOrWhiteSpace(updEl.GetString()))
                    releaseStamp = updEl.GetString()!.Trim();
            }
        }

        if (string.IsNullOrEmpty(zipUrl) || string.IsNullOrEmpty(sumsUrl) || string.IsNullOrEmpty(zipName))
            throw new InvalidOperationException("Не удалось найти архив FFmpeg или checksums.sha256 на GitHub.");

        EnsureAllowedUrl(zipUrl);
        EnsureAllowedUrl(sumsUrl);

        var sumsText = await client.GetStringAsync(sumsUrl, ct).ConfigureAwait(false);
        var expectedHash = ParseChecksumLine(sumsText, zipName);
        if (string.IsNullOrEmpty(expectedHash))
            throw new SecurityException("В checksums.sha256 отсутствует хеш для FFmpeg. Загрузка прервана.");

        var tmpZip = Path.Combine(_binDir, $"ffmpeg_{Guid.NewGuid():N}.zip");
        try
        {
            progress?.Report(new ConversionProgressInfo(10, true, "Подключение к GitHub...", "Connecting to GitHub..."));

            using (var resp = await client.GetAsync(zipUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                EnsureAllowedUrl(resp.RequestMessage?.RequestUri?.ToString());

                var totalBytes = resp.Content.Headers.ContentLength ?? -1L;
                await using var remote = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var fs = new FileStream(tmpZip, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);

                var buffer = new byte[65536];
                long received = 0;
                var sw = Stopwatch.StartNew();
                var lastReportMs = 0L;

                while (true)
                {
                    using var readCts = new CancellationTokenSource(ReadStallTimeout);
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, readCts.Token);
                    int read;
                    try
                    {
                        read = await remote.ReadAsync(buffer, linked.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (readCts.IsCancellationRequested && !ct.IsCancellationRequested)
                    {
                        throw new TimeoutException("Загрузка FFmpeg зависла (нет данных 45 сек). Проверьте сеть или прокси.");
                    }

                    if (read == 0) break;
                    await fs.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    received += read;

                    var elapsed = sw.ElapsedMilliseconds;
                    if (elapsed - lastReportMs >= 140 || (totalBytes > 0 && received >= totalBytes))
                    {
                        lastReportMs = elapsed;
                        var mbSec = (received / 1048576.0) / Math.Max(0.1, sw.Elapsed.TotalSeconds);
                        if (totalBytes > 0)
                        {
                            var ratio = Math.Clamp((double)received / totalBytes, 0, 1);
                            var pct = 10 + ratio * 75;
                            progress?.Report(new ConversionProgressInfo(
                                pct, false,
                                string.Format(CultureInfo.InvariantCulture, "Загрузка FFmpeg · {0}% · {1:0.1} / {2:0.1} МБ · {3:0.1} МБ/с",
                                    (int)Math.Round(ratio * 100), received / 1048576.0, totalBytes / 1048576.0, mbSec),
                                string.Format(CultureInfo.InvariantCulture, "Downloading FFmpeg · {0}% · {1:0.1} / {2:0.1} MB · {3:0.1} MB/s",
                                    (int)Math.Round(ratio * 100), received / 1048576.0, totalBytes / 1048576.0, mbSec)));
                        }
                    }
                }
            }

            progress?.Report(new ConversionProgressInfo(88, true, "Проверка SHA-256 архива FFmpeg...", "Verifying FFmpeg SHA-256..."));
            var actualHash = await ComputeSha256Async(tmpZip, ct).ConfigureAwait(false);
            if (!FixedTimeEqualsHex(actualHash, expectedHash))
                throw new SecurityException("Контрольная сумма SHA-256 для FFmpeg не совпала! Файл отклонён.");

            progress?.Report(new ConversionProgressInfo(94, true, "Распаковка ffmpeg.exe...", "Extracting ffmpeg.exe..."));
            using (var archive = ZipFile.OpenRead(tmpZip))
            {
                foreach (var entry in archive.Entries)
                {
                    if (entry.Name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                        entry.ExtractToFile(LocalFfmpegPath, overwrite: true);
                    else if (entry.Name.Equals("ffprobe.exe", StringComparison.OrdinalIgnoreCase))
                        entry.ExtractToFile(LocalFfprobePath, overwrite: true);
                }
            }

            if (!File.Exists(LocalFfmpegPath))
                throw new InvalidOperationException("В архиве не найден ffmpeg.exe.");

            if (!string.IsNullOrWhiteSpace(releaseStamp))
                await File.WriteAllTextAsync(LocalFfmpegStampPath, releaseStamp, ct).ConfigureAwait(false);

            progress?.Report(new ConversionProgressInfo(100, false, "FFmpeg готов к работе", "FFmpeg ready"));
            _host.LogInfo("MediaConverter", "Installed official ffmpeg.exe (SHA-256 verified).");
            return LocalFfmpegPath;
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
            !AllowedHosts.Contains(uri.Host))
        {
            throw new SecurityException($"Blocked untrusted host: {url}");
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
