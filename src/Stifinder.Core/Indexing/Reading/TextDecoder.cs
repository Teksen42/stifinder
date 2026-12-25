using System.Text;
using System.Text.Unicode;

namespace Stifinder.Core.Indexing;

/// <summary>Finds out how a text file is written.</summary>
internal static class TextDecoder
{
    private const int SampleLength = 8 * 1024;

    public static Encoding Windows1252 { get; } = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    /// <summary>Null when it is not text.</summary>
    public static string? Decode(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            return Encoding.UTF8.GetString(content[3..]);
        }

        if (content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE, 0, 0]))
        {
            return Encoding.UTF32.GetString(content[4..]);
        }

        if (content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]))
        {
            return Encoding.Unicode.GetString(content[2..]);
        }

        if (content.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            return Encoding.BigEndianUnicode.GetString(content[2..]);
        }

        var sample = content[..Math.Min(content.Length, SampleLength)];
        if (sample.Contains((byte)0))
        {
            return Utf16WithoutMark(sample)?.GetString(content);
        }

        if (Utf8.IsValid(content))
        {
            return HasManyControls(sample) ? null : Encoding.UTF8.GetString(content);
        }

        return HasManyControls(sample) ? null : Windows1252.GetString(content);
    }

    /// <summary>In UTF-16 every second byte of a western text is zero.</summary>
    private static Encoding? Utf16WithoutMark(ReadOnlySpan<byte> sample)
    {
        int even = 0, odd = 0;
        for (var i = 0; i < sample.Length; i++)
        {
            if (sample[i] == 0)
            {
                if (i % 2 == 0)
                {
                    even++;
                }
                else
                {
                    odd++;
                }
            }
        }

        var half = Math.Max(1, sample.Length / 2);
        return odd > half * 0.7 && even < half * 0.05 ? Encoding.Unicode
            : even > half * 0.7 && odd < half * 0.05 ? Encoding.BigEndianUnicode
            : null;
    }

    private static bool HasManyControls(ReadOnlySpan<byte> sample)
    {
        var controls = 0;
        foreach (var b in sample)
        {
            controls += b < 32 && b is not ((byte)'\t' or (byte)'\n' or (byte)'\r' or 12 or 27) ? 1 : 0;
        }

        return controls * 50 > sample.Length;
    }
}
