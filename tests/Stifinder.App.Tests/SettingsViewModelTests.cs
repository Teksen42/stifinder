using Stifinder.App.ViewModels;
using Stifinder.Core.Model;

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
    public void A_new_language_is_saved_and_told_about_in_that_language() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup();
        var settings = setup.Main.Settings;
        Assert.Equal(["Dansk", "English"], settings.Languages.Select(language => language.Name));
        Assert.Equal("Dansk", settings.Language!.Name);
        Assert.False(settings.HasNewLanguage);

        settings.Language = settings.Languages[1];

        Assert.Equal("en", setup.Settings.Load().Language);
        Assert.True(settings.HasNewLanguage);
        Assert.Equal("Stifinder speaks English the next time it opens.", settings.LanguageMessage);
        Assert.Equal("Open again now", settings.RestartText);
        Assert.Equal(0, setup.Shell.Restarts);

        settings.RestartCommand.Execute(null);
        Assert.Equal(1, setup.Shell.Restarts);

        settings.Language = settings.Languages[0]; // back again, so there is nothing to wait for
        Assert.False(settings.HasNewLanguage);
        Assert.Equal("da", setup.Settings.Load().Language);
        return Task.CompletedTask;
    });

    [Fact]
    public void Excerpts_are_off_until_the_user_turns_them_on() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup();
        var settings = setup.Main.Settings;
        Assert.False(settings.AiMaySeeExcerpts);
        Assert.Contains("bliver på computeren", settings.ExcerptText, StringComparison.Ordinal);

        settings.AiMaySeeExcerpts = true;

        Assert.Contains("korte uddrag", settings.ExcerptText, StringComparison.Ordinal);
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
    public void Says_that_programs_are_left_out_when_a_whole_drive_is_chosen() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        setup.Index.Freeze(3800);
        var settings = setup.Main.Settings;
        Assert.False(settings.HasWholeDrive);

        await settings.AddFolderAsync(@"C:\");
        Assert.True(settings.HasWholeDrive);
        Assert.Contains("Skrivebord", settings.IndexedFolders.Select(folder => folder.Name));

        await settings.RemoveFolderCommand.ExecuteAsync(settings.IndexedFolders.Single(folder => folder.Path == @"C:\"));
        Assert.False(settings.HasWholeDrive);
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

    [Fact]
    public void The_reason_a_key_is_turned_down_is_shown_but_not_the_key() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup(realKeys: true);
        var settings = setup.Main.Settings;

        settings.SaveKey("sk-proj-forkert-sted-1234");

        Assert.False(settings.HasKey);
        Assert.True(settings.KeyIsBad);
        Assert.Contains("sk-ant-", settings.KeyMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("1234", settings.KeyMessage, StringComparison.Ordinal);
        return Task.CompletedTask;
    });

    [Fact]
    public void Trying_the_key_says_how_it_went_without_the_key() => UiThread.Run(async () =>
    {
        var assistant = new FakeAssistant();
        using var setup = new DemoSetup(realKeys: true, assistant);
        Log.Use(setup.Parts.Services.Paths.LogFile);
        var settings = setup.Main.Settings;
        const string Key = "sk-ant-opdigtet-til-en-test-0000";
        settings.SaveKey(Key);

        await settings.TestKeyCommand.ExecuteAsync(null);
        Assert.Equal("Nøglen virker.", settings.KeyMessage);
        Assert.False(settings.KeyIsBad);

        assistant.TestError = new AssistantException(AssistantError.InvalidKey, "Nøglen til Claude virker ikke.");
        await settings.TestKeyCommand.ExecuteAsync(null);
        Assert.Equal("Nøglen til Claude virker ikke.", settings.KeyMessage);
        Assert.True(settings.KeyIsBad);

        // Nobody knows what an unexpected error says, so neither the page nor the log repeats it.
        assistant.TestError = new InvalidOperationException("header x-api-key: " + Key);
        await settings.TestKeyCommand.ExecuteAsync(null);
        Assert.Equal("Claude svarede ikke. Se, om der er internet, og prøv igen.", settings.KeyMessage);
        Assert.False(settings.IsTestingKey);
        var log = setup.Parts.Services.Paths.LogFile;
        Assert.DoesNotContain(Key, File.Exists(log) ? File.ReadAllText(log) : "", StringComparison.Ordinal);
        Assert.Equal("•••• 0000", settings.KeyHint);
    });

    [Fact]
    public void The_page_says_what_is_sent() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup();
        var settings = setup.Main.Settings;
        Assert.True(settings.SendsToClaude);

        settings.AiEnabled = false;
        Assert.False(settings.SendsToClaude);
        Assert.Equal("Claude er slået fra, så der sendes ingenting.", settings.NothingSentText);

        settings.AiEnabled = true;
        settings.RemoveKeyCommand.Execute(null);
        Assert.False(settings.SendsToClaude);
        Assert.Equal("Der er ingen nøgle, så der sendes ingenting.", settings.NothingSentText);
        return Task.CompletedTask;
    });

    [Fact]
    public void Only_a_key_that_is_saved_here_turns_claude_on() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup(realKeys: true);
        var settings = setup.Main.Settings;

        Assert.True(settings.AiEnabled);
        Assert.False(settings.HasKey);
        Assert.False(settings.SendsToClaude);
        Assert.Equal("Der er ingen nøgle, så der sendes ingenting.", settings.NothingSentText);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Text_in_pictures_takes_effect_at_once(bool isOn) => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        setup.Index.Freeze(3800);
        var settings = setup.Main.Settings;
        settings.ReadTextInImages = !isOn;
        await settings.Idle;
        var before = setup.Index.Rescans;

        settings.ReadTextInImages = isOn;
        await settings.Idle;

        Assert.Equal(isOn, setup.Settings.Load().ReadTextInImages);
        Assert.Equal(before + 1, setup.Index.Rescans);

        settings.Load();
        Assert.Equal(before + 1, setup.Index.Rescans);
    });

    [Fact]
    public void The_last_folder_cannot_be_taken_away() => UiThread.Run(async () =>
    {
        using var setup = new DemoSetup();
        setup.Index.Freeze(3800);
        var settings = setup.Main.Settings;
        await settings.RemoveFolderCommand.ExecuteAsync(settings.IndexedFolders[0]);

        await settings.RemoveFolderCommand.ExecuteAsync(settings.IndexedFolders[0]);

        // An empty list means "the usual folders" in the settings, so everything would have come back.
        Assert.Single(settings.IndexedFolders);
        Assert.Single(setup.Settings.Load().IndexedFolders);
        Assert.Equal("Der skal være mindst én mappe at søge i. Tilføj en anden først.", setup.Main.Toast.Message);
    });

    [Fact]
    public void Nothing_is_ready_before_something_has_been_read() => UiThread.Run(() =>
    {
        var scanned = new DateTime(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);
        Assert.Equal("Mapperne er ikke gennemgået endnu.", SettingsViewModel.Describe(new(0, 0, 0, false, null)));
        Assert.Equal("Mapperne er ikke gennemgået endnu.", SettingsViewModel.Describe(new(812, 3, 9, false, null)));
        Assert.Equal("Kigger mapperne igennem", SettingsViewModel.Describe(new(0, 0, 0, true, scanned)));
        Assert.StartsWith("Der er ingen filer i mapperne. Senest gennemgået: ", SettingsViewModel.Describe(new(0, 0, 0, false, scanned)), StringComparison.Ordinal);
        Assert.StartsWith("4.412 filer og mapper er klar til søgning. Senest gennemgået: ", SettingsViewModel.Describe(new(4412, 9, 9, false, scanned)), StringComparison.Ordinal);
        return Task.CompletedTask;
    });
}
