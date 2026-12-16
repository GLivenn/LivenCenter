using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using LivenCenter.Core.Modules;

namespace LivenCenter.App;

internal static partial class Program
{
    private const string MutexName = "Local\\LivenCenter_SingleInstance_Mutex_v1";
    private const string WakeEventName = "Local\\LivenCenter_WakeInstance_Event_v1";

    [STAThread]
    public static void Main(string[] args)
    {
        // Fast-path headless elevated worker for Boost module:
        // Skips SingleInstanceMutex and Avalonia UI so UAC shows "LivenCenter" (never "Windows PowerShell"),
        // runs pure native C#/Win32 tweaks in milliseconds, and exits immediately.
        if (args.Contains("--boost-worker", StringComparer.OrdinalIgnoreCase))
        {
            Environment.ExitCode = RunBoostWorkerMode(args);
            return;
        }

        var bypassSingleInstance = args.Contains("--smoke-test", StringComparer.OrdinalIgnoreCase);

        if (!bypassSingleInstance && OperatingSystem.IsWindows())
        {
            using var mutex = new Mutex(true, MutexName, out var createdNew);
            if (!createdNew)
            {
                // Signal existing tray instance to restore its window
                try
                {
                    using var existingEvent = EventWaitHandle.OpenExisting(WakeEventName);
                    existingEvent.Set();
                }
                catch { }
                return;
            }

            using var wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);
            App.SingleInstanceMutex = mutex;
            App.SingleInstanceWakeEvent = wakeEvent;
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    private static int RunBoostWorkerMode(string[] args)
    {
        string? planPath = null;
        string? resultPath = null;
        string? progressPath = null;

        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--plan", StringComparison.OrdinalIgnoreCase))
                planPath = args[i + 1];
            else if (args[i].Equals("--result", StringComparison.OrdinalIgnoreCase))
                resultPath = args[i + 1];
            else if (args[i].Equals("--progress", StringComparison.OrdinalIgnoreCase))
                progressPath = args[i + 1];
        }

        if (string.IsNullOrWhiteSpace(planPath) || string.IsNullOrWhiteSpace(resultPath))
            return 2;

        // Security boundary: only permit work files inside a dedicated liven_boost_<32-hex> job directory
        if (!IsValidBoostJobFile(planPath, "plan.json") ||
            !IsValidBoostJobFile(resultPath, "result.json") ||
            (!string.IsNullOrWhiteSpace(progressPath) && !IsValidBoostJobFile(progressPath, "progress.log")))
        {
            return 4;
        }

        var planDir = Path.GetDirectoryName(Path.GetFullPath(planPath));
        var resultDir = Path.GetDirectoryName(Path.GetFullPath(resultPath));
        if (!string.Equals(planDir, resultDir, StringComparison.OrdinalIgnoreCase))
            return 4;

        try
        {
            var planInfo = new FileInfo(planPath);
            if (!planInfo.Exists || planInfo.Length > 4 * 1024 * 1024)
            {
                WriteWorkerBootstrapError(resultPath, "Boost plan file is missing or exceeds size limit.");
                return 5;
            }

            // Security boundary: ONLY load Boost module DLL from trusted LivenCenter installation directories
            // (never from CLI arguments!)
            var boostDllPath = ResolveTrustedBoostModulePath();
            if (boostDllPath == null)
            {
                WriteWorkerBootstrapError(resultPath, "Boost module assembly was not found in Modules/Boost.");
                return 6;
            }

            var alc = new ModuleLoadContext(boostDllPath);
            try
            {
                var asm = alc.LoadAssemblyFromBytes(boostDllPath);
                var executorType = asm.GetType("LivenCenter.Module.Boost.Services.BoostWorkerExecutor", throwOnError: false);
                var runMethod = executorType?.GetMethod("RunFromFiles", new[] { typeof(string), typeof(string), typeof(string) });
                if (runMethod == null)
                {
                    WriteWorkerBootstrapError(resultPath, "BoostWorkerExecutor.RunFromFiles entry point was not found.");
                    return 7;
                }

                var ret = runMethod.Invoke(null, new object?[] { planPath, resultPath, progressPath });
                return ret is int code ? code : 0;
            }
            finally
            {
                try { alc.Unload(); } catch { }
            }
        }
        catch (Exception ex)
        {
            var inner = ex.InnerException ?? ex;
            WriteWorkerBootstrapError(resultPath, $"Boost worker bootstrap error: {inner.Message}");
            return 1;
        }
    }

    private static string? ResolveTrustedBoostModulePath()
    {
        var portableCandidate = Path.Combine(AppContext.BaseDirectory, "Modules", "Boost", "LivenCenter.Module.Boost.dll");
        if (File.Exists(portableCandidate))
            return portableCandidate;

        var localAppCandidate = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LivenCenter", "Modules", "Boost", "LivenCenter.Module.Boost.dll");
        if (File.Exists(localAppCandidate))
            return localAppCandidate;

        return null;
    }

    private static bool IsValidBoostJobFile(string path, string expectedFileName)
    {
        try
        {
            var full = Path.GetFullPath(path);
            if (!string.Equals(Path.GetFileName(full), expectedFileName, StringComparison.OrdinalIgnoreCase))
                return false;
            var dirName = Path.GetFileName(Path.GetDirectoryName(full) ?? string.Empty);
            return BoostJobDirRegex().IsMatch(dirName);
        }
        catch
        {
            return false;
        }
    }

    private static void WriteWorkerBootstrapError(string resultPath, string message)
    {
        try
        {
            var payload = new
            {
                Success = false,
                WasCancelledByUser = false,
                RestorePointCreated = false,
                RequiresReboot = false,
                AppliedCount = 0,
                Message = message,
                Errors = new[] { message }
            };
            File.WriteAllText(resultPath, JsonSerializer.Serialize(payload), new UTF8Encoding(false));
        }
        catch { }
    }

    [GeneratedRegex(@"^liven_boost_[0-9a-fA-F]{32}$")]
    private static partial Regex BoostJobDirRegex();
}
