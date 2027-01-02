using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using KeyGuard.App.Diagnostics;
using KeyGuard.App.Animation;
using KeyGuard.App.Models;
using KeyGuard.App.ViewModels;
using KeyGuard.Core.Windows;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace KeyGuard.App;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    /// <summary>Below this width the Key Inspector opens over the page instead of beside it.</summary>
    internal const double CompactBelowWidth = 1120;
    private readonly double _normalMinWidth;
    private readonly double _normalMinHeight;
    private WindowTray? _tray;
    private KeyboardOverlayWindow? _keyboardOverlay;
    private SettingsWindow? _settingsWindow;
    private HwndSource? _hwndSource;
    private nint _windowHandle;
    private int _taskbarCreatedMessage;
    private int _recoveryVersion;
    private bool _pendingCaptureRecovery;
    private bool _startingMinimized;
    private bool _userMinimizeRequested;
    private bool _placementReady;
    private bool _adjustingPlacement;
    private bool _closing;
    private bool _exitRequested;
    private bool _canClose;
    private bool _staggerPending;
    private bool _entranceStarted;
    private bool _motionReady;
    private bool _compact;
    private bool _reopenInspector;
    private double _gripStartWidth;
    private double _gripStartX;

    public MainWindow() : this(false)
    {
    }

    internal MainWindow(bool startMinimized)
    {
        InitializeComponent();
        _normalMinWidth = MinWidth;
        _normalMinHeight = MinHeight;
        _startingMinimized = startMinimized;
        if (startMinimized)
        {
            ShowActivated = false;
            WindowState = WindowState.Minimized;
        }
        _viewModel = new MainViewModel(App.DataDirectory);
        _viewModel.ConfirmInstallUpdate = release => ShowConfirmDialogAsync(
            "Update Available",
            $"Install KeyGuard Lab {release.TagName} now?\n\nKeyGuard Lab will close and relaunch after the update finishes. Save any open work first.",
            "Install",
            "Cancel");
        _viewModel.ConfirmApplySuggestions = changes => ShowConfirmDialogAsync(
            "Apply suggestions",
            $"Change the debounce of these keys?\n\n{changes}",
            "Apply",
            "Cancel");
        _viewModel.ConfirmResetKeyHistory = (keyLabel, profileName) => ShowConfirmDialogAsync(
            $"Clear history for {keyLabel}",
            $"Clear all saved press counts, blocked counts, and interval timings for \"{keyLabel}\" in \"{profileName}\"?\n\nIts debounce setting will stay.",
            "Clear history",
            "Cancel");
        _viewModel.EditSwitchChange = draft =>
            new SwitchChangeWindow { Owner = this, DataContext = draft }.ShowDialog() == true;
        _viewModel.ConfirmUndoSwitchChange = message => ShowConfirmDialogAsync(
            "Undo switch change",
            message,
            "Undo change",
            "Cancel");
        _viewModel.ConfirmRestoreBypassDefaults = () => ShowConfirmDialogAsync(
            "Restore default games",
            "Replace your bypass list with the default games? The entries you added will be removed.",
            "Restore defaults",
            "Cancel");
        _viewModel.RequestApplicationExit = RequestExit;
        DataContext = _viewModel;
        _viewModel.PropertyChanged += OnOverlaySettingsChanged;
        LocationChanged += (_, _) =>
        {
            RememberWindowPlacement();
            UpdateOverlayLayout();
        };
        SizeChanged += (_, args) =>
        {
            RememberWindowPlacement();
            if (WindowState != WindowState.Minimized)
            {
                SetCompactLayout(args.NewSize.Width < CompactBelowWidth);
            }
        };
        IsVisibleChanged += (_, _) => _viewModel.SetKeyboardVisible(IsVisible && WindowState != WindowState.Minimized);
        _viewModel.PropertyChanged += OnMotionTrigger;
        _viewModel.PropertyChanged += OnInspectorWidthChanged;
        PageArea.SizeChanged += (_, _) => FitInspector();
        DashboardScroll.SizeChanged += (_, _) => FitKeyboard();
        DashboardStack.SizeChanged += (_, _) => FitKeyboard();
        _staggerPending = !startMinimized && Motion.IsEnabled;
        if (_staggerPending)
        {
            // Hide the first-load panels before the first frame so the entrance does not flash.
            foreach (UIElement panel in DashboardStack.Children.OfType<UIElement>().Take(Motion.MaxStaggerItems))
            {
                panel.Opacity = 0;
            }
        }
    }

    internal void SetCompactLayout(bool compact)
    {
        if (_compact == compact)
        {
            return;
        }

        _compact = compact;
        System.Windows.Controls.Grid.SetColumn(KeyInspectorPanel, compact ? 0 : 1);
        if (compact)
        {
            Resources["KeyCapCountFontSize"] = 12d;
            _reopenInspector = _viewModel.InspectorOpen;
            _viewModel.InspectorOpen = false;
        }
        else
        {
            Resources.Remove("KeyCapCountFontSize");
            _viewModel.InspectorOpen |= _reopenInspector;
        }
        FitInspector();
    }

    private void OnInspectorWidthChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MainViewModel.InspectorWidth))
        {
            FitInspector();
        }
    }

    // The chosen width stays saved while a small window shows less of it.
    private void FitInspector() => KeyInspectorPanel.Width = PageArea.ActualWidth > 0
        ? MainWindowLayout.FitInspector(_viewModel.InspectorWidth, PageArea.ActualWidth, _compact)
        : _viewModel.InspectorWidth;

    private void FitKeyboard()
    {
        if (!_viewModel.ShowHeatmap || KeyboardViewport.ActualHeight == 0)
        {
            return;
        }

        // Leave room for a full live list, so the keyboard does not shrink while intervals come in.
        double liveRoom = LiveFeedScroll.MaxHeight - LiveFeedScroll.ActualHeight;
        KeyboardViewport.MaxHeight = MainWindowLayout.FitKeyboard(DashboardScroll.ActualHeight,
            DashboardStack.ActualHeight - KeyboardViewport.ActualHeight + liveRoom);
    }

    private void OnInspectorGripStarted(object sender, System.Windows.Controls.Primitives.DragStartedEventArgs e)
    {
        _gripStartWidth = KeyInspectorPanel.ActualWidth;
        _gripStartX = System.Windows.Input.Mouse.GetPosition(PageArea).X;
    }

    // The grip moves with the panel, so measure from the page instead of from the grip.
    private void OnInspectorGripMoved(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e) =>
        ChooseInspectorWidth(_gripStartWidth + _gripStartX - System.Windows.Input.Mouse.GetPosition(PageArea).X);

    private void OnInspectorGripReset(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        ChooseInspectorWidth(MainWindowLayout.DefaultInspectorWidth);

    private void OnInspectorGripKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        int step = e.Key switch
        {
            System.Windows.Input.Key.Left => 10,
            System.Windows.Input.Key.Right => -10,
            _ => 0
        };
        if (step != 0)
        {
            ChooseInspectorWidth(KeyInspectorPanel.ActualWidth + step);
            e.Handled = true;
        }
    }

    internal void ChooseInspectorWidth(double width) => _viewModel.InspectorWidth =
        (int)Math.Round(MainWindowLayout.FitInspector(width, PageArea.ActualWidth, _compact));

    protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && _compact && _viewModel.InspectorOpen && e.Key == System.Windows.Input.Key.Escape)
        {
            _viewModel.InspectorOpen = false;
            e.Handled = true;
        }
    }

    private void OnMotionTrigger(object? sender, PropertyChangedEventArgs args)
    {
        if (!_motionReady || _closing || !IsVisible)
        {
            return;
        }

        switch (args.PropertyName)
        {
            case nameof(MainViewModel.SelectedProfile):
            case nameof(MainViewModel.SelectedRange):
            case nameof(MainViewModel.SelectedLayout):
            case nameof(MainViewModel.DashboardTab):
                Motion.Pulse(HeatmapPanel, 0.5, Motion.PressDecayMs);
                break;
            case nameof(MainViewModel.CaptureStatus):
                Motion.Pulse(CaptureStatusText, 0.4);
                break;
            case nameof(MainViewModel.CaptureAction):
                Motion.Pulse(ToggleCaptureButton, 0.5);
                break;
            case nameof(MainViewModel.GameBypassStatus):
                Motion.Pulse(GameBypassText, 0.4);
                break;
        }
    }

    private async Task RunEntranceAsync()
    {
        if (_staggerPending)
        {
            _staggerPending = false;
            int index = 0;
            foreach (UIElement panel in DashboardStack.Children.OfType<UIElement>().Take(Motion.MaxStaggerItems))
            {
                Motion.PlayEnter(panel, 0, 8, index++ * Motion.StaggerStepMs);
            }
        }

        // Cross-fades stay off while the entrance and initial data load settle.
        if (Motion.IsEnabled)
        {
            await Task.Delay(700);
        }

        _motionReady = true;
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (!_entranceStarted)
        {
            _entranceStarted = true;
            _ = RunEntranceAsync();
        }

        if (!_placementReady)
        {
            _ = RestoreAfterShowAsync();
        }
    }

    protected override async void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _windowHandle = new WindowInteropHelper(this).Handle;
        _taskbarCreatedMessage = DesktopWindows.RegisterWindowMessage("TaskbarCreated");
        _hwndSource = HwndSource.FromHwnd(_windowHandle);
        _hwndSource?.AddHook(WndProc);
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        _tray = new WindowTray(_viewModel, ShowFromTray, RequestExit);
        _tray.Register();
        try
        {
            await _viewModel.InitializeAsync();
        }
        catch (Exception error)
        {
            // Stay open and visible so the failure is noticed.
            AppLog.Error("Startup", error);
            _viewModel.ReportStartupFailure(error);
            return;
        }

        if (_startingMinimized && CanHideToTray())
        {
            _startingMinimized = false;
            Hide();
        }
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (!IsLoaded)
        {
            return;
        }

        _viewModel.SetKeyboardVisible(IsVisible && WindowState != WindowState.Minimized);
        if (WindowState != WindowState.Minimized)
        {
            _startingMinimized = false;
            _userMinimizeRequested = false;
        }

        if (_adjustingPlacement)
        {
            return;
        }

        if (WindowState == WindowState.Minimized)
        {
            bool userRequested = _userMinimizeRequested;
            _userMinimizeRequested = false;
            if (userRequested && CanHideToTray())
            {
                _ = Dispatcher.InvokeAsync(() =>
                {
                    if (WindowState == WindowState.Minimized && CanHideToTray())
                    {
                        HideToTray();
                    }
                });
            }
            else
            {
                RememberWindowPlacement();
            }
        }
        else if (WindowState == WindowState.Normal)
        {
            if (!_placementReady)
            {
                _ = RestoreAfterShowAsync();
            }
            else
            {
                _ = Dispatcher.InvokeAsync(() =>
                {
                    if (IsVisible && WindowState == WindowState.Normal)
                    {
                        RestoreWindowPlacement(restoreMaximized: false);
                    }
                });
            }
        }
        else
        {
            RememberWindowPlacement();
        }
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_canClose)
        {
            return;
        }

        e.Cancel = true;
        RememberWindowPlacement();
        if (!_exitRequested && CanHideToTray())
        {
            await Dispatcher.InvokeAsync(HideToTray);
            return;
        }
        if (!_closing)
        {
            _closing = true;
            CloseOverlay();
            try
            {
                await _viewModel.CloseAsync();
            }
            catch (Exception error)
            {
                // Exit anyway: a failed shutdown must not leave a window that cannot be closed.
                AppLog.Error("Shutdown", error);
            }

            _tray?.Dispose();
            _canClose = true;
            await Dispatcher.InvokeAsync(Close);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _viewModel.PropertyChanged -= OnOverlaySettingsChanged;
        _viewModel.PropertyChanged -= OnMotionTrigger;
        _viewModel.PropertyChanged -= OnInspectorWidthChanged;
        base.OnClosed(e);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        const int wmSysCommand = 0x0112;
        const int scMinimize = 0xF020;

        if (msg == wmSysCommand && (wParam.ToInt64() & 0xFFF0) == scMinimize)
        {
            _userMinimizeRequested = true;
        }
        else if (_taskbarCreatedMessage != 0 && msg == _taskbarCreatedMessage)
        {
            ScheduleShellRecovery(rearmCapture: false);
        }

        return nint.Zero;
    }

    private bool CanHideToTray() => !_closing && _viewModel.MinimizeToTray && _tray?.IsRegistered == true;

    private void HideToTray()
    {
        Hide();
        if (_tray is { } tray)
        {
            _viewModel.ShowTrayHintOnce(tray.ShowStillRunning);
        }
    }

    internal void ShowFromTray()
    {
        if (_closing)
        {
            return;
        }

        bool restorePlacement = !IsVisible || WindowState == WindowState.Minimized ||
            DesktopWindows.IsMinimized(_windowHandle);
        if (restorePlacement)
        {
            _placementReady = false;
        }

        ShowActivated = true;
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        if (DesktopWindows.IsMinimized(_windowHandle))
        {
            DesktopWindows.RestoreWindow(_windowHandle);
        }
        Activate();
        if (restorePlacement)
        {
            _ = RestoreAfterShowAsync();
        }
    }

    private async Task RestoreAfterShowAsync()
    {
        // Let Win32 and WPF finish their initial placement before applying the saved bounds.
        await Task.Delay(250);
        if (!_placementReady && IsVisible && WindowState != WindowState.Minimized)
        {
            RestoreWindowPlacement(restoreMaximized: true);
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_placementReady && IsVisible && WindowState == WindowState.Normal)
            {
                RestoreWindowPlacement(restoreMaximized: false);
            }
            UpdateOverlayLayout();
        });
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (ShouldRecoverOnSessionSwitch(e.Reason))
        {
            ScheduleShellRecovery(rearmCapture: true);
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            ScheduleShellRecovery(rearmCapture: true);
        }
    }

    internal static bool ShouldRecoverOnSessionSwitch(SessionSwitchReason reason) =>
        reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect;

    private void ScheduleShellRecovery(bool rearmCapture)
    {
        _ = Dispatcher.InvokeAsync(async () =>
        {
            if (_closing)
            {
                return;
            }

            _pendingCaptureRecovery |= rearmCapture;
            int version = ++_recoveryVersion;
            // Coalesce bursty unlock/resume/Explorer events and let the shell finish initializing.
            await Task.Delay(350);
            if (_closing || version != _recoveryVersion)
            {
                return;
            }

            bool shouldRearm = _pendingCaptureRecovery;
            _pendingCaptureRecovery = false;
            _tray?.Reregister();
            UpdateOverlayLayout();
            if (shouldRearm)
            {
                await _viewModel.RecoverAfterSessionChangeAsync();
            }
        });
    }

    private void OnOverlaySettingsChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (_closing || args.PropertyName is not (nameof(MainViewModel.KeyboardOverlayEnabled) or
            nameof(MainViewModel.OverlayRecordingMode) or nameof(MainViewModel.OverlayOpacity) or
            nameof(MainViewModel.OverlayWidth) or nameof(MainViewModel.OverlayCorner) or nameof(MainViewModel.SelectedLayout) or
            nameof(MainViewModel.Activity)))
        {
            return;
        }

        if (!_viewModel.KeyboardOverlayEnabled)
        {
            CloseOverlay();
            return;
        }

        if (_keyboardOverlay?.RecordingMode != _viewModel.OverlayRecordingMode)
        {
            CloseOverlay();
            var overlay = new KeyboardOverlayWindow(_viewModel.OverlayRecordingMode);
            _keyboardOverlay = overlay;
            overlay.SetFilterActivity(_viewModel.Activity);
            overlay.Closed += (_, _) =>
            {
                if (_keyboardOverlay == overlay)
                {
                    _keyboardOverlay = null;
                    _viewModel.KeyboardOverlayEnabled = false;
                }
            };
            UpdateOverlayLayout();
            overlay.Show();
            if (!overlay.ReceivesInput)
            {
                _viewModel.KeyboardOverlayEnabled = false;
                _viewModel.SettingsMessage = "The keyboard overlay could not read input.";
            }
        }
        else
        {
            _keyboardOverlay.SetFilterActivity(_viewModel.Activity);
            UpdateOverlayLayout();
        }
    }

    private void UpdateOverlayLayout()
    {
        _keyboardOverlay?.UpdateLayout(_viewModel.SelectedLayout, DesktopWindows.GetWindowMonitor(_windowHandle),
            _viewModel.OverlayCorner, _viewModel.OverlayWidth, _viewModel.OverlayOpacity);
    }

    private void CloseOverlay()
    {
        KeyboardOverlayWindow? overlay = _keyboardOverlay;
        _keyboardOverlay = null;
        overlay?.Close();
    }

    private void RestoreWindowPlacement(bool restoreMaximized)
    {
        if (_windowHandle == 0)
        {
            _windowHandle = new WindowInteropHelper(this).Handle;
        }

        if (_closing || _windowHandle == 0 || DesktopWindows.IsMinimized(_windowHandle))
        {
            return;
        }

        _adjustingPlacement = true;
        try
        {
            WindowPlacement? placement = _viewModel.SavedWindowPlacement;
            if (WindowState != WindowState.Normal)
            {
                WindowState = WindowState.Normal;
            }

            if (placement is null && DesktopWindows.GetWindowMonitor(_windowHandle) is { } monitor &&
                DesktopWindows.GetBounds(_windowHandle) is { Width: > 0, Height: > 0 } currentBounds)
            {
                placement = WindowPlacement.Capture(monitor, currentBounds);
            }

            IReadOnlyList<DesktopMonitor> monitors = DesktopWindows.GetMonitors();
            if (placement is not null && monitors.Count > 0)
            {
                var (display, bounds) = placement.FitTo(monitors);
                ApplyWindowBounds(display.WorkArea, bounds);

                if (restoreMaximized && placement.Maximized)
                {
                    DesktopBounds normalBounds = DesktopWindows.GetBounds(_windowHandle) ?? bounds;
                    _viewModel.RememberWindowPlacement(WindowPlacement.Capture(display, normalBounds) with { Maximized = true });
                    WindowState = WindowState.Maximized;
                }
            }

            _placementReady = true;
        }
        finally
        {
            _adjustingPlacement = false;
        }

        RememberWindowPlacement();
    }

    private void ApplyWindowBounds(DesktopBounds area, DesktopBounds bounds)
    {
        WindowStartupLocation = WindowStartupLocation.Manual;
        // Move to the target display first so WPF uses its scale for the restored geometry.
        if (DesktopWindows.GetBounds(_windowHandle) != bounds)
        {
            DesktopWindows.MoveWindow(_windowHandle, bounds);
        }

        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        MinWidth = Math.Min(_normalMinWidth, Math.Floor(area.Width / dpi.DpiScaleX));
        MinHeight = Math.Min(_normalMinHeight, Math.Floor(area.Height / dpi.DpiScaleY));
        Width = bounds.Width / dpi.DpiScaleX;
        Height = bounds.Height / dpi.DpiScaleY;
        Left = bounds.Left / dpi.DpiScaleX;
        Top = bounds.Top / dpi.DpiScaleY;
    }

    private void RememberWindowPlacement()
    {
        if (!_placementReady || _adjustingPlacement || _closing || !IsVisible || WindowState == WindowState.Minimized ||
            DesktopWindows.IsMinimized(_windowHandle) ||
            DesktopWindows.GetWindowMonitor(_windowHandle) is not { } monitor)
        {
            return;
        }

        if (DesktopWindows.IsMaximized(_windowHandle))
        {
            if (_viewModel.SavedWindowPlacement is { } previous)
            {
                _viewModel.RememberWindowPlacement(previous with { Monitor = monitor.Name, Maximized = true });
            }
        }
        else if (WindowState == WindowState.Normal &&
                 DesktopWindows.GetBounds(_windowHandle) is { Width: > 0, Height: > 0 } bounds)
        {
            _viewModel.RememberWindowPlacement(WindowPlacement.Capture(monitor, bounds));
        }
    }

    internal void RequestExit()
    {
        _exitRequested = true;
        if (_settingsWindow is { } settings)
        {
            settings.IsAppExiting = true;
            settings.Close();
        }
        Close();
    }

    private async Task<bool> ShowConfirmDialogAsync(string title, string message, string primaryText, string closeText)
    {
        var dialog = new Wpf.Ui.Controls.MessageBox
        {
            Title = title,
            Content = new System.Windows.Controls.TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap
            },
            PrimaryButtonText = primaryText,
            CloseButtonText = closeText,
            MinWidth = 440,
            MaxWidth = 520,
            Owner = (Window?)_settingsWindow ?? this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        return await dialog.ShowDialogAsync() == Wpf.Ui.Controls.MessageBoxResult.Primary;
    }

    private void ShowSettings(object sender, RoutedEventArgs e)
    {
        _viewModel.SettingsMessage = "";
        _viewModel.RefreshStartupState();
        _viewModel.ReloadBypassList();
        var settings = new SettingsWindow { Owner = this, DataContext = _viewModel };
        _settingsWindow = settings;
        try
        {
            settings.ShowDialog();
        }
        finally
        {
            if (_settingsWindow == settings)
            {
                _settingsWindow = null;
            }
        }
    }
}
