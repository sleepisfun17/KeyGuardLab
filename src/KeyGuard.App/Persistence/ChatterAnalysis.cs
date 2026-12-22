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

/// <summary>What the saved timings say about each key of one profile.</summary>
/// <param name="Suggestions">Debounce that covers the chatter seen since the key's last reset.</param>
/// <param name="Passed">Estimated chatter that was not blocked, for keys where it is more than noise.</param>
internal sealed record ChatterAnalysis(
    Dictionary<PhysicalKey, DebounceSuggestion> Suggestions,
    Dictionary<PhysicalKey, long> Passed)
{
    /// <summary>A finger cannot release and press a key again this fast, so such gaps come from the switch.</summary>
    public const int BounceGapMs = 10;
    /// <summary>Gaps up to here belong to the chatter; longer ones can also be fast double taps.</summary>
    public const int ClearGapMs = 20;
    public const int MaximumGapMs = 35;
    public const int MinimumBounces = 5;
    public const int MaximumPressesPerBounce = 1000;

    public static ChatterAnalysis Empty => new([], []);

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
