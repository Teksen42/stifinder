namespace Stifinder.App.Shell;

/// <summary>What the settings can change outside the window: the hotkey and the tray.</summary>
internal interface IAppShell
{
    /// <summary>Returns false when another program has the combination. The old one is then kept.</summary>
    bool TryUseHotkey(string gesture);

    /// <summary>The combination in use, or null when it was taken at the start.</summary>
    string? ActiveHotkey { get; }

    string ApplicationPath { get; }

    /// <summary>Closes the program and opens it again, for a choice that is only read at the start.</summary>
    void Restart();
}
