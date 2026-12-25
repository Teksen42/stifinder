using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.Core.Tests.Indexing;

public sealed class FileIndexerTests : IAsyncDisposable
{
    private readonly IndexerFixture _fixture = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private TempFolder Files => _fixture.Files;

    private FileIndexer Index => _fixture.Index;

    public ValueTask DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    public async Task Finds_files_and_their_text()
    {
        Files.WriteBytes(@"Arbejde\dokument (3).pdf", TestFiles.Pdf("Ansættelseskontrakt med Novafikt\nDer er meget mere tekst her, og derfor ligner siden ikke et billede"));
        Files.WriteBytes(@"Arbejde\noter.docx", TestFiles.Docx(TestFiles.Paragraph("Referat fra mødet")));
        Files.Write(@"film.mp4", "x");

        await _fixture.StartAsync();

        Assert.Equal(["Arbejde", @"Arbejde\dokument (3).pdf", @"Arbejde\noter.docx", "film.mp4"], _fixture.Names());
        Assert.Equal(["dokument (3).pdf"], _fixture.Search("ansaettelseskontrakt"));
        Assert.Equal(["dokument (3).pdf"], _fixture.Search("med novafikt"));
        Assert.Equal("Referat fra mødet", _fixture.Text(@"Arbejde\noter.docx"));

        var pdf = _fixture.Entry(@"Arbejde\dokument (3).pdf");
        Assert.Equal((FileKind.Pdf, "pdf", ContentState.Indexed, Files.Combine("Arbejde")), (pdf.Kind, pdf.Extension, pdf.Content, pdf.Directory));
        Assert.Equal(new FileInfo(pdf.Path).Length, pdf.Size);
        var folder = _fixture.Entry("Arbejde");
        Assert.Equal((FileKind.Folder, "", 0L, ContentState.NotApplicable), (folder.Kind, folder.Extension, folder.Size, folder.Content));
        Assert.Equal(ContentState.NotApplicable, _fixture.Entry("film.mp4").Content);
        Assert.Null(Index.GetText(folder.Id));

        var progress = Index.Progress;
        Assert.Equal((3, 2, 2, false), (progress.FilesSeen, progress.ContentDone, progress.ContentTotal, progress.IsRunning));
        Assert.InRange(progress.LastFullScanUtc!.Value, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow);
    }

    [Fact]
    public async Task Knows_the_words_of_the_texts()
    {
        Files.Write("notat.txt", "Mødet med Kvistgårdsen. Bilag 123456.");
        Assert.Empty(Index.SimilarWords("kvistgaardsne", 2)); // not started

        await _fixture.StartAsync();

        Assert.Equal(["kvistgaardsen"], Index.SimilarWords("kvistgaardsne", 2));
        Assert.Empty(Index.SimilarWords("123457", 2));
        Assert.Empty(Index.SimilarWords("mode", 2));
    }

    [Fact]
    public async Task Is_empty_and_quiet_before_it_is_started()
    {
        Assert.Empty(Index.Snapshot());
        Assert.Null(Index.Find(Files.Path));
        Assert.Null(Index.GetText(1));
        Assert.Empty(Index.SearchContent(["a"]));
        Assert.False(Index.Progress.IsRunning);
        Assert.Null(Index.Progress.LastFullScanUtc);
        await Index.WaitForIdleAsync(Token);
    }

    [Fact]
    public async Task Personal_numbers_are_nowhere_in_the_files_of_the_index()
    {
        Files.WriteBytes("a.pdf", TestFiles.Pdf("Lejekontrakt for Test Testesen\nCPR-nr. 010203-1234 og en hel del mere tekst"));
        Files.WriteBytes("b.docx", TestFiles.Docx(TestFiles.Paragraph("Nummer 0102", "03", "-1234")));
        Files.WriteBytes("c.xlsx", TestFiles.Xlsx(["010203-1234"], "<row><c t=\"s\"><v>0</v></c><c><v>102031234</v></c></row>"));
        Files.Write("d.txt", "0102031234 og 010203 1234");
        Files.Write("brudt 010203-1234.docx", "ødelagt"); // the reading fails, and that is written in the log
        await _fixture.StartAsync();
        Assert.Equal(["a.pdf", "b.docx", "c.xlsx", "d.txt"], _fixture.Search("cpr"));
        Assert.Contains("[CPR]", _fixture.Text("d.txt"), StringComparison.Ordinal);

        // The name is needed to open the file, but it must not be found by its number.
        var named = _fixture.Entry("brudt 010203-1234.docx");
        Assert.Equal(ContentState.Failed, named.Content);
        Assert.Empty(_fixture.Search("010203", "1234", "0102031234", "010203 1234"));

        await Index.DisposeAsync();
        var log = File.ReadAllText(_fixture.Paths.LogFile);
        Assert.Contains("[CPR].docx", log, StringComparison.Ordinal);
        Assert.DoesNotContain("1234", log, StringComparison.Ordinal);
        using var connection = new SqliteConnection($"Data Source={_fixture.Paths.IndexDatabase};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM words WHERE words MATCH '\"1234\" OR \"010203\" OR \"0102031234\"'";
        Assert.Equal(0L, command.ExecuteScalar());
    }

    [Fact]
    public async Task Remembers_everything_and_reads_nothing_again()
    {
        var reads = 0;
        _fixture.Options = _fixture.Options with
        {
            ReadText = (path, reader, limits, token) =>
            {
                Interlocked.Increment(ref reads);
                return FileText.Read(path, reader, limits, token);
            },
        };
        _fixture.Replace(_fixture.Create());
        Files.Write("a.txt", "første");
        Files.Write("b.txt", "anden");
        Files.Write("brudt.docx", "ødelagt");
        await _fixture.StartAsync();
        var before = Index.Snapshot();
        Assert.Equal(3, reads);

        await _fixture.RestartAsync();

        Assert.Equal(3, reads); // not the broken one either
        Assert.Equal(before, Index.Snapshot());
        Assert.Equal(ContentState.Failed, _fixture.Entry("brudt.docx").Content);
        Assert.Equal(["a.txt"], _fixture.Search("foerste"));

        Files.Write("a.txt", "ændret");
        File.Delete(Files.Combine("b.txt"));
        await _fixture.RestartAsync();

        Assert.Equal(["a.txt"], _fixture.Search("aendret"));
        Assert.Empty(_fixture.Search("foerste", "anden"));
        Assert.Equal(before.Single(entry => entry.Name == "a.txt").Id, _fixture.Entry("a.txt").Id);
    }

    [Fact]
    public async Task The_saved_index_is_there_as_soon_as_it_is_started()
    {
        Files.Write("a.txt", "tekst");
        await _fixture.StartAsync();
        await Index.DisposeAsync();
        _fixture.Replace(_fixture.Create());

        await Index.StartAsync(Token);

        Assert.NotEmpty(Index.Snapshot());
        Assert.Equal(["a.txt"], _fixture.Search("tekst"));
    }

    [Fact]
    public async Task Recognizes_files_that_were_moved_while_it_was_closed()
    {
        Files.Write(@"gammel\a.txt", "indhold a");
        Files.Write(@"gammel\under\b.txt", "indhold b");
        Files.Write("c.txt", "indhold c");
        await _fixture.StartAsync();
        var a = _fixture.Entry(@"gammel\a.txt").Id;
        var b = _fixture.Entry(@"gammel\under\b.txt").Id;
        var c = _fixture.Entry("c.txt").Id;
        var folder = _fixture.Entry("gammel").Id;
        await Index.DisposeAsync();
        Directory.Move(Files.Combine("gammel"), Files.Combine("ny"));
        Directory.CreateDirectory(Files.Combine("andet"));
        File.Move(Files.Combine("c.txt"), Files.Combine(@"andet\omdøbt.txt"));
        _fixture.Options = _fixture.Options with { ReadText = (_, _, _, _) => throw new InvalidOperationException("Må ikke læses igen.") };
        _fixture.Replace(_fixture.Create());

        await _fixture.StartAsync();

        Assert.Equal((a, b, c, folder), (_fixture.Entry(@"ny\a.txt").Id, _fixture.Entry(@"ny\under\b.txt").Id, _fixture.Entry(@"andet\omdøbt.txt").Id, _fixture.Entry("ny").Id));
        Assert.Equal("indhold c", _fixture.Text(@"andet\omdøbt.txt"));
        Assert.Equal("omdøbt.txt", _fixture.Entry(@"andet\omdøbt.txt").Name);
        Assert.False(_fixture.Has(@"gammel\a.txt"));
    }

    [Fact]
    public async Task Memory_is_given_back_after_many_files_are_read_and_after_many_are_forgotten()
    {
        var times = 0;
        _fixture.Options = _fixture.Options with { ManyFiles = 5, GiveMemoryBack = () => Interlocked.Increment(ref times) };
        _fixture.Replace(_fixture.Create());
        for (var i = 0; i < 8; i++)
        {
            Files.Write($@"mange\{i}.txt", "tekst");
        }

        Files.Write(@"andre\a.txt", "tekst");
        await _fixture.StartAsync();
        await _fixture.UntilAsync(() => Volatile.Read(ref times) == 1, "plads efter læsning");

        _fixture.Settings = _fixture.Settings with { ExcludedFolders = [Files.Combine("mange")] };
        await Index.RescanAsync(Token);
        await _fixture.UntilAsync(() => Volatile.Read(ref times) == 2, "plads efter glemte filer");
    }

    [Fact]
    public async Task A_renamed_folder_is_recognized_although_its_time_has_changed()
    {
        Files.Write(@"gammel\a.txt", "indhold");
        await _fixture.StartAsync();
        var folder = _fixture.Entry("gammel").Id;
        await Index.DisposeAsync();
        Directory.Move(Files.Combine("gammel"), Files.Combine("ny"));
        Directory.CreateDirectory(Files.Combine("andet"));
        Directory.SetLastWriteTimeUtc(Files.Combine("ny"), DateTime.UtcNow.AddMinutes(1)); // Windows does this when a file in it changes
        _fixture.Replace(_fixture.Create());

        await _fixture.StartAsync();

        Assert.Equal(folder, _fixture.Entry("ny").Id);
        Assert.NotEqual(folder, _fixture.Entry("andet").Id);
    }

    [Fact]
    public async Task Rescan_follows_the_settings()
    {
        using var other = new TempFolder();
        other.Write("anden.txt", "fra den anden mappe");
        Files.Write(@"a\første.txt", "fra den første mappe");
        Files.Write(@"b\udeladt.txt", "fra den udeladte mappe");
        await _fixture.StartAsync();
        Assert.Equal(["første.txt", "udeladt.txt"], _fixture.Search("mappe"));

        _fixture.Settings = _fixture.Settings with { IndexedFolders = [Files.Path, other.Path], ExcludedFolders = [Files.Combine("b")] };
        await Index.RescanAsync(Token);
        Assert.NotNull(Index.Find(other.Combine("anden.txt"))); // the scan is over when the call returns
        await _fixture.IdleAsync();
        Assert.Equal(["anden.txt", "første.txt"], _fixture.Search("mappe"));
        Assert.False(_fixture.Has("b"));

        _fixture.Settings = _fixture.Settings with { IndexedFolders = [other.Path] };
        await Index.RescanAsync(Token);
        await _fixture.IdleAsync();
        Assert.Equal(["anden.txt"], _fixture.Search("mappe"));
        Assert.Single(Index.Snapshot());

        // The first folder is no longer watched, and the new one is.
        Files.Write(@"a\sen.txt", "for sent");
        other.Write("ny.txt", "ny i den anden mappe");
        await _fixture.UntilAsync(() => Index.Find(other.Combine("ny.txt")) is not null, "ny fil i den nye mappe");
        Assert.Equal(2, Index.Snapshot().Count);
    }

    [Fact]
    public async Task Overlapping_and_missing_folders_are_fine()
    {
        Files.Write(@"a\x.txt", "x");
        _fixture.Settings = _fixture.Settings with { IndexedFolders = [Files.Combine("a"), Files.Path + @"\", Files.Path.ToUpperInvariant(), Files.Combine("findes ikke"), "", "ikke\0en sti"] };

        await _fixture.StartAsync();

        Assert.Equal(2, Index.Snapshot().Count);
    }

    [Fact]
    public async Task The_programs_own_folder_is_not_part_of_the_index()
    {
        Files.Write("a.txt", "x");
        await using var index = new FileIndexer(new AppPaths(Files.Combine("Stifinder")), () => _fixture.Settings, IndexerFixture.Fast);

        await index.StartAsync(Token);
        await index.WaitForIdleAsync(Token);

        Assert.Equal(["a.txt"], index.Snapshot().Select(entry => entry.Name));
    }

    [Fact]
    public async Task Rebuild_reads_everything_again_and_keeps_the_ids()
    {
        Files.Write("a.txt", "før");
        Files.Write("b.txt", "bliver");
        await _fixture.StartAsync();
        var ids = Index.Snapshot().Select(entry => (entry.Id, entry.Name)).ToList();
        var version = Index.Version;

        // Same size and time, so only a full reading can tell.
        var time = File.GetLastWriteTimeUtc(Files.Combine("a.txt"));
        await Index.DisposeAsync();
        Files.Write("a.txt", "gør");
        File.SetLastWriteTimeUtc(Files.Combine("a.txt"), time);
        _fixture.Replace(_fixture.Create());
        await _fixture.StartAsync();
        Assert.Equal("før", _fixture.Text("a.txt"));

        await Index.RebuildAsync(Token);
        await _fixture.IdleAsync();

        Assert.Equal("gør", _fixture.Text("a.txt"));
        Assert.Equal(["b.txt"], _fixture.Search("bliver"));
        Assert.Equal(ids, Index.Snapshot().Select(entry => (entry.Id, entry.Name)));
        Assert.True(Index.Version > 0);
        Assert.True(version > 0);
        await _fixture.RestartAsync();
        Assert.Equal("gør", _fixture.Text("a.txt"));
    }

    [Fact]
    public async Task A_damaged_index_is_built_again()
    {
        for (var i = 0; i < 100; i++)
        {
            Files.Write($"{i}.txt", "indhold nummer " + i);
        }

        await _fixture.StartAsync();
        await Index.DisposeAsync();
        using (var file = File.OpenWrite(_fixture.Paths.IndexDatabase))
        {
            file.Write(new byte[8000]);
        }

        _fixture.Replace(_fixture.Create());
        await _fixture.StartAsync();

        Assert.Equal(100, Index.Snapshot().Count);
        Assert.Equal(100, Index.SearchContent(["indhold"]).Count);
    }

    /// <summary>The damage shows first when somebody searches.</summary>
    [Fact]
    public async Task Damage_that_shows_later_does_not_stop_the_program()
    {
        for (var i = 0; i < 300; i++)
        {
            Files.Write($"{i}.txt", $"indhold nummer {i} " + string.Join(' ', Enumerable.Range(i * 50, 200)));
        }

        await _fixture.StartAsync();
        await Index.DisposeAsync();
        using (var connection = new SqliteConnection($"Data Source={_fixture.Paths.IndexDatabase};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE words_data SET block = zeroblob(length(block)) WHERE id > 10";
            command.ExecuteNonQuery();
        }

        _fixture.Replace(_fixture.Create());
        await _fixture.StartAsync();
        await _fixture.UntilAsync(() => Index.SearchContent(["indhold"]).Count == 300, "indekset er bygget op igen");

        Assert.Equal(300, Index.Snapshot().Count);
        Assert.Equal(["7.txt"], _fixture.Search("nummer 7"));
    }

    [Fact]
    public async Task One_file_that_hangs_does_not_hold_up_the_rest()
    {
        using var release = new ManualResetEventSlim();
        var attempts = 0;
        _fixture.Options = _fixture.Options with
        {
            TextThreads = 1,
            TextTimeout = TimeSpan.FromMilliseconds(300),
            ReadText = (path, reader, limits, token) =>
            {
                if (Path.GetFileName(path).StartsWith("hænger", StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref attempts);
                    release.Wait(CancellationToken.None); // deaf to being cancelled, like a real endless loop
                }

                return FileText.Read(path, reader, limits, token);
            },
        };
        _fixture.Replace(_fixture.Create());
        Files.Write("hænger 1.txt", "a");
        Files.Write("hænger 2.txt", "b");
        Files.Write("god.txt", "god tekst");

        await _fixture.StartAsync();

        Assert.Equal(ContentState.Failed, _fixture.Entry("hænger 1.txt").Content);
        Assert.Equal(ContentState.Failed, _fixture.Entry("hænger 2.txt").Content);
        Assert.Equal(["god.txt"], _fixture.Search("god"));

        release.Set();
        await Index.RescanAsync(Token);
        await _fixture.IdleAsync();
        Assert.Equal(2, attempts); // not tried again
        Assert.Equal(ContentState.Failed, _fixture.Entry("hænger 1.txt").Content); // the late answer is not used

        Files.Write("hænger 1.txt", "nu er den ændret");
        await _fixture.UntilAsync(() => _fixture.Search("aendret").Length == 1, "læst igen efter en ændring");
    }

    [Fact]
    public async Task A_reader_that_throws_anything_is_survived()
    {
        _fixture.Options = _fixture.Options with
        {
            ReadText = (path, reader, limits, token) => Path.GetFileName(path) switch
            {
                "a.txt" => throw new InvalidCastException(),
                "b.txt" => throw new InsufficientExecutionStackException(),
                "c.txt" => throw new OperationCanceledException(),
                _ => FileText.Read(path, reader, limits, token),
            },
        };
        _fixture.Replace(_fixture.Create());
        foreach (var name in (string[])["a.txt", "b.txt", "c.txt", "d.txt"])
        {
            Files.Write(name, "tekst");
        }

        await _fixture.StartAsync();

        Assert.Equal(["d.txt"], _fixture.Search("tekst"));
        Assert.Equal(3, Index.Snapshot().Count(entry => entry.Content == ContentState.Failed));
    }

    [Fact]
    public async Task The_words_of_a_deleted_file_are_cleared_out_of_the_database_file()
    {
        Files.Write("hemmelig.txt", "Opsigelse qzxhemmeligtord fra Novafikt");
        Files.Write("andet.txt", "Noget helt andet");
        await _fixture.StartAsync();
        Assert.True(InDatabaseFile("qzxhemmeligtord"));

        File.Delete(Files.Combine("hemmelig.txt"));
        await _fixture.UntilAsync(() => !_fixture.Has("hemmelig.txt"), "filen er ude af indekset");

        Assert.False(InDatabaseFile("qzxhemmeligtord"));
        Assert.False(InDatabaseFile("hemmelig.txt"));
        Assert.Equal(["andet.txt"], _fixture.Search("andet"));

        bool InDatabaseFile(string word)
        {
            var found = false;
            foreach (var path in (string[])[_fixture.Paths.IndexDatabase, _fixture.Paths.IndexDatabase + "-wal"])
            {
                if (File.Exists(path))
                {
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    var bytes = new byte[stream.Length];
                    stream.ReadExactly(bytes);
                    found |= bytes.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(word)) >= 0;
                }
            }

            return found;
        }
    }

    [Fact]
    public async Task A_file_is_saved_in_the_database_before_it_is_read()
    {
        // The file being read is blamed for a crash through its row. PDF files are read before everything else, so in a
        // large folder one was opened up to a quarter of a second before its row was saved. A PDF that takes the program
        // down at once was then unknown at the next start, read again, and took the program down at every start.
        for (var i = 0; i < 2050; i++)
        {
            Files.Write($"fil {i}.txt", "tekst");
        }

        Files.WriteBytes(@"sidst\farlig.pdf", TestFiles.Pdf("Der er tekst nok her til, at siden ikke ligner et billede af papir"));
        bool? wasSaved = null;
        _fixture.Options = _fixture.Options with
        {
            ReadText = (path, reader, limits, token) =>
            {
                if (reader != FileReader.Pdf)
                {
                    Thread.Sleep(2); // keeps the others waiting, as real documents do
                    return FileText.Read(path, reader, limits, token);
                }

                using var database = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _fixture.Paths.IndexDatabase, Pooling = false }.ToString());
                database.Open();
                using var command = database.CreateCommand();
                command.CommandText = "SELECT count(*) FROM files WHERE path = $path";
                command.Parameters.AddWithValue("$path", path);
                wasSaved = (long)command.ExecuteScalar()! == 1;
                return FileText.Read(path, reader, limits, token);
            },
        };
        _fixture.Replace(_fixture.Create());

        await _fixture.StartAsync();

        Assert.Equal(ContentState.Indexed, _fixture.Entry(@"sidst\farlig.pdf").Content);
        Assert.True(wasSaved);
    }

    [Fact]
    public async Task A_file_the_program_crashes_on_is_left_alone_after_two_tries()
    {
        Files.Write("farlig.txt", "farlig");
        Files.Write("god.txt", "god");
        await _fixture.StartAsync();
        var id = _fixture.Entry("farlig.txt").Id;
        await Index.DisposeAsync();
        var reads = 0;
        _fixture.Options = _fixture.Options with
        {
            ReadText = (path, reader, limits, token) =>
            {
                Interlocked.Increment(ref reads);
                return FileText.Read(path, reader, limits, token);
            },
        };

        await CrashWhileReadingAsync();
        await _fixture.StartAsync();
        Assert.Equal(1, reads); // it gets one more chance
        Assert.Equal(ContentState.Indexed, _fixture.Entry("farlig.txt").Content);
        await Index.DisposeAsync();

        await CrashWhileReadingAsync();
        await CrashWhileReadingAsync(crashes: 1);
        await _fixture.StartAsync();
        Assert.Equal(1, reads);
        Assert.Equal(ContentState.Failed, _fixture.Entry("farlig.txt").Content);
        Assert.Equal(ContentState.Indexed, _fixture.Entry("god.txt").Content);

        // Leaves the files as they are when the process dies in the middle of reading.
        async Task CrashWhileReadingAsync(int crashes = 0)
        {
            using (var database = IndexDatabase.Open(_fixture.Paths.IndexDatabase))
            {
                var file = database.Load().Single(stored => stored.Id == id);
                database.Write(() => database.SaveFile(file with { State = ContentState.Pending, Crashes = crashes }));
            }

            await File.WriteAllBytesAsync(_fixture.Paths.IndexDatabase + ".igang", BitConverter.GetBytes(id), Token);
            _fixture.Replace(_fixture.Create());
        }
    }

    [Fact]
    public async Task Never_opens_a_file_that_is_only_in_the_cloud()
    {
        var opened = new System.Collections.Concurrent.ConcurrentBag<string>();
        _fixture.Options = _fixture.Options with
        {
            ReadText = (path, reader, limits, token) =>
            {
                opened.Add(Path.GetFileName(path));
                return FileText.Read(path, reader, limits, token);
            },
        };
        _fixture.Replace(_fixture.Create());
        var cloud = Files.Write("sky.txt", "i skyen");
        Files.Write("her.txt", "på computeren");
        File.SetAttributes(cloud, FileAttributes.Offline);
        await _fixture.StartAsync();
        Assert.Equal(["her.txt"], opened);
        Assert.Equal(ContentState.CloudOnly, _fixture.Entry("sky.txt").Content);
        Assert.Null(_fixture.Text("sky.txt"));

        // OneDrive fetches it because the user opened it.
        File.SetAttributes(cloud, FileAttributes.Normal);
        await _fixture.UntilAsync(() => _fixture.Search("skyen").Length == 1, "læst da den var hentet");

        // And lets go of it again.
        File.SetAttributes(cloud, FileAttributes.Offline);
        await _fixture.UntilAsync(() => _fixture.Entry("sky.txt").Content == ContentState.CloudOnly, "kun i skyen igen");
        Assert.Empty(_fixture.Search("skyen"));
    }

    [Fact]
    public async Task A_file_that_goes_to_the_cloud_just_before_it_is_read_is_not_opened()
    {
        _fixture.Options = _fixture.Options with
        {
            ReadText = (path, reader, limits, token) =>
            {
                File.SetAttributes(path, FileAttributes.Offline);
                return FileText.Read(path, reader, limits, token);
            },
        };
        _fixture.Replace(_fixture.Create());
        Files.Write("a.txt", "x");

        await _fixture.StartAsync();

        Assert.Equal(ContentState.CloudOnly, _fixture.Entry("a.txt").Content);
    }

    [Fact]
    public async Task A_locked_file_is_read_later()
    {
        var path = Files.Write("a.txt", "låst");
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await _fixture.StartAsync();
            Assert.Equal(ContentState.Failed, _fixture.Entry("a.txt").Content);
        }

        await Index.RescanAsync(Token);
        await _fixture.IdleAsync();

        Assert.Equal(["a.txt"], _fixture.Search("laast"));
    }

    [Fact]
    public async Task Large_files_are_left_with_their_name()
    {
        using (var file = File.Create(Files.Combine("stor.txt")))
        {
            file.SetLength(FileText.LargestSize(FileReader.Plain) + 1);
        }

        await _fixture.StartAsync();

        Assert.Equal(ContentState.TooLarge, _fixture.Entry("stor.txt").Content);
    }

    [Fact]
    public async Task Tells_about_changes_but_not_once_for_each_file()
    {
        for (var i = 0; i < 400; i++)
        {
            Files.Write($"{i}.txt", "tekst " + i);
        }

        var raised = 0;
        Index.Changed += (_, _) => Interlocked.Increment(ref raised);
        Index.Changed += (_, _) => throw new InvalidOperationException("En dårlig lytter.");
        await _fixture.StartAsync();
        await _fixture.UntilAsync(() => Volatile.Read(ref raised) > 0, "besked om ændringer");

        Assert.InRange(raised, 1, 200);
        var version = Index.Version;
        var snapshot = Index.Snapshot();
        Assert.InRange(version, 1, 200);

        await Index.RescanAsync(Token);
        await _fixture.IdleAsync();
        Assert.Equal(version, Index.Version); // nothing was different
        Assert.Same(snapshot, Index.Snapshot());

        Files.Write("ny.txt", "ny");
        await _fixture.UntilAsync(() => _fixture.Has("ny.txt"), "en ny fil");
        Assert.True(Index.Version > version);
        Assert.Equal(400, snapshot.Count); // the old list is not touched
        Assert.Equal(401, Index.Snapshot().Count);
    }

    [Fact]
    public async Task Can_be_used_from_many_threads_while_it_works()
    {
        for (var i = 0; i < 300; i++)
        {
            Files.Write($"{i}.txt", "fælles ord og nummer " + i);
        }

        using var stop = new CancellationTokenSource();
        var users = Enumerable.Range(0, 6).Select(_ => Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                foreach (var id in Index.SearchContent(["faelles"]).Keys.Take(3))
                {
                    Assert.Contains("fælles", Index.GetText(id) ?? "fælles", StringComparison.Ordinal);
                }

                Index.Find(Files.Combine("7.txt"));
                Assert.True(Index.Progress.ContentDone <= Index.Snapshot().Count + 300);
            }
        }, Token)).ToList();

        await _fixture.StartAsync();
        await Index.RebuildAsync(Token);
        await _fixture.IdleAsync();
        await stop.CancelAsync();
        await Task.WhenAll(users);

        Assert.Equal(300, Index.SearchContent(["faelles"]).Count);
    }

    [Fact]
    public async Task Closing_in_the_middle_is_quick_and_leaves_a_good_index()
    {
        for (var i = 0; i < 300; i++)
        {
            Files.WriteBytes($"{i}.pdf", TestFiles.Pdf("Side et i dokument " + i, "Side to"));
        }

        await Index.StartAsync(Token);
        var waiting = Index.WaitForIdleAsync(Token);
        await _fixture.UntilStartedAsync();
        var clock = Stopwatch.StartNew();
        await Index.DisposeAsync();
        await Index.DisposeAsync();

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(6), $"Tog {clock.Elapsed}");
        await Record.ExceptionAsync(() => waiting); // finished or cancelled, but not left hanging
        Assert.True(waiting.IsCompleted);
        Assert.Empty(Index.SearchContent(["dokument"]));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => Index.StartAsync(Token));
        Assert.False(File.Exists(_fixture.Paths.IndexDatabase + ".igang"));

        _fixture.Replace(_fixture.Create());
        await _fixture.StartAsync();
        Assert.Equal(300, Index.SearchContent(["dokument"]).Count);
    }

    [Fact]
    public async Task Closing_without_starting_is_fine() => await Index.DisposeAsync();

    /// <summary>Taken for a second one, it would go on quietly with no files, and every search would be empty.</summary>
    [Fact]
    public async Task A_data_folder_that_says_no_is_an_error_and_not_a_second_one()
    {
        Directory.CreateDirectory(_fixture.Paths.IndexDatabase + ".laas");
        await using var index = _fixture.Create();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => index.StartAsync(Token));
    }

    [Fact]
    public async Task A_second_one_only_reads()
    {
        Files.Write("a.txt", "tekst");
        await _fixture.StartAsync();
        await using var second = _fixture.Create();

        await second.StartAsync(Token);
        await second.WaitForIdleAsync(Token);
        Assert.Single(second.Snapshot());
        Assert.Single(second.SearchContent(["tekst"]));

        Files.Write("b.txt", "mere tekst");
        await _fixture.UntilAsync(() => _fixture.Search("mere").Length == 1, "den første ser den nye fil");
        await second.RescanAsync(Token);
        Assert.Equal(2, second.Snapshot().Count);
        Assert.Equal(2, second.SearchContent(["tekst"]).Count);
    }

    [Fact]
    public async Task Find_takes_any_way_of_writing_the_path()
    {
        Files.Write(@"Mappe\Fil.txt", "x");
        await _fixture.StartAsync();

        Assert.NotNull(Index.Find(Files.Combine(@"mappe\FIL.TXT")));
        Assert.NotNull(Index.Find(Files.Combine(@"Mappe\")));
        Assert.NotNull(Index.Find(Files.Combine(@"Mappe\..\Mappe\Fil.txt")));
        Assert.Null(Index.Find(""));
        Assert.Null(Index.Find("\0"));
        Assert.Null(Index.Find(Files.Combine("andet")));
    }

    [Fact]
    public async Task Settings_that_cannot_be_read_do_not_stop_it_for_good()
    {
        Files.Write("a.txt", "x");
        var fail = true;
        await using var index = new FileIndexer(_fixture.Paths, () => fail ? throw new IOException() : _fixture.Settings, IndexerFixture.Fast);
        await index.StartAsync(Token);
        await index.WaitForIdleAsync(Token);
        Assert.Empty(index.Snapshot());

        await Assert.ThrowsAsync<IOException>(() => index.RescanAsync(Token));
        fail = false;
        await index.RescanAsync(Token);

        Assert.Single(index.Snapshot());
    }

    [Fact]
    public void Uses_the_settings_the_program_uses() =>
        Assert.NotNull(new FileIndexer(_fixture.Paths, new SettingsStore(_fixture.Paths).Load));
}
