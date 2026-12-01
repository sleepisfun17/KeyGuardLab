using System.Windows;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Windows;

namespace KeyGuard.App;

public partial class MainWindow : Window
{
    private LowLevelKeyboardHook? _hook;

    public MainWindow() => InitializeComponent();

    private async void StartHook(object sender, RoutedEventArgs args)
    {
        var engine = new ChatterFilterEngine(new Dictionary<PhysicalKey, int> { [new PhysicalKey(0x42)] = 40 });
        var hook = new LowLevelKeyboardHook(engine);
        _hook = hook;
        StartButton.IsEnabled = false;
        StopButton.IsEnabled = true;
        Status.Text = "Starting hook…";

        try
        {
            await hook.StartAsync();
            Status.Text = "Hook is active.";
            int samples = await Task.Run(async () =>
            {
                int count = 0;
                await foreach (var _ in hook.Telemetry.ReadAllAsync())
                {
                    count++;
                }

                return count;
            });
            string reason = hook.EmergencyStopped ? "Emergency stop." : "Hook is stopped.";
            Status.Text = $"{reason} Chatter samples received: {samples}.";
        }
        catch (OperationCanceledException)
        {
            Status.Text = "Hook is stopped.";
        }
        catch (Exception error)
        {
            Status.Text = $"Hook stopped. {error.Message}";
        }
        finally
        {
            hook.Stop();
            await hook.Stopped;
            _hook = null;
            StartButton.IsEnabled = true;
            StopButton.IsEnabled = false;
        }
    }

    private void StopHook(object sender, RoutedEventArgs args) => _hook?.Stop();

    protected override void OnClosed(EventArgs args)
    {
        _hook?.Stop();
        base.OnClosed(args);
    }
}
