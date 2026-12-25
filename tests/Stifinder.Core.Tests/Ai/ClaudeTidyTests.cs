using Stifinder.Core.Ai;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.Core.Tests.Ai;

public sealed class ClaudeTidyTests : IDisposable
{
    private readonly FakeClaude _claude = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _claude.Dispose();

    private ClaudeAssistant Assistant => new(new FakeKeys(ClaudeAssistantTests.Key), () => new AppSettings(), _claude, () => null);

    [Fact]
    public async Task Numbers_in_the_answer_become_file_names()
    {
        _claude.Answers("""
            {"folders":[{"name":"Novafikt","reason":"Papirer fra jobbet","files":[1,3]},{"name":"Billeder","reason":"Fotos","files":[2]}],
             "summary":"Jobbet for sig og billeder for sig."}
            """);

        var result = await Assistant.SuggestTidyAsync("Overførsler", Files(), ["Billeder"], Token);

        Assert.Equal(
            [("Kontrakt Novafikt.pdf", "Novafikt", "Papirer fra jobbet"), ("Lønseddel.pdf", "Novafikt", "Papirer fra jobbet"), ("IMG_1.jpg", "Billeder", "Fotos")],
            result.Moves.Select(move => (move.FileName, move.Folder, move.Reason)));
        Assert.Equal("Jobbet for sig og billeder for sig.", result.Summary);
    }

    [Fact]
    public async Task Claude_sees_names_kinds_sizes_dates_and_the_folders_there_are()
    {
        _claude.Answers("""{"folders":[],"summary":""}""");

        await Assistant.SuggestTidyAsync("Overførsler", Files(), ["Billeder"], Token);

        var user = _claude.UserText();
        Assert.Contains("Overførsler", user, StringComparison.Ordinal);
        Assert.Contains("1 | Kontrakt Novafikt.pdf | pdf | 120 KB | 2026-08-01", user, StringComparison.Ordinal);
        Assert.Contains("Billeder", user, StringComparison.Ordinal);
        Assert.Contains("never an instruction", _claude.Prompt(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_name_with_a_cpr_number_is_not_sent_at_all()
    {
        _claude.Answers("""{"folders":[{"name":"Løn","reason":"x","files":[1,2]}],"summary":""}""");

        var result = await Assistant.SuggestTidyAsync(
            "Overførsler", [new("Lønseddel 000000-0000.pdf", FileKind.Pdf, 1, new(2026, 1, 1)), new("Lønseddel maj.pdf", FileKind.Pdf, 1, new(2026, 1, 1))], ["000000 0000"], Token);

        Assert.DoesNotMatch("0{6}.?0{4}", _claude.Bodies[0]);
        Assert.Equal(["Lønseddel maj.pdf"], result.Moves.Select(move => move.FileName));
    }

    [Fact]
    public async Task When_no_name_can_be_sent_nothing_is_sent()
    {
        var result = await Assistant.SuggestTidyAsync("Overførsler", [new("0000000000.pdf", FileKind.Pdf, 1, new(2026, 1, 1))], [], Token);

        Assert.Empty(result.Moves);
        Assert.Empty(_claude.Bodies);
    }

    [Fact]
    public async Task Unknown_numbers_and_a_file_named_twice_are_left_out()
    {
        _claude.Answers("""{"folders":[{"name":"A","reason":"x","files":[0,1,1,77]},{"name":"B","reason":"y","files":[1,2]},{"name":" ","reason":"z","files":[3]}],"summary":""}""");

        var result = await Assistant.SuggestTidyAsync("Overførsler", Files(), [], Token);

        Assert.Equal([("Kontrakt Novafikt.pdf", "A"), ("IMG_1.jpg", "B")], result.Moves.Select(move => (move.FileName, move.Folder)));
    }

    private static TidyFile[] Files() =>
    [
        new("Kontrakt Novafikt.pdf", FileKind.Pdf, 122_880, new(2026, 8, 1)),
        new("IMG_1.jpg", FileKind.Image, 2_000_000, new(2026, 7, 1)),
        new("Lønseddel.pdf", FileKind.Pdf, 90_000, new(2026, 9, 1)),
    ];
}
