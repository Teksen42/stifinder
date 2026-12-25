using System.Runtime.InteropServices;

namespace Stifinder.App.Shell;

/// <summary>
/// Ends the program at once when everything is saved and closed. Windows' text recognition loads the driver of the graphics
/// card, and AMD's can crash in the ordinary clean-up afterwards, so each exit might leave an error report in Windows.
/// </summary>
internal static partial class ProcessEnd
{
    public static void Now(int code) => TerminateProcess(GetCurrentProcess(), (uint)code);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr GetCurrentProcess();

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateProcess(IntPtr process, uint code);
}
