using System.Diagnostics;
using System.Text.Json;
using Stifinder.Core;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Safety.Tests.Subjects;

namespace Stifinder.Safety.Tests.Support;

public enum CrashPoint
{
    BeforeTheMove,

    /// <summary>The file has been moved, but the program has not heard about it yet.</summary>
    AfterTheMove,
}

/// <summary>What the indexer had when it was done, and the most memory it used on the way.</summary>
public sealed record IndexReport(IReadOnlyList<IndexedFile> Files, long PeakMegabytes)
{
    public IndexedFile? Named(string name) => Files.FirstOrDefault(file => string.Equals(file.Name, name, StringComparison.Ordinal));
}

public sealed record IndexedFile(string Name, long Size, ContentState State, string? Text);

/// <summary>Jobs that run in a process of their own.</summary>
public static class Child
{
    public const string Argument = "--barn";

    /// <summary>More than any real folder needs, and little enough that a bomb hurts the test and not the computer.</summary>
    private const string MemoryLimit = "0x60000000";

    private const int TextLimit = 2000;

    public static async Task<IndexReport> IndexAsync(Sandbox box, TimeSpan limit)
    {
        var report = Path.Combine(box.Path, "rapport.json");
        var (code, output) = await StartAsync(["indekser", box.Root, box.Data.Root, report], limit);
        Assert.True(code == 0 && File.Exists(report), $"Indekseringen gik ned med kode {code}: {output}");
        return JsonSerializer.Deserialize<IndexReport>(await File.ReadAllTextAsync(report))!;
    }

    /// <summary>Moves everything directly in the root to <paramref name="target"/> and is killed at the given move.</summary>
    public static Task CrashWhileTidyingAsync(Sandbox box, string target, CrashPoint point, int move) =>
        CrashAsync(["ryd-op", box.Root, box.Data.Root, box.Bin, target, point.ToString(), $"{move}"]);

    /// <summary>Undoes the newest tidy-up and is killed at the given move.</summary>
    public static Task CrashWhileUndoingAsync(Sandbox box, CrashPoint point, int move) =>
        CrashAsync(["fortryd", box.Root, box.Data.Root, box.Bin, "", point.ToString(), $"{move}"]);

    public static async Task<int> RunAsync(string[] job)
    {
        switch (job)
        {
            case ["indekser", var folder, var data, var report]:
                await IndexAsync(folder, data, report);
                return 0;
            case [var what, var root, var data, var bin, var target, var point, var move]:
                await TidyAsync(what == "fortryd", root, data, bin, target, Enum.Parse<CrashPoint>(point), int.Parse(move, null));
                return 0;
            default:
                return 2;
        }
    }

    private static async Task IndexAsync(string folder, string data, string report)
    {
        var settings = new AppSettings { IndexedFolders = [folder] };
        List<IndexedFile> files;
        await using (var index = Subject.Current.Indexer(new AppPaths(data), () => settings))
        {
            await index.StartAsync();
            await index.WaitForIdleAsync();
            files =
            [
                .. index.Snapshot().Where(entry => !entry.IsFolder).Select(entry =>
                    new IndexedFile(entry.Name, entry.Size, entry.Content, index.GetText(entry.Id) is { } text ? text[..Math.Min(text.Length, TextLimit)] : null)),
            ];
        }

        using var self = Process.GetCurrentProcess();
        await File.WriteAllTextAsync(report, JsonSerializer.Serialize(new IndexReport(files, self.PeakWorkingSet64 / (1024 * 1024))));
    }

    private static async Task TidyAsync(bool undo, string root, string data, string bin, string target, CrashPoint point, int move)
    {
        var files = new PretendFiles(bin);
        if (point == CrashPoint.BeforeTheMove)
        {
            files.Before = Crash;
        }
        else
        {
            files.After = Crash;
        }

        var tidy = Subject.Current.Tidy(new AppPaths(data), files, new RecordingAssistant { IsReady = false }, Path.GetDirectoryName(root)!);
        if (undo)
        {
            await tidy.UndoAsync(tidy.History()[0].JournalId);
        }
        else
        {
            await tidy.ExecuteAsync(root, [.. Directory.GetFiles(root).Order(StringComparer.Ordinal).Select(file => new TidyItem(file, TidyAction.Move, target, "", true))]);
        }

        void Crash(Change change)
        {
            if (change.Number == move)
            {
                using var self = Process.GetCurrentProcess();
                self.Kill();
                Thread.Sleep(Timeout.Infinite);
            }
        }
    }

    private static async Task CrashAsync(string[] job)
    {
        var (code, output) = await StartAsync(job, TimeSpan.FromSeconds(60));
        Assert.True(code == -1, $"Processen skulle være slået ihjel undervejs, men sluttede med kode {code}: {output}");
    }

    private static async Task<(int Code, string Output)> StartAsync(string[] job, TimeSpan limit)
    {
        var start = new ProcessStartInfo(Path.ChangeExtension(typeof(Child).Assembly.Location, ".exe"))
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add(Argument);
        foreach (var argument in job)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["DOTNET_GCHeapHardLimit"] = MemoryLimit;
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        patience.CancelAfter(limit);
        try
        {
            await process.WaitForExitAsync(patience.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"Ikke færdig efter {limit.TotalSeconds:0} sekunder.");
        }

        var text = await errors + await output;
        return (process.ExitCode, text.Length > 1500 ? text[..1500] : text);
    }
}
