using System.Runtime.InteropServices;

namespace Driftdock.Sys;

/// <summary>
/// Reads names out of Windows' own folders, like the list of apps, straight from the source. The scripting way ("dynamic") shares hidden
/// objects between threads; when one of those threads ended, a later read broke off halfway and the list came out short.
/// </summary>
sealed class ShellList
{
    [ComImport, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IItem
    {
        void BindToHandler(nint c, ref Guid what, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object o); void GetParent(out nint p); [PreserveSig] int GetDisplayName(uint kind, out nint name); void GetAttributes(uint m, out uint a); void Compare(nint o, uint h, out int r);
        void Store1(); void Store2(); void Store3(); void Descriptions(); void Update(nint c); void GetProperty(ref KEY k, nint v); void GetCLSID(ref KEY k, out Guid g); void GetFileTime(ref KEY k, out long t); void GetInt32(ref KEY k, out int v); [PreserveSig] int GetString(ref KEY k, out nint text);
    }
    [ComImport, Guid("70629033-E363-4A28-A567-0DB78006E6D7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnum { [PreserveSig] int Next(uint n, [MarshalAs(UnmanagedType.Interface)] out object? item, out uint got); }
    [StructLayout(LayoutKind.Sequential)] public struct KEY { public Guid F; public int P; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string name, nint c, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object? o);

    /// <summary>What a shortcut opens, and the extra words it gives along.</summary>
    public static readonly KEY Target = new() { F = new("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), P = 2 }, Words = new() { F = new("436F2667-14E2-4FEB-B30A-146C53B5B674"), P = 100 };

    readonly IItem _i; ShellList(IItem i) => _i = i;
    /// <summary>One thing by its name; null when it isn't there.</summary>
    public static ShellList? At(string name) { var iid = typeof(IItem).GUID; return SHCreateItemFromParsingName(name, 0, ref iid, out var o) == 0 && o is IItem i ? new(i) : null; }
    /// <summary>Everything in a folder. Each one is only good until the next one is asked for.</summary>
    public static IEnumerable<ShellList> In(string folder)
    {
        var at = At(folder) ?? throw new COMException("Windows doesn't give this folder: " + folder);
        Guid how = new("94F60519-2850-4924-AA5A-D15E84868039"), iid = typeof(IEnum).GUID; at._i.BindToHandler(0, ref how, ref iid, out var o); var all = (IEnum)o;
        while (true)
        {
            int hr = all.Next(1, out var x, out var got); if (hr < 0) Marshal.ThrowExceptionForHR(hr);
            if (hr != 0 || got == 0 || x is not IItem i) yield break; try { yield return new(i); } finally { Marshal.ReleaseComObject(x); }
        }
    }
    public string Name(uint kind) => _i.GetDisplayName(kind, out var p) == 0 ? Take(p) : "";
    public string? Text(KEY k) => _i.GetString(ref k, out var p) == 0 ? Take(p) : null;
    static string Take(nint p) { try { return Marshal.PtrToStringUni(p) ?? ""; } finally { Marshal.FreeCoTaskMem(p); } }
}
