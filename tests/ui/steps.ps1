param([string]$Log, [string]$Out)
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent; $script:bad = 0
function Say($t) { [IO.File]::AppendAllText($Log, "$t`r`n") }
function Check($what, $ok) { if (-not $ok) { $script:bad++ }; Say ("{0}  {1}" -f $(if ($ok) { "ok    " } else { "FAILED" }), $what) }
try {
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Drawing; using System.Runtime.InteropServices; using System.Text; using System.Collections.Generic;
public static class W {
  public delegate bool P(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(P p, IntPtr l); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n); [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l); [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f); [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
  [DllImport("user32.dll")] public static extern int GetWindowRgnBox(IntPtr h, out R r); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c); [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
  public struct R { public int L, T, Rt, B; }
  public static long Find(int pid, string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { int p; GetWindowThreadProcessId(h, out p); var s = new StringBuilder(200); GetWindowText(h, s, 200); if ((pid == 0 || p == pid) && s.ToString() == title) { f = h; return false; } return true; }, IntPtr.Zero); return (long)f; }
  public static long Front() { return (long)GetForegroundWindow(); }
  public static int Height(IntPtr h) { R r; GetWindowRgnBox(h, out r); return r.B - r.T; }
  public static int Width(IntPtr h) { R r; GetWindowRgnBox(h, out r); return r.Rt - r.L; }
  public static void Shot(IntPtr h, string f) { R r; GetWindowRect(h, out r); using (var b = new Bitmap(r.Rt - r.L, r.B - r.T)) { using (var g = Graphics.FromImage(b)) { var dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); } b.Save(f); } }
}
'@
[void][W]::SetProcessDPIAware()
$data = Join-Path ([IO.Path]::GetTempPath()) ("driftdock-ui-" + [guid]::NewGuid().ToString("N")); New-Item -ItemType Directory $data | Out-Null
$map = "$env:WINDIR\System32\charmap.exe"
[IO.File]::WriteAllText("$data\settings.json", (@{ ClipboardOn = $false; HideTaskbar = $false; HotkeyMods = 7; HotkeyKey = 0x87; Kept = @("my address", "my spare text"); Pins = @(@{ Name = "Character Map"; Target = $map }) } | ConvertTo-Json -Depth 5))
$env:DRIFTDOCK_DATA = $data; $myhome = "$data\home"; foreach ($f in "Downloads", "Desktop", "Documents", "Videos") { New-Item -ItemType Directory "$myhome\$f" -Force | Out-Null }
[IO.File]::WriteAllText("$myhome\Documents\Holiday budget 2026.txt", "x"); [IO.File]::WriteAllText("$myhome\Downloads\Newest note.txt", "x"); $env:DRIFTDOCK_HOME = $myhome; $env:DRIFTDOCK_ROOTS = "$myhome\"
if ($Out) { New-Item -ItemType Directory "$data\pictures" -Force | Out-Null; $env:DRIFTDOCK_PICTURES = "$data\pictures" }
function Pic($title, $to) { Start-Sleep -Milliseconds 1100; Copy-Item "$data\pictures\$title.png" $to }   # the test copy draws itself twice a second
$exe = "$repo\publish\Driftdock\Driftdock.exe"; $p = Start-Process $exe -PassThru
for ($i = 0; $i -lt 80 -and [W]::Find($p.Id, "Driftdock dock") -eq 0; $i++) { Start-Sleep -Milliseconds 100 }; Start-Sleep 3
$pill = [W]::Find($p.Id, "Driftdock"); $dock = [W]::Find($p.Id, "Driftdock dock")
Check "pill and dock are there" ($pill -ne 0 -and $dock -ne 0)
$pillUi = [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$pill); $dockUi = [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$dock)
function Named($root, $name) { $root.FindFirst("Descendants", (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, $name))) }
function Press($root, $name) { $b = Named $root $name; if (-not $b) { Check "button '$name' exists" $false; return }; $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Put($root, $name, $text) { $b = Named $root $name; $b.SetFocus(); $b.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($text) }
function Key($h, $vk) { [void][W]::PostMessage($h, 0x100, $vk, 1); [void][W]::PostMessage($h, 0x101, $vk, 0xC0000001L) }
function Until([scriptblock]$t, $s = 6) { for ($i = 0; $i -lt $s * 10; $i++) { if (& $t) { return $true }; Start-Sleep -Milliseconds 100 }; $false }
function Settings { for ($n = 0; $n -lt 20; $n++) { try { return ([IO.File]::ReadAllText("$data\settings.json") | ConvertFrom-Json) } catch { Start-Sleep -Milliseconds 20 } } }
$small = [W]::Height($pill); Check "closed pill is small ($([W]::Width($pill)) x $small)" ($small -lt 70 -and $small -gt 10)

# dock
$name = "Character Map"; if (-not (Named $dockUi $name)) { $name = "charmap" }
Say "        app is called: $name"; Press $dockUi $name; Check "dock starts an app" (Until { [W]::Find(0, "Character Map") -ne 0 } 10)
$win = [W]::Find(0, "Character Map"); Start-Sleep 1
[void][W]::SetForegroundWindow($win); Start-Sleep 1; Press $dockUi $name; Check "click on the app in front minimizes it" (Until { [W]::IsIconic($win) })
Start-Sleep 1; Press $dockUi $name; Check "next click brings it back" (Until { -not [W]::IsIconic($win) })
$wide = [W]::Width($dock)

# pill
Start-Process $exe -Wait; Check "opens" (Until { [W]::Height($pill) -gt 150 }); Start-Sleep 1
if ($Out) { Pic "Driftdock" "$Out\t-music.png"; Pic "Driftdock dock" "$Out\t-dock.png" }
function Range($name) { (Named $pillUi $name).GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern) }   # a test copy has made-up apps and a made-up screen
Press $pillUi "Music"; Check "each app has its own volume" (Until { $null -ne (Named $pillUi "Volume of Voice chat") }); Check "the panel grew for them" (Until { [W]::Height($pill) -gt 290 })
(Range "Volume of Voice chat").SetValue(.25); Start-Sleep -Milliseconds 1700; Check "an app's volume stays where it was put" ([Math]::Abs((Range "Volume of Voice chat").Current.Value - .25) -lt .01); Check "and the others don't move" ([Math]::Abs((Range "Volume of Music player").Current.Value - .8) -lt .01)
if ($Out) { Pic "Driftdock" "$Out\t-mixer.png" }
function Order($line) { $c = New-Object IO.Pipes.NamedPipeClientStream(".", "Driftdock-Test-$((Get-Process -Id $PID).SessionId)", [IO.Pipes.PipeDirection]::InOut); try { $c.Connect(3000); $o = [Text.Encoding]::UTF8.GetBytes("$line`n"); $c.Write($o, 0, $o.Length); (New-Object IO.StreamReader($c)).ReadLine() | ConvertFrom-Json } finally { $c.Dispose() } }
Check "D6Deck can turn one app up" ((Order "volume +15 voice").apps.Where({ $_.name -eq "Voice chat" })[0].level -in 39..41); Check "and hears when an app isn't there" (-not (Order "volume +5 nothing like it").ok)
Check "D6Deck turns graphics off and on" (-not (Order "graphics").graphics -and (Order "graphics").graphics); Check "and picks the desktop picture" ((Order "scene ring").scene -eq "ring" -and (Settings).Scene -eq "Ring"); [void](Order "scene bars")
[void](Order "open quick"); Check "and opens a page" (Until { $null -ne (Named $pillUi "Windows panel") -or $null -ne (Named $pillUi "Video mode") }); Check "nothing else gets through" ((Order "run notepad.exe").why -eq "unknown")
Press $pillUi "Search"; Start-Sleep 1; Put $pillUi "What to search for" "notepad"; Check "finds Notepad" (Until { $null -ne (Named $pillUi "Notepad") })
Start-Sleep 1; if ($Out) { Pic "Driftdock" "$Out\t-search.png" }
Put $pillUi "What to search for" "12*4.5"; Check "search works out a sum" (Until { $null -ne (Named $pillUi "= 54") })
Put $pillUi "What to search for" "twitch.tv"; Check "search knows a website" (Until { $null -ne (Named $pillUi "Keep as a favourite") }); Press $pillUi "Keep as a favourite"; Check "the star keeps it" (Until { @((Settings).Sites).Count -eq 1 -and (Settings).Sites[0].Url -eq "https://twitch.tv/" })
Put $pillUi "What to search for" ""; Check "favourites show when nothing is typed" (Until { $null -ne (Named $pillUi "Remove twitch.tv from favourites") }); Start-Sleep -Milliseconds 600; if ($Out) { Pic "Driftdock" "$Out\t-sites.png" }
Press $pillUi "Remove twitch.tv from favourites"; Check "and can go again" (Until { @((Settings).Sites).Count -eq 0 })
Press $pillUi "Files"; Check "Files shows the newest file" (Until { $null -ne (Named $pillUi "Newest note.txt") }); if ($Out) { Pic "Driftdock" "$Out\t-files.png" }
Check "the search list is made by itself" (Until { @(Get-ChildItem "$data\search" -Filter *.list -ErrorAction SilentlyContinue).Count -eq 1 } 60)
Press $pillUi "Search"; Start-Sleep 1; Put $pillUi "What to search for" "holiday budget"; Check "search uses that list" (Until { $null -ne (Named $pillUi "Holiday budget 2026.txt") })
Check "the file window is on the dock" ($null -ne (Named $dockUi "Driftdock Files"))
Press $pillUi "Clipboard and reminders"; Start-Sleep 1; Put $pillUi "New reminder" "pizza in 12 min"; Start-Sleep -Milliseconds 300; Key $pill 0x0D
Check "typed reminder is saved" (Until { (Settings).Reminders.Count -eq 1 -and (Settings).Reminders[0].Text -eq "Pizza" })
Check "kept texts are there after a start" ($null -ne (Named $pillUi "my address"))
Press $pillUi "Stop keeping"; Check "a kept text can be let go" (Until { @((Settings).Kept) -join "|" -eq "my spare text" })
Put $pillUi "New reminder" "bins every monday at 18:00"; Start-Sleep -Milliseconds 300; Key $pill 0x0D
Check "a repeating reminder is saved" (Until { @((Settings).Reminders | Where-Object { $_.Every -eq "Week" -and $_.Text -eq "Bins" }).Count -eq 1 })
Put $pillUi "New reminder" "buy milk"; Start-Sleep -Milliseconds 300; Key $pill 0x0D; Start-Sleep -Milliseconds 500; Press $pillUi "1 hour"; Check "asks when if there is no time" (Until { (Settings).Reminders.Count -eq 3 })
Start-Sleep -Milliseconds 500; if ($Out) { Pic "Driftdock" "$Out\t-notes.png" }
Press $pillUi "Quick controls"; Start-Sleep 1
function Help($name) { (Named $pillUi $name).Current.HelpText }   # a test copy only pretends to switch them
Press $pillUi "Bluetooth"; Start-Sleep -Milliseconds 500; Check "Bluetooth with a headset connected needs two presses" ((Help "Bluetooth") -eq "Headphones"); Press $pillUi "Bluetooth"; Check "Bluetooth goes off" (Until { (Help "Bluetooth") -eq "Off" }); Press $pillUi "Bluetooth"; Check "and on again" (Until { (Help "Bluetooth") -eq "Headphones" })
Press $pillUi "Wi-Fi"; Check "Wi-Fi goes off" (Until { (Help "Wi-Fi") -eq "Off" })
Check "the screen has a brightness slider" (Until { $null -ne (Named $pillUi "Brightness of the screen") }); (Range "Brightness of the screen").SetValue(40); Start-Sleep -Milliseconds 500; Press $pillUi "Weather"; Start-Sleep -Milliseconds 500; Press $pillUi "Quick controls"; Start-Sleep 1; Check "brightness is kept" ((Range "Brightness of the screen").Current.Value -eq 40)
Check "no weather on the dock before a place is typed" ($null -eq (Named $dockUi "Weather")); Press $pillUi "Weather"; Start-Sleep -Milliseconds 500; if ($Out) { Pic "Driftdock" "$Out\t-weather-ask.png" }
Put $pillUi "ZIP code" "00000"; Press $pillUi "Show weather"; Start-Sleep -Milliseconds 500; Check "a wrong ZIP code is not saved" ($null -eq (Settings).Weather)
Put $pillUi "ZIP code" "10001"; Press $pillUi "Show weather"; Check "a ZIP code gives the weather" (Until { (Settings).Weather.Name -eq "New York, New York" -and $null -ne (Named $pillUi "Partly cloudy") }); Check "and it is on the dock" (Until { $null -ne (Named $dockUi "Weather") }); Start-Sleep -Milliseconds 600
if ($Out) { Pic "Driftdock" "$Out\t-weather.png"; Pic "Driftdock dock" "$Out\t-dock-weather.png" }
Press $pillUi "Quick controls"; Start-Sleep 1
Press $pillUi "Video mode"; Check "video mode is remembered" (Until { (Settings).VideoMode -eq $true })
if ($Out) { Pic "Driftdock" "$Out\t-quick.png" }; Check "video mode hides where you live" (Until { $null -eq (Named $dockUi "Weather") })
Press $pillUi "Video mode"; Key $pill 0x1B; Check "Esc closes it" (Until { [W]::Height($pill) -lt 70 }); Start-Sleep 1
Check "closed pill shows no leftovers of the panel" ($null -eq (Named $pillUi "Quick controls"))

# Start
Press $dockUi "Start"; Check "Start opens" (Until { [W]::Find($p.Id, "Driftdock Start") -ne 0 }); Start-Sleep 1; $st = [W]::Find($p.Id, "Driftdock Start"); $stUi = [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$st)
Check "Start has pinned apps" (Until { $null -ne (Named $stUi "Notepad") }); if ($Out) { Pic "Driftdock Start" "$Out\t-start.png" }
Press $stUi "All apps"; Check "all apps are listed" (Until { $null -ne (Named $stUi "Back") -and $null -ne (Named $stUi "Character Map") }); Press $stUi "Back"; Start-Sleep -Milliseconds 400
foreach ($c in "holiday budget".ToCharArray()) { [void][W]::PostMessage([IntPtr]$st, 0x102, [int]$c, 1) }   # real letters, one by one
Check "Start finds files" (Until { $null -ne (Named $stUi "Holiday budget 2026.txt") }); Key $st 0x1B; Start-Sleep -Milliseconds 400; Key $st 0x1B; Check "Esc closes Start" (Until { -not [W]::IsWindowVisible($st) })
Press $dockUi "Start"; Check "Start opens again" (Until { [W]::IsWindowVisible($st) }); Start-Sleep -Milliseconds 500; [void][W]::PostMessage([IntPtr]$st, 6, 1, 0); Start-Sleep -Milliseconds 300; [void][W]::PostMessage([IntPtr]$st, 6, 0, 0)   # an invisible desktop has no window in front, so the message Windows sends is sent here
Check "Start closes when it loses the keyboard" (Until { -not [W]::IsWindowVisible($st) })

# manners
[void][W]::ShowWindow($win, 3); [void][W]::SetForegroundWindow($win); Start-Sleep 2
$sw = [W]::GetSystemMetrics(0); $sh = [W]::GetSystemMetrics(1)
[void][W]::ShowWindow($win, 1); [void][W]::SetWindowPos($win, 0, 0, 0, $sw, 1000, 0); Check "pill tucks away over a wide window" (Until { [W]::Height($pill) -lt 14 })
[void][W]::SetWindowPos($win, 0, -10, -10, $sw + 20, $sh + 20, 0x400); Check "both bars leave for full screen" (Until { -not [W]::IsWindowVisible($pill) -and -not [W]::IsWindowVisible($dock) })
[void][W]::SetWindowPos($win, 0, 200, 200, 700, 500, 0); Check "and come back after" (Until { [W]::IsWindowVisible($pill) -and [W]::IsWindowVisible($dock) })

# settings
Start-Process $exe -Wait; Start-Sleep 1; Press $pillUi "Settings"; Check "settings open" (Until { [W]::Find($p.Id, "Driftdock settings") -ne 0 }); Start-Sleep 1
$set = [W]::Find($p.Id, "Driftdock settings"); $setUi = [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$set); if ($Out) { Pic "Driftdock settings" "$Out\t-settings.png" }
($setUi.FindAll("Descendants", (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, "Show the dock"))) | Where-Object { $_.Current.ControlType -eq [Windows.Automation.ControlType]::CheckBox }).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep 1
Press $setUi "Quit Driftdock"; Check "quits" ($p.WaitForExit(6000))
Check "nothing in the error log" (-not (Test-Path "$data\errors.log")); if (Test-Path "$data\errors.log") { Say ([IO.File]::ReadAllText("$data\errors.log")) }
} catch { $script:bad++; Say "STOPPED: $($_.Exception.Message) $($_.InvocationInfo.PositionMessage)" }
if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force }
if ($data) { if (Test-Path "$data\errors.log") { Say ([IO.File]::ReadAllText("$data\errors.log")) }; Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue }
exit $script:bad
