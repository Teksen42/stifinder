namespace Stifinder.Core.Indexing;

/// <summary>Everything about the indexer the tests need to turn on. The program always uses the values here.</summary>
internal sealed record IndexerOptions
{
    /// <summary>How long it has to be quiet before a change is looked at. Programs write a file in several steps.</summary>
    public TimeSpan WatchDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>The longest a change waits when it never gets quiet.</summary>
    public TimeSpan LongestWatchDelay { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>How often a file that keeps changing, such as a log, is read again.</summary>
    public TimeSpan BusyFileDelay { get; init; } = TimeSpan.FromMinutes(1);

    public int WatchBuffer { get; init; } = 64 * 1024;

    public TimeSpan PublishInterval { get; init; } = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// How often, at most, the words of removed and changed texts are cleared out of the database file. It writes the
    /// whole full-text table anew, so a log file that changes every minute must not set it off every minute.
    /// </summary>
    public TimeSpan ScrubInterval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>How long to look for words like a misspelled one. It is done while the user is typing.</summary>
    public TimeSpan LookForWords { get; init; } = TimeSpan.FromMilliseconds(40);

    public TimeSpan TextTimeout { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan PictureTimeout { get; init; } = TimeSpan.FromSeconds(90);

    public TimeSpan BatteryCheckInterval { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>How many files are read or forgotten before the memory it took is given back.</summary>
    public int ManyFiles { get; init; } = 200;

    /// <summary>
    /// The program stays open all day, so it gives back what thousands of documents took instead of keeping it until it is needed.
    /// </summary>
    public Action GiveMemoryBack { get; init; } = () => GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);

    public int TextThreads { get; init; } = Math.Clamp(Environment.ProcessorCount / 4, 1, 4);

    public int PictureThreads { get; init; } = Environment.ProcessorCount >= 8 ? 2 : 1;

    public ReadLimits Limits { get; init; } = new();

    public Func<bool> IsBatteryLow { get; init; } = PowerStatus.IsBatteryLow;

    public Func<bool> CanReadPictures { get; init; } = () => PictureText.IsAvailable;

    public Func<string, FileReader, ReadLimits, CancellationToken, FileTextResult> ReadText { get; init; } = FileText.Read;

    public Func<string, FileReader, ReadLimits, CancellationToken, MaskedText> ReadPicture { get; init; } =
        (path, reader, limits, cancellationToken) => reader == FileReader.Pdf
            ? PictureText.ReadPdf(path, limits, cancellationToken)
            : PictureText.ReadPicture(path, limits, cancellationToken);
}
