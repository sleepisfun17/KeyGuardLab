using System.Diagnostics;
using System.IO;
using KeyGuard.App.Models;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Telemetry;
using Microsoft.Data.Sqlite;

namespace KeyGuard.App.Persistence;

internal readonly record struct KeyTotals(long Presses, long Blocked);

internal readonly record struct DebounceSuggestion(int PercentileGapMs, long ShortSamples)
{
    public const int MaximumShortGapMs = 35;
    public const int MinimumSamples = 5;

    public int? IncreaseFrom(int currentThresholdMs)
    {
        int candidate = Math.Max(5, PercentileGapMs + 4);
        return candidate > currentThresholdMs ? candidate : null;
    }
}

internal sealed record TelemetryBatch(
    string Id,
    string ProfileId,
    DateTimeOffset ObservedAt,
    IReadOnlyList<KeyPressCounts> Counts,
    IReadOnlyList<KeyInterval> Intervals);

internal sealed class TelemetryStore(string directory)
{
    internal const int PruneEveryAppends = 500;
    private int _appendsSincePrune;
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
            foreach (KeyInterval interval in batch.Intervals)
            {
                var bucket = (KeyAddress.Encode(interval.Key), (long)GapBucket(interval.GapTicks));
                intervalCounts[bucket] = intervalCounts.GetValueOrDefault(bucket) + 1;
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
        }

        transaction.Commit();
    }

    public Dictionary<PhysicalKey, KeyTotals> ReadTotals(string profileId, DateTimeOffset? since)
    {
        using SqliteConnection db = Open();
        using SqliteCommand query = db.CreateCommand();
        query.CommandText = """
            SELECT key_id, SUM(presses), SUM(blocked) FROM key_activity
            WHERE profile_id = $profile AND minute_utc >= $since GROUP BY key_id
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
        query.CommandText = """
            SELECT gap_ms, samples FROM key_interval_count
            WHERE profile_id = $profile AND key_id = $key
            """;
        query.Parameters.AddWithValue("$profile", profileId);
        query.Parameters.AddWithValue("$key", KeyAddress.Encode(key));
        using SqliteDataReader records = query.ExecuteReader();
        var samples = new long[ChatterFilterEngine.MaximumThresholdMilliseconds + 1];
        while (records.Read())
        {
            samples[records.GetInt32(0)] = records.GetInt64(1);
        }

        return samples;
    }

    public Dictionary<PhysicalKey, DebounceSuggestion> ReadSuggestions(string profileId)
    {
        using SqliteConnection db = Open();
        using SqliteCommand query = db.CreateCommand();
        // For integer counts, n - n / 10 is the rank of the 90th percentile (rounded up).
        query.CommandText = """
            WITH fresh AS (
                SELECT counts.key_id, counts.gap_ms, counts.samples - COALESCE(baseline.samples, 0) AS samples
                FROM key_interval_count AS counts
                LEFT JOIN key_suggestion_baseline AS baseline USING (profile_id, key_id, gap_ms)
                WHERE counts.profile_id = $profile AND counts.gap_ms <= $max_gap
                    AND counts.samples > COALESCE(baseline.samples, 0)
            ),
            ranked AS (
                SELECT key_id, gap_ms, SUM(samples) OVER (PARTITION BY key_id) AS short_samples,
                    SUM(samples) OVER (PARTITION BY key_id ORDER BY gap_ms ROWS UNBOUNDED PRECEDING) AS cumulative
                FROM fresh
            )
            SELECT key_id, MIN(gap_ms), short_samples FROM ranked
            WHERE short_samples >= $minimum AND cumulative >= short_samples - short_samples / 10
            GROUP BY key_id, short_samples
            """;
        query.Parameters.AddWithValue("$profile", profileId);
        query.Parameters.AddWithValue("$max_gap", DebounceSuggestion.MaximumShortGapMs);
        query.Parameters.AddWithValue("$minimum", DebounceSuggestion.MinimumSamples);
        using SqliteDataReader records = query.ExecuteReader();
        var suggestions = new Dictionary<PhysicalKey, DebounceSuggestion>();
        while (records.Read())
        {
            suggestions.Add(KeyAddress.Decode(records.GetInt32(0)), new DebounceSuggestion(records.GetInt32(1), records.GetInt64(2)));
        }

        return suggestions;
    }

    public void ResetSuggestion(string profileId, PhysicalKey key)
    {
        using SqliteConnection db = Open();
        using SqliteCommand command = db.CreateCommand();
        command.CommandText = """
            INSERT INTO key_suggestion_baseline (profile_id, key_id, gap_ms, samples)
            SELECT profile_id, key_id, gap_ms, samples FROM key_interval_count
            WHERE profile_id = $profile AND key_id = $key AND gap_ms <= $max_gap
            ON CONFLICT (profile_id, key_id, gap_ms) DO UPDATE SET samples = excluded.samples
            """;
        command.Parameters.AddWithValue("$profile", profileId);
        command.Parameters.AddWithValue("$key", KeyAddress.Encode(key));
        command.Parameters.AddWithValue("$max_gap", DebounceSuggestion.MaximumShortGapMs);
        command.ExecuteNonQuery();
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
            DELETE FROM chatter_event WHERE profile_id = $profile;
            """;
        command.Parameters.AddWithValue("$profile", profileId);
        command.ExecuteNonQuery();
        transaction.Commit();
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
