using System.Runtime.InteropServices;

namespace LuminaDesk;

public sealed class DesktopCanvasForm : WebSurfaceForm
{
    public DesktopCanvasForm()
    {
        TopMost = false;
        SyncToPrimaryMonitor();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    public void SyncToPrimaryMonitor()
    {
        var screen = Screen.PrimaryScreen;
        if (screen is null) return;
        Bounds = screen.Bounds;
        SendToDesktopBottom();
    }

    public void SendToDesktopBottom()
    {
        if (!IsHandleCreated || IsDisposed) return;
        SetWindowPos(
            Handle,
            HWND_BOTTOM,
            Bounds.Left,
            Bounds.Top,
            Bounds.Width,
            Bounds.Height,
            SWP_NOACTIVATE | SWP_NOSIZE | SWP_NOMOVE);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        BackdropController.ExtendTransparentFrame(Handle);
        SendToDesktopBottom();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_WINDOWPOSCHANGING && m.LParam != IntPtr.Zero)
        {
            var wp = Marshal.PtrToStructure<WINDOWPOS>(m.LParam);
            wp.hwndInsertAfter = HWND_BOTTOM;
            wp.flags &= ~SWP_NOZORDER;
            Marshal.StructureToPtr(wp, m.LParam, false);
        }
        else if (m.Msg == WM_SYSCOMMAND && ((m.WParam.ToInt32() & 0xFFF0) == SC_MINIMIZE))
        {
            return; // Never minimize on Win+D / desktop minimize requests.
        }
        else if (m.Msg == WM_DISPLAYCHANGE)
        {
            SyncToPrimaryMonitor();
        }

        base.WndProc(ref m);
    }

    private static readonly IntPtr HWND_BOTTOM = new(1);
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WM_WINDOWPOSCHANGING = 0x0046;
    private const int WM_SYSCOMMAND = 0x0112;
    private const int WM_DISPLAYCHANGE = 0x007E;
    private const int SC_MINIMIZE = 0xF020;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
}
