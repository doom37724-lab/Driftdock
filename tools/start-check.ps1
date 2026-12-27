# On the real screen, with the installed Driftdock. Run it after every change to the menu, the Windows key or opening folders: the invisible desktop can't show these.
# Windows' own Start has to be replaced by ours, a second press has to leave no menu, ordinary presses open and close ours, folders and Windows key + E open here.
# Waits until nobody touched the PC for 20 seconds. Start it from an ordinary terminal. -Out takes pictures of the real screen: keep them outside the repo.
param([string]$Out = "")
function Say($t) { $t }
if (& "$PSScriptRoot\busy.ps1") { Say "Something is full screen: not now."; Say "LIVE DONE"; exit 1 }
Add-Type @"
using System; using System.Diagnostics; using System.Runtime.InteropServices;
public static class S { [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int p); [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, UIntPtr e); [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref I i); struct I { public uint Size, Time; }
 public static double Idle() { var i = new I { Size = 8 }; GetLastInputInfo(ref i); return unchecked((uint)Environment.TickCount - i.Time) / 1000.0; }
 public static string Front() { int p; GetWindowThreadProcessId(GetForegroundWindow(), out p); try { return Process.GetProcessById(p).ProcessName; } catch { return "?"; } }
 public static void Key(byte k) { keybd_event(k, 0, 0, UIntPtr.Zero); keybd_event(k, 0, 2, UIntPtr.Zero); }
 static UIntPtr X = (UIntPtr)0x44524654; public static void RealWin() { keybd_event(0x5B, 0, 0, X); System.Threading.Thread.Sleep(60); keybd_event(0x5B, 0, 2, X); }
 public static void SlowWin() { keybd_event(0x5B, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(60); keybd_event(0x5B, 0, 2, UIntPtr.Zero); }
 public static void RealWinE() { keybd_event(0x5B, 0, 0, X); System.Threading.Thread.Sleep(50); keybd_event(0x45, 0, 0, X); System.Threading.Thread.Sleep(50); keybd_event(0x45, 0, 2, X); System.Threading.Thread.Sleep(30); keybd_event(0x5B, 0, 2, X); }
 public static void WinS() { keybd_event(0x5B, 0, 0, UIntPtr.Zero); Key(0x53); keybd_event(0x5B, 0, 2, UIntPtr.Zero); }
 public static void WinE() { keybd_event(0x5B, 0, 0, UIntPtr.Zero); Key(0x45); keybd_event(0x5B, 0, 2, UIntPtr.Zero); } }
"@
for ($i = 0; $i -lt 60 -and [S]::Idle() -lt 20; $i++) { Start-Sleep 1 }; if ([S]::Idle() -lt 20) { Say "Someone is using the PC: not now."; Say "LIVE DONE"; exit 1 }
if (& "$PSScriptRoot\busy.ps1") { Say "Something is full screen: not now."; Say "LIVE DONE"; exit 1 }
$before = [S]::Front(); Say "before: $before"
foreach ($n in 1..4) {
  $seen = @(); [S]::Key(0x5B); $t = [Diagnostics.Stopwatch]::StartNew()
  while ($t.ElapsedMilliseconds -lt 1800) { $f = [S]::Front(); if ($seen.Count -eq 0 -or $seen[-1] -notlike "*$f") { $seen += "$($t.ElapsedMilliseconds) ms $f" }; Start-Sleep -Milliseconds 10 }
  $end = [S]::Front(); if ($n -eq 1 -and $Out) { & "$PSScriptRoot\shot.ps1" 640 200 1280 1240 "$Out\menu.png" }; if ($end -eq "Driftdock" -or $end -eq "SearchHost") { [S]::Key(0x1B); Start-Sleep -Milliseconds 900 }
  Say ("menu ${n}: " + ($seen -join " -> ") + " | ours took its place: " + ($end -eq "Driftdock") + " | Esc gives the keyboard back: " + ([S]::Front() -eq $before)); Start-Sleep -Milliseconds 600
}
foreach ($gap in 60, 330, 600) {
  [S]::SlowWin(); Start-Sleep -Milliseconds $gap; [S]::RealWin(); Start-Sleep -Milliseconds 1700; $f = [S]::Front(); Say "pressed twice, $gap ms apart: no menu left: $($f -eq $before) ($f)"
  if ($f -eq "Driftdock" -or $f -eq "SearchHost") { [S]::Key(0x1B); Start-Sleep -Milliseconds 900 }
}
foreach ($n in 1..3) {
  $seen = @(); [S]::RealWin(); $t = [Diagnostics.Stopwatch]::StartNew(); while ($t.ElapsedMilliseconds -lt 900) { $f = [S]::Front(); if ($seen.Count -eq 0 -or $seen[-1] -notlike "*$f") { $seen += "$($t.ElapsedMilliseconds) ms $f" }; Start-Sleep -Milliseconds 10 }
  $o = [S]::Front(); [S]::RealWin(); Start-Sleep -Milliseconds 800; Say ("ordinary press ${n}: " + ($seen -join " -> ") + " | ours is open: " + ($o -eq "Driftdock") + " | second press closes it: " + ([S]::Front() -eq $before))
}
[S]::WinS(); Start-Sleep -Milliseconds 1800; Say ("Windows' own search is left alone: " + ([S]::Front() -eq "SearchHost")); if ([S]::Front() -eq "SearchHost") { [S]::Key(0x1B); Start-Sleep -Milliseconds 900 }; if ([S]::Front() -eq "SearchHost") { [S]::Key(0x1B); Start-Sleep -Milliseconds 900 }
$had = @(Get-Process DriftdockFiles -ErrorAction SilentlyContinue).Id
Start-Process "$env:USERPROFILE\Downloads"; Start-Sleep 3; $a = @(Get-Process DriftdockFiles -ErrorAction SilentlyContinue | Where-Object { $had -notcontains $_.Id }); Say "a folder opens in Driftdock: $($a.Count -gt 0) (in front: $([S]::Front()))"
if ($Out) { & "$PSScriptRoot\shot.ps1" 0 0 1280 1440 "$Out\folder.png" }
if ($a.Count) { foreach ($x in $a) { [void]$x.CloseMainWindow() }; Start-Sleep 1 }
$had = @(Get-Process DriftdockFiles -ErrorAction SilentlyContinue).Id; [S]::RealWinE(); Start-Sleep -Milliseconds 2500; $a = @(Get-Process DriftdockFiles -ErrorAction SilentlyContinue | Where-Object { $had -notcontains $_.Id }); Say "Windows key + E opens Driftdock: $($a.Count) window(s) (in front: $([S]::Front()))"
if ($a.Count) { foreach ($x in $a) { [void]$x.CloseMainWindow() } }; Start-Sleep -Milliseconds 900; Say "at the end in front: $([S]::Front())"
Say "LIVE DONE"
