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
    public void A_broken_file_gives_defaults_and_is_kept_for_inspection()
    {
        var paths = new AppPaths(_temp.Path);
        File.WriteAllText(paths.SettingsFile, "{ ikke json");

        var settings = new SettingsStore(paths).Load();

        Assert.NotEmpty(settings.IndexedFolders);
        Assert.True(File.Exists(paths.SettingsFile + ".ødelagt"));
    }

    [Fact]
    public void Nested_default_folders_are_only_listed_once()
    {
        var root = Path.Combine(_temp.Path, "OneDrive");
        var inner = Path.Combine(root, "Skrivebord");

        Assert.Equal([root], SettingsStore.WithoutNested([root, inner, inner + Path.DirectorySeparatorChar]));
    }
}
