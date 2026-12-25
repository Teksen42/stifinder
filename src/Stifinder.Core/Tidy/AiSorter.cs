using Stifinder.Core.Ai;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Tidy;

/// <param name="Left">Files Claude was not asked about, which the local rules can sort.</param>
internal sealed record AiSorting(
    IReadOnlyList<Placement> Placements, IReadOnlyList<string> Folders, IReadOnlyList<LooseFile> Left, string? Summary, string? Notice, bool Answered);

/// <summary>Asks Claude in batches and checks every word of the answers. A file name or a folder name in an answer is only a claim.</summary>
internal static class AiSorter
{
    public const int MaxNewFolders = 12;
    private const int FilesPerBatch = 400;
    private const int MaxFiles = 4 * FilesPerBatch;
    private const int MaxFoldersShown = 60;

    public static async Task<AiSorting> SortAsync(
        IAssistant assistant, string rootName, IReadOnlyList<LooseFile> files, IReadOnlyList<string> existing, CancellationToken cancellationToken)
    {
        // A name with a CPR number never leaves the computer, not even with the number taken out.
        var left = files.Where(file => CprMasker.IsIn(file.Name)).ToList();
        var allowed = files.Except(left).OrderByDescending(file => file.ModifiedUtc).ToList();
        left.AddRange(allowed.Skip(MaxFiles));

        // By name, so files that belong together come in the same batch.
        var batches = allowed.Take(MaxFiles).OrderBy(file => file.Name, StringComparer.CurrentCultureIgnoreCase).Chunk(FilesPerBatch).ToList();
        var shownFolders = existing.Where(folder => !CprMasker.IsIn(folder)).Take(MaxFoldersShown).ToList();
        var shownRoot = CprMasker.MaskForSending(rootName);

        var placements = new List<Placement>();
        var made = new List<string>();
        string? summary = null;
        var notice = allowed.Count > MaxFiles
            ? Say(
                $"Claude så kun på de {TidyMessages.Files(MaxFiles)}, der er ændret senest. Resten er sorteret efter navn og type.",
                $"Claude only looked at the {TidyMessages.Files(MaxFiles)} changed most recently. The rest are sorted by name and type.")
            : null;
        var answered = false;
        for (var i = 0; i < batches.Count; i++)
        {
            try
            {
                var suggestion = await assistant.SuggestTidyAsync(
                    shownRoot,
                    [.. batches[i].Select(file => new TidyFile(file.Name, file.Kind, file.Size, file.Modified))],
                    [.. shownFolders, .. made],
                    cancellationToken).ConfigureAwait(false);
                placements.AddRange(Check(suggestion, batches[i], existing, made));
                answered = true;
                summary = batches.Count == 1 ? Prompts.Line(suggestion.Summary, 240) : null; // A part cannot speak for the whole.
            }
            catch (AssistantException e)
            {
                // Without Claude the plan is still good, so what is missing is sorted here on the computer.
                left.AddRange(batches.Skip(i).SelectMany(batch => batch));
                notice = Say(
                    $"{e.Message} {(answered ? "Resten er sorteret" : "Forslaget er lavet")} ud fra navne og filtyper.",
                    $"{e.Message} {(answered ? "The rest are sorted" : "The suggestion is made")} from names and file types.");
                break;
            }
        }

        return new AiSorting(placements, made, left, string.IsNullOrEmpty(summary) ? null : summary, notice, answered);
    }

    private static IEnumerable<Placement> Check(TidySuggestion suggestion, IReadOnlyList<LooseFile> sent, IReadOnlyList<string> existing, List<string> made)
    {
        var waiting = sent.DistinctBy(file => file.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(file => file.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var move in suggestion.Moves)
        {
            if (move.FileName is null || !waiting.TryGetValue(move.FileName, out var file))
            {
                continue; // Not a file we asked about, or it has a folder already.
            }

            var folder = existing.FirstOrDefault(name => string.Equals(name, move.Folder, StringComparison.OrdinalIgnoreCase));
            if (folder is null)
            {
                if (FolderNames.Clean(move.Folder) is not { } name)
                {
                    continue;
                }

                folder = FolderNames.FindExisting(name, existing) ?? FolderNames.FindExisting(name, made);
                if (folder is null)
                {
                    made.Add(folder = name);
                }
            }

            waiting.Remove(move.FileName);
            var reason = Prompts.Line(move.Reason, 120);
            yield return new Placement(file, folder, reason.Length > 0 ? reason : Say("Foreslået af Claude", "Suggested by Claude"));
        }
    }
}
