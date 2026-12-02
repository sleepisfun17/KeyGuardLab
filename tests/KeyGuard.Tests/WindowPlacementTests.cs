using KeyGuard.App.Models;
using KeyGuard.Core.Windows;
using Xunit;

namespace KeyGuard.Tests;

public sealed class WindowPlacementTests
{
    private static readonly DesktopMonitor Primary = new("Primary", new(0, 0, 1920, 1040), IsPrimary: true);
    private static readonly DesktopMonitor Secondary = new("Secondary", new(-1600, 0, 1600, 860), IsPrimary: false);

    [Fact]
    public void RestoreKeepsNormalBoundsOnTheSameMonitor()
    {
        var original = new DesktopBounds(-1500, 70, 1100, 700);
        var saved = WindowPlacement.Capture(Secondary, original);

        var (monitor, bounds) = saved.FitTo([Primary, Secondary]);

        Assert.Equal(Secondary, monitor);
        Assert.Equal(original, bounds);
    }

    [Fact]
    public void RepositionedMonitorKeepsTheSavedRelativeOffset()
    {
        var saved = WindowPlacement.Capture(Secondary, new(-1500, 70, 1100, 700));
        var moved = Secondary with { WorkArea = new DesktopBounds(1920, -100, 1600, 860) };

        var (monitor, bounds) = saved.FitTo([Primary, moved]);

        Assert.Equal(moved, monitor);
        Assert.Equal(new DesktopBounds(2020, -30, 1100, 700), bounds);
    }

    [Fact]
    public void SmallerWorkAreaShrinksAnOversizedWindowAndClampsPosition()
    {
        var saved = new WindowPlacement("Secondary", 500, 300, 1400, 700, Maximized: false);
        var smaller = Secondary with { WorkArea = new DesktopBounds(-1024, 40, 1024, 730) };

        var (monitor, bounds) = saved.FitTo([Primary, smaller]);

        Assert.Equal(smaller, monitor);
        Assert.Equal(new DesktopBounds(-1024, 70, 1024, 700), bounds);
    }

    [Fact]
    public void MissingMonitorCentersTheWindowOnThePrimaryWorkArea()
    {
        var saved = new WindowPlacement("Disconnected", -200, 500, 1000, 720, Maximized: false);

        var (monitor, bounds) = saved.FitTo([Secondary, Primary]);

        Assert.Equal(Primary, monitor);
        Assert.Equal(new DesktopBounds(460, 160, 1000, 720), bounds);
    }

    [Fact]
    public void FallbackWindowFitsAnEvenSmallerPrimaryDisplay()
    {
        var saved = new WindowPlacement("Disconnected", 100, 80, 1600, 1000, Maximized: true);
        var smallerPrimary = Primary with { WorkArea = new DesktopBounds(0, 32, 800, 568) };

        var (monitor, bounds) = saved.FitTo([smallerPrimary]);

        Assert.Equal(smallerPrimary, monitor);
        Assert.Equal(smallerPrimary.WorkArea, bounds);
    }
}
