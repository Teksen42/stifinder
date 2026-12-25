using Stifinder.Preview.Content;

namespace Stifinder.Preview.Readers;

/// <summary>Cuts text into lines and finds the words to colour. One pass, so any text takes time in step with its length.</summary>
internal static class CodeLines
{
    /// <summary>A longer line is shown as several, because one line of 200 KB takes seconds to lay out.</summary>
    private const int LongestPiece = 2000;

    public static IReadOnlyList<CodeLine> From(string text, Language language)
    {
        var lines = new List<CodeLine>();
        var scanner = new Scanner(language);
        var number = 0;
        var start = 0;
        while (start <= text.Length)
        {
            var end = text.AsSpan(start).IndexOfAny('\r', '\n');
            end = end < 0 ? text.Length : start + end;
            number++;
            for (var piece = start; piece == start || piece < end; piece += LongestPiece)
            {
                var line = text[piece..Math.Min(end, piece + LongestPiece)];
                lines.Add(new CodeLine(line, scanner.Scan(line), piece == start ? number : 0));
            }

            if (end >= text.Length)
            {
                break;
            }

            start = end + (text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1);
        }

        // A line break at the very end of a file is not one more line to look at.
        if (lines.Count > 1 && lines[^1].Text.Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    private sealed class Scanner(Language language)
    {
        /// <summary>The comment or string the line before ended inside.</summary>
        private Enclosure? _open;
        private bool _insideTag;

        public Token[] Scan(string line)
        {
            if (language == Language.Plain)
            {
                return [];
            }

            var tokens = new List<Token>();
            var at = 0;
            if (_open is not null)
            {
                at = Close(line, 0, _open, 0, tokens);
            }

            if (language.Shape == LanguageShape.Settings && at == 0)
            {
                at = SettingName(line, tokens);
            }

            while (at < line.Length)
            {
                at = Next(line, at, tokens);
            }

            return [.. tokens];
        }

        private int Next(string line, int at, List<Token> tokens)
        {
            var isMarkup = language.Shape == LanguageShape.Markup;
            foreach (var comment in language.LineComments)
            {
                if (StartsWith(line, at, comment) && MayStartComment(line, at, comment))
                {
                    tokens.Add(new Token(at, line.Length - at, TokenKind.Comment));
                    return line.Length;
                }
            }

            foreach (var enclosure in language.Enclosures)
            {
                // Between tags a quote is only a quote.
                if ((!isMarkup || _insideTag || enclosure.IsComment) && StartsWith(line, at, enclosure.Open))
                {
                    return Close(line, at, enclosure, enclosure.Open.Length, tokens);
                }
            }

            if (isMarkup)
            {
                return NextInMarkup(line, at, tokens);
            }

            var letter = line[at];
            var startsNumber = char.IsAsciiDigit(letter)
                || (letter == '-' && language.Shape == LanguageShape.Json && at + 1 < line.Length && char.IsAsciiDigit(line[at + 1]));
            if (startsNumber)
            {
                var end = at + 1;
                while (end < line.Length && (char.IsAsciiLetterOrDigit(line[end]) || line[end] is '.' or '_' || (line[end] is '+' or '-' && line[end - 1] is 'e' or 'E')))
                {
                    end++;
                }

                tokens.Add(new Token(at, end - at, TokenKind.Number));
                return end;
            }

            if (!IsWordLetter(letter))
            {
                return at + 1;
            }

            var wordEnd = WordEnd(line, at);
            if (language.Keywords.Contains(line[at..wordEnd]))
            {
                tokens.Add(new Token(at, wordEnd - at, TokenKind.Keyword));
            }

            return wordEnd;
        }

        private int NextInMarkup(string line, int at, List<Token> tokens)
        {
            if (!_insideTag)
            {
                var tag = line.IndexOf('<', at);
                if (tag < 0)
                {
                    return line.Length;
                }

                if (tag > at)
                {
                    return tag;
                }

                var name = at + 1;
                if (name < line.Length && line[name] is '/' or '?' or '!')
                {
                    name++;
                }

                if (name >= line.Length || !char.IsLetter(line[name]))
                {
                    return at + 1;
                }

                var end = TagNameEnd(line, name);
                tokens.Add(new Token(at, end - at, TokenKind.Keyword));
                _insideTag = true;
                return end;
            }

            if (line[at] == '>' || (line[at] is '/' or '?' && at + 1 < line.Length && line[at + 1] == '>'))
            {
                var length = line[at] == '>' ? 1 : 2;
                tokens.Add(new Token(at, length, TokenKind.Keyword));
                _insideTag = false;
                return at + length;
            }

            if (!IsWordLetter(line[at]))
            {
                return at + 1;
            }

            var attributeEnd = TagNameEnd(line, at);
            tokens.Add(new Token(at, attributeEnd - at, TokenKind.Name));
            return attributeEnd;
        }

        /// <summary>"[section]" and the name before the first ":" or "=".</summary>
        private static int SettingName(string line, List<Token> tokens)
        {
            var start = 0;
            while (start < line.Length && (char.IsWhiteSpace(line[start]) || (line[start] == '-' && start + 1 < line.Length && line[start + 1] == ' ')))
            {
                start++;
            }

            if (start < line.Length && line[start] == '[' && line.TrimEnd().EndsWith(']'))
            {
                var length = line.TrimEnd().Length - start;
                tokens.Add(new Token(start, length, TokenKind.Keyword));
                return start + length;
            }

            var end = start;
            while (end < line.Length && (IsWordLetter(line[end]) || char.IsAsciiDigit(line[end]) || line[end] is '-' or '.' or '/' or '*'))
            {
                end++;
            }

            var after = end;
            while (after < line.Length && line[after] == ' ')
            {
                after++;
            }

            if (end == start || after >= line.Length || line[after] is not (':' or '='))
            {
                return 0;
            }

            tokens.Add(new Token(start, end - start, TokenKind.Name));
            return after + 1;
        }

        /// <summary>Colours to the end of the string or comment, or to the end of the line when it is not closed there.</summary>
        private int Close(string line, int from, Enclosure enclosure, int openLength, List<Token> tokens)
        {
            _open = null;
            var at = from + openLength;
            while (at < line.Length)
            {
                if (enclosure.Escapes && !enclosure.IsComment && line[at] == '\\')
                {
                    at += 2;
                    continue;
                }

                if (StartsWith(line, at, enclosure.Close))
                {
                    at += enclosure.Close.Length;
                    tokens.Add(new Token(from, at - from, KindOf(line, at, enclosure)));
                    return at;
                }

                at++;
            }

            if (line.Length > from)
            {
                tokens.Add(new Token(from, line.Length - from, enclosure.IsComment ? TokenKind.Comment : TokenKind.Text));
            }

            _open = enclosure.ManyLines ? enclosure : null;
            return line.Length;
        }

        private TokenKind KindOf(string line, int end, Enclosure enclosure)
        {
            if (enclosure.IsComment)
            {
                return TokenKind.Comment;
            }

            if (language.Shape == LanguageShape.Json)
            {
                while (end < line.Length && line[end] == ' ')
                {
                    end++;
                }

                return end < line.Length && line[end] == ':' ? TokenKind.Name : TokenKind.Text;
            }

            return TokenKind.Text;
        }

        /// <summary>"https://" is not a comment, and neither is the # in "a#b".</summary>
        private bool MayStartComment(string line, int at, string comment) => comment switch
        {
            "//" => at == 0 || line[at - 1] != ':',
            "#" or ";" => at == 0 || char.IsWhiteSpace(line[at - 1]) || language.Shape == LanguageShape.Code,
            "%" or "::" or "rem " or "REM " => at == 0 || line.AsSpan(0, at).IsWhiteSpace(),
            _ => true,
        };

        private static bool StartsWith(string line, int at, string value) =>
            line.AsSpan(at).StartsWith(value, StringComparison.Ordinal);

        private static bool IsWordLetter(char letter) => char.IsLetter(letter) || letter is '_' or '$';

        private static int WordEnd(string line, int at)
        {
            while (at < line.Length && (IsWordLetter(line[at]) || char.IsDigit(line[at])))
            {
                at++;
            }

            return at;
        }

        private static int TagNameEnd(string line, int at)
        {
            while (at < line.Length && (IsWordLetter(line[at]) || char.IsDigit(line[at]) || line[at] is '-' or ':' or '.'))
            {
                at++;
            }

            return at;
        }
    }
}
