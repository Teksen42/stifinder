using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Stifinder.Core.Indexing;

/// <summary>
/// A Windows job object: a fence around the reading processes. Windows itself stops them when the program is gone,
/// also when it was stopped the hard way, and holds them to a limit of memory that a file cannot talk its way past.
/// </summary>
internal sealed partial class ProcessJob : IDisposable
{
    private const int ExtendedLimitInformation = 9;
    private const int BasicUiRestrictions = 4;
    private const uint ActiveProcessLimit = 0x8;
    private const uint ProcessMemoryLimit = 0x100;
    private const uint JobMemoryLimit = 0x200;
    private const uint DieOnUnhandledException = 0x400;
    private const uint KillOnJobClose = 0x2000;

    // Nothing a reader needs: other programs' windows, the clipboard, the desktop, logging the user off, the settings of the screen.
    private const uint AllUiRestrictions = 0xFF;

    private readonly SafeFileHandle _handle;

    /// <param name="processMemory">The most one process may set aside, in bytes.</param>
    /// <param name="jobMemory">The most all of them may set aside together.</param>
    /// <param name="processes">The most processes at a time, so one that is taken over cannot start a crowd.</param>
    public ProcessJob(long processMemory, long jobMemory, int processes)
    {
        _handle = CreateJobObject(IntPtr.Zero, null);
        if (_handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        var limits = new ExtendedLimits
        {
            LimitFlags = ActiveProcessLimit | ProcessMemoryLimit | JobMemoryLimit | DieOnUnhandledException | KillOnJobClose,
            ActiveProcesses = (uint)processes,
            ProcessMemory = (nuint)processMemory,
            JobMemory = (nuint)jobMemory,
        };
        var ui = AllUiRestrictions;
        unsafe
        {
            if (!SetInformationJobObject(_handle, ExtendedLimitInformation, &limits, (uint)sizeof(ExtendedLimits)) ||
                !SetInformationJobObject(_handle, BasicUiRestrictions, &ui, sizeof(uint)))
            {
                var error = Marshal.GetLastPInvokeError();
                _handle.Dispose();
                throw new Win32Exception(error);
            }
        }
    }

    public void Add(Process process)
    {
        if (!AssignProcessToJobObject(_handle, process.Handle))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    /// <summary>Stops every process in the job.</summary>
    public void Dispose() => _handle.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcesses;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
        public ulong ReadOperations;
        public ulong WriteOperations;
        public ulong OtherOperations;
        public ulong ReadTransfer;
        public ulong WriteTransfer;
        public ulong OtherTransfer;
        public nuint ProcessMemory;
        public nuint JobMemory;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateJobObject(IntPtr security, string? name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetInformationJobObject(SafeFileHandle job, int kind, void* information, uint length);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
}
