using System.Diagnostics;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Telemetry;
using Xunit;

namespace KeyGuard.Tests;

public sealed class ChatterFilterEngineTests
{
    private static readonly PhysicalKey A = new(0x1E);
    private static readonly PhysicalKey B = new(0x30);

    [Fact]
    public void FastTypingForwardsAnInitialPressAndARepressAtTheThreshold()
    {
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: 8);
        long release = Ticks(5);
        long nextDown = release + Ticks(8);

        Assert.False(engine.Process(A, isDown: true, timestamp: 0).Suppress);
        Assert.False(engine.Process(A, isDown: false, timestamp: release).Suppress);
        Assert.False(engine.Process(A, isDown: true, timestamp: nextDown).Suppress);
        Assert.False(engine.Process(A, isDown: false, timestamp: nextDown + Ticks(5)).Suppress);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(25)]
    [InlineData(40)]
    public void BounceGapSuppressesDownAndPairedUpWithoutExtendingTheWindow(int gapMilliseconds)
    {
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: gapMilliseconds + 2);
        long release = Ticks(10);
        long gap = Ticks(gapMilliseconds);

        Assert.False(engine.Process(A, isDown: true, timestamp: 0).Suppress);
        Assert.False(engine.Process(A, isDown: false, timestamp: release).Suppress);

        FilterDecision bounce = engine.Process(A, isDown: true, timestamp: release + gap);
        Assert.True(bounce.Suppress);
        Assert.Equal(new ChatterSample(A, release + gap, gap), bounce.Chatter);
        FilterDecision bounceRelease = engine.Process(A, isDown: false, timestamp: release + gap + Ticks(1));
        Assert.True(bounceRelease.Suppress);
        Assert.Null(bounceRelease.Chatter);

        Assert.False(engine.Process(A, isDown: true, timestamp: release + Ticks(gapMilliseconds + 2)).Suppress);
    }

    [Fact]
    public void HeldKeyForwardsRepeatsEvenWhenTheyAreCloserThanTheThreshold()
    {
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: 40);

        Assert.False(engine.Process(A, isDown: true, timestamp: 0).Suppress);
        Assert.False(engine.Process(A, isDown: true, timestamp: Ticks(500)).Suppress);
        Assert.False(engine.Process(A, isDown: true, timestamp: Ticks(515)).Suppress);
        Assert.False(engine.Process(A, isDown: false, timestamp: Ticks(520)).Suppress);
        Assert.True(engine.Process(A, isDown: true, timestamp: Ticks(525)).Suppress);
    }

    [Fact]
    public void RepeatAfterSuppressedDownRestoresTheForwardedRelease()
    {
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: 40);

        engine.Process(A, isDown: true, timestamp: 0);
        engine.Process(A, isDown: false, timestamp: Ticks(10));
        Assert.True(engine.Process(A, isDown: true, timestamp: Ticks(20)).Suppress);
        Assert.False(engine.Process(A, isDown: true, timestamp: Ticks(520)).Suppress);
        Assert.False(engine.Process(A, isDown: true, timestamp: Ticks(535)).Suppress);
        Assert.False(engine.Process(A, isDown: false, timestamp: Ticks(540)).Suppress);
        Assert.True(engine.Process(A, isDown: true, timestamp: Ticks(545)).Suppress);
    }

    [Fact]
    public void InjectedInputPassesWithoutChangingPhysicalPressState()
    {
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: 25);
        engine.Process(A, isDown: true, timestamp: 0);
        engine.Process(A, isDown: false, timestamp: Ticks(10));

        Assert.Equal(default, engine.Process(A, isDown: true, isInjected: true, timestamp: Ticks(12)));
        Assert.True(engine.Process(A, isDown: true, timestamp: Ticks(15)).Suppress);
        Assert.Equal(default, engine.Process(A, isDown: false, isInjected: true, timestamp: Ticks(16)));
        Assert.True(engine.Process(A, isDown: false, timestamp: Ticks(17)).Suppress);
    }

    [Fact]
    public void BounceStateIsIsolatedByScanCodeAndExtendedFlag()
    {
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: 40);
        var keypadEnter = new PhysicalKey(0x1C, IsExtended: true);
        var mainEnter = new PhysicalKey(0x1C);
        engine.Process(mainEnter, isDown: true, timestamp: 0);
        engine.Process(mainEnter, isDown: false, timestamp: Ticks(10));

        Assert.True(engine.Process(mainEnter, isDown: true, timestamp: Ticks(15)).Suppress);
        Assert.False(engine.Process(keypadEnter, isDown: true, timestamp: Ticks(16)).Suppress);
        Assert.False(engine.Process(B, isDown: true, timestamp: Ticks(17)).Suppress);
        Assert.True(engine.Process(mainEnter, isDown: false, timestamp: Ticks(18)).Suppress);
        Assert.False(engine.Process(keypadEnter, isDown: false, timestamp: Ticks(19)).Suppress);
        Assert.False(engine.Process(B, isDown: false, timestamp: Ticks(20)).Suppress);
    }

    [Fact]
    public void ZeroOverridePassesAllTransitionsAndProducesNoSamples()
    {
        var engine = new ChatterFilterEngine(
            new Dictionary<PhysicalKey, int> { [A] = 0 },
            defaultThresholdMilliseconds: 40);

        Assert.Equal(default, engine.Process(A, isDown: true, timestamp: 0));
        Assert.Equal(default, engine.Process(A, isDown: false, timestamp: Ticks(4)));
        Assert.Equal(default, engine.Process(A, isDown: true, timestamp: Ticks(5)));
        Assert.Equal(default, engine.Process(A, isDown: false, timestamp: Ticks(6)));
        engine.Process(B, isDown: true, timestamp: 0);
        engine.Process(B, isDown: false, timestamp: Ticks(4));
        Assert.True(engine.Process(B, isDown: true, timestamp: Ticks(5)).Suppress);
    }

    [Fact]
    public void FilteringAndPublishingChatterAllocateNoManagedBytesAfterWarmup()
    {
        const int iterations = 4096;
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: 25);
        var channel = new DropOldestChannel<ChatterSample>(16);
        var writer = channel.Writer;

        int ProcessPresses(long start)
        {
            int published = 0;
            for (int i = 0; i < iterations; i++)
            {
                long down = start + i * Ticks(100);
                engine.Process(A, isDown: true, timestamp: down);
                engine.Process(A, isDown: false, timestamp: down + Ticks(10));
                FilterDecision bounce = engine.Process(A, isDown: true, timestamp: down + Ticks(18));
                if (bounce.Chatter is { } sample && writer.TryWrite(sample))
                {
                    published++;
                }

                engine.Process(A, isDown: false, timestamp: down + Ticks(20));
            }

            return published;
        }

        Assert.Equal(iterations, ProcessPresses(0));
        long before = GC.GetAllocatedBytesForCurrentThread();
        int count = ProcessPresses(iterations * Ticks(100));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(iterations, count);
        Assert.Equal(0, allocated);
    }

    private static long Ticks(int milliseconds) => (Stopwatch.Frequency * milliseconds + 999) / 1000;
}
