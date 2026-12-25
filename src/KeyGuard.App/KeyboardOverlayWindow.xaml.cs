using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KeyGuard.App.Models;
using KeyGuard.App.ViewModels;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Telemetry;
using KeyGuard.Core.Windows;

namespace KeyGuard.App;

public partial class KeyboardOverlayWindow : Window
{
    private static readonly long HighlightTicks = Stopwatch.Frequency * 120 / 1000;
    private static readonly long IdleAfterTicks = Stopwatch.Frequency;
    private static readonly TimeSpan ActiveInterval = TimeSpan.FromMilliseconds(25);
    private static readonly TimeSpan IdleInterval = TimeSpan.FromMilliseconds(100);
    private readonly bool[] _down = new bool[512];
    private readonly long[] _highlightUntil = new long[512];
    private readonly long[] _blockedUntil = new long[512];
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = ActiveInterval };
    private HwndSource? _source;
    private KeyboardActivity? _filterActivity;
    private bool _rawInputRegistered;
    private long _filterRefreshedAt;
    private long _filterLitAt;
    private OverlayContent? _content;
    private DesktopMonitor? _monitor;
    private string _corner = "Bottom right";
    private int _overlayWidth;

    internal KeyboardOverlayWindow(bool recordingMode)
    {
        InitializeComponent();
        RecordingMode = recordingMode;
        AllowsTransparency = !recordingMode;
        Background = recordingMode ? Brushes.Magenta : Brushes.Transparent;
        ShowInTaskbar = recordingMode;
        Topmost = !recordingMode;
        _timer.Tick += (_, _) => RefreshHighlights();
    }

    internal bool RecordingMode { get; }
    internal bool ReceivesInput => _filterActivity is not null || _rawInputRegistered;

    internal void SetFilterActivity(KeyboardActivity? activity)
    {
        if (_filterActivity == activity)
        {
            return;
        }

        _filterActivity = activity;
        _filterRefreshedAt = _filterLitAt = Stopwatch.GetTimestamp();
        _timer.Interval = ActiveInterval;
        UpdateRawInputRegistration();
        Array.Clear(_down);
        Array.Clear(_highlightUntil);
        Array.Clear(_blockedUntil);
        RefreshHighlights();
    }

    internal void UpdateLayout(KeyboardLayout layout, DesktopMonitor? monitor, string corner, int width, int opacity)
    {
        bool layoutChanged = _content?.Layout != layout;
        if (layoutChanged)
        {
            _content = new OverlayContent(layout, layout.Keys.Select(key => new KeyTile(key)).ToArray());
            DataContext = _content;
            RefreshHighlights();
        }

        bool needsPlacement = layoutChanged || _monitor != monitor || _corner != corner || _overlayWidth != width;
        _monitor = monitor;
        _corner = corner;
        _overlayWidth = width;
        Opacity = RecordingMode ? 1 : opacity / 100d;
        double height = HeightAtWidth(layout, width);
        if (_source is null || needsPlacement)
        {
            Width = width;
            Height = height;
            PlaceOverlay();
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _source = (HwndSource)PresentationSource.FromVisual(this);
        _source.AddHook(ReadInput);
        UpdateRawInputRegistration();
        if (!RecordingMode)
        {
            DesktopWindows.MakeClickThrough(_source.Handle);
        }
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        PlaceOverlay();
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        if (_rawInputRegistered)
        {
            RawKeyboardInput.Unregister();
        }
        _source?.RemoveHook(ReadInput);
        _source = null;
        base.OnClosed(e);
    }

    private void UpdateRawInputRegistration()
    {
        if (_filterActivity is not null && _rawInputRegistered)
        {
            RawKeyboardInput.Unregister();
            _rawInputRegistered = false;
        }
        else if (_filterActivity is null && !_rawInputRegistered && _source is { } source)
        {
            _rawInputRegistered = RawKeyboardInput.Register(source.Handle);
        }
    }

    private nint ReadInput(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (!_rawInputRegistered)
        {
            return 0;
        }

        if (message == RawKeyboardInput.DeviceChangedMessage)
        {
            Array.Clear(_down);
            RefreshHighlights();
        }
        else if (message == RawKeyboardInput.Message && RawKeyboardInput.TryRead(lParam, out var key, out bool isDown))
        {
            int index = KeyAddress.Encode(key);
            if (_down[index] != isDown)
            {
                _down[index] = isDown;
                if (isDown)
                {
                    _highlightUntil[index] = Stopwatch.GetTimestamp() + HighlightTicks;
                }

                RefreshHighlights();
            }
        }

        return 0;
    }

    private void RefreshHighlights()
    {
        long now = Stopwatch.GetTimestamp();
        if (_filterActivity is { } activity)
        {
            // Raw Input cannot wake this window while filtering: registering it can stop Windows calling
            // our own keyboard hook. So keep checking the hook's state, less often once typing stops.
            foreach (KeyTile tile in _content?.Keys ?? [])
            {
                if (tile.Geometry.Key is not { } key)
                {
                    continue;
                }

                int index = KeyAddress.Encode(key);
                // The pulse starts when the press is first seen, so a slow tick does not shorten it.
                if (activity.WasPressedAfter(key, _filterRefreshedAt))
                {
                    _highlightUntil[index] = now + HighlightTicks;
                    _filterLitAt = now;
                }

                if (activity.WasBlockedAfter(key, _filterRefreshedAt))
                {
                    _blockedUntil[index] = now + MainViewModel.BlockedFlashTicks;
                }

                bool down = activity.IsKeyDown(key);
                tile.IsHighlighted = down || _highlightUntil[index] > now;
                tile.IsBlockedFlash = _blockedUntil[index] > now;
                if (tile.IsHighlighted || tile.IsBlockedFlash)
                {
                    _filterLitAt = now;
                }
            }

            _filterRefreshedAt = now;
            TimeSpan interval = FilterRefreshInterval(now - _filterLitAt);
            if (_timer.Interval != interval)
            {
                _timer.Interval = interval;
            }

            _timer.Start();
            return;
        }

        bool pendingPulse = false;
        foreach (KeyTile tile in _content?.Keys ?? [])
        {
            if (tile.Geometry.Key is not { } key)
            {
                continue;
            }

            int index = KeyAddress.Encode(key);
            bool pulse = !_down[index] && _highlightUntil[index] > now;
            tile.IsHighlighted = _down[index] || pulse;
            tile.IsBlockedFlash = false; // Nothing is blocked while the filter is not running.
            pendingPulse |= pulse;
        }

        _timer.Interval = ActiveInterval;
        _timer.IsEnabled = pendingPulse;
    }

    /// <summary>Fast while keys are lit or were just now, slow after a second without any.</summary>
    internal static TimeSpan FilterRefreshInterval(long ticksSinceLit) =>
        ticksSinceLit < IdleAfterTicks ? ActiveInterval : IdleInterval;

    private void PlaceOverlay()
    {
        if (_source is null || _content is null || _monitor is not { } monitor)
        {
            return;
        }

        const int margin = 14;
        DesktopBounds area = monitor.WorkArea;
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        int width = Math.Min((int)Math.Round(_overlayWidth * dpi.DpiScaleX), Math.Max(1, area.Width - 2 * margin));
        int height = Math.Min((int)Math.Round(HeightAtWidth(_content.Layout, width / dpi.DpiScaleX) * dpi.DpiScaleY),
            Math.Max(1, area.Height - 2 * margin));
        bool right = _corner is "Bottom right" or "Top right";
        bool bottom = _corner is "Bottom right" or "Bottom left";
        int x = area.Left + (right ? area.Width - width - margin : margin);
        int y = area.Top + (bottom ? area.Height - height - margin : margin);
        DesktopWindows.MoveWindow(_source.Handle, new DesktopBounds(x, y, width, height));
    }

    private static double HeightAtWidth(KeyboardLayout layout, double width) =>
        24 + (width - 24) * layout.Height / layout.Width;

    private sealed record OverlayContent(KeyboardLayout Layout, KeyTile[] Keys);
}
