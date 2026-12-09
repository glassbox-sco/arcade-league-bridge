using Avalonia;

namespace ArcadeLeagueBridge;

internal static class Program
{
    private const string InstanceMutexName = @"Local\ArcadeLeagueBridge.SingleInstance";
    internal const string ShowExistingEventName = @"Local\ArcadeLeagueBridge.ShowExisting";

    [STAThread]
    public static void Main(string[] args)
    {
        // Only one Bridge may own the global shortcut. A second launch (for example the
        // Start menu shortcut while the startup copy is already in the tray) asks the
        // running copy to show its window and then exits quietly.
        using var mutex = new Mutex(initiallyOwned: true, InstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            BridgeLog.Info("Bridge is already running; asking the running copy to show its window.");
            SignalExistingInstance();
            return;
        }

        BridgeLog.Info($"Bridge {typeof(Program).Assembly.GetName().Version} starting ({Environment.OSVersion}, {(Environment.Is64BitProcess ? "64" : "32")}-bit).");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            BridgeLog.Error("Unhandled exception (Bridge is closing)", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            BridgeLog.Error("Unobserved background task exception", e.Exception);
            e.SetObserved();
        };

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            try { mutex.ReleaseMutex(); } catch { /* Process is exiting. */ }
        }
    }

    private static void SignalExistingInstance()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            using var showEvent = EventWaitHandle.OpenExisting(ShowExistingEventName);
            showEvent.Set();
        }
        catch { /* The running copy may still be starting; nothing else to do. */ }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
