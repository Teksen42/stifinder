using System.Globalization;
using System.Text;
using Stifinder.Preview.Content;

namespace Stifinder.Preview.Readers;

/// <summary>
/// Holds text to what the window can lay out at once. The text of a file is laid out by the window itself, on the one
/// thread it has, and there are texts it never gets done with: a single letter with 100,000 accents took over a minute.
/// </summary>
internal static class ForScreen
{
    /// <summary>On one letter. Written languages use up to four or five.</summary>
    private const int MostMarks = 12;

    private const int MostLetters = 4000;
    private const int MostLooks = 100;
    private const int MostInCell = 2000;
    private const int StartOfName = 280;
    private const int EndOfName = 20;

    /// <summary>The same text, except that accents piled on one letter come to an end.</summary>
    public static string Text(string text)
    {
        var marks = 0;
        return Thinned(text, ref marks);
    }

    /// <summary>The name of something inside a file. On disk Windows has a limit, and in a zip file it is 65,535 bytes.</summary>
    public static string Name(string name)
    {
        name = Text(name);
        return name.Length <= StartOfName + EndOfName ? name : string.Concat(name.AsSpan(0, Whole(name, StartOfName)), "…", name.AsSpan(Whole(name, name.Length - EndOfName)));
    }

    /// <summary>Long paragraphs in several parts, so only the ones on screen have to be laid out.</summary>
    public static IReadOnlyList<DocBlock> Blocks(IReadOnlyList<DocBlock> blocks)
    {
        var shown = new List<DocBlock>(blocks.Count);
        foreach (var block in blocks)
        {
            if (block.Cells is { } cells)
            {
                shown.Add(block with { Cells = [.. cells.Select(Shortened)] });
                continue;
            }

            var parts = Parts(block.Spans, MostLetters);
            shown.Add(parts.Count > 0 ? block with { Spans = parts[0] } : block);
            if (parts.Count > 1)
            {
                // The number or bullet of a list item stands at the first part only.
                shown.AddRange(parts.Skip(1).Select(part => block with { Spans = part, Marker = block.Kind == BlockKind.ListItem ? "" : block.Marker }));
            }
        }

        return shown;
    }

    private static IReadOnlyList<DocSpan> Shortened(IReadOnlyList<DocSpan> cell)
    {
        var parts = Parts(cell, MostInCell);
        return parts.Count switch
        {
            0 => cell,
            1 => parts[0],
            _ => [.. parts[0], new DocSpan("…")],
        };
    }

    private static List<IReadOnlyList<DocSpan>> Parts(IReadOnlyList<DocSpan> spans, int mostLetters)
    {
        var parts = new List<IReadOnlyList<DocSpan>>();
        var part = new List<DocSpan>();
        var same = new StringBuilder(); // the texts next to each other with the look of the one before them
        var look = new DocSpan("");
        var (room, marks) = (mostLetters, 0);
        foreach (var span in spans)
        {
            var text = Thinned(span.Text, ref marks);
            while (text.Length > 0)
            {
                var length = text.Length <= room ? text.Length : BetweenWords(text, room);
                Add(span, text.AsSpan(0, length));
                room -= length;
                text = text[length..];
                if (text.Length > 0)
                {
                    EndPart();
                }
            }
        }

        EndPart();
        return parts;

        void Add(DocSpan span, ReadOnlySpan<char> text)
        {
            // Every change of look costs about as much as a line of text. Past the limit the words still come, but plain.
            var (style, link) = part.Count < MostLooks ? (span.Style, span.Link) : (SpanStyle.None, null);
            if (text.Length > 0 && (style != look.Style || link != look.Link))
            {
                EndLook();
                look = new DocSpan("", style, link);
            }

            same.Append(text);
        }

        void EndLook()
        {
            if (same.Length > 0)
            {
                part.Add(look with { Text = same.ToString() });
                same.Clear();
            }
        }

        void EndPart()
        {
            EndLook();
            if (part.Count > 0)
            {
                parts.Add(part);
            }

            (part, room) = ([], mostLetters);
        }
    }

    /// <summary>Where to cut a text that is longer than the room for it. After a space or a line break if one is near.</summary>
    private static int BetweenWords(string text, int room)
    {
        const int near = 200;
        var space = room > 0 ? text.LastIndexOfAny([' ', '\n'], room - 1, Math.Min(room, near)) : -1;
        return space >= 0 ? space + 1 : Whole(text, room);
    }

    /// <summary>The place before it when a cut would go through a letter that is stored in two halves.</summary>
    private static int Whole(string text, int at) => at > 0 && at < text.Length && char.IsLowSurrogate(text[at]) ? at - 1 : at;

    private static string Thinned(string text, ref int marks)
    {
        StringBuilder? thinned = null;
        for (var i = 0; i < text.Length; i++)
        {
            // Nearly every letter in the world's files is one of these, and asking about the rest takes longer.
            marks = text[i] < '\u0300' || !IsMark(text[i]) ? 0 : marks + 1;
            if (marks > MostMarks)
            {
                thinned ??= new StringBuilder(text, 0, i, text.Length);
            }
            else
            {
                thinned?.Append(text[i]);
            }
        }

        return thinned?.ToString() ?? text;
    }

    private static bool IsMark(char letter) => char.GetUnicodeCategory(letter)
        is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.Format;
}
