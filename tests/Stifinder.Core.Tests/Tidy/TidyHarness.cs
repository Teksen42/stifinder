using System.Diagnostics;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Core.Tidy;

namespace Stifinder.Core.Tests.Tidy;

/// <summary>A messy folder of its own, with real files, a pretend Recycle Bin and a pretend Claude.</summary>
internal sealed class TidyHarness : IDisposable
{
    public static readonly DateTime Now = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

    private TidyService? _service;

    public TidyHarness(string rootName = "Overførsler")
    {
        Root = Temp.Combine(rootName);
        Directory.CreateDirectory(Root);
        Paths = new AppPaths(Temp.Combine("data"));
        Files = new FakeOperations(Temp.Combine("papirkurv"));
        Places = new ProtectedPlaces([new(Paths.Root, "Stifinders egne data")], [new(Temp.Path, "Din brugermappe")], [Root]);
    }

    public TempFolder Temp { get; } = new();

    public string Root { get; }

    public AppPaths Paths { get; }

    public FakeOperations Files { get; }

    public FakeAssistant Assistant { get; } = new();

    public AppSettings Settings { get; set; } = new();

    public ProtectedPlaces Places { get; set; }

    public TidyService Service => _service ??= NewService();

    /// <summary>As after a restart of the program.</summary>
    public TidyService NewService(Func<string, FileMode, FileAccess, FileStream>? openJournal = null) =>
        new(Paths, Files, Assistant, () => Settings, new FixedTime(Now), Places) { OpenJournal = openJournal ?? JournalFile.Open };

    /// <summary>A file with content of its own that was last changed some days ago.</summary>
    public string Add(string name, double daysOld = 10, string? content = null)
    {
        var path = Path.Combine(Root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content ?? "indhold af " + name);
        File.SetLastWriteTimeUtc(path, Now.AddDays(-daysOld));
        return path;
    }

    public void AddAll(params string[] names)
    {
        foreach (var name in names)
        {
            Add(name);
        }
    }

    public string Folder(string name)
    {
        var path = Path.Combine(Root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>A junction, because a symbolic link takes administrator rights.</summary>
    public string Junction(string name, string target)
    {
        var path = Path.Combine(Root, name);
        Directory.CreateDirectory(target);
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{path}\" \"{target}\"") { CreateNoWindow = true, RedirectStandardOutput = true })!;
        process.WaitForExit();
        Assert.True(Directory.Exists(path));
        return path;
    }

    public Task<TidyPlan> Plan(bool useAi = false) => Service.PlanAsync(Root, useAi, TestContext.Current.CancellationToken);

    public Task<TidyOutcome> Execute(IEnumerable<TidyItem> items, IProgress<int>? progress = null) =>
        Service.ExecuteAsync(Root, [.. items], progress, TestContext.Current.CancellationToken);

    public Task<UndoOutcome> Undo(string id) => Service.UndoAsync(id, TestContext.Current.CancellationToken);

    /// <summary>Everything below the root as relative paths, folders with a backslash at the end.</summary>
    public string[] Tree() =>
    [
        .. new DirectoryInfo(Root).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
            .Select(entry => Path.GetRelativePath(Root, entry.FullName) + (entry is DirectoryInfo ? "\\" : ""))
            .Order(StringComparer.Ordinal),
    ];

    public void Dispose() => Temp.Dispose();
}

/// <summary>Real moves inside the test folder. The Recycle Bin is just another folder.</summary>
internal sealed class FakeOperations(string bin) : IFileOperations
{
    public List<string> Moves { get; } = [];

    public List<string> Recycled { get; } = [];

    /// <summary>Runs before a file is moved, for example to make it fail.</summary>
    public Action<string, string>? BeforeMove { get; set; }

    public Action<string>? BeforeRecycle { get; set; }

    public void Move(string source, string destination)
    {
        BeforeMove?.Invoke(source, destination);
        File.Move(source, destination, overwrite: false);
        Moves.Add(destination);
    }

    public void Recycle(string path)
    {
        BeforeRecycle?.Invoke(path);
        Directory.CreateDirectory(bin);
        File.Move(path, Path.Combine(bin, Guid.NewGuid().ToString("N")));
        Recycled.Add(path);
    }
}

internal sealed class FakeAssistant : IAssistant
{
    public bool IsReady { get; set; } = true;

    public List<(string Folder, IReadOnlyList<TidyFile> Files, IReadOnlyList<string> Existing)> Asked { get; } = [];

    public Func<IReadOnlyList<TidyFile>, IReadOnlyList<string>, TidySuggestion> Answer { get; set; } = (_, _) => new([], "");

    public Task<TidySuggestion> SuggestTidyAsync(string folderName, IReadOnlyList<TidyFile> files, IReadOnlyList<string> existingFolders, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Asked.Add((folderName, files, existingFolders));
        return Task.FromResult(Answer(files, existingFolders));
    }

    public Task<Interpretation> InterpretAsync(string question, DateOnly today, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<RankedAnswer> RankAsync(string question, IReadOnlyList<RankCandidate> candidates, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task TestAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

internal sealed class FixedTime(DateTime utc) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(utc);
}

internal static class PlanExtensions
{
    /// <summary>File name to folder for everything the plan wants to move.</summary>
    public static Dictionary<string, string> Moves(this TidyPlan plan) => plan.Items
        .Where(item => item.Action == TidyAction.Move)
        .ToDictionary(item => Path.GetFileName(item.SourcePath), item => item.TargetFolder!);

    public static string[] ToBin(this TidyPlan plan) =>
        [.. plan.Items.Where(item => item.Action == TidyAction.Recycle).Select(item => Path.GetFileName(item.SourcePath)).Order(StringComparer.Ordinal)];
}
