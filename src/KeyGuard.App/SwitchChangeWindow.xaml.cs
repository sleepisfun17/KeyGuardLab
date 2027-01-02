using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

    private void OnTimeTyped(object sender, KeyboardFocusChangedEventArgs e) => (DataContext as SwitchChangeDraft)?.TidyTime();

    // Both run before the picker reads the text itself, which would reject 1231 and put 12/31 in the future.
    private void OnDateTyped(object sender, KeyboardFocusChangedEventArgs e) => ReadTypedDate((DatePicker)sender);

    private void OnDateKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ReadTypedDate((DatePicker)sender);
        }
    }

    private void OnDateUnreadable(object? sender, DatePickerDateValidationErrorEventArgs e) =>
        (DataContext as SwitchChangeDraft)?.ReportUnreadableDate();

    private void ReadTypedDate(DatePicker picker)
    {
        if (DataContext is SwitchChangeDraft draft && !string.IsNullOrWhiteSpace(picker.Text))
        {
            draft.TryTypeDate(picker.Text, CultureInfo.CurrentCulture);
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (DataContext is SwitchChangeDraft draft && draft.TryRead(out _, out _))
        {
            DialogResult = true;
        }
    }
}
