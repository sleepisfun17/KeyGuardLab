using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyGuard.App.Diagnostics;
using KeyGuard.App.Models;
using KeyGuard.App.Persistence;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Telemetry;

namespace KeyGuard.App.ViewModels;

/// <summary>One line of the switch history in the Key Inspector.</summary>
internal sealed record SwitchHistoryRow(string Period, string Source, string Presses, string Blocked, string Rate, string Details, bool IsCurrent)
{
    // Screen readers use this as the row's name.
    public override string ToString() =>
        $"{Period}{(Source.Length == 0 ? "" : $", {Source}")}, {Presses} presses, {Blocked} blocked, bounce rate {Rate}";
}

internal sealed partial class MainViewModel
{
    private IReadOnlyList<SwitchPeriod> _switchPeriods = [];
    private KeyTotals _earlierInRange;
    private Dictionary<PhysicalKey, SwitchChange> _currentSwitches = [];

    /// <summary>A key to swap with, or what the last swap showed. Null when there is nothing to test.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSwapCard))]
    private SwapCard? _swapCard;

    public bool HasSwapCard => SwapCard is not null;

    [ObservableProperty]
    private SwapSuggestion? _selectedSwap;

    private void ClearSwitchDetails()
    {
        _switchPeriods = [];
        ShowSwapCard(null);
    }

    private void ShowSwapCard(SwapCard? card)
    {
        if (card == SwapCard)
        {
            return;
        }

        PhysicalKey? chosen = SelectedSwap?.Key;
        SwapCard = card;
        SelectedSwap = card?.Suggestions.FirstOrDefault(item => item.Key == chosen) ?? card?.Suggestions.FirstOrDefault();
    }

    private SwapCard? ReadSwapCard(PhysicalKey key, KeyboardLayout layout)
    {
        if (_store.ReadSwapTest(key) is { } test)
        {
            return SwapCard.ForTest(test);
        }

        Dictionary<PhysicalKey, KeyUse> use = _store.ReadKeyUse();
        return SwapAdvisor.NeedsTest(use.GetValueOrDefault(key))
            ? SwapCard.ForSuggestions(key, SwapAdvisor.Suggest(key, layout, use), use)
            : null;
    }

    /// <summary>Opens the "Switch changed" window. Returns false when it was cancelled.</summary>
    internal Func<SwitchChangeDraft, bool>? EditSwitchChange { get; set; }

    /// <summary>Asks before a recorded switch change is removed.</summary>
    internal Func<string, Task<bool>>? ConfirmUndoSwitchChange { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSwitchHistory))]
    private IReadOnlyList<SwitchHistoryRow> _switchHistory = [];

    public bool HasSwitchHistory => SwitchHistory.Count != 0;

    // Saved intervals have no date, so they start when the change was recorded, not when it was made.
    private string HistogramRange => _switchPeriods is [{ StartedBy: { } change }, ..]
        ? $"since {FormatDay(change.RecordedAt, DateTimeOffset.Now)}"
        : "all time";

    /// <summary>What the numbers at the top of the Key Inspector cover.</summary>
    [ObservableProperty]
    private string _inspectorRange = AllTimeRange.Label;

    [RelayCommand(CanExecute = nameof(CanChangeProfile))]
    private async Task RecordSwitchChangeAsync(SwapSuggestion? swappedWith)
    {
        if (!CanChangeProfile || SelectedProfile is not { } profile || EditSwitchChange is null)
        {
            return;
        }

        PhysicalKey key = SelectedKey;
        var draft = new SwitchChangeDraft(key, SelectedLayout, profile, Profiles);
        if (swappedWith is not null)
        {
            draft.OtherKey = draft.OtherKeys.FirstOrDefault(choice => choice.Key == swappedWith.Key);
        }
        if (!EditSwitchChange(draft) || !draft.TryRead(out PhysicalKey? other, out DateTimeOffset changedAt))
        {
            return;
        }

        if (!await ChangeHistoryAsync(() => _store.RecordSwitchChange(key, other, changedAt), "The switch change could not be saved."))
        {
            return;
        }

        if (draft.MoveDebounce && draft.HasDebounce)
        {
            SwitchChangeDraft.MoveOverrides(Profiles, key, other);
            if (_engine is not null && Profiles.FirstOrDefault(candidate => candidate.Id == _hookProfileId) is { } filtering)
            {
                filtering.ApplyThresholds(_engine);
            }
            ReadThreshold();
            ScheduleSave();
            UpdateCaptureStatus();
        }

        _lastSuggestionReset = null;
        await RefreshHistoryAsync();
    }

    [RelayCommand(CanExecute = nameof(CanChangeProfile))]
    private async Task UndoSwitchChangeAsync()
    {
        if (!CanChangeProfile || _switchPeriods is not [{ StartedBy: { } change }, ..])
        {
            return;
        }

        string keys = change.Other is { } other
            ? $"{KeyboardLayouts.NameFor(change.Key)} and {KeyboardLayouts.NameFor(other)}"
            : KeyboardLayouts.NameFor(change.Key);
        string message = $"Remove the switch change of {keys} from {FormatMoment(change.ChangedAt)}?\n\n" +
            "The counts before and after it are added together again. Debounce settings stay as they are now.";
        if (ConfirmUndoSwitchChange is not null && !await ConfirmUndoSwitchChange(message))
        {
            return;
        }

        if (await ChangeHistoryAsync(() => _store.DeleteSwitchChange(change.Id), "The switch change could not be removed."))
        {
            _lastSuggestionReset = null;
            await RefreshHistoryAsync();
        }
    }

    /// <summary>Saves all waiting input first, so it counts toward the switch that made it.</summary>
    private async Task<bool> ChangeHistoryAsync(Action change, string failureText)
    {
        TelemetryBatch? flushed;
        await _captureGate.WaitAsync();
        try
        {
            if (_closing)
            {
                return false;
            }

            KeyboardActivity? activity = Activity;
            string? activityProfileId = _hookProfileId;
            flushed = await Task.Run(() =>
            {
                lock (_ingestGate)
                {
                    TelemetryBatch? batch = activity is not null && activityProfileId is not null
                        ? QueueActivity(activity, activityProfileId)
                        : null;
                    if (WritePending() is { } failure)
                    {
                        throw new IOException(failure);
                    }
                    change();
                    return batch;
                }
            });
        }
        catch (Exception error) when (IsStorageError(error))
        {
            AppLog.Error("ChangeSwitchHistory", error);
            StorageStatus = $"{failureText} {error.Message}";
            return false;
        }
        finally
        {
            _captureGate.Release();
        }

        if (_closing)
        {
            return false;
        }

        if (flushed is not null)
        {
            ShowLive(flushed);
        }
        return true;
    }

    /// <summary>Adds new presses to the current switch, which is always the first period.</summary>
    private void MergeLiveSwitchPeriod(TelemetryBatch batch)
    {
        if (_switchPeriods.Count == 0)
        {
            return;
        }

        SwitchPeriod current = _switchPeriods[0];
        foreach (KeyPressCounts count in batch.Counts.Where(count => count.Key == SelectedKey))
        {
            current = current with { Presses = current.Presses + count.Presses, Blocked = current.Blocked + count.Blocked };
        }
        _switchPeriods = [current, .. _switchPeriods.Skip(1)];
    }

    private void RefreshSwitchHistory()
    {
        long getsThrough = ChatterRanking.GetsThrough(SelectedKey, SelectedProfile?.GetThreshold(SelectedKey) ?? 0, null, _chatter);
        IReadOnlyList<SwitchHistoryRow> rows = BuildSwitchHistory(_switchPeriods, SelectedKey, getsThrough, DateTimeOffset.Now);
        if (!rows.SequenceEqual(SwitchHistory))
        {
            SwitchHistory = rows;
        }

        // A change inside the range shortens what the numbers above cover.
        InspectorRange = _switchPeriods is [{ StartedBy: { } change }, ..] && !(SelectedRange.Start() > change.ChangedAt)
            ? $"Since {FormatDay(change.ChangedAt, DateTimeOffset.Now)}"
            : SelectedRange.Label;
    }

    /// <param name="getsThrough">Chatter past the current debounce, so the first row matches the bounce rate above it.</param>
    internal static IReadOnlyList<SwitchHistoryRow> BuildSwitchHistory(IReadOnlyList<SwitchPeriod> periods, PhysicalKey key,
        long getsThrough, DateTimeOffset now)
    {
        if (periods.Count == 0)
        {
            return [];
        }

        var rows = new List<SwitchHistoryRow>();
        for (int i = 0; i < periods.Count; i++)
        {
            SwitchPeriod period = periods[i];
            long passed = i == 0 ? getsThrough : period.GotThrough;
            string label = period switch
            {
                { StartedBy: { } change, EndedAt: null } => $"Since {FormatDay(change.ChangedAt, now)}",
                { StartedBy: { } change, EndedAt: { } end } => $"{FormatDay(change.ChangedAt, now)} – {FormatDay(end, now)}",
                _ => "Before"
            };
            string source = period.StartedBy is not { } started ? ""
                : started.SourceOf(key) is { } from ? $"Switch from {KeyboardLayouts.NameFor(from)}"
                : "New switch";
            string details = (period.StartedBy is { } start ? $"Changed {FormatMoment(start.ChangedAt)}. " : "") +
                (passed > 0 ? $"The rate includes {passed:N0} repeats that got through." : "");
            rows.Add(new SwitchHistoryRow(label, source, $"{period.Presses:N0}", $"{period.Blocked:N0}",
                FormatRate(period.Presses, period.Blocked + passed), details.Trim(), i == 0));
        }

        long presses = periods.Sum(period => period.Presses);
        long blocked = periods.Sum(period => period.Blocked);
        rows.Add(new SwitchHistoryRow("Total", "", $"{presses:N0}", $"{blocked:N0}",
            FormatRate(presses, blocked + getsThrough + periods.Skip(1).Sum(period => period.GotThrough)), "", false));
        return rows;
    }

    internal static string DescribeSwitch(SwitchChange change, PhysicalKey key, DateTimeOffset now) =>
        change.SourceOf(key) is { } from
            ? $"Switch from {KeyboardLayouts.NameFor(from)} since {FormatDay(change.ChangedAt, now)}"
            : $"New switch since {FormatDay(change.ChangedAt, now)}";

    private static string FormatRate(long presses, long chatter) =>
        presses == 0 ? "—" : $"{ChatterRanking.Rate(presses, chatter):P1}";

    private static string FormatDay(DateTimeOffset time, DateTimeOffset now) =>
        time.ToLocalTime().ToString(now - time > TimeSpan.FromDays(300) ? "MMM d, yyyy" : "MMM d", CultureInfo.InvariantCulture);

    private static string FormatMoment(DateTimeOffset time) =>
        time.ToLocalTime().ToString("MMM d, yyyy, HH:mm", CultureInfo.InvariantCulture);
}
