using System.Diagnostics;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Xunit;

namespace KeyGuard.Tests;

[Collection("Wpf")]
public sealed class StepperButtonTests
{
    [Fact]
    public void HoldingAStepperRepeatsUntilItIsReleased() => WpfHost.Run(() =>
    {
        int steps = 0;
        using HwndSource source = Show(out RepeatButton button, () => steps++);

        Send(button, source, Key.Space, Keyboard.KeyDownEvent);
        Assert.Equal(1, steps);
        var waited = Stopwatch.StartNew();
        while (steps < 4 && waited.Elapsed < TimeSpan.FromSeconds(5))
        {
            Pump(20);
        }
        Assert.True(steps >= 4, $"Only {steps} steps while held.");

        Send(button, source, Key.Space, Keyboard.KeyUpEvent);
        int released = steps;
        Pump(200);
        Assert.Equal(released, steps);
    });

    [Fact]
    public void EnterStepsOnce() => WpfHost.Run(() =>
    {
        int steps = 0;
        using HwndSource source = Show(out RepeatButton button, () => steps++);

        Send(button, source, Key.Enter, Keyboard.KeyDownEvent);
        Send(button, source, Key.Enter, Keyboard.KeyUpEvent);
        Assert.Equal(1, steps);
    });

    /// <summary>Puts a stepper in a window that is never shown, because key events need one.</summary>
    private static HwndSource Show(out RepeatButton button, Action step)
    {
        button = new RepeatButton { Style = (Style)Application.Current.FindResource("StepperButton") };
        button.Click += (_, _) => step();
        return new HwndSource(new HwndSourceParameters("Stepper test") { WindowStyle = 0 }) { RootVisual = button };
    }

    private static void Send(UIElement target, PresentationSource source, Key key, RoutedEvent routedEvent) =>
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = routedEvent });

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
