using System.Collections.Concurrent;
using Stifinder.Core.Model;
using Stifinder.Fixtures;

namespace Stifinder.Safety.Tests.Support;

/// <summary>One call to <see cref="PretendFiles"/>. The numbers begin at 1, and the destination is null for the Recycle Bin.</summary>
public sealed record Change(int Number, string Source, string? Destination);

/// <summary>
/// Real moves in the sandbox, and a folder that plays the Recycle Bin. Keeps the promises of
/// <see cref="IFileOperations"/>: it throws when the destination exists and never overwrites.
/// </summary>
public sealed class PretendFiles(string bin) : IFileOperations
{
    private readonly ConcurrentQueue<Change> _done = new();
    private int _calls;

    /// <summary>Runs before each change. Can throw, or change the disk behind the program's back.</summary>
    public Action<Change>? Before { get; set; }

    /// <summary>Runs when a change has been made, before the caller hears about it.</summary>
    public Action<Change>? After { get; set; }

    /// <summary>The changes that went through, in the order they were made.</summary>
    public IReadOnlyCollection<Change> Done => _done;

    public int Calls => _calls;

    public void Move(string source, string destination) => Make(source, destination, () =>
    {
        var (from, to) = (Full(source), Full(destination));
        if (File.Exists(to) || Directory.Exists(to))
        {
            throw new IOException($"Der findes allerede noget med navnet {destination}.");
        }

        if (Directory.Exists(from))
        {
            Directory.Move(from, to);
        }
        else
        {
            File.Move(from, to, overwrite: false);
        }
    });

    public void Recycle(string path) => Make(path, null, () =>
    {
        var to = LongPath.Of(Path.Combine(bin, Guid.NewGuid().ToString("N")));
        var from = Full(path);
        if (Directory.Exists(from))
        {
            Directory.Move(from, to);
        }
        else
        {
            File.Move(from, to, overwrite: false);
        }
    });

    private static string Full(string path) => LongPath.Of(Path.GetFullPath(path));

    private void Make(string source, string? destination, Action change)
    {
        var info = new Change(Interlocked.Increment(ref _calls), source, destination);
        Before?.Invoke(info);
        change();
        _done.Enqueue(info);
        After?.Invoke(info);
    }
}
