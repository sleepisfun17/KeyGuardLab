using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;

namespace KeyGuard.App;

public partial class App : Application
{
    private EventWaitHandle? _openWindow;
    private RegisteredWaitHandle? _openWindowWait;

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
        base.OnStartup(e);
        var window = new MainWindow(minimized);
        MainWindow = window;
        window.Show();
        _openWindowWait = ThreadPool.RegisterWaitForSingleObject(openWindow,
            (_, _) => Dispatcher.BeginInvoke((Action)window.ShowFromTray),
            null, Timeout.Infinite, executeOnlyOnce: false);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _openWindowWait?.Unregister(null);
        _openWindow?.Dispose();
        base.OnExit(e);
    }
}
