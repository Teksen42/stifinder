using System.Windows;
using System.Windows.Controls;

namespace Stifinder.App.Controls;

/// <summary>Cards of equal width in as many columns as there is room for.</summary>
internal sealed class CardGrid : Panel
{
    public double MinCardWidth { get; set; } = 240;

    public double MaxCardWidth { get; set; } = double.PositiveInfinity;

    public double Gap { get; set; } = 12;

    public int MaxColumns { get; set; } = 4;

    /// <summary>True lets the cards keep their own height instead of filling the row.</summary>
    public bool KeepHeights { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var shown = Shown();
        var width = double.IsInfinity(availableSize.Width) ? MinCardWidth * Math.Min(MaxColumns, Math.Max(1, shown.Count)) : availableSize.Width;
        var columns = ColumnsFor(width, shown.Count);
        var card = CardWidth(width, columns);
        foreach (var child in shown)
        {
            child.Measure(new Size(card, double.PositiveInfinity));
        }

        var rows = Rows(shown, columns);
        return new Size(width, rows.Sum() + (Gap * Math.Max(0, rows.Count - 1)));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var shown = Shown();
        var columns = ColumnsFor(finalSize.Width, shown.Count);
        var card = CardWidth(finalSize.Width, columns);
        var rows = Rows(shown, columns);
        double y = 0;
        for (var i = 0; i < shown.Count; i++)
        {
            var (row, column) = Math.DivRem(i, columns);
            if (column == 0 && row > 0)
            {
                y += rows[row - 1] + Gap;
            }

            shown[i].Arrange(new Rect(column * (card + Gap), y, card, KeepHeights ? shown[i].DesiredSize.Height : rows[row]));
        }

        return finalSize;
    }

    private List<UIElement> Shown() => [.. InternalChildren.Cast<UIElement>().Where(child => child.Visibility != Visibility.Collapsed)];

    private int ColumnsFor(double width, int count)
    {
        var room = (int)((width + Gap) / (MinCardWidth + Gap));
        return Math.Clamp(room, 1, Math.Max(1, Math.Min(MaxColumns, count)));
    }

    private double CardWidth(double width, int columns) => Math.Clamp((width - (Gap * (columns - 1))) / columns, 0, MaxCardWidth);

    private static List<double> Rows(List<UIElement> shown, int columns) =>
        [.. shown.Chunk(columns).Select(row => row.Max(child => child.DesiredSize.Height))];
}
