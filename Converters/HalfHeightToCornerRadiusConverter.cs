using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace MyLauncher.Converters;

/// <summary>Скругляет элемент в «капсулу»: радиус = половина высоты.</summary>
public sealed class HalfHeightToCornerRadiusConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var height = value is double d ? d : 0;
        return new CornerRadius(Math.Max(0, height / 2));
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
