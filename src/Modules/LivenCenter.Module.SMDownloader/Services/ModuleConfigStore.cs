using System.Text.Json;
using LivenCenter.Module.SMDownloader.Models;

namespace LivenCenter.Module.SMDownloader.Services;

public sealed class ModuleConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _configPath;
    private readonly string _historyPath;
    private readonly object _gate = new();

    public DownloaderConfig Config { get; private set; }

    public ModuleConfigStore(string moduleDirectory)
    {
        Directory.CreateDirectory(moduleDirectory);
        _configPath = Path.Combine(moduleDirectory, "config.json");
        _historyPath = Path.Combine(moduleDirectory, "history.json");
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

    public List<DownloadJob> LoadHistory()
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(_historyPath))
                {
                    var items = JsonSerializer.Deserialize<List<DownloadJob>>(File.ReadAllText(_historyPath), JsonOptions);
                    if (items != null)
                        return items;
                }
            }
            catch { }
            return new List<DownloadJob>();
        }
    }

    public void SaveHistory(IEnumerable<DownloadJob> items)
    {
        lock (_gate)
        {
            try
            {
                var list = items.Take(100).ToList();
                var tmp = _historyPath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(list, JsonOptions));
                File.Move(tmp, _historyPath, overwrite: true);
            }
            catch { }
        }
    }

    public void ClearHistoryFile()
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(_historyPath))
                    File.Delete(_historyPath);
            }
            catch { }
        }
    }

    private DownloaderConfig LoadConfig()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var cfg = JsonSerializer.Deserialize<DownloaderConfig>(File.ReadAllText(_configPath), JsonOptions);
                if (cfg != null)
                {
                    if (string.IsNullOrWhiteSpace(cfg.OutputDirectory))
                        cfg.OutputDirectory = DownloaderConfig.GetDefaultDownloadsFolder();
                    cfg.MaxConcurrentDownloads = Math.Clamp(cfg.MaxConcurrentDownloads, 1, 4);
                    return cfg;
                }
            }
        }
        catch { }

        var defaults = new DownloaderConfig();
        try
        {
            File.WriteAllText(_configPath, JsonSerializer.Serialize(defaults, JsonOptions));
        }
        catch { }
        return defaults;
    }
}
