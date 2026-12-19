using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Driftdock.Sys;

/// <summary>App and file icons from Windows, at a size that stays sharp.</summary>
static class Icons
{
    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFactory { [PreserveSig] int GetImage(SIZE s, int flags, out nint bmp); }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string name, nint bind, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IFactory f);

    static readonly Dictionary<string, BitmapSource?> Seen = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="target">A file path, or an app id like "shell:AppsFolder\..."</param>
    public static BitmapSource? Get(string target, int size = 64)
    {
        var key = size + "|" + target;
        lock (Seen) if (Seen.TryGetValue(key, out var old)) return old;
        var made = Make(target, size);
        lock (Seen) { if (Seen.Count > 300) Seen.Clear(); Seen[key] = made; }
        return made;
    }

    static BitmapSource? Make(string target, int size)
    {
        nint bmp = 0;
        try
        {
            var iid = typeof(IFactory).GUID;
            if (SHCreateItemFromParsingName(target, 0, ref iid, out var f) != 0) return null;
            if (f.GetImage(new() { W = size, H = size }, 4, out bmp) != 0 || bmp == 0) return null;   // 4 = the icon, not a preview
            if (Native.Dots(bmp) is not var (dots, w, h)) return null;
            var img = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, dots, w * 4); img.Freeze();
            return img;
        }
        catch (Exception ex) when (ex is COMException or System.IO.IOException or ArgumentException or InvalidCastException) { return null; }
        finally { if (bmp != 0) Native.DeleteObject(bmp); }
    }
}
