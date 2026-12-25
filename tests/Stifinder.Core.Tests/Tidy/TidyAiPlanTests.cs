using Stifinder.Core.Model;
using Stifinder.Core.Tests.Indexing;
using Stifinder.Core.Tidy;

namespace Stifinder.Core.Tests.Tidy;

/// <summary>Plans made with Claude. The answers are made up, and some of them are hostile.</summary>
public sealed class TidyAiPlanTests : IDisposable
{
    private readonly TidyHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static TidySuggestion Suggest(params (string File, string Folder)[] moves) =>
        new([.. moves.Select(move => new TidySuggestedMove(move.File, move.Folder, "fordi"))], "Kort sagt.");

    [Fact]
    public async Task Claudes_folders_are_used()
    {
        _h.Folder("Studie");
        _h.AddAll("aftale.pdf", "løn.pdf", "noter.docx", "ferie.jpg");
        _h.Assistant.Answer = (_, _) => Suggest(("aftale.pdf", "Arbejde"), ("løn.pdf", "Arbejde"), ("noter.docx", "studie"));

        var plan = await _h.Plan(useAi: true);

        Assert.True(plan.UsedAi);
        Assert.Null(plan.Notice);
        Assert.Equal(new Dictionary<string, string> { ["aftale.pdf"] = "Arbejde", ["løn.pdf"] = "Arbejde", ["noter.docx"] = "Studie" }, plan.Moves());
        Assert.All(plan.Items, item => Assert.Equal("fordi", item.Reason));
        Assert.Contains("Kort sagt.", plan.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Claude_gets_names_kinds_sizes_and_dates_of_the_files_that_may_move()
    {
        _h.Folder("Studie");
        _h.Folder("000000-0000");
        _h.AddAll("aftale.pdf", "noter.docx", "ferie.jpg", "genvej.lnk");
        _h.Add("kopi.pdf", content: "ens");
        _h.Add("kopi (1).pdf", content: "ens");
        _h.Add("i dag.pdf", daysOld: 0.1);

        await _h.Plan(useAi: true);

        var (folder, files, existing) = Assert.Single(_h.Assistant.Asked);
        Assert.Equal("Overførsler", folder);
        Assert.Equal(["aftale.pdf", "ferie.jpg", "kopi.pdf", "noter.docx"], files.Select(file => file.Name).Order(StringComparer.Ordinal));
        Assert.Equal(["Studie"], existing);
        var sent = files.Single(file => file.Name == "aftale.pdf");
        Assert.Equal((FileKind.Pdf, new FileInfo(Path.Combine(_h.Root, "aftale.pdf")).Length, new DateOnly(2026, 12, 15)), (sent.Kind, sent.Size, sent.Modified));
    }

    [Theory]
    [MemberData(nameof(CprSpellings.Always), MemberType = typeof(CprSpellings))]
    [MemberData(nameof(CprSpellings.WhenSent), MemberType = typeof(CprSpellings))]
    public async Task The_sorter_never_hands_over_a_cpr_number(string number)
    {
        var secret = new LooseFile("x", $"Lønseddel {number}.pdf", FileKind.Pdf, 1, TidyHarness.Now, false, true, true);
        var sorting = await AiSorter.SortAsync(
            _h.Assistant, $"Papirer {number}", [secret, secret with { Name = "ferie.jpg" }], [$"Alma {number}", "Studie"], TestContext.Current.CancellationToken);

        var (folder, files, existing) = Assert.Single(_h.Assistant.Asked);
        Assert.Equal("Papirer [CPR]", folder);
        Assert.Equal(["ferie.jpg"], files.Select(file => file.Name));
        Assert.Equal(["Studie"], existing);
        Assert.Equal([secret], sorting.Left);
    }

    [Fact]
    public async Task A_name_with_a_cpr_number_is_sorted_on_the_computer()
    {
        _h.AddAll("Lønseddel 010203-1234.pdf", "Lønseddel 01.02.03 1234.pdf", "a.jpg", "b.jpg");
        _h.Assistant.Answer = (_, _) => Suggest(("a.jpg", "Ferie"), ("b.jpg", "Ferie"));

        var plan = await _h.Plan(useAi: true);

        Assert.Equal(["a.jpg", "b.jpg"], _h.Assistant.Asked.Single().Files.Select(file => file.Name).Order(StringComparer.Ordinal));
        Assert.Equal("Dokumenter", plan.Moves()["Lønseddel 010203-1234.pdf"]);
        Assert.Equal("Ferie", plan.Moves()["a.jpg"]);
    }

    [Fact]
    public async Task An_answer_is_never_trusted()
    {
        _h.AddAll("a.pdf", "b.pdf", "c.pdf", "d.pdf", "e.pdf", "f.pdf", "g.pdf", "h.pdf");
        _h.Add("i dag.pdf", daysOld: 0.1);
        _h.Assistant.Answer = (_, _) => Suggest(
            ("a.pdf", @"..\..\Windows"), ("b.pdf", @"C:\Windows\System32"), ("c.pdf", "CON"), ("d.pdf", ""),
            ("findes ikke.pdf", "Fint"), (@"..\hemmelig.pdf", "Fint"), ("i dag.pdf", "Fint"),
            ("e.pdf", "Rejser/Tyrkiet"), ("f.pdf", "Rejser"), ("g.pdf", new string('x', 400)), ("h.pdf", "Alene"), ("e.pdf", "Igen"));

        var plan = await _h.Plan(useAi: true);

        Assert.Equal(new Dictionary<string, string> { ["e.pdf"] = "Rejser", ["f.pdf"] = "Rejser" }, plan.Moves());
    }

    [Fact]
    public async Task A_folder_that_windows_shows_as_something_else_is_never_used()
    {
        const string Bin = "R.{645FF040-5081-101B-9F08-00AA002F954E}"; // Explorer calls it "R" and opens the Recycle Bin.
        _h.Folder(Bin);
        _h.AddAll("regning maj.pdf", "regning juni.pdf", "hund.jpg", "kat.jpg");
        _h.Assistant.Answer = (files, _) => Suggest([.. files.Select(file => (file.Name, Bin))]);

        var plan = await _h.Plan(useAi: true);
        var outcome = await _h.Execute([new(Path.Combine(_h.Root, "hund.jpg"), TidyAction.Move, Bin, "", true)]);

        Assert.Empty(plan.Moves());
        Assert.Empty(Assert.Single(_h.Assistant.Asked).Existing);
        Assert.Equal(0, outcome.Moved);
        Assert.True(File.Exists(Path.Combine(_h.Root, "hund.jpg")));
    }

    [Fact]
    public async Task Near_duplicates_of_folders_become_one()
    {
        _h.Folder("Billeder");
        _h.AddAll("a.jpg", "b.jpg", "c.pdf", "d.pdf", "e.pdf");
        _h.Assistant.Answer = (_, _) => Suggest(("a.jpg", "Billede"), ("b.jpg", "Fotos"), ("c.pdf", "Kvittering"), ("d.pdf", "Kvitteringer"), ("e.pdf", "kvitteringer"));

        var moves = (await _h.Plan(useAi: true)).Moves();

        Assert.Equal(["Billeder", "Kvittering"], moves.Values.Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(5, moves.Count);
    }

    [Fact]
    public async Task There_are_never_more_than_twelve_new_folders()
    {
        for (var i = 0; i < 60; i++)
        {
            _h.Add($"fil {i:00}.pdf");
        }

        _h.Assistant.Answer = (files, _) => new([.. files.Select((file, i) => new TidySuggestedMove(file.Name, "Emne " + (char)('A' + (i % 20)), "x"))], "");

        Assert.Equal(12, (await _h.Plan(useAi: true)).Moves().Values.Distinct().Count());
    }

    [Fact]
    public async Task When_claude_fails_the_plan_is_made_on_the_computer_and_says_so()
    {
        _h.AddAll("a.png", "b.png", "c.pdf", "d.pdf");
        _h.Assistant.Answer = (_, _) => throw new AssistantException(AssistantError.Offline, "Der er ingen forbindelse til Claude.");

        var plan = await _h.Plan(useAi: true);

        Assert.False(plan.UsedAi);
        Assert.Equal(4, plan.Moves().Count);
        Assert.StartsWith("Der er ingen forbindelse til Claude.", plan.Notice, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task When_claude_is_not_ready_nobody_is_asked(bool enabled, bool ready)
    {
        _h.Settings = _h.Settings with { AiEnabled = enabled };
        _h.Assistant.IsReady = ready;
        _h.AddAll("a.png", "b.png", "c.pdf", "d.pdf");

        var plan = await _h.Plan(useAi: true);

        Assert.Empty(_h.Assistant.Asked);
        Assert.False(plan.UsedAi);
        Assert.NotNull(plan.Notice);
        Assert.Equal(4, plan.Moves().Count);
        Assert.Null((await _h.Plan(useAi: false)).Notice);
    }

    [Fact]
    public async Task Many_files_are_sent_in_batches_that_know_the_folders_made_so_far()
    {
        for (var i = 0; i < 700; i++)
        {
            _h.Add($"fil {i:0000}.pdf");
        }

        _h.Assistant.Answer = (files, existing) => new(
            [.. files.Select((file, i) => new TidySuggestedMove(file.Name, i % 2 == 0 ? "Studie" : existing.Count == 0 ? "Kvitteringer" : "Kvittering", "x")).Take(files.Count - 5)], "Kun om denne del.");

        var plan = await _h.Plan(useAi: true);

        Assert.InRange(_h.Assistant.Asked.Count, 2, 4);
        Assert.Equal(700, _h.Assistant.Asked.Sum(call => call.Files.Count));
        Assert.All(_h.Assistant.Asked.Skip(1), call => Assert.Contains("Kvitteringer", call.Existing));
        Assert.Equal(["Kvitteringer", "Studie"], plan.Moves().Values.Distinct().Order(StringComparer.Ordinal));
        Assert.DoesNotContain("Kun om denne del.", plan.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task When_claude_stops_halfway_the_rest_is_sorted_on_the_computer()
    {
        for (var i = 0; i < 500; i++)
        {
            _h.Add($"fil {i:0000}.{(i % 2 == 0 ? "pdf" : "png")}");
        }

        _h.Assistant.Answer = (files, _) => _h.Assistant.Asked.Count > 1
            ? throw new AssistantException(AssistantError.RateLimited, "Vent et minut.")
            : new([.. files.Select(file => new TidySuggestedMove(file.Name, "Blandet papir", "x"))], "");

        var plan = await _h.Plan(useAi: true);

        Assert.True(plan.UsedAi);
        Assert.StartsWith("Vent et minut.", plan.Notice, StringComparison.Ordinal);
        Assert.Equal(["Billeder", "Blandet papir", "Dokumenter"], plan.Moves().Values.Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(500, plan.Moves().Count);
    }

    [Fact]
    public async Task Only_so_many_files_are_sent_and_the_newest_go_first()
    {
        for (var i = 0; i < 2000; i++)
        {
            _h.Add($"fil {i:0000}.pdf", daysOld: 2 + (i / 100.0));
        }

        _h.Assistant.Answer = (files, _) => new([.. files.Select(file => new TidySuggestedMove(file.Name, "Papir", "x"))], "");

        var plan = await _h.Plan(useAi: true);

        var sent = _h.Assistant.Asked.SelectMany(call => call.Files).Select(file => file.Name).ToHashSet();
        Assert.InRange(sent.Count, 1500, 1999);
        Assert.Contains("fil 0000.pdf", sent);
        Assert.DoesNotContain("fil 1999.pdf", sent);
        Assert.NotNull(plan.Notice);
    }
}
