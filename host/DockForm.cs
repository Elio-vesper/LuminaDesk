using System.Runtime.InteropServices;
using LuminaDesk.Services;

namespace LuminaDesk;

public sealed class DockForm : WebSurfaceForm
{
    private long _startOpenedAtTick;
    private int _lastItemCount;
    private int _lastLeft = int.MinValue;
    private int _lastTop = int.MinValue;
    private int _lastWidth = -1;
    private int _lastHeight = -1;
    private bool _lastPopoverState;

    public static bool ShouldSkipGeometrySync(
        int lastLeft,
        int lastTop,
        int lastWidth,
        int lastHeight,
        bool lastPopover,
        int left,
        int top,
        int width,
        int height,
        bool hasPopover)
    {
        return lastLeft == left &&
               lastTop == top &&
               lastWidth == width &&
               lastHeight == height &&
               lastPopover == hasPopover;
    }

    public bool StartMenuOpen { get; private set; }
    public bool AppMenuOpen { get; private set; }
    public bool HasOpenPopover => StartMenuOpen || AppMenuOpen;
    public event Action? StartMenuDeactivated;
    public event Action? PopoverDeactivated;

    public DockForm()
    {
        TopMost = true;
    }

    protected override bool ShowWithoutActivation => !HasOpenPopover;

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
        else if (AppMenuOpen)
        {
            baseLogicalW = Math.Max(baseLogicalW, 340);
        }
        int logicalW = Math.Clamp(baseLogicalW, 280, (int)(screen.Bounds.Width / dpiScale * 0.92));
        int logicalH = StartMenuOpen ? 536 : AppMenuOpen ? 316 : 128;
        int physW = (int)Math.Round(logicalW * dpiScale);
        int physH = (int)Math.Round(logicalH * dpiScale);
        int left = screen.Bounds.Left + (screen.Bounds.Width - physW) / 2;
        int top = screen.Bounds.Bottom - physH;

        bool popover = HasOpenPopover;
        if (ShouldSkipGeometrySync(_lastLeft, _lastTop, _lastWidth, _lastHeight, _lastPopoverState, left, top, physW, physH, popover))
        {
            return;
        }
        _lastLeft = left;
        _lastTop = top;
        _lastWidth = physW;
        _lastHeight = physH;
        _lastPopoverState = popover;

        uint flags = SWP_NOOWNERZORDER;
        if (!popover) flags |= SWP_NOACTIVATE;

        SetWindowPos(Handle, HWND_TOPMOST, left, top, physW, physH, flags);
        BackdropController.ExtendTransparentFrame(Handle);
    }

    public void SetStartMenuOpen(bool open, int itemCount)
    {
        if (IsDisposed) return;
        StartMenuOpen = open;
        if (open) AppMenuOpen = false;
        ApplyPopoverWindowState(itemCount);
    }

    public void SetAppMenuOpen(bool open, int itemCount)
    {
        if (IsDisposed) return;
        AppMenuOpen = open;
        if (open) StartMenuOpen = false;
        ApplyPopoverWindowState(itemCount);
    }

    private void ApplyPopoverWindowState(int itemCount)
    {
        bool open = HasOpenPopover;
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
            if (!IsWindowVisible(Handle))
            {
                ShowWindow(Handle, HasOpenPopover ? SW_SHOW : SW_SHOWNOACTIVATE);
                Visible = true;
            }
        }
        else if (IsWindowVisible(Handle) && !HasOpenPopover)
        {
            ShowWindow(Handle, SW_HIDE);
            Visible = false;
        }
    }

    /// <summary>
    /// Computes which Dock item index lies beneath physical cursor coordinate (cursorX, cursorY)
    /// for macOS-style spring-loading while dragging files over the Dock.
    /// Returns -1 when outside the Dock pill or over the Start Orb / divider.
    /// </summary>
    public static int HitTestDockItemIndex(
        int cursorX,
        int cursorY,
        System.Drawing.Rectangle dockBounds,
        float dpiScale,
        bool showStartOrb,
        int pinnedCount,
        int totalItemCount)
    {
        if (totalItemCount <= 0 || dpiScale <= 0) return -1;
        if (!dockBounds.Contains(cursorX, cursorY)) return -1;

        float logicalYFromBottom = (dockBounds.Bottom - cursorY) / dpiScale;
        if (logicalYFromBottom < 4f || logicalYFromBottom > 84f) return -1;

        bool hasRunningExtra = totalItemCount > pinnedCount;
        bool hasStartDiv = showStartOrb && totalItemCount > 0;
        bool hasMidDiv = pinnedCount > 0 && hasRunningExtra;

        // Exact logical metrics from dock.css: padding 11px, item 48px, gap 8px, divider 5px (1px + 4px margin)
        const float padX = 11f;
        const float itemW = 48f;
        const float gap = 8f;
        const float divW = 5f;

        float pillW = padX * 2f;
        int slotCount = (showStartOrb ? 1 : 0) + totalItemCount;
        pillW += slotCount * itemW + Math.Max(0, slotCount - 1) * gap;
        if (hasStartDiv) pillW += divW + gap;
        if (hasMidDiv) pillW += divW + gap;

        float centerLogicalX = dockBounds.Left / dpiScale + (dockBounds.Width / dpiScale) * 0.5f;
        float pillLeft = centerLogicalX - pillW * 0.5f;
        float relX = cursorX / dpiScale - pillLeft - padX;
        if (relX < 0f || relX > pillW - padX * 2f) return -1;

        float cur = 0f;
        if (showStartOrb)
        {
            if (relX < cur + itemW) return -1; // Start Orb
            cur += itemW + gap;
            if (hasStartDiv) cur += divW + gap;
        }

        for (int i = 0; i < totalItemCount; i++)
        {
            if (hasMidDiv && i == pinnedCount)
            {
                cur += divW + gap;
            }
            if (relX >= cur - 2f && relX <= cur + itemW + 2f)
            {
                return i;
            }
            cur += itemW + gap;
        }
        return -1;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_ACTIVATE)
        {
            int low = m.WParam.ToInt32() & 0xFFFF;
            if (low == WA_INACTIVE && HasOpenPopover &&
                Environment.TickCount64 - _startOpenedAtTick > 220)
            {
                bool wasStart = StartMenuOpen;
                StartMenuOpen = false;
                AppMenuOpen = false;
                ApplyPopoverWindowState(_lastItemCount);
                if (wasStart) StartMenuDeactivated?.Invoke();
                PopoverDeactivated?.Invoke();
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
    private const int SW_HIDE = 0;
    private const int SW_SHOWNOACTIVATE = 4;
    private const int SW_SHOW = 5;
    private const int WM_ACTIVATE = 0x0006;
    private const int WA_INACTIVE = 0;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
