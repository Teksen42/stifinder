using System.Diagnostics;

namespace Stifinder.Core.Windows;

/// <summary>The one place programs are started from, so the tests can look at the arguments instead.</summary>
internal interface IProcessStarter
{
    void Start(ProcessStartInfo info);
}

internal sealed class ProcessStarter : IProcessStarter
{
    public void Start(ProcessStartInfo info)
    {
        using var process = Process.Start(info);
    }
}
