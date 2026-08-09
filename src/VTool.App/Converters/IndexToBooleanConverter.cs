using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace VTool.App.Converters;

public sealed class IndexToBooleanConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is int index
        && int.TryParse(parameter?.ToString(), CultureInfo.InvariantCulture, out var expected)
        && index == expected;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true && int.TryParse(parameter?.ToString(), CultureInfo.InvariantCulture, out var index)
            ? index
            : DependencyProperty.UnsetValue;
}
