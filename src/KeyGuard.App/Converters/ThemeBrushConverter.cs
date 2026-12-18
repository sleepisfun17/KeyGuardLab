using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace KeyGuard.App.Converters;

/// <summary>Turns a theme resource key from a view model into its brush, so colors stay in Theme.xaml.</summary>
internal sealed class ThemeBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string key && Application.Current.TryFindResource(key) is { } brush
            ? brush
            : DependencyProperty.UnsetValue;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
