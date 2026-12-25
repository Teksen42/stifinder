using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Stifinder.Preview.Content;
using Stifinder.Preview.Readers;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Views;

/// <summary>All pages under each other. Only the ones on screen are drawn.</summary>
internal sealed partial class PdfView : UserControl
{
    private Panel? _panel;

    public PdfView(PdfPages pages)
    {
        Pages = pages;
        InitializeComponent();
        PageList.ItemsSource = Enumerable.Range(0, pages.Count).ToArray();
        Counter.Visibility = pages.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        ShowNumber(0);
    }

    public PdfPages Pages { get; }

    private void OnScroll(object sender, ScrollChangedEventArgs e)
    {
        _panel ??= FindPanel(PageList);
        if (_panel is null || Pages.Count < 2)
        {
            return;
        }

        // The page that covers the middle of the pane is the one being read.
        var middle = PageList.ActualHeight / 2;
        foreach (var child in _panel.Children.OfType<FrameworkElement>())
        {
            var top = child.TranslatePoint(default, PageList).Y;
            if (child.IsVisible && top <= middle && top + child.ActualHeight > middle && child.DataContext is int page)
            {
                ShowNumber(page);
                return;
            }
        }
    }

    private void OnOpen(object sender, RoutedEventArgs e) => PreviewPane.Of(this)?.RequestOpen();

    private void ShowNumber(int page) => CounterText.Text = Say(
        $"Side {OnScreen.Number(page + 1)} af {OnScreen.Number(Pages.Count)}",
        $"Page {OnScreen.Number(page + 1)} of {OnScreen.Number(Pages.Count)}");

    private static VirtualizingStackPanel? FindPanel(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as VirtualizingStackPanel ?? FindPanel(child)) is { } panel)
            {
                return panel;
            }
        }

        return null;
    }
}
