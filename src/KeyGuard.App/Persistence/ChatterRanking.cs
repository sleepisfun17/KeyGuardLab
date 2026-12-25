using KeyGuard.App.Models;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;

namespace KeyGuard.App.Persistence;

/// <param name="GetsThrough">Fast repeats in the range that the current debounce would not block.</param>
internal sealed record RankedKey(int Rank, PhysicalKey Key, long Presses, long Blocked, long GetsThrough,
    int DebounceMs, int? SuggestedMs)
{
    public long Chatter => Blocked + GetsThrough;
}

internal static class ChatterRanking
{
    /// <summary>Ranks every used key by chatter, worst first.</summary>
    /// <param name="passedInRange">Dated repeats for a limited range, or null for all time.</param>
    public static IReadOnlyList<RankedKey> Build(IReadOnlyDictionary<PhysicalKey, KeyTotals> totals,
        IReadOnlyDictionary<PhysicalKey, long[]>? passedInRange, ChatterAnalysis chatter, Func<PhysicalKey, int> thresholdOf)
    {
        var rows = new List<RankedKey>(totals.Count);
        foreach (PhysicalKey key in totals.Keys.Union(chatter.Passed.Keys))
        {
            int threshold = thresholdOf(key);
            KeyTotals total = totals.GetValueOrDefault(key);
            int? suggested = chatter.SuggestIncrease(key, threshold);
            if (total.Presses == 0 && suggested is null)
            {
                continue;
            }

            long passed = chatter.Passed.TryGetValue(key, out PassedRepeats? all) ? all.GetThrough(threshold) : 0;
            if (passedInRange is not null)
            {
                // The all-time figure starts at the key's last reset, so it also caps the range.
                passed = passedInRange.TryGetValue(key, out long[]? gaps)
                    ? Math.Min(passed, PassedRepeats.GetThrough(gaps, threshold))
                    : 0;
            }

            rows.Add(new RankedKey(0, key, total.Presses, total.Blocked, passed, threshold, suggested));
        }

        return rows.OrderByDescending(row => row.Chatter).ThenByDescending(row => row.GetsThrough)
            .ThenBy(row => KeyAddress.Format(row.Key), StringComparer.Ordinal)
            .Select((row, index) => row with { Rank = index + 1 }).ToArray();
    }
}
