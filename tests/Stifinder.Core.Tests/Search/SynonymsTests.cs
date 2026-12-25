using Stifinder.Core.Search;
using Stifinder.Core.Text;

namespace Stifinder.Core.Tests.Search;

public class SynonymsTests
{
    [Theory]
    [InlineData("kontrakt", "ansættelsesaftale")]
    [InlineData("kontrakt", "contract")]
    [InlineData("contract", "kontrakt")]
    [InlineData("medarbejderhåndbog", "employee handbook")]
    [InlineData("employee handbook", "personalehåndbog")]
    [InlineData("cv", "curriculum vitae")]
    [InlineData("resume", "cv")]
    [InlineData("ansøgning", "cover letter")]
    [InlineData("lønseddel", "payslip")]
    [InlineData("lønspecifikation", "lønseddel")]
    [InlineData("faktura", "invoice")]
    [InlineData("regning", "faktura")]
    [InlineData("kvittering", "receipt")]
    [InlineData("karakterudskrift", "transcript")]
    [InlineData("eksamensudskrift", "karakterudskrift")]
    [InlineData("studiebekræftelse", "enrolment")]
    [InlineData("rapport", "report")]
    [InlineData("noter", "notes")]
    [InlineData("slides", "præsentation")]
    [InlineData("eksamen", "exam")]
    [InlineData("opgave", "aflevering")]
    [InlineData("forsikring", "insurance")]
    [InlineData("forsikring", "police")]
    [InlineData("billet", "ticket")]
    [InlineData("pas", "passport")]
    [InlineData("årsopgørelse", "skat")]
    [InlineData("tax", "årsopgørelse")]
    [InlineData("lejekontrakt", "lease")]
    [InlineData("certifikat", "kursusbevis")]
    [InlineData("strøm", "elregning")]
    [InlineData("rental agreement", "lejekontrakt")]
    [InlineData("bank statement", "kontoudtog")]
    [InlineData("non disclosure agreement", "fortrolighedserklæring")]
    [InlineData("sortering", "sort")]
    [InlineData("bagage", "kuffert")]
    [InlineData("bærbar", "computer")]
    [InlineData("marriage certificate", "vielsesattest")]
    [InlineData("dødsattest", "death certificate")]
    [InlineData("betalingsservice", "opkrævning")]
    [InlineData("recept", "prescription")]
    [InlineData("vuggestue", "børnehave")]
    [InlineData("literature review", "litteraturliste")]
    [InlineData("synopsis", "problemformulering")]
    [InlineData("p tilladelse", "parkeringstilladelse")]
    [InlineData("kilometerpenge", "kørselsgodtgørelse")]
    [InlineData("ændringer", "rettelser")]
    [InlineData("grundbog", "lærebog")]
    [InlineData("wallpaper", "baggrundsbillede")]
    [InlineData("kurset", "kursus")]
    public void Knows_the_word_in_other_words(string word, string other) =>
        Assert.Contains(TextNormalizer.Normalize(other), Synonyms.For(TextNormalizer.Normalize(word)).Select(term => term.Text));

    [Fact]
    public void Same_meaning_weighs_more_than_related_meaning()
    {
        var terms = Synonyms.For("kontrakt").ToDictionary(term => term.Text, term => term.Weight);

        Assert.True(terms["contract"] > terms["aftale"]);
        Assert.All(terms.Values, weight => Assert.InRange(weight, 0.1, 0.95));
    }

    [Fact]
    public void A_word_is_not_its_own_synonym() =>
        Assert.All(Synonyms.All, word => Assert.DoesNotContain(word, Synonyms.For(word).Select(term => term.Text)));

    /// <summary>
    /// A plural that is alone on a line is taken for a word of its own, and then "opgaver" no longer leads to what "opgave" does.
    /// So it is either on the same line as its singular or not on the list, where it is found by its ending.
    /// </summary>
    [Fact]
    public void A_plural_is_on_the_same_line_as_its_singular()
    {
        string[] notPlurals = ["flyer", "poster", "tjener", "renter", "router"];
        var strays =
            from word in Synonyms.All.Except(notPlurals)
            from ending in (string[])["r", "er"]
            where word.Length > ending.Length + 3 && word.EndsWith(ending, StringComparison.Ordinal)
            let singular = word[..^ending.Length]
            where Synonyms.Knows(singular) && !Synonyms.SameAs(singular).Contains(word)
            select $"{word} ({singular})";

        Assert.Empty(strays);
    }

    [Fact]
    public void Everything_on_the_list_is_normalized() =>
        Assert.All(Synonyms.All, word => Assert.Equal(string.Join(' ', TextNormalizer.Words(word)), word));

    [Fact]
    public void Unknown_words_have_none() => Assert.Empty(Synonyms.For("novafikt"));
}
