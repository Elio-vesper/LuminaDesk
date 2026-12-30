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

    public bool IsDesktopOccluded()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || _ownHwndsProvider().Contains(fg)) return false;

        var cls = GetClassNameString(fg);
        if (ShellClasses.Contains(cls)) return false;

        var screen = Screen.PrimaryScreen;
        if (screen is null) return false;
        if (IsZoomed(fg))
        {
            var fgScreen = Screen.FromHandle(fg);
            if (fgScreen.Primary) return true;
        }
        if (GetWindowRect(fg, out var rect))
        {
            var b = screen.Bounds;
            long interW = Math.Max(0, Math.Min(rect.Right, b.Right) - Math.Max(rect.Left, b.Left));
            long interH = Math.Max(0, Math.Min(rect.Bottom, b.Bottom) - Math.Max(rect.Top, b.Top));
            long screenArea = Math.Max(1L, (long)b.Width * b.Height);
            if (interW * interH >= screenArea * 68 / 100) return true;
        }
        return false;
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

    private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;
    private const int QUNS_PRESENTATION_MODE = 4;
    private const int GWL_STYLE = -16;
    private const int WS_CAPTION = 0x00C00000;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int pquns);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
}
