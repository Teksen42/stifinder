using ModelContextProtocol.Server;
using Stifinder.Cli;
using Stifinder.Cli.Commands;
using Stifinder.Core;

using var console = new ConsoleScope();
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    // The first Ctrl+C lets the command finish what it is in the middle of. The second one ends the program at once.
    e.Cancel = !stop.IsCancellationRequested;
    stop.Cancel();
};

var dataFolder = Environment.GetEnvironmentVariable(AppPaths.OverrideVariable);
return await CliApp.RunAsync(
    args,
    new CliEnvironment(
        console.Io,
        folder => new Composition(folder),
        TimeProvider.System,
        () => new StdioServerTransport("stifinder"),
        string.IsNullOrWhiteSpace(dataFolder) ? null : dataFolder),
    stop.Token);
