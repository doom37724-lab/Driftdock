using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

/// Runs a program on a desktop of its own that nobody sees, so tests can't show a window or take the keyboard from
/// whoever is using the PC. Everything that program starts is ended with it.
public static class OwnDesktop
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SI { public int cb; public string r, desktop, title; public int x, y, w, h, cx, cy, fill, flags; public short show, cbR; public IntPtr r2, i, o, e; }
    [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr process, thread; public int pid, tid; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktop(string name, IntPtr d, IntPtr m, int f, uint access, IntPtr sa);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr d);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcess(string app, StringBuilder cmd, IntPtr a, IntPtr b, bool inherit, uint flags, IntPtr env, string dir, ref SI si, out PI pi);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out int code);
    [DllImport("kernel32.dll")] static extern uint ResumeThread(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr sa, string name);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr p);
    [DllImport("kernel32.dll")] static extern bool TerminateJobObject(IntPtr job, uint code);

    static volatile IntPtr current; public static volatile bool DiskTrouble;
    /// Ends the running test when the disk has less room than this.
    public static System.Threading.TimerCallback DiskGuard(string drive, long least)
    {
        return delegate { if (!DiskTrouble && new System.IO.DriveInfo(drive).AvailableFreeSpace < least) { DiskTrouble = true; if (current != IntPtr.Zero) TerminateJobObject(current, 2); } };
    }

    public static int Run(string command, int seconds)
    {
        string name = "DriftdockTest" + Process.GetCurrentProcess().Id; IntPtr desk = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
        if (desk == IntPtr.Zero) throw new Win32Exception();
        try
        {
            var si = new SI { desktop = name }; si.cb = Marshal.SizeOf(typeof(SI)); PI pi;
            if (!CreateProcess(null, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, false, 4 | 0x8000000, IntPtr.Zero, null, ref si, out pi)) throw new Win32Exception();
            IntPtr job = CreateJobObject(IntPtr.Zero, null); AssignProcessToJobObject(job, pi.process); current = job; ResumeThread(pi.thread);
            int code = -1; if (WaitForSingleObject(pi.process, (uint)seconds * 1000) == 0) GetExitCodeProcess(pi.process, out code);
            current = IntPtr.Zero; TerminateJobObject(job, 1); return code;
        }
        finally { CloseDesktop(desk); }
    }
}
