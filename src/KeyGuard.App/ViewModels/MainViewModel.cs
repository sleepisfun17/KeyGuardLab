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
    private readonly Dictionary<PhysicalKey, long[]> _intervals = [];
    private AppSettings _settings = new();
    private Dictionary<PhysicalKey, KeyTotals> _totals = [];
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
        RebuildKeys();
    }

    public IReadOnlyList<KeyboardLayout> LayoutOptions => KeyboardLayouts.Presets;
    public IReadOnlyList<HistoryRange> RangeOptions { get; } =
        [new("Today", 1), new("7 Days", 7), new("30 Days", 30), new("All Time", null)];
    public ObservableCollection<KeyboardProfile> Profiles { get; } = [];
    public ObservableCollection<LiveInterval> LiveFeed { get; } = [];
    public int MaximumThreshold => ChatterFilterEngine.MaximumThresholdMilliseconds;
    public string CaptureAction => IsCapturing ? "Stop capture" : "Start capture";
    public bool CanChangeProfile => _ready && !IsCapturing && !_closing;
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
    private string _histogramSummary = "No short intervals captured";

    [ObservableProperty]
    private string _suggestion = "Collect at least five short intervals (35 ms or less) on this key.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CaptureAction))]
    [NotifyPropertyChangedFor(nameof(CanChangeProfile))]
    private bool _isCapturing;

    [ObservableProperty]
    private string _captureStatus = "Capture off";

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

        foreach (KeyboardProfile profile in _settings.Profiles)
        {
            Profiles.Add(profile);
        }

        SelectedRange = RangeOptions[0];
        SelectedProfile = Profiles.FirstOrDefault(profile => profile.Id == _settings.ActiveProfileId) ?? Profiles[0];
        OnPropertyChanged(nameof(CanChangeProfile));
        ToggleCaptureCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedLayoutChanged(KeyboardLayout value)
    {
        RebuildKeys();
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
            _settings.ActiveProfileId = value.Id;
            ScheduleSave();
        }

        SelectedLayout = LayoutOptions.FirstOrDefault(layout => layout.Name == value.Layout) ?? LayoutOptions[2];
        _intervals.Clear();
        LiveFeed.Clear();
        OnPropertyChanged(nameof(HasLiveFeed));
        _totals = [];
        RefreshDisplay();
        ReadThreshold();
        _ = RefreshHistoryAsync();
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

        SelectedKey = key;
        InspectorOpen = true;
        ReadThreshold();
        RefreshDisplay();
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

        var profile = new KeyboardProfile { Name = $"Profile {Profiles.Count + 1}", Layout = SelectedLayout.Name };
        _settings.Profiles.Add(profile);
        Profiles.Add(profile);
        SelectedProfile = profile;
    }

    private bool CanToggleCapture() => _ready && !_closing;

    [RelayCommand(CanExecute = nameof(CanToggleCapture))]
    private async Task ToggleCaptureAsync()
    {
        if (_hook is { } current)
        {
            current.Stop();
            if (_capture is { } capture)
            {
                await capture;
            }
            return;
        }

        if (SelectedProfile is not { } profile)
        {
            return;
        }

        IsCapturing = true;
        CaptureStatus = "Starting capture…";
        try
        {
            await Task.Run(WritePending);
            if (_closing)
            {
                IsCapturing = false;
                return;
            }

            _engine = profile.CreateEngine();
            var activity = new KeyboardActivity();
            var hook = new LowLevelKeyboardHook(_engine, activity);
            _hook = hook;
            await hook.StartAsync();
            if (_closing)
            {
                hook.Stop();
            }
            CaptureStatus = "Capture active";
            _capture = CaptureAsync(hook, activity, profile.Id);
        }
        catch (Exception error)
        {
            _hook?.Stop();
            _hook = null;
            _engine = null;
            IsCapturing = false;
            CaptureStatus = $"Capture failed. {error.Message}";
        }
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
            CaptureStatus = hook.EmergencyStopped ? "Emergency stop · capture off" : "Capture off";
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
            CaptureStatus = $"Capture stopped. {error.Message}";
        }
        finally
        {
            _hook = null;
            _engine = null;
            IsCapturing = false;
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
        foreach (KeyInterval interval in batch.Intervals)
        {
            int milliseconds = Math.Clamp((int)Math.Round(ToMilliseconds(interval)), 0, MaximumThreshold);
            if (!_intervals.TryGetValue(interval.Key, out long[]? samples))
            {
                samples = new long[MaximumThreshold + 1];
                _intervals.Add(interval.Key, samples);
            }
            samples[milliseconds]++;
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
        RefreshHistogram();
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
        try
        {
            Dictionary<PhysicalKey, KeyTotals> totals = await Task.Run(() => _store.ReadTotals(profile.Id, since));
            if (version == _queryVersion && !_closing)
            {
                _totals = totals;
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
        _intervals.TryGetValue(SelectedKey, out long[]? samples);
        if (samples is not null)
        {
            for (int ms = 0; ms < samples.Length; ms++)
            {
                bins[Math.Min(11, ms / 10)] += samples[ms];
                if (ms <= 35)
                {
                    shortCount += samples[ms];
                }
            }
        }

        long max = Math.Max(1, bins.Max());
        Histogram = bins.Select((count, i) => new HistogramBar(
            $"{i * 10}–{i * 10 + (i == 11 ? 10 : 9)} ms · {count:N0} intervals",
            count > 0 ? 6 + 61 * (count / (double)max) : 3, count > 0)).ToArray();
        long total = bins.Sum();
        HistogramSummary = total == 0 ? "No short intervals captured" : $"{total:N0} intervals this session";

        _suggestedThreshold = null;
        Suggestion = "Collect at least five short intervals (35 ms or less) on this key.";
        if (shortCount >= 5 && samples is not null)
        {
            long cumulative = 0;
            for (int ms = 0; ms <= 35; ms++)
            {
                cumulative += samples[ms];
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
        ToggleCaptureCommand.NotifyCanExecuteChanged();
        await (ToggleCaptureCommand.ExecutionTask ?? Task.CompletedTask);
        _hook?.Stop();
        if (_capture is { } capture)
        {
            await capture;
        }
        SaveSettings();
    }
}
