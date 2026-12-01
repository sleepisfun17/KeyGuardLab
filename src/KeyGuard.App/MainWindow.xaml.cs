using System.ComponentModel;
using System.IO;
using System.Windows;
using KeyGuard.App.ViewModels;
using Wpf.Ui.Controls;

namespace KeyGuard.App;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    private readonly bool _startMinimized;
    private WindowTray? _tray;
    private bool _closing;
    private bool _exitRequested;
    private bool _canClose;

    public MainWindow() : this(false)
    {
    }

    internal MainWindow(bool startMinimized)
    {
        InitializeComponent();
        _startMinimized = startMinimized;
        if (startMinimized)
        {
            ShowActivated = false;
            WindowState = WindowState.Minimized;
        }
        string dataDirectory = Environment.GetEnvironmentVariable("KEYGUARD_DATA_DIRECTORY")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KeyGuardLab");
        _viewModel = new MainViewModel(dataDirectory);
        DataContext = _viewModel;
    }

    protected override async void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _tray = new WindowTray(_viewModel, ShowFromTray, ExitFromTray);
        _tray.Register();
        if (_startMinimized && _tray.IsRegistered)
        {
            await Dispatcher.InvokeAsync(Hide);
        }
        await _viewModel.InitializeAsync();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized && CanHideToTray())
        {
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (WindowState == WindowState.Minimized && CanHideToTray())
                {
                    Hide();
                }
            });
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
        if (!_exitRequested && CanHideToTray())
        {
            await Dispatcher.InvokeAsync(Hide);
            return;
        }
        if (!_closing)
        {
            _closing = true;
            await _viewModel.CloseAsync();
            _tray?.Dispose();
            _canClose = true;
            await Dispatcher.InvokeAsync(Close);
        }
    }

    private bool CanHideToTray() => !_closing && _viewModel.MinimizeToTray && _tray?.IsRegistered == true;

    private void ShowFromTray()
    {
        ShowActivated = true;
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
    }

    private void ExitFromTray()
    {
        _exitRequested = true;
        Close();
    }

    private void ShowSettings(object sender, RoutedEventArgs e)
    {
        var settings = new SettingsWindow { Owner = this, DataContext = _viewModel };
        settings.ShowDialog();
    }
}
