using LuminaDesk.Services;

namespace LuminaDesk;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\LuminaDesk_SingleInstance_v1";

    [STAThread]
    private static int Main(string[] args)
    {
        // Zero-WebView2 native supervisor mode: waits for Explorer, launches LuminaDesk UI,
        // and guarantees taskbar/desktop-icon restoration + crash recovery.
        if (args.Any(a => string.Equals(a, "--watchdog", StringComparison.OrdinalIgnoreCase)))
        {
            return WatchdogSupervisor.Run();
        }

        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            return 0;
        }

        ApplicationConfiguration.Initialize();
        using var hub = new StateHub();
        Application.Run(hub);
        return 0;
    }
}
