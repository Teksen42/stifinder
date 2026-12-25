namespace Stifinder.Cli;

/// <summary>The command was written wrong. The message is Danish and shown as it is.</summary>
internal sealed class UsageException(string message) : Exception(message);

/// <summary>Something the user can do something about. The message is Danish and shown as it is.</summary>
internal sealed class CliException(string message) : Exception(message);
