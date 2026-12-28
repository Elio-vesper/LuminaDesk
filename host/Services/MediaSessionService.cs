using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Media.Control;

namespace LuminaDesk.Services;

public sealed record MediaControlsDto(bool Previous, bool Next, bool TogglePlayPause);

public sealed record MediaSessionDto(
    string Id,
    string Title,
    string Author,
    string OwnerName,
    bool Playing,
    bool Default,
    MediaControlsDto Controls);

public sealed class MediaSessionService : IDisposable
{
    private const string CloudMusicFallbackId = "fallback:cloudmusic";

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private readonly List<GlobalSystemMediaTransportControlsSession> _subscribed = new();
    private readonly System.Threading.Timer _pollTimer;
    private readonly object _gate = new();
    private string _lastSig = "";
    private bool _disposed;

    public event Action<IReadOnlyList<MediaSessionDto>>? Changed;

    public MediaSessionService()
    {
        _pollTimer = new System.Threading.Timer(_ => _ = RefreshAndEmitAsync(), null, 2000, 2000);
    }

    public async Task StartAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (_manager is not null && !_disposed)
            {
                _manager.SessionsChanged += OnSessionsChanged;
                _manager.CurrentSessionChanged += OnSessionsChanged;
            }
        }
        catch
        {
            // Continue with desktop fallback media detection even when SMTC is unavailable.
        }
        await RefreshAndEmitAsync();
    }

    private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, object args)
    {
        _ = RefreshAndEmitAsync();
    }

    private void OnSessionPropsChanged(GlobalSystemMediaTransportControlsSession sender, object args)
    {
        _ = RefreshAndEmitAsync();
    }

    public static (string Title, string Artist) ParseWindowTrackTitle(string? rawTitle)
    {
        var clean = (rawTitle ?? "").Trim();
        if (string.IsNullOrEmpty(clean) ||
            clean.Equals("网易云音乐", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("NetEase Cloud Music", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("桌面歌词", StringComparison.OrdinalIgnoreCase))
        {
            return ("", "");
        }

        int sep = clean.LastIndexOf(" - ", StringComparison.Ordinal);
        if (sep > 0 && sep + 3 < clean.Length)
        {
            return (clean[..sep].Trim(), clean[(sep + 3)..].Trim());
        }
        return (clean, "");
    }

    public async Task<IReadOnlyList<MediaSessionDto>> GetSnapshotAsync()
    {
        var list = new List<MediaSessionDto>();

        if (_manager is not null)
        {
            try
            {
                var current = _manager.GetCurrentSession();
                var sessions = _manager.GetSessions();
                Resubscribe(sessions);

                foreach (var s in sessions)
                {
                    try
                    {
                        var props = await s.TryGetMediaPropertiesAsync();
                        var playback = s.GetPlaybackInfo();
                        var title = props?.Title?.Trim() ?? "";
                        if (string.IsNullOrEmpty(title)) continue;

                        var playing = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                        var controls = playback?.Controls;
                        var appId = s.SourceAppUserModelId ?? "";
                        list.Add(new MediaSessionDto(
                            Id: appId,
                            Title: title,
                            Author: props?.Artist?.Trim() ?? "",
                            OwnerName: FriendlyMediaOwner(appId),
                            Playing: playing,
                            Default: current is not null && string.Equals(current.SourceAppUserModelId, appId, StringComparison.OrdinalIgnoreCase),
                            Controls: new MediaControlsDto(
                                Previous: controls?.IsPreviousEnabled ?? true,
                                Next: controls?.IsNextEnabled ?? true,
                                TogglePlayPause: (controls?.IsPlayPauseToggleEnabled ?? false) ||
                                                 (controls?.IsPlayEnabled ?? true) ||
                                                 (controls?.IsPauseEnabled ?? true))));
                    }
                    catch
                    {
                        // Skip closed session.
                    }
                }
            }
            catch
            {
                // Ignore transient SMTC errors.
            }
        }

        // Fallback for NetEase Cloud Music when its SMTC integration is inactive/disabled
        bool hasCloudMusicSmtc = list.Any(m =>
            m.Id.Contains("cloudmusic", StringComparison.OrdinalIgnoreCase) ||
            m.OwnerName.Contains("网易云", StringComparison.OrdinalIgnoreCase));
        if (!hasCloudMusicSmtc)
        {
            var cm = TryDetectCloudMusicFallback();
            if (cm is not null)
            {
                list.Add(cm);
            }
        }

        return list;
    }

    private static MediaSessionDto? TryDetectCloudMusicFallback()
    {
        try
        {
            var procs = Process.GetProcessesByName("cloudmusic");
            if (procs.Length == 0) return null;

            var pids = new HashSet<uint>();
            string foundTitle = "";
            foreach (var p in procs)
            {
                try
                {
                    pids.Add((uint)p.Id);
                    var t = p.MainWindowTitle?.Trim() ?? "";
                    if (!string.IsNullOrEmpty(t) && string.IsNullOrEmpty(foundTitle))
                    {
                        var parsed = ParseWindowTrackTitle(t);
                        if (!string.IsNullOrEmpty(parsed.Title)) foundTitle = t;
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }

            // Also inspect hidden/tray OrpheusBrowserHost windows belonging to cloudmusic PIDs
            if (string.IsNullOrEmpty(foundTitle))
            {
                EnumWindows((hwnd, _) =>
                {
                    GetWindowThreadProcessId(hwnd, out var pid);
                    if (!pids.Contains(pid)) return true;
                    var sb = new StringBuilder(256);
                    GetWindowText(hwnd, sb, sb.Capacity);
                    var candidate = sb.ToString().Trim();
                    var parsed = ParseWindowTrackTitle(candidate);
                    if (!string.IsNullOrEmpty(parsed.Title))
                    {
                        foundTitle = candidate;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
            }

            var (title, artist) = ParseWindowTrackTitle(foundTitle);
            if (string.IsNullOrEmpty(title)) return null;

            bool audioActive = IsAnyProcessAudioActive(pids);
            return new MediaSessionDto(
                Id: CloudMusicFallbackId,
                Title: title,
                Author: artist,
                OwnerName: "网易云音乐",
                Playing: audioActive,
                Default: audioActive,
                Controls: new MediaControlsDto(Previous: true, Next: true, TogglePlayPause: true));
        }
        catch
        {
            return null;
        }
    }

    private static bool IsAnyProcessAudioActive(HashSet<uint> targetPids)
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var device);
            if (device is null) return true;

            var iid = typeof(IAudioSessionManager2).GUID;
            device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var obj);
            if (obj is not IAudioSessionManager2 mgr) return true;

            mgr.GetSessionEnumerator(out var sessionEnum);
            if (sessionEnum is null) return true;

            sessionEnum.GetCount(out int count);
            bool sawMatchingSession = false;
            for (int i = 0; i < count; i++)
            {
                sessionEnum.GetSession(i, out var ctrl);
                if (ctrl is IAudioSessionControl2 ctrl2)
                {
                    ctrl2.GetProcessId(out uint pid);
                    if (targetPids.Contains(pid))
                    {
                        sawMatchingSession = true;
                        ctrl2.GetState(out int state);
                        if (state == 1 /* AudioSessionStateActive */) return true;
                    }
                }
            }
            // If NetEase has no active session yet (or paused), return false when seen inactive
            return !sawMatchingSession;
        }
        catch
        {
            // Fallback to true when title is present and CoreAudio COM probe fails
            return true;
        }
    }

    private async Task RefreshAndEmitAsync()
    {
        if (_disposed) return;
        var snap = await GetSnapshotAsync();
        if (_disposed) return;
        var sig = string.Join("|", snap.Select(s => $"{s.Id}:{s.Title}:{s.Author}:{s.Playing}:{s.Default}"));
        if (sig == _lastSig) return;
        _lastSig = sig;
        Changed?.Invoke(snap);
    }

    private void Resubscribe(IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions)
    {
        lock (_gate)
        {
            foreach (var old in _subscribed)
            {
                try
                {
                    old.MediaPropertiesChanged -= OnSessionPropsChanged;
                    old.PlaybackInfoChanged -= OnSessionPropsChanged;
                }
                catch { }
            }
            _subscribed.Clear();
            foreach (var s in sessions)
            {
                try
                {
                    s.MediaPropertiesChanged += OnSessionPropsChanged;
                    s.PlaybackInfoChanged += OnSessionPropsChanged;
                    _subscribed.Add(s);
                }
                catch { }
            }
        }
    }

    public async Task ControlAsync(string id, string cmd)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var lowerCmd = (cmd ?? "toggle").ToLowerInvariant();

        if (id.Equals(CloudMusicFallbackId, StringComparison.OrdinalIgnoreCase))
        {
            byte vk = lowerCmd switch
            {
                "prev" or "previous" => VK_MEDIA_PREV_TRACK,
                "next" => VK_MEDIA_NEXT_TRACK,
                _ => VK_MEDIA_PLAY_PAUSE,
            };
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            await Task.Delay(260);
            _lastSig = "";
            await RefreshAndEmitAsync();
            return;
        }

        if (_manager is null) return;
        try
        {
            var sessions = _manager.GetSessions();
            var target = sessions.FirstOrDefault(s =>
                string.Equals(s.SourceAppUserModelId, id, StringComparison.OrdinalIgnoreCase))
                ?? _manager.GetCurrentSession();
            if (target is null) return;

            if (lowerCmd is "prev" or "previous") await target.TrySkipPreviousAsync();
            else if (lowerCmd == "next") await target.TrySkipNextAsync();
            else await target.TryTogglePlayPauseAsync();

            await Task.Delay(160);
            _lastSig = "";
            await RefreshAndEmitAsync();
        }
        catch
        {
            // Ignore transient SMTC failure.
        }
    }

    private static string FriendlyMediaOwner(string appId)
    {
        var lower = (appId ?? "").ToLowerInvariant();
        if (lower.Contains("cloudmusic")) return "网易云音乐";
        if (lower.Contains("qqmusic")) return "QQ音乐";
        if (lower.Contains("spotify")) return "Spotify";
        if (lower.Contains("bilibili") || lower.Contains("哔哩")) return "哔哩哔哩";
        if (lower.Contains("chrome")) return "Chrome";
        if (lower.Contains("msedge") || lower.Contains("edge")) return "Edge";
        var bang = appId?.IndexOf('!') ?? -1;
        var basePart = bang > 0 ? appId![..bang] : (appId ?? "");
        return Path.GetFileNameWithoutExtension(basePart);
    }

    public void Dispose()
    {
        _disposed = true;
        _pollTimer.Dispose();
        if (_manager is not null)
        {
            try
            {
                _manager.SessionsChanged -= OnSessionsChanged;
                _manager.CurrentSessionChanged -= OnSessionsChanged;
            }
            catch { }
        }
        Resubscribe(Array.Empty<GlobalSystemMediaTransportControlsSession>());
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    private const byte VK_MEDIA_NEXT_TRACK = 0xB0;
    private const byte VK_MEDIA_PREV_TRACK = 0xB1;
    private const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int NotImpl1();
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? ppDevice);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object? ppInterface);
    }

    [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        int NotImpl1();
        int NotImpl2();
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator? sessionEnum);
    }

    [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int sessionCount);
        [PreserveSig] int GetSession(int sessionCount, out IAudioSessionControl? session);
    }

    [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl { }

    [Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int pRetVal);
        int GetDisplayName();
        int SetDisplayName();
        int GetIconPath();
        int SetIconPath();
        int GetGroupingParam();
        int SetGroupingParam();
        int RegisterAudioSessionNotification();
        int UnregisterAudioSessionNotification();
        int GetSessionIdentifier();
        int GetSessionInstanceIdentifier();
        [PreserveSig] int GetProcessId(out uint pRetVal);
    }
}
