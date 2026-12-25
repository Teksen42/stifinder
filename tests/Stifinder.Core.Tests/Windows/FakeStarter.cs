using System.Diagnostics;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

/// <summary>Writes down what would have been started, and starts nothing.</summary>
internal sealed class FakeStarter : IProcessStarter
{
    public List<ProcessStartInfo> Started { get; } = [];

    public Exception? Failure { get; set; }

    /// <summary>Thrown at the first start only.</summary>
    public Exception? FailOnce { get; set; }

    public ProcessStartInfo Only => Assert.Single(Started);

    public void Start(ProcessStartInfo info)
    {
        if (FailOnce is { } once)
        {
            FailOnce = null;
            throw once;
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        Started.Add(info);
    }
}
