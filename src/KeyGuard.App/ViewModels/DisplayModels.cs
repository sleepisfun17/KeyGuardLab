using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using KeyGuard.App.Models;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;

namespace KeyGuard.App.ViewModels;

public sealed partial class KeyTile(KeyGeometry geometry) : ObservableObject
{
    private static readonly Brush[] Heat =
    [
        BrushFor(0x232B3B), BrushFor(0x214853), BrushFor(0x2D5968), BrushFor(0x8B4E3A), BrushFor(0xAF4D4B)
    ];

    public KeyGeometry Geometry { get; } = geometry;
    public string AutomationId => Geometry.Key is { } key ? $"Key-{KeyAddress.Format(key)}" : $"Key-{Geometry.Label}";
    public bool SupportsInput => Geometry.Key.HasValue;
    public Brush Fill => Heat[Blocked switch { 0 => 0, < 5 => 1, < 20 => 2, < 50 => 3, _ => 4 }];
    public string CountLabel => Blocked == 0 ? "" : Blocked > 999 ? "999+" : Blocked.ToString();
    public bool HasDebounceSuggestion => SuggestedDebounceMs.HasValue;
    public string Tooltip
    {
        get
        {
            if (!SupportsInput)
            {
                return $"{Geometry.Label} · hardware function";
            }

            string counts = $"{Geometry.Label} · {Blocked:N0} blocked";
            return SuggestedDebounceMs is int candidate ? $"{counts} · Try {candidate} ms" : counts;
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Fill))]
    [NotifyPropertyChangedFor(nameof(CountLabel))]
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    private long _blocked;

    [ObservableProperty]
    private bool _selected;

    [ObservableProperty]
    private bool _isHighlighted;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDebounceSuggestion))]
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    private int? _suggestedDebounceMs;

    private static Brush BrushFor(int rgb)
    {
        var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        brush.Freeze();
        return brush;
    }
}

public sealed record HistoryRange(string Label, int? CalendarDays)
{
    internal DateTimeOffset? Start()
    {
        if (CalendarDays is not int days)
        {
            return null;
        }

        return new DateTimeOffset(DateTime.Today.AddDays(1 - days));
    }
}

public sealed record HistogramBar(string Tooltip, double Height, bool HasSamples);

public sealed record LiveInterval(string Time, string Key, string Gap, bool Blocked)
{
    public string Decision => Blocked ? "Blocked" : "Passed";
}
