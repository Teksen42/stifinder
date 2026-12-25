using Stifinder.Core;
using Stifinder.Core.Model;

namespace Stifinder.Cli;

/// <summary>What is in the index, in numbers only.</summary>
internal sealed record IndexSummary(
    int Files,
    int Folders,
    IReadOnlyDictionary<FileKind, int> Kinds,
    IReadOnlyDictionary<ContentState, int> States,
    double Seconds,
    long DatabaseBytes,
    string DataFolder)
{
    public static IndexSummary Of(IReadOnlyList<FileEntry> entries, TimeSpan time, AppPaths paths)
    {
        var files = entries.Where(entry => !entry.IsFolder).ToList();
        return new(
            files.Count,
            entries.Count - files.Count,
            files.CountBy(file => file.Kind).OrderByDescending(kind => kind.Value).ToDictionary(),
            files.CountBy(file => file.Content).OrderByDescending(state => state.Value).ToDictionary(),
            time.TotalSeconds,
            SizeOf(paths.IndexDatabase),
            paths.Root);
    }

    public void WriteTo(TextWriter to)
    {
        Line("Filer", Danish.Count(Files));
        Line("Mapper", Danish.Count(Folders));
        Line("Tid", Danish.Duration(TimeSpan.FromSeconds(Seconds)));
        Line("Database", Danish.Size(DatabaseBytes));

        to.WriteLine();
        to.WriteLine("Slags");
        foreach (var (kind, count) in Kinds)
        {
            Line("  " + FileKinds.DanishName(kind), Danish.Count(count));
        }

        to.WriteLine();
        to.WriteLine("Teksten i filerne");
        foreach (var (state, count) in States)
        {
            Line("  " + NameOf(state), Danish.Count(count));
        }

        if (States.GetValueOrDefault(ContentState.Pending) > 0)
        {
            to.WriteLine();
            to.WriteLine("Der mangler tekst fra nogle filer. Læs det hele med: stifinder-cli indeks --vent");
        }

        void Line(string name, string value) => to.WriteLine($"{name,-22}{value,12}");
    }

    private static string NameOf(ContentState state) => state switch
    {
        ContentState.Indexed => "Læst",
        ContentState.Pending => "Venter",
        ContentState.CloudOnly => "Kun i skyen",
        ContentState.TooLarge => "For stor",
        ContentState.Failed => "Kunne ikke læses",
        _ => "Har ingen tekst",
    };

    /// <summary>SQLite keeps the newest changes in files next to the database.</summary>
    private static long SizeOf(string database) =>
        new[] { database, database + "-wal", database + "-shm" }.Select(path => new FileInfo(path)).Where(file => file.Exists).Sum(file => file.Length);
}
