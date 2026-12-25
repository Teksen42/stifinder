namespace Stifinder.App.Tests;

public sealed class SettingsViewModelTests
{
    [Fact]
    public void After_saving_only_the_hint_of_the_key_is_shown() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup();
        var settings = setup.Main.Settings;

        settings.SaveKey("  prøvenøgle-uden-værdi-WXYZ ");

        Assert.True(settings.HasKey);
        Assert.Equal("•••• WXYZ", settings.KeyHint);
        var shown = settings.GetType().GetProperties().Where(property => property.PropertyType == typeof(string)).Select(property => property.GetValue(settings) as string);
        Assert.DoesNotContain(shown, text => text?.Contains("uden-værdi", StringComparison.Ordinal) == true);
        return Task.CompletedTask;
    });

    [Fact]
    public void Excerpts_are_off_until_the_user_turns_them_on() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup();
        var settings = setup.Main.Settings;
        Assert.False(settings.AiMaySeeExcerpts);
        Assert.Contains("bliver på computeren", settings.PrivacyText, StringComparison.Ordinal);

        settings.AiMaySeeExcerpts = true;

        Assert.Contains("uddrag", settings.PrivacyText, StringComparison.Ordinal);
        Assert.True(setup.Settings.Load().AiMaySeeExcerpts);
        return Task.CompletedTask;
    });

    [Fact]
    public void A_hotkey_that_is_taken_is_told_and_not_saved() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup();
        setup.Shell.Taken.Add("Ctrl+Alt+F");
        var settings = setup.Main.Settings;

        settings.Hotkey = settings.Hotkeys.Single(choice => choice.Gesture == "Ctrl+Alt+F");

        Assert.Equal("Ctrl + Alt + F bruges af et andet program. Win + Shift + F virker stadig.", settings.HotkeyMessage);
        Assert.Equal("Win+Shift+F", setup.Settings.Load().Hotkey);

        settings.Hotkey = settings.Hotkeys.Single(choice => choice.Gesture == "Ctrl+Alt+Space");
        Assert.Null(settings.HotkeyMessage);
        Assert.Equal("Ctrl+Alt+Space", setup.Settings.Load().Hotkey);
        return Task.CompletedTask;
    });

    [Fact]
    public void Folders_can_be_added_taken_away_and_kept_out() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        setup.Index.Freeze(3800);
        var settings = setup.Main.Settings;

        await settings.AddFolderAsync(DemoSetup.User + @"\Pictures");
        await settings.ExcludeFolderAsync(DemoSetup.User + @"\Documents\GitHub");
        await settings.RemoveFolderCommand.ExecuteAsync(settings.IndexedFolders.Single(folder => folder.Name == "Skrivebord"));

        Assert.Equal(["Billeder", "Dokumenter"], settings.IndexedFolders.Select(folder => folder.Name).Order(StringComparer.Ordinal));
        Assert.Equal("GitHub", Assert.Single(settings.ExcludedFolders).Name);
        Assert.Equal(2, setup.Settings.Load().IndexedFolders.Count);
    });

    [Fact]
    public void The_page_can_be_opened_without_changing_anything() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup();
        var before = File.ReadAllText(setup.Parts.Services.Paths.SettingsFile);

        setup.Main.Settings.Load();

        Assert.Equal(before, File.ReadAllText(setup.Parts.Services.Paths.SettingsFile));
        return Task.CompletedTask;
    });
}
