using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace Stifinder.Core.Windows;

[Flags]
internal enum OperationFlags : uint
{
    None = 0,
    Silent = 0x0004,
    RenameOnCollision = 0x0008,
    NoConfirmation = 0x0010,
    AllowUndo = 0x0040,
    NoConfirmMakeFolder = 0x0200,
    NoErrorUi = 0x0400,
    NoConnectedElements = 0x2000,
    WantNukeWarning = 0x4000,
    RecycleOnDelete = 0x0008_0000,
    EarlyFailure = 0x0010_0000,
    PreserveFileExtensions = 0x0020_0000,
    AddUndoRecord = 0x2000_0000,
}

/// <summary>
/// Copies, moves and recycles through IFileOperation, the same code Explorer uses.
///
/// The flags only ask for the Recycle Bin. Windows calls the listener before each delete, and when it does not intend to
/// recycle the item, the listener answers "stop" and nothing is touched. That does not cover everything (a file larger
/// than the bin is announced as recycled), so <see cref="RecycleGuard"/> has to be asked first.
/// </summary>
internal sealed class ShellFileOperation : IFileOperationEngine
{
    /// <summary>Only for the test that shows a permanent delete is stopped.</summary>
    internal const OperationFlags DeleteForGoodInTests = OperationFlags.Silent | OperationFlags.NoConfirmation | OperationFlags.NoErrorUi;

    private const int Cancelled = unchecked((int)0x800704C7);
    private const uint FileSystemPath = 0x80058000;

    public FileOperationResult Run(FileOperationRequest request) => Run(request, Flags(request));

    internal static OperationFlags Flags(FileOperationRequest request)
    {
        // Without NoConnectedElements, "side.html" takes the folder "side_files" with it.
        var flags = OperationFlags.NoConnectedElements;
        if (request.Operation == FileOperation.Recycle)
        {
            flags |= OperationFlags.RecycleOnDelete | OperationFlags.AllowUndo | OperationFlags.WantNukeWarning | OperationFlags.NoConfirmation;
        }
        else
        {
            flags |= OperationFlags.NoConfirmMakeFolder;
        }

        if (request.KeepBoth)
        {
            flags |= OperationFlags.RenameOnCollision | OperationFlags.PreserveFileExtensions;
        }

        return flags | (request.Silent
            ? OperationFlags.Silent | OperationFlags.NoErrorUi | OperationFlags.EarlyFailure
            : OperationFlags.AddUndoRecord);
    }

    /// <summary>The shell needs a thread of the kind windows run on. The window's own thread is one, a worker thread is not.</summary>
    internal static FileOperationResult Run(FileOperationRequest request, OperationFlags flags)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            return Perform(request, flags);
        }

        FileOperationResult? result = null;
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = Perform(request, flags);
            }
            catch (Exception e) when (e is IOException or COMException)
            {
                failure = ExceptionDispatchInfo.Capture(e);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
        return result!;
    }

    private static FileOperationResult Perform(FileOperationRequest request, OperationFlags flags)
    {
        var operation = (IFileOperation)new FileOperationClass();
        try
        {
            var listener = new Listener();
            operation.Advise(listener, out var cookie);
            operation.SetOperationFlags((uint)flags);
            if (request.Owner != IntPtr.Zero)
            {
                operation.SetOwnerWindow(request.Owner);
            }

            var target = request.TargetFolder is null ? null : Item(request.TargetFolder);
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in request.Paths)
            {
                var item = Item(path);
                names[NameOf(item)] = path;
                switch (request.Operation)
                {
                    case FileOperation.Copy:
                        operation.CopyItem(item, target!, null, null);
                        break;
                    case FileOperation.Move:
                        operation.MoveItem(item, target!, null, null);
                        break;
                    default:
                        operation.DeleteItem(item, null);
                        break;
                }
            }

            var error = operation.PerformOperations();
            operation.GetAnyOperationsAborted(out var aborted);
            operation.Unadvise(cookie);
            aborted |= error == Cancelled;

            // When recycling, the caller looks at what was confirmed. That also covers an error halfway.
            if (error < 0 && !aborted && request.Operation != FileOperation.Recycle)
            {
                throw FileErrors.Explain(Marshal.GetExceptionForHR(error, new IntPtr(-1))!, request.Paths[0]);
            }

            var reason = listener.Failure is { } failure
                ? FileErrors.Known(failure.Result, names.GetValueOrDefault(failure.Name, failure.Name))
                : FileErrors.Known(error, request.Paths[0]);
            return new(
                aborted && !listener.Refused,
                [.. listener.Recycled.Select(name => names.GetValueOrDefault(name)).OfType<string>()],
                request.Operation == FileOperation.Recycle ? reason : null);
        }
        finally
        {
            Marshal.ReleaseComObject(operation);
        }
    }

    private static IShellItem Item(string path)
    {
        var id = typeof(IShellItem).GUID;
        var error = SHCreateItemFromParsingName(path, IntPtr.Zero, in id, out var item);
        return error < 0 ? throw FileErrors.Explain(Marshal.GetExceptionForHR(error, new IntPtr(-1))!, path) : item;
    }

    private static string NameOf(IShellItem item)
    {
        item.GetDisplayName(FileSystemPath, out var pointer);
        try
        {
            return Marshal.PtrToStringUni(pointer) ?? "";
        }
        finally
        {
            Marshal.FreeCoTaskMem(pointer);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr context, in Guid id, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    /// <summary>Hears about every item before and after. Returning an error before stops the whole operation.</summary>
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    private sealed class Listener : IFileOperationProgressSink
    {
        private const int Ok = 0;
        private const int Abort = unchecked((int)0x80004004);

        // TSF_DELETE_RECYCLE_IF_POSSIBLE. Windows leaves it out when the item is about to be deleted for good.
        private const uint WillBeRecycled = 0x80;

        public List<string> Recycled { get; } = [];

        public bool Refused { get; private set; }

        /// <summary>The first item Windows could not delete, and its number for why.</summary>
        public (string Name, int Result)? Failure { get; private set; }

        public int PreDeleteItem(uint flags, IShellItem item)
        {
            if ((flags & WillBeRecycled) != 0)
            {
                return Ok;
            }

            Refused = true;
            return Abort;
        }

        public int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? inRecycleBin)
        {
            // Windows hands over the item in the bin, and nothing when the item was deleted for good.
            if (result >= 0 && inRecycleBin is not null)
            {
                Recycled.Add(NameOf(item));
            }
            else if (result < 0)
            {
                Failure ??= (NameOf(item), result);
            }

            return Ok;
        }

        public int StartOperations() => Ok;

        public int FinishOperations(int result) => Ok;

        public int PreRenameItem(uint flags, IShellItem item, string? newName) => Ok;

        public int PostRenameItem(uint flags, IShellItem item, string? newName, int result, IShellItem? created) => Ok;

        public int PreMoveItem(uint flags, IShellItem item, IShellItem target, string? newName) => Ok;

        public int PostMoveItem(uint flags, IShellItem item, IShellItem target, string? newName, int result, IShellItem? created) => Ok;

        public int PreCopyItem(uint flags, IShellItem item, IShellItem target, string? newName) => Ok;

        public int PostCopyItem(uint flags, IShellItem item, IShellItem target, string? newName, int result, IShellItem? created) => Ok;

        public int PreNewItem(uint flags, IShellItem target, string? newName) => Ok;

        public int PostNewItem(uint flags, IShellItem target, string? newName, string? template, uint attributes, int result, IShellItem? created) => Ok;

        public int UpdateProgress(uint total, uint done) => Ok;

        public int ResetTimer() => Ok;

        public int PauseTimer() => Ok;

        public int ResumeTimer() => Ok;
    }

    [ComImport]
    [Guid("3ad05575-8857-4850-9277-11b85bdb8e09")]
    private class FileOperationClass;

    // The order of the methods below is the order in shobjidl_core.h, and must stay that way.
    [ComImport]
    [Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        void Advise(IFileOperationProgressSink sink, out uint cookie);

        void Unadvise(uint cookie);

        void SetOperationFlags(uint flags);

        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);

        void SetProgressDialog(IntPtr dialog);

        void SetProperties(IntPtr properties);

        void SetOwnerWindow(IntPtr owner);

        void ApplyPropertiesToItem(IShellItem item);

        void ApplyPropertiesToItems(IntPtr items);

        void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, IFileOperationProgressSink? sink);

        void RenameItems(IntPtr items, [MarshalAs(UnmanagedType.LPWStr)] string newName);

        void MoveItem(IShellItem item, IShellItem target, [MarshalAs(UnmanagedType.LPWStr)] string? newName, IFileOperationProgressSink? sink);

        void MoveItems(IntPtr items, IShellItem target);

        void CopyItem(IShellItem item, IShellItem target, [MarshalAs(UnmanagedType.LPWStr)] string? newName, IFileOperationProgressSink? sink);

        void CopyItems(IntPtr items, IShellItem target);

        void DeleteItem(IShellItem item, IFileOperationProgressSink? sink);

        void DeleteItems(IntPtr items);

        void NewItem(IShellItem target, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? template, IFileOperationProgressSink? sink);

        [PreserveSig]
        int PerformOperations();

        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [ComImport]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellItem
    {
        void BindToHandler(IntPtr context, in Guid handler, in Guid id, out IntPtr result);

        void GetParent(out IShellItem parent);

        void GetDisplayName(uint kind, out IntPtr name);

        void GetAttributes(uint mask, out uint attributes);

        void Compare(IShellItem other, uint hint, out int order);
    }

    [ComImport]
    [Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IFileOperationProgressSink
    {
        [PreserveSig]
        int StartOperations();

        [PreserveSig]
        int FinishOperations(int result);

        [PreserveSig]
        int PreRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string? newName);

        [PreserveSig]
        int PostRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string? newName, int result, IShellItem? created);

        [PreserveSig]
        int PreMoveItem(uint flags, IShellItem item, IShellItem target, [MarshalAs(UnmanagedType.LPWStr)] string? newName);

        [PreserveSig]
        int PostMoveItem(uint flags, IShellItem item, IShellItem target, [MarshalAs(UnmanagedType.LPWStr)] string? newName, int result, IShellItem? created);

        [PreserveSig]
        int PreCopyItem(uint flags, IShellItem item, IShellItem target, [MarshalAs(UnmanagedType.LPWStr)] string? newName);

        [PreserveSig]
        int PostCopyItem(uint flags, IShellItem item, IShellItem target, [MarshalAs(UnmanagedType.LPWStr)] string? newName, int result, IShellItem? created);

        [PreserveSig]
        int PreDeleteItem(uint flags, IShellItem item);

        [PreserveSig]
        int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? inRecycleBin);

        [PreserveSig]
        int PreNewItem(uint flags, IShellItem target, [MarshalAs(UnmanagedType.LPWStr)] string? newName);

        [PreserveSig]
        int PostNewItem(uint flags, IShellItem target, [MarshalAs(UnmanagedType.LPWStr)] string? newName, [MarshalAs(UnmanagedType.LPWStr)] string? template, uint attributes, int result, IShellItem? created);

        [PreserveSig]
        int UpdateProgress(uint total, uint done);

        [PreserveSig]
        int ResetTimer();

        [PreserveSig]
        int PauseTimer();

        [PreserveSig]
        int ResumeTimer();
    }
}
