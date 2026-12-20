# Takes pictures of a test copy: own settings, never takes the keyboard or the mouse, leaves the taskbar alone.
# Real pictures can show private things: save them outside the repo. -Demo uses made-up content on a plain backdrop, for the README.
param([string]$Out, [switch]$Cost, [switch]$Demo, [string]$Left = "", [string]$Right = "")
$ErrorActionPreference = "Stop"; $repo = Split-Path $PSScriptRoot -Parent
if (& "$PSScriptRoot\busy.ps1") { "Something is full screen: not now."; exit 1 }
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing -Path "$PSScriptRoot\Backdrop.cs"
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Wn { [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string a, string b); [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f); public struct R { public int L, T, Rt, B; } }
'@
$exe = "$repo\publish\Driftdock\Driftdock.exe"; $sw = [Windows.Forms.Screen]::PrimaryScreen.Bounds.Width; $sh = [Windows.Forms.Screen]::PrimaryScreen.Bounds.Height
$data = Join-Path ([IO.Path]::GetTempPath()) ("driftdock-look-" + [guid]::NewGuid().ToString("N")); New-Item -ItemType Directory $data | Out-Null
if ($Left) { [IO.File]::WriteAllText("$data\settings.json", (@{ Colours = "Own"; ColourLeft = $Left; ColourRight = $Right } | ConvertTo-Json)) }
$env:DRIFTDOCK_DATA = $data; $env:DRIFTDOCK_QUIET = "1"; $back = @()
if ($Demo) {
  python "$PSScriptRoot\demo-files.py" "$data\home" | Out-Null; $env:DRIFTDOCK_HOME = "$data\home"   # no real file names in the pictures
  $env:DRIFTDOCK_DEMO = "1"; $sys = "$env:WINDIR\System32"; $t = (Get-Date)
  $pins = @("$env:WINDIR\explorer.exe", "$sys\notepad.exe", "$sys\mspaint.exe", "$sys\charmap.exe", "$sys\taskmgr.exe", "$sys\SnippingTool.exe") | Where-Object { Test-Path $_ } | ForEach-Object { @{ Name = "App"; Target = $_ } }
  [IO.File]::WriteAllText("$data\settings.json", (@{ Colours = $(if ($Left) { "Own" } else { "Wallpaper" }); ColourLeft = $(if ($Left) { $Left } else { "#1C96AC" }); ColourRight = $(if ($Right) { $Right } else { "#5B3FA8" }); Pins = @($pins); Reminders = @(@{ Id = [guid]::NewGuid(); Text = "Pizza"; Due = $t.AddMinutes(12).ToString("s") }, @{ Id = [guid]::NewGuid(); Text = "Call mum"; Due = $t.Date.AddDays(1).AddHours(18).ToString("s") }) } | ConvertTo-Json -Depth 5))
  foreach ($r in @((New-Object Drawing.Rectangle(($sw/2-460), 0, 920, 470)), (New-Object Drawing.Rectangle(($sw/2-460), ($sh-780), 920, 780)))) { $f = New-Object Backdrop($r, $sh); $f.Show(); $back += $f }
}
function Wait-A($s) { $u = (Get-Date).AddSeconds($s); while ((Get-Date) -lt $u) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 30 } }
$wide = if ($Demo) { 920 } else { 720 }; $x = $sw/2 - $wide/2
$p = Start-Process $exe -PassThru
try {
  Wait-A 4
  & "$PSScriptRoot\shot.ps1" $x 0 $wide 110 "$Out\small.png"; if ($Demo) { & "$PSScriptRoot\shot.ps1" $x ($sh-110) $wide 110 "$Out\dock.png" } else { & "$PSScriptRoot\shot.ps1" ($sw/2-560) ($sh-110) 1120 110 "$Out\dock.png" }
  if ($Cost) { Wait-A 6; "At rest:"; & "$PSScriptRoot\cost.ps1" $p.Id 30 }
  foreach ($t in "music", "search", "files", "notes", "quick") {
    Start-Process $exe -Wait; Wait-A 1.5; & "$PSScriptRoot\shot.ps1" $x 0 $wide 480 "$Out\$t.png"
    if ($Cost) { Wait-A 2; "${t}:"; & "$PSScriptRoot\cost.ps1" $p.Id 10 } }
  Start-Process $exe -Wait; Wait-A 2; & "$PSScriptRoot\shot.ps1" ($sw/2-460) ($sh-760) 920 760 "$Out\start.png"
  Start-Process $exe -Wait; Wait-A 1.5; $h = [Wn]::FindWindow([NullString]::Value, "Driftdock settings"); [void][Wn]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x13); Wait-A 1; $r = New-Object Wn+R; [void][Wn]::GetWindowRect($h, [ref]$r)
  & "$PSScriptRoot\shot.ps1" $r.L $r.T ($r.Rt-$r.L) ($r.B-$r.T) "$Out\settings.png"
} finally { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue; $back | ForEach-Object { $_.Close() }; if (Test-Path "$data\errors.log") { Get-Content "$data\errors.log" }; Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue }
