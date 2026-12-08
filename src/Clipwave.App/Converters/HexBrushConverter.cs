using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace Clipwave.App.Converters;

/// <summary>Hex colour string (#RRGGBB / #AARRGGBB) to a frozen brush; transparent when invalid.</summary>
public sealed class HexBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        try
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value as string ?? ""));
            brush.Freeze();
            return brush;
        }
        catch
        {
            return Brushes.Transparent;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
