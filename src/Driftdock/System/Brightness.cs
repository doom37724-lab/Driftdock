using System.Runtime.InteropServices;

namespace Driftdock.Sys;

/// <summary>The brightness of the main screen itself, for screens that let the PC set it over their cable. Slow, so never on the screen's thread.</summary>
static class Brightness
{
    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)] struct Panel { public nint H; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name; }
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint m, out uint n);
    [DllImport("dxva2.dll", CharSet = CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(nint m, uint n, [Out] Panel[] p);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint n, Panel[] p);
    [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(nint h, out uint min, out uint now, out uint max);
    [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(nint h, uint v);

    static int _fake = 70; static readonly object Gate = new();

    static T With<T>(Func<nint, T?> ask, T? none)
    {
        lock (Gate)   // one question at a time: screens get confused by two
        {
            var m = Native.MonitorFromWindow(0, 1); if (!GetNumberOfPhysicalMonitorsFromHMONITOR(m, out var n) || n == 0) return none!;
            var p = new Panel[n]; if (!GetPhysicalMonitorsFromHMONITOR(m, n, p)) return none!;
            try { return ask(p[0].H)!; } finally { DestroyPhysicalMonitors(n, p); }
        }
    }
    /// <summary>0 to 100, or null when this screen doesn't answer.</summary>
    public static int? Read()
    {
        if (App.Test) return _fake;
        return With<int?>(h => GetMonitorBrightness(h, out var min, out var now, out var max) ? Percent(min, now, max) : null, null);
    }
    public static void Set(int percent)
    {
        if (App.Test) { _fake = percent; return; }
        With<int?>(h => { if (GetMonitorBrightness(h, out var min, out _, out var max) && max > min) SetMonitorBrightness(h, Raw(min, max, percent)); return 0; }, 0);
    }
    internal static int? Percent(uint min, uint now, uint max) => max <= min ? null : (int)Math.Round(100.0 * (Math.Clamp(now, min, max) - min) / (max - min));
    internal static uint Raw(uint min, uint max, int percent) => min + (uint)Math.Round((max - min) * Math.Clamp(percent, 0, 100) / 100.0);
}
