using System.Globalization;

namespace Stifinder.Cli.Measuring;

/// <summary>The report as Markdown, which can also be read as it is in a console.</summary>
internal static class ReportText
{
    public static string Of(MeasureReport report)
    {
        var to = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        to.WriteLine("# Måling af søgningen");
        to.WriteLine();
        to.WriteLine($"{Danish.Count(report.Questions)} spørgsmål ({(report.Split == EvalSet.LockedSplit ? "de låste" : "de offentlige")}) fra {Danish.Count(report.People, "person", "personer")}, stillet som om det er {report.Today.ToString("dd-MM-yyyy 'kl.' HH:mm", Danish.Culture)}.");
        to.WriteLine(report.Ai is null
            ? "Søgningen er målt uden Claude."
            : $"Søgningen er målt med Claude ({report.Ai.Model}, {(report.Ai.Excerpts ? "med" : "uden")} uddrag af teksten).");
        to.WriteLine();
        to.WriteLine("## Samlet");
        to.WriteLine();
        Table(to, "Søgning",
        [
            new("**Stifinder**", report.Search),
            new("Kun filnavnet, alle ord", report.Baseline),
            new("Kun filnavnet, uden småord", report.BaselineWithoutSmallWords),
        ]);
        to.WriteLine();
        to.WriteLine($"Stifinder mod filnavnet uden småord: hit@1 {Difference(report.Gain.HitAt1)}, hit@3 {Difference(report.Gain.HitAt3)}, hit@10 {Difference(report.Gain.HitAt10)}, MRR {Difference(report.Gain.Mrr)}.");
        to.WriteLine();
        to.WriteLine($"""
            Sådan er der regnet: hit@k er, hvor tit en rigtig fil er blandt de første k. MRR er gennemsnittet af 1 delt med den
            rigtige fils plads, blandt de første {Measurement.Depth}. En næstbedst fil tæller aldrig som rigtig. Næstbedst øverst er, hvor tit
            sådan en stod først. Spørgsmål uden svar er ikke med i tabellerne, men har deres eget afsnit.
            I parentes står det område, det sande tal ligger i med 95 % sikkerhed (bootstrap over spørgsmål, {Danish.Count(Bootstrap.Resamples)} træk, frø {Bootstrap.Seed}).
            Gik alle spørgsmål i en gruppe ens, er området tomt. Det betyder, at metoden ikke kan se usikkerheden, og ikke, at tallet er sikkert.
            Filnavnet er som i Windows: alle ord skal stå i navnet, og den nyeste fil kommer først.
            """.ReplaceLineEndings("\n"));
        to.WriteLine();
        to.WriteLine("## Kategorier");
        to.WriteLine();
        Table(to, "Kategori", report.Categories);
        to.WriteLine();
        to.WriteLine("## Sværhedsgrad");
        to.WriteLine();
        Table(to, "Sværhedsgrad", report.Difficulties);
        to.WriteLine();
        to.WriteLine("## Tid pr. spørgsmål");
        to.WriteLine();
        to.WriteLine($"Median {Milliseconds(report.Time.MedianMs)}, 95-percentil {Milliseconds(report.Time.Percentile95Ms)}, langsomste {Milliseconds(report.Time.SlowestMs)}.");
        to.WriteLine($"Det er med {Danish.Count(report.Time.FewestFiles)} til {Danish.Count(report.Time.MostFiles)} filer pr. person og siger ikke noget om en hel computer.");
        WriteNoAnswer(to, report);
        WriteAi(to, report.Ai);
        WriteMisses(to, report);
        return to.ToString();
    }

    private static void WriteNoAnswer(TextWriter to, MeasureReport report)
    {
        to.WriteLine();
        to.WriteLine("## Spørgsmål uden svar");
        to.WriteLine();
        if (report.NoAnswer is not { } none)
        {
            to.WriteLine("Der er ingen i sættet.");
            return;
        }

        to.WriteLine($"**{Danish.Count(none.Questions - none.ShownAsSure)} af {Danish.Count(none.Questions)} er klaret rigtigt.** Det er en fejl at vise en fil som et sikkert svar.");
        to.WriteLine();
        to.WriteLine(report.Ai is null
            ? "Et svar er sikkert, når søgningen ikke selv siger, at intet passer godt. Det er det, brugeren ser."
            : "Svaret er sikkert, når Claude peger på én fil. Hvor Claude ikke var med, er det, når søgningen ikke selv siger, at intet passer godt.");
        to.WriteLine();
        to.WriteLine($"- Den anden vej er {Danish.Count(none.RightButUnsure)} af {Danish.Count(none.RightFirst)} rigtige svar øverst vist som usikre.");
        to.WriteLine($"- {Danish.Count(none.WithoutHits)} af {Danish.Count(none.Questions)} gav ingen hits.");
        to.WriteLine($"- Topscoren er {Number(none.MedianTopScore)} i midten, mod {Number(none.MedianTopScoreWithAnswer)} for spørgsmål med et svar.");
        to.WriteLine($"- Et spørgsmål med svar scorer højere end et uden i {Percent(none.Separation)} af parrene. 50 % er et møntkast, og 100 % er helt adskilt.");
    }

    private static void WriteAi(TextWriter to, AiReport? ai)
    {
        if (ai is null)
        {
            return;
        }

        to.WriteLine();
        to.WriteLine("## Claude");
        to.WriteLine();
        to.WriteLine($"- Claude var med i {Danish.Count(ai.QuestionsAnswered)} af {Danish.Count(ai.Questions)} spørgsmål. Resten er den lokale søgning alene.");
        to.WriteLine($"- {Danish.Count(ai.Calls)} kald, hvoraf {Danish.Count(ai.FailedCalls)} gik galt.");
        foreach (var (notice, count) in ai.Notices)
        {
            to.WriteLine($"- {Danish.Count(count, "gang", "gange")}: {Danish.OneLine(notice)}");
        }

        to.WriteLine(ai.Usage is { } usage
            ? $"- {Danish.Count(usage.InputTokens)} tokens ind og {Danish.Count(usage.OutputTokens)} ud. Pris: {(usage.PriceUsd is { } price ? $"{price.ToString("0.0000", Danish.Culture)} dollar" : "ukendt")}."
            : "- Tokens og pris er ukendt, for det fortæller Claude-delen ikke.");
    }

    private static void WriteMisses(TextWriter to, MeasureReport report)
    {
        to.WriteLine();
        to.WriteLine($"## Fejl ({Danish.Count(report.Misses.Count)})");
        to.WriteLine();
        to.WriteLine("Spørgsmål, hvor den rigtige fil ikke stod øverst, eller hvor der blev svaret på noget, der ikke er noget svar på. De værste kommer først.");
        if (report.FoldersFirst > 0)
        {
            to.WriteLine($"I {Danish.Count(report.FoldersFirst)} af alle spørgsmål stod en mappe øverst, og det tæller som en fejl.");
        }

        if (report.Misses.Count == 0)
        {
            return;
        }

        to.WriteLine();
        if (report.Split == EvalSet.LockedSplit)
        {
            to.WriteLine("De låste spørgsmål bliver ikke vist, så de kan bruges igen.");
            to.WriteLine();
            Row(to, "Id", "Kategori", "Sværhedsgrad", "Plads");
            Row(to, "---", "---", "---", "---");
            foreach (var miss in report.Misses)
            {
                Row(to, miss.Id, miss.Category, miss.Difficulty, Place(miss));
            }

            return;
        }

        Row(to, "Id", "Kategori", "Sværhedsgrad", "Spørgsmål", "Rigtig fil", "Plads", "Øverst stod");
        Row(to, "---", "---", "---", "---", "---", "---", "---");
        foreach (var miss in report.Misses)
        {
            Row(to, miss.Id, miss.Category, miss.Difficulty, miss.Question ?? "", miss.HasAnswer ? string.Join(", ", miss.Right ?? []) : "ingen", Place(miss), miss.First ?? "ingenting");
        }
    }

    private static void Table(TextWriter to, string first, IReadOnlyList<GroupMetrics> groups)
    {
        Row(to, first, "Spørgsmål", "hit@1", "hit@3", "hit@10", "MRR", "Næstbedst øverst");
        Row(to, "---", "---:", "---:", "---:", "---:", "---:", "---:");
        foreach (var (name, metrics) in groups)
        {
            Row(to, name, Danish.Count(metrics.Questions), Interval(metrics.HitAt1), Interval(metrics.HitAt3), Interval(metrics.HitAt10), Interval(metrics.Mrr), Interval(metrics.SecondBestFirst));
        }
    }

    private static void Row(TextWriter to, params string[] cells) =>
        to.WriteLine($"| {string.Join(" | ", cells.Select(cell => Danish.OneLine(cell).Replace("|", "\\|", StringComparison.Ordinal)))} |");

    private static string Place(Miss miss) => !miss.HasAnswer ? "skulle ikke svare" : miss.Place is { } place ? $"nr. {place}" : $"ikke i de første {Measurement.Depth}";

    private static string Interval(Estimate estimate) =>
        string.Create(Danish.Culture, $"{100 * estimate.Value:0.0} % ({100 * estimate.Low:0.0}-{100 * estimate.High:0.0})");

    private static string Difference(Estimate estimate) =>
        string.Create(Danish.Culture, $"{100 * estimate.Value:+0.0;-0.0;0.0} point ({100 * estimate.Low:+0.0;-0.0;0.0} til {100 * estimate.High:+0.0;-0.0;0.0})");

    private static string Percent(double share) => string.Create(Danish.Culture, $"{100 * share:0.0} %");

    private static string Number(double number) => number.ToString("0.000", Danish.Culture);

    private static string Milliseconds(double milliseconds) => string.Create(Danish.Culture, $"{milliseconds:0.0} ms");
}
