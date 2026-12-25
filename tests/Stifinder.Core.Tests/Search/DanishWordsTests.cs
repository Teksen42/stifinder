using Stifinder.Core.Search;

namespace Stifinder.Core.Tests.Search;

public class DanishWordsTests
{
    [Theory]
    [InlineData("kontrakten", "kontrakt")]
    [InlineData("kontrakterne", "kontrakt")]
    [InlineData("kontraktens", "kontrakt")]
    [InlineData("tilbuddet", "tilbud")]
    [InlineData("bilen", "bil")]
    [InlineData("opgaverne", "opgave")]
    [InlineData("nulstiller", "nulstil")]
    [InlineData("contracts", "contract")]
    [InlineData("renoveres", "renov")]
    public void Stem_takes_the_ending_off(string word, string stem) => Assert.Contains(stem, DanishWords.Stems(word));

    [Theory]
    [InlineData("p3")]
    [InlineData("su")]
    [InlineData("cv")]
    [InlineData("2026")]
    [InlineData("billet")] // -et belongs to the word
    [InlineData("eksamen")]
    public void Stem_leaves_whole_words_alone(string word) => Assert.Empty(DanishWords.Stems(word));

    [Theory]
    [InlineData("cykler", "cykel")]
    [InlineData("artiklerne", "artikel")]
    [InlineData("loensedler", "loenseddel")]
    public void Stem_puts_back_the_e_that_the_plural_drops(string word, string singular) =>
        Assert.Contains(singular, DanishWords.Stems(word));

    [Theory]
    [InlineData("", true)]
    [InlineData("en", true)]
    [InlineData("erne", true)]
    [InlineData("ens", true)]
    [InlineData("forslag", false)]
    public void Inflection_is_an_ending_and_nothing_more(string rest, bool expected) =>
        Assert.Equal(expected, DanishWords.IsInflection("kontrakt", rest));

    [Fact]
    public void Inflection_may_double_the_last_consonant() => Assert.True(DanishWords.IsInflection("tilbud", "det"));

    [Theory]
    [InlineData("medarbejderhaandbogen", "medarbejder", "haandbog")]
    [InlineData("huslejekontrakt", "hus", "lejekontrakt")] // the longest known ending wins
    [InlineData("eksamensplan", "eksamen", "plan")]
    [InlineData("skattepapirer", "skat", "papir")]
    [InlineData("spejderting", "spejder", "ting")]
    [InlineData("boligsager", "bolig", "sag")]
    [InlineData("elaftale", "el", "aftale")] // two letters are enough when it is a word
    [InlineData("tvlicens", "tv", "licens")]
    public void Compound_is_split_into_its_two_words(string word, string first, string second)
    {
        var split = DanishWords.SplitCompound(word);

        Assert.NotNull(split);
        Assert.Equal((first, second), (split.Value.Modifier, split.Value.Head));
    }

    [Theory]
    [InlineData("novafikt")]
    [InlineData("kontrakt")]
    [InlineData("rapport")]
    [InlineData("password")]
    [InlineData("italien")]
    [InlineData("eleven")]
    [InlineData("marketing")]
    [InlineData("accounting")]
    public void Words_that_are_not_compounds_stay_whole(string word) => Assert.Null(DanishWords.SplitCompound(word));

    [Theory]
    [InlineData("kontarkt", "kontrakt", 1)] // two letters swapped is one mistake
    [InlineData("loensedel", "loenseddel", 1)]
    [InlineData("kontrakt", "kontrakt", 0)]
    [InlineData("abc", "xyz", 3)]
    public void Distance_counts_mistakes(string left, string right, int expected) =>
        Assert.Equal(expected, DanishWords.Distance(left, right, 5));

    [Fact]
    public void Distance_gives_up_beyond_the_limit() => Assert.Equal(2, DanishWords.Distance("kontrakt", "rapport", 1));
}
