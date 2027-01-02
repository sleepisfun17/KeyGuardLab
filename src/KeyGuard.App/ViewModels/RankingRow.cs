using CommunityToolkit.Mvvm.ComponentModel;
using KeyGuard.App.Persistence;
using KeyGuard.App.Models;
using KeyGuard.Core.Profiles;

namespace KeyGuard.App.ViewModels;

/// <summary>One key in the ranking table.</summary>
public sealed partial class RankingRow : ObservableObject
{
    private const double BarWidth = 110;
    private long _mostChatter;

    internal RankingRow(RankedKey values, long mostChatter)
    {
        Values = values;
        _mostChatter = mostChatter;
    }

    internal RankedKey Values { get; private set; }
    public string Label => KeyboardLayouts.LabelFor(Values.Key);
    public int Rank => Values.Rank;
    public long Presses => Values.Presses;
    public long Blocked => Values.Blocked;
    public long GetsThrough => Values.GetsThrough;
    public long Chatter => Values.Chatter;
    public double Rate => Values.Rate;
    public int DebounceMs => Values.DebounceMs;
    public string DebounceText => Values.DebounceMs == 0 ? "off" : $"{Values.DebounceMs} ms";
    public double BlockedWidth => Scale(Values.Blocked);
    public double GetsThroughWidth => Scale(Values.GetsThrough);
    public bool HasGetsThrough => Values.GetsThrough > 0;
    public bool HasSuggestion => Values.SuggestedMs.HasValue;
    public int SuggestedMs => Values.SuggestedMs ?? 0;
    public string ActionText => Values.SuggestedMs is int ms ? $"Apply {ms} ms" : HasGetsThrough ? "Too few to tell" : "Covered";
    public string ActionName => Values.SuggestedMs is null ? ActionText : $"{ActionText} to {Label}";
    public override string ToString() => Summary;
    public string Summary => $"{Label}: {Blocked:N0} blocked, {GetsThrough:N0} gets through, debounce {DebounceText}";

    internal void Update(RankedKey values, long mostChatter)
    {
        if (Values != values || _mostChatter != mostChatter)
        {
            Values = values;
            _mostChatter = mostChatter;
            OnPropertyChanged(string.Empty);
        }
    }

    private double Scale(long count) => _mostChatter == 0 ? 0 : BarWidth * count / _mostChatter;
}
