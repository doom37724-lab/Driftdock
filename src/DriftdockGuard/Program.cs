using System.Diagnostics;
using Driftdock.Sys;

// The safety net. Driftdock starts this before it hides the taskbar. It waits until Driftdock is gone, for whatever
// reason, and then shows the taskbar again. Run without a number, it shows the taskbar right away.
using var here = new Mutex(false, @"Local\Driftdock.Guard");   // lets the installer see it is still working
if (args.Length == 1 && int.TryParse(args[0], out var id))
    try { using var app = Process.GetProcessById(id); app.WaitForExit(); }
    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
for (int i = 0; i < 10; i++) { Taskbar.Show(); Thread.Sleep(200); if (Taskbar.Visible) break; }
