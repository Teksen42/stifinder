using System.Runtime.InteropServices;

namespace Stifinder.App.Shell;

/// <summary>Windows' own message box, for when there is no window yet.</summary>
internal static partial class NativeMessage
{
    private const uint Information = 0x40;
    private const uint InFront = 0x10000;

    public static void Show(string text) => _ = MessageBoxW(0, text, "Stifinder", Information | InFront);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBoxW(nint owner, string text, string caption, uint type);
}
