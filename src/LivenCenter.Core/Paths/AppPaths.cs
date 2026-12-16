namespace LivenCenter.Core.Paths;

/// <summary>
/// Resolves portable paths next to LivenCenter.exe (Data/ and Modules/),
/// with automatic fallback to %LOCALAPPDATA%\LivenCenter when the app folder is read-only (e.g. Program Files).
/// </summary>
public sealed class AppPaths
{
    public string BaseDirectory { get; }
    public string StorageRoot { get; }
    public string DataDirectory { get; }
    public string ModulesDirectory { get; }
    public string SettingsFilePath { get; }
    public string LogFilePath { get; }
    public bool IsPortableMode { get; }

    public AppPaths(string? baseDirectoryOverride = null)
    {
        BaseDirectory = baseDirectoryOverride ?? AppContext.BaseDirectory;
        IsPortableMode = CanWriteDirectory(BaseDirectory);

        StorageRoot = IsPortableMode
            ? BaseDirectory
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LivenCenter");

        DataDirectory = Path.Combine(StorageRoot, "Data");
        ModulesDirectory = Path.Combine(StorageRoot, "Modules");
        SettingsFilePath = Path.Combine(DataDirectory, "settings.json");
        LogFilePath = Path.Combine(DataDirectory, "liven.log");

        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(ModulesDirectory);
    }

    private static bool CanWriteDirectory(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, $".liven_write_test_{Guid.NewGuid():N}");
            using (File.Create(probe)) { }
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
