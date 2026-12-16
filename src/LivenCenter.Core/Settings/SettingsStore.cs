using System.Text.Json;
using System.Text.Json.Serialization;
using LivenCenter.Core.Paths;
using LivenCenter.Core.Security;
using LivenCenter.SDK;

namespace LivenCenter.Core.Settings;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly AppPaths _paths;
    private readonly object _gate = new();

    public AppSettings Current { get; private set; }

    public SettingsStore(AppPaths paths)
    {
        _paths = paths;
        Current = LoadInternal();
    }

    public ProxySettings GetActiveProxy()
    {
        lock (_gate)
        {
            var p = Current.Proxy;
            return new ProxySettings
            {
                Protocol = p.Protocol,
                Host = p.Host ?? string.Empty,
                Port = p.Port,
                Username = p.Username ?? string.Empty,
                Password = SecretProtector.Unprotect(p.ProtectedPassword)
            };
        }
    }

    public void UpdateProxy(ProxySettings proxy)
    {
        lock (_gate)
        {
            Current.Proxy = new StoredProxySettings
            {
                Protocol = proxy.Protocol,
                Host = proxy.Host.Trim(),
                Port = proxy.Port,
                Username = proxy.Username.Trim(),
                ProtectedPassword = SecretProtector.Protect(proxy.Password)
            };
            SaveInternal(Current);
        }
    }

    public void Save()
    {
        lock (_gate)
        {
            SaveInternal(Current);
        }
    }

    private AppSettings LoadInternal()
    {
        try
        {
            if (File.Exists(_paths.SettingsFilePath))
            {
                var json = File.ReadAllText(_paths.SettingsFilePath);
                var parsed = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (parsed != null)
                {
                    parsed.Proxy ??= new StoredProxySettings();
                    parsed.DisabledModules ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    return parsed;
                }
            }
        }
        catch
        {
            // Fall back cleanly to defaults if settings file is corrupted
        }

        var defaults = new AppSettings();
        SaveInternal(defaults);
        return defaults;
    }

    private void SaveInternal(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(_paths.DataDirectory);
            var tmpPath = _paths.SettingsFilePath + ".tmp";
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(tmpPath, json);
            File.Move(tmpPath, _paths.SettingsFilePath, overwrite: true);
        }
        catch
        {
            // Swallow transient disk contention
        }
    }
}
