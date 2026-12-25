using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Views;

/// <summary>Where the columns are. Shared by all rows of a table.</summary>
/// <param name="IsNumbers">For each column, whether it mostly holds numbers. Those stand to the right.</param>
internal sealed record TableColumns(IReadOnlyList<double> Widths, IReadOnlyList<bool> IsNumbers, bool HasPositions)
{
    public double Total { get; } = Widths.Sum();
}

/// <summary>
/// One row of a table, drawn directly. A text block for each cell would be over a thousand of them on a wide sheet.
/// </summary>
internal sealed class TableRowView : FrameworkElement
{
    public const double Padding = 10;
    private const double RowHeight = 28;

    public static readonly DependencyProperty CellsProperty = DependencyProperty.Register(
        nameof(Cells), typeof(IReadOnlyList<string>), typeof(TableRowView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((TableRowView)d).Describe()));

    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
        nameof(Columns), typeof(TableColumns), typeof(TableRowView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsHeadProperty = DependencyProperty.Register(
        nameof(IsHead), typeof(bool), typeof(TableRowView), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TextBrushProperty = BrushProperty(nameof(TextBrush));
    public static readonly DependencyProperty QuietBrushProperty = BrushProperty(nameof(QuietBrush));
    public static readonly DependencyProperty LineBrushProperty = BrushProperty(nameof(LineBrush));

    public TableRowView()
    {
        SetResourceReference(TextBrushProperty, "TextFillColorPrimaryBrush");
        SetResourceReference(QuietBrushProperty, "TextFillColorSecondaryBrush");
        SetResourceReference(LineBrushProperty, "DividerStrokeColorDefaultBrush");
    }

    public IReadOnlyList<string>? Cells
    {
        get => (IReadOnlyList<string>?)GetValue(CellsProperty);
        set => SetValue(CellsProperty, value);
    }

    public TableColumns? Columns
    {
        get => (TableColumns?)GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    public bool IsHead
    {
        get => (bool)GetValue(IsHeadProperty);
        set => SetValue(IsHeadProperty, value);
    }

    public Brush? TextBrush
    {
        get => (Brush?)GetValue(TextBrushProperty);
        set => SetValue(TextBrushProperty, value);
    }

    public Brush? QuietBrush
    {
        get => (Brush?)GetValue(QuietBrushProperty);
        set => SetValue(QuietBrushProperty, value);
    }

    public Brush? LineBrush
    {
        get => (Brush?)GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    /// <summary>The width the longest of the texts needs, within reason.</summary>
    public static double WidthOf(IEnumerable<string> texts, FontFamily font, double pixelsPerDip)
    {
        var longest = texts.OrderByDescending(text => text.Length).Take(5).Append("");
        var width = longest.Max(text => Format(text.Length > 60 ? text[..60] : text, font, FontWeights.SemiBold, Brushes.Black, pixelsPerDip).WidthIncludingTrailingWhitespace);
        return Math.Clamp(Math.Ceiling(width) + (2 * Padding) + 2, 44, 280);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Columns?.Total ?? 0, RowHeight);

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Cells is not { } cells || Columns is not { } columns || TextBrush is not { } textBrush)
        {
            return;
        }

        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var font = System.Windows.Documents.TextElement.GetFontFamily(this);
        var x = 0.0;
        for (var i = 0; i < columns.Widths.Count; i++)
        {
            var width = columns.Widths[i];
            if (i < cells.Count && cells[i].Length > 0)
            {
                var isPosition = columns.HasPositions && (i == 0 || IsHead);
                var text = Format(cells[i], font, IsHead && !isPosition ? FontWeights.SemiBold : FontWeights.Normal, isPosition ? QuietBrush ?? textBrush : textBrush, pixelsPerDip);
                text.MaxTextWidth = Math.Max(1, width - (2 * Padding));
                text.MaxLineCount = 1;
                text.Trimming = TextTrimming.CharacterEllipsis;
                text.TextAlignment = (IsHead ? columns.IsNumbers[i] : NumberText.IsNumber(cells[i])) ? TextAlignment.Right : TextAlignment.Left;
                drawingContext.DrawText(text, new Point(x + Padding, Math.Round((RowHeight - text.Height) / 2)));
            }

            x += width;
        }

        if (LineBrush is { } line)
        {
            drawingContext.DrawRectangle(line, null, new Rect(0, RowHeight - 1, Math.Max(x, ActualWidth), 1));
        }
    }

    private static FormattedText Format(string text, FontFamily font, FontWeight weight, Brush brush, double pixelsPerDip) => new(
        text,
        CultureInfo.CurrentUICulture,
        FlowDirection.LeftToRight,
        new Typeface(font, FontStyles.Normal, weight, FontStretches.Normal),
        12.5,
        brush,
        pixelsPerDip);

    private static DependencyProperty BrushProperty(string name) => DependencyProperty.Register(
        name, typeof(Brush), typeof(TableRowView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The rows are spoken by the list they are in. The names of the columns stand alone, and nobody else speaks them.</summary>
    protected override AutomationPeer? OnCreateAutomationPeer() => IsHead ? new FrameworkElementAutomationPeer(this) : null;

    /// <summary>Drawn text is invisible to a screen reader, so the row says it out loud.</summary>
    private void Describe() =>
        AutomationProperties.SetName(this, RowNames.Of(Cells));
}
