using System.Diagnostics;
using KeyGuard.App.Persistence;
using KeyGuard.App.ViewModels;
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
    public void SuggestionsUseAllSavedShortIntervalsEvenBeforeAnyPressIsBlocked()
    {
        var store = new TelemetryStore(_directory.FullName);
        store.Initialize();
        store.Append(new TelemetryBatch("earlier", "typing", DateTimeOffset.UnixEpoch,
            [new(S, 9, 0), new(E, 4, 0)],
            [.. Enumerable.Repeat(Interval(S, 9), 9), .. Enumerable.Repeat(Interval(E, 10), 4)]));
        store.Append(new TelemetryBatch("newer", "typing", DateTimeOffset.UnixEpoch.AddDays(1),
            [new(S, 1, 0), new(E, 1, 0)], [Interval(S, 35), Interval(E, 11)]));
        store.Append(new TelemetryBatch("gaming", "gaming", DateTimeOffset.UnixEpoch,
            [new(E, 5, 0)], Enumerable.Repeat(Interval(E, 8), 5).ToArray()));

        KeyValuePair<PhysicalKey, DebounceSuggestion> typing = Assert.Single(store.ReadChatterAnalysis("typing").Suggestions);
        Assert.Equal(S, typing.Key);
        Assert.Equal(new DebounceSuggestion(9, 9), typing.Value);
        Assert.Equal(13, typing.Value.IncreaseFrom(0));
        Assert.Equal(13, typing.Value.IncreaseFrom(12));
        Assert.Null(typing.Value.IncreaseFrom(13));
        Assert.Null(typing.Value.IncreaseFrom(40));

        KeyValuePair<PhysicalKey, DebounceSuggestion> gaming = Assert.Single(store.ReadChatterAnalysis("gaming").Suggestions);
        Assert.Equal(E, gaming.Key);
        Assert.Equal(new DebounceSuggestion(8, 5), gaming.Value);
    }

    [Fact]
    public void ResetOnlyChangesTheSelectedKeysSuggestionBaselineAndKeepsHistory()
    {
        var store = new TelemetryStore(_directory.FullName);
        store.Initialize();
        store.Append(new TelemetryBatch("old-typing", "typing", DateTimeOffset.UnixEpoch,
            [new(S, 5, 1), new(E, 5, 0)],
            [Interval(S, 9, blocked: true), .. Enumerable.Repeat(Interval(S, 9), 4), .. Enumerable.Repeat(Interval(E, 8), 5)]));
        store.Append(new TelemetryBatch("old-gaming", "gaming", DateTimeOffset.UnixEpoch,
            [new(S, 5, 0)], Enumerable.Repeat(Interval(S, 7), 5).ToArray()));
        Assert.Equal(new DebounceSuggestion(9, 5), store.ReadChatterAnalysis("typing").Suggestions[S]);

        store.ResetSuggestion("typing", S);

        var reopened = new TelemetryStore(_directory.FullName);
        reopened.Initialize();
        Assert.False(reopened.ReadChatterAnalysis("typing").Suggestions.ContainsKey(S));
        Assert.Equal(new KeyTotals(5, 1), reopened.ReadTotals("typing", since: null)[S]);
        Assert.Equal(5, reopened.ReadIntervalCounts("typing", S)[9]);
        Assert.Equal(new DebounceSuggestion(8, 5), reopened.ReadChatterAnalysis("typing").Suggestions[E]);
        Assert.Equal(new DebounceSuggestion(7, 5), reopened.ReadChatterAnalysis("gaming").Suggestions[S]);

        reopened.Append(new TelemetryBatch("fresh-four", "typing", DateTimeOffset.UnixEpoch.AddSeconds(1),
            [new(S, 4, 0)], Enumerable.Repeat(Interval(S, 6), 4).ToArray()));
        Assert.False(reopened.ReadChatterAnalysis("typing").Suggestions.ContainsKey(S));
        reopened.Append(new TelemetryBatch("fresh-fifth", "typing", DateTimeOffset.UnixEpoch.AddSeconds(2),
            [new(S, 1, 0)], [Interval(S, 6)]));
        Assert.Equal(new DebounceSuggestion(6, 5), reopened.ReadChatterAnalysis("typing").Suggestions[S]);
        Assert.Equal(10, reopened.ReadIntervalCounts("typing", S).Sum());

        reopened.ResetSuggestion("typing", S);
        Assert.False(reopened.ReadChatterAnalysis("typing").Suggestions.ContainsKey(S));
        Assert.Equal(10, reopened.ReadIntervalCounts("typing", S).Sum());
    }

    [Fact]
    public void PassedChatterIsReportedUntilTheKeyIsReset()
    {
        var store = new TelemetryStore(_directory.FullName);
        store.Initialize();
        store.Append(new TelemetryBatch("first", "typing", DateTimeOffset.UnixEpoch,
            [new(S, 4000, 2), new(E, 6000, 0)],
            [.. Enumerable.Repeat(Interval(S, 3, blocked: true), 2), .. Enumerable.Repeat(Interval(S, 3), 4),
                .. Enumerable.Repeat(Interval(E, 3), 5)]));
        // The first read loads the totals; the next batch must be added to them exactly once.
        Assert.Equal(0, store.ReadChatterAnalysis("typing").Suspected(S, 0));
        store.Append(new TelemetryBatch("second", "typing", DateTimeOffset.UnixEpoch, [new(S, 1000, 0)], [Interval(S, 3)]));

        ChatterAnalysis analysis = store.ReadChatterAnalysis("typing");
        Assert.Equal(5, analysis.Suspected(S, 0));
        Assert.Equal(5, analysis.Suspected(S, 3));
        Assert.Equal(0, analysis.Suspected(S, 4));
        Assert.Equal(0, analysis.Suspected(E, 0));

        store.ResetSuggestion("typing", S);
        Assert.Equal(0, store.ReadChatterAnalysis("typing").Suspected(S, 0));
        // Presses from before the reset no longer dilute the rate.
        store.Append(new TelemetryBatch("third", "typing", DateTimeOffset.UnixEpoch,
            [new(S, 5000, 0)], Enumerable.Repeat(Interval(S, 3), 5).ToArray()));
        Assert.Equal(5, store.ReadChatterAnalysis("typing").Suspected(S, 0));
    }

    [Fact]
    public void ResetsFromEarlierVersionsRestartSuggestionsButKeepPassedChatterVisible()
    {
        var store = new TelemetryStore(_directory.FullName);
        store.Initialize();
        store.Append(new TelemetryBatch("first", "typing", DateTimeOffset.UnixEpoch,
            [new(S, 100, 0)], Enumerable.Repeat(Interval(S, 3), 8).ToArray()));
        store.ResetSuggestion("typing", S);
        using (SqliteConnection db = CreateConnection())
        {
            db.Open();
            using SqliteCommand command = db.CreateCommand();
            command.CommandText = "DELETE FROM key_reset_totals";
            command.ExecuteNonQuery();
        }

        ChatterAnalysis analysis = store.ReadChatterAnalysis("typing");
        Assert.Empty(analysis.Suggestions);
        Assert.Equal(8, analysis.Suspected(S, 0));
    }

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
    public void LegacyRightShiftHistoryMergesOnceAndKeepsSuggestionBaseline()
    {
        var rightShift = new PhysicalKey(0x36);
        var extendedRightShift = new PhysicalKey(0x36, IsExtended: true);
        var leftShift = new PhysicalKey(0x2A);
        var store = new TelemetryStore(_directory.FullName);
        store.Initialize();
        store.Append(new TelemetryBatch("before-reset", "typing", DateTimeOffset.UnixEpoch,
            [new(rightShift, 3, 1), new(extendedRightShift, 4, 1), new(leftShift, 10, 0)],
            [Interval(rightShift, 8, blocked: true), Interval(rightShift, 8),
                Interval(extendedRightShift, 8, blocked: true), Interval(extendedRightShift, 8)]));
        store.ResetSuggestion("typing", rightShift);
        store.ResetSuggestion("typing", extendedRightShift);
        store.Append(new TelemetryBatch("after-reset", "typing", DateTimeOffset.UnixEpoch,
            [new(extendedRightShift, 5, 0)], Enumerable.Repeat(Interval(extendedRightShift, 8), 5).ToArray()));

        using SqliteConnection db = CreateConnection();
        db.Open();
        using SqliteCommand query = db.CreateCommand();
        query.CommandText = """
            INSERT INTO chatter_event (profile_id, key_id, recorded_utc_ms, gap_us)
            VALUES ('typing', $right, 0, 20000), ('typing', $extended, 0, 20000);
            PRAGMA user_version = 1;
            """;
        query.Parameters.AddWithValue("$right", KeyAddress.Encode(rightShift));
        query.Parameters.AddWithValue("$extended", KeyAddress.Encode(extendedRightShift));
        query.ExecuteNonQuery();

        store.Initialize();
        store.Initialize();

        var totals = store.ReadTotals("typing", since: null);
        Assert.Equal(new KeyTotals(12, 2), totals[rightShift]);
        Assert.Equal(new KeyTotals(10, 0), totals[leftShift]);
        Assert.False(totals.ContainsKey(extendedRightShift));
        Assert.Equal(9, store.ReadIntervalCounts("typing", rightShift)[8]);
        Assert.Equal(new DebounceSuggestion(8, 5), store.ReadChatterAnalysis("typing").Suggestions[rightShift]);
        query.CommandText = "SELECT key_id FROM chatter_event ORDER BY event_id";
        using SqliteDataReader changes = query.ExecuteReader();
        Assert.True(changes.Read());
        Assert.Equal(0x36, changes.GetInt32(0));
        Assert.True(changes.Read());
        Assert.Equal(0x36, changes.GetInt32(0));
        Assert.False(changes.Read());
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
        Assert.Equal(2L, (long)count.ExecuteScalar()!);
    }

    [Fact]
    public void DeletingProfileHistoryRemovesOnlyThatProfilesRows()
    {
        var store = new TelemetryStore(_directory.FullName);
        store.Initialize();
        foreach (string profile in new[] { "typing", "gaming" })
        {
            store.Append(new TelemetryBatch($"{profile}-batch", profile, DateTimeOffset.UnixEpoch,
                [new(S, 5, 1)], Enumerable.Repeat(Interval(S, 20), 5).ToArray()));
            store.ResetSuggestion(profile, S);
        }
        using SqliteConnection db = CreateConnection();
        db.Open();
        using SqliteCommand command = db.CreateCommand();
        command.CommandText = """
            INSERT INTO chatter_event (profile_id, key_id, recorded_utc_ms, gap_us)
            VALUES ('typing', 31, 0, 20000), ('gaming', 31, 0, 20000)
            """;
        command.ExecuteNonQuery();

        store.DeleteProfileHistory("typing");

        foreach (string table in new[] { "key_activity", "key_interval_count", "key_suggestion_baseline", "key_reset_totals", "chatter_event", "passed_repeat" })
        {
            command.CommandText = $"SELECT group_concat(DISTINCT profile_id) FROM {table}";
            Assert.Equal("gaming", command.ExecuteScalar());
        }
        Assert.Equal(new KeyTotals(5, 1), store.ReadTotals("gaming", since: null)[S]);
    }

    [Fact]
    public void DeletingKeyHistoryRemovesOnlyThatKeyInThatProfile()
    {
        var otherKey = new PhysicalKey(0x1E);
        var store = new TelemetryStore(_directory.FullName);
        store.Initialize();
        store.Append(new TelemetryBatch("t1", "typing", DateTimeOffset.UnixEpoch,
            [new(S, 10, 2), new(otherKey, 8, 1)],
            [Interval(S, 10), Interval(otherKey, 12)]));
        store.Append(new TelemetryBatch("g1", "gaming", DateTimeOffset.UnixEpoch,
            [new(S, 6, 1)], [Interval(S, 8)]));
        store.ResetSuggestion("typing", S);

        store.DeleteKeyHistory("typing", S);

        Dictionary<PhysicalKey, KeyTotals> typingTotals = store.ReadTotals("typing", since: null);
        Assert.False(typingTotals.ContainsKey(S));
        Assert.Equal(new KeyTotals(8, 1), typingTotals[otherKey]);
        Assert.Equal(0, store.ReadIntervalCounts("typing", S).Sum());
        Assert.Equal(1, store.ReadIntervalCounts("typing", otherKey).Sum());
        Assert.False(store.ReadPassedRepeats("typing", DateTimeOffset.UnixEpoch).ContainsKey(S));
        Assert.True(store.ReadPassedRepeats("typing", DateTimeOffset.UnixEpoch).ContainsKey(otherKey));
        Assert.Equal(new KeyTotals(6, 1), store.ReadTotals("gaming", since: null)[S]);
    }

    [Fact]
    public void PassedRepeatsAreSavedByDateWithoutBlockedOrSlowOnes()
    {
        var store = new TelemetryStore(_directory.FullName);
        store.Initialize();
        var first = new TelemetryBatch("first", "typing", DateTimeOffset.UnixEpoch, [new(S, 4, 1)],
            [Interval(S, 16), Interval(S, 8, blocked: true), Interval(S, 90)]);
        store.Append(first);
        store.Append(first);
        store.Append(new TelemetryBatch("second", "typing", DateTimeOffset.UnixEpoch.AddDays(1), [new(S, 2, 0)],
            [Interval(S, 16), Interval(S, 18)]));

        long[] all = store.ReadPassedRepeats("typing", DateTimeOffset.UnixEpoch)[S];
        Assert.Equal((2, 1, 3), (all[16], all[18], all.Sum()));
        long[] recent = store.ReadPassedRepeats("typing", DateTimeOffset.UnixEpoch.AddDays(1))[S];
        Assert.Equal((1, 1, 2), (recent[16], recent[18], recent.Sum()));
        Assert.Empty(store.ReadPassedRepeats("gaming", DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void OldBatchMarkersArePrunedOnOpenAndWhileAppending()
    {
        var store = new TelemetryStore(_directory.FullName);
        store.Initialize();
        store.Append(Empty("old", DateTimeOffset.UtcNow.AddDays(-2)));
        store.Append(Empty("recent", DateTimeOffset.UtcNow));
        Assert.Equal(2L, CountMarkers());

        store.Initialize();
        Assert.Equal(1L, CountMarkers());

        store.Append(Empty("old-again", DateTimeOffset.UtcNow.AddDays(-2)));
        for (int i = 0; i < TelemetryStore.PruneEveryAppends; i++)
        {
            store.Append(Empty($"new-{i}", DateTimeOffset.UtcNow));
        }

        Assert.Equal(1L + TelemetryStore.PruneEveryAppends, CountMarkers());

        static TelemetryBatch Empty(string id, DateTimeOffset at) => new(id, "typing", at, [], []);
    }

    private long CountMarkers()
    {
        using SqliteConnection db = CreateConnection();
        db.Open();
        using SqliteCommand count = db.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM ingest_batch";
        return (long)count.ExecuteScalar()!;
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
