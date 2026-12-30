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

        bool sessionEnding = false;
        SessionEndingEventHandler onSessionEnding = (_, _) =>
        {
            sessionEnding = true;
            RestoreNativeShellSafe();
        };
        SystemEvents.SessionEnding += onSessionEnding;

        try
        {
            Log("watchdog.start");
            WaitForNativeShell(TimeSpan.FromSeconds(15), () => sessionEnding);
            if (sessionEnding) return 0;

            var crashHistory = new List<long>();
            while (!sessionEnding)
            {
                Process? child = null;
                try
                {
                    child = Process.Start(new ProcessStartInfo
                    {
                        FileName = exePath,
                        WorkingDirectory = Path.GetDirectoryName(exePath) ?? "",
                        UseShellExecute = false,
                    });
                }
                catch (Exception ex)
                {
                    Log($"watchdog.spawn.error: {ex.Message}");
                    return 1;
                }

                if (child is null) return 1;
                Log($"watchdog.child.started pid={child.Id}");

                child.WaitForExit();
                int exitCode = child.ExitCode;
                child.Dispose();

                if (sessionEnding || exitCode == 0)
                {
                    Log($"watchdog.child.cleanExit code={exitCode}");
                    return 0;
                }

                Log($"watchdog.child.crashed code={exitCode} -> restoring native shell");
                RestoreNativeShellSafe();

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

    private static void RestoreNativeShellSafe()
    {
        try
        {
            new ShellVisibilityService().ForceRestoreNativeShell();
        }
        catch { }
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

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);
}
