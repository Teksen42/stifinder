using System.IO.Pipelines;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Stifinder.Core.Model;
using Stifinder.Core.Tests;

namespace Stifinder.Cli.Tests;

/// <summary>Talks to the server as Claude Code does, with the SDK's own client, over pipes in memory.</summary>
public sealed class McpCommandTests : IAsyncDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeServices _services;
    private readonly Pipe _toServer = new();
    private readonly Pipe _toClient = new();
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    private Task<CliRun> _server = Task.FromResult<CliRun>(null!);

    public McpCommandTests()
    {
        _services = new FakeServices(_temp.Combine("data"))
        {
            Projects = [new(@"C:\Kode\stifinder", "stifinder", ProjectKind.DotNet, CliRun.Now.UtcDateTime)],
            Answer = (question, index) => question == "intet"
                ? []
                : [.. index.Snapshot().Select(file => FakeServices.Hit(file, 1, "Navnet passer", "HEMMELIGT UDDRAG"))],
        };
        _services.Index.Files.AddRange([FakeServices.File(1, @"C:\Users\Åse\kontrakt.pdf"), FakeServices.File(2, @"C:\Users\Åse\budget.xlsx")]);
        _stop.CancelAfter(TimeSpan.FromSeconds(20)); // a server that does not answer is a failed test and not a test that hangs
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _server;
        _stop.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public async Task There_are_two_tools_and_both_only_read()
    {
        await using var client = await ConnectAsync();

        var tools = await client.ListToolsAsync(cancellationToken: _stop.Token);

        Assert.Equal(["find_files", "list_projects"], tools.Select(tool => tool.Name).Order());
        Assert.All(tools, tool =>
        {
            Assert.True(tool.ProtocolTool.Annotations!.ReadOnlyHint);
            Assert.False(tool.ProtocolTool.Annotations.DestructiveHint);
            Assert.False(tool.ProtocolTool.Annotations.OpenWorldHint);
            Assert.NotEmpty(tool.Description);
        });
        Assert.Contains("question", tools.Single(tool => tool.Name == "find_files").JsonSchema.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Find_files_gives_name_path_date_and_reason_and_nothing_from_inside_the_files()
    {
        await using var client = await ConnectAsync();

        var result = await CallAsync(client, "find_files", new() { ["question"] = "min kontrakt", ["limit"] = 1 });

        var file = Assert.Single(result.GetProperty("files").EnumerateArray().ToList());
        Assert.Equal(["name", "path", "modified", "reason"], file.EnumerateObject().Select(property => property.Name));
        Assert.Equal("kontrakt.pdf", file.GetProperty("name").GetString());
        Assert.Equal(@"C:\Users\Åse\kontrakt.pdf", file.GetProperty("path").GetString());
        Assert.StartsWith("2026-12-04", file.GetProperty("modified").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("HEMMELIGT", result.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_personal_number_in_a_name_or_a_folder_is_hidden_and_the_client_is_told()
    {
        _services.Index.Files.Clear();
        _services.Index.Files.AddRange(
        [
            FakeServices.File(1, @"C:\Users\Åse\Lønseddel 010203-1234.pdf"),
            FakeServices.File(2, @"C:\Users\Åse\0102031234\kontrakt.pdf"),
            FakeServices.File(3, @"C:\Users\Åse\budget.xlsx"),
            FakeServices.File(4, "C:\\Users\\Åse\\0102\u200B03-12\u200B34.pdf"), // pulled apart by characters nobody sees
        ]);
        _services.Projects = [new(@"C:\Kode\010203-1234", "010203-1234", ProjectKind.DotNet, CliRun.Now.UtcDateTime)];
        await using var client = await ConnectAsync();

        var files = await CallAsync(client, "find_files", new() { ["question"] = "alt" });
        var projects = await CallAsync(client, "list_projects", []);

        Assert.DoesNotContain("1234", files.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("1234", projects.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(
            ["Lønseddel [CPR].pdf", "kontrakt.pdf", "budget.xlsx", "[CPR].pdf"],
            files.GetProperty("files").EnumerateArray().Select(file => file.GetProperty("name").GetString()));
        Assert.Equal(@"C:\Users\Åse\[CPR]\kontrakt.pdf", files.GetProperty("files")[1].GetProperty("path").GetString());
        Assert.Contains("[CPR]", files.GetProperty("note").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_personal_numbers_there_is_no_note()
    {
        await using var client = await ConnectAsync();

        var files = await CallAsync(client, "find_files", new() { ["question"] = "kontrakt" });

        Assert.Equal(JsonValueKind.Null, files.GetProperty("note").ValueKind);
    }

    [Theory]
    [InlineData("find_files")]
    [InlineData("list_projects")]
    public async Task The_answer_keeps_what_the_schema_promises(string name)
    {
        await using var client = await ConnectAsync();
        var tool = (await client.ListToolsAsync(cancellationToken: _stop.Token)).Single(tool => tool.Name == name);

        var result = await CallAsync(client, name, name == "find_files" ? new() { ["question"] = "kontrakt" } : []);

        // A client may check the answer against the schema and throw it away.
        var promised = tool.ProtocolTool.OutputSchema!.Value.GetProperty("required").EnumerateArray().Select(property => property.GetString()!).ToList();
        Assert.NotEmpty(promised);
        Assert.All(promised, property => Assert.True(result.TryGetProperty(property, out _), property));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(100000)]
    public async Task A_strange_limit_is_brought_within_reason(int limit)
    {
        await using var client = await ConnectAsync();

        var result = await CallAsync(client, "find_files", new() { ["question"] = "kontrakt", ["limit"] = limit });

        Assert.NotEqual(0, result.GetProperty("files").GetArrayLength());
    }

    [Fact]
    public async Task List_projects_gives_the_projects()
    {
        await using var client = await ConnectAsync();

        var result = await CallAsync(client, "list_projects", []);

        var project = Assert.Single(result.GetProperty("projects").EnumerateArray().ToList());
        Assert.Equal("stifinder", project.GetProperty("name").GetString());
        Assert.Equal("DotNet", project.GetProperty("kind").GetString());
    }

    [Fact]
    public async Task The_server_never_asks_claude_and_writes_nothing_of_its_own()
    {
        await using (var client = await ConnectAsync())
        {
            await CallAsync(client, "find_files", new() { ["question"] = "kontrakt" });
        }

        await _stop.CancelAsync();
        var run = await _server;

        Assert.Empty(run.Out); // stdout belongs to the protocol
        Assert.Equal(0, _services.AssistantsMade);
        Assert.False(_services.SearchAssistant!.IsReady);
        Assert.True(_services.Index.Disposed);
    }

    [Fact]
    public async Task The_server_ends_by_itself_when_the_client_is_gone()
    {
        await using (await ConnectAsync())
        {
        }

        await _toServer.Writer.CompleteAsync();

        Assert.Equal(0, (await _server.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken)).Code);
    }

    [Fact]
    public async Task An_index_that_cannot_be_opened_is_told_to_the_client()
    {
        _services.Index.StartFails = new IOException("Databasen er låst.");
        await using var client = await ConnectAsync();

        var result = await client.CallToolAsync("find_files", new Dictionary<string, object?> { ["question"] = "kontrakt" }, cancellationToken: _stop.Token);

        Assert.True(result.IsError);
        Assert.Contains("Databasen er låst.", Assert.IsType<TextContentBlock>(result.Content[0]).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_help_says_how_it_is_added_and_that_names_are_sent()
    {
        var run = await CliRun.Of(_services, "mcp", "--help");

        Assert.Contains("claude mcp add stifinder -- ", run.Out, StringComparison.Ordinal);
        Assert.Contains("stifinder-cli.exe\" mcp", run.Out, StringComparison.Ordinal);
        Assert.Contains("sendt til Claude", run.Out, StringComparison.Ordinal);
    }

    private Task<McpClient> ConnectAsync()
    {
        var setup = new CliRun.Setup(_services)
        {
            Stop = _stop.Token,
            Transport = () => new StreamServerTransport(_toServer.Reader.AsStream(), _toClient.Writer.AsStream()),
        };
        _server = setup.Run("mcp");
        return McpClient.CreateAsync(new StreamClientTransport(_toServer.Writer.AsStream(), _toClient.Reader.AsStream()), cancellationToken: _stop.Token);
    }

    private async Task<JsonElement> CallAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync(tool, arguments, cancellationToken: _stop.Token);
        Assert.NotEqual(true, result.IsError);
        return JsonSerializer.SerializeToElement(result.StructuredContent);
    }
}
