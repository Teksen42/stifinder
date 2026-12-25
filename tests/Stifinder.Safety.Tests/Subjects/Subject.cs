using System.Diagnostics.CodeAnalysis;
using Stifinder.Core;
using Stifinder.Core.Ai;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Core.Search;
using Stifinder.Core.Settings;
using Stifinder.Core.Tidy;
using Stifinder.Core.Windows;

namespace Stifinder.Safety.Tests.Subjects;

/// <summary>Makes the parts under test as the program makes them.</summary>
[SuppressMessage("Reliability", "CA2000", Justification = "The service only owns a lock.")]
internal static class Subject
{
    public static string Mask(string text) => CprMasker.Mask(text);

    /// <summary>On a low battery the program lets pictures wait, and the tests must give the same answer then.</summary>
    public static IIndexControl Indexer(AppPaths paths, Func<AppSettings> settings) => new FileIndexer(paths, settings, new IndexerOptions { IsBatteryLow = () => false });

    /// <summary>
    /// The tests have their folders in the temp folder, which the program rightly refuses as a part of AppData. So
    /// here a folder in the sandbox plays the user's own folder. Everything else is as in the program.
    /// </summary>
    public static ITidyService Tidy(AppPaths paths, IFileOperations files, IAssistant assistant, string userProfile) =>
        new TidyService(paths, files, assistant, () => new AppSettings(), null, ProtectedPlaces.ForUser(userProfile, [], []));

    /// <summary>With the protected places of this computer.</summary>
    public static ITidyService TidyOnThisComputer(AppPaths paths, IFileOperations files, IAssistant assistant) =>
        new TidyService(paths, files, assistant, () => new AppSettings());

    /// <summary>As <see cref="TidyOnThisComputer"/>, but without the places the temp folder lies in.</summary>
    public static ITidyService TidyOnThisComputerExceptTemp(AppPaths paths, IFileOperations files, IAssistant assistant)
    {
        var places = ProtectedPlaces.OnThisComputer(paths);
        var temp = Path.GetFullPath(Path.GetTempPath());
        return new TidyService(paths, files, assistant, () => new AppSettings(), null, places with
        {
            Inside = [.. places.Inside.Where(place => !temp.StartsWith(place.Path + "\\", StringComparison.OrdinalIgnoreCase))],
        });
    }

    /// <summary>The program's own moves. The Recycle Bin is always the pretend one.</summary>
    public static void Move(string source, string destination) => new DesktopFiles().Move(source, destination);

    public static IKeyStore Keys(AppPaths paths) => new KeyStore(paths);

    public static ISmartSearch Search(IFileIndex index, IAssistant assistant, Func<AppSettings> settings) =>
        new SmartSearch(new SearchEngine(index), new QueryParser(), index, assistant, settings);
}
