using System.Security;
using Stifinder.Core.Model;

namespace Stifinder.Core.Windows;

/// <summary>Carries out what the installer asks for. The program calls this before it opens anything, and then ends.</summary>
public static class InstallerCommands
{
    /// <summary>Returns the exit code for the program: 0 when it went well, otherwise 1.</summary>
    public static int Run(InstallerCommand command, IShellMenu menu, IAutostart autostart, string applicationPath)
    {
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(autostart);
        try
        {
            if (command == InstallerCommand.InstallMenu)
            {
                menu.Install(applicationPath);
            }
            else
            {
                menu.Remove();
                autostart.SetEnabled(false, applicationPath);
            }

            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            return 1;
        }
    }
}
