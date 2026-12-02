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

namespace KeyGuard.App.ViewModels;

internal sealed partial class MainViewModel : ObservableObject
{
    private static readonly PhysicalKey DefaultKey = new(0x1e);
    private readonly ProfileStore _profiles;
    private readonly TelemetryStore _store;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _saveTimer;
    private readonly Queue<TelemetryBatch> _pending = new();
    private AppSettings _settings = new();
    private Dictionary<PhysicalKey, KeyTotals> _totals = [];
    private long[] _intervalSamples = [];
    private ChatterFilterEngine? _engine;
    private LowLevelKeyboardHook? _hook;
    private Task? _capture;
    private long _queryVersion;
    private bool _ready;
    private bool _closing;
    private bool _readingThreshold;
    private bool _settingsDirty;
    private int? _suggestedThreshold;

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
        RebuildKeys();
    }

    public IReadOnlyList<KeyboardLayout> LayoutOptions => KeyboardLayouts.Presets;
    public IReadOnlyList<HistoryRange> RangeOptions { get; } =
        [new("Today", 1), new("7 Days", 7), new("30 Days", 30), new("All Time", null)];
    public ObservableCollection<KeyboardProfile> Profiles { get; } = [];
    public ObservableCollection<LiveInterval> LiveFeed { get; } = [];
    public int MaximumThreshold => ChatterFilterEngine.MaximumThresholdMilliseconds;
    public string CaptureAction => IsArmed ? "Pause filter" : "Resume filter";
    public bool CanChangeProfile => _ready && !_closing;
    public bool HasLiveFeed => LiveFeed.Count != 0;
    public bool HasSuggestion => _suggestedThreshold.HasValue;

    [ObservableProperty]
    private KeyboardLayout _selectedLayout = KeyboardLayouts.Presets[2];

    [ObservableProperty]
    private HistoryRange _selectedRange = new("Today", 1);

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
    private int _threshold;

    [ObservableProperty]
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

    [ObservableProperty]
    private IReadOnlyList<HistogramBar> _histogram = [];

    [ObservableProperty]
    private string _histogramSummary = "No short intervals saved";

    [ObservableProperty]
    private string _suggestion = "Collect at least five short intervals (35 ms or less) on this key.";

    [ObservableProperty]
    private bool _isCapturing;

    [ObservableProperty]
    private string _captureStatus = "Paused";

    [ObservableProperty]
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
            StorageStatus = $"Profiles could not load. {error.Message}";
        }

        try
        {
            await Task.Run(_store.Initialize);
            _ready = true;
        }
        catch (Exception error) when (error is SqliteException or IOException or UnauthorizedAccessException)
        {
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

        SelectedRange = RangeOptions[0];
        string savedProfile = _settings.ActiveProfileId;
        SelectedProfile = _settings.Activate(savedProfile);
        if (savedProfile != _settings.ActiveProfileId)
        {
            ScheduleSave();
        }
        InitializeOptions();
        OnPropertyChanged(nameof(CanChangeProfile));
        ToggleCaptureCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedLayoutChanged(KeyboardLayout value)
    {
        PhysicalKey previousKey = SelectedKey;
        RebuildKeys();
        if (previousKey != SelectedKey)
        {
            _ = RefreshHistoryAsync();
        }

        if (SelectedProfile is { } profile && profile.Layout != value.Name)
        {
            profile.Layout = value.Name;
            ScheduleSave();
        }
    }

    partial void OnSelectedRangeChanged(HistoryRange value) => _ = RefreshHistoryAsync();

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
        _intervalSamples = [];
        SelectedLayout = LayoutOptions.FirstOrDefault(layout => layout.Name == value.Layout) ?? LayoutOptions[2];
        LiveFeed.Clear();
        OnPropertyChanged(nameof(HasLiveFeed));
        _totals = [];
        RefreshDisplay();
        ReadThreshold();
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
            RefreshHistogram();
        }
    }

    [RelayCommand]
    private void SelectKey(KeyTile? tile)
    {
        if (tile?.Geometry.Key is not { } key)
        {
            return;
        }

        InspectorOpen = true;
        if (SelectedKey == key)
        {
            return;
        }

        SelectedKey = key;
        _intervalSamples = [];
        ReadThreshold();
        RefreshDisplay();
        _ = RefreshHistoryAsync();
    }

    [RelayCommand]
    private void CloseInspector() => InspectorOpen = false;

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
        RefreshHistogram();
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
        if (Profiles.Any(existing => string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            SettingsMessage = "Choose a profile name that is not already used.";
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
                    TelemetryBatch batch = Drain(activity, profileId);
                    if (batch.Counts.Count > 0 || batch.Intervals.Count > 0)
                    {
                        _pending.Enqueue(batch);
                        WritePending();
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
            TelemetryBatch tail = Drain(activity, profileId);
            if (tail.Counts.Count > 0 || tail.Intervals.Count > 0)
            {
                _pending.Enqueue(tail);
            }
            _filterError = $"Filter paused. {error.Message}";
            IsArmed = false;
        }
        finally
        {
            _hook = null;
            _activity = null;
            _hookProfileId = null;
            _engine = null;
            IsCapturing = false;
            UpdateCaptureStatus();
        }
    }

    private static TelemetryBatch Drain(KeyboardActivity activity, string profileId)
    {
        var intervals = new List<KeyInterval>();
        while (activity.Intervals.TryRead(out KeyInterval interval))
        {
            intervals.Add(interval);
        }

        return new TelemetryBatch(Guid.NewGuid().ToString("N"), profileId, DateTimeOffset.UtcNow,
            activity.DrainCounts(), intervals);
    }

    private void WritePending()
    {
        while (_pending.TryPeek(out TelemetryBatch? batch))
        {
            _store.Append(batch);
            _pending.Dequeue();
        }
    }

    private void ShowLive(TelemetryBatch batch)
    {
        if (batch.ProfileId != SelectedProfile?.Id)
        {
            return;
        }

        foreach (KeyInterval interval in batch.Intervals.TakeLast(12))
        {
            LiveFeed.Insert(0, new LiveInterval(batch.ObservedAt.ToLocalTime().ToString("HH:mm:ss"),
                KeyboardLayouts.LabelFor(interval.Key), $"{ToMilliseconds(interval):0.0} ms", interval.Blocked));
            if (LiveFeed.Count > 12)
            {
                LiveFeed.RemoveAt(LiveFeed.Count - 1);
            }
        }

        OnPropertyChanged(nameof(HasLiveFeed));
        _ = RefreshHistoryAsync();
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
        try
        {
            var (totals, samples) = await Task.Run(() =>
                (_store.ReadTotals(profile.Id, since), _store.ReadIntervalCounts(profile.Id, key)));
            if (version == _queryVersion && !_closing)
            {
                _totals = totals;
                _intervalSamples = samples;
                RefreshDisplay();
            }
        }
        catch (SqliteException error)
        {
            if (version == _queryVersion)
            {
                StorageStatus = $"History could not refresh. {error.Message}";
            }
        }
    }

    private void RebuildKeys()
    {
        if (!SelectedLayout.Keys.Any(key => key.Key == SelectedKey))
        {
            SelectedKey = DefaultKey;
            _intervalSamples = [];
            ReadThreshold();
        }

        Keys = SelectedLayout.Keys.Select(geometry => new KeyTile(geometry)).ToArray();
        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        foreach (KeyTile tile in Keys)
        {
            tile.Selected = tile.Geometry.Key == SelectedKey;
            tile.Blocked = tile.Geometry.Key is { } key ? _totals.GetValueOrDefault(key).Blocked : 0;
        }

        TotalPresses = _totals.Values.Sum(total => total.Presses);
        TotalBlocked = _totals.Values.Sum(total => total.Blocked);
        KeyTotals selected = _totals.GetValueOrDefault(SelectedKey);
        SelectedKeyLabel = SelectedLayout.Keys.FirstOrDefault(key => key.Key == SelectedKey)?.Label
            ?? KeyboardLayouts.LabelFor(SelectedKey);
        SelectedKeyAddress = KeyAddress.Format(SelectedKey);
        KeyPresses = selected.Presses;
        KeyBlocked = selected.Blocked;
        KeyBounceRate = selected.Presses == 0 ? "—" : $"{selected.Blocked / (double)selected.Presses:P1}";
        RefreshHistogram();
    }

    private void ReadThreshold()
    {
        _readingThreshold = true;
        Threshold = SelectedProfile?.GetThreshold(SelectedKey) ?? 0;
        HasOverride = SelectedProfile?.KeyThresholdsMs.ContainsKey(KeyAddress.Format(SelectedKey)) == true;
        _readingThreshold = false;
    }

    private void RefreshHistogram()
    {
        long[] bins = new long[12];
        long shortCount = 0;
        for (int ms = 0; ms < _intervalSamples.Length; ms++)
        {
            bins[Math.Min(11, ms / 10)] += _intervalSamples[ms];
            if (ms <= 35)
            {
                shortCount += _intervalSamples[ms];
            }
        }

        long max = Math.Max(1, bins.Max());
        Histogram = bins.Select((count, i) => new HistogramBar(
            $"{i * 10}–{i * 10 + (i == 11 ? 10 : 9)} ms · {count:N0} intervals",
            count > 0 ? 6 + 61 * (count / (double)max) : 3, count > 0)).ToArray();
        long total = bins.Sum();
        HistogramSummary = total == 0 ? "No short intervals saved" : $"{total:N0} intervals · all time";

        _suggestedThreshold = null;
        Suggestion = "Collect at least five short intervals (35 ms or less) on this key.";
        if (shortCount >= 5)
        {
            long cumulative = 0;
            for (int ms = 0; ms <= 35; ms++)
            {
                cumulative += _intervalSamples[ms];
                if (cumulative < Math.Ceiling(shortCount * 0.9))
                {
                    continue;
                }

                int candidate = Math.Max(5, ms + 4);
                if (candidate > Threshold)
                {
                    _suggestedThreshold = candidate;
                    Suggestion = $"Try {candidate} ms. Most of the {shortCount:N0} short intervals were {ms} ms or less.";
                }
                else
                {
                    Suggestion = "The current threshold covers the observed short intervals.";
                }
                break;
            }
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
            StorageStatus = $"Profile changes could not save. {error.Message}";
        }
    }

    public async Task CloseAsync()
    {
        _closing = true;
        UpdateHighlightTracking();
        ToggleCaptureCommand.NotifyCanExecuteChanged();
        _foreground.Changed -= ForegroundChanged;
        _foreground.Dispose();
        _hook?.Stop();
        await ReconcileCaptureAsync();
        await (ToggleCaptureCommand.ExecutionTask ?? Task.CompletedTask);
        SaveSettings();
    }
}
