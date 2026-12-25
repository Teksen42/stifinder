using Stifinder.Core.Indexing;
using Xunit.MicrosoftTestingPlatform;
using Xunit.Runner.InProc.SystemConsole;

namespace Stifinder.Preview.Tests;

/// <summary>
/// Runs the tests. Started with the argument of a reading process it becomes one, the same way Stifinder.exe does, so
/// the tests draw pages in a real process of their own.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        if (ReadingWorker.IsAskedFor(args))
        {
            return ReadingWorker.Run();
        }

        var tests = args.Any(argument => argument is "--server" or "--internal-msbuild-node")
            ? TestPlatformTestFramework.RunAsync(args, SelfRegisteredExtensions.AddSelfRegisteredExtensions)
            : ConsoleRunner.Run(args);
        return tests.GetAwaiter().GetResult();
    }
}
