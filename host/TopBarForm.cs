using System.Runtime.InteropServices;

namespace LuminaDesk;

public sealed class TopBarForm : WebSurfaceForm
{
    private bool _menuExpanded;

    public bool MenuExpanded => _menuExpanded;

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
        _menuExpanded = expanded;
        SyncGeometry();
    }

    public void SyncGeometry()
    {
        var screen = Screen.PrimaryScreen;
        if (screen is null || IsDisposed) return;
        float dpiScale = DeviceDpi / 96f;
        int h = (int)Math.Round((_menuExpanded ? 260 : 30) * dpiScale);
        SetWindowPos(
            Handle,
            HWND_TOPMOST,
            screen.Bounds.Left,
            screen.Bounds.Top,
            screen.Bounds.Width,
            h,
            SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        BackdropController.ExtendTransparentFrame(Handle);
    }

    public void SetBarVisible(bool show)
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
        }
        else if (Visible)
        {
            Hide();
        }
    }

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_NOOWNERZORDER = 0x0200;
    private const int SW_SHOWNOACTIVATE = 4;

    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
