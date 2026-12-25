using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Stifinder.Preview.Content;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Views;

internal sealed partial class TableView : UserControl
{
    private const int MeasuredRows = 200;

    public TableView(TableContent content)
    {
        InitializeComponent();
        Tabs.ItemsSource = content.Sheets;
        Tabs.Visibility = content.Sheets.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

        // Opens on the first sheet with something in it.
        Tabs.SelectedItem = content.Sheets.FirstOrDefault(sheet => sheet.Rows.Count > 0) ?? content.Sheets[0];
        if (Tabs.SelectedItem is TableSheet first)
        {
            Show(first);
        }
    }

    private void OnSheetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Tabs.SelectedItem is TableSheet sheet)
        {
            Show(sheet);
        }
    }

    private void Show(TableSheet sheet)
    {
        if (ReferenceEquals(Rows.ItemsSource, sheet.Rows))
        {
            return;
        }

        IReadOnlyList<string> header = sheet.HasPositions ? ["", .. sheet.Header] : sheet.Header;
        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var measured = sheet.Rows.Take(MeasuredRows).ToList();
        var widths = header.Select((name, column) =>
            TableRowView.WidthOf(measured.Select(row => column < row.Count ? row[column] : "").Append(name), FontFamily, pixelsPerDip));
        var isNumbers = header.Select((_, column) =>
        {
            var filled = measured.Where(row => column < row.Count && row[column].Length > 0).ToList();
            return filled.Count(row => NumberText.IsNumber(row[column])) * 2 > filled.Count;
        });
        Head.Columns = new TableColumns([.. widths], [.. isNumbers], sheet.HasPositions);
        Head.Cells = header;
        Rows.ItemsSource = sheet.Rows;
        var isEmpty = sheet.Rows.Count == 0;
        Empty.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
        HeadScroll.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnScroll(object sender, ScrollChangedEventArgs e) => HeadScroll.ScrollToHorizontalOffset(e.HorizontalOffset);
}
