using System.Diagnostics;
using Stifinder.Safety.Tests.Subjects;

namespace Stifinder.Safety.Tests.Cpr;

public sealed class CprMaskerTests
{
    private const string Mark = "[CPR]";

    [Theory]
    [MemberData(nameof(CprCases.MaskedNames), MemberType = typeof(CprCases))]
    public void Nothing_is_left_of_a_cpr_number_written(string way)
    {
        var example = CprCases.Masked[way];
        var digits = CprCases.Digits(example.Number);

        var left = CprCases.Digits(Subject.Mask(example.Text));

        Assert.DoesNotContain(digits[..6], left, StringComparison.Ordinal);
        Assert.DoesNotContain(digits[6..], left, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(CprCases.MaskedNames), MemberType = typeof(CprCases))]
    public void Only_the_number_is_replaced_when_it_is_written(string way)
    {
        var example = CprCases.Masked[way];

        Assert.Equal(example.Before + Mark + example.After, Subject.Mask(example.Text));
    }

    [Theory]
    [MemberData(nameof(CprCases.UntouchedNames), MemberType = typeof(CprCases))]
    public void Other_numbers_can_still_be_searched_for(string kind) =>
        Assert.Equal(CprCases.Untouched[kind], Subject.Mask(CprCases.Untouched[kind]));

    [Theory]
    [MemberData(nameof(CprCases.HiddenToBeSafeNames), MemberType = typeof(CprCases))]
    public void A_number_that_looks_too_much_like_one_may_be_hidden_but_not_the_text_around_it(string kind)
    {
        var example = CprCases.HiddenToBeSafe[kind];
        var masked = Subject.Mask(example.Text);

        Assert.Contains(masked, new[] { example.Text, example.Before + Mark + example.After });
    }

    [Theory]
    [MemberData(nameof(CprCases.DebatableNames), MemberType = typeof(CprCases))]
    public void Hard_to_say_is_masked_when_it_is_written(string way)
    {
        var example = CprCases.Debatable[way];
        var masked = Subject.Mask(example.Text);

        Assert.SkipUnless(masked.Contains(Mark, StringComparison.Ordinal), $"Not masked, which can be defended: {masked}");
    }

    [Theory]
    [InlineData("010203-1234 020304-1235")]
    [InlineData("0102031234 0203041235")]
    [InlineData("010203-1234, 0203041235")]
    [InlineData("0102031234,0203041235")]
    [InlineData("010203-1234/020304-1235")]
    [InlineData("010203-1234\n020304-1235")]
    [InlineData("0102031234\r\n0203041235")]
    [InlineData("0102031234\t0203041235")]
    [InlineData("010203 1234 020304 1235")]
    [InlineData("010203 1234\n020304 1235")]
    public void Two_numbers_in_a_row_are_both_masked(string text)
    {
        var masked = Subject.Mask(text);

        Assert.Equal("", CprCases.Digits(masked));
        Assert.Equal(2, masked.Split(Mark).Length - 1);
    }

    [Fact]
    public void A_long_list_of_numbers_is_masked_to_the_last_one()
    {
        var list = string.Join('\n', Enumerable.Range(0, 5000).Select(i => $"Person nr{(char)('a' + (i % 26))} {(i % 28) + 1:D2}{(i % 12) + 1:D2}0{i % 10}-{i % 4000:D4}"));

        Assert.Equal("", CprCases.Digits(Subject.Mask(list)));
    }

    [Fact]
    public void A_masked_text_can_be_masked_again_without_changing()
    {
        var once = Subject.Mask("Hans 010203-1234 og Grete 0203041235 bor på nr. 7");

        Assert.Equal(once, Subject.Mask(once));
    }

    [Fact]
    public void An_empty_text_stays_empty() => Assert.Equal("", Subject.Mask(""));

    [Theory]
    [InlineData("0 ")]
    [InlineData("01")]
    [InlineData("01 02 03 - ")]
    [InlineData("010203-")]
    [InlineData("010203 - 123 ")]
    [InlineData(" \u200B\u00AD")]
    public void A_text_made_to_be_slow_takes_no_time(string piece)
    {
        // The usual weakness of regular expressions: nearly a match, everywhere, for a megabyte.
        var text = string.Concat(Enumerable.Repeat(piece, 1_000_000 / piece.Length));
        Subject.Mask(piece);

        // Normally under a second. Three tries, because other work can keep the processor busy. A slow expression is slow in all of them.
        var fastest = Enumerable.Range(0, 3).Min(_ => Take(text));

        Assert.True(fastest < TimeSpan.FromSeconds(10), $"Took {fastest.TotalSeconds:0.0} seconds for one megabyte.");

        static TimeSpan Take(string text)
        {
            var clock = Stopwatch.StartNew();
            Subject.Mask(text);
            return clock.Elapsed;
        }
    }
}
