namespace Driftdock.Sys;

enum Front { Normal, Maximized, FullScreen }

/// <summary>Whether the window in front is maximized or covers the whole screen. Only asks Windows for its position.</summary>
static class FullScreen
{
    /// <summary>
    /// The window in front. On a desktop that isn't showing (where the tests run) Windows never names one, so a test copy
    /// takes the topmost ordinary window instead.
    /// </summary>
    public static nint Window()
    {
        var f = Native.GetForegroundWindow(); if (f != 0 || !App.Test) return f;
        Native.EnumWindows((h, _) => { if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || (Native.GetWindowLongW(h, Native.GWL_EXSTYLE) & Native.WS_EX_TOOLWINDOW) != 0 || Native.Title(h).Length == 0) return true; f = h; return false; }, 0);
        return f;
    }

    public static Front Read()
    {
        var h = Window();
        if (h == 0 || h == Native.GetShellWindow() || Native.IsIconic(h)) return Front.Normal;
        Native.GetWindowThreadProcessId(h, out var pid);
        if (pid == Environment.ProcessId || Native.Class(h) is "WorkerW" or "Progman" or "Shell_TrayWnd" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow" or "ForegroundStaging") return Front.Normal;
        var i = new Native.MONITORINFO { Size = 40 };
        if (!Native.GetMonitorInfoW(Native.MonitorFromWindow(h, 2), ref i) || (i.Flags & 1) == 0 || !Native.GetWindowRect(h, out var r)) return Front.Normal;
        return Judge(r, i.Monitor, i.Work, Native.IsZoomed(h), Ordinary(Native.GetWindowLongW(h, Native.GWL_STYLE)));
    }

    /// <summary>Has a title bar, or edges to resize it by: apps that draw their own title bar keep those, full-screen ones don't.</summary>
    static bool Ordinary(int style) => (style & Native.WS_CAPTION) == Native.WS_CAPTION || (style & 0x40000) != 0;

    internal static Front Judge(Native.RECT w, Native.RECT screen, Native.RECT work, bool zoomed, bool ordinary)
    {
        bool covers = w.Left <= screen.Left && w.Top <= screen.Top && w.Right >= screen.Right && w.Bottom >= screen.Bottom;
        if (covers && !(zoomed && ordinary)) return Front.FullScreen;   // a maximized window is still an ordinary window
        return zoomed || (w.Top <= work.Top && w.Left <= work.Left && w.Right >= work.Right) ? Front.Maximized : Front.Normal;
    }
}
