using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using LivenCenter.Module.SMDownloader.Models;
using LivenCenter.SDK;

namespace LivenCenter.Module.SMDownloader.Services;

public sealed record TikWmMediaResult(
    string VideoId,
    string Title,
    string Author,
    int DurationSeconds,
    string? CoverUrl,
    string? HdPlayUrl,
    string? PlayUrl,
    string? MusicUrl);

/// <summary>
/// Direct TikWM HD API client for TikTok downloads without login, without watermark, and without requiring a proxy.
/// </summary>
public sealed class TikWmClient
{
    private const string ApiEndpoint = "https://www.tikwm.com/api/";
    private static readonly SemaphoreSlim RateGate = new(1, 1);
    private static DateTime _lastApiCallUtc = DateTime.MinValue;
    private static readonly TimeSpan MinApiSpacing = TimeSpan.FromMilliseconds(1450);

    public async Task<TikWmMediaResult> ResolveAsync(string tiktokUrl, ProxySettings proxy, CancellationToken ct = default)
    {
        Exception? lastError = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (attempt > 0)
                await Task.Delay(TimeSpan.FromMilliseconds(1600 * attempt), ct).ConfigureAwait(false);

            await WaitApiSlotAsync(ct).ConfigureAwait(false);

            try
            {
                using var handler = proxy.CreateHttpHandler(useProxy: proxy.IsEnabled);
                using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(22) };
                client.DefaultRequestHeaders.UserAgent.ParseAdd("LivenCenter/1.0");

                using var form = new FormUrlEncodedContent(new[]
                {
                    new KeyValuePair<string, string>("url", tiktokUrl),
                    new KeyValuePair<string, string>("hd", "1")
                });

                using var resp = await client.PostAsync(ApiEndpoint, form, ct).ConfigureAwait(false);
                if ((int)resp.StatusCode == 429)
                {
                    lastError = new InvalidOperationException("TikWM rate limit (429), retrying...");
                    continue;
                }

                resp.EnsureSuccessStatusCode();
                var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return ParseApiResponse(json, tiktokUrl);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (attempt < 2 && IsRetryableError(ex))
            {
                lastError = ex;
            }
        }

        throw lastError ?? new InvalidOperationException("TikWM HD: failed after retries.");
    }

    private static async Task WaitApiSlotAsync(CancellationToken ct)
    {
        await RateGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var elapsed = DateTime.UtcNow - _lastApiCallUtc;
            if (elapsed < MinApiSpacing)
                await Task.Delay(MinApiSpacing - elapsed, ct).ConfigureAwait(false);
            _lastApiCallUtc = DateTime.UtcNow;
        }
        finally
        {
            RateGate.Release();
        }
    }

    private static bool IsRetryableError(Exception ex)
    {
        var msg = ex.Message ?? string.Empty;
        return msg.Contains("Limit", StringComparison.OrdinalIgnoreCase) ||
               msg.Contains("429", StringComparison.OrdinalIgnoreCase) ||
               msg.Contains("busy", StringComparison.OrdinalIgnoreCase) ||
               ex is HttpRequestException ||
               ex is TaskCanceledException;
    }

    public static TikWmMediaResult ParseApiResponse(string json, string fallbackUrl)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (!root.TryGetProperty("code", out var codeEl) || codeEl.GetInt32() != 0)
        {
            var msg = root.TryGetProperty("msg", out var m) ? m.GetString() : "TikWM API error";
            throw new InvalidOperationException($"TikWM HD: {msg}");
        }

        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("TikWM HD: empty data");

        var id = GetString(data, "id") ?? Guid.NewGuid().ToString("N")[..8];
        var rawTitle = GetString(data, "title")?.Trim();
        var author = "";
        if (data.TryGetProperty("author", out var authEl) && authEl.ValueKind == JsonValueKind.Object)
        {
            author = GetString(authEl, "unique_id") ?? GetString(authEl, "nickname") ?? "";
        }

        var musicTitle = "";
        if (data.TryGetProperty("music_info", out var musEl) && musEl.ValueKind == JsonValueKind.Object)
        {
            musicTitle = GetString(musEl, "title") ?? "";
        }

        var title = !string.IsNullOrWhiteSpace(rawTitle)
            ? rawTitle
            : !string.IsNullOrWhiteSpace(author)
                ? $"@{author} · TikTok"
                : !string.IsNullOrWhiteSpace(musicTitle)
                    ? musicTitle
                    : fallbackUrl;

        var duration = data.TryGetProperty("duration", out var durEl) && durEl.ValueKind == JsonValueKind.Number
            ? durEl.GetInt32()
            : 0;

        var cover = NormalizeHttps(GetString(data, "cover") ?? GetString(data, "origin_cover"));
        var hdPlay = NormalizeHttps(GetString(data, "hdplay"));
        var play = NormalizeHttps(GetString(data, "play"));
        var music = NormalizeHttps(GetString(data, "music"));

        return new TikWmMediaResult(
            id,
            title,
            string.IsNullOrWhiteSpace(author) ? "TikTok" : $"@{author}",
            duration,
            cover,
            hdPlay,
            play,
            music);
    }

    public async Task<string> DownloadAsync(
        DownloadJob job,
        ProxySettings proxy,
        string? ffmpegPath,
        IProgress<ProgressUpdate> progress,
        CancellationToken ct = default)
    {
        var resolved = await ResolveAsync(job.Url, proxy, ct).ConfigureAwait(false);
        var isAudio = string.Equals(job.Mode, "audio", StringComparison.OrdinalIgnoreCase);

        var streamUrl = isAudio
            ? (resolved.MusicUrl ?? resolved.PlayUrl ?? resolved.HdPlayUrl)
            : (resolved.HdPlayUrl ?? resolved.PlayUrl);

        if (string.IsNullOrWhiteSpace(streamUrl))
            throw new InvalidOperationException("TikWM HD: stream URL not found.");

        Directory.CreateDirectory(job.OutputDirectory);
        var safeTitle = SanitizeFileName(resolved.Title);
        var targetExt = isAudio
            ? (job.QualityPreset.Contains("M4A", StringComparison.OrdinalIgnoreCase) ? "m4a"
                : job.QualityPreset.Contains("OPUS", StringComparison.OrdinalIgnoreCase) ? "opus"
                : "mp3")
            : "mp4";

        var finalPath = Path.Combine(job.OutputDirectory, $"{safeTitle} [{resolved.VideoId}].{targetExt}");
        var downloadPath = isAudio && !string.IsNullOrEmpty(ffmpegPath) && targetExt != "mp3"
            ? Path.Combine(job.OutputDirectory, $"{safeTitle} [{resolved.VideoId}].tmp_audio")
            : finalPath;

        using var handler = proxy.CreateHttpHandler(useProxy: proxy.IsEnabled);
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) LivenCenter/1.0");

        using var resp = await client.GetAsync(streamUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        var totalBytes = resp.Content.Headers.ContentLength ?? -1L;
        await using (var remote = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        await using (var fs = new FileStream(downloadPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            var buffer = new byte[81920];
            long received = 0;
            var sw = Stopwatch.StartNew();
            var lastReportMs = 0L;

            while (true)
            {
                var read = await remote.ReadAsync(buffer, ct).ConfigureAwait(false);
                if (read == 0) break;
                await fs.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                received += read;

                var elapsedMs = sw.ElapsedMilliseconds;
                if (elapsedMs - lastReportMs >= 150)
                {
                    lastReportMs = elapsedMs;
                    var pct = totalBytes > 0 ? Math.Clamp(received * 100.0 / totalBytes, 0, 99.5) : 50;
                    var mbPerSec = elapsedMs > 0 ? (received / 1048576.0) / (elapsedMs / 1000.0) : 0;
                    var speedStr = mbPerSec >= 1.0
                        ? $"{mbPerSec.ToString("0.0", CultureInfo.InvariantCulture)} MB/s"
                        : $"{(mbPerSec * 1024).ToString("0", CultureInfo.InvariantCulture)} KB/s";
                    progress.Report(new ProgressUpdate(pct, speedStr, false, null));
                }
            }
        }

        // Convert audio if user chose M4A/OPUS and ffmpeg is available
        if (downloadPath != finalPath && !string.IsNullOrEmpty(ffmpegPath))
        {
            progress.Report(new ProgressUpdate(99, string.Empty, true, null));
            var psi = new ProcessStartInfo(ffmpegPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("-y");
            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(downloadPath);
            psi.ArgumentList.Add(finalPath);
            using var proc = Process.Start(psi);
            if (proc != null)
                await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            try { if (File.Exists(downloadPath)) File.Delete(downloadPath); } catch { }
        }

        progress.Report(new ProgressUpdate(100, string.Empty, false, finalPath));
        return finalPath;
    }

    private static string? NormalizeHttps(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        if (raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return raw;
        if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            return "https://" + raw["http://".Length..];
        if (raw.StartsWith('/'))
            return "https://www.tikwm.com" + raw;
        return null;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        if (cleaned.Length > 90)
            cleaned = cleaned[..90].Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "tiktok_video" : cleaned;
    }

    private static string? GetString(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
