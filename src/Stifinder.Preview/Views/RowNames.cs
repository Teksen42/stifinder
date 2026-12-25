using System.Globalization;
using System.Windows.Data;
using Stifinder.Preview.Content;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Views;

/// <summary>
/// What a screen reader calls the rows of a list. Without a name WPF reads the row's own ToString aloud, which is C# and
/// not for people: "CodeLine { Text = ...".
/// </summary>
internal sealed class RowNames : IValueConverter
{
    public static RowNames Instance { get; } = new();

    public static string Of(object? row) => row switch
    {
        Fact fact => $"{fact.Label}: {fact.Value}",
        CodeLine line => Or(line.Text, Say("Tom linje", "Empty line")),
        DocBlock { Kind: BlockKind.Rule } => Say("Skillelinje", "Dividing line"),
        DocBlock { Cells: { } cells } => Of(cells.Select(TextOf)),
        DocBlock block => Or(TextOf(block.Spans), Say("Tom linje", "Empty line")),
        ArchiveRow { Size.Length: > 0 } file => $"{file.FullName}, {file.Size}",
        ArchiveRow folder => folder.FullName,
        TableSheet sheet => sheet.Name,
        IEnumerable<string> cells => Or(string.Join("; ", cells.Where(cell => cell.Length > 0)), Say("Tom række", "Empty row")),
        int page => Say($"Side {OnScreen.Number(page + 1)}", $"Page {OnScreen.Number(page + 1)}"), // the pages of a PDF, counted from 0
        _ => "",
    };

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Of(value);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();

    private static string TextOf(IReadOnlyList<DocSpan> spans) => string.Concat(spans.Select(span => span.Text)).Trim();

    /// <summary>An empty name is no name, and then WPF is back to reading C# aloud.</summary>
    private static string Or(string text, string whenEmpty) => string.IsNullOrWhiteSpace(text) ? whenEmpty : text;
}
