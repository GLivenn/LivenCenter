using LivenCenter.Module.MediaConverter.Models;

namespace LivenCenter.Module.MediaConverter.Services;

/// <summary>
/// Authoritative media classification & valid cross-format target catalog
/// supporting Photo -> Photo, Video -> Video/GIF/Audio, and Audio -> Audio.
/// </summary>
public static class FormatCatalog
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".tif", ".tiff", ".ico", ".avif", ".heic", ".heif", ".tga", ".jfif"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".webm", ".mov", ".avi", ".flv", ".wmv", ".m4v", ".ts", ".mts", ".3gp", ".ogv", ".gif"
    };

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".flac", ".ogg", ".m4a", ".opus", ".aac", ".wma", ".aiff", ".aif", ".alac"
    };

    public static IReadOnlyList<TargetFormatOption> ImageTargets { get; } = new[]
    {
        new TargetFormatOption("png",  "PNG",  ".png",  MediaKind.Image),
        new TargetFormatOption("jpg",  "JPG",  ".jpg",  MediaKind.Image),
        new TargetFormatOption("webp", "WEBP", ".webp", MediaKind.Image),
        new TargetFormatOption("bmp",  "BMP",  ".bmp",  MediaKind.Image),
        new TargetFormatOption("tiff", "TIFF", ".tiff", MediaKind.Image),
        new TargetFormatOption("ico",  "ICO",  ".ico",  MediaKind.Image),
        new TargetFormatOption("avif", "AVIF", ".avif", MediaKind.Image)
    };

    public static IReadOnlyList<TargetFormatOption> AudioTargets { get; } = new[]
    {
        new TargetFormatOption("mp3",  "MP3",  ".mp3",  MediaKind.Audio),
        new TargetFormatOption("wav",  "WAV",  ".wav",  MediaKind.Audio),
        new TargetFormatOption("flac", "FLAC", ".flac", MediaKind.Audio),
        new TargetFormatOption("ogg",  "OGG",  ".ogg",  MediaKind.Audio),
        new TargetFormatOption("m4a",  "M4A",  ".m4a",  MediaKind.Audio),
        new TargetFormatOption("opus", "OPUS", ".opus", MediaKind.Audio),
        new TargetFormatOption("aac",  "AAC",  ".aac",  MediaKind.Audio)
    };

    public static IReadOnlyList<TargetFormatOption> VideoTargets { get; } = new[]
    {
        new TargetFormatOption("mp4",  "MP4",  ".mp4",  MediaKind.Video),
        new TargetFormatOption("mkv",  "MKV",  ".mkv",  MediaKind.Video),
        new TargetFormatOption("webm", "WEBM", ".webm", MediaKind.Video),
        new TargetFormatOption("mov",  "MOV",  ".mov",  MediaKind.Video),
        new TargetFormatOption("avi",  "AVI",  ".avi",  MediaKind.Video),
        new TargetFormatOption("gif",  "GIF",  ".gif",  MediaKind.Video)
    };

    public static IReadOnlyList<TargetFormatOption> VideoAndAudioTargets { get; } =
        VideoTargets.Concat(AudioTargets).ToArray();

    public static IReadOnlyList<string> AllSupportedFilePatterns { get; } =
        ImageExtensions.Concat(VideoExtensions).Concat(AudioExtensions)
            .Select(e => "*" + e)
            .ToArray();

    public static MediaKind DetectKind(string filePath)
    {
        var ext = Path.GetExtension(filePath);
        if (string.IsNullOrWhiteSpace(ext)) return MediaKind.Unknown;
        if (ImageExtensions.Contains(ext)) return MediaKind.Image;
        if (VideoExtensions.Contains(ext)) return MediaKind.Video;
        if (AudioExtensions.Contains(ext)) return MediaKind.Audio;
        return MediaKind.Unknown;
    }

    public static IReadOnlyList<TargetFormatOption> GetTargetsFor(MediaKind inputKind) => inputKind switch
    {
        MediaKind.Image => ImageTargets,
        MediaKind.Audio => AudioTargets,
        MediaKind.Video => VideoAndAudioTargets,
        _ => Array.Empty<TargetFormatOption>()
    };

    /// <summary>
    /// Picks the most intuitive default output format that differs from the input extension
    /// (e.g. .mp4 -> MP3, .mkv/.mov -> MP4, .jpg/.jpeg -> PNG, .png -> WEBP, .mp3 -> WAV).
    /// </summary>
    public static TargetFormatOption GetSmartDefaultTarget(string filePath, MediaKind kind)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var targets = GetTargetsFor(kind);

        var preferredId = kind switch
        {
            MediaKind.Image => ext is ".jpg" or ".jpeg" or ".jfif" ? "png"
                : ext == ".png" ? "webp"
                : "png",
            MediaKind.Video => ext == ".mp4" ? "mp3" : "mp4",
            MediaKind.Audio => ext == ".mp3" ? "wav" : "mp3",
            _ => "mp4"
        };

        return targets.FirstOrDefault(t => t.Id.Equals(preferredId, StringComparison.OrdinalIgnoreCase))
            ?? targets[0];
    }

    public static bool IsImageThumbnailSupported(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        return ext is ".jpg" or ".jpeg" or ".png" or ".bmp" or ".webp" or ".gif" or ".ico";
    }
}
