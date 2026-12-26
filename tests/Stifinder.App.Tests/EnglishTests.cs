using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Stifinder.App.Demo;
using Stifinder.App.Navigation;
using Stifinder.App.Shell;
using Stifinder.App.Text;
using Stifinder.App.ViewModels;
using Stifinder.Core.Model;
using Stifinder.Core.Text;
using Stifinder.Core.Windows;
using Stifinder.Preview.Text;

namespace Stifinder.App.Tests;

[Collection(InEnglish.Name)]
public sealed partial class EnglishTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 14, 0, 0, DateTimeKind.Local);

    [Theory]
    [InlineData("2026-12-25T13:59:40", "Just now")]
    [InlineData("2026-12-25T09:05:00", "Today 09:05")]
    [InlineData("2026-12-24T18:30:00", "Yesterday 18:30")]
    [InlineData("2026-11-03T10:15:00", "3 Nov 10:15")]
    [InlineData("2025-11-03T10:15:00", "3 Nov 2025")]
    public void Times(string local, string expected) => Assert.Equal(expected, OnScreen.When(DateTime.Parse(local, null).ToUniversalTime(), Now));

    [Theory]
    [InlineData(1, "1 byte")]
    [InlineData(812, "812 bytes")]
    [InlineData(24_900, "24 KB")]
    [InlineData(1_300_000, "1.2 MB")]
    public void Sizes(long bytes, string expected) => Assert.Equal(expected, OnScreen.Size(bytes));

    [Fact]
    public void Counts_periods_and_whole_dates()
    {
        Assert.Equal("1 file", OnScreen.Files(1));
        Assert.Equal("1,240 files", OnScreen.Files(1240));
        Assert.Equal("between 10 and 50 MB", OnScreen.SizeRange(10 * 1024 * 1024, 50 * 1024 * 1024));
        Assert.Equal("14 Dec to 20 Dec", OnScreen.Period(new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Local), new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Local), Now));
        Assert.Equal("Tuesday 3 November 2026 at 10:15", OnScreen.WhenInFull(new DateTime(2026, 11, 3, 10, 15, 0, DateTimeKind.Local).ToUniversalTime()));
    }

    [Fact]
    public void The_window_file_picks_the_English_text() => Assert.Equal("Show in folder", new SayExtension("Vis i mappe", "Show in folder").ProvideValue(null!));

    [Fact]
    public void The_page_the_menu_and_the_messages_speak_English() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        await setup.Main.StartAsync(new(StartMode.Window));
        setup.Main.Go(Location.Settings);
        Assert.Equal("Settings - Stifinder", setup.Main.Title);
        Assert.Equal(["Home", "Tidy up", "Settings"], setup.Main.Sidebar.Items.Where(item => item.Section is SidebarSection.Top or SidebarSection.Bottom).Select(item => item.Name));

        var texts = ItemMenu.ForItems([new MenuTarget(DemoSetup.User + @"\Documents", true)], setup.Main.Folder.Actions).Select(entry => entry.Text).ToList();
        Assert.Contains("Open", texts);
        Assert.Contains("Tidy up here", texts);
        Assert.All(texts, text => Assert.DoesNotMatch("[æøåÆØÅ]", text));

        Assert.Contains("stays on the computer", setup.Main.Settings.ExcerptText, StringComparison.Ordinal);
        Assert.Equal("Ctrl + Alt + Space", HotkeyGesture.DisplayName("Ctrl+Alt+Space"));
    });

    [Fact]
    public async Task The_made_up_files_and_the_answer_about_them_are_English()
    {
        using var setup = new DemoSetup();
        Assert.All(setup.World.All(), node => Assert.DoesNotMatch("[æøåÆØÅ]|[Kk]ontrakt|[Ff]orel|[Uu]ge |[Mm]appe", node.Path + node.Text));

        var search = new DemoSearch(setup.Index, new DemoAssistant(setup.Keys, setup.Settings));
        var answer = await search.AskAsync("find my contract from novafikt", TestContext.Current.CancellationToken);
        Assert.Equal("Agreement_signed_v2.pdf", answer.Result.Hits.First(hit => hit.Entry.Id == answer.BestFileId).Entry.Name.Replace(" (1)", "", StringComparison.Ordinal));
        Assert.Contains("employment contract with Novafikt", answer.Explanation, StringComparison.Ordinal);
        Assert.NotEmpty(search.SearchLocal("contract", cancellationToken: TestContext.Current.CancellationToken).Hits);
    }

    [Fact]
    public async Task The_demo_has_the_same_plan_in_both_languages()
    {
        var english = await PlanAsync();
        Speech.Use(Speech.Danish);
        try
        {
            Assert.Equal(await PlanAsync(), english);
        }
        finally
        {
            Speech.Use(Speech.English);
        }

        static async Task<List<string>> PlanAsync()
        {
            var plan = await new DemoTidy(new DemoWorld()).PlanAsync(DemoSetup.User + @"\Downloads", useAi: true, TestContext.Current.CancellationToken);
            return [.. plan.Items.GroupBy(item => (item.Action, item.TargetFolder)).Select(group => $"{group.Key.Action} {group.Count()}").Order(StringComparer.Ordinal)];
        }
    }

    /// <summary>
    /// A text on the screen has to go through Say with both languages. This finds the ones with a Danish letter. The word
    /// lists of the search, the log, the made-up files of the demo and what Claude is told are not shown as texts.
    /// </summary>
    [Fact]
    public void No_text_in_the_code_is_only_in_Danish()
    {
        string[] notShown = ["Debugging", "obj", "Indexing", "Drawing", "Search", "FolderNames.cs", "TidyRules.cs", "FileNames.cs", "AppPaths.cs", "SettingsStore.cs", "Prompts.cs", "DemoFiles.cs"];
        string[] projects = ["Stifinder.Core", "Stifinder.Preview", "Stifinder.App"];
        var alone = new List<string>();
        foreach (var file in projects.SelectMany(project => Directory.GetFiles(Path.Combine(Source(), project), "*.cs", SearchOption.AllDirectories)))
        {
            if (Path.GetRelativePath(Source(), file).Split('\\').Skip(1).Any(notShown.Contains))
            {
                continue;
            }

            var code = File.ReadAllText(file);
            alone.AddRange(DanishLiteral().Matches(code)
                .Where(match => !SayBefore().IsMatch(code[Math.Max(0, match.Index - 400)..match.Index]) && !IsLogOrComment(code, match.Index))
                .Select(match => $"{Path.GetFileName(file)}: {match.Value}"));
        }

        // Told apart by its name in the sidebar, and there both languages are known.
        // The other one is a word in a made-up file.
        alone.RemoveAll(text => text is "SidebarViewModel.cs: \"Overførsler\"" or "DemoSearch.cs: \"Ansættelseskontrakt\"");
        Assert.Empty(alone);
    }

    /// <summary>Something static may be made before the language is chosen, and then it keeps the wrong one.</summary>
    [Fact]
    public void No_text_is_kept_from_before_the_language_was_chosen() =>
        Assert.All(
            Directory.GetFiles(Source(), "*.cs", SearchOption.AllDirectories).Where(file => !file.Contains(@"\obj\", StringComparison.Ordinal)),
            file => Assert.DoesNotMatch(KeptText(), File.ReadAllText(file)));

    private static bool IsLogOrComment(string code, int index)
    {
        var line = code[(code.LastIndexOf('\n', index) + 1)..index].TrimStart();
        return line.StartsWith("//", StringComparison.Ordinal) || line.Contains(" // ", StringComparison.Ordinal) || line.Contains("Log.Error", StringComparison.Ordinal);
    }

    private static string Source([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src"));

    [GeneratedRegex("""
        "(?:[^"\\\n]|\\.)*[æøåÆØÅ](?:[^"\\\n]|\\.)*"
        """)]
    private static partial Regex DanishLiteral();

    /// <summary>Inside the first half of a Say, or of a pair of texts that is given to one.</summary>
    [GeneratedRegex(@"(\b(Say|Tell)\(\s*|\] = \()[^;]*$")]
    private static partial Regex SayBefore();

    [GeneratedRegex(@"static[^;{(]*(\{ get; \} )?= [^;]*\bSay\(")]
    private static partial Regex KeptText();
}
