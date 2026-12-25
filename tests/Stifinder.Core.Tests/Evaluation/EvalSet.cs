using System.Text.Json;
using System.Text.Json.Serialization;
using Stifinder.Core.Model;
using Stifinder.Core.Search;
using Stifinder.Core.Settings;

namespace Stifinder.Core.Tests.Evaluation;

/// <param name="Part">
/// "udvikling" for the questions the first version was tuned on, "test" for the ones that were kept apart from it. Both
/// have been tuned on since, so neither says how good the search is on questions nobody has seen.
/// </param>
/// <param name="Answers">Full paths. Any of them is a right answer.</param>
public sealed record EvalQuestion(string Id, string Part, string Category, string Question, IReadOnlyList<string> Answers);

/// <summary>Made-up files, and questions with known answers. Read from the evals folder in the repository.</summary>
public sealed class EvalSet
{
    public const string Development = "udvikling";
    public const string Test = "test";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private readonly Dictionary<long, string> _texts = [];

    private EvalSet(TreeFile tree, QuestionFile questions)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(tree.Tidszone);
        Time = new StandingClock(new DateTimeOffset(tree.Nu, zone.GetUtcOffset(tree.Nu)), zone);
        var files = new List<FileEntry>();
        foreach (var file in tree.Filer)
        {
            var directory = Path.Combine(tree.Rod, file.Mappe);
            var extension = file.ErMappe ? "" : Path.GetExtension(file.Navn).TrimStart('.').ToLowerInvariant();
            var modified = TimeZoneInfo.ConvertTimeToUtc(file.Aendret, zone);
            files.Add(new FileEntry(
                files.Count + 1,
                Path.Combine(directory, file.Navn),
                file.Navn,
                directory,
                extension,
                file.ErMappe ? FileKind.Folder : FileKinds.FromExtension(extension),
                file.Stoerrelse,
                modified,
                modified,
                file.Tekst is null ? ContentState.NotApplicable : ContentState.Indexed));
            if (file.Tekst is not null)
            {
                _texts[files.Count] = file.Tekst;
            }
        }

        Files = files;
        Questions =
        [
            .. questions.Spoergsmaal.Select(question => new EvalQuestion(
                question.Id, question.Del, question.Kategori, question.Spoergsmaal, [.. question.Svar.Select(answer => Path.Combine(tree.Rod, answer))])),
        ];
        Unanswerable = questions.UdenSvar ?? [];
    }

    public IReadOnlyList<FileEntry> Files { get; }

    public IReadOnlyList<EvalQuestion> Questions { get; }

    /// <summary>Questions that none of the files answers, to see whether the search says so.</summary>
    public IReadOnlyList<string> Unanswerable { get; }

    /// <summary>A clock that stands still at the moment the questions are asked.</summary>
    public TimeProvider Time { get; }

    /// <param name="folder">The folder with filer.json and spoergsmaal.json.</param>
    public static EvalSet Load(string folder) => new(
        Read<TreeFile>(Path.Combine(folder, "filer.json")),
        Read<QuestionFile>(Path.Combine(folder, "spoergsmaal.json")));

    public IReadOnlyList<EvalQuestion> Part(string part) => [.. Questions.Where(question => question.Part == part)];

    public InMemoryFileIndex CreateIndex() => new(Files, _texts);

    /// <summary>The app's own search on the made-up files. Without an assistant only the local search is measured.</summary>
    public SmartSearch CreateSearch(IFileIndex index, IAssistant assistant, Func<AppSettings> settings) =>
        new(new SearchEngine(index, Time), new QueryParser(Time.LocalTimeZone), index, assistant, settings, Time);

    private static T Read<T>(string path)
    {
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<T>(stream, Json) ?? throw new InvalidDataException(path + " is empty.");
    }

    private sealed record TreeFile(DateTime Nu, string Tidszone, string Rod, List<TreeEntry> Filer);

    private sealed record TreeEntry(string Mappe, string Navn, bool ErMappe, DateTime Aendret, long Stoerrelse, string? Tekst);

    private sealed record QuestionFile([property: JsonPropertyName("spoergsmaal")] List<QuestionEntry> Spoergsmaal, List<string>? UdenSvar);

    private sealed record QuestionEntry(string Id, string Del, string Kategori, string Spoergsmaal, List<string> Svar);

    private sealed class StandingClock(DateTimeOffset now, TimeZoneInfo zone) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => zone;

        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
    }
}
