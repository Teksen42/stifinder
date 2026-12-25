using Stifinder.Core;
using Stifinder.Core.Ai;
using Stifinder.Core.Model;
using Stifinder.Core.Search;
using Stifinder.Core.Settings;
using Stifinder.Core.Tidy;
using Stifinder.Core.Windows;

namespace Stifinder.Cli;

/// <summary>The one place where the real classes are made.</summary>
/// <param name="dataFolder">Another place for index and settings (--data), or null for Stifinder's own.</param>
internal sealed class Composition(string? dataFolder) : ICliServices
{
    public AppPaths Paths { get; } = dataFolder is null ? AppPaths.Default() : new AppPaths(dataFolder);

    public SettingsStore Settings => field ??= new SettingsStore(Paths);

    // The indexer is not on this branch yet. When it is: new FileIndexer(Paths, settings)
    public IIndexControl CreateIndex(Func<AppSettings> settings) =>
        throw new CliException("FileIndexer er ikke koblet på stifinder-cli endnu. Det sker i src/Stifinder.Cli/Composition.cs.");

    // The key belongs to the user and not to --data, so it is always read from Stifinder's own folder.
    public IAssistant CreateAssistant(Func<AppSettings> settings) => new ClaudeAssistant(new KeyStore(AppPaths.Default()), settings);

    // The clock has to reach both, or the measuring counts "sidste uge" from the wrong day.
    public ISmartSearch CreateSearch(IFileIndex index, IAssistant assistant, Func<AppSettings> settings, TimeProvider clock) =>
        new SmartSearch(new SearchEngine(index, clock), new QueryParser(clock.LocalTimeZone), index, assistant, settings, clock);

    public ITidyService CreateTidy(IAssistant assistant, Func<AppSettings> settings) =>
        new TidyService(Paths, new DesktopFiles(), assistant, settings);

    public IProjects CreateProjects(IFileIndex index) => new Projects(index);

    // ClaudeAssistant does not tell what it has used.
    public AssistantUsage? UsageOf(IAssistant assistant) => null;
}
