using Stifinder.App.Demo;
using Stifinder.App.Platform;
using Stifinder.App.Shell;
using Stifinder.App.ViewModels;
using Stifinder.Core;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.App.Tests;

internal sealed class NoIcons : IFileIcons
{
    public System.Windows.Media.ImageSource? TryGet(IconRequest request) => null;

    public void Find(IconRequest request, Func<bool> isWanted, Action<System.Windows.Media.ImageSource> done)
    {
    }
}

internal sealed class FakeShell : IAppShell
{
    public HashSet<string> Taken { get; } = [];

    public string? ActiveHotkey { get; set; } = "Win+Shift+F";

    public string ApplicationPath => @"C:\Program Files\Stifinder\Stifinder.exe";

    public int Restarts { get; private set; }

    public void Restart() => Restarts++;

    public bool TryUseHotkey(string gesture)
    {
        if (Taken.Contains(gesture))
        {
            return false;
        }

        ActiveHotkey = gesture;
        return true;
    }
}

/// <summary>The whole window without the window: the made-up disk and services from the demo, with a temp folder of its own.</summary>
internal sealed class DemoSetup : IDisposable
{
    public const string User = DemoWorld.User;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stifinder-test-" + Guid.NewGuid().ToString("N"));

    /// <param name="realKeys">Keeps the key as the real program does, in the temp folder.</param>
    /// <param name="assistant">Instead of the one in the demo.</param>
    public DemoSetup(bool realKeys = false, IAssistant? assistant = null)
    {
        var paths = new AppPaths(_root);
        Settings = new SettingsStore(paths);
        Settings.Save(new AppSettings { IndexedFolders = [User + @"\Documents", User + @"\Desktop"] });
        Index = new DemoIndex(World);
        IKeyStore keys = realKeys ? new Core.Ai.KeyStore(paths) : Keys;
        Tidy = new DemoTidy(World);
        assistant ??= new DemoAssistant(keys, Settings);
        var shell = new DemoShell(Told.Add);
        var services = new AppServices(
            paths, Settings, Index, new DemoSearch(Index, assistant), Tidy, assistant, keys, shell,
            new DemoProjects(Index), World, shell, new DemoShellMenu(), new DemoAutostart());
        Parts = new(services, World, Clipboard, new NoIcons(), DemoWorld.KnownFolders, new UiStateStore(paths), shell.Browse);
        Main = new MainViewModel(Parts, Shell, action => action());
    }

    public DemoWorld World { get; } = new();

    public DemoIndex Index { get; }

    public DemoTidy Tidy { get; }

    public DemoKeys Keys { get; } = new();

    public DemoClipboard Clipboard { get; } = new();

    public FakeShell Shell { get; } = new();

    public SettingsStore Settings { get; }

    public AppParts Parts { get; }

    public MainViewModel Main { get; }

    public List<string> Told { get; } = [];

    public void Dispose()
    {
        Main.Dispose();
        Directory.Delete(_root, recursive: true);
    }
}

internal static class Wait
{
    /// <summary>Waits for something that happens by itself, such as a folder that updates.</summary>
    public static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(15);
        }

        Assert.True(condition());
    }
}
