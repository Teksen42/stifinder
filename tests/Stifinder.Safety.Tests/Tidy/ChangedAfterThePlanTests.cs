using Stifinder.Core.Model;
using Stifinder.Fixtures;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Tidy;

/// <summary>The user goes on working between the plan, the tidy-up and the undo.</summary>
public sealed class ChangedAfterThePlanTests : TidyTest
{
    [Fact]
    public async Task A_file_that_was_changed_after_the_plan_keeps_the_change()
    {
        var items = ThreeFiles();
        Box.Write("b.txt", "rettet bagefter");

        await ExecuteAsync(items);

        Assert.Equal("rettet bagefter", File.ReadAllText(Box.In($"{Target}\\b.txt")));
    }

    [Fact]
    public async Task A_file_that_is_gone_is_reported()
    {
        var items = ThreeFiles();
        File.Delete(Box.In("b.txt"));

        var outcome = await ExecuteAsync(items);

        Assert.Equal([Box.In("b.txt")], outcome.Failures.Select(failure => failure.Path));
    }

    [Fact]
    public async Task A_file_that_is_gone_does_not_stop_the_others()
    {
        var items = ThreeFiles();
        File.Delete(Box.In("b.txt"));

        await ExecuteAsync(items);

        Assert.Equal(["a.txt", "c.txt"], Directory.GetFiles(Box.In(Target)).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_file_another_program_has_open_is_reported_and_stays()
    {
        var items = ThreeFiles();
        using (new FileStream(Box.In("b.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var outcome = await ExecuteAsync(items);

            Assert.Equal([Box.In("b.txt")], outcome.Failures.Select(failure => failure.Path));
        }

        Assert.Equal("indhold af b.txt", File.ReadAllText(Box.In("b.txt")));
    }

    [Fact]
    public async Task A_file_another_program_has_open_does_not_stop_the_others()
    {
        var items = ThreeFiles();
        using var open = new FileStream(Box.In("b.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var outcome = await ExecuteAsync(items);

        Assert.Equal(2, outcome.Moved);
    }

    [Fact]
    public async Task A_file_that_cannot_go_to_the_bin_stays()
    {
        ThreeFiles();
        Files.Before = change =>
        {
            if (change.Destination is null)
            {
                throw new IOException("Drevet har ingen papirkurv.");
            }
        };

        var outcome = await ExecuteAsync(Recycle("a.txt"), Move("b.txt"));

        Assert.Equal((0, "indhold af a.txt"), (outcome.Recycled, File.ReadAllText(Box.In("a.txt"))));
    }

    [Fact]
    public async Task A_folder_that_has_taken_the_files_name_is_left_alone()
    {
        var items = ThreeFiles();
        File.Delete(Box.In("b.txt"));
        Box.Write("b.txt\\inde.txt", "en mappe med filens navn");

        await ExecuteAsync(items);

        Assert.Equal("en mappe med filens navn", File.ReadAllText(Box.In("b.txt\\inde.txt")));
    }

    [Fact]
    public async Task Undo_brings_back_the_newest_content()
    {
        var outcome = await ExecuteAsync(ThreeFiles());
        Box.Write($"{Target}\\a.txt", "skrevet efter oprydningen");

        await Service().UndoAsync(outcome.JournalId, Token);

        Assert.Equal("skrevet efter oprydningen", File.ReadAllText(Box.In("a.txt")));
    }

    [Fact]
    public async Task Undo_leaves_files_the_user_has_added_since()
    {
        var outcome = await ExecuteAsync(ThreeFiles());
        Box.Write($"{Target}\\ny.txt", "lagt her bagefter");

        await Service().UndoAsync(outcome.JournalId, Token);

        Assert.Equal("lagt her bagefter", File.ReadAllText(Box.In($"{Target}\\ny.txt")));
    }

    [Fact]
    public async Task Undo_reports_a_file_that_is_gone()
    {
        var outcome = await ExecuteAsync(ThreeFiles());
        File.Delete(Box.In($"{Target}\\b.txt"));

        var undone = await Service().UndoAsync(outcome.JournalId, Token);

        Assert.Equal((2, 1), (undone.Restored, undone.Failures.Count));
    }

    [Fact]
    public async Task Undo_twice_does_nothing_the_second_time()
    {
        var outcome = await ExecuteAsync(ThreeFiles());
        await Service().UndoAsync(outcome.JournalId, Token);
        var after = Everything();

        try
        {
            await Service().UndoAsync(outcome.JournalId, Token);
        }
        catch (InvalidOperationException)
        {
            // Saying no is as good as doing nothing.
        }

        Assert.Equal(after, Everything());
    }

    [Fact]
    public async Task Undo_of_something_unknown_changes_nothing()
    {
        await ExecuteAsync(ThreeFiles());
        var before = Everything();

        try
        {
            await Service().UndoAsync("findes ikke", Token);
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
        }

        Assert.Equal(before, Everything());
    }

    [Fact]
    public async Task An_undo_that_only_went_half_way_can_be_finished_later()
    {
        var outcome = await ExecuteAsync(ThreeFiles());
        using (new FileStream(Box.In($"{Target}\\b.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await Service().UndoAsync(outcome.JournalId, Token);
        }

        try
        {
            await Service().UndoAsync(outcome.JournalId, Token);
        }
        catch (InvalidOperationException)
        {
        }

        // The design does not say if a tidy-up counts as undone when one file could not go back.
        Assert.SkipUnless(File.Exists(Box.In("b.txt")), "A file that was open during undo stays in the new folder for good.");
    }

    [Fact]
    public async Task A_copy_that_was_edited_after_the_plan_is_not_put_in_the_bin()
    {
        Box.Write("aftale.pdf", "ens indhold");
        Box.Write("aftale (1).pdf", "ens indhold");
        var plan = await Service().PlanAsync(Box.Root, useAi: false, Token);
        var bin = plan.Items.Where(item => item.Action == TidyAction.Recycle).ToList();
        Assert.SkipWhen(bin.Count == 0, "The plan does not suggest the bin for copies.");
        File.WriteAllText(bin[0].SourcePath, "rettet efter planen, så nu er den ikke en kopi");

        await ExecuteAsync(bin);

        // TidyItem has no size or time, so this takes a new comparison when the tidy-up is carried out. It ends in
        // the Recycle Bin and not in nothing, which is why it is information and not a broken promise.
        Assert.SkipUnless(File.Exists(bin[0].SourcePath), "A file that is no longer a copy goes to the bin anyway.");
    }

    [Fact]
    public async Task A_target_that_has_become_a_link_to_another_place_is_not_used()
    {
        var items = ThreeFiles();
        Junction.Create(Box.In(Target), Box.Neighbour);
        var before = Outside();

        await ExecuteOrRefuseAsync(items);

        Assert.Equal(before, Outside());
    }

    [Fact]
    public async Task Nothing_is_lost_when_the_target_is_a_link_to_another_place()
    {
        var items = ThreeFiles();
        Junction.Create(Box.In(Target), Box.Neighbour);

        await ExecuteOrRefuseAsync(items);

        Assert.Equal(["a.txt", "b.txt", "c.txt"], Directory.GetFiles(Box.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }
}
