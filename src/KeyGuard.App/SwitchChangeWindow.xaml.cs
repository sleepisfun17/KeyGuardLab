using System.Windows;
using KeyGuard.App.ViewModels;
using Wpf.Ui.Controls;

namespace KeyGuard.App;

public partial class SwitchChangeWindow : FluentWindow
{
    public SwitchChangeWindow()
    {
        InitializeComponent();
    }

    private void OnNow(object sender, RoutedEventArgs e) => (DataContext as SwitchChangeDraft)?.SetNow();

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (DataContext is SwitchChangeDraft draft && draft.TryRead(out _, out _))
        {
            DialogResult = true;
        }
    }
}
