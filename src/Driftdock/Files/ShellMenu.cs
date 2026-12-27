using System.IO;
using System.Runtime.InteropServices;

namespace Driftdock.Files;

/// <summary>
/// Windows' own right-click menu, with everything other programs put in it (7-Zip, Send to, New). It is Windows' menu, so it
/// looks like Windows'. Renaming, deleting, cutting and copying come back here, so Undo keeps working.
/// </summary>
sealed class ShellMenu : IDisposable
{
    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellFolder
    {
        void ParseDisplayName(nint h, nint b, [MarshalAs(UnmanagedType.LPWStr)] string n, nint eaten, out nint id, nint attr); void EnumObjects(nint h, uint f, out nint e); void BindToObject(nint id, nint b, ref Guid i, out nint o); void BindToStorage(nint id, nint b, ref Guid i, out nint o);
        [PreserveSig] int CompareIDs(nint l, nint a, nint b); [PreserveSig] int CreateViewObject(nint h, ref Guid i, [MarshalAs(UnmanagedType.IUnknown)] out object? o); void GetAttributesOf(uint n, nint ids, ref uint a);
        [PreserveSig] int GetUIObjectOf(nint h, uint n, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] nint[] ids, ref Guid i, nint r, [MarshalAs(UnmanagedType.IUnknown)] out object? o);
    }
    [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu { [PreserveSig] int QueryContextMenu(nint m, uint at, uint first, uint last, uint f); [PreserveSig] int InvokeCommand(ref INFO i); [PreserveSig] int GetCommandString(nuint id, uint type, nint r, nint text, uint most); }
    [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu2 { [PreserveSig] int A(nint m, uint at, uint first, uint last, uint f); [PreserveSig] int B(nint i); [PreserveSig] int C(nuint id, uint type, nint r, nint text, uint most); [PreserveSig] int HandleMenuMsg(uint m, nint w, nint l); }
    [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu3 { [PreserveSig] int A(nint m, uint at, uint first, uint last, uint f); [PreserveSig] int B(nint i); [PreserveSig] int C(nuint id, uint type, nint r, nint text, uint most); [PreserveSig] int D(uint m, nint w, nint l); [PreserveSig] int HandleMenuMsg2(uint m, nint w, nint l, out nint r); }
    [StructLayout(LayoutKind.Sequential)] struct INFO { public int Size; public uint Mask; public nint H, Verb; [MarshalAs(UnmanagedType.LPStr)] public string? Args, Dir; public int Show; public uint Key; public nint Icon; [MarshalAs(UnmanagedType.LPStr)] public string? Title; public nint VerbW; [MarshalAs(UnmanagedType.LPWStr)] public string? ArgsW, DirW, TitleW; public int X, Y; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string n, nint b, out nint id, uint want, out uint got);
    [DllImport("shell32.dll")] static extern int SHBindToParent(nint id, ref Guid i, [MarshalAs(UnmanagedType.Interface)] out IShellFolder f, out nint last);
    [DllImport("shell32.dll")] static extern int SHBindToObject(nint parent, nint id, nint b, ref Guid i, [MarshalAs(UnmanagedType.Interface)] out IShellFolder f);
    [DllImport("user32.dll")] static extern nint CreatePopupMenu(); [DllImport("user32.dll")] static extern bool DestroyMenu(nint m); [DllImport("user32.dll")] static extern int TrackPopupMenuEx(nint m, uint f, int x, int y, nint h, nint p); [DllImport("user32.dll")] static extern int GetMenuItemCount(nint m); [DllImport("user32.dll")] static extern uint GetMenuItemID(nint m, int i);
    const int First = 1, Last = 0x7FFF;

    readonly IContextMenu _menu; readonly nint _m = CreatePopupMenu(), _h; readonly List<nint> _ids = []; readonly string _dir;
    ShellMenu(IContextMenu c, nint h, List<nint> ids, string dir, bool more) { _menu = c; _h = h; _ids = ids; _dir = dir; c.QueryContextMenu(_m, 0, First, Last, 0x10u | (more ? 0x100u : 0)); }   // 0x10: renaming is possible here

    /// <summary>The menu for these things, all in one folder; with none, the menu of the folder's empty space.</summary>
    /// <param name="more">Also what Windows only shows with Shift held down</param>
    /// <returns>Null when Windows has no menu for them</returns>
    public static ShellMenu? For(string folder, IReadOnlyList<string> what, nint h, bool more = false)
    {
        var ids = new List<nint>(); var iFolder = typeof(IShellFolder).GUID; var iMenu = typeof(IContextMenu).GUID;
        try
        {
            object? got; if (what.Count == 0)
            {
                if (SHParseDisplayName(folder, 0, out var id, 0, out _) != 0) return null; ids.Add(id);
                if (SHBindToObject(0, id, 0, ref iFolder, out var f) != 0 || f.CreateViewObject(h, ref iMenu, out got) != 0) { Free(ids); return null; }
            }
            else
            {
                IShellFolder? f = null; var last = new List<nint>(); foreach (var w in what) { if (SHParseDisplayName(w, 0, out var id, 0, out _) != 0) continue; ids.Add(id); if (SHBindToParent(id, ref iFolder, out var p, out var l) != 0) continue; f ??= p; last.Add(l); }
                if (f is null || last.Count != what.Count || f.GetUIObjectOf(h, (uint)last.Count, last.ToArray(), ref iMenu, 0, out got) != 0) { Free(ids); return null; }
            }
            if (got is IContextMenu c) return new(c, h, ids, folder, more); Free(ids); return null;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or IOException or UnauthorizedAccessException or ArgumentException) { Free(ids); Sys.Log.Write("Windows' menu could not be made", ex); return null; }
    }
    static void Free(List<nint> ids) { foreach (var i in ids) Marshal.FreeCoTaskMem(i); ids.Clear(); }

    /// <summary>Windows' own word for a command, like "copy" or "properties"; empty for those that have none.</summary>
    string Word(int id)
    {
        var b = Marshal.AllocHGlobal(1024); Marshal.Copy(new byte[1024], 0, b, 1024);   // the menus of some programs answer with less, or more, than they say
        try { return _menu.GetCommandString((nuint)(id - First), 4, 0, b, 260) == 0 ? (Marshal.PtrToStringUni(b, 500) ?? "").Split('\0')[0].ToLowerInvariant() : ""; }
        catch (Exception ex) when (ex is COMException or NotImplementedException or ArgumentException or InvalidCastException) { return ""; }
        finally { Marshal.FreeHGlobal(b); }
    }
    internal List<(int id, string word)> All() { var l = new List<(int, string)>(); for (int i = 0; i < GetMenuItemCount(_m); i++) if (GetMenuItemID(_m, i) is >= First and <= Last and var id) l.Add(((int)id, Word((int)id))); return l; }

    /// <summary>Shows the menu and waits for a choice.</summary>
    /// <param name="mine">Gets the word first; true when Driftdock did it itself</param>
    public void Show(int x, int y, Func<string, bool> mine) { int id = TrackPopupMenuEx(_m, 0x100 | 0x2, x, y, _h, 0); if (id >= First && !mine(Word(id))) Do(id, x, y); }
    internal bool Do(int id, int x = 0, int y = 0)
    {
        var i = new INFO { Size = Marshal.SizeOf<INFO>(), Mask = 0x4000 | 0x20000000, H = _h, Verb = id - First, VerbW = id - First, Dir = null, DirW = _dir, Show = 1, X = x, Y = y };
        try { return _menu.InvokeCommand(ref i) >= 0; } catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or InvalidCastException) { Sys.Log.Write("A command of Windows' menu failed", ex); return false; }
    }
    /// <summary>Menus inside the menu fill and draw themselves through messages to the window.</summary>
    public nint Message(int m, nint w, nint l, ref bool handled)
    {
        if (m is not (0x117 or 0x2B or 0x2C or 0x120)) return 0;
        if (_menu is IContextMenu3 c3 && c3.HandleMenuMsg2((uint)m, w, l, out var r) == 0) { handled = true; return r; }
        if (m != 0x120 && _menu is IContextMenu2 c2 && c2.HandleMenuMsg((uint)m, w, l) == 0) { handled = true; return m == 0x117 ? 0 : 1; }
        return 0;
    }
    public void Dispose() { DestroyMenu(_m); Marshal.FinalReleaseComObject(_menu); Free(_ids); }
}
