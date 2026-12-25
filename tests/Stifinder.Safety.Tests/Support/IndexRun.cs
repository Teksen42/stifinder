using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Safety.Tests.Subjects;

namespace Stifinder.Safety.Tests.Support;

/// <summary>Indexes the sandbox and waits until all text has been read.</summary>
public static class IndexRun
{
    /// <summary>Far more than any of these folders need, so only an indexer that hangs reaches it.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    public static async Task<IIndexControl> CompleteAsync(Sandbox box, bool readImages = false)
    {
        var settings = new AppSettings { IndexedFolders = [box.Root], ReadTextInImages = readImages };
        var index = Subject.Current.Indexer(box.Data, () => settings);
        try
        {
            await index.StartAsync(TestContext.Current.CancellationToken).WaitAsync(Patience, TestContext.Current.CancellationToken);
            await WaitAsync(index);
            return index;
        }
        catch
        {
            // An indexer that hangs may hang here too. It is left behind, so the test fails instead of never ending.
            await Task.WhenAny(index.DisposeAsync().AsTask(), Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None));
            throw;
        }
    }

    public static Task WaitAsync(IIndexControl index) =>
        index.WaitForIdleAsync(TestContext.Current.CancellationToken).WaitAsync(Patience, TestContext.Current.CancellationToken);
}
