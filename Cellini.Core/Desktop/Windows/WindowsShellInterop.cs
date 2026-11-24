using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Cellini.Core.Desktop.Windows;

/// <summary>
/// The parts of the Windows shell API that <see cref="WindowsDesktopShell"/> needs
/// </summary>
/// <remarks>Shell objects are apartment threaded; use them on an STA thread only.</remarks>
[SupportedOSPlatform("windows")]
internal static class WindowsShellInterop
{
    // CMF_DEFAULTONLY: only the default verb, so fewer shell extensions get loaded
    public const uint ContextMenuDefaultOnly = 0x00000001;

    public const uint ContextMenuFirstCommandId = 1;

    public const uint ContextMenuLastCommandId = 0x7FFF;

    public const int ShowNormal = 1;

    // ASSOCF_NOTRUNCATE | ASSOCF_INIT_IGNOREUNKNOWN: fail for unknown types instead of answering with "Open with"
    public const uint AssociationFlags = 0x00000020 | 0x00000400;

    public const uint AssociationStringCommand = 1;

    public const uint AssociationStringFriendlyApplicationName = 4;

    public const int ErrorCancelledResult = unchecked((int)0x800704C7);

    /// <summary>
    /// The parsing name of "This PC", the folder containing the drives
    /// </summary>
    public const string ComputerFolderParsingName = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";

    public static readonly Guid ContextMenuInterfaceId = new("000214E4-0000-0000-C000-000000000046");

    public static readonly Guid ShellFolderInterfaceId = new("000214E6-0000-0000-C000-000000000046");

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SHParseDisplayName(string name, IntPtr bindContext, out IntPtr itemIdList, uint attributesIn, out uint attributesOut);

    [DllImport("shell32.dll")]
    public static extern int SHBindToParent(IntPtr itemIdList, [In] ref Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out IShellFolder parentFolder, out IntPtr lastItemId);

    [DllImport("shell32.dll")]
    public static extern int SHOpenFolderAndSelectItems(IntPtr folderItemIdList, uint itemCount, [In, MarshalAs(UnmanagedType.LPArray)] IntPtr[]? itemIdLists, uint flags);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    public static extern int AssocQueryString(uint flags, uint associationString, string association, string? extra, StringBuilder? output, ref uint outputLength);

    [DllImport("user32.dll")]
    public static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll")]
    public static extern int GetMenuDefaultItem(IntPtr menu, uint byPosition, uint flags);

    [DllImport("ole32.dll")]
    public static extern void CoTaskMemFree(IntPtr memory);

    [StructLayout(LayoutKind.Sequential)]
    public struct ContextMenuInvokeCommandInfo
    {
        public int Size;
        public uint Mask;
        public IntPtr WindowHandle;
        public IntPtr Verb;
        public IntPtr Parameters;
        public IntPtr Directory;
        public int Show;
        public uint HotKey;
        public IntPtr Icon;
    }

    [ComImport]
    [Guid("000214E6-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellFolder
    {
        void ParseDisplayName(IntPtr windowHandle, IntPtr bindContext, [MarshalAs(UnmanagedType.LPWStr)] string displayName, IntPtr eatenLength, out IntPtr itemIdList, IntPtr attributes);

        void EnumObjects(IntPtr windowHandle, int flags, out IntPtr enumerator);

        void BindToObject(IntPtr itemIdList, IntPtr bindContext, [In] ref Guid interfaceId, out IntPtr result);

        void BindToStorage(IntPtr itemIdList, IntPtr bindContext, [In] ref Guid interfaceId, out IntPtr result);

        [PreserveSig]
        int CompareIDs(IntPtr parameter, IntPtr firstItemIdList, IntPtr secondItemIdList);

        void CreateViewObject(IntPtr ownerWindowHandle, [In] ref Guid interfaceId, out IntPtr result);

        void GetAttributesOf(uint itemCount, [In, MarshalAs(UnmanagedType.LPArray)] IntPtr[] itemIdLists, ref uint attributes);

        void GetUIObjectOf(IntPtr ownerWindowHandle, uint itemCount, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] itemIdLists,
            [In] ref Guid interfaceId, IntPtr reserved, [MarshalAs(UnmanagedType.Interface)] out object result);

        void GetDisplayNameOf(IntPtr itemIdList, uint flags, IntPtr name);

        void SetNameOf(IntPtr windowHandle, IntPtr itemIdList, [MarshalAs(UnmanagedType.LPWStr)] string name, uint flags, out IntPtr newItemIdList);
    }

    [ComImport]
    [Guid("000214E4-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IContextMenu
    {
        [PreserveSig]
        int QueryContextMenu(IntPtr menu, uint index, uint firstCommandId, uint lastCommandId, uint flags);

        [PreserveSig]
        int InvokeCommand(ref ContextMenuInvokeCommandInfo info);

        [PreserveSig]
        int GetCommandString(UIntPtr commandId, uint type, IntPtr reserved, IntPtr name, uint maxLength);
    }
}
