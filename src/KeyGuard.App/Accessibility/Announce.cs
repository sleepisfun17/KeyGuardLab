using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Threading;

namespace KeyGuard.App.Accessibility;

/// <summary>
/// Makes a screen reader read an element when a bound value changes. WPF does not do this by itself,
/// even when AutomationProperties.LiveSetting is set.
/// </summary>
internal static class Announce
{
    /// <summary>The value to watch. Bind it to the state behind a text that changes too often to read every time.</summary>
    public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached(
        "On", typeof(object), typeof(Announce), new PropertyMetadata(null, OnChanged));

    private static readonly DependencyProperty PendingProperty = DependencyProperty.RegisterAttached(
        "Pending", typeof(bool), typeof(Announce), new PropertyMetadata(false));

    public static object? GetOn(DependencyObject element) => element.GetValue(OnProperty);
    public static void SetOn(DependencyObject element, object? value) => element.SetValue(OnProperty, value);

    /// <summary>Test seam. Background windows stay quiet.</summary>
    internal static Func<UIElement, bool> IsActiveProvider { get; set; } =
        static element => Window.GetWindow(element) is { IsActive: true };

    /// <summary>Test seam.</summary>
    internal static Action<UIElement> Raise { get; set; } = static element =>
    {
        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    };

    private static void OnChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        // The first value arrives before the element loads and is not news.
        if (sender is not FrameworkElement { IsLoaded: true } element || (bool)element.GetValue(PendingProperty))
        {
            return;
        }

        // Wait for the text and visibility bindings, and merge changes that belong together.
        element.SetValue(PendingProperty, true);
        element.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            element.SetValue(PendingProperty, false);
            if (element.IsVisible && IsActiveProvider(element))
            {
                Raise(element);
            }
        });
    }
}
