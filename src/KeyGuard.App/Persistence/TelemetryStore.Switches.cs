using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using Microsoft.Data.Sqlite;

namespace KeyGuard.App.Persistence;

/// <summary>A physical switch change. It is the same for every profile.</summary>
/// <param name="Other">The key it was swapped with, or null for a new switch.</param>
internal sealed record SwitchChange(long Id, DateTimeOffset ChangedAt, DateTimeOffset RecordedAt, PhysicalKey Key, PhysicalKey? Other)
{
    /// <summary>Where the switch now in <paramref name="key"/> came from, or null for a new one.</summary>
    public PhysicalKey? SourceOf(PhysicalKey key) => Other is null ? null : key == Key ? Other : Key;
}

/// <summary>What one key recorded while one switch was in it.</summary>
/// <param name="StartedBy">The change that put the switch in, or null for the first one known.</param>
/// <param name="GotThrough">Chatter that reached apps. Versions before 0.2.0 did not save when it happened.</param>
internal sealed record SwitchPeriod(SwitchChange? StartedBy, DateTimeOffset? EndedAt, long Presses, long Blocked, long GotThrough);

internal sealed partial class TelemetryStore
{
    private enum TotalsPart { All, CurrentSwitch, EarlierSwitches }

    private const string ChangesByKey = """
        SELECT key_id, change_id, changed_minute FROM switch_change
        UNION ALL
        SELECT other_key_id, change_id, changed_minute FROM switch_change WHERE other_key_id IS NOT NULL
        """;
    private const string CurrentSwitchStarts =
        $"SELECT key_id, MAX(changed_minute) AS start_minute FROM ({ChangesByKey}) GROUP BY key_id";
    private const string LatestChangeOfKey =
        $"SELECT change_id FROM ({ChangesByKey}) WHERE key_id = $key ORDER BY changed_minute DESC, change_id DESC LIMIT 1";

    // Counts from before the current switch no longer grow, so they are summed once per profile.
    private readonly Dictionary<string, Dictionary<PhysicalKey, KeyTotals>> _earlierTotals = [];

    /// <summary>Starts new counts for the changed keys in every profile. Everything saved before stays.</summary>
    public void RecordSwitchChange(PhysicalKey key, PhysicalKey? other, DateTimeOffset changedAt)
    {
        using SqliteConnection db = Open();
        using SqliteTransaction transaction = db.BeginTransaction();
        using SqliteCommand command = db.CreateCommand();
        command.Transaction = transaction;
        // Saved intervals have no date, so remember the ones that are already there.
        command.CommandText = """
            INSERT INTO switch_change (changed_minute, recorded_utc_ms, key_id, other_key_id)
            VALUES ($minute, $now, $key, $other);
            INSERT INTO switch_interval_baseline (change_id, profile_id, key_id, gap_ms, samples)
            SELECT last_insert_rowid(), profile_id, key_id, gap_ms, samples FROM key_interval_count
            WHERE key_id = $key OR key_id = $other;
            """;
        command.Parameters.AddWithValue("$minute", changedAt.ToUnixTimeSeconds() / 60);
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        command.Parameters.AddWithValue("$key", KeyAddress.Encode(key));
        command.Parameters.AddWithValue("$other", other is { } swapped ? KeyAddress.Encode(swapped) : DBNull.Value);
        command.ExecuteNonQuery();
        CommitSwitchChange(transaction);
    }

    /// <summary>Forgets a change, which joins the counts before and after it again.</summary>
    public void DeleteSwitchChange(long id)
    {
        using SqliteConnection db = Open();
        using SqliteTransaction transaction = db.BeginTransaction();
        using SqliteCommand command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DELETE FROM switch_change WHERE change_id = $id;
            DELETE FROM switch_interval_baseline WHERE change_id = $id;
            """;
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
        CommitSwitchChange(transaction);
    }

    private void CommitSwitchChange(SqliteTransaction transaction)
    {
        lock (_totalsGate)
        {
            transaction.Commit();
            _earlierTotals.Clear();
        }
    }

    /// <summary>All presses in the range made with switches that have since been changed.</summary>
    public KeyTotals ReadEarlierTotals(string profileId, DateTimeOffset? since)
    {
        Dictionary<PhysicalKey, KeyTotals> totals = ReadTotals(profileId, since, TotalsPart.EarlierSwitches);
        return new KeyTotals(totals.Values.Sum(total => total.Presses), totals.Values.Sum(total => total.Blocked));
    }

    /// <summary>One entry per switch that was in the key, newest first, or none when no change was recorded.</summary>
    public IReadOnlyList<SwitchPeriod> ReadSwitchPeriods(string profileId, PhysicalKey key)
    {
        using SqliteConnection db = Open();
        List<SwitchChange> changes = ReadChanges(db, key);
        if (changes.Count == 0)
        {
            return [];
        }

        long[] starts = changes.Select(change => change.ChangedAt.ToUnixTimeSeconds() / 60).ToArray();
        var presses = new long[changes.Count + 1];
        var blocked = new long[changes.Count + 1];
        var gotThrough = new long[changes.Count + 1];
        // Index 0 is the time before the first change.
        int PeriodOf(long minute) => starts.Count(start => minute >= start);

        using SqliteCommand query = db.CreateCommand();
        query.Parameters.AddWithValue("$profile", profileId);
        query.Parameters.AddWithValue("$key", KeyAddress.Encode(key));
        query.Parameters.AddWithValue("$max_gap", ChatterAnalysis.ClearGapMs);
        query.CommandText = "SELECT minute_utc, presses, blocked FROM key_activity WHERE profile_id = $profile AND key_id = $key";
        using (SqliteDataReader records = query.ExecuteReader())
        {
            while (records.Read())
            {
                int period = PeriodOf(records.GetInt64(0));
                presses[period] += records.GetInt64(1);
                blocked[period] += records.GetInt64(2);
            }
        }

        query.CommandText = """
            SELECT minute_utc, samples FROM passed_repeat
            WHERE profile_id = $profile AND key_id = $key AND gap_ms <= $max_gap
            """;
        using (SqliteDataReader records = query.ExecuteReader())
        {
            while (records.Read())
            {
                gotThrough[PeriodOf(records.GetInt64(0))] += records.GetInt64(1);
            }
        }

        return Enumerable.Range(0, changes.Count + 1).Select(index => new SwitchPeriod(
            index == 0 ? null : changes[index - 1],
            index == changes.Count ? null : changes[index].ChangedAt,
            presses[index], blocked[index], gotThrough[index])).Reverse().ToArray();
    }

    /// <summary>The changes of one key, oldest first.</summary>
    private static List<SwitchChange> ReadChanges(SqliteConnection db, PhysicalKey key)
    {
        using SqliteCommand query = db.CreateCommand();
        query.CommandText = """
            SELECT change_id, changed_minute, recorded_utc_ms, key_id, other_key_id FROM switch_change
            WHERE key_id = $key OR other_key_id = $key ORDER BY changed_minute, change_id
            """;
        query.Parameters.AddWithValue("$key", KeyAddress.Encode(key));
        using SqliteDataReader records = query.ExecuteReader();
        var changes = new List<SwitchChange>();
        while (records.Read())
        {
            changes.Add(new SwitchChange(records.GetInt64(0),
                DateTimeOffset.FromUnixTimeSeconds(records.GetInt64(1) * 60),
                DateTimeOffset.FromUnixTimeMilliseconds(records.GetInt64(2)),
                KeyAddress.Decode(records.GetInt32(3)),
                records.IsDBNull(4) ? null : KeyAddress.Decode(records.GetInt32(4))));
        }

        return changes;
    }

    /// <summary>
    /// Analyzes keys whose switch changed after their last reset, and takes them out of <paramref name="fresh"/>.
    /// </summary>
    private void AddChangedSwitches(ChatterAnalysis analysis, SqliteConnection db, string profileId,
        Dictionary<PhysicalKey, long[]> fresh)
    {
        var changed = new List<PhysicalKey>();
        using (SqliteCommand query = db.CreateCommand())
        {
            query.CommandText = $"""
                SELECT key_id FROM ({CurrentSwitchStarts})
                LEFT JOIN (SELECT key_id, reset_utc_ms FROM key_reset_time WHERE profile_id = $profile) USING (key_id)
                WHERE COALESCE(reset_utc_ms, 0) <= start_minute * 60000
                """;
            query.Parameters.AddWithValue("$profile", profileId);
            using SqliteDataReader records = query.ExecuteReader();
            while (records.Read())
            {
                changed.Add(KeyAddress.Decode(records.GetInt32(0)));
            }
        }

        if (changed.Count == 0)
        {
            return;
        }

        Dictionary<PhysicalKey, KeyTotals> all = ReadAllTimeTotals(profileId);
        Dictionary<PhysicalKey, KeyTotals> earlier = ReadEarlierTotalsByKey(profileId);
        // These have dates, so they are exact even when the change was recorded days later.
        Dictionary<PhysicalKey, long[]> passed = ReadPassedRepeats(profileId, DateTimeOffset.UnixEpoch);
        foreach (PhysicalKey key in changed)
        {
            if (!fresh.Remove(key))
            {
                continue;
            }

            long presses = Math.Max(0, all.GetValueOrDefault(key).Presses - earlier.GetValueOrDefault(key).Presses);
            long[] reachedApps = passed.GetValueOrDefault(key) ?? new long[ChatterAnalysis.MaximumGapMs + 1];
            long[] counts = ReadIntervalCounts(profileId, key)[..(ChatterAnalysis.MaximumGapMs + 1)];
            for (int gap = 0; gap < counts.Length; gap++)
            {
                counts[gap] = Math.Max(counts[gap], reachedApps[gap]);
            }

            if (ChatterAnalysis.Suggest(counts, presses) is { } suggestion)
            {
                analysis.Suggestions.Add(key, suggestion);
            }
            analysis.Passed.Add(key, new PassedRepeats(reachedApps, presses));
        }
    }

    private Dictionary<PhysicalKey, KeyTotals> ReadEarlierTotalsByKey(string profileId)
    {
        lock (_totalsGate)
        {
            if (!_earlierTotals.TryGetValue(profileId, out var totals))
            {
                totals = ReadTotals(profileId, since: null, TotalsPart.EarlierSwitches);
                _earlierTotals.Add(profileId, totals);
            }

            return totals;
        }
    }
}
