using System.Runtime.InteropServices;
using System.Text;

namespace LuminaDesk;

public sealed class DesktopCanvasForm : WebSurfaceForm
{
    private IntPtr _desktopOwner = IntPtr.Zero;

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

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        AttachToDesktopOwner();
    }

    public void AttachToDesktopOwner()
    {
        if (!IsHandleCreated || IsDisposed) return;
        var owner = FindDesktopShellOwner();
        if (owner != IntPtr.Zero && owner != _desktopOwner)
        {
            _desktopOwner = owner;
            SetWindowLongPtr(Handle, GWLP_HWNDPARENT, owner);
        }
    }

    public void SyncToPrimaryMonitor()
    {
        var screen = Screen.PrimaryScreen;
        if (screen is null) return;
        Bounds = screen.Bounds;
        AttachToDesktopOwner();
        SendToDesktopBottom();
    }

    public void EnsureVisibleOnWinD()
    {
        if (!IsHandleCreated || IsDisposed) return;
        AttachToDesktopOwner();
        if (IsIconic(Handle))
        {
            ShowWindow(Handle, SW_RESTORE);
        }
        if (IsDesktopForeground())
        {
            SetWindowPos(
                Handle,
                HWND_TOP,
                Bounds.Left,
                Bounds.Top,
                Bounds.Width,
                Bounds.Height,
                SWP_NOACTIVATE | SWP_NOSIZE | SWP_NOMOVE | SWP_SHOWWINDOW);
        }
    }

    public void SendToDesktopBottom()
    {
        if (!IsHandleCreated || IsDisposed) return;
        if (IsDesktopForeground())
        {
            // During Win+D / Show Desktop, stay directly above Progman/WorkerW
            SetWindowPos(
                Handle,
                HWND_TOP,
                Bounds.Left,
                Bounds.Top,
                Bounds.Width,
                Bounds.Height,
                SWP_NOACTIVATE | SWP_NOSIZE | SWP_NOMOVE);
            return;
        }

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
        AttachToDesktopOwner();
        BackdropController.ExtendTransparentFrame(Handle);
        SendToDesktopBottom();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_WINDOWPOSCHANGING && m.LParam != IntPtr.Zero)
        {
            var wp = Marshal.PtrToStructure<WINDOWPOS>(m.LParam);
            if (!IsDesktopForeground())
            {
                // Keep Bento Desktop Canvas behind all normal app windows, while never burying it under Progman on Win+D
                wp.hwndInsertAfter = HWND_BOTTOM;
                wp.flags &= ~SWP_NOZORDER;
                Marshal.StructureToPtr(wp, m.LParam, false);
            }
        }
        else if (m.Msg == WM_SYSCOMMAND && ((m.WParam.ToInt32() & 0xFFF0) == SC_MINIMIZE))
        {
            return; // Never minimize on Win+D / Show Desktop.
        }
        else if (m.Msg == WM_DISPLAYCHANGE)
        {
            SyncToPrimaryMonitor();
        }

        base.WndProc(ref m);
    }

    private static bool IsDesktopForeground()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        var sb = new StringBuilder(64);
        GetClassName(fg, sb, sb.Capacity);
        var cls = sb.ToString();
        return cls.Equals("Progman", StringComparison.OrdinalIgnoreCase) ||
               cls.Equals("WorkerW", StringComparison.OrdinalIgnoreCase);
    }

    private static IntPtr FindDesktopShellOwner()
    {
        var progman = FindWindow("Progman", null);
        if (progman != IntPtr.Zero &&
            FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
        {
            return progman;
        }

        IntPtr found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            if (FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            {
                found = hwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        return found != IntPtr.Zero ? found : progman;
    }

    private static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
    {
        return IntPtr.Size == 8
            ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong)
            : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;
    private static readonly IntPtr HWND_BOTTOM = new(1);
    private const int GWLP_HWNDPARENT = -8;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WM_WINDOWPOSCHANGING = 0x0046;
    private const int WM_SYSCOMMAND = 0x0112;
    private const int WM_DISPLAYCHANGE = 0x007E;
    private const int SC_MINIMIZE = 0xF020;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const int SW_RESTORE = 9;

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
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "SetWindowLong")] private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")] private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
}
