using System.Globalization;
using System.IO;
using System.Xml;
using Stifinder.Preview.Content;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Readers;

/// <summary>Headings, text, lists and tables from a .docx, in the order they stand. Layout and pictures are left out.</summary>
internal sealed class WordReader
{
    private const int MostLetters = 200_000;
    private const int MostBlocks = 5000;
    private const int DeepestParagraph = 50;

    private readonly OfficePackage _package;
    private readonly List<DocBlock> _blocks = [];
    private readonly Stack<Paragraph> _paragraphs = [];
    private readonly Dictionary<string, Style> _styles = new(StringComparer.Ordinal);
    private readonly Dictionary<(string List, int Level), string> _numberFormats = [];
    private readonly Dictionary<(string List, int Level), int> _counters = [];
    private readonly string _main;
    private readonly Dictionary<string, Relation> _relations;

    private int _tableDepth;
    private List<IReadOnlyList<DocSpan>>? _row;
    private List<DocSpan>? _cell;
    private int _letters;

    private WordReader(OfficePackage package)
    {
        _package = package;
        _main = package.MainPart();
        _relations = package.Relations(_main);
    }

    private bool IsFull => _letters > MostLetters || _blocks.Count >= MostBlocks;

    public static OfficeText Read(Stream stream, CancellationToken cancellationToken) =>
        OfficePackage.Read(stream, package => new WordReader(package).Read(), cancellationToken);

    private OfficeText Read()
    {
        Optional(ReadStyles);
        Optional(ReadNumbering);
        var isCut = false;
        using var reader = _package.OpenPart(_main) ?? throw new InvalidDataException(Say("Dokumentet mangler sit indhold.", "The document has no contents."));
        try
        {
            ReadBody(reader);
            isCut = IsFull;
        }
        catch (Exception e) when (e is LimitReachedException or XmlException or InvalidDataException && _blocks.Count > 0)
        {
            // What came before the broken place can still be read.
            isCut = true;
        }

        return new OfficeText(_blocks, _package.SavedPageCount(), isCut);
    }

    private static void Optional(Action read)
    {
        try
        {
            read();
        }
        catch (Exception e) when (e is XmlException or InvalidDataException or LimitReachedException)
        {
            // Without styles and numbering the text is plainer, and still there.
        }
    }

    private void ReadBody(XmlReader reader)
    {
        _package.Next(reader);
        while (!reader.EOF && !IsFull)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName is "Fallback" or "del" or "moveFrom" or "instrText" or "sectPr" or "pict")
            {
                // Fallback repeats the text box before it; the others are not part of the text.
                reader.Skip();
                continue;
            }

            if (reader.NodeType == XmlNodeType.Element)
            {
                var isEmpty = reader.IsEmptyElement;
                var name = reader.LocalName;
                if (name == "t")
                {
                    // Reads past the end tag by itself.
                    Append(reader.ReadElementContentAsString());
                    continue;
                }

                Start(reader, name);
                if (isEmpty)
                {
                    End(name);
                }
            }
            else if (reader.NodeType == XmlNodeType.EndElement)
            {
                End(reader.LocalName);
            }

            _package.Next(reader);
        }

        while (_paragraphs.Count > 0)
        {
            EndParagraph();
        }
    }

    private void Start(XmlReader reader, string name)
    {
        var paragraph = _paragraphs.Count > 0 ? _paragraphs.Peek() : null;
        switch (name)
        {
            case "p":
                _paragraphs.Push(new Paragraph());
                if (_paragraphs.Count > DeepestParagraph)
                {
                    throw new InvalidDataException(Say("Dokumentet er ødelagt.", "The document is damaged."));
                }

                break;
            case "tbl":
                _tableDepth++;
                break;
            case "tr" when _tableDepth == 1:
                _row = [];
                break;
            case "tc" when _tableDepth == 1:
                _cell = [];
                break;
            case "tab" when paragraph is { InRun: true }:
                Append("\t");
                break;
            case "cr":
            case "br" when Value(reader, "type") is not ("page" or "column"):
                Append("\n");
                break;
            case "noBreakHyphen":
                Append("-");
                break;
            case "r" when paragraph is not null:
                paragraph.InRun = true;
                paragraph.Run = SpanStyle.None;
                break;
            case "b" when paragraph is { InRun: true } && IsOn(reader):
                paragraph.Run |= SpanStyle.Bold;
                break;
            case "i" when paragraph is { InRun: true } && IsOn(reader):
                paragraph.Run |= SpanStyle.Italic;
                break;
            case "strike" when paragraph is { InRun: true } && IsOn(reader):
                paragraph.Run |= SpanStyle.Strike;
                break;
            case "hyperlink" when paragraph is not null:
                paragraph.Link = Value(reader, "id") is { } id && _relations.TryGetValue(id, out var relation) ? WebAddress.Of(relation.Target) : null;
                break;
            case "pStyle" when paragraph is not null:
                paragraph.Style = Value(reader, "val");
                break;
            case "numId" when paragraph is not null:
                paragraph.List = Value(reader, "val");
                break;
            case "ilvl" when paragraph is not null:
                paragraph.Level = Number(Value(reader, "val"));
                break;
        }
    }

    private void End(string name)
    {
        switch (name)
        {
            case "p" when _paragraphs.Count > 0:
                EndParagraph();
                break;
            case "r" when _paragraphs.Count > 0:
                _paragraphs.Peek().InRun = false;
                break;
            case "hyperlink" when _paragraphs.Count > 0:
                _paragraphs.Peek().Link = null;
                break;
            case "tc" when _tableDepth == 1 && _cell is not null:
                _row?.Add(_cell);
                _cell = null;
                break;
            case "tr" when _tableDepth == 1 && _row is not null:
                if (_row.Any(cell => cell.Any(span => !string.IsNullOrWhiteSpace(span.Text))))
                {
                    _blocks.Add(new DocBlock(BlockKind.TableRow, []) { Cells = [.. _row.Take(12)] });
                }

                _row = null;
                break;
            case "tbl" when _tableDepth > 0:
                _tableDepth--;
                break;
        }
    }

    private void Append(string text)
    {
        if (_paragraphs.Count > 0 && text.Length > 0)
        {
            var paragraph = _paragraphs.Peek();
            text = text.Length > MostLetters ? text[..MostLetters] : text;
            _letters += text.Length;
            paragraph.Spans.Add(new DocSpan(text, paragraph.Run, paragraph.Link));
        }
    }

    private void EndParagraph()
    {
        var paragraph = _paragraphs.Pop();
        if (_cell is not null)
        {
            if (paragraph.Spans.Count > 0)
            {
                if (_cell.Count > 0)
                {
                    _cell.Add(new DocSpan("\n"));
                }

                _cell.AddRange(paragraph.Spans);
            }

            return;
        }

        var style = _styles.GetValueOrDefault(paragraph.Style ?? "") ?? Style.FromId(paragraph.Style);
        var list = paragraph.List ?? style.List;
        var block = style.Heading > 0 ? new DocBlock(BlockKind.Heading, paragraph.Spans, style.Heading)
            : list is not (null or "0") ? new DocBlock(BlockKind.ListItem, paragraph.Spans, Math.Clamp(paragraph.Level, 0, 6), null)
            : new DocBlock(BlockKind.Paragraph, paragraph.Spans);
        if (!block.IsEmpty)
        {
            _blocks.Add(block.Kind == BlockKind.ListItem ? block with { Marker = Marker(list!, block.Level) } : block);
        }
    }

    private string Marker(string list, int level)
    {
        var format = _numberFormats.GetValueOrDefault((list, level), "bullet");
        if (format is "bullet" or "none")
        {
            return "•";
        }

        var count = _counters[(list, level)] = _counters.GetValueOrDefault((list, level)) + 1;
        for (var deeper = level + 1; deeper <= 8; deeper++)
        {
            _counters.Remove((list, deeper));
        }

        return format switch
        {
            "lowerLetter" => ColumnNames.Of(count - 1).ToLowerInvariant() + ".",
            "upperLetter" => ColumnNames.Of(count - 1) + ".",
            _ => count.ToString(CultureInfo.InvariantCulture) + ".",
        };
    }

    private void ReadStyles()
    {
        using var reader = _package.OpenPart(PartOf("/styles", "word/styles.xml"));
        string? id = null;
        while (reader is not null && _package.Next(reader))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (reader.LocalName == "style")
            {
                id = Value(reader, "styleId");
                if (id is not null && _styles.Count < 5000)
                {
                    _styles[id] = Style.FromId(id);
                }
            }
            else if (id is not null && _styles.TryGetValue(id, out var style))
            {
                if (reader.LocalName == "name")
                {
                    // The name of a built-in style is English in every language, and the id is not.
                    _styles[id] = Style.FromId(Value(reader, "val")) is { Heading: > 0 } known ? known : style;
                }
                else if (reader.LocalName == "numId")
                {
                    _styles[id] = style with { List = Value(reader, "val") };
                }
            }
        }
    }

    private void ReadNumbering()
    {
        using var reader = _package.OpenPart(PartOf("/numbering", "word/numbering.xml"));
        var formats = new Dictionary<(string, int), string>();
        string pattern = "", list = "";
        var level = 0;
        while (reader is not null && _package.Next(reader) && formats.Count < 20_000 && _numberFormats.Count < 20_000)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case "abstractNum":
                    pattern = Value(reader, "abstractNumId") ?? "";
                    break;
                case "lvl":
                    level = Number(Value(reader, "ilvl"));
                    break;
                case "numFmt":
                    formats[(pattern, level)] = Value(reader, "val") ?? "";
                    break;
                case "num":
                    list = Value(reader, "numId") ?? "";
                    break;
                case "abstractNumId":
                    for (var i = 0; i <= 8; i++)
                    {
                        if (formats.TryGetValue((Value(reader, "val") ?? "", i), out var format))
                        {
                            _numberFormats[(list, i)] = format;
                        }
                    }

                    break;
            }
        }
    }

    private string PartOf(string type, string usual) =>
        _relations.Values.FirstOrDefault(relation => relation.Type.EndsWith(type, StringComparison.Ordinal))?.Target ?? usual;

    /// <summary>An attribute by its short name: the prefix and address differ between the two versions of the format.</summary>
    private static string? Value(XmlReader reader, string name)
    {
        string? value = null;
        while (reader.MoveToNextAttribute())
        {
            if (reader.LocalName == name)
            {
                value = reader.Value;
                break;
            }
        }

        reader.MoveToElement();
        return value;
    }

    private static bool IsOn(XmlReader reader) => Value(reader, "val") is not ("0" or "false" or "off" or "none");

    private static int Number(string? text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;

    private sealed class Paragraph
    {
        public List<DocSpan> Spans { get; } = [];

        public string? Style { get; set; }

        public string? List { get; set; }

        public int Level { get; set; }

        public string? Link { get; set; }

        public SpanStyle Run { get; set; }

        public bool InRun { get; set; }
    }

    private sealed record Style(int Heading, string? List)
    {
        private static readonly Style Plain = new(0, null);

        public static Style FromId(string? id)
        {
            var name = (id ?? "").Replace(" ", "", StringComparison.Ordinal).ToLowerInvariant();
            if (name is "title" or "titel")
            {
                return new Style(1, null);
            }

            var isHeading = name.StartsWith("heading", StringComparison.Ordinal) || name.StartsWith("overskrift", StringComparison.Ordinal);
            return isHeading && char.IsBetween(name[^1], '1', '9') ? new Style(Math.Min(name[^1] - '0', 6), null) : Plain;
        }
    }
}
