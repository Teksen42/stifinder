using Stifinder.Core.Ai;

namespace Stifinder.Core.Tests.Ai;

// The numbers are made up: day and month 00 do not exist.
public sealed class CprNumbersTests
{
    [Theory]
    [InlineData("lønseddel 000000-0000.pdf")]
    [InlineData("0000000000.pdf")]
    [InlineData("000000 0000 pas.jpg")]
    [InlineData("scan_000000_0000.png")]
    [InlineData("19000000-0000.pdf")]
    public void What_looks_like_a_cpr_number_is_found(string name) => Assert.True(CprNumbers.In(name));

    [Theory]
    [InlineData("Skærmbillede 2026-12-25 143012.png")]
    [InlineData("faktura 12345.pdf")]
    [InlineData("P3 rapport 2026.docx")]
    [InlineData("")]
    public void Ordinary_names_are_not(string name) => Assert.False(CprNumbers.In(name));

    [Fact]
    public void Masking_leaves_no_digits_of_the_number()
    {
        Assert.Equal("Navn: Test, cpr [skjult], løn 100", CprNumbers.Mask("Navn: Test, cpr 000000-0000, løn 100"));
        Assert.Equal("a [skjult] b", CprNumbers.Mask("a 19000000-00001 b"));
    }
}
