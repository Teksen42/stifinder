using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Windows;

/// <summary>Windows' own dialogs. A seam, so the tests open none.</summary>
internal interface IShellDialogs
{
    void OpenWith(string path);

    void ShowProperties(string path, IntPtr owner);

    /// <summary>Asks whether a program that looks like a document should be run. See <see cref="DisguisedProgram"/>.</summary>
    /// <param name="name">The name without its tricks.</param>
    bool ConfirmRunning(string name);
}

/// <summary>What the user can do with a file or folder through Windows.</summary>
public sealed class ShellActions : IShellActions
{
    private const int NoProgram = 1155;
    private const int CancelledByUser = 1223;
    private readonly IProcessStarter _starter;
    private readonly IShellDialogs _dialogs;
    private readonly string? _terminal;

    public ShellActions()
        : this(new ProcessStarter(), new ShellDialogs(), WindowsTerminal.Find())
    {
    }

    /// <param name="terminal">Windows Terminal, or null when it is not installed.</param>
    internal ShellActions(IProcessStarter starter, IShellDialogs dialogs, string? terminal)
    {
        _starter = starter;
        _dialogs = dialogs;
        _terminal = terminal;
    }

    public void Open(string path)
    {
        var full = Existing(path);
        var name = Path.GetFileName(full);
        if (DisguisedProgram.Is(name) && !_dialogs.ConfirmRunning(DisguisedProgram.PlainName(name)))
        {
            return;
        }

        try
        {
            _starter.Start(new(full) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(full) ?? "" });
        }
        catch (Win32Exception e) when (e.NativeErrorCode == NoProgram)
        {
            _dialogs.OpenWith(full);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == CancelledByUser)
        {
            // The user said no when Windows asked about administrator rights.
        }
        catch (Win32Exception e)
        {
            throw new IOException(Say($"\"{Path.GetFileName(full)}\" kunne ikke åbnes. Prøv igen om lidt.", $"\"{Path.GetFileName(full)}\" could not be opened. Try again in a moment."), e);
        }
    }

    public void OpenWith(string path) => _dialogs.OpenWith(Existing(path));

    public void ShowInExplorer(string path)
    {
        var full = Existing(path);
        var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
        if (Path.GetDirectoryName(full) is null)
        {
            info.ArgumentList.Add(full);
        }
        else
        {
            // Explorer splits this itself, at commas, and only honours quotes around the path alone. ArgumentList would put
            // them around "/select," too. A path cannot contain a quote, so nothing can break out of them.
            info.Arguments = $"/select,\"{full}\"";
        }

        Start(info, Say("Windows' Stifinder", "File Explorer"));
    }

    public void OpenTerminal(string folder)
    {
        var full = Existing(folder);
        if (File.Exists(full))
        {
            full = Path.GetDirectoryName(full)!;
        }

        if (_terminal is not null)
        {
            try
            {
                _starter.Start(WindowsTerminal.At(_terminal, full));
                return;
            }
            catch (Win32Exception)
            {
                // The user can switch the wt.exe alias off in Windows. PowerShell is always there.
            }
        }

        var powerShell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        Start(new(powerShell) { WorkingDirectory = full, ArgumentList = { "-NoExit" } }, "PowerShell");
    }

    public void ShowProperties(string path, IntPtr owner) => _dialogs.ShowProperties(Existing(path), owner);

    private void Start(ProcessStartInfo info, string name)
    {
        try
        {
            _starter.Start(info);
        }
        catch (Win32Exception e)
        {
            throw new IOException(Say($"{name} kunne ikke startes. Prøv igen om lidt.", $"{name} could not be started. Try again in a moment."), e);
        }
    }

    private static string Existing(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return Path.Exists(full) ? full : throw FileErrors.Missing(full);
    }
}

internal sealed partial class ShellDialogs : IShellDialogs
{
    private const int Cancelled = unchecked((int)0x800704C7);

    public void OpenWith(string path)
    {
        const int openAfterwards = 0x4;
        var info = new OpenAsInfo { File = path, Flags = openAfterwards };
        var error = SHOpenWithDialog(IntPtr.Zero, in info);
        if (error < 0 && error != Cancelled)
        {
            throw FileErrors.Explain(Marshal.GetExceptionForHR(error, new IntPtr(-1))!, path);
        }
    }

    public void ShowProperties(string path, IntPtr owner)
    {
        const uint isFilePath = 0x2;
        if (!SHObjectProperties(owner, isFilePath, path, null))
        {
            throw new IOException(Say($"Egenskaber for \"{Path.GetFileName(path)}\" kunne ikke vises.", $"The properties of \"{Path.GetFileName(path)}\" could not be shown."));
        }
    }

    public bool ConfirmRunning(string name)
    {
        const uint yesNo = 0x4, warning = 0x30, noIsDefault = 0x100, inFront = 0x10000, aboveTheRest = 0x2000;
        const int yes = 6;
        var text =
            Say($"\"{name}\" ser ud som et dokument, men er et program eller en genvej.\n\n", $"\"{name}\" looks like a document, but is a program or a shortcut.\n\n") +
            Say("Sådan et navn bliver brugt til at få folk til at køre et program uden at opdage det. ", "A name like that is used to make people run a program without noticing. ") +
            Say(
                "Er du ikke sikker på, hvor filen kommer fra, så svar nej.\n\nVil du køre den alligevel?",
                "If you are not sure where the file comes from, answer no.\n\nDo you want to run it anyway?");
        return MessageBoxW(IntPtr.Zero, text, "Stifinder", yesNo | warning | noIsDefault | inFront | aboveTheRest) == yes;
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int MessageBoxW(IntPtr owner, string text, string caption, uint type);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SHOpenWithDialog(IntPtr owner, in OpenAsInfo info);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SHObjectProperties(IntPtr owner, uint kind, string name, string? page);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenAsInfo
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string File;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? Class;

        public int Flags;
    }
}
