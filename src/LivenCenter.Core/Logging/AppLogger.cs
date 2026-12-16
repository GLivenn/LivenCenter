using LivenCenter.Core.Paths;
using LivenCenter.Core.Security;

namespace LivenCenter.Core.Logging;

public sealed class AppLogger
{
    private readonly string _logPath;
    private readonly object _gate = new();
    private const long MaxLogBytes = 1024 * 1024; // 1 MB cap

    public AppLogger(AppPaths paths)
    {
        _logPath = paths.LogFilePath;
    }

    public void Info(string source, string message) => Write("INFO", source, message, null);
    public void Warn(string source, string message) => Write("WARN", source, message, null);
    public void Error(string source, string message, Exception? ex = null) => Write("ERROR", source, message, ex);

    private void Write(string level, string source, string message, Exception? ex)
    {
        try
        {
            var safeMsg = SecretProtector.RedactSecrets(message);
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] [{source}] {safeMsg}";
            if (ex != null)
                line += Environment.NewLine + SecretProtector.RedactSecrets(ex.ToString());

            lock (_gate)
            {
                if (File.Exists(_logPath) && new FileInfo(_logPath).Length > MaxLogBytes)
                {
                    var backup = _logPath + ".old";
                    if (File.Exists(backup)) File.Delete(backup);
                    File.Move(_logPath, backup);
                }
                File.AppendAllText(_logPath, line + Environment.NewLine);
            }
        }
        catch
        {
            // Never throw from logging
        }
    }
}
