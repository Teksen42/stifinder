using Stifinder.Core;
using Stifinder.Core.Ai;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Core.Search;
using Stifinder.Core.Settings;
using Stifinder.Core.Tidy;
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

    public abstract ITidyService Tidy(AppPaths paths, IFileOperations files, IAssistant assistant, Func<AppSettings> settings);

    public abstract IKeyStore Keys(AppPaths paths);

    public abstract ISmartSearch Search(IFileIndex index, IAssistant assistant, Func<AppSettings> settings);

    private sealed class RealSubject : Subject
    {
        public override string Mask(string text) => CprMasker.Mask(text);

        public override IIndexControl Indexer(AppPaths paths, Func<AppSettings> settings) => new FileIndexer(paths, settings);

        public override ITidyService Tidy(AppPaths paths, IFileOperations files, IAssistant assistant, Func<AppSettings> settings) =>
            new TidyService(paths, files, assistant, settings);

        public override IKeyStore Keys(AppPaths paths) => new KeyStore(paths);

        public override ISmartSearch Search(IFileIndex index, IAssistant assistant, Func<AppSettings> settings) =>
            new SmartSearch(new SearchEngine(index), new QueryParser(), index, assistant, settings);
    }

    private sealed class ToySubject : Subject
    {
        public override string Mask(string text) => ToyMasker.Mask(text);

        public override IIndexControl Indexer(AppPaths paths, Func<AppSettings> settings) => new ToyIndexer(paths, settings);

        public override ITidyService Tidy(AppPaths paths, IFileOperations files, IAssistant assistant, Func<AppSettings> settings) =>
            new ToyTidy(paths, files, assistant);

        public override IKeyStore Keys(AppPaths paths) => new ToyKeyStore(paths);

        public override ISmartSearch Search(IFileIndex index, IAssistant assistant, Func<AppSettings> settings) =>
            new ToySearch(index, assistant, settings);
    }
}
