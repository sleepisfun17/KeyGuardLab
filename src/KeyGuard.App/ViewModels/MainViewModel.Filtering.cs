using System.ComponentModel;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Telemetry;
using KeyGuard.Core.Windows;

using KeyGuard.App.Diagnostics;

namespace KeyGuard.App.ViewModels;

internal sealed partial class MainViewModel
{
    internal const string FilteringBrushKey = "AccentBrush";
    internal const string WaitingBrushKey = "DebounceSuggestionBrush";
    internal const string PausedBrushKey = "MutedBrush";
    private readonly ForegroundProcessWatcher _foreground = new();
    private readonly DispatcherTimer _foregroundTimer;
    private readonly SemaphoreSlim _captureGate = new(1);
    private ForegroundBypassRules _bypassRules = new(ForegroundBypassRules.DefaultExecutables);
    private nint _queriedForeground;
    private nint _approvedForeground;
    private long _foregroundRevision;
    private bool _checkingForeground;
    private bool _watchingForeground;
    private bool _hookGuardsForeground;
    private string? _hookProfileId;
    private string? _filterError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CaptureAction))]
    [NotifyPropertyChangedFor(nameof(LiveFeedEmptyText))]
    private bool _isArmed;

    [ObservableProperty]
    private string? _bypassedExecutable;

    [ObservableProperty]
    private string _gameBypassStatus = "Watching for listed games";

    /// <summary>Theme brush for the state dot: green while filtering, amber while waiting, bypassed or only measuring, grey while paused.</summary>
    [ObservableProperty]
    private string _captureStateBrushKey = PausedBrushKey;

    [ObservableProperty]
    private string _trayTooltip = "KeyGuard Lab — Paused";

    private bool CanToggleCapture() => _ready && !_closing;

    private bool WantsHook() => CanToggleCapture() && IsArmed && SelectedProfile is not null &&
        (!GameBypassEnabled || _approvedForeground != 0);

    private bool HookMatchesPolicy(LowLevelKeyboardHook hook) =>
        WantsHook() && !hook.IsStopping && _hookProfileId == SelectedProfile?.Id &&
        _hookGuardsForeground == GameBypassEnabled;

    private void UpdateCaptureStatus()
    {
        UpdateHighlightTracking();

        GameBypassStatus = !GameBypassEnabled ? "Auto-bypass off"
            : BypassedExecutable is { } process ? $"Auto-bypassed · {process}"
            : !_watchingForeground ? "Foreground watcher unavailable"
            : _checkingForeground ? "Checking foreground app"
            : _approvedForeground == 0 ? "Foreground app unavailable"
            : "Watching for listed games";

        CaptureStatus = !IsArmed ? _filterError ?? "Paused"
            : BypassedExecutable is { } executable ? $"Auto-bypassed ({executable})"
            : GameBypassEnabled && _approvedForeground == 0 ? GameBypassStatus
            : IsCapturing ? ActiveStatus(SelectedProfile) : "Starting filter…";

        // Every focus change is checked briefly; keep the last color so the dot and tray icon do not flicker.
        if (!IsArmed || !_checkingForeground)
        {
            CaptureStateBrushKey = !IsArmed ? PausedBrushKey
                : IsCapturing && WantsHook() && ProtectsAnyKey(SelectedProfile) ? FilteringBrushKey : WaitingBrushKey;
        }

        string tooltip = $"KeyGuard Lab — {CaptureStatus}";
        TrayTooltip = tooltip.Length <= 127 ? tooltip : tooltip[..126] + "…";
    }

    /// <summary>With every key at 0 ms nothing can be blocked, so "Active" would promise too much.</summary>
    internal static string ActiveStatus(KeyboardProfile? profile) =>
        $"{(ProtectsAnyKey(profile) ? "Active" : "Measuring only")} ({profile?.Name}) · {ProtectionSummary(profile)}";

    internal static bool ProtectsAnyKey(KeyboardProfile? profile) =>
        profile is not null && (profile.DefaultThresholdMs > 0 || profile.KeyThresholdsMs.Values.Any(milliseconds => milliseconds > 0));

    /// <summary>Says how much of the profile can block chatter: a key at 0 ms is only measured.</summary>
    internal static string ProtectionSummary(KeyboardProfile? profile)
    {
        if (profile is null)
        {
            return "no profile";
        }

        if (profile.DefaultThresholdMs > 0)
        {
            return $"all keys protected ({profile.DefaultThresholdMs} ms default)";
        }

        int count = profile.KeyThresholdsMs.Values.Count(milliseconds => milliseconds > 0);
        return count switch
        {
            0 => "no keys protected yet",
            1 => "1 key protected",
            _ => $"{count} keys protected"
        };
    }

    private void ConfigureForegroundWatch()
    {
        _foregroundRevision++;
        _approvedForeground = 0;
        _queriedForeground = 0;
        _checkingForeground = false;
        BypassedExecutable = null;
        _hook?.ApproveForeground(0);
        if (_hook is not null && _hookGuardsForeground != GameBypassEnabled)
        {
            _hook.Stop();
        }

        if (!GameBypassEnabled && !RearmForRemoteDesktop)
        {
            _foreground.Dispose();
            _watchingForeground = false;
        }
        else
        {
            try
            {
                _foreground.Start();
                _watchingForeground = true;
                CheckForeground(force: true);
            }
            catch (Win32Exception error)
            {
                _watchingForeground = false;
                SettingsMessage = error.Message;
            }
        }

        _foregroundTimer.IsEnabled = _watchingForeground && !_closing;
        UpdateCaptureStatus();
        _ = ReconcileCaptureAsync();
    }

    private void ForegroundChanged() => CheckForeground(force: false);

    /// <summary>
    /// Windows can raise the focus event before the new window is reported as foreground, or not at all.
    /// The hook would then pass every key in that window while the app still shows "Active".
    /// </summary>
    private void RecheckForeground()
    {
        if (MissedForegroundChange(ForegroundProcessWatcher.CurrentWindow, _queriedForeground))
        {
            CheckForeground(force: false);
        }
    }

    /// <summary>No foreground window is normal for a moment during a switch, so it is not a missed change.</summary>
    internal static bool MissedForegroundChange(nint current, nint lastChecked) => current != 0 && current != lastChecked;

    private void CheckForeground(bool force)
    {
        if (_closing || !_watchingForeground)
        {
            return;
        }

        nint window = ForegroundProcessWatcher.CurrentWindow;
        if (!force && window == _queriedForeground)
        {
            return;
        }

        _queriedForeground = window;
        _approvedForeground = 0;
        _hook?.ApproveForeground(0);
        BypassedExecutable = null;
        _checkingForeground = true;
        UpdateCaptureStatus();
        _ = ResolveForegroundAsync(window, ++_foregroundRevision);
    }

    private async Task ResolveForegroundAsync(nint window, long revision)
    {
        string? path = await Task.Run(() => ForegroundProcessWatcher.ResolveExecutable(window));
        if (_closing || revision != _foregroundRevision)
        {
            return;
        }

        if (window != ForegroundProcessWatcher.CurrentWindow)
        {
            CheckForeground(force: true);
            return;
        }

        _checkingForeground = false;
        BypassedExecutable = GameBypassEnabled && _bypassRules.Matches(path) ? Path.GetFileName(path) : null;
        _approvedForeground = path is not null && BypassedExecutable is null ? window : 0;
        _hook?.ApproveForeground(_approvedForeground);
        if (GameBypassEnabled && _approvedForeground == 0)
        {
            _hook?.Stop();
        }

        UpdateCaptureStatus();
        await ReconcileCaptureAsync();

        if (ShouldRearmForForeground(RearmForRemoteDesktop, path, BypassedExecutable) && _hook is { } hook)
        {
            // Give the RDP client time to install its own hook when it activates.
            await Task.Delay(150);
            if (!_closing && revision == _foregroundRevision && _hook == hook)
            {
                hook.RearmForForeground(window);
            }
        }
    }

    internal static bool ShouldRearmForForeground(bool enabled, string? executablePath, string? bypassedExecutable) =>
        enabled && bypassedExecutable is null &&
        string.Equals(Path.GetFileName(executablePath), "mstsc.exe", StringComparison.OrdinalIgnoreCase);

    internal async Task RecoverAfterSessionChangeAsync()
    {
        if (_closing || !_ready)
        {
            return;
        }

        if (_hook is { } hook && IsArmed)
        {
            hook.Stop();
        }

        if (_watchingForeground)
        {
            CheckForeground(force: true);
        }
        else
        {
            await ReconcileCaptureAsync();
        }
    }

    private async Task ReconcileCaptureAsync()
    {
        await _captureGate.WaitAsync();
        try
        {
            if (_hook is { } previous && !HookMatchesPolicy(previous))
            {
                previous.Stop();
                await (_capture ?? previous.Stopped);
            }

            if (_hook is not null || !WantsHook())
            {
                UpdateCaptureStatus();
                return;
            }

            await Task.Run(() =>
            {
                lock (_ingestGate)
                {
                    WritePending();
                }
            });
            if (!WantsHook() || SelectedProfile is not KeyboardProfile profile)
            {
                UpdateCaptureStatus();
                return;
            }

            _engine = profile.CreateEngine();
            var activity = new KeyboardActivity();
            Activity = activity;
            var hook = new LowLevelKeyboardHook(_engine, activity, GameBypassEnabled);
            _hook = hook;
            _hookProfileId = profile.Id;
            _hookGuardsForeground = GameBypassEnabled;
            hook.ApproveForeground(_approvedForeground);
            await hook.StartAsync();
            IsCapturing = true;
            _capture = CaptureAsync(hook, activity, profile.Id);
            if (!HookMatchesPolicy(hook))
            {
                hook.Stop();
            }

            UpdateCaptureStatus();
        }
        catch (Exception error)
        {
            if (_hook is { } failed)
            {
                failed.Stop();
                await failed.Stopped;
            }
            _hook = null;
            Activity = null;
            _hookProfileId = null;
            _engine = null;
            IsCapturing = false;
            // Cancellation can come from a quick focus or profile change during startup.
            if (error is not OperationCanceledException)
            {
                IsArmed = false;
                AppLog.Error("StartFilter", error);
                _filterError = $"Filter paused. {error.Message}";
            }
            UpdateCaptureStatus();
        }
        finally
        {
            _captureGate.Release();
        }
    }
}
