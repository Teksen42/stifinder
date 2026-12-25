using Stifinder.App.Demo;
using Stifinder.App.Files;
using Stifinder.App.Platform;
using Stifinder.App.Shell;
using Stifinder.Core;
using Stifinder.Core.Ai;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Core.Search;
using Stifinder.Core.Settings;
using Stifinder.Core.Text;
using Stifinder.Core.Tidy;
using Stifinder.Core.Windows;

namespace Stifinder.App;

/// <summary>Puts the parts together: the real ones, or the made-up ones for --demo.</summary>
internal static class Composition
{
    /// <summary>The only thing the demo writes: its settings, in a temp folder that is emptied at every start.</summary>
    private static readonly string DemoFolder = Path.Combine(Path.GetTempPath(), "stifinder-demo");

    /// <param name="files">Instead of the real file work, for a try-out that must not do everything.</param>
    public static AppParts CreateReal(IDesktopFiles? files = null)
    {
        var paths = AppPaths.Default();
        Log.Use(paths.LogFile);
        var settings = new SettingsStore(paths);
        return new(
            CreateRealServices(paths, settings, files ?? new DesktopFiles()),
            new DiskFolderSource(),
            new WindowsFileClipboard(),
            new FileIcons(filesExist: true),
            WithGitHub(KnownFolders.All()),
            LoadState(paths),
            Browser.Open);
    }

    /// <summary>What the window should speak. Asked for before anything else is made.</summary>
    public static string SavedLanguage(bool demo) => new SettingsStore(demo ? new AppPaths(DemoFolder) : AppPaths.Default()).SavedLanguage();

    /// <summary>Only the editors, for "--editor", which ends without a window.</summary>
    public static IEditors CreateEditors() => new Editors();

    /// <param name="tell">Shows a message in the window. The demo says what it would have opened.</param>
    public static AppParts CreateDemo(Action<string> tell)
    {
        if (Directory.Exists(DemoFolder))
        {
            Directory.Delete(DemoFolder, recursive: true);
        }

        var paths = new AppPaths(DemoFolder);
        Log.Use(paths.LogFile);
        var settings = new SettingsStore(paths);
        settings.Save(new AppSettings
        {
            IndexedFolders = [.. DemoWorld.KnownFolders.Where(folder => folder.Name != "GitHub").Select(folder => folder.Path)],
            ExcludedFolders = [DemoWorld.User + @"\OneDrive\Arkiv"],
            Language = Speech.Language, // all that is kept from the last time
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
        return new(services, world, new DemoClipboard(), new FileIcons(filesExist: false), DemoWorld.KnownFolders, LoadState(paths), shell.Browse);
    }

    private static AppServices CreateRealServices(AppPaths paths, SettingsStore store, IDesktopFiles files)
    {
        // Asked for on every search and by the index all the time, so the file is only read once.
        var current = store.Load();
        store.Saved += (_, saved) => current = saved;
        AppSettings Settings() => current;

        var index = new FileIndexer(paths, Settings, ReadingWorker.ProgramForThisProcess());
        var keys = new KeyStore(paths);
        var assistant = new ClaudeAssistant(keys, Settings);
        var editors = new Editors();
        var engine = new SearchEngine(index);
        PrepareWhenLoaded(index, engine);
        return new(
            paths,
            store,
            index,
            new SmartSearch(engine, new QueryParser(), index, assistant, Settings),
            new TidyService(paths, files, assistant, Settings),
            assistant,
            keys,
            editors,
            new Projects(index),
            files,
            new ShellActions(),
            new ShellMenu(editors),
            new Autostart());
    }

    /// <summary>The first search works through every name, which takes about a second. Do it before it is asked for.</summary>
    private static void PrepareWhenLoaded(FileIndexer index, SearchEngine engine)
    {
        void Prepare(object? sender, EventArgs e)
        {
            index.Changed -= Prepare;
            engine.Prepare();
        }

        index.Changed += Prepare;
    }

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
