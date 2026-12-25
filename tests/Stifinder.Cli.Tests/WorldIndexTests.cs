using Stifinder.Cli.Measuring;
using Stifinder.Core.Model;

namespace Stifinder.Cli.Tests;

public sealed class WorldIndexTests : IDisposable
{
    private readonly WorldIndex _world = new(
    [
        File("f1", @"C:\Users\mette\Dokumenter\Bolig\Lejekontrakt.pdf", "Lejekontrakt for lejligheden på Østerbro. Opsigelse tre måneder."),
        File("f2", @"C:\Users\mette\Dokumenter\Bolig\opsigelse.docx", "Opsigelse af lejemål. Opsigelse sker skriftligt. Opsigelse!"),
        File("f3", @"C:\Users\mette\Hentet\IMG_2041.jpg", null),
    ]);

    public void Dispose() => _world.Dispose();

    [Fact]
    public void Files_get_the_name_kind_and_dates_they_have_on_a_computer()
    {
        var file = _world.Find(@"C:\Users\mette\Dokumenter\Bolig\Lejekontrakt.pdf")!;

        Assert.Equal("Lejekontrakt.pdf", file.Name);
        Assert.Equal("pdf", file.Extension);
        Assert.Equal(FileKind.Pdf, file.Kind);
        Assert.Equal(@"C:\Users\mette\Dokumenter\Bolig", file.Directory);
        Assert.Equal(new DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc), file.ModifiedUtc); // 10:00 in Denmark
        Assert.Equal(ContentState.Indexed, file.Content);
        Assert.Equal("f1", _world.IdOf(file));
        Assert.Equal(ContentState.NotApplicable, _world.Find(@"C:\Users\mette\Hentet\IMG_2041.jpg")!.Content);
    }

    [Fact]
    public void The_folders_are_there_too_below_what_all_files_share()
    {
        var folders = _world.Snapshot().Where(entry => entry.IsFolder).ToList();

        Assert.Equal(["Bolig", "Dokumenter", "Hentet"], folders.Select(folder => folder.Name).Order());
        Assert.All(folders, folder => Assert.Null(_world.IdOf(folder)));
        Assert.Equal(_world.Snapshot().Count, _world.Snapshot().Select(entry => entry.Id).Distinct().Count());
    }

    [Fact]
    public void A_folder_in_the_set_is_a_folder_and_is_there_once()
    {
        using var world = new WorldIndex(
        [
            File("d1", @"C:\Users\mette\Dokumenter\Bolig v1.2", null) with { Kind = FileKind.Folder, Size = 0 },
            File("f1", @"C:\Users\mette\Dokumenter\Bolig v1.2\Lejekontrakt.pdf", "tekst") with { Kind = FileKind.Pdf },
            File("f2", @"C:\Users\mette\Hentet\x.pdf", null),
        ]);

        var folder = Assert.Single(world.Snapshot(), entry => entry.Name == "Bolig v1.2");
        Assert.Equal((FileKind.Folder, "", "d1"), (folder.Kind, folder.Extension, world.IdOf(folder)));
        Assert.Same(folder, world.Find(@"C:\Users\mette\Dokumenter\Bolig v1.2"));
        Assert.Equal(["Bolig v1.2", "Dokumenter", "Hentet"], world.Snapshot().Where(entry => entry.IsFolder).Select(entry => entry.Name).Order());
        Assert.Equal(2, world.Snapshot().Count(entry => !entry.IsFolder));
    }

    [Fact]
    public void Text_is_found_as_the_contract_says()
    {
        long Id(string file) => _world.Snapshot().Single(entry => _world.IdOf(entry) == file).Id;

        Assert.Equal([Id("f1")], _world.SearchContent(["oesterbro"]).Keys);
        Assert.Equal([Id("f1")], _world.SearchContent(["lejl"]).Keys);              // the beginning of a word, from four letters
        Assert.Empty(_world.SearchContent(["lej"]));                                // but not from three
        Assert.Equal([Id("f2")], _world.SearchContent(["opsigelse af lejemaal"]).Keys); // a phrase
        Assert.Empty(_world.SearchContent(["lejemaal af opsigelse"]));
        Assert.Empty(_world.SearchContent(["\"", ""]));

        var both = _world.SearchContent(["opsigelse"]);
        Assert.Equal(1, both[Id("f2")]);
        Assert.Equal(0, both[Id("f1")]);
        Assert.Single(_world.SearchContent(["opsigelse"], limit: 1));
        Assert.Contains("Østerbro", _world.GetText(Id("f1")), StringComparison.Ordinal);
        Assert.Null(_world.GetText(Id("f3")));
    }

    [Theory]
    [InlineData("LEJEKONTRAKT", false, "Lejekontrakt.pdf")]
    [InlineData("min lejekontrakt", false, null)]
    [InlineData("find min lejekontrakt?", true, "Lejekontrakt.pdf")]
    [InlineData("østerbro", false, null)] // only in the text
    [InlineData("find min", true, null)]  // nothing left to look for
    public void The_baseline_wants_every_word_in_the_name(string question, bool withoutSmallWords, string? expected) =>
        Assert.Equal(expected is null ? [] : [expected], WindowsNameSearch.Search(_world.Snapshot(), question, withoutSmallWords).Select(entry => entry.Name));

    private static EvalFile File(string id, string path, string? text) => new(id, "mette", path, null, 1000, "2026-03-01T10:00:00", "2026-02-01", text);
}
