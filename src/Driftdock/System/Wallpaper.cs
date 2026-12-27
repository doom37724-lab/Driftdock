using Microsoft.Win32;

namespace Driftdock.Sys;

/// <summary>
/// Reads the colours of what is really on the desktop. It looks at the desktop window itself, not at the file Windows
/// has on record, so live wallpapers (Wallpaper Engine, Lively) work too. Only a 64 x 36 copy is kept, for a moment.
/// </summary>
static class Wallpaper
{
    const int W = 64, H = 36;

    public static Scheme Read(Settings s)
    {
        if (s.Colours == Look.Own) return Palette.FromPair(Rgb.Read(s.ColourLeft) ?? new(20, 120, 150), Rgb.Read(s.ColourRight) ?? new(60, 60, 160));
        if (s.Colours == Look.Windows) return WindowsAccent() ?? Scheme.Neutral;
        return Small() is byte[] dots ? Palette.From(dots) : WindowsAccent() ?? Scheme.Neutral;
    }

    static string? _config; static uint _of;
    /// <summary>
    /// A number that changes when another wallpaper is chosen: the windows wallpaper programs keep behind the icons, and when Wallpaper
    /// Engine last wrote down its choice. Costs next to nothing, so it can be asked every second. Only the date of that file is looked at.
    /// </summary>
    public static long Mark()
    {
        var h = new HashCode(); var desktop = Native.FindWindowW("Progman", null); uint engine = 0; int most = 60; Under(desktop, 0);
        for (nint w = 0; most-- > 0 && (w = Native.FindWindowExW(0, w, "WorkerW", null)) != 0;) Under(w, 1);
        if (engine != _of) { _of = engine; _config = null; if (engine != 0) try { using var p = System.Diagnostics.Process.GetProcessById((int)engine); _config = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(p.MainModule?.FileName) ?? "", "config.json"); } catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } }
        if (_config is { } c) try { h.Add(System.IO.File.GetLastWriteTimeUtc(c)); } catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
        return h.ToHashCode();
        void Under(nint parent, int deep) { for (nint k = 0; parent != 0 && most-- > 0 && (k = Native.FindWindowExW(parent, k, null, null)) != 0;) { h.Add(k); if (Native.Class(k).StartsWith("WPE", StringComparison.Ordinal)) Native.GetWindowThreadProcessId(k, out engine); if (deep < 1) Under(k, deep + 1); } }
    }

    static Scheme? WindowsAccent() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null) is int v
            ? Palette.FromColor(new((byte)v, (byte)(v >> 8), (byte)(v >> 16))) : null;

    internal static byte[]? Small()
    {
        var desktop = Native.FindWindowW("Progman", null);
        if (desktop == 0 || !Native.GetWindowRect(desktop, out var r) || r.Width <= 0) return null;
        nint screen = Native.GetDC(0), big = Native.CreateCompatibleDC(screen), small = Native.CreateCompatibleDC(screen);
        nint bigBmp = Native.CreateCompatibleBitmap(screen, r.Width, r.Height), smallBmp = Native.CreateCompatibleBitmap(screen, W, H);
        nint o1 = Native.SelectObject(big, bigBmp), o2 = Native.SelectObject(small, smallBmp);
        try
        {
            if (!Native.PrintWindow(desktop, big, 2)) return null;
            Native.SetStretchBltMode(small, 4);   // averages, so thin lines don't decide the colour
            Native.StretchBlt(small, 0, 0, W, H, big, 0, 0, r.Width, r.Height, 0x00CC0020);
            Native.SelectObject(small, o2); o2 = 0;
            return Native.Dots(smallBmp) is var (dots, _, _) && dots.Any(b => b > 8) ? dots : null;   // all black = Windows gave us nothing
        }
        finally
        {
            Native.SelectObject(big, o1); if (o2 != 0) Native.SelectObject(small, o2);
            Native.DeleteObject(bigBmp); Native.DeleteObject(smallBmp); Native.DeleteDC(big); Native.DeleteDC(small); Native.ReleaseDC(0, screen);
        }
    }
}
