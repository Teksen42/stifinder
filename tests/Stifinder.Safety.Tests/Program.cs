using Stifinder.Safety.Tests.Support;
using Xunit.MicrosoftTestingPlatform;
using Xunit.Runner.InProc.SystemConsole;

namespace Stifinder.Safety.Tests;

/// <summary>
/// Runs the tests, or with "--barn" one job in a process of its own: something that may crash, use up the memory
/// or be killed half-way without taking the tests with it.
/// </summary>
internal static class Program
{
    private static Task<int> Main(string[] args)
    {
        if (args is [Child.Argument, .. var job])
        {
            return Child.RunAsync(job);
        }

        return args.Any(argument => argument is "--server" or "--internal-msbuild-node")
            ? TestPlatformTestFramework.RunAsync(args, SelfRegisteredExtensions.AddSelfRegisteredExtensions)
            : ConsoleRunner.Run(args);
    }
}
