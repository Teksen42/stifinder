using System.Text;
using System.Text.RegularExpressions;

namespace Stifinder.Core.Indexing;

/// <summary>
/// Sender, subject and text of a saved mail. The text has to be decoded and not just read, both to be found and
/// because a personal number can be divided between two lines in the raw file.
/// </summary>
internal static partial class MailText
{
    private const int DeepestPart = 8;

    public static void Read(ReadOnlySpan<byte> mail, TextBuffer into)
    {
        // Latin-1 keeps every byte as one character, so the parts can be turned back into bytes and decoded properly.
        ReadPart(Encoding.Latin1.GetString(mail), into, depth: 0);
    }

    private static void ReadPart(string part, TextBuffer into, int depth)
    {
        into.Check();
        var (headers, body) = Divide(part);
        if (depth == 0 || headers.ContainsKey("subject"))
        {
            foreach (var name in (string[])["subject", "from", "to", "cc", "date"])
            {
                if (headers.TryGetValue(name, out var value))
                {
                    into.Append(DecodeHeader(value));
                    into.Append('\n');
                }
            }
        }

        var type = headers.GetValueOrDefault("content-type", "text/plain");
        if (type.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
        {
            if (depth < DeepestPart && Parameter(type, "boundary") is { Length: > 0 } boundary)
            {
                foreach (var inner in Parts(body, boundary))
                {
                    if (into.IsFull)
                    {
                        return;
                    }

                    ReadPart(inner, into, depth + 1);
                }
            }

            return;
        }

        if (type.StartsWith("message/rfc822", StringComparison.OrdinalIgnoreCase))
        {
            if (depth < DeepestPart)
            {
                ReadPart(body, into, depth + 1);
            }

            return;
        }

        var isAttachment = headers.GetValueOrDefault("content-disposition", "").StartsWith("attachment", StringComparison.OrdinalIgnoreCase);
        if (isAttachment || !type.StartsWith("text/", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var bytes = headers.GetValueOrDefault("content-transfer-encoding", "").Trim().ToLowerInvariant() switch
        {
            "base64" => FromBase64(body),
            "quoted-printable" => FromQuotedPrintable(body, underscoreIsSpace: false),
            _ => Encoding.Latin1.GetBytes(body),
        };
        var text = Decode(bytes, Parameter(type, "charset"));
        if (type.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
        {
            HtmlText.Read(text, into);
        }
        else
        {
            into.Append(text);
        }

        into.Append('\n');
    }

    private static (Dictionary<string, string> Headers, string Body) Divide(string part)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? name = null;
        var position = 0;
        while (position < part.Length)
        {
            var end = part.IndexOf('\n', position);
            var line = (end < 0 ? part[position..] : part[position..end]).TrimEnd('\r');
            position = end < 0 ? part.Length : end + 1;
            if (line.Length == 0)
            {
                break;
            }

            if (line[0] is ' ' or '\t')
            {
                if (name is not null && headers[name].Length < 20_000)
                {
                    headers[name] += " " + line.Trim();
                }

                continue;
            }

            var colon = line.IndexOf(':', StringComparison.Ordinal);
            name = colon > 0 ? line[..colon].Trim() : null;
            if (name is not null)
            {
                headers[name] = line[(colon + 1)..].Trim();
            }
        }

        return (headers, part[position..]);
    }

    private static IEnumerable<string> Parts(string body, string boundary)
    {
        var mark = "--" + boundary;
        var start = -1;
        var position = body.StartsWith(mark, StringComparison.Ordinal) ? 0 : Next(0);
        while (position >= 0)
        {
            if (start >= 0)
            {
                yield return body[start..position];
            }

            if (string.CompareOrdinal(body, position + mark.Length, "--", 0, 2) == 0)
            {
                yield break;
            }

            var line = body.IndexOf('\n', position);
            if (line < 0)
            {
                yield break;
            }

            start = line + 1;
            position = Next(line);
        }

        if (start >= 0)
        {
            yield return body[start..];
        }

        int Next(int from)
        {
            var found = body.IndexOf("\n" + mark, from, StringComparison.Ordinal);
            return found < 0 ? -1 : found + 1;
        }
    }

    private static string? Parameter(string header, string name)
    {
        var start = header.IndexOf(name + "=", StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            return null;
        }

        start += name.Length + 1;
        if (start < header.Length && header[start] == '"')
        {
            var end = header.IndexOf('"', start + 1);
            return end < 0 ? header[(start + 1)..] : header[(start + 1)..end];
        }

        var stop = header.AsSpan(start).IndexOfAny(';', ' ', '\t');
        return stop < 0 ? header[start..] : header.Substring(start, stop);
    }

    private static string DecodeHeader(string value)
    {
        value = BetweenEncodedWords().Replace(value, "");
        return EncodedWord().Replace(value, match =>
        {
            var content = match.Groups["text"].Value;
            var bytes = match.Groups["how"].Value is "b" or "B" ? FromBase64(content) : FromQuotedPrintable(content, underscoreIsSpace: true);
            return Decode(bytes, match.Groups["charset"].Value);
        });
    }

    private static string Decode(byte[] bytes, string? charset)
    {
        if (charset is not null)
        {
            try
            {
                var encoding = CodePagesEncodingProvider.Instance.GetEncoding(charset) ?? Encoding.GetEncoding(charset);
                return encoding.GetString(bytes);
            }
            catch (ArgumentException)
            {
                // An encoding nobody knows. Guess instead.
            }
        }

        return TextDecoder.Decode(bytes) ?? "";
    }

    private static byte[] FromBase64(string text)
    {
        var clean = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (char.IsAsciiLetterOrDigit(c) || c is '+' or '/')
            {
                clean.Append(c);
            }
        }

        clean.Length -= clean.Length % 4 == 1 ? 1 : 0;
        clean.Append('=', (4 - (clean.Length % 4)) % 4);
        return Convert.FromBase64String(clean.ToString());
    }

    private static byte[] FromQuotedPrintable(string text, bool underscoreIsSpace)
    {
        var bytes = new List<byte>(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '=')
            {
                if (i + 2 < text.Length && byte.TryParse(text.AsSpan(i + 1, 2), System.Globalization.NumberStyles.AllowHexSpecifier, null, out var value))
                {
                    bytes.Add(value);
                    i += 2;
                }
                else
                {
                    // A line divided by the mail program.
                    var next = i + 1;
                    while (next < text.Length && text[next] is ' ' or '\t' or '\r')
                    {
                        next++;
                    }

                    i = next < text.Length && text[next] == '\n' ? next : i;
                }
            }
            else
            {
                bytes.Add(c == '_' && underscoreIsSpace ? (byte)' ' : (byte)c);
            }
        }

        return [.. bytes];
    }

    [GeneratedRegex(@"=\?(?<charset>[^?\s]{1,40})\?(?<how>[bBqQ])\?(?<text>[^?\s]*)\?=", RegexOptions.ExplicitCapture)]
    private static partial Regex EncodedWord();

    [GeneratedRegex(@"(?<=\?=)\s+(?==\?)")]
    private static partial Regex BetweenEncodedWords();
}
