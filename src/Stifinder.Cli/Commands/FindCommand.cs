using Stifinder.Core.Model;
using Stifinder.Core.Search;

namespace Stifinder.Cli.Commands;

internal static class FindCommand
{
    public static CommandSpec Spec { get; } = new(
        "find",
        "\"<spørgsmål>\"",
        "Finder filer ud fra et spørgsmål på almindeligt dansk.",
        """
        Søger i det indeks, der er gemt. Lav eller opdater det med: stifinder-cli indeks
        Med --ai får Claude spørgsmålet og navne på filer. Uden --ai sker det hele på computeren.

        Eksempel:
          stifinder-cli find "min kontrakt fra novafikt"
          stifinder-cli find "regneark om budget fra sidste år" --antal 5 --uddrag
        """,
        [
            new("--ai", null, "Lad Claude hjælpe med at forstå spørgsmålet og vælge filen."),
            new("--antal", "tal", "Hvor mange filer der højst vises (10)."),
            new("--uddrag", null, "Vis også det stykke tekst i filen, der passer."),
        ],
        MinValues: 1,
        MaxValues: int.MaxValue,
        RunAsync);

    private static async Task<int> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var question = string.Join(' ', context.Arguments.Values);
        var limit = context.Arguments.Number("--antal", 10, 1, 1000);
        var useAi = context.Arguments.Has("--ai");
        var services = context.OpenServices();
        var settings = services.Settings.Load();

        // Getting ready to read the question takes a moment, so it happens while the index is loaded.
        var ready = Task.Run(QueryParser.Prepare, cancellationToken);
        await using var index = services.CreateIndex(() => settings);
        await index.StartAsync(cancellationToken);
        await ready;
        if (index.Snapshot().Count == 0)
        {
            throw new CliException("Der er ikke noget indeks endnu. Lav det med: stifinder-cli indeks");
        }

        var search = services.CreateSearch(index, useAi ? services.CreateAssistant(() => settings) : new NoAssistant(), () => settings, context.Environment.Clock);
        var answer = useAi
            ? await search.AskAsync(question, cancellationToken)
            : new SmartAnswer(search.SearchLocal(question, limit, cancellationToken), false, null, null, null);
        var hits = answer.Result.Hits.Take(limit).ToList();

        if (answer.Notice is not null)
        {
            context.Io.Error.WriteLine(answer.Notice);
        }
        else if (useAi && !answer.UsedAi)
        {
            context.Io.Error.WriteLine("Claude blev ikke brugt. Enten er Claude slået fra i indstillingerne, eller også mangler der en nøgle.");
        }

        if (context.Json)
        {
            WriteJson(context, question, answer, hits);
        }
        else
        {
            WriteText(context, answer, hits);
        }

        return hits.Count > 0 ? ExitCode.Ok : ExitCode.Failed;
    }

    /// <summary>Claude has read more than the words, so its choice is not called a bad fit.</summary>
    private static bool NothingFits(SmartAnswer answer) => answer.Result.NothingFits && answer.BestFileId is null;

    private static void WriteText(CommandContext context, SmartAnswer answer, List<SearchHit> hits)
    {
        var to = context.Io.Out;
        if (hits.Count == 0)
        {
            to.WriteLine("Fandt ikke noget.");
            return;
        }

        if (answer.Explanation is not null)
        {
            to.WriteLine($"Claude: {Danish.OneLine(answer.Explanation)}");
            to.WriteLine();
        }

        if (NothingFits(answer))
        {
            to.WriteLine("Jeg fandt ikke noget, der passer godt. Det her ligner mest:");
            to.WriteLine();
        }

        var width = hits.Count.ToString(Danish.Culture).Length;
        var indent = new string(' ', width + 2);
        for (var i = 0; i < hits.Count; i++)
        {
            var (entry, reason, snippet) = (hits[i].Entry, hits[i].Reason, hits[i].Snippet);
            var number = (i + 1).ToString(Danish.Culture).PadLeft(width);
            to.WriteLine($"{number}. {entry.Name}{(entry.Id == answer.BestFileId ? "  (Claudes bud)" : "")}");
            to.WriteLine($"{indent}{entry.Directory}  {Danish.Date(entry.ModifiedUtc)}");
            to.WriteLine($"{indent}{Danish.OneLine(reason)}");
            if (context.Arguments.Has("--uddrag") && snippet is not null)
            {
                to.WriteLine($"{indent}\"{Danish.OneLine(snippet)}\"");
            }
        }

        if (answer.Result.TotalMatches > hits.Count)
        {
            to.WriteLine();
            to.WriteLine($"Viser {Danish.Count(hits.Count)} af {Danish.Count(answer.Result.TotalMatches)}.");
        }
    }

    private static void WriteJson(CommandContext context, string question, SmartAnswer answer, List<SearchHit> hits)
    {
        var withText = context.Arguments.Has("--uddrag");
        context.WriteJson(new
        {
            Question = question,
            answer.UsedAi,
            answer.Explanation,
            answer.Notice,
            answer.Result.TotalMatches,
            NothingFits = NothingFits(answer),
            Milliseconds = answer.Result.Elapsed.TotalMilliseconds,
            Hits = hits.Select((hit, i) => new
            {
                Number = i + 1,
                hit.Entry.Name,
                hit.Entry.Path,
                Folder = hit.Entry.Directory,
                hit.Entry.Kind,
                hit.Entry.ModifiedUtc,
                hit.Score,
                hit.Fit,
                hit.Reason,
                Best = hit.Entry.Id == answer.BestFileId,
                Snippet = withText ? hit.Snippet : null,
            }),
        });
    }
}
