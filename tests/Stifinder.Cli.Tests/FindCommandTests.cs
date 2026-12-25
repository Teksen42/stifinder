using System.Text.Json;
using Stifinder.Core.Tests;

namespace Stifinder.Cli.Tests;

public sealed class FindCommandTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeServices _services;

    public FindCommandTests()
    {
        _services = new FakeServices(_temp.Combine("data"));
        _services.Index.Files.AddRange(
        [
            FakeServices.File(1, @"C:\Users\Åse\Kontrakter\Ansættelse Novafikt.pdf"),
            FakeServices.File(2, @"C:\Users\Åse\Hentet\kontrakt.docx"),
            FakeServices.File(3, @"C:\Users\Åse\Hentet\andet.txt"),
        ]);
        _services.Answer = (_, index) =>
        [
            .. index.Snapshot().Select(file => FakeServices.Hit(file, 1.0 / file.Id, $"Grund {file.Id}", "linje et\r\n\u001b[31mlinje to")),
        ];
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task A_hit_has_number_name_folder_date_and_reason()
    {
        var run = await CliRun.Of(_services, "find", "min kontrakt fra novafikt");

        Assert.Equal(0, run.Code);
        Assert.Contains("1. Ansættelse Novafikt.pdf", run.Out, StringComparison.Ordinal);
        Assert.Contains(@"C:\Users\Åse\Kontrakter", run.Out, StringComparison.Ordinal);
        Assert.Contains("04-12-2026", run.Out, StringComparison.Ordinal);
        Assert.Contains("Grund 1", run.Out, StringComparison.Ordinal);
        Assert.True(_services.Index.Disposed);
    }

    [Fact]
    public async Task The_question_does_not_need_quotes()
    {
        string? asked = null;
        _services.Answer = (question, _) =>
        {
            asked = question;
            return [];
        };

        await CliRun.Of(_services, "find", "min", "kontrakt", "fra", "novafikt");

        Assert.Equal("min kontrakt fra novafikt", asked);
    }

    [Fact]
    public async Task Antal_limits_the_list()
    {
        var run = await CliRun.Of(_services, "find", "kontrakt", "--antal", "2");

        Assert.Contains("2. kontrakt.docx", run.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("andet.txt", run.Out, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.2, true)]
    [InlineData(0.9, false)]
    public async Task Says_so_when_nothing_fits_well(double fit, bool unsure)
    {
        _services.Answer = (_, index) => [.. index.Snapshot().Select(file => FakeServices.Hit(file, 0.5, "Grund", null) with { Fit = fit })];

        var text = await CliRun.Of(_services, "find", "medarbejderhåndbogen");
        var json = await CliRun.Of(_services, "find", "medarbejderhåndbogen", "--json");

        Assert.Equal(unsure, text.Out.StartsWith("Jeg fandt ikke noget, der passer godt. Det her ligner mest:", StringComparison.Ordinal));
        using var read = JsonDocument.Parse(json.Out);
        Assert.Equal(unsure, read.RootElement.GetProperty("nothingFits").GetBoolean());
        Assert.Contains("1. ", text.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Text_from_the_file_is_only_shown_when_asked_for()
    {
        var plain = await CliRun.Of(_services, "find", "kontrakt");
        var json = await CliRun.Of(_services, "find", "kontrakt", "--json");
        var with = await CliRun.Of(_services, "find", "kontrakt", "--uddrag");

        Assert.DoesNotContain("linje", plain.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("linje", json.Out, StringComparison.Ordinal);
        Assert.Contains("linje et [31mlinje to", with.Out, StringComparison.Ordinal); // one line, and nothing that steers the console
    }

    [Fact]
    public async Task Without_ai_claude_is_not_even_made()
    {
        await CliRun.Of(_services, "find", "kontrakt");

        Assert.Equal(0, _services.AssistantsMade);
        Assert.False(_services.SearchAssistant!.IsReady);
    }

    [Fact]
    public async Task With_ai_the_explanation_is_shown()
    {
        var run = await CliRun.Of(_services, "find", "kontrakt", "--ai");

        Assert.Contains("Claudes forklaring", run.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_notice_from_the_search_is_shown_as_it_is()
    {
        _services.Notice = "Claude svarer ikke lige nu.";

        var run = await CliRun.Of(_services, "find", "kontrakt", "--ai");

        Assert.Equal(0, run.Code);
        Assert.Contains("Claude svarer ikke lige nu.", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task It_says_so_when_claude_was_asked_for_but_not_used()
    {
        _services.Assistant.IsReady = false;

        var run = await CliRun.Of(_services, "find", "kontrakt", "--ai");

        Assert.Equal(0, run.Code);
        Assert.Contains("Claude blev ikke brugt", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task It_does_not_wait_for_a_scan()
    {
        _services.Index.FinishesByItself = false;
        _services.Index.ScanEnds = false;

        Assert.Equal(0, (await CliRun.Of(_services, "find", "kontrakt")).Code);
    }

    [Fact]
    public async Task Without_an_index_it_says_how_to_make_one()
    {
        _services.Index.Files.Clear();

        var run = await CliRun.Of(_services, "find", "kontrakt");

        Assert.Equal(1, run.Code);
        Assert.Contains("stifinder-cli indeks", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_hits_gives_code_1()
    {
        _services.Answer = (_, _) => [];

        var run = await CliRun.Of(_services, "find", "enhjørning");
        var json = await CliRun.Of(_services, "find", "enhjørning", "--json");

        Assert.Equal(1, run.Code);
        Assert.Equal(1, json.Code);
        Assert.Equal(0, JsonDocument.Parse(json.Out).RootElement.GetProperty("hits").GetArrayLength());
    }

    [Fact]
    public async Task Json_can_be_read_and_keeps_danish_letters()
    {
        var run = await CliRun.Of(_services, "find", "kontrakt", "--json", "--uddrag");

        Assert.Contains("Ansættelse", run.Out, StringComparison.Ordinal);
        var hit = JsonDocument.Parse(run.Out).RootElement.GetProperty("hits")[0];
        Assert.Equal(1, hit.GetProperty("number").GetInt32());
        Assert.Equal(@"C:\Users\Åse\Kontrakter\Ansættelse Novafikt.pdf", hit.GetProperty("path").GetString());
        Assert.Equal("Grund 1", hit.GetProperty("reason").GetString());
        Assert.Contains("linje et", hit.GetProperty("snippet").GetString(), StringComparison.Ordinal);
    }
}
