namespace Stifinder.Core.Settings;

public sealed record AppSettings
{
    /// <summary>Folders the index covers, with everything below them.</summary>
    public IReadOnlyList<string> IndexedFolders { get; init; } = [];

    /// <summary>Full paths the index leaves out.</summary>
    public IReadOnlyList<string> ExcludedFolders { get; init; } = [];

    public bool AiEnabled { get; init; } = true;

    public string AiModel { get; init; } = AiModels.Default;

    /// <summary>Off by default: Claude then sees file names and folders, but nothing from inside the files.</summary>
    public bool AiMaySeeExcerpts { get; init; }

    /// <summary>Read text in pictures and scanned PDFs with the recognition built into Windows. Runs on the computer.</summary>
    public bool ReadTextInImages { get; init; } = true;

    public string Hotkey { get; init; } = "Win+Shift+F";

    public bool StartWithWindows { get; init; }

    public bool KeepInTray { get; init; } = true;
}

public static class AiModels
{
    public const string Haiku = "claude-haiku-5-5";
    public const string Sonnet = "claude-sonnet-5-6";
    public const string Opus = "claude-opus-5-6";
    public const string Default = Haiku;

    public static IReadOnlyList<(string Id, string Name)> All { get; } =
    [
        (Haiku, "Haiku 5.5 (hurtigst og billigst)"),
        (Sonnet, "Sonnet 5.6"),
        (Opus, "Opus 5.6 (klogest)"),
    ];
}
