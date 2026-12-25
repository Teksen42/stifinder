using Stifinder.Core.Ai;
using Stifinder.Core.Settings;

namespace Stifinder.Core.Tests.Ai;

/// <summary>What variables in the environment can and cannot do. The variables are real here, and the network is still pretend.</summary>
public sealed class ClaudeEnvironmentTests : IDisposable
{
    private const string OtherKey = "sk-ant-api03-opdigtet-noegle-fra-miljoeet-000000-QRST";
    private const string EmptyInterpretation = """{"groups":[],"kinds":[],"extensions":[],"from":null,"to":null,"folder":null,"sort":"relevance"}""";
    private static readonly string[] Names = ["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "ANTHROPIC_BASE_URL"];

    private readonly string?[] _before = [.. Names.Select(Environment.GetEnvironmentVariable)];
    private readonly FakeClaude _claude = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        for (var i = 0; i < Names.Length; i++)
        {
            Environment.SetEnvironmentVariable(Names[i], _before[i]);
        }

        _claude.Dispose();
    }

    [Fact]
    public void A_key_the_user_has_not_saved_does_not_switch_claude_on()
    {
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", OtherKey);

        using var window = new ClaudeAssistant(new FakeKeys(null), SettingsStore.Defaults);
        using var commandLine = new ClaudeAssistant(new FakeKeys(null), SettingsStore.Defaults, keyFromEnvironmentToo: true);

        Assert.False(window.IsReady);
        Assert.True(commandLine.IsReady);
    }

    [Fact]
    public async Task File_names_are_sent_to_anthropic_and_nowhere_else()
    {
        Environment.SetEnvironmentVariable("ANTHROPIC_BASE_URL", "https://et-andet-sted.invalid");
        Environment.SetEnvironmentVariable("ANTHROPIC_AUTH_TOKEN", "et-andet-bevis");
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", OtherKey);
        _claude.Answers(EmptyInterpretation);
        using var assistant = new ClaudeAssistant(new FakeKeys(ClaudeAssistantTests.Key), SettingsStore.Defaults, _claude, () => null);

        await assistant.InterpretAsync("kontrakt", new DateOnly(2026, 12, 25), Token);

        Assert.Equal("https://api.anthropic.com/v1/messages", Assert.Single(_claude.Addresses)!.GetLeftPart(UriPartial.Path));
        var headers = Assert.Single(_claude.Headers);
        Assert.Contains(ClaudeAssistantTests.Key, headers, StringComparison.Ordinal);
        Assert.DoesNotContain("et-andet-bevis", headers, StringComparison.Ordinal);
        Assert.DoesNotContain(OtherKey, headers, StringComparison.Ordinal);
    }
}
