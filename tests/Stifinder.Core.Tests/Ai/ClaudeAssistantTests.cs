using System.Net;
using System.Text.Json;
using Stifinder.Core.Ai;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.Core.Tests.Ai;

/// <summary>What every request and every answer has in common. Nothing here reaches the network.</summary>
public sealed class ClaudeAssistantTests : IDisposable
{
    internal const string Key = "sk-ant-api03-opdigtet-noegle-til-test-0000000000-WXYZ";
    private const string EmptyInterpretation = """{"groups":[],"kinds":[],"extensions":[],"from":null,"to":null,"folder":null,"sort":"relevance"}""";
    private static readonly DateOnly Today = new(2026, 12, 25);
    private static readonly string[] Forbidden =
        ["temperature", "top_p", "top_k", "tool_choice", "tools", "stop_sequences", "fallbacks", "stream"];

    private readonly FakeClaude _claude = new();
    private AppSettings _settings = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _claude.Dispose();

    private ClaudeAssistant Assistant(string? key = Key, string? environmentKey = null, TimeSpan? timeLimit = null, bool keyFromEnvironmentToo = false) =>
        new(new FakeKeys(key), () => _settings, _claude, () => environmentKey, timeLimit, keyFromEnvironmentToo);

    [Fact]
    public void Ready_takes_both_the_switch_and_a_key()
    {
        Assert.True(Assistant().IsReady);
        Assert.False(Assistant(key: null).IsReady);
        Assert.False(Assistant(key: null, environmentKey: "sk-ant-fra-miljoeet").IsReady);
        Assert.False(Assistant(key: null, environmentKey: "  ", keyFromEnvironmentToo: true).IsReady);
        Assert.True(Assistant(key: null, environmentKey: "sk-ant-fra-miljoeet", keyFromEnvironmentToo: true).IsReady);

        _settings = _settings with { AiEnabled = false };
        Assert.False(Assistant().IsReady);
        Assert.False(Assistant(environmentKey: "sk-ant-fra-miljoeet", keyFromEnvironmentToo: true).IsReady);
    }

    [Fact]
    public async Task Without_a_key_nothing_is_sent()
    {
        var error = await Assert.ThrowsAsync<AssistantException>(() => Assistant(key: null, environmentKey: "sk-ant-fra-miljoeet").InterpretAsync("kontrakt", Today, Token));

        Assert.Equal(AssistantError.NoKey, error.Error);
        Assert.Empty(_claude.Bodies);
    }

    [Fact]
    public async Task When_the_user_has_switched_it_off_nothing_is_sent()
    {
        _settings = _settings with { AiEnabled = false };

        await Assert.ThrowsAsync<AssistantException>(() => Assistant().InterpretAsync("kontrakt", Today, Token));
        await Assert.ThrowsAsync<AssistantException>(() => Assistant().RankAsync("kontrakt", [new(1, "a", "b", FileKind.Pdf, Today, null)], Token));
        await Assert.ThrowsAsync<AssistantException>(() => Assistant().SuggestTidyAsync("Overførsler", [new("a.pdf", FileKind.Pdf, 1, Today)], [], Token));

        Assert.Empty(_claude.Bodies);
    }

    [Fact]
    public async Task The_saved_key_goes_before_the_one_in_the_environment()
    {
        _claude.Answers(EmptyInterpretation).Answers(EmptyInterpretation);

        await Assistant(environmentKey: "sk-ant-fra-miljoeet", keyFromEnvironmentToo: true).InterpretAsync("kontrakt", Today, Token);
        await Assistant(key: null, environmentKey: " sk-ant-fra-miljoeet ", keyFromEnvironmentToo: true).InterpretAsync("kontrakt", Today, Token);

        Assert.Contains(Key, _claude.Headers[0], StringComparison.Ordinal);
        Assert.Contains("sk-ant-fra-miljoeet", _claude.Headers[1], StringComparison.Ordinal);
        Assert.All(_claude.Addresses, address => Assert.Equal("https://api.anthropic.com/v1/messages", address!.GetLeftPart(UriPartial.Path)));
        Assert.All(_claude.Bodies, body => Assert.DoesNotContain("sk-ant-", body, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(AiModels.Haiku, AiModels.Haiku)]
    [InlineData(AiModels.Sonnet, AiModels.Sonnet)]
    [InlineData(AiModels.Opus, AiModels.Opus)]
    [InlineData("noget-fra-en-gammel-fil", AiModels.Default)]
    public async Task The_request_is_valid_for_every_model_the_user_can_pick(string chosen, string expected)
    {
        _settings = _settings with { AiModel = chosen };
        _claude.Answers(EmptyInterpretation).Answers("""{"order":[1],"best":1,"explanation":"x"}""").Answers("""{"folders":[],"summary":""}""").Answers("ok");
        var assistant = Assistant();

        await assistant.InterpretAsync("kontrakt", Today, Token);
        await assistant.RankAsync("kontrakt", [new(7, "a.pdf", "b", FileKind.Pdf, Today, null)], Token);
        await assistant.SuggestTidyAsync("Overførsler", [new("a.pdf", FileKind.Pdf, 1, Today)], [], Token);
        await assistant.TestAsync(Token);

        Assert.Equal(4, _claude.Bodies.Count);
        for (var i = 0; i < 4; i++)
        {
            var body = _claude.Body(i);
            Assert.Equal(expected, body.GetProperty("model").GetString());
            Assert.Equal("low", body.GetProperty("output_config").GetProperty("effort").GetString());
            Assert.InRange(body.GetProperty("max_tokens").GetInt32(), 100, 16000);
            Assert.All(Forbidden, field => Assert.False(body.TryGetProperty(field, out _), field));

            // Only Haiku can be told not to think, and only a search is in that much of a hurry.
            Assert.Equal(
                expected == AiModels.Haiku && i < 2 ? "disabled" : null,
                body.TryGetProperty("thinking", out var thinking) ? thinking.GetProperty("type").GetString() : null);

            var message = Assert.Single(body.GetProperty("messages").EnumerateArray().ToList());
            Assert.Equal("user", message.GetProperty("role").GetString());
        }

        for (var i = 0; i < 3; i++)
        {
            var format = _claude.Body(i).GetProperty("output_config").GetProperty("format");
            Assert.Equal("json_schema", format.GetProperty("type").GetString());
            AssertStrict(format.GetProperty("schema"));
        }
    }

    [Theory]
    [InlineData(401, "authentication_error", "invalid x-api-key", null, AssistantError.InvalidKey)]
    [InlineData(403, "permission_error", "no access", null, AssistantError.InvalidKey)]
    [InlineData(402, "billing_error", "payment required", null, AssistantError.NoCredit)]
    [InlineData(400, "invalid_request_error", "Your credit balance is too low to access the Anthropic API.", null, AssistantError.NoCredit)]
    [InlineData(429, "rate_limit_error", "spend limit", "enforced_spend_limit_reached", AssistantError.NoCredit)]
    [InlineData(429, "rate_limit_error", "slow down", null, AssistantError.RateLimited)]
    [InlineData(400, "invalid_request_error", "something is wrong with hemmelig.pdf", null, AssistantError.Other)]
    [InlineData(404, "not_found_error", "model: claude-x", null, AssistantError.Other)]
    [InlineData(413, "request_too_large", "too large", null, AssistantError.Other)]
    public async Task Errors_from_the_service_become_short_danish_messages(int status, string type, string message, string? code, AssistantError expected)
    {
        _claude.Fails(status, type, message, code);

        var error = await Assert.ThrowsAsync<AssistantException>(() => Assistant().InterpretAsync("kontrakt", Today, Token));

        Assert.Equal(expected, error.Error);
        Assert.InRange(error.Message.Length, 10, 140);
        Assert.DoesNotContain(message, error.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sk-ant-", error.ToString(), StringComparison.Ordinal);
        Assert.Single(_claude.Bodies);
    }

    [Theory]
    [InlineData(500, "api_error")]
    [InlineData(529, "overloaded_error")]
    public async Task A_busy_service_gets_one_more_try(int status, string type)
    {
        _claude.Fails(status, type, "try later").Answers(EmptyInterpretation);
        await Assistant().InterpretAsync("kontrakt", Today, Token);
        Assert.Equal(2, _claude.Bodies.Count);

        _claude.Fails(status, type, "try later").Fails(status, type, "try later");
        var error = await Assert.ThrowsAsync<AssistantException>(() => Assistant().InterpretAsync("kontrakt", Today, Token));
        Assert.Equal(AssistantError.Other, error.Error);
        Assert.Equal(4, _claude.Bodies.Count);
    }

    /// <summary>The numbers the service sends with each answer, also for an answer that could not be used.</summary>
    [Fact]
    public async Task What_it_costs_is_counted()
    {
        using var assistant = Assistant();
        Assert.Equal(new ClaudeUsage(0, 0, 0), assistant.Usage);

        _claude.Answers(EmptyInterpretation);
        await assistant.InterpretAsync("kontrakt", Today, Token);
        Assert.Equal(new ClaudeUsage(1, 100, 50), assistant.Usage);

        _claude.Fails(529, "overloaded_error", "try later").Answers("ikke json");
        await Assert.ThrowsAsync<AssistantException>(() => assistant.InterpretAsync("kontrakt", Today, Token));
        Assert.Equal(new ClaudeUsage(2, 200, 100), assistant.Usage);

        _claude.StopsWith("schema_enforcement_failed").Answers(EmptyInterpretation);
        await assistant.InterpretAsync("kontrakt", Today, Token);
        Assert.Equal(new ClaudeUsage(4, 400, 150), assistant.Usage);
    }

    [Fact]
    public async Task An_answer_that_does_not_say_what_it_cost_is_still_an_answer()
    {
        _claude.Responds(HttpStatusCode.OK, """
            {"id":"msg_test","type":"message","role":"assistant","model":"claude-haiku-5-5","stop_reason":"end_turn","stop_sequence":null,
             "content":[{"type":"text","text":"{\"groups\":[[\"kontrakt\"]],\"kinds\":[],\"extensions\":[],\"from\":null,\"to\":null,\"folder\":null,\"sort\":\"relevance\"}"}]}
            """);
        using var assistant = Assistant();

        Assert.Single((await assistant.InterpretAsync("kontrakt", Today, Token)).Groups);
        Assert.Equal(new ClaudeUsage(1, 0, 0), assistant.Usage);
    }

    [Fact]
    public async Task No_connection_is_offline()
    {
        _claude.Throws(new HttpRequestException("No such host is known."));

        var error = await Assert.ThrowsAsync<AssistantException>(() => Assistant().InterpretAsync("kontrakt", Today, Token));

        Assert.Equal(AssistantError.Offline, error.Error);
    }

    [Fact]
    public async Task An_answer_that_takes_too_long_is_given_up()
    {
        _claude.NeverAnswers();

        var error = await Assert.ThrowsAsync<AssistantException>(
            () => Assistant(timeLimit: TimeSpan.FromMilliseconds(100)).InterpretAsync("kontrakt", Today, Token));

        Assert.Equal(AssistantError.Offline, error.Error);
        Assert.Contains("tid", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task When_the_user_cancels_it_is_a_cancellation_and_not_an_error()
    {
        _claude.NeverAnswers();
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Assistant().InterpretAsync("kontrakt", Today, cancel.Token));
    }

    [Theory]
    [InlineData("refusal", AssistantError.Refused)]
    [InlineData("max_tokens", AssistantError.BadAnswer)]
    [InlineData("model_context_window_exceeded", AssistantError.BadAnswer)]
    [InlineData("pause_turn", AssistantError.BadAnswer)]
    [InlineData("noget_nyt", AssistantError.BadAnswer)]
    public async Task Only_a_finished_answer_is_read(string stopReason, AssistantError expected)
    {
        // The JSON is whole, so only the stop reason can tell that it must not be used.
        _claude.Answers(EmptyInterpretation, stopReason);

        var error = await Assert.ThrowsAsync<AssistantException>(() => Assistant().InterpretAsync("kontrakt", Today, Token));

        Assert.Equal(expected, error.Error);
        Assert.Single(_claude.Bodies);
    }

    [Fact]
    public async Task An_answer_that_missed_the_schema_is_asked_for_once_more()
    {
        _claude.StopsWith("schema_enforcement_failed").Answers(EmptyInterpretation);
        await Assistant().InterpretAsync("kontrakt", Today, Token);
        Assert.Equal(2, _claude.Bodies.Count);

        _claude.StopsWith("schema_enforcement_failed").StopsWith("schema_enforcement_failed");
        var error = await Assert.ThrowsAsync<AssistantException>(() => Assistant().InterpretAsync("kontrakt", Today, Token));
        Assert.Equal(AssistantError.BadAnswer, error.Error);
    }

    [Theory]
    [InlineData("ikke json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"groups":7}""")]
    public async Task An_answer_that_cannot_be_read_is_a_bad_answer(string text)
    {
        _claude.Answers(text);

        var error = await Assert.ThrowsAsync<AssistantException>(() => Assistant().InterpretAsync("kontrakt", Today, Token));

        Assert.Equal(AssistantError.BadAnswer, error.Error);
    }

    [Fact]
    public async Task A_page_from_a_proxy_is_a_bad_answer_and_not_a_crash()
    {
        _claude.Responds(HttpStatusCode.OK, "<html>Log ind på netværket</html>");

        var error = await Assert.ThrowsAsync<AssistantException>(() => Assistant().InterpretAsync("kontrakt", Today, Token));

        Assert.Equal(AssistantError.BadAnswer, error.Error);
    }

    /// <summary>The SDK can put prompts in its traces. A listener or a variable in the environment must not turn that on.</summary>
    [Fact]
    public async Task The_sdk_leaves_no_traces_of_what_was_asked()
    {
        var traces = new List<string>();
        using var listener = new System.Diagnostics.ActivityListener
        {
            ShouldListenTo = source => source.Name.Contains("Anthropic", StringComparison.OrdinalIgnoreCase),
            Sample = (ref System.Diagnostics.ActivityCreationOptions<System.Diagnostics.ActivityContext> _) => System.Diagnostics.ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = activity => traces.Add(activity.DisplayName),
        };
        System.Diagnostics.ActivitySource.AddActivityListener(listener);
        _claude.Answers(EmptyInterpretation);

        await Assistant().InterpretAsync("kontrakt", Today, Token);

        Assert.Empty(traces);
    }

    [Fact]
    public async Task The_key_test_is_one_tiny_request()
    {
        _settings = _settings with { AiEnabled = false }; // The key can be tested before the switch is turned on.
        _claude.Answers("ok", "max_tokens");

        await Assistant().TestAsync(Token);

        Assert.InRange(Assert.Single(_claude.Bodies).Length, 1, 400);
    }

    [Fact]
    public async Task The_key_test_tells_when_the_key_is_wrong()
    {
        _claude.Fails(401, "authentication_error", "invalid x-api-key");

        var error = await Assert.ThrowsAsync<AssistantException>(() => Assistant().TestAsync(Token));

        Assert.Equal(AssistantError.InvalidKey, error.Error);
    }

    /// <summary>Structured output wants every object closed and every property required, and only standard keywords.</summary>
    private static void AssertStrict(JsonElement schema)
    {
        string[] allowed = ["type", "properties", "required", "additionalProperties", "items", "enum", "description"];
        Assert.All(schema.EnumerateObject(), property => Assert.Contains(property.Name, allowed));
        if (schema.TryGetProperty("properties", out var properties))
        {
            Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
            Assert.Equal(
                properties.EnumerateObject().Select(property => property.Name).Order(),
                schema.GetProperty("required").EnumerateArray().Select(name => name.GetString()!).Order());
            Assert.All(properties.EnumerateObject(), property => AssertStrict(property.Value));
        }

        if (schema.TryGetProperty("items", out var items))
        {
            AssertStrict(items);
        }
    }
}
