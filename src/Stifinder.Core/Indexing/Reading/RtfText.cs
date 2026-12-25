using System.Collections.Frozen;
using System.Text;

namespace Stifinder.Core.Indexing;

/// <summary>The words of an RTF file. Enough for searching; layout is ignored.</summary>
internal static class RtfText
{
    /// <summary>Groups that hold something else than text.</summary>
    private static readonly FrozenSet<string> Hidden = (
        "fonttbl colortbl stylesheet info pict object objdata themedata colorschememapping datastore latentstyles listtable " +
        "listoverridetable rsidtbl generator xmlnstbl filetbl revtbl fldinst bkmkstart bkmkend shpinst nonshppict mmathPr")
        .Split(' ').ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Real files stay below a hundred. Every open group is remembered until it is closed.</summary>
    private const int DeepestGroup = 10_000;

    public static void Read(ReadOnlySpan<byte> rtf, TextBuffer into)
    {
        if (!rtf.StartsWith("{\\rtf"u8))
        {
            throw new InvalidDataException("Not RTF.");
        }

        var encoding = TextDecoder.Windows1252;
        var groups = new Stack<(bool Hidden, int Fallback)>();
        var hidden = false;
        var fallback = 1; // how many characters after \u are for programs that do not know it
        var skip = 0;
        var i = 0;
        while (i < rtf.Length && !into.IsFull)
        {
            var c = rtf[i++];
            switch (c)
            {
                case (byte)'{':
                    if (groups.Count >= DeepestGroup)
                    {
                        throw new TooMuchException(); // made to fill the memory. What was read is kept.
                    }

                    groups.Push((hidden, fallback));
                    skip = 0;
                    break;
                case (byte)'}':
                    (hidden, fallback) = groups.TryPop(out var outer) ? outer : (false, 1);
                    skip = 0;
                    break;
                case (byte)'\r' or (byte)'\n':
                    break;
                case (byte)'\\' when i < rtf.Length:
                    ReadControl(rtf, ref i);
                    break;
                default:
                    Emit(c < 128 ? (char)c : encoding.GetString([c])[0]);
                    break;
            }
        }

        void Emit(char letter)
        {
            if (skip > 0)
            {
                skip--;
            }
            else if (!hidden)
            {
                into.Append(letter);
            }
            else
            {
                into.Check();
            }
        }

        void ReadControl(ReadOnlySpan<byte> text, ref int at)
        {
            var c = text[at];
            if (!char.IsAsciiLetter((char)c))
            {
                at++;
                switch (c)
                {
                    case (byte)'\'' when at + 2 <= text.Length:
                        var isHex = byte.TryParse(text.Slice(at, 2), System.Globalization.NumberStyles.HexNumber, null, out var value);
                        at += 2;
                        if (isHex && encoding.GetString([value]) is { Length: > 0 } decoded)
                        {
                            Emit(decoded[0]);
                        }

                        break;
                    case (byte)'*':
                        hidden = true;
                        break;
                    case (byte)'~':
                        Emit('\u00A0');
                        break;
                    case (byte)'_':
                        Emit('-');
                        break;
                    case (byte)'-':
                        break; // a place where the word may be divided
                    case (byte)'\r' or (byte)'\n':
                        Emit('\n');
                        break;
                    default:
                        Emit((char)c);
                        break;
                }

                return;
            }

            var start = at;
            while (at < text.Length && char.IsAsciiLetter((char)text[at]))
            {
                at++;
            }

            var word = Encoding.ASCII.GetString(text[start..at]);
            var numberStart = at;
            if (at < text.Length && text[at] == '-')
            {
                at++;
            }

            while (at < text.Length && char.IsAsciiDigit((char)text[at]))
            {
                at++;
            }

            var hasNumber = int.TryParse(text[numberStart..at], out var number);
            if (at < text.Length && text[at] == ' ')
            {
                at++;
            }

            switch (word)
            {
                case "par" or "line" or "row" or "sect" or "page":
                    Emit('\n');
                    break;
                case "tab" or "cell":
                    Emit('\t');
                    break;
                case "emdash" or "endash":
                    Emit('\u2013');
                    break;
                case "emspace" or "enspace":
                    Emit(' ');
                    break;
                case "u" when hasNumber:
                    skip = 0;
                    Emit((char)(ushort)number);
                    skip = fallback;
                    break;
                case "uc" when hasNumber:
                    fallback = Math.Clamp(number, 0, 100);
                    break;
                case "ansicpg" when hasNumber:
                    encoding = CodePagesEncodingProvider.Instance.GetEncoding(number) is { IsSingleByte: true } found ? found : encoding;
                    break;
                case "bin" when hasNumber && number > 0:
                    at = (int)Math.Min(text.Length, (long)at + number);
                    break;
                default:
                    hidden |= Hidden.Contains(word);
                    break;
            }
        }
    }
}
