namespace LivenCenter.Module.MediaConverter.Models;

public enum MediaKind
{
    Unknown = 0,
    Image = 1,
    Video = 2,
    Audio = 3
}

public enum ConversionQuality
{
    High = 0,
    Balanced = 1,
    Compact = 2
}

public enum ConversionStatus
{
    Pending = 0,
    Queued = 1,
    Converting = 2,
    Completed = 3,
    Failed = 4,
    Cancelled = 5
}

public sealed record TargetFormatOption(
    string Id,
    string Label,
    string Extension,
    MediaKind OutputKind)
{
    public override string ToString() => Label;
}

public sealed record ConversionProgressInfo(
    double Percent,
    bool IsIndeterminate,
    string DetailRu,
    string DetailEn);

public sealed class ConverterConfig
{
    /// <summary>
    /// If true, converted files are saved directly next to the source file.
    /// If false, saved into CustomOutputDirectory.
    /// </summary>
    public bool SaveNextToSource { get; set; } = true;

    public string CustomOutputDirectory { get; set; } = string.Empty;

    public ConversionQuality DefaultQuality { get; set; } = ConversionQuality.High;

    /// <summary>
    /// Safe default: OFF (auto-appends _1, _2 instead of overwriting existing files).
    /// </summary>
    public bool OverwriteExisting { get; set; } = false;

    public bool UseGlobalProxy { get; set; } = true;
}
