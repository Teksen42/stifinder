using Stifinder.Core.Search;
using Stifinder.Core.Text;

namespace Stifinder.Core.Tests.Search;

/// <summary>Words that are only read as English in an English question, because some of them mean something else in Danish.</summary>
public class EnglishWordsTests
{
    private static readonly QueryParser Parser = new(QueryParserTests.Copenhagen);

    private static string[] Alternatives(string question, string label) =>
        [.. Parser.Parse(question, FakeFiles.Now.DateTime).Groups.Single(group => group.Label == label).Alternatives.Select(term => term.Text)];

    [Theory]
    [InlineData("where is the receipt for the bag", "bag", "taske")]
    [InlineData("what do we do in case of fire", "fire", "brand")]
    [InlineData("the list of gifts for mum", "gifts", "gave")]
    [InlineData("when does Ida get her shots", "shots", "vaccination")]
    [InlineData("how do I turn the telly off", "telly", "fjernsyn")]
    [InlineData("what did the babies weigh", "babies", "baby")]
    [InlineData("I signed up for a class", "signed up", "tilmelding")]
    [InlineData("the summer when we flew to Rome", "flew", "flight")]
    [InlineData("have I paid for the course", "paid", "betaling")]
    [InlineData("telly manual", "telly", "tv")]
    [InlineData("how many vacation days are left", "vacation days", "feriedage")]
    [InlineData("annual leave form", "annual leave", "ferie")]
    public void An_english_word_is_also_looked_for_in_danish(string question, string label, string other) =>
        Assert.Contains(TextNormalizer.Normalize(other), Alternatives(question, label));

    [Theory]
    [InlineData("kvittering for min bag", "bag")]
    [InlineData("de fire kontrakter", "fire")]
    [InlineData("gift", "gift")]
    [InlineData("fire kontrakt", "fire")]
    public void A_danish_word_is_not_read_as_english(string question, string label)
    {
        var group = Parser.Parse(question, FakeFiles.Now.DateTime).Groups.SingleOrDefault(group => group.Label == label);

        Assert.DoesNotContain(group?.Alternatives ?? [], term => term.Text is "taske" or "brand" or "gave");
    }

    /// <summary>A word with several lines is fine, but the same one twice on a line is a slip.</summary>
    [Fact]
    public void Every_word_leads_to_another() =>
        Assert.All(EnglishWords.All, word => Assert.Contains(EnglishWords.For(word), term => term.Text != word));
}
