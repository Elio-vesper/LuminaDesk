using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace LuminaDesk.Services;

public sealed class ShellVisibilityService
{
    // Each lease contains only Explorer windows that were visible before this process
    // changed them. A session-specific journal lets our supervisor undo *our* changes.
    private readonly object _gate = new();
    private readonly Dictionary<long, uint> _leases = new();
    private bool _weHidTaskbar;
    private bool _wantDesktopIconsHidden;
    private static readonly int CurrentSessionId = ReadSession();
    private static int ReadSession() { using var p = Process.GetCurrentProcess(); return p.SessionId; }
    private static string _recoveryToken = Guid.NewGuid().ToString("N");
    public static void SetRecoveryToken(string token)
    {
        if (!Guid.TryParseExact(token, "N", out _)) throw new ArgumentException(nameof(token));
        _recoveryToken = token;
    }
    private static string LeaseFile(int owner, string token) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LuminaDesk", $"shell-{CurrentSessionId}-{owner}-{token}.json");

    private bool SaveLeases()
    {
        try
        {
            var path = LeaseFile(Environment.ProcessId, _recoveryToken);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (_leases.Count == 0) { File.Delete(path); return true; }
            File.WriteAllText(path + ".tmp", System.Text.Json.JsonSerializer.Serialize(_leases));
            File.Move(path + ".tmp", path, true);
            return true;
        }
        catch { return false; }
    }

    private static IEnumerable<IntPtr> Taskbars()
    {
        var primary = FindWindow("Shell_TrayWnd", null);
        if (primary != IntPtr.Zero) yield return primary;
        IntPtr previous = IntPtr.Zero;
        while ((previous = FindWindowEx(IntPtr.Zero, previous, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
            yield return previous;
    }

    private void ApplyOwnedVisibility(IntPtr hwnd, bool hide)
    {
        if (hwnd == IntPtr.Zero || GetWindowThreadProcessId(hwnd, out var pid) == 0) return;
        long key = hwnd.ToInt64();
        bool owned = _leases.TryGetValue(key, out uint owner) && owner == pid;
        if (hide)
        {
            if (!IsWindowVisible(hwnd)) return;
            if (!owned)
            {
                _leases[key] = pid;
                if (!SaveLeases()) { _leases.Remove(key); return; } // no recoverable baseline, do not hide
            }
            ShowWindowAsync(hwnd, SW_HIDE);
        }
        else if (owned)
        {
            // Always post SHOW, including when an earlier HIDE is still in Explorer's queue.
            if (ShowWindowAsync(hwnd, SW_SHOW)) { _leases.Remove(key); SaveLeases(); }
        }
    }

    public static void RestoreOwnedWindows(int owner, string token)
    {
        try
        {
            if (!Guid.TryParseExact(token, "N", out _)) return;
            string path = LeaseFile(owner, token);
            if (!File.Exists(path)) return;
            var leases = System.Text.Json.JsonSerializer.Deserialize<Dictionary<long, uint>>(File.ReadAllText(path));
            if (leases is null) return;
            bool allPosted = true;
            foreach (var hwnd in Taskbars().Append(FindDesktopListView()))
            {
                if (hwnd != IntPtr.Zero && leases.TryGetValue(hwnd.ToInt64(), out uint expected)
                    && GetWindowThreadProcessId(hwnd, out uint actual) != 0 && actual == expected)
                    allPosted &= ShowWindowAsync(hwnd, SW_SHOW);
            }
            if (allPosted) File.Delete(path);
        }
        catch { }
    }

    public static bool ShouldRehideTaskbar(bool weHidTaskbar, bool taskbarVisible, string? foregroundClass)
    {
        if (!weHidTaskbar || !taskbarVisible) return false;
        if (string.Equals(foregroundClass, "Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    public static bool ShouldRehideDesktopIcons(bool wantHidden, bool iconsCurrentlyVisible)
    {
        return wantHidden && iconsCurrentlyVisible;
    }

    public void EnforceDesktopIconsHiddenIfNeeded()
    {
        if (!_wantDesktopIconsHidden) return;
        try
        {
            if (ShouldRehideDesktopIcons(_wantDesktopIconsHidden, AreNativeDesktopIconsVisible()))
            {
                SetNativeDesktopIconsHidden(true);
            }
        }
        catch
        {
            // Keep resilient.
        }
    }

    public void EnforceTaskbarHiddenIfNeeded()
    {
        if (!_weHidTaskbar) return;
        try
        {
            var primary = FindWindow("Shell_TrayWnd", null);
            if (primary == IntPtr.Zero || !IsWindowVisible(primary)) return;

            var fg = GetForegroundWindow();
            string fgClass = "";
            if (fg != IntPtr.Zero)
            {
                var sb = new StringBuilder(64);
                GetClassName(fg, sb, sb.Capacity);
                fgClass = sb.ToString();
            }

            if (ShouldRehideTaskbar(_weHidTaskbar, taskbarVisible: true, fgClass))
            {
                SetNativeTaskbarHidden(true);
            }
        }
        catch
        {
            // Keep resilient.
        }
    }

    public void SetNativeTaskbarHidden(bool hidden)
    {
        lock (_gate)
        {
            _weHidTaskbar = hidden;
            foreach (var hwnd in Taskbars()) ApplyOwnedVisibility(hwnd, hidden);
        }
    }

    public bool AreNativeDesktopIconsVisible()
    {
        var listView = FindDesktopListView();
        return listView != IntPtr.Zero && IsWindowVisible(listView);
    }

    public void SetNativeDesktopIconsHidden(bool hidden)
    {
        lock (_gate)
        {
            _wantDesktopIconsHidden = hidden;
            // Explicit show/hide, never Explorer's persistent, non-idempotent View-menu toggle.
            ApplyOwnedVisibility(FindDesktopListView(), hidden);
        }
    }

    public void ToggleNativeDesktopIcons() => SetNativeDesktopIconsHidden(AreNativeDesktopIconsVisible());

    public void RestoreAll()
    {
        SetNativeTaskbarHidden(false);
        SetNativeDesktopIconsHidden(false);
    }

    public void ForceRestoreNativeShell() => RestoreAll();

    public void LockWorkstation()
    {
        LockWorkStation();
    }

    public void SleepWorkstation()
    {
        try
        {
            Application.SetSuspendState(PowerState.Suspend, false, false);
        }
        catch
        {
            // Ignore power state refusal.
        }
    }

    public void RestartWorkstation()
    {
        RestoreAll();
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "shutdown.exe",
                Arguments = "/r /t 0",
                CreateNoWindow = true,
                UseShellExecute = false,
            });
        }
        catch
        {
            // Ignore.
        }
    }

    public void ShutdownWorkstation()
    {
        RestoreAll();
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "shutdown.exe",
                Arguments = "/s /t 0",
                CreateNoWindow = true,
                UseShellExecute = false,
            });
        }
        catch
        {
            // Ignore.
        }
    }

    public void OpenNativeStartMenu()
    {
        try
        {
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }
        catch
        {
            // Ignore.
        }
    }

    public void OpenTaskManager()
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = "taskmgr.exe", UseShellExecute = true });
        }
        catch
        {
            // Ignore.
        }
    }

    private static IntPtr FindShellDefView()
    {
        var progman = FindWindow("Progman", null);
        if (progman != IntPtr.Zero)
        {
            var view = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view != IntPtr.Zero) return view;
        }

        IntPtr found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            var view = FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view != IntPtr.Zero)
            {
                found = view;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static IntPtr FindDesktopListView()
    {
        var defView = FindShellDefView();
        if (defView == IntPtr.Zero) return IntPtr.Zero;
        return FindWindowEx(defView, IntPtr.Zero, "SysListView32", "FolderView");
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    private const int SW_HIDE = 0;
    private const int SW_SHOW = 5;
    private const byte VK_LWIN = 0x5B;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool LockWorkStation();
    [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
