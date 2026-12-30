using System.Drawing;
using System.Runtime.InteropServices;

namespace LuminaDesk.Services;

public enum DesktopShellAttachMode
{
    TopLevelFallback = 0,
    ProgmanRaisedDesktop = 1,
    LegacyShellHost = 2,
    LegacyBackgroundWorkerW = 3,
}

public readonly record struct DesktopShellTopology(
    IntPtr Progman,
    bool IsRaisedDesktop,
    IntPtr ShellDefView,
    IntPtr ShellDefViewHost,
    IntPtr BackgroundWorkerW);

public readonly record struct DesktopShellAttachmentPlan(
    DesktopShellAttachMode Mode,
    IntPtr ParentHandle,
    IntPtr InsertAfter,
    bool RequiresLayeredChild,
    bool NeedsSpawnWorkerW,
    bool EnsureWorkerWAtBottom);

/// <summary>
/// Native Windows desktop shell integration following proven open-source patterns from
/// Lively Wallpaper (Windows 11 24H2+/26H2 Raised Desktop layered child under Progman)
/// and Seelen UI (spawn-only-when-missing WorkerW guard + occlusion-free WebView2 flags).
/// </summary>
public static class DesktopShellAttachment
{
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;
    private static readonly IntPtr HWND_BOTTOM = new(1);

    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int WS_CHILD = 0x40000000;
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_CLIPSIBLINGS = 0x04000000;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_WINDOWEDGE = 0x00000100;
    private const int WS_EX_APPWINDOW = 0x00040000;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private const uint LWA_ALPHA = 0x00000002;
    private const uint WM_SPAWN_WORKER = 0x052C;
    private const uint SMTO_NORMAL = 0x0000;
    private const int DWMWA_EXCLUDED_FROM_PEEK = 12;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const uint SWP_SHOWWINDOW = 0x0040;

    /// <summary>
    /// Chromium flags modeled after Seelen UI's WebView2 pipeline:
    /// disables native Win32 window-occlusion eviction so returning to the desktop via Win+D
    /// never stalls to wake a backgrounded renderer or re-rasterize evicted GPU surfaces,
    /// while the filmstrip animation timeline stays active behind ordinary windows.
    /// </summary>
    public static string BuildWebView2BrowserArguments()
    {
        return string.Join(" ", new[]
        {
            "--disable-features=CalculateNativeWinOcclusion,PaintHolding,msWebOOUI,msPdfOOUI,msSmartScreenProtection,BackForwardCache,OptimizationHints,AutofillServerCommunication",
            "--disable-background-timer-throttling",
            "--disable-backgrounding-occluded-windows",
            "--disable-renderer-backgrounding",
            "--enable-gpu-rasterization",
            "--enable-zero-copy",
            "--enable-oop-rasterization",
            "--use-angle=d3d11",
            "--disable-breakpad",
            "--disable-crash-reporter",
            "--disable-component-update",
            "--disable-sync",
            "--no-pings",
        });
    }

    public static DesktopShellAttachmentPlan ResolveAttachmentPlan(
        DesktopShellTopology topology,
        bool hideNativeDesktopIcons)
    {
        if (topology.Progman == IntPtr.Zero && topology.ShellDefViewHost == IntPtr.Zero)
        {
            return new DesktopShellAttachmentPlan(
                DesktopShellAttachMode.TopLevelFallback,
                ParentHandle: IntPtr.Zero,
                InsertAfter: HWND_BOTTOM,
                RequiresLayeredChild: false,
                NeedsSpawnWorkerW: false,
                EnsureWorkerWAtBottom: false);
        }

        // Case 1: Windows 11 24H2 / 25H2 / 26H2 Raised Desktop with Layered ShellView.
        // Progman has WS_EX_NOREDIRECTIONBITMAP and hosts both SHELLDLL_DefView and WorkerW as direct children.
        if (topology.IsRaisedDesktop && topology.Progman != IntPtr.Zero)
        {
            bool hasDefView = topology.ShellDefView != IntPtr.Zero;
            IntPtr insertAfter = hideNativeDesktopIcons || !hasDefView
                ? HWND_TOP
                : topology.ShellDefView;
            bool needsSpawn = topology.BackgroundWorkerW == IntPtr.Zero;
            return new DesktopShellAttachmentPlan(
                DesktopShellAttachMode.ProgmanRaisedDesktop,
                ParentHandle: topology.Progman,
                InsertAfter: insertAfter,
                RequiresLayeredChild: true,
                NeedsSpawnWorkerW: needsSpawn,
                EnsureWorkerWAtBottom: topology.BackgroundWorkerW != IntPtr.Zero);
        }

        // Case 2: Classic Windows 10 / pre-24H2 Windows 11 desktop hierarchy.
        if (hideNativeDesktopIcons)
        {
            IntPtr host = topology.ShellDefViewHost != IntPtr.Zero
                ? topology.ShellDefViewHost
                : topology.Progman;
            return new DesktopShellAttachmentPlan(
                DesktopShellAttachMode.LegacyShellHost,
                ParentHandle: host,
                InsertAfter: HWND_TOP,
                RequiresLayeredChild: false,
                NeedsSpawnWorkerW: false,
                EnsureWorkerWAtBottom: false);
        }

        // Native icons visible on pre-24H2: attach to background WorkerW behind SHELLDLL_DefView.
        if (topology.BackgroundWorkerW != IntPtr.Zero)
        {
            return new DesktopShellAttachmentPlan(
                DesktopShellAttachMode.LegacyBackgroundWorkerW,
                ParentHandle: topology.BackgroundWorkerW,
                InsertAfter: HWND_TOP,
                RequiresLayeredChild: false,
                NeedsSpawnWorkerW: false,
                EnsureWorkerWAtBottom: false);
        }

        return new DesktopShellAttachmentPlan(
            DesktopShellAttachMode.LegacyBackgroundWorkerW,
            ParentHandle: IntPtr.Zero,
            InsertAfter: HWND_TOP,
            RequiresLayeredChild: false,
            NeedsSpawnWorkerW: topology.Progman != IntPtr.Zero,
            EnsureWorkerWAtBottom: false);
    }

    public static Rectangle ComputeRelativeBounds(Rectangle targetScreenBounds, Rectangle parentWindowRect)
    {
        return new Rectangle(
            targetScreenBounds.X - parentWindowRect.X,
            targetScreenBounds.Y - parentWindowRect.Y,
            targetScreenBounds.Width,
            targetScreenBounds.Height);
    }

    public static bool ShouldReattachAfterShellEvent(
        IntPtr currentParent,
        IntPtr attachedParent,
        IntPtr liveProgman,
        bool attachedParentAlive,
        DesktopShellAttachMode attachedMode = DesktopShellAttachMode.ProgmanRaisedDesktop)
    {
        if (attachedParent == IntPtr.Zero || !attachedParentAlive) return true;
        if (currentParent != attachedParent) return true;
        if (attachedMode == DesktopShellAttachMode.ProgmanRaisedDesktop &&
            liveProgman != IntPtr.Zero &&
            liveProgman != attachedParent)
        {
            // Explorer restarted and created a brand-new Progman.
            return true;
        }
        return false;
    }

    public static DesktopShellTopology ProbeLiveTopology()
    {
        IntPtr progman = FindWindow("Progman", null);
        if (progman == IntPtr.Zero)
        {
            return new DesktopShellTopology(IntPtr.Zero, false, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        }

        bool isRaisedDesktop = (GetWindowLong(progman, GWL_EXSTYLE) & WS_EX_NOREDIRECTIONBITMAP) != 0;
        IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        IntPtr defViewHost = defView != IntPtr.Zero ? progman : IntPtr.Zero;
        IntPtr backgroundWorkerW = IntPtr.Zero;

        if (isRaisedDesktop)
        {
            backgroundWorkerW = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            return new DesktopShellTopology(progman, true, defView, defViewHost, backgroundWorkerW);
        }

        // Pre-24H2: find top-level window hosting SHELLDLL_DefView and its sibling WorkerW.
        EnumWindows((hwnd, _) =>
        {
            IntPtr view = FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view != IntPtr.Zero)
            {
                defView = view;
                defViewHost = hwnd;
                backgroundWorkerW = FindWindowEx(IntPtr.Zero, hwnd, "WorkerW", null);
                return false;
            }
            return true;
        }, IntPtr.Zero);

        if (backgroundWorkerW == IntPtr.Zero && defView != IntPtr.Zero && defViewHost == progman)
        {
            // Some builds keep a child WorkerW inside Progman even without WS_EX_NOREDIRECTIONBITMAP.
            backgroundWorkerW = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
        }

        return new DesktopShellTopology(progman, false, defView, defViewHost, backgroundWorkerW);
    }

    public static void ExcludeFromAeroPeek(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            int exclude = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_EXCLUDED_FROM_PEEK, ref exclude, sizeof(int));
        }
        catch { }
    }

    public static bool IsAttachedToParent(IntPtr hwnd, IntPtr expectedParent)
    {
        if (hwnd == IntPtr.Zero || expectedParent == IntPtr.Zero) return false;
        return IsWindow(hwnd) && IsWindow(expectedParent) && GetParent(hwnd) == expectedParent;
    }

    public static IntPtr GetCurrentParent(IntPtr hwnd) => hwnd == IntPtr.Zero ? IntPtr.Zero : GetParent(hwnd);
    public static bool IsWindowAlive(IntPtr hwnd) => hwnd != IntPtr.Zero && IsWindow(hwnd);
    public static IntPtr FindLiveProgman() => FindWindow("Progman", null);

    public static bool TryAttachWindow(
        IntPtr hwnd,
        Rectangle targetScreenBounds,
        bool hideNativeDesktopIcons,
        out DesktopShellAttachmentPlan appliedPlan)
    {
        appliedPlan = default;
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;

        ExcludeFromAeroPeek(hwnd);

        var topology = ProbeLiveTopology();
        var plan = ResolveAttachmentPlan(topology, hideNativeDesktopIcons);

        // Only send 0x052C when WorkerW is genuinely absent; sending it when a raised WorkerW
        // already exists causes Explorer to destroy and recreate it (Seelen UI #1704/#1883).
        if (plan.NeedsSpawnWorkerW && topology.Progman != IntPtr.Zero)
        {
            SendMessageTimeout(
                topology.Progman,
                WM_SPAWN_WORKER,
                new IntPtr(0xD),
                new IntPtr(0x1),
                SMTO_NORMAL,
                1000,
                out _);
            topology = ProbeLiveTopology();
            plan = ResolveAttachmentPlan(topology, hideNativeDesktopIcons);
        }

        if (plan.Mode == DesktopShellAttachMode.TopLevelFallback || plan.ParentHandle == IntPtr.Zero)
        {
            appliedPlan = plan;
            return false;
        }

        // Prepare WS_CHILD and WS_EX_LAYERED BEFORE SetParent (Lively + MSDN requirement).
        int style = GetWindowLong(hwnd, GWL_STYLE);
        style |= WS_CHILD;
        style &= ~WS_POPUP;
        style &= ~WS_CLIPSIBLINGS;
        SetWindowLong(hwnd, GWL_STYLE, style);

        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        exStyle &= ~WS_EX_APPWINDOW;
        exStyle &= ~WS_EX_WINDOWEDGE;
        exStyle &= ~WS_EX_TOPMOST;
        exStyle &= ~WS_EX_NOACTIVATE;
        if (plan.RequiresLayeredChild)
        {
            exStyle |= WS_EX_LAYERED;
        }
        SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);

        if (plan.RequiresLayeredChild)
        {
            SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);
        }

        // Note: SetParent returns the PREVIOUS parent (IntPtr.Zero for a top-level window even on success),
        // so always verify attachment via GetParent(hwnd) == plan.ParentHandle.
        SetParent(hwnd, plan.ParentHandle);
        if (GetParent(hwnd) != plan.ParentHandle)
        {
            appliedPlan = plan;
            return false;
        }

        ApplyRelativeBoundsAndOrder(hwnd, plan.ParentHandle, plan.InsertAfter, targetScreenBounds);

        if (plan.EnsureWorkerWAtBottom && topology.BackgroundWorkerW != IntPtr.Zero)
        {
            SetWindowPos(
                topology.BackgroundWorkerW,
                HWND_BOTTOM,
                0,
                0,
                0,
                0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        if (!hideNativeDesktopIcons && topology.ShellDefView != IntPtr.Zero)
        {
            InvalidateRect(topology.ShellDefView, IntPtr.Zero, true);
            UpdateWindow(topology.ShellDefView);
        }

        appliedPlan = plan;
        return true;
    }

    public static void ApplyRelativeBoundsAndOrder(
        IntPtr hwnd,
        IntPtr parentHandle,
        IntPtr insertAfter,
        Rectangle targetScreenBounds,
        bool updateZOrder = true)
    {
        if (hwnd == IntPtr.Zero || parentHandle == IntPtr.Zero) return;
        Rectangle parentRect = GetWindowRect(parentHandle, out var r)
            ? new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top)
            : targetScreenBounds;
        var rel = ComputeRelativeBounds(targetScreenBounds, parentRect);

        uint flags = SWP_NOACTIVATE | SWP_FRAMECHANGED | SWP_SHOWWINDOW;
        if (!updateZOrder) flags |= SWP_NOZORDER;

        SetWindowPos(hwnd, insertAfter, rel.X, rel.Y, rel.Width, rel.Height, flags);
    }

    public static void DetachWindow(IntPtr hwnd, IntPtr previousParent)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;

        try
        {
            if (GetParent(hwnd) != IntPtr.Zero)
            {
                SetParent(hwnd, IntPtr.Zero);
            }

            int style = GetWindowLong(hwnd, GWL_STYLE);
            style &= ~WS_CHILD;
            SetWindowLong(hwnd, GWL_STYLE, style);

            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            exStyle &= ~WS_EX_LAYERED;
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);

            // Lightly repaint Progman/SHELLDLL_DefView without SPI_SETDESKWALLPAPER
            // (which would tear down WorkerW on Win11 24H2+).
            IntPtr progman = previousParent != IntPtr.Zero && IsWindow(previousParent)
                ? previousParent
                : FindWindow("Progman", null);
            if (progman != IntPtr.Zero)
            {
                InvalidateRect(progman, IntPtr.Zero, true);
                UpdateWindow(progman);
                IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defView != IntPtr.Zero)
                {
                    InvalidateRect(defView, IntPtr.Zero, true);
                    UpdateWindow(defView);
                }
            }
        }
        catch
        {
            // Never throw during shutdown cleanup.
        }
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);
    [DllImport("user32.dll")] private static extern bool UpdateWindow(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);
}
