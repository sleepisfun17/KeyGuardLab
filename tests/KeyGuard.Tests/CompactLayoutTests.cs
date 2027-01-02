using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KeyGuard.App;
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

    [Fact]
    public void ControlsUseTheThemeAccent() => WpfHost.Run(() =>
    {
        App.App.UseThemeAccent(Application.Current);
        Color mint = ((SolidColorBrush)Application.Current.FindResource("AccentBrush")).Color;
        Assert.Equal(mint, ((SolidColorBrush)Application.Current.FindResource("AccentFillColorDefaultBrush")).Color);
    });
}
