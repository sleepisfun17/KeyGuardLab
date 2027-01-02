using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KeyGuard.App;
using KeyGuard.App.ViewModels;
using Xunit;

namespace KeyGuard.Tests;

[Collection("Wpf")]
public sealed class SettingsEditingTests
{
    private static MainViewModel NewViewModel()
    {
        var viewModel = new MainViewModel(Path.Combine(Path.GetTempPath(), "KeyGuardLab.Tests", Guid.NewGuid().ToString("N")))
        {
            // Saving the list would otherwise start the real foreground watcher.
            RearmForRemoteDesktop = false,
            GameBypassEnabled = false
        };
        viewModel.ReloadBypassList();
        return viewModel;
    }

    [Fact]
    public void TheTrayHintShowsOnceAndRetriesWhenWindowsRefusesIt() => WpfHost.Run(() =>
    {
        MainViewModel viewModel = NewViewModel();
        int attempts = 0;

        viewModel.ShowTrayHintOnce(() => { attempts++; return false; });
        viewModel.ShowTrayHintOnce(() => { attempts++; return true; });
        viewModel.ShowTrayHintOnce(() => { attempts++; return true; });

        Assert.Equal(2, attempts);
    });

    [Fact]
    public void SaveIsAvailableOnlyWhileTheBypassListHasUnsavedEdits() => WpfHost.Run(() =>
    {
        MainViewModel viewModel = NewViewModel();
        Assert.False(viewModel.SaveBypassListCommand.CanExecute(null));

        viewModel.BypassListText += "\r\nmygame.exe";
        Assert.True(viewModel.SaveBypassListCommand.CanExecute(null));

        Assert.True(viewModel.TrySaveBypassList());
        Assert.False(viewModel.SaveBypassListCommand.CanExecute(null));
        viewModel.ReloadBypassList();
        Assert.EndsWith("mygame.exe", viewModel.BypassListText);
    });

    [Fact]
    public void ClosingSettingsSavesValidEditsAndKeepsInvalidOnesOpen() => WpfHost.Run(() =>
    {
        MainViewModel viewModel = NewViewModel();
        var window = new SettingsWindow { DataContext = viewModel };
        bool closed = false;
        window.Closed += (_, _) => closed = true;

        viewModel.BypassListText = "not a program";
        window.Close();
        Assert.False(closed);
        Assert.Contains("not a program", viewModel.SettingsMessage);

        viewModel.BypassListText = "mygame.exe";
        window.Close();
        Assert.True(closed);
        Assert.False(viewModel.HasUnsavedBypassList);
    });

    [Fact]
    public void AnInvalidListDoesNotBlockAppExit() => WpfHost.Run(() =>
    {
        MainViewModel viewModel = NewViewModel();
        var window = new SettingsWindow { DataContext = viewModel, IsAppExiting = true };
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        viewModel.BypassListText = "not a program";

        window.Close();

        Assert.True(closed);
        viewModel.ReloadBypassList();
        Assert.DoesNotContain("not a program", viewModel.BypassListText);
    });

    [Fact]
    public void RestoringDefaultsKeepsTheListWhenDeclined() => WpfHost.Run(() =>
    {
        MainViewModel viewModel = NewViewModel();
        int asked = 0;
        viewModel.ConfirmRestoreBypassDefaults = () => { asked++; return Task.FromResult(false); };

        viewModel.RestoreDefaultBypassListCommand.Execute(null);
        Assert.Equal(0, asked);

        viewModel.BypassListText = "mygame.exe";
        viewModel.RestoreDefaultBypassListCommand.Execute(null);
        Assert.Equal(1, asked);
        Assert.Equal("mygame.exe", viewModel.BypassListText);
    });

    [Fact]
    public void TheBypassListUsesTheDarkTextBox() => WpfHost.Run(() =>
    {
        var window = new SettingsWindow();
        var box = (TextBox)window.FindName("BypassListBox");
        Assert.NotEqual(Colors.White, (box.Background as SolidColorBrush)?.Color);
        Assert.Equal("Consolas", box.FontFamily.Source);
    });

    [Fact]
    public void TheMessageBarShowsUntilDismissed() => WpfHost.Run(() =>
    {
        MainViewModel viewModel = NewViewModel();
        Assert.False(viewModel.HasNotice);
        viewModel.ReportStatus = "Exported report.json.";
        Assert.True(viewModel.HasNotice);
        viewModel.DismissNoticeCommand.Execute(null);
        Assert.False(viewModel.HasNotice);
    });

    [Fact]
    public void TheHeatmapIsOneTabStop() => WpfHost.Run(() =>
    {
        var window = new MainWindow(startMinimized: true);
        ItemsControl keys = Descendants(window).OfType<ItemsControl>()
            .Single(item => AutomationProperties.GetAutomationId(item) == "KeyboardKeys");
        Assert.Equal(KeyboardNavigationMode.Once, KeyboardNavigation.GetTabNavigation(keys));
        Assert.Equal(KeyboardNavigationMode.Contained, KeyboardNavigation.GetDirectionalNavigation(keys));
        Assert.False(keys.Focusable);
    });

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root) =>
        LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().SelectMany(child => Descendants(child).Prepend(child));

    [Theory]
    [InlineData(40, false)]
    [InlineData(41, true)]
    public void HighDefaultDebounceWarns(int milliseconds, bool warns) => WpfHost.Run(() =>
    {
        MainViewModel viewModel = NewViewModel();
        viewModel.DefaultThreshold = milliseconds;
        Assert.Equal(warns, viewModel.HasHighDefaultThreshold);
    });
}
