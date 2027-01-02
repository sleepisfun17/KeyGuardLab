using CommunityToolkit.Mvvm.ComponentModel;
using KeyGuard.App.Models;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;

namespace KeyGuard.App.ViewModels;

public sealed partial class KeyTile(KeyGeometry geometry) : ObservableObject
{
    internal static IReadOnlyList<HeatmapBand> PressLegend { get; } =
    [
        new("Unused", "Heat0Brush", "TextBrush"), new("Rare", "Heat1Brush", "TextBrush"),
        new("Light", "Heat2Brush", "TextBrush"), new("Moderate", "Heat3Brush", "TextBrush"),
        new("Frequent", "Heat4Brush", "HeatDarkTextBrush"), new("Heavy", "Heat5Brush", "HeatDarkTextBrush"),
        new("Highest", "Heat6Brush", "HeatDarkTextBrush")
    ];

    public KeyGeometry Geometry { get; } = geometry;

    // Screen readers name list items with ToString, here and in the other display models.
    public override string ToString() => Geometry.Label;

    public string AutomationId => Geometry.Key is { } key ? $"Key-{KeyAddress.Format(key)}" : $"Key-{Geometry.Label}";
    public bool SupportsInput => Geometry.Key.HasValue;
    public string FillKey => PressLegend[Heat.PressBand].FillKey;
    /// <summary>A lit key is bright whatever its heat, so its text turns dark.</summary>
    public string TextKey => IsHighlighted || IsBlockedFlash ? "HeatDarkTextBrush" : PressLegend[Heat.PressBand].TextKey;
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
    public bool HasSuspectedChatter => PassedChatter > 0;
    public bool HasDebounce => SupportsInput && DebounceMs > 0 && !IsDefaultDebounce;
    public bool HasSwitchChange => SwitchChangeText is not null;
    public string Tooltip
    {
        get
        {
            if (!SupportsInput)
            {
                return $"{Geometry.Label} · hardware function";
            }

            string text = $"{Geometry.Label} · {Heat.Presses:N0} presses · {Heat.Blocked:N0} blocked";
            if (DebounceMs > 0)
            {
                text += IsDefaultDebounce ? $" · Debounce {DebounceMs} ms (default)" : $" · Debounce {DebounceMs} ms";
            }
            else if (IsZeroOverride)
            {
                text += " · Debounce off (override)";
            }

            if (HasSuspectedChatter)
            {
                text += $" · Suspected chatter, about {PassedChatter:N0} got through";
            }

            if (SuggestedDebounceMs is int candidate)
            {
                text += $" · Try {candidate} ms";
            }

            return HasSwitchChange ? $"{text} · {SwitchChangeText}" : text;
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FillKey))]
    [NotifyPropertyChangedFor(nameof(TextKey))]
    [NotifyPropertyChangedFor(nameof(HasBlockedChatter))]
    [NotifyPropertyChangedFor(nameof(CountLabel))]
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    private HeatmapValue _heat;

    [ObservableProperty]
    private bool _selected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextKey))]
    private bool _isHighlighted;

    /// <summary>Chatter on this key was blocked a moment ago.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextKey))]
    private bool _isBlockedFlash;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDebounceSuggestion))]
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    private int? _suggestedDebounceMs;

    /// <summary>When the switch in this key was changed and where it came from, or null for the first one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSwitchChange))]
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    private string? _switchChangeText;

    /// <summary>Estimated chatter that reached apps, over all saved history.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSuspectedChatter))]
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    private long _passedChatter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDebounce))]
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    private int _debounceMs;

    /// <summary>True when DebounceMs comes from the profile default rather than a per-key override.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDebounce))]
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    private bool _isDefaultDebounce;

    /// <summary>True when a key is explicitly overridden to 0 ms while the profile default is positive.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    private bool _isZeroOverride;

    internal void ShowCounts(long presses, long blocked, long mostPresses)
    {
        // Space is pressed far more than any other key, so equal steps would leave most keys in one band.
        int band = (presses / (double)Math.Max(1, mostPresses)) switch
        {
            0 => 0, <= .01 => 1, <= .06 => 2, <= .16 => 3, <= .3 => 4, <= .45 => 5, _ => 6
        };
        Heat = new(presses, blocked, band);
    }
}

public sealed record HeatmapBand(string Label, string FillKey, string TextKey)
{
    public override string ToString() => Label;
}

public readonly record struct HeatmapValue(long Presses, long Blocked, int PressBand);

public sealed record HistoryRange(string Label, int? CalendarDays)
{
    public override string ToString() => Label;

    internal DateTimeOffset? Start()
    {
        if (CalendarDays is not int days)
        {
            return null;
        }

        return new DateTimeOffset(DateTime.Today.AddDays(1 - days));
    }
}

public sealed record HistogramBar(string Tooltip, double Height, bool HasSamples, bool PassesThreshold = false)
{
    public override string ToString() => Tooltip;
}

public sealed record LiveInterval(string Time, PhysicalKey PhysicalKey, string Key, string Gap, bool Blocked)
{
    public string Decision => Blocked ? "Blocked" : "Passed";
    public string Summary => $"{Key}, {Gap}, {Decision}, {Time}";
    public override string ToString() => Summary;
}
