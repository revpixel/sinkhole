using System.Globalization;
using System.Windows.Data;

namespace Sinkhole.App;

/// <summary>Ties a radio button to one value of an enum.</summary>
public sealed class IsConverter : IValueConverter
{
    public object Convert(object? value, Type type, object? parameter, CultureInfo culture) => Equals(value, parameter);
    public object? ConvertBack(object? value, Type type, object? parameter, CultureInfo culture) => value is true ? parameter : Binding.DoNothing;
}
