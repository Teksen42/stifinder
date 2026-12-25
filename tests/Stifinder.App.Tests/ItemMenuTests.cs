using Stifinder.App.ViewModels;

namespace Stifinder.App.Tests;

public sealed class ItemMenuTests
{
    private const string Project = DemoSetup.User + @"\Documents\GitHub\boligradar";
    private const string File1 = DemoSetup.User + @"\Downloads\CV udkast.docx";

    private static string[] Texts(IEnumerable<MenuEntry> menu) => [.. menu.Select(entry => entry.IsSeparator ? "-" : entry.Text)];

    [Fact]
    public void The_editors_come_right_after_open_on_a_folder() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup();

        var menu = Texts(ItemMenu.ForItems([new(Project, true)], setup.Main.Actions, setup.Main.Folder));

        Assert.Equal(["Åbn", "Åbn i VS Code", "Åbn i IntelliJ", "Åbn i Claude Code", "Åbn i Claude Code (terminal)"], menu[..5]);
        Assert.Contains("Ryd op her", menu);
        Assert.DoesNotContain("Åbn med", menu);
        return Task.CompletedTask;
    });

    [Fact]
    public void Files_can_be_opened_in_the_editors_and_in_another_program() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup();

        var menu = Texts(ItemMenu.ForItems([new(File1, false)], setup.Main.Actions, setup.Main.Folder));

        Assert.Equal(["Åbn", "Åbn i VS Code", "Åbn i IntelliJ", "Åbn med"], menu[..4]);
        Assert.DoesNotContain("Ryd op her", menu);
        return Task.CompletedTask;
    });

    [Fact]
    public void Several_items_get_only_what_works_for_all_of_them() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup();

        var menu = Texts(ItemMenu.ForItems([new(File1, false), new(Project, true)], setup.Main.Actions, setup.Main.Folder));

        Assert.Equal(["Åbn", "Kopiér stier", "-", "Klip", "Kopiér", "-", "Flyt til papirkurven"], menu);
        return Task.CompletedTask;
    });

    [Fact]
    public void The_empty_space_is_the_folder_itself() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        await setup.Main.Folder.OpenAsync(Project);

        var menu = ItemMenu.ForItems([], setup.Main.Actions, setup.Main.Folder);

        Assert.Equal(["Åbn i VS Code", "Åbn i IntelliJ", "Åbn i Claude Code", "Åbn i Claude Code (terminal)", "Terminal her"], Texts(menu)[..5]);
        Assert.False(menu.Single(entry => entry.Text == "Sæt ind").IsEnabled);
        setup.Clipboard.Set([File1], cut: false);
        Assert.True(ItemMenu.ForEmptySpace(setup.Main.Folder).Single(entry => entry.Text == "Sæt ind").IsEnabled);
    });

    [Fact]
    public void A_search_hit_can_be_shown_in_its_folder_but_not_thrown_away() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup();

        var menu = Texts(ItemMenu.ForItems([new(File1, false)], setup.Main.Actions));

        Assert.Contains("Vis i mappe", menu);
        Assert.DoesNotContain("Flyt til papirkurven", menu);
        Assert.DoesNotContain("Omdøb", menu);
        return Task.CompletedTask;
    });

    [Fact]
    public void The_editor_gets_the_folder() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();

        ItemMenu.ForItems([new(Project, true)], setup.Main.Actions, setup.Main.Folder)[1].Run!();

        await Wait.Until(() => setup.Told.Count > 0);
        Assert.Equal("“boligradar” åbner i VS Code (demo)", setup.Told[0]);
    });
}
