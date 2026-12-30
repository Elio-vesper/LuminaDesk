using System.Collections.Specialized;
using System.Runtime.InteropServices;

namespace LuminaDesk;

public readonly record struct DesktopZOrderPlacement(bool NeedsMove, IntPtr InsertAfter);

public sealed class DesktopCanvasForm : WebSurfaceForm
{
    private bool _inZSync;
    private bool _inputFocusMode;
    private IntPtr _cachedDesktopShell;

    public DesktopCanvasForm()
    {
        TopMost = false;
        // Avoid WinForms attaching an invisible ParkingWindow owner; WS_EX_TOOLWINDOW without
        // WS_EX_APPWINDOW still keeps this window out of both the Taskbar and Alt+Tab.
        ShowInTaskbar = true;
        SyncToPrimaryMonitor();
    }

    protected override bool ShowWithoutActivation => !_inputFocusMode;

    /// <summary>
    /// Switches WebView2 between opaque DirectComposition flip-model (when an opaque
    /// full-screen filmstrip/atmosphere covers 100% of the canvas) and transparent mode
    /// (when the native Windows wallpaper must show through).
    /// </summary>
    public void SetOpaqueBackdrop(bool opaque, Color? solidBg = null)
    {
        if (IsDisposed) return;
        var target = opaque ? (solidBg ?? Color.FromArgb(255, 14, 18, 28)) : Color.Transparent;
        try
        {
            if (WebView.DefaultBackgroundColor != target)
            {
                WebView.DefaultBackgroundColor = target;
            }
            if (opaque)
            {
                BackColor = target;
            }
        }
        catch
        {
            // Ignore transient initialization state before CoreWebView2 is ready.
        }
    }

    public void SetInputFocusMode(bool active)
    {
        if (IsDisposed || !IsHandleCreated) return;
        _inputFocusMode = active;
        int ex = GetWindowLong(Handle, GWL_EXSTYLE);
        if (active) ex &= ~WS_EX_NOACTIVATE;
        else ex |= WS_EX_NOACTIVATE;
        SetWindowLong(Handle, GWL_EXSTYLE, ex);
        if (active)
        {
            Services.RunningAppsService.ForceFocusWindow(Handle);
        }
    }

    /// <summary>
    /// Starts a genuine Windows OLE CF_HDROP (FileDrop) drag-and-drop session from the desktop canvas
    /// so files can be dragged directly onto WeChat, QQ, browsers, Explorer, or any Windows app.
    /// Uses Copy | Link (never Move) so sending a file never deletes the user's original desktop file.
    /// </summary>
    public bool StartNativeFileDrag(string fullPath, Action<bool>? onDragStateChanged = null)
    {
        if (IsDisposed || !IsHandleCreated || string.IsNullOrWhiteSpace(fullPath)) return false;
        if (!File.Exists(fullPath) && !Directory.Exists(fullPath)) return false;
        if ((GetAsyncKeyState(VK_LBUTTON) & 0x8000) == 0) return false;

        try
        {
            ReleaseCapture();
            var focused = GetFocus();
            if (focused != IntPtr.Zero)
            {
                PostMessage(focused, WM_CANCELMODE, IntPtr.Zero, IntPtr.Zero);
            }

            var dataObj = new DataObject();
            var files = new StringCollection { fullPath };
            dataObj.SetFileDropList(files);
            dataObj.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)));

            onDragStateChanged?.Invoke(true);
            try
            {
                DoDragDrop(dataObj, DragDropEffects.Copy | DragDropEffects.Link);
            }
            finally
            {
                onDragStateChanged?.Invoke(false);
            }
            return true;
        }
        catch
        {
            onDragStateChanged?.Invoke(false);
            return false;
        }
    }

    public bool CopyFileToClipboard(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath)) return false;
        if (!File.Exists(fullPath) && !Directory.Exists(fullPath)) return false;
        try
        {
            var files = new StringCollection { fullPath };
            Clipboard.SetFileDropList(files);
            return true;
        }
        catch
        {
            return false;
        }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            cp.ExStyle &= ~WS_EX_APPWINDOW;
            cp.Parent = IntPtr.Zero;
            return cp;
        }
    }

    public static DesktopZOrderPlacement ResolveDesktopZOrderPlacement(
        IntPtr selfHandle,
        IntPtr desktopShell,
        Func<IntPtr, IntPtr> getPrevWindow,
        Func<IntPtr, bool> isTopMostWindow)
    {
        if (desktopShell == IntPtr.Zero)
        {
            return new DesktopZOrderPlacement(true, HWND_BOTTOM);
        }

        var immediateAbove = getPrevWindow(desktopShell);
        if (immediateAbove == selfHandle)
        {
            return new DesktopZOrderPlacement(false, IntPtr.Zero);
        }

        if (immediateAbove == IntPtr.Zero || isTopMostWindow(immediateAbove))
        {
            // During Win+D / Show Desktop, Progman/WorkerW is raised directly beneath TopMost
            // overlays. Inserting our non-topmost canvas at HWND_TOP places it directly below
            // TopMost overlays (Island/TopBar/Dock) and directly above the desktop wallpaper.
            return new DesktopZOrderPlacement(true, HWND_TOP);
        }

        return new DesktopZOrderPlacement(true, immediateAbove);
    }

    public void SyncToPrimaryMonitor()
    {
        var screen = Screen.PrimaryScreen;
        if (screen is null) return;
        Bounds = screen.Bounds;
        SyncDesktopZOrder();
    }

    public void SyncDesktopZOrder()
    {
        if (!IsHandleCreated || IsDisposed || !Visible) return;

        if (IsIconic(Handle))
        {
            ShowWindow(Handle, SW_SHOWNOACTIVATE);
        }

        var desktopShell = FindDesktopShellWindow();
        var placement = ResolveDesktopZOrderPlacement(
            Handle,
            desktopShell,
            h => GetWindow(h, GW_HWNDPREV),
            IsTopMostWindow);

        if (!placement.NeedsMove) return;

        _inZSync = true;
        try
        {
            SetWindowPos(
                Handle,
                placement.InsertAfter,
                0,
                0,
                0,
                0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_ASYNCWINDOWPOS);
        }
        finally
        {
            _inZSync = false;
        }
    }

    public void SendToDesktopBottom() => SyncDesktopZOrder();

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        BackdropController.ExtendTransparentFrame(Handle);
        SyncDesktopZOrder();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEACTIVATE)
        {
            if (!_inputFocusMode)
            {
                m.Result = new IntPtr(MA_NOACTIVATE);
                return;
            }
        }

        if (m.Msg == WM_WINDOWPOSCHANGING && m.LParam != IntPtr.Zero && !_inZSync)
        {
            var wp = Marshal.PtrToStructure<WINDOWPOS>(m.LParam);
            var desktopShell = FindDesktopShellWindow();
            if (desktopShell != IntPtr.Zero)
            {
                var placement = ResolveDesktopZOrderPlacement(
                    Handle,
                    desktopShell,
                    h => GetWindow(h, GW_HWNDPREV),
                    IsTopMostWindow);
                if (!placement.NeedsMove)
                {
                    wp.flags |= SWP_NOZORDER;
                }
                else
                {
                    wp.hwndInsertAfter = placement.InsertAfter;
                    wp.flags &= ~SWP_NOZORDER;
                }
                Marshal.StructureToPtr(wp, m.LParam, false);
            }
        }
        else if (m.Msg == WM_SYSCOMMAND && ((m.WParam.ToInt32() & 0xFFF0) == SC_MINIMIZE))
        {
            return; // Never minimize on Win+D / Win+M.
        }
        else if (m.Msg == WM_DISPLAYCHANGE)
        {
            SyncToPrimaryMonitor();
        }

        base.WndProc(ref m);
    }

    private static bool IsTopMostWindow(IntPtr hwnd)
    {
        return (GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
    }

    private IntPtr FindDesktopShellWindow()
    {
        if (_cachedDesktopShell != IntPtr.Zero &&
            IsWindow(_cachedDesktopShell) &&
            FindWindowEx(_cachedDesktopShell, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
        {
            return _cachedDesktopShell;
        }

        var progman = FindWindow("Progman", null);
        if (progman != IntPtr.Zero &&
            FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
        {
            _cachedDesktopShell = progman;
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

        _cachedDesktopShell = found != IntPtr.Zero ? found : progman;
        return _cachedDesktopShell;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;
    private static readonly IntPtr HWND_BOTTOM = new(1);
    private const uint GW_HWNDPREV = 3;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_APPWINDOW = 0x00040000;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int MA_NOACTIVATE = 3;
    private const int WM_CANCELMODE = 0x001F;
    private const int VK_LBUTTON = 0x01;
    private const int WM_WINDOWPOSCHANGING = 0x0046;
    private const int WM_SYSCOMMAND = 0x0112;
    private const int WM_DISPLAYCHANGE = 0x007E;
    private const int SC_MINIMIZE = 0xF020;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_NOOWNERZORDER = 0x0200;
    private const uint SWP_ASYNCWINDOWPOS = 0x4000;
    private const int SW_SHOWNOACTIVATE = 4;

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
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr GetFocus();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
}
