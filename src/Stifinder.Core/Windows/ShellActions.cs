using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Stifinder.Core.Model;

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
        : this(new ProcessStarter(), new ShellDialogs(), FindTerminal())
    {
    }

    /// <param name="starter">Starts programs.</param>
    /// <param name="dialogs">Windows' own dialogs.</param>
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
            throw new IOException($"\"{Path.GetFileName(full)}\" kunne ikke åbnes. Prøv igen om lidt.", e);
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

        Start(info, "Windows' Stifinder");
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
            // An unescaped semicolon would start the next command in Windows Terminal.
            var info = new ProcessStartInfo(_terminal) { ArgumentList = { "-d", full.Replace(";", @"\;", StringComparison.Ordinal) } };
            try
            {
                _starter.Start(info);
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
            throw new IOException($"{name} kunne ikke startes. Prøv igen om lidt.", e);
        }
    }

    private static string? FindTerminal()
    {
        var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "wt.exe");
        return File.Exists(alias) ? alias : null;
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
            throw new IOException($"Egenskaber for \"{Path.GetFileName(path)}\" kunne ikke vises.");
        }
    }

    public bool ConfirmRunning(string name)
    {
        const uint yesNo = 0x4, warning = 0x30, noIsDefault = 0x100, inFront = 0x10000, aboveTheRest = 0x2000;
        const int yes = 6;
        var text =
            $"\"{name}\" ser ud som et dokument, men er et program eller en genvej.\n\n" +
            "Sådan et navn bliver brugt til at få folk til at køre et program uden at opdage det. " +
            "Er du ikke sikker på, hvor filen kommer fra, så svar nej.\n\nVil du køre den alligevel?";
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
