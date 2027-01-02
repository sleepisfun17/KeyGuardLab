// Films the scenes of the promo video. Usage: dotnet run -- <folder for the clips> [--scale=1] <scene>
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace KeyGuard.Film;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string folder = Path.GetFullPath(args[0]);
        double scale = double.Parse(args.FirstOrDefault(a => a.StartsWith("--scale="))?[8..] ?? "2", System.Globalization.CultureInfo.InvariantCulture);
        string[] scenes = args.Skip(1).Where(a => !a.StartsWith("--")).ToArray();
        if (scenes.Length != 1) { Console.Error.WriteLine("One scene per run: " + string.Join(", ", Scenes.All.Keys)); return 1; }
        // Its own data folder, never %LOCALAPPDATA%\KeyGuardLab. The app reads this name once, at the start.
        string data = Path.Combine(Path.GetTempPath(), "keyguard-film-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(data);
        Environment.SetEnvironmentVariable("KEYGUARD_DATA_DIRECTORY", data);
        AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable", true);
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            // Without a running app, waiting code would otherwise come back on another thread.
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            app.Resources.MergedDictionaries.Add(new ThemesDictionary { Theme = ApplicationTheme.Dark });
            app.Resources.MergedDictionaries.Add(new ControlsDictionary());
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/KeyGuard.App;component/Theme.xaml") });
            KeyGuard.App.App.UseThemeAccent(app);
            KeyGuard.App.Animation.Motion.IsEnabledProvider = static () => true;
            Scenes.All[scenes[0]](new Scenes(folder, scenes[0], scale, data));
            Console.WriteLine(scenes[0] + " filmed");
            return 0;
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(data, true);
        }
    }
}
