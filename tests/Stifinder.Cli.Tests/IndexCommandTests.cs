using System.Text.Json;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Core.Tests;

namespace Stifinder.Cli.Tests;

public sealed class IndexCommandTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeServices _services;
    private readonly string _folder;

    public IndexCommandTests()
    {
        _services = new FakeServices(_temp.Combine("data"));
        _folder = _temp.Combine("mine filer");
        Directory.CreateDirectory(_folder);
        _services.Settings.Save(new AppSettings { IndexedFolders = [_folder] });
        _services.Index.FoundByScan.AddRange(
        [
            FakeServices.File(1, @"C:\a\hemmelig plan.pdf"),
            FakeServices.File(2, @"C:\a\b.pdf", ContentState.Failed),
            FakeServices.File(3, @"C:\a\c.docx", ContentState.CloudOnly),
            FakeServices.File(4, @"C:\a\d.png", ContentState.Pending),
            FakeServices.File(5, @"C:\a", ContentState.NotApplicable, FileKind.Folder),
        ]);
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task The_summary_counts_files_kinds_and_states_and_names_nothing()
    {
        await File.WriteAllBytesAsync(_services.Paths.IndexDatabase, new byte[3 * 1024 * 1024], TestContext.Current.CancellationToken);

        var run = await CliRun.Of(_services, "indeks");

        Assert.Equal(0, run.Code);
        Assert.Matches(@"Filer\s+4", run.Out);
        Assert.Matches(@"Mapper\s+1", run.Out);
        Assert.Matches(@"PDF\s+2", run.Out);
        Assert.Matches(@"Kunne ikke læses\s+1", run.Out);
        Assert.Matches(@"Kun i skyen\s+1", run.Out);
        Assert.Matches(@"Database\s+3,0 MB", run.Out);
        Assert.DoesNotContain("hemmelig", run.Out + run.Error, StringComparison.OrdinalIgnoreCase);
        Assert.True(_services.Index.Disposed);
    }

    [Fact]
    public async Task Without_vent_it_ends_when_the_names_are_found()
    {
        _services.Index.FinishesByItself = false;

        var run = await CliRun.Of(_services, "indeks");

        Assert.Equal(0, run.Code);
        Assert.Contains("--vent", run.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task It_says_so_when_there_was_no_scan_because_the_window_keeps_the_index()
    {
        _services.Index.ScanEnds = false;

        var run = await CliRun.Of(_services, "indeks", "--vent");

        Assert.Equal(1, run.Code);
        Assert.Contains("vinduet", run.Error, StringComparison.Ordinal);
        Assert.Matches(@"Filer\s+4", run.Out);
    }

    [Fact]
    public async Task With_vent_it_waits_for_the_text_too()
    {
        _services.Index.FinishesByItself = false;

        var running = CliRun.Of(_services, "indeks", "--vent");
        await Task.Delay(700, TestContext.Current.CancellationToken);
        Assert.False(running.IsCompleted);
        _services.Index.Finish();

        Assert.Equal(0, (await running).Code);
    }

    [Fact]
    public async Task Uden_ocr_applies_to_this_run_only()
    {
        await CliRun.Of(_services, "indeks", "--uden-ocr");

        Assert.False(_services.IndexSettings!.ReadTextInImages);
        Assert.Equal([_folder], _services.IndexSettings.IndexedFolders);
        Assert.True(_services.Settings.Load().ReadTextInImages);
    }

    [Fact]
    public async Task Chosen_folders_get_an_index_of_their_own_so_the_window_keeps_its()
    {
        var other = _temp.Combine("andre filer");
        Directory.CreateDirectory(other);
        var trial = new FakeServices(_temp.Combine(@"data\proeve"));
        var setup = new CliRun.Setup(_services) { Open = folder => folder is null ? _services : trial };

        var run = await setup.Run("indeks", "--mappe", other, "--uden-ocr");

        Assert.Equal(0, run.Code);
        Assert.Equal([null, _temp.Combine(@"data\proeve")], setup.Opened);
        Assert.False(_services.Index.Started);
        Assert.Equal([_folder], _services.Settings.Load().IndexedFolders);
        Assert.Equal([other], trial.IndexSettings!.IndexedFolders);
        Assert.Equal([other], trial.Settings.Load().IndexedFolders); // so find --data searches the same folders
        Assert.False(trial.Settings.Load().ReadTextInImages);
        Assert.Contains($"--data \"{_temp.Combine(@"data\proeve")}\"", run.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Chosen_folders_are_kept_in_the_data_folder_the_user_has_chosen()
    {
        var setup = new CliRun.Setup(_services) { DataFolder = _services.Paths.Root };

        var run = await setup.Run("indeks", "--mappe", _temp.Path);

        Assert.Equal(0, run.Code);
        Assert.Equal([null], setup.Opened);
        Assert.Equal([_temp.Path], _services.Settings.Load().IndexedFolders);
    }

    [Fact]
    public async Task Data_cannot_point_at_stifinders_own_folder_when_folders_are_chosen()
    {
        var run = await CliRun.Of(_services, "indeks", "--mappe", _temp.Path, "--data", _services.Paths.Root);

        Assert.Equal(2, run.Code);
        Assert.Equal([_folder], _services.Settings.Load().IndexedFolders);
    }

    [Fact]
    public async Task A_folder_that_is_not_there_stops_before_anything_is_changed()
    {
        var run = await CliRun.Of(_services, "indeks", "--mappe", _temp.Combine("findes ikke"));

        Assert.Equal(1, run.Code);
        Assert.Contains("findes ikke", run.Error, StringComparison.Ordinal);
        Assert.False(_services.Index.Started);
    }

    [Fact]
    public async Task Json_has_the_same_numbers()
    {
        var run = await CliRun.Of(_services, "indeks", "--json");

        var json = JsonDocument.Parse(run.Out).RootElement;
        Assert.Equal(4, json.GetProperty("files").GetInt32());
        Assert.Equal(2, json.GetProperty("kinds").GetProperty("Pdf").GetInt32());
        Assert.Equal(1, json.GetProperty("states").GetProperty("CloudOnly").GetInt32());
    }
}
