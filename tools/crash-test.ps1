# The promise that matters most: whatever happens to Driftdock, the real taskbar comes back.
# Runs the published app for real for a few seconds, then ends it in different ways. Own settings folder; the app never opens its panel.
$ErrorActionPreference = "Stop"; $repo = Split-Path $PSScriptRoot -Parent
if (& "$PSScriptRoot\busy.ps1") { "Something is full screen: not now."; exit 1 }
if (Get-Process Driftdock, DriftdockGuard -ErrorAction SilentlyContinue) { "Driftdock is already running: not now."; exit 1 }
Add-Type 'using System; using System.Runtime.InteropServices; public static class T { [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string a, string b); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr GetProp(IntPtr h, string n); [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i); public static int Style() { return GetWindowLong(FindWindow("Shell_TrayWnd", null), -20); } public static bool Bar() { var h = FindWindow("Shell_TrayWnd", null); return IsWindowVisible(h) && GetProp(h, "Driftdock.SeeThrough") == IntPtr.Zero; } }'
Add-Type -AssemblyName System.Windows.Forms
function Area { [T]::Bar() | Out-Null; [Windows.Forms.SystemInformation]::WorkingArea.Height }
$env:DRIFTDOCK_DATA = Join-Path ([IO.Path]::GetTempPath()) "driftdock-crash-test"; $exe = "$repo\publish\Driftdock\Driftdock.exe"; $before = Area; $style = [T]::Style(); $fail = 0
# The guard first: it would open Driftdock again. Then the taskbar gets its room back from a guard without a number.
function End-All { foreach ($k in 1, 2) { foreach ($n in "DriftdockGuard", "Driftdock") { Get-Process $n -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$repo\*" } | Stop-Process -Force -ErrorAction SilentlyContinue }; Start-Sleep -Milliseconds 300 }; Start-Process "$repo\publish\Driftdock\DriftdockGuard.exe" -Wait }
"Before: taskbar visible $([T]::Bar()), room for windows $before"
function Try-End($name, [scriptblock]$end, $wait = 0) {
  $p = Start-Process $exe -PassThru; for ($i = 0; $i -lt 60 -and [T]::Bar(); $i++) { Start-Sleep -Milliseconds 100 }
  Start-Sleep 1; $hidden = -not [T]::Bar(); $room = Area; $w = [Diagnostics.Stopwatch]::StartNew(); & $end $p
  while (-not [T]::Bar() -and $w.Elapsed.TotalSeconds -lt 15) { Start-Sleep -Milliseconds 50 }
  # 8 = stays on top: Windows switches that itself around full-screen programs
  Start-Sleep -Milliseconds 400; $ok = ($room -gt $before) -and ((Area) -eq $before) -and (([T]::Style() -bor 8) -eq ($style -bor 8)) -and $hidden -and [T]::Bar() -and $w.Elapsed.TotalSeconds -lt 3 + $wait; if (-not $ok) { $script:fail++ }
  if ($name -ne "Quit normally") { for ($i = 0; $i -lt 100 -and [T]::Bar(); $i++) { Start-Sleep -Milliseconds 100 }; if ([T]::Bar()) { $script:fail++; "  FAILED: Driftdock did not open again" } else { "  Driftdock opened again and hid the taskbar" } }
  Start-Sleep 1; "{0}: {1} (style {6:X} then {7:X}, was hidden {2}, back after {3:N1} s, room {4} while open, {5} after)" -f $name, $(if ($ok) { "OK" } else { "FAILED" }), $hidden, $w.Elapsed.TotalSeconds, $room, (Area), $style, [T]::Style()
  End-All
}
# A maximized window has to fill the whole screen and stay still. It is put behind everything and never takes the keyboard.
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing 'using System; using System.Windows.Forms; using System.Runtime.InteropServices; public class Back : Form { protected override bool ShowWithoutActivation { get { return true; } } [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int n); [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] static extern bool SystemParametersInfoW(uint a, uint n, ref R r, uint f); public struct R { public int L, T, Rt, B; } public void Big() { WindowState = FormWindowState.Maximized; SetWindowPos(Handle, (IntPtr)1, 0, 0, 0, 0, 0x13); } public string Follow(int ms) { var o = ""; int a = -1, b = -1; var s = System.Diagnostics.Stopwatch.StartNew(); while (s.ElapsedMilliseconds < ms) { Application.DoEvents(); R r, w = new R(); GetWindowRect(Handle, out r); SystemParametersInfoW(0x30, 0, ref w, 0); if (r.B != a || w.B != b) { o += s.ElapsedMilliseconds + "ms window " + r.B + " room " + w.B + "; "; a = r.B; b = w.B; } System.Threading.Thread.Sleep(5); } return o; } }'
$f = New-Object Back; $f.Text = "Driftdock test"; $f.Show(); $f.Big()
try {
  $p = Start-Process $exe -PassThru; $t = $f.Follow(20000); "Maximized window: $t"; $end = ($t.TrimEnd("; ") -split "; ")[-1]
  if ((($t -split "; ").Count -gt 8) -or $end -notmatch "room $([Windows.Forms.Screen]::PrimaryScreen.Bounds.Height)$") { $fail++; "FAILED: it did not stay still" }
  Start-Process $exe --quit; "After quitting: " + $f.Follow(5000)
} finally { $f.Close(); End-All }
try {
  Try-End "Quit normally" { param($p) Start-Process $exe --quit }
  Try-End "Killed" { param($p) Stop-Process -Id $p.Id -Force }
  Try-End "Guard killed first, then the app" { param($p) Get-Process DriftdockGuard | Stop-Process -Force; Start-Sleep 7; if ([T]::Bar()) { "  (taskbar came back while there was no guard)" }; Stop-Process -Id $p.Id -Force } 7
} finally { if (-not [T]::Bar()) { Start-Process "$repo\publish\Driftdock\DriftdockGuard.exe" -Wait }; if (Test-Path "$env:DRIFTDOCK_DATA\errors.log") { Get-Content "$env:DRIFTDOCK_DATA\errors.log" }; Remove-Item $env:DRIFTDOCK_DATA -Recurse -Force -ErrorAction SilentlyContinue }
"After: taskbar visible $([T]::Bar()), room for windows $(Area)"; exit $fail
