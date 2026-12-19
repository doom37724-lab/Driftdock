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
        return ByProcess[pid] = target;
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
        if (Native.IsIconic(h)) Native.ShowWindowAsync(h, 9);
        var top = Native.GetLastActivePopup(h);
        Native.SetForegroundWindow(top != 0 && Native.IsWindowVisible(top) ? top : h);
    }
    /// <summary>Minimizes it and gives the keyboard to the next window, as the Windows taskbar does.</summary>
    public static void Minimize(nint h)
    {
        Native.ShowWindowAsync(h, 6); nint next = 0;
        Native.EnumWindows((o, _) => { if (o == h || Native.IsIconic(o) || !Counts(o)) return true; Native.GetWindowThreadProcessId(o, out var pid); if (pid == Environment.ProcessId) return true; next = o; return false; }, 0);
        if (next != 0) Native.SetForegroundWindow(next);
    }
    /// <summary>Like clicking the X: the app can still ask about unsaved work.</summary>
    public static void Close(nint h) => Native.PostMessageW(h, 0x0112, 0xF060, 0);

    public static void Start(string target)
    {
        Native.AllowSetForegroundWindow(-1);   // the new app may put itself in front, over a full-screen game too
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
