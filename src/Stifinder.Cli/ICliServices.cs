using Stifinder.Core;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.Cli;

/// <summary>What a run of Claude has cost. Price is in US dollars, and null when the assistant does not know it.</summary>
internal sealed record AssistantUsage(int Calls, long InputTokens, long OutputTokens, decimal? PriceUsd);

/// <summary>
/// The parts the commands use, made one at a time, so a command only starts what it needs.
/// <see cref="Composition"/> makes the real ones, and the tests make fakes.
/// </summary>
internal interface ICliServices
{
    AppPaths Paths { get; }

    SettingsStore Settings { get; }

    IIndexControl CreateIndex(Func<AppSettings> settings);

    /// <summary>Claude. Only called when the user has written --ai.</summary>
    IAssistant CreateAssistant(Func<AppSettings> settings);

    /// <param name="clock">What "today" and "sidste uge" are counted from. The measuring sets it to a fixed day.</param>
    ISmartSearch CreateSearch(IFileIndex index, IAssistant assistant, Func<AppSettings> settings, TimeProvider clock);

    ITidyService CreateTidy(IAssistant assistant, Func<AppSettings> settings);

    IProjects CreateProjects(IFileIndex index);

    /// <summary>What the assistant has used so far, or null when it does not tell.</summary>
    AssistantUsage? UsageOf(IAssistant assistant);
}
