using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Stifinder.Menu;

/// <summary>
/// Packs the manifest and the pictures with the packer that is part of Windows, so the Windows SDK is not needed.
/// Windows checks the manifest at the same time and refuses one with errors.
/// </summary>
internal static class Packer
{
    private const uint Read = 0x20;
    private const uint CreateForWriting = 0x1001;

    public static int Main(string[] arguments)
    {
        if (arguments is not ["pak", var folder, var output])
        {
            Console.Error.WriteLine("Brug: StifinderPakker.exe pak <mappe med AppxManifest.xml> <pakke.msix>");
            return 2;
        }

        try
        {
            Pack(Path.GetFullPath(folder), Path.GetFullPath(output));
            return 0;
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine($"Pakken kunne ikke laves: {e.Message}");
            return 1;
        }
    }

    private static void Pack(string folder, string output)
    {
        var factory = (IAppxFactory)new AppxFactory();
        Marshal.ThrowExceptionForHR(CreateUri("http://www.w3.org/2001/04/xmlenc#sha256", 1, IntPtr.Zero, out var hash));
        var settings = new PackageSettings { ForceZip32 = 1, HashMethod = hash };
        var package = Open(output, CreateForWriting);
        try
        {
            factory.CreatePackageWriter(package, in settings, out var writer);
            foreach (var picture in Directory.GetFiles(folder, "*.png"))
            {
                const int none = 0;
                writer.AddPayloadFile(Path.GetFileName(picture), "image/png", none, Open(picture, Read));
            }

            writer.Close(Open(Path.Combine(folder, "AppxManifest.xml"), Read));
        }
        finally
        {
            Marshal.FinalReleaseComObject(package);
            Marshal.Release(hash);
        }

        // Read it back, which is what the installation does first.
        factory.CreatePackageReader(Open(output, Read), out _);
    }

    private static IStream Open(string path, uint mode)
    {
        SHCreateStreamOnFileEx(path, mode, 0x80, mode == CreateForWriting, null, out var stream);
        return stream;
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void SHCreateStreamOnFileEx(string path, uint mode, uint attributes, [MarshalAs(UnmanagedType.Bool)] bool create, IStream? template, out IStream stream);

    [DllImport("urlmon.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CreateUri(string text, uint flags, IntPtr reserved, out IntPtr uri);

    [StructLayout(LayoutKind.Sequential)]
    private struct PackageSettings
    {
        public int ForceZip32;
        public IntPtr HashMethod;
    }

    [ComImport]
    [Guid("5842a140-ff9f-4166-8f5c-62f5b7b0c781")]
    private class AppxFactory;

    [ComImport]
    [Guid("beb94909-e451-438b-b5a7-d79e767b75d8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAppxFactory
    {
        void CreatePackageWriter(IStream output, in PackageSettings settings, out IAppxPackageWriter writer);

        void CreatePackageReader(IStream input, out IntPtr reader);
    }

    [ComImport]
    [Guid("9099e33b-246f-41e4-881a-008eb613f858")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAppxPackageWriter
    {
        void AddPayloadFile([MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string contentType, int compression, IStream content);

        void Close(IStream manifest);
    }
}
