using System.Net;
using System.Text;
using System.Text.Json;
using Stifinder.Core.Model;

namespace Stifinder.Core.Tests.Ai;

/// <summary>Stands in for the network. Answers with the JSON shapes the API documents and keeps what was sent.</summary>
internal sealed class FakeClaude : HttpMessageHandler
{
    private readonly Queue<Func<CancellationToken, Task<HttpResponseMessage>>> _answers = new();

    public List<string> Bodies { get; } = [];

    public List<Uri?> Addresses { get; } = [];

    public List<string> Headers { get; } = [];

    public JsonElement Body(int index = 0) => JsonDocument.Parse(Bodies[index]).RootElement;

    /// <summary>System prompt and user text of a request as one string.</summary>
    public string Prompt(int index = 0)
    {
        var body = Body(index);
        return Flatten(body.GetProperty("system")) + "\n" + Flatten(body.GetProperty("messages"));
    }

    public string UserText(int index = 0) => Flatten(Body(index).GetProperty("messages"));

    public FakeClaude Answers(string json, string stopReason = "end_turn")
    {
        // Thinking comes first, as it does when the model thinks, and with empty text, as the API sends it by default.
        var message = new
        {
            id = "msg_test",
            type = "message",
            role = "assistant",
            model = "claude-haiku-5-5",
            content = new object[]
            {
                new { type = "thinking", thinking = "", signature = "c2ln" },
                new { type = "text", text = json },
            },
            stop_reason = stopReason,
            stop_sequence = (string?)null,
            usage = new { input_tokens = 100, output_tokens = 50 },
        };
        return Responds(HttpStatusCode.OK, JsonSerializer.Serialize(message));
    }

    public FakeClaude StopsWith(string stopReason)
    {
        var message = new
        {
            id = "msg_test",
            type = "message",
            role = "assistant",
            model = "claude-haiku-5-5",
            content = Array.Empty<object>(),
            stop_reason = stopReason,
            stop_sequence = (string?)null,
            usage = new { input_tokens = 100, output_tokens = 0 },
        };
        return Responds(HttpStatusCode.OK, JsonSerializer.Serialize(message));
    }

    public FakeClaude Fails(int status, string type, string message, string? errorCode = null)
    {
        object error = errorCode is null
            ? new { type, message }
            : new { type, message, details = new { error_code = errorCode } };
        return Responds((HttpStatusCode)status, JsonSerializer.Serialize(new { type = "error", error, request_id = "req_test" }));
    }

    public FakeClaude Throws(Exception exception)
    {
        _answers.Enqueue(_ => Task.FromException<HttpResponseMessage>(exception));
        return this;
    }

    public FakeClaude NeverAnswers()
    {
        _answers.Enqueue(async cancellation =>
        {
            await Task.Delay(Timeout.Infinite, cancellation);
            throw new InvalidOperationException();
        });
        return this;
    }

    public FakeClaude Responds(HttpStatusCode status, string body)
    {
        _answers.Enqueue(_ => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        }));
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Addresses.Add(request.RequestUri);
        Headers.Add(request.Headers.ToString());
        Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
        return _answers.Count == 0
            ? throw new InvalidOperationException("The test did not expect another request.")
            : await _answers.Dequeue()(cancellationToken);
    }

    private static string Flatten(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString()!,
        JsonValueKind.Array => string.Join('\n', element.EnumerateArray().Select(Flatten)),
        JsonValueKind.Object when element.TryGetProperty("content", out var content) => Flatten(content),
        JsonValueKind.Object when element.TryGetProperty("text", out var text) => Flatten(text),
        _ => "",
    };
}

internal sealed class FakeKeys(string? key) : IKeyStore
{
    public bool HasKey => key is not null;

    public string? Hint => key?[^4..];

    public void Save(string key) => throw new NotSupportedException();

    public void Remove() => throw new NotSupportedException();

    public string? Read() => key;
}
