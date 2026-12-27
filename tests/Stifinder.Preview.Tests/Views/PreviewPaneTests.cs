using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Stifinder.Core.Drawing;
using Stifinder.Core.Model;
using Stifinder.Preview.Content;
using Stifinder.Preview.Files;
using Stifinder.Preview.Tests.Drawing;
using Stifinder.Preview.Views;

namespace Stifinder.Preview.Tests.Views;

public sealed partial class PreviewPaneTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static void Press(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static Button ButtonWith(DependencyObject parent, string text) =>
        Ui.All<Button>(parent).First(button => button.IsVisible && (button.Content as string == text || Ui.TextOf(button).Contains(text, StringComparison.Ordinal)));

    [Fact]
    public Task Nothing_chosen_and_a_file_that_is_gone() => Ui.RunAsync(() => Ui.WithPaneAsync(null, async pane =>
    {
        Assert.Contains("Vælg en fil", Ui.TextOf(pane), StringComparison.Ordinal);
        pane.Path = _folder.Combine("væk.txt");
        await Ui.SettleAsync(pane);
        Assert.Contains("findes ikke længere", Ui.TextOf(pane), StringComparison.Ordinal);
    }));

    [Theory]
    [InlineData(300)]
    [InlineData(1000)]
    public Task Name_facts_and_content_are_on_screen(double width) => Ui.RunAsync(async () =>
    {
        var path = _folder.Write("Brev til udlejer.txt", "Kære Mette\n\nVandhanen drypper.");
        await Ui.WithPaneAsync(path, pane =>
        {
            var text = Ui.TextOf(pane);
            foreach (var expected in new[] { "Brev til udlejer.txt", "Tekstfil", "Vandhanen drypper.", "Linjer", "Ændret", "Oprettet", "i dag kl.", "Kopiér sti" })
            {
                Assert.Contains(expected, text, StringComparison.Ordinal);
            }

            return Task.CompletedTask;
        }, width);
    });

    /// <summary>
    /// From the first user test, 25 December 2026: a screen reader said "CodeLine { Text = ..." and
    /// "<>z__ReadOnlyArray`1[System.String]", because a row without a name is read as what C# calls it.
    /// </summary>
    [Theory]
    [InlineData("a.cs", "var x = 1;", "Tom linje", "Linjer: 3")]
    [InlineData("a.txt", "Kære Mette", "Tom linje", "Linjer: 3")]
    [InlineData("a.md", "Overskrift", "punkt", "Skillelinje", "Vare; Pris")]
    [InlineData("a.csv", "Vare; Pris", "Mælk; 12", "Tom række")]
    [InlineData("a.xlsx", "Januar", "Februar", "1; 7")]
    [InlineData("a.zip", "mappe/brev.txt, 3 byte")]
    [InlineData("a.pdf", "Side 1", "Side 2", "Sider: 2")]
    [InlineData("mappe", "ny.txt: i dag kl.")]
    public Task A_screen_reader_hears_the_text_and_not_the_code(string name, params string[] expected) => Ui.RunAsync(async () =>
    {
        var path = _folder.Combine(name);
        _ = name switch
        {
            "a.cs" => _folder.Write(name, "var x = 1;\n\nx++;"),
            "a.txt" => _folder.Write(name, "Kære Mette\n\nVandhanen drypper."),
            "a.md" => _folder.Write(name, "# Overskrift\n\n- punkt\n\n---\n\n| Vare | Pris |\n|---|---|\n| Mælk | 12 |\n"),
            "a.csv" => _folder.Write(name, "Vare;Pris\nMælk;12\n;\nBrød;30\n"),
            "a.xlsx" => OfficeFiles.Excel(path, ("Januar", "<row r=\"1\"><c r=\"A1\"><v>7</v></c></row>"), ("Februar", "<row r=\"1\"><c r=\"A1\"><v>8</v></c></row>")),
            "a.zip" => OfficeFiles.Zip(path, ("mappe/brev.txt", "hej")),
            "a.pdf" => SampleFiles.Pdf(path, "en", "to"),
            _ => _folder.Write("mappe/ny.txt", "x"),
        };
        foreach (var width in new[] { 300, 1000 }) // the facts are one list when it is narrow, and another when it is wide
        {
            await Ui.WithPaneAsync(path, pane =>
            {
                var names = Ui.SpokenIn(pane);
                Assert.DoesNotContain(names, spoken => spoken.Contains(" { ", StringComparison.Ordinal) || spoken.Contains('`', StringComparison.Ordinal) || spoken.Contains("Stifinder.", StringComparison.Ordinal) || spoken.Contains("System.", StringComparison.Ordinal));
                Assert.Contains(names, spoken => spoken.StartsWith("Ændret: i dag kl.", StringComparison.Ordinal));
                foreach (var text in expected)
                {
                    Assert.True(names.Exists(spoken => spoken.StartsWith(text, StringComparison.Ordinal)), $"Ingen siger \"{text}\", men: {string.Join(" | ", names)}");
                }

                return Task.CompletedTask;
            }, width);
        }
    });

    [Fact]
    public Task Every_kind_can_be_shown_after_each_other_and_none_is_locked() => Ui.RunAsync(async () =>
    {
        string[] paths =
        [
            SampleFiles.Picture(_folder.Combine("a.png"), 800, 600, alpha: 90),
            SampleFiles.Pdf(_folder.Combine("a.pdf"), "en", "to"),
            OfficeFiles.Word(_folder.Combine("a.docx"), OfficeFiles.Paragraph("hej", "<w:pStyle w:val=\"Titel\"/>")),
            OfficeFiles.Excel(_folder.Combine("a.xlsx"), ("a", "<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>"), ("b", "")),
            OfficeFiles.PowerPoint(_folder.Combine("a.pptx"), OfficeFiles.Shape("title", "hej")),
            _folder.Write("a.csv", "a;b\n1;2\n"),
            _folder.Write("a.md", "# hej\n\n- [x] a\n\n> b\n\n```cs\nvar a = 1;\n```\n\n---\n\n|a|b|\n|--|--|\n|1|2|\n"),
            _folder.Write("a.cs", "class A;"),
            OfficeFiles.Zip(_folder.Combine("a.zip"), ("b.txt", "x")),
            SampleFiles.Sound(_folder.Combine("a.wav"), 1),
            _folder.Write("a.pdf.pdf", "ikke en pdf"),
            _folder.Write("tom.txt"),
            _folder.Write("program.exe", "x"),
        ];
        await Ui.WithPaneAsync(_folder.Path, async pane =>
        {
            foreach (var path in paths)
            {
                pane.Path = path;
                await Ui.SettleAsync(pane);
                Assert.Contains(Path.GetFileName(path), Ui.TextOf(pane), StringComparison.Ordinal);

                var elsewhere = path + ".flyttet";
                File.Move(path, elsewhere);
                using (new FileStream(elsewhere, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                }

                File.Delete(elsewhere);
            }
        });
    });

    [Fact]
    public Task Only_what_is_on_screen_is_drawn() => Ui.RunAsync(async () =>
    {
        var pdf = SampleFiles.Pdf(_folder.Combine("a.pdf"), [.. Enumerable.Range(1, 300).Select(i => $"Side {i}")]);
        await Ui.WithPaneAsync(pdf, async pane =>
        {
            Assert.InRange(Ui.All<PdfPageView>(pane).Count(), 1, 5);
            Assert.Contains("Side 1 af 300", Ui.TextOf(pane), StringComparison.Ordinal);

            pane.Path = _folder.Write("a.cs", string.Concat(Enumerable.Repeat("var x = 1;\n", 15_000)));
            await Ui.SettleAsync(pane);
            Assert.InRange(Ui.All<CodeText>(pane).Count(), 5, 200);

            pane.Path = _folder.Write("a.md", string.Concat(Enumerable.Repeat("Et afsnit.\n\n", 5000)));
            await Ui.SettleAsync(pane);
            Assert.InRange(Ui.All<DocBlockView>(pane).Count(), 5, 200);

            pane.Path = _folder.Write("a.csv", string.Concat(Enumerable.Repeat("a;b;c\n", 1000)));
            await Ui.SettleAsync(pane);
            Assert.InRange(Ui.All<TableRowView>(pane).Count(), 5, 200);
        });
    });

    [Fact]
    public Task Pdf_pages_are_drawn_and_counted_while_scrolling() => Ui.RunAsync(async () =>
    {
        var pdf = SampleFiles.Pdf(_folder.Combine("a.pdf"), [.. Enumerable.Range(1, 40).Select(i => $"Side {i}")]);
        await Ui.WithPaneAsync(pdf, async pane =>
        {
            await Ui.WaitForAsync(() => Ui.All<PdfPageView>(pane).Any(page => page is { Page: 0, IsDrawn: true }));
            Ui.All<ScrollViewer>(pane).First(scroll => scroll.ScrollableHeight > 0).ScrollToEnd();
            await Ui.WaitForAsync(() => Ui.TextOf(pane).Contains("Side 40 af 40", StringComparison.Ordinal));
            await Ui.WaitForAsync(() => Ui.All<PdfPageView>(pane).Any(page => page is { Page: 39, IsDrawn: true }));
        });
    });

    [Fact]
    public Task A_page_that_takes_long_says_that_it_is_being_drawn() => Ui.RunAsync(() => Ui.WithPaneAsync(
        HostilePdf.Endless(_folder.Combine("uendelig.pdf")),
        pane => Ui.WaitForAsync(() => Ui.TextOf(pane).Contains("Tegner siden", StringComparison.Ordinal)),
        limits: DrawingLimits.Usual with { Longest = TimeSpan.FromMinutes(5) }));

    [Fact]
    public Task A_page_that_windows_never_finishes_says_so_and_can_be_opened() => Ui.RunAsync(async () =>
    {
        var bad = HostilePdf.Endless(_folder.Combine("uendelig.pdf"));
        await Ui.WithPaneAsync(bad, async pane =>
        {
            await Ui.WaitForAsync(() => Ui.TextOf(pane).Contains("Siden kunne ikke vises", StringComparison.Ordinal));
            string? opened = null;
            pane.OpenCommand = new Command(path => opened = path);
            Press(Ui.All<Button>(Ui.All<PdfView>(pane).Single()).Single(button => button.IsVisible));
            Assert.Equal(bad, opened);

            // The window has been free all along, and the next file is shown as usual.
            pane.Path = SampleFiles.Pdf(_folder.Combine("god.pdf"), "Side et");
            await Ui.SettleAsync(pane);
            await Ui.WaitForAsync(() => Ui.All<PdfPageView>(pane).Any(page => page.IsDrawn));
            Assert.DoesNotContain("kunne ikke", Ui.TextOf(pane), StringComparison.Ordinal);
        }, limits: DrawingLimits.Usual with { Longest = TimeSpan.FromSeconds(5) });
    });

    [Fact]
    public Task No_process_is_left_when_the_window_closes() => Ui.RunAsync(async () =>
    {
        foreach (var path in new[] { SampleFiles.Pdf(_folder.Combine("a.pdf"), "en", "to"), HostilePdf.Endless(_folder.Combine("uendelig.pdf")) })
        {
            DrawingHost? drawing = null;
            var process = 0;
            await Ui.WithPaneAsync(path, async pane =>
            {
                await Task.Delay(300);
                drawing = pane.Drawing;
                process = drawing.ProcessId!.Value;
                Assert.True(Drawings.IsRunning(process));
            });

            await Drawings.WaitUntilGoneAsync(process);
            Assert.Null(drawing!.ProcessId);
        }
    });

    [Fact]
    public Task The_process_stays_while_a_pdf_is_shown_and_goes_when_it_is_not() => Ui.RunAsync(async () =>
    {
        var pdf = SampleFiles.Pdf(_folder.Combine("a.pdf"), "en", "to");
        await Ui.WithPaneAsync(pdf, async pane =>
        {
            var process = pane.Drawing.ProcessId!.Value;
            await Task.Delay(3000); // half as long again as it stays when nothing is shown
            Assert.True(Drawings.IsRunning(process));

            pane.Path = _folder.Write("a.txt", "x");
            await Ui.SettleAsync(pane);
            await Drawings.WaitUntilGoneAsync(process);

            // Hidden, as when the window goes to the tray.
            pane.Path = pdf;
            await Ui.SettleAsync(pane);
            process = pane.Drawing.ProcessId!.Value;
            pane.Visibility = Visibility.Collapsed;
            await Drawings.WaitUntilGoneAsync(process);
        }, limits: DrawingLimits.Usual with { Idle = TimeSpan.FromSeconds(2) });
    });

    /// <summary>The window lays text out itself. Before there was a limit, these held it for more than a minute.</summary>
    [Theory]
    [InlineData("a.txt")]
    [InlineData("a.md")]
    [InlineData("a.csv")]
    [InlineData("a.docx")]
    [InlineData("a.zip")]
    public Task Text_made_to_be_slow_does_not_hold_the_window(string name) => Ui.RunAsync(async () =>
    {
        var path = _folder.Combine(name);
        var slow = "a" + new string('\u0301', name == "a.zip" ? 30_000 : 90_000);
        _ = name switch
        {
            "a.docx" => OfficeFiles.Word(path, OfficeFiles.Paragraph(slow)),
            "a.zip" => OfficeFiles.Zip(path, (slow, "x")),
            _ => _folder.Write(name, slow),
        };
        var clock = Stopwatch.StartNew();
        await Ui.WithPaneAsync(path, pane =>
        {
            // A table draws its cells itself, so there is no text to find.
            Assert.True(Ui.All<TableView>(pane).Any() || Ui.TextOf(pane).Contains("a\u0301", StringComparison.Ordinal));
            return Task.CompletedTask;
        });
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"{clock.Elapsed}");
    });

    [Fact]
    public Task Quick_changes_between_files_end_with_the_right_one() => Ui.RunAsync(async () =>
    {
        string[] paths =
        [
            SampleFiles.Pdf(_folder.Combine("en.pdf"), "a"),
            HostilePdf.Endless(_folder.Combine("uendelig.pdf")),
            _folder.Write("a.txt", "tekst"),
            SampleFiles.Pdf(_folder.Combine("to.pdf"), "a", "b"),
        ];
        await Ui.WithPaneAsync(null, async pane =>
        {
            var random = new Random(3);
            for (var i = 0; i < 60; i++)
            {
                pane.Path = paths[random.Next(paths.Length)];
                await Task.Delay(random.Next(0, 90));
            }

            pane.Path = paths[3];
            await Ui.SettleAsync(pane);
            await Ui.WaitForAsync(() => Ui.All<PdfPageView>(pane).Any(page => page is { Page: 0, IsDrawn: true }));
            Assert.Contains("Side 1 af 2", Ui.TextOf(pane), StringComparison.Ordinal);
            Assert.Contains("to.pdf", Ui.TextOf(pane), StringComparison.Ordinal);
        });
    });

    [Fact]
    public Task A_cloud_file_has_a_button_and_is_not_opened() => Ui.RunAsync(async () =>
    {
        var files = new CloudOnly();
        await Ui.WithPaneAsync(@"C:\sky\Eksamensplan.pdf", pane =>
        {
            string? opened = null;
            pane.OpenCommand = new Command(path => opened = path);
            Assert.Contains("Filen ligger kun i OneDrive", Ui.TextOf(pane), StringComparison.Ordinal);

            Press(ButtonWith(pane, "Hent og åbn"));

            Assert.Equal(@"C:\sky\Eksamensplan.pdf", opened);
            Assert.Equal(0, files.Opened);
            return Task.CompletedTask;
        }, files: files);
    });

    [Fact]
    public Task Open_and_copy_path() => Ui.RunAsync(async () =>
    {
        var path = _folder.Write("a.txt", "x");
        await Ui.WithPaneAsync(path, pane =>
        {
            string? copied = null, opened = null;
            pane.Copy = text => copied = text;
            pane.OpenCommand = new Command(path => opened = path);

            Press(ButtonWith(pane, "Kopiér sti"));
            Press(ButtonWith(pane, "Åbn"));

            Assert.Equal(path, copied);
            Assert.Equal(path, opened);
            Assert.Contains("Kopieret", Ui.TextOf(pane), StringComparison.Ordinal);
            return Task.CompletedTask;
        });
    });

    [Fact]
    public Task A_click_on_a_link_asks_the_window_first() => Ui.RunAsync(async () =>
    {
        await Ui.WithPaneAsync(_folder.Write("a.md", "[net](https://example.com/a)"), pane =>
        {
            var asked = new List<Uri>();
            pane.LinkRequested += (_, e) =>
            {
                asked.Add(e.Address);
                e.Handled = true; // or the test would open a browser
            };
            var link = Ui.All<TextBlock>(pane).SelectMany(text => text.Inlines).OfType<Hyperlink>().Single();
            Assert.Equal("https://example.com/a", link.ToolTip);

            link.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent, link));

            Assert.Equal([new Uri("https://example.com/a")], asked);
            return Task.CompletedTask;
        });
    });

    [Fact]
    public Task A_hidden_pane_reads_nothing_until_it_is_shown() => Ui.RunAsync(async () =>
    {
        var files = new CloudOnly();
        await Ui.WithPaneAsync(null, async pane =>
        {
            pane.Visibility = Visibility.Collapsed;
            pane.Path = @"C:\sky\a.txt";
            await Ui.SettleAsync(pane);
            Assert.Equal(0, files.Looked);

            pane.Visibility = Visibility.Visible;
            await Ui.SettleAsync(pane);
            Assert.Equal(1, files.Looked);
        }, files: files);
    });

    [Fact]
    public Task A_slow_file_says_that_it_is_being_read() => Ui.RunAsync(async () =>
    {
        var files = new Slow();
        var path = _folder.Write("a.ukendt-endelse", "Vandhanen drypper.");
        await Ui.WithPaneAsync(null, async pane =>
        {
            pane.Path = path;
            await Ui.WaitForAsync(() => Ui.TextOf(pane).Contains("Læser filen", StringComparison.Ordinal));
            Assert.Contains("a.ukendt-endelse", Ui.TextOf(pane), StringComparison.Ordinal);
            Assert.Contains(Ui.All<ProgressBar>(pane), bar => bar is { IsVisible: true, IsIndeterminate: true, ActualHeight: > 0 });

            files.Go.Set();
            await Ui.SettleAsync(pane);
            await Ui.WaitForAsync(() => !Ui.TextOf(pane).Contains("Læser filen", StringComparison.Ordinal));
            Assert.DoesNotContain(Ui.All<ProgressBar>(pane), bar => bar.IsVisible);
        }, files: files);
    });

    [LibraryImport("winmm.dll", EntryPoint = "waveOutGetNumDevs")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint WaveOutGetNumDevs();

    [Fact]
    public Task Playing_stops_and_lets_go_when_another_file_is_chosen() => Ui.RunAsync(async () =>
    {
        Assert.SkipWhen(WaveOutGetNumDevs() == 0, "Der er ingen lydudgang på computeren, så Windows afspiller ikke noget.");
        var sound = SampleFiles.Sound(_folder.Combine("a.wav"), 30);
        await Ui.WithPaneAsync(sound, async pane =>
        {
            var play = Ui.All<Button>(pane).First(button => button.ToolTip as string == "Afspil");
            Press(play);
            await Ui.WaitForAsync(() => Ui.All<MediaElement>(pane).Any(player => player.NaturalDuration.HasTimeSpan));
            Assert.Equal("Sæt på pause", play.ToolTip);

            pane.Release();
            await Ui.WaitForAsync(() => CanOpenAlone(sound));
            Assert.Empty(Ui.All<MediaElement>(pane));

            Press(play);
            await Ui.WaitForAsync(() => Ui.All<MediaElement>(pane).Any(player => player.NaturalDuration.HasTimeSpan));
            pane.Path = _folder.Write("a.txt", "x");
            await Ui.SettleAsync(pane);
            await Ui.WaitForAsync(() => CanOpenAlone(sound));
        });
    });

    [Fact]
    public Task Colours_follow_the_theme_and_can_be_replaced() => Ui.RunAsync(async () =>
    {
        try
        {
            await Ui.WithPaneAsync(_folder.Write("a.cs", "var a = \"x\";"), async pane =>
            {
                // The old view is still there while it fades out, and must be gone afterwards.
                async Task SettleOnOneAsync()
                {
                    await Ui.SettleAsync(pane);
                    await Ui.WaitForAsync(() => Ui.All<CodeText>(pane).Count() == 1);
                }

                Color ColourOfString() => ((SolidColorBrush)Ui.All<CodeText>(pane).Single().Inlines.Last(run => run is Run { Text: "\"x\"" }).Foreground).Color;
                var light = ColourOfString();
                Application.Current.ThemeMode = ThemeMode.Dark;
                await SettleOnOneAsync();
                var dark = ColourOfString();
                Assert.True(dark.R + dark.G + dark.B > light.R + light.G + light.B + 100, $"{light} {dark}");

                Application.Current.Resources[PreviewResources.CodeString] = Brushes.Plum;
                Application.Current.ThemeMode = ThemeMode.Light;
                await SettleOnOneAsync();
                Assert.Equal(Colors.Plum, ColourOfString());
            });
        }
        finally
        {
            Application.Current.Resources.Remove(PreviewResources.CodeString);
            Application.Current.ThemeMode = ThemeMode.Light;
        }
    });

    [Fact]
    public Task A_picture_gets_sharper_when_the_pane_grows() => Ui.RunAsync(async () =>
    {
        await Ui.WithPaneAsync(SampleFiles.Picture(_folder.Combine("a.jpg"), 3000, 2000), async pane =>
        {
            var view = Ui.All<PictureView>(pane).Single();
            var before = view.PixelWidth;
            Window.GetWindow(pane).Width = 900;
            await Ui.WaitForAsync(() => view.PixelWidth > before * 2);
        }, width: 320);
    });

    private static bool CanOpenAlone(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>The command the window gives the pane.</summary>
    private sealed class Command(Action<string> run) : ICommand
    {
        event EventHandler? ICommand.CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => run((string)parameter!);
    }

    /// <summary>A drive that is only just waking up.</summary>
    private sealed class Slow : IPreviewFiles
    {
        private readonly DiskFiles _disk = new();

        public ManualResetEventSlim Go { get; } = new();

        public PreviewItem? Look(string path) => _disk.Look(path);

        public Stream OpenRead(string path)
        {
            Go.Wait(TimeSpan.FromSeconds(10));
            return _disk.OpenRead(path);
        }
    }

    private sealed class CloudOnly : IPreviewFiles
    {
        public int Opened { get; private set; }

        public int Looked { get; private set; }

        public PreviewItem Look(string path)
        {
            Looked++;
            return new PreviewItem(path, Path.GetFileName(path), Path.GetDirectoryName(path)!, "pdf", FileKind.Pdf, 5000, DateTime.Now, DateTime.Now, IsCloudOnly: true);
        }

        public Stream OpenRead(string path)
        {
            Opened++;
            return Stream.Null;
        }
    }
}
