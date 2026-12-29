using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace LuminaDesk.Services;

public sealed record WindowAppDto(
    long WindowId,
    string ExePath,
    string AppName,
    string Title,
    bool IsMinimized,
    string IconDataUri);

public sealed record TrayProcessDto(
    string ExePath,
    string DisplayName,
    int ProcessId,
    string IconDataUri);

public sealed record RunningAppsSnapshot(
    IReadOnlyList<WindowAppDto> Windows,
    IReadOnlyList<TrayProcessDto> TrayProcesses,
    bool PhoneLinkActive);

public sealed class RunningAppsService : IDisposable
{
    private static readonly HashSet<string> SingleInstanceTrayWakeExes = new(StringComparer.OrdinalIgnoreCase)
    {
        "weixin.exe", "wechat.exe", "qq.exe", "qqex.exe", "cloudmusic.exe",
        "steam.exe", "discord.exe", "telegram.exe", "feishu.exe", "lark.exe",
        "dingtalk.exe", "qqmusic.exe", "spotify.exe", "wegame.exe",
        "epicgameslauncher.exe", "battle.net.exe", "fengwo.exe", "leigod_launcher.exe",
    };

    private static readonly string[] BackgroundDaemonNameMarkers =
    {
        "helper", "service", "daemon", "broker", "agent", "updater", "update",
        "crashpad", "crashhandler", "renderer", "gpu", "utility", "worker",
        "overlay", "console", "conhost", "cmd.exe", "powershell", "pwsh",
        "node.exe", "python", "git.exe", "ssh", "language_server", "webview",
        "host.exe", "server.exe", "notify", "tray_helper", "launcher_helper",
        "plugin", "extension", "telemetry", "monitor", "watchdog", "elevat",
    };

    private readonly Func<HashSet<IntPtr>> _ownHwndsProvider;
    private readonly System.Threading.Timer _pollTimer;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, string> _pidPathCache = new();
    private string _lastSig = "";
    private bool _disposed;

    public event Action<RunningAppsSnapshot>? Changed;

    public RunningAppsService(Func<HashSet<IntPtr>> ownHwndsProvider)
    {
        _ownHwndsProvider = ownHwndsProvider;
        _pollTimer = new System.Threading.Timer(_ => PollAndEmit(), null, 3500, 4000);
    }

    public static bool IsSingleInstanceTrayWakeExe(string? exeKey)
    {
        return !string.IsNullOrWhiteSpace(exeKey) && SingleInstanceTrayWakeExes.Contains(exeKey.Trim());
    }

    public static bool IsLikelyBackgroundDaemon(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return true;
        var key = ProcessFilter.NormalizeExeKey(exePath);
        if (SingleInstanceTrayWakeExes.Contains(key)) return false;
        foreach (var marker in BackgroundDaemonNameMarkers)
        {
            if (key.Contains(marker, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public RunningAppsSnapshot CaptureSnapshot()
    {
        var ownHwnds = _ownHwndsProvider();
        var windows = new List<WindowAppDto>();
        var windowExeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hiddenGuiExeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        EnumWindows((hwnd, _) =>
        {
            if (ownHwnds.Contains(hwnd)) return true;

            var exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            var title = GetWindowTitle(hwnd);
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0) return true;

            var exePath = GetCachedProcessPath((int)pid);
            if (ProcessFilter.IsIgnoredSystemProcess(exePath)) return true;
            var exeKey = ProcessFilter.NormalizeExeKey(exePath);

            bool visible = IsWindowVisible(hwnd);
            bool cloaked = IsCloaked(hwnd);
            bool isTool = (exStyle & WS_EX_TOOLWINDOW) != 0;
            bool hasUnflaggedOwner = GetWindow(hwnd, GW_OWNER) != IntPtr.Zero && (exStyle & WS_EX_APPWINDOW) == 0;

            if (!visible || cloaked)
            {
                // Track real tray-minimized or virtual-desktop-cloaked GUI apps (must have a window title and not be a tool/helper window)
                if (!isTool && !hasUnflaggedOwner && !string.IsNullOrWhiteSpace(title))
                {
                    hiddenGuiExeKeys.Add(exeKey);
                }
                return true;
            }

            if (isTool || hasUnflaggedOwner || string.IsNullOrWhiteSpace(title)) return true;

            windowExeKeys.Add(exeKey);
            var friendly = GetFriendlyExeName(exePath, title);
            windows.Add(new WindowAppDto(
                WindowId: hwnd.ToInt64(),
                ExePath: exePath,
                AppName: friendly,
                Title: title,
                IsMinimized: IsIconic(hwnd),
                IconDataUri: IconExtractor.ExtractDataUri(exePath)));
            return true;
        }, IntPtr.Zero);

        var trayProcesses = new List<TrayProcessDto>();
        var seenTrayExes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool phoneLinkActive = false;
        int currentSessionId = Process.GetCurrentProcess().SessionId;

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.SessionId != currentSessionId) continue;
                var exePath = GetCachedProcessPath(proc.Id);
                if (string.IsNullOrWhiteSpace(exePath)) continue;

                var exeKey = ProcessFilter.NormalizeExeKey(exePath);
                if (exeKey.Equals("phoneexperiencehost.exe", StringComparison.OrdinalIgnoreCase))
                {
                    phoneLinkActive = true;
                    continue;
                }

                if (ProcessFilter.IsIgnoredSystemProcess(exePath)) continue;
                if (windowExeKeys.Contains(exeKey) || !seenTrayExes.Add(exeKey)) continue;

                // Only include genuine tray-minimized GUI apps (never headless CLI/service/helper daemons!)
                bool isKnownTrayApp = SingleInstanceTrayWakeExes.Contains(exeKey);
                bool hasHiddenGuiWindow = hiddenGuiExeKeys.Contains(exeKey);
                if (!isKnownTrayApp && (!hasHiddenGuiWindow || IsLikelyBackgroundDaemon(exePath)))
                {
                    continue;
                }

                var friendly = GetFriendlyExeName(exePath, Path.GetFileNameWithoutExtension(exePath));
                trayProcesses.Add(new TrayProcessDto(
                    ExePath: exePath,
                    DisplayName: friendly,
                    ProcessId: proc.Id,
                    IconDataUri: IconExtractor.ExtractDataUri(exePath)));
            }
            catch
            {
                // Skip inaccessible processes.
            }
            finally
            {
                proc.Dispose();
            }
        }

        return new RunningAppsSnapshot(windows, trayProcesses, phoneLinkActive);
    }

    private string GetCachedProcessPath(int pid)
    {
        if (_pidPathCache.Count > 512) _pidPathCache.Clear();
        return _pidPathCache.GetOrAdd(pid, static p => TryGetProcessPath(p));
    }

    private void PollAndEmit()
    {
        if (_disposed) return;
        try
        {
            var snap = CaptureSnapshot();
            var sig = $"{snap.PhoneLinkActive}|{string.Join(",", snap.Windows.Select(w => w.WindowId + ":" + w.ExePath))}|{string.Join(",", snap.TrayProcesses.Select(p => p.ExePath))}";
            if (sig == _lastSig) return;
            _lastSig = sig;
            Changed?.Invoke(snap);
        }
        catch
        {
            // Keep polling resilient.
        }
    }

    public static bool IsSafeHttpUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) &&
               (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsSafeAppUmid(string? umid)
    {
        if (string.IsNullOrWhiteSpace(umid)) return false;
        var s = umid.Trim();
        if (s.Length > 200) return false;
        foreach (var ch in s)
        {
            if (!(char.IsLetterOrDigit(ch) || ch is '.' or '_' or '-' or '!' or '+'))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Focuses an existing running window cleanly.
    /// When <paramref name="allowLaunchNew"/> is false (used by Dynamic Island "Running Apps"),
    /// NEVER spawns duplicate instances of multi-instance apps — only wakes/focuses existing windows
    /// (plus single-instance tray-wake signal strictly for known single-instance tray apps like WeChat/QQ/NetEase).
    /// </summary>
    public bool ActivateApp(long? windowId, string? exePath, string? appUmid, bool allowLaunchNew = true)
    {
        // 1. Direct HWND activation (strictly verify it is still alive & not our own window)
        if (windowId.HasValue && windowId.Value != 0)
        {
            var hwnd = new IntPtr(windowId.Value);
            if (IsWindow(hwnd) && !_ownHwndsProvider().Contains(hwnd))
            {
                ForceFocusWindow(hwnd);
                return true;
            }
        }

        // Resolve .lnk shortcuts to their real target .exe so Dock pinned shortcuts match running windows!
        string resolvedPath = exePath?.Trim() ?? "";
        if (resolvedPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(resolvedPath))
        {
            var sc = IconExtractor.ResolveShortcutInfo(resolvedPath);
            if (!string.IsNullOrWhiteSpace(sc.TargetPath) && File.Exists(sc.TargetPath))
            {
                resolvedPath = sc.TargetPath;
            }
        }

        var targetKey = ProcessFilter.NormalizeExeKey(resolvedPath);

        // 2. Smart 3-tier existing window lookup (Visible -> Cloaked/Minimized -> Hidden Tray Main Window)
        if (!string.IsNullOrEmpty(targetKey))
        {
            var existingWin = FindBestWindowByExeKey(targetKey);
            if (existingWin != IntPtr.Zero)
            {
                ForceFocusWindow(existingWin);
                return true;
            }
        }

        // 3. When invoked from "Running Apps" (allowLaunchNew == false), ONLY send a single-instance
        // tray wake-up call for verified single-instance tray apps whose tray UI cannot be unhidden via HWND alone.
        bool canStartProcess = allowLaunchNew || IsSingleInstanceTrayWakeExe(targetKey);
        if (canStartProcess)
        {
            string launchPath = !string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath)
                ? exePath.Trim()
                : resolvedPath;
            if (!string.IsNullOrWhiteSpace(launchPath) && File.Exists(launchPath))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = launchPath,
                        UseShellExecute = true,
                    });
                    return true;
                }
                catch
                {
                    // Fall through.
                }
            }
        }

        if (allowLaunchNew && IsSafeAppUmid(appUmid))
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"shell:AppsFolder\\{appUmid!.Trim()}\"",
                    UseShellExecute = true,
                });
                return true;
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    public bool ActivateNotification(string? appUmid, string? launchArgs, string? activationType, string? sourceHint)
    {
        if (string.Equals(sourceHint, "wechat", StringComparison.OrdinalIgnoreCase))
        {
            if (TryWakeRunningExe("weixin.exe") || TryWakeRunningExe("wechat.exe")) return true;
        }
        else if (string.Equals(sourceHint, "qq", StringComparison.OrdinalIgnoreCase))
        {
            if (TryWakeRunningExe("qq.exe") || TryWakeRunningExe("qqex.exe")) return true;
        }
        else if (string.Equals(sourceHint, "antigravity", StringComparison.OrdinalIgnoreCase))
        {
            if (TryWakeRunningExe("antigravity.exe")) return true;
        }
        else if (string.Equals(sourceHint, "chatgpt", StringComparison.OrdinalIgnoreCase))
        {
            if (TryWakeRunningExe("chatgpt.exe")) return true;
        }

        if (string.Equals(activationType, "protocol", StringComparison.OrdinalIgnoreCase) &&
            IsSafeHttpUrl(launchArgs))
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = launchArgs!.Trim(), UseShellExecute = true });
                return true;
            }
            catch
            {
                // Fall through to AppsFolder launch.
            }
        }

        if (!string.IsNullOrWhiteSpace(appUmid))
        {
            return ActivateApp(null, null, appUmid, allowLaunchNew: true);
        }

        return false;
    }

    private bool TryWakeRunningExe(string targetExeKey)
    {
        var hwnd = FindBestWindowByExeKey(targetExeKey);
        if (hwnd != IntPtr.Zero)
        {
            ForceFocusWindow(hwnd);
            return true;
        }

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                var p = TryGetProcessPath(proc.Id);
                if (ProcessFilter.NormalizeExeKey(p).Equals(targetExeKey, StringComparison.OrdinalIgnoreCase))
                {
                    return ActivateApp(null, p, null, allowLaunchNew: false);
                }
            }
            catch
            {
                // Ignore.
            }
            finally
            {
                proc.Dispose();
            }
        }
        return false;
    }

    /// <summary>
    /// Searches for the best existing window belonging to <paramref name="targetExeKey"/>:
    /// Tier 1: Visible, non-cloaked app window (including minimized taskbar windows).
    /// Tier 2: Cloaked (virtual desktop) titled app window.
    /// Tier 3: Hidden tray-minimized main GUI window (non-toolwindow with title & real style).
    /// For explorer.exe, strictly matches CabinetWClass File Explorer windows (never Progman/Shell_TrayWnd).
    /// </summary>
    private IntPtr FindBestWindowByExeKey(string targetExeKey)
    {
        var ownHwnds = _ownHwndsProvider();
        bool isExplorer = targetExeKey.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase);

        IntPtr tier1Visible = IntPtr.Zero;
        IntPtr tier2Cloaked = IntPtr.Zero;
        IntPtr tier3HiddenGui = IntPtr.Zero;

        EnumWindows((hwnd, _) =>
        {
            if (ownHwnds.Contains(hwnd)) return true;

            if (isExplorer)
            {
                var cls = GetWindowClassName(hwnd);
                if (!cls.Equals("CabinetWClass", StringComparison.OrdinalIgnoreCase)) return true;
            }

            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0) return true;
            var p = TryGetProcessPath((int)pid);
            if (!ProcessFilter.NormalizeExeKey(p).Equals(targetExeKey, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            bool isTool = (exStyle & WS_EX_TOOLWINDOW) != 0;
            bool hasUnflaggedOwner = GetWindow(hwnd, GW_OWNER) != IntPtr.Zero && (exStyle & WS_EX_APPWINDOW) == 0;
            var title = GetWindowTitle(hwnd);
            if (isTool || hasUnflaggedOwner || string.IsNullOrWhiteSpace(title)) return true;

            bool visible = IsWindowVisible(hwnd);
            bool cloaked = IsCloaked(hwnd);

            if (visible && !cloaked)
            {
                tier1Visible = hwnd;
                return false; // Best possible match found!
            }
            if (cloaked && tier2Cloaked == IntPtr.Zero)
            {
                tier2Cloaked = hwnd;
            }
            else if (!visible && tier3HiddenGui == IntPtr.Zero)
            {
                // Verify the hidden window actually looks like a real top-level application window (not a 0x0 message window)
                var style = GetWindowLong(hwnd, GWL_STYLE);
                if ((style & (WS_CAPTION | WS_THICKFRAME | WS_SYSMENU)) != 0 ||
                    (GetWindowRect(hwnd, out var r) && (r.Right - r.Left) >= 160 && (r.Bottom - r.Top) >= 120))
                {
                    tier3HiddenGui = hwnd;
                }
            }
            return true;
        }, IntPtr.Zero);

        if (tier1Visible != IntPtr.Zero) return tier1Visible;
        if (tier2Cloaked != IntPtr.Zero) return tier2Cloaked;
        return tier3HiddenGui;
    }

    public static void ForceFocusWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;

        if (IsIconic(hwnd))
        {
            ShowWindow(hwnd, SW_RESTORE);
        }
        else if (!IsWindowVisible(hwnd))
        {
            ShowWindow(hwnd, SW_SHOW);
            ShowWindow(hwnd, SW_RESTORE);
        }
        else
        {
            ShowWindow(hwnd, SW_SHOW);
        }

        var fg = GetForegroundWindow();
        var fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0;
        var targetThread = GetWindowThreadProcessId(hwnd, out _);
        var curThread = GetCurrentThreadId();
        bool attachedFg = false;
        bool attachedTarget = false;

        if (fgThread != 0 && fgThread != curThread)
        {
            attachedFg = AttachThreadInput(curThread, fgThread, true);
        }
        if (targetThread != 0 && targetThread != curThread && targetThread != fgThread)
        {
            attachedTarget = AttachThreadInput(curThread, targetThread, true);
        }

        try
        {
            BringWindowToTop(hwnd);
            if (!SetForegroundWindow(hwnd))
            {
                // Tap Alt once to satisfy Windows foreground lock, then retry SetForegroundWindow cleanly
                keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
                keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
        }
        finally
        {
            if (attachedTarget) AttachThreadInput(curThread, targetThread, false);
            if (attachedFg) AttachThreadInput(curThread, fgThread, false);
        }
    }

    public static string TryGetProcessPath(int pid)
    {
        var hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc == IntPtr.Zero) return "";
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageName(hProc, 0, sb, ref size) ? sb.ToString() : "";
        }
        finally
        {
            CloseHandle(hProc);
        }
    }

    private static string GetFriendlyExeName(string exePath, string fallback)
    {
        try
        {
            if (File.Exists(exePath))
            {
                var info = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrWhiteSpace(info.FileDescription)) return info.FileDescription.Trim();
                if (!string.IsNullOrWhiteSpace(info.ProductName)) return info.ProductName.Trim();
            }
        }
        catch
        {
            // Ignore.
        }
        return string.IsNullOrWhiteSpace(fallback) ? Path.GetFileNameWithoutExtension(exePath) : fallback;
    }

    private static string GetWindowTitle(IntPtr hwnd)
    {
        int len = GetWindowTextLength(hwnd);
        if (len <= 0) return "";
        var sb = new StringBuilder(len + 1);
        GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString().Trim();
    }

    private static string GetWindowClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(128);
        int n = GetClassName(hwnd, sb, sb.Capacity);
        return n > 0 ? sb.ToString() : "";
    }

    private static bool IsCloaked(IntPtr hwnd)
    {
        int cloaked = 0;
        int hr = DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int));
        return hr == 0 && cloaked != 0;
    }

    public void Dispose()
    {
        _disposed = true;
        _pollTimer.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_SYSMENU = 0x00080000;
    private const int WS_THICKFRAME = 0x00040000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_APPWINDOW = 0x00040000;
    private const uint GW_OWNER = 4;
    private const int SW_SHOW = 5;
    private const int SW_RESTORE = 9;
    private const int DWMWA_CLOAKED = 14;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const byte VK_MENU = 0x12;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr hObject);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
}
