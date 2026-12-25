using Stifinder.Core.Text;

namespace Stifinder.Core.Tests.Text;

public class CloseWordsTests
{
    [Theory]
    [InlineData("kontarkt", "kontrakt", 1)] // two letters swapped is one mistake
    [InlineData("loensedel", "loenseddel", 1)]
    [InlineData("kontrakt", "kontrakt", 0)]
    [InlineData("abc", "xyz", 3)]
    public void Distance_counts_mistakes(string left, string right, int expected) =>
        Assert.Equal(expected, CloseWords.Distance(left, right, 5));

    [Fact]
    public void Distance_gives_up_beyond_the_limit() => Assert.Equal(2, CloseWords.Distance("kontrakt", "rapport", 1));

    [Fact]
    public void Keeps_only_the_closest_words()
    {
        var close = new CloseWords("vandmaaleren", 2);
        foreach (var word in (string[])["vandmaalerne", "vandmaalere", "vandmaalerens", "vandfaldet", "vandmaaleren", "sandmaaleren"])
        {
            close.Try(word);
        }

        // Itself is not a correction, and hardly anyone gets the first letter wrong.
        Assert.Equal(["vandmaalerne", "vandmaalere", "vandmaalerens"], close.Found);
        Assert.Equal(1, close.Mistakes);
    }

    [Theory]
    [InlineData("kontarkt", true)]
    [InlineData("turd", false)]
    [InlineData("ab1234", false)]
    [InlineData("min kontrakt", false)]
    public void Short_words_and_numbers_are_left_alone(string word, bool expected) => Assert.Equal(expected, CloseWords.CanBeMisspelled(word));
}
