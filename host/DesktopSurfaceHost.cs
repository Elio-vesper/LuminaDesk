using System.Drawing;
using System.Text.Json.Nodes;
using LuminaDesk.Services;
using Microsoft.Web.WebView2.Core;

namespace LuminaDesk;

/// <summary>
/// Hosts DesktopCanvasForm on its own isolated dedicated STA UI thread ("LuminaDesk-DesktopUI").
/// Because SetParent(DesktopCanvasForm, Progman) attaches its owning thread's Win32 input queue
/// to explorer.exe's desktop shell thread, isolating DesktopCanvasForm onto its own STA thread
/// completely decouples IslandForm, DockForm, SettingsForm, and TrayController from Explorer
/// input-queue synchronization and eliminates cross-process app-launch stalls.
/// </summary>
public sealed class DesktopSurfaceHost : IDisposable
{
    private readonly ManualResetEventSlim _threadReady = new(false);
    private Thread? _uiThread;
    private DesktopCanvasForm? _form;
    private ApplicationContext? _appCtx;
    private IntPtr _handle;
    private volatile bool _visible;
    private volatile bool _disposed;

    public IntPtr Handle => Volatile.Read(ref _handle);
    public bool Visible => _visible;
    public int ManagedThreadId => _uiThread?.ManagedThreadId ?? 0;

    private long _pendingPingTick;
    // Nonblocking liveness probe of the isolated desktop (not only the main WinForms loop).
    public bool PollHealth()
    {
        long now = Environment.TickCount64;
        long pending = Interlocked.CompareExchange(ref _pendingPingTick, now, 0);
        if (pending != 0) return now - pending < 5_000;
        if (BeginOnDesktopUi(() => { Interlocked.Exchange(ref _pendingPingTick, 0); })) return true;
        return false;
    }

    public event Action? HandleChanged;
    public event Action<string>? SurfaceFailed;
    public event Action? AttachmentChanged;
    private volatile bool _attachedToShell;
    public bool AttachedToShell => _attachedToShell;
    private void PublishAttachment(DesktopCanvasForm form)
    {
        bool attached = !form.IsDisposed && form.IsHandleCreated && form.IsAttachedToDesktopShell;
        if (_attachedToShell == attached) return;
        _attachedToShell = attached;
        AttachmentChanged?.Invoke();
    }

    public bool IsOwnSender(WebSurfaceForm? sender) => sender is not null && ReferenceEquals(sender, _form);

    public void StartThread()
    {
        if (_uiThread is not null || _disposed) return;

        _uiThread = new Thread(RunMessageLoop)
        {
            IsBackground = true,
            Name = "LuminaDesk-DesktopUI",
        };
        _uiThread.SetApartmentState(ApartmentState.STA);
        _uiThread.Start();
        _threadReady.Wait(5000);
    }

    private void RunMessageLoop()
    {
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            var form = new DesktopCanvasForm();
            form.SurfaceFailed += reason => SurfaceFailed?.Invoke(reason);
            form.HandleCreated += (_, _) =>
            {
                Volatile.Write(ref _handle, form.Handle);
                HandleChanged?.Invoke();
            };
            form.HandleDestroyed += (_, _) =>
            {
                Volatile.Write(ref _handle, IntPtr.Zero);
                if (_attachedToShell) { _attachedToShell = false; AttachmentChanged?.Invoke(); }
                HandleChanged?.Invoke();
            };
            form.VisibleChanged += (_, _) => _visible = !form.IsDisposed && form.Visible;

            _ = form.Handle;
            Volatile.Write(ref _handle, form.Handle);
            _form = form;
            _appCtx = new ApplicationContext();
            _threadReady.Set();

            Application.Run(_appCtx);
        }
        catch
        {
            _threadReady.Set();
        }
    }

    public Task InitializeAsync(
        string userDataDir,
        string browserArgs,
        string uiDir,
        Func<WebSurfaceForm, string, JsonObject, Task<object?>> rpcHandler,
        bool opaque,
        Color? solidBg,
        bool showDesktop,
        bool hideNativeIcons,
        Action<string>? logBoot = null)
    {
        StartThread();
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        if (!BeginOnDesktopUi(async () =>
        {
            try
            {
                var form = _form;
                if (form is null || form.IsDisposed || _disposed)
                {
                    throw new ObjectDisposedException(nameof(DesktopSurfaceHost));
                }

                // Create a WebView2 environment bound to this STA thread using the identical
                // userDataDir and browser args so EdgeWebView2 shares a single browser/GPU process.
                CoreWebView2Environment? env = null;
                var envOptions = new CoreWebView2EnvironmentOptions(browserArgs);
                Exception? lastEx = null;
                int[] retryDelaysMs = { 400, 900, 1800, 3000 };
                for (int attempt = 0; attempt <= retryDelaysMs.Length; attempt++)
                {
                    try
                    {
                        env = await CoreWebView2Environment.CreateAsync(null, userDataDir, envOptions).WaitAsync(TimeSpan.FromSeconds(12));
                        break;
                    }
                    catch (Exception ex) when (attempt < retryDelaysMs.Length && !_disposed)
                    {
                        lastEx = ex;
                        logBoot?.Invoke($"desktop.webview2.retry.{attempt + 1}: {ex.Message}");
                        await Task.Delay(retryDelaysMs[attempt]);
                    }
                }
                if (env is null)
                {
                    throw lastEx ?? new InvalidOperationException("Failed to initialize isolated Desktop WebView2 environment.");
                }

                form.SetOpaqueBackdrop(opaque, solidBg);
                if (showDesktop)
                {
                    form.Show();
                    form.SendToDesktopBottom();
                }

                await form.InitializeSurfaceAsync(env, uiDir, "desktop.html", rpcHandler);
                if (!_disposed && !form.IsDisposed)
                {
                    if (showDesktop)
                    {
                        form.AttachOrSyncDesktopShell(hideNativeIcons);
                    }
                    else
                    {
                        form.DetachFromDesktopShell();
                        form.Hide();
                    }
                }
                PublishAttachment(form);
                tcs.TrySetResult();
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        })) tcs.TrySetException(new InvalidOperationException("Desktop dispatcher unavailable"));
        return tcs.Task.WaitAsync(TimeSpan.FromSeconds(50));
    }

    public void PostEvent(string eventName, object? payload = null)
    {
        if (_disposed) return;
        var form = _form;
        if (form is null || form.IsDisposed) return;
        form.PostEvent(eventName, payload);
    }

    public void ApplyVisibilityAndBackdrop(bool showDesktop, bool hideNativeIcons, bool opaque, Color? solidBg)
    {
        BeginOnDesktopUi(() =>
        {
            var form = _form;
            if (form is null || form.IsDisposed) return;
            form.SetOpaqueBackdrop(opaque, solidBg);
            if (showDesktop)
            {
                if (!form.Visible) form.Show();
                form.AttachOrSyncDesktopShell(hideNativeIcons);
                _visible = form.Visible;
            }
            else
            {
                form.DetachFromDesktopShell();
                if (form.Visible) form.Hide();
                _visible = false;
            }
            PublishAttachment(form);
        });
    }

    public void EnsureAttached(bool hideNativeIcons)
    {
        BeginOnDesktopUi(() =>
        {
            var form = _form;
            if (form is null || form.IsDisposed || !form.Visible) return;
            form.EnsureDesktopShellAttachment(hideNativeIcons);
            PublishAttachment(form);
        });
    }

    public void HandleDesktopRevealed(bool showDesktop, bool hideNativeIcons)
    {
        BeginOnDesktopUi(() =>
        {
            var form = _form;
            if (form is null || form.IsDisposed || !showDesktop || !form.Visible) return;
            if (!form.IsAttachedToDesktopShell)
            {
                form.AttachOrSyncDesktopShell(hideNativeIcons);
            }
            PublishAttachment(form);
        });
    }

    public void SyncToPrimaryMonitor()
    {
        BeginOnDesktopUi(() =>
        {
            var form = _form;
            if (form is null || form.IsDisposed) return;
            form.SyncToPrimaryMonitor();
        });
    }

    public void SetInputFocusMode(bool active)
    {
        BeginOnDesktopUi(() =>
        {
            var form = _form;
            if (form is null || form.IsDisposed) return;
            form.SetInputFocusMode(active);
        });
    }

    public void StartNativeFileDrag(string fullPath, Action<bool>? onDragStateChanged)
    {
        BeginOnDesktopUi(() =>
        {
            var form = _form;
            if (form is null || form.IsDisposed) return;
            form.StartNativeFileDrag(fullPath, onDragStateChanged);
        });
    }

    public Task<bool> CopyFileToClipboardAsync(string fullPath)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!BeginOnDesktopUi(() =>
        {
            try
            {
                var form = _form;
                tcs.TrySetResult(form is not null && !form.IsDisposed && form.CopyFileToClipboard(fullPath));
            }
            catch
            {
                tcs.TrySetResult(false);
            }
        })) tcs.TrySetResult(false);
        return tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    public Task<bool> ReclaimIdleMemoryAsync(bool force, long minIdleMs = 0)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!BeginOnDesktopUi(async () =>
        {
            try
            {
                var form = _form;
                if (form is null || form.IsDisposed)
                {
                    tcs.TrySetResult(false);
                    return;
                }
                tcs.TrySetResult(await form.ReclaimIdleMemoryAsync(force, minIdleMs));
            }
            catch
            {
                tcs.TrySetResult(false);
            }
        })) tcs.TrySetResult(false);
        return tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private bool BeginOnDesktopUi(Action action)
    {
        if (_disposed) return false;
        var form = _form;
        if (form is null || form.IsDisposed || !form.IsHandleCreated) return false;
        try
        {
            if (form.InvokeRequired) form.BeginInvoke(action);
            else action();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private bool BeginOnDesktopUi(Func<Task> asyncAction)
    {
        return BeginOnDesktopUi(() => { _ = asyncAction(); });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        var form = _form;
        if (form is not null && !form.IsDisposed && form.IsHandleCreated)
        {
            try
            {
                var done = new ManualResetEventSlim(false);
                form.BeginInvoke(() =>
                {
                    try
                    {
                        form.DetachFromDesktopShell();
                        form.Close();
                    }
                    catch { }
                    finally
                    {
                        try { _appCtx?.ExitThread(); } catch { }
                        done.Set();
                    }
                });
                done.Wait(1500);
            }
            catch { }
        }

        try { _uiThread?.Join(1000); } catch { }
        if (_uiThread is null || !_uiThread.IsAlive) _threadReady.Dispose();
    }
}
