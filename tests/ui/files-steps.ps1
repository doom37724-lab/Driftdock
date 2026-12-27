param([string]$Log, [string]$Out)
# Uses the file window on made-up files: own home folder, own clipboard, own search list. Never the real ones.
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent; $script:bad = 0
function Say($t) { [IO.File]::AppendAllText($Log, "$t`r`n") }
function Check($what, $ok) { if (-not $ok) { $script:bad++ }; Say ("{0}  {1}" -f $(if ($ok) { "ok    " } else { "FAILED" }), $what) }
try {
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Drawing; using System.Runtime.InteropServices; using System.Text;
public static class W {
  public delegate bool P(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(P p, IntPtr l); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid); [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l); [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); public struct R { public int L, T, Rt, B; }
  public static long Find(int pid, string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { int p; GetWindowThreadProcessId(h, out p); var s = new StringBuilder(200); GetWindowText(h, s, 200); if (p == pid && s.ToString() == title) { f = h; return false; } return true; }, IntPtr.Zero); return (long)f; }
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); public static long[] All(int pid) { var l = new System.Collections.Generic.List<long>(); EnumWindows((h, x) => { int p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) l.Add((long)h); return true; }, IntPtr.Zero); return l.ToArray(); }
  public static void Shot(IntPtr h, string f) { R r; GetWindowRect(h, out r); using (var b = new Bitmap(r.Rt - r.L, r.B - r.T)) { using (var g = Graphics.FromImage(b)) { g.Clear(Color.FromArgb(20, 60, 74)); var dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); } b.Save(f); } }
}
'@
[void][W]::SetProcessDPIAware()
$base = Join-Path ([IO.Path]::GetTempPath()) ("driftdock-files-" + [guid]::NewGuid().ToString("N")); New-Item -ItemType Directory "$base\data" | Out-Null; $dir = "$base\home"
& py -3.14 "$repo\tools\demo-files.py" $dir; Check "made-up files are there" (Test-Path "$dir\Videos\Clips")
$env:DRIFTDOCK_DATA = "$base\data"; $env:DRIFTDOCK_HOME = $dir; $env:DRIFTDOCK_ROOTS = $dir
$key = -join ([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::Unicode.GetBytes($dir.ToUpperInvariant())) | ForEach-Object { $_.ToString("X2") }); $key = $key.Substring(0, 10)
$scan = Start-Process "$repo\publish\Driftdock\Driftdock.exe" "--scan `"$dir`" `"$base\data\search\$key-$([DateTime]::UtcNow.Ticks).list`"" -PassThru -Wait; Check "search list is made" ($scan.ExitCode -eq 0)
$t0 = Get-Date; $p = Start-Process "$repo\publish\Driftdock\DriftdockFiles.exe" "`"$dir\Videos`"" -PassThru
for ($i = 0; $i -lt 100 -and [W]::Find($p.Id, "Driftdock Files") -eq 0; $i++) { Start-Sleep -Milliseconds 50 }; Say ("        window after {0:N1} s" -f ((Get-Date) - $t0).TotalSeconds)
$h = [W]::Find($p.Id, "Driftdock Files"); Check "window opens" ($h -ne 0); Start-Sleep 2; [void][W]::SetForegroundWindow($h); $ui = [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$h)
$A = [Windows.Automation.AutomationElement]; $Ct = [Windows.Automation.ControlType]
function Named($name, $type, $root = $ui) { $c = New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name); if ($type) { $c = New-Object Windows.Automation.AndCondition($c, (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, $type))) }; $root.FindFirst("Descendants", $c) }
function Panes { @($ui.FindAll("Descendants", (New-Object Windows.Automation.PropertyCondition($A::NameProperty, "Files"))) | Where-Object { $_.Current.ControlType -eq $Ct::List -and $_.Current.BoundingRectangle.Width -gt 0 }) }
function Names($pane) { @($pane.FindAll("Children", [Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }) -join "|" }
function Left { $x = @(Panes); if ($x.Count) { Names $x[0] } }
function Press($name) { $b = Named $name $Ct::Button; if (-not $b) { Check "button '$name' exists" $false; return }; $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Pick($name, [switch]$Add) { $i = Named $name $Ct::ListItem; if (-not $i) { Check "line '$name' exists" $false; return }; $s = $i.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern); if ($Add) { (Named "Search all drives" $Ct::Edit).SetFocus(); $s.AddToSelection() } else { $s.Select(); $i.SetFocus() }; Start-Sleep -Milliseconds 200 }
function Key($vk) { [void][W]::PostMessage($h, 0x100, $vk, 1); [void][W]::PostMessage($h, 0x101, $vk, 0xC0000001L); Start-Sleep -Milliseconds 250 }
function Put($name, $text) { $b = Named $name $Ct::Edit; $b.SetFocus(); $b.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($text) }
function Until([scriptblock]$t, $s = 8) { for ($i = 0; $i -lt $s * 10; $i++) { if (& $t) { return $true }; Start-Sleep -Milliseconds 100 }; $false }
function Shot($n) { if ($Out) { [W]::Shot($h, "$Out\f-$n.png") } }

Check "two folders are shown" (@(Panes).Count -eq 2)
Check "biggest first ($(Left))" (Until { (Left) -eq "Recordings|Clips|Edits|Final round.mkv|Intro.mkv" })
Pick "Final round.mkv"; Start-Sleep 1; Shot "window"
Pick "Clips"; Key 0x0D; Check "Enter opens a folder" (Until { (Left) -like "Best of week 1.mkv*" }); Press "Back (Alt+Left)"; Check "Back works" (Until { (Left) -like "Recordings*" })
Press "Documents"; Check "the side list works" (Until { (Left) -like "*Shopping list.txt*" })

# rename, delete, undo
Pick "Shopping list.txt"; Key 0x71; Check "F2 asks for a name" (Until { $null -ne (Named "New name" $Ct::Edit) }); Put "New name" "bad:name"; Press "Rename"; Check "a bad name is refused" ((Test-Path "$dir\Documents\Shopping list.txt") -and $null -ne (Named "New name" $Ct::Edit))
Put "New name" "Groceries.txt"; Press "Rename"; Check "renamed" (Until { (Test-Path "$dir\Documents\Groceries.txt") -and (Left) -like "*Groceries.txt*" })
Press "Undo the last move, rename or delete (Ctrl+Z)"; Check "rename undone" (Until { (Test-Path "$dir\Documents\Shopping list.txt") -and -not (Test-Path "$dir\Documents\Groceries.txt") }); Start-Sleep -Milliseconds 600
Pick "Shopping list.txt"; Pick "Video ideas.md" -Add; Key 0x2E; Check "two files go to the Recycle Bin" (Until { -not (Test-Path "$dir\Documents\Shopping list.txt") -and -not (Test-Path "$dir\Documents\Video ideas.md") }); Say "        now: $(Left) / $(Get-ChildItem "$dir\Documents" -Name) / windows: $(Get-Process DriftdockFiles | ForEach-Object { $_.MainWindowTitle })"; Shot "delete"; Start-Sleep -Milliseconds 600
Press "Undo the last move, rename or delete (Ctrl+Z)"; Check "both come back" (Until { (Test-Path "$dir\Documents\Shopping list.txt") -and (Test-Path "$dir\Documents\Video ideas.md") }); Start-Sleep -Milliseconds 600

Pick "Shopping list.txt"; Key 0x71; [void](Until { $null -ne (Named "New name" $Ct::Edit) }); Put "New name" "Groceries.txt"; Press "Rename"; [void](Until { (Left) -like "*Groceries.txt*" }); Start-Sleep -Milliseconds 600
Pick "Groceries.txt"; Key 0x2E; [void](Until { -not (Test-Path "$dir\Documents\Groceries.txt") }); Start-Sleep -Milliseconds 600
foreach ($i in 1, 2) { Press "Undo the last move, rename or delete (Ctrl+Z)"; Start-Sleep -Milliseconds 1200 }; Check "two jobs are taken back one after the other" (Until { (Test-Path "$dir\Documents\Shopping list.txt") -and -not (Test-Path "$dir\Documents\Groceries.txt") }); Start-Sleep -Milliseconds 600

# previews
foreach ($f in "Shopping list.txt", "Poster.pdf", "Poster.png") { Pick $f; Key 0x20; Check "big preview of $f" (Until { $null -ne (Named "Close the preview" $Ct::Button) }); Start-Sleep 2; Shot ("look-" + $f.Split(".")[-1]); Key 0x1B; Check "Esc closes it" (Until { $null -eq (Named "Close the preview" $Ct::Button) }) }
Press "Music"; Start-Sleep 1; Pick "Evening tide.wav"; Key 0x20; Start-Sleep 2; Check "a song shows its time" ($null -ne (Named "Place in the file" $Ct::Slider)); Shot "look-wav"; Key 0x20; Check "Space closes it" (Until { $null -eq (Named "Close the preview" $Ct::Button) })

# search
Put "Search all drives" "best week"; Check "search finds it" (Until { (Left) -like "*Best of week*" }); Start-Sleep -Milliseconds 500; Shot "search"
Put "Search all drives" ""; Check "clearing goes back to the folder" (Until { (Left) -eq "Evening tide.wav" })
[IO.File]::WriteAllText("$dir\Music\Fresh tune.txt", "x"); Check "a new file shows by itself" (Until { (Left) -like "*Fresh tune.txt*" })

# archives, with the program this PC has for them
if ((Test-Path "$env:ProgramFiles\WinRAR\WinRAR.exe") -or (Test-Path "$env:ProgramFiles\7-Zip\7zG.exe")) {
  function MenuItem($name) { foreach ($w in [W]::All($p.Id)) { if ($w -ne $h) { $m = Named $name $Ct::MenuItem ([Windows.Automation.AutomationElement]::FromHandle([IntPtr]$w)); if ($m) { return $m } } } }
  [IO.File]::WriteAllText("$base\inside.txt", "hello"); Compress-Archive "$base\inside.txt" "$dir\Music\Mods.zip"; Check "the archive shows" (Until { (Left) -like "*Mods.zip*" })
  Pick "Fresh tune.txt"; Key 0x5D; Check "a text file has a menu without Extract" ((Until { MenuItem "Copy path" }) -and -not (MenuItem "Extract here")); Key 0x1B; Start-Sleep -Milliseconds 400
  Pick "Mods.zip"; Key 0x5D; $x = 'Extract to "Mods\"'; Check "an archive can be unpacked" (Until { (MenuItem $x) -and (MenuItem "Extract here") }); $i = MenuItem $x
  if ($i) { $i.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Check "it lands in its own folder" (Until { (Test-Path "$dir\Music\Mods\inside.txt") -and (Left) -like "*Mods|*" }); Shot "unpacked" }
}

# big icons, and back to lines
Press "Videos"; Check "back in the videos" (Until { (Left) -like "Recordings*" }); $v = "Lines or big icons (Ctrl and the mouse wheel)"
Press $v; Start-Sleep 2; Check "big icons show the same files ($(Left))" ((Left) -like "Recordings*Intro.mkv*"); Shot "icons"; Press $v; Start-Sleep 2; Check "bigger icons too" ((Left) -like "Recordings*Intro.mkv*"); Shot "icons-big"
Press $v; Start-Sleep 1; Check "and back to lines" ((Left) -like "Recordings*Intro.mkv*")

# tabs and one folder
Press "New tab (Ctrl+T)"; Check "a new tab has one folder" (Until { @(Panes).Count -eq 1 }); Shot "tabs"; Press "Close this tab (Ctrl+W)"; Start-Sleep 1
Press "Close"; Check "closes" ($p.WaitForExit(6000)); Check "remembers how it was" (Test-Path "$base\data\files.json")
Check "nothing in the error log" (-not (Test-Path "$base\data\errors.log"))
} catch { $script:bad++; Say "STOPPED: $($_.Exception.Message) $($_.InvocationInfo.PositionMessage)"; if ($h) { Shot "stopped" } }
if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force; Start-Sleep 1 }
if ($base) { if (Test-Path "$base\data\errors.log") { Say ([IO.File]::ReadAllText("$base\data\errors.log")) }; Remove-Item $base -Recurse -Force -ErrorAction SilentlyContinue }
exit $script:bad
