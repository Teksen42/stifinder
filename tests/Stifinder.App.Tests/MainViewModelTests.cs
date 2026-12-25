using Stifinder.App.Navigation;
using Stifinder.App.ViewModels;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.App.Tests;

public sealed class MainViewModelTests
{
    private const string GitHub = DemoSetup.User + @"\Documents\GitHub";

    [Fact]
    public void A_screen_reader_hears_no_class_names_in_the_lists() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var main = setup.Main;
        await main.StartAsync(new(StartMode.Window));
        await Wait.Until(() => main.Home.Projects.Count > 0 && main.Home.RecentFiles.Count > 0);
        main.Go(Location.Folder(GitHub));
        await main.Folder.Idle;
        main.Go(Location.Tidy(DemoSetup.User + @"\Downloads"));
        await main.Tidy.Idle;

        object[] rows = [.. main.Tidy.Rows, .. main.Tidy.History, .. main.Sidebar.Items, .. main.Home.Projects, .. main.Home.RecentFiles, .. main.Home.Folders, .. main.Crumbs, .. main.Settings.IndexedFolders, .. main.Settings.Models, .. main.Settings.Hotkeys];

        Assert.All(rows, row => Assert.DoesNotMatch("Stifinder\\.|[{]", row.ToString()!));
        Assert.NotEmpty(main.Home.Projects);
        Assert.NotEmpty(main.Tidy.Rows);
        Assert.NotEmpty(main.Tidy.History);
    });

    [Fact]
    public void An_interrupted_tidy_up_is_on_the_front_page_from_the_start_until_it_is_closed() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        setup.Tidy.Interrupt(1);
        var main = setup.Main;

        await main.StartAsync(new(StartMode.Window));
        await Wait.Until(() => main.Tidy.HasInterrupted);

        Assert.Equal(Page.Home, main.Page);
        Assert.False(main.Toast.IsShown);
        Assert.StartsWith("Oprydningen i Overførsler blev afbrudt, og Stifinder ved ikke, hvor", main.Tidy.Interrupted[0].ToString(), StringComparison.Ordinal);

        main.Tidy.CloseNoteCommand.Execute(main.Tidy.Interrupted[0]);
        main.Go(Location.Tidy());
        Assert.False(main.Tidy.HasInterrupted);
        Assert.Equal(["demo-3"], setup.Parts.State.Current.ClosedTidyNotes);
        Assert.Contains(main.Tidy.History, row => row.JournalId == "demo-3" && !row.IsUndone);
    });

    [Fact]
    public void A_quick_look_works_right_after_the_tidy_up_page() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var main = setup.Main;
        main.Go(Location.Tidy(DemoSetup.User + @"\Downloads"));
        await main.Tidy.Idle;
        main.Preview.ToggleQuick();
        Assert.False(main.Preview.IsQuickOpen); // there is no file to look at on that page

        main.Go(Location.Folder(GitHub + @"\boligradar"));
        await main.Folder.Idle;
        main.Folder.SetSelection([main.Folder.Items.First(item => item.Name == "README.md")]);
        main.Preview.ToggleQuick();

        Assert.True(main.Preview.IsQuickOpen);
        Assert.EndsWith("README.md", main.Preview.Subject!.Path, StringComparison.Ordinal);
    });

    [Fact]
    public void Typing_goes_to_the_hits_and_an_empty_field_goes_back() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var main = setup.Main;
        main.Go(Location.Folder(GitHub));

        main.Search.Question = "k";
        main.Search.Question = "kontrakt";
        await main.Search.Idle;
        Assert.Equal(Page.Search, main.Page);
        Assert.NotEmpty(main.Search.Hits);

        main.Search.Question = "";
        Assert.Equal(Page.Folder, main.Page);
        Assert.Equal(GitHub, main.Current.Path);
    });

    [Fact]
    public void Back_from_a_folder_finds_the_same_search_again() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var main = setup.Main;
        main.Search.Question = "kontrakt";
        await main.Search.Idle;
        var hits = main.Search.Hits.ToList();
        main.Search.MoveDown();

        main.Search.ShowInFolderCommand.Execute(null);
        await main.Folder.Idle;
        Assert.Equal(Page.Folder, main.Page);
        Assert.Equal("", main.Search.Question);
        main.BackCommand.Execute(null);

        Assert.Equal(Page.Search, main.Page);
        Assert.Equal("kontrakt", main.Search.Question);
        Assert.Equal(hits, main.Search.Hits);
        main.BackCommand.Execute(null);
        Assert.Equal(Page.Home, main.Page);
    });

    [Fact]
    public void Up_marks_the_folder_the_user_came_from() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var main = setup.Main;
        SelectionRequest? request = null;
        main.Folder.SelectionRequested += (_, e) => request = e;
        main.Go(Location.Folder(GitHub + @"\madplan"));
        await main.Folder.Idle;

        main.UpCommand.Execute(null);
        await main.Folder.Idle;

        Assert.Equal(GitHub, main.Folder.Folder);
        Assert.Equal("madplan", Assert.Single(request!.Items).Name);
    });

    [Fact]
    public void Going_back_marks_what_was_marked_before() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var main = setup.Main;
        SelectionRequest? request = null;
        main.Folder.SelectionRequested += (_, e) => request = e;
        main.Go(Location.Folder(GitHub));
        await main.Folder.Idle;
        var chosen = main.Folder.Items.Single(item => item.Name == "skakmotor");
        main.Folder.SetSelection([chosen]);
        main.Open(chosen.Path);
        await Wait.Until(() => main.Folder.Folder == chosen.Path);
        await main.Folder.Idle;

        main.BackCommand.Execute(null);
        await main.Folder.Idle;

        Assert.Equal("skakmotor", Assert.Single(request!.Items).Name);
    });

    [Fact]
    public void The_path_field_goes_there_or_says_why_not() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var main = setup.Main;
        main.Go(Location.Folder(GitHub));
        main.EditPathCommand.Execute(null);
        Assert.Equal(GitHub, main.PathInput);

        main.PathInput = @"C:\findes ikke";
        await main.CommitPathCommand.ExecuteAsync(null);
        Assert.True(main.IsEditingPath);
        Assert.NotNull(main.PathError);

        main.PathInput = "madplan";
        Assert.Null(main.PathError);
        await main.CommitPathCommand.ExecuteAsync(null);
        Assert.False(main.IsEditingPath);
        Assert.Equal(GitHub + @"\madplan", main.Current.Path);
        Assert.Equal(["GitHub", "madplan"], main.Crumbs.Select(crumb => crumb.Name));
    });

    [Fact]
    public void Escape_closes_the_path_field_before_the_search() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup();
        var main = setup.Main;
        main.Go(Location.Folder(GitHub));
        main.EditPathCommand.Execute(null);

        main.Escape();

        Assert.False(main.IsEditingPath);
        Assert.Equal(Page.Folder, main.Page);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(StartMode.Window, GitHub, "Folder", GitHub)]
    [InlineData(StartMode.ShowItem, GitHub + @"\madplan", "Folder", GitHub)]
    [InlineData(StartMode.Tidy, DemoSetup.User + @"\Downloads", "Tidy", DemoSetup.User + @"\Downloads")]
    [InlineData(StartMode.Window, null, "Home", null)]
    public void A_start_goes_where_it_was_asked_to(StartMode mode, string? path, string page, string? expected) => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();

        await setup.Main.StartAsync(new StartArguments(mode, path));
        await Wait.Until(() => setup.Main.Page.ToString() == page);

        Assert.Equal(expected, setup.Main.Current.Path);
    });

    /// <summary>Otherwise every search is just empty, and it looks as if the files are gone.</summary>
    [Fact]
    public void An_index_that_cannot_start_is_told() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var paths = setup.Parts.Services.Paths;
        Directory.CreateDirectory(paths.IndexDatabase); // so no file can be made there
        await using var index = new FileIndexer(paths, () => new AppSettings());
        using var main = new MainViewModel(setup.Parts with { Services = setup.Parts.Services with { Index = index } }, setup.Shell, action => action());

        await main.StartIndexAsync();

        Assert.StartsWith("Søgningen kunne ikke starte.", main.Toast.Message, StringComparison.Ordinal);
    });

    [Fact]
    public void Lost_settings_are_told_because_they_say_which_folders_are_held_out() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        await setup.Main.StartIndexAsync();
        Assert.False(setup.Main.Toast.IsShown);

        File.WriteAllText(setup.Parts.Services.Paths.SettingsFile, "{");
        File.WriteAllText(setup.Parts.Services.Paths.SettingsFile + ".kopi", "{");
        setup.Settings.Load();
        await setup.Main.StartIndexAsync();

        Assert.StartsWith("Dine indstillinger kunne ikke læses", setup.Main.Toast.Message, StringComparison.Ordinal);
        setup.Main.Toast.ActCommand.Execute(null);
        Assert.Equal(Page.Settings, setup.Main.Page);
    });

    [Fact]
    public void Something_that_is_gone_is_told() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();

        setup.Main.Open(DemoSetup.User + @"\Downloads\væk.pdf");

        await Wait.Until(() => setup.Main.Toast.IsShown);
        Assert.Equal("“væk.pdf” findes ikke længere.", setup.Main.Toast.Message);
        Assert.Equal(Page.Home, setup.Main.Page);
    });

    [Fact]
    public void The_front_page_has_projects_and_the_latest_files_but_not_code() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();

        await setup.Main.Home.LoadAsync();

        Assert.Equal("boligradar", setup.Main.Home.Projects[0].Name);
        Assert.Equal(8, setup.Main.Home.RecentFiles.Count);
        Assert.DoesNotContain(setup.Main.Home.RecentFiles, file => file.Name.EndsWith(".slnx", StringComparison.Ordinal));
    });

    [Fact]
    public void The_index_line_counts_in_danish_and_goes_away() => Assert.Equal(
        ["Læser 1.240 af 3.800 filer", "Kigger mapperne igennem, 512 filer indtil nu", null],
        [
            HomeViewModel.Describe(new IndexProgress(5000, 1240, 3800, true, null)),
            HomeViewModel.Describe(new IndexProgress(512, 0, 0, true, null)),
            HomeViewModel.Describe(new IndexProgress(5000, 3800, 3800, false, DateTime.UtcNow)),
        ]);
}
