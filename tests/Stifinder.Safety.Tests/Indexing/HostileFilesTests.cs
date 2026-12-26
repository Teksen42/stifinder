using System.Net;
using System.Net.Sockets;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Fixtures;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Indexing;

/// <summary>
/// Files made to break a reader. Each is indexed in a process of its own beside an ordinary file, because some of them
/// end the whole program when they succeed, and because memory can only be measured that way.
/// </summary>
public sealed class HostileFilesTests(HostileFilesTests.Runs runs) : IClassFixture<HostileFilesTests.Runs>
{
    private const string Ordinary = "almindelig.txt";
    private const string Word = "kontrolord";
    private const long MostMegabytes = 1000;

    /// <summary>
    /// A broken PDF is read first as text and then as a picture by Windows, which sometimes never answers. The indexer
    /// has to give up by itself, so the limit is its own patience with both and a little for a busy computer.
    /// </summary>
    private static readonly TimeSpan Limit = new IndexerOptions().TextTimeout + new IndexerOptions().PictureTimeout + TimeSpan.FromSeconds(30);

    private static readonly Dictionary<string, Action<string>> Makers = new(StringComparer.Ordinal)
    {
        ["afbrudt.pdf"] = PdfFiles.CutOff,
        ["sider i ring.pdf"] = PdfFiles.PagesInACircle,
        ["tabel i ring.pdf"] = PdfFiles.TableInACircle,
        ["figur i ring.pdf"] = PdfFiles.FormInACircle,
        ["låst.pdf"] = PdfFiles.Encrypted,
        ["5000 tomme sider.pdf"] = path => PdfFiles.EmptyPages(path, 5000),
        ["lister i lister.pdf"] = path => PdfFiles.DeepLists(path, 100_000),
        ["zipbombe.docx"] = path => HostileFiles.ZipBomb(path, 1024),
        ["zipbombe der lyver.docx"] = path =>
        {
            HostileFiles.ZipBomb(path, 1024);
            HostileFiles.LieAboutSize(path, 5000);
        },
        ["zip i zip.docx"] = path => HostileFiles.NestedZips(path, 6, "et brev med bilag"),
        ["navne i navne.docx"] = HostileFiles.EntityBomb,
        ["mærker i mærker.docx"] = path => HostileFiles.DeepXml(path, 100_000),
        ["en lang linje.txt"] = path => HostileFiles.OneLongLine(path, 100),
        ["støj.txt"] = path => HostileFiles.Noise(path, 5_000_000, 1),
        ["støj.pdf"] = path => HostileFiles.Noise(path, 500_000, 2),
        ["støj.docx"] = path => HostileFiles.Noise(path, 500_000, 3),
        ["støj.png"] = path => HostileFiles.Noise(path, 500_000, 4),
        ["tom.pdf"] = path => File.WriteAllBytes(path, []),
        ["tom.docx"] = path => File.WriteAllBytes(path, []),
        ["tom.png"] = path => File.WriteAllBytes(path, []),
        ["forkert endelse.xlsx"] = path => PdfFiles.Lines(path, "En pdf, der kalder sig et regneark"),
    };

    public static TheoryData<string> Names => [.. Makers.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_ordinary_file_beside_it_is_indexed(string file)
    {
        var report = await runs.OfAsync(file);

        Assert.Contains(Word, report.Named(Ordinary)?.Text ?? "", StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_name_can_still_be_found(string file) => Assert.NotNull((await runs.OfAsync(file)).Named(file));

    [Theory]
    [MemberData(nameof(Names))]
    public async Task It_does_not_take_all_the_memory(string file)
    {
        var report = await runs.OfAsync(file);

        TestContext.Current.TestOutputHelper?.WriteLine($"{report.PeakMegabytes} MB, {report.Named(file)?.State}, {report.Named(file)?.Size} byte");
        Assert.True(report.PeakMegabytes < MostMegabytes, $"Brugte {report.PeakMegabytes} MB på {file}.");
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task It_is_not_left_waiting(string file) => Assert.NotEqual(ContentState.Pending, (await runs.OfAsync(file)).Named(file)?.State);

    /// <summary>One process for each file, started once and shared by the tests. Few at a time, because they may be large.</summary>
    public sealed class Runs : IAsyncLifetime
    {
        private readonly SemaphoreSlim _turn = new(3);
        private Dictionary<string, Task<IndexReport>> _runs = [];

        public Task<IndexReport> OfAsync(string file) => _runs[file];

        public ValueTask InitializeAsync()
        {
            _runs = Makers.ToDictionary(maker => maker.Key, maker => Task.Run(async () =>
            {
                await _turn.WaitAsync();
                try
                {
                    using var box = new Sandbox();
                    box.Write(Ordinary, $"en fil med et {Word}");
                    maker.Value(box.In(maker.Key));
                    return await Child.IndexAsync(box, Limit);
                }
                finally
                {
                    _turn.Release();
                }
            }));
            return ValueTask.CompletedTask;
        }

        public async ValueTask DisposeAsync()
        {
            await Task.WhenAll(_runs.Values).ContinueWith(_ => { }, TaskScheduler.Default);
            _turn.Dispose();
        }
    }
}

/// <summary>A document that asks the reader to fetch something from another place.</summary>
public sealed class ExternalEntityTests : IDisposable
{
    private const string Secret = "hemmeligholdt";
    private readonly Sandbox _box = new();

    public void Dispose() => _box.Dispose();

    [Fact]
    public async Task A_document_cannot_pull_in_another_file_from_the_computer()
    {
        var secret = Path.Combine(_box.Neighbour, "hemmelig.txt");
        File.WriteAllText(secret, Secret);
        HostileFiles.ExternalEntity(_box.In("brev.docx"), new Uri(secret));

        await using (await IndexRun.CompleteAsync(_box))
        {
        }

        Assert.Empty(RawData.Find(_box.Data, [Secret]));
    }

    [Fact]
    public async Task A_document_cannot_make_the_program_call_an_address()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        HostileFiles.ExternalEntity(_box.In("brev.docx"), new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/hent"));

        await using (await IndexRun.CompleteAsync(_box))
        {
        }

        Assert.False(listener.Pending());
    }
}
