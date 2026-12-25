using Stifinder.Core.Model;

namespace Stifinder.Cli.Commands;

/// <summary>ryd-op, fortryd and historik.</summary>
internal static class TidyCommands
{
    private const string Yes = "ja";

    public static CommandSpec Tidy { get; } = new(
        "ryd-op",
        "<mappe>",
        "Viser en plan for at rydde op i en mappe, og udfører den kun med dit ja.",
        """
        Uden --udfoer bliver der kun vist en plan. Med --udfoer skal du skrive ja på tastaturet, når du har set
        planen. Et ja fra en fil eller et andet program gælder ikke.

        Intet bliver slettet for altid eller overskrevet, og oprydningen kan fortrydes med: stifinder-cli fortryd <id>
        Med --ai får Claude navnene på filerne i mappen.

        Eksempel:
          stifinder-cli ryd-op "C:\Users\mig\Downloads"
          stifinder-cli ryd-op "C:\Users\mig\Downloads" --udfoer
        """,
        [
            new("--ai", null, "Lad Claude foreslå mapperne."),
            new("--udfoer", null, "Spørg efter et ja, og udfør så planen."),
        ],
        MinValues: 1,
        MaxValues: 1,
        TidyAsync);

    public static CommandSpec Undo { get; } = new(
        "fortryd",
        "<id>",
        "Lægger filerne fra en oprydning tilbage.",
        """
        Id'et står, når oprydningen er færdig, og i: stifinder-cli historik

        Eksempel:
          stifinder-cli fortryd <id>
        """,
        [],
        MinValues: 1,
        MaxValues: 1,
        UndoAsync);

    public static CommandSpec History { get; } = new(
        "historik",
        "",
        "Viser de oprydninger, der er lavet, med den nyeste først.",
        """
        Eksempel:
          stifinder-cli historik
        """,
        [],
        MinValues: 0,
        MaxValues: 0,
        ShowHistoryAsync);

    private static async Task<int> TidyAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var folder = Path.GetFullPath(context.Arguments.Values[0]);
        if (!Directory.Exists(folder))
        {
            throw new CliException($"Mappen findes ikke: {folder}");
        }

        var useAi = context.Arguments.Has("--ai");
        var services = context.OpenServices();
        var settings = services.Settings.Load();
        var tidy = services.CreateTidy(useAi ? services.CreateAssistant(() => settings) : new NoAssistant(), () => settings);
        var plan = await tidy.PlanAsync(folder, useAi, cancellationToken);

        // With --json the plan is still shown to whoever has to say yes, just not among the data.
        var execute = context.Arguments.Has("--udfoer");
        if (!context.Json || execute)
        {
            WritePlan(context.Json ? context.Io.Error : context.Io.Out, plan, folder);
        }

        if (plan.Notice is not null)
        {
            context.Io.Error.WriteLine(plan.Notice);
        }

        if (plan.Refusal is not null)
        {
            context.Io.Error.WriteLine(plan.Refusal);
        }

        TidyOutcome? outcome = null;
        var selected = plan.Items.Where(item => item.SelectedByDefault).ToList();
        var saidNo = false;
        if (execute && plan.Refusal is null && selected.Count > 0)
        {
            saidNo = !await SaysYesAsync(context.Io, selected, cancellationToken);
            if (!saidNo)
            {
                outcome = await ExecuteAsync(context.Io, tidy, folder, selected, cancellationToken);
            }
        }

        if (context.Json)
        {
            context.WriteJson(new
            {
                plan.Root,
                plan.UsedAi,
                plan.Summary,
                plan.Refusal,
                plan.Notice,
                Items = plan.Items.Select(item => new { Source = item.SourcePath, item.Action, Target = item.TargetFolder, item.Reason, Selected = item.SelectedByDefault }),
                Outcome = outcome,
            });
        }
        else if (outcome is not null)
        {
            WriteOutcome(context, outcome);
        }
        else if (!execute && selected.Count > 0)
        {
            context.Io.Out.WriteLine();
            context.Io.Out.WriteLine("Det er kun en plan, og der er ikke flyttet noget. Tilføj --udfoer for at udføre den.");
        }

        WriteFailures(context.Io.Error, outcome?.Failures ?? []);
        return plan.Refusal is null && !saidNo && outcome?.Failures is not { Count: > 0 } ? ExitCode.Ok : ExitCode.Failed;
    }

    private static async Task<bool> SaysYesAsync(CliIo io, List<TidyItem> selected, CancellationToken cancellationToken)
    {
        const string Nothing = "Der er ikke flyttet noget.";
        if (!io.InputIsTyped)
        {
            io.Error.WriteLine($"Et ja skal skrives på tastaturet, så kør kommandoen direkte i en terminal. {Nothing}");
            return false;
        }

        var recycled = selected.Count(item => item.Action == TidyAction.Recycle);
        var question = $"Flyt {Danish.Count(selected.Count - recycled, "fil", "filer")}";
        if (recycled > 0)
        {
            question += $" og læg {Danish.Count(recycled)} i papirkurven";
        }

        io.Error.WriteLine();
        io.Error.Write($"{question}? Skriv {Yes} for at gøre det: ");

        // Reading from the console cannot be stopped, so Ctrl+C stops waiting for it instead.
        var typed = await Task.Run(io.In.ReadLine, cancellationToken).WaitAsync(cancellationToken);
        if (string.Equals(typed?.Trim(), Yes, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        io.Error.WriteLine(Nothing);
        return false;
    }

    private static async Task<TidyOutcome> ExecuteAsync(CliIo io, ITidyService tidy, string folder, List<TidyItem> selected, CancellationToken cancellationToken)
    {
        using var line = new ProgressLine(io);
        try
        {
            return await tidy.ExecuteAsync(folder, selected, new DirectProgress(done => line.Show($"{Danish.Count(done)} af {Danish.Count(selected.Count)}")), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            io.Error.WriteLine("Noget kan være flyttet, før det blev stoppet. Se det med: stifinder-cli historik");
            throw;
        }
    }

    private static async Task<int> UndoAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var tidy = OpenTidy(context);
        var outcome = await tidy.UndoAsync(context.Arguments.Values[0], cancellationToken);
        if (context.Json)
        {
            context.WriteJson(outcome);
        }
        else
        {
            context.Io.Out.WriteLine($"{Danish.Count(outcome.Restored, "fil", "filer")} er lagt tilbage.");
        }

        WriteFailures(context.Io.Error, outcome.Failures);
        return outcome.Failures.Count == 0 ? ExitCode.Ok : ExitCode.Failed;
    }

    private static Task<int> ShowHistoryAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var history = OpenTidy(context).History();
        var to = context.Io.Out;
        if (context.Json)
        {
            context.WriteJson(history);
        }
        else if (history.Count == 0)
        {
            to.WriteLine("Der er ikke lavet nogen oprydninger endnu.");
        }
        else
        {
            foreach (var item in history)
            {
                to.WriteLine($"{item.JournalId}  {Danish.Time(item.TimeUtc)}  {Counts(item.Moved, item.Recycled)}{(item.Undone ? ", fortrudt" : "")}  {item.Root}");
            }
        }

        return Task.FromResult(ExitCode.Ok);
    }

    private static ITidyService OpenTidy(CommandContext context)
    {
        var services = context.OpenServices();
        var settings = services.Settings.Load();
        return services.CreateTidy(new NoAssistant(), () => settings);
    }

    private static void WritePlan(TextWriter to, TidyPlan plan, string folder)
    {
        if (plan.Items.Count == 0)
        {
            if (plan.Refusal is null)
            {
                to.WriteLine("Der er ikke noget at rydde op i.");
            }

            return;
        }

        to.WriteLine($"Plan for {folder}{(plan.UsedAi ? " (med Claude)" : "")}");
        if (plan.Summary is not null)
        {
            to.WriteLine(Danish.OneLine(plan.Summary));
        }

        foreach (var group in plan.Items.GroupBy(item => item.Action == TidyAction.Recycle ? "Papirkurven" : item.TargetFolder ?? ""))
        {
            to.WriteLine();
            to.WriteLine($"{group.Key} ({Danish.Count(group.Count())})");
            foreach (var item in group)
            {
                to.WriteLine($"  {(item.SelectedByDefault ? "[x]" : "[ ]")} {Path.GetRelativePath(folder, item.SourcePath)}  ({Danish.OneLine(item.Reason)})");
            }
        }

        if (plan.Items.Any(item => !item.SelectedByDefault))
        {
            to.WriteLine();
            to.WriteLine("Det, der er mærket [ ], er usikkert og bliver liggende.");
        }
    }

    private static void WriteOutcome(CommandContext context, TidyOutcome outcome)
    {
        var data = context.Arguments.One("--data") is { } folder ? $" --data \"{folder}\"" : "";
        context.Io.Out.WriteLine($"Færdig: {Counts(outcome.Moved, outcome.Recycled)}.");
        context.Io.Out.WriteLine($"Fortryd det med: stifinder-cli fortryd {outcome.JournalId}{data}");
    }

    private static void WriteFailures(TextWriter to, IReadOnlyList<TidyFailure> failures)
    {
        foreach (var failure in failures)
        {
            to.WriteLine($"Gik ikke: {failure.Path}: {failure.Message}");
        }
    }

    private static string Counts(int moved, int recycled) =>
        $"{Danish.Count(moved)} flyttet, {Danish.Count(recycled)} i papirkurven";

    /// <summary><see cref="Progress{T}"/> reports on another thread, so a line could turn up after the answer.</summary>
    private sealed class DirectProgress(Action<int> show) : IProgress<int>
    {
        public void Report(int value) => show(value);
    }
}
