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

    static readonly Dictionary<string, BitmapSource> Seen = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="target">A file path, or an app id like "shell:AppsFolder\..."</param>
    public static BitmapSource? Get(string target, int size = 64)
    {
        var key = size + "|" + target;
        lock (Seen) if (Seen.TryGetValue(key, out var old)) return old;
        var made = Make(target, size); if (size > 64) return made;   // big ones are shown one at a time
        if (made is null) return null;   // not kept: right after signing in Windows can fail once, and then it must be asked again
        lock (Seen) { if (Seen.Count > 300) Seen.Clear(); Seen[key] = made; }
        return made;
    }

    /// <summary>A small picture of what is in the file, as File Explorer shows it; null when there is none. Not kept.</summary>
    public static BitmapSource? Preview(string path, int size) => Make(path, size, 8);

    static BitmapSource? Make(string target, int size, int how = 4)
    {
        nint bmp = 0;
        try
        {
            var iid = typeof(IFactory).GUID;
            if (SHCreateItemFromParsingName(target, 0, ref iid, out var f) != 0) return null;
            if (f.GetImage(new() { W = size, H = size }, how, out bmp) != 0 || bmp == 0) return null;   // 4 = the icon, not a preview
            if (Native.Dots(bmp) is not var (dots, w, h)) return null;
            // some icons come with their colours already mixed with the see-through part and some don't; a colour stronger than its alpha gives it away
            bool plain = false; for (int i = 0; i < dots.Length && !plain; i += 4) plain = dots[i] > dots[i + 3] || dots[i + 1] > dots[i + 3] || dots[i + 2] > dots[i + 3];
            var img = BitmapSource.Create(w, h, 96, 96, plain ? PixelFormats.Bgra32 : PixelFormats.Pbgra32, null, dots, w * 4); img.Freeze();
            return img;
        }
        catch (Exception ex) when (ex is COMException or System.IO.IOException or ArgumentException or InvalidCastException) { return null; }
        finally { if (bmp != 0) Native.DeleteObject(bmp); }
    }
}
