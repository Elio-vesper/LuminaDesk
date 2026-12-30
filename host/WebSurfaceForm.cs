using System.Drawing;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LuminaDesk;

public abstract class WebSurfaceForm : Form
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    protected readonly WebView2 WebView;
    private bool _webReady;
    public event Action<string>? SurfaceFailed;
    private long _lastActivityTick = Environment.TickCount64;
    private long _lastMemoryReclaimTick;
    private readonly List<string> _queuedEvents = new();
    private Func<WebSurfaceForm, string, JsonObject, Task<object?>>? _rpcHandler;

    public static bool ShouldReclaimWebViewMemory(bool webReady, bool isFocused, long idleMs, long minIdleMs)
    {
        return webReady && !isFocused && idleMs >= minIdleMs;
    }

    /// <summary>
    /// Keep the always-on desktop canvas decoded filmstrip thumbnails & GPU tiles hot in VRAM while
    /// the session is active so Win+D / Show Desktop never triggers a JPEG re-decode stutter.
    /// Only purge desktop canvas memory when the workstation is actually locked.
    /// </summary>
    public static bool ShouldReclaimDesktopCanvasMemory(bool sessionLocked, bool desktopOccluded)
    {
        return sessionLocked;
    }

    protected void MarkSurfaceActive()
    {
        _lastActivityTick = Environment.TickCount64;
    }

    /// <summary>
    /// Prompts WebView2's V8/Blink renderer to release unused pages back to Windows via the
    /// official Chromium DevTools Protocol Memory.simulatePressureNotification hook (same strategy
    /// used by Seelen UI). Skips focused surfaces so active user input is never interrupted.
    /// </summary>
    public async Task<bool> ReclaimIdleMemoryAsync(bool force = false, long minIdleMs = 60_000)
    {
        if (IsDisposed || !IsHandleCreated) return false;
        long now = Environment.TickCount64;
        bool isFocused = ContainsFocus || GetForegroundWindow() == Handle;
        if (!force && !ShouldReclaimWebViewMemory(_webReady, isFocused, now - _lastActivityTick, minIdleMs))
        {
            return false;
        }
        if (!force && now - _lastMemoryReclaimTick < minIdleMs)
        {
            return false;
        }
        if (!_webReady || WebView.CoreWebView2 is null) return false;

        _lastMemoryReclaimTick = now;
        try
        {
            await WebView.CoreWebView2.CallDevToolsProtocolMethodAsync(
                "Memory.simulatePressureNotification",
                "{\"level\":\"critical\"}");
            return true;
        }
        catch
        {
            return false;
        }
    }

    protected WebSurfaceForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        DoubleBuffered = true;

        WebView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Color.Transparent,
        };
        Controls.Add(WebView);
    }

    protected virtual bool UseTransparentFrame => true;

    public async Task InitializeSurfaceAsync(
        CoreWebView2Environment env,
        string uiDir,
        string entryHtml,
        Func<WebSurfaceForm, string, JsonObject, Task<object?>> rpcHandler)
    {
        _rpcHandler = rpcHandler;
        _ = Handle;
        WebView.CreateControl();
        if (UseTransparentFrame)
        {
            BackdropController.ExtendTransparentFrame(Handle);
        }
        DisableSystemTransitions(Handle);

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await WebView.EnsureCoreWebView2Async(env).WaitAsync(deadline.Token);
        var core = WebView.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.IsPinchZoomEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.SetVirtualHostNameToFolderMapping(
            "lumina.local",
            uiDir,
            CoreWebView2HostResourceAccessKind.Allow);
        core.SetVirtualHostNameToFolderMapping(
            Services.FilmstripService.VirtualHostName,
            Services.FilmstripService.EnsureFramesDirectory(),
            CoreWebView2HostResourceAccessKind.Allow);

        core.WebMessageReceived += OnWebMessageReceived;
        var navigated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        core.ProcessFailed += (_, failure) =>
        {
            if (failure.ProcessFailedKind != CoreWebView2ProcessFailedKind.BrowserProcessExited &&
                failure.ProcessFailedKind != CoreWebView2ProcessFailedKind.RenderProcessExited) return;
            _webReady = false;
            string reason = $"{entryHtml}: {failure.ProcessFailedKind}";
            navigated.TrySetException(new InvalidOperationException(reason));
            SurfaceFailed?.Invoke(reason);
        };
        core.NavigationCompleted += (_, navArgs) =>
        {
            if (!navArgs.IsSuccess || navArgs.HttpStatusCode >= 400)
            {
                _webReady = false;
                var reason = $"{entryHtml}: {navArgs.WebErrorStatus} (HTTP {navArgs.HttpStatusCode})";
                navigated.TrySetException(new InvalidOperationException(reason));
                SurfaceFailed?.Invoke(reason);
                return;
            }
            _webReady = true;
            foreach (var raw in _queuedEvents)
            {
                try { WebView.CoreWebView2?.PostWebMessageAsJson(raw); } catch { }
            }
            _queuedEvents.Clear();
            navigated.TrySetResult();
        };

        core.Navigate($"https://lumina.local/{entryHtml}");
        await navigated.Task.WaitAsync(deadline.Token);
        // Navigation alone can succeed even when the bundle is missing. Wait for the
        // actual application root to render before replacing any part of the Windows shell.
        string selector = entryHtml switch
        {
            "index.html" => "island-root", "desktop.html" => "desktop-root",
            "dock.html" => "dock-root", "settings.html" => "settings-root",
            _ => throw new InvalidOperationException($"Unknown surface: {entryHtml}")
        };
        while (!deadline.IsCancellationRequested)
        {
            var rendered = await core.ExecuteScriptAsync($"Boolean(document.getElementById('{selector}')?.childElementCount)")
                .WaitAsync(deadline.Token);
            if (rendered == "true" && _webReady) return;
            await Task.Delay(125, deadline.Token);
        }
        throw new TimeoutException($"{entryHtml}: first render timed out");
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (_rpcHandler is null) return;
        MarkSurfaceActive();
        try
        {
            var node = JsonNode.Parse(e.WebMessageAsJson) as JsonObject;
            if (node is null) return;
            var id = node["id"]?.GetValue<int>() ?? 0;
            var cmd = node["cmd"]?.GetValue<string>() ?? "";
            var payload = node["payload"] as JsonObject ?? new JsonObject();

            object? result = null;
            string? error = null;
            try
            {
                result = await _rpcHandler(this, cmd, payload);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            if (id != 0 && !IsDisposed)
            {
                var resp = JsonSerializer.Serialize(new { type = "response", id, result, error }, JsonOpts);
                PostRawJson(resp);
            }
        }
        catch
        {
            // Ignore malformed messages.
        }
    }

    public void PostEvent(string eventName, object? payload = null)
    {
        if (IsDisposed) return;
        var json = JsonSerializer.Serialize(new { type = "event", @event = eventName, payload }, JsonOpts);
        PostRawJson(json);
    }

    private void PostRawJson(string json)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(() => PostRawJson(json)); } catch { }
            return;
        }
        if (!_webReady || WebView.CoreWebView2 is null)
        {
            if (_queuedEvents.Count < 40) _queuedEvents.Add(json);
            return;
        }
        try
        {
            WebView.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch
        {
            // Ignore if form is closing.
        }
    }

    public Task<string?> EvalScriptAsync(string script)
    {
        if (IsDisposed || WebView.CoreWebView2 is null) return Task.FromResult<string?>(null);
        return WebView.CoreWebView2.ExecuteScriptAsync(script)!;
    }

    private static void DisableSystemTransitions(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            int disable = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref disable, sizeof(int));
        }
        catch { }
    }

    private const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);
}
