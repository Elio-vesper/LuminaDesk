using LuminaDesk.Services;

namespace LuminaDesk;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\LuminaDesk_SingleInstance_v1";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Any(a => a.Equals("--enable-startup", StringComparison.OrdinalIgnoreCase)))
        {
            try { StartupManager.SetEnabled(true); return 0; } catch { return 1; }
        }

        // Interactive double-click and the logon entry use exactly the same supervisor.
        // The token names an ephemeral heartbeat for only its directly-created child.
        if (args.Length != 2 || !args[0].Equals("--ui", StringComparison.OrdinalIgnoreCase)
            || !Guid.TryParseExact(args[1], "N", out _))
            return WatchdogSupervisor.Run();
        try { WatchdogSupervisor.ConnectHealth(args[1]); }
        catch (WaitHandleCannotBeOpenedException) { return 1; }

        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            return 0;
        }

        ApplicationConfiguration.Initialize();
        using var hub = new StateHub();
        Application.Run(hub);
        return Environment.ExitCode;
    }
}
