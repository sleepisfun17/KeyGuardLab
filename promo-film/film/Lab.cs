using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KeyGuard.App;
using KeyGuard.App.Models;
using KeyGuard.App.Persistence;
using KeyGuard.App.ViewModels;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Telemetry;

namespace KeyGuard.Film;

/// <summary>
/// The real KeyGuard Lab window with made-up history in a temporary folder.
/// MainViewModel.InitializeAsync is never called: it turns on the keyboard hook, the foreground watcher and the update check.
/// </summary>
internal sealed class Lab
{
    public readonly MainViewModel Model;
    public readonly FrameworkElement Content;
    public readonly KeyboardProfile Profile;
    private static readonly Dictionary<string, uint> s_presses = new()
    {
        ["Esc"] = 211, ["1"] = 434, ["2"] = 335, ["3"] = 330, ["6"] = 121, ["9"] = 182, ["0"] = 338, ["Backspace"] = 3214, ["Tab"] = 1480, ["Q"] = 169, ["W"] = 1420, ["E"] = 7212, ["R"] = 4105,
        ["T"] = 5390, ["Y"] = 1210, ["U"] = 2130, ["I"] = 4610, ["O"] = 4580, ["P"] = 1260, ["A"] = 4790, ["S"] = 5284, ["D"] = 2470, ["F"] = 1790, ["G"] = 1310, ["H"] = 2690, ["J"] = 445, ["K"] = 990,
        ["L"] = 2580, [";"] = 565, ["'"] = 728, ["Enter"] = 3690, ["L Shift"] = 1880, ["Z"] = 169, ["X"] = 448, ["C"] = 2360, ["V"] = 610, ["B"] = 989, ["N"] = 4212, ["M"] = 1980, [","] = 733,
        ["."] = 1120, ["/"] = 492, ["R Shift"] = 304, ["Ctrl"] = 2890, ["Alt"] = 408, ["Space"] = 11120,
    };
    /// <summary>Per key: debounce, how many repeats were blocked, and the gaps in ms of those that got through.</summary>
    private static readonly Dictionary<string, (int Debounce, int Blocked, double[] Through)> s_chatter = new()
    {
        ["S"] = (14, 92, []), ["N"] = (8, 31, [10, 11, 12, 13, 14]), ["Backspace"] = (10, 14, []), ["/"] = (0, 0, [4, 5, 5, 6, 7, 7, 8, 9]), ["Space"] = (0, 0, [16, 18]),
        ["E"] = (0, 0, [2, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 5, 6, 6, 6, 6, 6, 7, 7, 7, 7, 8, 8, 8, 8, 9, 9, 9, 10, 10, 11, 12, 12]),
    };

    public static PhysicalKey Key(string label) => KeyboardLayouts.Presets[2].Keys.First(key => key.Label == label && key.Key is not null).Key!.Value;
    public static long Ticks(double ms) => (long)(ms * Stopwatch.Frequency / 1000);

    public Lab(string data, bool fixedE = false, bool fixedAll = false)
    {
        if (App.App.DataDirectory != Path.GetFullPath(data)) throw new InvalidOperationException("Not the temporary data folder.");
        // A while after the fix, E has blocked repeats of its own.
        if (fixedE) s_chatter["E"] = (14, 46, s_chatter["E"].Through);
        Fill(data);
        if (fixedAll) { s_chatter["N"] = s_chatter["N"] with { Debounce = 18 }; s_chatter["/"] = s_chatter["/"] with { Debounce = 13 }; }
        var window = new MainWindow(true);
        Model = (MainViewModel)window.DataContext;
        // Nothing may capture keys: with its gate taken, the hook can never start.
        if (!((SemaphoreSlim)Field("_captureGate").GetValue(Model)!).Wait(0)) throw new InvalidOperationException("The capture gate is busy.");
        var settings = (AppSettings)Field("_settings").GetValue(Model)!;
        Profile = settings.Profiles.First(profile => profile.Name == "Typing");
        foreach (var (label, chatter) in s_chatter)
            if (chatter.Debounce > 0) Profile.KeyThresholdsMs[KeyAddress.Format(Key(label))] = chatter.Debounce;
        Field("_ready").SetValue(Model, true);
        foreach (var profile in settings.Profiles) Model.Profiles.Add(profile);
        Model.SelectedProfile = settings.Activate(Profile.Id);
        Model.GetType().GetMethod("OnPropertyChanged", Stage.Any, [typeof(string)])!.Invoke(Model, [nameof(Model.CanChangeProfile)]);
        Content = (FrameworkElement)window.Content;
        window.Content = null;
        // The title bar needs a real window, so a drawn one takes its place.
        var rows = (Grid)Content;
        rows.Children.Remove(rows.Children.OfType<Wpf.Ui.Controls.TitleBar>().Single());
        var bar = new DockPanel { LastChildFill = false };
        foreach (string sign in new[] { "\uE8BB", "\uE922", "\uE921" })
        {
            var button = new TextBlock { Text = sign, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 10, Width = 46, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(button, Dock.Right);
            bar.Children.Add(button);
        }
        bar.Children.Add(new TextBlock { Text = "KeyGuard Lab", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0) });
        rows.Children.Add(bar);
        Content.DataContext = Model;
        TextBlock.SetForeground(Content, window.Foreground);
        TextBlock.SetFontFamily(Content, window.FontFamily);
        TextBlock.SetFontSize(Content, window.FontSize);
        foreach (UIElement panel in ((StackPanel)window.FindName("DashboardStack")!).Children) panel.Opacity = 1;
        foreach (var scroll in Logical(Content).OfType<ScrollViewer>()) scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        Status();
    }
    private static IEnumerable<DependencyObject> Logical(DependencyObject root) =>
        LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().SelectMany(child => Logical(child).Prepend(child));
    private static System.Reflection.FieldInfo Field(string name) => typeof(MainViewModel).GetField(name, Stage.Any) ?? throw new InvalidOperationException("No field " + name);

    public bool Loaded => !(bool)Field("_historyLoading").GetValue(Model)! && Model.TotalPresses > 0;
    /// <summary>What the header says while the filter runs. It does not run here; only the words are set, after each change.</summary>
    public void Status(string? game = null)
    {
        Field("_isArmed").SetValue(Model, true);
        Model.GetType().GetMethod("OnPropertyChanged", Stage.Any, [typeof(string)])!.Invoke(Model, [nameof(Model.CaptureAction)]);
        Model.CaptureStatus = game is null ? $"Active ({Profile.Name}) · {MainViewModel.ProtectionSummary(Profile)}" : $"Auto-bypassed ({game})";
        Model.CaptureStateBrushKey = game is null ? MainViewModel.FilteringBrushKey : MainViewModel.WaitingBrushKey;
        Model.GameBypassStatus = game is null ? "Watching for listed games" : $"Auto-bypassed · {game}";
    }
    public KeyTile Tile(string label) => Model.Keys.First(tile => tile.Geometry.Label == label);

    private static void Fill(string data)
    {
        var random = new Random(7);
        var store = new TelemetryStore(data);
        store.Initialize();
        for (int day = 0; day < 30; day++)
        {
            var counts = new List<KeyPressCounts>();
            var intervals = new List<KeyInterval>();
            foreach (var (label, total) in s_presses)
            {
                var key = Key(label);
                uint presses = (uint)(total / 30 + (day < total % 30 ? 1 : 0)), blocked = 0;
                if (s_chatter.TryGetValue(label, out var chatter))
                {
                    blocked = (uint)(chatter.Blocked / 30 + (day < chatter.Blocked % 30 ? 1 : 0));
                    for (int i = 0; i < blocked; i++) intervals.Add(new(key, Ticks(1.5 + random.NextDouble() * (chatter.Debounce - 2.5)), true));
                    for (int i = day; i < chatter.Through.Length; i += 30) intervals.Add(new(key, Ticks(chatter.Through[i]), false));
                }
                // Quick but ordinary double taps.
                if (total > 400) for (int i = 0; i < Math.Max(1, total / 1500); i++) intervals.Add(new(key, Ticks(Math.Clamp(92 + (random.NextDouble() + random.NextDouble() - 1) * 34, 56, 119)), false));
                if (presses > 0) counts.Add(new(key, presses, blocked));
            }
            store.Append(new TelemetryBatch("sample-" + day, "default", DateTimeOffset.UtcNow.AddDays(-day), counts, intervals));
        }
    }
}
