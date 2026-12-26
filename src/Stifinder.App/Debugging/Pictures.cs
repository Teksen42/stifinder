#if DEBUG
using System.Globalization;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Stifinder.App.Demo;
using Stifinder.App.Navigation;
using Stifinder.App.Platform;
using Stifinder.App.Theme;
using Stifinder.App.ViewModels;
using Stifinder.App.Views;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.Debugging;

/// <summary>
/// Takes pictures of the window in the demo, one for each scene, without touching the mouse or the keyboard:
/// <c>Stifinder.exe --billeder C:\mappe [--scene hjem,mappe] [--tema light] [--str 900x700] [--skala 1.5] [--tekst 1.5]</c>.
/// Only in debug builds. A window takes the keyboard focus even outside the screen, so run it on a desktop of its own.
/// </summary>
internal sealed class Pictures(string folder, string[]? scenes, ThemeKind theme, Size size, double scale, double text)
{

    private App _app = null!;
    private System.Windows.Controls.ContextMenu? _menu;

    public static Pictures? Requested { get; private set; }

    public static string? Language { get; private set; }

    private MainWindow Window => _app.Shown!;

    private MainViewModel Main => _app.MainModel!;

    private DemoIndex Index => (DemoIndex)_app.Parts!.Services.Index;

    /// <summary>Takes out its own arguments and leaves the rest.</summary>
    public static string[] TakeArguments(string[] arguments)
    {
        if (arguments is not ["--billeder", var folder, ..])
        {
            return arguments;
        }

        var options = arguments.Skip(2).Chunk(2).Where(pair => pair.Length == 2).ToDictionary(pair => pair[0], pair => pair[1]);
        var size = options.GetValueOrDefault("--str", "1240x820").Split('x');
        var text = double.Parse(options.GetValueOrDefault("--tekst", "1"), CultureInfo.InvariantCulture);
        Requested = new Pictures(
            folder,
            options.TryGetValue("--scene", out var scenes) ? scenes.Split(',') : null,
            Enum.Parse<ThemeKind>(options.GetValueOrDefault("--tema", "Dark"), ignoreCase: true),
            new Size(double.Parse(size[0], CultureInfo.InvariantCulture), double.Parse(size[1], CultureInfo.InvariantCulture)),
            double.Parse(options.GetValueOrDefault("--skala", "1"), CultureInfo.InvariantCulture),
            text);
        TextSize.Force(text);
        Language = options.GetValueOrDefault("--sprog");
        return ["--demo"];
    }

    public void Fail(Exception e)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "fejl.txt"), e.ToString());
    }

    public void Prepare(Window window)
    {
        Motion.IsPaused = true;
        ThemeManager.Force(theme);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Left = -6000;
        window.Top = 200;
        window.Width = size.Width;
        window.Height = size.Height;
        window.SourceInitialized += (_, _) =>
        {
            Load.NeverActivate(window);
            if (scale != 1)
            {
                VisualTreeHelper.SetRootDpi(window, new DpiScale(scale, scale));
            }
        };
    }

    public async Task TakeAsync(App app)
    {
        _app = app;
        Directory.CreateDirectory(folder);
        try
        {
            // The first frame of a window outside the screen comes late, so the window shows something else first.
            Main.Go(Location.Settings);
            await Task.Delay(700);
            await Settle();
            foreach (var (name, scene) in Scenes())
            {
                if (scenes is null || scenes.Contains(name))
                {
                    await scene();
                    await Settle();
                    Save(name);
                }
            }
        }
        catch (Exception e)
        {
            Fail(e);
        }

        _app.Quit();
    }

    private IEnumerable<(string Name, Func<Task> Scene)> Scenes()
    {
        yield return ("hjem", () =>
        {
            Index.Freeze(1240);
            Main.Go(Location.Home);
            Window.Light.Place(new Point(size.Width * 0.72, 210));
            return Task.Delay(1200);
        }
        );
        yield return ("mappe", async () =>
        {
            Index.Freeze(3800);
            Main.Go(Location.Folder(DemoWorld.User + @"\Downloads"));
            Window.Light.Place(new Point(600, 300));
            await Main.Folder.Idle;
        }
        );
        yield return ("mappe-valgt", async () =>
        {
            Main.Go(Location.Folder(DemoWorld.User + @"\Documents\GitHub\" + DemoFiles.Housing));
            await Main.Folder.Idle;
            await Settle();
            Window.FolderPage.Mark(1, 2);
        }
        );
        yield return ("visning", ChooseReadmeAsync);
        yield return ("hurtigt-kig", async () =>
        {
            await ChooseReadmeAsync(); // each scene can be asked for alone
            Main.Preview.ToggleQuick();
            await Task.Delay(400);
        }
        );
        yield return ("mappe-peg", async () =>
        {
            Main.Go(Location.Folder(DemoWorld.User + @"\Documents\GitHub"));
            await Main.Folder.Idle;
            await Settle();
            Window.FolderPage.HoverForPicture(2);
        }
        );
        yield return ("omdoeb", async () =>
        {
            Main.Go(Location.Folder(Path.Combine(DemoWorld.User, DemoFiles.ReportFolder)));
            await Main.Folder.Idle;
            await Settle();
            Window.FolderPage.Mark(1);
            await Settle();
            Main.Folder.RenameCommand.Execute(null);
        }
        );
        yield return ("sti", async () =>
        {
            Main.Go(Location.Folder(Path.Combine(DemoWorld.User, DemoFiles.DatabaseFolder)));
            await Main.Folder.Idle;
            Main.EditPathCommand.Execute(null);
        }
        );
        yield return ("menu", async () =>
        {
            Main.Go(Location.Folder(DemoWorld.User + @"\Documents\GitHub"));
            await Main.Folder.Idle;
            await Settle();
            Window.FolderPage.Mark(0);
            await Settle();
            _menu = Window.FolderPage.MakeMenuForPicture();
            _menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _menu.Arrange(new Rect(_menu.DesiredSize)); // it asks for its icons now
            await Settle();
        }
        );
        yield return ("tom", async () =>
        {
            Main.Go(Location.Folder(DemoWorld.User + @"\Documents\GitHub\" + DemoFiles.Housing + @"\docs"));
            await Main.Folder.Idle;
        }
        );
        yield return ("soegning", async () =>
        {
            Main.Go(Location.Home);
            Main.Search.Question = Say("kontrakt", "contract");
            await Main.Search.Idle;
            Main.Search.MoveDown();
            Main.Search.MoveDown();
        }
        );
        yield return ("taenker", async () =>
        {
            Main.Search.Question = Say("find min kontrakt fra novafikt", "find my contract from novafikt");
            await Main.Search.Idle;
            _ = Main.Search.EnterAsync();
            await Task.Delay(300);
        }
        );
        yield return ("svar", async () =>
        {
            Main.Search.Question = "";
            Main.Search.Question = Say("find min kontrakt fra novafikt", "find my contract from novafikt");
            await Main.Search.EnterAsync();
        }
        );
        yield return ("forkert-sti", async () =>
        {
            Main.Search.Question = DemoWorld.User + @"\Documents\GitHub\" + DemoFiles.Housing[..^1] + "t";
            await Main.Search.EnterAsync();
        }
        );
        yield return ("forkert-sti-felt", async () =>
        {
            Main.Go(Location.Folder(DemoWorld.User + @"\Documents\GitHub"));
            await Main.Folder.Idle;
            Main.EditPathCommand.Execute(null);
            await Task.Delay(300);
            Main.PathInput = DemoWorld.User + @"\Dokuments\GitHub\" + Say("madplen", "meel-plan");
            await Main.CommitPathCommand.ExecuteAsync(null);
            _menu = Window.Path.GuessMenu;
            _menu?.IsOpen = false; // it is a window of its own
        }
        );
        yield return ("passer-ikke", async () =>
        {
            _app.Parts!.Services.Keys.Remove();
            Main.AiHintDismissed = false;
            Main.Search.Question = "";
            Main.Search.Question = Say("find min kontrakt fra fjordværk", "find my contract from fjordvaerk");
            await Main.Search.EnterAsync();
        }
        );
        yield return ("passer-ikke-claude", async () =>
        {
            _app.Parts!.Services.Keys.Save("demo-8K2q");
            Main.Search.Question = "";
            Main.Search.Question = Say("find min kontrakt fra fjordværk", "find my contract from fjordvaerk");
            await Main.Search.EnterAsync();
        }
        );
        yield return ("ingen", async () =>
        {
            Main.Search.Question = Say("blæksprutte opskrift", "octopus recipe");
            await Main.Search.Idle;
        }
        );
        yield return ("uden-noegle", async () =>
        {
            _app.Parts!.Services.Keys.Remove();
            Main.Search.Question = Say("lønseddel", "payslip");
            await Main.Search.EnterAsync();
            await Settle();
        }
        );
        yield return ("ryd-op-valg", () =>
        {
            _app.Parts!.Services.Keys.Save("demo-8K2q");
            Main.Go(Location.Tidy());
            return Main.Tidy.Idle;
        }
        );
        yield return ("ryd-op", async () =>
        {
            Main.Go(Location.Tidy(DemoWorld.User + @"\Downloads"));
            Main.Tidy.UseClaude = true;
            await Main.Tidy.Idle;
            Main.Tidy.Groups[0].Items[1].IsSelected = false;
        }
        );
        yield return ("ryd-op-gjort", async () =>
        {
            Main.Go(Location.Tidy(DemoWorld.User + @"\Downloads"));
            await Main.Tidy.Idle;
            await Main.Tidy.ExecuteCommand.ExecuteAsync(null);
        }
        );
        yield return ("ryd-op-nej", async () =>
        {
            Main.Go(Location.Tidy(DemoWorld.User + @"\Documents\GitHub\" + DemoFiles.Chess));
            await Main.Tidy.Idle;
        }
        );
        yield return ("indstillinger", () =>
        {
            Main.Go(Location.Settings);
            return Task.CompletedTask;
        }
        );
        yield return ("indstillinger-sprog", async () =>
        {
            Main.Go(Location.Settings);
            await Settle();
            var settings = Main.Settings;
            settings.Language = settings.Languages.First(language => language.Id != Core.Text.Speech.Language);
        }
        );
        yield return ("indstillinger-ned", async () =>
        {
            Main.Go(Location.Settings);
            await Settle();
            Window.SettingsPage.ScrollForPicture(1);
        }
        );
        yield return ("mange", MeasureManyFilesAsync);
        yield return ("forbrug", MeasureLoadAsync);
        yield return ("besked", async () =>
        {
            Main.Go(Location.Home);
            await Settle();
            Main.Tell(Say("“boligradar” åbner i VS Code (demo)", "“housing-radar” opens in VS Code (demo)"));
        }
        );
        yield return ("afbrudt", async () =>
        {
            ((DemoTidy)_app.Parts!.Services.Tidy).Interrupt(1);
            Main.Go(Location.Home);
            await Task.Delay(500);
        }
        );
        yield return ("afbrudt-ryd-op", () =>
        {
            Main.Go(Location.Tidy());
            return Main.Tidy.Idle;
        }
        );
    }

    private async Task ChooseReadmeAsync()
    {
        Main.Go(Location.Folder(DemoWorld.User + @"\Documents\GitHub\" + DemoFiles.Housing));
        await Main.Folder.Idle;
        await Settle();
        Window.FolderPage.Mark(Main.Folder.Items.IndexOf(Main.Folder.Items.First(item => item.Name == "README.md")));
        await Task.Delay(400);
    }

    /// <summary>Writes what the window costs at rest, under a moving mouse and while a list is scrolled.</summary>
    private async Task MeasureLoadAsync()
    {
        Motion.IsPaused = false;
        Index.Freeze(1240);
        var world = (DemoWorld)_app.Parts!.Folders;
        for (var i = 0; i < 400; i++)
        {
            world.Add(new DemoNode($@"{DemoWorld.User}\Mange\måling {i}.csv", false, 1000 + i, DateTime.UtcNow.AddMinutes(-i)));
        }

        var load = new Load(Window);
        Main.Go(Location.Home);
        await Task.Delay(5000); // the start is over
        for (var round = 0; round < 2; round++) // the computer changes its own speed, so everything is measured twice
        {
            Main.Go(Location.Home);
            await load.RestAsync("Hjem, stille");
            await load.MoveAsync("Hjem, musen flytter sig");
            Main.Go(Location.Folder(DemoWorld.User + @"\Mange"));
            await Main.Folder.Idle;
            await Task.Delay(1500);
            await load.RestAsync("Mappe, stille");
            await load.MoveAsync("Mappe, musen flytter sig");
            await load.ScrollAsync("Mappe, der rulles");
            Main.Go(Location.Settings);
            await load.MoveAsync("Indstillinger, musen");
        }

        await File.WriteAllTextAsync(Path.Combine(folder, "forbrug.txt"), load.Text);
    }

    /// <summary>Opens a folder with 12.000 files and writes how long the window was busy at a time.</summary>
    private async Task MeasureManyFilesAsync()
    {
        const string Folder = DemoWorld.User + @"\Mange";
        var world = (DemoWorld)_app.Parts!.Folders;
        for (var i = 0; i < 12_000; i++)
        {
            world.Add(new DemoNode($@"{Folder}\måling {i}.csv", false, 1000 + i, DateTime.UtcNow.AddMinutes(-i)));
        }

        var longest = TimeSpan.Zero;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var last = clock.Elapsed;
        var beat = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(5) };
        beat.Tick += (_, _) =>
        {
            longest = clock.Elapsed - last > longest ? clock.Elapsed - last : longest;
            last = clock.Elapsed;
        };
        beat.Start();
        Main.Go(Location.Folder(Folder));
        await Main.Folder.Idle;
        await _app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        var shown = clock.Elapsed;
        await Task.Delay(500);
        var open = longest;
        longest = TimeSpan.Zero;
        Main.Folder.SortBy(Files.SortColumn.Size);
        await Task.Delay(500);
        beat.Stop();
        await File.WriteAllTextAsync(
            Path.Combine(folder, "tal.txt"),
            $"12.000 filer: vist efter {shown.TotalMilliseconds:0} ms, længste stop {open.TotalMilliseconds:0} ms, længste stop ved ny sortering {longest.TotalMilliseconds:0} ms");
    }

    private async Task Settle()
    {
        // Icons come from another thread and lists make their rows after the first layout.
        for (var i = 0; i < 4; i++)
        {
            await _app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(90);
        }

        for (var waited = 0; waited < 100 && !((FileIcons)_app.Parts!.Icons).IsIdle; waited++)
        {
            await Task.Delay(100);
        }

        await _app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private void Save(string name)
    {
        var suffix = $"{(theme == ThemeKind.Dark ? "" : "-" + theme.ToString().ToLowerInvariant())}{(size.Width == 1240 ? "" : $"-{size.Width:0}")}{(scale == 1 ? "" : $"-{scale * 100:0}pct")}{(text == 1 ? "" : $"-tekst{text * 100:0}")}";
        Save(Window, theme, scale, Path.Combine(folder, name + suffix + ".png"), _menu);
        _menu = null;
    }

    internal static void Save(Window window, ThemeKind theme, double scale, string path, System.Windows.Controls.ContextMenu? menu = null)
    {
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(Draw((FrameworkElement)window.Content, theme, scale, menu)) } };
        using var file = File.Create(path);
        encoder.Save(file);
    }

    /// <summary>
    /// Draws the window without the screen, so it also works on a desktop nobody looks at. What is missing is the wallpaper
    /// that Mica lets through; its usual grey is put in instead. An open menu would be a window of its own, so it is laid on top.
    /// </summary>
    private static RenderTargetBitmap Draw(FrameworkElement root, ThemeKind theme, double scale, System.Windows.Controls.ContextMenu? menu)
    {
        var area = new Rect(LayoutInformation.GetLayoutSlot(root).Size); // bigger text makes the grid itself count in bigger steps
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(theme == ThemeKind.Dark ? new SolidColorBrush(Color.FromRgb(0x20, 0x21, 0x24)) : Brushes.WhiteSmoke, null, area);
            context.DrawImage(DrawVisual(root, area.Width, area.Height, scale), area);
            if (menu is not null)
            {
                menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                menu.Arrange(new Rect(menu.DesiredSize));
                menu.UpdateLayout();
                context.DrawImage(DrawVisual(menu, menu.ActualWidth, menu.ActualHeight, scale), new Rect(380, 150, menu.ActualWidth, menu.ActualHeight));
            }
        }

        return DrawVisual(visual, area.Width, area.Height, scale);
    }


    private static RenderTargetBitmap DrawVisual(Visual visual, double width, double height, double scale)
    {
        var target = new RenderTargetBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        target.Render(visual);
        return target;
    }
}
#endif
