namespace Stifinder.Fixtures;

/// <summary>File names Windows allows and programs trip over.</summary>
public static class HostileNames
{
    /// <summary>Names any program can open in the normal way.</summary>
    public static IReadOnlyList<string> Reachable { get; } =
    [
        "\U0001F98A ræv \U0001F469\u200D\U0001F469\u200D\U0001F467 familie.txt",
        "regning\u202Etxt.fdp.txt",
        "\u200F\u200Eusynlige mærker.txt",
        " mellemrum først.txt",
        "Robert'); DROP TABLE filer;--.txt",
        "procent %20 og % og _ og [a-z] og {0}.txt",
        "ring som ét tegn \u00E5.txt",
        "ring som to tegn a\u030A.txt",
        "linje\u2028skift.txt",
        new string('l', 246) + ".txt",
    ];

    /// <summary>Names that other systems and zip programs can leave behind, and that Windows normally cannot open again.</summary>
    public static IReadOnlyList<string> Unreachable { get; } =
    [
        "mellemrum til sidst.txt ",
        "punktum til sidst.txt.",
        "nul.txt",
        "CON",
        "halvt tegn \uD83D.txt",
    ];

    /// <summary>Writes a file with exactly this name, also when Windows would have changed it.</summary>
    public static string Write(string folder, string name, string content)
    {
        var path = Path.Join(folder, name);
        File.WriteAllText(LongPath.Of(path), content);
        return path;
    }
}

/// <summary>The form of a path that Windows takes word for word: no 260-character limit, no trimming, no device names.</summary>
public static class LongPath
{
    private const string Prefix = @"\\?\";

    public static string Of(string path) => path.StartsWith(Prefix, StringComparison.Ordinal) ? path : Prefix + path;
}
