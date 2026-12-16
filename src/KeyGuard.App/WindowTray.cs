using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KeyGuard.App.ViewModels;
using KeyGuard.Core.Profiles;
using Wpf.Ui.Tray.Controls;

namespace KeyGuard.App;

internal sealed class WindowTray : IDisposable
{
    private readonly MainViewModel _viewModel;
    private readonly NotifyIcon _icon;
    private readonly MenuItem _toggle;
    private readonly MenuItem _profiles;
    private readonly MenuItem _overlay;

    public WindowTray(MainViewModel viewModel, Action showWindow, Action exit)
    {
        _viewModel = viewModel;
        var menu = new ContextMenu();
        var open = new MenuItem { Header = "Open Window" };
        open.Click += (_, _) => showWindow();
        _toggle = new MenuItem { Command = viewModel.ToggleCaptureCommand };
        _profiles = new MenuItem { Header = "Switch Profile" };
        _overlay = new MenuItem { Header = "Keyboard Overlay", IsCheckable = true, Command = viewModel.ToggleKeyboardOverlayCommand };
        var quit = new MenuItem { Header = "Exit" };
        quit.Click += (_, _) => exit();
        menu.Items.Add(open);
        menu.Items.Add(_toggle);
        menu.Items.Add(_profiles);
        menu.Items.Add(_overlay);
        menu.Items.Add(new Separator());
        menu.Items.Add(quit);
        menu.Opened += (_, _) => PopulateMenu();
        _icon = new NotifyIcon { Icon = CreateIcon(), Menu = menu, TooltipText = viewModel.TrayTooltip };
        viewModel.PropertyChanged += OnViewModelChanged;
    }

    public bool IsRegistered => _icon.IsRegistered;

    public void Register() => _icon.Register();

    private void PopulateMenu()
    {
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
    }

    public void Dispose()
    {
        _viewModel.PropertyChanged -= OnViewModelChanged;
        _icon.Dispose();
    }

    private static Brush ThemeBrush(string key) => (Brush)Application.Current.FindResource(key);

    private static BitmapSource CreateIcon()
    {
        var visual = new DrawingVisual();
        using (DrawingContext drawing = visual.RenderOpen())
        {
            drawing.DrawRoundedRectangle(ThemeBrush("TintBrush"), null, new Rect(0, 0, 32, 32), 6, 6);
            var pen = new Pen(ThemeBrush("AccentBrush"), 2.5)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            drawing.DrawGeometry(null, pen, Geometry.Parse("M4,16 L9,16 12,9 17,23 21,14 24,16 28,16"));
        }
        var bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
