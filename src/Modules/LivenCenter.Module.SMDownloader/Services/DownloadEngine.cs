using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LivenCenter.Module.SMDownloader.Models;
using LivenCenter.SDK;

namespace LivenCenter.Module.SMDownloader.Services;

public sealed record ProgressUpdate(double Percent, string SpeedText, bool IsPostProcessing, string? DestinationPath);

/// <summary>
/// Safe multi-provider download engine supporting TikWM HD (for TikTok without proxy/login)
/// and official yt-dlp + ffmpeg (for YouTube, Twitch, TikTok, and playlists).
/// </summary>
public sealed partial class DownloadEngine
{
    private readonly IHostContext _host;
    private readonly EngineManager _engineManager;
    private readonly TikWmClient _tikWm = new();

    public DownloadEngine(IHostContext host, EngineManager engineManager)
    {
        _host = host;
        _engineManager = engineManager;
    }

    public static bool TryValidateUrl(string? raw, out string cleanUrl)
    {
        cleanUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var s = raw.Trim();
        if (s.StartsWith('-') || s.IndexOfAny(['\r', '\n', '\0']) >= 0) return false;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
        if (string.IsNullOrWhiteSpace(uri.Host)) return false;
        cleanUrl = uri.AbsoluteUri;
        return true;
    }

    public static List<string> ExtractBatchUrls(string? rawBlock)
    {
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(rawBlock))
            return results;

        foreach (var token in rawBlock.Split(['\r', '\n', ' ', '\t', ',', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (TryValidateUrl(token, out var clean) && seen.Add(clean))
                results.Add(clean);
        }
        return results;
    }

    public static string DetectPlatform(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return "Media";
        var h = uri.Host.ToLowerInvariant();
        if (h.Contains("youtube.com") || h.Contains("youtu.be")) return "YouTube";
        if (h.Contains("twitch.tv")) return "Twitch";
        if (h.Contains("tiktok.com")) return "TikTok";
        return h.StartsWith("www.") ? h[4..] : h;
    }

    public async Task<MediaInfo> FetchMetadataAsync(
        string rawUrl,
        DownloaderConfig config,
        ProxySettings effectiveProxy,
        CancellationToken ct = default)
    {
        if (!TryValidateUrl(rawUrl, out var url))
            throw new ArgumentException("Invalid URL");

        var platform = DetectPlatform(url);

        // Route TikTok metadata through TikWM HD when configured (works without login or proxy!)
        if (platform == "TikTok" && config.TikTokMethod is TikTokDownloadMethod.TikWmHd or TikTokDownloadMethod.Auto)
        {
            try
            {
                var tw = await _tikWm.ResolveAsync(url, effectiveProxy, ct).ConfigureAwait(false);
                return new MediaInfo
                {
                    Url = url,
                    Title = tw.Title,
                    Uploader = tw.Author,
                    Platform = "TikTok",
                    DurationText = FormatDuration(tw.DurationSeconds),
                    ThumbnailUrl = tw.CoverUrl,
                    IsTikTok = true
                };
            }
            catch when (config.TikTokMethod == TikTokDownloadMethod.Auto)
            {
                // Fall back to yt-dlp in Auto mode
            }
        }

        return await FetchMetadataViaYtDlpAsync(url, platform, config, effectiveProxy, ct).ConfigureAwait(false);
    }

    public async Task<string?> ExecuteDownloadAsync(
        DownloadJob job,
        DownloaderConfig config,
        ProxySettings effectiveProxy,
        IProgress<ProgressUpdate> progress,
        CancellationToken ct = default)
    {
        if (!TryValidateUrl(job.Url, out var url))
            throw new ArgumentException("Invalid download URL.");

        var platform = DetectPlatform(url);

        if (platform == "TikTok" && config.TikTokMethod is TikTokDownloadMethod.TikWmHd or TikTokDownloadMethod.Auto)
        {
            try
            {
                return await _tikWm.DownloadAsync(
                    job,
                    effectiveProxy,
                    _engineManager.ResolveFfmpegPath(),
                    progress,
                    ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (config.TikTokMethod == TikTokDownloadMethod.Auto)
            {
                _host.LogInfo("SMDownloader", $"TikWM HD fallback to yt-dlp: {ex.Message}");
            }
        }

        return await ExecuteViaYtDlpAsync(job, url, platform, config, effectiveProxy, progress, ct).ConfigureAwait(false);
    }

    private async Task<MediaInfo> FetchMetadataViaYtDlpAsync(
        string url,
        string platform,
        DownloaderConfig config,
        ProxySettings effectiveProxy,
        CancellationToken ct)
    {
        var ytDlp = _engineManager.ResolveYtDlpPath();
        if (string.IsNullOrEmpty(ytDlp))
        {
            await _engineManager.DownloadOrUpdateYtDlpAsync(effectiveProxy, null, ct).ConfigureAwait(false);
            ytDlp = _engineManager.ResolveYtDlpPath()
                ?? throw new InvalidOperationException("yt-dlp engine is unavailable.");
        }

        var psi = CreateBaseProcessInfo(ytDlp);
        psi.ArgumentList.Add("--dump-single-json");
        psi.ArgumentList.Add("--flat-playlist");
        psi.ArgumentList.Add("--no-warnings");
        psi.ArgumentList.Add("--skip-download");
        AddYouTubeClientArgs(psi, platform, config);
        AddProxyArgs(psi, effectiveProxy);
        psi.ArgumentList.Add("--");
        psi.ArgumentList.Add(url);

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start yt-dlp.");
        var stdoutTask = proc.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = proc.StandardError.ReadToEndAsync(ct);

        using var reg = ct.Register(() => TryKill(proc));
        await proc.WaitForExitAsync(ct).ConfigureAwait(false);

        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);

        if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(stdout))
            throw new InvalidOperationException(ExtractFriendlyError(stderr));

        using var doc = JsonDocument.Parse(stdout);
        var root = doc.RootElement;
        var isPlaylist = root.TryGetProperty("_type", out var typeEl) &&
                         string.Equals(typeEl.GetString(), "playlist", StringComparison.OrdinalIgnoreCase);

        var playlistCount = 0;
        if (isPlaylist && root.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array)
            playlistCount = entries.GetArrayLength();

        var title = GetString(root, "title") ?? url;
        var uploader = GetString(root, "uploader") ?? GetString(root, "channel") ?? platform;
        var thumb = GetString(root, "thumbnail");
        if (string.IsNullOrEmpty(thumb) && root.TryGetProperty("thumbnails", out var thumbs) && thumbs.ValueKind == JsonValueKind.Array)
        {
            for (int i = thumbs.GetArrayLength() - 1; i >= 0; i--)
            {
                var u = GetString(thumbs[i], "url");
                if (!string.IsNullOrEmpty(u)) { thumb = u; break; }
            }
        }

        var duration = "--:--";
        if (isPlaylist)
            duration = $"{playlistCount} items";
        else if (root.TryGetProperty("duration", out var durEl) && durEl.ValueKind == JsonValueKind.Number && durEl.TryGetDouble(out var secs))
            duration = FormatDuration(secs);

        return new MediaInfo
        {
            Url = url,
            Title = title,
            Uploader = uploader,
            Platform = isPlaylist ? $"{platform} Playlist" : platform,
            DurationText = duration,
            ThumbnailUrl = thumb,
            IsPlaylist = isPlaylist,
            PlaylistCount = playlistCount,
            IsTikTok = platform.Equals("TikTok", StringComparison.OrdinalIgnoreCase)
        };
    }

    private async Task<string?> ExecuteViaYtDlpAsync(
        DownloadJob job,
        string url,
        string platform,
        DownloaderConfig config,
        ProxySettings effectiveProxy,
        IProgress<ProgressUpdate> progress,
        CancellationToken ct)
    {
        var ytDlp = _engineManager.ResolveYtDlpPath();
        if (string.IsNullOrEmpty(ytDlp))
        {
            await _engineManager.DownloadOrUpdateYtDlpAsync(effectiveProxy, null, ct).ConfigureAwait(false);
            ytDlp = _engineManager.ResolveYtDlpPath()
                ?? throw new InvalidOperationException("yt-dlp engine is unavailable.");
        }

        var ffmpeg = _engineManager.ResolveFfmpegPath();
        Directory.CreateDirectory(job.OutputDirectory);

        var psi = CreateBaseProcessInfo(ytDlp);
        psi.ArgumentList.Add("--newline");
        psi.ArgumentList.Add("--no-warnings");
        psi.ArgumentList.Add("--ignore-errors");
        psi.ArgumentList.Add("--restrict-filenames");
        psi.ArgumentList.Add("--embed-metadata");
        psi.ArgumentList.Add("--progress-template");
        psi.ArgumentList.Add("download:LIVEN_PROG|%(progress._percent_str)s|%(progress._speed_str)s");
        psi.ArgumentList.Add("--print");
        psi.ArgumentList.Add("after_move:LIVEN_FILE|%(filepath)s");

        if (!string.IsNullOrEmpty(ffmpeg))
        {
            psi.ArgumentList.Add("--ffmpeg-location");
            psi.ArgumentList.Add(Path.GetDirectoryName(ffmpeg)!);
        }

        AddYouTubeClientArgs(psi, platform, config);
        AddProxyArgs(psi, effectiveProxy);

        if (job.Mode == "audio")
        {
            var audioExt = job.QualityPreset.ToLowerInvariant() switch
            {
                var q when q.Contains("m4a") => "m4a",
                var q when q.Contains("opus") => "opus",
                _ => "mp3"
            };
            psi.ArgumentList.Add("-x");
            psi.ArgumentList.Add("--audio-format");
            psi.ArgumentList.Add(audioExt);
            psi.ArgumentList.Add("--audio-quality");
            psi.ArgumentList.Add("0");
            if (!string.IsNullOrEmpty(ffmpeg))
                psi.ArgumentList.Add("--embed-thumbnail");
        }
        else
        {
            var fmt = BuildVideoFormatSelector(job.QualityPreset, platform);
            psi.ArgumentList.Add("-f");
            psi.ArgumentList.Add(fmt);
            if (!string.IsNullOrEmpty(ffmpeg))
            {
                psi.ArgumentList.Add("--merge-output-format");
                psi.ArgumentList.Add("mp4");
            }
        }

        var template = Path.Combine(job.OutputDirectory, "%(title).120B [%(id)s].%(ext)s");
        psi.ArgumentList.Add("-o");
        psi.ArgumentList.Add(template);
        psi.ArgumentList.Add("--");
        psi.ArgumentList.Add(url);

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start yt-dlp.");
        using var reg = ct.Register(() => TryKill(proc));

        string? finalFilePath = null;
        var errBuilder = new StringBuilder();

        var errTask = Task.Run(async () =>
        {
            while (await proc.StandardError.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
            {
                if (!string.IsNullOrWhiteSpace(line))
                    errBuilder.AppendLine(line);
            }
        }, ct);

        while (await proc.StandardOutput.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            if (TryParseProgressLine(line, out var update))
            {
                if (!string.IsNullOrEmpty(update.DestinationPath))
                    finalFilePath = update.DestinationPath;
                progress.Report(update);
            }
        }

        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        try { await errTask.ConfigureAwait(false); } catch { }

        ct.ThrowIfCancellationRequested();

        if (proc.ExitCode != 0 && string.IsNullOrEmpty(finalFilePath))
            throw new InvalidOperationException(ExtractFriendlyError(errBuilder.ToString()));

        return finalFilePath;
    }

    public static string BuildVideoFormatSelector(string qualityPreset, string platform)
    {
        if (platform.Equals("TikTok", StringComparison.OrdinalIgnoreCase))
            return "best[format_note!*=watermark][ext=mp4]/best[ext=mp4]/best";

        var maxHeight = qualityPreset switch
        {
            var q when q.Contains("2160") || q.Contains("4K") => 2160,
            var q when q.Contains("1440") => 1440,
            var q when q.Contains("1080") => 1080,
            var q when q.Contains("720") => 720,
            var q when q.Contains("480") => 480,
            var q when q.Contains("360") => 360,
            _ => 0
        };

        return maxHeight > 0
            ? $"bestvideo[height<={maxHeight}]+bestaudio/best[height<={maxHeight}]/best"
            : "bestvideo+bestaudio/best";
    }

    public static bool TryParseProgressLine(string line, out ProgressUpdate update)
    {
        update = default!;
        if (string.IsNullOrWhiteSpace(line))
            return false;

        if (line.StartsWith("LIVEN_PROG|", StringComparison.Ordinal))
        {
            var parts = line.Split('|');
            if (parts.Length >= 3)
            {
                var pctStr = parts[1].Trim().TrimEnd('%');
                double.TryParse(pctStr, NumberStyles.Float, CultureInfo.InvariantCulture, out var pct);
                var speed = parts[2].Trim();
                if (speed.Equals("NA", StringComparison.OrdinalIgnoreCase) || speed.Equals("Unknown B/s", StringComparison.OrdinalIgnoreCase))
                    speed = string.Empty;
                update = new ProgressUpdate(Math.Clamp(pct, 0, 100), speed, false, null);
                return true;
            }
        }

        if (line.StartsWith("LIVEN_FILE|", StringComparison.Ordinal))
        {
            var path = line["LIVEN_FILE|".Length..].Trim();
            update = new ProgressUpdate(100, string.Empty, false, path);
            return true;
        }

        if (line.Contains("[Merger]", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("[ExtractAudio]", StringComparison.OrdinalIgnoreCase))
        {
            update = new ProgressUpdate(99, string.Empty, true, null);
            return true;
        }

        var fallbackMatch = ClassicProgressRegex().Match(line);
        if (fallbackMatch.Success &&
            double.TryParse(fallbackMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var p))
        {
            var spd = fallbackMatch.Groups[2].Success ? fallbackMatch.Groups[2].Value.Trim() : string.Empty;
            update = new ProgressUpdate(Math.Clamp(p, 0, 100), spd, false, null);
            return true;
        }

        return false;
    }

    private static ProcessStartInfo CreateBaseProcessInfo(string exePath)
    {
        var psi = new ProcessStartInfo(exePath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        // Force UTF-8 inside Python-based yt-dlp so Russian Windows errors never garble into '???'
        psi.Environment["PYTHONUTF8"] = "1";
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        return psi;
    }

    private static void AddYouTubeClientArgs(ProcessStartInfo psi, string platform, DownloaderConfig config)
    {
        if (platform == "YouTube" && config.YouTubeMethod == YouTubeDownloadMethod.YtDlpAndroid)
        {
            psi.ArgumentList.Add("--extractor-args");
            psi.ArgumentList.Add("youtube:player_client=android,web");
        }
    }

    private static void AddProxyArgs(ProcessStartInfo psi, ProxySettings effectiveProxy)
    {
        var proxyUri = effectiveProxy.ToProxyUri(includeCredentials: true);
        if (!string.IsNullOrEmpty(proxyUri))
        {
            psi.ArgumentList.Add("--proxy");
            psi.ArgumentList.Add(proxyUri);
        }
    }

    private static void TryKill(Process proc)
    {
        try
        {
            if (!proc.HasExited)
                proc.Kill(entireProcessTree: true);
        }
        catch { }
    }

    private static string? GetString(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string FormatDuration(double seconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return ts.TotalHours >= 1 ? ts.ToString(@"hh\:mm\:ss") : ts.ToString(@"mm\:ss");
    }

    private static string ExtractFriendlyError(string stderr)
    {
        if (string.IsNullOrWhiteSpace(stderr))
            return "Download failed";
        var lines = stderr.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var errLine = lines.LastOrDefault(l => l.Contains("ERROR:", StringComparison.OrdinalIgnoreCase)) ?? lines[^1];
        return errLine.Replace("ERROR:", "").Trim();
    }

    [GeneratedRegex(@"\[download\]\s+(\d+(?:\.\d+)?)%(?:\s+of\s+\S+\s+at\s+(\S+))?", RegexOptions.IgnoreCase)]
    private static partial Regex ClassicProgressRegex();
}
