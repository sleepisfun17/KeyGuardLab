using KeyGuard.Core.Filtering;
using KeyGuard.Core.Telemetry;
using Xunit;

namespace KeyGuard.Tests;

public sealed class KeyboardActivityTests
{
    [Fact]
    public void NumpadAndNavigationKeepSeparateHeldStatesAndCounts()
    {
        var numpad = new PhysicalKey(0x48);
        var arrow = new PhysicalKey(0x48, IsExtended: true);
        var activity = new KeyboardActivity { TrackRecentPresses = true };

        activity.Observe(numpad, isDown: true, chatter: null);
        Assert.True(activity.IsKeyDown(numpad));
        Assert.False(activity.IsKeyDown(arrow));
        Assert.True(activity.WasPressedAfter(numpad, 0));
        Assert.False(activity.WasPressedAfter(arrow, 0));

        activity.Observe(arrow, isDown: true, chatter: null);
        activity.Observe(numpad, isDown: false, chatter: null);
        Assert.False(activity.IsKeyDown(numpad));
        Assert.True(activity.IsKeyDown(arrow));

        activity.ResetPressState();
        Assert.False(activity.IsKeyDown(arrow));
        Assert.Equal([new KeyPressCounts(numpad, 1, 0), new KeyPressCounts(arrow, 1, 0)], activity.DrainCounts());
    }

    [Fact]
    public void RecentPressTrackingIsOptionalAndIndependentOfTelemetryCounts()
    {
        var key = new PhysicalKey(0x1E);
        var otherKey = new PhysicalKey(0x1F);
        var activity = new KeyboardActivity();
        activity.Observe(key, isDown: true, chatter: null);
        activity.Observe(key, isDown: false, chatter: null);
        Assert.False(activity.WasPressedAfter(key, 0));

        activity.TrackRecentPresses = true;
        activity.Observe(key, isDown: true, chatter: new ChatterSample(key, 1, 1));
        activity.Observe(key, isDown: false, chatter: null);

        Assert.True(activity.WasPressedAfter(key, 0));
        Assert.False(activity.WasPressedAfter(key, long.MaxValue));
        Assert.False(activity.WasPressedAfter(otherKey, 0));
        Assert.Equal(new KeyPressCounts(key, 2, 1), Assert.Single(activity.DrainCounts()));
        Assert.True(activity.WasPressedAfter(key, 0));

        activity.TrackRecentPresses = false;
        activity.Observe(otherKey, isDown: true, chatter: null);
        Assert.False(activity.WasPressedAfter(otherKey, 0));
        Assert.Equal(new KeyPressCounts(otherKey, 1, 0), Assert.Single(activity.DrainCounts()));
    }

    [Fact]
    public void OnlyBlockedPressesCountAsRecentlyBlocked()
    {
        var key = new PhysicalKey(0x1E);
        var otherKey = new PhysicalKey(0x1F);
        var activity = new KeyboardActivity { TrackRecentPresses = true };
        activity.Observe(key, isDown: true, chatter: null);
        activity.Observe(key, isDown: false, chatter: null);
        Assert.False(activity.WasBlockedAfter(key, 0));

        activity.Observe(key, isDown: true, chatter: new ChatterSample(key, 1, 1));
        long afterBlock = System.Diagnostics.Stopwatch.GetTimestamp();

        Assert.True(activity.WasBlockedAfter(key, 0));
        Assert.False(activity.WasBlockedAfter(key, afterBlock));
        Assert.False(activity.WasBlockedAfter(otherKey, 0));
    }

    [Fact]
    public void TotalsCountPhysicalPressesEvenWhenOldIntervalSamplesAreDropped()
    {
        const int presses = 1026;
        var key = new PhysicalKey(0x1E);
        var activity = new KeyboardActivity();
        activity.Observe(key, isDown: true, chatter: null);
        activity.Observe(key, isDown: true, chatter: null);
        activity.Observe(key, isDown: false, chatter: null);

        for (int i = 1; i < presses; i++)
        {
            activity.Observe(key, isDown: true, chatter: new ChatterSample(key, i, i));
            activity.Observe(key, isDown: false, chatter: null);
        }

        Assert.Equal(new KeyPressCounts(key, presses, presses - 1), Assert.Single(activity.DrainCounts()));
        Assert.Empty(activity.DrainCounts());
        Assert.True(activity.Intervals.TryRead(out KeyInterval first));
        Assert.Equal(new KeyInterval(key, GapTicks: 2, Blocked: true), first);
    }
}
