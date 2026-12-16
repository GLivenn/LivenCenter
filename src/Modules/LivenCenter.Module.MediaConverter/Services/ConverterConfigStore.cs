using System.Text.Json;
using LivenCenter.Module.MediaConverter.Models;

namespace LivenCenter.Module.MediaConverter.Services;

public sealed class ConverterConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _configPath;
    private readonly object _gate = new();

    public ConverterConfig Config { get; private set; }

    public ConverterConfigStore(string moduleDirectory)
    {
        Directory.CreateDirectory(moduleDirectory);
        _configPath = Path.Combine(moduleDirectory, "config.json");
        Config = Load();
    }

    public void Save()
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

    private ConverterConfig Load()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var parsed = JsonSerializer.Deserialize<ConverterConfig>(File.ReadAllText(_configPath), JsonOptions);
                if (parsed != null) return parsed;
            }
        }
        catch { }

        var defaults = new ConverterConfig();
        try { File.WriteAllText(_configPath, JsonSerializer.Serialize(defaults, JsonOptions)); } catch { }
        return defaults;
    }
}
