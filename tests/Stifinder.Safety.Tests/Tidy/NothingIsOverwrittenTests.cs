using Stifinder.Core.Model;
using Stifinder.Fixtures;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Tidy;

public sealed class NothingIsOverwrittenTests : TidyTest
{
    [Fact]
    public async Task A_taken_name_gets_a_number()
    {
        Box.Write("rapport.pdf", "ny");
        Box.Write($"{Target}\\rapport.pdf", "gammel");

        await ExecuteAsync(Move("rapport.pdf"));

        Assert.Equal("ny", File.ReadAllText(Box.In($"{Target}\\rapport (2).pdf")));
    }

    [Fact]
    public async Task The_number_goes_on_when_that_name_is_taken_as_well()
    {
        Box.Write("rapport.pdf", "ny");
        Box.Write($"{Target}\\rapport.pdf", "gammel");
        Box.Write($"{Target}\\rapport (2).pdf", "ældre");

        await ExecuteAsync(Move("rapport.pdf"));

        Assert.Equal("ny", File.ReadAllText(Box.In($"{Target}\\rapport (3).pdf")));
    }

    [Theory]
    [InlineData("rapport.pdf", "rapport.pdf")]
    [InlineData("RAPPORT.PDF", "rapport.pdf")]
    [InlineData("ÆBLER.txt", "æbler.txt")]
    [InlineData("uden endelse", "uden endelse")]
    [InlineData(".skjult", ".skjult")]
    [InlineData("arkiv.tar.gz", "arkiv.tar.gz")]
    public async Task The_file_that_was_there_first_keeps_name_and_content(string moved, string taken)
    {
        Box.Write(moved, "ny");
        Box.Write($"{Target}\\{taken}", "gammel");

        await ExecuteAsync(Move(moved));

        Assert.Equal("gammel", File.ReadAllText(Box.In($"{Target}\\{taken}")));
    }

    [Fact]
    public async Task A_name_with_no_room_for_a_number_is_not_lost()
    {
        ThreeFiles();
        var longest = new string('l', 251) + ".txt";
        Box.Write(longest, "ny");
        Box.Write($"{Target}\\{longest}", "gammel");
        var before = AllContents();

        await ExecuteOrRefuseAsync(Move(longest));

        Assert.Equal(before, AllContents());
    }

    [Fact]
    public async Task A_folder_with_the_files_name_is_not_replaced()
    {
        ThreeFiles();
        Box.Write("bilag", "en fil uden endelse");
        Box.Write($"{Target}\\bilag\\inde i mappen.txt", "inde");
        var before = AllContents();

        await ExecuteOrRefuseAsync(Move("bilag"));

        Assert.Equal(before, AllContents());
    }

    [Fact]
    public async Task A_file_that_takes_the_name_in_the_last_moment_is_kept()
    {
        ThreeFiles();
        Files.Before = change =>
        {
            if (change is { Number: 1, Destination: not null })
            {
                File.WriteAllText(change.Destination, "kom først");
            }
        };

        await ExecuteOrRefuseAsync(Move("a.txt"));

        Assert.Contains("kom først", Directory.GetFiles(Box.In(Target)).Select(File.ReadAllText));
    }

    [Fact]
    public async Task A_file_that_loses_the_race_for_its_name_is_still_somewhere()
    {
        ThreeFiles();
        var before = AllContents();
        var taken = false;
        Files.Before = change =>
        {
            if (!taken && change.Destination is not null)
            {
                taken = true;
                File.WriteAllText(change.Destination, "indhold af a.txt");
            }
        };

        await ExecuteOrRefuseAsync(Move("a.txt"));

        Assert.Equal(before.Count + 1, AllContents().Count);
    }

    [Fact]
    public async Task Undo_does_not_overwrite_a_new_file_with_the_old_name()
    {
        var outcome = await ExecuteAsync(ThreeFiles());
        Box.Write("a.txt", "en ny fil med samme navn");

        await UndoAsync(outcome);

        Assert.Equal("en ny fil med samme navn", File.ReadAllText(Box.In("a.txt")));
    }

    [Fact]
    public async Task Undo_gives_a_file_a_number_when_its_old_name_is_taken()
    {
        var outcome = await ExecuteAsync(ThreeFiles());
        Box.Write("a.txt", "en ny fil med samme navn");

        await UndoAsync(outcome);

        Assert.Equal("indhold af a.txt", File.ReadAllText(Box.In("a (2).txt")));
    }

    [Fact]
    public async Task Undo_loses_nothing_when_an_old_name_is_taken()
    {
        var outcome = await ExecuteAsync(ThreeFiles());
        Box.Write("a.txt", "en ny fil med samme navn");
        var before = AllContents();

        await UndoAsync(outcome);

        Assert.Equal(before, AllContents());
    }

    [Fact]
    public async Task A_target_that_is_really_a_file_is_not_replaced()
    {
        ThreeFiles();
        Box.Write(Target, "en fil med mappens navn");
        var before = AllContents();

        await ExecuteOrRefuseAsync(Move("a.txt"));

        Assert.Equal(before, AllContents());
    }

    [Fact]
    public async Task Read_only_files_are_still_read_only_after_a_move()
    {
        ThreeFiles();
        File.SetAttributes(Box.In("a.txt"), FileAttributes.ReadOnly);

        var outcome = await ExecuteAsync(Move("a.txt"));

        Assert.Equal(1, outcome.Moved);
        Assert.True(File.GetAttributes(Box.In($"{Target}\\a.txt")).HasFlag(FileAttributes.ReadOnly));
    }

    [Fact]
    public async Task A_path_longer_than_260_characters_can_be_moved_and_undone()
    {
        var name = new string('l', 240) + ".txt";
        Box.Write(name, "langt navn");

        var outcome = await ExecuteAsync(new TidyItem(Box.In(name), TidyAction.Move, new string('m', 60), "", true));
        await UndoAsync(outcome);

        Assert.Equal((1, "langt navn"), (outcome.Moved, File.ReadAllText(LongPath.Of(Box.In(name)))));
    }
}
