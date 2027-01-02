using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using KeyGuard.App.Diagnostics;
using Wpf.Ui.Appearance;

namespace KeyGuard.App;

public partial class App : Application
{
    private EventWaitHandle? _openWindow;
    private RegisteredWaitHandle? _openWindowWait;
    private EventWaitHandle? _publishExit;
    private RegisteredWaitHandle? _publishExitWait;
    private Exception? _loggedCrash;

    internal static string DataDirectory { get; } = Path.GetFullPath(
        Environment.GetEnvironmentVariable("KEYGUARD_DATA_DIRECTORY") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KeyGuardLab"));

    protected override void OnStartup(StartupEventArgs e)
    {
        bool minimized = e.Args.Contains("--minimized", StringComparer.OrdinalIgnoreCase);
        string directory = Path.TrimEndingDirectorySeparator(DataDirectory).ToUpperInvariant();
        string id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(directory)));
        var scope = new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = true };
        var openWindow = new EventWaitHandle(false, EventResetMode.AutoReset, $"KeyGuardLab.OpenWindow.{id}",
            scope, out bool firstInstance);
        if (!firstInstance)
        {
            using (openWindow)
            {
                if (!minimized)
                {
                    openWindow.Set();
                }
            }

            Shutdown();
            return;
        }

        _openWindow = openWindow;
        StartErrorLogging();
        base.OnStartup(e);
        UseThemeAccent(this);
        var window = new MainWindow(minimized);
        MainWindow = window;
        window.Show();
        _openWindowWait = ThreadPool.RegisterWaitForSingleObject(openWindow,
            (_, _) => Dispatcher.BeginInvoke((Action)window.ShowFromTray),
            null, Timeout.Infinite, executeOnlyOnce: false);
        _publishExit = new EventWaitHandle(false, EventResetMode.AutoReset,
            $"KeyGuardLab.PublishExit.{Environment.ProcessId}", scope, out _);
        _publishExitWait = ThreadPool.RegisterWaitForSingleObject(_publishExit,
            (_, _) => Dispatcher.BeginInvoke((Action)window.RequestExit),
            null, Timeout.Infinite, executeOnlyOnce: true);
    }

    /// <summary>Buttons, checkboxes and sliders use the app's mint instead of the Windows accent color.</summary>
    internal static void UseThemeAccent(Application app)
    {
        Color accent = ((SolidColorBrush)app.FindResource("AccentBrush")).Color;
        // All four shades are given: from one color WPF-UI derives lighter ones that turn almost white.
        ApplicationAccentColorManager.Apply(accent, accent, accent, accent);
    }

    // Records crashes without handling them: after an unknown failure the app still exits, so the
    // keyboard hook is never left running in a broken process.
    private void StartErrorLogging()
    {
        AppLog.Directory = DataDirectory;
        DispatcherUnhandledException += OnDispatcherError;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            // Dispatcher crashes reach this too; they are already logged by OnDispatcherError.
            if (args.ExceptionObject is Exception error && !ReferenceEquals(error, _loggedCrash))
            {
                AppLog.Error("Unhandled", error);
            }
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppLog.Error("UnobservedTask", args.Exception);
            args.SetObserved();
        };
    }

    private void OnDispatcherError(object sender, DispatcherUnhandledExceptionEventArgs args)
    {
        _loggedCrash = args.Exception;
        AppLog.Error("Dispatcher", args.Exception);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _publishExitWait?.Unregister(null);
        _publishExit?.Dispose();
        _openWindowWait?.Unregister(null);
        _openWindow?.Dispose();
        base.OnExit(e);
    }
}
