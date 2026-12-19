using System.Runtime.InteropServices;

namespace Driftdock.Sys;

/// <summary>Asks Windows to keep a strip at the bottom free for the dock, so maximized windows stop above it. The same way any docked bar does it.</summary>
sealed class AppBar(nint window)
{
    [StructLayout(LayoutKind.Sequential)] struct DATA { public int Size; public nint Window; public uint Message, Edge; public Native.RECT R; public nint L; }
    [DllImport("shell32.dll")] static extern nint SHAppBarMessage(uint m, ref DATA d);
    const uint New = 0, Remove = 1, QueryPos = 2, SetPos = 3, Bottom = 3;
    public const int Message = 0x0400 + 77;
    bool _on; Native.RECT _last;

    /// <summary>The height is measured from the bottom of the screen; the part Windows' own taskbar already keeps free counts.</summary>
    public void Keep(int height, bool aboveTaskbar)
    {
        var d = new DATA { Size = Marshal.SizeOf<DATA>(), Window = window, Message = Message, Edge = Bottom };
        if (!_on) _on = SHAppBarMessage(New, ref d) != 0;
        int w = Native.GetSystemMetrics(0), h = Native.GetSystemMetrics(1);
        d.R = new() { Left = 0, Right = w, Top = h - height, Bottom = h };
        SHAppBarMessage(QueryPos, ref d);
        d.R.Top = aboveTaskbar ? d.R.Bottom - height : Math.Min(d.R.Bottom, h - height);
        if (d.R.Equals(_last)) return;
        _last = d.R; SHAppBarMessage(SetPos, ref d);
    }
    /// <summary>How much the taskbar keeps at the bottom, in real pixels (0 when it hides itself).</summary>
    public int TaskbarHeight { get { var d = new DATA { Size = Marshal.SizeOf<DATA>(), Window = window, Edge = Bottom, R = new() { Right = Native.GetSystemMetrics(0), Top = Native.GetSystemMetrics(1) - 1, Bottom = Native.GetSystemMetrics(1) } }; SHAppBarMessage(QueryPos, ref d); return Native.GetSystemMetrics(1) - d.R.Bottom; } }
    public void Free() { if (!_on) return; _on = false; _last = default; var d = new DATA { Size = Marshal.SizeOf<DATA>(), Window = window }; SHAppBarMessage(Remove, ref d); }
}
