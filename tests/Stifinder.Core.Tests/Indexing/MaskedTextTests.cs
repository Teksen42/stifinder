using Stifinder.Core.Indexing;

namespace Stifinder.Core.Tests.Indexing;

public class MaskedTextTests
{
    [Theory]
    [InlineData("  to   ord \t her  \r\n\r\n\r\n\r\n næste ", "to ord her\n\nnæste")]
    [InlineData("a\0b\u0001c", "a b c")]
    [InlineData("kon\u00ADtrakt", "kontrakt")] // a place where the word may be divided
    [InlineData("kon\u200Btrakt", "kontrakt")]
    [InlineData("\uFB01rma og \uFB02ytning", "firma og flytning")]
    [InlineData("P\u02DA a skolen, \u02DAAret og H\u02DAandbog", "På skolen, Året og Håndbog")] // å in many PDFs made with LaTeX
    [InlineData("20 \u02DA og 5 \u02DAC", "20 ˚ og 5 ˚C")]
    [InlineData("", "")]
    public void Tidies_the_text(string raw, string expected) => Assert.Equal(expected, MaskedText.From(raw).Value);

    [Theory]
    [InlineData("010203\u00AD1234")]
    [InlineData("010203           -           1234")]
    [InlineData("0102\u00AD03-1234")]
    [InlineData("0\u200B1\u200B0\u200B2\u200B0\u200B3\u200B1\u200B2\u200B3\u200B4")]
    [InlineData("010203               1234")] // too far apart at first, but not when the text has been tidied
    public void Tidying_never_uncovers_a_personal_number(string raw) => Assert.Equal("[CPR]", MaskedText.From(raw).Value);

    [Fact]
    public void Words_divided_at_the_end_of_a_line_can_be_found_whole()
    {
        var text = StoredText.From(MaskedText.From("Vi har en ansættelses-\nkontrakt fra 2024-\n2025 og arbejds-\nog løntid"))!;

        Assert.Contains("ansaettelseskontrakt", text.Normalized, StringComparison.Ordinal);
        Assert.Contains("ansaettelses-\nkontrakt", text.Normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("20242025", text.Normalized, StringComparison.Ordinal);
        Assert.Contains("ansættelses-\nkontrakt", StoredText.Unpack(text.Packed), StringComparison.Ordinal);
    }

    [Fact]
    public void No_text_is_not_stored()
    {
        Assert.Null(StoredText.From(MaskedText.Empty));
        Assert.Null(StoredText.From(MaskedText.From(" \n\n ")));
    }
}
