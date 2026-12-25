using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Stifinder.Menu;

/// <summary>
/// "Åbn i IntelliJ" in the first right-click menu in Windows 11. Windows runs it in a process of its own (dllhost), so a
/// fault here cannot take Explorer down. It knows nothing itself: the program's ordinary menu entry, which Stifinder
/// keeps up to date, says which icon and which program to use. Without that entry this one is hidden.
/// </summary>
[ComVisible(true)]
[Guid(ClassId)]
[ClassInterface(ClassInterfaceType.None)]
public sealed class OpenInIntelliJ : IExplorerCommand
{
    // Also in pakke/AppxManifest.xml.
    internal const string ClassId = "2F4B8C5E-7D1A-4E63-9B0C-5A8E3D6F1C27";

    private const string Verbs = @"Software\Classes\Directory\shell\";
    private const int Ok = 0;
    private const int NotImplemented = unchecked((int)0x80004001);
    private const int Failed = unchecked((int)0x80004005);

    public int GetTitle(IShellItemArray? items, out IntPtr title)
    {
        title = Marshal.StringToCoTaskMemUni("Åbn i IntelliJ");
        return Ok;
    }

    public int GetIcon(IShellItemArray? items, out IntPtr icon)
    {
        var path = IconOf("Stifinder.2.IntelliJ");
        icon = path is null ? IntPtr.Zero : Marshal.StringToCoTaskMemUni(path);
        return path is null ? NotImplemented : Ok;
    }

    public int GetState(IShellItemArray? items, bool okToBeSlow, out int state)
    {
        const int enabled = 0;
        const int hidden = 2;
        state = IconOf("Stifinder.2.IntelliJ") is null || Program is null ? hidden : enabled;
        return Ok;
    }

    public int Invoke(IShellItemArray? items, IntPtr context)
    {
        if (items is null || Program is not { } program)
        {
            return Failed;
        }

        try
        {
            items.GetCount(out var count);
            for (var i = 0u; i < count; i++)
            {
                items.GetItemAt(i, out var item);
                using var process = Process.Start(new ProcessStartInfo(program)
                {
                    UseShellExecute = true,
                    ArgumentList = { "--editor", "intellij", PathOf(item) },
                });
            }

            return Ok;
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException)
        {
            return Failed;
        }
    }

    public int GetToolTip(IShellItemArray? items, out IntPtr tip)
    {
        tip = IntPtr.Zero;
        return NotImplemented;
    }

    public int GetCanonicalName(out Guid name)
    {
        name = Guid.Empty;
        return Ok;
    }

    public int GetFlags(out int flags)
    {
        flags = 0;
        return Ok;
    }

    public int EnumSubCommands(out IntPtr commands)
    {
        commands = IntPtr.Zero;
        return NotImplemented;
    }

    /// <summary>Stifinder.exe, which is also the icon of its own menu entry.</summary>
    private static string? Program => IconOf("Stifinder.3.Vis") is { } path && File.Exists(path) ? path : null;

    private static string? IconOf(string verb)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Verbs + verb);
        return key?.GetValue("Icon") as string;
    }

    private static string PathOf(IShellItem item)
    {
        const uint fileSystemPath = 0x80058000;
        item.GetDisplayName(fileSystemPath, out var pointer);
        try
        {
            return Marshal.PtrToStringUni(pointer) ?? "";
        }
        finally
        {
            Marshal.FreeCoTaskMem(pointer);
        }
    }
}

// The order of the methods is the order in shobjidl_core.h, and must stay that way.
[ComVisible(true)]
[ComImport]
[Guid("a08ce4d0-fa25-44ab-b57c-c7b1c323e0b9")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IExplorerCommand
{
    [PreserveSig]
    int GetTitle(IShellItemArray? items, out IntPtr title);

    [PreserveSig]
    int GetIcon(IShellItemArray? items, out IntPtr icon);

    [PreserveSig]
    int GetToolTip(IShellItemArray? items, out IntPtr tip);

    [PreserveSig]
    int GetCanonicalName(out Guid name);

    [PreserveSig]
    int GetState(IShellItemArray? items, [MarshalAs(UnmanagedType.Bool)] bool okToBeSlow, out int state);

    [PreserveSig]
    int Invoke(IShellItemArray? items, IntPtr context);

    [PreserveSig]
    int GetFlags(out int flags);

    [PreserveSig]
    int EnumSubCommands(out IntPtr commands);
}

[ComImport]
[Guid("b63ea76d-1f85-456f-a19c-48159efa858b")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IShellItemArray
{
    void BindToHandler(IntPtr context, in Guid handler, in Guid id, out IntPtr result);

    void GetPropertyStore(int flags, in Guid id, out IntPtr store);

    void GetPropertyDescriptionList(IntPtr key, in Guid id, out IntPtr list);

    void GetAttributes(int kind, uint mask, out uint attributes);

    void GetCount(out uint count);

    void GetItemAt(uint index, out IShellItem item);

    void EnumItems(out IntPtr items);
}

[ComImport]
[Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IShellItem
{
    void BindToHandler(IntPtr context, in Guid handler, in Guid id, out IntPtr result);

    void GetParent(out IShellItem parent);

    void GetDisplayName(uint kind, out IntPtr name);

    void GetAttributes(uint mask, out uint attributes);

    void Compare(IShellItem other, uint hint, out int order);
}
