using System.Diagnostics;

namespace Stifinder.Core.Windows;

internal static class WindowsTerminal
{
    /// <summary>Windows Terminal, or null when it is not installed.</summary>
    public static string? Find()
    {
        var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "wt.exe");
        return File.Exists(alias) ? alias : null;
    }

    /// <summary>A new window that stands in the folder, with a program running in it or else the user's own shell.</summary>
    public static ProcessStartInfo At(string terminal, string folder, string? program = null)
    {
        var info = new ProcessStartInfo(terminal) { ArgumentList = { "-d", Escape(folder) } };
        if (program is not null)
        {
            info.ArgumentList.Add(Escape(program));
        }

        return info;
    }

    /// <summary>An unescaped semicolon would start the next command in Windows Terminal.</summary>
    private static string Escape(string path) => path.Replace(";", @"\;", StringComparison.Ordinal);
}
