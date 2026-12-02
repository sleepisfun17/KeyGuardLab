using System.Diagnostics;
using KeyGuard.App.Persistence;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Telemetry;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KeyGuard.Tests;

public sealed class TelemetryStoreTests : IDisposable
{
    private static readonly PhysicalKey S = new(0x1F);
    private static readonly PhysicalKey E = new(0x12);
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("KeyGuard-Tests-");

    [Fact]
    public void IntervalCountsSurviveReopenAndBatchRetryByKeyAndProfile()
    {
        var store = new TelemetryStore(_directory.FullName);
        store.Initialize();
        var first = new TelemetryBatch("first", "typing", DateTimeOffset.UnixEpoch,
            [new(S, 2, 1), new(E, 1, 0)],
            [Interval(S, 8), Interval(S, 8, blocked: true), Interval(E, 40)]);
        store.Append(first);
        store.Append(first);
        store.Append(new TelemetryBatch("other-profile", "gaming", DateTimeOffset.UnixEpoch,
            [new(S, 1, 0)], [Interval(S, 25)]));

        var reopened = new TelemetryStore(_directory.FullName);
        reopened.Initialize();
        reopened.Append(new TelemetryBatch("new-session", "typing", DateTimeOffset.UnixEpoch.AddDays(1),
            [new(S, 2, 0)], [Interval(S, 8), Interval(S, 120)]));

        long[] typing = reopened.ReadIntervalCounts("typing", S);
        Assert.Equal(3, typing[8]);
        Assert.Equal(1, typing[120]);
        Assert.Equal(4, typing.Sum());
        Assert.Equal(1, reopened.ReadIntervalCounts("typing", E)[40]);
        Assert.Equal(1, reopened.ReadIntervalCounts("gaming", S)[25]);
        Assert.Equal(0, reopened.ReadIntervalCounts("gaming", E).Sum());
        Assert.Equal(new KeyTotals(4, 1), reopened.ReadTotals("typing", since: null)[S]);
    }

    [Fact]
    public void LegacyBlockedGapsAreImportedOnceAndCombineWithNewPassedSamples()
    {
        using (SqliteConnection db = CreateConnection())
        {
            db.Open();
            using SqliteCommand command = db.CreateCommand();
            command.CommandText = """
                CREATE TABLE chatter_event (
                    event_id INTEGER PRIMARY KEY,
                    profile_id TEXT NOT NULL,
                    key_id INTEGER NOT NULL,
                    recorded_utc_ms INTEGER NOT NULL,
                    gap_us INTEGER NOT NULL
                );
                INSERT INTO chatter_event (profile_id, key_id, recorded_utc_ms, gap_us)
                VALUES ('typing', $key, 0, 19500), ('typing', $key, 1, 20499);
                """;
            command.Parameters.AddWithValue("$key", KeyAddress.Encode(S));
            command.ExecuteNonQuery();
        }

        var store = new TelemetryStore(_directory.FullName);
        store.Initialize();
        Assert.Equal(2, store.ReadIntervalCounts("typing", S)[20]);
        store.Append(new TelemetryBatch("after-migration", "typing", DateTimeOffset.UnixEpoch,
            [new(S, 2, 1)], [Interval(S, 20), Interval(S, 20, blocked: true)]));
        store.Initialize();

        long[] samples = store.ReadIntervalCounts("typing", S);
        Assert.Equal(4, samples[20]);
        Assert.Equal(4, samples.Sum());
        using SqliteConnection dbAfterMigration = CreateConnection();
        dbAfterMigration.Open();
        using SqliteCommand count = dbAfterMigration.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM chatter_event";
        Assert.Equal(3L, (long)count.ExecuteScalar()!);
    }

    private static KeyInterval Interval(PhysicalKey key, int ms, bool blocked = false) =>
        new(key, Stopwatch.Frequency * ms / 1000, blocked);

    private SqliteConnection CreateConnection() => new(new SqliteConnectionStringBuilder
    {
        DataSource = Path.Combine(_directory.FullName, "health.db"),
        DefaultTimeout = 3
    }.ToString());

    public void Dispose()
    {
        using SqliteConnection db = CreateConnection();
        SqliteConnection.ClearPool(db);
        _directory.Delete(recursive: true);
    }
}
