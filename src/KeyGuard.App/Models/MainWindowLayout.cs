namespace KeyGuard.App.Models;

/// <summary>Sizes of the main window's cards.</summary>
internal static class MainWindowLayout
{
    public const int DefaultInspectorWidth = 306;
    public const int MinimumInspectorWidth = 280;
    public const int MaximumInspectorWidth = 560;
    /// <summary>The page beside the inspector needs this much for its cards and the live tester.</summary>
    public const double MinimumPageWidth = 700;
    public const double DefaultKeyboardHeight = 320;

    /// <summary>The chosen inspector width, reduced when the window has no room for it.</summary>
    /// <param name="overlaps">True when the inspector opens over the page instead of beside it.</param>
    public static double FitInspector(double chosen, double available, bool overlaps)
    {
        double most = Math.Min(MaximumInspectorWidth, available - (overlaps ? 40 : MinimumPageWidth));
        return Math.Clamp(chosen, MinimumInspectorWidth, Math.Max(MinimumInspectorWidth, most));
    }

    /// <summary>The height the keyboard can use without making the page scroll, but never less than the default.</summary>
    /// <param name="other">Height of everything else on the page.</param>
    public static double FitKeyboard(double viewport, double other) =>
        Math.Max(DefaultKeyboardHeight, Math.Floor(viewport - other));
}
