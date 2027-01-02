using System.Diagnostics;
using System.IO;
using KeyGuard.App.Models;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Telemetry;
using Microsoft.Data.Sqlite;

namespace KeyGuard.App.Persistence;

internal readonly record struct KeyTotals(long Presses, long Blocked);

internal sealed record TelemetryBatch(
    string Id,
    string ProfileId,
    DateTimeOffset ObservedAt,
    IReadOnlyList<KeyPressCounts> Counts,
    IReadOnlyList<KeyInterval> Intervals);

internal sealed partial class TelemetryStore(string directory)
{
    internal const int PruneEveryAppends = 500;
    private int _appendsSincePrune;
    // All-time totals per profile. Summing the whole history on every Auto-Detect refresh gets slow.
    private readonly object _totalsGate = new();
    private readonly Dictionary<string, Dictionary<PhysicalKey, KeyTotals>> _allTimeTotals = [];
    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = Path.Combine(directory, "health.db"),
        DefaultTimeout = 3
    }.ToString();

    public void Initialize()
    {
        Directory.CreateDirectory(directory);
        using SqliteConnection db = Open();
        using SqliteCommand command = db.CreateCommand();
        command.CommandText = "PRAGMA journal_mode = WAL";
        command.ExecuteNonQuery();

        using SqliteTransaction transaction = db.BeginTransaction();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS key_activity (
                profile_id TEXT NOT NULL,
                key_id INTEGER NOT NULL,
                minute_utc INTEGER NOT NULL,
                presses INTEGER NOT NULL CHECK (presses >= 0),
                blocked INTEGER NOT NULL CHECK (blocked BETWEEN 0 AND presses),
                PRIMARY KEY (profile_id, minute_utc, key_id)
            ) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS chatter_event (
                event_id INTEGER PRIMARY KEY,
                profile_id TEXT NOT NULL,
                key_id INTEGER NOT NULL,
                recorded_utc_ms INTEGER NOT NULL,
                gap_us INTEGER NOT NULL CHECK (gap_us >= 0)
            );
            CREATE INDEX IF NOT EXISTS chatter_event_time ON chatter_event(recorded_utc_ms);
            CREATE TABLE IF NOT EXISTS ingest_batch (
                batch_id TEXT PRIMARY KEY,
                recorded_utc_ms INTEGER NOT NULL
            ) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS key_suggestion_baseline (
                profile_id TEXT NOT NULL,
                key_id INTEGER NOT NULL,
                gap_ms INTEGER NOT NULL,
                samples INTEGER NOT NULL,
                PRIMARY KEY (profile_id, key_id, gap_ms)
            ) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS key_reset_totals (
                profile_id TEXT NOT NULL,
                key_id INTEGER NOT NULL,
                presses INTEGER NOT NULL,
                blocked INTEGER NOT NULL,
                PRIMARY KEY (profile_id, key_id)
            ) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS passed_repeat (
                profile_id TEXT NOT NULL,
                minute_utc INTEGER NOT NULL,
                key_id INTEGER NOT NULL,
                gap_ms INTEGER NOT NULL,
                samples INTEGER NOT NULL,
                PRIMARY KEY (profile_id, minute_utc, key_id, gap_ms)
            ) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS key_reset_time (
                profile_id TEXT NOT NULL,
                key_id INTEGER NOT NULL,
                reset_utc_ms INTEGER NOT NULL,
                PRIMARY KEY (profile_id, key_id)
            ) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS switch_change (
                change_id INTEGER PRIMARY KEY AUTOINCREMENT,
                changed_minute INTEGER NOT NULL,
                recorded_utc_ms INTEGER NOT NULL,
                key_id INTEGER NOT NULL,
                other_key_id INTEGER
            );
            CREATE TABLE IF NOT EXISTS switch_interval_baseline (
                change_id INTEGER NOT NULL,
                profile_id TEXT NOT NULL,
                key_id INTEGER NOT NULL,
                gap_ms INTEGER NOT NULL,
                samples INTEGER NOT NULL,
                PRIMARY KEY (change_id, profile_id, key_id, gap_ms)
            ) WITHOUT ROWID;
            """;
        command.ExecuteNonQuery();

        command.CommandText = "PRAGMA user_version";
        long version = (long)command.ExecuteScalar()!;
        if (version == 0)
        {
            // Earlier builds saved the exact timing of blocked presses only.
            command.CommandText = """
                CREATE TABLE key_interval_count (
                    profile_id TEXT NOT NULL,
                    key_id INTEGER NOT NULL,
                    gap_ms INTEGER NOT NULL CHECK (gap_ms >= 0),
                    samples INTEGER NOT NULL CHECK (samples > 0),
                    PRIMARY KEY (profile_id, key_id, gap_ms)
                ) WITHOUT ROWID;
                INSERT INTO key_interval_count
                SELECT profile_id, key_id, MIN($max, (gap_us + 500) / 1000) AS gap_ms, COUNT(*)
                FROM chatter_event
                GROUP BY profile_id, key_id, gap_ms;
                """;
            command.Parameters.AddWithValue("$max", ChatterFilterEngine.MaximumThresholdMilliseconds);
            command.ExecuteNonQuery();
        }

        if (version < 2)
        {
            // Fold the old extended Right Shift identity into the physical key.
            command.Parameters.Clear();
            command.CommandText = """
                INSERT INTO key_activity (profile_id, key_id, minute_utc, presses, blocked)
                SELECT profile_id, $rightShift, minute_utc, presses, blocked
                FROM key_activity WHERE key_id = $extendedRightShift
                ON CONFLICT (profile_id, minute_utc, key_id) DO UPDATE SET
                    presses = key_activity.presses + excluded.presses,
                    blocked = key_activity.blocked + excluded.blocked;
                DELETE FROM key_activity WHERE key_id = $extendedRightShift;

                INSERT INTO key_interval_count (profile_id, key_id, gap_ms, samples)
                SELECT profile_id, $rightShift, gap_ms, samples
                FROM key_interval_count WHERE key_id = $extendedRightShift
                ON CONFLICT (profile_id, key_id, gap_ms) DO UPDATE SET
                    samples = key_interval_count.samples + excluded.samples;
                DELETE FROM key_interval_count WHERE key_id = $extendedRightShift;

                INSERT INTO key_suggestion_baseline (profile_id, key_id, gap_ms, samples)
                SELECT profile_id, $rightShift, gap_ms, samples
                FROM key_suggestion_baseline WHERE key_id = $extendedRightShift
                ON CONFLICT (profile_id, key_id, gap_ms) DO UPDATE SET
                    samples = key_suggestion_baseline.samples + excluded.samples;
                DELETE FROM key_suggestion_baseline WHERE key_id = $extendedRightShift;

                UPDATE chatter_event SET key_id = $rightShift WHERE key_id = $extendedRightShift;
                PRAGMA user_version = 2;
                """;
            command.Parameters.AddWithValue("$rightShift", 0x36);
            command.Parameters.AddWithValue("$extendedRightShift", 0x136);
            command.ExecuteNonQuery();
        }

        PruneBatchMarkers(db, transaction);
        transaction.Commit();
        lock (_totalsGate)
        {
            _allTimeTotals.Clear();
            _earlierTotals.Clear();
        }
    }

    public void Append(TelemetryBatch batch)
    {
        using SqliteConnection db = Open();
        using SqliteTransaction transaction = db.BeginTransaction();
        if (++_appendsSincePrune >= PruneEveryAppends)
        {
            PruneBatchMarkers(db, transaction);
            _appendsSincePrune = 0;
        }

        long observed = batch.ObservedAt.ToUnixTimeMilliseconds();
        using (SqliteCommand marker = db.CreateCommand())
        {
            marker.Transaction = transaction;
            marker.CommandText = "INSERT OR IGNORE INTO ingest_batch VALUES ($batch, $time)";
            marker.Parameters.AddWithValue("$batch", batch.Id);
            marker.Parameters.AddWithValue("$time", observed);
            if (marker.ExecuteNonQuery() == 0)
            {
                return;
            }
        }

        using (SqliteCommand counts = db.CreateCommand())
        {
            counts.Transaction = transaction;
            counts.CommandText = """
                INSERT INTO key_activity VALUES ($profile, $key, $minute, $presses, $blocked)
                ON CONFLICT (profile_id, minute_utc, key_id) DO UPDATE SET
                    presses = presses + excluded.presses, blocked = blocked + excluded.blocked
                """;
            counts.Parameters.AddWithValue("$profile", batch.ProfileId);
            counts.Parameters.AddWithValue("$minute", observed / 60_000);
            SqliteParameter key = counts.Parameters.Add("$key", SqliteType.Integer);
            SqliteParameter presses = counts.Parameters.Add("$presses", SqliteType.Integer);
            SqliteParameter blocked = counts.Parameters.Add("$blocked", SqliteType.Integer);
            foreach (KeyPressCounts count in batch.Counts)
            {
                key.Value = KeyAddress.Encode(count.Key);
                presses.Value = (long)count.Presses;
                blocked.Value = (long)count.Blocked;
                counts.ExecuteNonQuery();
            }
        }

        if (batch.Intervals.Count > 0)
        {
            var intervalCounts = new Dictionary<(int KeyId, long GapMs), long>();
            var passedCounts = new Dictionary<(int KeyId, long GapMs), long>();
            foreach (KeyInterval interval in batch.Intervals)
            {
                var bucket = (KeyAddress.Encode(interval.Key), (long)GapBucket(interval.GapTicks));
                intervalCounts[bucket] = intervalCounts.GetValueOrDefault(bucket) + 1;
                if (!interval.Blocked && bucket.Item2 <= ChatterAnalysis.MaximumGapMs)
                {
                    passedCounts[bucket] = passedCounts.GetValueOrDefault(bucket) + 1;
                }
            }

            using SqliteCommand histogram = db.CreateCommand();
            histogram.Transaction = transaction;
            histogram.CommandText = """
                INSERT INTO key_interval_count VALUES ($profile, $key, $gap, $samples)
                ON CONFLICT (profile_id, key_id, gap_ms) DO UPDATE SET samples = samples + excluded.samples
                """;
            histogram.Parameters.AddWithValue("$profile", batch.ProfileId);
            SqliteParameter histogramKey = histogram.Parameters.Add("$key", SqliteType.Integer);
            SqliteParameter histogramGap = histogram.Parameters.Add("$gap", SqliteType.Integer);
            SqliteParameter samples = histogram.Parameters.Add("$samples", SqliteType.Integer);
            foreach (var (bucket, count) in intervalCounts)
            {
                histogramKey.Value = bucket.KeyId;
                histogramGap.Value = bucket.GapMs;
                samples.Value = count;
                histogram.ExecuteNonQuery();
            }

            histogram.CommandText = """
                INSERT INTO passed_repeat VALUES ($profile, $minute, $key, $gap, $samples)
                ON CONFLICT (profile_id, minute_utc, key_id, gap_ms) DO UPDATE SET samples = samples + excluded.samples
                """;
            histogram.Parameters.AddWithValue("$minute", observed / 60_000);
            foreach (var (bucket, count) in passedCounts)
            {
                histogramKey.Value = bucket.KeyId;
                histogramGap.Value = bucket.GapMs;
                samples.Value = count;
                histogram.ExecuteNonQuery();
            }
        }

        // Commit inside the gate, so a first read of the totals cannot count this batch twice.
        lock (_totalsGate)
        {
            transaction.Commit();
            if (_allTimeTotals.TryGetValue(batch.ProfileId, out var totals))
            {
                foreach (KeyPressCounts count in batch.Counts)
                {
                    KeyTotals total = totals.GetValueOrDefault(count.Key);
                    totals[count.Key] = new KeyTotals(total.Presses + count.Presses, total.Blocked + count.Blocked);
                }
            }
        }
    }

    private Dictionary<PhysicalKey, KeyTotals> ReadAllTimeTotals(string profileId)
    {
        lock (_totalsGate)
        {
            if (!_allTimeTotals.TryGetValue(profileId, out var totals))
            {
                totals = ReadTotals(profileId, since: null, TotalsPart.All);
                _allTimeTotals.Add(profileId, totals);
            }

            return new Dictionary<PhysicalKey, KeyTotals>(totals);
        }
    }

    /// <summary>Counts per key for the switch that is in it now.</summary>
    public Dictionary<PhysicalKey, KeyTotals> ReadTotals(string profileId, DateTimeOffset? since) =>
        ReadTotals(profileId, since, TotalsPart.CurrentSwitch);

    private Dictionary<PhysicalKey, KeyTotals> ReadTotals(string profileId, DateTimeOffset? since, TotalsPart part)
    {
        using SqliteConnection db = Open();
        using SqliteCommand query = db.CreateCommand();
        string filter = part switch
        {
            TotalsPart.CurrentSwitch => "AND (start_minute IS NULL OR minute_utc >= start_minute)",
            TotalsPart.EarlierSwitches => "AND minute_utc < start_minute",
            _ => ""
        };
        query.CommandText = $"""
            SELECT key_id, SUM(presses), SUM(blocked) FROM key_activity
            LEFT JOIN ({CurrentSwitchStarts}) USING (key_id)
            WHERE profile_id = $profile AND minute_utc >= $since {filter} GROUP BY key_id
            """;
        query.Parameters.AddWithValue("$profile", profileId);
        query.Parameters.AddWithValue("$since", since?.ToUnixTimeSeconds() / 60 ?? long.MinValue);
        using SqliteDataReader records = query.ExecuteReader();
        var totals = new Dictionary<PhysicalKey, KeyTotals>();
        while (records.Read())
        {
            totals.Add(KeyAddress.Decode(records.GetInt32(0)), new KeyTotals(records.GetInt64(1), records.GetInt64(2)));
        }

        return totals;
    }

    public long[] ReadIntervalCounts(string profileId, PhysicalKey key)
    {
        using SqliteConnection db = Open();
        using SqliteCommand query = db.CreateCommand();
        query.CommandText = $"""
            SELECT counts.gap_ms, counts.samples - COALESCE(before.samples, 0) FROM key_interval_count AS counts
            LEFT JOIN switch_interval_baseline AS before
                ON before.change_id = ({LatestChangeOfKey}) AND before.profile_id = counts.profile_id
                AND before.key_id = counts.key_id AND before.gap_ms = counts.gap_ms
            WHERE counts.profile_id = $profile AND counts.key_id = $key
            """;
        query.Parameters.AddWithValue("$profile", profileId);
        query.Parameters.AddWithValue("$key", KeyAddress.Encode(key));
        using SqliteDataReader records = query.ExecuteReader();
        var samples = new long[ChatterFilterEngine.MaximumThresholdMilliseconds + 1];
        while (records.Read())
        {
            samples[records.GetInt32(0)] = Math.Max(0, records.GetInt64(1));
        }

        return samples;
    }

    /// <summary>Fast repeats that reached apps since a date, by key and gap. Earlier versions did not save the date.</summary>
    public Dictionary<PhysicalKey, long[]> ReadPassedRepeats(string profileId, DateTimeOffset since)
    {
        using SqliteConnection db = Open();
        using SqliteCommand query = db.CreateCommand();
        query.CommandText = $"""
            SELECT key_id, gap_ms, SUM(samples) FROM passed_repeat
            LEFT JOIN ({CurrentSwitchStarts}) USING (key_id)
            WHERE profile_id = $profile AND minute_utc >= $since
                AND (start_minute IS NULL OR minute_utc >= start_minute)
            GROUP BY key_id, gap_ms
            """;
        query.Parameters.AddWithValue("$profile", profileId);
        query.Parameters.AddWithValue("$since", since.ToUnixTimeSeconds() / 60);
        using SqliteDataReader records = query.ExecuteReader();
        var passed = new Dictionary<PhysicalKey, long[]>();
        while (records.Read())
        {
            PhysicalKey key = KeyAddress.Decode(records.GetInt32(0));
            if (!passed.TryGetValue(key, out long[]? gaps))
            {
                passed.Add(key, gaps = new long[ChatterAnalysis.MaximumGapMs + 1]);
            }

            gaps[records.GetInt32(1)] = records.GetInt64(2);
        }

        return passed;
    }

    public ChatterAnalysis ReadChatterAnalysis(string profileId)
    {
        Dictionary<PhysicalKey, KeyTotals> totals = ReadAllTimeTotals(profileId);
        using SqliteConnection db = Open();
        using SqliteCommand query = db.CreateCommand();
        query.CommandText = """
            SELECT counts.key_id, counts.gap_ms, counts.samples, COALESCE(baseline.samples, 0),
                reset.presses, reset.blocked
            FROM key_interval_count AS counts
            LEFT JOIN key_suggestion_baseline AS baseline USING (profile_id, key_id, gap_ms)
            LEFT JOIN key_reset_totals AS reset USING (profile_id, key_id)
            WHERE counts.profile_id = $profile AND counts.gap_ms <= $max_gap
            """;
        query.Parameters.AddWithValue("$profile", profileId);
        query.Parameters.AddWithValue("$max_gap", ChatterAnalysis.MaximumGapMs);
        var fresh = new Dictionary<PhysicalKey, long[]>();
        var visible = new Dictionary<PhysicalKey, long[]>();
        using (SqliteDataReader records = query.ExecuteReader())
        {
            while (records.Read())
            {
                PhysicalKey key = KeyAddress.Decode(records.GetInt32(0));
                int gap = records.GetInt32(1);
                long samples = records.GetInt64(2);
                long sinceReset = Math.Max(0, samples - records.GetInt64(3));
                bool resetKnown = !records.IsDBNull(4);
                if (!fresh.TryGetValue(key, out long[]? counts))
                {
                    fresh.Add(key, counts = new long[ChatterAnalysis.MaximumGapMs + 1]);
                    visible.Add(key, new long[ChatterAnalysis.MaximumGapMs + 1]);
                    if (resetKnown)
                    {
                        KeyTotals total = totals.GetValueOrDefault(key);
                        totals[key] = new KeyTotals(Math.Max(0, total.Presses - records.GetInt64(4)),
                            Math.Max(0, total.Blocked - records.GetInt64(5)));
                    }
                }

                counts[gap] = sinceReset;
                // Resets from earlier versions did not save press totals, so they only restart suggestions.
                visible[key][gap] = resetKnown ? sinceReset : samples;
            }
        }

        ChatterAnalysis analysis = ChatterAnalysis.Empty;
        AddChangedSwitches(analysis, db, profileId, fresh);
        foreach (var (key, counts) in fresh)
        {
            KeyTotals total = totals.GetValueOrDefault(key);
            if (ChatterAnalysis.Suggest(counts, total.Presses) is { } suggestion)
            {
                analysis.Suggestions.Add(key, suggestion);
            }

            // The all-time intervals do not say which were blocked, so take every block off to avoid false alarms.
            analysis.Passed.Add(key,
                new PassedRepeats(ChatterAnalysis.WithoutBlocked(visible[key], total.Blocked), total.Presses));
        }

        return analysis;
    }

    public void ResetSuggestion(string profileId, PhysicalKey key)
    {
        using SqliteConnection db = Open();
        using SqliteTransaction transaction = db.BeginTransaction();
        using SqliteCommand command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO key_suggestion_baseline (profile_id, key_id, gap_ms, samples)
            SELECT profile_id, key_id, gap_ms, samples FROM key_interval_count
            WHERE profile_id = $profile AND key_id = $key AND gap_ms <= $max_gap
            ON CONFLICT (profile_id, key_id, gap_ms) DO UPDATE SET samples = excluded.samples;
            INSERT INTO key_reset_totals VALUES ($profile, $key, $presses, $blocked)
            ON CONFLICT (profile_id, key_id) DO UPDATE SET presses = excluded.presses, blocked = excluded.blocked;
            INSERT INTO key_reset_time VALUES ($profile, $key, $now)
            ON CONFLICT (profile_id, key_id) DO UPDATE SET reset_utc_ms = excluded.reset_utc_ms;
            """;
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        KeyTotals totals = ReadAllTimeTotals(profileId).GetValueOrDefault(key);
        command.Parameters.AddWithValue("$presses", totals.Presses);
        command.Parameters.AddWithValue("$blocked", totals.Blocked);
        command.Parameters.AddWithValue("$profile", profileId);
        command.Parameters.AddWithValue("$key", KeyAddress.Encode(key));
        command.Parameters.AddWithValue("$max_gap", ChatterAnalysis.MaximumGapMs);
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    /// <summary>Removes all saved counts and timings for one key in one profile.</summary>
    public void DeleteKeyHistory(string profileId, PhysicalKey key)
    {
        using SqliteConnection db = Open();
        using SqliteTransaction transaction = db.BeginTransaction();
        using SqliteCommand command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DELETE FROM key_activity WHERE profile_id = $profile AND key_id = $key;
            DELETE FROM key_interval_count WHERE profile_id = $profile AND key_id = $key;
            DELETE FROM key_suggestion_baseline WHERE profile_id = $profile AND key_id = $key;
            DELETE FROM key_reset_totals WHERE profile_id = $profile AND key_id = $key;
            DELETE FROM key_reset_time WHERE profile_id = $profile AND key_id = $key;
            DELETE FROM switch_interval_baseline WHERE profile_id = $profile AND key_id = $key;
            DELETE FROM chatter_event WHERE profile_id = $profile AND key_id = $key;
            DELETE FROM passed_repeat WHERE profile_id = $profile AND key_id = $key;
            """;
        command.Parameters.AddWithValue("$profile", profileId);
        command.Parameters.AddWithValue("$key", KeyAddress.Encode(key));
        command.ExecuteNonQuery();
        lock (_totalsGate)
        {
            transaction.Commit();
            if (_allTimeTotals.TryGetValue(profileId, out var totals))
            {
                totals.Remove(key);
            }
            _earlierTotals.Remove(profileId);
        }
    }

    /// <summary>Removes everything saved for one profile.</summary>
    public void DeleteProfileHistory(string profileId)
    {
        using SqliteConnection db = Open();
        using SqliteTransaction transaction = db.BeginTransaction();
        using SqliteCommand command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DELETE FROM key_activity WHERE profile_id = $profile;
            DELETE FROM key_interval_count WHERE profile_id = $profile;
            DELETE FROM key_suggestion_baseline WHERE profile_id = $profile;
            DELETE FROM key_reset_totals WHERE profile_id = $profile;
            DELETE FROM key_reset_time WHERE profile_id = $profile;
            DELETE FROM switch_interval_baseline WHERE profile_id = $profile;
            DELETE FROM chatter_event WHERE profile_id = $profile;
            DELETE FROM passed_repeat WHERE profile_id = $profile;
            """;
        command.Parameters.AddWithValue("$profile", profileId);
        command.ExecuteNonQuery();
        lock (_totalsGate)
        {
            transaction.Commit();
            _allTimeTotals.Remove(profileId);
            _earlierTotals.Remove(profileId);
        }
    }

    /// <summary>The histogram bucket, in whole milliseconds, for a release-to-press gap.</summary>
    internal static int GapBucket(long gapTicks)
    {
        long gapUs = (long)Math.Round(gapTicks * 1_000_000d / Stopwatch.Frequency);
        return (int)Math.Min(ChatterFilterEngine.MaximumThresholdMilliseconds, (gapUs + 500) / 1000);
    }

    // Batch markers only guard against retrying a recent write.
    private static void PruneBatchMarkers(SqliteConnection db, SqliteTransaction transaction)
    {
        using SqliteCommand command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "DELETE FROM ingest_batch WHERE recorded_utc_ms < $cutoff";
        command.Parameters.AddWithValue("$cutoff", DateTimeOffset.UtcNow.AddDays(-1).ToUnixTimeMilliseconds());
        command.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(_connectionString);
        try
        {
            db.Open();
            return db;
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }
}
