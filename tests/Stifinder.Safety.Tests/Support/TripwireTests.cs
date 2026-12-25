using Stifinder.Fixtures;

namespace Stifinder.Safety.Tests.Support;

/// <summary>The tests about OneDrive are only worth something if the wire is tripped by reading and by nothing else.</summary>
public sealed class TripwireTests : IDisposable
{
    private readonly Sandbox _box = new();

    public void Dispose() => _box.Dispose();

    [Fact]
    public void Reading_a_file_trips_the_wire()
    {
        using var wire = new Tripwire(_box.Write("fil.txt", "indhold"));

        File.ReadAllText(_box.In("fil.txt"));

        Assert.True(SpinWait.SpinUntil(() => wire.WasOpened, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Looking_at_name_size_and_attributes_does_not_trip_the_wire()
    {
        // Another program, such as a virus scanner, can open a new file. It does not open all three.
        var wires = Enumerable.Range(1, 3).Select(i => new Tripwire(_box.Write($"fil {i}.txt", "indhold"))).ToList();

        foreach (var file in new DirectoryInfo(_box.Root).GetFiles())
        {
            _ = (file.Length, File.GetAttributes(file.FullName), File.GetLastWriteTimeUtc(file.FullName), file.Exists);
        }

        Assert.Contains(wires, wire => !wire.WasOpened);
        wires.ForEach(wire => wire.Dispose());
    }
}
