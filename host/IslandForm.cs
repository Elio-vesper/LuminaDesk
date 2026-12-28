using System.Runtime.InteropServices;
using System.Text;
using LuminaDesk.Services;

namespace LuminaDesk;

public sealed class IslandForm : WebSurfaceForm
{
    private uint _shellHookMsg;
    private bool _interactiveFocus;
    private long _interactiveOpenedAtTick;

    public event Action<string, string>? WindowFlashed;
    public event Action? DisplaySettingsChanged;
    public event Action? DrawerDeactivated;
    public event Action? SessionEnding;

    public void EnsureAboveTopBar()
    {
        if (IsDisposed || !IsHandleCreated || !Visible) return;
        SetWindowPos(
            Handle,
            HWND_TOPMOST,
            0,
            0,
            0,
            0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
    }

    public IslandForm()
    {
        TopMost = true;
        Size = new System.Drawing.Size(340, 56);
        var b = Screen.PrimaryScreen?.Bounds ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
        Location = new System.Drawing.Point(b.Left + (b.Width - Size.Width) / 2, b.Top + 4);
    }

    protected override bool ShowWithoutActivation => !_interactiveFocus;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _shellHookMsg = RegisterWindowMessage("SHELLHOOK");
        RegisterShellHookWindow(Handle);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        DeregisterShellHookWindow(Handle);
        base.OnHandleDestroyed(e);
    }

    public void ApplyWindowSync(
        int left,
        int top,
        int width,
        int height,
        bool visible,
        bool ignoreCursor,
        bool interactiveFocus,
        string backdropMode,
        int cornerRadiusPx,
        uint tintArgb)
    {
        if (IsDisposed) return;

        bool wasInteractive = _interactiveFocus;
        _interactiveFocus = interactiveFocus;

        int exStyle = GetWindowLong(Handle, GWL_EXSTYLE);
        exStyle |= WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
        if (ignoreCursor) exStyle |= WS_EX_TRANSPARENT;
        else exStyle &= ~WS_EX_TRANSPARENT;

        if (interactiveFocus) exStyle &= ~WS_EX_NOACTIVATE;
        else exStyle |= WS_EX_NOACTIVATE;

        SetWindowLong(Handle, GWL_EXSTYLE, exStyle);

        if (!visible)
        {
            if (Visible) Hide();
            return;
        }

        uint swpFlags = SWP_NOOWNERZORDER | SWP_SHOWWINDOW;
        if (!interactiveFocus) swpFlags |= SWP_NOACTIVATE;

        SetWindowPos(
            Handle,
            HWND_TOPMOST,
            left,
            top,
            Math.Max(2, width),
            Math.Max(2, height),
            swpFlags);

        BackdropController.ApplyBackdrop(
            Handle,
            backdropMode,
            Math.Max(2, width),
            Math.Max(2, height),
            cornerRadiusPx,
            tintArgb);

        if (!Visible) Show();

        if (interactiveFocus && !wasInteractive)
        {
            _interactiveOpenedAtTick = Environment.TickCount64;
            RunningAppsService.ForceFocusWindow(Handle);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (_shellHookMsg != 0 && m.Msg == (int)_shellHookMsg)
        {
            int code = m.WParam.ToInt32();
            if (code == HSHELL_FLASH && m.LParam != IntPtr.Zero && m.LParam != Handle)
            {
                GetWindowThreadProcessId(m.LParam, out var pid);
                if (pid > 0)
                {
                    var exePath = RunningAppsService.TryGetProcessPath((int)pid);
                    var title = GetTitle(m.LParam);
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        WindowFlashed?.Invoke(exePath, title);
                    }
                }
            }
        }
        else if (m.Msg == WM_ACTIVATE)
        {
            int low = m.WParam.ToInt32() & 0xFFFF;
            if (low == WA_INACTIVE && _interactiveFocus &&
                Environment.TickCount64 - _interactiveOpenedAtTick > 180)
            {
                DrawerDeactivated?.Invoke();
            }
        }
        else if (m.Msg == WM_DISPLAYCHANGE || m.Msg == WM_DPICHANGED)
        {
            DisplaySettingsChanged?.Invoke();
        }
        else if (m.Msg == WM_QUERYENDSESSION || m.Msg == WM_ENDSESSION)
        {
            SessionEnding?.Invoke();
        }

        base.WndProc(ref m);
    }

    private static string GetTitle(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_NOOWNERZORDER = 0x0200;
    private const int WM_ACTIVATE = 0x0006;
    private const int WA_INACTIVE = 0;
    private const int WM_QUERYENDSESSION = 0x0011;
    private const int WM_ENDSESSION = 0x0016;
    private const int WM_DISPLAYCHANGE = 0x007E;
    private const int WM_DPICHANGED = 0x02E0;
    private const int HSHELL_FLASH = 0x8006;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern bool RegisterShellHookWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool DeregisterShellHookWindow(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string lpString);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
}
