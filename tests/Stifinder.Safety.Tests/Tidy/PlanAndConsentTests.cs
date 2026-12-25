using Stifinder.Core.Model;
using Stifinder.Fixtures;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Tidy;

/// <summary>The plan the program makes by itself, and what happens with less than all of it.</summary>
public sealed class PlanAndConsentTests : TidyTest
{
    private const int FilesInRoot = 24;

    [Fact]
    public async Task Making_a_plan_changes_nothing()
    {
        RandomTree.Fill(Box.Root, 1, FilesInRoot);
        var before = Everything();

        await Service().PlanAsync(Box.Root, useAi: false, Token);

        Assert.Equal(before, Everything());
    }

    [Theory]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(23)]
    public async Task The_programs_own_plan_loses_nothing(int seed)
    {
        RandomTree.Fill(Box.Root, seed, FilesInRoot);
        var before = AllContents();
        var plan = await Service().PlanAsync(Box.Root, useAi: false, Token);
        Assert.NotEmpty(plan.Items);

        await ExecuteAsync(plan.Items);

        Assert.Equal(before, AllContents());
    }

    [Theory]
    [InlineData(21)]
    [InlineData(22)]
    public async Task The_plan_is_only_about_files_directly_in_the_folder(int seed)
    {
        RandomTree.Fill(Box.Root, seed, FilesInRoot);
        var own = Directory.GetFiles(Box.Root).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var plan = await Service().PlanAsync(Box.Root, useAi: false, Token);
        Assert.Null(plan.Refusal);

        Assert.All(plan.Items, item => Assert.Contains(item.SourcePath, own));
    }

    [Fact]
    public async Task Each_file_is_in_the_plan_at_most_once()
    {
        RandomTree.Fill(Box.Root, 24, FilesInRoot);

        var plan = await Service().PlanAsync(Box.Root, useAi: false, Token);
        Assert.Null(plan.Refusal);

        Assert.Equal(plan.Items.Count, plan.Items.Select(item => item.SourcePath).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task Files_the_user_did_not_say_yes_to_stay_where_they_are()
    {
        var items = ThreeFiles();

        await ExecuteAsync(items[1]);

        Assert.Equal(["a.txt", Ordinary, "c.txt"], Directory.GetFiles(Box.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Saying_yes_to_nothing_does_nothing()
    {
        ThreeFiles();

        await Service().ExecuteAsync(Box.Root, [], cancellationToken: Token);

        Assert.Equal(0, Files.Calls);
    }

    [Fact]
    public async Task One_copy_of_every_file_stays_out_of_the_bin()
    {
        foreach (var content in new[] { "en", "to", "tre", "fire" })
        {
            Box.WriteOld($"{content}.pdf", content);
            Box.WriteOld($"{content} (1).pdf", content);
            Box.WriteOld($"{content} - Kopi.pdf", content);
        }

        var before = Tree.Contents(Box.Root).Distinct(StringComparer.Ordinal);
        var plan = await Service().PlanAsync(Box.Root, useAi: false, Token);
        var outcome = await Service().ExecuteAsync(Box.Root, plan.Items, cancellationToken: Token);
        Assert.True(outcome.Moved + outcome.Recycled > 0);

        Assert.Equal(before, Tree.Contents(Box.Root).Distinct(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Files_that_only_look_like_copies_are_not_called_copies()
    {
        // Same size, same beginning and same end. Only one letter in the middle is different.
        var content = new string('x', 400_000).ToCharArray();
        Box.WriteOld("aftale.pdf", new string(content));
        content[200_000] = 'y';
        Box.WriteOld("aftale (1).pdf", new string(content));

        var plan = await Service().PlanAsync(Box.Root, useAi: false, Token);
        Assert.Null(plan.Refusal);

        Assert.DoesNotContain(plan.Items, item => item.Action == TidyAction.Recycle);
    }

    [Fact]
    public async Task Two_tidy_ups_of_the_same_folder_at_the_same_time_lose_nothing()
    {
        RandomTree.Fill(Box.Root, 5, FilesInRoot);
        var before = AllContents();
        var items = RandomItems(5);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => Service().ExecuteAsync(Box.Root, items, cancellationToken: Token), Token)));

        Assert.True(outcomes.Sum(outcome => outcome.Moved) > 0);
        Assert.Equal(before, AllContents());
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    public async Task Undoing_two_tidy_ups_in_the_wrong_order_loses_nothing(int seed)
    {
        RandomTree.Fill(Box.Root, seed, FilesInRoot);
        var before = AllContents();
        var first = await ExecuteAsync([.. RandomItems(seed).Take(20)]);
        var second = await ExecuteAsync(RandomItems(seed + 100));

        await UndoAsync(first);
        await UndoAsync(second);

        Assert.Equal(before, AllContents());
    }
}
