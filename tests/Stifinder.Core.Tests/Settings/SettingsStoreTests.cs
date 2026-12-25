using Stifinder.Core.Settings;

namespace Stifinder.Core.Tests.Settings;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void First_start_gives_defaults_with_the_users_own_folders()
    {
        var settings = new SettingsStore(new AppPaths(_temp.Path)).Load();

        Assert.NotEmpty(settings.IndexedFolders);
        Assert.All(settings.IndexedFolders, folder => Assert.True(Directory.Exists(folder)));
        Assert.False(settings.AiMaySeeExcerpts);
        Assert.False(settings.StartWithWindows);
    }

    [Fact]
    public void Saved_settings_come_back()
    {
        var store = new SettingsStore(new AppPaths(_temp.Path));
        store.Save(store.Load() with { Hotkey = "Win+Y", AiMaySeeExcerpts = true, IndexedFolders = [_temp.Path] });

        var again = new SettingsStore(new AppPaths(_temp.Path)).Load();

        Assert.Equal("Win+Y", again.Hotkey);
        Assert.True(again.AiMaySeeExcerpts);
        Assert.Equal([_temp.Path], again.IndexedFolders);
    }

    [Fact]
    public void The_program_speaks_Danish_until_something_else_is_chosen()
    {
        var paths = new AppPaths(_temp.Path);
        File.WriteAllText(paths.SettingsFile, """{ "Hotkey": "Win+Y" }"""); // from before there was a choice
        var store = new SettingsStore(paths);
        Assert.Equal("da", store.Load().Language);

        store.Save(store.Load() with { Language = "en" });

        Assert.Equal("en", new SettingsStore(paths).Load().Language);
    }

    /// <summary>The right-click menu starts the program for a moment, and only the language is needed there.</summary>
    [Fact]
    public void The_language_can_be_read_alone()
    {
        var paths = new AppPaths(_temp.Path);
        Assert.Equal("da", new SettingsStore(paths).SavedLanguage());
        Assert.False(File.Exists(paths.SettingsFile));

        new SettingsStore(paths).Save(new AppSettings { IndexedFolders = [_temp.Path], Language = "en" });
        Assert.Equal("en", new SettingsStore(paths).SavedLanguage());

        File.WriteAllText(paths.SettingsFile, "{ ikke json");
        Assert.Equal("en", new SettingsStore(paths).SavedLanguage()); // from the copy

        File.Delete(paths.SettingsFile + ".kopi");
        Assert.Equal("da", new SettingsStore(paths).SavedLanguage());

        File.WriteAllText(paths.SettingsFile, "[]");
        Assert.Equal("da", new SettingsStore(paths).SavedLanguage());
        File.WriteAllText(paths.SettingsFile, """{ "Language": 7 }""");
        Assert.Equal("da", new SettingsStore(paths).SavedLanguage());
    }

    /// <summary>
    /// The settings say which folders are held out. Losing them quietly would read those folders, and could send the names
    /// of the files in them to Claude.
    /// </summary>
    [Theory]
    [InlineData("{ ikke json")]
    [InlineData("")]
    [InlineData("\0\0\0\0")]
    [InlineData("null")]
    [InlineData("{\"IndexedFolders\":null}")]
    public void A_broken_file_is_replaced_by_the_copy(string broken)
    {
        var paths = new AppPaths(_temp.Path);
        new SettingsStore(paths).Save(new AppSettings { IndexedFolders = [_temp.Path], ExcludedFolders = [_temp.Combine("privat")] });
        File.WriteAllText(paths.SettingsFile, broken);

        var store = new SettingsStore(paths);
        var settings = store.Load();

        Assert.Equal([_temp.Combine("privat")], settings.ExcludedFolders);
        Assert.Equal([_temp.Path], settings.IndexedFolders);
        Assert.False(store.AreLost);
        Assert.Equal(broken, File.ReadAllText(paths.SettingsFile + ".ødelagt"));
        Assert.Equal(File.ReadAllText(paths.SettingsFile + ".kopi"), File.ReadAllText(paths.SettingsFile)); // so there are two good ones again
    }

    [Fact]
    public void A_missing_file_is_replaced_by_the_copy()
    {
        var paths = new AppPaths(_temp.Path);
        new SettingsStore(paths).Save(new AppSettings { IndexedFolders = [_temp.Path], ExcludedFolders = [_temp.Combine("privat")] });
        File.Delete(paths.SettingsFile);

        Assert.Equal([_temp.Combine("privat")], new SettingsStore(paths).Load().ExcludedFolders);
        Assert.True(File.Exists(paths.SettingsFile));
    }

    /// <summary>A full disk must not keep the program from starting.</summary>
    [Fact]
    public void The_copy_counts_even_when_the_file_cannot_be_repaired()
    {
        var paths = new AppPaths(_temp.Path);
        new SettingsStore(paths).Save(new AppSettings { IndexedFolders = [_temp.Path], ExcludedFolders = [_temp.Combine("privat")] });
        File.WriteAllText(paths.SettingsFile, "{ ikke json");
        Directory.CreateDirectory(paths.SettingsFile + ".ødelagt");
        Directory.CreateDirectory(paths.SettingsFile + ".ny");

        Assert.Equal([_temp.Combine("privat")], new SettingsStore(paths).Load().ExcludedFolders);
    }

    [Fact]
    public void When_the_copy_is_broken_too_claude_is_off_and_it_can_be_told()
    {
        var paths = new AppPaths(_temp.Path);
        File.WriteAllText(paths.SettingsFile, "{ ikke json");
        File.WriteAllText(paths.SettingsFile + ".kopi", "heller ikke");

        var store = new SettingsStore(paths);
        var settings = store.Load();

        Assert.NotEmpty(settings.IndexedFolders);
        Assert.False(settings.AiEnabled);
        Assert.True(store.AreLost);

        store.Save(settings with { AiEnabled = true });
        Assert.False(store.AreLost);
        Assert.True(store.Load().AiEnabled);
    }

    [Fact]
    public void The_first_start_has_lost_nothing()
    {
        var store = new SettingsStore(new AppPaths(_temp.Path));
        Assert.True(store.Load().AiEnabled);
        Assert.False(store.AreLost);
    }

    [Fact]
    public void Nested_default_folders_are_only_listed_once()
    {
        var root = Path.Combine(_temp.Path, "OneDrive");
        var inner = Path.Combine(root, "Skrivebord");

        Assert.Equal([root], SettingsStore.WithoutNested([root, inner, inner + Path.DirectorySeparatorChar]));
    }

    [Theory]
    [InlineData(@"C:\", @"C:\Users\Test\Downloads")] // still there when the drive is taken away again
    [InlineData(@"C:\Users\Test", @"C:\Users\Test\.claude")] // not found by looking in the other one
    [InlineData(@"C:\kode", @"C:\kode\app\node_modules")]
    public void Keeps_a_folder_the_other_one_does_not_replace(string outer, string inner) =>
        Assert.Equal([outer, inner], SettingsStore.WithoutNested([outer, inner]));
}
