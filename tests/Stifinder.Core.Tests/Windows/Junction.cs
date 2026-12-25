using System.Diagnostics;

namespace Stifinder.Core.Tests.Windows;

internal static class Junction
{
    /// <summary>A junction needs no administrator rights, unlike a symbolic link.</summary>
    public static void Create(string link, string target)
    {
        var info = new ProcessStartInfo("cmd.exe") { CreateNoWindow = true, RedirectStandardOutput = true };
        foreach (var argument in new[] { "/c", "mklink", "/J", link, target })
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }
}
