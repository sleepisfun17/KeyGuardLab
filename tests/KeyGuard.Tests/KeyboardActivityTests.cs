using KeyGuard.Core.Filtering;
using KeyGuard.Core.Telemetry;
using Xunit;

namespace KeyGuard.Tests;

public sealed class KeyboardActivityTests
{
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
