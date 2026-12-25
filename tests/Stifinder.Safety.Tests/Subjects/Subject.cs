using System.Diagnostics.CodeAnalysis;
using Stifinder.Core;
using Stifinder.Core.Ai;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Core.Search;
using Stifinder.Core.Settings;
using Stifinder.Core.Tidy;
using Stifinder.Core.Windows;
using Stifinder.Fixtures;
using Stifinder.Safety.Tests.Toys;

namespace Stifinder.Safety.Tests.Subjects;

/// <summary>
/// Makes the parts under test. Normally that is the program itself. With STIFINDER_SUBJECT=toy the same tests run
/// on small, correct toy versions instead, which shows that a red test is not the test's own mistake.
/// </summary>
internal abstract class Subject
{
    public const string Variable = "STIFINDER_SUBJECT";

    public static bool IsToy { get; } =
        string.Equals(Environment.GetEnvironmentVariable(Variable), "toy", StringComparison.OrdinalIgnoreCase);

    public static Subject Current { get; } = IsToy ? new ToySubject() : new RealSubject();

    public abstract string Mask(string text);

    public abstract IIndexControl Indexer(AppPaths paths, Func<AppSettings> settings);

    /// <summary>
    /// The tests have their folders in the temp folder, which the program rightly refuses as a part of AppData. So
    /// here a folder in the sandbox plays the user's own folder. Everything else is as in the program.
    /// </summary>
    public abstract ITidyService Tidy(AppPaths paths, IFileOperations files, IAssistant assistant, string userProfile);

    /// <summary>Exactly as the program makes it, with the protected places of this computer.</summary>
    public abstract ITidyService TidyOnThisComputer(AppPaths paths, IFileOperations files, IAssistant assistant);

    /// <summary>As <see cref="TidyOnThisComputer"/>, but without the places the temp folder lies in.</summary>
    public abstract ITidyService TidyOnThisComputerExceptTemp(AppPaths paths, IFileOperations files, IAssistant assistant);

    /// <summary>The program's own moves. The Recycle Bin is always the pretend one.</summary>
    public abstract void Move(string source, string destination);

    public abstract IKeyStore Keys(AppPaths paths);

    public abstract ISmartSearch Search(IFileIndex index, IAssistant assistant, Func<AppSettings> settings);

    [SuppressMessage("Reliability", "CA2000", Justification = "The service only owns a lock.")]
    private sealed class RealSubject : Subject
    {
        public override string Mask(string text) => CprMasker.Mask(text);

        public override IIndexControl Indexer(AppPaths paths, Func<AppSettings> settings) => new FileIndexer(paths, settings);

        public override ITidyService Tidy(AppPaths paths, IFileOperations files, IAssistant assistant, string userProfile) =>
            new TidyService(paths, files, assistant, () => new AppSettings(), null, ProtectedPlaces.ForUser(userProfile, [], []));

        public override ITidyService TidyOnThisComputer(AppPaths paths, IFileOperations files, IAssistant assistant) =>
            new TidyService(paths, files, assistant, () => new AppSettings());

        public override ITidyService TidyOnThisComputerExceptTemp(AppPaths paths, IFileOperations files, IAssistant assistant)
        {
            var places = ProtectedPlaces.OnThisComputer(paths);
            var temp = Path.GetFullPath(Path.GetTempPath());
            return new TidyService(paths, files, assistant, () => new AppSettings(), null, places with
            {
                Inside = [.. places.Inside.Where(place => !temp.StartsWith(place.Path + "\\", StringComparison.OrdinalIgnoreCase))],
            });
        }

        public override void Move(string source, string destination) => new DesktopFiles().Move(source, destination);

        public override IKeyStore Keys(AppPaths paths) => new KeyStore(paths);

        public override ISmartSearch Search(IFileIndex index, IAssistant assistant, Func<AppSettings> settings) =>
            new SmartSearch(new SearchEngine(index), new QueryParser(), index, assistant, settings);
    }

    private sealed class ToySubject : Subject
    {
        public override string Mask(string text) => ToyMasker.Mask(text);

        public override IIndexControl Indexer(AppPaths paths, Func<AppSettings> settings) => new ToyIndexer(paths, settings);

        public override ITidyService Tidy(AppPaths paths, IFileOperations files, IAssistant assistant, string userProfile) =>
            new ToyTidy(paths, files, assistant, refuseTemp: false);

        public override ITidyService TidyOnThisComputer(AppPaths paths, IFileOperations files, IAssistant assistant) =>
            new ToyTidy(paths, files, assistant, refuseTemp: true);

        public override ITidyService TidyOnThisComputerExceptTemp(AppPaths paths, IFileOperations files, IAssistant assistant) =>
            new ToyTidy(paths, files, assistant, refuseTemp: false);

        public override void Move(string source, string destination) => File.Move(LongPath.Of(source), LongPath.Of(destination), overwrite: false);

        public override IKeyStore Keys(AppPaths paths) => new ToyKeyStore(paths);

        public override ISmartSearch Search(IFileIndex index, IAssistant assistant, Func<AppSettings> settings) =>
            new ToySearch(index, assistant, settings);
    }
}
