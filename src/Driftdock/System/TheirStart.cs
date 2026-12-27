using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Driftdock.Sys;

/// <summary>
/// Notices when Windows' own Start menu came up although Driftdock's is wanted. The Windows key can't always be caught: not in
/// full-screen games (on purpose), not while an app that runs as administrator is in front, and Windows drops the watching when the PC is very busy.
/// </summary>
static class TheirStart
{
    public enum Do { Nothing, OpenOurs, GoBack }
    static uint _pid; static string _name = "";

    /// <summary>The program behind one of Windows' own panels: Start, search, notifications. Empty for every other window.</summary>
    static string Panel(nint h)
    {
        if (h == 0 || Native.Class(h) != "Windows.UI.Core.CoreWindow") return "";
        Native.GetWindowThreadProcessId(h, out var pid); if (pid == _pid) return _name;
        try { using var p = Process.GetProcessById((int)pid); _name = p.ProcessName; _pid = pid; return _name; } catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return ""; }
    }
    public static bool Is(nint h) { var p = Panel(h); return IsStart(p, p == "SearchHost" && Shown()); }
    /// <summary>With today's Windows 11 the search window is the one in front when Start opens, because its search box is inside. Start itself is then in sight behind it; with search alone it isn't. (Measured 2026-12-27.)</summary>
    internal static bool IsStart(string panel, bool startShown) => panel == "StartMenuExperienceHost" || panel == "SearchHost" && startShown;
    static nint _window;
    static bool Shown()
    {
        static bool Its(nint h) { if (Native.Class(h) != "Windows.UI.Core.CoreWindow") return false; Native.GetWindowThreadProcessId(h, out var pid); try { using var p = Process.GetProcessById((int)pid); return p.ProcessName == "StartMenuExperienceHost"; } catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; } }
        if (_window == 0 || !Its(_window)) { nint h = 0; for (int i = 0; i < 60 && (h = Native.FindWindowExW(0, h, "Windows.UI.Core.CoreWindow", null)) != 0 && !Its(h); i++) { } _window = h != 0 && Its(h) ? h : 0; }
        return _window != 0 && Native.IsWindowVisible(_window) && Native.DwmGetWindowAttribute(_window, 14, out var hidden, 4) == 0 && hidden == 0;
    }
    /// <summary>While one of these is in front, the Windows key belongs to Windows: it closes them.</summary>
    public static bool KeyIsTheirs(nint h) => Panel(h) is "StartMenuExperienceHost" or "SearchHost";

    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(nint p, uint access, out nint token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(nint token, int what, out int value, int size, out int needed);
    /// <summary>The program behind it runs as administrator (or doesn't let us ask) and we don't. Windows then drops every key we send there, so ours couldn't take the keyboard.</summary>
    public static bool OutOfReach(nint h) { if (h == 0) return false; Native.GetWindowThreadProcessId(h, out var pid); return pid != 0 && OutOfReach(pid); }
    internal static bool OutOfReach(uint pid)
    {
        if (Environment.IsPrivilegedProcess) return false; var p = Native.OpenProcess(0x1000, false, pid); if (p == 0) return true;
        try { if (!OpenProcessToken(p, 8, out var t)) return true; try { return !GetTokenInformation(t, 20, out var high, 4, out _) || high != 0; } finally { Native.CloseHandle(t); } } finally { Native.CloseHandle(p); }
    }

    /// <param name="before">It was in front already, the last time we looked</param>
    /// <param name="peek">The owner asked for the real taskbar, so its Start button may do what it always does</param>
    /// <param name="justClosed">Ours was open until a moment ago: the key was pressed to close it</param>
    public static Do What(bool now, bool before, bool wanted, bool peek, bool justClosed) => !now || before || !wanted || peek ? Do.Nothing : justClosed ? Do.GoBack : Do.OpenOurs;
}
