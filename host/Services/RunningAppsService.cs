using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace LuminaDesk.Services;

public enum FocusStepResult
{
    Failed = 0,
    AlreadyFocused = 1,
    DirectForeground = 2,
    SwitchToWindow = 3,
    AttachedThread = 4,
    AltCtrlTap = 5,
}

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
        "steam.exe", "chatgpt.exe", "discord.exe", "telegram.exe", "feishu.exe", "lark.exe",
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
    private readonly ConcurrentDictionary<int, string> _pidPathCache = new();
    private static readonly ConcurrentDictionary<string, string> FriendlyNameCache = new(StringComparer.OrdinalIgnoreCase);
    private string _lastSig = "";
    private int _sessionInteractive = 1;
    private int _pollInFlight;
    private int _refreshScheduled;
    private bool _disposed;

    private static readonly StaLaunchGate ActivationGate = new(capacity: 4);
    private const int ActivationBudgetMs = 3500;

    public event Action<RunningAppsSnapshot>? Changed;

    public RunningAppsService(Func<HashSet<IntPtr>> ownHwndsProvider)
    {
        _ownHwndsProvider = ownHwndsProvider;
        // Relaxed 15s safety reconciliation poll; real-time <160ms updates are pushed by WinEventHookService.
        _pollTimer = new System.Threading.Timer(_ => PollAndEmit(), null, 3500, 15_000);
    }

    public void SetSessionInteractive(bool interactive)
    {
        Volatile.Write(ref _sessionInteractive, interactive ? 1 : 0);
    }

    public void NotifyExternalEvent()
    {
        if (_disposed || Volatile.Read(ref _sessionInteractive) == 0) return;
        PollAndEmit();
    }

    public static bool ShouldFilterWindowByShellState(bool isTaskbarTabDeleted, bool isHung)
    {
        return isTaskbarTabDeleted || isHung;
    }

    public static FocusStepResult SelectFocusOutcome(
        bool alreadyFg,
        bool directFg,
        bool switchFg,
        bool attachFg,
        bool altCtrlFg)
    {
        if (alreadyFg) return FocusStepResult.AlreadyFocused;
        if (directFg) return FocusStepResult.DirectForeground;
        if (switchFg) return FocusStepResult.SwitchToWindow;
        if (attachFg) return FocusStepResult.AttachedThread;
        if (altCtrlFg) return FocusStepResult.AltCtrlTap;
        return FocusStepResult.Failed;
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
            if (ShouldFilterWindowByShellState(IsTaskbarTabDeleted(hwnd), IsHungAppWindow(hwnd))) return true;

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

        foreach (var pid in EnumerateSessionProcessIds(currentSessionId))
        {
            try
            {
                var exePath = GetCachedProcessPath(pid);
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
                    ProcessId: pid,
                    IconDataUri: IconExtractor.ExtractDataUri(exePath)));
            }
            catch
            {
                // Skip inaccessible processes.
            }
        }

        return new RunningAppsSnapshot(windows, trayProcesses, phoneLinkActive);
    }

    private static List<int> EnumerateSessionProcessIds(int targetSessionId)
    {
        var result = new List<int>(256);
        IntPtr snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap == IntPtr.Zero || snap == INVALID_HANDLE_VALUE) return result;
        try
        {
            var entry = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
            if (Process32FirstW(snap, ref entry))
            {
                do
                {
                    int pid = (int)entry.th32ProcessID;
                    if (pid > 4 && ProcessIdToSessionId((uint)pid, out uint sid) && sid == (uint)targetSessionId)
                    {
                        result.Add(pid);
                    }
                }
                while (Process32NextW(snap, ref entry));
            }
        }
        finally
        {
            CloseHandle(snap);
        }
        return result;
    }

    private string GetCachedProcessPath(int pid)
    {
        if (_pidPathCache.Count > 512) _pidPathCache.Clear();
        return _pidPathCache.GetOrAdd(pid, static p => TryGetProcessPath(p));
    }

    // EnumWindows follows foreground Z-order. A switch across apps must not
    // broadcast a different list merely because those groups swapped positions.
    // Preserve order inside an app group so its most recent HWND can still change.
    internal static string BuildSnapshotSignature(RunningAppsSnapshot snap)
    {
        var groups = snap.Windows.GroupBy(w => w.ExePath, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase);
        var windows = groups.SelectMany(g => g).Select(w => $"{w.WindowId}:{w.ExePath}:{w.IsMinimized}");
        var tray = snap.TrayProcesses.Select(p => p.ExePath).OrderBy(p => p, StringComparer.OrdinalIgnoreCase);
        return $"{snap.PhoneLinkActive}|{string.Join(",", windows)}|{string.Join(",", tray)}";
    }

    private void PollAndEmit()
    {
        if (_disposed || Volatile.Read(ref _sessionInteractive) == 0) return;
        if (Interlocked.Exchange(ref _pollInFlight, 1) != 0) return;
        try
        {
            var snap = CaptureSnapshot();
            var sig = BuildSnapshotSignature(snap);
            if (sig == _lastSig) return;
            _lastSig = sig;
            Changed?.Invoke(snap);
        }
        catch
        {
            // Keep polling resilient.
        }
        finally
        {
            Volatile.Write(ref _pollInFlight, 0);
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

    public static bool IsSafeToTerminateProcess(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return false;
        if (ProcessFilter.IsIgnoredSystemProcess(exePath)) return false;
        var key = ProcessFilter.NormalizeExeKey(exePath);
        if (string.IsNullOrEmpty(key)) return false;
        if (key is "explorer.exe" or "luminadesk.exe" or "smss.exe" or "csrss.exe" or "wininit.exe"
            or "winlogon.exe" or "services.exe" or "lsass.exe" or "svchost.exe" or "dwm.exe" or "sihost.exe")
        {
            return false;
        }
        return true;
    }

    public void RequestImmediateRefresh()
    {
        if (_disposed) return;
        // Coalesce into a single delayed refresh instead of double-sweeping during app launch.
        if (Interlocked.Exchange(ref _refreshScheduled, 1) != 0) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(380);
                PollAndEmit();
            }
            finally
            {
                Volatile.Write(ref _refreshScheduled, 0);
            }
        });
    }

    /// <summary>
    /// Safely closes a running application window or background tray process.
    /// - Explorer: ONLY sends WM_CLOSE to CabinetWClass File Explorer windows, never kills shell explorer.exe.
    /// - Windowed app (force == false): sends non-blocking WM_CLOSE so apps can prompt to save unsaved documents.
    /// - Background/tray-only app or force == true: gracefully requests exit then terminates non-system user-session
    ///   processes matching the app exeKey.
    /// </summary>
    public bool CloseApp(long? windowId, string? exePath, bool force = false)
    {
        string resolvedPath = exePath?.Trim() ?? "";
        if (resolvedPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(resolvedPath))
        {
            var sc = IconExtractor.ResolveShortcutInfo(resolvedPath);
            if (!string.IsNullOrWhiteSpace(sc.TargetPath) && File.Exists(sc.TargetPath))
            {
                resolvedPath = sc.TargetPath;
            }
        }

        var ownHwnds = _ownHwndsProvider();
        IntPtr targetHwnd = IntPtr.Zero;
        if (windowId.HasValue && windowId.Value != 0)
        {
            var h = new IntPtr(windowId.Value);
            if (IsWindow(h) && !ownHwnds.Contains(h))
            {
                targetHwnd = h;
                if (string.IsNullOrWhiteSpace(resolvedPath))
                {
                    GetWindowThreadProcessId(h, out var wpid);
                    if (wpid != 0) resolvedPath = TryGetProcessPath((int)wpid);
                }
            }
        }

        var targetKey = ProcessFilter.NormalizeExeKey(resolvedPath);

        // Special safety rule: NEVER terminate explorer.exe — only close CabinetWClass File Explorer windows.
        if (targetKey.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase))
        {
            bool closedAny = false;
            if (targetHwnd != IntPtr.Zero &&
                GetWindowClassName(targetHwnd).Equals("CabinetWClass", StringComparison.OrdinalIgnoreCase))
            {
                PostMessage(targetHwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                closedAny = true;
            }
            if (!closedAny || force)
            {
                EnumWindows((hwnd, _) =>
                {
                    if (ownHwnds.Contains(hwnd)) return true;
                    if (!GetWindowClassName(hwnd).Equals("CabinetWClass", StringComparison.OrdinalIgnoreCase)) return true;
                    PostMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    closedAny = true;
                    return force; // close 1 window on normal close, all File Explorer windows on force
                }, IntPtr.Zero);
            }
            if (closedAny) RequestImmediateRefresh();
            return closedAny;
        }

        bool postedClose = false;
        if (targetHwnd != IntPtr.Zero)
        {
            PostMessage(targetHwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            postedClose = true;
        }
        else if (!string.IsNullOrEmpty(targetKey))
        {
            var visibleWin = FindVisibleWindowByExeKey(targetKey);
            if (visibleWin != IntPtr.Zero)
            {
                PostMessage(visibleWin, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                postedClose = true;
            }
        }

        // If user requested normal close and a visible window accepted WM_CLOSE, stop here to preserve save prompts.
        if (!force && postedClose)
        {
            RequestImmediateRefresh();
            return true;
        }

        // Background tray-only app (no visible window) or explicit Force Quit ("彻底退出后台"):
        if (string.IsNullOrEmpty(targetKey) || !IsSafeToTerminateProcess(resolvedPath))
        {
            if (postedClose) RequestImmediateRefresh();
            return postedClose;
        }

        bool killedOrClosed = postedClose;
        int myPid = Environment.ProcessId;
        int mySession = Process.GetCurrentProcess().SessionId;
        var matched = new List<Process>();

        foreach (var proc in Process.GetProcesses())
        {
            bool keep = false;
            try
            {
                if (proc.Id == myPid || proc.SessionId != mySession) continue;
                var p = TryGetProcessPath(proc.Id);
                if (!IsSafeToTerminateProcess(p)) continue;
                if (ProcessFilter.NormalizeExeKey(p).Equals(targetKey, StringComparison.OrdinalIgnoreCase))
                {
                    matched.Add(proc);
                    keep = true;
                }
            }
            catch
            {
                // Ignore inaccessible processes.
            }
            finally
            {
                if (!keep) proc.Dispose();
            }
        }

        if (matched.Count > 0)
        {
            killedOrClosed = true;
            _ = Task.Run(async () =>
            {
                try
                {
                    foreach (var p in matched)
                    {
                        try { p.CloseMainWindow(); } catch { }
                    }
                    await Task.Delay(force ? 180 : 320);
                    foreach (var p in matched)
                    {
                        try
                        {
                            if (!p.HasExited)
                            {
                                p.Kill(entireProcessTree: true);
                            }
                        }
                        catch { }
                        finally
                        {
                            p.Dispose();
                        }
                    }
                }
                finally
                {
                    PollAndEmit();
                    await Task.Delay(500);
                    PollAndEmit();
                }
            });
        }

        if (killedOrClosed) RequestImmediateRefresh();
        return killedOrClosed;
    }

    private IntPtr FindVisibleWindowByExeKey(string targetExeKey)
    {
        var ownHwnds = _ownHwndsProvider();
        IntPtr found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            if (ownHwnds.Contains(hwnd)) return true;
            if (!IsWindowVisible(hwnd) || IsCloaked(hwnd)) return true;
            var exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            bool isTool = (exStyle & WS_EX_TOOLWINDOW) != 0;
            bool hasUnflaggedOwner = GetWindow(hwnd, GW_OWNER) != IntPtr.Zero && (exStyle & WS_EX_APPWINDOW) == 0;
            if (isTool || hasUnflaggedOwner || string.IsNullOrWhiteSpace(GetWindowTitle(hwnd))) return true;
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0) return true;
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

    private static bool IsInternalTrayOrMessageWindow(string className, string title)
    {
        if (string.IsNullOrEmpty(className) && string.IsNullOrEmpty(title)) return false;
        if (className.Contains("TrayIcon", StringComparison.OrdinalIgnoreCase) ||
            className.Contains("MessageWindow", StringComparison.OrdinalIgnoreCase) ||
            className.Equals("Chrome_WidgetWin_0", StringComparison.OrdinalIgnoreCase) ||
            className.Equals("OleDdeWndClass", StringComparison.OrdinalIgnoreCase) ||
            className.Equals("IME", StringComparison.OrdinalIgnoreCase) ||
            className.StartsWith("MSCTFIME", StringComparison.OrdinalIgnoreCase) ||
            className.StartsWith("GDI+ Hook", StringComparison.OrdinalIgnoreCase) ||
            className.StartsWith(".NET-Broadcast", StringComparison.OrdinalIgnoreCase) ||
            className.Contains("Tooltip", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (title.Contains("TrayIconMessageWindow", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("DDE Server Window", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Default IME", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("MSCTFIME UI", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return false;
    }

    public static bool IsIgnoredHiddenHelperWindow(string className, string title)
    {
        return IsInternalTrayOrMessageWindow(className, title);
    }

    /// <summary>
    /// Strictly distinguishes a real application's tray-hidden main window (e.g., WeChat's Qt51514QWindowIcon,
    /// ChatGPT/QQ/Bilibili's Chrome_WidgetWin_1) from invisible helper/tray/DDE/shadow windows.
    /// </summary>
    public static bool IsRealHiddenMainWindow(
        string className,
        string title,
        int style,
        int exStyle,
        int width,
        int height)
    {
        if (string.IsNullOrWhiteSpace(title)) return false;
        if (IsInternalTrayOrMessageWindow(className, title)) return false;
        if ((exStyle & WS_EX_TOOLWINDOW) != 0) return false;
        if (width < 240 || height < 160) return false;

        bool hasAppWindow = (exStyle & WS_EX_APPWINDOW) != 0;
        bool hasResizableFrameOrMinMax = (style & (WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX)) != 0;
        return hasAppWindow || hasResizableFrameOrMinMax;
    }

    private static readonly HashSet<string> SafeSingleInstanceRelaunchExes = new(StringComparer.OrdinalIgnoreCase)
    {
        "cloudmusic.exe", "bilibili.exe", "哔哩哔哩.exe", "discord.exe",
        "feishu.exe", "lark.exe", "dingtalk.exe", "spotify.exe",
        "qqmusic.exe", "telegram.exe", "wegame.exe", "epicgameslauncher.exe",
    };

    private static readonly HashSet<string> SysCommandRestoreExes = new(StringComparer.OrdinalIgnoreCase)
    {
        "weixin.exe", "wechat.exe", "qq.exe", "qqex.exe",
    };

    private static readonly System.Text.RegularExpressions.Regex WindowsAppsPathRegex = new(
        @"\\WindowsApps\\([^\\_]+)_(\d+\.\d+\.\d+\.\d+)_[^\\]*__([a-z0-9]+)\\",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    public static string ResolveTrayWakeStrategy(string? exeKey)
    {
        var key = (exeKey ?? "").Trim().ToLowerInvariant();
        if (key == "steam.exe") return "protocol:steam://open/main";
        if (key == "chatgpt.exe") return "aumid";
        if (SafeSingleInstanceRelaunchExes.Contains(key)) return "relaunch-single-instance";
        if (SysCommandRestoreExes.Contains(key)) return "syscommand-restore";
        return "switch-window";
    }

    public static bool ShouldSkipAttachThreadInput(string? fgClassName)
    {
        return string.Equals(fgClassName, "Progman", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(fgClassName, "WorkerW", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsAppLaunchTarget(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var clean = path.Trim();
        return clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
               clean.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
    }

    public static string TryDeriveWindowsAppsAumid(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return "";
        var m = WindowsAppsPathRegex.Match(exePath.Trim());
        if (!m.Success) return "";
        var family = $"{m.Groups[1].Value}_{m.Groups[3].Value}!App";
        return IsSafeAppUmid(family) ? family : "";
    }

    public static bool StartProcessOnSta(ProcessStartInfo psi)
    {
        // Called inside ActivateApp's isolated STA, or independently by reveal-in-Explorer etc.
        bool Start()
        {
            if (!StaLaunchGate.MayDispatch) return false;
            using var launched = Process.Start(psi);
            // ShellExecute can succeed without returning a Process (e.g. DDE).
            return true;
        }
        if (StaLaunchGate.IsWorker) return Start();
        return ActivationGate.TryRun($"launch:{psi.FileName}\0{psi.Arguments}", ActivationBudgetMs, Start);
    }

    private static void LogActivation(string detail)
    {
        try
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LuminaDesk",
                "activation.log");
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(path) && new FileInfo(path).Length > 12_000)
            {
                File.WriteAllText(path, "");
            }
            File.AppendAllText(path, $"[{DateTime.Now:HH:mm:ss.fff}] {detail}\n");
        }
        catch { }
    }

    /// <summary>
    /// Focuses an existing running window cleanly WITHOUT blocking cross-process message queues,
    /// WITHOUT injecting Alt/Right-Alt keystrokes, and WITHOUT spawning duplicate app instances.
    /// </summary>
    public bool ActivateApp(long? windowId, string? exePath, string? appUmid, bool allowLaunchNew = true)
    {
        string key = !string.IsNullOrWhiteSpace(exePath) ? exePath.Trim() :
            !string.IsNullOrWhiteSpace(appUmid) ? appUmid.Trim() : $"hwnd:{windowId}";
        return ActivationGate.TryRun($"activate:{key}", ActivationBudgetMs,
            () => ActivateAppCore(windowId, exePath, appUmid, allowLaunchNew));
    }

    private bool ActivateAppCore(long? windowId, string? exePath, string? appUmid, bool allowLaunchNew)
    {
        var sw = Stopwatch.StartNew();

        // 1. Direct HWND activation (strictly verify it is alive, visible, and NOT an internal tray/helper window)
        if (windowId.HasValue && windowId.Value != 0)
        {
            var hwnd = new IntPtr(windowId.Value);
            if (IsWindow(hwnd) && !_ownHwndsProvider().Contains(hwnd))
            {
                var cls = GetWindowClassName(hwnd);
                var ttl = GetWindowTitle(hwnd);
                if (!IsInternalTrayOrMessageWindow(cls, ttl) && (IsWindowVisible(hwnd) || IsCloaked(hwnd)))
                {
                    GetWindowThreadProcessId(hwnd, out var pid);
                    var actualKey = ProcessFilter.NormalizeExeKey(GetCachedProcessPath((int)pid));
                    var requestedKey = ProcessFilter.NormalizeExeKey(exePath);
                    // A previous HWND can be recycled. Never activate an unrelated app on a WeChat click.
                    if (IsWeChatKey(requestedKey) && !IsWeChatKey(actualKey))
                        LogActivation($"wechat.stale-hwnd 0x{hwnd.ToInt64():X}");
                    else
                    {
                        var focus = IsWeChatKey(actualKey) ? RestoreAndFocusWeChat(hwnd) : ForceFocusWindow(hwnd);
                        if (focus != FocusStepResult.AlreadyFocused) RequestImmediateRefresh();
                        LogActivation($"direct-hwnd 0x{hwnd.ToInt64():X} result={focus} {sw.ElapsedMilliseconds}ms");
                        return focus != FocusStepResult.Failed;
                    }
                }
            }
        }

        // Resolve .lnk shortcuts on STA thread so WScript.Shell COM never stalls on MTA ThreadPool.
        string resolvedPath = exePath?.Trim() ?? "";
        if (resolvedPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(resolvedPath))
        {
            var lnkTarget = IconExtractor.ResolveShortcutInfo(resolvedPath).TargetPath;
            if (!string.IsNullOrWhiteSpace(lnkTarget) && File.Exists(lnkTarget))
            {
                resolvedPath = lnkTarget;
            }
        }

        var targetKey = ProcessFilter.NormalizeExeKey(resolvedPath);

        // 2. Smart 3-tier existing window lookup:
        //    Tier 1: Visible/Minimized window -> native SwitchToThisWindow (zero freeze, zero Alt hack)
        //    Tier 2: Cloaked (virtual desktop) window -> native SwitchToThisWindow
        //    Tier 3: Tray-hidden REAL main window -> safe per-app wake strategy (NEVER raw ShowWindowAsync(SW_SHOW)!)
        if (!string.IsNullOrEmpty(targetKey))
        {
            var (existingWin, isHiddenTray) = FindBestWindowByExeKeyDetailed(targetKey);
            if (existingWin != IntPtr.Zero)
            {
                if (!isHiddenTray)
                {
                    var focus = IsWeChatKey(targetKey) ? RestoreAndFocusWeChat(existingWin) : ForceFocusWindow(existingWin);
                    if (focus != FocusStepResult.AlreadyFocused) RequestImmediateRefresh();
                    LogActivation($"visible-win {targetKey} result={focus} {sw.ElapsedMilliseconds}ms");
                    return focus != FocusStepResult.Failed;
                }

                // Tray-hidden app: use safe per-app wake strategy to avoid popping frozen Qt/Electron ghost HWNDs!
                var strat = ResolveTrayWakeStrategy(targetKey);
                LogActivation($"tray-wake {targetKey} strat={strat} hwnd=0x{existingWin.ToInt64():X}");
                if (strat == "protocol:steam://open/main")
                {
                    bool ok = StartProcessOnSta(new ProcessStartInfo { FileName = "steam://open/main", UseShellExecute = true });
                    RequestImmediateRefresh();
                    return ok;
                }
                if (strat == "aumid")
                {
                    string aumid = IsSafeAppUmid(appUmid) ? appUmid!.Trim() : TryDeriveWindowsAppsAumid(resolvedPath);
                    if (string.IsNullOrEmpty(aumid)) aumid = TryDeriveWindowsAppsAumid(exePath);
                    if (IsSafeAppUmid(aumid))
                    {
                        bool ok = StartProcessOnSta(new ProcessStartInfo
                        {
                            FileName = "explorer.exe",
                            Arguments = $"\"shell:AppsFolder\\{aumid}\"",
                            UseShellExecute = true,
                        });
                        RequestImmediateRefresh();
                        return ok;
                    }
                    if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
                    {
                        bool ok = StartProcessOnSta(new ProcessStartInfo { FileName = exePath.Trim(), UseShellExecute = true });
                        RequestImmediateRefresh();
                        return ok;
                    }
                }
                if (strat == "relaunch-single-instance" && !string.IsNullOrWhiteSpace(resolvedPath) && File.Exists(resolvedPath))
                {
                    bool ok = StartProcessOnSta(new ProcessStartInfo { FileName = resolvedPath, UseShellExecute = true });
                    RequestImmediateRefresh();
                    return ok;
                }
                if (strat == "syscommand-restore")
                {
                    bool sent = IsWeChatKey(targetKey)
                        ? RestoreAndFocusWeChat(existingWin) != FocusStepResult.Failed
                        : WakeHiddenMainWindowSafely(existingWin);
                    RequestImmediateRefresh();
                    LogActivation($"tray-wake-result {targetKey} confirmed={sent} {sw.ElapsedMilliseconds}ms");
                    return sent;
                }

                var wake = ForceFocusWindow(existingWin);
                RequestImmediateRefresh();
                return wake != FocusStepResult.Failed;
            }
        }

        // 3. Running app with no top-level HWND (e.g. Steam / single-instance media player closed to tray)
        if (!allowLaunchNew)
        {
            var strat = ResolveTrayWakeStrategy(targetKey);
            if (strat == "protocol:steam://open/main")
            {
                bool ok = StartProcessOnSta(new ProcessStartInfo { FileName = "steam://open/main", UseShellExecute = true });
                RequestImmediateRefresh();
                LogActivation($"tray-nohwnd {targetKey} strat={strat} ok={ok}");
                return ok;
            }
            if (strat == "aumid")
            {
                string aumid = IsSafeAppUmid(appUmid) ? appUmid!.Trim() : TryDeriveWindowsAppsAumid(resolvedPath);
                if (string.IsNullOrEmpty(aumid)) aumid = TryDeriveWindowsAppsAumid(exePath);
                if (IsSafeAppUmid(aumid))
                {
                    bool ok = StartProcessOnSta(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"\"shell:AppsFolder\\{aumid}\"",
                        UseShellExecute = true,
                    });
                    RequestImmediateRefresh();
                    LogActivation($"tray-nohwnd {targetKey} strat=aumid ok={ok}");
                    return ok;
                }
            }
            if (strat == "relaunch-single-instance" && !string.IsNullOrWhiteSpace(resolvedPath) && File.Exists(resolvedPath))
            {
                bool ok = StartProcessOnSta(new ProcessStartInfo { FileName = resolvedPath, UseShellExecute = true });
                RequestImmediateRefresh();
                LogActivation($"tray-nohwnd {targetKey} strat={strat} ok={ok}");
                return ok;
            }
            // NEVER spawn a duplicate instance of multi-instance apps (WeChat/QQ/Chrome) from "Running Apps"!
            LogActivation($"tray-nohwnd-skip {targetKey} allowLaunchNew=false");
            return false;
        }

        // 4. Launch new app ONLY when allowLaunchNew == true (e.g. clicking an unlaunched pinned app on Dock)
        string launchPath = !string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath)
            ? exePath.Trim()
            : resolvedPath;
        if (!string.IsNullOrWhiteSpace(launchPath) && File.Exists(launchPath))
        {
            bool ok = StartProcessOnSta(new ProcessStartInfo
            {
                FileName = launchPath,
                UseShellExecute = true,
            });
            LogActivation($"launch-path {targetKey} ok={ok} {sw.ElapsedMilliseconds}ms");
            // An ambiguous native outcome must not dispatch a second launch.
            return ok;
        }

        // 5. Fallback for MSIX / WindowsApps pinned apps whose versioned path auto-updated (e.g. OpenAI.Codex / ChatGPT)
        string effectiveUmid = IsSafeAppUmid(appUmid) ? appUmid!.Trim() : TryDeriveWindowsAppsAumid(exePath);
        if (IsSafeAppUmid(effectiveUmid))
        {
            bool ok = StartProcessOnSta(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"shell:AppsFolder\\{effectiveUmid}\"",
                UseShellExecute = true,
            });
            LogActivation($"launch-aumid {effectiveUmid} ok={ok} {sw.ElapsedMilliseconds}ms");
            return ok;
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
            if (StartProcessOnSta(new ProcessStartInfo { FileName = launchArgs!.Trim(), UseShellExecute = true }))
            {
                return true;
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
            return ForceFocusWindow(hwnd) != FocusStepResult.Failed;
        }

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                var p = GetCachedProcessPath(proc.Id);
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
    /// Tier 3: Strictly validated tray-hidden REAL main window (filters out WxTrayIconMessageWindow,
    ///         Chrome_WidgetWin_0, OleDdeWndClass, tooltips, and small helper windows).
    /// </summary>
    private IntPtr FindBestWindowByExeKey(string targetExeKey)
    {
        return FindBestWindowByExeKeyDetailed(targetExeKey).Hwnd;
    }

    private (IntPtr Hwnd, bool IsHiddenTray) FindBestWindowByExeKeyDetailed(string targetExeKey)
    {
        var ownHwnds = _ownHwndsProvider();
        bool isExplorer = targetExeKey.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase);

        IntPtr tier1Visible = IntPtr.Zero;
        IntPtr tier2Cloaked = IntPtr.Zero;
        IntPtr tier3HiddenMain = IntPtr.Zero;
        long tier3Area = 0;

        EnumWindows((hwnd, _) =>
        {
            if (ownHwnds.Contains(hwnd)) return true;

            var cls = GetWindowClassName(hwnd);
            if (isExplorer && !cls.Equals("CabinetWClass", StringComparison.OrdinalIgnoreCase)) return true;

            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0) return true;
            var p = GetCachedProcessPath((int)pid);
            if (!ProcessFilter.NormalizeExeKey(p).Equals(targetExeKey, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            bool isTool = (exStyle & WS_EX_TOOLWINDOW) != 0;
            bool hasUnflaggedOwner = GetWindow(hwnd, GW_OWNER) != IntPtr.Zero && (exStyle & WS_EX_APPWINDOW) == 0;
            var title = GetWindowTitle(hwnd);
            if (isTool || hasUnflaggedOwner || string.IsNullOrWhiteSpace(title)) return true;
            if (IsInternalTrayOrMessageWindow(cls, title)) return true;
            if (IsTaskbarTabDeleted(hwnd)) return true;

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
            else if (!visible)
            {
                var style = GetWindowLong(hwnd, GWL_STYLE);
                int w = 0, h = 0;
                if (GetWindowRect(hwnd, out var r))
                {
                    w = r.Right - r.Left;
                    h = r.Bottom - r.Top;
                }
                if (IsRealHiddenMainWindow(cls, title, style, exStyle, w, h))
                {
                    long area = (long)w * h;
                    if (area > tier3Area)
                    {
                        tier3Area = area;
                        tier3HiddenMain = hwnd;
                    }
                }
            }
            return true;
        }, IntPtr.Zero);

        if (tier1Visible != IntPtr.Zero) return (tier1Visible, false);
        if (tier2Cloaked != IntPtr.Zero) return (tier2Cloaked, false);
        return (tier3HiddenMain, tier3HiddenMain != IntPtr.Zero);
    }

    internal static bool IsWeChatKey(string? key) =>
        string.Equals(key, "weixin.exe", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(key, "wechat.exe", StringComparison.OrdinalIgnoreCase);

    internal static bool IsRestoredInteractiveWindow(bool valid, bool visible, bool minimized, bool hung, bool foreground, bool queueResponsive)
        => valid && visible && !minimized && !hung && foreground && queueResponsive;

    // Qt windows can report foreground before a posted restore is processed. Check the actual
    // window state plus a bounded no-op message on the activation worker, not on the Dock UI.
    // A responsive queue is not proof that WeChat has painted its content.
    private static FocusStepResult RestoreAndFocusWeChat(IntPtr hwnd)
    {
        if (!StaLaunchGate.MayDispatch || hwnd == IntPtr.Zero || !IsWindow(hwnd) || IsHungAppWindow(hwnd))
        {
            LogActivation($"wechat.restore-rejected hwnd=0x{hwnd.ToInt64():X} invalid-or-hung");
            return FocusStepResult.Failed;
        }

        var sw = Stopwatch.StartNew();
        GetWindowThreadProcessId(hwnd, out var pid);
        bool wasMinimized = IsIconic(hwnd), wasVisible = IsWindowVisible(hwnd);
        bool alreadyFocused = GetForegroundWindow() == hwnd && !wasMinimized && wasVisible;
        if (!wasVisible || wasMinimized)
        {
            // Use the application's own window command, then wait before focusing it.
            if (!PostMessage(hwnd, WM_SYSCOMMAND, new IntPtr(SC_RESTORE), IntPtr.Zero))
            {
                LogActivation($"wechat.restore-post-failed hwnd=0x{hwnd.ToInt64():X}");
                return FocusStepResult.Failed;
            }
            while (sw.ElapsedMilliseconds < 450 && StaLaunchGate.MayDispatch &&
                   IsWindow(hwnd) && (!IsWindowVisible(hwnd) || IsIconic(hwnd)))
                Thread.Sleep(10);
        }

        if (!StaLaunchGate.MayDispatch || !IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd) || IsHungAppWindow(hwnd))
        {
            LogActivation($"wechat.restore-unconfirmed hwnd=0x{hwnd.ToInt64():X} visible={IsWindowVisible(hwnd)} minimized={IsIconic(hwnd)} {sw.ElapsedMilliseconds}ms");
            return FocusStepResult.Failed;
        }

        if (GetForegroundWindow() != hwnd)
        {
            if (pid != 0) AllowSetForegroundWindow(pid);
            SetForegroundWindow(hwnd);
            WaitUntilForeground(hwnd, 50);
        }

        bool foreground = GetForegroundWindow() == hwnd;
        bool responsive = foreground && StaLaunchGate.MayDispatch &&
            SendMessageTimeout(hwnd, 0 /* WM_NULL */, UIntPtr.Zero, IntPtr.Zero,
                0x0002 /* SMTO_ABORTIFHUNG */, 300, out _) != IntPtr.Zero;
        bool confirmed = IsRestoredInteractiveWindow(IsWindow(hwnd), IsWindowVisible(hwnd), IsIconic(hwnd),
            IsHungAppWindow(hwnd), GetForegroundWindow() == hwnd, responsive);
        LogActivation($"wechat.restore-check hwnd=0x{hwnd.ToInt64():X} pid={pid} previousVisible={wasVisible} previousMinimized={wasMinimized} foreground={foreground} queueResponsive={responsive} confirmed={confirmed} {sw.ElapsedMilliseconds}ms");
        return !confirmed ? FocusStepResult.Failed : alreadyFocused ? FocusStepResult.AlreadyFocused : FocusStepResult.DirectForeground;
    }

    private static bool WakeHiddenMainWindowSafely(IntPtr hwnd)
    {
        if (!StaLaunchGate.MayDispatch || hwnd == IntPtr.Zero || !IsWindow(hwnd) || IsHungAppWindow(hwnd)) return false;
        GetWindowThreadProcessId(hwnd, out var targetPid);
        if (targetPid != 0) AllowSetForegroundWindow(targetPid);
        // The application owns its tray behavior. Report success only when it actually takes focus.
        if (!PostMessage(hwnd, WM_SYSCOMMAND, new IntPtr(SC_RESTORE), IntPtr.Zero)) return false;
        SetForegroundWindow(hwnd);
        return WaitUntilForeground(hwnd, 30);
    }

    private static bool WaitUntilForeground(IntPtr target, int maxRetriesMs)
    {
        for (int i = 0; i < maxRetriesMs; i++)
        {
            if (GetForegroundWindow() == target) return true;
            Thread.Sleep(1);
        }
        return GetForegroundWindow() == target;
    }

    /// <summary>Request foreground activation without attaching input queues or injecting keys.</summary>
    public static FocusStepResult ForceFocusWindow(IntPtr hwnd)
    {
        if (!StaLaunchGate.MayDispatch || hwnd == IntPtr.Zero || !IsWindow(hwnd) || IsHungAppWindow(hwnd))
            return FocusStepResult.Failed;
        if (GetForegroundWindow() == hwnd && !IsIconic(hwnd)) return FocusStepResult.AlreadyFocused;

        GetWindowThreadProcessId(hwnd, out var targetPid);
        if (targetPid == (uint)Environment.ProcessId)
        {
            // Dock's own popup: never sleep on its UI thread.
            ShowWindow(hwnd, IsIconic(hwnd) ? SW_RESTORE : SW_SHOW);
            SetForegroundWindow(hwnd);
            return GetForegroundWindow() == hwnd ? FocusStepResult.DirectForeground : FocusStepResult.Failed;
        }

        if (targetPid != 0) AllowSetForegroundWindow(targetPid);
        if (IsIconic(hwnd)) PostMessage(hwnd, WM_SYSCOMMAND, new IntPtr(SC_RESTORE), IntPtr.Zero);
        SetForegroundWindow(hwnd);
        if (WaitUntilForeground(hwnd, 10)) return FocusStepResult.DirectForeground;

        // Respect Windows foreground policy: never couple input queues or synthesize keystrokes.
        if (!StaLaunchGate.MayDispatch) return FocusStepResult.Failed;
        SwitchToThisWindow(hwnd, true);
        return WaitUntilForeground(hwnd, 20) ? FocusStepResult.SwitchToWindow : FocusStepResult.Failed;
    }

    private static bool IsTaskbarTabDeleted(IntPtr hwnd)
    {
        return GetProp(hwnd, "ITaskList_Deleted") != IntPtr.Zero;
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
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return string.IsNullOrWhiteSpace(fallback) ? "" : fallback;
        }

        if (FriendlyNameCache.TryGetValue(exePath, out var cached))
        {
            return !string.IsNullOrEmpty(cached)
                ? cached
                : (string.IsNullOrWhiteSpace(fallback) ? Path.GetFileNameWithoutExtension(exePath) : fallback);
        }

        string resolved = "";
        try
        {
            if (File.Exists(exePath))
            {
                var info = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrWhiteSpace(info.FileDescription)) resolved = info.FileDescription.Trim();
                else if (!string.IsNullOrWhiteSpace(info.ProductName)) resolved = info.ProductName.Trim();
            }
        }
        catch
        {
            // Ignore.
        }

        if (FriendlyNameCache.Count > 512) FriendlyNameCache.Clear();
        FriendlyNameCache[exePath] = resolved;
        if (!string.IsNullOrEmpty(resolved)) return resolved;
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
    private const int WS_MINIMIZEBOX = 0x00020000;
    private const int WS_MAXIMIZEBOX = 0x00010000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_APPWINDOW = 0x00040000;
    private const uint GW_OWNER = 4;
    private const int SW_SHOW = 5;
    private const int SW_RESTORE = 9;
    private const uint WM_CLOSE = 0x0010;
    private const uint WM_SYSCOMMAND = 0x0112;
    private const int SC_RESTORE = 0xF120;
    private const int DWMWA_CLOAKED = 14;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint TH32CS_SNAPPROCESS = 0x00000002;
    private static readonly IntPtr INVALID_HANDLE_VALUE = new(-1);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }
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
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern void SwitchToThisWindow(IntPtr hWnd, bool fAltTab);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint dwProcessId);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsHungAppWindow(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, UIntPtr wParam, IntPtr lParam, uint flags, uint timeout, out UIntPtr result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr hWnd, string lpString);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();



    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);
    [DllImport("kernel32.dll")] private static extern bool ProcessIdToSessionId(uint dwProcessId, out uint pSessionId);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr hObject);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
}
