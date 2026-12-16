namespace LivenCenter.SDK;

public interface IHostContext
{
    /// <summary>
    /// Directory belonging strictly to this module (e.g. Modules/SMDownloader).
    /// Module settings (config.json) and engine tools live inside this directory.
    /// </summary>
    string ModuleDirectory { get; }

    /// <summary>
    /// Current global proxy settings configured in LivenCenter Settings.
    /// </summary>
    ProxySettings CurrentProxy { get; }

    /// <summary>
    /// Active UI language code ("ru" or "en").
    /// </summary>
    string CurrentLanguage { get; }

    /// <summary>
    /// Current version of the LivenCenter host application.
    /// </summary>
    string HostVersion { get; }

    event EventHandler<ProxySettings>? ProxyChanged;
    event EventHandler<string>? LanguageChanged;

    HttpClient CreateHttpClient(bool useProxy = true, TimeSpan? timeout = null);

    /// <summary>
    /// Encrypts a secret (e.g. module-specific proxy password) using Windows DPAPI.
    /// </summary>
    string ProtectSecret(string? plainText);

    /// <summary>
    /// Decrypts a DPAPI-protected secret.
    /// </summary>
    string UnprotectSecret(string? storedValue);

    /// <summary>
    /// Asks the host window to open this module's settings modal overlay on top of the current view.
    /// </summary>
    void RequestOpenModuleSettings();

    void LogInfo(string source, string message);
    void LogError(string source, string message, Exception? ex = null);
}
