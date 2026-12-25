using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Stifinder.App.Controls;

/// <summary>
/// Shows something when there is something to show: true, a text, an object or a number above zero. With the
/// parameter "ikke" it is the other way around, and any other parameter is compared with the value.
/// </summary>
internal sealed class ShowWhen : IValueConverter
{
    public static ShowWhen Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var isShown = parameter is null or "ikke"
            ? value switch
            {
                bool flag => flag,
                string text => text.Length > 0,
                int number => number > 0,
                ICollection items => items.Count > 0,
                _ => value is not null,
            }
            : string.Equals(value?.ToString(), parameter.ToString(), StringComparison.Ordinal);
        return isShown != (parameter is "ikke") ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
