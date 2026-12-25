using System.Diagnostics;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Tests.Readers;

public sealed class FolderScannerTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static CancellationToken None => TestContext.Current.CancellationToken;

    [Fact]
    public void Counts_files_sizes_and_finds_the_newest()
    {
        for (var i = 0; i < 8; i++)
        {
            var path = _folder.Write($"under{i % 2}/fil{i}.txt", new string('x', 100));
            File.SetLastWriteTime(path, new DateTime(2026, 1, 1 + i, 12, 0, 0, DateTimeKind.Local));
        }

        var summary = FolderScanner.Read(_folder.Path, 1000, TimeSpan.FromSeconds(20), None);

        Assert.Equal((8, 2, 800L), (summary.Files, summary.Folders, summary.Size));
        Assert.Equal(["fil7.txt", "fil6.txt", "fil5.txt", "fil4.txt", "fil3.txt"], summary.Newest.Select(file => file.Name));
        Assert.False(summary.IsCut);
    }

    [Fact]
    public void Stops_when_there_is_too_much()
    {
        for (var i = 0; i < 50; i++)
        {
            _folder.Write($"{i}.txt");
        }

        Assert.True(FolderScanner.Read(_folder.Path, 20, TimeSpan.FromSeconds(20), None).IsCut);
        Assert.True(FolderScanner.Read(_folder.Path, 1000, TimeSpan.Zero, None).IsCut);
        Assert.Throws<OperationCanceledException>(() => FolderScanner.Read(_folder.Path, 1000, TimeSpan.FromSeconds(20), new CancellationToken(canceled: true)));
    }

    [Fact]
    public void Does_not_follow_a_shortcut_folder_that_points_back()
    {
        _folder.Write("a/fil.txt", "x");
        using (var process = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", _folder.Combine("a\\tilbage"), _folder.Path]) { CreateNoWindow = true, RedirectStandardOutput = true })!)
        {
            process.WaitForExit();
        }

        Assert.True(Directory.Exists(_folder.Combine("a\\tilbage")));
        Assert.Equal(1, FolderScanner.Read(_folder.Path, 1000, TimeSpan.FromSeconds(20), None).Files);
    }

    [Fact]
    public void Cloud_only_folders_are_not_opened_and_cloud_only_files_are_counted()
    {
        File.SetAttributes(_folder.Write("sky.txt", "12345"), FileAttributes.Offline);
        _folder.Write("skymappe/skjult.txt", "1");
        File.SetAttributes(_folder.Combine("skymappe"), FileAttributes.Directory | FileAttributes.Offline);

        var summary = FolderScanner.Read(_folder.Path, 1000, TimeSpan.FromSeconds(20), None);

        Assert.Equal((1, 1, 1), (summary.Files, summary.Folders, summary.CloudOnlyFiles));
        Assert.True(summary.IsCut);
    }
}
