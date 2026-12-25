#if DEBUG
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using Stifinder.App.Demo;
using Stifinder.App.Theme;
using Stifinder.Core;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Core.Windows;

namespace Stifinder.App.Debugging;

/// <summary>
/// <c>--udenfor 60</c> runs the demo for so many seconds with tray icon and hotkey and the window outside the screen, so the
/// program can be driven through UI Automation. The window can still take the keyboard focus: run it on a desktop of its own
/// (CreateDesktop) when somebody is working on the computer.
/// <para>
/// <c>--udenfor 60 --rigtig C:\mappe</c> uses the real index, search, tidy-up and file work on the folders in C:\mappe, which
/// also take the place of the user's own folders. Nothing is recycled, opened, registered in Windows or sent over the network.
/// </para>
/// <para>The script asks for more in bed-om.txt in the data folder: "billede|path", "serie|path|20", "tema|Light", "flyt|file|folder", or
/// "stille|20", which leaves the file alone for so many seconds, so it is not measured with the rest.</para>
/// </summary>
internal sealed class Outside(int seconds, string? folders, ThemeKind? theme)
{
    public static Outside? Requested { get; private set; }

    public static string[] TakeArguments(string[] arguments)
    {
        if (arguments is not ["--udenfor", var seconds, .. var rest])
        {
            return arguments;
        }

        string? folders = null;
        ThemeKind? theme = null;
        if (rest is ["--rigtig", var folder, ..])
        {
            folders = folder;
            rest = rest[2..];
        }

        if (rest is ["--tema", var kind, ..])
        {
            theme = Enum.Parse<ThemeKind>(kind, ignoreCase: true);
            rest = rest[2..];
        }

        Requested = new Outside(int.Parse(seconds, System.Globalization.CultureInfo.InvariantCulture), folders, theme);
        return folders is null ? ["--demo", .. rest] : rest;
    }

    /// <summary>The real parts without the ones that would be noticed outside the window, or null for the demo.</summary>
    public AppParts? MakeParts(Action<string> tell)
    {
        if (folders is null)
        {
            return null;
        }

        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(AppPaths.OverrideVariable)))
        {
            throw new InvalidOperationException("STIFINDER_DATA skal være sat, så brugerens eget indeks ikke bliver rørt.");
        }

        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", null);
        HttpClient.DefaultProxy = new System.Net.WebProxy("http://127.0.0.1:9");
        var known = Directory.GetDirectories(folders).Order(StringComparer.CurrentCultureIgnoreCase).Select(path => new KnownFolder(Path.GetFileName(path), path)).ToList();
        var paths = AppPaths.Default();
        if (!File.Exists(paths.SettingsFile))
        {
            // Without this the usual folders would be read, and they are the user's own. So is the usual hotkey.
            new SettingsStore(paths).Save(new AppSettings { IndexedFolders = [.. known.Select(folder => folder.Path)], AiEnabled = false, Hotkey = "Ctrl+Alt+Shift+F9" });
        }

        var parts = Composition.CreateReal(new NothingRecycled(new DesktopFiles()));
        var shell = new DemoShell(tell);
        return parts with
        {
            KnownFolders = known,
            Browse = shell.Browse,
            Services = parts.Services with { Editors = shell, Shell = shell, ShellMenu = new DemoShellMenu(), Autostart = new DemoAutostart() },
        };
    }

    public void Prepare(App app, Window window)
    {
        if (theme is { } kind)
        {
            ThemeManager.Force(kind);
        }

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Left = -6000;
        window.Top = 200;
        var request = Path.Combine(app.Parts!.Services.Paths.Root, "bed-om.txt");
        var looking = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(120) };
        looking.Tick += (_, _) => Answer();
        looking.Start();
        _ = QuitLaterAsync();

        void Answer()
        {
            if (!File.Exists(request))
            {
                return;
            }

            var words = File.ReadAllText(request).Trim().Split('|');
            File.Delete(request);
            switch (words)
            {
                case ["billede", var path]:
                    Pictures.Save(window, ThemeManager.Current, 1, path);
                    break;
                case ["serie", var path, var count]:
                    _ = TakeSeriesAsync(path, int.Parse(count, System.Globalization.CultureInfo.InvariantCulture));
                    break;
                case ["tema", var kind]:
                    ThemeManager.Force(Enum.Parse<ThemeKind>(kind));
                    break;
                case ["stille", var pause]:
                    looking.Stop();
                    _ = LookAgainAsync(TimeSpan.FromSeconds(int.Parse(pause, System.Globalization.CultureInfo.InvariantCulture)));
                    break;
                case ["flyt", var file, var folder]:
                    _ = app.MainModel!.Actions.PutAsync([file], folder, move: true); // what a paste does, without the user's clipboard
                    break;
            }
        }

        async Task LookAgainAsync(TimeSpan pause)
        {
            await Task.Delay(pause);
            looking.Start();
        }

        // Shows the animations: one picture after the other as fast as they can be taken.
        async Task TakeSeriesAsync(string path, int count)
        {
            for (var i = 0; i < count; i++)
            {
                Pictures.Save(window, ThemeManager.Current, 1, $"{path}-{i:00}.png");
                await Dispatcher.Yield(DispatcherPriority.Background);
            }
        }

        async Task QuitLaterAsync()
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds));
            app.Quit();
        }
    }

    private sealed class NothingRecycled(IDesktopFiles files) : IDesktopFiles
    {
        public void Move(string source, string destination) => files.Move(source, destination);

        public void Recycle(string path) => throw Refusal();

        public void CopyInto(IReadOnlyList<string> paths, string targetFolder, IntPtr owner) => files.CopyInto(paths, targetFolder, owner);

        public void MoveInto(IReadOnlyList<string> paths, string targetFolder, IntPtr owner) => files.MoveInto(paths, targetFolder, owner);

        public void RecycleAll(IReadOnlyList<string> paths, IntPtr owner) => throw Refusal();

        public string Rename(string path, string newName) => files.Rename(path, newName);

        public string CreateFolder(string parent, string name = "Ny mappe") => files.CreateFolder(parent, name);

        private static IOException Refusal() => new("Prøven smider ikke noget i papirkurven.");
    }
}
#endif
