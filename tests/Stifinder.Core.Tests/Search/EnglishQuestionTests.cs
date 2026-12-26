using Stifinder.Core.Model;
using Stifinder.Core.Search;

namespace Stifinder.Core.Tests.Search;

/// <summary>An English question is read by English rules, and a Danish one never is.</summary>
public class EnglishQuestionTests
{
    private static readonly DateTime Now = new(2026, 11, 20, 10, 30, 0); // a Friday
    private readonly QueryParser _parser = new(QueryParserTests.Copenhagen);

    /// <summary>What a file must have, and not what only counts in favour.</summary>
    private string Demands(string question) => string.Join('|', _parser.Parse(question, Now).Groups
        .Where(group => group.Alternatives.Max(term => term.Weight) >= SoftWords.Demand)
        .Select(group => group.Label));

    [Theory]
    [InlineData("the oven says F7, what does that mean", "oven|F7")]
    [InlineData("when is the new fence coming", "fence")]
    [InlineData("how much will it cost to repair the roof", "roof")]
    [InlineData("what time are they closing the bridge", "bridge")]
    [InlineData("why won't the printer turn on", "printer")]
    [InlineData("why wont the printer turn on", "printer")]
    [InlineData("it's about the fence, I think we agreed on something", "fence")]
    [InlineData("how do I defrost the freezer", "freezer")]
    [InlineData("the letter they sent about the roof", "roof")]
    [InlineData("where can I see what the plumber charged", "plumber")]
    [InlineData("did we ever get an answer about the fence", "fence")]
    [InlineData("I'd like to know how strong the rope has to be", "rope")]
    [InlineData("has she already paid for the fence", "fence")]
    [InlineData("who was supposed to do the hedge", "hedge")]
    [InlineData("the one where he complains about the hedge", "hedge")]
    [InlineData("how long does the glue take to dry", "glue")]
    [InlineData("could you find the thing about the hedge", "hedge")]
    [InlineData("when does it start leaking, the tap", "tap")]
    [InlineData("we've lost the ticket", "ticket")]
    [InlineData("is it raining on the tent", "tent")]
    public void What_is_said_around_the_subject_is_no_demand(string question, string demands) => Assert.Equal(demands, Demands(question));

    [Theory]
    [InlineData("where is my will", "will")]
    [InlineData("the will my dad wrote", "will|dad")]
    [InlineData("when will the roof be done", "roof")]
    [InlineData("exercises for my back", "exercises|back")]
    [InlineData("when am I getting the bond back", "bond")]
    [InlineData("the painting in the hall", "painting|hall")]
    [InlineData("what are they painting", "")]
    [InlineData("my to do list", "to do list")]
    [InlineData("the it policy", "it|policy")]
    [InlineData("where is the report about the hedge", "report|hedge")]
    [InlineData("the thank you card for grandma", "card|grandma")]
    [InlineData("what do I do if I'm ill", "ill")]
    [InlineData("what does insurance pay for", "insurance")]
    [InlineData("I need the passport scan, not the old one from Leeds", "passport")]
    [InlineData("the menu that was used, not one of Ida's drafts", "menu")]
    [InlineData("the photos of the garden, not the balcony, from Oslo", "garden|Oslo")]
    [InlineData("the invoice that is not settled", "invoice")]
    [InlineData("what is not covered by the warranty", "warranty")]
    [InlineData("what on earth is wrong with the kettle", "kettle")]
    [InlineData("I wanna see the menu", "menu")]
    [InlineData("remind me when the choir sings", "choir")]
    [InlineData("why are we so far behind with the kitchen", "kitchen")]
    [InlineData("the key under the flower pot at the summer house", "key|flower pot|summer house")]
    [InlineData("the folder with a photo of the balcony", "balcony")]
    [InlineData("did grandpa reply about the fence", "grandpa|fence")]
    [InlineData("can rabbits eat parsley", "rabbits|parsley")]
    [InlineData("why does the gutter leak", "gutter")]
    [InlineData("did the dog food arrive", "dog|food")]
    [InlineData("the tickets from when we flew to Rome", "tickets|Rome")]
    [InlineData("who did I write to about the fence", "fence")]
    [InlineData("the card she sent to Peter", "card|Peter")]
    [InlineData("I forgot to galvanise the gate", "gate")]
    [InlineData("which of them is diabetic", "diabetic")]
    [InlineData("are they vegetarians", "vegetarians")]
    [InlineData("I need to know when the tram leaves", "tram")]
    [InlineData("the leaves from the garden", "leaves|garden")]
    [InlineData("how does the pump work", "pump")]
    [InlineData("how the pump works", "pump")]
    [InlineData("the plan for my work", "plan|work")]
    [InlineData("three months notice for the flat", "months notice|flat")]
    public void A_word_that_can_be_both_goes_by_its_place(string question, string demands)
    {
        Assert.Equal(demands, Demands(question));
    }

    [Theory]
    [InlineData("it kontrakt", "it|kontrakt")]
    [InlineData("hvor er min it kontrakt", "it|kontrakt")]
    [InlineData("they live plakaten fra min bror", "they|live|plakaten|bror")]
    [InlineData("will smith billetten jeg købte", "will|smith|billetten")]
    [InlineData("much more festival", "much|more|festival")]
    public void A_danish_question_is_read_as_before(string question, string demands) => Assert.Equal(demands, Demands(question));

    [Theory]
    [InlineData("where did I put the lease", true)]
    [InlineData("my hedge", true)]
    [InlineData("hvor er min lejekontrakt", false)]
    [InlineData("hvor er the employee handbook", false)]
    [InlineData("find min cover letter", false)]
    [InlineData("cover letter", false)]
    [InlineData("to be or not to be", true)]
    [InlineData("for at have det i orden", false)]
    public void The_little_words_tell_the_language(string question, bool isEnglish) =>
        Assert.Equal(isEnglish, EnglishQuestion.IsEnglish(question.Split(' ')));

    [Theory]
    [InlineData("where do I read about the juggling class", "juggling", "juggle")]
    [InlineData("the policies I signed", "policies", "policy")]
    public void English_endings_are_taken_off(string question, string label, string expected)
    {
        var group = Assert.Single(_parser.Parse(question, Now).Groups, group => group.Label == label);

        Assert.Contains(group.Alternatives, term => term.Text == expected);
    }

    /// <summary>The words still help to choose between two files, so they are not thrown away.</summary>
    [Fact]
    public void A_verb_counts_in_favour()
    {
        var query = _parser.Parse("how do I defrost the freezer", Now);

        var verb = Assert.Single(query.Groups, group => group.Label == "defrost");
        Assert.InRange(verb.Alternatives[0].Weight, 0.1, SoftWords.Demand - 0.01);
    }
}
