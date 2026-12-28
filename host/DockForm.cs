using System.Runtime.InteropServices;
using LuminaDesk.Services;

namespace LuminaDesk;

public sealed class DockForm : WebSurfaceForm
{
    private long _startOpenedAtTick;
    private int _lastItemCount;

    public bool StartMenuOpen { get; private set; }
    public event Action? StartMenuDeactivated;

    public DockForm()
    {
        TopMost = true;
    }

    protected override bool ShowWithoutActivation => !StartMenuOpen;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    public void SyncGeometry(int itemCount)
    {
        _lastItemCount = itemCount;
        var screen = Screen.PrimaryScreen;
        if (screen is null || IsDisposed) return;

        float dpiScale = DeviceDpi / 96f;
        int baseLogicalW = Math.Max(280, (itemCount + 1) * 58 + 72);
        if (StartMenuOpen)
        {
            baseLogicalW = Math.Max(baseLogicalW, 430);
        }
        int logicalW = Math.Clamp(baseLogicalW, 280, (int)(screen.Bounds.Width / dpiScale * 0.92));
        int logicalH = StartMenuOpen ? 516 : 104;
        int physW = (int)Math.Round(logicalW * dpiScale);
        int physH = (int)Math.Round(logicalH * dpiScale);
        int left = screen.Bounds.Left + (screen.Bounds.Width - physW) / 2;
        int top = screen.Bounds.Bottom - physH;

        uint flags = SWP_NOOWNERZORDER;
        if (!StartMenuOpen) flags |= SWP_NOACTIVATE;

        SetWindowPos(Handle, HWND_TOPMOST, left, top, physW, physH, flags);
        BackdropController.ExtendTransparentFrame(Handle);
    }

    public void SetStartMenuOpen(bool open, int itemCount)
    {
        if (IsDisposed) return;
        StartMenuOpen = open;

        int exStyle = GetWindowLong(Handle, GWL_EXSTYLE);
        if (open) exStyle &= ~WS_EX_NOACTIVATE;
        else exStyle |= WS_EX_NOACTIVATE;
        SetWindowLong(Handle, GWL_EXSTYLE, exStyle);

        SyncGeometry(itemCount);
        if (open)
        {
            if (!Visible)
            {
                ShowWindow(Handle, SW_SHOW);
                Visible = true;
            }
            _startOpenedAtTick = Environment.TickCount64;
            RunningAppsService.ForceFocusWindow(Handle);
        }
    }

    public void SetDockVisible(bool show, int itemCount)
    {
        if (IsDisposed) return;
        if (show)
        {
            SyncGeometry(itemCount);
            if (!Visible)
            {
                ShowWindow(Handle, StartMenuOpen ? SW_SHOW : SW_SHOWNOACTIVATE);
                Visible = true;
            }
        }
        else if (Visible && !StartMenuOpen)
        {
            Hide();
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_ACTIVATE)
        {
            int low = m.WParam.ToInt32() & 0xFFFF;
            if (low == WA_INACTIVE && StartMenuOpen &&
                Environment.TickCount64 - _startOpenedAtTick > 220)
            {
                SetStartMenuOpen(false, _lastItemCount);
                StartMenuDeactivated?.Invoke();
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
    private const int SW_SHOW = 5;
    private const int WM_ACTIVATE = 0x0006;
    private const int WA_INACTIVE = 0;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
