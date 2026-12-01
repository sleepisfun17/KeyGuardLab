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

    [Theory]
    [InlineData(0x2A)]
    [InlineData(0x36)]
    public void ChatteringLetterPreservesHeldShiftAndItsRelease(int shiftScanCode)
    {
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: 40);
        var shift = new PhysicalKey((ushort)shiftScanCode);
        var forwardedDown = new HashSet<PhysicalKey>();

        bool Forward(PhysicalKey key, bool isDown, int milliseconds)
        {
            if (engine.Process(key, isDown, timestamp: Ticks(milliseconds)).Suppress)
            {
                return false;
            }

            Assert.True(isDown ? forwardedDown.Add(key) : forwardedDown.Remove(key));
            return true;
        }

        Assert.True(Forward(shift, isDown: true, 0));
        Assert.True(Forward(A, isDown: true, 10));
        Assert.True(Forward(A, isDown: false, 20));
        Assert.False(Forward(A, isDown: true, 28));
        Assert.False(Forward(A, isDown: false, 29));
        Assert.Equal(shift, Assert.Single(forwardedDown));

        Assert.True(Forward(shift, isDown: false, 35));
        Assert.Empty(forwardedDown);
    }

    [Fact]
    public void PairedBounceReleaseClearsDownStateForTheNextPress()
    {
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: 40);

        Assert.False(engine.Process(A, isDown: true, timestamp: 0).Suppress);
        Assert.False(engine.Process(A, isDown: false, timestamp: Ticks(10)).Suppress);
        Assert.True(engine.Process(A, isDown: true, timestamp: Ticks(18)).Suppress);
        Assert.True(engine.Process(A, isDown: false, timestamp: Ticks(19)).Suppress);

        // A new down within the window is still chatter. A stale down state would pass it as a repeat.
        Assert.True(engine.Process(A, isDown: true, timestamp: Ticks(20)).Suppress);
        Assert.True(engine.Process(A, isDown: false, timestamp: Ticks(21)).Suppress);
        Assert.False(engine.Process(A, isDown: true, timestamp: Ticks(50)).Suppress);
        Assert.False(engine.Process(A, isDown: false, timestamp: Ticks(55)).Suppress);
    }

    [Theory]
    [InlineData(75)]
    [InlineData(80)]
    [InlineData(85)]
    [InlineData(90)]
    public void HealthyKeyForwardsIntentionalDoubleTap(int pressIntervalMilliseconds)
    {
        var engine = new ChatterFilterEngine(
            new Dictionary<PhysicalKey, int> { [A] = 0 },
            defaultThresholdMilliseconds: ChatterFilterEngine.MaximumThresholdMilliseconds);

        Assert.Equal(default, engine.Process(A, isDown: true, timestamp: 0));
        Assert.Equal(default, engine.Process(A, isDown: false, timestamp: Ticks(25)));
        Assert.Equal(default, engine.Process(A, isDown: true, timestamp: Ticks(pressIntervalMilliseconds)));
        Assert.Equal(default, engine.Process(A, isDown: false, timestamp: Ticks(pressIntervalMilliseconds + 25)));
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
    public void TurningOffFilteringKeepsTheSuppressedPairTogether()
    {
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: 120);
        engine.Process(A, isDown: true, timestamp: 0);
        engine.Process(A, isDown: false, timestamp: Ticks(10));
        Assert.True(engine.Process(A, isDown: true, timestamp: Ticks(110)).Suppress);

        engine.SetThreshold(A, 0);
        Assert.True(engine.Process(A, isDown: false, timestamp: Ticks(111)).Suppress);
        Assert.False(engine.Process(A, isDown: true, timestamp: Ticks(112)).Suppress);
        Assert.False(engine.Process(A, isDown: false, timestamp: Ticks(120)).Suppress);
    }

    [Fact]
    public void TurningOnFilteringWhileHeldPreservesTheExistingPressAndRepeat()
    {
        var engine = new ChatterFilterEngine();
        Assert.False(engine.Process(A, isDown: true, timestamp: 0).Suppress);

        engine.SetThreshold(A, 40);
        Assert.False(engine.Process(A, isDown: true, timestamp: Ticks(500)).Suppress);
        Assert.False(engine.Process(A, isDown: false, timestamp: Ticks(501)).Suppress);
        Assert.True(engine.Process(A, isDown: true, timestamp: Ticks(505)).Suppress);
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

    [Fact]
    public void ProcessesOneHundredThousandEventsWithoutAllocationsAndUnderTenMicrosecondsOnAverage()
    {
        const int eventCount = 100_000;
        const int eventsPerCycle = 4;
        const int cycles = eventCount / eventsPerCycle;
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: 40);
        long cycleSpacing = Ticks(100);
        long releaseOffset = Ticks(12);
        long bounceDownOffset = Ticks(20);
        long bounceUpOffset = Ticks(21);

        int Replay()
        {
            int matchingCycles = 0;
            for (int i = 0; i < cycles; i++)
            {
                long start = i * cycleSpacing;
                FilterDecision down = engine.Process(A, isDown: true, timestamp: start);
                FilterDecision up = engine.Process(A, isDown: false, timestamp: start + releaseOffset);
                FilterDecision bounceDown = engine.Process(A, isDown: true, timestamp: start + bounceDownOffset);
                FilterDecision bounceUp = engine.Process(A, isDown: false, timestamp: start + bounceUpOffset);

                if (!down.Suppress && !up.Suppress &&
                    bounceDown is { Suppress: true, Chatter: not null } &&
                    bounceUp is { Suppress: true, Chatter: null })
                {
                    matchingCycles++;
                }
            }

            return matchingCycles;
        }

        Assert.Equal(cycles, Replay());
        engine.Reset();

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        long started = Stopwatch.GetTimestamp();
        int matched = Replay();
        long finished = Stopwatch.GetTimestamp();
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        double averageMicroseconds = Stopwatch.GetElapsedTime(started, finished).TotalMicroseconds / eventCount;

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{eventCount:N0} events, {allocatedBytes:N0} managed bytes, {averageMicroseconds:F3} µs/event.");
        Assert.Equal(cycles, matched);
        Assert.Equal(0, allocatedBytes);
        Assert.True(averageMicroseconds < 10, $"Expected less than 10 µs/event, measured {averageMicroseconds:F3} µs/event.");
    }

    private static long Ticks(int milliseconds) => (Stopwatch.Frequency * milliseconds + 999) / 1000;
}
