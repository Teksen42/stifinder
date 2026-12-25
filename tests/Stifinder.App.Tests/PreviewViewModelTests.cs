using Stifinder.App.Files;
using Stifinder.App.Navigation;
using Stifinder.App.ViewModels;
using Stifinder.Core.Model;

namespace Stifinder.App.Tests;

public sealed class PreviewViewModelTests
{
    private const string Downloads = DemoSetup.User + @"\Downloads";

    [Fact]
    public void The_panel_follows_what_is_chosen_in_the_folder() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var (main, preview) = (setup.Main, setup.Main.Preview);
        main.Go(Location.Folder(Downloads));
        await main.Folder.Idle;

        // Nothing chosen: the folder itself.
        Assert.Equal(Downloads, preview.Subject!.Path);
        Assert.Equal("Overførsler", preview.Subject.Name);

        var file = main.Folder.Items.First(item => !item.IsFolder);
        main.Folder.SetSelection([file]);
        Assert.Equal(file.Path, preview.Subject!.Path);
        Assert.Equal(file.SizeText, preview.Subject.SizeText);

        main.Folder.SetSelection([.. main.Folder.Items.Take(3)]);
        Assert.Null(preview.Subject);
        Assert.StartsWith("3 af ", preview.Message, StringComparison.Ordinal);

        main.Go(Location.Settings);
        Assert.Null(preview.Subject);
        Assert.False(preview.ShowsPanel);
    });

    [Fact]
    public void The_panel_follows_the_hits() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var (main, preview) = (setup.Main, setup.Main.Preview);
        main.Search.Question = "kontrakt";
        await main.Search.Idle;

        Assert.Equal(main.Search.Hits[0].Path, preview.Subject!.Path);

        main.Search.MoveDown();
        main.Search.MoveDown();
        Assert.Equal(main.Search.Hits[1].Path, preview.Subject!.Path);

        main.Search.Question = "blæksprutte opskrift";
        await main.Search.Idle;
        Assert.Null(preview.Subject);
    });

    [Fact]
    public void The_panel_needs_room_and_remembers_that_it_was_closed() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var (main, preview) = (setup.Main, setup.Main.Preview);
        main.Go(Location.Folder(Downloads));
        await main.Folder.Idle;
        Assert.False(preview.ShowsPanel);

        preview.HasRoom = true;
        Assert.True(preview.ShowsPanel);

        preview.TogglePanelCommand.Execute(null);
        Assert.False(preview.ShowsPanel);
        Assert.True(setup.Parts.State.Current.PreviewClosed);

        preview.TogglePanelCommand.Execute(null);
        Assert.True(preview.ShowsPanel);
        Assert.False(setup.Parts.State.Current.PreviewClosed);
    });

    [Fact]
    public void Space_opens_a_quick_look_that_follows_the_arrows_and_escape_closes_it() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var (main, preview) = (setup.Main, setup.Main.Preview);
        main.Go(Location.Folder(Downloads));
        await main.Folder.Idle;

        preview.ToggleQuick();
        Assert.False(preview.IsQuickOpen); // nothing is chosen

        main.Folder.SetSelection([main.Folder.Items[0]]);
        preview.ToggleQuick();
        main.Folder.SetSelection([main.Folder.Items[1]]);
        Assert.True(preview.IsQuickOpen);
        Assert.Equal(main.Folder.Items[1].Path, preview.Subject!.Path);

        main.Escape();
        Assert.False(preview.IsQuickOpen);
        Assert.Equal(Page.Folder, main.Page);

        preview.ToggleQuick();
        preview.ToggleQuick();
        Assert.False(preview.IsQuickOpen);

        preview.ToggleQuick();
        main.Folder.SetSelection([]);
        Assert.False(preview.IsQuickOpen); // it was recycled or moved away
    });

    [Fact]
    public void A_quick_look_does_not_survive_a_new_place_or_a_new_question() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var (main, preview) = (setup.Main, setup.Main.Preview);
        main.Go(Location.Folder(Downloads));
        await main.Folder.Idle;
        main.Folder.SetSelection([main.Folder.Items[0]]);
        preview.ToggleQuick();
        main.Go(Location.Home);
        Assert.False(preview.IsQuickOpen);

        main.Search.Question = "kontrakt";
        await main.Search.Idle;
        preview.ToggleQuick();
        Assert.False(preview.IsQuickOpen); // the space belongs to the question until a hit is chosen with the arrows

        main.Search.MoveDown();
        Assert.True(main.Search.IsPicked);
        preview.ToggleQuick();
        Assert.True(preview.IsQuickOpen);

        main.Search.Question = "kontrakter";
        Assert.False(preview.IsQuickOpen);
        Assert.False(main.Search.IsPicked);
    });

    [Fact]
    public void Claudes_pick_does_not_take_the_space_key() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var search = setup.Main.Search;
        search.Question = "find min kontrakt fra novafikt";
        await search.EnterAsync();

        Assert.NotNull(search.Best);
        Assert.Same(search.Best, search.Selected);
        Assert.False(search.IsPicked);
        Assert.Equal(search.Best.Path, setup.Main.Preview.Subject!.Path);
    });

    [Fact]
    public void A_file_is_let_go_of_before_anything_happens_to_it() => UiThread.Run(async () =>
    {
        var log = new List<string>();
        var host = new FakeHost { LetGo = () => log.Add("slip") };
        var clipboard = new Demo.DemoClipboard();
        var shell = new Demo.DemoShell(_ => { });
        var actions = new ItemActions(new LoggingFiles(log), shell, shell, clipboard, shell.Browse, host);

        await actions.RenameAsync(@"C:\a\1.mp3", "2.mp3");
        await actions.PutAsync([@"C:\a\1.mp3"], @"C:\b", move: true);
        await actions.RecycleAsync([@"C:\a\1.mp3"]);
        Assert.Equal(["slip", "omdøb", "slip", "flyt", "slip", "papirkurv"], log);

        // A cut file is moved by whoever pastes it, perhaps Windows' own Stifinder.
        log.Clear();
        actions.Cut([@"C:\a\1.mp3"]);
        Assert.Equal(["slip"], log);

        log.Clear();
        await actions.PutAsync([@"C:\a\1.mp3"], @"C:\b", move: false);
        actions.Copy([@"C:\a\1.mp3"]);
        Assert.Equal(["kopiér"], log);
    });

    [Fact]
    public void Tidying_and_undoing_lets_go_first() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var main = setup.Main;
        var stillThere = new List<bool>();
        main.Go(Location.Tidy(Downloads));
        await main.Tidy.Idle;
        var moved = main.Tidy.Groups[0].Items[0].Item.SourcePath;
        main.Preview.ReleaseRequested += (_, _) => stillThere.Add(setup.World.Find(moved) is not null);

        await main.Tidy.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal([true], stillThere);
        Assert.Null(setup.World.Find(moved));

        await main.Tidy.UndoCommand.ExecuteAsync(null);
        Assert.Equal([true, false], stillThere);
        Assert.NotNull(setup.World.Find(moved));
    });

    [Fact]
    public void A_file_that_changes_is_a_new_subject() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var main = setup.Main;
        main.Go(Location.Folder(Downloads));
        await main.Folder.Idle;
        var file = main.Folder.Items.First(item => !item.IsFolder);
        main.Folder.SetSelection([file]);
        var before = main.Preview.Subject;

        file.Update(file.Item with { Size = file.Item.Size + 1 });
        await main.Folder.RefreshAsync(); // finds the old size again

        Assert.Equal(before, main.Preview.Subject);
        setup.World.Add(new Demo.DemoNode(file.Path, false, 77, DateTime.UtcNow));
        await main.Folder.RefreshAsync();
        Assert.Equal("77 byte", main.Preview.Subject!.SizeText);
    });

    [Fact]
    public void The_nearest_file_is_not_shown_as_if_it_were_the_answer() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var main = setup.Main;

        main.Search.Question = "find min kontrakt fra fjordværk";
        await main.Search.Idle;
        Assert.NotEmpty(main.Search.Hits);
        Assert.Null(main.Preview.Subject);
        Assert.Equal("Vælg en fil for at se den her", main.Preview.Message);

        main.Search.MoveDown();
        Assert.Equal(main.Search.Hits[0].Path, main.Preview.Subject?.Path);
    });

    [Fact]
    public void A_link_in_a_file_is_only_opened_after_a_yes() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var main = setup.Main;

        main.Preview.AskAboutLink(new Uri("https://bank.dk@example.com/side?x=1"));

        Assert.Equal("Linket i filen går til example.com", main.Toast.Message);
        Assert.Empty(setup.Told);

        main.Toast.ActCommand.Execute(null);
        await Wait.Until(() => setup.Told.Count > 0);
        Assert.Contains("example.com", setup.Told[0], StringComparison.Ordinal);
    });

    [Theory]
    [InlineData("https://example.com/", true)]
    [InlineData("http://example.com/", true)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("ms-settings:privacy", false)]
    [InlineData("javascript:alert(1)", false)]
    public void Only_web_pages_go_to_the_browser(string address, bool expected) => Assert.Equal(expected, Platform.Browser.CanOpen(new Uri(address)));

    private sealed class LoggingFiles(List<string> log) : IDesktopFiles
    {
        public string Rename(string path, string newName)
        {
            log.Add("omdøb");
            return path;
        }

        public string CreateFolder(string parent, string name = "Ny mappe") => throw new NotSupportedException();

        public void Move(string source, string target) => throw new NotSupportedException();

        public void Recycle(string path) => throw new NotSupportedException();

        public void RecycleAll(IReadOnlyList<string> paths, nint owner = 0) => log.Add("papirkurv");

        public void CopyInto(IReadOnlyList<string> paths, string targetFolder, nint owner = 0) => log.Add("kopiér");

        public void MoveInto(IReadOnlyList<string> paths, string targetFolder, nint owner = 0) => log.Add("flyt");

        public bool RestoreFromRecycleBin(string originalPath, DateTime recycledAfterUtc) => throw new NotSupportedException();
    }
}
