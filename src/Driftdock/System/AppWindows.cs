using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Driftdock.Sys;

/// <summary>One open app: what starts it, and its windows, front one first.</summary>
sealed record OpenApp(string Target, List<nint> Windows);

/// <summary>Which apps have windows open, by the same rules the Windows taskbar uses.</summary>
static class AppWindows
{
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IProps { void GetCount(out int n); void GetAt(int i, nint k); [PreserveSig] int GetValue(ref KEY k, out VARIANT v); }
    [StructLayout(LayoutKind.Sequential)] struct KEY { public Guid F; public int P; }
    [StructLayout(LayoutKind.Sequential)] struct VARIANT { public short Vt; short a, b, c; public nint P; nint q; }
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(nint h, ref Guid iid, out IProps p);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref VARIANT v);

    static readonly Dictionary<uint, string?> ByProcess = [];

    public static List<OpenApp> Read()
    {
        var found = new List<OpenApp>(); var alive = new HashSet<uint>();
        Native.EnumWindows((h, _) =>
        {
            if (!Counts(h)) return true;
            Native.GetWindowThreadProcessId(h, out var pid); alive.Add(pid);
            if (pid == Environment.ProcessId || Target(h, pid) is not { } t) return true;
            var app = found.Find(a => Same(a.Target, t));
            if (app is null) found.Add(new(t, [h])); else app.Windows.Add(h);
            return true;
        }, 0);
        foreach (var gone in ByProcess.Keys.Where(p => !alive.Contains(p)).ToList()) ByProcess.Remove(gone);
        return found;
    }

    /// <summary>
    /// One spelling for one app, so a pin and its open window find each other: the program instead of its place in Windows' app list,
    /// the starter instead of a folder that gets a new name with every update (Discord), and Steam itself instead of its helper.
    /// </summary>
    public static string Stable(string target)
    {
        if (target.StartsWith(Search.AppsFolder, StringComparison.OrdinalIgnoreCase)) return target.Contains('!') ? target : Search.ExeOf(target) is { } exe ? Stable(exe) : target;
        if (target.EndsWith(@"\steamwebhelper.exe", StringComparison.OrdinalIgnoreCase) && target.IndexOf(@"\bin\cef\", StringComparison.OrdinalIgnoreCase) is var cut and > 0 && File.Exists(target[..cut] + @"\steam.exe")) return target[..cut] + @"\steam.exe";
        if (Path.GetDirectoryName(target) is not { } folder || !IsVersion(Path.GetFileName(folder), out _) || Path.GetDirectoryName(folder) is not { } home) return target;
        var name = Path.GetFileName(target); var starter = Path.Combine(home, name); if (File.Exists(starter)) return starter; if (File.Exists(target)) return target;
        try { return Directory.EnumerateDirectories(home).Select(d => (d, ok: IsVersion(Path.GetFileName(d), out var v), v)).Where(x => x.ok && File.Exists(Path.Combine(x.d, name))).OrderByDescending(x => x.v).Select(x => Path.Combine(x.d, name)).FirstOrDefault() ?? target; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return target; }
        static bool IsVersion(string f, out Version? v) { v = null; foreach (var s in new[] { "app-", "phoenix-" }) if (f.StartsWith(s, StringComparison.OrdinalIgnoreCase) && Version.TryParse(f[s.Length..], out v)) return true; return false; }   // Discord uses both
    }

    public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    static bool Counts(nint h)
    {
        if (!Native.IsWindowVisible(h)) return false;
        int ex = Native.GetWindowLongW(h, Native.GWL_EXSTYLE);
        if ((ex & Native.WS_EX_APPWINDOW) == 0 && ((ex & (Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE)) != 0 || Native.GetWindow(h, 4) != 0)) return false;
        if (Native.DwmGetWindowAttribute(h, 14, out var cloaked, 4) == 0 && cloaked != 0) return false;   // Store apps asleep, other virtual desktops
        return Native.Title(h).Length > 0 && Native.Class(h) is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow");
    }

    static string? Target(nint h, uint pid)
    {
        if (Native.Class(h) == "ApplicationFrameWindow") return WindowId(h) is { } id && id.Contains('!') ? @"shell:AppsFolder\" + id : null;
        if (ByProcess.TryGetValue(pid, out var known)) return known;
        string? target = null;
        var p = Native.OpenProcess(0x1000, false, pid);
        if (p != 0)
            try
            {
                var s = new StringBuilder(512); int n = 512;
                if (Native.GetApplicationUserModelId(p, ref n, s) == 0 && s.Length > 0) target = @"shell:AppsFolder\" + s;
                else { s = new StringBuilder(1024); n = 1024; if (Native.QueryFullProcessImageNameW(p, 0, s, ref n)) target = s.ToString(); }
            }
            finally { Native.CloseHandle(p); }
        return ByProcess[pid] = target is null ? null : Stable(target);
    }

    static string? WindowId(nint h)
    {
        var iid = typeof(IProps).GUID;
        if (SHGetPropertyStoreForWindow(h, ref iid, out var p) != 0) return null;
        var k = new KEY { F = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), P = 5 };
        try { if (p.GetValue(ref k, out var v) != 0) return null; var s = v.Vt == 31 ? Marshal.PtrToStringUni(v.P) : null; PropVariantClear(ref v); return s; }
        finally { Marshal.ReleaseComObject(p); }
    }

    /// <summary>The app's own name, like "Opera", for tips and menus.</summary>
    public static string Name(string target)
    {
        if (Search.NameOf(target) is { } known) return known;
        if (target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) return target[(target.LastIndexOf('!') + 1)..];
        try { var d = System.Diagnostics.FileVersionInfo.GetVersionInfo(target).FileDescription; if (!string.IsNullOrWhiteSpace(d)) return d.Trim(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        return Path.GetFileNameWithoutExtension(target);
    }

    public static void Show(nint h)
    {
        // Windows doesn't let us touch a window of an administrator's program. Task Manager shows its own again when it is started once more.
        if (Native.IsIconic(h) && !Native.ShowWindowAsync(h, 9)) { if (NameOf(h) == "taskmgr") Start("taskmgr.exe"); else SwitchToThisWindow(h, true); return; }
        var top = Native.GetLastActivePopup(h);
        Native.SetForegroundWindow(top != 0 && Native.IsWindowVisible(top) ? top : h);
    }
    /// <summary>Minimizes it and gives the keyboard to the next window, as the Windows taskbar does.</summary>
    public static void Minimize(nint h)
    {
        if (!Native.ShowWindowAsync(h, 6)) return; nint next = 0;
        Native.EnumWindows((o, _) => { if (o == h || Native.IsIconic(o) || !Counts(o)) return true; Native.GetWindowThreadProcessId(o, out var pid); if (pid == Environment.ProcessId) return true; next = o; return false; }, 0);
        if (next != 0) Native.SetForegroundWindow(next);
    }
    /// <summary>Like clicking the X: the app can still ask about unsaved work.</summary>
    public static void Close(nint h) => Native.PostMessageW(h, 0x0112, 0xF060, 0);

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void SwitchToThisWindow(nint h, bool alt);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumChildWindows(nint h, Native.EnumProc p, nint l);
    /// <summary>The program behind a window. Store apps live in a frame of Windows': then it's the app inside that frame.</summary>
    internal static int Owner(nint h)
    {
        Native.GetWindowThreadProcessId(h, out var pid); int own = (int)pid;
        if (Name(own) != "applicationframehost") return own;
        EnumChildWindows(h, (c, _) => { Native.GetWindowThreadProcessId(c, out var p); if ((int)p != own) { own = (int)p; return false; } return true; }, 0);
        return own == (int)pid ? 0 : own;   // never the frame itself: it holds every Store app
    }
    internal static string NameOf(nint window) => Owner(window) is var p && p != 0 ? Name(p) : "";
    static string Name(int pid) { try { using var p = System.Diagnostics.Process.GetProcessById(pid); return p.ProcessName.ToLowerInvariant(); } catch (ArgumentException) { return ""; } catch (InvalidOperationException) { return ""; } }
    /// <summary>Programs that must never be ended from the dock.</summary>
    internal static bool Kept(string name) => name is "" or "explorer" or "driftdock" or "driftdockguard" or "driftdockfiles" or "csrss" or "winlogon" or "dwm" or "applicationframehost" or "searchhost" or "startmenuexperiencehost" or "shellexperiencehost" or "textinputhost";

    /// <summary>
    /// Like "End task" in Windows: the program stops at once, also when it hangs. Unsaved work is lost.
    /// A program that runs as administrator can only be ended by one, so Windows asks for that.
    /// </summary>
    /// <returns>How many programs were ended or handed to Windows</returns>
    public static int End(IEnumerable<nint> windows)
    {
        int done = 0;
        foreach (var pid in windows.Select(Owner).Where(p => p != 0 && p != Environment.ProcessId).Distinct().ToList())
        {
            if (Kept(Name(pid))) continue;
            try { using var p = System.Diagnostics.Process.GetProcessById(pid); p.Kill(); done++; }
            catch (ArgumentException) { done++; }   // it ended by itself just now
            catch (System.ComponentModel.Win32Exception)
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("taskkill.exe", $"/pid {pid} /f") { UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden })?.Dispose(); done++; }
                catch (System.ComponentModel.Win32Exception ex) { Log.Write("Ending a program as administrator was not allowed", ex); }
            }
            catch (InvalidOperationException) { done++; }
        }
        return done;
    }

    public static void Start(string target)
    {
        Native.AllowSetForegroundWindow(-1);   // the new app may put itself in front, over a full-screen game too
        // on a thread of its own: Windows can take seconds to answer, or as long as its question for permission stays open
        var t = new Thread(() => Run(target)) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start();
    }
    static void Run(string target)
    {
        try
        {
            var i = target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
                ? new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }
                : new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true, WorkingDirectory = File.Exists(target) ? Path.GetDirectoryName(target)! : "" };
            System.Diagnostics.Process.Start(i)?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { Log.Write("Could not open something from the dock or search", ex); }
    }
}
