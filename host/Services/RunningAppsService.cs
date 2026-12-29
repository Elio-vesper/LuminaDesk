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
        _ = Task.Run(async () =>
        {
            await Task.Delay(280);
            PollAndEmit();
            await Task.Delay(650);
            PollAndEmit();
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

    /// <summary>
    /// Focuses an existing running window cleanly WITHOUT blocking cross-process message queues
    /// and WITHOUT spawning duplicate app instances.
    /// When <paramref name="allowLaunchNew"/> is false (Dynamic Island "Running Apps"),
    /// NEVER calls Process.Start on an executable — strictly wakes the existing real window
    /// (plus safe steam://open/main protocol only when Steam closed its window to tray).
    /// </summary>
    public bool ActivateApp(long? windowId, string? exePath, string? appUmid, bool allowLaunchNew = true)
    {
        // 1. Direct HWND activation (strictly verify it is alive and NOT an internal tray/helper window)
        if (windowId.HasValue && windowId.Value != 0)
        {
            var hwnd = new IntPtr(windowId.Value);
            if (IsWindow(hwnd) && !_ownHwndsProvider().Contains(hwnd))
            {
                var cls = GetWindowClassName(hwnd);
                var ttl = GetWindowTitle(hwnd);
                if (!IsInternalTrayOrMessageWindow(cls, ttl))
                {
                    ForceFocusWindow(hwnd);
                    RequestImmediateRefresh();
                    return true;
                }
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

        // 2. Smart 3-tier existing window lookup:
        //    Tier 1: Visible/Minimized window
        //    Tier 2: Cloaked (virtual desktop) window
        //    Tier 3: Strictly validated tray-hidden REAL main window (NEVER WxTrayIconMessageWindow / Chrome_WidgetWin_0 / DDE)
        if (!string.IsNullOrEmpty(targetKey))
        {
            var existingWin = FindBestWindowByExeKey(targetKey);
            if (existingWin != IntPtr.Zero)
            {
                ForceFocusWindow(existingWin);
                RequestImmediateRefresh();
                return true;
            }
        }

        // 3. Special safe protocol wake for Steam (Steam destroys its main HWND when closed to tray;
        //    steam://open/main brings up the existing Steam client without spawning a duplicate).
        if (!allowLaunchNew)
        {
            if (targetKey.Equals("steam.exe", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = "steam://open/main", UseShellExecute = true });
                    RequestImmediateRefresh();
                    return true;
                }
                catch
                {
                    return false;
                }
            }
            // NEVER spawn a new executable when invoked from "Running Apps"!
            return false;
        }

        // 4. Launch new app ONLY when allowLaunchNew == true (e.g. clicking an unlaunched pinned app on Dock)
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

        if (tier1Visible != IntPtr.Zero) return tier1Visible;
        if (tier2Cloaked != IntPtr.Zero) return tier2Cloaked;
        return tier3HiddenMain;
    }

    /// <summary>
    /// Non-blocking cross-process focus helper: uses ShowWindowAsync + AllowSetForegroundWindow
    /// instead of synchronous ShowWindow / AttachThreadInput so activating Qt/Electron apps
    /// (WeChat, QQ, Steam, etc.) can NEVER deadlock LuminaDesk or the target app's UI thread.
    /// </summary>
    public static void ForceFocusWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;

        GetWindowThreadProcessId(hwnd, out var targetPid);
        var curPid = (uint)Environment.ProcessId;

        if (targetPid == curPid)
        {
            // Same-process LuminaDesk surface: safe to show & foreground directly without AttachThreadInput.
            if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
            else ShowWindow(hwnd, SW_SHOW);
            BringWindowToTop(hwnd);
            if (!SetForegroundWindow(hwnd))
            {
                keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
                keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
            return;
        }

        // Cross-process activation: strictly asynchronous so a busy target window can NEVER hang us.
        if (IsIconic(hwnd))
        {
            ShowWindowAsync(hwnd, SW_RESTORE);
        }
        else if (!IsWindowVisible(hwnd))
        {
            ShowWindowAsync(hwnd, SW_SHOW);
        }

        if (targetPid != 0)
        {
            AllowSetForegroundWindow(targetPid);
        }

        if (!SetForegroundWindow(hwnd))
        {
            // Gentle single Alt release unlocks Windows foreground transfer without coupling thread queues.
            keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
            keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
            AllowSetForegroundWindow(targetPid);
            SetForegroundWindow(hwnd);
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
    private const int WS_MINIMIZEBOX = 0x00020000;
    private const int WS_MAXIMIZEBOX = 0x00010000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_APPWINDOW = 0x00040000;
    private const uint GW_OWNER = 4;
    private const int SW_SHOW = 5;
    private const int SW_RESTORE = 9;
    private const uint WM_CLOSE = 0x0010;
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
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint dwProcessId);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr hObject);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
}
