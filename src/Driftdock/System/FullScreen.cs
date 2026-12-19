namespace Driftdock.Sys;

enum Front { Normal, Maximized, FullScreen }

/// <summary>Whether the window in front is maximized or covers the whole screen. Only asks Windows for its position.</summary>
static class FullScreen
{
    public static Front Read()
    {
        var h = Native.GetForegroundWindow();
        if (h == 0 || h == Native.GetShellWindow() || Native.IsIconic(h)) return Front.Normal;
        Native.GetWindowThreadProcessId(h, out var pid);
        if (pid == Environment.ProcessId || Native.Class(h) is "WorkerW" or "Progman" or "Shell_TrayWnd" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow" or "ForegroundStaging") return Front.Normal;
        var i = new Native.MONITORINFO { Size = 40 };
        if (!Native.GetMonitorInfoW(Native.MonitorFromWindow(h, 2), ref i) || (i.Flags & 1) == 0 || !Native.GetWindowRect(h, out var r)) return Front.Normal;
        return Judge(r, i.Monitor, i.Work, Native.IsZoomed(h), (Native.GetWindowLongW(h, Native.GWL_STYLE) & Native.WS_CAPTION) == Native.WS_CAPTION);
    }

    internal static Front Judge(Native.RECT w, Native.RECT screen, Native.RECT work, bool zoomed, bool caption)
    {
        bool covers = w.Left <= screen.Left && w.Top <= screen.Top && w.Right >= screen.Right && w.Bottom >= screen.Bottom;
        if (covers && !(zoomed && caption)) return Front.FullScreen;   // a maximized window with a title bar is still an ordinary window
        return zoomed || (w.Top <= work.Top && w.Left <= work.Left && w.Right >= work.Right) ? Front.Maximized : Front.Normal;
    }
}
