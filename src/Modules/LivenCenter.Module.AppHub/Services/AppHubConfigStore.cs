using System.Text.Json;
using LivenCenter.Module.AppHub.Models;

namespace LivenCenter.Module.AppHub.Services;

public sealed record StoredPresetInfo(string FilePath, AppPresetFile Preset);

public sealed class AppHubConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _configPath;
    private readonly string _presetsDir;
    private readonly object _gate = new();

    public AppHubConfig Config { get; private set; }

    public AppHubConfigStore(string moduleDirectory)
    {
        Directory.CreateDirectory(moduleDirectory);
        _configPath = Path.Combine(moduleDirectory, "config.json");
        _presetsDir = Path.Combine(moduleDirectory, "presets");
        Config = LoadConfig();
    }

    public void SaveConfig()
    {
        lock (_gate)
        {
            try
            {
                var tmp = _configPath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(Config, JsonOptions));
                File.Move(tmp, _configPath, overwrite: true);
            }
            catch { }
        }
    }

    public IReadOnlyList<StoredPresetInfo> ListLocalPresets()
    {
        var result = new List<StoredPresetInfo>();
        if (!Directory.Exists(_presetsDir))
            return result;

        foreach (var file in Directory.GetFiles(_presetsDir, "*.json").OrderByDescending(File.GetLastWriteTimeUtc))
        {
            try
            {
                var preset = ImportPreset(file);
                result.Add(new StoredPresetInfo(file, preset));
            }
            catch { }
        }
        return result;
    }

    public StoredPresetInfo SaveLocalPreset(AppPresetFile preset)
    {
        Directory.CreateDirectory(_presetsDir);
        var slug = SanitizeFileName(preset.Name);
        var path = Path.Combine(_presetsDir, $"{slug}.livenpreset.json");
        ExportPreset(path, preset);
        return new StoredPresetInfo(path, preset);
    }

    public void DeleteLocalPreset(string filePath)
    {
        try
        {
            var fullPresets = Path.GetFullPath(_presetsDir);
            if (!fullPresets.EndsWith(Path.DirectorySeparatorChar))
                fullPresets += Path.DirectorySeparatorChar;
            var fullTarget = Path.GetFullPath(filePath);
            if (fullTarget.StartsWith(fullPresets, StringComparison.OrdinalIgnoreCase) && File.Exists(fullTarget))
                File.Delete(fullTarget);
        }
        catch { }
    }

    public static void ExportPreset(string filePath, AppPresetFile preset)
    {
        var json = JsonSerializer.Serialize(preset, JsonOptions);
        File.WriteAllText(filePath, json);
    }

    public static AppPresetFile ImportPreset(string filePath)
    {
        var json = File.ReadAllText(filePath);
        var preset = JsonSerializer.Deserialize<AppPresetFile>(json, JsonOptions);
        if (preset == null || preset.Apps == null)
            throw new InvalidDataException("Invalid preset file format.");
        return preset;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string((name ?? string.Empty).Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim('.', ' ');
        return string.IsNullOrWhiteSpace(clean) ? $"preset_{DateTime.UtcNow:yyyyMMdd_HHmmss}" : clean;
    }

    private AppHubConfig LoadConfig()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var parsed = JsonSerializer.Deserialize<AppHubConfig>(File.ReadAllText(_configPath), JsonOptions);
                if (parsed != null)
                    return parsed;
            }
        }
        catch { }

        var defaults = new AppHubConfig();
        try { File.WriteAllText(_configPath, JsonSerializer.Serialize(defaults, JsonOptions)); } catch { }
        return defaults;
    }
}
