using System.Runtime.InteropServices;
using LuminaDesk.Services;

namespace LuminaDesk;

public sealed class TopBarForm : WebSurfaceForm
{
    private bool _menuExpanded;
    private long _menuOpenedAtTick;

    public bool MenuExpanded => _menuExpanded;
    public event Action? MenuDeactivated;

    public TopBarForm()
    {
        TopMost = true;
    }

    protected override bool ShowWithoutActivation => !_menuExpanded;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    public void SetMenuExpanded(bool expanded)
    {
        if (IsDisposed) return;
        _menuExpanded = expanded;

        int exStyle = GetWindowLong(Handle, GWL_EXSTYLE);
        exStyle |= WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
        if (expanded) exStyle &= ~WS_EX_NOACTIVATE;
        else exStyle |= WS_EX_NOACTIVATE;
        SetWindowLong(Handle, GWL_EXSTYLE, exStyle);

        SyncGeometry();
        if (expanded)
        {
            _menuOpenedAtTick = Environment.TickCount64;
            RunningAppsService.ForceFocusWindow(Handle);
        }
    }

    public void SyncGeometry()
    {
        var screen = Screen.PrimaryScreen;
        if (screen is null || IsDisposed) return;
        float dpiScale = DeviceDpi / 96f;
        int w = _menuExpanded ? (int)Math.Round(260 * dpiScale) : screen.Bounds.Width;
        int h = (int)Math.Round((_menuExpanded ? 260 : 30) * dpiScale);
        uint flags = SWP_NOOWNERZORDER | (_menuExpanded ? 0u : SWP_NOACTIVATE);
        SetWindowPos(
            Handle,
            HWND_TOPMOST,
            screen.Bounds.Left,
            screen.Bounds.Top,
            w,
            h,
            flags);
        BackdropController.ExtendTransparentFrame(Handle);
    }

    public void SetBarVisible(bool show, Action? onShownAfterZOrder = null)
    {
        if (IsDisposed) return;
        if (show)
        {
            SyncGeometry();
            if (!Visible)
            {
                ShowWindow(Handle, SW_SHOWNOACTIVATE);
                Visible = true;
            }
            onShownAfterZOrder?.Invoke();
        }
        else if (Visible)
        {
            if (_menuExpanded) SetMenuExpanded(false);
            Hide();
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_ACTIVATE)
        {
            int low = m.WParam.ToInt32() & 0xFFFF;
            if (low == WA_INACTIVE && _menuExpanded &&
                Environment.TickCount64 - _menuOpenedAtTick > 180)
            {
                SetMenuExpanded(false);
                MenuDeactivated?.Invoke();
            }
        }
        base.WndProc(ref m);
    }

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_NOOWNERZORDER = 0x0200;
    private const int SW_SHOWNOACTIVATE = 4;
    private const int WM_ACTIVATE = 0x0006;
    private const int WA_INACTIVE = 0;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
