namespace Stifinder.Core;

/// <summary>Where the app keeps its own files. STIFINDER_DATA overrides the folder, which the tests use.</summary>
public sealed class AppPaths
{
    public const string OverrideVariable = "STIFINDER_DATA";

    public AppPaths(string root)
    {
        Root = Path.GetFullPath(root);
        System.IO.Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public string IndexDatabase => Path.Combine(Root, "indeks.db");

    public string SettingsFile => Path.Combine(Root, "indstillinger.json");

    public string SecretFile => Path.Combine(Root, "noegle.bin");

    public string JournalFolder => Path.Combine(Root, "oprydninger");

    public string LogFile => Path.Combine(Root, "log.txt");

    public static AppPaths Default()
    {
        var root = Environment.GetEnvironmentVariable(OverrideVariable);
        return new AppPaths(string.IsNullOrWhiteSpace(root)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Stifinder")
            : root);
    }
}
