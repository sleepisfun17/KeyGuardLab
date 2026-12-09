using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using KeyGuard.App.Models;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;

namespace KeyGuard.App.ViewModels;

public sealed partial class KeyTile(KeyGeometry geometry) : ObservableObject
{
    internal static IReadOnlyList<HeatmapBand> PressLegend { get; } =
    [
        new("Unused", BrushFor(0x232B3B)), new("Rare", BrushFor(0x243D68)),
        new("Light", BrushFor(0x2A508D)), new("Frequent", BrushFor(0x3466AA)), new("Highest", BrushFor(0x5A7CC5))
    ];

    public KeyGeometry Geometry { get; } = geometry;
    public string AutomationId => Geometry.Key is { } key ? $"Key-{KeyAddress.Format(key)}" : $"Key-{Geometry.Label}";
    public bool SupportsInput => Geometry.Key.HasValue;
    public Brush Fill => PressLegend[Heat.PressBand].Fill;
    public bool HasBlockedChatter => Heat.Blocked > 0;
    public string CountLabel => Heat.Presses switch
    {
        0 => "",
        >= 1_000_000_000 => $"{Heat.Presses / 1_000_000_000d:0.#}B",
        >= 1_000_000 => $"{Heat.Presses / 1_000_000d:0.#}M",
        >= 1_000 => $"{Heat.Presses / 1_000d:0.#}k",
        _ => Heat.Presses.ToString()
    };
    public bool HasDebounceSuggestion => SuggestedDebounceMs.HasValue;
    public bool HasDebounce => SupportsInput && DebounceMs > 0;
    public string Tooltip
    {
        get
        {
            if (!SupportsInput)
            {
                return $"{Geometry.Label} · hardware function";
            }

            string text = $"{Geometry.Label} · {Heat.Presses:N0} presses · {Heat.Blocked:N0} blocked";
            if (HasDebounce)
            {
                text += $" · Debounce {DebounceMs} ms";
            }

            return SuggestedDebounceMs is int candidate ? $"{text} · Try {candidate} ms" : text;
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Fill))]
    [NotifyPropertyChangedFor(nameof(HasBlockedChatter))]
    [NotifyPropertyChangedFor(nameof(CountLabel))]
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    private HeatmapValue _heat;

    [ObservableProperty]
    private bool _selected;

    [ObservableProperty]
    private bool _isHighlighted;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDebounceSuggestion))]
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    private int? _suggestedDebounceMs;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDebounce))]
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    private int _debounceMs;

    internal void ShowCounts(long presses, long blocked, long mostPresses)
    {
        int band = (presses / (double)Math.Max(1, mostPresses)) switch
        {
            0 => 0, <= .1 => 1, <= .25 => 2, <= .6 => 3, _ => 4
        };
        Heat = new(presses, blocked, band);
    }

    private static Brush BrushFor(int rgb)
    {
        var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        brush.Freeze();
        return brush;
    }
}

public sealed record HeatmapBand(string Label, Brush Fill);

public readonly record struct HeatmapValue(long Presses, long Blocked, int PressBand);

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
