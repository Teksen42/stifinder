using Stifinder.Core.Model;

namespace Stifinder.App.Shell;

/// <summary>
/// Reads the start arguments described in docs/design.md. When Stifinder.Core.Windows.StartArgumentsParser is merged,
/// <see cref="Parse"/> only has to call it.
/// </summary>
internal static class CommandLine
{
    public static StartArguments Parse(IReadOnlyList<string> arguments)
    {
        var demo = arguments.Contains("--demo", StringComparer.OrdinalIgnoreCase);
        var rest = arguments.Where(argument => !argument.Equals("--demo", StringComparison.OrdinalIgnoreCase)).ToList();
        return rest switch
        {
            [] => new(StartMode.Window, Demo: demo),
            ["--baggrund", ..] => new(StartMode.Background, Demo: demo),
            ["--editor", var editor, var path, ..] => new(StartMode.Editor, Clean(path), editor, demo),
            ["--vis", var path, ..] => new(StartMode.ShowItem, Clean(path), Demo: demo),
            ["--ryd-op", var path, ..] => new(StartMode.Tidy, Clean(path), Demo: demo),
            [var path, ..] when !path.StartsWith("--", StringComparison.Ordinal) => new(StartMode.Window, Clean(path), Demo: demo),
            _ => new(StartMode.Window, Demo: demo),
        };
    }

    // Windows writes "C:\" as C:" when it is put in quotes in the registry.
    private static string Clean(string path)
    {
        var clean = path.Trim().TrimEnd('"');
        return clean is [_, ':'] ? clean + "\\" : clean;
    }
}
