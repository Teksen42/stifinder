using System.Runtime.InteropServices;
using Microsoft.Win32;
using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Windows;

/// <summary>
/// Entries in Windows' right-click menu for folders, the empty space in a folder, drives and files. They start this
/// program, which finds the editor itself, so the entries still work when an editor has been updated and moved.
/// </summary>
public sealed partial class ShellMenu : IShellMenu
{
    private const string Classes = @"Software\Classes";

    // The new menu in Windows 11, and the one that replaced it with the update in November 2026 (KB5132061). Windows
    // before that only looks at the first, and the second does no harm there.
    private static readonly string[] ClassicKeys =
    [
        Classes + @"\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}",
        Classes + @"\CLSID\{51668040-5e31-4023-bbe3-149163bd80f1}",
    ];

    private const string Server = @"\InprocServer32";

    // VS Code installs an entry for the first menu in Windows 11, but keeps it hidden until this key is there.
    private const string CodeFirstMenu = Classes + @"\VSCodeContextMenu";
    private const string Ours = "Stifinder";
    private const string Folders = @"Directory\shell";
    private const string Background = @"Directory\Background\shell";
    private const string Drives = @"Drive\shell";
    private const string Files = @"*\shell";

    // Windows sorts by key name. The full names are the only ones Remove touches. installer/faelles.ps1 has them too.
    private const string CodeVerb = "Stifinder.1.VsCode";
    private const string IdeaVerb = "Stifinder.2.IntelliJ";
    private const string ClaudeVerb = "Stifinder.21.Claude";
    private const string ClaudeTerminalVerb = "Stifinder.22.ClaudeTerminal";
    private const string ShowVerb = "Stifinder.3.Vis";
    private const string TidyVerb = "Stifinder.4.RydOp";

    internal static readonly string[] Places = [Folders, Background, Drives, Files];
    internal static readonly string[] Verbs = [CodeVerb, IdeaVerb, ClaudeVerb, ClaudeTerminalVerb, ShowVerb, TidyVerb];

    private static readonly (string Verb, string Id)[] EditorVerbs =
    [
        (CodeVerb, IEditors.VsCode), (IdeaVerb, IEditors.IntelliJ), (ClaudeVerb, IEditors.ClaudeApp), (ClaudeTerminalVerb, IEditors.ClaudeTerminal),
    ];

    private readonly RegistryKey _currentUser;
    private readonly IEditors _editors;
    private readonly Action _notifyWindows;

    public ShellMenu(IEditors editors)
        : this(Registry.CurrentUser, editors, TellExplorer)
    {
    }

    /// <param name="currentUser">HKEY_CURRENT_USER. Tests hand in a throwaway key.</param>
    /// <param name="notifyWindows">Called after a change, so Explorer reads the entries again.</param>
    internal ShellMenu(RegistryKey currentUser, IEditors editors, Action notifyWindows)
    {
        _currentUser = currentUser;
        _editors = editors;
        _notifyWindows = notifyWindows;
    }

    public bool IsInstalled => InstalledApplication() is not null;

    public bool ClassicMenuEnabled
    {
        get => ClassicKeys.All(IsSwitchedOff);

        set
        {
            foreach (var key in ClassicKeys)
            {
                if (value)
                {
                    using var server = _currentUser.CreateSubKey(key + Server);
                    server.SetValue(null, "");
                }
                else if (IsSwitchedOff(key))
                {
                    _currentUser.DeleteSubKeyTree(key + Server, throwOnMissingSubKey: false);
                    RemoveEmpty(key);
                }
            }

            _notifyWindows();
        }
    }

    public void Install(string applicationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationPath);
        RemoveOwn();
        foreach (var entry in Entries(applicationPath))
        {
            using var verb = _currentUser.CreateSubKey(entry.Key);
            verb.SetValue(null, entry.Title);
            verb.SetValue("Icon", entry.Icon);
            if (entry.OneAtATime)
            {
                verb.SetValue("MultiSelectModel", "Single");
            }

            using var command = verb.CreateSubKey("command");
            command.SetValue(null, entry.Command);
        }

        ShowCodeInFirstMenu();

        _notifyWindows();
    }

    public void Remove()
    {
        if (RemoveOwn())
        {
            _notifyWindows();
        }
    }

    /// <summary>
    /// Brings an installed menu up to date when an editor has been installed, removed or moved (its icon lies in the
    /// editor's folder). Meant for every start of the program. Keeps the program the menu already points at, and
    /// returns true when something was written.
    /// </summary>
    public bool Refresh()
    {
        if (InstalledApplication() is not { } application || IsUpToDate(application))
        {
            return false;
        }

        Install(application);
        return true;
    }

    private string? InstalledApplication()
    {
        using var show = _currentUser.OpenSubKey($@"{Classes}\{Folders}\{ShowVerb}");
        return show?.GetValue("Icon") as string;
    }

    private IEnumerable<Entry> Entries(string application)
    {
        var installed = _editors.Installed;
        foreach (var place in Places)
        {
            // %V is the folder itself, also for the empty space in it. Files only have %1.
            var item = place == Files ? "\"%1\"" : "\"%V\"";
            foreach (var (verb, id) in EditorVerbs)
            {
                // Nobody sets Claude to work on a whole drive.
                if (installed.FirstOrDefault(editor => editor.Id == id) is { } editor && (place is Folders or Background || !editor.WantsFolder))
                {
                    yield return Make(verb, Say($"Åbn i {editor.Name}", $"Open in {editor.Name}"), editor.ExecutablePath, $"{StartArgumentsParser.Editor} {id} {item}", false);
                }
            }

            if (place != Files)
            {
                var show = place == Folders ? $"{StartArgumentsParser.Show} {item}" : item;
                yield return Make(ShowVerb, Say("Vis i programmet Stifinder", "Show in Stifinder"), application, show, true);
            }

            if (place is Folders or Background)
            {
                yield return Make(TidyVerb, Say("Ryd op her", "Tidy up here"), application, $"{StartArgumentsParser.Tidy} {item}", true);
            }

            Entry Make(string verb, string title, string icon, string arguments, bool oneAtATime) =>
                new($@"{Classes}\{place}\{verb}", title, icon, $"\"{application}\" {arguments}", oneAtATime);
        }
    }

    private bool IsUpToDate(string application)
    {
        var wanted = Entries(application).ToDictionary(entry => entry.Key);
        foreach (var key in OwnKeys())
        {
            using var verb = _currentUser.OpenSubKey(key);
            using var command = verb?.OpenSubKey("command");
            var same = wanted.TryGetValue(key, out var entry)
                ? entry.Title.Equals(verb?.GetValue(null)) && entry.Icon.Equals(verb.GetValue("Icon")) && entry.Command.Equals(command?.GetValue(null))
                : verb is null;
            if (!same)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>It is the empty value that does it: Windows then finds no new menu to load and shows the old one.</summary>
    private bool IsSwitchedOff(string classicKey)
    {
        using var server = _currentUser.OpenSubKey(classicKey + Server);
        return server?.GetValue(null) is "";
    }

    /// <summary>Left alone when VS Code's own installer has made the key, which it does when the user asks for the entry.</summary>
    private void ShowCodeInFirstMenu()
    {
        using var existing = _currentUser.OpenSubKey(CodeFirstMenu);
        if (existing is null && _editors.Installed.FirstOrDefault(editor => editor.Id == IEditors.VsCode) is { } code)
        {
            using var key = _currentUser.CreateSubKey(CodeFirstMenu);
            key.SetValue("Title", Say($"Åbn i {code.Name}", $"Open in {code.Name}"));
            key.SetValue(Ours, 1);
        }
    }

    private bool HideCodeInFirstMenu()
    {
        using (var existing = _currentUser.OpenSubKey(CodeFirstMenu))
        {
            if (existing?.GetValue(Ours) is null)
            {
                return false;
            }
        }

        _currentUser.DeleteSubKeyTree(CodeFirstMenu, throwOnMissingSubKey: false);
        return true;
    }

    private bool RemoveOwn()
    {
        var removed = HideCodeInFirstMenu();
        foreach (var key in OwnKeys())
        {
            using (var verb = _currentUser.OpenSubKey(key))
            {
                if (verb is null)
                {
                    continue;
                }
            }

            _currentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
            RemoveEmpty(key[..key.LastIndexOf('\\')]);
            removed = true;
        }

        return removed;
    }

    private static IEnumerable<string> OwnKeys() =>
        from place in Places from verb in Verbs select $@"{Classes}\{place}\{verb}";

    /// <summary>Removes the key and the ones above it, up to Classes, as long as there is nothing in them.</summary>
    private void RemoveEmpty(string key)
    {
        while (key.Length > Classes.Length)
        {
            using (var opened = _currentUser.OpenSubKey(key))
            {
                if (opened is { SubKeyCount: > 0 } or { ValueCount: > 0 })
                {
                    return;
                }
            }

            _currentUser.DeleteSubKey(key, throwOnMissingSubKey: false);
            key = key[..key.LastIndexOf('\\')];
        }
    }

    private static void TellExplorer()
    {
        const int associationsChanged = 0x08000000;
        SHChangeNotify(associationsChanged, 0, IntPtr.Zero, IntPtr.Zero);
    }

    [LibraryImport("shell32.dll")]
    private static partial void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    private sealed record Entry(string Key, string Title, string Icon, string Command, bool OneAtATime);
}
