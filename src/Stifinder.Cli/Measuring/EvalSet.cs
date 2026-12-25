using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Stifinder.Core.Model;

namespace Stifinder.Cli.Measuring;

/// <param name="Kind">Null when the set does not say, and then the name decides. Only this tells a folder from a file.</param>
internal sealed record EvalFile(string Id, string Person, string Path, FileKind? Kind, long Size, string? Modified, string? Created, string? Text);

/// <summary>A question with the files that answer it. A question with no files at all has no answer, and should get none.</summary>
internal sealed record EvalQuestion(
    string Id,
    string Person,
    string Question,
    IReadOnlyList<string> Expected,
    IReadOnlyList<string> Acceptable,
    string Category,
    string Difficulty,
    string? Why,
    string Split)
{
    [JsonIgnore]
    public bool HasAnswer => Expected.Count + Acceptable.Count > 0;
}

/// <summary>Files and questions from people who do not exist. Each person's files are a world of their own.</summary>
internal sealed record EvalSet(IReadOnlyList<EvalFile> Files, IReadOnlyList<EvalQuestion> Questions)
{
    public const string OpenSplit = "offentlig";
    public const string LockedSplit = "laast";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new TextOrNumber(), new JsonStringEnumConverter(allowIntegerValues: false) } };

    public static async Task<EvalSet> LoadAsync(string filesPath, string questionsPath, CancellationToken cancellationToken)
    {
        var files = await ReadAsync<EvalFile>(filesPath, cancellationToken);
        var questions = (await ReadAsync<EvalQuestion>(questionsPath, cancellationToken))
            .Select(question => question with
            {
                Expected = question.Expected ?? [],
                Acceptable = question.Acceptable ?? [],
                Category = question.Category ?? "uden kategori",
                Difficulty = question.Difficulty ?? "uden sværhedsgrad",
                Split = question.Split ?? OpenSplit,
            })
            .ToList();
        var set = new EvalSet(files, questions);
        set.Check();
        return set;
    }

    /// <summary>A mistake in the set would look like a mistake in the search, so it stops the measuring instead.</summary>
    private void Check()
    {
        var problems = new List<string>();
        var known = new HashSet<(string Person, string Id)>();
        foreach (var file in Files)
        {
            if (string.IsNullOrWhiteSpace(file.Id) || string.IsNullOrWhiteSpace(file.Person) || string.IsNullOrWhiteSpace(file.Path))
            {
                problems.Add($"En fil mangler id, person eller path (id \"{file.Id}\").");
            }
            else if (!known.Add((file.Person, file.Id)))
            {
                problems.Add($"Filen {file.Id} er der to gange.");
            }
        }

        var people = Files.Select(file => file.Person).ToHashSet();
        var ids = new HashSet<string>();
        foreach (var question in Questions)
        {
            if (string.IsNullOrWhiteSpace(question.Id) || string.IsNullOrWhiteSpace(question.Person) || string.IsNullOrWhiteSpace(question.Question))
            {
                problems.Add($"Et spørgsmål mangler id, person eller question (id \"{question.Id}\").");
                continue;
            }

            if (!ids.Add(question.Id))
            {
                problems.Add($"Spørgsmålet {question.Id} er der to gange.");
            }

            if (!people.Contains(question.Person))
            {
                problems.Add($"Spørgsmålet {question.Id} hører til {question.Person}, som ikke har nogen filer.");
            }

            if (question.Split is not (OpenSplit or LockedSplit))
            {
                problems.Add($"Spørgsmålet {question.Id} har split \"{question.Split}\". Det skal være {OpenSplit} eller {LockedSplit}.");
            }

            problems.AddRange(question.Expected.Concat(question.Acceptable)
                .Where(id => !known.Contains((question.Person, id)))
                .Select(id => $"Spørgsmålet {question.Id} peger på filen {id}, som {question.Person} ikke har."));
            problems.AddRange(question.Expected.Intersect(question.Acceptable)
                .Select(id => $"Spørgsmålet {question.Id} har filen {id} som både rigtig og næstbedst."));
        }

        if (problems.Count > 0)
        {
            const int Shown = 10;
            var more = problems.Count > Shown ? $"{Environment.NewLine}... og {problems.Count - Shown} mere." : "";
            throw new CliException($"Der er fejl i spørgsmålssættet:{Environment.NewLine}{string.Join(Environment.NewLine, problems.Take(Shown))}{more}");
        }
    }

    private static async Task<IReadOnlyList<T>> ReadAsync<T>(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            throw new CliException($"Filen findes ikke: {path}");
        }

        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<List<T>>(stream, Json, cancellationToken) ?? [];
        }
        catch (JsonException e)
        {
            throw new CliException($"{Path.GetFileName(path)} kan ikke læses som en liste i JSON, eller et felt har en forkert værdi (linje {(e.LineNumber ?? 0) + 1}, {e.Path}).");
        }
    }

    /// <summary>An id or a difficulty may be written as 7 or as "7".</summary>
    private sealed class TextOrNumber : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => reader.GetDecimal().ToString(CultureInfo.InvariantCulture),
            _ => throw new JsonException(),
        };

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
    }
}
