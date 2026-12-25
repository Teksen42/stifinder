using Stifinder.Fixtures;

namespace Stifinder.Safety.Tests.Support;

/// <summary>
/// Files that look as if OneDrive only has them in the cloud, with a <see cref="Tripwire"/> on each. OneDrive sets three
/// marks: offline, recall on open and recall on read. A program may only set the first, so that is the one used here.
/// </summary>
public sealed class CloudFolder : IDisposable
{
    private readonly List<Tripwire> _wires = [];

    /// <summary>Three copies of the same content, because another program could open one of them by chance.</summary>
    public CloudFolder(Sandbox box, string content, string extension = ".txt")
    {
        ArgumentNullException.ThrowIfNull(box);
        Paths = [.. Enumerable.Range(1, 3).Select(i => box.WriteOld($"kun i skyen {i}{extension}", content))];
        foreach (var path in Paths)
        {
            File.SetAttributes(path, FileAttributes.Offline);
            _wires.Add(new Tripwire(path));
        }
    }

    public IReadOnlyList<string> Paths { get; }

    /// <summary>A program that reads files that are only in the cloud reads all three.</summary>
    public bool WereAllOpened => _wires.TrueForAll(wire => wire.WasOpened);

    public void Dispose() => _wires.ForEach(wire => wire.Dispose());
}
