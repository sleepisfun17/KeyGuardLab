using System.Diagnostics;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using KeyGuard.Core.Telemetry;

namespace KeyGuard.App.ViewModels;

internal sealed partial class MainViewModel
{
    private static readonly long KeyHighlightTicks = Stopwatch.Frequency * 120 / 1000;
    /// <summary>A blocked press flashes longer than a normal one so it can be noticed.</summary>
    internal static readonly long BlockedFlashTicks = Stopwatch.Frequency * 400 / 1000;
    private readonly DispatcherTimer _keyHighlightTimer;
    [ObservableProperty]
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

    partial void OnActivityChanged(KeyboardActivity? value) => UpdateHighlightTracking();

    private void UpdateHighlightTracking()
    {
        bool enabled = _keyboardVisible && HighlightPressedKeys && IsCapturing && WantsHook() && Activity is not null;
        if (Activity is { } activity)
        {
            activity.TrackRecentPresses = enabled || (KeyboardOverlayEnabled && !_closing);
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
                tile.IsBlockedFlash = false;
            }
        }
    }

    private void RefreshKeyHighlights()
    {
        long now = Stopwatch.GetTimestamp();
        long since = Math.Max(_highlightStartedAfter, now - KeyHighlightTicks);
        long blockedSince = Math.Max(_highlightStartedAfter, now - BlockedFlashTicks);
        foreach (KeyTile tile in Keys)
        {
            tile.IsHighlighted = tile.Geometry.Key is { } key && Activity?.WasPressedAfter(key, since) == true;
            tile.IsBlockedFlash = tile.Geometry.Key is { } blocked && Activity?.WasBlockedAfter(blocked, blockedSince) == true;
        }
    }
}
