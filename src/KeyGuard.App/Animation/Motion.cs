using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KeyGuard.App.Animation;

/// <summary>
/// Motion tokens and one-shot helpers. Only Opacity and RenderTransform are animated, every run is
/// finite, and nothing here is ever called from the keyboard hook thread.
/// </summary>
internal static class Motion
{
    internal const int EnterMs = 200;
    internal const int ExitMs = 130;
    internal const int MorphMs = 120;
    internal const int PressDecayMs = 160;
    internal const int StaggerStepMs = 35;
    internal const int MaxStaggerItems = 6;

    private static readonly IEasingFunction EaseOutCurve = Freeze(new QuinticEase { EasingMode = EasingMode.EaseOut });
    private static readonly IEasingFunction ExitCurve = Freeze(new QuadraticEase { EasingMode = EasingMode.EaseIn });

    /// <summary>Test seam. Reads the Windows "Animation effects" setting on every call.</summary>
    internal static Func<bool> IsEnabledProvider { get; set; } = static () => SystemParameters.ClientAreaAnimation;

    internal static bool IsEnabled => IsEnabledProvider();

    /// <summary>Fade and glide an element in. Snaps to the final state when animations are off.</summary>
    internal static void PlayEnter(UIElement element, double offsetX, double offsetY, int delayMs = 0)
    {
        TranslateTransform transform = EnsureTranslate(element);
        if (!IsEnabled)
        {
            Settle(element, transform, opacity: 1);
            return;
        }

        element.Opacity = 0;
        transform.X = offsetX;
        transform.Y = offsetY;
        TimeSpan begin = TimeSpan.FromMilliseconds(delayMs);
        // Opacity owns the completion callback; translate clocks only exist for axes that actually move.
        Run(element, UIElement.OpacityProperty, 0, 1, EnterMs, EaseOutCurve, begin,
            () => Settle(element, transform, opacity: 1));
        if (offsetX != 0)
        {
            Run(transform, TranslateTransform.XProperty, offsetX, 0, EnterMs, EaseOutCurve, begin, null);
        }

        if (offsetY != 0)
        {
            Run(transform, TranslateTransform.YProperty, offsetY, 0, EnterMs, EaseOutCurve, begin, null);
        }
    }

    /// <summary>Fade and glide an element out, then call <paramref name="done"/> unless superseded.</summary>
    internal static void PlayExit(UIElement element, double offsetX, double offsetY, int durationMs, Action done)
    {
        if (!IsEnabled)
        {
            done();
            return;
        }

        TranslateTransform transform = EnsureTranslate(element);
        Run(element, UIElement.OpacityProperty, element.Opacity, 0, durationMs, ExitCurve, TimeSpan.Zero, done);
        if (offsetX != 0)
        {
            Run(transform, TranslateTransform.XProperty, transform.X, offsetX / 2, durationMs, ExitCurve, TimeSpan.Zero, null);
        }

        if (offsetY != 0)
        {
            Run(transform, TranslateTransform.YProperty, transform.Y, offsetY / 2, durationMs, ExitCurve, TimeSpan.Zero, null);
        }
    }

    /// <summary>Brief dip-and-recover for a value that was swapped (Morph / cross-fade). Base opacity stays 1.</summary>
    internal static void Pulse(UIElement element, double from, int durationMs = MorphMs)
    {
        if (!IsEnabled || !element.IsVisible)
        {
            return;
        }

        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(durationMs))
        {
            EasingFunction = EaseOutCurve,
            FillBehavior = FillBehavior.Stop
        });
    }

    /// <summary>Drop any running clock and restore the resting state.</summary>
    internal static void Settle(UIElement element, TranslateTransform transform, double opacity)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        transform.BeginAnimation(TranslateTransform.XProperty, null);
        transform.BeginAnimation(TranslateTransform.YProperty, null);
        element.Opacity = opacity;
        transform.X = 0;
        transform.Y = 0;
    }

    internal static TranslateTransform EnsureTranslate(UIElement element)
    {
        if (element.RenderTransform is TranslateTransform existing && !existing.IsFrozen)
        {
            return existing;
        }

        var created = new TranslateTransform();
        element.RenderTransform = created;
        return created;
    }

    private static void Run(IAnimatable target, DependencyProperty property, double from, double to, int ms,
        IEasingFunction easing, TimeSpan begin, Action? completed)
    {
        var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = easing,
            BeginTime = begin,
            FillBehavior = FillBehavior.HoldEnd
        };
        if (completed is not null)
        {
            animation.Completed += (_, _) => completed();
        }

        target.BeginAnimation(property, animation);
    }

    private static T Freeze<T>(T value) where T : Freezable
    {
        value.Freeze();
        return value;
    }
}
