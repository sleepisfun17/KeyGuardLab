using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace KeyGuard.Tests;

/// <summary>
/// One long-lived STA thread with a dispatcher and an <see cref="Application"/> that merges the same
/// resource dictionaries as App.xaml. The real App class is never constructed (single-instance, tray).
/// </summary>
internal static class WpfHost
{
    private static readonly Dispatcher UiDispatcher = Start();

    [ModuleInitializer]
    internal static void UseScratchDataDirectory() =>
        Environment.SetEnvironmentVariable("KEYGUARD_DATA_DIRECTORY",
            Path.Combine(Path.GetTempPath(), "KeyGuardLab.Tests", Environment.ProcessId.ToString()));

    internal static void Run(Action action) => UiDispatcher.Invoke(action);

    private static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ThemesDictionary { Theme = ApplicationTheme.Dark });
            app.Resources.MergedDictionaries.Add(new ControlsDictionary());
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/KeyGuard.App;component/Theme.xaml")
            });
            ready.Set();
            Dispatcher.Run();
        })
        { IsBackground = true, Name = "KeyGuard.Tests.STA" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    }
}
