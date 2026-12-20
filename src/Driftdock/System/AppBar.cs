using System.Runtime.InteropServices;

namespace Driftdock.Sys;

/// <summary>Asks Windows how much its own taskbar keeps free at the bottom, so the dock can float above it when it is kept.</summary>
static class AppBar
{
    [StructLayout(LayoutKind.Sequential)] struct DATA { public int Size; public nint Window; public uint Message, Edge; public Native.RECT R; public nint L; }
    [DllImport("shell32.dll")] static extern nint SHAppBarMessage(uint m, ref DATA d);
    const uint QueryPos = 2, Bottom = 3;
    /// <summary>In real pixels; 0 when the taskbar hides itself.</summary>
    public static int TaskbarHeight(nint window)
    {
        int h = Native.GetSystemMetrics(1); var d = new DATA { Size = Marshal.SizeOf<DATA>(), Window = window, Edge = Bottom, R = new() { Right = Native.GetSystemMetrics(0), Top = h - 1, Bottom = h } };
        SHAppBarMessage(QueryPos, ref d); return h - d.R.Bottom;
    }
}
