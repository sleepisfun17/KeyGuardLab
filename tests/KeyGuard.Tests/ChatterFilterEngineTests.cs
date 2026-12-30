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
    public void BounceGapSuppressesDownPairedUpAndImmediateFollowUpBounce(int gapMilliseconds)
    {
        int thresholdMilliseconds = gapMilliseconds + 2;
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: thresholdMilliseconds);
        long release = Ticks(10);
        long gap = Ticks(gapMilliseconds);

        Assert.False(engine.Process(A, isDown: true, timestamp: 0).Suppress);
        Assert.False(engine.Process(A, isDown: false, timestamp: release).Suppress);

        FilterDecision bounce = engine.Process(A, isDown: true, timestamp: release + gap);
        Assert.True(bounce.Suppress);
        Assert.Equal(new ChatterSample(A, release + gap, gap), bounce.Chatter);
        long bounceReleaseTime = release + gap + Ticks(1);
        FilterDecision bounceRelease = engine.Process(A, isDown: false, timestamp: bounceReleaseTime);
        Assert.True(bounceRelease.Suppress);
        Assert.Null(bounceRelease.Chatter);

        FilterDecision followUp = engine.Process(A, isDown: true, timestamp: bounceReleaseTime + Ticks(1));
        Assert.True(followUp.Suppress);
        Assert.Equal(new ChatterSample(A, bounceReleaseTime + Ticks(1), Ticks(1)), followUp.Chatter);
        long followUpReleaseTime = bounceReleaseTime + Ticks(2);
        Assert.True(engine.Process(A, isDown: false, timestamp: followUpReleaseTime).Suppress);

        Assert.False(engine.Process(A, isDown: true, timestamp: followUpReleaseTime + Ticks(thresholdMilliseconds)).Suppress);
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
        Assert.False(engine.Process(A, isDown: true, timestamp: Ticks(61)).Suppress);
        Assert.False(engine.Process(A, isDown: false, timestamp: Ticks(66)).Suppress);
    }

    [Fact]
    public void ReleaseChatterAfterHeldSuppressedPressIsBlocked()
    {
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: 35);

        // Make-bounce on press: initial down, brief contact break, then re-closed and held past the threshold.
        Assert.False(engine.Process(A, isDown: true, timestamp: 0).Suppress);
        Assert.False(engine.Process(A, isDown: false, timestamp: Ticks(2)).Suppress);
        FilterDecision makeBounce = engine.Process(A, isDown: true, timestamp: Ticks(8));
        Assert.True(makeBounce.Suppress);
        Assert.Equal(new ChatterSample(A, Ticks(8), Ticks(6)), makeBounce.Chatter);

        // Key is released 70 ms later (past the 35 ms window from the 2 ms break), then chatters 2 ms after release.
        Assert.True(engine.Process(A, isDown: false, timestamp: Ticks(78)).Suppress);
        FilterDecision releaseBounce = engine.Process(A, isDown: true, timestamp: Ticks(80));
        Assert.True(releaseBounce.Suppress);
        Assert.Equal(new ChatterSample(A, Ticks(80), Ticks(2)), releaseBounce.Chatter);
        Assert.True(engine.Process(A, isDown: false, timestamp: Ticks(81)).Suppress);

        // Next intentional press after the threshold from the last release passes.
        Assert.False(engine.Process(A, isDown: true, timestamp: Ticks(116)).Suppress);
        Assert.False(engine.Process(A, isDown: false, timestamp: Ticks(150)).Suppress);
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
    public void ApplyThresholdsUpdatesDefaultLiveWhilePreservingOverrides()
    {
        var c = new PhysicalKey(0x2E);
        var profile = new KeyGuard.Core.Profiles.KeyboardProfile
        {
            DefaultThresholdMs = 0,
            KeyThresholdsMs =
            {
                [KeyGuard.Core.Profiles.KeyAddress.Format(A)] = 50,
                [KeyGuard.Core.Profiles.KeyAddress.Format(B)] = 0
            }
        };
        ChatterFilterEngine engine = profile.CreateEngine();

        // Update default to 20 ms while running: C inherits 20 ms, A keeps 50 ms, B keeps its 0 ms override.
        profile.DefaultThresholdMs = 20;
        profile.ApplyThresholds(engine);

        engine.Process(c, isDown: true, timestamp: 0);
        engine.Process(c, isDown: false, timestamp: Ticks(10));
        Assert.True(engine.Process(c, isDown: true, timestamp: Ticks(25)).Suppress);
        Assert.True(engine.Process(c, isDown: false, timestamp: Ticks(26)).Suppress);
        Assert.False(engine.Process(c, isDown: true, timestamp: Ticks(46)).Suppress);

        engine.Process(A, isDown: true, timestamp: 0);
        engine.Process(A, isDown: false, timestamp: Ticks(10));
        Assert.True(engine.Process(A, isDown: true, timestamp: Ticks(45)).Suppress);

        engine.Process(B, isDown: true, timestamp: 0);
        engine.Process(B, isDown: false, timestamp: Ticks(4));
        Assert.False(engine.Process(B, isDown: true, timestamp: Ticks(5)).Suppress);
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

    [Theory]
    [InlineData(0x1D, false)]
    [InlineData(0x1D, true)]
    [InlineData(0x2A, false)]
    [InlineData(0x36, false)]
    [InlineData(0x38, true)]
    public void HeldModifierIsRestoredWhenTheDebounceWindowEnds(int scanCode, bool isExtended)
    {
        var key = new PhysicalKey((ushort)scanCode, isExtended);
        ChatterFilterEngine engine = BounceAndHold(key);
        var sent = new List<(PhysicalKey, bool)>();
        bool Send(PhysicalKey k, bool down) { sent.Add((k, down)); return true; }

        Assert.True(engine.RestoreHeldKeys(Ticks(49), Send));
        Assert.Empty(sent);
        Assert.False(engine.RestoreHeldKeys(Ticks(50), Send));
        Assert.Equal((key, true), Assert.Single(sent));

        Assert.False(engine.RestoreHeldKeys(Ticks(900), Send));
        Assert.Single(sent);
        Assert.False(engine.Process(key, isDown: false, timestamp: Ticks(901)).Suppress);
    }

    [Fact]
    public void HeldCharacterWaitsForTheRepeatDelaySoANormalTapIsNotDuplicated()
    {
        ChatterFilterEngine engine = BounceAndHold(A);
        engine.HeldRestoreDelayTicks = Ticks(500);
        int sent = 0;
        bool Send(PhysicalKey key, bool down) { sent++; return true; }

        Assert.True(engine.RestoreHeldKeys(Ticks(150), Send));
        Assert.True(engine.Process(A, isDown: false, timestamp: Ticks(151)).Suppress);
        Assert.False(engine.RestoreHeldKeys(Ticks(2000), Send));
        Assert.Equal(0, sent);

        engine = BounceAndHold(A);
        Assert.False(engine.Process(B, isDown: true, timestamp: Ticks(100)).Suppress);
        Assert.False(engine.RestoreHeldKeys(Ticks(2000), Send));
        Assert.Equal(1, sent);
        Assert.False(engine.Process(A, isDown: false, timestamp: Ticks(2001)).Suppress);
    }

    [Fact]
    public void WindowsRepeatCancelsTheRestore()
    {
        ChatterFilterEngine engine = BounceAndHold(A);
        Assert.False(engine.Process(A, isDown: true, timestamp: Ticks(400)).Suppress);
        Assert.False(engine.RestoreHeldKeys(Ticks(2000), (_, _) => throw new InvalidOperationException()));
    }

    [Theory]
    [InlineData(0x3A)]
    [InlineData(0x45)]
    [InlineData(0x46)]
    public void HeldLockKeyIsNotRestored(int scanCode)
    {
        ChatterFilterEngine engine = BounceAndHold(new PhysicalKey((ushort)scanCode));
        Assert.False(engine.RestoreHeldKeys(Ticks(5000), (_, _) => throw new InvalidOperationException()));
    }

    [Fact]
    public void ReleaseWhileRestoringDoesNotLeaveTheKeyDown()
    {
        var control = new PhysicalKey(0x1D);
        ChatterFilterEngine engine = BounceAndHold(control);
        var sent = new List<bool>();
        engine.RestoreHeldKeys(Ticks(50), (key, down) =>
        {
            sent.Add(down);
            if (down)
            {
                Assert.False(engine.Process(key, isDown: false, timestamp: Ticks(50)).Suppress);
            }

            return true;
        });
        Assert.Equal([true, false], sent);
    }

    [Fact]
    public void RejectedRestoreIsNotRetriedAndKeepsTheReleaseSuppressed()
    {
        var control = new PhysicalKey(0x1D);
        ChatterFilterEngine engine = BounceAndHold(control);
        int attempts = 0;
        bool Reject(PhysicalKey key, bool down) { attempts++; return false; }

        Assert.False(engine.RestoreHeldKeys(Ticks(50), Reject));
        Assert.False(engine.RestoreHeldKeys(Ticks(60), Reject));
        Assert.Equal(1, attempts);
        Assert.True(engine.Process(control, isDown: false, timestamp: Ticks(70)).Suppress);
    }

    // Down at 0, up at 10, then a blocked down at 14 that stays held. The window ends at 50.
    private static ChatterFilterEngine BounceAndHold(PhysicalKey key)
    {
        var engine = new ChatterFilterEngine(defaultThresholdMilliseconds: 40);
        engine.Process(key, isDown: true, timestamp: 0);
        engine.Process(key, isDown: false, timestamp: Ticks(10));
        Assert.True(engine.Process(key, isDown: true, timestamp: Ticks(14)).Suppress);
        return engine;
    }

    private static long Ticks(int milliseconds) => (Stopwatch.Frequency * milliseconds + 999) / 1000;
}
