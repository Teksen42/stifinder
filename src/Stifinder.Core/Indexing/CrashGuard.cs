using System.Buffers.Binary;
using Microsoft.Win32.SafeHandles;

namespace Stifinder.Core.Indexing;

/// <summary>
/// Remembers on disk which files are being read right now. Some files can take the whole process down (a stack
/// overflow cannot be caught), and without this the program would meet the same file at every start.
/// </summary>
internal sealed class CrashGuard : IDisposable
{
    private const int Slots = 64;
    private const int SlotSize = sizeof(long);
    private readonly Lock _gate = new();
    private readonly bool[] _taken = new bool[Slots];
    private readonly string _path;
    private readonly SafeFileHandle _file;

    private CrashGuard(string path, SafeFileHandle file, IReadOnlySet<long> suspects)
    {
        _path = path;
        _file = file;
        Suspects = suspects;
    }

    /// <summary>The files that were being read when the program last stopped without closing down.</summary>
    public IReadOnlySet<long> Suspects { get; }

    public static CrashGuard Open(string path)
    {
        var suspects = new HashSet<long>();
        var file = File.OpenHandle(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        var content = new byte[Slots * SlotSize];
        var length = RandomAccess.Read(file, content, 0);
        for (var i = 0; i + SlotSize <= length; i += SlotSize)
        {
            if (BinaryPrimitives.ReadInt64LittleEndian(content.AsSpan(i)) is > 0 and var id)
            {
                suspects.Add(id);
            }
        }

        RandomAccess.Write(file, new byte[Slots * SlotSize], 0);
        return new CrashGuard(path, file, suspects);
    }

    /// <summary>Call before a file is read. Returns the place to give to <see cref="Leave"/>.</summary>
    public int Enter(long fileId)
    {
        lock (_gate)
        {
            var slot = Array.IndexOf(_taken, false);
            if (slot >= 0)
            {
                _taken[slot] = true;
                Write(slot, fileId);
            }

            return slot;
        }
    }

    public void Leave(int slot)
    {
        lock (_gate)
        {
            if (slot >= 0)
            {
                _taken[slot] = false;
                Write(slot, 0);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_file.IsClosed)
            {
                return;
            }

            _file.Dispose();
            File.Delete(_path);
        }
    }

    private void Write(int slot, long value)
    {
        if (_file.IsClosed)
        {
            return;
        }

        Span<byte> content = stackalloc byte[SlotSize];
        BinaryPrimitives.WriteInt64LittleEndian(content, value);
        RandomAccess.Write(_file, content, slot * SlotSize);
    }
}
