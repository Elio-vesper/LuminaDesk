using System.Runtime.InteropServices;

namespace LuminaDesk.Services;

public enum WindowHookSignal
{
    None = 0,
    ForegroundChanged = 1,
    WindowLifecycleChanged = 2,
    TitleOrRectChanged = 3,
}

/// <summary>
/// Event-driven Win32 WinEventHook listener running on a dedicated native message-pump thread.
/// Replaces multi-second blind polling with <10ms OS-pushed window signals while short-circuiting
/// immediately when the workstation session is locked/non-interactive.
/// </summary>
public sealed class WinEventHookService : IDisposable
{
    private const int OBJID_WINDOW = 0;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
    private const uint WM_QUIT = 0x0012;

    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
    private const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
    private const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    private const uint EVENT_OBJECT_CREATE = 0x8000;
    private const uint EVENT_OBJECT_DESTROY = 0x8001;
    private const uint EVENT_OBJECT_SHOW = 0x8002;
    private const uint EVENT_OBJECT_HIDE = 0x8003;
    private const uint EVENT_OBJECT_NAMECHANGE = 0x800C;

    private readonly object _debounceLock = new();
    private readonly System.Threading.Timer _fgDebounceTimer;
    private readonly System.Threading.Timer _appsDebounceTimer;
    private readonly WinEventDelegate _hookDelegate;
    private readonly List<IntPtr> _hooks = new();
    private Thread? _pumpThread;
    private uint _pumpThreadId;
    private int _sessionInteractive = 1;
    private int _fgPending;
    private int _appsPending;
    private long _lastDesktopRevealTick;
    private bool _started;
    private bool _disposed;

    public event Action? ForegroundOrFullscreenSignal;
    public event Action? DesktopRevealedImmediately;
    public event Action? WindowListSignal;

    public bool IsSessionInteractive => Volatile.Read(ref _sessionInteractive) != 0;

    public static bool IsDesktopShellClass(string? className)
    {
        return string.Equals(className, "Progman", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(className, "WorkerW", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Extends the window-list snapshot coalesce delay immediately after a Win+D / Show Desktop
    /// reveal so Explorer's minimize-all burst finishes smoothly before Dock/Island re-enumerate.
    /// </summary>
    public static int ResolveWindowListDebounceMs(long msSinceDesktopReveal, int baseDelayMs)
    {
        if (msSinceDesktopReveal >= 0 && msSinceDesktopReveal < 600)
        {
            return Math.Max(baseDelayMs, 480);
        }
        return baseDelayMs;
    }

    public WinEventHookService()
    {
        _hookDelegate = OnRawWinEvent;
        _fgDebounceTimer = new System.Threading.Timer(_ => FlushForegroundSignal(), null, Timeout.Infinite, Timeout.Infinite);
        _appsDebounceTimer = new System.Threading.Timer(_ => FlushWindowListSignal(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public static WindowHookSignal ClassifyWinEvent(uint eventId, int idObject, bool isInteractive)
    {
        if (!isInteractive || idObject != OBJID_WINDOW) return WindowHookSignal.None;

        return eventId switch
        {
            EVENT_SYSTEM_FOREGROUND => WindowHookSignal.ForegroundChanged,
            EVENT_OBJECT_CREATE
            or EVENT_OBJECT_DESTROY
            or EVENT_OBJECT_SHOW
            or EVENT_OBJECT_HIDE
            or EVENT_SYSTEM_MINIMIZESTART
            or EVENT_SYSTEM_MINIMIZEEND => WindowHookSignal.WindowLifecycleChanged,
            EVENT_OBJECT_NAMECHANGE
            or EVENT_SYSTEM_MOVESIZEEND => WindowHookSignal.TitleOrRectChanged,
            _ => WindowHookSignal.None,
        };
    }

    public void SetSessionInteractive(bool interactive)
    {
        Volatile.Write(ref _sessionInteractive, interactive ? 1 : 0);
        if (interactive && !_disposed)
        {
            ScheduleForegroundFlush();
            ScheduleWindowListFlush();
        }
    }

    public void Start()
    {
        if (_disposed || _started) return;
        _started = true;

        _pumpThread = new Thread(PumpLoop)
        {
            IsBackground = true,
            Name = "LuminaDesk-WinEventHook",
        };
        _pumpThread.Start();
    }

    private void PumpLoop()
    {
        _pumpThreadId = GetCurrentThreadId();
        uint flags = WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS;

        // Subscribe cleanly to focused narrow ranges instead of flooding with caret/scroll/MSAA noise.
        RegisterHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, flags);
        RegisterHook(EVENT_SYSTEM_MOVESIZEEND, EVENT_SYSTEM_MOVESIZEEND, flags);
        RegisterHook(EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZEEND, flags);
        RegisterHook(EVENT_OBJECT_CREATE, EVENT_OBJECT_HIDE, flags);
        RegisterHook(EVENT_OBJECT_NAMECHANGE, EVENT_OBJECT_NAMECHANGE, flags);

        while (!_disposed)
        {
            int ret = GetMessageW(out var msg, IntPtr.Zero, 0, 0);
            if (ret <= 0) break;
            TranslateMessage(ref msg);
            DispatchMessageW(ref msg);
        }

        foreach (var h in _hooks)
        {
            if (h != IntPtr.Zero) UnhookWinEvent(h);
        }
        _hooks.Clear();
    }

    private void RegisterHook(uint minEvent, uint maxEvent, uint flags)
    {
        var h = SetWinEventHook(minEvent, maxEvent, IntPtr.Zero, _hookDelegate, 0, 0, flags);
        if (h != IntPtr.Zero)
        {
            _hooks.Add(h);
        }
    }

    private void OnRawWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (_disposed || hwnd == IntPtr.Zero || idChild != 0) return;

        var signal = ClassifyWinEvent(eventType, idObject, IsSessionInteractive);
        if (signal == WindowHookSignal.None) return;

        // Ignore child controls and owned popups/tooltips (99% of OS UIA noise).
        if (GetParent(hwnd) != IntPtr.Zero) return;

        if (signal == WindowHookSignal.ForegroundChanged)
        {
            // Zero-delay Win+D / Show Desktop fast path: suppress taskbar flash asynchronously
            // and coalesce the incoming minimize-all window-list burst until the reveal settles.
            if (IsDesktopShellClass(GetClassNameFast(hwnd)))
            {
                Interlocked.Exchange(ref _lastDesktopRevealTick, Environment.TickCount64);
                try { DesktopRevealedImmediately?.Invoke(); } catch { }
            }
            ScheduleForegroundFlush();
        }
        else if (signal == WindowHookSignal.WindowLifecycleChanged)
        {
            ScheduleForegroundFlush();
            ScheduleWindowListFlush(240);
        }
        else if (signal == WindowHookSignal.TitleOrRectChanged)
        {
            ScheduleForegroundFlush();
            ScheduleWindowListFlush(550);
        }
    }

    private void ScheduleForegroundFlush()
    {
        if (_disposed) return;
        if (Interlocked.Exchange(ref _fgPending, 1) == 0)
        {
            lock (_debounceLock)
            {
                if (!_disposed) _fgDebounceTimer.Change(60, Timeout.Infinite);
            }
        }
    }

    private void ScheduleWindowListFlush(int delayMs = 240)
    {
        if (_disposed) return;
        long lastReveal = Interlocked.Read(ref _lastDesktopRevealTick);
        long msSinceReveal = lastReveal > 0 ? Environment.TickCount64 - lastReveal : long.MaxValue;
        int effectiveDelay = ResolveWindowListDebounceMs(msSinceReveal, delayMs);
        if (Interlocked.Exchange(ref _appsPending, 1) == 0)
        {
            lock (_debounceLock)
            {
                if (!_disposed) _appsDebounceTimer.Change(effectiveDelay, Timeout.Infinite);
            }
        }
    }

    private void FlushForegroundSignal()
    {
        Interlocked.Exchange(ref _fgPending, 0);
        if (_disposed || !IsSessionInteractive) return;
        try { ForegroundOrFullscreenSignal?.Invoke(); } catch { }
    }

    private void FlushWindowListSignal()
    {
        Interlocked.Exchange(ref _appsPending, 0);
        if (_disposed || !IsSessionInteractive) return;
        try { WindowListSignal?.Invoke(); } catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Volatile.Write(ref _sessionInteractive, 0);

        lock (_debounceLock)
        {
            _fgDebounceTimer.Dispose();
            _appsDebounceTimer.Dispose();
        }

        if (_pumpThreadId != 0)
        {
            PostThreadMessage(_pumpThreadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        }
        try { _pumpThread?.Join(500); } catch { }
    }

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime);

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll")]
    private static extern int GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessageW(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    private static string GetClassNameFast(IntPtr hwnd)
    {
        var sb = new System.Text.StringBuilder(64);
        int len = GetClassName(hwnd, sb, sb.Capacity);
        return len > 0 ? sb.ToString() : "";
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetParent(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
