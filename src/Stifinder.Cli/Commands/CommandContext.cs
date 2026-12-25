using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol.Protocol;

namespace Stifinder.Cli.Commands;

/// <summary>What the program gets from outside. The tests swap all of it.</summary>
/// <param name="Open">Makes the services for a data folder, where null is Stifinder's own.</param>
/// <param name="DataFolder">Set when STIFINDER_DATA already points somewhere else.</param>
internal sealed record CliEnvironment(
    CliIo Io,
    Func<string?, ICliServices> Open,
    TimeProvider Clock,
    Func<ITransport> McpTransport,
    string? DataFolder = null);

internal sealed record CommandContext(CommandArguments Arguments, CliEnvironment Environment)
{
    // Relaxed, so æ, ø and å can be read in the output. It never ends up inside a web page.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public CliIo Io => Environment.Io;

    public bool Json => Arguments.Has("--json");

    /// <summary>The data folder the user has chosen, or null for Stifinder's own.</summary>
    public string? ChosenData => Arguments.One("--data") ?? Environment.DataFolder;

    public ICliServices OpenServices() => Environment.Open(Arguments.One("--data"));

    public void WriteJson<T>(T value) => Io.Out.WriteLine(JsonSerializer.Serialize(value, JsonOptions));
}
