using Stifinder.App.Navigation;

namespace Stifinder.App.ViewModels;

/// <summary>What a view may ask of the window around it.</summary>
internal interface IWindowHost
{
    void Go(Location location);

    /// <summary>Opens a folder in the window and a file in its own program.</summary>
    void Open(string path);

    /// <summary>A short message at the bottom of the window, with one thing to do about it if there is one.</summary>
    void Tell(string message, string? actionText = null, Action? action = null);

    /// <summary>
    /// Stops the preview from using files. Called before anything is renamed, moved or recycled, because a video that
    /// is playing holds its file open.
    /// </summary>
    void LetGoOfFiles();

    void OnUiThread(Action action);

    /// <summary>"Dokumenter › Studie" instead of the long path.</summary>
    string FriendlyPath(string path);

    bool AiHintDismissed { get; set; }

    /// <summary>True when the user has closed the line about this interrupted tidy-up. It is remembered, also after a restart.</summary>
    bool IsTidyNoteClosed(string journalId);

    void CloseTidyNote(string journalId);

    /// <summary>The window Windows' own dialogs belong to.</summary>
    IntPtr Handle { get; }
}
