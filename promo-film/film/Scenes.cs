using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using KeyGuard.App;
using KeyGuard.App.Models;
using KeyGuard.App.ViewModels;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;

namespace KeyGuard.Film;

internal sealed class Scenes(string folder, string name, double scale, string data)
{
    public static readonly Dictionary<string, Action<Scenes>> All = new()
    {
        ["doubles"] = s => s.Note(0), ["heatmap"] = s => s.Heatmap(), ["bounce"] = s => s.Bounce(), ["fix"] = s => s.Fix(), ["clean"] = s => s.Note(14), ["ranking"] = s => s.Ranking(),
        ["tour-doubles"] = s => s.Note(0), ["tour-heatmap"] = s => s.Heatmap(), ["tour-bounce"] = s => s.Bounce(), ["tour-fix"] = s => s.Fix(), ["tour-clean"] = s => s.Note(14), ["tour-ranking"] = s => s.Ranking(),
        ["tour-all"] = s => s.ApplyAll(), ["tour-game"] = s => s.Game(), ["tour-overlay"] = s => s.Overlay(), ["tour-local"] = s => s.Local(),
        ["shot"] = s => s.Still("N"),
    };
    // The tour films the same scenes on a wider desktop, a little slower.
    private readonly bool _wide = name.StartsWith("tour-");
    private double W => _wide ? 1360 : 900;
    private double H => _wide ? 846 : 864;
    private static readonly FontFamily s_font = new("Segoe UI Variable Text, Segoe UI");
    private static SolidColorBrush Paint(uint rgb) => new(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    private static Brush Themed(string key) => (Brush)Application.Current.FindResource(key);
    private Stage Open() => new(folder, name, W, H, scale) { Calm = _wide ? 1.2 : 1 };

    private Lab Show(Stage s, bool inspector, string? key = null, int tab = 0, bool fixedE = false, bool fixedAll = false)
    {
        var lab = new Lab(data, fixedE, fixedAll);
        lab.Model.InspectorOpen = false;
        s.Window(lab.Content, 20, 20, W - 40, H - 40, Themed("WindowBrush"));
        s.Settle(() => lab.Loaded);
        if (key is not null) lab.Model.SelectKeyCommand.Execute(lab.Tile(key));
        lab.Model.DashboardTab = tab;
        lab.Model.InspectorOpen = inspector;
        s.Settle(() => lab.Loaded);
        lab.Status();
        s.Settle(() => true);
        return lab;
    }

    /// <summary>One picture of the whole window, for the README and the website.</summary>
    private void Still(string key)
    {
        const double w = 1460, h = 896;
        using var s = new Stage(folder, name, w, h, scale);
        var lab = new Lab(data);
        lab.Model.InspectorOpen = false;
        s.Place(new Border { Width = w, Height = h, Background = Themed("WindowBrush"), Child = lab.Content }, 0, 0);
        s.Settle(() => lab.Loaded);
        lab.Model.SelectKeyCommand.Execute(lab.Tile(key));
        lab.Model.InspectorOpen = true;
        s.Settle(() => lab.Loaded);
        lab.Status();
        s.Settle(() => true);
        s.Save(System.IO.Path.Combine(folder, name + ".png"));
    }

    private void Heatmap()
    {
        using var s = Open();
        var lab = Show(s, false);
        s.Point(640, 700);
        s.Wait(1.5);
        s.Move(s.Middle(s.Find<Button>(lab.Tile("E").AutomationId)), 0.8);
        s.Wait(0.5);
        s.Tap();
        s.Wait(0.5);
    }

    private void Bounce()
    {
        using var s = Open();
        var lab = Show(s, true, "E");
        s.Wait(3.6);
    }

    private void Fix()
    {
        using var s = Open();
        var lab = Show(s, true, "E");
        var apply = s.Middle(s.Find<Button>("ApplySuggestion"));
        s.Point(apply.X + 70, apply.Y + 120);
        s.Wait(1.0);
        s.Move(apply, 0.7);
        s.Wait(0.2);
        s.Tap();
        lab.Model.ApplySuggestionCommand.Execute(null);
        lab.Status();
        s.Wait(0.3);
        s.Move(new Point(apply.X + 60, apply.Y + 110), 0.5);
        s.Wait(1.6);
    }

    private void Ranking()
    {
        using var s = Open();
        var lab = Show(s, false, tab: 1, fixedE: true);
        s.Point(W - 140, 640);
        if (_wide) { s.Wait(3.6); return; }   // the next scene applies them all
        s.Wait(3.1);
        var next = lab.Model.Ranking.First(row => row.Label == "N");
        s.Move(s.Middle(Stage.Descendants(s.Root).OfType<Button>().First(button => button.CommandParameter == next && button.IsVisible)), 0.8);
        s.Wait(0.2);
        s.Tap();
        lab.Model.ApplyRankedSuggestionCommand.Execute(next);
        lab.Status();
        s.Wait(0.3);
        s.Move(new Point(W - 110, 640), 0.5);
        s.Wait(1.1);
    }

    /// <summary>A note is typed on a keyboard whose E bounces. The app's own filter decides which presses arrive.</summary>
    private void Note(int debounce)
    {
        using var s = Open();
        const string words = "Let's meet at the beach at seven";
        // The gap in ms before the second press, for each E of the note. 0: this one behaves.
        int[] bounces = [4, 0, 7, 5, 0, 9, 6];

        var text = new TextBlock { FontFamily = s_font, FontSize = 66, Foreground = new SolidColorBrush(Color.FromRgb(0x1D, 0x26, 0x33)), TextWrapping = TextWrapping.Wrap, LineHeight = 92, Margin = new Thickness(40, 24, 30, 0) };
        var title = new Border { Height = 46, Background = new SolidColorBrush(Color.FromRgb(0xE4, 0xEA, 0xF0)), Child = new TextBlock { Text = "Note to Eve", FontFamily = text.FontFamily, FontSize = 17, Foreground = new SolidColorBrush(Color.FromRgb(0x4A, 0x57, 0x68)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 0, 0) } };
        var note = new DockPanel();
        DockPanel.SetDock(title, Dock.Top);
        note.Children.Add(title);
        note.Children.Add(text);
        double margin = _wide ? 140 : 40;
        s.Window(note, margin, 60, W - 2 * margin, 330, Brushes.White);

        // The real overlay, without its window: nothing listens to the keyboard.
        var (keys, tiles) = Keyboard(W - (_wide ? 360 : 60));
        s.Place(keys, _wide ? 180 : 30, _wide ? 440 : 470);

        // Plan every press, then ask the filter about each one in order.
        var events = new List<(double At, char Letter, bool Bounce)>();
        double at = 0.55;
        int e = 0;
        for (int i = 0; i < words.Length; i++)
        {
            events.Add((at, words[i], false));
            if (char.ToLowerInvariant(words[i]) == 'e' && bounces[e++] is > 0 and var gap) events.Add((at + 0.06 + gap / 1000.0, words[i], true));
            at += words[i] == ' ' ? 0.15 : 0.115 + 0.03 * (i * 7 % 5) / 5;
        }
        var engine = new ChatterFilterEngine(new Dictionary<PhysicalKey, int> { [Lab.Key("E")] = debounce });
        long start = Stopwatch.Frequency * 100;
        var played = events.Select(press =>
        {
            var key = Lab.Key(Label(press.Letter));
            long down = start + Lab.Ticks(press.At * 1000);
            bool blocked = engine.Process(key, true, timestamp: down).Suppress;
            engine.Process(key, false, timestamp: down + Lab.Ticks(press.Bounce ? 3 : 60));
            return (press.At, press.Letter, press.Bounce, Blocked: blocked);
        }).ToList();
        if (played.Any(press => press.Blocked != (press.Bounce && debounce > 0))) throw new InvalidOperationException("The filter did something else than the scene says.");

        double length = at + (debounce > 0 ? 1.5 : 1.3);
        var typed = new List<(char Letter, bool Double)>();
        int next = 0;
        s.Settle(() => true);
        // The first picture is the cover, so a doubled word is there already.
        double begin = debounce > 0 ? 0 : played.First(press => press.Letter == 'm').At - 0.3;
        s.Play(length - begin, p =>
        {
            double now = begin + p * (length - begin);
            while (next < played.Count && played[next].At <= now)
            {
                var press = played[next++];
                if (!press.Blocked) typed.Add((press.Letter, press.Bounce));
                if (press.At >= begin) s.Cue(press.Blocked ? "block" : press.Bounce ? "bounce" : "key");
            }
            foreach (var tile in tiles)
            {
                var mine = played.Take(next).Where(press => tile.Geometry.Label == Label(press.Letter)).ToList();
                // As the overlay does: 120 ms for a press, 400 ms for a blocked one.
                tile.IsHighlighted = mine.Any(press => !press.Blocked && now - press.At < 0.12);
                tile.IsBlockedFlash = mine.Any(press => press.Blocked && now - press.At < 0.4);
            }
            Write(text, typed, now, next == played.Count && now - played[^1].At > 0.3);
        });
    }
    private static (FrameworkElement Keys, KeyTile[] Tiles) Keyboard(double width)
    {
        var layout = KeyboardLayouts.Presets[2];
        var tiles = layout.Keys.Select(key => new KeyTile(key)).ToArray();
        var overlay = new KeyboardOverlayWindow(false);
        var keys = (FrameworkElement)overlay.Content;
        overlay.Content = null;
        keys.DataContext = new { Layout = layout, Keys = tiles };
        keys.Width = width;
        return (keys, tiles);
    }

    /// <summary>The app asks with a Windows message box, which cannot be filmed. This one is drawn, with the app's own words.</summary>
    private void ApplyAll()
    {
        using var s = Open();
        var lab = Show(s, false, tab: 1, fixedE: true);
        var button = s.Middle(s.Find<Button>("ApplyAllSuggestions"));
        s.Point(button.X - 120, button.Y + 200);
        s.Wait(0.9);
        s.Move(button, 0.7);
        s.Wait(0.2);
        s.Tap();
        string changes = "";
        lab.Model.ConfirmApplySuggestions = text => { changes = text; return Task.FromResult(false); };
        lab.Model.ApplyAllSuggestionsCommand.Execute(null);

        Border Button(string text, bool first) => new() { Width = 92, Height = 30, CornerRadius = new CornerRadius(4), Margin = new Thickness(8, 0, 0, 0), Background = Paint(0xFDFDFD), BorderBrush = Paint(first ? 0x0067C0u : 0xCCCCCC), BorderThickness = new Thickness(first ? 2 : 1), Child = new TextBlock { Text = text, FontFamily = s_font, FontSize = 13, Foreground = Paint(0x1B1B1B), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        var ok = Button("OK", true);
        var box = new DockPanel();
        var title = new TextBlock { Text = "Apply suggestions", FontFamily = s_font, FontSize = 13, Foreground = Paint(0x1B1B1B), Margin = new Thickness(14, 9, 0, 6) };
        var buttons = new Border { Background = Paint(0xF0F0F0), Padding = new Thickness(0, 11, 14, 11), Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, Button("Cancel", false) } } };
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        box.Children.Add(title);
        box.Children.Add(buttons);
        box.Children.Add(new TextBlock { Text = $"Change the debounce of these keys?\n\n{changes}", FontFamily = s_font, FontSize = 15, LineHeight = 23, Foreground = Paint(0x1B1B1B), Margin = new Thickness(24, 14, 24, 14) });
        s.Window(box, W / 2 - 180, 330, 360, 226, Brushes.White);
        s.Wait(1.5);
        s.Move(s.Middle(ok), 0.7);
        s.Wait(0.2);
        s.Tap();
        s.Root.Children.RemoveRange(s.Root.Children.Count - 2, 2);
        lab.Model.ConfirmApplySuggestions = _ => Task.FromResult(true);
        lab.Model.ApplyAllSuggestionsCommand.Execute(null);
        lab.Status();
        s.Wait(0.3);
        s.Move(new Point(W - 240, H - 90), 0.6);
        s.Wait(1.4);
    }

    /// <summary>A little made-up game: hills, stars to collect and a runner that jumps. Returns what moves it.</summary>
    private static (Canvas World, Action<double, double> Draw) World(double width, double height)
    {
        var world = new Canvas { Width = width, Height = height, ClipToBounds = true, Background = new LinearGradientBrush(Color.FromRgb(0x2B, 0x1E, 0x4F), Color.FromRgb(0xE0, 0x7A, 0x6A), 90) };
        double ground = height * 0.8;
        void Hills(double far, uint color, double level, double wave)
        {
            var points = new PointCollection { new(0, height) };
            for (double x = 0; x <= width * 2; x += 20) points.Add(new(x, level + Math.Sin(x / wave) * height * 0.06 + Math.Sin(x / wave * 2.3) * height * 0.025));
            points.Add(new(width * 2, height));
            world.Children.Add(new System.Windows.Shapes.Polygon { Points = points, Fill = Paint(color), Tag = far, RenderTransform = new TranslateTransform() });
        }
        Hills(0.15, 0x5A3A72, height * 0.55, 130);
        Hills(0.35, 0x3F2A5E, height * 0.68, 90);
        world.Children.Add(new System.Windows.Shapes.Rectangle { Width = width, Height = height - ground, Fill = Paint(0x1C1533), Tag = 0.0, RenderTransform = new TranslateTransform() });
        Canvas.SetTop(world.Children[^1], ground);
        for (int i = 0; i < 12; i++)
        {
            var star = new System.Windows.Shapes.Ellipse { Width = height * 0.035, Height = height * 0.035, Fill = Paint(0xFFD479), Tag = 1.0, RenderTransform = new TranslateTransform() };
            Canvas.SetLeft(star, width * (0.55 + i * 0.28));
            Canvas.SetTop(star, ground - height * (i % 2 == 0 ? 0.24 : 0.1));
            world.Children.Add(star);
        }
        double size = height * 0.1;
        var runner = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.26), Background = Paint(0x82E0CB), RenderTransform = new RotateTransform(0, size / 2, size / 2), Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, size * 0.16, size * 0.1) } };
        for (int i = 0; i < 2; i++) ((StackPanel)runner.Child).Children.Add(new System.Windows.Shapes.Ellipse { Width = size * 0.13, Height = size * 0.2, Margin = new Thickness(size * 0.09, 0, 0, 0), Fill = Paint(0x12302B) });
        Canvas.SetLeft(runner, width * 0.22);
        world.Children.Add(runner);
        return (world, (distance, jump) =>
        {
            foreach (FrameworkElement part in world.Children)
                if (part.Tag is double far)
                {
                    ((TranslateTransform)part.RenderTransform).X = -distance * far;
                    // Reached: the runner takes the star.
                    if (part is System.Windows.Shapes.Ellipse) part.Visibility = Canvas.GetLeft(part) - distance < width * 0.22 + size * 0.7 ? Visibility.Hidden : Visibility.Visible;
                }
            Canvas.SetTop(runner, ground - size - jump * height * 0.2);
            ((RotateTransform)runner.RenderTransform).Angle = -12 * jump;
        });
    }
    /// <summary>When the runner jumps (Space), and how high it is then.</summary>
    private static readonly double[] s_jumps = [0.9, 2.1, 3.3, 4.5, 5.7];
    private static double Height(double t) => s_jumps.Select(jump => t - jump).Where(since => since is > 0 and < 0.62).Select(since => Math.Sin(since / 0.62 * Math.PI)).FirstOrDefault();

    private void Game()
    {
        using var s = Open();
        var lab = Show(s, false, fixedE: true, fixedAll: true);
        const string game = "starhopper.exe";
        s.Wait(1.4);
        var (world, draw) = World(860, 470);
        draw(0, 0);
        var window = new DockPanel();
        var title = new Border { Height = 32, Background = Paint(0x1C1533), Child = new TextBlock { Text = "Star Hopper", FontFamily = s_font, FontSize = 13, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) } };
        DockPanel.SetDock(title, Dock.Top);
        window.Children.Add(title);
        window.Children.Add(world);
        s.Window(window, W / 2 - 430, 250, 860, 502, Brushes.Black);
        lab.Status(game);
        s.Play(4.2, p => draw(p * 4.2 * 240, Height(p * 4.2)));
        // The game is closed and the filter is back.
        s.Root.Children.RemoveRange(s.Root.Children.Count - 2, 2);
        lab.Status();
        s.Wait(1.3);
    }

    private void Overlay()
    {
        using var s = Open();
        var (world, draw) = World(W, H);
        s.Place(world, 0, 0);
        var (keys, tiles) = Keyboard(620);
        s.Place(keys, W - 640, H - 246);
        void Hold(string label, bool down) => tiles.First(tile => tile.Geometry.Label == label).IsHighlighted = down;
        const double length = 5.4;
        int jumps = 0;
        s.Play(length, p =>
        {
            double t = p * length;
            Hold("D", t > 0.35);
            Hold("Space", s_jumps.Any(jump => t - jump is >= 0 and < 0.2));
            if (jumps < s_jumps.Length && t >= s_jumps[jumps]) { jumps++; s.Cue("key"); }
            draw(Math.Max(0, t - 0.35) * 380, Height(t));
        });
    }

    private void Local()
    {
        using var s = Open();
        Show(s, false, fixedE: true, fixedAll: true);
        s.Wait(0.8);
        var rows = new StackPanel { Margin = new Thickness(26, 16, 26, 0) };
        TextBlock Text(string text, double size, uint color) => new() { Text = text, FontFamily = s_font, FontSize = size, Foreground = Paint(color), VerticalAlignment = VerticalAlignment.Center };
        foreach (var (file, what) in new[] { ("health.db", "Press counts and timings, per key"), ("settings.json", "Your profiles and preferences"), ("keyguard.log", "Errors, if there are any") })
        {
            var row = new DockPanel { Height = 62 };
            row.Children.Add(new TextBlock { Text = "\uE8A5", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 24, Foreground = Paint(0x2F7F9E), Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center });
            var name = Text(file, 20, 0x1B2430);
            name.Width = 190;
            row.Children.Add(name);
            row.Children.Add(Text(what, 17, 0x5B6878));
            rows.Children.Add(row);
        }
        var files = new DockPanel();
        var bar = new Border { Height = 50, Background = Paint(0xE4EAF0), Child = Text("%LOCALAPPDATA%  \u203A  KeyGuardLab", 16, 0x4A5768) };
        ((TextBlock)bar.Child).Margin = new Thickness(26, 0, 0, 0);
        DockPanel.SetDock(bar, Dock.Top);
        files.Children.Add(bar);
        files.Children.Add(rows);
        s.Window(files, W / 2 - 330, 290, 660, 270, Brushes.White);
        s.Cue("tap");
        s.Wait(3.4);
    }
    private static string Label(char letter) => letter == ' ' ? "Space" : char.ToUpperInvariant(letter).ToString();

    /// <summary>The words so far, with a wavy line under a finished word that has doubled letters, like any spelling check.</summary>
    private static void Write(TextBlock text, List<(char Letter, bool Double)> typed, double now, bool done)
    {
        text.Inlines.Clear();
        for (int i = 0; i < typed.Count;)
        {
            int end = typed.FindIndex(i, letter => letter.Letter == ' ');
            if (end < 0) end = typed.Count;
            var word = new Run(new string(typed.Skip(i).Take(end - i).Select(letter => letter.Letter).ToArray()));
            if ((end < typed.Count || done) && typed.Skip(i).Take(end - i).Any(letter => letter.Double)) word.TextDecorations = Wavy();
            text.Inlines.Add(word);
            if (end < typed.Count) text.Inlines.Add(new Run(" "));
            i = end + 1;
        }
        // The caret blinks when nothing is typed.
        text.Inlines.Add(new Run("|") { Foreground = now % 1 < 0.6 ? new SolidColorBrush(Color.FromRgb(0x1F, 0x8F, 0x7C)) : Brushes.Transparent, FontWeight = FontWeights.Light });
    }
    private static TextDecorationCollection Wavy()
    {
        var wave = new DrawingBrush(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(0xE2, 0x4B, 0x4B)), 1.6), Geometry.Parse("M0,3 Q2.5,-1 5,3 T10,3"))) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 10, 6), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 10, 6), ViewboxUnits = BrushMappingMode.Absolute };
        return [new TextDecoration(TextDecorationLocation.Underline, new Pen(wave, 6), 4, TextDecorationUnit.Pixel, TextDecorationUnit.Pixel)];
    }
}
