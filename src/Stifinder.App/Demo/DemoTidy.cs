using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.App.Demo;

internal sealed class DemoTidy(DemoWorld world) : ITidyService
{
    private readonly Dictionary<string, List<(string From, string To)>> _journals = [];
    private readonly List<TidyHistoryItem> _history =
    [
        new("demo-1", DemoWorld.User + @"\Desktop", DateTime.UtcNow.AddDays(-9), 23, 0, false),
        new("demo-2", DemoWorld.User + @"\Downloads", DateTime.UtcNow.AddDays(-38), 61, 7, true),
    ];

    public async Task<TidyPlan> PlanAsync(string folder, bool useAi, CancellationToken cancellationToken = default)
    {
        await Task.Delay(useAi ? 1700 : 350, cancellationToken);
        if (world.Find(folder) is null)
        {
            throw new DirectoryNotFoundException("Mappen findes ikke længere.");
        }

        if (world.Find(Path.Combine(folder, ".git")) is not null || folder.EndsWith("GitHub", StringComparison.Ordinal))
        {
            return new(folder, [], false, null, "Det her er en mappe med kode. Den rydder Stifinder ikke op i, for så kan projektet holde op med at virke.", null);
        }

        var files = world.Read(folder, cancellationToken).Where(item => !item.IsFolder && !item.IsHidden).ToList();
        var items = new List<TidyItem>();
        foreach (var file in files.OrderBy(file => file.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            if (file.Name.Contains(" (1)", StringComparison.Ordinal))
            {
                items.Add(new(file.Path, TidyAction.Recycle, null, $"Helt magen til {file.Name.Replace(" (1)", "", StringComparison.Ordinal)}", false));
            }
            else if (file.Kind == FileKind.Installer && file.ModifiedUtc < DateTime.UtcNow.AddDays(-60))
            {
                items.Add(new(file.Path, TidyAction.Recycle, null, "Installationsfil, der er over to måneder gammel", false));
            }
            else
            {
                var (target, reason) = useAi ? Clever(file.Name, file.Kind) : Plain(file.Kind);
                items.Add(new(file.Path, TidyAction.Move, target, reason, true));
            }
        }

        var summary = items.Count == 0 ? null : useAi
            ? "Filerne er delt efter, hvad de handler om. Studiet fylder mest, og papirer om job og bolig har fået hver sin mappe."
            : "Filerne er delt efter type.";
        return new(folder, items, useAi, summary, null, null);
    }

    public async Task<TidyOutcome> ExecuteAsync(string root, IReadOnlyList<TidyItem> items, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var moves = new List<(string, string)>();
        var recycled = 0;
        for (var i = 0; i < items.Count; i++)
        {
            await Task.Delay(45, cancellationToken);
            var item = items[i];
            if (item.Action == TidyAction.Recycle)
            {
                world.Recycle(item.SourcePath);
                recycled++;
            }
            else
            {
                var target = Path.Combine(root, item.TargetFolder!, Path.GetFileName(item.SourcePath));
                world.Move(item.SourcePath, target);
                moves.Add((item.SourcePath, target));
            }

            progress?.Report(i + 1);
        }

        var id = Guid.NewGuid().ToString("N");
        _journals[id] = moves;
        _history.Insert(0, new(id, root, DateTime.UtcNow, moves.Count, recycled, false));
        return new(id, moves.Count, recycled, []);
    }

    public IReadOnlyList<TidyHistoryItem> History() => [.. _history];

    /// <summary>As if the power went in the middle of a tidy-up.</summary>
    public void Interrupt(int uncertain) =>
        _history.Insert(0, new("demo-3", DemoWorld.User + @"\Downloads", DateTime.UtcNow.AddHours(-11), 14, 0, false) { Uncertain = uncertain });

    public async Task<UndoOutcome> UndoAsync(string journalId, CancellationToken cancellationToken = default)
    {
        await Task.Delay(400, cancellationToken);
        var restored = 0;
        if (_journals.Remove(journalId, out var moves))
        {
            foreach (var (from, to) in moves)
            {
                world.Move(to, from);
                restored++;
            }
        }

        var at = _history.FindIndex(item => item.JournalId == journalId);
        restored = restored == 0 ? _history[at].Moved : restored;
        _history[at] = _history[at] with { Undone = true };
        return new(restored, []);
    }

    private static (string Folder, string Reason) Plain(FileKind kind) => kind switch
    {
        FileKind.Pdf => ("PDF", "PDF-fil"),
        FileKind.Document or FileKind.Text => ("Dokumenter", "Dokument"),
        FileKind.Spreadsheet => ("Regneark", "Regneark"),
        FileKind.Presentation => ("Præsentationer", "Præsentation"),
        FileKind.Image => ("Billeder", "Billede"),
        FileKind.Video or FileKind.Audio => ("Lyd og video", "Optagelse"),
        FileKind.Archive => ("Zip-filer", "Pakket mappe"),
        FileKind.Installer => ("Programmer", "Installationsfil"),
        _ => ("Andet", "Passer ikke i de andre mapper"),
    };

    private static (string Folder, string Reason) Clever(string name, FileKind kind)
    {
        var words = TextNormalizer.Normalize(name);
        return true switch
        {
            _ when Has("aftale", "cv", "loenseddel") => ("Job", words.Contains("loen", StringComparison.Ordinal) ? "Lønseddel" : "Papirer om job"),
            _ when Has("oevelse") => ("Studie", "Øvelsesopgaver"),
            _ when Has("slides", "praesentation") => ("Studie", "Slides fra undervisningen"),
            _ when Has("projekt") => ("Studie", "Aflevering i semesterprojektet"),
            _ when Has("forelaesning", "eksamen", "kursus", "noter") => ("Studie", "Handler om et kursus"),
            _ when Has("lejekontrakt", "vaskemaskine", "bolig") => ("Bolig", "Handler om værelset"),
            _ when Has("faktura", "kvittering", "budget", "aarsopgoerelse") => ("Økonomi", "Regninger, budget og skat"),
            _ when kind == FileKind.Image => ("Billeder", "Foto"),
            _ when kind == FileKind.Installer => ("Programmer", "Installationsfil"),
            _ => ("Andet", "Passer ikke i de andre mapper"),
        };

        bool Has(params string[] needles) => needles.Any(needle => words.Contains(needle, StringComparison.Ordinal));
    }
}
