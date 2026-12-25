using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using Stifinder.Core;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Core.Tests;
using Stifinder.Core.Tests.Indexing;

namespace Stifinder.Cli.Tests;

/// <summary>
/// The index with its files read in a process of their own, which here is the real stifinder-cli.exe. The hostile files
/// are made by the test, in its own folder, and can do nothing but trouble the program that reads them.
/// </summary>
public sealed class ReadingProcessTests : IAsyncDisposable
{
    private const long Megabyte = 1024 * 1024;
    private static readonly string Program = Path.Combine(AppContext.BaseDirectory, "stifinder-cli.exe");

    private readonly TempFolder _files = new();
    private readonly TempFolder _data = new();
    private readonly FileIndexer _index;
    private AppSettings _settings;

    public ReadingProcessTests()
    {
        // Without text recognition, except where a test asks for it: a PDF that cannot be read is otherwise handed to
        // Windows' own PDF reader, which is given a minute and a half before it is stopped.
        _settings = new AppSettings { IndexedFolders = [_files.Path], ReadTextInImages = false };
        _index = new FileIndexer(new AppPaths(_data.Path), () => _settings, new IndexerOptions { IsBatteryLow = () => false }, new ReadingHost(Program));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _index.DisposeAsync();
        _files.Dispose();
        _data.Dispose();
    }

    [Fact]
    public async Task Ordinary_files_are_read_as_before_and_personal_numbers_are_hidden()
    {
        _files.WriteBytes("kontrakt.pdf", TestFiles.Pdf("Ansættelseskontrakt med Novafikt\nMedarbejderens nummer er 010203-1234 og der er meget mere tekst her"));
        _files.WriteBytes("referat.docx", TestFiles.Docx(TestFiles.Paragraph("Referat fra mødet i bestyrelsen")));
        _files.Write("noter.txt", "Husk at ringe til banken");
        _files.Write("tom.txt", "");
        _files.Write("halv \ud83d smiley.txt", "Windows tager imod et navn med et halvt tegnpar"); // and it has to arrive as it is

        await StartAsync();

        Assert.Equal(["halv \ud83d smiley.txt", "kontrakt.pdf", "noter.txt", "referat.docx", "tom.txt"], Names(ContentState.Indexed));
        Assert.Contains("Ansættelseskontrakt med Novafikt", Text("kontrakt.pdf"), StringComparison.Ordinal);
        Assert.Contains("[CPR]", Text("kontrakt.pdf"), StringComparison.Ordinal);
        Assert.DoesNotContain("1234", Text("kontrakt.pdf"), StringComparison.Ordinal);
        Assert.Equal("Referat fra mødet i bestyrelsen", Text("referat.docx"));
        Assert.Equal("Husk at ringe til banken", Text("noter.txt"));
        Assert.Single(_index.SearchContent(["bestyrelsen"]));
    }

    [Fact]
    public async Task A_pdf_that_stops_the_process_that_reads_it_does_not_stop_the_program()
    {
        // Two forms that draw each other without end. Read in the program itself, these 700 bytes end it with a stack
        // overflow, which cannot be caught. Here they end a reading process, and the next file gets a new one.
        _files.WriteBytes("farlig.pdf", HostilePdf.FormsThatDrawEachOther());
        _files.WriteBytes("god.pdf", TestFiles.Pdf("En helt almindelig kontrakt med Novafikt og en masse tekst"));
        _files.Write("god.txt", "almindelig tekst");

        await StartAsync();

        Assert.Equal(["farlig.pdf"], Names(ContentState.Failed));
        Assert.Equal(["god.pdf", "god.txt"], Names(ContentState.Indexed));
        Assert.Contains("Novafikt", Text("god.pdf"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_small_pdf_that_unpacks_to_a_mountain_of_text_is_held_to_the_limit_of_memory()
    {
        // 25 KB that take 1 GB to read. That now happens in the reading process, where Windows holds it to a limit, and
        // the program itself, which is this test, does not grow. The file ends up read or given up on, and either is fine.
        _files.WriteBytes("bjerg.pdf", HostilePdf.MountainOfText());
        _files.Write("god.txt", "almindelig tekst");
        using var self = Process.GetCurrentProcess();
        var before = self.PrivateMemorySize64;
        long peak = 0;
        using var watch = new Timer(_ =>
        {
            using var now = Process.GetCurrentProcess();
            peak = Math.Max(peak, now.PrivateMemorySize64);
        }, null, 0, 50);

        await StartAsync();

        Assert.Contains("god.txt", Names(ContentState.Indexed));
        Assert.Empty(Names(ContentState.Pending));
        Assert.True(peak - before < 400 * Megabyte, $"Programmet voksede med {(peak - before) / Megabyte} MB.");
    }

    [Fact]
    public async Task Text_in_pictures_is_read_in_the_reading_process_too()
    {
        Assert.SkipUnless(HasRecognition(), "Windows har intet sprog til tekstgenkendelse her.");
        _settings = _settings with { ReadTextInImages = true };
        _files.WriteBytes("kvittering.png", await TestFiles.PngAsync("Kvittering fra Elgiganten\nGaranti i to aar\nNummer 010203-1234"));

        await StartAsync();

        Assert.Equal(["kvittering.png"], Names(ContentState.Indexed));
        Assert.Contains("Elgiganten", Text("kvittering.png"), StringComparison.Ordinal);
        Assert.DoesNotContain("1234", Text("kvittering.png"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reading_process_that_was_closed_from_outside_does_not_cost_the_next_file()
    {
        _files.Write("første.txt", "tekst");
        await StartAsync();
        foreach (var id in Readers())
        {
            using var reader = Process.GetProcessById(id);
            reader.Kill();
            await reader.WaitForExitAsync(Token);
        }

        _files.Write("anden.txt", "mere tekst");
        for (var i = 0; i < 400 && _index.Find(_files.Combine("anden.txt"))?.Content != ContentState.Indexed; i++)
        {
            await Task.Delay(50, Token);
        }

        Assert.Equal(["anden.txt", "første.txt"], Names(ContentState.Indexed));
    }

    [Fact]
    public async Task The_reading_processes_end_with_the_index()
    {
        _files.Write("noter.txt", "tekst");
        await StartAsync();
        Assert.NotEmpty(Readers());

        await _index.DisposeAsync();

        for (var i = 0; i < 100 && Readers().Count > 0; i++)
        {
            await Task.Delay(50, Token);
        }

        Assert.Empty(Readers());
    }

    [Fact]
    public async Task A_reading_program_that_is_not_there_means_reading_in_the_program_itself()
    {
        var settings = new AppSettings { IndexedFolders = [_files.Path], ReadTextInImages = false };
        using var data = new TempFolder();
        await using var index = new FileIndexer(new AppPaths(data.Path), () => settings, Path.Combine(_files.Path, "findes-ikke.exe"));
        _files.Write("noter.txt", "Husk at ringe til banken");

        await index.StartAsync(Token);
        await index.WaitForIdleAsync(Token).WaitAsync(TimeSpan.FromSeconds(60), Token);

        Assert.Equal(ContentState.Indexed, index.Find(_files.Combine("noter.txt"))!.Content);
        Assert.Contains("Læseprocessen kunne ikke startes", await File.ReadAllTextAsync(Path.Combine(data.Path, "log.txt"), Token), StringComparison.Ordinal);
    }

    private static bool HasRecognition()
    {
        try
        {
            return Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages.Count > 0;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or TypeLoadException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>The reading processes started from the program file next to this test, and not somebody else's.</summary>
    private static List<int> Readers()
    {
        var found = new List<int>();
        foreach (var process in Process.GetProcessesByName("stifinder-cli"))
        {
            using (process)
            {
                try
                {
                    if (!process.HasExited && string.Equals(process.MainModule?.FileName, Program, StringComparison.OrdinalIgnoreCase) && IsChildOfThisTest(process))
                    {
                        found.Add(process.Id);
                    }
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // Gone in the same moment, or not ours to look at.
                }
            }
        }

        return found;
    }

    private static bool IsChildOfThisTest(Process process)
    {
        using var self = Process.GetCurrentProcess();
        return process.StartTime >= self.StartTime;
    }

    private async Task StartAsync()
    {
        await _index.StartAsync(Token);
        await _index.WaitForIdleAsync(Token).WaitAsync(TimeSpan.FromSeconds(100), Token);
    }

    private string[] Names(ContentState state) =>
        [.. _index.Snapshot().Where(entry => !entry.IsFolder && entry.Content == state).Select(entry => entry.Name).Order(StringComparer.Ordinal)];

    private string Text(string name) => _index.GetText(_index.Find(_files.Combine(name))!.Id) ?? "";

    /// <summary>PDF files written by hand, object for object.</summary>
    private static class HostilePdf
    {
        public static byte[] FormsThatDrawEachOther()
        {
            const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << /XObject << /F 5 0 R /G 6 0 R >> >>";
            return Build(
                Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
                Ascii("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
                Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Contents 4 0 R /Resources << /XObject << /F 5 0 R >> >> >>"),
                Stream("", Ascii("/F Do")),
                Stream(Form, Ascii("/G Do /G Do")),
                Stream(Form, Ascii("/F Do /F Do")));
        }

        public static byte[] MountainOfText()
        {
            using var packed = new MemoryStream();
            using (var zlib = new ZLibStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
            {
                var block = Ascii(string.Concat(Enumerable.Repeat("BT /F1 12 Tf (aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa) Tj ET\n", 10_000)));
                for (var i = 0; i < 6; i++)
                {
                    zlib.Write(block);
                }
            }

            return Build(
                Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
                Ascii("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
                Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>"),
                Stream("/Filter /FlateDecode", packed.ToArray()),
                Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"));
        }

        private static byte[] Build(params byte[][] objects)
        {
            using var file = new MemoryStream();
            file.Write("%PDF-1.4\n"u8);
            var offsets = new List<long>();
            for (var i = 0; i < objects.Length; i++)
            {
                offsets.Add(file.Position);
                file.Write(Ascii($"{i + 1} 0 obj\n"));
                file.Write(objects[i]);
                file.Write("\nendobj\n"u8);
            }

            var table = file.Position;
            file.Write(Ascii($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n"));
            foreach (var offset in offsets)
            {
                file.Write(Ascii($"{offset:D10} 00000 n \n"));
            }

            file.Write(Ascii($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n"));
            return file.ToArray();
        }

        private static byte[] Stream(string dictionary, byte[] data) =>
            [.. Ascii($"<< {dictionary} /Length {data.Length} >>\nstream\n"), .. data, .. "\nendstream"u8];

        private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);
    }
}
