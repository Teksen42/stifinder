using System.Globalization;
using System.Text;

namespace Stifinder.Core.Tests.Evaluation;

/// <summary>Writes a measurement so it can be read on GitHub. The text is Danish like the rest of what users see.</summary>
public static class EvalMarkdown
{
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    /// <param name="title">The heading.</param>
    /// <param name="summary">All measurements, each as one line in the first table.</param>
    /// <param name="details">The ones that are also shown by category and with the questions they got wrong.</param>
    /// <param name="note">What a reader should know before trusting the numbers, one paragraph on each line.</param>
    public static string Write(string title, IReadOnlyList<EvalReport> summary, IReadOnlyList<EvalReport> details, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(details);
        var text = new StringBuilder();
        Line($"# {title}");
        Line();
        Line("Tallene viser, hvor ofte en rigtig fil er nummer 1, blandt de 3 første og blandt de 10 første.");
        Line("MRR er gennemsnittet af 1 divideret med den rigtige fils plads, så 1,00 er bedst.");
        Line();
        Line("| Søgning | Spørgsmål | Nr. 1 | Top 3 | Top 10 | MRR |");
        Line("|---|---:|---:|---:|---:|---:|");
        foreach (var report in summary)
        {
            Score(report.Name, report.Total);
        }

        foreach (var paragraph in (note ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            Line();
            Line(paragraph);
        }

        foreach (var report in details)
        {
            Line();
            Line($"## {report.Name}");
            Line();
            Line("| Slags spørgsmål | Spørgsmål | Nr. 1 | Top 3 | Top 10 | MRR |");
            Line("|---|---:|---:|---:|---:|---:|");
            foreach (var (category, score) in report.ByCategory)
            {
                Score(category, score);
            }

            if (report.Misses.Count == 0)
            {
                continue;
            }

            Line();
            Line("Spørgsmål, hvor den rigtige fil ikke var nummer 1:");
            Line();
            Line("| Nr. | Spørgsmål | Plads | Øverst stod |");
            Line("|---|---|---|---|");
            foreach (var miss in report.Misses)
            {
                Line($"| {miss.Question.Id} | {Cell(miss.Question.Question)} | {miss.Rank?.ToString(Danish) ?? "ikke fundet"} | {Cell(miss.Top.Count > 0 ? miss.Top[0] : "ingenting")} |");
            }
        }

        return text.ToString();

        void Score(string name, EvalScore score) => Line(string.Create(
            Danish, $"| {Cell(name)} | {score.Questions} | {score.HitAt1 * 100:0} % | {score.HitAt3 * 100:0} % | {score.HitAt10 * 100:0} % | {score.Mrr:0.00} |"));

        void Line(string line = "") => text.Append(line).Append('\n');
    }

    private static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal);
}
