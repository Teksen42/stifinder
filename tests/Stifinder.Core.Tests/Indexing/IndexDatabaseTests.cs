using Microsoft.Data.Sqlite;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;

namespace Stifinder.Core.Tests.Indexing;

public sealed class IndexDatabaseTests : IDisposable
{
    private readonly TempFolder _folder = new();

    private static readonly TimeSpan Long = TimeSpan.FromMinutes(1);

    private string DatabasePath => _folder.Combine("indeks.db");

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Remembers_files()
    {
        var file = new StoredFile(7, @"C:\Mappe\Æble 😀.pdf", false, 1234, new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(7), DateTime.UnixEpoch, ContentState.Pending, Recognition.Wanted, true, 2);
        using (var database = IndexDatabase.Open(DatabasePath))
        {
            database.Write(() =>
            {
                database.SaveFile(file);
                database.SaveFile(file with { Id = 8, Path = @"C:\Mappe", IsFolder = true, State = ContentState.NotApplicable });
                database.SaveFile(file with { Id = 9 });
                database.Remove(9);
                database.LastFullScanUtc = new DateTime(2025, 5, 6, 7, 8, 9, DateTimeKind.Utc);
            });
        }

        using var again = IndexDatabase.Open(DatabasePath);
        var loaded = again.Load();

        Assert.Equal([7, 8], loaded.Select(stored => stored.Id));
        Assert.Equal(file, loaded[0]);
        Assert.Equal(DateTimeKind.Utc, loaded[0].ModifiedUtc.Kind);
        Assert.Equal(new DateTime(2025, 5, 6, 7, 8, 9, DateTimeKind.Utc), again.LastFullScanUtc);
        Assert.False(again.StartedOver);
    }

    [Fact]
    public void Nothing_of_a_removed_text_is_left_in_the_file()
    {
        // SQLite only marks the place as free. The words lay there until something else was written over them, and a
        // copy of the file could still be read: the text of a deleted document, long after it was deleted.
        var secret = StoredText.From(MaskedText.From("Opsigelse qzxhemmeligtord fra Novafikt, og en masse andet " + string.Join(' ', Enumerable.Range(0, 400).Select(i => "ord" + (i * 7919)))))!;
        var file = new StoredFile(1, @"C:\Mappe\qzxhemmeligtnavn.pdf", false, 10, DateTime.UnixEpoch, DateTime.UnixEpoch, ContentState.Indexed, Recognition.None, false, 0);
        using (var database = IndexDatabase.Open(DatabasePath))
        {
            database.Write(() =>
            {
                database.SaveFile(file);
                database.SaveText(1, secret);
                for (var i = 2; i < 40; i++)
                {
                    database.SaveFile(file with { Id = i, Path = $@"C:\Mappe\fil {i}.pdf" });
                    database.SaveText(i, StoredText.From(MaskedText.From("En helt almindelig tekst nummer " + i)));
                }
            });
            Assert.True(Contains(All(), "qzxhemmeligtord"u8)); // the test can see it while it is there
            Assert.False(database.HasLeftoverWords);
            database.Write(() => database.Remove(1));
            Assert.True(database.HasLeftoverWords);
        }

        using (var database = IndexDatabase.Open(DatabasePath))
        {
            Assert.True(database.HasLeftoverWords); // remembered, so it is done after a restart too
            database.ScrubWords();
            Assert.False(database.HasLeftoverWords);
            Assert.Equal([2], Search(database, "nummer 2"));
        }

        var left = All();

        Assert.False(Contains(left, "qzxhemmeligtnavn"u8), "Navnet står der endnu.");
        Assert.False(Contains(left, secret.Packed.AsSpan(0, 32)), "Den pakkede tekst står der endnu.");
        Assert.False(Contains(left, "qzxhemmeligtord"u8), "Ordet står der endnu.");

        byte[] All() => [.. ReadShared(DatabasePath), .. File.Exists(DatabasePath + "-wal") ? ReadShared(DatabasePath + "-wal") : []];

        static bool Contains(ReadOnlySpan<byte> all, ReadOnlySpan<byte> part) => all.IndexOf(part) >= 0;

        static byte[] ReadShared(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return bytes;
        }
    }

    [Theory]
    [InlineData(1000, true)] // a whole drive is taken away again: 1.3 GB lay there for nothing
    [InlineData(100, false)] // a few files: the room is used again soon
    public void Gives_the_disk_its_room_back_when_most_is_removed(int removed, bool expected)
    {
        const int Files = 1010;
        var random = new Random(1);
        using var database = IndexDatabase.Open(DatabasePath);
        database.Write(() =>
        {
            for (var i = 1; i <= Files; i++)
            {
                database.SaveFile(new StoredFile(i, $@"C:\Mappe\{i}.txt", false, 1, DateTime.UnixEpoch, DateTime.UnixEpoch, ContentState.Indexed, Recognition.None, false, 0));
                database.SaveText(i, StoredText.From(MaskedText.From($"nummer{i} " + string.Concat(Enumerable.Range(0, 5000).Select(_ => (char)random.Next('a', 'z'))))));
            }
        });
        database.ScrubWords();
        var before = new FileInfo(DatabasePath).Length;

        database.Write(() =>
        {
            for (var i = 1; i <= removed; i++)
            {
                database.Remove(i);
            }
        });
        database.ScrubWords();

        var after = new FileInfo(DatabasePath).Length;
        Assert.Equal(expected, after < before / 4);
        Assert.Equal([Files], Search(database, "nummer" + Files));
        Assert.Equal(Files - removed, database.Load().Count);
        database.Write(() => database.Remove(Files)); // still open for writing
        Assert.Equal(Files - removed - 1, database.Load().Count);
    }

    [Theory]
    [InlineData("vandmaalerne", "vandmaaleren")] // two letters changed places
    [InlineData("vndmaaleren", "vandmaaleren")] // the second one is left out
    [InlineData("avndmaaleren", "vandmaaleren")] // the first two have changed places
    [InlineData("novafitk", "novafikt")]
    [InlineData("vandmaaleren", "")] // spelled right
    [InlineData("vand", "")] // too short to tell
    [InlineData("zandmaaleren", "")]
    [InlineData("ab123457", "")] // a number is not misspelled
    public void Finds_words_like_a_misspelled_one(string word, string expected)
    {
        using var database = With("Aflæsning af vandmåleren hos Novafikt", "Kode AB123456 og en vane", "Vanddamp");

        Assert.Equal(expected, string.Join(' ', database.SimilarWords(word, word.Length < 8 ? 1 : 2, Long)));
    }

    [Fact]
    public void Similar_words_are_only_from_texts_that_are_still_there()
    {
        using var database = With("Aflæsning af vandmåleren", "Varmemåleren");
        database.Write(() => database.Remove(1));
        Assert.Empty(database.SimilarWords("vandmaalerne", 2, Long));

        database.Write(() => database.SaveText(2, StoredText.From(MaskedText.From("Vandmåleren"))));
        Assert.Equal(["vandmaaleren"], database.SimilarWords("vandmaalerne", 2, Long));
        Assert.Empty(database.SimilarWords("varmemaalerne", 2, Long));
        database.ScrubWords();
        Assert.Empty(database.SimilarWords("varmemaalerne", 2, Long));
    }

    [Fact]
    public void Knows_whether_a_word_is_there_as_a_whole()
    {
        using var database = With("Gemnit referat af mødet", "Vandmåleren");

        Assert.True(database.HasWord("gemnit"));
        Assert.True(database.HasWord("vandmaaleren"));
        Assert.False(database.HasWord("gemni")); // only the beginning of one
        database.Write(() => database.Remove(1));
        Assert.False(database.HasWord("gemnit"));
    }

    [Fact]
    public void Looking_for_similar_words_stops_when_the_time_is_up()
    {
        using var database = With(string.Join(' ', Enumerable.Range(0, 20_000).Select(i => "vandm" + (char)('a' + (i % 25)) + (char)('a' + (i / 25 % 25)) + (char)('a' + (i / 625 % 25)) + (char)('a' + (i / 15625)))));

        Assert.Empty(database.SimilarWords("vandmaalerne", 2, TimeSpan.Zero));
        Assert.Empty(database.SimilarWords("vandmaalerne", 2, Long));
    }

    [Fact]
    public void Finds_words_phrases_and_beginnings()
    {
        using var database = With("Ansættelseskontrakt med Novafikt om løn", "Kontrakten er på plads", "Noget helt andet om lønnen");

        Assert.Equal([1], Search(database, "ansaettelseskontrakt"));
        Assert.Equal([1], Search(database, "nova")); // four letters also match the beginning
        Assert.Empty(Search(database, "nov")); // three do not
        Assert.Equal([1, 3], Search(database, "loen"));
        Assert.Equal([3], Search(database, "loennen"));
        Assert.Equal([1, 3], Search(database, "om loen"));
        Assert.Equal([1], Search(database, "med novafikt"));
        Assert.Empty(Search(database, "loen om"));
        Assert.Equal([2], Search(database, "er paa plads"));
        Assert.Equal([2], Search(database, "kontrakten er paa pla", "kontrakten er paa plad"));
        Assert.Equal([1, 2], Search(database, "novafikt", "plads")); // any of the terms
    }

    [Fact]
    public void Scores_from_nought_to_one_with_the_best_as_one()
    {
        using var database = With("ferie ferie ferie", "ferie og meget meget andet som ikke handler om det " + string.Join(' ', Enumerable.Range(0, 200)), "intet", "slet intet", "stadig intet");

        var scores = database.Search(["ferie"], 10);

        Assert.Equal(1.0, scores[1]);
        Assert.InRange(scores[2], 0.0001, 0.999);
        Assert.Equal(2, scores.Count);
        Assert.Single(database.Search(["ferie"], 1));
        Assert.True(database.Search(["ferie"], 1).ContainsKey(1));
    }

    /// <summary>The words come straight from the search box.</summary>
    [Theory]
    [InlineData("\"")]
    [InlineData("\"\"")]
    [InlineData("a\" OR \"b")]
    [InlineData("*")]
    [InlineData("^kontrakt")]
    [InlineData("body : kontrakt")]
    [InlineData("NEAR(kontrakt plads, 5)")]
    [InlineData("NOT")]
    [InlineData("AND OR NOT")]
    [InlineData("(")]
    [InlineData("{a b} : c")]
    [InlineData("'; DROP TABLE files; --")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\0")]
    [InlineData("kontrakt\0plads")]
    [InlineData("\uD83D")]
    [InlineData("😀")]
    [InlineData("-")]
    [InlineData("+a")]
    public void Any_text_can_be_searched_for(string term)
    {
        using var database = With("Kontrakten er på plads");

        database.Search([term], 10);
        database.Search([term, "kontrakten"], 10);

        Assert.Equal([1], Search(database, "plads"));
    }

    [Fact]
    public void Very_many_and_very_long_terms_are_fine()
    {
        using var database = With("Kontrakten er på plads");

        Assert.Equal([1], Search(database, [.. Enumerable.Range(0, 5000).Select(i => "ord" + i).Prepend("plads")]));
        Assert.Empty(Search(database, new string('x', 200_000)));
        Assert.Empty(Search(database, string.Concat(Enumerable.Repeat("x ", 50_000))));
        Assert.Empty(database.Search([], 10));
    }

    [Fact]
    public void Changed_and_removed_text_disappears_from_the_search()
    {
        using var database = With("gammel tekst", "bliver");

        Save(database, 1, "splinterny");
        Assert.Empty(Search(database, "gammel"));
        Assert.Equal([1], Search(database, "splinterny"));
        Assert.Equal("splinterny", database.GetText(1));

        database.Write(() => database.SaveText(1, null));
        Assert.Empty(Search(database, "splinterny"));
        Assert.Null(database.GetText(1));

        database.Write(() => database.Remove(2));
        Assert.Empty(Search(database, "bliver"));
        Assert.Null(database.GetText(2));
    }

    [Fact]
    public void Gives_the_text_back_as_it_was()
    {
        var text = "Blåbærgrød 😀\nlinje to " + string.Join(' ', Enumerable.Range(0, 20_000));
        using var database = With(text, "");

        Assert.Equal(text, database.GetText(1));
        Assert.Null(database.GetText(2));
        Assert.Null(database.GetText(99));
    }

    [Fact]
    public void Nothing_from_a_failed_batch_is_kept()
    {
        using var database = With("før");

        Assert.Throws<InvalidOperationException>(() => database.Write(() =>
        {
            database.SaveText(1, StoredText.From(MaskedText.From("efter")));
            throw new InvalidOperationException();
        }));

        Assert.Equal([1], Search(database, "foer"));
        Save(database, 1, "bagefter");
        Assert.Equal([1], Search(database, "bagefter"));
    }

    [Fact]
    public async Task Can_be_searched_while_it_is_written()
    {
        using var database = With("kontrakt");
        using var stop = new CancellationTokenSource();
        using var reading = new CountdownEvent(4);
        var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            var first = true;
            while (!stop.IsCancellationRequested)
            {
                Assert.Contains(1, database.Search(["kontrakt"], 5000).Keys);
                Assert.Equal("kontrakt", database.GetText(1));
                if (first)
                {
                    first = false;
                    reading.Signal();
                }
            }
        }, TestContext.Current.CancellationToken)).ToList();

        // Nothing is written before all four are reading, or a busy computer writes it all first and the test shows nothing.
        Assert.True(reading.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        for (var i = 2; i < 300; i++)
        {
            Save(database, i, "kontrakt nummer " + i);
        }

        await stop.CancelAsync();
        await Task.WhenAll(readers);
    }

    [Theory]
    [InlineData(0)] // the header
    [InlineData(5000)] // a page in the middle
    public void A_damaged_database_is_thrown_away_and_made_again(int damageAt)
    {
        using (var database = With([.. Enumerable.Range(0, 200).Select(i => "tekst nummer " + i)]))
        {
        }

        SqliteConnection.ClearAllPools();
        using (var file = File.OpenWrite(DatabasePath))
        {
            file.Position = damageAt;
            file.Write(new byte[Math.Min(20_000, (int)file.Length - damageAt)]);
        }

        using var again = IndexDatabase.Open(DatabasePath);

        Assert.True(again.StartedOver);
        Assert.Empty(again.Load());
        Save(again, 1, "ny");
        Assert.Equal([1], Search(again, "ny"));

        // Nothing is left behind, for it has the text of the user's files.
        Assert.Equal([DatabasePath], Directory.GetFiles(Path.GetDirectoryName(DatabasePath)!, "indeks.db*").Where(file => file[DatabasePath.Length..] is not ("-wal" or "-shm")));
    }

    [Fact]
    public void A_file_that_is_no_database_is_replaced()
    {
        _folder.Write("indeks.db", string.Concat(Enumerable.Repeat("det her er ikke en database ", 1000)));

        using var database = IndexDatabase.Open(DatabasePath);

        Assert.True(database.StartedOver);
        Assert.Empty(database.Load());
    }

    [Fact]
    public void Another_version_starts_over()
    {
        using (With("gammel"))
        {
        }

        using (var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version = 9999";
            command.ExecuteNonQuery();
        }

        using var database = IndexDatabase.Open(DatabasePath);

        Assert.True(database.StartedOver);
        Assert.Empty(database.Load());
    }

    [Fact]
    public void Closing_lets_go_of_the_file()
    {
        var database = With("tekst");
        database.Search(["tekst"], 10);
        database.Dispose();
        database.Dispose();

        Assert.Empty(database.Search(["tekst"], 10)); // the window may ask once more on its way out
        Assert.Null(database.GetText(1));
        File.Delete(DatabasePath);
        Assert.False(File.Exists(DatabasePath + "-wal"));
    }

    private IndexDatabase With(params string[] texts)
    {
        var database = IndexDatabase.Open(DatabasePath);
        for (var i = 0; i < texts.Length; i++)
        {
            Save(database, i + 1, texts[i]);
        }

        return database;
    }

    private static void Save(IndexDatabase database, long id, string text) => database.Write(() =>
    {
        database.SaveFile(new StoredFile(id, $@"C:\{id}.txt", false, 1, DateTime.UnixEpoch, DateTime.UnixEpoch, ContentState.Indexed, Recognition.None, false, 0));
        database.SaveText(id, StoredText.From(MaskedText.From(text)));
    });

    private static long[] Search(IndexDatabase database, params string[] terms) => [.. database.Search(terms, 1000).Keys.Order()];
}
