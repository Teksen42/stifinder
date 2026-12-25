using System.Buffers;
using System.Text;
using Stifinder.Preview.Content;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Readers;

/// <summary>
/// The everyday part of Markdown. HTML is never run or drawn: tags are left out and their text is shown.
/// Pictures are named, not fetched.
/// </summary>
internal static class MarkdownReader
{
    /// <summary>How far to look for the end of **bold** or a link, so hostile text cannot make it slow.</summary>
    private const int Reach = 400;
    private const int LongestParagraph = 8000;
    private static readonly SearchValues<char> AddressEnds = SearchValues.Create(" \t)>]\"");

    public static IReadOnlyList<DocBlock> Read(string text)
    {
        var lines = WithoutComments(text).ReplaceLineEndings("\n").Split('\n');
        var blocks = new List<DocBlock>();
        var paragraph = new StringBuilder();
        var paragraphKind = BlockKind.Paragraph;
        var at = FrontMatter(lines, blocks);
        while (at < lines.Length)
        {
            var line = lines[at];
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                EndParagraph();
                at++;
            }
            else if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                EndParagraph();
                at = CodeBlock(lines, at, trimmed[..3], blocks);
            }
            else if (HeadingLevel(trimmed) is > 0 and var level)
            {
                EndParagraph();
                blocks.Add(new DocBlock(BlockKind.Heading, Spans(trimmed[level..].Trim().TrimEnd('#').TrimEnd()), level));
                at++;
            }
            else if (paragraph.Length > 0 && paragraphKind == BlockKind.Paragraph && IsUnderline(trimmed))
            {
                var heading = Spans(paragraph.ToString());
                paragraph.Clear();
                blocks.Add(new DocBlock(BlockKind.Heading, heading, trimmed[0] == '=' ? 1 : 2));
                at++;
            }
            else if (IsRule(trimmed))
            {
                EndParagraph();
                blocks.Add(new DocBlock(BlockKind.Rule, []));
                at++;
            }
            else if (at + 1 < lines.Length && trimmed.Contains('|', StringComparison.Ordinal) && IsTableDivider(lines[at + 1]))
            {
                EndParagraph();
                at = Table(lines, at, blocks);
            }
            else if (ListMarker(line, out var indent, out var marker, out var body))
            {
                EndParagraph();
                blocks.Add(new DocBlock(BlockKind.ListItem, Spans(body), Math.Min(indent / 2, 6), marker));
                at++;
            }
            else
            {
                var kind = trimmed[0] == '>' ? BlockKind.Quote : BlockKind.Paragraph;
                if (kind != paragraphKind || paragraph.Length > LongestParagraph)
                {
                    EndParagraph();
                    paragraphKind = kind;
                }

                var words = kind == BlockKind.Quote ? trimmed.TrimStart('>', ' ') : trimmed;
                paragraph.Append(paragraph.Length > 0 && words.Length > 0 ? " " : "").Append(words);
                at++;
            }
        }

        EndParagraph();
        return blocks;

        void EndParagraph()
        {
            if (paragraph.Length > 0)
            {
                var block = new DocBlock(paragraphKind, Spans(paragraph.ToString()));
                if (!block.IsEmpty)
                {
                    blocks.Add(block);
                }

                paragraph.Clear();
            }

            paragraphKind = BlockKind.Paragraph;
        }
    }

    private static string WithoutComments(string text)
    {
        var start = text.IndexOf("<!--", StringComparison.Ordinal);
        if (start < 0)
        {
            return text;
        }

        var kept = new StringBuilder(text.Length);
        var from = 0;
        while (start >= 0)
        {
            kept.Append(text, from, start - from);
            var end = text.IndexOf("-->", start + 4, StringComparison.Ordinal);
            if (end < 0)
            {
                return kept.ToString();
            }

            from = end + 3;
            start = text.IndexOf("<!--", from, StringComparison.Ordinal);
        }

        return kept.Append(text, from, text.Length - from).ToString();
    }

    private static int FrontMatter(string[] lines, List<DocBlock> blocks)
    {
        if (lines[0].Trim() != "---")
        {
            return 0;
        }

        for (var i = 1; i < Math.Min(lines.Length, 60); i++)
        {
            if (lines[i].Trim() == "---")
            {
                blocks.Add(new DocBlock(BlockKind.Code, [new DocSpan(string.Join('\n', lines[1..i]))], Marker: "yaml"));
                return i + 1;
            }
        }

        return 0;
    }

    private static int CodeBlock(string[] lines, int at, string fence, List<DocBlock> blocks)
    {
        const int mostLines = 200;
        var language = lines[at].Trim().Trim('`', '~').Trim();
        var first = ++at;
        while (at < lines.Length && !lines[at].TrimStart().StartsWith(fence, StringComparison.Ordinal))
        {
            at++;

            // A very long block is drawn in parts, so only what is on screen has to be laid out.
            if (at - first == mostLines)
            {
                Add();
                first = at;
            }
        }

        Add();
        return at + 1;

        void Add()
        {
            if (at > first)
            {
                blocks.Add(new DocBlock(BlockKind.Code, [new DocSpan(string.Join('\n', lines[first..Math.Min(at, lines.Length)]))], Marker: language));
            }
        }
    }

    private static int HeadingLevel(string trimmed)
    {
        var level = 0;
        while (level < trimmed.Length && level < 7 && trimmed[level] == '#')
        {
            level++;
        }

        return level is > 0 and < 7 && level < trimmed.Length && trimmed[level] == ' ' ? level : 0;
    }

    private static bool IsUnderline(string trimmed) =>
        trimmed.Length >= 2 && trimmed[0] is '=' or '-' && trimmed.AsSpan().Trim(trimmed[0]).IsEmpty;

    private static bool IsRule(string trimmed)
    {
        if (trimmed[0] is not ('-' or '*' or '_'))
        {
            return false;
        }

        var marks = 0;
        foreach (var letter in trimmed)
        {
            if (letter == trimmed[0])
            {
                marks++;
            }
            else if (letter != ' ')
            {
                return false;
            }
        }

        return marks >= 3;
    }

    private static bool ListMarker(string line, out int indent, out string marker, out string body)
    {
        indent = 0;
        marker = body = "";
        var at = 0;
        for (; at < line.Length && line[at] is ' ' or '\t'; at++)
        {
            indent += line[at] == '\t' ? 4 : 1;
        }

        var start = at;
        if (at < line.Length && line[at] is '-' or '*' or '+')
        {
            at++;
            marker = "•";
        }
        else
        {
            while (at < line.Length && at - start < 9 && char.IsAsciiDigit(line[at]))
            {
                at++;
            }

            if (at == start || at >= line.Length || line[at] is not ('.' or ')'))
            {
                return false;
            }

            marker = line[start..at] + ".";
            at++;
        }

        if (at >= line.Length || line[at] is not (' ' or '\t'))
        {
            return false;
        }

        body = line[at..].Trim();
        if (body.StartsWith("[ ] ", StringComparison.Ordinal))
        {
            (marker, body) = ("☐", body[4..]);
        }
        else if (body.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase))
        {
            (marker, body) = ("☑", body[4..]);
        }

        return true;
    }

    private static bool IsTableDivider(string line)
    {
        var trimmed = line.AsSpan().Trim();
        return trimmed.Length >= 3 && trimmed.Contains('-') && trimmed.IndexOfAnyExcept("|-: ") < 0;
    }

    private static int Table(string[] lines, int at, List<DocBlock> blocks)
    {
        var head = Cells(lines[at]);
        blocks.Add(new DocBlock(BlockKind.TableRow, []) { Cells = head, IsTableHead = true });
        at += 2;
        while (at < lines.Length && lines[at].Contains('|', StringComparison.Ordinal))
        {
            var cells = Cells(lines[at]);
            IReadOnlyList<DocSpan> empty = [];
            blocks.Add(new DocBlock(BlockKind.TableRow, []) { Cells = [.. cells.Take(head.Count), .. Enumerable.Repeat(empty, Math.Max(0, head.Count - cells.Count))] });
            at++;
        }

        return at;
    }

    private static List<IReadOnlyList<DocSpan>> Cells(string line)
    {
        const int mostCells = 12;
        var cells = new List<IReadOnlyList<DocSpan>>();
        var cell = new StringBuilder();
        var body = line.Trim();
        body = body.StartsWith('|') ? body[1..] : body;
        for (var i = 0; i < body.Length && cells.Count < mostCells; i++)
        {
            if (body[i] == '\\' && i + 1 < body.Length && body[i + 1] == '|')
            {
                cell.Append('|');
                i++;
            }
            else if (body[i] == '|')
            {
                cells.Add(Spans(cell.ToString().Trim()));
                cell.Clear();
            }
            else
            {
                cell.Append(body[i]);
            }
        }

        if (cell.Length > 0 && cells.Count < mostCells)
        {
            cells.Add(Spans(cell.ToString().Trim()));
        }

        return cells;
    }

    private static List<DocSpan> Spans(string text)
    {
        var spans = new List<DocSpan>();
        var plain = new StringBuilder();
        AddSpans(text, SpanStyle.None, null, spans, plain, depth: 0);
        Flush(spans, plain, SpanStyle.None, null);
        return spans;
    }

    private static void Flush(List<DocSpan> spans, StringBuilder plain, SpanStyle style, string? link)
    {
        if (plain.Length > 0)
        {
            spans.Add(new DocSpan(plain.ToString(), style, link));
            plain.Clear();
        }
    }

    private static void AddSpans(string text, SpanStyle style, string? link, List<DocSpan> spans, StringBuilder plain, int depth)
    {
        const string escapable = "\\`*_{}[]()#+-.!|<>~";
        const int deepest = 4;
        var at = 0;
        while (at < text.Length)
        {
            var letter = text[at];
            if (letter == '\\' && at + 1 < text.Length && escapable.Contains(text[at + 1], StringComparison.Ordinal))
            {
                plain.Append(text[at + 1]);
                at += 2;
                continue;
            }

            var end = -1;
            if (depth < deepest)
            {
                end = letter switch
                {
                    '`' => Code(at),
                    '*' or '_' or '~' => Emphasis(at),
                    '[' => Link(at, at),
                    '!' when at + 1 < text.Length && text[at + 1] == '[' => Link(at, at + 1),
                    '<' => Tag(at),
                    'h' when link is null => BareAddress(at),
                    _ => -1,
                };
            }

            if (end > at)
            {
                at = end;
            }
            else
            {
                plain.Append(letter);
                at++;
            }
        }

        return;

        int Find(string mark, int from) => from >= text.Length ? -1 : text.IndexOf(mark, from, Math.Min(Reach, text.Length - from), StringComparison.Ordinal);

        void Inner(string inner, SpanStyle innerStyle, string? innerLink)
        {
            Flush(spans, plain, style, link);
            AddSpans(inner, innerStyle, innerLink, spans, plain, depth + 1);
            Flush(spans, plain, innerStyle, innerLink);
        }

        int Code(int from)
        {
            var mark = text.AsSpan(from).StartsWith("``") ? "``" : "`";
            var close = Find(mark, from + mark.Length);
            if (close <= from + mark.Length)
            {
                return -1;
            }

            Flush(spans, plain, style, link);
            spans.Add(new DocSpan(text[(from + mark.Length)..close].Trim(), style | SpanStyle.Code, link));
            return close + mark.Length;
        }

        int Emphasis(int from)
        {
            var letter = text[from];
            var isDouble = from + 1 < text.Length && text[from + 1] == letter;
            if (letter == '~' && !isDouble)
            {
                return -1;
            }

            var mark = isDouble ? new string(letter, 2) : letter.ToString();
            var inside = from + mark.Length;
            if (inside >= text.Length || char.IsWhiteSpace(text[inside]) || (letter == '_' && from > 0 && char.IsLetterOrDigit(text[from - 1])))
            {
                return -1;
            }

            var close = Find(mark, inside + 1);
            if (close < 0 || char.IsWhiteSpace(text[close - 1]))
            {
                return -1;
            }

            var after = close + mark.Length;
            if (letter == '_' && after < text.Length && char.IsLetterOrDigit(text[after]))
            {
                return -1;
            }

            Inner(text[inside..close], style | (letter == '~' ? SpanStyle.Strike : isDouble ? SpanStyle.Bold : SpanStyle.Italic), link);
            return after;
        }

        int Link(int from, int bracket)
        {
            var close = Find("](", bracket + 1);
            var end = close < 0 ? -1 : Find(")", close + 2);
            if (end < 0)
            {
                return -1;
            }

            var label = text[(bracket + 1)..close];
            var target = text[(close + 2)..end].Trim();
            var titleStart = target.IndexOf(' ', StringComparison.Ordinal);
            target = titleStart > 0 ? target[..titleStart] : target;
            if (from != bracket)
            {
                Inner(label.Length == 0 ? "[billede]" : Say($"[billede: {label}]", $"[picture: {label}]"), style | SpanStyle.Italic, link);
            }
            else
            {
                Inner(label, style, WebAddress.Of(target) ?? link);
            }

            return end + 1;
        }

        int Tag(int from)
        {
            var end = Find(">", from + 1);
            if (end < 0)
            {
                return -1;
            }

            var inner = text[(from + 1)..end];
            if (WebAddress.Of(inner) is { } address)
            {
                Inner(inner, style, address);
                return end + 1;
            }

            var name = inner.TrimStart('/');
            if (name.Length == 0 || !char.IsAsciiLetter(name[0]) || inner.Contains('<', StringComparison.Ordinal))
            {
                return -1;
            }

            if (name.StartsWith("br", StringComparison.OrdinalIgnoreCase))
            {
                plain.Append('\n');
            }

            return end + 1;
        }

        int BareAddress(int from)
        {
            var rest = text.AsSpan(from);
            if (!rest.StartsWith("https://") && !rest.StartsWith("http://"))
            {
                return -1;
            }

            var length = rest[..Math.Min(rest.Length, Reach)].IndexOfAny(AddressEnds);
            var address = rest[..(length < 0 ? Math.Min(rest.Length, Reach) : length)].TrimEnd(".,;:!?*_").ToString();
            if (WebAddress.Of(address) is not { } link2)
            {
                return -1;
            }

            Flush(spans, plain, style, link);
            spans.Add(new DocSpan(address, style, link2));
            return from + address.Length;
        }
    }
}
