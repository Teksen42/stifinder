using System.Diagnostics;
using Stifinder.Core.Model;

namespace Stifinder.Cli.Commands;

internal static class IndexCommand
{
    /// <summary>Where a trial index lives, inside Stifinder's own folder.</summary>
    private const string TrialFolder = "proeve";

    private static readonly TimeSpan BetweenLooks = TimeSpan.FromMilliseconds(250);

    public static CommandSpec Spec { get; } = new(
        "indeks",
        "",
        "Finder alle filer og læser teksten i dem, så de kan søges.",
        """
        Filernes navne er med det samme klar til søgning. Uden --vent stopper kommandoen, når navnene er fundet, og
        resten af teksten bliver læst næste gang. Der bliver kun skrevet tal, aldrig noget fra filerne.

        Uden --mappe bruges mapperne fra Stifinders indstillinger. Med --mappe bliver der lavet et prøveindeks for
        sig selv, så vinduets indeks er i fred. Kommandoen fortæller, hvordan man søger i det.

        Eksempel:
          stifinder-cli indeks --vent
          stifinder-cli indeks --mappe "D:\Fotos" --mappe "D:\Skole" --uden-ocr
        """,
        [
            new("--mappe", "sti", "Lav et prøveindeks over denne mappe. Kan skrives flere gange.", Repeats: true),
            new("--uden-ocr", null, "Læs ikke tekst i billeder og scannede PDF'er."),
            new("--vent", null, "Vent, til al tekst er læst."),
        ],
        MinValues: 0,
        MaxValues: 0,
        RunAsync);

    private static async Task<int> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var (services, isTrial) = Prepare(context);
        var settings = services.Settings.Load();
        if (context.Arguments.Has("--uden-ocr"))
        {
            settings = settings with { ReadTextInImages = false };
        }

        var wait = context.Arguments.Has("--vent");
        var began = context.Environment.Clock.GetUtcNow().UtcDateTime;
        var time = Stopwatch.StartNew();

        await using var index = services.CreateIndex(() => settings);
        await index.StartAsync(cancellationToken);
        using (var progress = new ProgressLine(context.Io))
        {
            var idle = index.WaitForIdleAsync(cancellationToken);
            while (!idle.IsCompleted && (wait || !IsScanned(index.Progress, began)))
            {
                progress.Show(Describe(index.Progress));
                await Task.WhenAny(idle, Task.Delay(BetweenLooks, cancellationToken));
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (idle.IsCompleted)
            {
                await idle;
            }
        }

        var summary = IndexSummary.Of(index.Snapshot(), time.Elapsed, services.Paths);
        if (context.Json)
        {
            context.WriteJson(summary);
        }
        else
        {
            summary.WriteTo(context.Io.Out);
            if (isTrial)
            {
                context.Io.Out.WriteLine();
                context.Io.Out.WriteLine("Det er et prøveindeks, og vinduets indeks er ikke rørt. Søg i det med:");
                context.Io.Out.WriteLine($"  stifinder-cli find \"min kontrakt\" --data \"{services.Paths.Root}\"");
            }
        }

        if (!IsScanned(index.Progress, began))
        {
            // Only one program at a time may write to the index. The other one gets to read what is saved.
            context.Io.Error.WriteLine("Filerne er ikke gennemgået nu, for vinduet eller et andet Stifinder-program passer allerede indekset. Tallene er fra det gemte indeks.");
            return ExitCode.Failed;
        }

        return ExitCode.Ok;
    }

    /// <summary>
    /// Other folders would push the user's own files out of the index the window uses. So chosen folders get a data
    /// folder of their own, and are saved there, so a later search covers the same folders.
    /// </summary>
    private static (ICliServices Services, bool IsTrial) Prepare(CommandContext context)
    {
        var services = context.OpenServices();
        var given = context.Arguments.All("--mappe");
        if (given.Count == 0)
        {
            return (services, false);
        }

        var folders = given.Select(Path.GetFullPath).ToList();
        if (folders.FirstOrDefault(folder => !Directory.Exists(folder)) is { } missing)
        {
            throw new CliException($"Mappen findes ikke: {missing}");
        }

        var settings = services.Settings.Load();
        var isTrial = context.ChosenData is null;
        if (isTrial)
        {
            services = context.Environment.Open(Path.Combine(services.Paths.Root, TrialFolder));
        }
        else if (context.Environment.DataFolder is null && SamePlace(services.Paths.Root, context.Environment.Open(null).Paths.Root))
        {
            throw new UsageException("--data skal være en anden mappe end Stifinders egen, når --mappe er med.");
        }

        services.Settings.Save(settings with { IndexedFolders = folders, ReadTextInImages = !context.Arguments.Has("--uden-ocr") });
        return (services, isTrial);
    }

    private static bool SamePlace(string one, string other) =>
        string.Equals(Path.TrimEndingDirectorySeparator(one), Path.TrimEndingDirectorySeparator(other), StringComparison.OrdinalIgnoreCase);

    // A second of slack, because the index may store the time without the fraction.
    private static bool IsScanned(IndexProgress progress, DateTime began) => progress.LastFullScanUtc >= began.AddSeconds(-1);

    private static string Describe(IndexProgress progress) => progress.ContentTotal > 0
        ? $"{Danish.Count(progress.FilesSeen, "fil", "filer")} fundet, tekst læst i {Danish.Count(progress.ContentDone)} af {Danish.Count(progress.ContentTotal)}"
        : $"{Danish.Count(progress.FilesSeen, "fil", "filer")} fundet";
}
