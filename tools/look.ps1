# Opens a test copy (own settings, never takes the keyboard, leaves the taskbar alone), goes through the tabs and saves pictures.
# The pictures can show private things: save them outside the repo.
param([string]$Out, [string[]]$Tabs = @("Music", "Search", "Clipboard and reminders", "Quick controls"), [switch]$Cost, [string]$Settings = "")
$ErrorActionPreference = "Stop"; $repo = Split-Path $PSScriptRoot -Parent
if (& "$PSScriptRoot\busy.ps1") { "Something is full screen: not now."; exit 1 }
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$exe = "$repo\src\Driftdock\bin\Release\net10.0-windows10.0.22621.0\win-x64\Driftdock.exe"
$data = Join-Path ([IO.Path]::GetTempPath()) ("driftdock-look-" + [guid]::NewGuid().ToString("N")); New-Item -ItemType Directory $data | Out-Null
if ($Settings) { [IO.File]::WriteAllText("$data\settings.json", $Settings) }
$env:DRIFTDOCK_DATA = $data; $env:DRIFTDOCK_QUIET = "1"
$w = [Busy]; Add-Type -AssemblyName System.Windows.Forms
$sw = [Windows.Forms.Screen]::PrimaryScreen.Bounds.Width; $sh = [Windows.Forms.Screen]::PrimaryScreen.Bounds.Height
function Press($name) {
  $c = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)
  foreach ($win in [Windows.Automation.AutomationElement]::RootElement.FindAll("Children", $c)) {
    $b = $win.FindFirst("Descendants", (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, $name)))
    if ($b) { $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); return }
  }
  throw "No button called $name"
}
$p = Start-Process $exe -PassThru
try {
  Start-Sleep 4
  & "$PSScriptRoot\shot.ps1" ($sw/2-360) 0 720 110 "$Out\small.png"; & "$PSScriptRoot\shot.ps1" ($sw/2-560) ($sh-110) 1120 110 "$Out\dock.png"
  if ($Cost) { Start-Sleep 4; "At rest:"; & "$PSScriptRoot\cost.ps1" $p.Id 15 }
  Start-Process $exe -Wait; Start-Sleep 1
  foreach ($t in $Tabs) { Press $t; Start-Sleep 1.3; & "$PSScriptRoot\shot.ps1" ($sw/2-360) 0 720 440 "$Out\$($t.Split(' ')[0]).png"
    if ($Cost) { "${t}:"; & "$PSScriptRoot\cost.ps1" $p.Id 8 } }
} finally { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue; if (Test-Path "$data\errors.log") { Get-Content "$data\errors.log" }; Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue }
