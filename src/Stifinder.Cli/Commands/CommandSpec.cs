namespace Stifinder.Cli.Commands;

/// <param name="Name">With the dashes, in ASCII: "--udfoer".</param>
/// <param name="ValueName">What the value is called in the help text, or null for a switch.</param>
internal sealed record OptionSpec(string Name, string? ValueName, string Help, bool Repeats = false);

/// <summary>One command: how it is written, what the help says, and what it does.</summary>
internal sealed record CommandSpec(
    string Name,
    string Usage,
    string Summary,
    string Details,
    IReadOnlyList<OptionSpec> Options,
    int MinValues,
    int MaxValues,
    Func<CommandContext, CancellationToken, Task<int>> Run);

internal static class ExitCode
{
    public const int Ok = 0;

    /// <summary>It could not be done, or nothing was found.</summary>
    public const int Failed = 1;

    /// <summary>The command was written wrong.</summary>
    public const int WrongUse = 2;
}
