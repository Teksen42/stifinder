using Stifinder.Core.Text;

namespace Stifinder.Core.Tests.Text;

public class TextNormalizerTests
{
    [Theory]
    [InlineData("Medarbejderhåndbogen", "medarbejderhaandbogen")]
    [InlineData("Medarbejderha\u030Andbogen", "medarbejderhaandbogen")] // å stored as a + ring, as macOS writes it
    [InlineData("ÆBLEGRØD", "aeblegroed")]
    [InlineData("Résumé", "resume")]
    [InlineData("IĞDIR ışık", "igdir isik")]
    [InlineData("Straße", "strasse")]
    public void Normalize_writes_letters_the_same_way(string input, string expected) =>
        Assert.Equal(expected, TextNormalizer.Normalize(input));

    [Fact]
    public void Words_splits_on_everything_but_letters_and_digits() =>
        Assert.Equal(["novafikt", "kontrakt", "og", "politikker", "2026", "pdf"],
            TextNormalizer.Words("Novafikt_kontrakt og-politikker (2026).pdf"));

    [Fact]
    public void Map_points_back_to_the_original_text()
    {
        const string original = "Min håndbog";
        var mapped = TextNormalizer.NormalizeWithMap(original);
        var start = mapped.Text.IndexOf("haandbog", StringComparison.Ordinal);

        var span = mapped.ToOriginal(start, "haandbog".Length);

        Assert.Equal("håndbog", original.Substring(span.Start, span.Length));
    }

    [Fact]
    public void Map_covers_a_combining_mark()
    {
        const string original = "ha\u030Andbog her";
        var mapped = TextNormalizer.NormalizeWithMap(original);

        var span = mapped.ToOriginal(0, "haandbog".Length);

        Assert.Equal("ha\u030Andbog", original.Substring(span.Start, span.Length));
    }

    [Fact]
    public void Empty_text_is_fine()
    {
        Assert.Equal("", TextNormalizer.Normalize(""));
        Assert.Empty(TextNormalizer.Words("  --- "));
    }
}
