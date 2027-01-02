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

public sealed class SwitchChangeTests : IDisposable
{
    private static readonly PhysicalKey A = new(0x1E);
    private static readonly PhysicalKey S = new(0x1F);
    private static readonly PhysicalKey PgUp = new(0x49, true);
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("KeyGuard-Tests-");
    private readonly TelemetryStore _store;
    private int _batch;

    public SwitchChangeTests()
    {
        _store = new TelemetryStore(_directory.FullName);
        _store.Initialize();
    }

    [Fact]
    public void ASwapStartsNewCountsForBothKeysInEveryProfileAndKeepsTheOldOnes()
    {
        Append("typing", 0, [new(A, 1000, 180), new(PgUp, 3, 0), new(S, 50, 2)], Passed(A, 15, 20));
        Append("gaming", 0, [new(A, 40, 0)]);
        Append("typing", 2, [new(A, 700, 1), new(PgUp, 190, 48), new(S, 10, 0)], Passed(PgUp, 16, 6));

        _store.RecordSwitchChange(A, PgUp, Start.AddDays(1));

        Dictionary<PhysicalKey, KeyTotals> typing = _store.ReadTotals("typing", since: null);
        Assert.Equal(new KeyTotals(700, 1), typing[A]);
        Assert.Equal(new KeyTotals(190, 48), typing[PgUp]);
        Assert.Equal(new KeyTotals(60, 2), typing[S]);
        Assert.Equal(new KeyTotals(1003, 180), _store.ReadEarlierTotals("typing", since: null));
        Assert.False(_store.ReadTotals("gaming", since: null).ContainsKey(A));

        IReadOnlyList<SwitchPeriod> periods = _store.ReadSwitchPeriods("typing", A);
        Assert.Equal([(700, 1, 0), (1000, 180, 20)], periods.Select(period => (period.Presses, period.Blocked, period.GotThrough)));
        Assert.Equal(PgUp, periods[0].StartedBy!.SourceOf(A));
        Assert.Equal(A, periods[0].StartedBy!.SourceOf(PgUp));
        Assert.Null(periods[1].StartedBy);
        Assert.Empty(_store.ReadSwitchPeriods("typing", S));
    }

    [Fact]
    public void ADateRangeAfterTheChangeIsNotShortenedAndOneBeforeItIs()
    {
        Append("typing", 0, [new(A, 10, 0)], Passed(A, 5, 2));
        Append("typing", 2, [new(A, 20, 0)], Passed(A, 6, 3));
        Append("typing", 4, [new(A, 30, 0)], Passed(A, 7, 4));
        _store.RecordSwitchChange(A, null, Start.AddDays(1));

        Assert.Equal(50, _store.ReadTotals("typing", Start.AddDays(-1))[A].Presses);
        Assert.Equal(30, _store.ReadTotals("typing", Start.AddDays(3))[A].Presses);
        Assert.Equal(new KeyTotals(10, 0), _store.ReadEarlierTotals("typing", Start.AddDays(-1)));
        Assert.Equal(new KeyTotals(0, 0), _store.ReadEarlierTotals("typing", Start.AddDays(3)));
        long[] passed = _store.ReadPassedRepeats("typing", Start.AddDays(-1))[A];
        Assert.Equal((0, 3, 4), (passed[5], passed[6], passed[7]));
    }

    [Fact]
    public void TheHistogramStartsWhenTheChangeIsRecorded()
    {
        Append("typing", 0, [new(A, 10, 0)], Passed(A, 9, 5));
        _store.RecordSwitchChange(A, null, Start.AddDays(1));
        Assert.Equal(0, _store.ReadIntervalCounts("typing", A).Sum());

        Append("typing", 2, [new(A, 10, 0)], [.. Passed(A, 9, 2), .. Passed(A, 80, 1)]);
        long[] counts = _store.ReadIntervalCounts("typing", A);
        Assert.Equal((2, 1, 3), (counts[9], counts[80], counts.Sum()));
    }

    [Fact]
    public void AnOlderChangeCanBeRecordedAfterANewerOne()
    {
        Append("typing", 0, [new(A, 10, 1)], Passed(A, 9, 5));
        Append("typing", 2, [new(A, 20, 2)]);
        _store.RecordSwitchChange(A, PgUp, Start.AddDays(3));
        Append("typing", 4, [new(A, 30, 3)], [.. Passed(A, 9, 1), .. Passed(A, 70, 2)]);
        _store.RecordSwitchChange(A, null, Start.AddDays(1));

        Assert.Equal(PgUp, _store.ReadCurrentSwitches()[A].Other);
        Assert.Equal([A, PgUp], _store.ReadCurrentSwitches().Keys.OrderBy(KeyAddress.Encode));
        Assert.Equal([30, 20, 10], _store.ReadSwitchPeriods("typing", A).Select(period => period.Presses));
        Assert.Equal(new KeyTotals(30, 3), _store.ReadTotals("typing", since: null)[A]);
        long[] counts = _store.ReadIntervalCounts("typing", A);
        Assert.Equal((1, 2), (counts[9], counts[70]));
    }

    [Fact]
    public void SuggestionsAndWarningsComeOnlyFromTheCurrentSwitch()
    {
        Append("typing", 0, [new(A, 1000, 0)], Passed(A, 8, 30));
        Assert.True(_store.ReadChatterAnalysis("typing").Suspected(A, 0) > 0);

        _store.RecordSwitchChange(A, PgUp, Start.AddDays(1));
        ChatterAnalysis healthy = _store.ReadChatterAnalysis("typing");
        Assert.Equal(0, healthy.Suspected(A, 0));
        Assert.Null(healthy.SuggestIncrease(A, 0));

        Append("typing", 2, [new(PgUp, 100, 0)], Passed(PgUp, 8, 20));
        ChatterAnalysis moved = _store.ReadChatterAnalysis("typing");
        Assert.Equal(12, moved.SuggestIncrease(PgUp, 0));
        Assert.Equal(20, moved.Suspected(PgUp, 0));
    }

    [Fact]
    public void AChangeRecordedLateStillFindsTheChatterSinceItsDate()
    {
        Append("typing", 0, [new(A, 1000, 0)], Passed(A, 4, 9));
        Append("typing", 2, [new(A, 100, 0)], Passed(A, 8, 20));
        _store.RecordSwitchChange(A, null, Start.AddDays(1));

        ChatterAnalysis analysis = _store.ReadChatterAnalysis("typing");
        Assert.Equal(new DebounceSuggestion(8, 20), analysis.Suggestions[A]);
        Assert.Equal(20, analysis.Suspected(A, 0));
    }

    [Fact]
    public void AResetAfterTheChangeStillStartsAFreshSuggestion()
    {
        _store.RecordSwitchChange(A, null, Start.AddDays(1));
        Append("typing", 2, [new(A, 100, 0)], Passed(A, 8, 20));
        Assert.NotNull(_store.ReadChatterAnalysis("typing").SuggestIncrease(A, 0));

        _store.ResetSuggestion("typing", A);

        Assert.Null(_store.ReadChatterAnalysis("typing").SuggestIncrease(A, 0));
        Assert.Equal(100, _store.ReadTotals("typing", since: null)[A].Presses);
    }

    [Fact]
    public void UndoingAChangeJoinsTheCountsAgain()
    {
        Append("typing", 0, [new(A, 1000, 180)], Passed(A, 8, 30));
        ChatterAnalysis before = _store.ReadChatterAnalysis("typing");
        _store.RecordSwitchChange(A, PgUp, Start.AddDays(1));
        Append("typing", 2, [new(A, 10, 1)]);
        _ = _store.ReadChatterAnalysis("typing");

        _store.DeleteSwitchChange(_store.ReadSwitchPeriods("typing", A)[0].StartedBy!.Id);

        Assert.Empty(_store.ReadSwitchPeriods("typing", A));
        Assert.Empty(_store.ReadSwitchPeriods("typing", PgUp));
        Assert.Equal(new KeyTotals(1010, 181), _store.ReadTotals("typing", since: null)[A]);
        Assert.Equal(30, _store.ReadIntervalCounts("typing", A)[8]);
        Assert.Equal(before.Suggestions[A], _store.ReadChatterAnalysis("typing").Suggestions[A]);
    }

    [Fact]
    public void ChangesSurviveReopeningAndClearingHistoryKeepsTheChangeButNotTheCounts()
    {
        Append("typing", 0, [new(A, 1000, 180)], Passed(A, 8, 30));
        _store.RecordSwitchChange(A, PgUp, Start.AddDays(1));
        var reopened = new TelemetryStore(_directory.FullName);
        reopened.Initialize();
        Assert.Equal(1000, reopened.ReadSwitchPeriods("typing", A)[1].Presses);

        reopened.DeleteKeyHistory("typing", A);
        reopened.Append(new TelemetryBatch("after", "typing", Start.AddDays(2), [new(A, 5, 0)], Passed(A, 8, 3)));

        Assert.Equal([5, 0], reopened.ReadSwitchPeriods("typing", A).Select(period => period.Presses));
        Assert.Equal(3, reopened.ReadIntervalCounts("typing", A)[8]);
    }

    [Fact]
    public void TheHistoryListsEachSwitchNewestFirstWithATotal()
    {
        var swap = new SwitchChange(1, Local(2026, 12, 31, 5, 55), Local(2027, 1, 3, 9, 0), A, PgUp);
        IReadOnlyList<SwitchHistoryRow> rows = MainViewModel.BuildSwitchHistory(
            [new(swap, null, 881, 1, 0), new(null, swap.ChangedAt, 1027, 185, 39)], A, 0, Local(2027, 1, 3, 9, 0));

        Assert.Equal(["Since Dec 31", "Before", "Total"], rows.Select(row => row.Period));
        Assert.Equal("Switch from PgUp", rows[0].Source);
        Assert.Equal($"{224 / 1027d:P1}", rows[1].Rate);
        Assert.Equal(("1,908", "186"), (rows[2].Presses, rows[2].Blocked));
        Assert.Equal("—", MainViewModel.BuildSwitchHistory([new(swap, null, 0, 0, 0), new(null, swap.ChangedAt, 0, 0, 0)],
            PgUp, 0, Local(2027, 1, 3, 9, 0))[0].Rate);
        Assert.Empty(MainViewModel.BuildSwitchHistory([], A, 0, Local(2027, 1, 3, 9, 0)));
    }

    [Fact]
    public void TheDebounceMovesWithTheSwitchInEveryProfile()
    {
        KeyboardProfile typing = Profile("Typing", 15, (A, 50));
        KeyboardProfile gaming = Profile("Gaming", 0, (A, 4), (PgUp, 9));
        KeyboardProfile other = Profile("Other", 3);

        SwitchChangeDraft.MoveOverrides([typing, gaming, other], A, PgUp);

        Assert.Equal((15, 50), (typing.GetThreshold(A), typing.GetThreshold(PgUp)));
        Assert.False(typing.KeyThresholdsMs.ContainsKey(KeyAddress.Format(A)));
        Assert.Equal((9, 4), (gaming.GetThreshold(A), gaming.GetThreshold(PgUp)));
        Assert.Empty(other.KeyThresholdsMs);

        SwitchChangeDraft.MoveOverrides([typing, gaming], PgUp, null);
        Assert.Equal((15, 0), (typing.GetThreshold(PgUp), gaming.GetThreshold(PgUp)));
        Assert.Equal(9, gaming.GetThreshold(A));
    }

    [Fact]
    public void TheDraftChecksTheKeyAndTheTime()
    {
        KeyboardProfile typing = Profile("Typing", 15, (A, 50));
        var draft = new SwitchChangeDraft(A, KeyboardLayouts.Presets[4], typing, [typing], () => new DateTime(2027, 1, 3, 9, 30, 20));
        Assert.Equal("09:30", draft.Time);
        Assert.DoesNotContain(draft.OtherKeys, choice => choice.Key == A);
        Assert.Equal(draft.OtherKeys.Count, draft.OtherKeys.Select(choice => choice.Name).Distinct().Count());

        Assert.False(draft.TryRead(out _, out _));
        Assert.Contains("swapped A with", draft.Error);

        draft.OtherKey = draft.OtherKeys.First(choice => choice.Key == PgUp);
        Assert.Equal("A 50 → 15 ms, PgUp 15 → 50 ms.", draft.DebounceText);
        Assert.True(draft.TryRead(out PhysicalKey? other, out DateTimeOffset changedAt));
        Assert.Equal(PgUp, other);
        Assert.Equal(Local(2027, 1, 3, 9, 30), changedAt);

        foreach (string wrong in new[] { "", "25:00", "1775", "noon" })
        {
            draft.Time = wrong;
            Assert.False(draft.TryRead(out _, out _));
            Assert.Contains("hours and minutes", draft.Error);
        }
        draft.Time = "931";
        Assert.False(draft.TryRead(out _, out _));
        Assert.Contains("future", draft.Error);

        draft.Date = new DateTime(2026, 12, 31);
        draft.Time = "555";
        draft.Kind = 1;
        Assert.True(draft.TryRead(out other, out changedAt));
        Assert.Null(other);
        Assert.Equal(Local(2026, 12, 31, 5, 55), changedAt);
        Assert.Equal("05:55", draft.Time);
        Assert.Equal("A 50 → 15 ms.", draft.DebounceText);
        Assert.False(draft.HasError);
    }

    private static KeyboardProfile Profile(string name, int defaultMs, params (PhysicalKey Key, int Ms)[] overrides) => new()
    {
        Name = name,
        DefaultThresholdMs = defaultMs,
        KeyThresholdsMs = overrides.ToDictionary(item => KeyAddress.Format(item.Key), item => item.Ms)
    };

    private static DateTimeOffset Local(int year, int month, int day, int hour, int minute) =>
        new(new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Local));

    private void Append(string profile, int day, KeyPressCounts[] counts, KeyInterval[]? intervals = null) =>
        _store.Append(new TelemetryBatch($"batch-{++_batch}", profile, Start.AddDays(day), counts, intervals ?? []));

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
