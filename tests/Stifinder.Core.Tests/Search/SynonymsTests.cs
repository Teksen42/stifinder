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

    [Fact]
    public void Everything_on_the_list_is_normalized() =>
        Assert.All(Synonyms.All, word => Assert.Equal(string.Join(' ', TextNormalizer.Words(word)), word));

    [Fact]
    public void Unknown_words_have_none() => Assert.Empty(Synonyms.For("novafikt"));
}
