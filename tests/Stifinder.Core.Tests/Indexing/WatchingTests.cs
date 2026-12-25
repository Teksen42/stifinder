using Stifinder.Core.Indexing;
using Stifinder.Core.Model;

namespace Stifinder.Core.Tests.Indexing;

/// <summary>What happens while the index is running. Windows tells about changes in its own time, so these wait for conditions.</summary>
public sealed class WatchingTests : IAsyncDisposable
{
    private readonly IndexerFixture _fixture = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private TempFolder Files => _fixture.Files;

    private FileIndexer Index => _fixture.Index;

    public ValueTask DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    public async Task Sees_new_changed_and_deleted_files()
    {
        await _fixture.StartAsync();

        Files.Write("ny.txt", "helt ny");
        await _fixture.UntilAsync(() => _fixture.Search("helt ny").Length == 1, "ny fil");
        var id = _fixture.Entry("ny.txt").Id;

        Files.Write("ny.txt", "ændret nu");
        await _fixture.UntilAsync(() => _fixture.Search("aendret").Length == 1, "ændret fil");
        Assert.Empty(_fixture.Search("helt ny"));
        Assert.Equal(id, _fixture.Entry("ny.txt").Id);

        File.Delete(Files.Combine("ny.txt"));
        await _fixture.UntilAsync(() => !_fixture.Has("ny.txt"), "slettet fil");
        Assert.Empty(_fixture.Search("aendret"));
        Assert.Null(Index.GetText(id));
        Assert.Empty(Index.Snapshot());
    }

    [Fact]
    public async Task A_renamed_file_keeps_its_id_and_text()
    {
        Files.Write("gammelt navn.txt", "samme indhold");
        await _fixture.StartAsync();
        var id = _fixture.Entry("gammelt navn.txt").Id;

        File.Move(Files.Combine("gammelt navn.txt"), Files.Combine("nyt navn.txt"));
        await _fixture.UntilAsync(() => _fixture.Has("nyt navn.txt"), "omdøbt fil");

        Assert.Equal(id, _fixture.Entry("nyt navn.txt").Id);
        Assert.Equal("samme indhold", _fixture.Text("nyt navn.txt"));
        Assert.Equal(["nyt navn.txt"], _fixture.Names());

        File.Move(Files.Combine("nyt navn.txt"), Files.Combine("NYT navn.txt"));
        await _fixture.UntilAsync(() => _fixture.Names() is ["NYT navn.txt"], "kun store og små bogstaver er ændret");
        Assert.Equal(id, _fixture.Entry("nyt navn.txt").Id);
    }

    [Fact]
    public async Task A_file_moved_to_another_folder_keeps_its_id_and_text()
    {
        Files.Write("rod.txt", "samme indhold");
        Directory.CreateDirectory(Files.Combine("Skole"));
        await _fixture.StartAsync();
        var id = _fixture.Entry("rod.txt").Id;

        File.Move(Files.Combine("rod.txt"), Files.Combine(@"Skole\rod.txt"));
        await _fixture.UntilAsync(() => _fixture.Has(@"Skole\rod.txt") && !_fixture.Has("rod.txt"), "flyttet fil");

        Assert.Equal(id, _fixture.Entry(@"Skole\rod.txt").Id);
        Assert.Equal("samme indhold", _fixture.Text(@"Skole\rod.txt"));
    }

    [Fact]
    public async Task A_renamed_folder_takes_everything_along()
    {
        for (var i = 0; i < 20; i++)
        {
            Files.Write($@"gammel\{i}\fil.txt", "indhold nummer " + i);
        }

        await _fixture.StartAsync();
        var ids = Enumerable.Range(0, 20).Select(i => _fixture.Entry($@"gammel\{i}\fil.txt").Id).ToList();

        Directory.Move(Files.Combine("gammel"), Files.Combine("ny"));
        await _fixture.UntilAsync(() => _fixture.Has(@"ny\19\fil.txt") && !_fixture.Has("gammel"), "omdøbt mappe");

        Assert.Equal(ids, Enumerable.Range(0, 20).Select(i => _fixture.Entry($@"ny\{i}\fil.txt").Id));
        Assert.Equal(41, Index.Snapshot().Count);
        Assert.Equal("indhold nummer 7", _fixture.Text(@"ny\7\fil.txt"));
        Assert.All(Index.Snapshot(), entry => Assert.StartsWith(Files.Combine("ny"), entry.Path, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Folders_can_come_from_outside_and_go_again()
    {
        using var outside = new TempFolder();
        outside.Write(@"mappe\under\a.txt", "udefra");
        outside.Write(@"mappe\node_modules\b.txt", "udefra");
        await _fixture.StartAsync();

        Directory.Move(outside.Combine("mappe"), Files.Combine("mappe"));
        await _fixture.UntilAsync(() => _fixture.Search("udefra").Length > 0, "mappe udefra");
        Assert.Equal(["mappe", @"mappe\under", @"mappe\under\a.txt"], _fixture.Names());

        Directory.Move(Files.Combine("mappe"), outside.Combine("mappe"));
        await _fixture.UntilAsync(() => Index.Snapshot().Count == 0, "mappe ud igen");
        Assert.Empty(_fixture.Search("udefra"));
    }

    [Fact]
    public async Task A_deleted_folder_takes_everything_along()
    {
        Files.Write(@"a\b\c\d.txt", "dybt nede");
        Files.Write(@"ab\e.txt", "ved siden af");
        await _fixture.StartAsync();

        Directory.Delete(Files.Combine("a"), recursive: true);
        await _fixture.UntilAsync(() => !_fixture.Has("a"), "slettet mappe");

        Assert.Equal(["ab", @"ab\e.txt"], _fixture.Names());
        Assert.Empty(_fixture.Search("dybt"));
    }

    /// <summary>Word writes a new file, moves the old one away and gives the new one its name.</summary>
    [Fact]
    public async Task Saving_the_way_word_does_keeps_the_id()
    {
        Files.WriteBytes("brev.docx", TestFiles.Docx(TestFiles.Paragraph("første udgave")));
        await _fixture.StartAsync();
        var id = _fixture.Entry("brev.docx").Id;

        Files.Write("~$brev.docx", "ejer");
        Files.WriteBytes("~WRD0001.tmp", TestFiles.Docx(TestFiles.Paragraph("anden udgave")));
        File.Move(Files.Combine("brev.docx"), Files.Combine("~WRL0002.tmp"));
        File.Move(Files.Combine("~WRD0001.tmp"), Files.Combine("brev.docx"));
        File.Delete(Files.Combine("~WRL0002.tmp"));
        File.Delete(Files.Combine("~$brev.docx"));
        await _fixture.UntilAsync(() => _fixture.Search("anden").Length == 1, "gemt fra Word");

        Assert.Equal(["brev.docx"], _fixture.Names());
        Assert.Equal(id, _fixture.Entry("brev.docx").Id);
        Assert.Empty(_fixture.Search("foerste"));
    }

    [Fact]
    public async Task Changes_in_folders_that_are_left_out_change_nothing()
    {
        Files.Write(@"app\package.json", "{}");
        await _fixture.StartAsync();
        var version = Index.Version;

        Files.Write(@"app\node_modules\x\index.js", "a");
        Files.Write(@"app\dist\bundle.js", "b");
        Files.Write("~$låst.docx", "c");
        Files.Write("mærke.txt", "nu er vi forbi");
        await _fixture.UntilAsync(() => _fixture.Has("mærke.txt"), "filen efter de andre");

        Assert.Equal(["app", @"app\package.json", "mærke.txt"], _fixture.Names());
        Assert.True(Index.Version > version);
    }

    [Fact]
    public async Task When_windows_loses_count_everything_is_looked_at_again()
    {
        _fixture.Options = _fixture.Options with { WatchBuffer = 4096 };
        _fixture.Replace(_fixture.Create());
        await _fixture.StartAsync();

        Parallel.For(0, 3000, i => Files.Write($@"mange filer med lange navne {i % 10}\{i} {new string('x', 60)}.bin"));
        await _fixture.UntilAsync(() => Index.Progress.FilesSeen == 3000, "alle filer trods for lille buffer");

        Files.Write("bagefter.txt", "stadig i gang");
        await _fixture.UntilAsync(() => _fixture.Has("bagefter.txt"), "ændringer ses stadig");
    }

    [Fact]
    public async Task A_folder_that_disappears_and_comes_back_is_found_by_a_new_scan()
    {
        var root = Files.Combine("rod");
        Files.Write(@"rod\a.txt", "x");
        _fixture.Settings = _fixture.Settings with { IndexedFolders = [root] };
        await _fixture.StartAsync();
        Assert.Single(Index.Snapshot());

        Directory.Move(root, Files.Combine("væk"));
        await Index.RescanAsync(Token);
        await _fixture.IdleAsync();
        Assert.Empty(Index.Snapshot());

        Directory.Move(Files.Combine("væk"), root);
        await Index.RescanAsync(Token);
        Files.Write(@"rod\b.txt", "y");
        await _fixture.UntilAsync(() => Index.Snapshot().Count == 2, "mappen overvåges igen");
    }

    [Fact]
    public async Task A_file_that_is_written_all_the_time_is_only_read_now_and_then()
    {
        var reads = 0;
        _fixture.Options = _fixture.Options with
        {
            BusyFileDelay = TimeSpan.FromMilliseconds(1500),
            ReadText = (path, reader, limits, token) =>
            {
                Interlocked.Increment(ref reads);
                return FileText.Read(path, reader, limits, token);
            },
        };
        _fixture.Replace(_fixture.Create());
        await _fixture.StartAsync();

        for (var i = 0; i < 100; i++)
        {
            Files.Write("log.txt", "linje " + i);
            await Task.Delay(15, Token);
            await _fixture.IdleAsync();
        }

        Assert.InRange(reads, 1, 15);
        await _fixture.UntilAsync(() => _fixture.Search("linje 99").Length == 1, "den sidste ændring er med");
    }

    [Fact]
    public async Task A_change_while_the_file_is_being_read_is_not_lost()
    {
        using var reading = new SemaphoreSlim(0);
        using var goOn = new SemaphoreSlim(0);
        var first = true;
        _fixture.Options = _fixture.Options with
        {
            ReadText = (path, reader, limits, token) =>
            {
                var result = FileText.Read(path, reader, limits, token);
                if (first)
                {
                    first = false;
                    reading.Release();
                    goOn.Wait(token);
                }

                return result;
            },
        };
        _fixture.Replace(_fixture.Create());
        Files.Write("a.txt", "gammelt");
        await Index.StartAsync(Token);
        await reading.WaitAsync(Token);
        Files.Write("a.txt", "splinternyt");
        await UntilSizeAsync("splinternyt".Length);

        goOn.Release();
        await _fixture.IdleAsync();

        Assert.Equal("splinternyt", _fixture.Text("a.txt"));

        async Task UntilSizeAsync(int size)
        {
            while (Index.Find(Files.Combine("a.txt"))?.Size != size)
            {
                await Task.Delay(10, Token);
            }
        }
    }

    [Fact]
    public async Task A_file_deleted_while_it_is_being_read_leaves_nothing_behind()
    {
        using var reading = new SemaphoreSlim(0);
        using var goOn = new SemaphoreSlim(0);
        _fixture.Options = _fixture.Options with
        {
            ReadText = (path, reader, limits, token) =>
            {
                var result = FileText.Read(path, reader, limits, token);
                reading.Release();
                goOn.Wait(token);
                return result;
            },
        };
        _fixture.Replace(_fixture.Create());
        Files.Write("a.txt", "spøgelse");
        await Index.StartAsync(Token);
        await reading.WaitAsync(Token);
        File.Delete(Files.Combine("a.txt"));
        while (_fixture.Has("a.txt"))
        {
            await Task.Delay(10, Token);
        }

        goOn.Release();
        await _fixture.IdleAsync();

        Assert.Empty(Index.SearchContent(["spoegelse"]));
        Assert.Equal((0, 0), (Index.Progress.ContentTotal, Index.Progress.FilesSeen));
    }

    [Fact]
    public async Task Files_can_come_and_go_quickly()
    {
        await _fixture.StartAsync();
        var random = new Random(5);
        for (var round = 0; round < 300; round++)
        {
            var name = $@"m{random.Next(4)}\f{random.Next(8)}.txt";
            switch (random.Next(5))
            {
                case 0:
                    File.Delete(Files.Write(name));
                    break;
                case 1 when Directory.Exists(Files.Combine("m1")) && !Directory.Exists(Files.Combine("m9")):
                    Directory.Move(Files.Combine("m1"), Files.Combine("m9"));
                    break;
                case 2 when Directory.Exists(Files.Combine("m9")) && !Directory.Exists(Files.Combine("m1")):
                    Directory.Move(Files.Combine("m9"), Files.Combine("m1"));
                    break;
                case 3 when Directory.Exists(Files.Combine("m2")):
                    Directory.Delete(Files.Combine("m2"), recursive: true);
                    break;
                default:
                    Files.Write(name, "runde" + round);
                    break;
            }
        }

        await _fixture.UntilAsync(() => _fixture.Names().SequenceEqual(OnDisk()), "indekset er som disken");
        foreach (var entry in Index.Snapshot().Where(entry => !entry.IsFolder))
        {
            Assert.Equal(await File.ReadAllTextAsync(entry.Path, Token), Index.GetText(entry.Id) ?? "");
        }

        string[] OnDisk() => [.. Directory.EnumerateFileSystemEntries(Files.Path, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(Files.Path, path)).Order(StringComparer.Ordinal)];
    }

    [Fact]
    public async Task Text_in_pictures_waits_for_the_other_text_and_for_power()
    {
        var order = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var isLow = true;
        _fixture.Settings = _fixture.Settings with { ReadTextInImages = true };
        _fixture.Options = _fixture.Options with
        {
            CanReadPictures = () => true,
            IsBatteryLow = () => Volatile.Read(ref isLow),
            ReadText = (path, reader, limits, token) =>
            {
                order.Enqueue(Path.GetExtension(path));
                var result = FileText.Read(path, reader, limits, token);
                return Path.GetFileName(path) == "scan.pdf" ? result with { LooksScanned = true } : result;
            },
            ReadPicture = (path, _, _, _) =>
            {
                order.Enqueue("billede" + Path.GetExtension(path));
                return MaskedText.From("genkendt i " + Path.GetFileNameWithoutExtension(path) + " 010203-1234");
            },
        };
        _fixture.Replace(_fixture.Create());
        Files.Write("a.png");
        Files.Write(@"app\package.json", "{}");
        Files.Write(@"app\logo.png");
        Files.WriteBytes("scan.pdf", TestFiles.Pdf("Forside"));
        for (var i = 0; i < 30; i++)
        {
            Files.Write($"{i}.txt", "tekst");
        }

        // On low battery the rest counts as finished, or nobody would ever stop waiting.
        await _fixture.StartAsync();
        Assert.DoesNotContain(order, what => what.StartsWith("billede", StringComparison.Ordinal));
        Assert.Equal(ContentState.Pending, _fixture.Entry("a.png").Content);
        Assert.Equal(ContentState.Pending, _fixture.Entry("scan.pdf").Content);
        Assert.Equal(["scan.pdf"], _fixture.Search("forside")); // what little text there is can be found already

        Volatile.Write(ref isLow, false);
        await _fixture.UntilAsync(() => _fixture.Search("genkendt").Length == 2, "billeder læst med strøm på");
        Assert.Equal("genkendt i a [CPR]", _fixture.Text("a.png"));
        Assert.Equal("Forside\ngenkendt i scan [CPR]", _fixture.Text("scan.pdf"));
        Assert.Equal(ContentState.Indexed, _fixture.Entry("scan.pdf").Content);
        Assert.Equal(ContentState.NotApplicable, _fixture.Entry(@"app\logo.png").Content);

        // Nothing is read again after a restart.
        order.Clear();
        await _fixture.RestartAsync();
        Assert.Empty(order);
    }

    [Fact]
    public async Task Reading_pictures_can_be_switched_on_and_off()
    {
        _fixture.Options = _fixture.Options with
        {
            CanReadPictures = () => true,
            ReadPicture = (path, _, _, _) => MaskedText.From("genkendt"),
        };
        _fixture.Replace(_fixture.Create());
        Files.Write("a.png");
        Files.WriteBytes("scan.pdf", TestFiles.Pdf("Forside"));
        await _fixture.StartAsync();
        Assert.Equal((ContentState.NotApplicable, ContentState.Indexed), (_fixture.Entry("a.png").Content, _fixture.Entry("scan.pdf").Content));

        _fixture.Settings = _fixture.Settings with { ReadTextInImages = true };
        await Index.RescanAsync(Token);
        await _fixture.IdleAsync();
        Assert.Equal(["a.png", "scan.pdf"], _fixture.Search("genkendt"));

        _fixture.Settings = _fixture.Settings with { ReadTextInImages = false };
        await Index.RescanAsync(Token);
        Files.Write("b.png");
        await _fixture.UntilAsync(() => _fixture.Has("b.png"), "nyt billede");
        Assert.Equal(ContentState.NotApplicable, _fixture.Entry("b.png").Content);
        Assert.Equal(["a.png", "scan.pdf"], _fixture.Search("genkendt")); // what has been read is kept
    }

    [Fact]
    public async Task A_pdf_the_text_reader_gives_up_on_is_tried_as_pictures()
    {
        _fixture.Settings = _fixture.Settings with { ReadTextInImages = true };
        _fixture.Options = _fixture.Options with
        {
            CanReadPictures = () => true,
            ReadPicture = (path, _, _, _) => Path.GetFileName(path) == "sær.pdf" ? MaskedText.From("reddet") : throw new InvalidDataException(),
        };
        _fixture.Replace(_fixture.Create());
        Files.Write("sær.pdf", "ikke rigtig en pdf");
        Files.Write("brudt.pdf", "heller ikke en pdf");

        await _fixture.StartAsync();

        Assert.Equal(["sær.pdf"], _fixture.Search("reddet"));
        Assert.Equal(ContentState.Failed, _fixture.Entry("brudt.pdf").Content);
    }

    /// <summary>iPhone pictures need an add-on from the Store. That is not a mistake in the picture.</summary>
    [Fact]
    public async Task A_picture_windows_cannot_open_is_left_with_its_name()
    {
        var reads = 0;
        _fixture.Settings = _fixture.Settings with { ReadTextInImages = true };
        _fixture.Options = _fixture.Options with
        {
            CanReadPictures = () => true,
            ReadPicture = (_, _, _, _) =>
            {
                Interlocked.Increment(ref reads);
                throw new IOException(null, unchecked((int)0x88982F50));
            },
        };
        _fixture.Replace(_fixture.Create());
        Files.Write("ferie.heic", "x");

        await _fixture.StartAsync();
        await _fixture.RestartAsync();

        Assert.Equal(ContentState.NotApplicable, _fixture.Entry("ferie.heic").Content);
        Assert.Equal(1, reads);
    }

    [Fact]
    public async Task Reads_a_real_picture_and_a_real_scan()
    {
        Assert.SkipUnless(PictureText.IsAvailable, "Windows har intet sprog til tekstgenkendelse her.");
        _fixture.Settings = _fixture.Settings with { ReadTextInImages = true };
        var letter = await TestFiles.PngAsync("Depositum for lejligheden\nNummer 010203-1234");
        Files.WriteBytes("billede.png", letter);
        Files.WriteBytes("indscannet.pdf", TestFiles.ScannedPdf(letter));

        await _fixture.StartAsync();

        Assert.Equal(["billede.png", "indscannet.pdf"], _fixture.Search("depositum"));
        Assert.Equal(["billede.png", "indscannet.pdf"], _fixture.Search("cpr"));
        Assert.Empty(_fixture.Search("1234", "010203"));
    }
}
