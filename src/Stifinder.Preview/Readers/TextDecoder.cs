using System.Text;

namespace Stifinder.Preview.Readers;

/// <summary>Turns the first bytes of a file into text, or says that they are not text.</summary>
internal static class TextDecoder
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    /// <returns>Null when the bytes look like something other than text.</returns>
    public static string? Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return "";
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            return Encoding.UTF8.GetString(WithoutHalfLetter(bytes[3..]));
        }

        var utf16 = Utf16Of(bytes, out var markLength);
        if (utf16 is not null)
        {
            var body = bytes[markLength..];
            return OnlyText(utf16.GetString(body[..(body.Length & ~1)]));
        }

        if (bytes.Contains((byte)0))
        {
            return null;
        }

        try
        {
            return OnlyText(StrictUtf8.GetString(WithoutHalfLetter(bytes)));
        }
        catch (DecoderFallbackException)
        {
            return OnlyText(Windows1252.GetString(bytes));
        }
    }

    private static UnicodeEncoding? Utf16Of(ReadOnlySpan<byte> bytes, out int markLength)
    {
        markLength = 2;
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]))
        {
            return new UnicodeEncoding(bigEndian: false, byteOrderMark: false);
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            return new UnicodeEncoding(bigEndian: true, byteOrderMark: false);
        }

        // Without a mark: western text in UTF-16 has a zero in nearly every second byte, and only there.
        markLength = 0;
        var sample = bytes[..Math.Min(bytes.Length & ~1, 2048)];
        int evenZeros = 0, oddZeros = 0;
        for (var i = 0; i < sample.Length; i++)
        {
            if (sample[i] == 0)
            {
                if ((i & 1) == 0)
                {
                    evenZeros++;
                }
                else
                {
                    oddZeros++;
                }
            }
        }

        var letters = sample.Length / 2;
        if (letters < 4)
        {
            return null;
        }

        if (oddZeros > letters * 0.7 && evenZeros == 0)
        {
            return new UnicodeEncoding(bigEndian: false, byteOrderMark: false);
        }

        return evenZeros > letters * 0.7 && oddZeros == 0 ? new UnicodeEncoding(bigEndian: true, byteOrderMark: false) : null;
    }

    /// <summary>The file is cut at a fixed number of bytes, which can be in the middle of an æ.</summary>
    private static ReadOnlySpan<byte> WithoutHalfLetter(ReadOnlySpan<byte> bytes)
    {
        for (var back = 1; back <= Math.Min(3, bytes.Length); back++)
        {
            var value = bytes[^back];
            if ((value & 0xC0) == 0x80)
            {
                continue;
            }

            var length = value >= 0xF0 ? 4 : value >= 0xE0 ? 3 : value >= 0xC0 ? 2 : 1;
            return length > back ? bytes[..^back] : bytes;
        }

        return bytes;
    }

    private static string? OnlyText(string text)
    {
        var strange = 0;
        foreach (var letter in text)
        {
            // Terminal colours (escape) are normal in log files.
            if ((char.IsControl(letter) && letter is not ('\n' or '\r' or '\t' or '\f' or '\u001b' or '\u0085')) || letter == '\uFFFD')
            {
                strange++;
            }
        }

        return strange * 50 > text.Length ? null : text;
    }
}
