using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace LuminaDesk.Services;

public sealed class ShellVisibilityService
{
    private bool _weHidTaskbar;
    private bool _weHidDesktopIcons;
    private bool _wantDesktopIconsHidden;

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
        try
        {
            int cmd = hidden ? SW_HIDE : SW_SHOW;
            // Strictly use non-blocking ShowWindowAsync so hiding Shell_TrayWnd during Win+D
            // NEVER stalls explorer.exe's window-minimize animation or LuminaDesk's UI thread!
            var primary = FindWindow("Shell_TrayWnd", null);
            if (primary != IntPtr.Zero) ShowWindowAsync(primary, cmd);

            IntPtr secondary = IntPtr.Zero;
            while (true)
            {
                secondary = FindWindowEx(IntPtr.Zero, secondary, "Shell_SecondaryTrayWnd", null);
                if (secondary == IntPtr.Zero) break;
                ShowWindowAsync(secondary, cmd);
            }
            _weHidTaskbar = hidden;
        }
        catch
        {
            // Never crash on shell handle lookup failure.
        }
    }

    public bool AreNativeDesktopIconsVisible()
    {
        var listView = FindDesktopListView();
        return listView != IntPtr.Zero && IsWindowVisible(listView);
    }

    public void SetNativeDesktopIconsHidden(bool hidden)
    {
        _wantDesktopIconsHidden = hidden;
        try
        {
            var defView = FindShellDefView();
            var listView = FindDesktopListView();
            if (defView == IntPtr.Zero || listView == IntPtr.Zero) return;

            bool currentlyVisible = IsWindowVisible(listView);
            if (hidden && currentlyVisible)
            {
                // Use non-blocking PostMessage so booting Explorer never stalls LuminaDesk's UI thread.
                PostMessage(defView, WM_COMMAND, new IntPtr(TOGGLE_DESKTOP_ICONS_CMD), IntPtr.Zero);
                _weHidDesktopIcons = true;
            }
            else if (!hidden && !currentlyVisible)
            {
                PostMessage(defView, WM_COMMAND, new IntPtr(TOGGLE_DESKTOP_ICONS_CMD), IntPtr.Zero);
                _weHidDesktopIcons = false;
            }
        }
        catch
        {
            // Never throw.
        }
    }

    public void ToggleNativeDesktopIcons()
    {
        SetNativeDesktopIconsHidden(AreNativeDesktopIconsVisible());
    }

    public void RestoreAll()
    {
        if (_weHidTaskbar) SetNativeTaskbarHidden(false);
        if (_weHidDesktopIcons) SetNativeDesktopIconsHidden(false);
    }

    public void ForceRestoreNativeShell()
    {
        SetNativeTaskbarHidden(false);
        SetNativeDesktopIconsHidden(false);
    }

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
    private const uint WM_COMMAND = 0x0111;
    private const int TOGGLE_DESKTOP_ICONS_CMD = 0x7402;
    private const byte VK_LWIN = 0x5B;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool LockWorkStation();
    [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
