using Stifinder.Core.Model;

namespace Stifinder.Core.Windows;

/// <summary>What the installer asks the program to do. The program does it without a window and ends.</summary>
public enum InstallerCommand
{
    InstallMenu,
    RemoveMenu,
}

/// <summary>Reads the start arguments in docs/design.md. Never throws: what it cannot read just opens the window.</summary>
public static class StartArgumentsParser
{
    public const string Background = "--baggrund";
    public const string Editor = "--editor";
    public const string Show = "--vis";
    public const string Tidy = "--ryd-op";
    public const string Demo = "--demo";
    public const string InstallMenu = "--installer-menu";
    public const string RemoveMenu = "--fjern-menu";

    public static StartArguments Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var tokens = Tokens(args);
        var mode = StartMode.Window;
        var background = false;
        var demo = false;
        string? editor = null;
        var words = new List<string>();
        for (var i = 0; i < tokens.Count; i++)
        {
            switch (tokens[i].ToLowerInvariant())
            {
                case Background:
                    background = true;
                    break;
                case Demo:
                    demo = true;
                    break;
                case Show:
                    mode = StartMode.ShowItem;
                    break;
                case Tidy:
                    mode = StartMode.Tidy;
                    break;
                case Editor:
                    mode = StartMode.Editor;
                    if (i + 1 < tokens.Count && !IsOption(tokens[i + 1]))
                    {
                        editor = tokens[++i].ToLowerInvariant();
                    }

                    break;
                case var option when IsOption(option):
                    break;
                default:
                    words.Add(tokens[i]);
                    break;
            }
        }

        var path = FindPath(words);
        if (mode != StartMode.Window && path is not null)
        {
            return new(mode, path, editor, demo);
        }

        if (background && mode == StartMode.Window)
        {
            return new(StartMode.Background, Demo: demo);
        }

        return File.Exists(path) ? new(StartMode.ShowItem, path, Demo: demo)
            : Directory.Exists(path) ? new(StartMode.Window, path, Demo: demo)
            : new(StartMode.Window, Demo: demo);
    }

    /// <summary>The installer's own commands, or null for an ordinary start. Ask for this before <see cref="Parse"/>.</summary>
    public static InstallerCommand? ParseInstallerCommand(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args is [var only] ? only.Trim().ToLowerInvariant() switch
        {
            InstallMenu => InstallerCommand.InstallMenu,
            RemoveMenu => InstallerCommand.RemoveMenu,
            _ => null,
        } : null;
    }

    private static bool IsOption(string token) => token.StartsWith("--", StringComparison.Ordinal);

    /// <summary>
    /// Explorer writes the path of a drive as "C:\", and \" at the end is read as a quote inside the text. The path then
    /// ends in a quote and has swallowed what came after it. A file name cannot hold a quote, so that is where to cut.
    /// </summary>
    private static List<string> Tokens(string[] args)
    {
        var tokens = new List<string>();
        foreach (var arg in args)
        {
            var text = arg.Trim().TrimStart('"');
            var quote = text.IndexOf('"', StringComparison.Ordinal);
            Add(quote < 0 ? text : text[..quote]);
            if (quote >= 0)
            {
                foreach (var swallowed in text[(quote + 1)..].Split(' '))
                {
                    Add(swallowed.Trim('"'));
                }
            }
        }

        return tokens;

        void Add(string token)
        {
            if (!string.IsNullOrWhiteSpace(token))
            {
                tokens.Add(token.Trim());
            }
        }
    }

    /// <summary>A path typed without quotes arrives in pieces, so the longest run of words that exists wins.</summary>
    private static string? FindPath(List<string> words)
    {
        for (var count = words.Count; count > 0; count--)
        {
            var path = FullPath(string.Join(' ', words.Take(count)));
            if (path is not null && Path.Exists(path))
            {
                return path;
            }
        }

        return words.Count == 0 ? null : FullPath(words[0]);
    }

    private static string? FullPath(string text)
    {
        // "C:" alone means "the current folder on C:", which is never what the user clicked on.
        var path = text is [_, ':'] ? text + Path.DirectorySeparatorChar : text;
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }
}
