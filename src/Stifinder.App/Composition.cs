using Stifinder.App.Demo;
using Stifinder.App.Files;
using Stifinder.App.Platform;
using Stifinder.App.Shell;
using Stifinder.Core;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.App;

/// <summary>Puts the parts together: the real ones, or the made-up ones for --demo.</summary>
internal static class Composition
{
    public static AppParts CreateReal()
    {
        var paths = AppPaths.Default();
        Log.Use(paths.LogFile);
        var settings = new SettingsStore(paths);
        return new(
            CreateRealServices(paths, settings),
            new DiskFolderSource(),
            new WindowsFileClipboard(),
            new FileIcons(filesExist: true),
            WithGitHub(KnownFolders.All()),
            LoadState(paths));
    }

    /// <summary>Only the editors, for "--editor", which ends without a window. Put <c>new Editors()</c> in here.</summary>
    public static IEditors CreateEditors() => throw new InvalidOperationException("Denne udgave af Stifinder kan ikke åbne editorer endnu.");

    /// <param name="tell">Shows a message in the window. The demo says what it would have opened.</param>
    public static AppParts CreateDemo(Action<string> tell)
    {
        // The only thing the demo writes: its settings, in a temp folder that is emptied at every start.
        var root = Path.Combine(Path.GetTempPath(), "stifinder-demo");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        var paths = new AppPaths(root);
        Log.Use(paths.LogFile);
        var settings = new SettingsStore(paths);
        settings.Save(new AppSettings
        {
            IndexedFolders = [.. DemoWorld.KnownFolders.Where(folder => folder.Name != "GitHub").Select(folder => folder.Path)],
            ExcludedFolders = [DemoWorld.User + @"\OneDrive\Arkiv"],
        });
        var world = new DemoWorld();
        var index = new DemoIndex(world);
        var keys = new DemoKeys();
        var assistant = new DemoAssistant(keys, settings);
        var shell = new DemoShell(tell);
        var services = new AppServices(
            paths,
            settings,
            index,
            new DemoSearch(index, assistant),
            new DemoTidy(world),
            assistant,
            keys,
            shell,
            new DemoProjects(index),
            world,
            shell,
            new DemoShellMenu(),
            new DemoAutostart());
        return new(services, world, new DemoClipboard(), new FileIcons(filesExist: false), DemoWorld.KnownFolders, LoadState(paths));
    }

    /// <summary>
    /// The real implementations are written in branches of their own and are put in here when they are merged:
    /// <code>
    /// var index = new FileIndexer(paths, settings);
    /// var keys = new KeyStore(paths);
    /// var assistant = new ClaudeAssistant(keys, settings);
    /// var files = new DesktopFiles();
    /// return new AppServices(
    ///     paths, settings, index, new SmartSearch(...), new TidyService(...), assistant, keys, new Editors(),
    ///     new Projects(index), files, new ShellActions(), new ShellMenu(), new Autostart());
    /// </code>
    /// The window calls <c>Index.StartAsync</c> itself, after it is shown.
    /// </summary>
    private static AppServices CreateRealServices(AppPaths paths, SettingsStore settings) => throw new NotImplementedException(
        $"Composition.CreateRealServices mangler de rigtige dele ({paths.Root}, {settings}). Start med --demo indtil da.");

    /// <summary>GitHub Desktop and Visual Studio have a usual place for code. It is shown when it is there.</summary>
    private static IReadOnlyList<KnownFolder> WithGitHub(IReadOnlyList<KnownFolder> folders)
    {
        string[] places =
        [
            Path.Combine(KnownFolders.Documents, "GitHub"),
            Path.Combine(KnownFolders.UserProfile, "GitHub"),
            Path.Combine(KnownFolders.Desktop, "GitHub"),
            Path.Combine(KnownFolders.UserProfile, "source", "repos"),
        ];
        return Array.Find(places, Directory.Exists) is { } github ? [.. folders, new("GitHub", github)] : folders;
    }

    private static UiStateStore LoadState(AppPaths paths)
    {
        var state = new UiStateStore(paths);
        state.Load();
        return state;
    }
}
