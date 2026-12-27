using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LuminaDesk.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LuminaDesk.Tests;

public class NotificationWatcherTests
{
    private static string CreateMockWpnDb()
    {
        var dir = Path.Combine(Path.GetTempPath(), "luminadesk-wpn-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var dbPath = Path.Combine(dir, "wpndatabase.db");

        using var conn = new SqliteConnection($"Data Source={dbPath};Pooling=False");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE NotificationHandler (RecordId INTEGER PRIMARY KEY, PrimaryId TEXT, HandlerType TEXT);
            CREATE TABLE HandlerAssets (HandlerId INTEGER, AssetKey TEXT, AssetValue TEXT);
            CREATE TABLE Notification ([Order] INTEGER PRIMARY KEY, HandlerId INTEGER, Type TEXT, ArrivalTime INTEGER, Payload BLOB);

            INSERT INTO NotificationHandler VALUES (1, 'Windows.Defender', 'app:system');
            INSERT INTO NotificationHandler VALUES (2, 'com.squirrel.Discord.Discord', 'app:desktop');
            INSERT INTO HandlerAssets VALUES (2, 'DisplayName', 'Discord');
            INSERT INTO Notification VALUES (10, 2, 'toast', 134000000000000000, X'3C746F6173743E3C76697375616C3E3C62696E64696E673E3C746578743E4F6C643C2F746578743E3C2F62696E64696E673E3C2F76697375616C3E3C2F746F6173743E');
            """;
        cmd.ExecuteNonQuery();
        return dbPath;
    }

    [Fact]
    public void Watcher_SeedsOldToastsWithoutReplay_EmitsNewToasts_AndFiltersSystemHandlers()
    {
        var dbPath = CreateMockWpnDb();
        var dir = Path.GetDirectoryName(dbPath)!;
        try
        {
            using var watcher = new NotificationWatcherService(dbPath);
            var received = new List<RawToastNotification>();
            watcher.ToastReceived += t => received.Add(t);
            watcher.Start();

            // Startup seed must NOT replay old notifications
            Assert.Empty(received);

            // DiscoverApps excludes app:system
            var apps = watcher.DiscoverApps();
            Assert.Single(apps);
            Assert.Equal("com.squirrel.Discord.Discord", apps[0].AppUmid);
            Assert.Equal("Discord", apps[0].DisplayName);

            // Insert a fresh toast row
            using (var conn = new SqliteConnection($"Data Source={dbPath};Pooling=False"))
            {
                conn.Open();
                using var ins = conn.CreateCommand();
                ins.CommandText = "INSERT INTO Notification VALUES (11, 2, 'toast', 134000000100000000, $payload)";
                ins.Parameters.AddWithValue("$payload", Encoding.UTF8.GetBytes("<toast><visual><binding><text>#general</text><text>Build green</text></binding></visual></toast>"));
                ins.ExecuteNonQuery();
            }

            watcher.PollNewToasts();
            Assert.Single(received);
            Assert.Equal(11, received[0].Id);
            Assert.Equal("Discord", received[0].AppName);
            Assert.Equal(new[] { "#general", "Build green" }, received[0].Lines);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async System.Threading.Tasks.Task Watcher_RetriesGracefullyWhenDatabaseIsTemporarilyLocked()
    {
        var dbPath = CreateMockWpnDb();
        var dir = Path.GetDirectoryName(dbPath)!;
        try
        {
            using var watcher = new NotificationWatcherService(dbPath);
            watcher.Start();

            // Hold a real EXCLUSIVE write lock briefly so ReadOnly readers receive SQLITE_BUSY and retry cleanly
            using var locker = new SqliteConnection($"Data Source={dbPath};Pooling=False");
            locker.Open();
            using (var beginCmd = locker.CreateCommand())
            {
                beginCmd.CommandText = "BEGIN EXCLUSIVE";
                beginCmd.ExecuteNonQuery();
            }
            using (var cmd = locker.CreateCommand())
            {
                cmd.CommandText = "INSERT INTO Notification VALUES (12, 2, 'toast', 134000000200000000, $p)";
                cmd.Parameters.AddWithValue("$p", Encoding.UTF8.GetBytes("<toast><visual><binding><text>Locked</text></binding></visual></toast>"));
                cmd.ExecuteNonQuery();
            }

            var received = new List<RawToastNotification>();
            watcher.ToastReceived += t => received.Add(t);

            var commitTask = System.Threading.Tasks.Task.Run(async () =>
            {
                await System.Threading.Tasks.Task.Delay(80);
                using var commitCmd = locker.CreateCommand();
                commitCmd.CommandText = "COMMIT";
                commitCmd.ExecuteNonQuery();
            });

            watcher.PollNewToasts();
            await commitTask;
            Assert.Single(received);
            Assert.Equal(12, received[0].Id);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Watcher_ReadsWalModeDatabaseAndIgnoresIndirectResourceDisplayNames()
    {
        var dbPath = CreateMockWpnDb();
        var dir = Path.GetDirectoryName(dbPath)!;
        try
        {
            using (var conn = new SqliteConnection($"Data Source={dbPath};Pooling=False"))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    PRAGMA journal_mode=WAL;
                    INSERT INTO NotificationHandler VALUES (3, 'OpenAI.Codex_2p2nqsd0c76g0!App', 'app:immersive');
                    INSERT INTO HandlerAssets VALUES (3, 'DisplayName', 'ms-resource://OpenAI/AppName');
                    """;
                cmd.ExecuteNonQuery();
            }

            using var watcher = new NotificationWatcherService(dbPath);
            watcher.Start();
            var apps = watcher.DiscoverApps();
            var codex = Assert.Single(apps, a => a.AppUmid == "OpenAI.Codex_2p2nqsd0c76g0!App");
            Assert.False(codex.DisplayName.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase));
            Assert.Equal("Codex", codex.DisplayName);

            using (var conn = new SqliteConnection($"Data Source={dbPath};Pooling=False"))
            {
                conn.Open();
                using var ins = conn.CreateCommand();
                ins.CommandText = "INSERT INTO Notification VALUES (20, 3, 'toast', 134000000300000000, $p)";
                ins.Parameters.AddWithValue("$p", Encoding.UTF8.GetBytes("<toast><visual><binding><text>WAL OK</text></binding></visual></toast>"));
                ins.ExecuteNonQuery();
            }

            var received = new List<RawToastNotification>();
            watcher.ToastReceived += t => received.Add(t);
            watcher.PollNewToasts();
            Assert.Single(received);
            Assert.Equal("WAL OK", received[0].Lines[0]);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
