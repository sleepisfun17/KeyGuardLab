using System.Windows;
using System.Windows.Controls;
using KeyGuard.App;
using KeyGuard.App.Animation;
using KeyGuard.App.ViewModels;
using Xunit;

namespace KeyGuard.Tests;

[Collection("Wpf")]
public sealed class MotionTests
{
    private static void WithAnimations(bool enabled, Action body)
    {
        Func<bool> previous = Motion.IsEnabledProvider;
        Motion.IsEnabledProvider = () => enabled;
        try
        {
            body();
        }
        finally
        {
            Motion.IsEnabledProvider = previous;
        }
    }

    [Fact]
    public void PresenceTogglesVisibilityImmediatelyWhenTheElementIsNotOnScreen()
    {
        WpfHost.Run(() =>
        {
            var element = new Border { Visibility = Visibility.Collapsed };

            Presence.SetIsPresent(element, true);
            Assert.Equal(Visibility.Visible, element.Visibility);
            Assert.Equal(1, element.Opacity);

            Presence.SetIsPresent(element, false);
            Assert.Equal(Visibility.Collapsed, element.Visibility);
            Assert.Equal(1, element.Opacity);
        });
    }

    [Fact]
    public void EntranceSnapsToTheRestingStateWhenAnimationsAreOff()
    {
        WithAnimations(false, () => WpfHost.Run(() =>
        {
            var element = new Border { Opacity = 0 };
            Motion.PlayEnter(element, 16, 8);

            Assert.Equal(1, element.Opacity);
            var transform = Assert.IsType<System.Windows.Media.TranslateTransform>(element.RenderTransform);
            Assert.Equal(0, transform.X);
            Assert.Equal(0, transform.Y);
        }));
    }

    [Fact]
    public void ExitCompletesInlineWhenAnimationsAreOff()
    {
        WithAnimations(false, () => WpfHost.Run(() =>
        {
            bool done = false;
            Motion.PlayExit(new Border(), 16, 0, Motion.ExitMs, () => done = true);

            Assert.True(done);
        }));
    }

    [Fact]
    public void EntranceStartsFromTheHiddenStateWhenAnimationsAreOn()
    {
        WithAnimations(true, () => WpfHost.Run(() =>
        {
            var element = new Border();
            Motion.PlayEnter(element, 0, 8, delayMs: 70);

            // The hold-end animation owns Opacity until it is settled; the base value starts hidden.
            Assert.Equal(0d, (double)element.GetAnimationBaseValue(UIElement.OpacityProperty));
        }));
    }

    [Theory]
    [InlineData(0, 400)]
    [InlineData(150, 250)]
    [InlineData(400, 0)]
    [InlineData(900, 0)]
    public void ManualUpdateChecksStayVisiblyBusyForAtLeastFourHundredMs(int elapsedMs, int expectedMs) =>
        Assert.Equal(TimeSpan.FromMilliseconds(expectedMs),
            MainViewModel.RemainingCheckFeedback(TimeSpan.FromMilliseconds(elapsedMs)));

    [Fact]
    public void SettingsWindowLoadsWithItsResources()
    {
        WpfHost.Run(() =>
        {
            var viewModel = new MainViewModel(Path.Combine(Path.GetTempPath(), "KeyGuardLab.Tests", Guid.NewGuid().ToString("N")));
            var window = new SettingsWindow { DataContext = viewModel };
            window.Measure(new Size(620, 740));

            Assert.True(viewModel.CanCheckForUpdates);
            Assert.Equal("Check for updates", viewModel.CheckForUpdatesButtonText);
        });
    }

    [Fact]
    public void MainWindowLoadsWithItsResources()
    {
        WpfHost.Run(() =>
        {
            var window = new MainWindow(startMinimized: true);
            window.Measure(new Size(1360, 875));

            Assert.NotNull(window.FindName("DashboardStack"));
        });
    }
}
