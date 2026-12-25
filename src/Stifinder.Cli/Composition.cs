using Stifinder.Core;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.Cli;

/// <summary>The one place where the real classes are made.</summary>
/// <param name="dataFolder">Another place for index and settings (--data), or null for Stifinder's own.</param>
internal sealed class Composition(string? dataFolder) : ICliServices
{
    public AppPaths Paths { get; } = dataFolder is null ? AppPaths.Default() : new AppPaths(dataFolder);

    public SettingsStore Settings => field ??= new SettingsStore(Paths);

    // new FileIndexer(Paths, settings)
    public IIndexControl CreateIndex(Func<AppSettings> settings) => throw NotConnected("FileIndexer");

    // new ClaudeAssistant(new KeyStore(AppPaths.Default()), settings)
    // The key belongs to the user and not to --data, so it is always read from Stifinder's own folder.
    public IAssistant CreateAssistant(Func<AppSettings> settings) => throw NotConnected("ClaudeAssistant");

    // new SmartSearch(new SearchEngine(index), new QueryParser(), index, assistant, settings)
    // The clock has to reach everything that asks what day it is, or the measuring is wrong.
    public ISmartSearch CreateSearch(IFileIndex index, IAssistant assistant, Func<AppSettings> settings, TimeProvider clock) =>
        throw NotConnected("SmartSearch");

    // new TidyService(Paths, new DesktopFiles(), assistant, settings)
    public ITidyService CreateTidy(IAssistant assistant, Func<AppSettings> settings) => throw NotConnected("TidyService");

    public IProjects CreateProjects(IFileIndex index) => throw NotConnected("IProjects");

    public AssistantUsage? UsageOf(IAssistant assistant) => null;

    private static CliException NotConnected(string part) =>
        new($"{part} er ikke koblet på stifinder-cli endnu. Det sker i src/Stifinder.Cli/Composition.cs.");
}
