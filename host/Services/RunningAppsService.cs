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
        if (SafeSingleInstanceRelaunchExes.Contains(key)) return "relaunch-single-instance";
        if (SysCommandRestoreExes.Contains(key)) return "syscommand-restore";
        return "switch-window";
    }

    public static string TryDeriveWindowsAppsAumid(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return "";
        var m = WindowsAppsPathRegex.Match(exePath.Trim());
        if (!m.Success) return "";
        var family = $"{m.Groups[1].Value}_{m.Groups[3].Value}!App";
        return IsSafeAppUmid(family) ? family : "";
    }

    private static bool StartProcessOnSta(ProcessStartInfo psi)
    {
        bool ok = false;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                Process.Start(psi);
                ok = true;
            }
            catch
            {
                ok = false;
            }
            finally
            {
                done.Set();
            }
        })
        {
            IsBackground = true,
            Name = "LuminaDesk-StaLauncher",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        done.Wait(2500);
        return ok;
    }

    private static string ResolveShortcutTargetOnSta(string lnkPath)
    {
        string target = "";
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var sc = IconExtractor.ResolveShortcutInfo(lnkPath);
                if (!string.IsNullOrWhiteSpace(sc.TargetPath) && File.Exists(sc.TargetPath))
                {
                    target = sc.TargetPath;
                }
            }
            catch { }
            finally { done.Set(); }
        })
        {
            IsBackground = true,
            Name = "LuminaDesk-LnkResolver",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        done.Wait(1500);
        return target;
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
                    ForceFocusWindow(hwnd);
                    RequestImmediateRefresh();
                    LogActivation($"direct-hwnd 0x{hwnd.ToInt64():X} cls={cls} {sw.ElapsedMilliseconds}ms");
                    return true;
                }
            }
        }

        // Resolve .lnk shortcuts on STA thread so WScript.Shell COM never stalls on MTA ThreadPool.
        string resolvedPath = exePath?.Trim() ?? "";
        if (resolvedPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(resolvedPath))
        {
            var lnkTarget = ResolveShortcutTargetOnSta(resolvedPath);
            if (!string.IsNullOrWhiteSpace(lnkTarget))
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
                    ForceFocusWindow(existingWin);
                    RequestImmediateRefresh();
                    LogActivation($"visible-win {targetKey} 0x{existingWin.ToInt64():X} {sw.ElapsedMilliseconds}ms");
                    return true;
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
                if (strat == "relaunch-single-instance" && !string.IsNullOrWhiteSpace(resolvedPath) && File.Exists(resolvedPath))
                {
                    bool ok = StartProcessOnSta(new ProcessStartInfo { FileName = resolvedPath, UseShellExecute = true });
                    RequestImmediateRefresh();
                    return ok;
                }
                if (strat == "syscommand-restore")
                {
                    WakeHiddenMainWindowSafely(existingWin);
                    RequestImmediateRefresh();
                    return true;
                }

                ForceFocusWindow(existingWin);
                RequestImmediateRefresh();
                return true;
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
            if (ok) return true;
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

    private static void WakeHiddenMainWindowSafely(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
        GetWindowThreadProcessId(hwnd, out var targetPid);
        if (targetPid != 0) AllowSetForegroundWindow(targetPid);
        // Politely request the target window's own WndProc to restore (never inject Alt or block queues).
        PostMessage(hwnd, WM_SYSCOMMAND, new IntPtr(SC_RESTORE), IntPtr.Zero);
        SwitchToThisWindow(hwnd, true);
        SetForegroundWindow(hwnd);
    }

    /// <summary>
    /// Non-blocking cross-process focus helper: uses Windows' official SwitchToThisWindow +
    /// AllowSetForegroundWindow (ZERO AttachThreadInput, ZERO synthetic Alt/Right-Alt keybd_event!)
    /// so activating Qt/Electron/Win32 apps can NEVER deadlock or trigger stuck Alt menu traps.
    /// </summary>
    public static void ForceFocusWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;

        GetWindowThreadProcessId(hwnd, out var targetPid);
        var curPid = (uint)Environment.ProcessId;

        if (targetPid == curPid)
        {
            if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
            else ShowWindow(hwnd, SW_SHOW);
            BringWindowToTop(hwnd);
            if (!SetForegroundWindow(hwnd))
            {
                SwitchToThisWindow(hwnd, true);
                SetForegroundWindow(hwnd);
            }
            return;
        }

        if (targetPid != 0)
        {
            AllowSetForegroundWindow(targetPid);
        }

        // Native OS Alt+Tab / Taskbar switcher: cleanly restores minimized windows and transfers focus
        // without thread attachment or synthetic Alt key injection.
        SwitchToThisWindow(hwnd, true);
        SetForegroundWindow(hwnd);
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
    private const uint WM_SYSCOMMAND = 0x0112;
    private const int SC_RESTORE = 0xF120;
    private const int DWMWA_CLOAKED = 14;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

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
    [DllImport("user32.dll")] private static extern void SwitchToThisWindow(IntPtr hWnd, bool fAltTab);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint dwProcessId);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr hObject);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
}
