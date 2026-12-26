using System.IO.Compression;
using System.Text;
using Stifinder.Core.Drawing;
using Stifinder.Core.Model;
using Stifinder.Preview.Content;
using Stifinder.Preview.Files;
using Stifinder.Preview.Tests.Drawing;

namespace Stifinder.Preview.Tests.Content;

public sealed class PreviewLoaderTests : IDisposable
{
    private static readonly PreviewSize Size = new(600, 600);

    private readonly TempFolder _folder = new();
    private readonly DrawingHost _drawing = Drawings.Host();
    private readonly DiskFiles _files = new();

    public void Dispose()
    {
        _drawing.Dispose();
        _folder.Dispose();
    }

    private Task<PreviewContent> Load(string path) =>
        new PreviewLoader(_files, _drawing).LoadAsync(_files.Look(path)!, Size, TestContext.Current.CancellationToken);

    private static string? Fact(PreviewContent content, string label) => content.Facts.FirstOrDefault(fact => fact.Label == label)?.Value;

    [Theory]
    [InlineData("a.png", PreviewChoice.Picture)]
    [InlineData("a.HEIC", PreviewChoice.Picture)]
    [InlineData("a.svg", PreviewChoice.Text)]
    [InlineData("a.drawio", PreviewChoice.Text)]
    [InlineData("a.psd", PreviewChoice.Picture)]
    [InlineData("a.pdf", PreviewChoice.Pdf)]
    [InlineData("a.docx", PreviewChoice.Word)]
    [InlineData("a.doc", PreviewChoice.Icon)]
    [InlineData("a.xlsm", PreviewChoice.Excel)]
    [InlineData("a.csv", PreviewChoice.Csv)]
    [InlineData("a.pptx", PreviewChoice.PowerPoint)]
    [InlineData("a.md", PreviewChoice.Markdown)]
    [InlineData("a.cs", PreviewChoice.Text)]
    [InlineData("a.tex", PreviewChoice.Text)]
    [InlineData("a.zip", PreviewChoice.Zip)]
    [InlineData("a.rar", PreviewChoice.Icon)]
    [InlineData("a.mp4", PreviewChoice.Media)]
    [InlineData("a.mp3", PreviewChoice.Media)]
    [InlineData("a.exe", PreviewChoice.Icon)]
    [InlineData("a.lnk", PreviewChoice.Icon)]
    [InlineData("Dockerfile", PreviewChoice.Unknown)]
    [InlineData("a.ukendt", PreviewChoice.Unknown)]
    public void The_kind_of_preview_follows_the_name(string name, object expected) =>
        Assert.Equal(expected, PreviewChoices.For(_files.Look(_folder.Write(name, "x"))!));

    [Fact]
    public async Task Text_code_and_unknown_files()
    {
        var code = Assert.IsType<TextContent>(await Load(_folder.Write("a.cs", "class A\n{\n}\n")));
        Assert.True(code.IsCode);
        Assert.Equal(3, code.Lines.Count);
        Assert.Equal("3", Fact(code, "Linjer"));

        Assert.False(Assert.IsType<TextContent>(await Load(_folder.Write("a.txt", "Kære Torben"))).IsCode);
        Assert.IsType<TextContent>(await Load(_folder.Write("Dockerfile", "FROM scratch")));

        var binary = _folder.Combine("a.ukendt");
        File.WriteAllBytes(binary, [1, 0, 0, 0, 2, 0, 0, 0]);
        Assert.IsType<IconContent>(await Load(binary));
    }

    [Fact]
    public async Task A_huge_text_file_is_read_only_at_the_start()
    {
        var path = _folder.Combine("a.log");
        using (var stream = File.Create(path))
        {
            stream.Write(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("en linje med æøå\n", 50_000))));
            stream.SetLength(3L * 1024 * 1024 * 1024);
        }

        var files = new WatchedFiles();
        var content = Assert.IsType<TextContent>(await new PreviewLoader(files, _drawing).LoadAsync(files.Look(path)!, Size, TestContext.Current.CancellationToken));

        Assert.True(content.IsCut);
        Assert.Null(Fact(content, "Linjer"));
        Assert.InRange(files.Furthest, 1, 1024 * 1024);
    }

    /// <summary>Playing happens in the window's own process, so a file that is too much for the other one is not let in.</summary>
    [Fact]
    public async Task Music_that_stops_the_process_is_not_played()
    {
        var item = _files.Look(SampleFiles.Sound(_folder.Combine("a.wav"), 1))!;
        Assert.True(Assert.IsType<MediaContent>(await Load(item.Path)).CanPlay);

        using var hasty = Drawings.Host(DrawingLimits.Usual with { Longest = TimeSpan.FromMilliseconds(1) }); // before it has even started
        var content = await new PreviewLoader(_files, hasty).LoadAsync(item, Size, TestContext.Current.CancellationToken);
        Assert.False(Assert.IsType<MediaContent>(content).CanPlay);
    }

    [Theory]
    [InlineData("a.wav")]
    [InlineData("a.mp4")]
    public async Task Music_is_not_played_when_there_is_no_process_to_look_at_it(string name)
    {
        var item = _files.Look(SampleFiles.Sound(_folder.Combine(name), 1))!;
        using var nobody = new DrawingHost(_folder.Combine("findes-ikke.exe"), DrawingLimits.Usual);
        var content = await new PreviewLoader(_files, nobody).LoadAsync(item, Size, TestContext.Current.CancellationToken);
        Assert.False(Assert.IsType<MediaContent>(content).CanPlay);
    }

    /// <summary>Knows how far into a file anybody has been.</summary>
    private sealed class WatchedFiles : IPreviewFiles
    {
        private readonly DiskFiles _files = new();

        public long Furthest { get; private set; }

        public PreviewItem? Look(string path) => _files.Look(path);

        public Stream OpenRead(string path) => new Watched(this, _files.OpenRead(path));

        private sealed class Watched(WatchedFiles owner, Stream file) : Stream
        {
            public override bool CanRead => true;

            public override bool CanSeek => true;

            public override bool CanWrite => false;

            public override long Length => file.Length;

            public override long Position { get => file.Position; set => file.Position = value; }

            public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

            public override int Read(Span<byte> buffer)
            {
                var read = file.Read(buffer);
                owner.Furthest = Math.Max(owner.Furthest, file.Position);
                return read;
            }

            public override long Seek(long offset, SeekOrigin origin) => file.Seek(offset, origin);

            public override void Flush()
            {
            }

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            protected override void Dispose(bool disposing)
            {
                file.Dispose();
                base.Dispose(disposing);
            }
        }
    }

    [Fact]
    public async Task Every_kind_of_file_is_shown_and_let_go_of()
    {
        var cases = new (string Path, Type Content, string? Fact, string? Value)[]
        {
            (SampleFiles.Picture(_folder.Combine("a.png"), 800, 600), typeof(PictureContent), "Mål", "800 × 600"),
            (SampleFiles.Pdf(_folder.Combine("a.pdf"), "en", "to"), typeof(PdfContent), "Sider", "2"),
            (OfficeFiles.Word(_folder.Combine("a.docx"), OfficeFiles.Paragraph("hej")), typeof(DocumentContent), "Sider", "3"),
            (OfficeFiles.Excel(_folder.Combine("a.xlsx"), ("a", "<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>")), typeof(TableContent), "Ark", "1"),
            (OfficeFiles.PowerPoint(_folder.Combine("a.pptx"), OfficeFiles.Shape("title", "hej")), typeof(DocumentContent), "Slides", "1"),
            (_folder.Write("a.csv", "a;b\n1;2\n"), typeof(TableContent), "Rækker", "1"),
            (_folder.Write("a.md", "# hej"), typeof(DocumentContent), null, null),
            (OfficeFiles.Zip(_folder.Combine("a.zip"), ("b.txt", "x"), ("c/d.txt", "yy")), typeof(ArchiveContent), "Indhold", "2 filer"),
            (SampleFiles.Sound(_folder.Combine("a.wav"), 1), typeof(MediaContent), "Varighed", "0:01"),
        };
        foreach (var (path, type, label, value) in cases)
        {
            var content = await Drawings.AskUntilAnsweredAsync(() => Load(path), answer => label is null || Fact(answer, label) is not null);
            Assert.IsType(type, content);
            if (label is not null)
            {
                Assert.Equal(value, Fact(content, label));
            }

            // Opening alone is only allowed when nobody else has the file open.
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
            }
        }
    }

    [Fact]
    public async Task A_folder_is_summed_up()
    {
        _folder.Write("mappe/a.txt", "12345");
        var content = Assert.IsType<FolderContent>(await Load(_folder.Combine("mappe")));
        Assert.Equal(1, content.Summary.Files);
    }

    [Theory]
    [InlineData("a.pdf")]
    [InlineData("a.docx")]
    [InlineData("a.xlsx")]
    [InlineData("a.pptx")]
    [InlineData("a.png")]
    [InlineData("a.zip")]
    public async Task A_broken_file_gives_a_calm_message(string name)
    {
        var icon = Assert.IsType<IconContent>(await Load(_folder.Write(name, "dette er ikke en rigtig fil, men der står da noget i den")));
        Assert.NotNull(icon.Message);
        Assert.EndsWith(".", icon.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Empty_files_say_so() =>
        Assert.Equal("Filen er tom.", Assert.IsType<IconContent>(await Load(_folder.Write("a.pdf"))).Message);

    [Fact]
    public async Task A_playlist_called_mp3_cannot_be_played()
    {
        var content = Assert.IsType<MediaContent>(await Load(_folder.Write("a.mp3", "#EXTM3U\nhttp://example.com/x.mp3")));
        Assert.False(content.CanPlay);
    }

    [Fact]
    public async Task A_zip_with_very_many_files_lists_only_some()
    {
        var path = _folder.Combine("a.zip");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            for (var i = 0; i < 3000; i++)
            {
                archive.CreateEntry($"{i}.txt", CompressionLevel.NoCompression);
            }
        }

        var content = Assert.IsType<ArchiveContent>(await Load(path));
        Assert.Equal(PreviewLoader.MostZipItems, content.Items.Count);
        Assert.True(content.IsCut);
    }

    [Theory]
    [InlineData("a.txt")]
    [InlineData("a.pdf")]
    [InlineData("a.png")]
    [InlineData("a.docx")]
    [InlineData("a.zip")]
    [InlineData("a.mp4")]
    [InlineData("a.ukendt")]
    [InlineData("")]
    public async Task A_file_that_is_only_in_the_cloud_is_never_opened(string name)
    {
        var files = new CountingFiles(name.Length == 0);
        var item = files.Look(@"C:\sky\" + name)!;

        var content = Assert.IsType<CloudContent>(await new PreviewLoader(files, _drawing).LoadAsync(item, Size, TestContext.Current.CancellationToken));

        Assert.Equal(0, files.Opened);
        Assert.Contains("ligger kun i OneDrive", content.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_moves_to_the_cloud_meanwhile_is_told_as_that()
    {
        var path = _folder.Write("a.txt", "hej");
        var item = _files.Look(path)!;
        File.SetAttributes(path, FileAttributes.Offline);
        Assert.IsType<CloudContent>(await new PreviewLoader(_files, _drawing).LoadAsync(item, Size, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_file_that_is_gone_or_locked()
    {
        var path = _folder.Write("a.txt", "hej");
        var item = _files.Look(path)!;
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Contains("andet program", Assert.IsType<IconContent>(await new PreviewLoader(_files, _drawing).LoadAsync(item, Size, TestContext.Current.CancellationToken)).Message, StringComparison.Ordinal);
        }

        File.Delete(path);
        Assert.Contains("findes ikke", Assert.IsType<IconContent>(await new PreviewLoader(_files, _drawing).LoadAsync(item, Size, TestContext.Current.CancellationToken)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stops_when_asked()
    {
        var path = _folder.Write("a.txt", "hej");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new PreviewLoader(_files, _drawing).LoadAsync(_files.Look(path)!, Size, new CancellationToken(canceled: true)));
    }

    private sealed class CountingFiles(bool isFolder) : IPreviewFiles
    {
        public int Opened { get; private set; }

        public PreviewItem Look(string path) => new(
            path, Path.GetFileName(path), Path.GetDirectoryName(path)!, Path.GetExtension(path).TrimStart('.'),
            isFolder ? FileKind.Folder : FileKinds.FromExtension(Path.GetExtension(path)), 100, DateTime.Now, DateTime.Now, IsCloudOnly: true);

        public Stream OpenRead(string path)
        {
            Opened++;
            return Stream.Null;
        }
    }
}
