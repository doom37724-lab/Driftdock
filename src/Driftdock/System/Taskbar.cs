using System.Runtime.InteropServices;

namespace Driftdock.Sys;

/// <summary>
/// Hides and shows the real Windows taskbar. Nothing is changed in Windows' settings: the taskbar's window is only
/// made invisible, so restarting Explorer or the PC also brings it back.
/// </summary>
static class Taskbar
{
    public static nint Main => Native.FindWindowW("Shell_TrayWnd", null);
    public static bool Visible => Main is var m && m != 0 && Native.IsWindowVisible(m);

    const string Mark = "Driftdock.SeeThrough"; const int Layered = 0x80000;

    [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfoW(uint what, uint n, ref Native.RECT r, uint how);
    /// <summary>The part of the main screen that maximized windows fill. Nothing is saved, and nobody is told: when told, Windows puts its own back at once.</summary>
    static Native.RECT Room { get { var r = new Native.RECT(); SystemParametersInfoW(0x30, 0, ref r, 0); return r; } set => SystemParametersInfoW(0x2F, 0, ref value, 0); }
    const string RoomMark = "Driftdock.Room"; static int _tries; static long _since;

    /// <summary>While the taskbar is hidden, maximized windows may use its strip too. How tall it was is kept on the taskbar itself, for the guard.</summary>
    static void WholeScreen(nint m)
    {
        var r = Room; int h = Native.GetSystemMetrics(1); if (r.Bottom >= h || r.Bottom < h / 2) return;
        // Windows takes the strip back now and then. If it keeps doing that, it wins: windows must never jump up and down.
        if (Environment.TickCount64 - _since > 60_000) { _since = Environment.TickCount64; _tries = 0; }
        if (++_tries > 6 || !Native.SetPropW(m, RoomMark, h - r.Bottom)) return;
        var old = r; r.Bottom = h; Room = r; Stretch(old, h);
    }
    static void RoomForTaskbar(nint m)
    {
        var tall = Native.GetPropW(m, RoomMark); if (tall == 0) return; Native.RemovePropW(m, RoomMark);
        var r = Room; int h = Native.GetSystemMetrics(1); if (r.Bottom != h) { r.Bottom = h; Stretch(r, h - (int)tall); return; }
        var old = r; r.Bottom = h - (int)tall; Room = r; Stretch(old, r.Bottom);
    }
    /// <summary>Windows that are maximized already only notice the new room when their size is set.</summary>
    static void Stretch(Native.RECT old, int bottom) => Native.EnumWindows((w, _) =>
    {
        if (!Native.IsWindowVisible(w) || !Native.IsZoomed(w) || Native.IsIconic(w) || !Native.GetWindowRect(w, out var r)) return true;
        int edge = old.Left - r.Left;   // a maximized window hangs a few dots over every side
        if (edge is < 0 or > 40 || Math.Abs(r.Right - old.Right - edge) > 2 || Math.Abs(r.Bottom - old.Bottom - edge) > 2) return true;
        Native.SetWindowPos(w, 0, r.Left, r.Top, r.Width, bottom + edge - r.Top, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | 0x4000); return true;   // 0x4000: don't wait for a window that hangs
    }, 0);

    public static void Hide()
    {
        var m = Main; if (m == 0) return; WholeScreen(m);
        // Windows shows its taskbar for a blink when Start opens. Being see-through too, that blink can't be seen.
        if (Native.GetPropW(m, Mark) == 0)
        {
            int s = Native.GetWindowLongW(m, Native.GWL_EXSTYLE); bool was = (s & Layered) != 0;
            // the mark is left on the taskbar itself, so the guard knows what to put back even if Driftdock is gone
            if (Native.SetPropW(m, Mark, was ? 2 : 1)) { if (!was) Native.SetWindowLongW(m, Native.GWL_EXSTYLE, s | Layered); Native.SetLayeredWindowAttributes(m, 0, 0, 2); }
        }
        if (Native.IsWindowVisible(m)) Native.ShowWindowAsync(m, 0);
    }
    /// <param name="peek">Only for a moment: windows keep their size</param>
    public static void Show(bool peek = false)
    {
        var m = Main; if (m == 0) return; if (!peek) RoomForTaskbar(m);
        if (Native.GetPropW(m, Mark) is var was && was != 0)
        {
            Native.SetLayeredWindowAttributes(m, 0, 255, 2);
            if (was == 1) Native.SetWindowLongW(m, Native.GWL_EXSTYLE, Native.GetWindowLongW(m, Native.GWL_EXSTYLE) & ~Layered);
            Native.RemovePropW(m, Mark);
        }
        if (!Native.IsWindowVisible(m)) Native.ShowWindowAsync(m, 8);   // 8 = show, don't take focus
    }
}
