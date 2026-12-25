using Stifinder.Core.Evaluation;
using Stifinder.Core.Tests.Search;

namespace Stifinder.Core.Tests.Evaluation;

public class InMemoryFileIndexTests
{
    private readonly InMemoryFileIndex _index = new FakeFiles()
        .Add(@"a.pdf", text: "Ansættelseskontrakt mellem firmaet og den ansatte. Kontrakten gælder fra august.")
        .Add(@"b.pdf", text: "Den ansatte og firmaet er enige.")
        .Add(@"c.pdf", text: "Kontrakt. Kontrakt. Kontrakt.")
        .Build();

    [Fact]
    public void Best_hit_is_1_and_the_worst_is_0()
    {
        var hits = _index.SearchContent(["kontrakt"]);

        Assert.Equal([1L, 3L], hits.Keys.Order());
        Assert.Equal(1, hits[3]);
        Assert.Equal(0, hits[1]);
    }

    [Fact]
    public void Four_letters_also_match_the_start_of_a_word()
    {
        Assert.Contains(1L, _index.SearchContent(["ansaettelses"]).Keys);
        Assert.Empty(_index.SearchContent(["kon"]));
    }

    [Fact]
    public void A_term_with_spaces_is_a_phrase()
    {
        Assert.Equal([1L], _index.SearchContent(["den ansatte kontrakten"]).Keys.ToArray());
        Assert.Equal([2L], _index.SearchContent(["ansatte og firmaet"]).Keys.ToArray());
    }

    [Fact]
    public void Limit_keeps_the_best() => Assert.Equal([3L], _index.SearchContent(["kontrakt"], 1).Keys.ToArray());

    [Fact]
    public void Version_goes_up_when_files_change()
    {
        var before = _index.Version;
        _index.Replace([.. _index.Snapshot().Skip(1)]);

        Assert.True(_index.Version > before);
        Assert.Equal(2, _index.Snapshot().Count);
        Assert.Null(_index.Find(FakeFiles.Root + @"\a.pdf"));
    }
}
