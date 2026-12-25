namespace Stifinder.App.Files;

internal sealed record ClipboardFiles(IReadOnlyList<string> Paths, bool IsCut);

/// <summary>Files on the clipboard, in the form Windows' own Explorer uses.</summary>
internal interface IFileClipboard
{
    void Set(IReadOnlyList<string> paths, bool cut);

    ClipboardFiles? Get();

    void SetText(string text);

    void Clear();
}
