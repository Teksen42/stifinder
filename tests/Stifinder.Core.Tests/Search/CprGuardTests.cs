using Stifinder.Core.Search;

namespace Stifinder.Core.Tests.Search;

public class CprGuardTests
{
    [Theory]
    [InlineData("årsopgørelse 010203-1234", "årsopgørelse")]
    [InlineData("årsopgørelse 0102031234 fra 2025", "årsopgørelse fra 2025")]
    [InlineData("010203 1234", "")]
    [InlineData("cpr:010203–1234?", "cpr: ?")]
    [InlineData("01.02.03-1234 pas", "pas")]
    [InlineData("01-02-2003-1234 pas", "pas")]
    [InlineData("scan_010203-1234_pas", "scan_ _pas")]
    public void Takes_out_what_looks_like_a_cpr_number(string text, string expected) => Assert.Equal(expected, CprGuard.Remove(text));

    [Theory]
    [InlineData("faktura 1012 fra 2025")]
    [InlineData("ring til 12345678")]
    [InlineData("referat 2025-11-03")]
    [InlineData("møde 03.11.2026 kl 14")]
    [InlineData("IMG_20260713_091502")]
    [InlineData("")]
    public void Leaves_other_numbers(string text) => Assert.Equal(text, CprGuard.Remove(text));
}
