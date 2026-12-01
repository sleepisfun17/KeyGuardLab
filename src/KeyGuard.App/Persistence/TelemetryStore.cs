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

internal sealed class TelemetryStore(string directory)
{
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
        command.CommandText = """
            PRAGMA journal_mode = WAL;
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
            """;
        command.ExecuteNonQuery();
    }

    public void Append(TelemetryBatch batch)
    {
        using SqliteConnection db = Open();
        using SqliteTransaction transaction = db.BeginTransaction();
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

        using (SqliteCommand events = db.CreateCommand())
        {
            events.Transaction = transaction;
            events.CommandText = """
                INSERT INTO chatter_event (profile_id, key_id, recorded_utc_ms, gap_us)
                VALUES ($profile, $key, $time, $gap)
                """;
            events.Parameters.AddWithValue("$profile", batch.ProfileId);
            events.Parameters.AddWithValue("$time", observed);
            SqliteParameter key = events.Parameters.Add("$key", SqliteType.Integer);
            SqliteParameter gap = events.Parameters.Add("$gap", SqliteType.Integer);
            foreach (KeyInterval interval in batch.Intervals)
            {
                if (interval.Blocked)
                {
                    key.Value = KeyAddress.Encode(interval.Key);
                    gap.Value = (long)Math.Round(interval.GapTicks * 1_000_000d / Stopwatch.Frequency);
                    events.ExecuteNonQuery();
                }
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
