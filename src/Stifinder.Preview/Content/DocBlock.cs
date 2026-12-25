namespace Stifinder.Preview.Content;

[Flags]
internal enum SpanStyle
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Code = 4,
    Strike = 8,
}

/// <summary>A piece of text with one look. <see cref="Link"/> is only ever a web address.</summary>
internal sealed record DocSpan(string Text, SpanStyle Style = SpanStyle.None, string? Link = null);

internal enum BlockKind
{
    Paragraph,
    Heading,
    ListItem,
    Quote,
    Code,
    Rule,
    TableRow,

    /// <summary>A small label over the next part, such as "Slide 3".</summary>
    Label,
}

/// <summary>One part of a document, drawn on its own so a long document only draws what is on screen.</summary>
/// <param name="Marker">The bullet or number of a list item, or the language of a code block.</param>
internal sealed record DocBlock(BlockKind Kind, IReadOnlyList<DocSpan> Spans, int Level = 0, string? Marker = null)
{
    public IReadOnlyList<IReadOnlyList<DocSpan>>? Cells { get; init; }

    public bool IsTableHead { get; init; }

    public bool IsEmpty => Kind is not (BlockKind.Rule or BlockKind.TableRow) && Spans.All(span => string.IsNullOrWhiteSpace(span.Text));
}
