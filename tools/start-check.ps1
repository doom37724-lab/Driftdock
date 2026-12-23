# On the real screen, with the installed Driftdock: presses the Windows key the way a program does. Driftdock's key watcher ignores such
# presses, so Windows' own Start comes up, and Driftdock's has to take its place. Waits until nobody touched the PC for 20 seconds.
if (& "$PSScriptRoot\busy.ps1") { "Something is full screen: not now."; exit 1 }
Add-Type @'
using System; using System.Diagnostics; using System.Runtime.InteropServices;
public static class S { [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int p); [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, UIntPtr e); [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref I i); struct I { public uint Size, Time; }
 public static double Idle() { var i = new I { Size = 8 }; GetLastInputInfo(ref i); return unchecked((uint)Environment.TickCount - i.Time) / 1000.0; }
 public static string Front() { int p; GetWindowThreadProcessId(GetForegroundWindow(), out p); try { return Process.GetProcessById(p).ProcessName; } catch { return "?"; } }
 public static void Key(byte k) { keybd_event(k, 0, 0, UIntPtr.Zero); keybd_event(k, 0, 2, UIntPtr.Zero); } }
'@
for ($i = 0; $i -lt 50 -and [S]::Idle() -lt 20; $i++) { Start-Sleep 1 }; if ([S]::Idle() -lt 20) { "Someone is using the PC: not now."; exit 1 }
$before = [S]::Front(); $seen = @(); [S]::Key(0x5B); $t = [Diagnostics.Stopwatch]::StartNew()
while ($t.ElapsedMilliseconds -lt 2500) { $f = [S]::Front(); if ($seen.Count -eq 0 -or $seen[-1] -notlike "*$f") { $seen += "$($t.ElapsedMilliseconds) ms $f" }; Start-Sleep -Milliseconds 10 }
$end = [S]::Front(); if ($end -eq "Driftdock") { [S]::Key(0x1B); Start-Sleep -Milliseconds 700 }
"in front, in order: " + ($seen -join " -> "); "ours took its place: " + ($end -eq "Driftdock"); "Esc gives the keyboard back to the same app: " + ([S]::Front() -eq $before)
