using System.Diagnostics;
using System.Runtime.InteropServices;
using Driftdock.Sys;

// The safety net. Driftdock starts this and tells it its own number. It waits until Driftdock is gone, for whatever reason,
// and then shows the taskbar again. When Driftdock didn't close on purpose, it also writes down why and opens it again.
// Run without a number, it only shows the taskbar.
using var here = new Mutex(false, @"Local\Driftdock.Guard");   // lets the installer see it is still working
int? next = null; string why = ""; EventWaitHandle? ending = null; const string Stopped = "Signing out or shutting down was stopped.";
if (args.Length > 0 && int.TryParse(args[0], out var id))
{
    using var flag = Comeback.Flag(id);   // before looking for Driftdock: while that runs it holds the same flag
    try
    {
        using var app = Process.GetProcessById(id); _ = app.SafeHandle;   // held, so its last number can still be read afterwards
        using var watched = Comeback.Watched(id); watched.Set();
        var began = app.StartTime; app.WaitForExit(); var ran = DateTime.Now - began;
        bool onPurpose = flag.WaitOne(0);
        next = Comeback.Next(onPurpose, SigningOut(), ran, Comeback.Times(args));
        if (!onPurpose && app.ExitCode == Comeback.Ending) { ending = Comeback.Waiting(); next = ran >= Comeback.Settled ? 0 : Comeback.Times(args); }   // no fault, so it doesn't count
        else if (!onPurpose) why = Ended(app, ran);
    }
    // Gone already, before this guard could look. That can also be a normal Quit, so only the taskbar matters.
    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
}
for (int i = 0; i < 10; i++) { Taskbar.Show(); Thread.Sleep(200); if (Taskbar.Visible) break; }
if (ending is not null) { using (ending) if (!CalledOff(ending)) return; why = Stopped; }   // let go before opening Driftdock: that raises it, and a raised one would end the next wait at once
while (why.Length > 0)
{
    if (next is not { } n) { Log.Closed(SigningOut() ? why : $"{why} That was {Comeback.Most + 1} times in a row, so it stays closed."); return; }
    try
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Driftdock.exe")) { UseShellExecute = false }; start.ArgumentList.Add(Comeback.Word); start.ArgumentList.Add(n.ToString());
        using var again = Process.Start(start)!; using var flag = Comeback.Flag(again.Id); using var watched = Comeback.Watched(again.Id);
        Log.Closed(why + " Opened again."); why = "";
        // Stay until the new one has a guard of its own. If it ends before that, it counts as one more time.
        var time = Stopwatch.StartNew();
        while (time.Elapsed < TimeSpan.FromSeconds(30) && !watched.WaitOne(200))
        {
            if (!again.HasExited) continue;
            if (flag.WaitOne(0) || again.ExitCode == 0) return;   // asked to quit, or somebody had opened Driftdock already
            if (again.ExitCode == Comeback.Ending) { using var w = Comeback.Waiting(); if (!CalledOff(w)) return; next = n; why = Stopped; break; }
            next = Comeback.Next(false, SigningOut(), time.Elapsed, n); why = Ended(again, time.Elapsed); Thread.Sleep(2000); break;
        }
    }
    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException or InvalidOperationException) { Log.Closed($"{why} It could not be opened again: {ex.Message}".Trim()); return; }
}

static bool SigningOut() => Native.GetSystemMetrics(0x2000) != 0;
static bool CalledOff(EventWaitHandle letGo) => Comeback.CalledOff(SigningOut, letGo, TimeSpan.FromSeconds(10));
static string Ended(Process p, TimeSpan ran)
{
    int? code = null; try { code = p.ExitCode; } catch (InvalidOperationException) { }
    var m = new Room.Status { Size = Marshal.SizeOf<Room.Status>() };
    return $"Driftdock was ended after {Comeback.Words(ran)}: {(SigningOut() ? "Windows was signing out or shutting down" : Comeback.Meaning(code))}{(code is { } c ? $" (0x{c:X8})" : "")}."
        + (Room.GlobalMemoryStatusEx(ref m) ? $" Free memory: {m.Free / 1e9:0.0} GB, {m.FreeWithPageFile / 1e9:0.0} GB with the page file." : "");
}
static class Room
{
    [StructLayout(LayoutKind.Sequential)] public struct Status { public int Size, Load; public ulong Total, Free, TotalPageFile, FreeWithPageFile, TotalVirtual, FreeVirtual, Extra; }
    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref Status s);
}
