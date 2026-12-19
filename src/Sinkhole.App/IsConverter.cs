using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Sinkhole.App;

/// <summary>The opposite of BooleanToVisibilityConverter.</summary>
public sealed class HiddenConverter : IValueConverter
{
    public object Convert(object? value, Type type, object? parameter, CultureInfo culture) => value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object? value, Type type, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Ties a radio button to one value of an enum.</summary>
public sealed class IsConverter : IValueConverter
{
    public object Convert(object? value, Type type, object? parameter, CultureInfo culture) => Equals(value, parameter);
    public object? ConvertBack(object? value, Type type, object? parameter, CultureInfo culture) => value is true ? parameter : Binding.DoNothing;
}
