using System.Windows;

namespace KeyGuard.App.Animation;

/// <summary>
/// Attached behavior that shows and hides an element with a short fade/glide instead of a hard cut.
/// Bind <see cref="IsPresentProperty"/> instead of Visibility. The element should start Collapsed.
/// A generation counter makes a fast second change cancel a stale exit.
/// </summary>
internal static class Presence
{
    public static readonly DependencyProperty IsPresentProperty = DependencyProperty.RegisterAttached(
        "IsPresent", typeof(bool), typeof(Presence), new PropertyMetadata(false, OnIsPresentChanged));

    public static readonly DependencyProperty OffsetXProperty = DependencyProperty.RegisterAttached(
        "OffsetX", typeof(double), typeof(Presence), new PropertyMetadata(0d));

    public static readonly DependencyProperty OffsetYProperty = DependencyProperty.RegisterAttached(
        "OffsetY", typeof(double), typeof(Presence), new PropertyMetadata(0d));

    /// <summary>Appear instantly and only animate the exit (used for key press highlights).</summary>
    public static readonly DependencyProperty InstantEnterProperty = DependencyProperty.RegisterAttached(
        "InstantEnter", typeof(bool), typeof(Presence), new PropertyMetadata(false));

    public static readonly DependencyProperty ExitMsProperty = DependencyProperty.RegisterAttached(
        "ExitMs", typeof(double), typeof(Presence), new PropertyMetadata((double)Motion.ExitMs));

    private static readonly DependencyProperty GenerationProperty = DependencyProperty.RegisterAttached(
        "Generation", typeof(int), typeof(Presence), new PropertyMetadata(0));

    public static bool GetIsPresent(DependencyObject element) => (bool)element.GetValue(IsPresentProperty);
    public static void SetIsPresent(DependencyObject element, bool value) => element.SetValue(IsPresentProperty, value);
    public static double GetOffsetX(DependencyObject element) => (double)element.GetValue(OffsetXProperty);
    public static void SetOffsetX(DependencyObject element, double value) => element.SetValue(OffsetXProperty, value);
    public static double GetOffsetY(DependencyObject element) => (double)element.GetValue(OffsetYProperty);
    public static void SetOffsetY(DependencyObject element, double value) => element.SetValue(OffsetYProperty, value);
    public static bool GetInstantEnter(DependencyObject element) => (bool)element.GetValue(InstantEnterProperty);
    public static void SetInstantEnter(DependencyObject element, bool value) => element.SetValue(InstantEnterProperty, value);
    public static double GetExitMs(DependencyObject element) => (double)element.GetValue(ExitMsProperty);
    public static void SetExitMs(DependencyObject element, double value) => element.SetValue(ExitMsProperty, value);

    private static void OnIsPresentChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not UIElement element)
        {
            return;
        }

        int generation = (int)element.GetValue(GenerationProperty) + 1;
        element.SetValue(GenerationProperty, generation);
        bool present = (bool)args.NewValue;
        double x = GetOffsetX(element);
        double y = GetOffsetY(element);

        // Elements that are not on screen yet (initial binding, hidden window) never animate.
        bool animate = element.IsVisible || (present && element is FrameworkElement { IsLoaded: true });
        System.Windows.Media.TranslateTransform transform = Motion.EnsureTranslate(element);

        if (present)
        {
            element.Visibility = Visibility.Visible;
            if (!animate || GetInstantEnter(element))
            {
                Motion.Settle(element, transform, opacity: 1);
            }
            else
            {
                Motion.PlayEnter(element, x, y);
            }

            return;
        }

        if (!element.IsVisible)
        {
            Motion.Settle(element, transform, opacity: 1);
            element.Visibility = Visibility.Collapsed;
            return;
        }

        Motion.PlayExit(element, x, y, (int)GetExitMs(element), () =>
        {
            if ((int)element.GetValue(GenerationProperty) != generation)
            {
                return;
            }

            Motion.Settle(element, transform, opacity: 1);
            element.Visibility = Visibility.Collapsed;
        });
    }
}
