using System.Collections.ObjectModel;
using System.Text.Json;
using KeyGuard.App.Persistence;
using KeyGuard.App.ViewModels;
using KeyGuard.Core.Filtering;
using Xunit;

namespace KeyGuard.Tests;

public sealed class ChatterRankingTests
{
    private static readonly PhysicalKey A = new(0x1E);
    private static readonly PhysicalKey W = new(0x11);
    private static readonly PhysicalKey S = new(0x1F);

    private static long[] Gaps(params (int Gap, long Count)[] counts)
    {
        var gaps = new long[ChatterAnalysis.MaximumGapMs + 1];
        foreach (var (gap, count) in counts)
        {
            gaps[gap] = count;
        }

        return gaps;
    }

    /// <summary>A real worn A key: 14 ms blocked 54 repeats and four slower ones still got through.</summary>
    private static ChatterAnalysis WornKeys()
    {
        long[] samples = Gaps((3, 20), (7, 20), (10, 14), (15, 1), (16, 2), (18, 1), (27, 1));
        ChatterAnalysis analysis = ChatterAnalysis.Empty;
        analysis.Suggestions.Add(A, ChatterAnalysis.Suggest(samples, 1564)!.Value);
        analysis.Passed.Add(A, new PassedRepeats(ChatterAnalysis.WithoutBlocked(samples, 54), 1564));
        return analysis;
    }

    [Fact]
    public void RepeatsPastAnActiveDebounceAreSuspectedAndRaiseTheSuggestion()
    {
        ChatterAnalysis analysis = WornKeys();

        Assert.Equal(4, analysis.Suspected(A, 14));
        Assert.Equal(22, analysis.SuggestIncrease(A, 14));
        Assert.Equal("14 ms misses 4 repeats, up to 18 ms after release. Try 22 ms.", MainViewModel.DescribeChatter(analysis, A, 14));

        Assert.Equal(0, analysis.Suspected(A, 22));
        Assert.Null(analysis.SuggestIncrease(A, 22));
        Assert.Equal("The current threshold covers the chatter seen on this key.", MainViewModel.DescribeChatter(analysis, A, 22));
    }

    [Theory]
    [InlineData(2, 100, 0)]
    [InlineData(3, 3000, 3)]
    [InlineData(3, 3001, 0)]
    public void AFewRepeatsPastADebounceAreNotChatter(long count, long presses, long suspected) =>
        Assert.Equal(suspected, new PassedRepeats(Gaps((18, count)), presses).Suspected(14));

    [Fact]
    public void SlowRepeatsAloneAreNotSuspectedWithoutADebounce()
    {
        Assert.Equal(0, new PassedRepeats(Gaps((9, 4), (18, 40)), 1000).Suspected(0));
        Assert.Equal(45, new PassedRepeats(Gaps((9, 5), (18, 40)), 1000).Suspected(0));
        Assert.Equal(0, new PassedRepeats(Gaps((24, 40)), 1000).Suspected(14));
    }

    [Fact]
    public void ApplyingASuggestionDoesNotBringUpAnother()
    {
        // The 90th percentile alone gives 13 ms, which the ten slower repeats would pass.
        long[] samples = Gaps((9, 95), (19, 10));
        ChatterAnalysis analysis = ChatterAnalysis.Empty;
        analysis.Suggestions.Add(W, ChatterAnalysis.Suggest(samples, 1000)!.Value);
        analysis.Passed.Add(W, new PassedRepeats(samples, 1000));

        int applied = analysis.SuggestIncrease(W, 0)!.Value;
        Assert.Equal(23, applied);
        Assert.Null(analysis.SuggestIncrease(W, applied));
    }

    [Fact]
    public void ADebounceThatBlocksAllChatterIsNotRaised()
    {
        // The 90th percentile suggests 27 ms, but nothing within 20 ms gets past 24 ms.
        long[] samples = Gaps((9, 21), (23, 8), (30, 1));
        ChatterAnalysis analysis = ChatterAnalysis.Empty;
        analysis.Suggestions.Add(S, ChatterAnalysis.Suggest(samples, 383)!.Value);
        analysis.Passed.Add(S, new PassedRepeats(ChatterAnalysis.WithoutBlocked(samples, 8), 383));

        Assert.Equal(27, analysis.SuggestIncrease(S, 0));
        Assert.Null(analysis.SuggestIncrease(S, 24));
    }

    [Fact]
    public void KeysAreRankedByBlockedPlusPassedChatter()
    {
        ChatterAnalysis analysis = WornKeys();
        analysis.Passed.Add(W, new PassedRepeats(Gaps((8, 13)), 281));
        var totals = new Dictionary<PhysicalKey, KeyTotals> { [S] = new(900, 20), [W] = new(281, 0), [A] = new(1564, 54) };

        IReadOnlyList<RankedKey> all = ChatterRanking.Build(totals, null, analysis, key => key == A ? 14 : 0);

        Assert.Equal([A, S, W], all.Select(row => row.Key));
        Assert.Equal(new RankedKey(1, A, 1564, 54, 4, 14, 22), all[0]);
        Assert.Equal(new RankedKey(3, W, 281, 0, 13, 0, null), all[2]);
    }

    [Fact]
    public void ALimitedRangeCountsOnlyDatedRepeatsSinceTheLastReset()
    {
        ChatterAnalysis analysis = WornKeys();
        var totals = new Dictionary<PhysicalKey, KeyTotals> { [A] = new(100, 3) };

        RankedKey today = Assert.Single(ChatterRanking.Build(totals,
            new Dictionary<PhysicalKey, long[]> { [A] = Gaps((5, 9), (16, 2)) }, analysis, _ => 14));
        Assert.Equal((3, 2), (today.Blocked, today.GetsThrough));

        // Undated history from earlier versions.
        Assert.Equal(0, Assert.Single(ChatterRanking.Build(totals, new Dictionary<PhysicalKey, long[]>(), analysis, _ => 14)).GetsThrough);
        // The day includes repeats from before a reset.
        analysis.Passed[A] = new PassedRepeats(Gaps(), 0);
        Assert.Equal(0, Assert.Single(ChatterRanking.Build(totals,
            new Dictionary<PhysicalKey, long[]> { [A] = Gaps((16, 2)) }, analysis, _ => 14)).GetsThrough);
    }

    [Fact]
    public void TheBounceRateCountsBlockedAndPassedChatter()
    {
        ChatterAnalysis analysis = WornKeys();
        var totals = new Dictionary<PhysicalKey, KeyTotals> { [A] = new(1564, 54) };

        Assert.Equal(58 / 1564d, Assert.Single(ChatterRanking.Build(totals, null, analysis, _ => 14)).Rate);
        // A debounce that covers every repeat leaves only the blocked ones.
        Assert.Equal(54 / 1564d, Assert.Single(ChatterRanking.Build(totals, null, analysis, _ => 22)).Rate);
        Assert.Equal(0, ChatterRanking.Rate(0, 5));
    }

    [Fact]
    public void RankingRowsAreReusedAndHealthyKeysAreHidden()
    {
        var rows = new ObservableCollection<RankingRow>();
        MainViewModel.UpdateRanking(rows, [new(1, A, 100, 5, 0, 14, null), new(2, S, 100, 0, 0, 20, null), new(3, W, 100, 0, 0, 0, null)]);
        Assert.Equal([A, S], rows.Select(row => row.Values.Key));
        RankingRow first = rows[0];

        MainViewModel.UpdateRanking(rows, [new(1, W, 100, 0, 9, 0, 20), new(2, A, 101, 6, 0, 14, null)]);
        Assert.Same(first, rows[0]);
        Assert.Equal(6, first.Blocked);
        Assert.Equal([A, W], rows.Select(row => row.Values.Key));
        Assert.Equal("Apply 20 ms", rows[1].ActionText);
    }

    [Fact]
    public void HealthyKeysInheritingProfileDefaultAreHiddenFromRanking()
    {
        var rows = new ObservableCollection<RankingRow>();
        // S has a per-key override (40 ms vs 15 ms default), W only inherits the 15 ms default with no chatter.
        MainViewModel.UpdateRanking(rows,
            [new(1, A, 100, 5, 0, 15, null), new(2, S, 100, 0, 0, 40, null), new(3, W, 100, 0, 0, 15, null)],
            key => key == S);

        Assert.Equal([A, S], rows.Select(row => row.Values.Key));
    }

    [Fact]
    public void VisibleRankingRowsAreNumberedWithoutGaps()
    {
        var rows = new ObservableCollection<RankingRow>();
        MainViewModel.UpdateRanking(rows, [new(1, A, 100, 5, 0, 14, null), new(2, W, 100, 0, 0, 0, null), new(3, S, 100, 0, 0, 20, null)]);

        Assert.Equal([(A, 1), (S, 2)], rows.Select(row => (row.Values.Key, row.Rank)));
    }

    [Fact]
    public void ReportIncludesTheRanking()
    {
        IReadOnlyList<RankedKey> ranking = [new(1, A, 1564, 54, 4, 14, 22), new(2, S, 10, 0, 0, 0, null)];
        SwitchHealthReport report = SwitchHealthReport.Create("Work", "All Time", null, ranking, new Dictionary<PhysicalKey, SwitchChange>
        {
            [A] = new(1, new DateTimeOffset(2026, 12, 31, 5, 55, 0, TimeSpan.FromHours(9)), DateTimeOffset.UnixEpoch, A, new PhysicalKey(0x49, true))
        });
        string path = Path.GetTempFileName();
        try
        {
            report.Save(path, csv: true);
            string[] lines = File.ReadAllLines(path);
            Assert.EndsWith("Presses,Blocked,Bounce rate %,Debounce ms,Rank,Gets through,Suggested debounce ms,Switch changed UTC,Switch from", lines[0]);
            Assert.EndsWith(",1564,54,3.71,14,1,4,22,2026-12-30T20:55:00.0000000+00:00,\"PgUp\"", lines[1]);
            Assert.EndsWith(",10,0,0.00,0,2,0,,,", lines[2]);

            report.Save(path, csv: false);
            using JsonDocument json = JsonDocument.Parse(File.ReadAllText(path));
            JsonElement first = json.RootElement.GetProperty("keys")[0];
            Assert.Equal(4, first.GetProperty("getsThrough").GetInt64());
            Assert.Equal(22, first.GetProperty("suggestedDebounceMs").GetInt32());
            Assert.Equal("PgUp", first.GetProperty("switchFrom").GetString());
            Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("keys")[1].GetProperty("switchChangedUtc").ValueKind);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
