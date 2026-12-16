using Avalonia;

namespace LivenCenter.App;

internal static class Program
{
    private const string MutexName = "Local\\LivenCenter_SingleInstance_Mutex_v1";
    private const string WakeEventName = "Local\\LivenCenter_WakeInstance_Event_v1";

    [STAThread]
    public static void Main(string[] args)
    {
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
}
