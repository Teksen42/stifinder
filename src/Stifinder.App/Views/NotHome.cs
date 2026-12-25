using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Stifinder.App.Navigation;

namespace Stifinder.App.Views;

/// <summary>The front page lies directly on the map. Everything else is on a pane of glass.</summary>
internal sealed class NotHome : IValueConverter
{
    public static NotHome Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is Page.Home ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
