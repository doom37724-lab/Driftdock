using System.Diagnostics;
using System.Runtime.InteropServices;
using Driftdock.Sys;

// The safety net. Driftdock starts this and tells it its own number. It waits until Driftdock is gone, for whatever reason,
// and then shows the taskbar again. When Driftdock didn't close on purpose, it also writes down why and opens it again.
// Run without a number, it only shows the taskbar.
using var here = new Mutex(false, @"Local\Driftdock.Guard");   // lets the installer see it is still working
int? next = null; string why = "";
if (args.Length > 0 && int.TryParse(args[0], out var id))
{
    using var flag = Comeback.Flag(id);   // before looking for Driftdock: while that runs it holds the same flag
    try
    {
        using var app = Process.GetProcessById(id); _ = app.SafeHandle;   // held, so its last number can still be read afterwards
        var began = app.StartTime; app.WaitForExit(); var ran = DateTime.Now - began;
        bool onPurpose = flag.WaitOne(0), signingOut = Native.GetSystemMetrics(0x2000) != 0;
        next = Comeback.Next(onPurpose, signingOut, ran, Comeback.Times(args));
        if (!onPurpose)
        {
            int? code = null; try { code = app.ExitCode; } catch (InvalidOperationException) { }
            why = $"Driftdock was ended after {Comeback.Words(ran)}: {(signingOut ? "Windows was signing out or shutting down" : Comeback.Meaning(code))}{(code is { } c ? $" (0x{c:X8})" : "")}. {Memory()}";
        }
    }
    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }   // gone already: only the taskbar matters
}
for (int i = 0; i < 10; i++) { Taskbar.Show(); Thread.Sleep(200); if (Taskbar.Visible) break; }
if (why.Length == 0) return;
if (next is { } n)
    try
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Driftdock.exe")) { UseShellExecute = false }; start.ArgumentList.Add(Comeback.Word); start.ArgumentList.Add(n.ToString());
        using var again = Process.Start(start); why += " Opened again.";
    }
    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException) { why += $" It could not be opened again: {ex.Message}"; }
else if (Native.GetSystemMetrics(0x2000) == 0) why += $" That was {Comeback.Most + 1} times in a row, so it stays closed.";
Log.Closed(why);

static string Memory()
{
    var m = new Room.Status { Size = Marshal.SizeOf<Room.Status>() };
    return Room.GlobalMemoryStatusEx(ref m) ? $"Free memory: {m.Free / 1e9:0.0} GB, {m.FreeWithPageFile / 1e9:0.0} GB with the page file." : "";
}
static class Room
{
    [StructLayout(LayoutKind.Sequential)] public struct Status { public int Size, Load; public ulong Total, Free, TotalPageFile, FreeWithPageFile, TotalVirtual, FreeVirtual, Extra; }
    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref Status s);
}
