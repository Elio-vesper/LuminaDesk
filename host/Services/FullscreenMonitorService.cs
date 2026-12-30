using System.Runtime.InteropServices;
using System.Text;

namespace LuminaDesk.Services;

public sealed record FullscreenState(bool IsFullscreen, bool IsPresentation);

public sealed class FullscreenMonitorService : IDisposable
{
    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow",
    };

    private readonly Func<HashSet<IntPtr>> _ownHwndsProvider;
    private readonly System.Threading.Timer _timer;
    private FullscreenState _last = new(false, false);
    private int _sessionInteractive = 1;
    private bool _disposed;

    public event Action<FullscreenState>? Changed;

    public FullscreenMonitorService(Func<HashSet<IntPtr>> ownHwndsProvider)
    {
        _ownHwndsProvider = ownHwndsProvider;
        // Relaxed 3s safety reconciliation poll; real-time <60ms updates are driven by WinEventHookService.
        _timer = new System.Threading.Timer(_ => Poll(), null, 800, 3000);
    }

    public void SetSessionInteractive(bool interactive)
    {
        Volatile.Write(ref _sessionInteractive, interactive ? 1 : 0);
    }

    public void NotifyExternalEvent()
    {
        if (_disposed || Volatile.Read(ref _sessionInteractive) == 0) return;
        Poll();
    }

    public FullscreenState QueryNow()
    {
        bool isPresentation = false;
        bool qunsFullscreen = false;

        if (SHQueryUserNotificationState(out int state) == 0)
        {
            isPresentation = state == QUNS_PRESENTATION_MODE;
            qunsFullscreen = state == QUNS_RUNNING_D3D_FULL_SCREEN;
        }

        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || _ownHwndsProvider().Contains(fg))
        {
            return new FullscreenState(qunsFullscreen, isPresentation);
        }

        var cls = GetClassNameString(fg);
        if (ShellClasses.Contains(cls))
        {
            return new FullscreenState(false, isPresentation);
        }

        bool rectFullscreen = false;
        var screen = Screen.FromHandle(fg);
        if (screen.Primary && GetWindowRect(fg, out var rect))
        {
            int style = GetWindowLong(fg, GWL_STYLE);
            bool hasStandardCaption = (style & WS_CAPTION) == WS_CAPTION;
            var b = screen.Bounds;
            bool coversPrimary =
                rect.Left <= b.Left + 2 &&
                rect.Top <= b.Top + 2 &&
                rect.Right >= b.Right - 2 &&
                rect.Bottom >= b.Bottom - 2;
            // Reject ordinary maximized windows (including borderless Electron apps like Codex/VS Code)
            // when native taskbar is hidden — real fullscreen videos/games are un-maximized borderless popups.
            rectFullscreen = IsBorderlessFullscreenRect(coversPrimary, hasStandardCaption, IsZoomed(fg));
        }

        return new FullscreenState(qunsFullscreen || rectFullscreen, isPresentation);
    }

    public static bool IsScreenOccludedByAnyWindow(
        System.Drawing.Rectangle screenBounds,
        IEnumerable<(System.Drawing.Rectangle Rect, bool IsZoomed)> visibleWindows)
    {
        long screenArea = Math.Max(1L, (long)screenBounds.Width * screenBounds.Height);
        foreach (var (rect, isZoomed) in visibleWindows)
        {
            long interW = Math.Max(0, Math.Min(rect.Right, screenBounds.Right) - Math.Max(rect.Left, screenBounds.Left));
            long interH = Math.Max(0, Math.Min(rect.Bottom, screenBounds.Bottom) - Math.Max(rect.Top, screenBounds.Top));
            if (interW <= 0 || interH <= 0) continue;
            if (isZoomed && interW * interH >= screenArea * 50 / 100) return true;
            if (interW * interH >= screenArea * 75 / 100) return true;
        }
        return false;
    }

    public bool IsDesktopOccluded()
    {
        var screen = Screen.PrimaryScreen;
        if (screen is null) return false;
        var b = screen.Bounds;
        var ownHwnds = _ownHwndsProvider();

        // Walk top-level windows in Z-order from top down to Progman/WorkerW (Lively pattern).
        // If ANY visible, non-minimized, non-cloaked app window above the desktop is maximized
        // or covers >= 75% of the primary screen, pause desktop animation immediately—even if
        // a smaller dialog/chat window (like QQ) currently holds focus on top of it!
        bool occluded = false;
        EnumWindows((hwnd, _) =>
        {
            if (ownHwnds.Contains(hwnd)) return true;

            var cls = GetClassNameString(hwnd);
            if (string.Equals(cls, "Progman", StringComparison.OrdinalIgnoreCase))
            {
                return false; // Reached desktop layer (stop checking windows behind Progman)
            }
            if (ShellClasses.Contains(cls)) return true;
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd) || IsCloaked(hwnd)) return true;

            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            if ((exStyle & WS_EX_TOOLWINDOW) != 0) return true;

            if (GetWindowRect(hwnd, out var r))
            {
                var rect = new System.Drawing.Rectangle(r.Left, r.Top, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top));
                if (IsScreenOccludedByAnyWindow(b, new[] { (rect, IsZoomed(hwnd)) }))
                {
                    occluded = true;
                    return false;
                }
            }
            return true;
        }, IntPtr.Zero);

        return occluded;
    }

    private static bool IsCloaked(IntPtr hwnd)
    {
        int cloaked = 0;
        return DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0;
    }

    public static bool IsBorderlessFullscreenRect(bool coversPrimary, bool hasStandardCaption, bool isMaximized)
    {
        return coversPrimary && !hasStandardCaption && !isMaximized;
    }

    private void Poll()
    {
        if (_disposed || Volatile.Read(ref _sessionInteractive) == 0) return;
        try
        {
            var next = QueryNow();
            if (next != _last)
            {
                _last = next;
                Changed?.Invoke(next);
            }
        }
        catch
        {
            // Keep resilient.
        }
    }

    private static string GetClassNameString(IntPtr hwnd)
    {
        var sb = new StringBuilder(128);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;
    private const int QUNS_PRESENTATION_MODE = 4;
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int DWMWA_CLOAKED = 14;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int pquns);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
}
