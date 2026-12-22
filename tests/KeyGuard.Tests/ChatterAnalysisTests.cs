using KeyGuard.App.Persistence;
using Xunit;

namespace KeyGuard.Tests;

public sealed class ChatterAnalysisTests
{
    private static long[] Samples(params (int Gap, long Count)[] counts)
    {
        var samples = new long[ChatterAnalysis.MaximumGapMs + 1];
        foreach (var (gap, count) in counts)
        {
            samples[gap] = count;
        }

        return samples;
    }

    [Fact]
    public void FastDoubleTapsAloneAreNotChatter() =>
        Assert.Null(ChatterAnalysis.Suggest(Samples((3, 1), (24, 40), (30, 60), (35, 90)), presses: 1_000));

    [Theory]
    [InlineData(4, 100, false)]
    [InlineData(5, 100, true)]
    [InlineData(5, 5_000, true)]
    [InlineData(5, 5_001, false)]
    public void BouncesMustBeRepeatedAndCommonEnough(long bounces, long presses, bool chatter) =>
        Assert.Equal(chatter, ChatterAnalysis.Suggest(Samples((10, bounces)), presses) is not null);

    [Fact]
    public void LongerGapsRaiseTheSuggestionOnlyWhenChatterOutnumbersThem()
    {
        Assert.Equal(new DebounceSuggestion(28, 40), ChatterAnalysis.Suggest(Samples((4, 40), (28, 20)), 1_000));
        Assert.Equal(new DebounceSuggestion(4, 40), ChatterAnalysis.Suggest(Samples((4, 40), (28, 21)), 1_000));
    }
}
