namespace LuminaDesk;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\LuminaDesk_SingleInstance_v1";

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        using var hub = new StateHub();
        Application.Run(hub);
    }
}
