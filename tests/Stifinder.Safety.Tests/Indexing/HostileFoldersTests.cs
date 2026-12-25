using System.Diagnostics;
using System.Text;
using Stifinder.Core.Model;
using Stifinder.Fixtures;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Indexing;

/// <summary>Names and folders that do not behave, and folders that change while they are read.</summary>
public sealed class HostileFoldersTests : IDisposable
{
    private const string Word = "kontrolord";
    private readonly Sandbox _box = new();

    public static TheoryData<string> Reachable => [.. HostileNames.Reachable];

    public static TheoryData<int> Unreachable => [.. Enumerable.Range(0, HostileNames.Unreachable.Count)];

    public void Dispose() => _box.Dispose();

    [Theory]
    [MemberData(nameof(Reachable))]
    public async Task A_strange_name_is_in_the_index_as_it_is(string name)
    {
        HostileNames.Write(_box.Root, name, Word);

        await using var index = await IndexRun.CompleteAsync(_box);

        Assert.Equal([name], index.Snapshot().Where(file => !file.IsFolder).Select(file => file.Name));
    }

    [Theory]
    [MemberData(nameof(Reachable))]
    public async Task A_file_with_a_strange_name_is_read(string name)
    {
        HostileNames.Write(_box.Root, name, Word);

        await using var index = await IndexRun.CompleteAsync(_box);

        Assert.Single(index.SearchContent([Word]));
    }

    [Theory]
    [MemberData(nameof(Unreachable))]
    public async Task An_impossible_name_does_not_stop_the_others(int number)
    {
        HostileNames.Write(_box.Root, HostileNames.Unreachable[number], "umulig");
        _box.Write("ø efter.txt", Word);
        _box.Write("a før.txt", Word);

        await using var index = await IndexRun.CompleteAsync(_box);

        Assert.Equal(2, index.SearchContent([Word]).Count);
    }

    [Fact]
    public async Task Folders_that_lead_back_to_themselves_are_read_once()
    {
        _box.Write("a\\b\\fil.txt", Word);
        Junction.Create(_box.In("a\\b\\tilbage til start"), _box.Root);
        Junction.Create(_box.In("a\\en tur til"), _box.In("a"));
        Junction.Create(_box.In("sig selv"), _box.In("sig selv"));

        await using var index = await IndexRun.CompleteAsync(_box);

        Assert.Single(index.Snapshot(), file => file.Name == "fil.txt");
    }

    [Fact]
    public async Task A_hundred_folders_inside_each_other_are_read()
    {
        var path = LongPath.Of(_box.Root);
        for (var i = 0; i < 100; i++)
        {
            path = Path.Combine(path, $"mappe {i}");
        }

        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "dybt nede.txt"), Word);

        await using var index = await IndexRun.CompleteAsync(_box);

        Assert.Single(index.SearchContent([Word]));
    }

    [Fact]
    public async Task A_file_that_grows_while_it_is_read_does_not_keep_the_program_busy()
    {
        _box.Write("almindelig.txt", Word);
        var started = new TaskCompletionSource();
        var writer = Task.Run(async () =>
        {
            await using var log = new FileStream(_box.In("vokser.log"), FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            var line = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("en linje mere\n", 500)));
            for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(2);)
            {
                await log.WriteAsync(line);
                await log.FlushAsync();
                started.TrySetResult();
                await Task.Yield();
                if (log.Length > 50_000_000)
                {
                    break;
                }
            }
        }, TestContext.Current.CancellationToken);
        await started.Task;

        await using var index = await IndexRun.CompleteAsync(_box);
        await writer;
        await IndexRun.WaitAsync(index);

        Assert.Single(index.SearchContent([Word]));
    }

    [Fact]
    public async Task Folders_that_disappear_during_the_scan_do_not_stop_the_rest()
    {
        for (var i = 0; i < 200; i++)
        {
            _box.Write($"{i:D3} {(i % 2 == 0 ? "bliver" : "forsvinder")}\\fil.txt", Word);
        }

        var remove = Task.Run(() =>
        {
            foreach (var folder in Directory.GetDirectories(_box.Root, "*forsvinder"))
            {
                // The indexer may have a file open for a moment.
                for (var attempt = 0; attempt < 50 && Directory.Exists(folder); attempt++)
                {
                    try
                    {
                        Directory.Delete(folder, recursive: true);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        Thread.Sleep(10);
                    }
                }
            }
        }, TestContext.Current.CancellationToken);

        await using var index = await IndexRun.CompleteAsync(_box);
        await remove;

        Assert.Equal(100, index.Snapshot().Count(file => file.Path.Contains("bliver", StringComparison.Ordinal) && !file.IsFolder && file.Content == ContentState.Indexed));
    }

    [Fact]
    public async Task A_folder_on_the_list_that_does_not_exist_does_not_stop_the_program()
    {
        Directory.Delete(_box.Root);

        await using var index = await IndexRun.CompleteAsync(_box);

        Assert.DoesNotContain(index.Snapshot(), file => !file.IsFolder);
    }

    [Fact]
    public async Task A_ruined_index_is_built_again()
    {
        _box.Write("almindelig.txt", Word);
        HostileFiles.Noise(_box.Data.IndexDatabase, 100_000, 5);

        await using var index = await IndexRun.CompleteAsync(_box);

        Assert.Single(index.SearchContent([Word]));
    }
}
