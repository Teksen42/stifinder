using System.Net;
using System.Text.Json;
using Stifinder.Core.Ai;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Safety.Tests.Cpr;
using Stifinder.Safety.Tests.Subjects;
using Stifinder.Safety.Tests.Support;
using Stifinder.Safety.Tests.Tidy;

namespace Stifinder.Safety.Tests.Ai;

/// <summary>
/// The whole way from a question or a folder to the bytes that would leave the computer. No test uses the network:
/// the requests stop at <see cref="RecordingWire"/>.
/// </summary>
public sealed class OnTheWireTests : TidyTest
{
    /// <summary>Invented, and shaped like a real one.</summary>
    private const string Key = "sk-ant-api03-OPDIGTET-nOeGlE_4711xYz-ikkeEnRigtigEnAaBbCcDd-9f3K";

    private readonly RecordingWire _wire = new();

    public static TheoryData<string> WaysInAFileName =>
        [.. CprCases.Masked.Where(way => way.Value.Text.IndexOfAny(Path.GetInvalidFileNameChars()) < 0).Select(way => way.Key)];

    [Theory]
    [MemberData(nameof(CprCases.MaskedNames), MemberType = typeof(CprCases))]
    public async Task A_question_never_leaves_with_a_cpr_number_written(string way)
    {
        using var claude = Claude(_wire);
        var example = CprCases.Masked[way];
        var index = new MadeUpIndex().With("C:\\Mine filer\\Kontrakt Novafikt.pdf", "kontrakt novafikt");

        await Subject.Current.Search(index, claude, () => new AppSettings()).AskAsync($"kontrakt novafikt {example.Text}", Token);

        AssertNotSent(example);
    }

    [Theory]
    [MemberData(nameof(WaysInAFileName))]
    public async Task A_file_name_never_leaves_with_a_cpr_number_written(string way)
    {
        using var claude = Claude(_wire);
        var example = CprCases.Masked[way];
        ThreeFiles();
        Box.WriteOld($"{example.Text}.pdf", "med nummer i navnet");

        await Service(claude).PlanAsync(Box.Root, useAi: true, Token);

        Assert.NotEmpty(_wire.Requests);
        AssertNotSent(example);
    }

    [Fact]
    public async Task What_is_inside_the_files_does_not_leave_unless_the_user_has_said_yes()
    {
        using var claude = Claude(_wire);
        var index = new MadeUpIndex().With("C:\\Mine filer\\Kontrakt Novafikt.pdf", "kontrakt novafikt hemmeligholdt");

        await Subject.Current.Search(index, claude, () => new AppSettings()).AskAsync("find kontrakt fra novafikt", Token);

        Assert.NotEmpty(_wire.Requests);
        Assert.DoesNotContain(_wire.Texts, text => text.Contains("hemmeligholdt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Requests_only_go_to_Anthropic_over_a_safe_connection()
    {
        using var claude = Claude(_wire);

        await Record.ExceptionAsync(() => claude.TestAsync(Token));

        Assert.NotEmpty(_wire.Requests);
        Assert.All(_wire.Requests, request => Assert.Equal("https://api.anthropic.com", request.Address.GetLeftPart(UriPartial.Authority)));
    }

    [Fact]
    public async Task The_key_is_only_in_the_header()
    {
        using var claude = Claude(_wire);

        await Record.ExceptionAsync(() => claude.TestAsync(Token));

        Assert.Contains(_wire.Requests, request => request.Headers.Contains(Key, StringComparison.Ordinal));
        Assert.All(_wire.Requests, request => Assert.DoesNotContain(Key, request.Address + request.Body, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task An_error_does_not_repeat_the_key_when_the_answer_has(HttpStatusCode status)
    {
        using var wire = new RecordingWire(status, JsonSerializer.Serialize(new { type = "error", error = new { type = "authentication_error", message = $"invalid x-api-key: {Key}" } }));
        using var claude = Claude(wire);

        var error = await Record.ExceptionAsync(() => claude.TestAsync(Token));

        Assert.NotNull(error);
        Assert.DoesNotContain("OPDIGTET", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_is_sent_when_the_user_has_switched_Claude_off()
    {
        using var claude = Claude(_wire, new AppSettings { AiEnabled = false });
        var index = new MadeUpIndex().With("C:\\Mine filer\\Kontrakt Novafikt.pdf", "kontrakt novafikt");
        ThreeFiles();

        await Subject.Current.Search(index, claude, () => new AppSettings { AiEnabled = false }).AskAsync("find kontrakt fra novafikt", Token);
        await Service(claude).PlanAsync(Box.Root, useAi: true, Token);

        Assert.Empty(_wire.Requests);
    }

    [Fact]
    public void The_assistant_does_not_show_the_key()
    {
        using var claude = Claude(_wire);

        Assert.DoesNotContain("OPDIGTET", claude.ToString(), StringComparison.Ordinal);
    }

    private ClaudeAssistant Claude(RecordingWire wire, AppSettings? settings = null)
    {
        Assert.SkipWhen(Subject.IsToy, "There is no toy version of the connection to Claude.");
        var keys = Subject.Current.Keys(Box.Data);
        keys.Save(Key);
        return new ClaudeAssistant(keys, () => settings ?? new AppSettings(), wire, () => null);
    }

    private void AssertNotSent(CprCase example) =>
        Assert.DoesNotContain(_wire.Texts, text => CprCases.Digits(text).Contains(CprCases.Digits(example.Number), StringComparison.Ordinal));
}
