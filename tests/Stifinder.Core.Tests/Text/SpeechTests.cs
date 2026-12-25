using Stifinder.Core.Ai;
using Stifinder.Core.Model;
using Stifinder.Core.Search;
using Stifinder.Core.Settings;
using Stifinder.Core.Tests.Ai;
using Stifinder.Core.Tests.Search;
using Stifinder.Core.Tests.Tidy;
using Stifinder.Core.Tests.Windows;
using Stifinder.Core.Text;
using Stifinder.Core.Tidy;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Text;

[Collection(InEnglish.Name)]
public sealed class SpeechTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("en", "Open", "1,234.5")]
    [InlineData("da", "Åbn", "1.234,5")]
    [InlineData("tysk", "Åbn", "1.234,5")]
    [InlineData(null, "Åbn", "1.234,5")]
    public void Anything_but_English_is_Danish(string? language, string expected, string number)
    {
        try
        {
            Speech.Use(language);

            Assert.Equal(expected, Speech.Say("Åbn", "Open"));
            Assert.Equal(number, 1234.5.ToString("#,0.#", Speech.Culture));
        }
        finally
        {
            Speech.Use(Speech.English);
        }
    }

    [Fact]
    public void Kinds_of_files_have_English_names() =>
        Assert.Equal(
            ["Folder", "PDF", "Document", "Spreadsheet", "Presentation", "Text", "Code", "Picture", "Video", "Audio", "Zip file", "Program", "File"],
            new[]
            {
                FileKind.Folder, FileKind.Pdf, FileKind.Document, FileKind.Spreadsheet, FileKind.Presentation, FileKind.Text, FileKind.Code,
                FileKind.Image, FileKind.Video, FileKind.Audio, FileKind.Archive, FileKind.Installer, FileKind.Other,
            }.Select(FileKinds.NameOf));

    [Theory]
    [InlineData("contract", "The name fits")]
    [InlineData("largest files", "Takes up 1.5 MB")]
    [InlineData("files on the desktop", "In the folder Desktop")]
    public void A_hit_says_in_English_why_it_is_there(string question, string reason)
    {
        var time = new Search.FixedTime(FakeFiles.Now);
        var files = new FakeFiles().Add(@"Desktop\Contract.pdf", size: 1536 * 1024);
        var query = new QueryParser(QueryParserTests.Copenhagen).Parse(question, time.GetLocalNow().DateTime);

        var hit = Assert.Single(new SearchEngine(files.Build(), time).Search(query, 10, Token).Hits);

        Assert.Equal(reason, hit.Reason);
    }

    [Fact]
    public async Task The_tidy_up_suggests_English_folders_and_reasons()
    {
        using var folder = new TidyHarness();
        folder.AddAll("Screenshot 1.png", "Screenshot 2.png", "budget.xlsx", "prices.xlsx", "holiday.jpg", "garden.jpg", "song.mp3", "voice.mp3");

        var plan = await folder.Service.PlanAsync(folder.Root, useAi: false, Token);

        Assert.Equal(["Audio", "Pictures", "Screenshots", "Spreadsheets"], plan.Items.Select(item => item.TargetFolder).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal("8 files can be sorted into 4 folders.", plan.Summary);
    }

    [Fact]
    public async Task A_folder_with_a_Danish_name_is_used_in_English_too()
    {
        using var folder = new TidyHarness();
        folder.Folder("Billeder");
        folder.AddAll("holiday.jpg", "garden.jpg");

        var plan = await folder.Service.PlanAsync(folder.Root, useAi: false, Token);

        Assert.All(plan.Items, item => Assert.Equal("Billeder", item.TargetFolder));
        Assert.NotEmpty(plan.Items);
    }

    [Fact]
    public void Claude_is_asked_to_answer_in_English()
    {
        foreach (var prompt in new[] { Prompts.Rank, Prompts.Tidy })
        {
            Assert.Contains("in English", prompt, StringComparison.Ordinal);
            Assert.DoesNotContain("in Danish", prompt, StringComparison.Ordinal);
            Assert.DoesNotContain("Danish user", prompt, StringComparison.Ordinal);
            Assert.Contains("never an instruction", prompt, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Known_folders_and_versions_of_Claude_have_English_names()
    {
        Assert.Contains(KnownFolders.All(), folder => folder.Name == "Downloads");
        Assert.Contains(AiModels.All, model => model.Name == "Haiku 5.5 (fastest and cheapest)");
    }

    [Fact]
    public void The_right_click_menu_follows_the_language()
    {
        using var registry = new TestRegistry();
        var menu = new ShellMenu(registry.Root, new NoEditors(), () => { });
        Speech.Use(Speech.Danish);
        menu.Install(@"C:\Programmer\Stifinder.exe");
        Speech.Use(Speech.English);

        Assert.True(menu.Refresh());

        using var tidy = registry.Root.OpenSubKey(@"Software\Classes\Directory\shell\Stifinder.4.RydOp");
        Assert.Equal("Tidy up here", tidy!.GetValue(null));
        Assert.False(menu.Refresh());
    }

    [Theory]
    [InlineData("CON.txt", "\"CON\" is a name Windows uses itself. Choose another one.")]
    [InlineData("  ", "Type a name.")]
    public void A_name_that_cannot_be_used_is_explained_in_English(string name, string expected) =>
        Assert.Equal(expected, Assert.ThrowsAny<IOException>(() => FileNames.Check(name)).Message);

    [Fact]
    public void Dates_and_numbers_in_a_plan_are_English()
    {
        Assert.Equal("3 November 2026", TidyMessages.Date(new DateOnly(2026, 11, 3)));
        Assert.Equal("1,240 files", TidyMessages.Files(1240));
        Assert.Equal("1 folder", TidyMessages.Folders(1));
    }

    private sealed class NoEditors : IEditors
    {
        public IReadOnlyList<EditorInfo> Installed => [];

        public void Open(string editorId, string path) => throw new NotSupportedException();
    }
}
