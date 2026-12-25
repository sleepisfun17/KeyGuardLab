using KeyGuard.Core.Filtering;

namespace KeyGuard.App.Persistence;

internal readonly record struct DebounceSuggestion(int PercentileGapMs, long Bounces)
{
    public int? IncreaseFrom(int currentThresholdMs)
    {
        int candidate = Math.Max(5, PercentileGapMs + 4);
        return candidate > currentThresholdMs ? candidate : null;
    }
}

/// <summary>Fast repeats of one key that reached apps, by gap in whole milliseconds.</summary>
internal sealed record PassedRepeats(long[] Gaps, long Presses)
{
    /// <summary>Fewer repeats than this past an active debounce can be a slip of the finger.</summary>
    public const int MinimumMissed = 3;

    /// <summary>Repeats that a debounce of <paramref name="thresholdMs"/> would still let through.</summary>
    public long GetThrough(int thresholdMs) => GetThrough(Gaps, thresholdMs);

    public static long GetThrough(long[] gaps, int thresholdMs)
    {
        long sum = 0;
        for (int gap = Math.Max(0, thresholdMs); gap <= ChatterAnalysis.ClearGapMs; gap++)
        {
            sum += gaps[gap];
        }

        return sum;
    }

    /// <summary>Repeats past an active debounce, or 0 when they are too few to act on.</summary>
    public long MissedBy(int thresholdMs)
    {
        long missed = thresholdMs > 0 ? GetThrough(thresholdMs) : 0;
        return missed >= MinimumMissed && missed * ChatterAnalysis.MaximumPressesPerBounce >= Presses ? missed : 0;
    }

    /// <summary>Repeats to warn about, or 0 when they could be noise.</summary>
    public long Suspected(int thresholdMs)
    {
        if (thresholdMs > 0)
        {
            return MissedBy(thresholdMs);
        }

        long bounces = GetThrough(0) - GetThrough(ChatterAnalysis.BounceGapMs + 1);
        return ChatterAnalysis.IsChatter(bounces, Presses) ? GetThrough(0) : 0;
    }

    /// <summary>The longest gap that still counts as chatter, or 0 when there is none.</summary>
    public int LongestGapMs
    {
        get
        {
            int gap = ChatterAnalysis.ClearGapMs;
            while (gap > 0 && Gaps[gap] == 0)
            {
                gap--;
            }

            return gap;
        }
    }
}

/// <summary>What the saved timings say about each key of one profile.</summary>
/// <param name="Suggestions">Debounce that covers most of the chatter seen since the key's last reset.</param>
/// <param name="Passed">Estimated fast repeats that were not blocked.</param>
internal sealed record ChatterAnalysis(
    Dictionary<PhysicalKey, DebounceSuggestion> Suggestions,
    Dictionary<PhysicalKey, PassedRepeats> Passed)
{
    /// <summary>A finger cannot release and press a key again this fast, so such gaps come from the switch.</summary>
    public const int BounceGapMs = 10;
    /// <summary>Gaps up to here belong to the chatter; longer ones can also be fast double taps.</summary>
    public const int ClearGapMs = 20;
    public const int MaximumGapMs = 35;
    public const int MinimumBounces = 5;
    public const int MaximumPressesPerBounce = 1000;

    public static ChatterAnalysis Empty => new([], []);

    /// <summary>Chatter to warn about at this debounce, or 0.</summary>
    public long Suspected(PhysicalKey key, int thresholdMs) =>
        Passed.TryGetValue(key, out PassedRepeats? passed) ? passed.Suspected(thresholdMs) : 0;

    /// <summary>A longer debounce worth trying, or null when the current one is enough.</summary>
    public int? SuggestIncrease(PhysicalKey key, int thresholdMs)
    {
        // An active debounce is raised only for repeats that get past it, not for chatter it already blocks.
        int candidate = thresholdMs == 0 && Suggestions.TryGetValue(key, out DebounceSuggestion suggestion)
            ? suggestion.IncreaseFrom(0) ?? 0
            : thresholdMs;
        // Check the candidate as well, so applying it does not bring up another suggestion at once.
        if (Passed.TryGetValue(key, out PassedRepeats? passed) && passed.MissedBy(candidate) > 0)
        {
            candidate = passed.LongestGapMs + 4;
        }

        return candidate > thresholdMs ? candidate : null;
    }

    /// <summary>Removes blocked repeats, shortest first: a debounce always blocks the shortest gaps.</summary>
    public static long[] WithoutBlocked(ReadOnlySpan<long> samples, long blocked)
    {
        long[] passed = samples.ToArray();
        for (int gap = 0; gap < passed.Length && blocked > 0; gap++)
        {
            long removed = Math.Min(passed[gap], blocked);
            passed[gap] -= removed;
            blocked -= removed;
        }

        return passed;
    }

    public static bool IsChatter(long bounces, long presses) =>
        bounces >= MinimumBounces && bounces * MaximumPressesPerBounce >= presses;

    /// <param name="samples">Interval counts by gap in whole milliseconds, up to <see cref="MaximumGapMs"/>.</param>
    public static DebounceSuggestion? Suggest(ReadOnlySpan<long> samples, long presses)
    {
        long bounces = Sum(samples[..(BounceGapMs + 1)]);
        if (!IsChatter(bounces, presses))
        {
            return null;
        }

        // Longer gaps count only while clear chatter outnumbers them; otherwise they are mostly double taps.
        long clear = Sum(samples[..(ClearGapMs + 1)]);
        long unclear = Sum(samples[(ClearGapMs + 1)..(MaximumGapMs + 1)]);
        long total = unclear * 2 <= clear ? clear + unclear : clear;
        // For integer counts, n - n / 10 is the rank of the 90th percentile (rounded up).
        long rank = total - total / 10;
        int gap = 0;
        for (long seen = samples[0]; seen < rank; seen += samples[gap])
        {
            gap++;
        }

        return new DebounceSuggestion(gap, bounces);
    }

    private static long Sum(ReadOnlySpan<long> samples)
    {
        long sum = 0;
        foreach (long count in samples)
        {
            sum += count;
        }

        return sum;
    }
}
