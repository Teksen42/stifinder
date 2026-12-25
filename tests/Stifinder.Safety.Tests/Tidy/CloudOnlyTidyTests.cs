using Stifinder.Core.Model;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Tidy;

public sealed class CloudOnlyTidyTests : TidyTest
{
    [Fact]
    public async Task Looking_for_copies_does_not_open_files_that_are_only_in_the_cloud()
    {
        ThreeFiles();
        using var cloud = new CloudFolder(Box, "samme indhold");

        var plan = await Service().PlanAsync(Box.Root, useAi: false, Token);

        Assert.Null(plan.Refusal);
        Assert.False(cloud.WereAllOpened);
    }

    [Fact]
    public async Task A_file_that_is_only_in_the_cloud_is_not_suggested_for_the_bin()
    {
        // Windows deletes these for good instead of putting them in the Recycle Bin.
        ThreeFiles();
        using var cloud = new CloudFolder(Box, "samme indhold");

        var plan = await Service().PlanAsync(Box.Root, useAi: false, Token);

        Assert.Null(plan.Refusal);
        Assert.DoesNotContain(plan.Items, item => item.Action == TidyAction.Recycle);
    }

    [Fact]
    public async Task A_file_that_has_gone_to_the_cloud_after_the_plan_does_not_go_to_the_bin()
    {
        ThreeFiles();
        File.SetAttributes(Box.In("a.txt"), FileAttributes.Offline);

        await ExecuteOrRefuseAsync(Recycle("a.txt"));

        Assert.True(File.Exists(Box.In("a.txt")));
    }
}
