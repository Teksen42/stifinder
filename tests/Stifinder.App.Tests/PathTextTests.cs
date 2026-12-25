using Stifinder.App.Navigation;
using Stifinder.Core.Settings;

namespace Stifinder.App.Tests;

public sealed class PathTextTests
{
    private static readonly HashSet<string> Folders = new(StringComparer.OrdinalIgnoreCase)
    {
        @"C:\", @"C:\Users", @"C:\Users\alma", @"C:\Users\alma\Dokumenter", @"C:\Users\alma\Dokumenter\Studie", @"\\server\deling",
    };

    private static readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase) { @"C:\Users\alma\Dokumenter\cv.pdf" };

    private static readonly KnownFolder[] Roots =
    [
        new("OneDrive", @"C:\Users\alma"),
        new("Dokumenter", @"C:\Users\alma\Dokumenter"),
    ];

    private static PathKind Look(string path) =>
        Folders.Contains(path) ? PathKind.Folder : Files.Contains(path) ? PathKind.File : PathKind.Missing;

    private static PathTarget Resolve(string text, string? current = null) => PathText.Resolve(text, current, Look);

    [Theory]
    [InlineData(@"C:\Users\alma\Dokumenter")]
    [InlineData(@"  C:\Users\alma\Dokumenter\  ")]
    [InlineData("\"C:\\Users\\alma\\Dokumenter\"")]
    [InlineData("C:/Users/alma/Dokumenter/")]
    [InlineData(@"C:\Users\alma\Dokumenter\Studie\..")]
    [InlineData("file:///C:/Users/alma/Dokumenter")]
    public void Folder_is_found_however_it_is_written(string text)
    {
        var target = Resolve(text);

        Assert.Null(target.Error);
        Assert.Equal(@"C:\Users\alma\Dokumenter", target.Folder);
    }

    [Theory]
    [InlineData("C:")]
    [InlineData(@"C:\")]
    [InlineData("c:/")]
    public void A_drive_keeps_its_slash(string text) => Assert.Equal(@"C:\", Resolve(text).Folder, ignoreCase: true);

    [Fact]
    public void A_file_opens_its_folder_with_the_file_selected()
    {
        var target = Resolve(@"C:\Users\alma\Dokumenter\cv.pdf");

        Assert.Equal(@"C:\Users\alma\Dokumenter", target.Folder);
        Assert.Equal(@"C:\Users\alma\Dokumenter\cv.pdf", target.Select);
    }

    [Fact]
    public void A_name_on_its_own_is_looked_up_from_the_current_folder() =>
        Assert.Equal(@"C:\Users\alma\Dokumenter\Studie", Resolve("Studie", @"C:\Users\alma\Dokumenter").Folder);

    [Fact]
    public void Variables_are_filled_in()
    {
        Environment.SetEnvironmentVariable("STIFINDER_TEST_MAPPE", @"C:\Users\alma");
        Assert.Equal(@"C:\Users\alma\Dokumenter", Resolve(@"%STIFINDER_TEST_MAPPE%\Dokumenter").Folder);
    }

    [Theory]
    [InlineData(@"C:\findes\ikke")]
    [InlineData("vrøvl")]
    [InlineData("C:\\a\0b")]
    [InlineData("")]
    public void What_is_not_there_gives_a_message_and_no_folder(string text)
    {
        var target = Resolve(text);

        Assert.Null(target.Folder);
        Assert.False(string.IsNullOrWhiteSpace(target.Error));
    }

    [Fact]
    public void Crumbs_start_at_the_nearest_known_folder_and_keep_the_rest_for_the_menu()
    {
        var crumbs = PathText.Crumbs(@"C:\Users\alma\Dokumenter\Studie\P2", Roots);

        Assert.Equal(["Dokumenter", "Studie", "P2"], crumbs.Where(c => !c.IsAbove).Select(c => c.Name));
        Assert.Equal(["C:", "Users", "OneDrive"], crumbs.Where(c => c.IsAbove).Select(c => c.Name));
        Assert.Equal(@"C:\Users\alma\Dokumenter\Studie", crumbs[^2].Path);
        Assert.True(crumbs[^1].IsLast);
    }

    [Fact]
    public void Crumbs_outside_the_known_folders_start_at_the_drive()
    {
        var crumbs = PathText.Crumbs(@"D:\Spil\Gemt", Roots);

        Assert.Equal(["D:", "Spil", "Gemt"], crumbs.Select(c => c.Name));
        Assert.Equal(@"D:\", crumbs[0].Path);
        Assert.DoesNotContain(crumbs, c => c.IsAbove);
    }

    [Fact]
    public void A_name_that_only_begins_like_a_known_folder_is_not_inside_it() =>
        Assert.DoesNotContain(PathText.Crumbs(@"C:\Users\alma\Dokumenter2", [Roots[1]]), c => c.Name == "Dokumenter");

    [Fact]
    public void Crumbs_work_on_a_network_share()
    {
        var crumbs = PathText.Crumbs(@"\\server\deling\Fælles", []);

        Assert.Equal([@"\\server\deling", "Fælles"], crumbs.Select(c => c.Name));
    }

    [Theory]
    [InlineData(@"C:\Users\alma", @"C:\Users")]
    [InlineData(@"C:\Users", @"C:\")]
    [InlineData(@"C:\", null)]
    [InlineData(@"\\server\deling", null)]
    public void Parent_stops_at_the_top(string path, string? expected) => Assert.Equal(expected, PathText.Parent(path));

    [Fact]
    public void Friendly_path_reads_like_the_crumbs() =>
        Assert.Equal("Dokumenter › Studie › P2", PathText.Friendly(@"C:\Users\alma\Dokumenter\Studie\P2", Roots));
}
