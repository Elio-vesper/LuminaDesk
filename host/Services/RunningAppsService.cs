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
    private readonly Func<HashSet<IntPtr>> _ownHwndsProvider;
    private readonly System.Threading.Timer _pollTimer;
    private string _lastSig = "";
    private bool _disposed;

    public event Action<RunningAppsSnapshot>? Changed;

    public RunningAppsService(Func<HashSet<IntPtr>> ownHwndsProvider)
    {
        _ownHwndsProvider = ownHwndsProvider;
        _pollTimer = new System.Threading.Timer(_ => PollAndEmit(), null, 2000, 2000);
    }

    public RunningAppsSnapshot CaptureSnapshot()
    {
        var ownHwnds = _ownHwndsProvider();
        var windows = new List<WindowAppDto>();
        var windowExeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        EnumWindows((hwnd, _) =>
        {
            if (ownHwnds.Contains(hwnd)) return true;
            if (!IsWindowVisible(hwnd)) return true;
            if (IsCloaked(hwnd)) return true;

            var exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            if ((exStyle & WS_EX_TOOLWINDOW) != 0) return true;
            if (GetWindow(hwnd, GW_OWNER) != IntPtr.Zero && (exStyle & WS_EX_APPWINDOW) == 0) return true;

            var title = GetWindowTitle(hwnd);
            if (string.IsNullOrWhiteSpace(title)) return true;

            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0) return true;

            var exePath = TryGetProcessPath((int)pid);
            if (ProcessFilter.IsIgnoredSystemProcess(exePath)) return true;

            var exeKey = ProcessFilter.NormalizeExeKey(exePath);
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
                var exePath = TryGetProcessPath(proc.Id);
                if (string.IsNullOrWhiteSpace(exePath)) continue;

                var exeKey = ProcessFilter.NormalizeExeKey(exePath);
                if (exeKey.Equals("phoneexperiencehost.exe", StringComparison.OrdinalIgnoreCase))
                {
                    phoneLinkActive = true;
                    continue;
                }

                if (ProcessFilter.IsIgnoredSystemProcess(exePath)) continue;
                if (windowExeKeys.Contains(exeKey) || !seenTrayExes.Add(exeKey)) continue;

                // Keep tray-minimized desktop apps (those outside system dirs with a valid product name)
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

    public bool ActivateApp(long? windowId, string? exePath, string? appUmid)
    {
        if (windowId.HasValue && windowId.Value != 0)
        {
            var hwnd = new IntPtr(windowId.Value);
            if (IsWindow(hwnd))
            {
                ForceFocusWindow(hwnd);
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
        {
            var targetKey = ProcessFilter.NormalizeExeKey(exePath);
            var existingWin = FindWindowByExeKey(targetKey);
            if (existingWin != IntPtr.Zero)
            {
                ForceFocusWindow(existingWin);
                return true;
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = true,
                });
                return true;
            }
            catch
            {
                // Fall through.
            }
        }

        if (IsSafeAppUmid(appUmid))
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
        // Prefer waking desktop WeChat or QQ when clicking Phone Link WeChat/QQ notifications
        if (string.Equals(sourceHint, "wechat", StringComparison.OrdinalIgnoreCase))
        {
            if (TryWakeRunningExe("weixin.exe") || TryWakeRunningExe("wechat.exe")) return true;
        }
        else if (string.Equals(sourceHint, "qq", StringComparison.OrdinalIgnoreCase))
        {
            if (TryWakeRunningExe("qq.exe")) return true;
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
            return ActivateApp(null, null, appUmid);
        }

        return false;
    }

    private bool TryWakeRunningExe(string targetExeKey)
    {
        var hwnd = FindWindowByExeKey(targetExeKey);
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
                    return ActivateApp(null, p, null);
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

    private IntPtr FindWindowByExeKey(string targetExeKey)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || IsCloaked(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out var pid);
            var p = TryGetProcessPath((int)pid);
            if (ProcessFilter.NormalizeExeKey(p).Equals(targetExeKey, StringComparison.OrdinalIgnoreCase))
            {
                found = hwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static void ForceFocusWindow(IntPtr hwnd)
    {
        if (IsIconic(hwnd))
        {
            ShowWindow(hwnd, SW_RESTORE);
        }
        else
        {
            ShowWindow(hwnd, SW_SHOW);
        }

        var fg = GetForegroundWindow();
        var fgThread = GetWindowThreadProcessId(fg, out _);
        var curThread = GetCurrentThreadId();
        bool attached = false;
        if (fgThread != 0 && fgThread != curThread)
        {
            attached = AttachThreadInput(curThread, fgThread, true);
        }

        try
        {
            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
        }
        finally
        {
            if (attached) AttachThreadInput(curThread, fgThread, false);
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

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_APPWINDOW = 0x00040000;
    private const uint GW_OWNER = 4;
    private const int SW_SHOW = 5;
    private const int SW_RESTORE = 9;
    private const int DWMWA_CLOAKED = 14;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr hObject);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
}
