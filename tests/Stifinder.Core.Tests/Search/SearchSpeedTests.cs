using System.Diagnostics;
using Stifinder.Core.Model;
using Stifinder.Core.Search;
using Stifinder.Core.Tests.Evaluation;

namespace Stifinder.Core.Tests.Search;

/// <summary>
/// Speed on 50,000 made-up files. The numbers are printed; the limits are wide, because the tests also run
/// unoptimized and on busy machines. Measure for real with: dotnet test -c Release.
/// </summary>
public class SearchSpeedTests
{
    private const int FileCount = 50_000;

    private static readonly string[] Questions =
    [
        "find min kontrakt fra novafikt",
        "find medarbejderhåndbogen",
        "kontarkt novafikt",
        "nyeste lønseddel",
        "eksamen 2025",
        "pdf fra i går",
        "største filer i downloads",
        "java-filer om medlemmer",
        "k",
        "rapport",
        "noget med ferien i norge sidste år",
        "\"kontrakt rapport\"",
    ];

    [Fact]
    public void Search_keeps_up_with_typing()
    {
        var output = TestContext.Current.TestOutputHelper!;
        var files = Build();
        var index = new Timed(files);
        var time = new FixedTime(FakeFiles.Now);
        var parser = new QueryParser(QueryParserTests.Copenhagen);
        var engine = new SearchEngine(index, time);

        var started = Stopwatch.GetTimestamp();
        engine.Search(parser.Parse("kontrakt", FakeFiles.Now.DateTime), 200, TestContext.Current.CancellationToken);
        output.WriteLine($"First search, with all names to work through: {Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms");

        var all = new List<double>();
        foreach (var question in Questions)
        {
            var times = new List<double>();
            index.Spent = TimeSpan.Zero;
            var hits = 0;
            for (var i = 0; i < 9; i++)
            {
                started = Stopwatch.GetTimestamp();
                hits = engine.Search(parser.Parse(question, FakeFiles.Now.DateTime), 200, TestContext.Current.CancellationToken).TotalMatches;
                times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }

            times.Sort();
            all.Add(times[4]);
            output.WriteLine($"{times[4],7:0.0} ms (worst {times[^1]:0.0}, index {index.Spent.TotalMilliseconds / 9:0.0})  {hits,6} hits  {question}");
        }

        files.Replace([.. files.Snapshot().Skip(1)]);
        started = Stopwatch.GetTimestamp();
        engine.Search(parser.Parse("kontrakt", FakeFiles.Now.DateTime), 200, TestContext.Current.CancellationToken);
        output.WriteLine($"First search after a file is gone: {Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms");

        files.Replace([.. files.Snapshot().Select(file => file with { Content = ContentState.Pending })]);
        started = Stopwatch.GetTimestamp();
        engine.Search(parser.Parse("kontrakt", FakeFiles.Now.DateTime), 200, TestContext.Current.CancellationToken);
        output.WriteLine($"First search after a text is read: {Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms");

        all.Sort();
        Assert.True(all[all.Count / 2] < 200, $"The middle question took {all[all.Count / 2]:0} ms.");
    }

    private static InMemoryFileIndex Build()
    {
        string[] words = ["kontrakt", "rapport", "novafikt", "faktura", "budget", "noter", "eksamen", "lønseddel", "billede", "projekt", "møde", "referat", "plan", "kunde", "analyse", "skitse", "design", "ferie", "norge", "opgave"];
        string[] extensions = ["pdf", "docx", "xlsx", "png", "jpg", "java", "cs", "txt", "zip", "pptx"];
        var random = new Random(7);
        var entries = new List<FileEntry>(FileCount);
        var texts = new Dictionary<long, string>();
        var folders = Enumerable.Range(0, 4000).Select(i => $@"C:\Users\test\{(i % 9 == 0 ? "Downloads" : "Dokumenter")}\{Word()} {i % 60}\{Word()}{i}").ToArray();
        for (var i = 0; i < FileCount; i++)
        {
            var extension = extensions[random.Next(extensions.Length)];
            // Most names have one ordinary word and one that few others have, as on a real computer.
            var name = $"{(random.Next(4) == 0 ? words[random.Next(words.Length)] : Word())} {Word()}{(i % 3 == 0 ? "_" + (2019 + (i % 8)) : "")}{(i % 50 == 0 ? " (1)" : "")}.{extension}";
            var folder = folders[random.Next(folders.Length)];
            var modified = FakeFiles.Now.UtcDateTime.AddMinutes(-random.Next(60 * 24 * 1500));
            entries.Add(new FileEntry(i + 1, Path.Combine(folder, i + " " + name), i + " " + name, folder, extension, FileKinds.FromExtension(extension), random.Next(10_000_000), modified, modified, ContentState.Indexed));
            if (i % 5 == 0)
            {
                texts[i + 1] = string.Join(' ', Enumerable.Range(0, 60).Select(_ => random.Next(6) == 0 ? words[random.Next(words.Length)] : Word()));
            }
        }

        return new InMemoryFileIndex(entries, texts);

        // Made-up words that look like words, about 20,000 different.
        string Word() => string.Concat(Enumerable.Range(0, 2 + random.Next(2)).Select(_ => "bdfgklmnprstv"[random.Next(13)].ToString() + "aeiouyæøå"[random.Next(9)] + "lnrst"[random.Next(5)]));
    }

    /// <summary>Counts the time spent in the index, which is SQLite in the app and not what is measured here.</summary>
    private sealed class Timed(InMemoryFileIndex inner) : IFileIndex
    {
        public TimeSpan Spent { get; set; }

        public int Version => inner.Version;

        public IndexProgress Progress => inner.Progress;

        public event EventHandler? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public IReadOnlyList<FileEntry> Snapshot() => inner.Snapshot();

        public FileEntry? Find(string path) => inner.Find(path);

        public string? GetText(long fileId) => inner.GetText(fileId);

        public IReadOnlyDictionary<long, double> SearchContent(IReadOnlyCollection<string> normalizedTerms, int limit = 2000)
        {
            var started = Stopwatch.GetTimestamp();
            var found = inner.SearchContent(normalizedTerms, limit);
            Spent += Stopwatch.GetElapsedTime(started);
            return found;
        }
    }
}
