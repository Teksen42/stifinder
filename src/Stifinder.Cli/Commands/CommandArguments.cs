using System.Globalization;
using Stifinder.Core.Text;

namespace Stifinder.Cli.Commands;

/// <summary>What the user typed after the command, checked against the command's own options.</summary>
internal sealed class CommandArguments
{
    /// <summary>Options every command has.</summary>
    public static readonly IReadOnlyList<OptionSpec> Common =
    [
        new("--json", null, "Skriv svaret som JSON."),
        new("--data", "mappe", "Brug et andet sted til indeks og indstillinger end Stifinders eget."),
    ];

    private readonly Dictionary<string, List<string>> _options = new(StringComparer.Ordinal);
    private readonly List<string> _values = [];

    private CommandArguments()
    {
    }

    public IReadOnlyList<string> Values => _values;

    public static CommandArguments Parse(CommandSpec command, IReadOnlyList<string> arguments)
    {
        var result = new CommandArguments();
        var onlyValues = false;
        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = arguments[i];
            if (onlyValues || !argument.StartsWith("--", StringComparison.Ordinal))
            {
                result._values.Add(argument);
                continue;
            }

            if (argument == "--")
            {
                onlyValues = true;
                continue;
            }

            var equals = argument.IndexOf('=', StringComparison.Ordinal);
            var typed = equals < 0 ? argument : argument[..equals];
            var name = TextNormalizer.Normalize(typed); // "--udfør" is the same as "--udfoer"
            var option = command.Options.Concat(Common).FirstOrDefault(option => option.Name == name)
                ?? throw new UsageException($"{command.Name} kender ikke {typed}.");

            string value;
            if (option.ValueName is null)
            {
                value = equals < 0 ? "" : throw new UsageException($"{option.Name} skal stå alene, uden en værdi.");
            }
            else if (equals >= 0)
            {
                value = argument[(equals + 1)..];
            }
            else if (i + 1 < arguments.Count && !arguments[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                value = arguments[++i];
            }
            else
            {
                value = "";
            }

            if (option.ValueName is not null && string.IsNullOrWhiteSpace(value))
            {
                throw new UsageException($"{option.Name} mangler <{option.ValueName}>.");
            }

            if (!result._options.TryGetValue(option.Name, out var given))
            {
                result._options[option.Name] = given = [];
            }
            else if (!option.Repeats)
            {
                throw new UsageException($"{option.Name} kan kun stå der én gang.");
            }

            given.Add(value);
        }

        if (result._values.Count < command.MinValues)
        {
            throw new UsageException($"{command.Name} mangler {command.Usage}.");
        }

        if (result._values.Count > command.MaxValues)
        {
            throw new UsageException(command.MaxValues == 0
                ? $"{command.Name} skal ikke have \"{result._values[0]}\"."
                : $"{command.Name} fik mere, end den kan bruge: \"{result._values[command.MaxValues]}\". Sæt anførselstegn om det, der har mellemrum.");
        }

        return result;
    }

    public bool Has(string option) => _options.ContainsKey(option);

    public string? One(string option) => _options.TryGetValue(option, out var given) ? given[0] : null;

    public IReadOnlyList<string> All(string option) => _options.TryGetValue(option, out var given) ? given : [];

    public string Required(string option) => One(option) ?? throw new UsageException($"{option} mangler.");

    public int Number(string option, int otherwise, int min, int max)
    {
        if (One(option) is not { } text)
        {
            return otherwise;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= min && number <= max
            ? number
            : throw new UsageException($"{option} skal være et helt tal fra {min} til {max}, ikke \"{text}\".");
    }
}
