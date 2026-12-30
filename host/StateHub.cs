using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LuminaDesk.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace LuminaDesk;

public sealed record DockItemDto(
    string Name,
    string TargetPath,
    string ExeKey,
    string IconDataUri,
    bool Pinned,
    bool Running,
    long? WindowId);

public sealed class StateHub : ApplicationContext
{
    private readonly ConfigStore _configStore;
    private readonly DesktopFolderService _desktopFolderService;
    private readonly FilmstripService _filmstripService;
    private readonly NotificationWatcherService _notificationWatcher;
    private readonly RunningAppsService _runningAppsService;
    private readonly FullscreenMonitorService _fullscreenService;
    private readonly WinEventHookService _winEventHook;
    private readonly MediaSessionService _mediaService;
    private readonly ConnectivityStatusService _connectivityService;
    private readonly ShellVisibilityService _shellVisibility;

    private readonly IslandForm _islandForm;
    private readonly DesktopCanvasForm _desktopForm;
    private readonly DockForm _dockForm;
    private readonly SettingsForm _settingsForm;
    private readonly TrayController _trayController;

    private readonly System.Windows.Forms.Timer _edgeHoverTimer;
    private readonly System.Windows.Forms.Timer _idleMemoryTimer;
    private readonly System.Diagnostics.Stopwatch _bootSw = System.Diagnostics.Stopwatch.StartNew();
    private readonly string _osLocale;
    private readonly string _previewsCachePath;
    private readonly string _bootLogPath;
    private CoreWebView2Environment? _webEnv;
    private string _uiDir = "";
    private bool _settingsInitialized;
    private JsonObject _config;
    private volatile HashSet<IntPtr> _ownHwndsSnapshot = new();
    private volatile RunningAppsSnapshot _latestRunning = new(Array.Empty<WindowAppDto>(), Array.Empty<TrayProcessDto>(), false);
    private volatile FullscreenState _latestFullscreen = new(false, false);
    private volatile Dictionary<string, IReadOnlyList<DesktopEntryDto>> _cachedDesktopPreviews = new();
    private List<DockItemDto> _latestDockItems = new();
    private long _dockLastHoverTick;
    private int _edgeTickCount;
    private bool _lastDesktopOccluded;
    private volatile bool _isNativeFileDragging;
    private string? _dragHoverDockKey;
    private long _dragHoverDockStartTick;
    private bool _dragHoverDockTriggered;
    private bool _disposing;

    public StateHub()
    {
        _osLocale = CultureInfo.CurrentUICulture.Name;
        var localRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LuminaDesk");
        _previewsCachePath = Path.Combine(localRoot, "previews-cache.json");
        _bootLogPath = Path.Combine(localRoot, "boot-timing.log");
        ResetBootLog();
        LogBoot("ctor.start");
        _configStore = new ConfigStore();
        _desktopFolderService = new DesktopFolderService();
        _filmstripService = new FilmstripService();
        _shellVisibility = new ShellVisibilityService();
        _config = _configStore.LoadOrCreateDefault(
            _osLocale,
            () => _desktopFolderService.BuildDefaultSeedApps(),
            () => _desktopFolderService.BuildFavoriteAppsSeed());
        LogBoot("ctor.afterConfig");

        // Apply native shell visibility right away so Windows icons/taskbar never linger on login.
        _shellVisibility.SetNativeDesktopIconsHidden(GetModuleBool("hideNativeDesktopIcons", true));
        _shellVisibility.SetNativeTaskbarHidden(GetModuleBool("hideNativeTaskbar", true));
        LogBoot("ctor.afterShell");

        _islandForm = new IslandForm();
        _desktopForm = new DesktopCanvasForm();
        _dockForm = new DockForm();
        _settingsForm = new SettingsForm();
        LogBoot("ctor.afterForms");

        RegisterHandleTracking(_islandForm);
        RegisterHandleTracking(_desktopForm);
        RegisterHandleTracking(_dockForm);
        RegisterHandleTracking(_settingsForm);

        Func<HashSet<IntPtr>> ownHwnds = () => _ownHwndsSnapshot;

        _notificationWatcher = new NotificationWatcherService();
        _runningAppsService = new RunningAppsService(ownHwnds);
        _fullscreenService = new FullscreenMonitorService(ownHwnds);
        _winEventHook = new WinEventHookService();
        _mediaService = new MediaSessionService();
        _connectivityService = new ConnectivityStatusService();
        _cachedDesktopPreviews = LoadPreviewsCache();
        LogBoot("ctor.afterServices");

        var resolvedLocale = Localization.ResolveLocale(_configStore.ReadLanguagePreference(), _osLocale);
        _settingsForm.UpdateTitle(resolvedLocale);
        bool initialDeskLocked = _config["desktop"]?["locked"]?.GetValue<bool>() ?? false;
        _trayController = new TrayController(
            resolvedLocale,
            false,
            initialDeskLocked,
            onOpenPanel: () => _islandForm.PostEvent("host.toggleDrawer"),
            onOpenSettings: () => RunOnUi(() => OpenSettingsWindow("island")),
            onToggleDnd: () => _islandForm.PostEvent("host.toggleDnd"),
            onToggleDesktopLocked: locked => SetDesktopLockedFromShell(locked),
            onResetDesktopLayout: () => ResetDesktopLayoutFromShell(),
            onToggleDesktopIcons: () => ToggleDesktopIconsFromShell(),
            onRestoreNativeShell: () => RestoreNativeShellAndUpdateConfig(),
            onToggleStartup: enabled => StartupManager.SetEnabled(enabled),
            onResetAppearance: () => _islandForm.PostEvent("host.resetAppearance"),
            onExit: () => ShutdownCleanly());

        _edgeHoverTimer = new System.Windows.Forms.Timer { Interval = 100 };
        _edgeHoverTimer.Tick += (_, _) => TickAutoHideEdges();

        _idleMemoryTimer = new System.Windows.Forms.Timer { Interval = 90_000 };
        _idleMemoryTimer.Tick += (_, _) => _ = ReclaimIdleSurfaceMemoryAsync(force: false);

        WireEvents();
        LogBoot("ctor.done");
        _ = StartAsync();
    }

    private void ResetBootLog()
    {
        try
        {
            var dir = Path.GetDirectoryName(_bootLogPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(_bootLogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] boot.begin\n");
        }
        catch { }
    }

    private void LogBoot(string stage)
    {
        try
        {
            File.AppendAllText(_bootLogPath, $"[+{_bootSw.ElapsedMilliseconds,6} ms] {stage}\n");
        }
        catch { }
    }

    private void RegisterHandleTracking(Form form)
    {
        form.HandleCreated += (_, _) => RebuildOwnHwndsSnapshot();
        form.HandleDestroyed += (_, _) => RebuildOwnHwndsSnapshot();
    }

    private void RebuildOwnHwndsSnapshot()
    {
        var next = new HashSet<IntPtr>();
        foreach (var f in new Form[] { _islandForm, _desktopForm, _dockForm, _settingsForm })
        {
            if (!f.IsDisposed && f.IsHandleCreated) next.Add(f.Handle);
        }
        _ownHwndsSnapshot = next;
    }

    private void WireEvents()
    {
        _islandForm.WindowFlashed += (exe, title) =>
            _islandForm.PostEvent("window.flashed", new { exePath = exe, title });
        _islandForm.DrawerDeactivated += () =>
            _islandForm.PostEvent("host.closeDrawer");
        _islandForm.DisplaySettingsChanged += OnDisplayChanged;
        _islandForm.SessionEnding += () => _shellVisibility.RestoreAll();

        _dockForm.StartMenuDeactivated += () =>
            _dockForm.PostEvent("dock.closeStart");
        _dockForm.PopoverDeactivated += () =>
            _dockForm.PostEvent("dock.closePopover");

        _notificationWatcher.ToastReceived += toast =>
            _islandForm.PostEvent("notification.received", toast);

        _runningAppsService.Changed += snap =>
        {
            _latestRunning = snap;
            _islandForm.PostEvent("runningApps.changed", snap);
            if (_settingsInitialized) _settingsForm.PostEvent("runningApps.changed", snap);
            // Marshal Dock rebuild onto the STA UI thread so _config and COM IconExtractor never race on MTA timer threads.
            RunOnUi(RebuildAndPushDockItems);
        };

        _fullscreenService.Changed += fs =>
        {
            _latestFullscreen = fs;
            _islandForm.PostEvent("fullscreen.changed", fs);
            _desktopForm.PostEvent("fullscreen.changed", fs);
            if (fs.IsFullscreen)
            {
                // Only hide Dock during fullscreen — NEVER touch DesktopCanvasForm Z-order or shell handles while gaming!
                RunOnUi(() => _dockForm.SetDockVisible(false, _latestDockItems.Count));
            }
            else
            {
                RunOnUi(() => ApplyModuleVisibility());
            }
        };

        _filmstripService.WatchedFolderChanged += folderPath =>
        {
            var imported = _filmstripService.ScanFolderImages(folderPath);
            if (imported.Count == 0) return;
            RunOnUi(() =>
            {
                var clone = (JsonObject)_config.DeepClone();
                int added = FilmstripService.MergePhotosIntoConfig(clone, imported);
                if (added > 0)
                {
                    SaveAndBroadcastConfig(clone, null);
                }
            });
        };

        _mediaService.Changed += sessions =>
            _islandForm.PostEvent("media.changed", sessions);

        _connectivityService.Changed += conn =>
            _islandForm.PostEvent("connectivity.changed", conn);

        _winEventHook.DesktopRevealedImmediately += () =>
        {
            // Zero-delay Win+D / Show Desktop response: when DesktopCanvasForm is natively
            // embedded in Progman/WorkerW, Windows moves them together atomically (zero Z-order
            // fighting). Only re-verify attachment if detached, hide taskbar async, and unpause.
            RunOnUi(() =>
            {
                if (_disposing) return;
                if (GetModuleBool("desktopCanvas", true) && _desktopForm.Visible && !_desktopForm.IsAttachedToDesktopShell)
                {
                    _desktopForm.AttachOrSyncDesktopShell(GetModuleBool("hideNativeDesktopIcons", true));
                }
                _shellVisibility.EnforceTaskbarHiddenIfNeeded();
                UpdateDesktopOcclusionIfChanged();
            });
        };
        _winEventHook.ForegroundOrFullscreenSignal += () =>
        {
            _fullscreenService.NotifyExternalEvent();
            RunOnUi(UpdateDesktopOcclusionIfChanged);
        };
        _winEventHook.WindowListSignal += () =>
        {
            _runningAppsService.NotifyExternalEvent();
        };

        SystemEvents.DisplaySettingsChanged += OnSystemDisplayChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.SessionEnding += OnSessionEnding;
        AppDomain.CurrentDomain.ProcessExit += OnProcessExitRestore;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledExceptionRestore;
        Application.ThreadException += OnThreadExceptionRestore;
        Application.ApplicationExit += OnProcessExitRestore;
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect)
        {
            _winEventHook.SetSessionInteractive(false);
            _fullscreenService.SetSessionInteractive(false);
            _runningAppsService.SetSessionInteractive(false);
            _desktopForm.PostEvent("desktop.visibilityChanged", new { visible = false });
            RunOnUi(() => _ = ReclaimIdleSurfaceMemoryAsync(force: true));
        }
        else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
        {
            _winEventHook.SetSessionInteractive(true);
            _fullscreenService.SetSessionInteractive(true);
            _runningAppsService.SetSessionInteractive(true);
            RunOnUi(() =>
            {
                bool occluded = _fullscreenService.IsDesktopOccluded();
                _lastDesktopOccluded = occluded;
                _desktopForm.PostEvent("desktop.visibilityChanged", new { visible = !occluded });
                ApplyModuleVisibility();
            });
        }
    }

    private void UpdateDesktopOcclusionIfChanged()
    {
        if (_disposing) return;
        bool occluded = _fullscreenService.IsDesktopOccluded();
        if (occluded != _lastDesktopOccluded)
        {
            _lastDesktopOccluded = occluded;
            _desktopForm.PostEvent("desktop.visibilityChanged", new { visible = !occluded });
        }
    }

    private async Task ReclaimIdleSurfaceMemoryAsync(bool force)
    {
        if (_disposing) return;
        try
        {
            if (_settingsInitialized && !_settingsForm.Visible)
            {
                await _settingsForm.ReclaimIdleMemoryAsync(force);
            }
            if (!_dockForm.Visible)
            {
                await _dockForm.ReclaimIdleMemoryAsync(force);
            }
            await _islandForm.ReclaimIdleMemoryAsync(force, minIdleMs: 120_000);
            // Keep desktop filmstrip VRAM hot during active sessions so Win+D is instant;
            // only purge desktop memory when session is locked (force == true).
            if (WebSurfaceForm.ShouldReclaimDesktopCanvasMemory(sessionLocked: force, desktopOccluded: _lastDesktopOccluded))
            {
                await _desktopForm.ReclaimIdleMemoryAsync(force: true, minIdleMs: 0);
            }
        }
        catch { }
    }

    private void OnSessionEnding(object? sender, SessionEndingEventArgs e) => _shellVisibility.RestoreAll();
    private void OnProcessExitRestore(object? sender, EventArgs e) => _shellVisibility.RestoreAll();
    private void OnUnhandledExceptionRestore(object? sender, UnhandledExceptionEventArgs e) => _shellVisibility.RestoreAll();
    private void OnThreadExceptionRestore(object? sender, ThreadExceptionEventArgs e) => _shellVisibility.RestoreAll();

    private async Task StartAsync()
    {
        try
        {
            var uiDir = AssetExtractor.EnsureUiDirectory();
            LogBoot("uiDir.ready");
            var userDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LuminaDesk",
                "WebView2Data");
            CoreWebView2Environment? env = null;
            var envOptions = new CoreWebView2EnvironmentOptions(DesktopShellAttachment.BuildWebView2BrowserArguments());
            Exception? lastBootEx = null;
            int[] retryDelaysMs = { 500, 1000, 2000, 3000, 4000 };
            for (int attempt = 0; attempt <= retryDelaysMs.Length; attempt++)
            {
                try
                {
                    env = await CoreWebView2Environment.CreateAsync(null, userDataDir, envOptions);
                    break;
                }
                catch (Exception ex) when (attempt < retryDelaysMs.Length && !_disposing)
                {
                    lastBootEx = ex;
                    LogBoot($"webview2.env.retry.{attempt + 1}: {ex.Message}");
                    await Task.Delay(retryDelaysMs[attempt]);
                }
            }
            if (env is null)
            {
                throw lastBootEx ?? new InvalidOperationException("Failed to create WebView2 environment.");
            }
            LogBoot("webview2.env.ready");
            _webEnv = env;
            _uiDir = uiDir;

            // Phase 1: Show and initialize primary visible surfaces FIRST (Desktop + Dynamic Island).
            // Settings stays lazy-initialized on demand; Dock initializes immediately afterward.
            ApplyDesktopBackdropOpacity();
            _desktopForm.Show();
            _desktopForm.SendToDesktopBottom();
            _islandForm.Show();

            await Task.WhenAll(
                _desktopForm.InitializeSurfaceAsync(env, uiDir, "desktop.html", HandleRpcAsync),
                _islandForm.InitializeSurfaceAsync(env, uiDir, "index.html", HandleRpcAsync));
            LogBoot("primary.surfaces.ready");

            ApplyModuleVisibility();
            _winEventHook.Start();
            _edgeHoverTimer.Start();
            _idleMemoryTimer.Start();

            // Phase 2: Background services + Dock surface (non-blocking for instant desktop first paint).
            _ = InitializeSecondarySurfacesAndServicesAsync(env, uiDir);
        }
        catch (Exception ex)
        {
            LogBoot($"boot.fatal: {ex}");
            MessageBox.Show(
                $"LuminaDesk failed to initialize WebView2:\n{ex.Message}",
                "LuminaDesk",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            ShutdownCleanly();
        }
    }

    private async Task InitializeSecondarySurfacesAndServicesAsync(CoreWebView2Environment env, string uiDir)
    {
        try
        {
            // Give Desktop & Dynamic Island clean CPU headroom to paint Frame 1 before secondary boot work.
            await Task.Delay(1200);
            if (_disposing) return;

            await _dockForm.InitializeSurfaceAsync(env, uiDir, "dock.html", HandleRpcAsync);
            _notificationWatcher.Start();
            await _mediaService.StartAsync();

            _ = Task.Run(async () =>
            {
                await Task.Delay(1500);
                if (_disposing) return;
                var snap = _runningAppsService.CaptureSnapshot();
                _latestRunning = snap;
                _islandForm.PostEvent("runningApps.changed", snap);
                RunOnUi(() => RebuildAndPushDockItems());
            });

            // Defer heavy Start Menu / shell icon rescan so startup never stutters.
            _ = Task.Run(async () =>
            {
                await Task.Delay(5000);
                if (_disposing) return;
                await RefreshDesktopPreviewsBackgroundAsync();
            });

            var initialWatchFolder = _config["desktop"]?["filmstrip"]?["watchFolder"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(initialWatchFolder))
            {
                _filmstripService.ConfigureFolderWatcher(initialWatchFolder);
                _ = Task.Run(() =>
                {
                    var synced = _filmstripService.ScanFolderImages(initialWatchFolder);
                    if (synced.Count == 0) return;
                    RunOnUi(() =>
                    {
                        var clone = (JsonObject)_config.DeepClone();
                        if (FilmstripService.MergePhotosIntoConfig(clone, synced) > 0)
                        {
                            SaveAndBroadcastConfig(clone, null);
                        }
                    });
                });
            }

            // Defer icon self-healing, startup check, and late Explorer desktop-icon hide retry.
            _ = Task.Run(() =>
            {
                bool startupOn = StartupManager.IsEnabled();
                RunOnUi(() => _trayController.SetStartupChecked(startupOn));
            });

            _ = Task.Run(async () =>
            {
                await Task.Delay(2500);
                if (_disposing) return;
                RunOnUi(() =>
                {
                    if (GetModuleBool("hideNativeDesktopIcons", true))
                        _shellVisibility.SetNativeDesktopIconsHidden(true);
                });
                await Task.Delay(2500);
                if (_disposing) return;
                RunOnUi(() => _desktopFolderService.RefreshSavedAppIcons(_config));
            });
        }
        catch
        {
            // Keep primary surfaces alive even if secondary initialization hits transient boot errors.
        }
    }

    private async Task RefreshDesktopPreviewsBackgroundAsync()
    {
        try
        {
            var fresh = await Task.Run(BuildDesktopFolderPreviews);
            if (_disposing) return;
            _cachedDesktopPreviews = fresh;
            SavePreviewsCache(fresh);
            _desktopForm.PostEvent("desktop.previewsReady", fresh);
        }
        catch { }
    }

    private Dictionary<string, IReadOnlyList<DesktopEntryDto>> LoadPreviewsCache()
    {
        try
        {
            if (!File.Exists(_previewsCachePath)) return new Dictionary<string, IReadOnlyList<DesktopEntryDto>>();
            var raw = File.ReadAllText(_previewsCachePath);
            var parsed = JsonSerializer.Deserialize<Dictionary<string, List<DesktopEntryDto>>>(
                raw,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (parsed is null) return new Dictionary<string, IReadOnlyList<DesktopEntryDto>>();
            return parsed.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<DesktopEntryDto>)kv.Value);
        }
        catch
        {
            return new Dictionary<string, IReadOnlyList<DesktopEntryDto>>();
        }
    }

    private void SavePreviewsCache(Dictionary<string, IReadOnlyList<DesktopEntryDto>> previews)
    {
        try
        {
            var dir = Path.GetDirectoryName(_previewsCachePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var compact = previews.ToDictionary(
                kv => kv.Key,
                kv => kv.Value.Take(12).ToList());
            var json = JsonSerializer.Serialize(
                compact,
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            var tmp = _previewsCachePath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, _previewsCachePath, overwrite: true);
        }
        catch { }
    }

    private async Task<object?> HandleRpcAsync(WebSurfaceForm sender, string cmd, JsonObject payload)
    {
        switch (cmd)
        {
            case "init":
            {
                var mon = GetPrimaryMonitorDto();
                // Push live WinRT connectivity/media/running snapshots asynchronously so the Island capsule renders immediately.
                _ = Task.Run(async () =>
                {
                    try
                    {
                        var conn = await _connectivityService.QueryNowAsync();
                        _islandForm.PostEvent("connectivity.changed", conn);
                    }
                    catch { }
                    try
                    {
                        var media = await _mediaService.GetSnapshotAsync();
                        _islandForm.PostEvent("media.changed", media);
                    }
                    catch { }
                });
                return new
                {
                    config = _config,
                    osLocale = _osLocale,
                    primaryMonitor = mon,
                    discoveredNotificationApps = Array.Empty<object>(),
                    runningApps = _latestRunning,
                    mediaSessions = Array.Empty<object>(),
                    connectivity = new { wifiAvailable = true, wifiOn = true, bluetoothAvailable = true, bluetoothOn = false },
                    fullscreen = _latestFullscreen,
                    startupEnabled = StartupManager.IsEnabled(),
                    transparencyEnabled = BackdropController.IsWindowsTransparencyEnabled(),
                };
            }

            case "settings.init":
            {
                _latestRunning = _runningAppsService.CaptureSnapshot();
                return new
                {
                    osLocale = _osLocale,
                    config = _config,
                    discoveredNotificationApps = _notificationWatcher.DiscoverApps(),
                    runningApps = _latestRunning,
                    installedFonts = FilmstripService.ListInstalledFontFamilies(),
                    filmstripBaseUrl = $"https://{FilmstripService.VirtualHostName}/",
                    startupEnabled = StartupManager.IsEnabled(),
                    transparencyEnabled = BackdropController.IsWindowsTransparencyEnabled(),
                };
            }

            case "desktop.init":
            {
                LogBoot("desktop.init.rpc");
                _lastDesktopOccluded = _fullscreenService.IsDesktopOccluded();
                // Return cached previews immediately (<5ms) so filmstrip + clock + 3D cards paint on Frame 1;
                // fresh shell scan runs asynchronously in background and pushes desktop.previewsReady.
                return new
                {
                    osLocale = _osLocale,
                    config = _config,
                    fullscreen = _latestFullscreen,
                    desktopOccluded = _lastDesktopOccluded,
                    filmstripBaseUrl = $"https://{FilmstripService.VirtualHostName}/",
                    folderPreviews = _cachedDesktopPreviews,
                };
            }

            case "dock.init":
            {
                RebuildAndPushDockItems();
                return new
                {
                    osLocale = _osLocale,
                    config = _config,
                    items = _latestDockItems,
                };
            }

            case "window.sync":
            {
                RunOnUi(() =>
                {
                    _islandForm.ApplyWindowSync(
                        left: ReadInt(payload, "left", 0),
                        top: ReadInt(payload, "top", 0),
                        width: ReadInt(payload, "width", 200),
                        height: ReadInt(payload, "height", 60),
                        visible: ReadBool(payload, "visible", true),
                        ignoreCursor: ReadBool(payload, "ignoreCursor", false),
                        interactiveFocus: ReadBool(payload, "interactiveFocus", false),
                        backdropMode: payload["backdropMode"]?.GetValue<string>() ?? "transparent",
                        cornerRadiusPx: ReadInt(payload, "cornerRadiusPx", 14),
                        tintArgb: ReadUInt(payload, "tintArgb", 0));
                });
                return true;
            }

            case "config.save":
            {
                if (payload["config"] is JsonObject nextCfg)
                {
                    SaveAndBroadcastConfig(nextCfg, sender);
                }
                return true;
            }

            case "app.activate":
            {
                long? winId = null;
                if (payload["windowId"] is JsonValue jv)
                {
                    if (jv.TryGetValue<long>(out var l)) winId = l;
                    else if (jv.TryGetValue<double>(out var d) && double.IsFinite(d)) winId = (long)Math.Round(d);
                }
                var exePath = payload["exePath"]?.GetValue<string>();
                var umid = payload["appUmid"]?.GetValue<string>();
                // Dynamic Island "Running Apps" passes allowLaunchNew=false so it NEVER spawns a new duplicate app!
                bool allowLaunchNew = ReadBool(payload, "allowLaunchNew", sender != _islandForm);
                // Run strictly off the UI thread so slow/tray-waking apps (WeChat/QQ/Steam) can NEVER freeze LuminaDesk!
                return await Task.Run(() => _runningAppsService.ActivateApp(winId, exePath, umid, allowLaunchNew));
            }

            case "app.close":
            {
                long? winId = null;
                if (payload["windowId"] is JsonValue jv)
                {
                    if (jv.TryGetValue<long>(out var l)) winId = l;
                    else if (jv.TryGetValue<double>(out var d) && double.IsFinite(d)) winId = (long)Math.Round(d);
                }
                var exePath = payload["exePath"]?.GetValue<string>();
                bool force = ReadBool(payload, "force", false);
                return await Task.Run(() => _runningAppsService.CloseApp(winId, exePath, force));
            }

            case "notification.activate":
            {
                var rawUmid = payload["rawAppUmid"]?.GetValue<string>();
                var rawArgs = payload["rawLaunchArgs"]?.GetValue<string>();
                var rawType = payload["rawActivationType"]?.GetValue<string>();
                var hint = payload["sourceHint"]?.GetValue<string>();
                return await Task.Run(() => _runningAppsService.ActivateNotification(rawUmid, rawArgs, rawType, hint));
            }

            case "media.control":
            {
                var id = payload["id"]?.GetValue<string>() ?? "";
                var action = payload["cmd"]?.GetValue<string>() ?? "toggle";
                await _mediaService.ControlAsync(id, action);
                return true;
            }

            case "connectivity.toggleWifi":
            {
                return await _connectivityService.ToggleWifiAsync();
            }

            case "connectivity.toggleBluetooth":
            {
                return await _connectivityService.ToggleBluetoothAsync();
            }

            case "connectivity.openSettings":
            {
                var target = payload["target"]?.GetValue<string>() ?? "wifi";
                ConnectivityStatusService.OpenWindowsConnectivitySettings(target);
                return true;
            }

            case "startup.set":
            {
                bool enabled = payload["enabled"]?.GetValue<bool>() ?? false;
                StartupManager.SetEnabled(enabled);
                _trayController.SetStartupChecked(enabled);
                return true;
            }

            case "apps.refresh":
            {
                _latestRunning = _runningAppsService.CaptureSnapshot();
                RebuildAndPushDockItems();
                return _latestRunning;
            }

            case "notifications.discover":
            {
                return _notificationWatcher.DiscoverApps();
            }

            case "desktop.listFolder":
            {
                var path = payload["path"]?.GetValue<string>();
                var limit = payload["limit"]?.GetValue<int>() ?? 120;
                return _desktopFolderService.ListFolder(path, limit);
            }

            case "desktop.listSmartCollection":
            {
                var kind = payload["kind"]?.GetValue<string>() ?? "folders";
                var limit = payload["limit"]?.GetValue<int>() ?? 160;
                return await Task.Run(() => _desktopFolderService.ListSmartDesktopCollection(kind, limit));
            }

            case "desktop.setInputFocus":
            {
                bool active = ReadBool(payload, "active", false);
                RunOnUi(() => _desktopForm.SetInputFocusMode(active));
                return true;
            }

            case "desktop.openPath":
            {
                return _desktopFolderService.OpenPath(payload["path"]?.GetValue<string>());
            }

            case "desktop.startFileDrag":
            {
                var path = payload["path"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(path)) return false;
                // BeginInvoke keeps WebView2's RPC message loop unblocked while Windows OLE DoDragDrop runs!
                RunOnUi(() =>
                {
                    _desktopForm.StartNativeFileDrag(path, dragging =>
                    {
                        _isNativeFileDragging = dragging;
                        if (!dragging)
                        {
                            _dragHoverDockKey = null;
                            _dragHoverDockTriggered = false;
                            _desktopForm.PostEvent("desktop.fileDragEnded", new { });
                        }
                    });
                });
                return true;
            }

            case "desktop.copyFileToClipboard":
            {
                var path = payload["path"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(path)) return false;
                bool ok = false;
                RunOnUiSync(() => ok = _desktopForm.CopyFileToClipboard(path));
                return ok;
            }

            case "desktop.revealInExplorer":
            {
                var path = payload["path"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(path) || (!File.Exists(path) && !Directory.Exists(path))) return false;
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"/select,\"{path.Replace("\"", "")}\"",
                        UseShellExecute = true,
                    });
                    return true;
                }
                catch
                {
                    return false;
                }
            }

            case "desktop.createItem":
            {
                var targetDir = payload["targetDir"]?.GetValue<string>();
                var kind = payload["kind"]?.GetValue<string>() ?? "folder";
                var name = payload["name"]?.GetValue<string>();
                bool openAfter = ReadBool(payload, "openAfter", false);
                var result = _desktopFolderService.CreateDesktopItem(targetDir, kind, name);
                if (result.Success && openAfter && !string.IsNullOrEmpty(result.FullPath))
                {
                    _desktopFolderService.OpenPath(result.FullPath);
                }
                return result;
            }

            case "desktop.discoverApps":
            {
                return await Task.Run(() => _desktopFolderService.DiscoverInstalledApps());
            }

            case "desktop.pickFolder":
            {
                string? chosen = null;
                RunOnUiSync(() =>
                {
                    using var dlg = new FolderBrowserDialog
                    {
                        UseDescriptionForTitle = true,
                        Description = "Select a folder to pin to LuminaDesk",
                    };
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        chosen = dlg.SelectedPath;
                    }
                });
                return chosen;
            }

            case "filmstrip.pickPhotos":
            {
                string[]? files = null;
                RunOnUiSync(() =>
                {
                    using var dlg = new OpenFileDialog
                    {
                        Multiselect = true,
                        CheckFileExists = true,
                        Filter = "Images (*.jpg;*.jpeg;*.png;*.webp;*.bmp)|*.jpg;*.jpeg;*.png;*.webp;*.bmp|All Files (*.*)|*.*",
                        Title = "Select Photos for Dynamic Filmstrip",
                    };
                    if (dlg.ShowDialog(_settingsForm.Visible ? _settingsForm : null) == DialogResult.OK)
                    {
                        files = dlg.FileNames;
                    }
                });
                if (files is null || files.Length == 0) return new { added = 0 };
                var imported = await Task.Run(() => _filmstripService.ImportImageFiles(files));
                int added = 0;
                RunOnUiSync(() =>
                {
                    var clone = (JsonObject)_config.DeepClone();
                    added = FilmstripService.MergePhotosIntoConfig(clone, imported);
                    if (clone["desktop"]?["filmstrip"] is JsonObject fs && imported.Count > 0)
                    {
                        fs["enabled"] = true;
                    }
                    SaveAndBroadcastConfig(clone, null);
                });
                return new { added, total = imported.Count };
            }

            case "filmstrip.pickFolder":
            {
                string? folder = null;
                RunOnUiSync(() =>
                {
                    using var dlg = new FolderBrowserDialog
                    {
                        UseDescriptionForTitle = true,
                        Description = "Select a photo folder to sync with the filmstrip",
                    };
                    if (dlg.ShowDialog(_settingsForm.Visible ? _settingsForm : null) == DialogResult.OK)
                    {
                        folder = dlg.SelectedPath;
                    }
                });
                if (string.IsNullOrWhiteSpace(folder)) return null;
                var imported = await Task.Run(() => _filmstripService.ScanFolderImages(folder));
                _filmstripService.ConfigureFolderWatcher(folder);
                int added = 0;
                RunOnUiSync(() =>
                {
                    var clone = (JsonObject)_config.DeepClone();
                    added = FilmstripService.MergePhotosIntoConfig(clone, imported);
                    if (clone["desktop"]?["filmstrip"] is JsonObject fs)
                    {
                        fs["watchFolder"] = folder;
                        if (imported.Count > 0) fs["enabled"] = true;
                    }
                    SaveAndBroadcastConfig(clone, null);
                });
                return new { watchFolder = folder, added };
            }

            case "filmstrip.syncFolder":
            {
                var folder = payload["folder"]?.GetValue<string>()
                    ?? _config["desktop"]?["filmstrip"]?["watchFolder"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(folder)) return new { added = 0 };
                var imported = await Task.Run(() => _filmstripService.ScanFolderImages(folder));
                _filmstripService.ConfigureFolderWatcher(folder);
                int added = 0;
                RunOnUiSync(() =>
                {
                    var clone = (JsonObject)_config.DeepClone();
                    added = FilmstripService.MergePhotosIntoConfig(clone, imported);
                    if (added > 0) SaveAndBroadcastConfig(clone, null);
                });
                return new { added };
            }

            case "filmstrip.removePhoto":
            {
                var fileName = payload["fileName"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(fileName)) return false;
                RunOnUiSync(() =>
                {
                    var clone = (JsonObject)_config.DeepClone();
                    if (clone["desktop"]?["filmstrip"]?["photos"] is JsonArray arr)
                    {
                        for (int i = arr.Count - 1; i >= 0; i--)
                        {
                            if (string.Equals(arr[i]?["fileName"]?.GetValue<string>(), fileName, StringComparison.OrdinalIgnoreCase))
                            {
                                arr.RemoveAt(i);
                            }
                        }
                    }
                    _filmstripService.DeleteFrameFile(fileName);
                    SaveAndBroadcastConfig(clone, null);
                });
                return true;
            }

            case "fonts.list":
            {
                return FilmstripService.ListInstalledFontFamilies();
            }

            case "dock.togglePin":
            {
                var name = payload["name"]?.GetValue<string>() ?? "";
                var targetPath = payload["targetPath"]?.GetValue<string>() ?? "";
                if (!string.IsNullOrWhiteSpace(targetPath))
                {
                    ToggleDockPin(name, targetPath);
                }
                return true;
            }

            case "dock.setStartOpen":
            {
                bool open = ReadBool(payload, "open", false);
                RunOnUi(() =>
                {
                    _dockForm.SetStartMenuOpen(open, _latestDockItems.Count);
                    if (!open) _islandForm.EnsureAboveTopBar();
                });
                return true;
            }

            case "dock.setAppMenuOpen":
            {
                bool open = ReadBool(payload, "open", false);
                RunOnUi(() =>
                {
                    _dockForm.SetAppMenuOpen(open, _latestDockItems.Count);
                    if (!open) _islandForm.EnsureAboveTopBar();
                });
                return true;
            }

            case "dock.pickExe":
            {
                object? picked = null;
                RunOnUiSync(() =>
                {
                    using var dlg = new OpenFileDialog
                    {
                        Filter = "Applications (*.exe;*.lnk)|*.exe;*.lnk|All Files (*.*)|*.*",
                        CheckFileExists = true,
                        DereferenceLinks = false,
                    };
                    if (dlg.ShowDialog(_settingsForm.Visible ? _settingsForm : null) == DialogResult.OK)
                    {
                        var file = dlg.FileName;
                        picked = new
                        {
                            name = Path.GetFileNameWithoutExtension(file),
                            targetPath = file,
                            iconDataUri = IconExtractor.ExtractDataUri(file),
                        };
                    }
                });
                return picked;
            }

            case "host.openSettings":
            {
                var section = payload["section"]?.GetValue<string>() ?? "island";
                RunOnUi(() => OpenSettingsWindow(section));
                return true;
            }

            case "shell.toggleDesktopIcons":
            {
                ToggleDesktopIconsFromShell();
                return true;
            }

            case "shell.restoreNative":
            {
                RestoreNativeShellAndUpdateConfig();
                return true;
            }

            case "system.lock":
            {
                _shellVisibility.LockWorkstation();
                return true;
            }

            case "system.sleep":
            {
                _shellVisibility.SleepWorkstation();
                return true;
            }

            case "system.restart":
            {
                _shellVisibility.RestartWorkstation();
                return true;
            }

            case "system.shutdown":
            {
                _shellVisibility.ShutdownWorkstation();
                return true;
            }

            case "system.openStartMenu":
            {
                _shellVisibility.OpenNativeStartMenu();
                return true;
            }

            case "system.openTaskManager":
            {
                _shellVisibility.OpenTaskManager();
                return true;
            }

            case "app.exit":
            {
                RunOnUi(ShutdownCleanly);
                return true;
            }

            default:
                return null;
        }
    }

    private static int ReadInt(JsonObject obj, string key, int fallback)
    {
        if (obj[key] is JsonValue val && val.TryGetValue<double>(out var d) && double.IsFinite(d))
            return (int)Math.Round(d);
        return fallback;
    }

    private static uint ReadUInt(JsonObject obj, string key, uint fallback)
    {
        if (obj[key] is JsonValue val && val.TryGetValue<double>(out var d) && double.IsFinite(d) && d >= 0)
            return (uint)Math.Min(uint.MaxValue, Math.Round(d));
        return fallback;
    }

    private static bool ReadBool(JsonObject obj, string key, bool fallback)
    {
        if (obj[key] is JsonValue val && val.TryGetValue<bool>(out var b)) return b;
        return fallback;
    }

    private void SaveAndBroadcastConfig(JsonObject nextCfg, WebSurfaceForm? origin)
    {
        // Section-preserving merge so concurrent Desktop vs Island saves never clobber sibling sections
        var merged = (JsonObject)_config.DeepClone();
        if (origin == _desktopForm && nextCfg["desktop"] is JsonNode deskNode)
        {
            merged["desktop"] = deskNode.DeepClone();
        }
        else if (origin == _islandForm)
        {
            foreach (var key in new[] { "appearance", "notifications", "runningApps", "modules", "ui" })
            {
                if (nextCfg[key] is JsonNode n) merged[key] = n.DeepClone();
            }
            if (nextCfg["desktop"] is JsonObject incomingDesk && merged["desktop"] is JsonObject existingDesk)
            {
                if (incomingDesk["showClock"] is JsonNode sc) existingDesk["showClock"] = sc.DeepClone();
                if (incomingDesk["showCalendar"] is JsonNode scal) existingDesk["showCalendar"] = scal.DeepClone();
            }
        }
        else
        {
            merged = (JsonObject)nextCfg.DeepClone();
        }

        _config = merged;
        _configStore.SaveAtomic(_config.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

        var langPref = _config["ui"]?["language"]?.GetValue<string>() ?? "auto";
        var resolved = Localization.ResolveLocale(langPref, _osLocale);
        bool deskLocked = _config["desktop"]?["locked"]?.GetValue<bool>() ?? false;
        var watchFolder = _config["desktop"]?["filmstrip"]?["watchFolder"]?.GetValue<string>();
        _filmstripService.ConfigureFolderWatcher(watchFolder);
        RunOnUi(() =>
        {
            _trayController.UpdateLanguage(resolved);
            _trayController.SetDesktopLockedChecked(deskLocked);
            _settingsForm.UpdateTitle(resolved);
            ApplyModuleVisibility();
        });

        RebuildAndPushDockItems();

        if (origin != _islandForm) _islandForm.PostEvent("config.changed", _config);
        if (origin != _desktopForm) _desktopForm.PostEvent("config.changed", _config);
        if (origin != _dockForm) _dockForm.PostEvent("config.changed", _config);
        if (origin != _settingsForm && _settingsInitialized) _settingsForm.PostEvent("config.changed", _config);
    }

    private void SetDesktopLockedFromShell(bool locked)
    {
        var clone = (JsonObject)_config.DeepClone();
        var desk = clone["desktop"] as JsonObject ?? new JsonObject();
        clone["desktop"] = desk;
        desk["locked"] = locked;
        SaveAndBroadcastConfig(clone, null);
    }

    private void ResetDesktopLayoutFromShell()
    {
        var clone = (JsonObject)_config.DeepClone();
        var desk = clone["desktop"] as JsonObject ?? new JsonObject();
        clone["desktop"] = desk;
        desk["layout"] = new JsonObject();
        if (desk["folders"] is JsonArray folders)
        {
            foreach (var f in folders)
            {
                if (f is JsonObject fo) fo.Remove("rect");
            }
        }
        SaveAndBroadcastConfig(clone, null);
    }

    private void OpenSettingsWindow(string section)
    {
        if (_disposing || _settingsForm.IsDisposed) return;
        _settingsForm.OpenOrFocus(section);
        if (!_settingsInitialized && _webEnv is not null)
        {
            _settingsInitialized = true;
            _ = _settingsForm.InitializeSurfaceAsync(_webEnv, _uiDir, "settings.html", HandleRpcAsync);
        }
    }

    private void ToggleDockPin(string name, string targetPath)
    {
        var clone = (JsonObject)_config.DeepClone();
        var dockObj = clone["dock"] as JsonObject ?? new JsonObject();
        clone["dock"] = dockObj;
        var pinned = dockObj["pinnedApps"] as JsonArray ?? new JsonArray();
        dockObj["pinnedApps"] = pinned;

        var key = ProcessFilter.NormalizeExeKey(targetPath);
        int idx = -1;
        for (int i = 0; i < pinned.Count; i++)
        {
            var p = pinned[i]?["targetPath"]?.GetValue<string>();
            if (ProcessFilter.NormalizeExeKey(p).Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                idx = i;
                break;
            }
        }

        if (idx >= 0)
        {
            pinned.RemoveAt(idx);
        }
        else
        {
            pinned.Add(new JsonObject
            {
                ["name"] = string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(targetPath) : name,
                ["targetPath"] = targetPath,
                ["iconDataUri"] = IconExtractor.ExtractDataUri(targetPath),
            });
        }

        SaveAndBroadcastConfig(clone, null);
    }

    private void RebuildAndPushDockItems()
    {
        var items = new List<DockItemDto>();
        var runningByExe = new Dictionary<string, WindowAppDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in _latestRunning.Windows)
        {
            var k = ProcessFilter.NormalizeExeKey(w.ExePath);
            if (!string.IsNullOrEmpty(k) && !runningByExe.ContainsKey(k))
            {
                runningByExe[k] = w;
            }
        }
        var trayByExe = new Dictionary<string, TrayProcessDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in _latestRunning.TrayProcesses)
        {
            var k = ProcessFilter.NormalizeExeKey(t.ExePath);
            if (!string.IsNullOrEmpty(k) && !trayByExe.ContainsKey(k))
            {
                trayByExe[k] = t;
            }
        }

        var pinnedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_config["dock"]?["pinnedApps"] is JsonArray arr)
        {
            foreach (var node in arr)
            {
                var path = node?["targetPath"]?.GetValue<string>() ?? "";
                var name = node?["name"]?.GetValue<string>() ?? Path.GetFileNameWithoutExtension(path);
                if (string.IsNullOrWhiteSpace(path)) continue;
                var resolvedForKey = path;
                if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                {
                    var sc = IconExtractor.ResolveShortcutInfo(path);
                    if (!string.IsNullOrWhiteSpace(sc.TargetPath)) resolvedForKey = sc.TargetPath;
                }
                var key = ProcessFilter.NormalizeExeKey(resolvedForKey);
                if (!pinnedKeys.Add(key)) continue;

                runningByExe.TryGetValue(key, out var runWin);
                trayByExe.TryGetValue(key, out var trayProc);
                var icon = node?["iconDataUri"]?.GetValue<string>();
                if (string.IsNullOrEmpty(icon)) icon = runWin?.IconDataUri ?? trayProc?.IconDataUri ?? IconExtractor.ExtractDataUri(path);

                items.Add(new DockItemDto(
                    Name: name,
                    TargetPath: path,
                    ExeKey: key,
                    IconDataUri: icon ?? "",
                    Pinned: true,
                    Running: runWin is not null || trayProc is not null,
                    WindowId: runWin?.WindowId));
            }
        }

        foreach (var kv in runningByExe)
        {
            if (pinnedKeys.Contains(kv.Key)) continue;
            items.Add(new DockItemDto(
                Name: kv.Value.AppName,
                TargetPath: kv.Value.ExePath,
                ExeKey: kv.Key,
                IconDataUri: kv.Value.IconDataUri,
                Pinned: false,
                Running: true,
                WindowId: kv.Value.WindowId));
            if (items.Count >= 18) break;
        }

        _latestDockItems = items;
        _dockForm.PostEvent("dock.itemsChanged", items);
        RunOnUi(() =>
        {
            if (_dockForm.Visible) _dockForm.SyncGeometry(items.Count);
        });
    }

    private Dictionary<string, IReadOnlyList<DesktopEntryDto>> BuildDesktopFolderPreviews()
    {
        var map = new Dictionary<string, IReadOnlyList<DesktopEntryDto>>();
        if (_config["desktop"]?["folders"] is not JsonArray arr) return map;
        IReadOnlyList<InstalledAppDto>? cachedInstalled = null;

        foreach (var node in arr)
        {
            var id = node?["id"]?.GetValue<string>();
            var kind = node?["kind"]?.GetValue<string>();
            var path = node?["path"]?.GetValue<string>();
            if (string.IsNullOrEmpty(id)) continue;

            if (kind == "directory" && !string.IsNullOrEmpty(path))
            {
                map[id] = _desktopFolderService.ListFolder(path, 48);
            }
            else if (kind == "smart-folders")
            {
                map[id] = _desktopFolderService.ListSmartDesktopCollection("folders", 80);
            }
            else if (kind == "smart-word")
            {
                map[id] = _desktopFolderService.ListSmartDesktopCollection("word", 80);
            }
            else if (kind == "smart-pdf")
            {
                map[id] = _desktopFolderService.ListSmartDesktopCollection("pdf", 80);
            }
            else if (kind == "all-apps")
            {
                cachedInstalled ??= _desktopFolderService.DiscoverInstalledApps(120);
                map[id] = cachedInstalled
                    .Select(a => new DesktopEntryDto(a.Name, a.TargetPath, false, a.IconDataUri))
                    .ToList();
            }
        }
        return map;
    }

    private bool GetModuleBool(string key, bool fallback = true)
    {
        return _config["modules"]?[key]?.GetValue<bool>() ?? fallback;
    }

    private void ApplyDesktopBackdropOpacity()
    {
        var fs = _config["desktop"]?["filmstrip"];
        bool enabled = fs?["enabled"]?.GetValue<bool>() ?? false;
        bool hasPhotos = fs?["photos"] is JsonArray ph && ph.Count > 0;
        bool opaque = enabled && hasPhotos;
        if (!opaque)
        {
            _desktopForm.SetOpaqueBackdrop(false);
            return;
        }

        string atmo = fs?["atmosphere"]?.GetValue<string>() ?? "default";
        Color bg = atmo switch
        {
            "sky-azure" => Color.FromArgb(255, 139, 208, 255),
            "mint-prism" => Color.FromArgb(255, 125, 211, 252),
            "sakura-peach" => Color.FromArgb(255, 255, 224, 235),
            "matcha-sunbeam" => Color.FromArgb(255, 110, 231, 183),
            _ => Color.FromArgb(255, 12, 16, 28),
        };
        _desktopForm.SetOpaqueBackdrop(true, bg);
    }

    private void ApplyModuleVisibility()
    {
        if (_disposing) return;

        ApplyDesktopBackdropOpacity();
        bool desktopOn = GetModuleBool("desktopCanvas", true);
        bool hideIcons = GetModuleBool("hideNativeDesktopIcons", true);
        if (desktopOn)
        {
            if (!_desktopForm.Visible) _desktopForm.Show();
            _desktopForm.AttachOrSyncDesktopShell(hideIcons);
        }
        else if (_desktopForm.Visible || _desktopForm.IsAttachedToDesktopShell)
        {
            _desktopForm.DetachFromDesktopShell();
            if (_desktopForm.Visible) _desktopForm.Hide();
        }

        _shellVisibility.SetNativeDesktopIconsHidden(hideIcons);
        _shellVisibility.SetNativeTaskbarHidden(GetModuleBool("hideNativeTaskbar", true));

        bool dockOn = GetModuleBool("dock", true) && !_latestFullscreen.IsFullscreen;
        bool autoDock = GetModuleBool("autoHideDock", true);
        if (!dockOn)
        {
            _dockForm.SetDockVisible(false, _latestDockItems.Count);
        }
        else if (!autoDock)
        {
            _dockForm.SetDockVisible(true, _latestDockItems.Count);
            _islandForm.EnsureAboveTopBar();
        }
    }

    private void TickAutoHideEdges()
    {
        if (_disposing) return;
        if (_latestFullscreen.IsFullscreen) return;
        _edgeTickCount++;
        if (_edgeTickCount % 4 == 0)
        {
            if (GetModuleBool("desktopCanvas", true) && _desktopForm.Visible)
            {
                _desktopForm.EnsureDesktopShellAttachment(GetModuleBool("hideNativeDesktopIcons", true));
            }
            _shellVisibility.EnforceTaskbarHiddenIfNeeded();
            _shellVisibility.EnforceDesktopIconsHiddenIfNeeded();
            UpdateDesktopOcclusionIfChanged();
        }
        var screen = Screen.PrimaryScreen;
        if (screen is null) return;

        var pt = Cursor.Position;
        var b = screen.Bounds;
        long now = Environment.TickCount64;

        // Bottom Dock auto-hide + macOS-style spring-loading when dragging files over Dock icons
        if (GetModuleBool("dock", true))
        {
            if (GetModuleBool("autoHideDock", true))
            {
                if (_dockForm.HasOpenPopover)
                {
                    _dockLastHoverTick = now;
                    return;
                }
                float dpiScale = _dockForm.DeviceDpi / 96f;
                int triggerZone = (int)Math.Round((_isNativeFileDragging ? 88 : 6) * dpiScale);
                int keepZone = (int)Math.Round(116 * dpiScale);

                if (pt.Y >= b.Bottom - triggerZone || (_dockForm.Visible && pt.Y >= b.Bottom - keepZone))
                {
                    _dockLastHoverTick = now;
                    _dockForm.SetDockVisible(true, _latestDockItems.Count);
                }
                else if (_dockForm.Visible && now - _dockLastHoverTick > 450)
                {
                    _dockForm.SetDockVisible(false, _latestDockItems.Count);
                }
            }

            if (_isNativeFileDragging && _dockForm.Visible)
            {
                bool showStart = GetModuleBool("showDockStart", true);
                int pinnedCount = _latestDockItems.Count(i => i.Pinned);
                int hitIdx = DockForm.HitTestDockItemIndex(
                    pt.X,
                    pt.Y,
                    _dockForm.Bounds,
                    _dockForm.DeviceDpi / 96f,
                    showStart,
                    pinnedCount,
                    _latestDockItems.Count);

                if (hitIdx >= 0 && hitIdx < _latestDockItems.Count)
                {
                    var item = _latestDockItems[hitIdx];
                    var key = item.ExeKey + "|" + item.TargetPath;
                    if (_dragHoverDockKey != key)
                    {
                        _dragHoverDockKey = key;
                        _dragHoverDockStartTick = now;
                        _dragHoverDockTriggered = false;
                    }
                    else if (!_dragHoverDockTriggered && now - _dragHoverDockStartTick >= 420)
                    {
                        _dragHoverDockTriggered = true;
                        var winId = item.WindowId;
                        var targetPath = item.TargetPath;
                        _ = Task.Run(() => _runningAppsService.ActivateApp(winId, targetPath, null, allowLaunchNew: true));
                    }
                }
                else
                {
                    _dragHoverDockKey = null;
                    _dragHoverDockTriggered = false;
                }
            }
        }
    }

    private void ToggleDesktopIconsFromShell()
    {
        var clone = (JsonObject)_config.DeepClone();
        var mods = clone["modules"] as JsonObject ?? new JsonObject();
        clone["modules"] = mods;
        bool cur = mods["hideNativeDesktopIcons"]?.GetValue<bool>() ?? true;
        mods["hideNativeDesktopIcons"] = !cur;
        SaveAndBroadcastConfig(clone, null);
    }

    private void RestoreNativeShellAndUpdateConfig()
    {
        var clone = (JsonObject)_config.DeepClone();
        var mods = clone["modules"] as JsonObject ?? new JsonObject();
        clone["modules"] = mods;
        mods["hideNativeDesktopIcons"] = false;
        mods["hideNativeTaskbar"] = false;
        _shellVisibility.ForceRestoreNativeShell();
        SaveAndBroadcastConfig(clone, null);
    }

    private void OnDisplayChanged()
    {
        var mon = GetPrimaryMonitorDto();
        _islandForm.PostEvent("monitors.changed", mon);
        RunOnUi(() =>
        {
            _desktopForm.SyncToPrimaryMonitor();
            if (_dockForm.Visible) _dockForm.SyncGeometry(_latestDockItems.Count);
        });
    }

    private void OnSystemDisplayChanged(object? sender, EventArgs e) => OnDisplayChanged();

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        _islandForm.PostEvent("transparency.changed", new
        {
            enabled = BackdropController.IsWindowsTransparencyEnabled(),
        });
    }

    private static object GetPrimaryMonitorDto()
    {
        var b = Screen.PrimaryScreen?.Bounds ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
        return new { left = b.Left, top = b.Top, width = b.Width, height = b.Height };
    }

    private void RunOnUi(Action action)
    {
        if (_disposing) return;
        if (_islandForm.InvokeRequired)
        {
            try { _islandForm.BeginInvoke(action); } catch { }
        }
        else
        {
            action();
        }
    }

    private void RunOnUiSync(Action action)
    {
        if (_disposing) return;
        if (_islandForm.InvokeRequired)
        {
            _islandForm.Invoke(action);
        }
        else
        {
            action();
        }
    }

    public void ShutdownCleanly()
    {
        if (_disposing) return;
        _disposing = true;

        _edgeHoverTimer.Stop();
        _edgeHoverTimer.Dispose();
        _idleMemoryTimer.Stop();
        _idleMemoryTimer.Dispose();
        SystemEvents.DisplaySettingsChanged -= OnSystemDisplayChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.SessionEnding -= OnSessionEnding;
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExitRestore;
        AppDomain.CurrentDomain.UnhandledException -= OnUnhandledExceptionRestore;
        Application.ThreadException -= OnThreadExceptionRestore;
        Application.ApplicationExit -= OnProcessExitRestore;

        _shellVisibility.RestoreAll();
        _winEventHook.Dispose();
        _filmstripService.Dispose();
        _notificationWatcher.Dispose();
        _runningAppsService.Dispose();
        _fullscreenService.Dispose();
        _mediaService.Dispose();
        _connectivityService.Dispose();
        _trayController.Dispose();

        try { _settingsForm.AllowRealClose(); _settingsForm.Close(); } catch { }
        try { _dockForm.Close(); } catch { }
        try { _desktopForm.DetachFromDesktopShell(); _desktopForm.Close(); } catch { }
        try { _islandForm.Close(); } catch { }

        ExitThread();
    }
}
