using System.Windows;
using System.Windows.Media;
using KeyGuard.App;
using KeyGuard.App.ViewModels;
using KeyGuard.Core.Profiles;
using Xunit;

namespace KeyGuard.Tests;

public sealed class CaptureStatusTests
{
    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(0, 5, false)]
    [InlineData(5, 5, false)]
    [InlineData(6, 5, true)]
    [InlineData(6, 0, true)]
    public void AForegroundWindowThatWasNotCheckedIsAMissedChange(int current, int lastChecked, bool missed) =>
        Assert.Equal(missed, MainViewModel.MissedForegroundChange(current, lastChecked));

    [Fact]
    public void ProtectionSummaryCountsOnlyKeysAboveZero()
    {
        var profile = new KeyboardProfile { Name = "Work" };
        Assert.Equal("no keys protected yet", MainViewModel.ProtectionSummary(profile));

        profile.KeyThresholdsMs["001E:0"] = 14;
        profile.KeyThresholdsMs["0011:0"] = 0;
        Assert.Equal("1 key protected", MainViewModel.ProtectionSummary(profile));

        profile.KeyThresholdsMs["0011:0"] = 12;
        Assert.Equal("2 keys protected", MainViewModel.ProtectionSummary(profile));

        profile.DefaultThresholdMs = 8;
        Assert.Equal("all keys protected (8 ms default)", MainViewModel.ProtectionSummary(profile));
    }

    [Fact]
    public void AProfileWithEveryKeyAtZeroOnlyMeasures()
    {
        var profile = new KeyboardProfile { Name = "Work" };
        profile.KeyThresholdsMs["001E:0"] = 0;
        Assert.False(MainViewModel.ProtectsAnyKey(profile));
        Assert.Equal("Measuring only (Work) · no keys protected yet", MainViewModel.ActiveStatus(profile));

        profile.KeyThresholdsMs["001E:0"] = 14;
        Assert.True(MainViewModel.ProtectsAnyKey(profile));
        Assert.Equal("Active (Work) · 1 key protected", MainViewModel.ActiveStatus(profile));
    }

    [Theory]
    [InlineData(MainViewModel.FilteringBrushKey)]
    [InlineData(MainViewModel.WaitingBrushKey)]
    [InlineData(MainViewModel.PausedBrushKey)]
    public void EveryStateHasABrushAndATrayIcon(string brushKey) => WpfHost.Run(() =>
    {
        Assert.IsType<SolidColorBrush>(Application.Current.TryFindResource(brushKey));
        Assert.Equal(32, WindowTray.CreateIcon(brushKey).PixelWidth);
    });
}
