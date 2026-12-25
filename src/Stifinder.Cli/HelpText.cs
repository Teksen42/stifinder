using Stifinder.Cli.Commands;

namespace Stifinder.Cli;

internal static class HelpText
{
    public static void WriteOverview(TextWriter to, IReadOnlyList<CommandSpec> commands)
    {
        to.WriteLine("stifinder-cli: Stifinders søgning og oprydning fra kommandolinjen.");
        to.WriteLine();
        to.WriteLine("Kommandoer:");
        WriteColumns(to, commands.Select(command => ($"{command.Name} {command.Usage}".TrimEnd(), command.Summary)));
        to.WriteLine();
        to.WriteLine("Hjælp til én kommando: stifinder-cli <kommando> --help");
        to.WriteLine("Svarkoder: 0 = gik godt, 1 = gik ikke eller fandt ikke noget, 2 = kommandoen er skrevet forkert.");
        to.WriteLine("Ctrl+C stopper.");
    }

    public static void WriteCommand(TextWriter to, CommandSpec command)
    {
        to.WriteLine($"stifinder-cli {command.Name} {command.Usage}".TrimEnd());
        to.WriteLine();
        to.WriteLine(command.Summary);
        if (command.Details.Length > 0)
        {
            to.WriteLine();
            to.WriteLine(command.Details);
        }

        to.WriteLine();
        to.WriteLine("Valg:");
        WriteColumns(to, command.Options.Concat(CommandArguments.Common)
            .Select(option => (option.ValueName is null ? option.Name : $"{option.Name} <{option.ValueName}>", option.Help)));
    }

    private static void WriteColumns(TextWriter to, IEnumerable<(string Left, string Right)> lines)
    {
        var all = lines.ToList();
        var width = all.Count == 0 ? 0 : all.Max(line => line.Left.Length);
        foreach (var (left, right) in all)
        {
            to.WriteLine($"  {left.PadRight(width)}  {right}");
        }
    }
}
