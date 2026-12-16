using System.Text.Json;
using LivenCenter.Module.Boost.Models;

namespace LivenCenter.Module.Boost.Services;

public sealed class BoostConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _configPath;
    private readonly string _backupsDir;

    public BoostConfig Config { get; private set; }
    public string BackupsDirectory => _backupsDir;

    public BoostConfigStore(string moduleDirectory)
    {
        Directory.CreateDirectory(moduleDirectory);
        _configPath = Path.Combine(moduleDirectory, "config.json");
        _backupsDir = Path.Combine(moduleDirectory, "backups");
        Directory.CreateDirectory(_backupsDir);
        Config = LoadConfig();
    }

    private BoostConfig LoadConfig()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var loaded = JsonSerializer.Deserialize<BoostConfig>(File.ReadAllText(_configPath), JsonOptions);
                if (loaded != null)
                    return loaded;
            }
        }
        catch { }

        return new BoostConfig();
    }

    public void SaveConfig()
    {
        try
        {
            File.WriteAllText(_configPath, JsonSerializer.Serialize(Config, JsonOptions));
        }
        catch { }
    }

    public string SaveSnapshot(RollbackSnapshot snapshot)
    {
        Directory.CreateDirectory(_backupsDir);
        var safeId = SanitizeToken(snapshot.Id);
        var fileName = $"snapshot_{snapshot.CreatedAtUtc:yyyyMMdd_HHmmss}_{safeId}.json";
        var fullPath = Path.Combine(_backupsDir, fileName);
        File.WriteAllText(fullPath, JsonSerializer.Serialize(snapshot, JsonOptions));
        return fullPath;
    }

    public List<RollbackSnapshot> LoadSnapshots()
    {
        var list = new List<RollbackSnapshot>();
        if (!Directory.Exists(_backupsDir))
            return list;

        foreach (var file in Directory.EnumerateFiles(_backupsDir, "snapshot_*.json"))
        {
            try
            {
                var snap = JsonSerializer.Deserialize<RollbackSnapshot>(File.ReadAllText(file), JsonOptions);
                if (snap != null)
                    list.Add(snap);
            }
            catch { }
        }

        return list.OrderByDescending(s => s.CreatedAtUtc).ToList();
    }

    public bool DeleteSnapshot(string snapshotId)
    {
        var safeId = SanitizeToken(snapshotId);
        if (string.IsNullOrWhiteSpace(safeId) || !Directory.Exists(_backupsDir))
            return false;

        var fullRoot = Path.GetFullPath(_backupsDir);
        if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
            fullRoot += Path.DirectorySeparatorChar;

        foreach (var file in Directory.EnumerateFiles(_backupsDir, $"snapshot_*_{safeId}.json"))
        {
            var full = Path.GetFullPath(file);
            if (full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    File.Delete(full);
                    return true;
                }
                catch { }
            }
        }

        return false;
    }

    public static void ExportPreset(string filePath, BoostPresetFile preset)
    {
        var json = JsonSerializer.Serialize(preset, JsonOptions);
        File.WriteAllText(filePath, json);
    }

    public static BoostPresetFile ImportPreset(string filePath)
    {
        var raw = File.ReadAllText(filePath);
        var preset = JsonSerializer.Deserialize<BoostPresetFile>(raw, JsonOptions)
                     ?? throw new InvalidDataException("Invalid Boost preset JSON file.");
        preset.EnabledTweakIds ??= new List<string>();
        preset.EnabledTweakIds = preset.EnabledTweakIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return preset;
    }

    private static string SanitizeToken(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "snap";
        var chars = raw.Where(char.IsLetterOrDigit).Take(16).ToArray();
        return chars.Length > 0 ? new string(chars) : "snap";
    }
}
