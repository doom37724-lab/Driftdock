namespace Driftdock.Sys;

/// <summary>
/// Hides and shows the real Windows taskbar. Nothing is changed in Windows' settings: the taskbar's window is only
/// made invisible, so restarting Explorer or the PC also brings it back.
/// </summary>
static class Taskbar
{
    public static nint Main => Native.FindWindowW("Shell_TrayWnd", null);
    public static bool Visible => Main is var m && m != 0 && Native.IsWindowVisible(m);

    public static void Hide() { var m = Main; if (m != 0 && Native.IsWindowVisible(m)) Native.ShowWindowAsync(m, 0); }
    public static void Show() { var m = Main; if (m != 0 && !Native.IsWindowVisible(m)) Native.ShowWindowAsync(m, 8); }   // 8 = show, don't take focus
}
