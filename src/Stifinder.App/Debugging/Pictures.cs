#if DEBUG
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Stifinder.App.Demo;
using Stifinder.App.Navigation;
using Stifinder.App.Theme;
using Stifinder.App.ViewModels;
using Stifinder.App.Views;

namespace Stifinder.App.Debugging;

/// <summary>
/// Takes pictures of the window in the demo, one for each scene, without touching the mouse or the keyboard:
/// <c>Stifinder.exe --billeder C:\mappe [--scene hjem,mappe] [--tema light] [--str 900x700] [--skala 1.5]</c>.
/// Only in debug builds. The window is placed outside the screen.
/// </summary>
internal sealed partial class Pictures(string folder, string[]? scenes, ThemeKind theme, Size size, double scale)
{
    private App _app = null!;
    private System.Windows.Controls.ContextMenu? _menu;

    public static Pictures? Requested { get; private set; }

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
        Requested = new Pictures(
            folder,
            options.TryGetValue("--scene", out var scenes) ? scenes.Split(',') : null,
            Enum.Parse<ThemeKind>(options.GetValueOrDefault("--tema", "Dark"), ignoreCase: true),
            new Size(double.Parse(size[0], CultureInfo.InvariantCulture), double.Parse(size[1], CultureInfo.InvariantCulture)),
            double.Parse(options.GetValueOrDefault("--skala", "1"), CultureInfo.InvariantCulture));
        return ["--demo"];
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
            await File.WriteAllTextAsync(Path.Combine(folder, "fejl.txt"), e.ToString());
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
        });
        yield return ("mappe", async () =>
        {
            Index.Freeze(3800);
            Main.Go(Location.Folder(DemoWorld.User + @"\Downloads"));
            Window.Light.Place(new Point(600, 300));
            await Main.Folder.Idle;
        });
        yield return ("mappe-valgt", async () =>
        {
            Main.Go(Location.Folder(DemoWorld.User + @"\Documents\GitHub\boligradar"));
            await Main.Folder.Idle;
            await Settle();
            Window.FolderPage.Mark(1, 2);
        });
        yield return ("omdoeb", async () =>
        {
            Main.Go(Location.Folder(DemoWorld.User + @"\Documents\Studie\Projekter"));
            await Main.Folder.Idle;
            await Settle();
            Window.FolderPage.Mark(1);
            await Settle();
            Main.Folder.RenameCommand.Execute(null);
        });
        yield return ("sti", async () =>
        {
            Main.Go(Location.Folder(DemoWorld.User + @"\Documents\Studie\3. semester\Databaser"));
            await Main.Folder.Idle;
            Main.EditPathCommand.Execute(null);
        });
        yield return ("menu", async () =>
        {
            Main.Go(Location.Folder(DemoWorld.User + @"\Documents\GitHub"));
            await Main.Folder.Idle;
            await Settle();
            Window.FolderPage.Mark(0);
            await Settle();
            _menu = Window.FolderPage.MakeMenuForPicture();
        });
        yield return ("tom", async () =>
        {
            Main.Go(Location.Folder(DemoWorld.User + @"\Documents\GitHub\boligradar\docs"));
            await Main.Folder.Idle;
        });
        yield return ("soegning", async () =>
        {
            Main.Go(Location.Home);
            Main.Search.Question = "kontrakt";
            await Main.Search.Idle;
            Main.Search.MoveDown();
            Main.Search.MoveDown();
        });
        yield return ("taenker", async () =>
        {
            Main.Search.Question = "find min kontrakt fra novafikt";
            await Main.Search.Idle;
            _ = Main.Search.EnterAsync();
            await Task.Delay(300);
        });
        yield return ("svar", async () =>
        {
            Main.Search.Question = "";
            Main.Search.Question = "find min kontrakt fra novafikt";
            await Main.Search.EnterAsync();
        });
        yield return ("ingen", async () =>
        {
            Main.Search.Question = "blæksprutte opskrift";
            await Main.Search.Idle;
        });
        yield return ("uden-noegle", async () =>
        {
            _app.Parts!.Services.Keys.Remove();
            Main.Search.Question = "lønseddel";
            await Main.Search.EnterAsync();
            await Settle();
        });
        yield return ("ryd-op-valg", () =>
        {
            _app.Parts!.Services.Keys.Save("demo-8K2q");
            Main.Go(Location.Tidy());
            return Main.Tidy.Idle;
        });
        yield return ("ryd-op", async () =>
        {
            Main.Go(Location.Tidy(DemoWorld.User + @"\Downloads"));
            Main.Tidy.UseClaude = true;
            await Main.Tidy.Idle;
            Main.Tidy.Groups[0].Items[1].IsSelected = false;
        });
        yield return ("ryd-op-gjort", () => Main.Tidy.ExecuteCommand.ExecuteAsync(null));
        yield return ("ryd-op-nej", async () =>
        {
            Main.Go(Location.Tidy(DemoWorld.User + @"\Documents\GitHub\skakmotor"));
            await Main.Tidy.Idle;
        });
        yield return ("indstillinger", () =>
        {
            Main.Go(Location.Settings);
            return Task.CompletedTask;
        });
        yield return ("indstillinger-ned", async () =>
        {
            await Settle();
            Window.SettingsPage.ScrollForPicture(1);
        });
        yield return ("besked", async () =>
        {
            Main.Go(Location.Home);
            await Settle();
            Main.Tell("“boligradar” åbner i VS Code (demo)");
        });
    }

    private async Task Settle()
    {
        // Icons come from another thread and lists make their rows after the first layout.
        for (var i = 0; i < 4; i++)
        {
            await _app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(90);
        }
    }

    private void Save(string name)
    {
        var suffix = $"{(theme == ThemeKind.Dark ? "" : "-" + theme.ToString().ToLowerInvariant())}{(size.Width == 1240 ? "" : $"-{size.Width:0}")}{(scale == 1 ? "" : $"-{scale * 100:0}pct")}";
        BitmapSource picture = Print(new WindowInteropHelper(Window).Handle);
        if (_menu is not null)
        {
            picture = WithMenu(picture, _menu);
            _menu = null;
        }

        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(Path.Combine(folder, name + suffix + ".png"));
        encoder.Save(file);
    }

    /// <summary>Lays the menu on top of the picture. It is drawn on its own, because an open menu would show up on the user's screen.</summary>
    private RenderTargetBitmap WithMenu(BitmapSource picture, System.Windows.Controls.ContextMenu menu)
    {
        menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        menu.Arrange(new Rect(menu.DesiredSize));
        menu.UpdateLayout();
        var drawn = new RenderTargetBitmap((int)(menu.ActualWidth * scale) + 1, (int)(menu.ActualHeight * scale) + 1, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        drawn.Render(menu);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(picture, new Rect(0, 0, picture.PixelWidth, picture.PixelHeight));
            context.DrawImage(drawn, new Rect(380 * scale, 150 * scale, drawn.PixelWidth, drawn.PixelHeight));
        }

        var target = new RenderTargetBitmap(picture.PixelWidth, picture.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return target;
    }

    private static FormatConvertedBitmap Print(nint handle)
    {
        GetWindowRect(handle, out var area);
        var (width, height) = (area.Right - area.Left, area.Bottom - area.Top);
        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, width, height);
        var before = SelectObject(memory, bitmap);
        PrintWindow(handle, memory, 2); // PW_RENDERFULLCONTENT
        SelectObject(memory, before);
        var picture = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        var opaque = new FormatConvertedBitmap(picture, PixelFormats.Bgr32, null, 0);
        opaque.Freeze();
        DeleteObject(bitmap);
        DeleteDC(memory);
        _ = ReleaseDC(0, screen);
        return opaque;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Area
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Area area);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PrintWindow(nint window, nint context, uint flags);

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint context);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint context);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleBitmap(nint context, int width, int height);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint context, nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint context);
}
#endif
