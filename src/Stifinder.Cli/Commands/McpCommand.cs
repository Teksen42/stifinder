using ModelContextProtocol.Server;
using Stifinder.Cli.Mcp;

namespace Stifinder.Cli.Commands;

internal static class McpCommand
{
    public static CommandSpec Spec { get; } = new(
        "mcp",
        "",
        "Lader Claude Code søge i dine filer. Er slået fra, til du selv sætter det op.",
        """
        Starter en MCP-server over stdin og stdout. Den er til Claude Code og ikke til at skrive i selv.

        Claude Code kan så finde filer (find_files) og kodeprojekter (list_projects). Den får navn, sti, dato og en kort
        grund. Den får ikke noget af det, der står i filerne, og serveren kan ikke åbne, flytte eller ændre noget.

        Vær opmærksom på, at filernes navne og stier bliver sendt til Claude, når Claude Code søger. Står der et
        CPR-nummer i et navn eller en sti, bliver det skjult først. Søgningen selv sker på computeren og bruger ikke
        din nøgle.

        Eksempel, der sætter det op:
          claude mcp add stifinder -- "C:\sti\til\stifinder-cli.exe" mcp

        Og sådan fjerner du det igen:
          claude mcp remove stifinder
        """,
        [],
        MinValues: 0,
        MaxValues: 0,
        RunAsync);

    private static async Task<int> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        if (context.Io.InputIsTyped)
        {
            context.Io.Error.WriteLine("Venter på Claude Code. Se hvordan det sættes op med: stifinder-cli mcp --help. Ctrl+C stopper.");
        }

        var services = context.OpenServices();
        var settings = services.Settings.Load();
        await using var index = services.CreateIndex(() => settings);
        var search = services.CreateSearch(index, new NoAssistant(), () => settings, context.Environment.Clock);

        // The client is answered at once, and its first question waits for the index instead.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var ready = Task.Run(() => index.StartAsync(stop.Token), stop.Token);
        var tools = new ReadOnlyTools(ready, index, search, services.CreateProjects(index));
        try
        {
            await using var transport = context.Environment.McpTransport();
            await using var server = McpServer.Create(transport, ReadOnlyTools.ServerOptions(tools));
            await server.RunAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Ctrl+C is the normal way to end a server.
        }

        await stop.CancelAsync();
        await ready.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing); // the index is not closed while it is being opened
        return ExitCode.Ok;
    }
}
