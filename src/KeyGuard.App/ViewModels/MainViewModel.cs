using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyGuard.App.Models;
using KeyGuard.App.Persistence;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Telemetry;
using KeyGuard.Core.Windows;
using Microsoft.Data.Sqlite;

using KeyGuard.App.Diagnostics;

namespace KeyGuard.App.ViewModels;

internal sealed partial class MainViewModel : ObservableObject
{
    internal const int MaximumPendingBatches = 1000;
    private const int MaximumLiveFeedHistory = 100;
    /// <summary>Above this, quick deliberate double taps can be blocked too. Auto-Detect never suggests more than 24 ms.</summary>
    internal const int HighThresholdMs = 40;
    private static readonly PhysicalKey DefaultKey = new(0x1e);
    private static readonly HistoryRange AllTimeRange = new("All Time", null);
    private readonly ProfileStore _profiles;
    private readonly TelemetryStore _store;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _saveTimer;
    private readonly object _ingestGate = new();
    private readonly Queue<TelemetryBatch> _pending = new();
    private readonly List<LiveInterval> _allLiveFeed = [];
    private AppSettings _settings = new();
    private Dictionary<PhysicalKey, KeyTotals> _totals = [];
    private ChatterAnalysis _chatter = ChatterAnalysis.Empty;
    private Dictionary<PhysicalKey, long[]>? _passedInRange;
    private long[] _intervalSamples = [];
    private ChatterFilterEngine? _engine;
    private LowLevelKeyboardHook? _hook;
    private Task? _capture;
    private long _queryVersion;
    private bool _historyLoading;
    private bool _historyStale;
    private DateTimeOffset? _historySince;
    private bool _suggestionRefreshQueued;
    private long _suggestionsReadAt;
    private bool _ready;
    private bool _closing;
    private bool _readingThreshold;
    private bool _readingDefaultThreshold;
    private bool _settingsDirty;
    private string? _writeError;
    private int? _suggestedThreshold;
    private (string ProfileId, PhysicalKey Key)? _lastSuggestionReset;

    public MainViewModel(string directory)
    {
        _profiles = new ProfileStore(directory);
        _store = new TelemetryStore(directory);
        _dispatcher = Dispatcher.CurrentDispatcher;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _saveTimer.Tick += (_, _) => SaveSettings();
        _keyHighlightTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(32)
        };
        _keyHighlightTimer.Tick += (_, _) => RefreshKeyHighlights();
        _foregroundTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _foregroundTimer.Tick += (_, _) => RecheckForeground();
        RebuildKeys();
    }

    public IReadOnlyList<KeyboardLayout> LayoutOptions => KeyboardLayouts.Presets;
    public IReadOnlyList<HeatmapBand> PressLegend => KeyTile.PressLegend;
    public IReadOnlyList<HistoryRange> RangeOptions { get; } =
        [new("Today", 1), new("7 Days", 7), new("30 Days", 30), AllTimeRange];
    public ObservableCollection<KeyboardProfile> Profiles { get; } = [];
    public ObservableCollection<LiveInterval> LiveFeed { get; } = [];
    public int MaximumThreshold => ChatterFilterEngine.MaximumThresholdMilliseconds;
    public string CaptureAction => IsArmed ? "Pause filter" : "Resume filter";
    public bool CanChangeProfile => _ready && !_closing;
    public bool HasLiveFeed => LiveFeed.Count != 0;
    public bool HasAnyLiveFeed => _allLiveFeed.Count != 0;
    public string LiveFeedEmptyText => LiveFeedFilter switch
    {
        1 when HasAnyLiveFeed => $"No intervals for {SelectedKeyLabel} yet.",
        2 when HasAnyLiveFeed => "No blocked chatter recorded yet.",
        _ when IsArmed => "Tap the same key repeatedly to see the time between presses here.",
        _ => "Resume the filter, then tap the same key repeatedly to see the time between presses here."
    };
    public bool HasSuggestion => _suggestedThreshold.HasValue;
    public bool HasThreshold => Threshold > 0;
    public bool HasHighDefaultThreshold => DefaultThreshold > HighThresholdMs;
    public string ThresholdHint => FormatThresholdHint(DefaultThreshold, HasOverride);

    /// <summary>Asks before deleting all saved history for one key.</summary>
    internal Func<string, string, Task<bool>>? ConfirmResetKeyHistory { get; set; }

    [ObservableProperty]
    private KeyboardLayout _selectedLayout = KeyboardLayouts.Presets[2];

    [ObservableProperty]
    private HistoryRange _selectedRange = AllTimeRange;

    [ObservableProperty]
    private KeyboardProfile? _selectedProfile;

    [ObservableProperty]
    private IReadOnlyList<KeyTile> _keys = [];

    [ObservableProperty]
    private bool _inspectorOpen = true;

    [ObservableProperty]
    private string _selectedKeyLabel = "A";

    [ObservableProperty]
    private string _selectedKeyAddress = KeyAddress.Format(DefaultKey);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasThreshold))]
    private int _threshold;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LiveFeedEmptyText))]
    private int _liveFeedFilter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ThresholdHint))]
    [NotifyPropertyChangedFor(nameof(HasHighDefaultThreshold))]
    private int _defaultThreshold;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ThresholdHint))]
    private bool _hasOverride;

    [ObservableProperty]
    private long _totalPresses;

    [ObservableProperty]
    private long _totalBlocked;

    [ObservableProperty]
    private long _keyPresses;

    [ObservableProperty]
    private long _keyBlocked;

    [ObservableProperty]
    private string _keyBounceRate = "—";

    /// <summary>Explains a bounce rate that is higher than the blocked count, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasKeyGetsThrough))]
    private string _keyGetsThroughText = "";

    public bool HasKeyGetsThrough => KeyGetsThroughText.Length != 0;

    [ObservableProperty]
    private IReadOnlyList<HistogramBar> _histogram = [];

    [ObservableProperty]
    private string _histogramSummary = "No short intervals saved";

    [ObservableProperty]
    private string _suggestion = "No chatter found on this key.";

    [ObservableProperty]
    private bool _isCapturing;

    [ObservableProperty]
    private string _captureStatus = "Paused";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStorageStatus))]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    private string _storageStatus = "";

    private PhysicalKey SelectedKey { get; set; } = DefaultKey;

    public async Task InitializeAsync()
    {
        try
        {
            _settings = _profiles.Load();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            AppLog.Error("LoadProfiles", error);
            string backup = _profiles.BackupInvalid() is { } name ? $" A copy was saved as {name}." : "";
            StorageStatus = $"Profiles could not load.{backup} {error.Message}";
        }

        try
        {
            await Task.Run(_store.Initialize);
            _ready = true;
        }
        catch (Exception error) when (error is SqliteException or IOException or UnauthorizedAccessException)
        {
            AppLog.Error("OpenHistory", error);
            StorageStatus = $"History could not open. {error.Message}";
        }

        if (_closing)
        {
            return;
        }

        foreach (KeyboardProfile profile in _settings.Profiles)
        {
            Profiles.Add(profile);
        }

        string savedProfile = _settings.ActiveProfileId;
        SelectedProfile = _settings.Activate(savedProfile);
        if (savedProfile != _settings.ActiveProfileId)
        {
            ScheduleSave();
        }
        IsArmed = _ready;
        InitializeOptions();
        OnPropertyChanged(nameof(CanChangeProfile));
        DeleteProfileCommand.NotifyCanExecuteChanged();
        RenameProfileCommand.NotifyCanExecuteChanged();
        ToggleCaptureCommand.NotifyCanExecuteChanged();
        ResetAutoDetectCommand.NotifyCanExecuteChanged();
        ResetKeyHistoryCommand.NotifyCanExecuteChanged();
        RecordSwitchChangeCommand.NotifyCanExecuteChanged();
        UndoSwitchChangeCommand.NotifyCanExecuteChanged();
        StartUpdateCheckLoop();
    }

    partial void OnSelectedLayoutChanged(KeyboardLayout value)
    {
        PhysicalKey previousKey = SelectedKey;
        RebuildKeys();
        // Suggested keys must exist on the new layout.
        if (previousKey != SelectedKey || SwapCard is { HasSuggestions: true })
        {
            _ = RefreshHistoryAsync();
        }

        if (SelectedProfile is { } profile && profile.Layout != value.Name)
        {
            profile.Layout = value.Name;
            ScheduleSave();
        }
    }

    partial void OnSelectedRangeChanged(HistoryRange value)
    {
        OnPropertyChanged(nameof(HasUndatedNote));
        _ = RefreshHistoryAsync();
    }

    partial void OnSelectedProfileChanged(KeyboardProfile? value)
    {
        if (value is null)
        {
            return;
        }

        if (_settings.ActiveProfileId != value.Id)
        {
            _settings.Activate(value.Id);
            ScheduleSave();
        }

        if (_hookProfileId is not null && _hookProfileId != value.Id)
        {
            _hook?.Stop();
        }
        RenameProfileName = value.Name;
        _intervalSamples = [];
        _chatter = ChatterAnalysis.Empty;
        SelectedLayout = LayoutOptions.FirstOrDefault(layout => layout.Name == value.Layout) ?? LayoutOptions[2];
        _allLiveFeed.Clear();
        LiveFeed.Clear();
        OnPropertyChanged(nameof(HasLiveFeed));
        OnPropertyChanged(nameof(HasAnyLiveFeed));
        OnPropertyChanged(nameof(LiveFeedEmptyText));
        _totals = [];
        _earlierInRange = default;
        ClearSwitchDetails();
        _passedInRange = null;
        RefreshDisplay();
        ReadDefaultThreshold();
        ReadThreshold();
        RefreshRanking();
        _ = RefreshHistoryAsync();
        UpdateCaptureStatus();
        _ = ReconcileCaptureAsync();
    }

    partial void OnThresholdChanged(int value)
    {
        if (!_readingThreshold && SelectedProfile is { } profile)
        {
            profile.KeyThresholdsMs[KeyAddress.Format(SelectedKey)] = value;
            _engine?.SetThreshold(SelectedKey, value);
            HasOverride = true;
            ScheduleSave();
            UpdateCaptureStatus();
            RefreshKeyMarkers();
            RefreshHistogram();
            RefreshRanking();
        }
    }

    partial void OnDefaultThresholdChanged(int value)
    {
        if (!_readingDefaultThreshold && SelectedProfile is { } profile)
        {
            profile.DefaultThresholdMs = value;
            if (_engine is not null)
            {
                profile.ApplyThresholds(_engine);
            }

            ReadThreshold();
            ScheduleSave();
            UpdateCaptureStatus();
            RefreshKeyMarkers();
            RefreshHistogram();
            RefreshRanking();
        }
    }

    internal static string FormatThresholdHint(int defaultThresholdMs, bool hasOverride) =>
        defaultThresholdMs == 0 ? "0 ms leaves filtering off"
        : hasOverride ? $"Override · profile default is {defaultThresholdMs} ms"
        : $"Using profile default ({defaultThresholdMs} ms)";

    [RelayCommand]
    private void DecrementThreshold() => Threshold = Math.Max(0, Threshold - 1);

    [RelayCommand]
    private void IncrementThreshold() => Threshold = Math.Min(MaximumThreshold, Threshold + 1);

    [RelayCommand]
    private void DecrementDefaultThreshold()
    {
        if (CanChangeProfile)
        {
            DefaultThreshold = Math.Max(0, DefaultThreshold - 1);
        }
    }

    [RelayCommand]
    private void IncrementDefaultThreshold()
    {
        if (CanChangeProfile)
        {
            DefaultThreshold = Math.Min(MaximumThreshold, DefaultThreshold + 1);
        }
    }

    partial void OnLiveFeedFilterChanged(int value) => RebuildLiveFeed();

    [RelayCommand]
    private void ClearLiveFeed()
    {
        _allLiveFeed.Clear();
        LiveFeed.Clear();
        OnPropertyChanged(nameof(HasLiveFeed));
        OnPropertyChanged(nameof(HasAnyLiveFeed));
        OnPropertyChanged(nameof(LiveFeedEmptyText));
    }

    [RelayCommand]
    private void InspectLiveKey(LiveInterval? interval)
    {
        if (interval is not null)
        {
            InspectKey(interval.PhysicalKey);
        }
    }

    private bool MatchesLiveFeedFilter(LiveInterval item) => LiveFeedFilter switch
    {
        1 => item.PhysicalKey == SelectedKey,
        2 => item.Blocked,
        _ => true
    };

    private void RebuildLiveFeed()
    {
        LiveFeed.Clear();
        foreach (LiveInterval item in _allLiveFeed)
        {
            if (MatchesLiveFeedFilter(item))
            {
                LiveFeed.Add(item);
                if (LiveFeed.Count >= 30)
                {
                    break;
                }
            }
        }

        OnPropertyChanged(nameof(HasLiveFeed));
        OnPropertyChanged(nameof(HasAnyLiveFeed));
        OnPropertyChanged(nameof(LiveFeedEmptyText));
    }

    [RelayCommand]
    private void SelectKey(KeyTile? tile)
    {
        if (tile?.Geometry.Key is { } key)
        {
            InspectKey(key);
        }
    }

    private void InspectKey(PhysicalKey key)
    {
        if (SelectedKey == key)
        {
            InspectorOpen = true;
            return;
        }

        // Before opening: that syncs the ranking selection to the selected key.
        SelectedKey = key;
        InspectorOpen = true;
        _intervalSamples = [];
        ClearSwitchDetails();
        ReadThreshold();
        RefreshDisplay();
        SyncSelectedRankingRow();
        if (LiveFeedFilter == 1)
        {
            RebuildLiveFeed();
        }
        else
        {
            OnPropertyChanged(nameof(LiveFeedEmptyText));
        }

        _ = RefreshHistoryAsync();
    }

    [RelayCommand]
    private void CloseInspector() => InspectorOpen = false;

    partial void OnInspectorOpenChanged(bool value) => SyncSelectedRankingRow();

    [RelayCommand]
    private void ResetOverride()
    {
        if (SelectedProfile is not { } profile)
        {
            return;
        }

        profile.KeyThresholdsMs.Remove(KeyAddress.Format(SelectedKey));
        _engine?.SetThreshold(SelectedKey, profile.DefaultThresholdMs);
        ReadThreshold();
        RefreshKeyMarkers();
        RefreshHistogram();
        RefreshRanking();
        UpdateCaptureStatus();
        ScheduleSave();
    }

    [RelayCommand]
    private void ApplySuggestion()
    {
        if (_suggestedThreshold is int milliseconds)
        {
            Threshold = milliseconds;
        }
    }

    [RelayCommand(CanExecute = nameof(CanChangeProfile))]
    private async Task ResetAutoDetectAsync()
    {
        if (!CanChangeProfile || SelectedProfile is not { } profile)
        {
            return;
        }

        PhysicalKey key = SelectedKey;
        TelemetryBatch? flushed;
        await _captureGate.WaitAsync();
        try
        {
            if (_closing)
            {
                return;
            }

            KeyboardActivity? activity = Activity;
            string? activityProfileId = _hookProfileId;
            flushed = await Task.Run(() =>
            {
                lock (_ingestGate)
                {
                    // Save input already waiting for the next capture batch before taking the baseline.
                    TelemetryBatch? batch = activity is not null && activityProfileId is not null
                        ? QueueActivity(activity, activityProfileId)
                        : null;
                    // Unsaved history would be counted as new after the reset, so keep the old baseline.
                    if (WritePending() is { } failure)
                    {
                        throw new IOException(failure);
                    }
                    _store.ResetSuggestion(profile.Id, key);
                    return batch;
                }
            });
        }
        catch (Exception error) when (IsStorageError(error))
        {
            StorageStatus = $"Auto-Detect could not reset. {error.Message}";
            return;
        }
        finally
        {
            _captureGate.Release();
        }

        if (_closing)
        {
            return;
        }

        _lastSuggestionReset = (profile.Id, key);
        if (SelectedProfile?.Id == profile.Id)
        {
            _chatter.Suggestions.Remove(key);
            _chatter.Passed.Remove(key);
            RefreshKeyMarkers();
            RefreshHistogram();
        }

        if (flushed is not null)
        {
            ShowLive(flushed);
        }

        await RefreshHistoryAsync();
    }

    [RelayCommand(CanExecute = nameof(CanChangeProfile))]
    private async Task ResetKeyHistoryAsync()
    {
        if (!CanChangeProfile || SelectedProfile is not { } profile)
        {
            return;
        }

        PhysicalKey key = SelectedKey;
        string label = SelectedKeyLabel;
        if (ConfirmResetKeyHistory is not null && !await ConfirmResetKeyHistory(label, profile.Name))
        {
            return;
        }

        await _captureGate.WaitAsync();
        try
        {
            if (_closing)
            {
                return;
            }

            KeyboardActivity? activity = Activity;
            string? activityProfileId = _hookProfileId;
            await Task.Run(() =>
            {
                lock (_ingestGate)
                {
                    if (activity is not null && activityProfileId is not null)
                    {
                        QueueActivity(activity, activityProfileId);
                    }

                    if (WritePending() is { } failure)
                    {
                        throw new IOException(failure);
                    }

                    _store.DeleteKeyHistory(profile.Id, key);
                }
            });
        }
        catch (Exception error) when (IsStorageError(error))
        {
            StorageStatus = $"History for {label} could not be cleared. {error.Message}";
            return;
        }
        finally
        {
            _captureGate.Release();
        }

        if (_closing)
        {
            return;
        }

        if (_lastSuggestionReset == (profile.Id, key))
        {
            _lastSuggestionReset = null;
        }

        if (SelectedProfile?.Id == profile.Id)
        {
            _totals.Remove(key);
            _intervalSamples = new long[ChatterFilterEngine.MaximumThresholdMilliseconds + 1];
            _chatter.Suggestions.Remove(key);
            _chatter.Passed.Remove(key);
            _passedInRange?.Remove(key);
            RefreshDisplay();
            RefreshRanking();
        }

        await RefreshHistoryAsync();
    }

    [RelayCommand]
    private void AddProfile()
    {
        if (!CanChangeProfile)
        {
            return;
        }

        string name = NewProfileName.Trim();
        if (name.Length == 0)
        {
            name = $"Profile {Profiles.Count + 1}";
        }
        if (ProfileNameError(Profiles, name) is { } error)
        {
            SettingsMessage = error;
            return;
        }

        var profile = new KeyboardProfile { Name = name, Layout = SelectedLayout.Name };
        AddAndSelectProfile(profile);
        NewProfileName = "";
        SettingsMessage = $"Created {name}.";
    }

    private void AddAndSelectProfile(KeyboardProfile profile)
    {
        _settings.Profiles.Add(profile);
        Profiles.Add(profile);
        SelectedProfile = profile;
    }

    [RelayCommand(CanExecute = nameof(CanToggleCapture))]
    private async Task ToggleCaptureAsync()
    {
        _filterError = null;
        IsArmed = !IsArmed;
        if (!IsArmed)
        {
            _hook?.Stop();
        }
        else if (_watchingForeground)
        {
            CheckForeground(force: true);
        }

        await ReconcileCaptureAsync();
    }

    private async Task CaptureAsync(LowLevelKeyboardHook hook, KeyboardActivity activity, string profileId)
    {
        try
        {
            await Task.Run(async () =>
            {
                bool stopped;
                do
                {
                    await Task.WhenAny(hook.Stopped, Task.Delay(320)).ConfigureAwait(false);
                    stopped = hook.Stopped.IsCompleted;
                    TelemetryBatch? batch;
                    lock (_ingestGate)
                    {
                        batch = QueueActivity(activity, profileId);
                        if (batch is not null)
                        {
                            WritePending();
                        }
                    }
                    if (batch is not null)
                    {
                        await _dispatcher.InvokeAsync(() => ShowLive(batch));
                    }
                } while (!stopped);
                await activity.Intervals.Completion.ConfigureAwait(false);
            });
            if (hook.EmergencyStopped)
            {
                _filterError = "Emergency stop · paused";
                IsArmed = false;
            }
        }
        catch (Exception error)
        {
            hook.Stop();
            await hook.Stopped;
            lock (_ingestGate)
            {
                QueueActivity(activity, profileId);
                WritePending();
            }
            AppLog.Error("Capture", error);
            _filterError = $"Filter paused. {error.Message}";
            IsArmed = false;
        }
        finally
        {
            _hook = null;
            Activity = null;
            _hookProfileId = null;
            _engine = null;
            IsCapturing = false;
            UpdateCaptureStatus();
        }
    }

    private TelemetryBatch? QueueActivity(KeyboardActivity activity, string profileId)
    {
        var intervals = new List<KeyInterval>();
        while (activity.Intervals.TryRead(out KeyInterval interval))
        {
            intervals.Add(interval);
        }

        IReadOnlyList<KeyPressCounts> counts = activity.DrainCounts();
        if (counts.Count == 0 && intervals.Count == 0)
        {
            return null;
        }

        var batch = new TelemetryBatch(Guid.NewGuid().ToString("N"), profileId, DateTimeOffset.UtcNow, counts, intervals);
        EnqueuePending(_pending, batch);
        return batch;
    }

    /// <summary>Saves queued history. Call while holding the ingest gate; returns the storage error, if any.</summary>
    private string? WritePending()
    {
        if (_pending.Count == 0)
        {
            return null;
        }

        string? failure = DrainPending(_pending, _store.Append);
        // Never wait for the UI thread here: it can be waiting for the ingest gate.
        _dispatcher.BeginInvoke(() => ShowWriteResult(failure));
        return failure;
    }

    private void ShowWriteResult(string? failure)
    {
        if (failure is not null)
        {
            _writeError = $"History could not save. {failure}";
            StorageStatus = _writeError;
        }
        else if (_writeError is not null)
        {
            if (StorageStatus == _writeError)
            {
                StorageStatus = "";
            }
            _writeError = null;
        }
    }

    internal static void EnqueuePending(Queue<TelemetryBatch> pending, TelemetryBatch batch)
    {
        pending.Enqueue(batch);
        while (pending.Count > MaximumPendingBatches)
        {
            pending.Dequeue();
        }
    }

    /// <summary>Writes batches in order. A batch stays queued until its write succeeds.</summary>
    internal static string? DrainPending(Queue<TelemetryBatch> pending, Action<TelemetryBatch> append)
    {
        try
        {
            while (pending.TryPeek(out TelemetryBatch? batch))
            {
                append(batch);
                pending.Dequeue();
            }

            return null;
        }
        catch (Exception error) when (IsStorageError(error))
        {
            AppLog.Error("SaveHistory", error);
            return error.Message;
        }
    }

    private static bool IsStorageError(Exception error) =>
        error is SqliteException or IOException or UnauthorizedAccessException;

    private void ShowLive(TelemetryBatch batch)
    {
        if (batch.ProfileId != SelectedProfile?.Id)
        {
            return;
        }

        foreach (KeyInterval interval in batch.Intervals.TakeLast(MaximumLiveFeedHistory))
        {
            var entry = new LiveInterval(batch.ObservedAt.ToLocalTime().ToString("HH:mm:ss"),
                interval.Key, KeyboardLayouts.LabelFor(interval.Key), $"{ToMilliseconds(interval):0.0} ms", interval.Blocked);
            _allLiveFeed.Insert(0, entry);
            if (_allLiveFeed.Count > MaximumLiveFeedHistory)
            {
                _allLiveFeed.RemoveAt(_allLiveFeed.Count - 1);
            }

            if (MatchesLiveFeedFilter(entry))
            {
                LiveFeed.Insert(0, entry);
                if (LiveFeed.Count > 30)
                {
                    LiveFeed.RemoveAt(LiveFeed.Count - 1);
                }
            }
        }

        OnPropertyChanged(nameof(HasLiveFeed));
        OnPropertyChanged(nameof(HasAnyLiveFeed));
        OnPropertyChanged(nameof(LiveFeedEmptyText));
        if (_historyLoading)
        {
            // The running query may or may not include this batch, so query again after it.
            _historyStale = true;
        }
        else if (SelectedRange.Start() != _historySince)
        {
            // A new day moved the start of the range.
            _ = RefreshHistoryAsync();
        }
        else
        {
            MergeLive(_totals, _intervalSamples, SelectedKey, batch);
            MergeLiveSwitchPeriod(batch);
            RefreshDisplay();
        }

        _ = RefreshSuggestionsSoonAsync();
    }

    /// <summary>Adds a new batch to the loaded history, matching what the store saves.</summary>
    internal static void MergeLive(Dictionary<PhysicalKey, KeyTotals> totals, long[] samples,
        PhysicalKey selectedKey, TelemetryBatch batch)
    {
        foreach (KeyPressCounts count in batch.Counts)
        {
            KeyTotals total = totals.GetValueOrDefault(count.Key);
            totals[count.Key] = new KeyTotals(total.Presses + count.Presses, total.Blocked + count.Blocked);
        }

        // The samples are empty until the selected key's history loads.
        if (samples.Length == 0)
        {
            return;
        }

        foreach (KeyInterval interval in batch.Intervals)
        {
            if (interval.Key == selectedKey)
            {
                samples[TelemetryStore.GapBucket(interval.GapTicks)]++;
            }
        }
    }

    private async Task RefreshSuggestionsSoonAsync()
    {
        if (_suggestionRefreshQueued)
        {
            return;
        }

        _suggestionRefreshQueued = true;
        TimeSpan wait = TimeSpan.FromSeconds(5) - Stopwatch.GetElapsedTime(_suggestionsReadAt);
        if (wait > TimeSpan.Zero)
        {
            await Task.Delay(wait);
        }

        _suggestionRefreshQueued = false;
        _suggestionsReadAt = Stopwatch.GetTimestamp();
        if (!_ready || _closing || SelectedProfile is not { } profile)
        {
            return;
        }

        long version = _queryVersion;
        try
        {
            DateTimeOffset? since = _historySince;
            PhysicalKey key = SelectedKey;
            bool testing = SwapCard is { IsWaiting: true };
            var (chatter, passed, test) = await Task.Run(() =>
                (_store.ReadChatterAnalysis(profile.Id), ReadPassedInRange(profile.Id, since),
                    testing ? _store.ReadSwapTest(key) : null));
            if (version == _queryVersion && !_closing)
            {
                _chatter = chatter;
                _passedInRange = passed;
                if (test is not null)
                {
                    ShowSwapCard(SwapCard.ForTest(test));
                }
                RefreshKeyMarkers();
                RefreshHistogram();
                RefreshRanking();
            }
        }
        catch (Exception error) when (IsStorageError(error))
        {
            StorageStatus = $"History could not refresh. {error.Message}";
        }
    }

    private static double ToMilliseconds(KeyInterval interval) => interval.GapTicks * 1000d / Stopwatch.Frequency;

    private async Task RefreshHistoryAsync()
    {
        if (!_ready || _closing || SelectedProfile is not { } profile)
        {
            return;
        }

        long version = ++_queryVersion;
        DateTimeOffset? since = SelectedRange.Start();
        PhysicalKey key = SelectedKey;
        _historyLoading = true;
        _historyStale = false;
        _historySince = since;
        try
        {
            KeyboardLayout layout = SelectedLayout;
            var (totals, samples, chatter, passed, earlier, periods, swap, switches) = await Task.Run(() =>
                (_store.ReadTotals(profile.Id, since), _store.ReadIntervalCounts(profile.Id, key),
                    _store.ReadChatterAnalysis(profile.Id), ReadPassedInRange(profile.Id, since),
                    _store.ReadEarlierTotals(profile.Id, since), _store.ReadSwitchPeriods(profile.Id, key),
                    ReadSwapCard(key, layout), _store.ReadCurrentSwitches()));
            if (version == _queryVersion && !_closing)
            {
                _totals = totals;
                _earlierInRange = earlier;
                _switchPeriods = periods;
                ShowSwapCard(swap);
                _currentSwitches = switches;
                _intervalSamples = samples;
                _chatter = chatter;
                _passedInRange = passed;
                RefreshDisplay();
                RefreshRanking();
            }
        }
        catch (SqliteException error)
        {
            if (version == _queryVersion)
            {
                StorageStatus = $"History could not refresh. {error.Message}";
            }
        }
        finally
        {
            if (version == _queryVersion)
            {
                _historyLoading = false;
                if (_historyStale)
                {
                    _ = RefreshHistoryAsync();
                }
            }
        }
    }

    private void RebuildKeys()
    {
        if (!SelectedLayout.Keys.Any(key => key.Key == SelectedKey))
        {
            SelectedKey = DefaultKey;
            _intervalSamples = [];
            ClearSwitchDetails();
            ReadThreshold();
        }

        Keys = SelectedLayout.Keys.Select(geometry => new KeyTile(geometry)).ToArray();
        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        long mostPresses = SelectedLayout.Keys.Max(geometry =>
            geometry.Key is { } key ? _totals.GetValueOrDefault(key).Presses : 0);
        foreach (KeyTile tile in Keys)
        {
            tile.Selected = tile.Geometry.Key == SelectedKey;
            KeyTotals totals = tile.Geometry.Key is { } key ? _totals.GetValueOrDefault(key) : default;
            tile.ShowCounts(totals.Presses, totals.Blocked, mostPresses);
        }
        RefreshKeyMarkers();

        // These two count everything typed, also with switches that have since been changed.
        TotalPresses = _totals.Values.Sum(total => total.Presses) + _earlierInRange.Presses;
        TotalBlocked = _totals.Values.Sum(total => total.Blocked) + _earlierInRange.Blocked;
        KeyTotals selected = _totals.GetValueOrDefault(SelectedKey);
        SelectedKeyLabel = SelectedLayout.Keys.FirstOrDefault(key => key.Key == SelectedKey)?.Label
            ?? KeyboardLayouts.LabelFor(SelectedKey);
        SelectedKeyAddress = KeyAddress.Format(SelectedKey);
        KeyPresses = selected.Presses;
        KeyBlocked = selected.Blocked;
        RefreshHistogram();
    }

    private void ReadDefaultThreshold()
    {
        _readingDefaultThreshold = true;
        DefaultThreshold = SelectedProfile?.DefaultThresholdMs ?? 0;
        _readingDefaultThreshold = false;
    }

    private void ReadThreshold()
    {
        _readingThreshold = true;
        Threshold = SelectedProfile?.GetThreshold(SelectedKey) ?? 0;
        HasOverride = SelectedProfile?.KeyThresholdsMs.ContainsKey(KeyAddress.Format(SelectedKey)) == true;
        _readingThreshold = false;
    }

    /// <summary>Updates each key's debounce mark and Auto-Detect suggestion for the active profile.</summary>
    private void RefreshKeyMarkers()
    {
        foreach (KeyTile tile in Keys)
        {
            if (SelectedProfile is not { } profile || tile.Geometry.Key is not { } key)
            {
                tile.DebounceMs = 0;
                tile.IsDefaultDebounce = false;
                tile.IsZeroOverride = false;
                tile.SuggestedDebounceMs = null;
                tile.PassedChatter = 0;
                tile.SwitchChangeText = null;
                continue;
            }

            bool hasOverride = profile.KeyThresholdsMs.ContainsKey(KeyAddress.Format(key));
            int threshold = profile.GetThreshold(key);
            tile.DebounceMs = threshold;
            tile.IsDefaultDebounce = !hasOverride && profile.DefaultThresholdMs > 0;
            tile.IsZeroOverride = hasOverride && threshold == 0 && profile.DefaultThresholdMs > 0;
            tile.SuggestedDebounceMs = _chatter.SuggestIncrease(key, threshold);
            tile.PassedChatter = _chatter.Suspected(key, threshold);
            tile.SwitchChangeText = _currentSwitches.TryGetValue(key, out SwitchChange? change)
                ? DescribeSwitch(change, key, DateTimeOffset.Now)
                : null;
        }
    }

    /// <summary>The Auto-Detect text for one key, or null when no chatter was seen on it.</summary>
    internal static string? DescribeChatter(ChatterAnalysis chatter, PhysicalKey key, int thresholdMs)
    {
        PassedRepeats? passed = chatter.Passed.GetValueOrDefault(key);
        bool known = chatter.Suggestions.TryGetValue(key, out DebounceSuggestion suggestion);
        long getsThrough = passed?.GetThrough(thresholdMs) ?? 0;
        if (chatter.SuggestIncrease(key, thresholdMs) is int candidate)
        {
            return passed?.MissedBy(thresholdMs) > 0
                ? $"{thresholdMs} ms misses {getsThrough:N0} repeats, up to {passed.LongestGapMs} ms after release. Try {candidate} ms."
                : $"Try {candidate} ms. This key repeated {suggestion.Bounces:N0} times within {ChatterAnalysis.BounceGapMs} ms of release, too fast for a finger.";
        }

        if (thresholdMs > 0 && getsThrough > 0)
        {
            return $"{thresholdMs} ms covers most of the chatter. Repeats still passed: {getsThrough:N0}, too few to suggest more.";
        }

        if (known)
        {
            return "The current threshold covers the chatter seen on this key.";
        }

        return passed?.Suspected(thresholdMs) is > 0 and long suspected
            ? $"Suspected chatter: about {suspected:N0} repeats within {ChatterAnalysis.ClearGapMs} ms got through, " +
                "most of them before the last reset. Raise the debounce, or reset again if you fixed the switch."
            : null;
    }

    private void RefreshBounceRate()
    {
        KeyTotals selected = _totals.GetValueOrDefault(SelectedKey);
        long getsThrough = ChatterRanking.GetsThrough(SelectedKey, SelectedProfile?.GetThreshold(SelectedKey) ?? 0, _passedInRange, _chatter);
        KeyBounceRate = selected.Presses == 0 ? "—" : $"{ChatterRanking.Rate(selected.Presses, selected.Blocked + getsThrough):P1}";
        KeyGetsThroughText = selected.Presses == 0 || getsThrough == 0 ? "" : $"Rate includes {getsThrough:N0} that got through";
    }

    private void RefreshHistogram()
    {
        RefreshBounceRate();
        RefreshSwitchHistory();
        long[] bins = new long[12];
        for (int ms = 0; ms < _intervalSamples.Length; ms++)
        {
            bins[Math.Min(11, ms / 10)] += _intervalSamples[ms];
        }

        int activeThreshold = SelectedProfile?.GetThreshold(SelectedKey) ?? 0;
        long max = Math.Max(1, bins.Max());
        Histogram = bins.Select((count, i) =>
        {
            int start = i * 10;
            int end = start + (i == 11 ? 10 : 9);
            bool passes = activeThreshold > 0 && start >= activeThreshold;
            string status = activeThreshold == 0 ? ""
                : passes ? " · above debounce"
                : end < activeThreshold ? " · covered"
                : " · split by debounce";
            return new HistogramBar(
                $"{start}–{end} ms · {count:N0} intervals{status}",
                count > 0 ? 6 + 61 * (count / (double)max) : 3, count > 0, passes);
        }).ToArray();
        long total = bins.Sum();
        HistogramSummary = total == 0 ? HistogramRange == "all time" ? "No short intervals saved" : $"No short intervals {HistogramRange}" : $"{total:N0} intervals · {HistogramRange}";

        _suggestedThreshold = null;
        Suggestion = _lastSuggestionReset == (SelectedProfile?.Id, SelectedKey)
            ? "Baseline reset. New chatter on this key will bring a new suggestion."
            : KeyPresses == 0 ? $"No presses saved for this key{(SelectedRange == AllTimeRange ? "" : " in this date range")} yet. Type as usual, then check back."
            : "No chatter found on this key.";
        if (SelectedProfile is { } profile)
        {
            int threshold = profile.GetThreshold(SelectedKey);
            _suggestedThreshold = _chatter.SuggestIncrease(SelectedKey, threshold);
            Suggestion = DescribeChatter(_chatter, SelectedKey, threshold) ?? Suggestion;
        }
        OnPropertyChanged(nameof(HasSuggestion));
    }

    private void ScheduleSave()
    {
        _settingsDirty = true;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveSettings()
    {
        _saveTimer.Stop();
        if (!_settingsDirty)
        {
            return;
        }

        try
        {
            _profiles.Save(_settings);
            _settingsDirty = false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            AppLog.Error("SaveSettings", error);
            StorageStatus = $"Profile changes could not save. {error.Message}";
        }
    }

    internal void ReportStartupFailure(Exception error) =>
        StorageStatus = $"KeyGuard did not start correctly. {error.Message}";

    public async Task CloseAsync()
    {
        _closing = true;
        StopUpdateCheckLoop();
        CancelUpdateDownload();
        UpdateHighlightTracking();
        ToggleCaptureCommand.NotifyCanExecuteChanged();
        ResetAutoDetectCommand.NotifyCanExecuteChanged();
        ResetKeyHistoryCommand.NotifyCanExecuteChanged();
        RecordSwitchChangeCommand.NotifyCanExecuteChanged();
        UndoSwitchChangeCommand.NotifyCanExecuteChanged();
        _foregroundTimer.Stop();
        _foreground.Changed -= ForegroundChanged;
        _foreground.Dispose();
        _hook?.Stop();
        await ReconcileCaptureAsync();
        await (ToggleCaptureCommand.ExecutionTask ?? Task.CompletedTask);
        await Task.Run(() =>
        {
            lock (_ingestGate)
            {
                WritePending();
            }
        });
        SaveSettings();
    }
}
