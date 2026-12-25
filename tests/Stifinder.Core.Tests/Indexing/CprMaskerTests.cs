using System.Diagnostics;
using System.Text;
using Stifinder.Core.Indexing;

namespace Stifinder.Core.Tests.Indexing;

/// <summary>All numbers here are invented. The six first digits are dates, the four last are made up.</summary>
public class CprMaskerTests
{
    [Theory]
    [InlineData("0102031234")]
    [InlineData("010203-1234")]
    [InlineData("010203 1234")]
    [InlineData("010203 - 1234")]
    [InlineData("010203- 1234")]
    [InlineData("010203 -1234")]
    [InlineData("010203   -   1234")]
    [InlineData("010203\u20101234")] // hyphen
    [InlineData("010203\u20111234")] // non-breaking hyphen
    [InlineData("010203\u20121234")] // figure dash
    [InlineData("010203\u20131234")] // en dash
    [InlineData("010203\u20141234")] // em dash
    [InlineData("010203\u20151234")] // horizontal bar
    [InlineData("010203\u22121234")] // minus
    [InlineData("010203\u00AD1234")] // soft hyphen, which many PDFs use for a hyphen
    [InlineData("010203\u20431234")] // hyphen bullet
    [InlineData("010203\uFE631234")] // small hyphen
    [InlineData("010203\uFF0D1234")] // full-width hyphen
    [InlineData("010203\u00A0-\u00A01234")] // non-breaking spaces
    [InlineData("010203\u202F\u2013\u202F1234")] // narrow spaces around an en dash
    [InlineData("010203\u00A01234")]
    [InlineData("010203\u200B-\u200B1234")] // zero-width spaces
    [InlineData("0102\u200B031234")]
    [InlineData("0102\u00AD03-1234")]
    [InlineData("010203\u00021234")] // a control character, seen when a font has no name for its hyphen
    [InlineData("010203\uFFFD1234")] // unknown character
    [InlineData("010203--1234")] // en dash in LaTeX
    [InlineData("010203\\-1234")]
    [InlineData("010203-\n1234")]
    [InlineData("010203-\r\n1234")]
    [InlineData("010203\n-1234")]
    [InlineData("010203\n1234")]
    [InlineData("010203\r\n\r\n1234")]
    [InlineData("010203\t1234")]
    [InlineData("010203 / 1234")]
    [InlineData("010203.1234")]
    [InlineData("010203_1234")]
    [InlineData("0 1 0 2 0 3 - 1 2 3 4")]
    [InlineData("0 1 0 2 0 3 1 2 3 4")]
    [InlineData("0  1  0  2  0  3  -  1  2  3  4")]
    [InlineData("0\u00A01\u00A00\u00A02\u00A00\u00A03\u00A0-\u00A01\u00A02\u00A03\u00A04")]
    [InlineData("0\n1\n0\n2\n0\n3\n1\n2\n3\n4")] // a form with one box for each digit
    [InlineData("0\t1\t0\t2\t0\t3\t1\t2\t3\t4")]
    [InlineData("01 02 03-1234")]
    [InlineData("01 02 03 - 1234")]
    [InlineData("01 02 03 1234")]
    [InlineData("01 02 03 12 34")]
    [InlineData("0102 03-1234")]
    [InlineData("01 0203-1234")]
    [InlineData("010 203-1234")]
    [InlineData("010203-12 34")]
    [InlineData("010203-1 234")]
    [InlineData("0 10203-1234")]
    [InlineData("01020 3-1234")]
    [InlineData("010203 12 34")]
    [InlineData("01.02.03-1234")]
    [InlineData("01/02/03-1234")]
    [InlineData("01-02-03-1234")]
    [InlineData("01.02.03 - 1234")]
    [InlineData("O10203-1234")] // text recognition reads 0 as O and 1 as l
    [InlineData("0l0203-l234")]
    [InlineData("\uFF10\uFF11\uFF10\uFF12\uFF10\uFF13-\uFF11\uFF12\uFF13\uFF14")] // full-width digits
    public void Masks_however_the_number_is_written(string number)
    {
        Assert.Equal("[CPR]", CprMasker.Mask(number));
        Assert.Equal("Navn: Test Testesen [CPR] Aalborg", CprMasker.Mask($"Navn: Test Testesen {number} Aalborg"));
        Assert.Equal("CPR-nr.: [CPR], født", CprMasker.Mask($"CPR-nr.: {number}, født"));
        Assert.Equal("([CPR])\n", CprMasker.Mask($"({number})\n"));
    }

    [Theory]
    [InlineData("010100-0000")]
    [InlineData("311299-9999")]
    [InlineData("290200-1234")] // leap day
    [InlineData("610203-1234")] // replacement number, 60 added to the day
    [InlineData("910199-1234")]
    [InlineData("6102031234")]
    [InlineData("9112991234")]
    public void Masks_the_edges_of_what_a_date_can_be(string number) => Assert.Equal("[CPR]", CprMasker.Mask(number));

    [Theory]
    [InlineData("999999-9999")]
    [InlineData("000000-0000")]
    [InlineData("123456-7890")]
    [InlineData("321399-1234")]
    [InlineData("991399 - 1234")]
    [InlineData("991399\u20131234")]
    [InlineData("991399-\n1234")]
    [InlineData("9 9 1 3 9 9 - 1 2 3 4")]
    public void Masks_everything_with_a_dash_even_when_it_is_no_date(string number) => Assert.Equal("[CPR]", CprMasker.Mask(number));

    [Theory]
    [InlineData("cpr010203-1234", "cpr[CPR]")]
    [InlineData("0102031234Test", "[CPR]Test")]
    [InlineData("Test_010203-1234.pdf", "Test_[CPR].pdf")]
    [InlineData("\"0102031234\",\"Test\"", "\"[CPR]\",\"Test\"")]
    [InlineData("a;010203-1234;b;040506-5678;c", "a;[CPR];b;[CPR];c")]
    [InlineData("010203-1234 040506-5678", "[CPR] [CPR]")]
    [InlineData("0102031234 0405065678", "[CPR] [CPR]")]
    [InlineData("010203-1234\n040506-5678\n070809-9012", "[CPR]\n[CPR]\n[CPR]")]
    [InlineData("010203-1234,040506-5678", "[CPR],[CPR]")]
    [InlineData("Født 010203-1234 tlf. 12345678", "Født [CPR] tlf. 12345678")]
    [InlineData("010203-1234 12345678", "[CPR] 12345678")]
    [InlineData("0102031234 12345678", "[CPR] 12345678")]
    [InlineData("010203 1234 12345678", "[CPR] 12345678")]
    [InlineData("12345678 010203-1234", "12345678 [CPR]")]
    [InlineData("12 34 56 78 010203-1234", "12 34 56 78 [CPR]")]
    [InlineData("1. 010203-1234", "1. [CPR]")]
    public void Finds_numbers_next_to_other_things(string text, string expected) => Assert.Equal(expected, CprMasker.Mask(text));

    [Theory]
    [InlineData("1010203-1234")] // a page number glued to the front
    [InlineData("010203-12345678")] // the next column glued to the back
    [InlineData("12010203-1234")]
    public void Leaves_no_readable_number_when_other_digits_are_glued_on(string text)
    {
        var masked = CprMasker.Mask(text);
        Assert.Contains("[CPR]", masked, StringComparison.Ordinal);
        Assert.DoesNotContain("010203", masked, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("CPR: 01.02.03.1234")]
    [InlineData("CPR-nummer 010203:1234")]
    [InlineData("Personnummer: 99 13 99 12 34")]
    [InlineData("cpr. nr. 9913991234")]
    [InlineData("Cpr nr: 0 1 0 2 0 3 1 2 3 4 1 2 3 4 5 6 7 8")]
    public void Is_stricter_right_after_the_word_cpr(string text)
    {
        var masked = CprMasker.Mask(text);
        Assert.Contains("[CPR]", masked, StringComparison.Ordinal);
        Assert.DoesNotContain("1234\n", masked + "\n", StringComparison.Ordinal);
        Assert.DoesNotContain("0 3", masked, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Tlf. 20121085")]
    [InlineData("Tlf. 20 12 10 85")]
    [InlineData("Tlf. 2012 1085")]
    [InlineData("+45 20 12 10 85")]
    [InlineData("+4520121085")]
    [InlineData("0045 20 12 10 85")]
    [InlineData("20 12 10 85 / 30 12 10 95")]
    [InlineData("20 12 10 85\n30 12 10 95")]
    [InlineData("20121085 12 stk.")]
    [InlineData("20121085 30121095")]
    [InlineData("Kr. 1.234.567,00")]
    [InlineData("Kr. 1.012.031.234,00")]
    [InlineData("1 012 031 234 kr.")]
    [InlineData("Beløb 150000 kr. og 2000 kr.")]
    [InlineData("12.500,00 1.250,00 311,25")]
    [InlineData("2024-01-02")]
    [InlineData("2024-01-02 2024-05-06")]
    [InlineData("2024-01-02T10:11:12.1234567Z")]
    [InlineData("01-02-2024 - 05-06-2024")]
    [InlineData("01.02.2024 kl. 12.30")]
    [InlineData("01.02.24-05.06.24")]
    [InlineData("20240102-1234")] // date and time in a file name
    [InlineData("20240102_123456")]
    [InlineData("CVR 12345678")]
    [InlineData("0 1 0 1 0 1 0 1 0 1 0 1")] // a row in a matrix
    [InlineData("1\n1\n0\n1\n0\n1\n0\n1\n0\n1\n0\n1")]
    [InlineData("5701234567890")] // bar code
    [InlineData("4571 0102 0312 3456")] // card
    [InlineData("4571010203123456")]
    [InlineData("9876543210")] // ten digits that are no date
    [InlineData("1234567890")]
    [InlineData("3113991234")] // month 13
    [InlineData("3202991234")] // 32 February
    [InlineData("3002991234")] // 30 February
    [InlineData("1700000000")] // seconds since 1970
    [InlineData("DK5000400440116243")]
    [InlineData("550e8400-e29b-41d4-a716-446655440000")]
    [InlineData("010203")]
    [InlineData("1234")]
    [InlineData("")]
    [InlineData("Ingen tal her - kun tekst")]
    public void Leaves_other_numbers_alone(string text) => Assert.Equal(text, CprMasker.Mask(text));

    [Fact]
    public void Masking_twice_changes_nothing()
    {
        const string text = "A 010203-1234, 0102031234 og 01 02 03 - 1234, tlf. 20 12 10 85";
        var once = CprMasker.Mask(text);
        Assert.Equal(once, CprMasker.Mask(once));
    }

    [Fact]
    public void Keeps_the_text_around_the_number()
    {
        const string text = "Kontrakt mellem A og B.\nCPR: 010203-1234\nLøn: 25.000 kr. pr. måned fra 01.02.2024.";
        Assert.Equal("Kontrakt mellem A og B.\nCPR: [CPR]\nLøn: 25.000 kr. pr. måned fra 01.02.2024.", CprMasker.Mask(text));
    }

    /// <summary>Every plausible date with random last digits, in each of the common ways to write it.</summary>
    [Fact]
    public void Finds_every_date_in_a_hundred_years()
    {
        var random = new Random(7);
        for (var day = new DateOnly(1930, 1, 1); day.Year < 2030; day = day.AddDays(1))
        {
            var date = day.ToString("ddMMyy", System.Globalization.CultureInfo.InvariantCulture);
            var serial = random.Next(10000).ToString("0000", System.Globalization.CultureInfo.InvariantCulture);
            foreach (var separator in (string[])["", "-", " ", " - ", "\u2013", "-\r\n"])
            {
                Assert.Equal("x [CPR] y", CprMasker.Mask($"x {date}{separator}{serial} y"));
            }
        }
    }

    /// <summary>Random digits and separators must never throw, hang or grow the text without bound.</summary>
    [Fact]
    public void Survives_any_mix_of_digits_and_separators()
    {
        var random = new Random(11);
        const string alphabet = "0123012301230123456789  --\u2013\u00A0\n\r\t./\u200Boxl[]";
        for (var round = 0; round < 3000; round++)
        {
            var text = new StringBuilder();
            for (var i = random.Next(60); i > 0; i--)
            {
                text.Append(alphabet[random.Next(alphabet.Length)]);
            }

            var masked = CprMasker.Mask(text.ToString());
            Assert.Equal(masked, CprMasker.Mask(masked));
            Assert.DoesNotMatch(@"(?<!\d)\d{6}-\d{4}(?!\d)", masked);
        }
    }

    [Fact]
    public void Is_fast_on_large_and_nasty_text()
    {
        var clock = Stopwatch.StartNew();
        CprMasker.Mask(new string('1', 1_000_000));
        CprMasker.Mask(string.Concat(Enumerable.Repeat("1 ", 500_000)));
        CprMasker.Mask("1" + new string(' ', 1_000_000));
        CprMasker.Mask(string.Concat(Enumerable.Repeat("010203 - ", 100_000)));
        CprMasker.Mask(string.Concat(Enumerable.Repeat("cpr ", 250_000)));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"Tog {clock.Elapsed}");
    }
}
