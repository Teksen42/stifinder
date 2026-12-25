using Stifinder.App.Files;
using Stifinder.App.Navigation;
using Stifinder.App.ViewModels;
using Stifinder.Core.Model;

namespace Stifinder.App.Tests;

public sealed class PathSearchTests
{
    private const string User = @"C:\Users\alma";

    // The desktop has been moved by OneDrive, and the user does not know.
    private const string Desktop = User + @"\OneDrive - Skolen\Skrivebord";

    private readonly FakeDisk _disk = new(
        User + @"\Dokumenter\Studie\P2\rapport.pdf",
        User + @"\Dokumenter\Studie\P2\rapport v2.pdf",
        User + @"\Dokumenter\Studie\P2\noter.txt",
        User + @"\Dokumenter\Studie\P3\Årsopgørelse 2025.pdf",
        User + @"\Dokumenter\Studievejledning\samtale.docx",
        User + @"\Billeder\ferie.jpg",
        Desktop + @"\GitHub\madplan\README.md",
        Desktop + @"\GitHub\madplan\docs\plan.md",
        Desktop + @"\Arkiv\lejekontrakt.pdf");

    private PathSearch Create() => new(_disk, () => _disk.Known);

    private SearchResult? Find(string typed) => Create().Find(typed, TestContext.Current.CancellationToken);

    private List<string> Near(string typed) => [.. Find(typed)!.Hits.Select(hit => hit.Entry.Path)];

    [Theory]
    [InlineData(@"C:\Users\alma")]
    [InlineData(@"""C:\Users\alma\Billeder""")]
    [InlineData("c:/Users/alma/Billeder")]
    [InlineData("file:///C:/Users/alma/Mine%20filer")]
    [InlineData(@"%USERPROFILE%\Billeder")]
    [InlineData(@"Studie\P2")]
    [InlineData(@"\Studie\P2\")]
    public void These_are_paths(string text) => Assert.True(PathSearch.IsPath(text));

    /// <summary>A path on the network is not looked up by itself: that would send the user's name to the other computer.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("kontrakt fra Novafikt")]
    [InlineData("noter 12/11")]
    [InlineData("C: er fuld")]
    [InlineData(@"\\server\delt\fil.txt")]
    [InlineData("file://server/delt/fil.txt")]
    [InlineData(@"\\?\C:\Users")]
    [InlineData(@"\d+\w*")]
    [InlineData(@"\")]
    public void These_are_not(string text) => Assert.False(PathSearch.IsPath(text));

    [Theory]
    [InlineData(User + @"\Dokumenter\Studie\P2\rapport.pdf", false)]
    [InlineData(User + @"\dokumenter\STUDIE\", true)]
    public void A_right_path_is_the_only_answer(string typed, bool isFolder)
    {
        var hit = Assert.Single(Find(typed)!.Hits);

        Assert.Equal(typed.TrimEnd('\\'), hit.Entry.Path, ignoreCase: true);
        Assert.Equal(1, hit.Fit);
        Assert.Equal(isFolder, hit.Entry.IsFolder);
    }

    [Theory]
    [InlineData(User + @"\Dokumenter\Studie\P2\raport.pdf", User + @"\Dokumenter\Studie\P2\rapport.pdf")]
    [InlineData(User + @"\Dokumneter\Stude\P2\rapport.pdf", User + @"\Dokumenter\Studie\P2\rapport.pdf")]
    [InlineData(User + @"\Dokumenter\Studie\P2\noter", User + @"\Dokumenter\Studie\P2\noter.txt")]
    [InlineData(User + @"\Dokumenter\Studie\P2\noter.docx", User + @"\Dokumenter\Studie\P2\noter.txt")]
    [InlineData(User + @"\Dokumenter\Studie\P3\aarsopgorelse_2025.pdf", User + @"\Dokumenter\Studie\P3\Årsopgørelse 2025.pdf")]
    [InlineData(User + @"\D", User + @"\Dokumenter")]
    [InlineData(User + @"\Dokumenter\Stud", User + @"\Dokumenter\Studie")]
    [InlineData(@"C:\Users\alna\Billeder\ferie.jpg", User + @"\Billeder\ferie.jpg")]
    public void A_small_mistake_is_seen_through(string typed, string meant)
    {
        var result = Find(typed)!;

        Assert.Equal(meant, result.Hits[0].Entry.Path);
        Assert.True(result.NothingFits); // so it is said that the path is wrong
    }

    [Fact]
    public void Others_that_look_like_it_follow_and_the_quite_different_do_not()
    {
        var near = Near(User + @"\Dokumenter\Studie\P2\raport.pdf");

        Assert.Equal([User + @"\Dokumenter\Studie\P2\rapport.pdf", User + @"\Dokumenter\Studie\P2\rapport v2.pdf"], near.Take(2));
        Assert.DoesNotContain(User + @"\Dokumenter\Studie\P2\noter.txt", near);
    }

    /// <summary>The way there is quite wrong, but the name is known in the index.</summary>
    [Theory]
    [InlineData(User + @"\Dokumenter\lejekontrakt.pdf", Desktop + @"\Arkiv\lejekontrakt.pdf")]
    [InlineData(User + @"\Skrivebord\GitHub\madplan", Desktop + @"\GitHub\madplan")]
    [InlineData(User + @"\Skrivebord\GitHub\madplna", Desktop + @"\GitHub\madplan")]
    [InlineData(@"D:\GitHub\madplan\README.md", Desktop + @"\GitHub\madplan\README.md")]
    [InlineData(User + @"\Skrivebord\GitHub\madplan\docs", Desktop + @"\GitHub\madplan\docs")]
    [InlineData(User + @"\Desktop\lejekontrakt", Desktop + @"\Arkiv\lejekontrakt.pdf")]
    public void Something_that_has_moved_is_found_where_it_is_now(string typed, string now) => Assert.Equal(now, Near(typed)[0]);

    [Fact]
    public void When_nothing_looks_like_it_the_path_is_followed_as_far_as_it_goes()
    {
        var hit = Assert.Single(Find(User + @"\Dokumenter\Studie\kvartalsregnskab\2019")!.Hits);

        Assert.Equal(User + @"\Dokumenter\Studie", hit.Entry.Path);
        Assert.Equal("Så langt findes stien", hit.Reason);
    }

    /// <summary>A "docs" somewhere else says nothing about a file that is not in it.</summary>
    [Fact]
    public void A_folder_with_a_name_from_the_way_is_not_an_answer_in_itself()
    {
        Assert.Empty(Near(@"D:\docs\kvartalsregnskab.xlsx"));
        Assert.Empty(Near(@"D:\"));
    }

    [Fact]
    public void A_piece_of_a_path_is_found_wherever_it_is()
    {
        var hits = Find(@"Studie\P2")!.Hits;

        Assert.Equal(User + @"\Dokumenter\Studie\P2", hits[0].Entry.Path);
        Assert.Equal(1, hits[0].Fit);
        Assert.Null(Find(@"hverken\eller"));
    }

    /// <summary>Every project has a README.md. The way to it says which one was meant.</summary>
    [Fact]
    public void Among_many_with_the_same_name_the_one_that_shares_the_way_comes_first()
    {
        for (var i = 0; i < 300; i++)
        {
            _disk.Add($@"C:\Arkiv\projekt{i}\README.md");
        }

        Assert.Equal(Desktop + @"\GitHub\madplan\README.md", Near(User + @"\Skrivebord\GitHub\madplan\README.md")[0]);
    }

    [Fact]
    public void What_the_index_still_knows_but_the_disk_does_not_is_left_out()
    {
        _disk.Gone.Add(Desktop + @"\Arkiv\lejekontrakt.pdf");

        Assert.DoesNotContain(Desktop + @"\Arkiv\lejekontrakt.pdf", Near(User + @"\Dokumenter\lejekontrakt.pdf"));
    }

    [Fact]
    public void A_folder_that_cannot_be_read_is_passed_over()
    {
        _disk.Locked.Add(User + @"\Dokumenter\Studie\P2");

        Assert.Equal(User + @"\Dokumenter\Studie\P2", Near(User + @"\Dokumenter\Studie\P2\zzz.pdf")[0]);
    }

    [Fact]
    public void The_same_file_keeps_its_number_so_its_row_stays_while_the_user_types()
    {
        Assert.Equal(Find(User + @"\Billeder\feri.jpg")!.Hits[0].Entry.Id, Find(User + @"\Billeder\ferie.jpg")!.Hits[0].Entry.Id);
    }

    [Fact]
    public void Enter_opens_a_right_path_and_claude_never_sees_it() => UiThread.Run(async () =>
    {
        var (search, host, questions) = Field();
        search.Question = User + @"\Dokumenter\Studie";
        await search.EnterAsync(); // before the pause after typing is over

        Assert.Equal([User + @"\Dokumenter\Studie"], host.Opened);
        Assert.False(search.CanAskClaude);
        Assert.Empty(questions.Asked);
    });

    [Fact]
    public void Enter_on_a_wrong_path_opens_nothing_but_shows_the_nearest() => UiThread.Run(async () =>
    {
        var (search, host, questions) = Field();
        search.Question = User + @"\Dokumenter\Studie\P2\raport.pdf";
        await search.EnterAsync();

        Assert.Empty(host.Opened);
        Assert.Empty(questions.Asked);
        Assert.True(search.IsUnsure);
        Assert.Equal("Den sti findes ikke. Det her ligner mest:", search.UnsureText);
        Assert.Equal("rapport.pdf", search.Hits[0].Name);
        Assert.Equal("", search.Summary); // folders are not files

        search.MoveDown();
        await search.EnterAsync();
        Assert.Equal([User + @"\Dokumenter\Studie\P2\rapport.pdf"], host.Opened);

        search.Question = "kontrakt";
        await search.Idle;
        Assert.StartsWith("Jeg fandt ikke noget", search.UnsureText, StringComparison.Ordinal);
        Assert.True(search.CanAskClaude);
    });

    [Fact]
    public void A_question_that_only_has_a_backslash_in_it_is_still_a_question() => UiThread.Run(async () =>
    {
        var (search, _, questions) = Field();
        questions.Expect(@"hverken\eller").SetResult(new(Make.Result("x", 1), true, "Fordi.", 1, null));
        search.Question = @"hverken\eller";
        await search.EnterAsync();

        Assert.Single(questions.Asked);
        Assert.True(search.HasBest);
    });

    [Fact]
    public void The_path_field_offers_the_nearest_and_goes_there() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var main = setup.Main;
        main.Go(Location.Folder(DemoSetup.User + @"\Documents\GitHub"));
        main.EditPathCommand.Execute(null);
        main.PathInput = "madplen";
        await main.CommitPathCommand.ExecuteAsync(null);

        Assert.True(main.IsEditingPath);
        Assert.NotNull(main.PathError);
        var guess = main.PathGuesses[0];
        Assert.Equal(DemoSetup.User + @"\Documents\GitHub\madplan", guess.Entry.Path);

        main.TakePathGuessCommand.Execute(guess);
        Assert.False(main.IsEditingPath);
        Assert.Equal(guess.Entry.Path, main.Current.Path);
    });

    private (SearchViewModel Search, FakeHost Host, FakeSearch Questions) Field()
    {
        var (host, questions) = (new FakeHost(), new FakeSearch());
        return (new SearchViewModel(questions, new FakeAssistant(), host, Create(), TimeSpan.FromMilliseconds(1)), host, questions);
    }

    /// <summary>Files in memory. As the index, it knows every one of them by name.</summary>
    private sealed class FakeDisk : IFolderSource
    {
        private readonly Dictionary<string, FolderItem> _items = new(StringComparer.OrdinalIgnoreCase);

        public FakeDisk(params string[] files) => Array.ForEach(files, Add);

        public IReadOnlyList<FileEntry> Known => [.. _items.Values.Select((item, i) => new FileEntry(
            i, item.Path, item.Name, Path.GetDirectoryName(item.Path) ?? "", "", item.IsFolder ? FileKind.Folder : FileKind.Other, 1, default, default, ContentState.NotApplicable))];

        public HashSet<string> Gone { get; } = [];

        public HashSet<string> Locked { get; } = [];

        public IReadOnlyList<FolderItem> Read(string folder, CancellationToken cancellationToken = default) =>
            Locked.Contains(folder) ? throw new UnauthorizedAccessException()
            : _items.ContainsKey(folder) ? [.. _items.Values.Where(item => string.Equals(Path.GetDirectoryName(item.Path), Path.TrimEndingDirectorySeparator(folder), StringComparison.OrdinalIgnoreCase) || (folder == @"C:\" && Path.GetDirectoryName(item.Path) == folder))]
            : throw new DirectoryNotFoundException();

        public void Add(string file)
        {
            _items[file] = Item(file, isFolder: false);
            for (var folder = Path.GetDirectoryName(file); folder is not null; folder = Path.GetDirectoryName(folder))
            {
                _items[folder] = Item(folder, isFolder: true);
            }
        }

        public PathKind Look(string path) => Gone.Contains(path) || !_items.TryGetValue(path, out var item) ? PathKind.Missing : item.IsFolder ? PathKind.Folder : PathKind.File;

        public IReadOnlyList<DriveItem> Drives() => [];

        public IDisposable Watch(string folder, Action changed) => throw new NotSupportedException();

        private static FolderItem Item(string path, bool isFolder) => new(path, Path.GetFileName(path) is { Length: > 0 } name ? name : path, isFolder, 1, default, false, false);
    }
}
