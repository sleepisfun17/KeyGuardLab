using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace KeyGuard.Film;

/// <summary>A desktop that is drawn off-screen, one frame at a time, and written to a video with a list of pointer moves, clicks and sounds.</summary>
internal sealed class Stage : IDisposable
{
    public const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    public const int Fps = 30;
    private static readonly JsonSerializerOptions s_indented = new() { WriteIndented = true };

    public readonly double Width, Height, Scale;
    public readonly Canvas Root = new() { ClipToBounds = true };
    private readonly HwndSource _source;
    private readonly RenderTargetBitmap _bitmap;
    private readonly byte[] _pixels;
    private readonly string _name, _folder;
    private readonly Process _ffmpeg;
    private readonly List<object> _taps = [], _moves = [], _cues = [];
    private double[]? _pointer;
    private (double X, double Y) _at;
    private int _frame;
    public double Seconds => (double)_frame / Fps;

    public Stage(string folder, string name, double width, double height, double scale)
    {
        (_folder, _name, Width, Height, Scale) = (folder, name, width, height, scale);
        TakeClock();
        int w = (int)(width * scale), h = (int)(height * scale);
        Root.Width = width; Root.Height = height;
        Root.Background = Wallpaper(w, h);
        Root.UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(Root, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(Root, TextRenderingMode.Grayscale);
        // An invisible 1 x 1 window far outside every screen, so that controls load and animate.
        _source = new HwndSource(new HwndSourceParameters("Promo stage") { WindowStyle = unchecked((int)0x80000000), PositionX = -32000, PositionY = -32000, Width = 1, Height = 1 }) { RootVisual = Root };
        VisualTreeHelper.SetRootDpi(Root, new DpiScale(scale, scale));
        _bitmap = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        _pixels = new byte[w * h * 4];
        _ffmpeg = Process.Start(new ProcessStartInfo("ffmpeg", $"-v error -y -f rawvideo -pix_fmt bgra -s {w}x{h} -r {Fps} -i - -c:v libx264 -preset veryfast -crf 8 -pix_fmt yuv420p \"{Path.Combine(folder, name + ".mp4")}\"") { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true })!;
    }

    public void Dispose()
    {
        _ffmpeg.StandardInput.Close();
        _ffmpeg.WaitForExit();
        _source.Dispose();
        File.WriteAllText(Path.Combine(_folder, _name + ".json"), JsonSerializer.Serialize(new { length = Seconds, width = Width, height = Height, scale = Scale, pointer = _pointer, moves = _moves, taps = _taps, cues = _cues }, s_indented));
    }

    /// <summary>A quiet teal to navy gradient with a little noise, so that it shows no bands.</summary>
    private static ImageBrush Wallpaper(int w, int h)
    {
        (double R, double G, double B)[] stops = [(0x3E, 0x8C, 0x8A), (0x2F, 0x62, 0x82), (0x35, 0x44, 0x78)];
        var noise = new Random(7);
        var pixels = new byte[w * h * 4];
        for (int y = 0, i = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double p = (0.45 * x / w + 0.55 * y / h) * 2, n = noise.NextDouble();
                var (a, b, t) = p < 1 ? (stops[0], stops[1], p) : (stops[1], stops[2], p - 1);
                pixels[i++] = (byte)(a.B + (b.B - a.B) * t + n); pixels[i++] = (byte)(a.G + (b.G - a.G) * t + n); pixels[i++] = (byte)(a.R + (b.R - a.R) * t + n); pixels[i++] = 255;
            }
        var picture = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, pixels, w * 4);
        picture.Freeze();
        return new ImageBrush(picture) { Stretch = Stretch.Fill };
    }

    /// <summary>Puts a window on the desktop: rounded, with a shadow that is drawn once.</summary>
    public Border Window(FrameworkElement content, double x, double y, double width, double height, Brush background)
    {
        const double pad = 60;
        var shape = new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(12), Margin = new Thickness(pad), Opacity = 0.5, Effect = new BlurEffect { Radius = 44 } };
        shape.Measure(new Size(width + 2 * pad, height + 2 * pad));
        shape.Arrange(new Rect(0, 0, width + 2 * pad, height + 2 * pad));
        var soft = new RenderTargetBitmap((int)(width + 2 * pad), (int)(height + 2 * pad), 96, 96, PixelFormats.Pbgra32);
        soft.Render(shape);
        Place(new Image { Source = soft, Width = width + 2 * pad, Height = height + 2 * pad }, x - pad, y - pad + 14);
        var window = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(10), Background = background, Child = content };
        window.Clip = new RectangleGeometry(new Rect(0, 0, width, height), 10, 10);
        Place(window, x, y);
        return window;
    }
    public void Place(UIElement element, double x, double y) { Canvas.SetLeft(element, x); Canvas.SetTop(element, y); Root.Children.Add(element); }

    // ---- Time ----

    private static object s_testClock = null!, s_timeManager = null!;
    private double _began;
    /// <summary>WPF's animations follow the film (its own clock for tests), however long a picture takes.</summary>
    private void TakeClock()
    {
        var context = typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext")!.GetMethod("From", Any)!.Invoke(null, [Dispatcher.CurrentDispatcher])!;
        s_timeManager = context.GetType().GetProperty("TimeManager", Any)!.GetValue(context)!;
        var clock = s_timeManager.GetType().GetProperty("Clock", Any)!;
        object current = clock.GetValue(s_timeManager)!;
        _began = 1000 + ((TimeSpan)current.GetType().GetInterfaces().First(i => i.Name == "IClock").GetProperty("CurrentTime")!.GetValue(current)!).TotalSeconds;
        s_testClock = Activator.CreateInstance(s_timeManager.GetType().GetNestedType("TestTimingClock", Any)!, nonPublic: true)!;
        clock.SetValue(s_timeManager, s_testClock);
        Tick(0);
    }
    private void Tick(double seconds)
    {
        s_testClock.GetType().GetProperty("CurrentTime", Any)!.SetValue(s_testClock, TimeSpan.FromSeconds(_began + seconds));
        s_timeManager.GetType().GetMethod("Tick", Any)!.Invoke(s_timeManager, null);
    }

    public static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
    public void Arrange()
    {
        Pump();
        Root.Measure(new Size(Width, Height));
        Root.Arrange(new Rect(0, 0, Width, Height));
        Root.UpdateLayout();
    }
    /// <summary>Lets everything load and finish its first animations, before the film begins.</summary>
    public void Settle(Func<bool> ready)
    {
        var limit = Stopwatch.StartNew();
        while (!ready()) { if (limit.Elapsed.TotalSeconds > 20) throw new TimeoutException("The scene did not get ready."); Arrange(); Thread.Sleep(10); }
        for (int i = 0; i < 40; i++) { _began += 0.05; Tick(Seconds); Arrange(); }
    }
    public void Save(string path)
    {
        Shoot();
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(_bitmap));
        using var file = File.Create(path);
        png.Save(file);
    }
    private void Shoot()
    {
        Tick(Seconds);
        Pump();
        Tick(Seconds);   // animations that began a moment ago
        Arrange();
        _bitmap.Clear();
        _bitmap.Render(Root);
        _bitmap.CopyPixels(_pixels, _bitmap.PixelWidth * 4, 0);
        _ffmpeg.StandardInput.BaseStream.Write(_pixels);
        _frame++;
    }
    /// <summary>How much longer the pauses last: the wide tour is slower than the short.</summary>
    public double Calm = 1;
    public void Wait(double seconds) => Play(seconds * Calm, _ => { });
    /// <summary>Runs <paramref name="draw"/> with 0 to 1 over the seconds.</summary>
    public void Play(double seconds, Action<double> draw)
    {
        int frames = Math.Max(1, (int)Math.Round(seconds * Fps));
        for (int i = 1; i <= frames; i++) { draw((double)i / frames); Shoot(); }
    }

    // ---- Pointer: drawn later, from these numbers ----

    public void Point(double x, double y) { _pointer = [x, y]; _at = (x, y); }
    public void Move(Point to, double seconds)
    {
        _moves.Add(new { t = Seconds, length = seconds, x = to.X, y = to.Y });
        Play(seconds, _ => { });
        _at = (to.X, to.Y);
    }
    public void Tap() => _taps.Add(new { t = Seconds, x = _at.X, y = _at.Y });
    public void Cue(string name) => _cues.Add(new { t = Seconds, name });

    // ---- Finding things ----

    public T Find<T>(string automationId) where T : FrameworkElement =>
        Descendants(Root).OfType<T>().FirstOrDefault(e => AutomationProperties.GetAutomationId(e) == automationId) ?? throw new InvalidOperationException("Not on the stage: " + automationId);
    public Point Middle(FrameworkElement element) { Arrange(); return element.TranslatePoint(new Point(element.ActualWidth / 2, element.ActualHeight / 2), Root); }
    public Rect Area(FrameworkElement element) { Arrange(); return element.TransformToAncestor(Root).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight)); }
    public static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var deeper in Descendants(child)) yield return deeper;
        }
    }
}
