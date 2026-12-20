# Takes pictures of the file window with made-up files: own settings, never takes the keyboard or the mouse.
param([string]$Out, [string]$Left = "", [string]$Right = "")
$ErrorActionPreference = "Stop"; $repo = Split-Path $PSScriptRoot -Parent
if (& "$PSScriptRoot\busy.ps1") { "Something is full screen: not now."; exit 1 }
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing -Path "$PSScriptRoot\Backdrop.cs"; Add-Type -AssemblyName System.Windows.Forms
Add-Type 'using System; using System.Runtime.InteropServices; public static class Wf { [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string a, string b); [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f); [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l); public struct R { public int L, T, Rt, B; } }'
$base = Join-Path ([IO.Path]::GetTempPath()) ("driftdock-files-" + [guid]::NewGuid().ToString("N")); $dir = "$base\home"; New-Item -ItemType Directory "$base\data\search" -Force | Out-Null
$free = (New-Object IO.DriveInfo "C").AvailableFreeSpace
try {
  python "$PSScriptRoot\demo-files.py" $dir | Out-Null
  if ($free - (New-Object IO.DriveInfo "C").AvailableFreeSpace -gt 2GB) { throw "The made-up files take real room." }
  if ($Left) { [IO.File]::WriteAllText("$base\data\settings.json", (@{ Colours = "Own"; ColourLeft = $Left; ColourRight = $Right } | ConvertTo-Json)) }
  $env:DRIFTDOCK_DATA = "$base\data"; $env:DRIFTDOCK_HOME = $dir; $env:DRIFTDOCK_ROOTS = $dir; $env:DRIFTDOCK_QUIET = "1"
  $p = Start-Process "$repo\publish\Driftdock\DriftdockFiles.exe" "`"$dir\Videos`"" -PassThru; Start-Sleep 3
  $screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $back = New-Object Backdrop($screen, $screen.Height); $back.Show(); [Windows.Forms.Application]::DoEvents()   # nothing of the real screen shows through
  $h = [Wf]::FindWindow([NullString]::Value, "Driftdock Files"); [void][Wf]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x13); Start-Sleep 2; [void][Wf]::SendMessage($h, 0x86, [IntPtr]1, [IntPtr]0); Start-Sleep 1; # drawn as the active window, without taking the keyboard
  $r = New-Object Wf+R; [void][Wf]::GetWindowRect($h, [ref]$r)
  & "$PSScriptRoot\shot.ps1" $r.L $r.T ($r.Rt-$r.L) ($r.B-$r.T) "$Out\files-window.png"; & "$PSScriptRoot\cost.ps1" $p.Id 8
} finally { if ($back) { $back.Close() }; if ($p) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue }; Start-Sleep 1; Get-ChildItem "$base\data\errors.log" -ErrorAction SilentlyContinue | Get-Content; Remove-Item $base -Recurse -Force -ErrorAction SilentlyContinue }
