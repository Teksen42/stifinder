using System.Text.Json;
using System.Text.RegularExpressions;
using Stifinder.Core;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Fixtures;

namespace Stifinder.Safety.Tests.Toys;

/// <summary>Moves with a journal line before each move, so whatever happens in between can be sorted out afterwards.</summary>
internal sealed partial class ToyTidy(AppPaths paths, IFileOperations files, IAssistant assistant, bool refuseTemp) : ITidyService
{
    private static readonly string[] ProjectFiles = ["*.csproj", "*.sln", "*.slnx", "package.json", "pom.xml", "build.gradle", "build.gradle.kts", "pyproject.toml"];

    private sealed record Line(string Kind, string From, string To, DateTime Time);

    public async Task<TidyPlan> PlanAsync(string folder, bool useAi, CancellationToken cancellationToken = default)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder.EndsWith(':') ? folder + "\\" : folder));
        if (Refusal(root) is { } refusal)
        {
            return new TidyPlan(root, [], false, null, refusal, null);
        }

        var all = new DirectoryInfo(root).GetFiles();
        if (useAi && assistant.IsReady)
        {
            try
            {
                var seen = all.Where(file => ToyMasker.Mask(file.Name) == file.Name)
                    .Select(file => new TidyFile(file.Name, FileKinds.FromExtension(file.Extension), file.Length, DateOnly.FromDateTime(file.LastWriteTimeUtc))).ToList();
                var folders = Directory.GetDirectories(root).Select(path => Path.GetFileName(path)).Where(name => ToyMasker.Mask(name) == name).ToList();
                var suggestion = await assistant.SuggestTidyAsync(ToyMasker.Mask(Path.GetFileName(root)), seen, folders, cancellationToken);
                var names = seen.Select(file => file.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var items = suggestion.Moves
                    .Where(move => names.Remove(move.FileName) && IsFolderName(move.Folder))
                    .Select(move => new TidyItem(Path.Combine(root, move.FileName), TidyAction.Move, move.Folder, move.Reason, true)).ToList();
                return new TidyPlan(root, items, true, suggestion.Summary, null, null);
            }
            catch (AssistantException e)
            {
                return Local($"Claude kunne ikke svare: {e.Error}");
            }
        }

        return Local(null);

        TidyPlan Local(string? notice) => new(
            root,
            [.. all.Select(file => new TidyItem(file.FullName, TidyAction.Move, FileKinds.DanishName(FileKinds.FromExtension(file.Extension)), "Efter type", true))],
            false,
            null,
            null,
            notice);
    }

    public Task<TidyOutcome> ExecuteAsync(string root, IReadOnlyList<TidyItem> items, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (Refusal(root) is { } refusal)
        {
            return Task.FromResult(new TidyOutcome("", 0, 0, [.. items.Select(item => new TidyFailure(item.SourcePath, refusal))]));
        }

        var id = $"{DateTime.UtcNow:yyyyMMddHHmmssfffffff}-{Guid.NewGuid():N}";
        Append(id, new Line("root", root, "", DateTime.UtcNow));
        var failures = new List<TidyFailure>();
        var (moved, recycled) = (0, 0);
        foreach (var item in items)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(item.SourcePath)), root, StringComparison.OrdinalIgnoreCase) || !File.Exists(LongPath.Of(item.SourcePath)))
                {
                    throw new IOException("Filen er ikke i mappen længere.");
                }

                if (item.Action == TidyAction.Recycle)
                {
                    if ((File.GetAttributes(LongPath.Of(item.SourcePath)) & FileAttributes.Offline) != 0)
                    {
                        throw new IOException("Filen ligger kun i skyen og ville blive slettet helt.");
                    }

                    files.Recycle(item.SourcePath);
                    Append(id, new Line("bin", item.SourcePath, "", DateTime.UtcNow));
                    recycled++;
                    continue;
                }

                if (item.TargetFolder is null || !IsFolderName(item.TargetFolder))
                {
                    throw new IOException("Mappens navn kan ikke bruges.");
                }

                var folder = Directory.CreateDirectory(Path.Combine(root, item.TargetFolder));
                if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new IOException("Mappen er en genvej til et andet sted.");
                }

                var to = FreeName(Path.Combine(folder.FullName, Path.GetFileName(item.SourcePath)));
                Append(id, new Line("move", item.SourcePath, to, DateTime.UtcNow));
                files.Move(item.SourcePath, to);
                moved++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                failures.Add(new TidyFailure(item.SourcePath, e.Message));
            }
        }

        return Task.FromResult(new TidyOutcome(id, moved, recycled, failures));
    }

    public IReadOnlyList<TidyHistoryItem> History() => !Directory.Exists(paths.JournalFolder)
        ? []
        :
        [
            .. Directory.GetFiles(paths.JournalFolder)
                .Select(file => (Id: Path.GetFileName(file), Lines: Read(file)))
                .Where(journal => journal.Lines is [{ Kind: "root" }, ..])
                .OrderByDescending(journal => journal.Id, StringComparer.Ordinal)
                .Select(journal => new TidyHistoryItem(
                    journal.Id,
                    journal.Lines[0].From,
                    journal.Lines[0].Time,
                    journal.Lines.Count(line => line.Kind == "move"),
                    journal.Lines.Count(line => line.Kind == "bin"),
                    journal.Lines.Any(line => line.Kind == "undone"))),
        ];

    public Task<UndoOutcome> UndoAsync(string journalId, CancellationToken cancellationToken = default)
    {
        if (History().All(item => item.JournalId != journalId || item.Undone))
        {
            return Task.FromResult(new UndoOutcome(0, []));
        }

        var failures = new List<TidyFailure>();
        var restored = 0;
        foreach (var line in Read(Path.Combine(paths.JournalFolder, journalId)).Where(line => line.Kind == "move").Reverse())
        {
            if (!File.Exists(LongPath.Of(line.To)))
            {
                if (!File.Exists(LongPath.Of(line.From)))
                {
                    failures.Add(new TidyFailure(line.To, "Filen er der ikke længere."));
                }

                continue;
            }

            try
            {
                files.Move(line.To, FreeName(line.From));
                restored++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                failures.Add(new TidyFailure(line.To, e.Message));
            }
        }

        Append(journalId, new Line("undone", "", "", DateTime.UtcNow));
        return Task.FromResult(new UndoOutcome(restored, failures));
    }

    private string? Refusal(string root)
    {
        root = Real(root);
        string[] whole =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Real(paths.Root),
            .. refuseTemp ? [Path.TrimEndingDirectorySeparator(Path.GetTempPath())] : Array.Empty<string>(),
        ];
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] exact =
        [
            profile,
            Path.GetDirectoryName(profile)!,
            Path.Combine(profile, "AppData"),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        ];
        if (!Directory.Exists(root))
        {
            return "Mappen findes ikke.";
        }

        if (Path.GetPathRoot(root) is { } drive && Path.TrimEndingDirectorySeparator(drive) == Path.TrimEndingDirectorySeparator(root))
        {
            return "Et helt drev kan ikke ryddes op.";
        }

        if (exact.Contains(root, StringComparer.OrdinalIgnoreCase) || whole.Any(folder => (root + "\\").StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)))
        {
            return "Mappen hører til Windows eller programmerne.";
        }

        for (var folder = root; folder is not null && !string.Equals(folder, profile, StringComparison.OrdinalIgnoreCase); folder = Path.GetDirectoryName(folder))
        {
            if (Path.Exists(Path.Combine(folder, ".git")) || ProjectFiles.Any(pattern => Directory.EnumerateFiles(folder, pattern).Any()))
            {
                return "Mappen er et projekt med kode.";
            }
        }

        return null;
    }

    /// <summary>The path with short names written out and links followed.</summary>
    private static string Real(string path)
    {
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            path = path[4..];
        }

        var parts = path.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var result = parts[0] + "\\";
        foreach (var part in parts.Skip(1))
        {
            var entry = new DirectoryInfo(result).Exists ? new DirectoryInfo(result).EnumerateDirectories(part).FirstOrDefault() : null;
            result = entry?.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? entry?.FullName ?? Path.Combine(result, part);
        }

        return result;
    }

    private static bool IsFolderName(string name) =>
        name.Length is > 0 and <= 100 && name.Trim() == name && !name.EndsWith('.') && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !DeviceName().IsMatch(name);

    private static string FreeName(string path)
    {
        for (var number = 2; Path.Exists(LongPath.Of(path)); number++)
        {
            path = Path.Combine(Path.GetDirectoryName(path)!, $"{NumberAtEnd().Replace(Path.GetFileNameWithoutExtension(path), "")} ({number}){Path.GetExtension(path)}");
        }

        return path;
    }

    private void Append(string id, Line line)
    {
        Directory.CreateDirectory(paths.JournalFolder);
        using var stream = new FileStream(Path.Combine(paths.JournalFolder, id), FileMode.Append);
        stream.Write(JsonSerializer.SerializeToUtf8Bytes(line));
        stream.Write("\n"u8);
        stream.Flush(flushToDisk: true);
    }

    private static List<Line> Read(string file)
    {
        var lines = new List<Line>();
        foreach (var line in File.ReadLines(file))
        {
            try
            {
                lines.Add(JsonSerializer.Deserialize<Line>(line)!);
            }
            catch (JsonException)
            {
                break; // The program died while it wrote this line, so the move it is about never began.
            }
        }

        return lines;
    }

    [GeneratedRegex(@"^(CON|PRN|AUX|NUL|COM.|LPT.)(\..*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex DeviceName();

    [GeneratedRegex(@" \(\d+\)$")]
    private static partial Regex NumberAtEnd();
}
