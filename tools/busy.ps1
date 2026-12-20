# Says whether something is full screen (a game, a video). Tests that show a window on the real screen must not run then.
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Busy {
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
  public struct R { public int L, T, Rt, B; }
  public static bool FullScreen() { SetProcessDPIAware(); var h = GetForegroundWindow(); if (h == IntPtr.Zero || h == GetShellWindow()) return false;
    var c = new System.Text.StringBuilder(64); GetClassName(h, c, 64); if (c.ToString() == "WorkerW" || c.ToString() == "Progman") return false;
    R r; GetWindowRect(h, out r); return r.L <= 0 && r.T <= 0 && r.Rt >= GetSystemMetrics(0) && r.B >= GetSystemMetrics(1) && (GetWindowLong(h, -16) & 0xC00000) != 0xC00000 && (GetWindowLong(h, -16) & 0x40000) == 0; }
}
'@
[Busy]::FullScreen()
