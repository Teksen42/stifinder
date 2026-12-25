using Stifinder.Core.Model;
using Stifinder.Core.Tidy;

namespace Stifinder.Core.Tests.Tidy;

/// <summary>Plans made without Claude.</summary>
public sealed class TidyPlanTests : IDisposable
{
    private readonly TidyHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task Files_are_grouped_by_what_they_are()
    {
        _h.AddAll(
            "Skærmbillede 2026-11-01.png", "Screenshot 2026-11-02 at 10.png", "ferie.jpg", "hund.heic",
            "referat.docx", "manual.pdf", "budget.xlsx", "tal.csv", "oplæg.pptx", "forelæsning.pptx",
            "klip.mp4", "film.mkv", "sang.mp3", "optagelse.m4a", "bilag.zip", "arkiv.7z", "hjælp.py", "side.html");

        var plan = await _h.Plan();

        Assert.Null(plan.Refusal);
        Assert.False(plan.UsedAi);
        Assert.Equal(_h.Root, plan.Root);
        var moves = plan.Moves();
        Assert.Equal("Skærmbilleder", moves["Skærmbillede 2026-11-01.png"]);
        Assert.Equal("Skærmbilleder", moves["Screenshot 2026-11-02 at 10.png"]);
        Assert.Equal("Billeder", moves["ferie.jpg"]);
        Assert.Equal("Dokumenter", moves["manual.pdf"]);
        Assert.Equal("Dokumenter", moves["referat.docx"]);
        Assert.Equal("Regneark", moves["tal.csv"]);
        Assert.Equal("Præsentationer", moves["oplæg.pptx"]);
        Assert.Equal("Videoer", moves["film.mkv"]);
        Assert.Equal("Lyd", moves["sang.mp3"]);
        Assert.Equal("Zip-filer", moves["bilag.zip"]);
        Assert.Equal("Kode", moves["hjælp.py"]);
        Assert.Equal(18, moves.Count);
        Assert.All(plan.Items, item => Assert.True(item.SelectedByDefault && item.Reason.Length > 0));
        Assert.Contains("18 filer", plan.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_plan_changes_nothing()
    {
        _h.AddAll("a.png", "b.png", "a.pdf", "b.pdf");
        _h.Add("kopi.pdf", content: "ens");
        _h.Add("kopi (1).pdf", content: "ens");
        var before = _h.Tree();

        await _h.Plan();

        Assert.Equal(before, _h.Tree());
        Assert.Empty(_h.Files.Moves);
        Assert.False(Directory.Exists(_h.Paths.JournalFolder));
    }

    [Fact]
    public async Task Files_that_share_a_name_get_a_folder_of_their_own()
    {
        _h.AddAll(
            "Novafikt kontrakt.pdf", "onboarding_novafikt.pptx", "NovafiktLønseddel.pdf",
            "P3 rapport.docx", "P3-diagram.png", "opgave P3.pdf",
            "ferie.jpg", "hund.jpg", "kvittering.pdf", "manual.pdf");

        var moves = (await _h.Plan()).Moves();

        Assert.Equal(3, moves.Values.Count(folder => folder == "Novafikt"));
        Assert.Equal(3, moves.Values.Count(folder => folder == "P3"));
        Assert.Equal("P3", moves["P3-diagram.png"]);
        Assert.Equal("Billeder", moves["hund.jpg"]);
        Assert.Equal("Dokumenter", moves["manual.pdf"]);
    }

    [Fact]
    public async Task The_users_own_name_is_not_a_topic()
    {
        var user = Environment.UserName;
        _h.AddAll($"CV {user} kort.pdf", $"CV {user} lang.pdf", $"{user} engelsk.pdf", "a.xlsx", "b.xlsx");

        Assert.Equal(["Dokumenter", "Regneark"], (await _h.Plan()).Moves().Values.Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Every_kind_gets_its_folder_also_when_there_are_many_topics()
    {
        foreach (var topic in new[] { "Novafikt", "Rambøll", "P3", "Tyrkiet" })
        {
            _h.AddAll($"{topic} 1.pdf", $"{topic} 2.docx", $"{topic} 3.png");
        }

        foreach (var extension in new[] { "png", "pdf", "xlsx", "pptx", "mp4", "mp3", "zip", "exe", "py" })
        {
            _h.AddAll("en." + extension, "to." + extension);
        }

        var moves = (await _h.Plan()).Moves();

        Assert.Equal(30, moves.Count);
        Assert.Equal(13, moves.Values.Distinct().Count());
    }

    [Theory]
    [InlineData("dokument", "docx")]
    [InlineData("final", "pdf")]
    [InlineData("IMG", "jpg")]
    [InlineData("2026", "pdf")]
    [InlineData("november", "pdf")]
    [InlineData("v2", "pdf")]
    [InlineData("a3f9c2d1", "pdf")]
    public async Task Words_that_say_nothing_do_not_become_folders(string word, string extension)
    {
        _h.AddAll($"{word} ost.{extension}", $"{word} bil.{extension}", $"{word} sol.{extension}", "a.xlsx", "b.xlsx");

        var folders = (await _h.Plan()).Moves().Values.Distinct().Order(StringComparer.Ordinal);

        Assert.Equal([extension == "jpg" ? "Billeder" : "Dokumenter", "Regneark"], folders);
    }

    [Fact]
    public async Task Folders_that_are_there_are_reused_and_never_touched()
    {
        _h.Add(@"Billede\gammel.png");
        _h.Add(@"Novafikt\aftale.pdf");
        _h.Add(@"Screenshots\x.png");
        _h.AddAll("ferie.jpg", "Novafikt løn.pdf", "Skærmbillede 1.png", "regnskab.xlsx");

        var plan = await _h.Plan();

        Assert.Equal(
            new Dictionary<string, string> { ["ferie.jpg"] = "Billede", ["Novafikt løn.pdf"] = "Novafikt", ["Skærmbillede 1.png"] = "Screenshots" },
            plan.Moves()); // One spreadsheet does not get a new folder of its own.
        Assert.All(plan.Items, item => Assert.Equal(_h.Root, Path.GetDirectoryName(item.SourcePath)));
    }

    [Fact]
    public async Task A_folder_that_leads_elsewhere_or_holds_code_is_not_a_target()
    {
        _h.Junction("Billeder", _h.Temp.Combine("et andet sted"));
        _h.Add(@"Kode\.git\HEAD");
        _h.AddAll("a.png", "a2.png", "b.py", "b2.py", "c.pdf", "d.pdf", "e.xlsx", "f.xlsx");

        var moves = (await _h.Plan()).Moves();

        Assert.Equal(["Dokumenter", "Regneark"], moves.Values.Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task What_the_user_is_working_on_and_what_windows_owns_stays()
    {
        _h.AddAll("a.pdf", "b.pdf", "c.png", "d.png");
        _h.Add("lige-ændret.pdf", daysOld: 0.5);
        _h.Add("fra-fremtiden.pdf", daysOld: -3);
        _h.AddAll("Spil.lnk", "Netbank.url", "film.crdownload", "bog.pdf.part", "x.tmp", "Uden endelse", "data.xyz", ".skjult.pdf", "~$a.docx");
        File.SetAttributes(_h.Add("hemmelig.pdf"), FileAttributes.Hidden);
        File.SetAttributes(_h.Add("desktop.ini"), FileAttributes.Hidden | FileAttributes.System);
        var open = _h.Add("åben.pdf");
        await using var inUse = new FileStream(open, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);

        var plan = await _h.Plan();

        Assert.Equal(["a.pdf", "b.pdf", "c.png", "d.png"], plan.Moves().Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_almost_tidy_folder_gets_a_friendly_word_and_no_plan()
    {
        _h.Add(@"Studie\noter.docx");
        _h.AddAll("huskeliste.pdf", "bil.jpg");

        var plan = await _h.Plan();

        Assert.Null(plan.Refusal);
        Assert.Empty(plan.Items);
        Assert.Contains("ryddeligt", plan.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_mess_of_new_files_is_not_called_tidy()
    {
        foreach (var name in (string[])["a.pdf", "b.pdf", "c.png", "d.png"])
        {
            _h.Add(name, daysOld: 0.5);
        }

        var plan = await _h.Plan();

        Assert.Empty(plan.Items);
        Assert.Equal("Alle 4 filer er fra det seneste døgn. Nye filer bliver liggende, til de er et døgn gamle.", plan.Summary);
    }

    [Fact]
    public async Task One_new_file_among_old_ones_is_named_as_the_reason()
    {
        _h.AddAll("huskeliste.pdf", "bil.jpg");
        _h.Add("ny.pdf", daysOld: 0.5);

        var plan = await _h.Plan();

        Assert.Empty(plan.Items);
        Assert.Equal("Der er ikke noget, der er værd at flytte lige nu. 1 fil er fra det seneste døgn. Nye filer bliver liggende, til de er et døgn gamle.", plan.Summary);
    }

    [Fact]
    public async Task A_plan_says_how_many_stay_because_they_are_new()
    {
        _h.AddAll("a.pdf", "b.pdf", "c.png", "d.png", "data.xyz");
        _h.Add("ny.pdf", daysOld: 0.5);
        _h.Add("ny.png", daysOld: 0.5);

        Assert.EndsWith("3 filer bliver liggende. 2 filer er fra det seneste døgn.", (await _h.Plan()).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_plan_where_only_new_files_stay_does_not_count_them_twice()
    {
        _h.AddAll("a.pdf", "b.pdf", "c.png", "d.png");
        _h.Add("ny.pdf", daysOld: 0.5);

        Assert.EndsWith("1 fil bliver liggende, fordi den er fra det seneste døgn.", (await _h.Plan()).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Moving_everything_into_one_folder_is_not_tidying()
    {
        for (var i = 0; i < 12; i++)
        {
            _h.Add($"foto{i}.jpg");
        }

        Assert.Empty((await _h.Plan()).Items);
    }

    [Fact]
    public async Task A_folder_does_not_get_a_folder_with_its_own_name()
    {
        using var pictures = new TidyHarness("Billeder");
        pictures.AddAll("a.jpg", "b.jpg", "c.jpg", "Skærmbillede 1.png", "Skærmbillede 2.png", "x.mp4", "y.mp4");

        var moves = (await pictures.Plan()).Moves();

        Assert.Equal(["Skærmbilleder", "Videoer"], moves.Values.Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_saved_web_page_stays_with_its_files()
    {
        _h.Add(@"Opskrift_files\style.css");
        _h.AddAll("Opskrift.html", "a.html", "b.html", "c.pdf", "d.pdf");

        Assert.False((await _h.Plan()).Moves().ContainsKey("Opskrift.html"));
    }

    [Fact]
    public async Task Exact_copies_are_suggested_for_the_bin_but_not_ticked()
    {
        _h.Add("rapport.pdf", content: "samme indhold", daysOld: 40);
        _h.Add("rapport (1).pdf", content: "samme indhold", daysOld: 50);
        _h.Add("rapport - Kopi.pdf", content: "samme indhold", daysOld: 60);
        _h.Add("samme størrelse.pdf", content: "andet indhold", daysOld: 40);
        _h.AddAll("a.png", "b.png");

        var plan = await _h.Plan();

        Assert.Equal(["rapport (1).pdf", "rapport - Kopi.pdf"], plan.ToBin());
        Assert.Equal("Dokumenter", plan.Moves()["rapport.pdf"]);
        Assert.All(plan.Items.Where(item => item.Action == TidyAction.Recycle), item =>
        {
            Assert.False(item.SelectedByDefault);
            Assert.Null(item.TargetFolder);
            Assert.Contains("rapport.pdf", item.Reason, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Of_two_equally_clean_names_the_oldest_is_kept()
    {
        _h.Add("ny aftale.pdf", content: "ens", daysOld: 5);
        _h.Add("aftale.pdf", content: "ens", daysOld: 90);
        _h.AddAll("a.png", "b.png");

        Assert.Equal(["ny aftale.pdf"], (await _h.Plan()).ToBin());
    }

    [Fact]
    public async Task A_copy_the_user_works_on_is_never_suggested_for_the_bin()
    {
        _h.Add("aftale.pdf", content: "ens", daysOld: 90);
        _h.Add("aftale (1).pdf", content: "ens", daysOld: 0.1);
        _h.Add("brev.pdf", content: "to ens", daysOld: 0.1);
        _h.Add("brev (1).pdf", content: "to ens", daysOld: 90);
        _h.Add("tom1.pdf", content: "");
        _h.Add("tom2.pdf", content: "");

        Assert.Equal(["brev (1).pdf"], (await _h.Plan()).ToBin());
    }

    [Fact]
    public async Task Half_a_download_is_never_the_copy_to_keep()
    {
        _h.Add("film.mkv", content: "ens", daysOld: 5);
        _h.Add("film.mkv.part", content: "ens", daysOld: 9);
        _h.Add("film.tmp", content: "ens", daysOld: 9);
        _h.AddAll("a.png", "b.png");

        Assert.Empty((await _h.Plan()).ToBin());
    }

    [Fact]
    public async Task Files_that_are_only_in_onedrive_are_moved_but_never_read_or_thrown_out()
    {
        // The attribute for "not on this computer" is all the program can go by. The lock shows that nobody reads.
        var first = _h.Add("sky.pdf", content: "ens", daysOld: 90);
        var second = _h.Add("sky (1).pdf", content: "ens", daysOld: 90);
        var installer = _h.Add("setup.exe", daysOld: 90);
        _h.AddAll("a.png", "b.png");
        foreach (var path in new[] { first, second, installer })
        {
            File.SetAttributes(path, FileAttributes.Offline);
        }

        await using var guard1 = new FileStream(first, FileMode.Open, FileAccess.Read, FileShare.None);
        await using var guard2 = new FileStream(second, FileMode.Open, FileAccess.Read, FileShare.None);

        var plan = await _h.Plan();

        Assert.Empty(plan.ToBin());
        Assert.Equal("Dokumenter", plan.Moves()["sky (1).pdf"]);
        Assert.Contains("OneDrive", plan.Items.First(item => item.SourcePath == first).Reason, StringComparison.Ordinal);
    }

    /// <summary>
    /// Files that may be opened without harm, so only the rule itself keeps them from being read. The first knew it when
    /// the folder was read, and OneDrive let go of the second after that.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_file_that_is_only_in_onedrive_is_never_opened_to_compare_it(bool knownFromTheStart, bool marked)
    {
        var (one, two) = (_h.Add("sky.pdf", content: "ens"), _h.Add("sky (1).pdf", content: "ens"));
        if (marked)
        {
            File.SetAttributes(one, FileAttributes.Offline);
            File.SetAttributes(two, FileAttributes.Offline);
        }

        LooseFile Describe(string path) => new(path, Path.GetFileName(path), FileKind.Pdf, 3, TidyHarness.Now, knownFromTheStart, true, true);

        Assert.Empty(await Duplicates.FindAsync([Describe(one), Describe(two)], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task But_two_that_are_here_are_compared()
    {
        var (one, two) = (_h.Add("her.pdf", content: "ens"), _h.Add("her (1).pdf", content: "ens"));

        LooseFile Describe(string path) => new(path, Path.GetFileName(path), FileKind.Pdf, 3, TidyHarness.Now, false, true, true);

        Assert.Equal("her (1).pdf", Assert.Single(await Duplicates.FindAsync([Describe(one), Describe(two)], TestContext.Current.CancellationToken)).Copy.Name);
    }

    [Fact]
    public async Task Old_installers_are_suggested_for_the_bin_but_not_ticked()
    {
        _h.Add("ChromeSetup.exe", daysOld: 45);
        _h.Add("node-v22.1.0-x64.msi", daysOld: 200);
        _h.Add("Git-2.47-64-bit.exe", daysOld: 10);
        _h.Add("Docker Desktop Installer.exe", daysOld: 12);
        _h.AddAll("a.png", "b.png");

        var plan = await _h.Plan();

        Assert.Equal(["ChromeSetup.exe", "node-v22.1.0-x64.msi"], plan.ToBin());
        Assert.All(plan.Items.Where(item => item.Action == TidyAction.Recycle), item => Assert.False(item.SelectedByDefault));
        Assert.Equal("Programmer", plan.Moves()["Git-2.47-64-bit.exe"]);
    }

    [Fact]
    public async Task A_plan_can_be_cancelled()
    {
        _h.AddAll("a.png", "b.png", "c.pdf", "d.pdf");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _h.Service.PlanAsync(_h.Root, false, new CancellationToken(true)));
    }

    [Fact]
    public async Task A_big_folder_is_planned_quickly()
    {
        for (var i = 0; i < 1500; i++)
        {
            _h.Add($"fil {i} {(i % 7 == 0 ? "Novafikt" : "x")}.{(i % 3 == 0 ? "pdf" : i % 3 == 1 ? "png" : "xlsx")}", content: new string('x', i + 1));
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var plan = await _h.Plan();

        Assert.Equal(1500, plan.Items.Count);
        Assert.InRange(clock.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
    }
}
