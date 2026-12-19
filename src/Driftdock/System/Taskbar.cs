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

    public static void Hide()
    {
        var m = Main; if (m == 0) return;
        // Windows shows its taskbar for a blink when Start opens. Being see-through too, that blink can't be seen.
        if (Native.GetPropW(m, Mark) == 0)
        {
            int s = Native.GetWindowLongW(m, Native.GWL_EXSTYLE); bool was = (s & Layered) != 0;
            // the mark is left on the taskbar itself, so the guard knows what to put back even if Driftdock is gone
            if (Native.SetPropW(m, Mark, was ? 2 : 1)) { if (!was) Native.SetWindowLongW(m, Native.GWL_EXSTYLE, s | Layered); Native.SetLayeredWindowAttributes(m, 0, 0, 2); }
        }
        if (Native.IsWindowVisible(m)) Native.ShowWindowAsync(m, 0);
    }
    public static void Show()
    {
        var m = Main; if (m == 0) return;
        if (Native.GetPropW(m, Mark) is var was && was != 0)
        {
            Native.SetLayeredWindowAttributes(m, 0, 255, 2);
            if (was == 1) Native.SetWindowLongW(m, Native.GWL_EXSTYLE, Native.GetWindowLongW(m, Native.GWL_EXSTYLE) & ~Layered);
            Native.RemovePropW(m, Mark);
        }
        if (!Native.IsWindowVisible(m)) Native.ShowWindowAsync(m, 8);   // 8 = show, don't take focus
    }
}
