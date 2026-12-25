using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Stifinder.Fixtures;

/// <summary>
/// Tells whether anybody opened a file to read or change it. Windows gives one program the right to be asked first
/// (an oplock); looking at the name, size and attributes does not count as opening, exactly as with OneDrive.
/// Whoever opens the file is let through as soon as the wire has gone.
/// </summary>
public sealed unsafe partial class Tripwire : IDisposable
{
    private const uint RequestBatchOplock = 0x00090008;
    private const int Pending = 997;

    private readonly SafeFileHandle _file;
    private readonly ManualResetEvent _broken = new(false);
    private readonly RegisteredWaitHandle _wait;
    private NativeOverlapped* _overlapped;
    private int _tripped;

    public Tripwire(string path)
    {
        _file = CreateFile(path, 0x80000000, 7, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        if (_file.IsInvalid)
        {
            throw new Win32Exception();
        }

        _overlapped = (NativeOverlapped*)NativeMemory.AllocZeroed((nuint)sizeof(NativeOverlapped));
        _overlapped->EventHandle = _broken.SafeWaitHandle.DangerousGetHandle();
        if (DeviceIoControl(_file, RequestBatchOplock, IntPtr.Zero, 0, IntPtr.Zero, 0, IntPtr.Zero, _overlapped) || Marshal.GetLastPInvokeError() != Pending)
        {
            throw new Win32Exception();
        }

        _wait = ThreadPool.RegisterWaitForSingleObject(_broken, OnBroken, null, Timeout.Infinite, executeOnlyOnce: true);
    }

    public bool WasOpened => Volatile.Read(ref _tripped) != 0;

    public void Dispose()
    {
        _wait.Unregister(null);

        // Closing the file ends the request and sets the event; only then may the memory go.
        _file.Dispose();
        _broken.WaitOne(TimeSpan.FromSeconds(5));
        NativeMemory.Free(_overlapped);
        _overlapped = null;
        _broken.Dispose();
    }

    private void OnBroken(object? state, bool timedOut)
    {
        Interlocked.Exchange(ref _tripped, 1);
        _file.Dispose();
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, IntPtr input, int inputSize, IntPtr output, int outputSize, IntPtr returned, NativeOverlapped* overlapped);
}
