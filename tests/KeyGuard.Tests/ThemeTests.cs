using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using KeyGuard.App;
using KeyGuard.App.ViewModels;
using Xunit;

namespace KeyGuard.Tests;

public sealed class ThemeTests
{
    [Fact]
    public void ViewsUseThemeColorsOnly()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "KeyGuardLab.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        string app = Path.Combine(directory.FullName, "src", "KeyGuard.App");
        foreach (string file in Directory.GetFiles(app, "*.xaml").Where(file => Path.GetFileName(file) != "Theme.xaml"))
        {
            Assert.DoesNotMatch(new Regex("\"#[0-9A-Fa-f]{3,8}\""), File.ReadAllText(file));
        }
    }

    [Fact]
    public void HeatmapBandsNameBrushesThatExist()
    {
        WpfHost.Run(() => Assert.All(KeyTile.PressLegend, band =>
        {
            Assert.IsType<SolidColorBrush>(Application.Current.TryFindResource(band.FillKey));
            Assert.IsType<SolidColorBrush>(Application.Current.TryFindResource(band.TextKey));
        }));
    }

    [Fact]
    public void OverlayWindowLoadsWithItsResources()
    {
        WpfHost.Run(() =>
        {
            var window = new KeyboardOverlayWindow(recordingMode: false);
            window.Measure(new Size(900, 320));
        });
    }

    [Fact]
    public void MainAndSettingsWindowsLoadWithDefaultDebounceControls()
    {
        WpfHost.Run(() =>
        {
            var main = new MainWindow(startMinimized: false);
            main.Measure(new Size(1360, 875));
            Assert.NotNull(main.Content);

            var settings = new SettingsWindow { DataContext = main.DataContext };
            settings.Measure(new Size(620, 560));
            Assert.NotNull(settings.Content);
        });
    }

    [Fact]
    public void ViewsUseThemeTypographyInsteadOfInlineFontSizes()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "KeyGuardLab.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        string app = Path.Combine(directory.FullName, "src", "KeyGuard.App");
        foreach (string file in Directory.GetFiles(app, "*.xaml").Where(file => Path.GetFileName(file) != "Theme.xaml"))
        {
            Assert.DoesNotMatch(new Regex("""FontSize="[0-9.]+" """.Trim()), File.ReadAllText(file));
        }
    }
}
