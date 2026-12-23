using System.Diagnostics;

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
    public static bool Is(nint h) => Panel(h) == "StartMenuExperienceHost";
    /// <summary>While one of these is in front, the Windows key belongs to Windows: it closes them.</summary>
    public static bool KeyIsTheirs(nint h) => Panel(h) is "StartMenuExperienceHost" or "SearchHost";

    /// <param name="before">It was in front already, the last time we looked</param>
    /// <param name="peek">The owner asked for the real taskbar, so its Start button may do what it always does</param>
    /// <param name="justClosed">Ours was open until a moment ago: the key was pressed to close it</param>
    public static Do What(bool now, bool before, bool wanted, bool peek, bool justClosed) => !now || before || !wanted || peek ? Do.Nothing : justClosed ? Do.GoBack : Do.OpenOurs;
}
