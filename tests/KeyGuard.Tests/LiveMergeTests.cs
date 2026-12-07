using System.Diagnostics;
using KeyGuard.App.Persistence;
using KeyGuard.App.ViewModels;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Telemetry;
using Xunit;

namespace KeyGuard.Tests;

public sealed class LiveMergeTests
{
    private static readonly PhysicalKey S = new(0x1F);
    private static readonly PhysicalKey E = new(0x12);

    [Fact]
    public void BatchAddsCountsForAllKeysAndIntervalsForTheSelectedKey()
    {
        var totals = new Dictionary<PhysicalKey, KeyTotals> { [S] = new(10, 1) };
        var samples = new long[ChatterFilterEngine.MaximumThresholdMilliseconds + 1];
        samples[20] = 3;
        var batch = new TelemetryBatch("live", "typing", DateTimeOffset.UnixEpoch,
            [new(S, 2, 1), new(E, 4, 0)],
            [Interval(S, 20), Interval(S, 500), Interval(E, 8)]);

        MainViewModel.MergeLive(totals, samples, S, batch);

        Assert.Equal(new KeyTotals(12, 2), totals[S]);
        Assert.Equal(new KeyTotals(4, 0), totals[E]);
        Assert.Equal(4, samples[20]);
        Assert.Equal(1, samples[ChatterFilterEngine.MaximumThresholdMilliseconds]);
        Assert.Equal(0, samples[8]);
    }

    [Fact]
    public void BatchBeforeSamplesLoadStillAddsCounts()
    {
        var totals = new Dictionary<PhysicalKey, KeyTotals>();

        MainViewModel.MergeLive(totals, [], S,
            new TelemetryBatch("live", "typing", DateTimeOffset.UnixEpoch, [new(S, 1, 0)], [Interval(S, 20)]));

        Assert.Equal(new KeyTotals(1, 0), totals[S]);
    }

    private static KeyInterval Interval(PhysicalKey key, int ms) => new(key, Stopwatch.Frequency * ms / 1000, false);
}
