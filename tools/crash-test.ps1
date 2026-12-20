# The promise that matters most: whatever happens to Driftdock, the real taskbar comes back.
# Runs the published app for real for a few seconds, then ends it in different ways. Own settings folder; the app never opens its panel.
$ErrorActionPreference = "Stop"; $repo = Split-Path $PSScriptRoot -Parent
if (& "$PSScriptRoot\busy.ps1") { "Something is full screen: not now."; exit 1 }
if (Get-Process Driftdock, DriftdockGuard -ErrorAction SilentlyContinue) { "Driftdock is already running: not now."; exit 1 }
Add-Type 'using System; using System.Runtime.InteropServices; public static class T { [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string a, string b); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr GetProp(IntPtr h, string n); [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i); public static int Style() { return GetWindowLong(FindWindow("Shell_TrayWnd", null), -20); } public static bool Bar() { var h = FindWindow("Shell_TrayWnd", null); return IsWindowVisible(h) && GetProp(h, "Driftdock.SeeThrough") == IntPtr.Zero; } }'
Add-Type -AssemblyName System.Windows.Forms
function Area { [T]::Bar() | Out-Null; [Windows.Forms.SystemInformation]::WorkingArea.Height }
$env:DRIFTDOCK_DATA = Join-Path ([IO.Path]::GetTempPath()) "driftdock-crash-test"; $exe = "$repo\publish\Driftdock\Driftdock.exe"; $before = Area; $style = [T]::Style(); $fail = 0
"Before: taskbar visible $([T]::Bar()), room for windows $before"
function Try-End($name, [scriptblock]$end, $wait = 0) {
  $p = Start-Process $exe -PassThru; for ($i = 0; $i -lt 60 -and [T]::Bar(); $i++) { Start-Sleep -Milliseconds 100 }
  Start-Sleep 1; $hidden = -not [T]::Bar(); $room = Area; $w = [Diagnostics.Stopwatch]::StartNew(); & $end $p
  while (-not [T]::Bar() -and $w.Elapsed.TotalSeconds -lt 15) { Start-Sleep -Milliseconds 50 }
  # 8 = stays on top: Windows switches that itself around full-screen programs
  Start-Sleep -Milliseconds 400; $ok = ($room -gt $before) -and ((Area) -eq $before) -and (([T]::Style() -bor 8) -eq ($style -bor 8)) -and $hidden -and [T]::Bar() -and $w.Elapsed.TotalSeconds -lt 3 + $wait; if (-not $ok) { $script:fail++ }
  Start-Sleep 1; "{0}: {1} (style {6:X} then {7:X}, was hidden {2}, back after {3:N1} s, room {4} while open, {5} after)" -f $name, $(if ($ok) { "OK" } else { "FAILED" }), $hidden, $w.Elapsed.TotalSeconds, $room, (Area), $style, [T]::Style()
  Get-Process Driftdock, DriftdockGuard -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$repo\*" } | Stop-Process -Force
}
try {
  Try-End "Quit normally" { param($p) Start-Process $exe --quit }
  Try-End "Killed" { param($p) Stop-Process -Id $p.Id -Force }
  Try-End "Guard killed first, then the app" { param($p) Get-Process DriftdockGuard | Stop-Process -Force; Start-Sleep 7; if ([T]::Bar()) { "  (taskbar came back while there was no guard)" }; Stop-Process -Id $p.Id -Force } 7
} finally { if (-not [T]::Bar()) { Start-Process "$repo\publish\Driftdock\DriftdockGuard.exe" -Wait }; if (Test-Path "$env:DRIFTDOCK_DATA\errors.log") { Get-Content "$env:DRIFTDOCK_DATA\errors.log" }; Remove-Item $env:DRIFTDOCK_DATA -Recurse -Force -ErrorAction SilentlyContinue }
"After: taskbar visible $([T]::Bar()), room for windows $(Area)"; exit $fail
