using System.Diagnostics;
using KeyGuard.App;
using Xunit;

namespace KeyGuard.Tests;

public sealed class OverlayRefreshTests
{
    [Fact]
    public void TheOverlaySlowsDownAfterASecondWithNothingLit()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(25), KeyboardOverlayWindow.FilterRefreshInterval(0));
        Assert.Equal(TimeSpan.FromMilliseconds(25),
            KeyboardOverlayWindow.FilterRefreshInterval(Stopwatch.Frequency - 1));
        Assert.Equal(TimeSpan.FromMilliseconds(100),
            KeyboardOverlayWindow.FilterRefreshInterval(Stopwatch.Frequency));
    }
}
