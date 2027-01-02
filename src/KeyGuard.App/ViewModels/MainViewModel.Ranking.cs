using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyGuard.App.Models;
using KeyGuard.App.Persistence;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;

namespace KeyGuard.App.ViewModels;

internal sealed partial class MainViewModel
{
    private const int RankingTab = 1;
    private bool _syncingRankingSelection;

    /// <summary>Asks before several keys change at once.</summary>
    internal Func<string, Task<bool>>? ConfirmApplySuggestions { get; set; }

    // Rows are updated in place so sorting, scrolling and selection survive a refresh.
    public ObservableCollection<RankingRow> Ranking { get; } = [];
    public bool ShowRanking => DashboardTab == RankingTab;
    public bool ShowHeatmap => !ShowRanking;
    public bool HasRanking => Ranking.Count != 0;
    public bool HasUndatedNote => ShowRanking && SelectedRange.CalendarDays.HasValue;
    public int SuggestionCount => Ranking.Count(row => row.Values.SuggestedMs.HasValue);
    public bool HasSuggestions => SuggestionCount > 0;
    public string ApplyAllText => $"Apply all suggestions ({SuggestionCount})";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRanking))]
    [NotifyPropertyChangedFor(nameof(ShowHeatmap))]
    [NotifyPropertyChangedFor(nameof(HasUndatedNote))]
    private int _dashboardTab;

    [ObservableProperty]
    private RankingRow? _selectedRankingRow;

    partial void OnDashboardTabChanged(int value) => RefreshRanking();

    partial void OnSelectedRankingRowChanged(RankingRow? value)
    {
        if (!_syncingRankingSelection && value is not null)
        {
            InspectKey(value.Values.Key);
        }
    }

    private void SyncSelectedRankingRow()
    {
        // No row stays selected while the inspector is closed, so a click on any row opens it again.
        RankingRow? match = InspectorOpen ? Ranking.FirstOrDefault(row => row.Values.Key == SelectedKey) : null;
        if (SelectedRankingRow == match)
        {
            return;
        }

        _syncingRankingSelection = true;
        SelectedRankingRow = match;
        _syncingRankingSelection = false;
    }

    private Dictionary<PhysicalKey, long[]>? ReadPassedInRange(string profileId, DateTimeOffset? since) =>
        since is { } start ? _store.ReadPassedRepeats(profileId, start) : null;

    private void RefreshRanking()
    {
        if (!ShowRanking || SelectedProfile is not { } profile)
        {
            return;
        }

        UpdateRanking(Ranking, ChatterRanking.Build(_totals, _passedInRange, _chatter, profile.GetThreshold),
            key => profile.KeyThresholdsMs.TryGetValue(KeyAddress.Format(key), out int ms) && ms != profile.DefaultThresholdMs);
        ICollectionView view = CollectionViewSource.GetDefaultView(Ranking);
        if (view.SortDescriptions.Count == 0)
        {
            // Setting the first sort also refreshes the view.
            view.SortDescriptions.Add(new SortDescription(nameof(RankingRow.Rank), ListSortDirection.Ascending));
        }
        else
        {
            view.Refresh();
        }
        SyncSelectedRankingRow();
        OnPropertyChanged(nameof(HasRanking));
        OnPropertyChanged(nameof(HasSuggestions));
        OnPropertyChanged(nameof(ApplyAllText));
    }

    /// <summary>Shows keys that chatter or have a per-key debounce, reusing the rows already on screen.</summary>
    internal static void UpdateRanking(ObservableCollection<RankingRow> rows, IReadOnlyList<RankedKey> ranking,
        Func<PhysicalKey, bool>? hasPerKeyDebounce = null)
    {
        // The ranking also counts healthy keys, so the visible rows get their own numbers without gaps.
        RankedKey[] shown = ranking.Where(key =>
            key.Chatter > 0 || key.SuggestedMs.HasValue ||
            (hasPerKeyDebounce is null ? key.DebounceMs > 0 : hasPerKeyDebounce(key.Key)))
            .Select((key, index) => key with { Rank = index + 1 }).ToArray();
        long most = shown.Length == 0 ? 0 : shown.Max(key => key.Chatter);
        var existing = rows.ToDictionary(row => row.Values.Key);
        foreach (RankedKey key in shown)
        {
            if (existing.Remove(key.Key, out RankingRow? row))
            {
                row.Update(key, most);
            }
            else
            {
                rows.Add(new RankingRow(key, most));
            }
        }

        foreach (RankingRow gone in existing.Values)
        {
            rows.Remove(gone);
        }
    }

    [RelayCommand]
    private void ApplyRankedSuggestion(RankingRow? row)
    {
        if (row?.Values.SuggestedMs is int milliseconds)
        {
            ApplyDebounce([(row.Values.Key, milliseconds)]);
        }
    }

    [RelayCommand]
    private async Task ApplyAllSuggestionsAsync()
    {
        RankedKey[] keys = Ranking.Select(row => row.Values).Where(key => key.SuggestedMs.HasValue).OrderBy(key => key.Rank).ToArray();
        if (keys.Length == 0)
        {
            return;
        }

        string changes = string.Join("\n", keys.Select(key =>
            $"{KeyboardLayouts.LabelFor(key.Key)}: {key.DebounceMs} → {key.SuggestedMs} ms"));
        if (ConfirmApplySuggestions is null || await ConfirmApplySuggestions(changes))
        {
            ApplyDebounce(keys.Select(key => (key.Key, key.SuggestedMs!.Value)));
        }
    }

    private void ApplyDebounce(IEnumerable<(PhysicalKey Key, int Milliseconds)> changes)
    {
        if (SelectedProfile is not { } profile)
        {
            return;
        }

        foreach (var (key, milliseconds) in changes)
        {
            profile.KeyThresholdsMs[KeyAddress.Format(key)] = milliseconds;
            _engine?.SetThreshold(key, milliseconds);
        }

        ReadThreshold();
        ScheduleSave();
        UpdateCaptureStatus();
        RefreshKeyMarkers();
        RefreshHistogram();
        RefreshRanking();
    }
}
