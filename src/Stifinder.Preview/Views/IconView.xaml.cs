using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Stifinder.Preview.Views;

/// <summary>The large icon with a message under it, for everything that has no preview.</summary>
internal sealed partial class IconView : UserControl
{
    public IconView(BitmapSource? icon, string? message)
    {
        InitializeComponent();
        Icon.Source = icon;
        Message.Text = message ?? "";
        Message.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        SizeChanged += (_, e) =>
        {
            // Never larger than Windows drew it, or the small old icons get blurred.
            var side = Math.Min(e.NewSize.Width >= 560 ? 144 : 96, Math.Max(32, e.NewSize.Height - 110));
            Icon.Width = Icon.Height = Math.Min(side, icon?.PixelWidth ?? side);
        };
    }

    public static IconView ForCloud(BitmapSource? icon, string message, bool isFolder)
    {
        var view = new IconView(icon, isFolder ? "Åbn mappen for at se, hvad der er i den." : "Den bliver først hentet, når du åbner den.");
        view.CloudLine.Visibility = Visibility.Visible;
        view.CloudText.Text = message;
        view.OpenButton.Visibility = Visibility.Visible;
        view.OpenButton.Content = isFolder ? "Åbn mappen" : "Hent og åbn";
        view.Message.Margin = new Thickness(0, 6, 0, 0);
        return view;
    }

    private void OnOpen(object sender, RoutedEventArgs e) => PreviewPane.Of(this)?.RequestOpen();
}
