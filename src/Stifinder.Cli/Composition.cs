using Stifinder.Core;
using Stifinder.Core.Ai;
using Stifinder.Core.Indexing;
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

    // The files are read in a process of their own, started from this program file.
    public IIndexControl CreateIndex(Func<AppSettings> settings) => new FileIndexer(Paths, settings, ReadingWorker.ProgramForThisProcess());

    // The key belongs to the user and not to --data, so it is always read from Stifinder's own folder. This is only called
    // with --ai, and whoever writes that has chosen Claude, so a key in the environment counts here and not in the window.
    public IAssistant CreateAssistant(Func<AppSettings> settings) =>
        new ClaudeAssistant(new KeyStore(AppPaths.Default()), settings, keyFromEnvironmentToo: true);

    // The clock has to reach both, or the measuring counts "sidste uge" from the wrong day.
    public ISmartSearch CreateSearch(IFileIndex index, IAssistant assistant, Func<AppSettings> settings, TimeProvider clock) =>
        new SmartSearch(new SearchEngine(index, clock), new QueryParser(clock.LocalTimeZone), index, assistant, settings, clock);

    public ITidyService CreateTidy(IAssistant assistant, Func<AppSettings> settings) =>
        new TidyService(Paths, new DesktopFiles(), assistant, settings);

    public IProjects CreateProjects(IFileIndex index) => new Projects(index);

    // Prices change, and the assistant does not know them.
    public AssistantUsage? UsageOf(IAssistant assistant) =>
        assistant is ClaudeAssistant { Usage: var usage } ? new(usage.Requests, usage.InputTokens, usage.OutputTokens, PriceUsd: null) : null;
}
