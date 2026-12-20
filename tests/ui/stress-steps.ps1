param([string]$Log, [string]$Out, [int]$Minutes = 5)
# The rough treatment: very fast clicking, thousands of files, a folder that never stops changing, and a longer run while watching for leaks.
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent; $script:bad = 0
function Say($t) { [IO.File]::AppendAllText($Log, "$t`r`n") }
function Check($what, $ok) { if (-not $ok) { $script:bad++ }; Say ("{0}  {1}" -f $(if ($ok) { "ok    " } else { "FAILED" }), $what) }
try {
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @'
using System; using System.Runtime.InteropServices; using System.Text; using System.Diagnostics; using System.Threading;
public static class S {
  public delegate bool P(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumWindows(P p, IntPtr l); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid); [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r); [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr p, int k);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  public static long Find(int pid, string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { int p; GetWindowThreadProcessId(h, out p); var s = new StringBuilder(200); GetWindowText(h, s, 200); if (p == pid && s.ToString() == title) { f = h; return false; } return true; }, IntPtr.Zero); return (long)f; }
  /// The longest the window didn't answer, in ms
  public static long Slowest; public static System.Collections.Generic.List<long> All = new System.Collections.Generic.List<long>(); public static string Worst { get { All.Sort(); All.Reverse(); return string.Join(" ", All.GetRange(0, Math.Min(5, All.Count))); } } static volatile bool on; static Thread t;
  public static void Watch(IntPtr h) { Slowest = 0; All.Clear(); on = true; t = new Thread(() => { while (on) { var s = Stopwatch.StartNew(); IntPtr r; SendMessageTimeout(h, 0, IntPtr.Zero, IntPtr.Zero, 0, 30000, out r); Slowest = Math.Max(Slowest, s.ElapsedMilliseconds); All.Add(s.ElapsedMilliseconds); Thread.Sleep(10); } }); t.Start(); }
  public static long Stop() { on = false; t.Join(); return Slowest; }
  public static int[] Use(int pid) { using (var p = Process.GetProcessById(pid)) return new[] { p.HandleCount, GetGuiResources(p.Handle, 0), GetGuiResources(p.Handle, 1), (int)(p.PrivateMemorySize64 >> 20), p.Threads.Count }; }
}
'@
function Show($u) { "handles $($u[0]), drawing $($u[1]), windows $($u[2]), $($u[3]) MB, threads $($u[4])" }
$base = Join-Path ([IO.Path]::GetTempPath()) ("driftdock-files-" + [guid]::NewGuid().ToString("N")); $dir = "$base\home"; foreach ($f in "Downloads", "Desktop", "Documents", "Videos", "Many") { New-Item -ItemType Directory "$dir\$f" -Force | Out-Null }; New-Item -ItemType Directory "$base\data" | Out-Null
$env:DRIFTDOCK_DATA = "$base\data"; $env:DRIFTDOCK_HOME = $dir; $env:DRIFTDOCK_ROOTS = "$dir\"; $env:DRIFTDOCK_QUIET = "1"; $r = New-Object Random 7

# ---- Start, opened and closed as fast as it goes
$env:DRIFTDOCK_ONLYSTART = "1"; $exe = "$repo\publish\Driftdock\Driftdock.exe"; $p = Start-Process $exe -PassThru; Start-Sleep 9; $open = [Threading.EventWaitHandle]::OpenExisting("Local\Driftdock.Test.Open"); $h = [IntPtr][S]::Find($p.Id, "Driftdock Start"); Check "Start is ready before it is needed" ($h -ne 0)
for ($i = 0; $i -lt 20; $i++) { [void]$open.Set(); Start-Sleep -Milliseconds 250 }; Start-Sleep 10; $u0 = [S]::Use($p.Id); [S]::Watch($h)
for ($i = 0; $i -lt 400; $i++) { [void]$open.Set(); Start-Sleep -Milliseconds $r.Next(15, 260) }; $slow = [S]::Stop(); Start-Sleep 1
Check "400 fast openings and closings, longest pauses $([S]::Worst) ms" ($slow -lt 400)
$first = [S]::IsWindowVisible($h); [void]$open.Set(); Start-Sleep -Milliseconds 700; $second = [S]::IsWindowVisible($h); [void]$open.Set(); Start-Sleep -Milliseconds 700; $third = [S]::IsWindowVisible($h); Check "and it still opens and closes as it should" ($first -ne $second -and $first -eq $third)
if ($first) { [void]$open.Set() }; Start-Sleep 11; $b = [S]::Use($p.Id); Check "nothing leaks: $(Show $u0), then $(Show $b)" ($b[0] -lt $u0[0] + 60 -and $b[1] -lt $u0[1] + 30 -and $b[2] -lt $u0[2] + 10 -and $b[3] -lt $u0[3] + 40)
Stop-Process -Id $p.Id -Force; $p.WaitForExit(); $env:DRIFTDOCK_ONLYSTART = ""

# ---- every page, again and again, and a longer run. Handles go up and come down again when .NET tidies up: measured over 800 steps they swing by 750 and don't grow.
$p = Start-Process $exe -PassThru; Start-Sleep 9; $h = [IntPtr][S]::Find($p.Id, "Driftdock"); for ($i = 0; $i -lt 16; $i++) { [void]$open.Set(); Start-Sleep -Milliseconds 400 }; Start-Sleep 10; $u0 = [S]::Use($p.Id); [S]::Watch($h)
for ($i = 0; $i -lt 240; $i++) { [void]$open.Set(); Start-Sleep -Milliseconds $r.Next(30, 300) }; $slow = [S]::Stop(); Start-Sleep 11; $b = [S]::Use($p.Id)
Check "30 times through every page and Settings, longest pause $slow ms" ($slow -lt 800); Check "nothing leaks: $(Show $u0), then $(Show $b)" ($b[0] -lt $u0[0] + 900 -and $b[1] -lt $u0[1] + 40 -and $b[2] -lt $u0[2] + 15 -and $b[3] -lt $u0[3] + 50)
$cpu = (Get-Process -Id $p.Id).TotalProcessorTime.TotalSeconds; $t0 = Get-Date; while (((Get-Date) - $t0).TotalMinutes -lt $Minutes) { Start-Sleep 20; [IO.File]::WriteAllText("$dir\Documents\note $($r.Next(50)).txt", "x") }; $c = [S]::Use($p.Id); $cpu = ((Get-Process -Id $p.Id).TotalProcessorTime.TotalSeconds - $cpu) / ($Minutes * 60) * 100
Check ("{0} minutes at rest: {1:N2}% of one core; {2}" -f $Minutes, $cpu, (Show $c)) ($cpu -lt 2 -and $c[0] -lt $b[0] + 60 -and $c[3] -lt $b[3] + 40)
Stop-Process -Id $p.Id -Force; $p.WaitForExit(); Check "no errors in the dock" (-not (Test-Path "$base\data\errors.log"))

# ---- the file window with 10,000 files, in a folder that keeps changing
for ($i = 0; $i -lt 10000; $i++) { [IO.File]::Create("$dir\Many\file $i.txt").Dispose() }
$t0 = Get-Date; $p = Start-Process "$repo\publish\Driftdock\DriftdockFiles.exe" "`"$dir\Many`"" -PassThru; for ($i = 0; $i -lt 200 -and [S]::Find($p.Id, "Driftdock Files") -eq 0; $i++) { Start-Sleep -Milliseconds 30 }; $h = [IntPtr][S]::Find($p.Id, "Driftdock Files")
$ui = [Windows.Automation.AutomationElement]::FromHandle($h); $A = [Windows.Automation.AutomationElement]
function Named($n) { $ui.FindFirst("Descendants", (New-Object Windows.Automation.PropertyCondition($A::NameProperty, $n))) }
for ($i = 0; $i -lt 100 -and -not (Named "10000 things in here"); $i++) { Start-Sleep -Milliseconds 50 }; Check ("10,000 files are listed after {0:N1} s" -f ((Get-Date) - $t0).TotalSeconds) ($null -ne (Named "10000 things in here"))
function Key($vk) { [void][S]::PostMessage($h, 0x100, $vk, 1); [void][S]::PostMessage($h, 0x101, $vk, 0xC0000001L) }
function Press($n) { $b = Named $n; if ($b) { $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() } else { Check "'$n' exists" $false } }
[S]::Watch($h); foreach ($n in "Sort by name", "Sort by size", "Sort by changed", "Sort by name", "Sort by size") { Press $n; Start-Sleep -Milliseconds 500 }; $slow = [S]::Stop(); Check "sorting 10,000 files, longest pause $slow ms" ($slow -lt 1200)
[S]::Watch($h); for ($i = 0; $i -lt 300; $i++) { [IO.File]::Create("$dir\Many\new $i.txt").Dispose(); if ($i % 3 -eq 0) { [IO.File]::Delete("$dir\Many\file $i.txt") }; Start-Sleep -Milliseconds 20 }; $slow = [S]::Stop()
$ok = $false; for ($i = 0; $i -lt 60 -and -not $ok; $i++) { $ok = $null -ne (Named "10200 things in here"); Start-Sleep -Milliseconds 100 }; Check "a folder that never stops changing is shown right afterwards, longest pause $slow ms" ($ok -and $slow -lt 1200)
$u0 = [S]::Use($p.Id); [S]::Watch($h); $sw = [Diagnostics.Stopwatch]::StartNew(); $places = "Documents", "Downloads", "Videos", "Desktop"; for ($i = 0; $i -lt 200; $i++) { Press $places[$r.Next(4)]; Start-Sleep -Milliseconds $r.Next(5, 80) }; $slow = [S]::Stop(); Start-Sleep 2; $b = [S]::Use($p.Id); Check "200 quick changes of folder in $([int]$sw.Elapsed.TotalSeconds) s, longest pause $slow ms: $(Show $u0), then $(Show $b)" ($slow -lt 1000 -and $b[0] -lt $u0[0] + 120 -and $b[2] -lt $u0[2] + 10)
Press "Documents"; Start-Sleep 1; for ($i = 0; $i -lt 40; $i++) { Press "New tab (Ctrl+T)"; Start-Sleep -Milliseconds 60 }; for ($i = 0; $i -lt 40; $i++) { Press "Close this tab (Ctrl+W)"; Start-Sleep -Milliseconds 60 }; Start-Sleep 1; $c = [S]::Use($p.Id); Check "40 tabs opened and closed: $(Show $c)" ($c[0] -lt $b[0] + 120)
[void]$p.CloseMainWindow(); [void][S]::PostMessage($h, 0x10, 0, 0); Check "it closes" ($p.WaitForExit(8000)); Check "no errors in the file window" (-not (Test-Path "$base\data\errors.log"))
} catch { $script:bad++; Say "STOPPED: $($_.Exception.Message) $($_.InvocationInfo.PositionMessage)" }
if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force }
if ($base) { if (Test-Path "$base\data\errors.log") { Say ([IO.File]::ReadAllText("$base\data\errors.log")).Substring(0, 3000) }; Remove-Item $base -Recurse -Force -ErrorAction SilentlyContinue }
exit $script:bad
