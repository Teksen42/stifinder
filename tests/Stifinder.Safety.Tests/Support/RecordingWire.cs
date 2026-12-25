using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Stifinder.Safety.Tests.Support;

/// <summary>Stands where the network would be: keeps every request, and answers with the same thing each time.</summary>
public sealed class RecordingWire(HttpStatusCode status = HttpStatusCode.BadRequest, string answer = "{}") : HttpMessageHandler
{
    private readonly ConcurrentQueue<Request> _requests = new();

    public sealed record Request(Uri Address, string Headers, string Body);

    public IReadOnlyCollection<Request> Requests => _requests;

    /// <summary>Every text in the requests, as Claude would read it: unpacked from the JSON, whatever characters were escaped.</summary>
    public IReadOnlyList<string> Texts =>
        [.. _requests.SelectMany(request => request.Body.Length == 0 ? [] : Strings(JsonDocument.Parse(request.Body).RootElement))];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        _requests.Enqueue(new Request(request.RequestUri!, request.Headers.ToString(), body));
        return new HttpResponseMessage(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
    }

    private static IEnumerable<string> Strings(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => [element.GetString()!],
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Strings),
        JsonValueKind.Object => element.EnumerateObject().SelectMany(property => Strings(property.Value).Prepend(property.Name)),
        _ => [],
    };
}
