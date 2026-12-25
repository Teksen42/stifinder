using System.Text;
using Stifinder.Cli.Measuring;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.Cli.Commands;

internal static class MeasureCommand
{
    public static CommandSpec Spec { get; } = new(
        "maal",
        "--filer <filer.json> --spoergsmaal <spoergsmaal.json>",
        "Måler, hvor tit søgningen finder den rigtige fil.",
        """
        Stiller spørgsmål med kendte svar til filer, der er fundet på til formålet. Brugerens egne filer og indeks bliver
        ikke rørt. Hver person i sættet har sine egne filer, og "i dag" er den 25-12-2026 kl. 12.

        De låste spørgsmål er til den sidste prøve, når der ikke skal ændres mere. De bliver kun stillet med --laast,
        og så er det kun dem. Rapporten viser dem ikke, kun deres id og hvordan det gik.

        Med --ai koster hvert spørgsmål penge hos Claude.

        Eksempel:
          stifinder-cli maal --filer evals\blind\filer.json --spoergsmaal evals\blind\spoergsmaal.json --ud rapport.md
        """,
        [
            new("--filer", "filer.json", "Filerne i sættet."),
            new("--spoergsmaal", "spoergsmaal.json", "Spørgsmålene i sættet."),
            new("--ai", null, "Mål søgningen med Claude."),
            new("--laast", null, "Stil de låste spørgsmål i stedet for de offentlige."),
            new("--ud", "rapport.md", "Gem rapporten i en fil. En fil, der er der i forvejen, bliver ikke overskrevet."),
        ],
        MinValues: 0,
        MaxValues: 0,
        RunAsync);

    private static async Task<int> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var filesPath = context.Arguments.Required("--filer");
        var questionsPath = context.Arguments.Required("--spoergsmaal");
        var split = context.Arguments.Has("--laast") ? EvalSet.LockedSplit : EvalSet.OpenSplit;
        var useAi = context.Arguments.Has("--ai");
        var savePath = context.Arguments.One("--ud") is { } given ? Path.GetFullPath(given) : null;
        if (savePath is not null && !Directory.Exists(Path.GetDirectoryName(savePath)))
        {
            // Said now and not after a run that may have cost money.
            throw new CliException($"Mappen findes ikke: {Path.GetDirectoryName(savePath)}");
        }

        var set = await EvalSet.LoadAsync(filesPath, questionsPath, cancellationToken);
        var questions = set.Questions.Where(question => question.Split == split).ToList();
        if (questions.Count == 0)
        {
            throw new CliException($"Der er ingen spørgsmål med split \"{split}\".");
        }

        var services = context.OpenServices();
        var settings = services.Settings.Load() with { AiEnabled = useAi };
        IAssistant claude = useAi ? services.CreateAssistant(() => settings) : new NoAssistant();
        if (useAi && !claude.IsReady)
        {
            throw new CliException("Claude kan ikke bruges, for der mangler en nøgle. Sæt den ind i Stifinders indstillinger.");
        }

        var counted = new CountingAssistant(claude);
        var clock = new MeasureClock();
        MeasureRun run;
        using (var progress = new ProgressLine(context.Io))
        {
            run = await Measurement.RunAsync(
                set.Files,
                questions,
                world => services.CreateSearch(world, counted, () => settings, clock),
                useAi,
                done => progress.Show($"{Danish.Count(done)} af {Danish.Count(questions.Count)} spørgsmål"),
                cancellationToken);
        }

        var report = MeasureReport.Of(run, set, split, useAi ? AiReportOf(run, settings, counted, services.UsageOf(claude)) : null);
        var savedAs = savePath is not null ? await SaveAsync(savePath, ReportText.Of(report), cancellationToken) : null;
        if (context.Json)
        {
            context.WriteJson(report);
        }
        else if (savedAs is null)
        {
            context.Io.Out.Write(ReportText.Of(report));
        }

        if (savedAs is not null)
        {
            (context.Json ? context.Io.Error : context.Io.Out).WriteLine($"Rapporten ligger i {savedAs}");
        }

        return ExitCode.Ok;
    }

    private static AiReport AiReportOf(MeasureRun run, AppSettings settings, CountingAssistant counted, AssistantUsage? usage) => new(
        settings.AiModel,
        settings.AiMaySeeExcerpts,
        run.Results.Count,
        run.Results.Count(result => result.UsedAi),
        counted.Calls,
        counted.Failed,
        run.Results.Where(result => result.Notice is not null).CountBy(result => result.Notice!).ToDictionary(),
        usage);

    /// <summary>Picks "rapport (2).md" and so on when the name is taken.</summary>
    private static async Task<string> SaveAsync(string full, string text, CancellationToken cancellationToken)
    {
        for (var number = 1; ; number++)
        {
            var free = number == 1
                ? full
                : Path.Combine(Path.GetDirectoryName(full)!, $"{Path.GetFileNameWithoutExtension(full)} ({number}){Path.GetExtension(full)}");
            try
            {
                // CreateNew fails when the file is there, so nothing can come between the look and the write.
                await using var file = new StreamWriter(new FileStream(free, FileMode.CreateNew), new UTF8Encoding(false));
                await file.WriteAsync(text.AsMemory(), cancellationToken);
                return free;
            }
            catch (IOException) when (File.Exists(free) && number < 1000)
            {
                // Taken, so try the next.
            }
        }
    }
}
