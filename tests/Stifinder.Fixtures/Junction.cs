using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Stifinder.Fixtures;

/// <summary>A folder that is really another folder. Unlike a symbolic link it takes no special rights to make.</summary>
public static partial class Junction
{
    private const uint SetReparsePoint = 0x000900A4;
    private const uint MountPoint = 0xA0000003;

    public static void Create(string link, string target)
    {
        Directory.CreateDirectory(link);
        var shown = Path.GetFullPath(target);
        var real = Encoding.Unicode.GetBytes(@"\??\" + shown);
        var print = Encoding.Unicode.GetBytes(shown);

        // REPARSE_DATA_BUFFER: tag, length, reserved, four offsets and lengths, then both names with a closing zero.
        var buffer = new byte[16 + real.Length + 2 + print.Length + 2];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, MountPoint);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4), (ushort)(buffer.Length - 8));
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(10), (ushort)real.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(12), (ushort)(real.Length + 2));
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(14), (ushort)print.Length);
        real.CopyTo(buffer, 16);
        print.CopyTo(buffer, 16 + real.Length + 2);

        // Write access, open the folder itself, and do not follow a link that is already there.
        using var handle = CreateFile(link, 0x40000000, 0, IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero);
        if (handle.IsInvalid || !DeviceIoControl(handle, SetReparsePoint, buffer, buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
        {
            throw new Win32Exception();
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, IntPtr output, int outputSize, out int returned, IntPtr overlapped);
}
