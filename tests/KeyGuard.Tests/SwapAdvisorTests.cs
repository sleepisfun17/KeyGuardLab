using System.Diagnostics;
using KeyGuard.App.Models;
using KeyGuard.App.Persistence;
using KeyGuard.App.ViewModels;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Telemetry;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KeyGuard.Tests;

public sealed class SwapAdvisorTests : IDisposable
{
    private static readonly PhysicalKey A = new(0x1E);
    private static readonly PhysicalKey L = new(0x26);
    private static readonly PhysicalKey PgUp = new(0x49, true);
    private static readonly PhysicalKey Home = new(0x47, true);
    private static readonly PhysicalKey End = new(0x4F, true);
    private static readonly PhysicalKey PgDn = new(0x51, true);
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly SwitchChange Swap = new(1, Start, Start, A, PgUp);
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("KeyGuard-Tests-");

    [Theory]
    [InlineData(870, 23, true)]
    [InlineData(190, 54, true)]
    [InlineData(200, 9, false)] // Too few to be sure.
    [InlineData(5000, 20, false)] // Too rare to follow with a swap.
    [InlineData(0, 0, false)]
    public void OnlyClearRepeatedChatterIsWorthASwap(long presses, long chatter, bool expected) =>
        Assert.Equal(expected, SwapAdvisor.NeedsTest(new KeyUse(presses, presses, chatter)));

    [Fact]
    public void SuggestionsAreRareHealthyAndSafeToTap()
    {
        var use = new Dictionary<PhysicalKey, KeyUse>
        {
            [new(0x39)] = new(50_000, 50_000, 0),
            [L] = new(1301, 870, 23),
            [PgUp] = new(190, 190, 54),
            [Home] = new(39, 39, 0),
            [End] = new(35, 35, 0),
            [PgDn] = new(44, 44, 0)
        };
        Assert.Equal([End, Home, PgDn], SwapAdvisor.Suggest(L, KeyboardLayouts.Presets[4], use));

        // A key in daily use is a poor place for a bad switch.
        use[End] = new(9000, 9000, 0);
        IReadOnlyList<PhysicalKey> typing = SwapAdvisor.Suggest(L, KeyboardLayouts.Presets[4], use);
        Assert.Equal([Home, PgDn], typing.Take(2));
        Assert.DoesNotContain(End, typing);
    }

    [Fact]
    public void KeysThatActOnWindowsOrAreWideAreNeverSuggested()
    {
        string[] never = ["Esc", "Tab", "Caps", "Backspace", "Enter", "Space", "L Shift", "R Shift", "Ctrl", "Win", "Alt", "Menu",
            "Ins", "Del", "PrtSc", "ScrLk", "Num", "F1", "F4", "F5", "F11", "F12", "\\"];
        foreach (KeyboardLayout layout in KeyboardLayouts.Presets)
        {
            // Everything is unused, so mark each suggestion as busy until no more come.
            var use = new Dictionary<PhysicalKey, KeyUse> { [A] = new(100, 100, 50) };
            while (SwapAdvisor.Suggest(A, layout, use) is { Count: > 0 } next)
            {
                foreach (PhysicalKey key in next)
                {
                    Assert.DoesNotContain(KeyboardLayouts.LabelFor(key), never);
                    use[key] = new(1, 1, 1);
                }
            }
        }
    }

    [Theory]
    [InlineData(926, 1, 190, 54, SwapOutcome.FollowedSwitch)]
    [InlineData(400, 80, 120, 0, SwapOutcome.StayedOnKey)]
    [InlineData(926, 1, 190, 0, SwapOutcome.Gone)]
    [InlineData(400, 80, 190, 54, SwapOutcome.Both)]
    [InlineData(926, 1, 40, 2, SwapOutcome.Waiting)]
    [InlineData(926, 1, 40, 12, SwapOutcome.FollowedSwitch)] // Ten repeats are already clear.
    [InlineData(20, 0, 190, 54, SwapOutcome.Waiting)]
    public void TheResultSaysWhereTheChatterWent(long keyPresses, long keyChatter, long otherPresses, long otherChatter, object expected)
    {
        SwapResult result = SwapAdvisor.Evaluate(new SwapTest(Swap, Use(1027, 224), Use(keyPresses, keyChatter), default, Use(otherPresses, otherChatter)));
        Assert.Equal((SwapOutcome)expected, result.Outcome);
        Assert.Equal((A, PgUp), (result.Key, result.Other));
    }

    [Fact]
    public void TheResultIsTheSameWhicheverKeyTheSwapWasRecordedFrom()
    {
        SwapResult result = SwapAdvisor.Evaluate(new SwapTest(Swap with { Key = PgUp, Other = A }, default, Use(190, 54), Use(1027, 224), Use(926, 1)));
        Assert.Equal((SwapOutcome.FollowedSwitch, A, PgUp), (result.Outcome, result.Key, result.Other));
    }

    [Fact]
    public void RareChatterNeedsMorePresses()
    {
        SwapResult result = SwapAdvisor.Evaluate(new SwapTest(Swap, Use(1000, 20), Use(600, 0), default, Use(120, 0)));
        Assert.Equal(SwapOutcome.Waiting, result.Outcome);
        Assert.Equal((PgUp, 380L), Assert.Single(result.Waiting));
        Assert.Contains("380 more on PgUp", SwapCard.ForTest(new SwapTest(Swap, Use(1000, 20), Use(600, 0), default, Use(120, 0))).Text);
    }

    [Fact]
    public void WithoutChatterFromBeforeTheSwapTheSwitchIsNotBlamed()
    {
        var test = new SwapTest(Swap, default, Use(926, 1), default, Use(190, 54));
        SwapResult result = SwapAdvisor.Evaluate(test);
        Assert.Equal((SwapOutcome.OneKeyUnknownBefore, PgUp, A), (result.Outcome, result.Key, result.Other));
        Assert.Equal("Only PgUp chatters now", SwapCard.ForTest(test).Title);
    }

    [Fact]
    public void TheTestUsesAllProfilesAndEndsWhenEitherKeyChangesAgain()
    {
        var store = new TelemetryStore(_directory.FullName);
        store.Initialize();
        store.Append(new TelemetryBatch("1", "typing", Start, [new(A, 500, 100)], Passed(A, 15, 4)));
        store.Append(new TelemetryBatch("2", "gaming", Start, [new(A, 50, 0)], []));
        store.RecordSwitchChange(A, PgUp, Start.AddDays(1));
        store.Append(new TelemetryBatch("3", "typing", Start.AddDays(2), [new(A, 90, 0), new(PgUp, 100, 30)], Passed(PgUp, 16, 2)));
        store.Append(new TelemetryBatch("4", "gaming", Start.AddDays(2), [new(A, 60, 1)], []));

        SwapTest test = Assert.IsType<SwapTest>(store.ReadSwapTest(PgUp));
        Assert.Equal(test, store.ReadSwapTest(A));
        Assert.Equal((Use(550, 104), Use(150, 1), Use(0, 0), Use(100, 32)), (test.KeyBefore, test.KeyAfter, test.OtherBefore, test.OtherAfter));
        Assert.Equal(new KeyUse(700, 150, 1), store.ReadKeyUse()[A]);
        Assert.Equal(new KeyUse(100, 100, 32), store.ReadKeyUse()[PgUp]);
        Assert.Null(store.ReadSwapTest(L));

        store.RecordSwitchChange(PgUp, null, Start.AddDays(3));
        Assert.Null(store.ReadSwapTest(A));
        Assert.Null(store.ReadSwapTest(PgUp));
    }

    private static KeyUse Use(long presses, long chatter) => new(presses, presses, chatter);

    private static KeyInterval[] Passed(PhysicalKey key, int ms, int count) =>
        Enumerable.Repeat(new KeyInterval(key, Stopwatch.Frequency * ms / 1000, false), count).ToArray();

    public void Dispose()
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(_directory.FullName, "health.db"),
            DefaultTimeout = 3
        }.ToString());
        SqliteConnection.ClearPool(db);
        _directory.Delete(recursive: true);
    }
}
