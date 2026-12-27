using System.Runtime.InteropServices;

namespace LuminaDesk;

public sealed class DockForm : WebSurfaceForm
{
    public DockForm()
    {
        TopMost = true;
    }

    protected override bool ShowWithoutActivation => true;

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
        var screen = Screen.PrimaryScreen;
        if (screen is null || IsDisposed) return;
        float dpiScale = DeviceDpi / 96f;
        int logicalW = Math.Clamp(Math.Max(240, itemCount * 58 + 56), 240, (int)(screen.Bounds.Width / dpiScale * 0.92));
        int physW = (int)Math.Round(logicalW * dpiScale);
        int physH = (int)Math.Round(104 * dpiScale);
        int left = screen.Bounds.Left + (screen.Bounds.Width - physW) / 2;
        int top = screen.Bounds.Bottom - physH;

        SetWindowPos(
            Handle,
            HWND_TOPMOST,
            left,
            top,
            physW,
            physH,
            SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        BackdropController.ExtendTransparentFrame(Handle);
    }

    public void SetDockVisible(bool show, int itemCount)
    {
        if (IsDisposed) return;
        if (show)
        {
            SyncGeometry(itemCount);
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
