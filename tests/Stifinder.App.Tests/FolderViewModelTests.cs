using Stifinder.App.Demo;
using Stifinder.App.Files;
using Stifinder.App.ViewModels;

namespace Stifinder.App.Tests;

public sealed class FolderViewModelTests
{
    private const string Projects = DemoSetup.User + @"\Documents\Studie\Projekter";
    private const string Downloads = DemoSetup.User + @"\Downloads";

    private static string[] Names(FolderViewModel folder) => [.. folder.Items.Select(item => item.Name)];

    private static FolderItemViewModel Row(FolderViewModel folder, string name) => folder.Items.Single(item => item.Name == name);

    private static void Add(DemoWorld world, string path) => world.Add(new DemoNode(path, false, 1000, DateTime.UtcNow));

    [Fact]
    public void Folders_come_first_and_numbers_are_sorted_as_numbers() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        Add(setup.World, Projects + @"\a.txt");
        var folder = setup.Main.Folder;

        await folder.OpenAsync(Projects);

        Assert.Equal(["P1 Vejrstation", "P2 Lektiecafé", "P3 Bookingsystem", "P10 Kladde", "a.txt"], Names(folder));
        Assert.Equal("5 elementer", folder.StatusText);
        Assert.False(folder.IsLoading);
    });

    [Fact]
    public void Hidden_files_are_off_until_they_are_asked_for_and_the_marked_row_stays_marked() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        SelectionRequest? request = null;
        folder.SelectionRequested += (_, e) => request = e;
        await folder.OpenAsync(DemoSetup.User + @"\Desktop");
        Assert.DoesNotContain("desktop.ini", Names(folder));
        folder.SetSelection([folder.Items[0]]);
        var marked = folder.Items[0].Path;

        folder.ShowHidden = true;

        Assert.Contains("desktop.ini", Names(folder));
        Assert.Equal([marked], request!.Items.Select(item => item.Path));
    });

    [Fact]
    public void A_file_that_arrives_shows_up_by_itself_and_the_other_rows_stay() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        await folder.OpenAsync(Downloads);
        var (rows, first) = (folder.Items, folder.Items[0]);
        folder.SetSelection([first]);

        setup.World.CopyInto([DemoSetup.User + @"\Desktop\Indkøbsliste.txt"], Downloads, 0);

        await Wait.Until(() => Names(folder).Contains("Indkøbsliste.txt"));
        Assert.Same(rows, folder.Items);
        Assert.Same(first, folder.Items[0]);
        Assert.Equal([first], folder.Selection);
    });

    [Fact]
    public void The_list_does_not_change_under_a_name_that_is_being_written() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        await folder.OpenAsync(Projects);
        folder.SetSelection([folder.Items[0]]);
        folder.RenameCommand.Execute(null);

        setup.World.CreateFolder(Projects, "P0");
        await Task.Delay(500);

        Assert.DoesNotContain("P0", Names(folder));
    });

    [Fact]
    public void A_new_name_moves_the_row_and_asks_for_it_to_be_marked() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        SelectionRequest? request = null;
        folder.SelectionRequested += (_, e) => request = e;
        await folder.OpenAsync(Projects);
        var row = Row(folder, "P1 Vejrstation");
        folder.SetSelection([row]);
        folder.RenameCommand.Execute(null);
        Assert.Equal("P1 Vejrstation", row.NewName);

        row.NewName = "  P11 Vejrstation ";
        await folder.CommitRenameAsync(row);

        Assert.Equal("P11 Vejrstation", Names(folder)[^1]);
        Assert.Equal("P11 Vejrstation", Assert.Single(request!.Items).Name);
    });

    [Fact]
    public void A_name_that_is_taken_is_refused_with_a_message_and_nothing_changes() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        await folder.OpenAsync(Projects);
        var row = Row(folder, "P1 Vejrstation");
        folder.SetSelection([row]);
        folder.RenameCommand.Execute(null);

        row.NewName = "P10 Kladde";
        await folder.CommitRenameAsync(row);

        Assert.Contains("P1 Vejrstation", Names(folder));
        Assert.True(setup.Main.Toast.IsShown);
        Assert.Contains("P10 Kladde", setup.Main.Toast.Message, StringComparison.Ordinal);
    });

    [Fact]
    public void A_cancelled_or_empty_name_changes_nothing() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        await folder.OpenAsync(Projects);
        var before = Names(folder);
        var row = folder.Items[0];
        folder.SetSelection([row]);

        folder.RenameCommand.Execute(null);
        row.NewName = "noget andet";
        FolderViewModel.CancelRename(row);
        await folder.CommitRenameAsync(row);
        folder.RenameCommand.Execute(null);
        row.NewName = "  ";
        await folder.CommitRenameAsync(row);

        Assert.Equal(before, Names(folder));
    });

    [Fact]
    public void Cut_rows_fade_until_they_are_pasted_somewhere_else() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        await folder.OpenAsync(Downloads);
        var row = Row(folder, "CV udkast.docx");
        folder.SetSelection([row]);

        folder.CutCommand.Execute(null);
        Assert.True(row.IsFaded);
        await folder.OpenAsync(Projects);
        await folder.PasteCommand.ExecuteAsync(null);

        Assert.Contains("CV udkast.docx", Names(folder));
        Assert.False(Row(folder, "CV udkast.docx").IsFaded);
        Assert.Null(setup.World.Find(Downloads + @"\CV udkast.docx"));
        Assert.Null(setup.Clipboard.Get());
    });

    [Fact]
    public void A_copy_in_the_same_folder_gets_a_free_name() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        await folder.OpenAsync(Downloads);
        folder.SetSelection([Row(folder, "CV udkast.docx")]);

        folder.CopyCommand.Execute(null);
        await folder.PasteCommand.ExecuteAsync(null);

        Assert.Contains("CV udkast.docx", Names(folder));
        Assert.Contains("CV udkast (2).docx", Names(folder));
    });

    [Fact]
    public void A_folder_cannot_be_dropped_into_itself() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        await folder.OpenAsync(Projects);
        var path = folder.Items[0].Path;

        await folder.DropAsync([path], path, move: true);

        Assert.NotNull(setup.World.Find(path));
        Assert.Contains("sig selv", setup.Main.Toast.Message, StringComparison.Ordinal);
    });

    [Fact]
    public void A_new_folder_is_ready_to_be_named() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        await folder.OpenAsync(Projects);

        await folder.NewFolderCommand.ExecuteAsync(null);

        Assert.True(Row(folder, "Ny mappe").IsRenaming);
    });

    [Fact]
    public void A_folder_that_is_gone_is_said_calmly_and_can_come_back() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        await folder.OpenAsync(DemoSetup.User + @"\Findes ikke");
        Assert.Equal("Mappen findes ikke længere. Den er måske flyttet eller har fået et andet navn.", folder.Error);
        Assert.Empty(folder.Items);

        setup.World.CreateFolder(DemoSetup.User, "Findes ikke");
        await folder.RefreshAsync();

        Assert.Null(folder.Error);
        Assert.True(folder.IsEmpty);
    });

    [Fact]
    public void Only_the_last_of_two_quick_folders_is_shown() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;

        var first = folder.OpenAsync(Downloads);
        var second = folder.OpenAsync(Projects);
        await Task.WhenAll(first, second);

        Assert.Equal(Projects, folder.Folder);
        Assert.Equal(4, folder.Items.Count);
        Assert.Null(folder.Error);
    });

    [Fact]
    public void Opening_very_many_files_at_once_is_stopped() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        await folder.OpenAsync(Downloads);
        folder.SetSelection([.. folder.Items]);

        folder.OpenSelectedCommand.Execute(null);

        Assert.Empty(setup.Told);
        Assert.Contains("for mange", setup.Main.Toast.Message, StringComparison.Ordinal);
    });

    [Fact]
    public void The_keyboard_is_ready_in_the_list_after_every_arrival() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        var requests = new List<SelectionRequest>();
        folder.SelectionRequested += (_, e) => requests.Add(e);

        await folder.OpenAsync(Downloads);
        await folder.RefreshAsync();

        var request = Assert.Single(requests);
        Assert.True(request.Focus);
        Assert.Empty(request.Items);
    });

    [Fact]
    public void After_the_bin_the_keyboard_is_at_the_next_row_but_nothing_is_marked() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var folder = setup.Main.Folder;
        SelectionRequest? request = null;
        folder.SelectionRequested += (_, e) => request = e;
        await folder.OpenAsync(Projects);
        folder.SetSelection([folder.Items[1]]);

        await folder.RecycleCommand.ExecuteAsync(null);

        Assert.Equal(["P1 Vejrstation", "P3 Bookingsystem", "P10 Kladde"], Names(folder));
        Assert.Empty(request!.Items);
        Assert.Equal("P3 Bookingsystem", request.At?.Name);
    });

    [Fact]
    public void Another_sorting_is_remembered_by_the_window() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        await setup.Main.Folder.OpenAsync(Downloads);

        setup.Main.Folder.SortBy(SortColumn.Size);

        var sizes = setup.Main.Folder.Items.Where(item => !item.IsFolder).Select(item => item.Item.Size).ToList();
        Assert.Equal(sizes.OrderDescending(), sizes);
        Assert.Equal(SortColumn.Size, setup.Parts.State.Current.SortColumn);
    });

    [Fact]
    public void A_real_folder_with_thousands_of_files_opens_and_follows_along() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        var root = Directory.CreateTempSubdirectory("stifinder-mange-").FullName;
        try
        {
            for (var i = 0; i < 3000; i++)
            {
                File.WriteAllBytes(Path.Combine(root, $"fil {i}.txt"), []);
            }

            using var folder = new FolderViewModel(new DiskFolderSource(), setup.Main.Actions, setup.Main);
            await folder.OpenAsync(root);
            Assert.Equal(3000, folder.Items.Count);
            Assert.Equal(["fil 0.txt", "fil 1.txt", "fil 2.txt"], Names(folder)[..3]);

            File.Delete(Path.Combine(root, "fil 1.txt"));

            await Wait.Until(() => folder.Items.Count == 2999);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    });
}
