using System.Collections.Concurrent;
using Stifinder.Core.Model;
using Stifinder.Fixtures;

namespace Stifinder.Safety.Tests.Support;

/// <summary>
/// Real moves in the sandbox, and a folder that plays the Recycle Bin. Keeps the promises of
/// <see cref="IFileOperations"/>: it throws when the destination exists and never overwrites.
/// </summary>
public sealed class PretendFiles(string bin) : IFileOperations
{
    private readonly ConcurrentQueue<string> _log = new();
    private int _calls;

    /// <summary>Runs before each change with its number, from 1. Can throw, or change the disk behind the program's back.</summary>
    public Action<int, string>? Before { get; set; }

    /// <summary>Runs when a change has been made, before the caller hears about it.</summary>
    public Action<int, string>? After { get; set; }

    public IReadOnlyCollection<string> Log => _log;

    public int Calls => _calls;

    public void Move(string source, string destination) => Change(source, () =>
    {
        var (from, to) = (LongPath.Of(source), LongPath.Of(destination));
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

        _log.Enqueue($"flyt {source} -> {destination}");
    });

    public void Recycle(string path) => Change(path, () =>
    {
        var to = LongPath.Of(Path.Combine(bin, Guid.NewGuid().ToString("N")));
        var from = LongPath.Of(path);
        if (Directory.Exists(from))
        {
            Directory.Move(from, to);
        }
        else
        {
            File.Move(from, to, overwrite: false);
        }

        _log.Enqueue($"papirkurv {path}");
    });

    private void Change(string path, Action change)
    {
        var number = Interlocked.Increment(ref _calls);
        Before?.Invoke(number, path);
        change();
        After?.Invoke(number, path);
    }
}
