using System.Text.Json;
using Stifinder.Core.Model;
using Stifinder.Core.Tests;

namespace Stifinder.Cli.Tests;

public sealed class TidyCommandTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeServices _services;
    private readonly string _folder;
    private readonly TidyItem _move;
    private readonly TidyItem _recycle;
    private readonly TidyItem _unselected;

    public TidyCommandTests()
    {
        _services = new FakeServices(_temp.Combine("data"));
        _folder = _temp.Combine("rod");
        Directory.CreateDirectory(_folder);
        _move = new(Path.Combine(_folder, "faktura.pdf"), TidyAction.Move, "Fakturaer", "Navnet siger faktura", true);
        _recycle = new(Path.Combine(_folder, "opsætning.exe"), TidyAction.Recycle, null, "Gammelt installationsprogram", true);
        _unselected = new(Path.Combine(_folder, "ukendt.dat"), TidyAction.Move, "Andet", "Usikkert", false);
        _services.Tidy.Plan = new(_folder, [_move, _recycle, _unselected], false, "Tre forslag", null, null);
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task The_plan_is_shown_and_nothing_is_done()
    {
        var run = await CliRun.Of(_services, "ryd-op", _folder);

        Assert.Equal(0, run.Code);
        Assert.Contains("faktura.pdf", run.Out, StringComparison.Ordinal);
        Assert.Contains("Fakturaer", run.Out, StringComparison.Ordinal);
        Assert.Contains("Papirkurv", run.Out, StringComparison.Ordinal);
        Assert.Contains("Navnet siger faktura", run.Out, StringComparison.Ordinal);
        Assert.Contains("--udfoer", run.Out, StringComparison.Ordinal);
        Assert.Null(_services.Tidy.Executed);
        Assert.Equal(_folder, _services.Tidy.PlannedFolder);
    }

    [Theory]
    [InlineData("ja")]
    [InlineData(" JA ")]
    public async Task A_typed_yes_carries_out_the_selected_items(string typed)
    {
        var run = await new CliRun.Setup(_services) { Typed = typed }.Run("ryd-op", _folder, "--udfoer");

        Assert.Equal(0, run.Code);
        Assert.Equal([_move, _recycle], _services.Tidy.Executed);
        Assert.Contains("stifinder-cli fortryd 20261225-1200", run.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_way_back_works_with_another_data_folder_too()
    {
        var run = await new CliRun.Setup(_services) { Typed = "ja" }.Run("ryd-op", _folder, "--udfoer", "--data", @"C:\prøve");

        Assert.Contains("stifinder-cli fortryd 20261225-1200 --data \"C:\\prøve\"", run.Out, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("j")]
    [InlineData("nej")]
    [InlineData("ja tak")]
    public async Task Anything_else_than_yes_does_nothing(string typed)
    {
        var run = await new CliRun.Setup(_services) { Typed = typed }.Run("ryd-op", _folder, "--udfoer");

        Assert.Equal(1, run.Code);
        Assert.Null(_services.Tidy.Executed);
        Assert.Contains("Der er ikke flyttet noget", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_yes_from_a_file_or_another_program_does_not_count()
    {
        var run = await new CliRun.Setup(_services) { Typed = "ja", InputIsTyped = false }.Run("ryd-op", _folder, "--udfoer");

        Assert.Equal(1, run.Code);
        Assert.Null(_services.Tidy.Executed);
    }

    [Fact]
    public async Task Claude_is_only_used_with_ai()
    {
        await CliRun.Of(_services, "ryd-op", _folder);
        Assert.False(_services.Tidy.AskedAi);
        Assert.False(_services.TidyAssistant!.IsReady);
        Assert.Equal(0, _services.AssistantsMade);

        await CliRun.Of(_services, "ryd-op", _folder, "--ai");
        Assert.True(_services.Tidy.AskedAi);
        Assert.Same(_services.Assistant, _services.TidyAssistant);
    }

    [Fact]
    public async Task A_refusal_says_why()
    {
        _services.Tidy.Plan = new(_folder, [], false, null, "Det er en mappe med kode.", null);

        var run = await new CliRun.Setup(_services) { Typed = "ja" }.Run("ryd-op", _folder, "--udfoer");

        Assert.Equal(1, run.Code);
        Assert.Contains("Det er en mappe med kode.", run.Error, StringComparison.Ordinal);
        Assert.Null(_services.Tidy.Executed);
    }

    [Fact]
    public async Task A_tidy_folder_is_fine()
    {
        _services.Tidy.Plan = new(_folder, [], false, null, null, null);

        var run = await new CliRun.Setup(_services) { Typed = "ja" }.Run("ryd-op", _folder, "--udfoer");

        Assert.Equal(0, run.Code);
        Assert.Null(_services.Tidy.Executed);
    }

    [Fact]
    public async Task A_missing_folder_is_an_error()
    {
        var run = await CliRun.Of(_services, "ryd-op", _temp.Combine("findes ikke"));

        Assert.Equal(1, run.Code);
        Assert.Null(_services.Tidy.PlannedFolder);
    }

    [Fact]
    public async Task What_went_wrong_is_listed()
    {
        _services.Tidy.Outcome = new("id7", 1, 0, [new(_recycle.SourcePath, "Filen er i brug.")]);

        var run = await new CliRun.Setup(_services) { Typed = "ja" }.Run("ryd-op", _folder, "--udfoer");

        Assert.Equal(1, run.Code);
        Assert.Contains("Filen er i brug.", run.Error, StringComparison.Ordinal);
        Assert.Contains("stifinder-cli fortryd id7", run.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Json_holds_the_plan_and_the_outcome_and_the_question_is_kept_out_of_it()
    {
        var run = await new CliRun.Setup(_services) { Typed = "ja" }.Run("ryd-op", _folder, "--udfoer", "--json");

        var json = JsonDocument.Parse(run.Out).RootElement;
        Assert.Equal(3, json.GetProperty("items").GetArrayLength());
        Assert.Equal("Recycle", json.GetProperty("items")[1].GetProperty("action").GetString());
        Assert.Equal("20261225-1200", json.GetProperty("outcome").GetProperty("journalId").GetString());
        Assert.Contains("faktura.pdf", run.Error, StringComparison.Ordinal); // the user still sees what is said yes to
    }

    [Fact]
    public async Task Undo_brings_the_files_back()
    {
        _services.Tidy.Undone = new(3, []);

        var run = await CliRun.Of(_services, "fortryd", "id7");

        Assert.Equal(0, run.Code);
        Assert.Equal("id7", _services.Tidy.UndoneId);
        Assert.Contains("3 filer", run.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Undo_that_leaves_something_behind_says_what()
    {
        _services.Tidy.Undone = new(0, [new(@"C:\x\y.pdf", "Filen er væk.")]);

        var run = await CliRun.Of(_services, "fortryd", "id7");

        Assert.Equal(1, run.Code);
        Assert.Contains("Filen er væk.", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Undo_needs_an_id() => Assert.Equal(2, (await CliRun.Of(_services, "fortryd")).Code);

    [Fact]
    public async Task The_history_shows_the_ids()
    {
        _services.Tidy.Items.AddRange(
        [
            new("id2", _folder, new DateTime(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc), 4, 1, false),
            new("id1", _folder, new DateTime(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc), 2, 0, true),
        ]);

        var run = await CliRun.Of(_services, "historik");
        var json = await CliRun.Of(_services, "historik", "--json");

        Assert.Equal(0, run.Code);
        Assert.Matches("id2.*24-12-2026", run.Out);
        Assert.Matches("id1.*fortrudt", run.Out);
        Assert.Equal("id2", JsonDocument.Parse(json.Out).RootElement[0].GetProperty("journalId").GetString());
    }

    [Fact]
    public async Task An_empty_history_is_fine() => Assert.Equal(0, (await CliRun.Of(_services, "historik")).Code);
}
