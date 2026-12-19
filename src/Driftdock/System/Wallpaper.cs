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
