using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KeyGuard.App;
using KeyGuard.App.Accessibility;
using KeyGuard.App.Models;
using KeyGuard.App.ViewModels;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using Xunit;

namespace KeyGuard.Tests;

[Collection("Wpf")]
public sealed class AccessibilityTests
{
    private static readonly AutomationControlType[] NeedName =
    [
        AutomationControlType.Button, AutomationControlType.CheckBox, AutomationControlType.ComboBox, AutomationControlType.Edit,
        AutomationControlType.Slider, AutomationControlType.List, AutomationControlType.ListItem, AutomationControlType.DataItem,
        AutomationControlType.DataGrid, AutomationControlType.Custom
    ];

    // Parts inside the templates of scroll bars, sliders and combo boxes, which cannot be focused.
    private static readonly string[] TemplateParts = ["PageUp", "PageDown", "PageLeft", "PageRight", "DecreaseLarge", "IncreaseLarge"];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void EveryDashboardControlHasAReadableName(int tab) => WpfHost.Run(() =>
    {
        var window = new MainWindow(startMinimized: true);
        var viewModel = (MainViewModel)window.DataContext;
        viewModel.LiveFeed.Add(new LiveInterval("14:40:09", new PhysicalKey(0x1F), "S", "7.2 ms", true));
        MainViewModel.UpdateRanking(viewModel.Ranking, [new(1, new PhysicalKey(0x12), 7212, 0, 34, 0, 14)]);
        viewModel.DashboardTab = tab;
        viewModel.SwitchHistory = [new("Since Dec 31", "Switch from PgUp", "881", "1", "0.1%", "", true)];

        viewModel.SwapCard = new("Is it the switch or the keyboard?", "Swap it.", [new(new PhysicalKey(0x4F, true), "End", "35 presses")], false);

        List<string> names = CheckNames(window, viewModel, 1360, 875);

        Assert.Contains("S, 7.2 ms, Blocked, 14:40:09", names);
        Assert.Contains("Since Dec 31, Switch from PgUp, 881 presses, 1 blocked, bounce rate 0.1%", names);
        Assert.Contains("End, 35 presses", names);
        Assert.Contains(tab == 0 ? "TKL" : "Chatter ranking", names);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void EverySettingHasAReadableName(int tab) => WpfHost.Run(() =>
    {
        var viewModel = new MainViewModel(Path.Combine(Path.GetTempPath(), "KeyGuardLab.Tests", Guid.NewGuid().ToString("N")));
        var window = new SettingsWindow { DataContext = viewModel };
        ((ListBox)window.FindName("SettingsTabs")).SelectedIndex = tab;

        Assert.Contains("Done", CheckNames(window, viewModel, 620, 740));
    });

    [Fact]
    public void EverySwitchChangeFieldHasAReadableName() => WpfHost.Run(() =>
    {
        var profile = new KeyboardProfile { KeyThresholdsMs = { ["001E:0"] = 50 } };
        var draft = new SwitchChangeDraft(new PhysicalKey(0x1E), KeyboardLayouts.Presets[2], profile, [profile]);
        Assert.False(draft.TryRead(out _, out _));

        List<string> names = CheckNames(new SwitchChangeWindow { DataContext = draft }, draft, 480, 560);

        Assert.Contains("Save change", names);
        Assert.Contains(draft.Error, names);
    });

    [Fact]
    public void ARankingActionNamesItsKey()
    {
        Assert.Equal("Apply 14 ms to E", new RankingRow(new(1, new PhysicalKey(0x12), 7212, 0, 34, 0, 14), 34).ActionName);
        Assert.Equal("Covered", new RankingRow(new(1, new PhysicalKey(0x12), 7212, 9, 0, 14, null), 9).ActionName);
    }

    [Fact]
    public void AChangeIsAnnouncedOnceWhenTheElementIsOnScreen() => WpfHost.Run(() =>
    {
        Func<UIElement, bool> isActive = Announce.IsActiveProvider;
        Action<UIElement> raise = Announce.Raise;
        var announced = new List<string>();
        bool active = true;
        try
        {
            Announce.IsActiveProvider = _ => active;
            Announce.Raise = element => announced.Add(((TextBlock)element).Text);
            var text = new TextBlock { Text = "first" };
            Announce.SetOn(text, "first");
            using var source = new HwndSource(new HwndSourceParameters("Announce test") { WindowStyle = 0 }) { RootVisual = text };
            Drain();
            Assert.Empty(announced);

            Announce.SetOn(text, "a");
            Announce.SetOn(text, "b");
            text.Text = "second"; // Bindings can update after the watched value.
            Drain();
            Assert.Equal(["second"], announced);

            active = false;
            Announce.SetOn(text, "c");
            Drain();
            active = true;
            text.Visibility = Visibility.Collapsed;
            Announce.SetOn(text, "d");
            Drain();
            Assert.Single(announced);
        }
        finally
        {
            Announce.IsActiveProvider = isActive;
            Announce.Raise = raise;
        }
    });

    /// <summary>Lays the content out in a window that is never shown and reads it as a screen reader would.</summary>
    private static List<string> CheckNames(Window window, object dataContext, double width, double height)
    {
        var content = (Grid)window.Content;
        window.Content = null;
        content.Children.Remove(content.Children.OfType<Wpf.Ui.Controls.TitleBar>().Single()); // It needs its window.
        content.DataContext = dataContext;
        content.Width = width;
        content.Height = height;
        using var source = new HwndSource(new HwndSourceParameters("Name test") { WindowStyle = 0 }) { RootVisual = content };
        Drain();
        content.UpdateLayout();

        var names = new List<string>();
        var problems = new List<string>();
        void Read(AutomationPeer peer)
        {
            string name = peer.GetName();
            string id = peer.GetAutomationId();
            names.Add(name);
            // The details presenter is the ranking table's unused row details.
            bool part = peer.GetClassName() == "DataGridDetailsPresenter" || id.StartsWith("PART_", StringComparison.Ordinal) || TemplateParts.Contains(id);
            if (!part && ((NeedName.Contains(peer.GetAutomationControlType()) && string.IsNullOrWhiteSpace(name)) ||
                name.Contains("KeyGuard.", StringComparison.Ordinal) || name.Contains(" { ", StringComparison.Ordinal)))
            {
                problems.Add($"{peer.GetClassName()} {peer.GetAutomationControlType()} id '{id}' name '{name}'");
            }
            foreach (AutomationPeer child in peer.GetChildren() ?? [])
            {
                Read(child);
            }
        }

        void Find(DependencyObject element)
        {
            if (element is UIElement ui && UIElementAutomationPeer.CreatePeerForElement(ui) is { } peer)
            {
                Read(peer);
                return;
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            {
                Find(VisualTreeHelper.GetChild(element, i));
            }
        }

        Find(content);
        Assert.True(problems.Count == 0, string.Join("\n", problems.Distinct().Take(20)));
        return names;
    }

    private static void Drain() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
}
