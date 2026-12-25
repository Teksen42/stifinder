using System.Globalization;
using Stifinder.Core.Model;
using Stifinder.Core.Tests.Evaluation;

namespace Stifinder.Core.Tests.Search;

/// <summary>Made-up files for the search tests. Ids count from 1 in the order the files are added.</summary>
internal sealed class FakeFiles
{
    public const string Root = @"C:\Users\test";

    /// <summary>"Now" in the search tests, in UTC. It is 10:30 in Copenhagen, on a Friday.</summary>
    public static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 30, 0, TimeSpan.Zero);

    private readonly List<FileEntry> _entries = [];
    private readonly Dictionary<long, string> _texts = [];

    /// <param name="path">Relative to <see cref="Root"/>. A name without a dot is a folder.</param>
    /// <param name="modified">Date in UTC, a year before now when left out.</param>
    public FakeFiles Add(string path, string? modified = null, string? text = null, long size = 1000, string? created = null)
    {
        var full = Path.Combine(Root, path);
        var name = Path.GetFileName(full);
        var isFolder = !name.Contains('.', StringComparison.Ordinal);
        var extension = isFolder ? "" : Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
        var time = Date(modified ?? "2025-11-20");
        var id = _entries.Count + 1;
        _entries.Add(new FileEntry(
            id, full, name, Path.GetDirectoryName(full)!, extension,
            isFolder ? FileKind.Folder : FileKinds.FromExtension(extension),
            isFolder ? 0 : size, time, created is null ? time : Date(created),
            text is null ? ContentState.NotApplicable : ContentState.Indexed));
        if (text is not null)
        {
            _texts[id] = text;
        }

        return this;
    }

    public InMemoryFileIndex Build() => new(_entries, _texts);

    private static DateTime Date(string text) =>
        DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}

/// <summary>A clock that stands still in Copenhagen.</summary>
internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override TimeZoneInfo LocalTimeZone => QueryParserTests.Copenhagen;

    public override DateTimeOffset GetUtcNow() => now;
}
