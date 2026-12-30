using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LuminaDesk.Services;

/// <summary>
/// Ultra-lightweight, zero-WebView2 native supervisor (--watchdog mode) inspired by Seelen UI's
/// slu-service architecture:
/// 1. Waits cleanly for Windows Explorer (Shell_TrayWnd / Progman) before launching LuminaDesk UI.
/// 2. Monitors the UI process and automatically restores native taskbar + desktop icons on hard crash.
/// 3. Auto-restarts unexpected crashes with crash-loop protection (never restarts clean exits).
/// </summary>
public static class WatchdogSupervisor
{
    private const string WatchdogMutexName = @"Local\LuminaDesk_Watchdog_v1";
    private const int MaxRapidRestarts = 3;
    private const long RapidWindowMs = 60_000;

    public static bool ShouldRestartAfterExit(
        int exitCode,
        IReadOnlyList<long> recentCrashTimestampsMs,
        long nowMs,
        int maxRapidRestarts = MaxRapidRestarts,
        long windowMs = RapidWindowMs)
    {
        if (exitCode == 0) return false;
        int recentCount = 0;
        for (int i = 0; i < recentCrashTimestampsMs.Count; i++)
        {
            if (nowMs - recentCrashTimestampsMs[i] <= windowMs)
            {
                recentCount++;
            }
        }
        return recentCount < maxRapidRestarts;
    }

    private static string HealthName(string token, string part) => $@"Local\LuminaDesk_{token}_{part}";
    private static EventWaitHandle? _pulseFromUi;
    private static EventWaitHandle? _fallbackRequest;

    public static void ConnectHealth(string token)
    {
        if (!Guid.TryParseExact(token, "N", out _)) return;
        ShellVisibilityService.SetRecoveryToken(token);
        _pulseFromUi = EventWaitHandle.OpenExisting(HealthName(token, "pulse"));
        _fallbackRequest = EventWaitHandle.OpenExisting(HealthName(token, "fallback"));
    }

    public static bool UiPulse(bool serviceHealthy)
    {
        if (serviceHealthy) _pulseFromUi?.Set();
        return _fallbackRequest?.WaitOne(0) == true;
    }

    public static int CountMissedPulses(int missed, bool received, bool interactive, long pollGapMs)
        => received || !interactive || pollGapMs > 4_000 ? 0 : missed + 1;

    private static bool CanObserveInteractiveDesktop()
    {
        // Secure/locked/disconnected desktops are not evidence of a hung application.
        var desktop = OpenInputDesktop(0, false, 0x0001 /* DESKTOP_READOBJECTS */);
        if (desktop == IntPtr.Zero) return false;
        try
        {
            var name = new System.Text.StringBuilder(128);
            return GetUserObjectInformation(desktop, 2, name, name.Capacity * 2, out _)
                && string.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
        }
        finally { CloseDesktop(desktop); }
    }

    public static int Run()
    {
        using var mutex = new Mutex(initiallyOwned: true, WatchdogMutexName, out bool createdNew);
        if (!createdNew)
        {
            return 0;
        }

        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            return 1;
        }

        int sessionEndingFlag = 0;
        bool Ending() => Volatile.Read(ref sessionEndingFlag) != 0;
        SessionEndingEventHandler onSessionEnding = (_, _) =>
        {
            Interlocked.Exchange(ref sessionEndingFlag, 1);
        };
        SystemEvents.SessionEnding += onSessionEnding;

        try
        {
            Log("watchdog.start");
            WaitForNativeShell(TimeSpan.FromSeconds(15), Ending);
            if (Ending()) return 0;

            var crashHistory = new List<long>();
            while (!Ending())
            {
                string token = Guid.NewGuid().ToString("N");
                using var pulse = new EventWaitHandle(false, EventResetMode.AutoReset, HealthName(token, "pulse"));
                using var fallback = new EventWaitHandle(false, EventResetMode.ManualReset, HealthName(token, "fallback"));
                Process? child = null;
                try
                {
                    var start = new ProcessStartInfo { FileName = exePath, UseShellExecute = false,
                        WorkingDirectory = AppContext.BaseDirectory };
                    // 'dotnet LuminaDesk.dll' hosts this assembly inside dotnet.exe,
                    // whereas the packaged single-file/apphost can launch itself directly.
                    if (Path.GetFileNameWithoutExtension(exePath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                        start.ArgumentList.Add(typeof(WatchdogSupervisor).Assembly.Location);
                    start.ArgumentList.Add("--ui");
                    start.ArgumentList.Add(token);
                    child = Process.Start(start);
                }
                catch (Exception ex)
                {
                    Log($"watchdog.spawn.error: {ex.Message}");
                    return 1;
                }

                if (child is null) return 1;
                Log($"watchdog.child.started pid={child.Id}");

                int childId = child.Id;
                int missed = 0;
                bool sawPulse = false, fallbackSent = false;
                long previous = Environment.TickCount64;
                while (!child.WaitForExit(2_000))
                {
                    long nowTick = Environment.TickCount64;
                    bool received = pulse.WaitOne(0);
                    sawPulse |= received;
                    missed = CountMissedPulses(missed, received, !Ending() && (received || CanObserveInteractiveDesktop()), nowTick - previous);
                    previous = nowTick;
                    // More time on cold boot. Never kill a hung program or applications it launched.
                    if (!fallbackSent && missed >= (sawPulse ? 20 : 60))
                    {
                        fallbackSent = true;
                        fallback.Set();
                        ShellVisibilityService.RestoreOwnedWindows(childId, token);
                        Log("watchdog.uiUnresponsive: restored owned shell windows; waiting for UI to exit");
                    }
                    if (Ending()) { ShellVisibilityService.RestoreOwnedWindows(childId, token); child.Dispose(); return 0; }
                }
                int exitCode = child.ExitCode;
                ShellVisibilityService.RestoreOwnedWindows(childId, token);
                child.Dispose();

                if (Ending() || exitCode == 0 || fallbackSent)
                {
                    Log($"watchdog.child.cleanExit code={exitCode}");
                    return 0;
                }

                Log($"watchdog.child.crashed code={exitCode} -> restoring native shell");

                long now = Environment.TickCount64;
                if (!ShouldRestartAfterExit(exitCode, crashHistory, now, MaxRapidRestarts, RapidWindowMs))
                {
                    Log("watchdog.crashLoop.halted (native shell restored safely)");
                    return exitCode;
                }

                crashHistory.Add(now);
                Thread.Sleep(1500);
            }
            return 0;
        }
        finally
        {
            SystemEvents.SessionEnding -= onSessionEnding;
        }
    }

    private static void WaitForNativeShell(TimeSpan timeout, Func<bool> shouldAbort)
    {
        var sw = Stopwatch.StartNew();
        while (!shouldAbort() && sw.Elapsed < timeout)
        {
            var tray = FindWindow("Shell_TrayWnd", null);
            var progman = FindWindow("Progman", null);
            if (tray != IntPtr.Zero && progman != IntPtr.Zero)
            {
                if (sw.ElapsedMilliseconds > 50)
                {
                    Log($"watchdog.shellReady waited={sw.ElapsedMilliseconds}ms");
                }
                return;
            }
            Thread.Sleep(80);
        }
        Log($"watchdog.shellWaitTimeout elapsed={sw.ElapsedMilliseconds}ms");
    }

    private static void Log(string line)
    {
        try
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LuminaDesk",
                "watchdog.log");
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(path) && new FileInfo(path).Length > 16_000)
            {
                File.WriteAllText(path, "");
            }
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {line}\n");
        }
        catch { }
    }

    [DllImport("user32.dll")] private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetUserObjectInformation(IntPtr h, int index, System.Text.StringBuilder value, int length, out int needed);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);
}
