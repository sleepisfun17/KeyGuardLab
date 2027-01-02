using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KeyGuard.App;
using KeyGuard.App.Models;
using KeyGuard.App.ViewModels;
using Xunit;

namespace KeyGuard.Tests;

[Collection("Wpf")]
public sealed class CompactLayoutTests
{
    [Fact]
    public void ANarrowWindowOpensTheInspectorOverThePage() => WpfHost.Run(() =>
    {
        var window = new MainWindow(startMinimized: true);
        var viewModel = (MainViewModel)window.DataContext;
        var inspector = (Border)window.FindName("KeyInspectorPanel");
        Assert.Equal(1, Grid.GetColumn(inspector));

        window.SetCompactLayout(true);
        Assert.Equal(0, Grid.GetColumn(inspector));
        Assert.False(viewModel.InspectorOpen);

        window.SetCompactLayout(false);
        Assert.Equal(1, Grid.GetColumn(inspector));
        Assert.True(viewModel.InspectorOpen);
    });

    [Fact]
    public void AnInspectorTheUserClosedStaysClosedWhenTheWindowWidens() => WpfHost.Run(() =>
    {
        var window = new MainWindow(startMinimized: true);
        var viewModel = (MainViewModel)window.DataContext;
        viewModel.InspectorOpen = false;

        window.SetCompactLayout(true);
        window.SetCompactLayout(false);

        Assert.False(viewModel.InspectorOpen);
    });

    [Theory]
    [InlineData(306, 1300, false, 306)]
    [InlineData(500, 1300, false, 500)]
    [InlineData(900, 1900, false, 560)]
    [InlineData(100, 1300, false, 280)]
    [InlineData(560, 1100, false, 400)]
    [InlineData(560, 900, false, 280)]
    [InlineData(560, 800, true, 560)]
    public void TheInspectorWidthLeavesRoomForThePage(double chosen, double available, bool overlaps, double expected) =>
        Assert.Equal(expected, MainWindowLayout.FitInspector(chosen, available, overlaps));

    [Theory]
    [InlineData(700, 500, 320)]
    [InlineData(1000, 500.5, 499)]
    public void TheKeyboardFillsATallWindowAndNeverShrinksBelowTheDefault(double viewport, double other, double expected) =>
        Assert.Equal(expected, MainWindowLayout.FitKeyboard(viewport, other));

    [Fact]
    public void ASmallWindowShowsLessOfTheInspectorButKeepsTheChosenWidth() => WpfHost.Run(() =>
    {
        var window = new MainWindow(startMinimized: true);
        var viewModel = (MainViewModel)window.DataContext;
        var inspector = (Border)window.FindName("KeyInspectorPanel");
        var content = (FrameworkElement)window.Content;
        Lay(content, 1900, 1200);
        window.ChooseInspectorWidth(500);
        Lay(content, 1900, 1200);
        Assert.Equal(500, inspector.ActualWidth);

        Lay(content, 1130, 800);
        Lay(content, 1130, 800);
        Assert.InRange(inspector.ActualWidth, MainWindowLayout.MinimumInspectorWidth, 499);
        Assert.Equal(500, viewModel.InspectorWidth);

        Lay(content, 1900, 1200);
        Lay(content, 1900, 1200);
        Assert.Equal(500, inspector.ActualWidth);
    });

    [Fact]
    public void TheKeyboardGrowsWithATallWindowAndShrinksBack() => WpfHost.Run(() =>
    {
        var window = new MainWindow(startMinimized: true);
        var keyboard = (Viewbox)window.FindName("KeyboardViewport");
        var page = (ScrollViewer)window.FindName("DashboardScroll");
        var content = (FrameworkElement)window.Content;
        Lay(content, 1900, 1200);
        Lay(content, 1900, 1200);
        Assert.True(keyboard.ActualHeight > MainWindowLayout.DefaultKeyboardHeight + 50);
        Assert.Equal(0, page.ScrollableHeight);

        Lay(content, 1900, 700);
        Lay(content, 1900, 700);
        Assert.Equal(MainWindowLayout.DefaultKeyboardHeight, keyboard.MaxHeight);
    });

    private static void Lay(FrameworkElement content, double width, double height)
    {
        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();
    }

    [Fact]
    public void ControlsUseTheThemeAccent() => WpfHost.Run(() =>
    {
        App.App.UseThemeAccent(Application.Current);
        Color mint = ((SolidColorBrush)Application.Current.FindResource("AccentBrush")).Color;
        Assert.Equal(mint, ((SolidColorBrush)Application.Current.FindResource("AccentFillColorDefaultBrush")).Color);
    });
}
