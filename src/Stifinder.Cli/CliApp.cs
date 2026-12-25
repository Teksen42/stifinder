using Stifinder.Cli.Commands;
using Stifinder.Core.Text;

namespace Stifinder.Cli;

/// <summary>Finds the command, runs it, and turns every outcome into an exit code.</summary>
internal static class CliApp
{
    public static IReadOnlyList<CommandSpec> Commands { get; } =
    [
        IndexCommand.Spec,
        FindCommand.Spec,
        TidyCommands.Tidy,
        TidyCommands.Undo,
        TidyCommands.History,
        MeasureCommand.Spec,
        McpCommand.Spec,
    ];

    public static async Task<int> RunAsync(IReadOnlyList<string> arguments, CliEnvironment environment, CancellationToken cancellationToken)
    {
        var io = environment.Io;
        if (arguments.Count == 0)
        {
            HelpText.WriteOverview(io.Error, Commands);
            return ExitCode.WrongUse;
        }

        if (IsHelp(arguments[0]))
        {
            if (arguments.Count == 1)
            {
                HelpText.WriteOverview(io.Out, Commands);
                return ExitCode.Ok;
            }

            arguments = [arguments[1], "--help"];
        }

        var name = TextNormalizer.Normalize(arguments[0]);
        var command = Commands.FirstOrDefault(command => command.Name == name);
        if (command is null)
        {
            io.Error.WriteLine($"Der er ingen kommando, der hedder \"{arguments[0]}\". Se dem alle med: stifinder-cli hjælp");
            return ExitCode.WrongUse;
        }

        // Everything after "--" is a value, also a question about the word --help.
        var rest = arguments.Skip(1).ToList();
        if (rest.TakeWhile(argument => argument != "--").Any(argument => argument is "--help" or "-h" or "/?"))
        {
            HelpText.WriteCommand(io.Out, command);
            return ExitCode.Ok;
        }

        try
        {
            return await command.Run(new CommandContext(CommandArguments.Parse(command, rest), environment), cancellationToken);
        }
        catch (UsageException e)
        {
            io.Error.WriteLine(e.Message);
            io.Error.WriteLine($"Se hjælpen med: stifinder-cli {command.Name} --help");
            return ExitCode.WrongUse;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            io.Error.WriteLine("Afbrudt.");
            return ExitCode.Failed;
        }
        catch (Exception e)
        {
            io.Error.WriteLine($"Fejl: {e.Message}");
            return ExitCode.Failed;
        }
    }

    private static bool IsHelp(string argument) =>
        argument is "-h" or "/?" || TextNormalizer.Normalize(argument) is "hjaelp" or "help" or "--help" or "--hjaelp";
}
