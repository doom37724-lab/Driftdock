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
    /// <summary>The part of the main screen that maximized windows fill.</summary>
    public static Native.RECT Room { get { var r = new Native.RECT(); SystemParametersInfoW(0x30, 0, ref r, 0); return r; } set => SystemParametersInfoW(0x2F, 0, ref value, 2); }   // 2 = tell the open windows; nothing is saved
    const string RoomMark = "Driftdock.Room";
    /// <summary>While the taskbar is hidden, maximized windows may use its strip too. How tall it was is kept on the taskbar itself, for the guard.</summary>
    static void WholeScreen(nint m)
    {
        var r = Room; int h = Native.GetSystemMetrics(1); if (r.Bottom >= h || r.Bottom < h / 2) return;
        if (!Native.SetPropW(m, RoomMark, h - r.Bottom)) return; r.Bottom = h; Room = r;
    }
    static void RoomForTaskbar(nint m)
    {
        var tall = Native.GetPropW(m, RoomMark); if (tall == 0) return; Native.RemovePropW(m, RoomMark);
        var r = Room; int h = Native.GetSystemMetrics(1); if (r.Bottom == h) { r.Bottom = h - (int)tall; Room = r; }
    }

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
