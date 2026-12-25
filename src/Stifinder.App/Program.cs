using System.Diagnostics;
using System.Runtime.CompilerServices;
using Stifinder.App.Shell;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Core.Windows;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
#if DEBUG
        args = Debugging.Outside.TakeArguments(Debugging.Pictures.TakeArguments(args));
#endif
        if (ReadingWorker.IsAskedFor(args))
        {
            // Started by the program itself to read files. Before everything else, and without a window.
            return ReadingWorker.Run();
        }

        if (StartArgumentsParser.ParseInstallerCommand(args) is { } command)
        {
            if (command == InstallerCommand.InstallMenu)
            {
                Use(Composition.SavedLanguage(demo: false)); // the menu has texts in it
            }

            return InstallerCommands.Run(command, new ShellMenu(new Editors()), new Autostart(), Environment.ProcessPath!);
        }

        var arguments = StartArgumentsParser.Parse(args);
        if (arguments.Mode == StartMode.Editor)
        {
            return OpenEditor(arguments);
        }

        var code = RunWindow(arguments, args, out var opensAgain);
        if (opensAgain)
        {
            // Through Windows, so the new one inherits nothing from this one.
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments.Demo ? StartArgumentsParser.Demo : "") { UseShellExecute = true })?.Dispose();
        }

        ProcessEnd.Now(code);
        return code;
    }

    /// <summary>The right-click menu in Windows comes this way. WPF is not loaded, so the editor opens at once.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int OpenEditor(StartArguments arguments)
    {
        Use(Composition.SavedLanguage(demo: false));
        try
        {
            Composition.CreateEditors().Open(arguments.EditorId!, arguments.Path!);
            return 0;
        }
        catch (Exception e)
        {
            NativeMessage.Show(e is InvalidOperationException or IOException ? e.Message : Say(
                "Programmet kunne ikke åbnes. Prøv igen om lidt.",
                "The program could not be opened. Try again in a moment."));
            return 1;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunWindow(StartArguments arguments, string[] args, out bool opensAgain)
    {
        opensAgain = false;
        var name = arguments.Demo ? "Stifinder-demo" : "Stifinder";
#if DEBUG
        name += Debugging.Pictures.Requested is null && Debugging.Outside.Requested is null ? "" : "-billeder-" + Environment.ProcessId;
#endif
        using var instance = SingleInstance.TryBecomeFirst(name);
        if (instance is null)
        {
            return SingleInstance.HandOver(name, args) ? 0 : 1;
        }

        // Before the window is made, because every text is put in it only once.
        Use(Composition.SavedLanguage(arguments.Demo));
#if DEBUG
        Use(Debugging.Pictures.Language ?? Language);
#endif
        using var app = new App(arguments, instance);
        var code = app.Run();
        opensAgain = app.OpensAgain;
        return code;
    }
}
