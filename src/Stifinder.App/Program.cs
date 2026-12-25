using System.Runtime.CompilerServices;
using Stifinder.App.Shell;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Core.Windows;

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
            return InstallerCommands.Run(command, new ShellMenu(new Editors()), new Autostart(), Environment.ProcessPath!);
        }

        var arguments = StartArgumentsParser.Parse(args);
        if (arguments.Mode == StartMode.Editor)
        {
            return OpenEditor(arguments);
        }

        var code = RunWindow(arguments, args);
        ProcessEnd.Now(code);
        return code;
    }

    /// <summary>The right-click menu in Windows comes this way. WPF is not loaded, so the editor opens at once.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int OpenEditor(StartArguments arguments)
    {
        try
        {
            Composition.CreateEditors().Open(arguments.EditorId!, arguments.Path!);
            return 0;
        }
        catch (Exception e)
        {
            NativeMessage.Show(e is InvalidOperationException or IOException ? e.Message : "Programmet kunne ikke åbnes. Prøv igen om lidt.");
            return 1;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunWindow(StartArguments arguments, string[] args)
    {
        var name = arguments.Demo ? "Stifinder-demo" : "Stifinder";
#if DEBUG
        name += Debugging.Pictures.Requested is null && Debugging.Outside.Requested is null ? "" : "-billeder-" + Environment.ProcessId;
#endif
        using var instance = SingleInstance.TryBecomeFirst(name);
        if (instance is null)
        {
            return SingleInstance.HandOver(name, args) ? 0 : 1;
        }

        using var app = new App(arguments, instance);
        return app.Run();
    }
}
