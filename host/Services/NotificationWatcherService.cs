using System.Text;
using Microsoft.Data.Sqlite;

namespace LuminaDesk.Services;

public sealed record RawToastNotification(
    long Id,
    string AppUmid,
    string AppName,
    string HeaderTitle,
    IReadOnlyList<string> Lines,
    string LaunchArgs,
    string ActivationType,
    long Timestamp);

public sealed record DiscoveredNotificationApp(
    string AppUmid,
    string DisplayName,
    bool IsSystem);

public sealed class NotificationWatcherService : IDisposable
{
    private readonly string _dbPath;
    private readonly object _pollGate = new();
    private readonly object _timerGate = new();
    private readonly Dictionary<long, long> _seenIds = new();
    private long _lastArrivalTime;
    private FileSystemWatcher? _watcher;
    private System.Threading.Timer? _debounceTimer;
    private System.Threading.Timer? _backupTimer;
    private bool _disposed;

    public event Action<RawToastNotification>? ToastReceived;

    public NotificationWatcherService(string? dbPath = null)
    {
        _dbPath = dbPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft",
            "Windows",
            "Notifications",
            "wpndatabase.db");
    }

    public void Start()
    {
        SeedExistingState();

        var dir = Path.GetDirectoryName(_dbPath);
        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
        {
            try
            {
                _watcher = new FileSystemWatcher(dir, "wpndatabase.db*")
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                    EnableRaisingEvents = true,
                };
                _watcher.Changed += OnFsChanged;
                _watcher.Created += OnFsChanged;
            }
            catch
            {
                // Backup poll timer still keeps delivery reliable.
            }
        }

        _debounceTimer = new System.Threading.Timer(_ => PollNewToasts(), null, Timeout.Infinite, Timeout.Infinite);
        _backupTimer = new System.Threading.Timer(_ => PollNewToasts(), null, 1500, 1500);
    }

    private void OnFsChanged(object sender, FileSystemEventArgs e)
    {
        lock (_timerGate)
        {
            if (_disposed) return;
            try
            {
                _debounceTimer?.Change(120, Timeout.Infinite);
            }
            catch (ObjectDisposedException)
            {
                // Ignored during teardown.
            }
        }
    }

    private T? ExecuteWithRetry<T>(Func<SqliteConnection, T> action)
    {
        if (!File.Exists(_dbPath)) return default;
        var connStr = new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath,
            Mode = SqliteOpenMode.ReadOnly,
            DefaultTimeout = 2,
            Pooling = false,
        }.ToString();

        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                using var conn = new SqliteConnection(connStr);
                conn.Open();
                return action(conn);
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode is 5 or 6 or 14)
            {
                Thread.Sleep(40 * (attempt + 1));
            }
            catch
            {
                return default;
            }
        }
        return default;
    }

    private void SeedExistingState()
    {
        lock (_pollGate)
        {
            ExecuteWithRetry(conn =>
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT [Order], ArrivalTime FROM Notification ORDER BY ArrivalTime DESC LIMIT 200";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    var orderId = reader.IsDBNull(0) ? 0L : reader.GetInt64(0);
                    var arrival = reader.IsDBNull(1) ? 0L : reader.GetInt64(1);
                    if (orderId > 0) _seenIds[orderId] = arrival;
                    if (arrival > _lastArrivalTime) _lastArrivalTime = arrival;
                }
                return true;
            });
        }
    }

    public void PollNewToasts()
    {
        if (_disposed) return;
        List<RawToastNotification>? incoming = null;

        lock (_pollGate)
        {
            incoming = ExecuteWithRetry(conn =>
            {
                var batch = new List<RawToastNotification>();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    SELECT n.[Order], h.PrimaryId, n.ArrivalTime, n.Payload,
                           COALESCE((SELECT ha.AssetValue FROM HandlerAssets ha WHERE ha.HandlerId = h.RecordId AND ha.AssetKey = 'DisplayName' LIMIT 1), '') AS DisplayName
                    FROM Notification n
                    JOIN NotificationHandler h ON n.HandlerId = h.RecordId
                    WHERE n.Type = 'toast' AND n.ArrivalTime >= $minTime
                    ORDER BY n.ArrivalTime ASC, n.[Order] ASC
                    """;
                cmd.Parameters.AddWithValue("$minTime", _lastArrivalTime);

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    var id = reader.IsDBNull(0) ? 0L : reader.GetInt64(0);
                    var umid = reader.IsDBNull(1) ? "" : reader.GetString(1);
                    var arrival = reader.IsDBNull(2) ? 0L : reader.GetInt64(2);
                    var displayName = reader.IsDBNull(4) ? "" : reader.GetString(4);

                    if (arrival > _lastArrivalTime) _lastArrivalTime = arrival;
                    if (id > 0)
                    {
                        if (_seenIds.ContainsKey(id)) continue;
                        _seenIds[id] = arrival;
                    }

                    string xml = "";
                    if (!reader.IsDBNull(3))
                    {
                        var val = reader.GetValue(3);
                        xml = val is byte[] bytes ? Encoding.UTF8.GetString(bytes) : val?.ToString() ?? "";
                    }

                    var parsed = ToastXmlParser.Parse(xml);
                    var tsMs = FileTimeToUnixMs(arrival);
                    var cleanDisplay = CleanDisplayName(displayName, umid);
                    batch.Add(new RawToastNotification(
                        Id: id,
                        AppUmid: umid,
                        AppName: cleanDisplay,
                        HeaderTitle: parsed.HeaderTitle,
                        Lines: parsed.Lines,
                        LaunchArgs: parsed.LaunchArgs,
                        ActivationType: parsed.ActivationType,
                        Timestamp: tsMs));
                }

                if (_seenIds.Count > 1000)
                {
                    // Prune ONLY entries strictly older than the current watermark so recent toasts never re-emit
                    var staleKeys = _seenIds.Where(kv => kv.Value < _lastArrivalTime).Select(kv => kv.Key).ToList();
                    foreach (var k in staleKeys) _seenIds.Remove(k);
                }

                return batch;
            });
        }

        if (incoming is null) return;
        foreach (var toast in incoming)
        {
            ToastReceived?.Invoke(toast);
        }
    }

    public IReadOnlyList<DiscoveredNotificationApp> DiscoverApps()
    {
        var list = ExecuteWithRetry(conn =>
        {
            var results = new List<DiscoveredNotificationApp>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT h.PrimaryId, h.HandlerType,
                       COALESCE((SELECT ha.AssetValue FROM HandlerAssets ha WHERE ha.HandlerId = h.RecordId AND ha.AssetKey = 'DisplayName' LIMIT 1), '') AS DisplayName
                FROM NotificationHandler h
                WHERE h.PrimaryId IS NOT NULL AND length(h.PrimaryId) > 0
                ORDER BY h.RecordId DESC
                """;
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var umid = reader.GetString(0).Trim();
                var hType = reader.IsDBNull(1) ? "" : reader.GetString(1);
                var displayName = reader.IsDBNull(2) ? "" : reader.GetString(2).Trim();
                bool isSystem = hType.Equals("app:system", StringComparison.OrdinalIgnoreCase) ||
                                umid.StartsWith("Windows.", StringComparison.OrdinalIgnoreCase) ||
                                umid.StartsWith("Microsoft.Windows.", StringComparison.OrdinalIgnoreCase);
                if (isSystem) continue;
                if (!seen.Add(umid)) continue;

                results.Add(new DiscoveredNotificationApp(
                    AppUmid: umid,
                    DisplayName: CleanDisplayName(displayName, umid),
                    IsSystem: false));
            }
            return results;
        });

        return list ?? new List<DiscoveredNotificationApp>();
    }

    private static string CleanDisplayName(string? displayName, string umid)
    {
        var trimmed = (displayName ?? "").Trim();
        if (string.IsNullOrEmpty(trimmed) ||
            trimmed.StartsWith("@", StringComparison.Ordinal) ||
            trimmed.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
        {
            return DeriveFriendlyName(umid);
        }
        return trimmed;
    }

    private static long FileTimeToUnixMs(long fileTime)
    {
        if (fileTime <= 0) return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        try
        {
            return DateTimeOffset.FromFileTime(fileTime).ToUnixTimeMilliseconds();
        }
        catch
        {
            return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
    }

    private static string DeriveFriendlyName(string umid)
    {
        if (string.IsNullOrWhiteSpace(umid)) return "App";
        if (umid.Contains("com.tencent.mm", StringComparison.OrdinalIgnoreCase)) return "WeChat";
        if (umid.Contains("com.tencent.mobileqq", StringComparison.OrdinalIgnoreCase)) return "QQ";
        var bang = umid.IndexOf('!');
        var head = bang > 0 ? umid[..bang] : umid;
        var underscore = head.IndexOf('_');
        if (underscore > 0) head = head[..underscore];
        var parts = head.Split('.', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 ? parts[^1] : umid;
    }

    public void Dispose()
    {
        lock (_timerGate)
        {
            _disposed = true;
            _watcher?.Dispose();
            _debounceTimer?.Dispose();
            _backupTimer?.Dispose();
        }
    }
}
