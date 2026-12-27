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
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private readonly List<GlobalSystemMediaTransportControlsSession> _subscribed = new();
    private readonly object _gate = new();
    private bool _disposed;

    public event Action<IReadOnlyList<MediaSessionDto>>? Changed;

    public async Task StartAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (_manager is null || _disposed) return;
            _manager.SessionsChanged += OnSessionsChanged;
            _manager.CurrentSessionChanged += OnSessionsChanged;
            await RefreshAndEmitAsync();
        }
        catch
        {
            // Media control gracefully degrades when WinRT SMTC is unavailable.
        }
    }

    private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, object args)
    {
        _ = RefreshAndEmitAsync();
    }

    private void OnSessionPropsChanged(GlobalSystemMediaTransportControlsSession sender, object args)
    {
        _ = RefreshAndEmitAsync();
    }

    public async Task<IReadOnlyList<MediaSessionDto>> GetSnapshotAsync()
    {
        if (_manager is null) return Array.Empty<MediaSessionDto>();
        var list = new List<MediaSessionDto>();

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
                    // Skip individual closed session.
                }
            }
        }
        catch
        {
            // Ignore transient SMTC errors.
        }

        return list;
    }

    private async Task RefreshAndEmitAsync()
    {
        if (_disposed) return;
        var snap = await GetSnapshotAsync();
        if (!_disposed)
        {
            Changed?.Invoke(snap);
        }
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
                catch
                {
                    // Ignore disposed session.
                }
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
                catch
                {
                    // Ignore.
                }
            }
        }
    }

    public async Task ControlAsync(string id, string cmd)
    {
        if (_manager is null || string.IsNullOrWhiteSpace(id)) return;
        try
        {
            var sessions = _manager.GetSessions();
            var target = sessions.FirstOrDefault(s =>
                string.Equals(s.SourceAppUserModelId, id, StringComparison.OrdinalIgnoreCase))
                ?? _manager.GetCurrentSession();
            if (target is null) return;

            if (cmd == "prev") await target.TrySkipPreviousAsync();
            else if (cmd == "next") await target.TrySkipNextAsync();
            else await target.TryTogglePlayPauseAsync();

            await Task.Delay(120);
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
        if (_manager is not null)
        {
            try
            {
                _manager.SessionsChanged -= OnSessionsChanged;
                _manager.CurrentSessionChanged -= OnSessionsChanged;
            }
            catch
            {
                // Ignore.
            }
        }
        Resubscribe(Array.Empty<GlobalSystemMediaTransportControlsSession>());
    }
}
