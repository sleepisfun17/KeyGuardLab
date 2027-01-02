using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KeyGuard.App.ViewModels;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Windows;
using Wpf.Ui.Tray.Controls;

namespace KeyGuard.App;

internal sealed class WindowTray : IDisposable
{
    private readonly MainViewModel _viewModel;
    private readonly Action _showWindow;
    private readonly ContextMenu _menu;
    private readonly Dictionary<string, BitmapSource> _iconImages = [];
    private readonly MenuItem _statusHeader;
    private readonly MenuItem _toggle;
    private readonly MenuItem _profiles;
    private readonly MenuItem _overlay;
    private NotifyIcon _icon;
    private bool _disposed;

    public WindowTray(MainViewModel viewModel, Action showWindow, Action exit)
    {
        _viewModel = viewModel;
        _showWindow = showWindow;
        _menu = new ContextMenu();
        _statusHeader = new MenuItem { IsEnabled = false };
        var open = new MenuItem { Header = "Open Window" };
        open.Click += (_, _) => showWindow();
        _toggle = new MenuItem { Command = viewModel.ToggleCaptureCommand };
        _profiles = new MenuItem { Header = "Switch Profile" };
        _overlay = new MenuItem { Header = "Keyboard Overlay", IsCheckable = true, Command = viewModel.ToggleKeyboardOverlayCommand };
        var quit = new MenuItem { Header = "Exit" };
        quit.Click += (_, _) => exit();
        _menu.Items.Add(_statusHeader);
        _menu.Items.Add(new Separator());
        _menu.Items.Add(open);
        _menu.Items.Add(_toggle);
        _menu.Items.Add(_profiles);
        _menu.Items.Add(_overlay);
        _menu.Items.Add(new Separator());
        _menu.Items.Add(quit);
        _menu.Opened += (_, _) => PopulateMenu();
        _icon = CreateNotifyIcon();
        viewModel.PropertyChanged += OnViewModelChanged;
    }

    public bool IsRegistered => !_disposed && _icon.IsRegistered;

    public void Register()
    {
        if (_disposed)
        {
            return;
        }

        _icon.Register();
    }

    public void Reregister()
    {
        if (_disposed)
        {
            return;
        }

        NotifyIcon previous = _icon;
        try
        {
            previous.Dispose();
        }
        catch
        {
            // Explorer may have already discarded the previous shell icon.
        }

        _icon = CreateNotifyIcon();
        _icon.Register();
    }

    public bool ShowStillRunning() =>
        Notify("KeyGuard Lab is still running", "Click the tray icon to open it, or right-click it to exit.");

    /// <returns>False when the icon is not in the tray.</returns>
    internal bool Notify(string title, string text) =>
        // NotifyIcon.HookWindow is always null in WPF-UI 4.3.0, so Windows picks out the window that owns the icon.
        IsRegistered && PresentationSource.CurrentSources.OfType<HwndSource>().ToArray()
            .Any(source => TrayNotification.Show(source.Handle, _icon.Id, title, text));

    private NotifyIcon CreateNotifyIcon()
    {
        var icon = new NotifyIcon
        {
            Icon = IconImage(),
            Menu = _menu,
            TooltipText = _viewModel.TrayTooltip,
            FocusOnLeftClick = false
        };
        icon.LeftClick += OnIconLeftClick;
        icon.LeftDoubleClick += OnIconLeftClick;
        return icon;
    }

    private void OnIconLeftClick([NotNull] NotifyIcon sender, RoutedEventArgs args)
    {
        if (!_disposed)
        {
            _showWindow();
        }
    }

    private void PopulateMenu()
    {
        _statusHeader.Header = _viewModel.CaptureStatus.Replace("_", "__");
        _toggle.Header = _viewModel.CaptureAction;
        _overlay.IsChecked = _viewModel.KeyboardOverlayEnabled;
        _profiles.IsEnabled = _viewModel.CanChangeProfile;
        _profiles.Items.Clear();
        foreach (KeyboardProfile profile in _viewModel.Profiles)
        {
            var entry = new MenuItem
            {
                Header = profile.Name.Replace("_", "__"),
                IsCheckable = true,
                IsChecked = profile == _viewModel.SelectedProfile
            };
            entry.Click += (_, _) => _viewModel.SelectedProfile = profile;
            _profiles.Items.Add(entry);
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MainViewModel.TrayTooltip))
        {
            _icon.TooltipText = _viewModel.TrayTooltip;
        }
        else if (args.PropertyName == nameof(MainViewModel.CaptureStateBrushKey))
        {
            _icon.Icon = IconImage();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _viewModel.PropertyChanged -= OnViewModelChanged;
        _icon.Dispose();
    }

    private static Brush ThemeBrush(string key) => (Brush)Application.Current.FindResource(key);

    private BitmapSource IconImage()
    {
        string state = _viewModel.CaptureStateBrushKey;
        if (!_iconImages.TryGetValue(state, out BitmapSource? image))
        {
            _iconImages[state] = image = CreateIcon(state);
        }

        return image;
    }

    /// <summary>The wave is grey while paused, and a dot shows the state: green, amber or grey.</summary>
    internal static BitmapSource CreateIcon(string stateBrushKey)
    {
        var visual = new DrawingVisual();
        using (DrawingContext drawing = visual.RenderOpen())
        {
            drawing.DrawRoundedRectangle(ThemeBrush("TintBrush"), null, new Rect(0, 0, 32, 32), 6, 6);
            var pen = new Pen(ThemeBrush(stateBrushKey), 2.5)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            drawing.DrawGeometry(null, pen, Geometry.Parse("M4,16 L9,16 12,9 17,23 21,14 24,16 28,16"));
            drawing.DrawEllipse(ThemeBrush(stateBrushKey), new Pen(ThemeBrush("WindowBrush"), 2), new Point(25, 25), 6.5, 6.5);
        }
        var bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
