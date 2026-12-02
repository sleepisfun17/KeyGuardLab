using System.Diagnostics;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using KeyGuard.Core.Telemetry;

namespace KeyGuard.App.ViewModels;

internal sealed partial class MainViewModel
{
    private static readonly long KeyHighlightTicks = Stopwatch.Frequency * 120 / 1000;
    private readonly DispatcherTimer _keyHighlightTimer;
    private KeyboardActivity? _activity;
    private bool _keyboardVisible;
    private long _highlightStartedAfter;

    [ObservableProperty]
    private bool _highlightPressedKeys = true;

    public void SetKeyboardVisible(bool visible)
    {
        _keyboardVisible = visible;
        UpdateHighlightTracking();
    }

    partial void OnHighlightPressedKeysChanged(bool value)
    {
        if (!_loadingOptions)
        {
            _settings.HighlightPressedKeys = value;
            ScheduleSave();
        }

        UpdateHighlightTracking();
    }

    private void UpdateHighlightTracking()
    {
        bool enabled = _keyboardVisible && HighlightPressedKeys && IsCapturing && WantsHook() && _activity is not null;
        if (_activity is { } activity)
        {
            activity.TrackRecentPresses = enabled;
        }

        if (enabled && !_keyHighlightTimer.IsEnabled)
        {
            _highlightStartedAfter = Stopwatch.GetTimestamp();
            _keyHighlightTimer.Start();
        }
        else if (!enabled && _keyHighlightTimer.IsEnabled)
        {
            _keyHighlightTimer.Stop();
            foreach (KeyTile tile in Keys)
            {
                tile.IsHighlighted = false;
            }
        }
    }

    private void RefreshKeyHighlights()
    {
        long since = Math.Max(_highlightStartedAfter, Stopwatch.GetTimestamp() - KeyHighlightTicks);
        foreach (KeyTile tile in Keys)
        {
            tile.IsHighlighted = tile.Geometry.Key is { } key && _activity?.WasPressedAfter(key, since) == true;
        }
    }
}
