using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using LivenCenter.Module.MediaConverter.Models;
using LivenCenter.SDK;

namespace LivenCenter.Module.MediaConverter.Services;

/// <summary>
/// Local offline media conversion engine powered by verified FFmpeg.
/// Supports Video -> Video/GIF/Audio, Audio -> Audio, and Image -> Image (with alpha compositing & ICO scaling).
/// Uses ProcessStartInfo.ArgumentList strictly (zero cmd.exe shell injection).
/// </summary>
public sealed partial class MediaConversionEngine
{
    private readonly IHostContext _host;
    private readonly FfmpegEngineLocator _locator;

    public MediaConversionEngine(IHostContext host, FfmpegEngineLocator locator)
    {
        _host = host;
        _locator = locator;
    }

    /// <summary>
    /// Computes a safe, collision-free output path based on user config (never overwrites source file).
    /// </summary>
    public static string ResolveOutputPath(string inputPath, TargetFormatOption target, ConverterConfig config)
    {
        var targetDir = !config.SaveNextToSource && !string.IsNullOrWhiteSpace(config.CustomOutputDirectory)
            ? config.CustomOutputDirectory.Trim()
            : (Path.GetDirectoryName(inputPath) ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));

        Directory.CreateDirectory(targetDir);

        var baseName = Path.GetFileNameWithoutExtension(inputPath);
        var ext = target.Extension.StartsWith('.') ? target.Extension : "." + target.Extension;
        var candidate = Path.Combine(targetDir, baseName + ext);

        // Never overwrite the exact source file itself, even if OverwriteExisting is true!
        var isSameAsInput = Path.GetFullPath(candidate).Equals(Path.GetFullPath(inputPath), StringComparison.OrdinalIgnoreCase);

        if (!isSameAsInput && (config.OverwriteExisting || !File.Exists(candidate)))
            return candidate;

        for (var i = 1; i < 10000; i++)
        {
            var numbered = Path.Combine(targetDir, $"{baseName}_{i}{ext}");
            if (!File.Exists(numbered) &&
                !Path.GetFullPath(numbered).Equals(Path.GetFullPath(inputPath), StringComparison.OrdinalIgnoreCase))
            {
                return numbered;
            }
        }

        return Path.Combine(targetDir, $"{baseName}_{Guid.NewGuid():N}{ext}");
    }

    /// <summary>
    /// Builds safe, vetted FFmpeg CLI arguments for all supported Image, Audio, and Video conversions.
    /// </summary>
    public static List<string> BuildFfmpegArguments(
        string inputPath,
        string outputPath,
        MediaKind inputKind,
        TargetFormatOption target,
        ConversionQuality quality)
    {
        var args = new List<string>
        {
            "-hide_banner",
            "-y",
            "-i", inputPath
        };

        var fmt = target.Id.ToLowerInvariant();

        // 1. IMAGE OUTPUTS
        if (target.OutputKind == MediaKind.Image)
        {
            args.Add("-frames:v");
            args.Add("1");
            if (fmt is "png" or "jpg" or "jpeg" or "bmp" or "tiff")
                args.AddRange(["-update", "1"]);

            switch (fmt)
            {
                case "png":
                    args.AddRange(["-c:v", "png"]);
                    break;

                case "jpg":
                case "jpeg":
                    // Composite alpha cleanly over white background so transparent PNG/WEBP never turns black
                    args.AddRange([
                        "-vf", "format=rgba,split[fg][bg];[bg]drawbox=c=white:t=fill[w];[w][fg]overlay=shortest=1,format=yuvj420p",
                        "-q:v", quality switch { ConversionQuality.High => "2", ConversionQuality.Balanced => "5", _ => "9" }
                    ]);
                    break;

                case "webp":
                    args.AddRange([
                        "-c:v", "libwebp",
                        "-quality", quality switch { ConversionQuality.High => "92", ConversionQuality.Balanced => "80", _ => "65" }
                    ]);
                    break;

                case "bmp":
                    args.AddRange([
                        "-vf", "format=rgba,split[fg][bg];[bg]drawbox=c=white:t=fill[w];[w][fg]overlay=shortest=1,format=bgr24",
                        "-c:v", "bmp"
                    ]);
                    break;

                case "tiff":
                    args.AddRange(["-c:v", "tiff"]);
                    break;

                case "ico":
                    // Windows ICO max dimension is 256x256
                    args.AddRange([
                        "-vf", "scale='min(256,iw)':'min(256,ih)':force_original_aspect_ratio=decrease"
                    ]);
                    break;

                case "avif":
                    args.AddRange([
                        "-c:v", "libaom-av1",
                        "-still-picture", "1",
                        "-crf", quality switch { ConversionQuality.High => "24", ConversionQuality.Balanced => "32", _ => "40" },
                        "-b:v", "0"
                    ]);
                    break;
            }

            args.Add(outputPath);
            return args;
        }

        // 2. AUDIO OUTPUTS (from either Audio or Video source!)
        if (target.OutputKind == MediaKind.Audio)
        {
            args.Add("-vn"); // strip video stream cleanly when extracting audio from mp4/mkv/mov!
            var bitrate = quality switch
            {
                ConversionQuality.High => "320k",
                ConversionQuality.Balanced => "192k",
                _ => "128k"
            };

            switch (fmt)
            {
                case "mp3":
                    args.AddRange(["-c:a", "libmp3lame", "-b:a", bitrate]);
                    break;
                case "wav":
                    args.AddRange(["-c:a", "pcm_s16le"]);
                    break;
                case "flac":
                    args.AddRange(["-c:a", "flac"]);
                    break;
                case "ogg":
                    args.AddRange(["-c:a", "libvorbis", "-q:a", quality switch { ConversionQuality.High => "7", ConversionQuality.Balanced => "5", _ => "3" }]);
                    break;
                case "m4a":
                case "aac":
                    args.AddRange(["-c:a", "aac", "-b:a", bitrate]);
                    break;
                case "opus":
                    var opusBitrate = quality switch { ConversionQuality.High => "192k", ConversionQuality.Balanced => "128k", _ => "96k" };
                    args.AddRange(["-c:a", "libopus", "-b:a", opusBitrate]);
                    break;
            }

            args.AddRange(["-progress", "pipe:1", "-nostats", outputPath]);
            return args;
        }

        // 3. VIDEO OUTPUTS
        var crf = quality switch { ConversionQuality.High => "18", ConversionQuality.Balanced => "23", _ => "28" };
        var audioBr = quality switch { ConversionQuality.High => "256k", ConversionQuality.Balanced => "192k", _ => "128k" };

        switch (fmt)
        {
            case "mp4":
            case "mov":
                args.AddRange([
                    "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2",
                    "-c:v", "libx264", "-preset", "medium", "-crf", crf, "-pix_fmt", "yuv420p",
                    "-c:a", "aac", "-b:a", audioBr,
                    "-movflags", "+faststart"
                ]);
                break;

            case "mkv":
                args.AddRange([
                    "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2",
                    "-c:v", "libx264", "-preset", "medium", "-crf", crf, "-pix_fmt", "yuv420p",
                    "-c:a", "aac", "-b:a", audioBr
                ]);
                break;

            case "webm":
                var vp9Crf = quality switch { ConversionQuality.High => "24", ConversionQuality.Balanced => "30", _ => "36" };
                args.AddRange([
                    "-c:v", "libvpx-vp9", "-crf", vp9Crf, "-b:v", "0", "-row-mt", "1",
                    "-c:a", "libopus", "-b:a", "128k"
                ]);
                break;

            case "avi":
                var mpegQ = quality switch { ConversionQuality.High => "3", ConversionQuality.Balanced => "5", _ => "8" };
                args.AddRange(["-c:v", "mpeg4", "-q:v", mpegQ, "-c:a", "libmp3lame", "-b:a", audioBr]);
                break;

            case "gif":
                var gifWidth = quality switch { ConversionQuality.High => "720", ConversionQuality.Balanced => "540", _ => "400" };
                var gifFps = quality switch { ConversionQuality.High => "15", ConversionQuality.Balanced => "12", _ => "10" };
                args.AddRange([
                    "-vf", $"fps={gifFps},scale='min({gifWidth},iw)':-1:flags=lanczos,split[s0][s1];[s0]palettegen[p];[s1][p]paletteuse"
                ]);
                break;
        }

        args.AddRange(["-progress", "pipe:1", "-nostats", outputPath]);
        return args;
    }

    public async Task<string> ConvertFileAsync(
        string inputPath,
        MediaKind inputKind,
        TargetFormatOption target,
        ConversionQuality quality,
        ConverterConfig config,
        IProgress<ConversionProgressInfo>? progress,
        CancellationToken ct = default)
    {
        if (!File.Exists(inputPath))
            throw new FileNotFoundException("Исходный файл не найден.", inputPath);

        var ffmpegPath = await _locator.EnsureFfmpegInstalledAsync(config.UseGlobalProxy, progress, ct).ConfigureAwait(false);
        var outputPath = ResolveOutputPath(inputPath, target, config);

        // Probe duration for video/audio so progress bar shows exact 0..100%!
        TimeSpan? totalDuration = null;
        if (inputKind is MediaKind.Video or MediaKind.Audio)
            totalDuration = await ProbeDurationAsync(inputPath, ct).ConfigureAwait(false);

        progress?.Report(new ConversionProgressInfo(
            target.OutputKind == MediaKind.Image ? 35 : 0,
            target.OutputKind == MediaKind.Image || !totalDuration.HasValue,
            $"Конвертация в {target.Label}...",
            $"Converting to {target.Label}..."));

        var args = BuildFfmpegArguments(inputPath, outputPath, inputKind, target, quality);
        var psi = new ProcessStartInfo(ffmpegPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Не удалось запустить ffmpeg.exe.");
        using var killReg = ct.Register(() => TryKill(proc));

        var stderrLines = new List<string>();
        var currentSpeed = string.Empty;
        long outTimeUs = 0;

        // Read stderr concurrently (captures Duration fallback & error messages cleanly)
        var stderrTask = Task.Run(async () =>
        {
            while (await proc.StandardError.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    stderrLines.Add(line);
                    if (stderrLines.Count > 40)
                        stderrLines.RemoveAt(0);
                }

                if (!totalDuration.HasValue)
                {
                    var m = DurationRegex().Match(line);
                    if (m.Success && TimeSpan.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out var parsed) && parsed.TotalSeconds > 0)
                        totalDuration = parsed;
                }
            }
        }, ct);

        // Read structured `-progress pipe:1` key=value stream
        var stdoutTask = Task.Run(async () =>
        {
            while (await proc.StandardOutput.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
            {
                if (line.StartsWith("out_time_us=", StringComparison.Ordinal))
                {
                    long.TryParse(line["out_time_us=".Length..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out outTimeUs);
                }
                else if (line.StartsWith("speed=", StringComparison.Ordinal))
                {
                    currentSpeed = line["speed=".Length..].Trim();
                }
                else if (line.StartsWith("progress=", StringComparison.Ordinal))
                {
                    var state = line["progress=".Length..].Trim();
                    if (state == "end")
                    {
                        progress?.Report(new ConversionProgressInfo(100, false, "Готово", "Done"));
                    }
                    else if (totalDuration.HasValue && totalDuration.Value.TotalMicroseconds > 0 && outTimeUs > 0)
                    {
                        var pct = Math.Clamp(outTimeUs / totalDuration.Value.TotalMicroseconds * 100.0, 0, 99);
                        var speedSuffix = !string.IsNullOrWhiteSpace(currentSpeed) && currentSpeed != "N/A" ? $" · {currentSpeed}" : string.Empty;
                        progress?.Report(new ConversionProgressInfo(
                            pct, false,
                            $"Конвертация · {(int)Math.Round(pct)}%{speedSuffix}",
                            $"Converting · {(int)Math.Round(pct)}%{speedSuffix}"));
                    }
                }
            }
        }, ct);

        try
        {
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryKill(proc);
            TryDeletePartial(outputPath, inputPath);
            throw;
        }

        if (proc.ExitCode != 0 || !File.Exists(outputPath))
        {
            TryDeletePartial(outputPath, inputPath);
            var errMsg = ExtractMeaningfulFfmpegError(stderrLines);
            _host.LogError("MediaConverter", $"FFmpeg failed ({proc.ExitCode}) on '{Path.GetFileName(inputPath)}': {errMsg}");
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(errMsg)
                ? $"FFmpeg завершился с кодом {proc.ExitCode}."
                : errMsg);
        }

        progress?.Report(new ConversionProgressInfo(100, false, "Готово", "Done"));
        _host.LogInfo("MediaConverter", $"Converted '{Path.GetFileName(inputPath)}' -> '{Path.GetFileName(outputPath)}'");
        return outputPath;
    }

    private async Task<TimeSpan?> ProbeDurationAsync(string inputPath, CancellationToken ct)
    {
        var ffprobe = _locator.ResolveFfprobe();
        if (string.IsNullOrEmpty(ffprobe))
            return null;

        try
        {
            var psi = new ProcessStartInfo(ffprobe)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-v");
            psi.ArgumentList.Add("error");
            psi.ArgumentList.Add("-show_entries");
            psi.ArgumentList.Add("format=duration");
            psi.ArgumentList.Add("-of");
            psi.ArgumentList.Add("default=noprint_wrappers=1:nokey=1");
            psi.ArgumentList.Add(inputPath);

            using var proc = Process.Start(psi);
            if (proc == null) return null;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);

            var raw = (await proc.StandardOutput.ReadToEndAsync(linked.Token).ConfigureAwait(false)).Trim();
            await proc.WaitForExitAsync(linked.Token).ConfigureAwait(false);

            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var secs) && secs > 0)
                return TimeSpan.FromSeconds(secs);
        }
        catch { }

        return null;
    }

    private static string ExtractMeaningfulFfmpegError(List<string> stderrLines)
    {
        for (var i = stderrLines.Count - 1; i >= 0; i--)
        {
            var line = stderrLines[i].Trim();
            if (line.Length > 6 && !line.StartsWith("frame=", StringComparison.OrdinalIgnoreCase))
                return line;
        }
        return string.Empty;
    }

    private static void TryDeletePartial(string outputPath, string inputPath)
    {
        try
        {
            if (File.Exists(outputPath) &&
                !Path.GetFullPath(outputPath).Equals(Path.GetFullPath(inputPath), StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(outputPath);
            }
        }
        catch { }
    }

    private static void TryKill(Process proc)
    {
        try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
    }

    [GeneratedRegex(@"Duration:\s*(\d{2}:\d{2}:\d{2}(?:\.\d+)?)")]
    private static partial Regex DurationRegex();
}
