using System.Runtime.InteropServices;

namespace Stifinder.Core.Tests.Windows;

/// <summary>Splits a command line the way Windows does it for every program.</summary>
internal static class CommandLine
{
    public static string[] Split(string commandLine)
    {
        var pointer = CommandLineToArgv(commandLine, out var count);
        Assert.NotEqual(IntPtr.Zero, pointer);
        try
        {
            return [.. Enumerable.Range(0, count).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(pointer, i * IntPtr.Size))!)];
        }
        finally
        {
            LocalFree(pointer);
        }
    }

    [DllImport("shell32.dll", EntryPoint = "CommandLineToArgvW", CharSet = CharSet.Unicode)]
    private static extern IntPtr CommandLineToArgv(string commandLine, out int count);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr pointer);
}
