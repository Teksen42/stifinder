using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Settings;

public sealed record AppSettings
{
    /// <summary>One of the languages in <see cref="Text.Speech"/>. A new choice counts from the next start.</summary>
    public string Language { get; init; } = Text.Speech.Danish;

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

    public static IReadOnlyList<(string Id, string Name)> All =>
    [
        (Haiku, Say("Haiku 5.5 (hurtigst og billigst)", "Haiku 5.5 (fastest and cheapest)")),
        (Sonnet, "Sonnet 5.6"),
        (Opus, Say("Opus 5.6 (klogest)", "Opus 5.6 (smartest)")),
    ];
}
