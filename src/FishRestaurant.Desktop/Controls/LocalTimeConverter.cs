using System.Globalization;
using System.Windows.Data;
using FishRestaurant.Desktop.Services;

namespace FishRestaurant.Desktop.Controls;

/// <summary>Shows a stored UTC time (BR-TIME-01) in local time as yyyy-MM-dd HH:mm.</summary>
public sealed class LocalTimeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Formats.LocalDateTime(value as DateTime?);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
