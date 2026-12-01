using System.ComponentModel;
using System.IO;
using KeyGuard.App.ViewModels;
using Wpf.Ui.Controls;

namespace KeyGuard.App;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    private bool _initialized;
    private bool _closing;
    private bool _canClose;

    public MainWindow()
    {
        InitializeComponent();
        string dataDirectory = Environment.GetEnvironmentVariable("KEYGUARD_DATA_DIRECTORY")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KeyGuardLab");
        _viewModel = new MainViewModel(dataDirectory);
        DataContext = _viewModel;
    }

    protected override async void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (!_initialized)
        {
            _initialized = true;
            await _viewModel.InitializeAsync();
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
        if (!_closing)
        {
            _closing = true;
            await _viewModel.CloseAsync();
            _canClose = true;
            await Dispatcher.InvokeAsync(Close);
        }
    }
}
