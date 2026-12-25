using System.Collections.Frozen;
using System.Net;
using System.Text;

namespace Stifinder.Core.Indexing;

/// <summary>The words of a web page, without tags, scripts and styles.</summary>
internal static class HtmlText
{
    private static readonly FrozenSet<string> Blocks =
        "address article aside blockquote br dd div dl dt fieldset figcaption footer form h1 h2 h3 h4 h5 h6 header hr li main nav ol option p pre section table title tr ul"
            .Split(' ').ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> Hidden =
        "script style template svg noscript".Split(' ').ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public static void Read(string html, TextBuffer into)
    {
        var text = new StringBuilder(Math.Min(html.Length, 1 << 20));
        var i = 0;
        while (i < html.Length)
        {
            var tag = html.IndexOf('<', i);
            if (tag < 0)
            {
                text.Append(html, i, html.Length - i);
                break;
            }

            text.Append(html, i, tag - i);
            i = SkipTag(html, tag, text, into);
        }

        into.Append(WebUtility.HtmlDecode(text.ToString()));
    }

    private static int SkipTag(string html, int start, StringBuilder text, TextBuffer into)
    {
        into.Check();
        if (string.CompareOrdinal(html, start, "<!--", 0, 4) == 0)
        {
            var end = html.IndexOf("-->", start + 4, StringComparison.Ordinal);
            return end < 0 ? html.Length : end + 3;
        }

        var nameStart = start + 1;
        var closing = nameStart < html.Length && html[nameStart] == '/';
        nameStart += closing ? 1 : 0;
        var nameEnd = nameStart;
        while (nameEnd < html.Length && char.IsAsciiLetterOrDigit(html[nameEnd]))
        {
            nameEnd++;
        }

        if (nameEnd == nameStart && !(nameStart < html.Length && html[nameStart] is '!' or '?'))
        {
            text.Append('<'); // "a < b" and not a tag
            return start + 1;
        }

        var name = html[nameStart..nameEnd];
        var after = EndOfTag(html, nameEnd);
        if (Blocks.Contains(name))
        {
            // A paragraph that opens a cell does not begin a new line. See below.
            var opensCell = !closing && text.Length > 0 && text[^1] == '\t' && !name.Equals("tr", StringComparison.OrdinalIgnoreCase);
            if (text.Length > 0 && text[^1] != '\n' && !opensCell)
            {
                text.Append('\n');
            }
        }
        else if (name.Equals("td", StringComparison.OrdinalIgnoreCase) || name.Equals("th", StringComparison.OrdinalIgnoreCase))
        {
            // Cells stay on one line, also when they hold paragraphs. A new row begins with a line of its own.
            if (closing && text.Length > 0 && text[^1] == '\n')
            {
                text.Length--;
            }

            text.Append('\t');
        }
        else if (!closing && Hidden.Contains(name) && html[after - 2] != '/')
        {
            var end = html.IndexOf("</" + name, after, StringComparison.OrdinalIgnoreCase);
            return end < 0 ? html.Length : EndOfTag(html, end + 2);
        }

        return after;
    }

    /// <summary>The place after the &gt; that ends a tag. One inside quotes does not.</summary>
    private static int EndOfTag(string html, int from)
    {
        const int LongestTag = 100_000;
        var quote = '\0';
        var limit = Math.Min(html.Length, from + LongestTag);
        for (var i = from; i < limit; i++)
        {
            var c = html[i];
            if (quote != '\0')
            {
                quote = c == quote ? '\0' : quote;
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '>')
            {
                return i + 1;
            }
        }

        // A quote that is never closed. Take the first > instead of losing the rest of the page.
        var first = html.IndexOf('>', from);
        return first < 0 ? html.Length : first + 1;
    }
}
