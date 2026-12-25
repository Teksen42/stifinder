using System.Text;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Tests.Readers;

public sealed class TextDecoderTests
{
    private const string Danish = "Rødgrød med fløde på Ærø, 25 €";

    [Fact]
    public void Utf8_with_and_without_mark()
    {
        Assert.Equal(Danish, TextDecoder.Decode(Encoding.UTF8.GetBytes(Danish)));
        Assert.Equal(Danish, TextDecoder.Decode([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Danish)]));
    }

    [Fact]
    public void Utf16_with_and_without_mark()
    {
        Assert.Equal(Danish, TextDecoder.Decode([0xFF, 0xFE, .. Encoding.Unicode.GetBytes(Danish)]));
        Assert.Equal(Danish, TextDecoder.Decode([0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(Danish)]));
        Assert.Equal(Danish, TextDecoder.Decode(Encoding.Unicode.GetBytes(Danish)));
        Assert.Equal(Danish, TextDecoder.Decode(Encoding.BigEndianUnicode.GetBytes(Danish)));
    }

    [Fact]
    public void Old_windows_text_keeps_its_danish_letters()
    {
        var windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        Assert.Equal(Danish, TextDecoder.Decode(windows1252.GetBytes(Danish)));
    }

    [Fact]
    public void A_letter_cut_in_half_at_the_end_does_not_change_the_reading()
    {
        var bytes = Encoding.UTF8.GetBytes("blåbær æ");
        Assert.Equal("blåbær ", TextDecoder.Decode(bytes.AsSpan(0, bytes.Length - 1)));
    }

    [Fact]
    public void Binary_is_not_text()
    {
        Assert.Null(TextDecoder.Decode([0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0xFF, 0xFF]));
        Assert.Null(TextDecoder.Decode([0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08]));
        var noise = new byte[4096];
        new Random(7).NextBytes(noise);
        Assert.Null(TextDecoder.Decode(noise));
    }

    [Fact]
    public void Empty_is_empty_text() => Assert.Equal("", TextDecoder.Decode([]));
}
