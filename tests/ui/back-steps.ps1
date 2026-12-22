# Ends the real program in different ways and looks whether the guard opens it again, or leaves it closed.
param([string]$Log, [string]$Out)
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent; $script:bad = 0; $exe = "$repo\publish\Driftdock\Driftdock.exe"
function Say($t) { [IO.File]::AppendAllText($Log, "$t`r`n") }
function Check($what, $ok) { if (-not $ok) { $script:bad++ }; Say ("{0}  {1}" -f $(if ($ok) { "ok    " } else { "FAILED" }), $what) }
function Mine($name) { @(Get-Process $name -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$repo\publish\*" }) }
function Line($p) { (Get-CimInstance Win32_Process -Filter "ProcessId=$($p.Id)").CommandLine }
# the one that is not the old one and has a guard of its own
function Await($old) { for ($i = 0; $i -lt 100; $i++) { $p = Mine Driftdock | Where-Object { $_.Id -ne $old -and (Line $_) -notlike "*--scan*" } | Select-Object -First 1; if ($p -and (Mine DriftdockGuard | Where-Object { (Line $_) -match "exe`"?\s+$($p.Id)\b" })) { Start-Sleep -Milliseconds 700; return $p }; Start-Sleep -Milliseconds 150 }; return $null }
function Gone { for ($i = 0; $i -lt 60; $i++) { if (-not (Mine Driftdock) -and -not (Mine DriftdockGuard)) { Start-Sleep 2; return -not (Mine Driftdock) }; Start-Sleep -Milliseconds 200 }; return $false }
function Last { $f = "$data\closed.log"; if (Test-Path $f) { @(Get-Content $f)[-1] } else { "" } }
function Note($old) { for ($i = 0; $i -lt 30 -and (Last) -eq $old; $i++) { Start-Sleep -Milliseconds 100 }; Last }
try {
Add-Type 'using System; using System.Runtime.InteropServices; public static class K { [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, int p); [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, uint c); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h); public static string Finish(int p, uint c) { var h = OpenProcess(1, false, p); var ok = TerminateProcess(h, c); CloseHandle(h); return ok ? "ended" : "still there"; } }'
Add-Type 'using System; using System.Runtime.InteropServices; public static class H { [DllImport("kernel32.dll")] static extern IntPtr OpenThread(uint a, bool i, int t); [DllImport("kernel32.dll")] static extern int SuspendThread(IntPtr h); [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr a, IntPtr b, string c, string t); [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int p); public static string StopMain(int pid) { IntPtr w = IntPtr.Zero; while ((w = FindWindowEx(IntPtr.Zero, w, null, "Driftdock")) != IntPtr.Zero) { int p; int t = GetWindowThreadProcessId(w, out p); if (p == pid) { SuspendThread(OpenThread(2, false, t)); return "stopped"; } } return "not found"; } }'
$data = Join-Path ([IO.Path]::GetTempPath()) ("driftdock-back-" + [guid]::NewGuid().ToString("N")); New-Item -ItemType Directory $data | Out-Null
[IO.File]::WriteAllText("$data\settings.json", '{ "ClipboardOn": false, "HideTaskbar": false, "FileList": false, "OwnStart": false, "HotkeyMods": 7, "HotkeyKey": 134, "Pins": [] }')
$env:DRIFTDOCK_DATA = $data; $env:DRIFTDOCK_GUARD = "1"
Start-Process $exe; $p = Await 0; Check "it opens, with a guard" ($null -ne $p)
$n = Last; Stop-Process -Id $p.Id -Force; $q = Await $p.Id; Check "killed: it opens again" ($q -and (Line $q) -like "*--back 1*"); $n = Note $n; Say "        $n"; Check "the note says another program ended it" ($n -like "*another program ended it*0xFFFFFFFF*Opened again*")
$null = [K]::Finish([int]$q.Id, [uint32]0); $p = Await $q.Id; Check "ended without an error, but not by Quit: it opens again" ($p -and (Line $p) -like "*--back 2*"); $n = Note $n; Say "        $n"; Check "the note says nobody asked" ($n -like "*nobody asked*")
$null = [K]::Finish([int]$p.Id, [uint32]3221225477); $q = Await $p.Id; Check "crashed: it opens again" ($q -and (Line $q) -like "*--back 3*"); $n = Note $n; Say "        $n"; Check "the note says memory error" ($n -like "*a memory error*0xC0000005*")
Stop-Process -Id $q.Id -Force; Check "the fourth time in a row it stays closed" (Gone); $n = Note $n; Say "        $n"; Check "the note says it stays closed" ($n -like "*stays closed*")
Start-Process $exe; $p = Await 0; Check "opened by hand it runs again, counted from new" ($p -and (Line $p) -notlike "*--back*")
Start-Process $exe -ArgumentList "--back 1"; Start-Sleep 2; Check "a second one from the guard goes away by itself" (@(Mine Driftdock | Where-Object { (Line $_) -notlike "*--scan*" }).Count -eq 1)
$g = (Mine DriftdockGuard)[0].Id; Stop-Process -Id $g -Force; for ($i = 0; $i -lt 80 -and -not (Mine DriftdockGuard | Where-Object { $_.Id -ne $g }); $i++) { Start-Sleep -Milliseconds 200 }; Check "without its guard it gets a new one" ([bool](Mine DriftdockGuard)); Start-Sleep 1
Stop-Process -Id $p.Id -Force; $q = Await $p.Id; Check "and that guard opens it again too" ($null -ne $q); $n = Note $n
Start-Process $exe -ArgumentList "--quit"; Check "Quit: it stays closed and the guard ends" (Gone); $n = Note $n; Say "        $n"; Check "the note says it was asked" ($n -like "*closed: the installer, or*")
Start-Process $exe; for ($i = 0; $i -lt 100 -and -not (Mine DriftdockGuard); $i++) { Start-Sleep -Milliseconds 30 }; Start-Process $exe -ArgumentList "--quit"; Check "Quit right after opening: it stays closed" (Gone)
# hung main window thread, asked to quit, then End task: that is on purpose (the quit signal is taken by another thread, so only that one thread is stopped)
Start-Process $exe; $p = Await 0; $h = [H]::StopMain([int]$p.Id); Check "the hang test found the window" ($h -eq "stopped"); Start-Process $exe -ArgumentList "--quit"; Start-Sleep 2; Check "hung: it can't close by itself" ([bool](Get-Process -Id $p.Id -ErrorAction SilentlyContinue)); Stop-Process -Id $p.Id -Force; Check "hung, asked to quit, then ended: it stays closed" (Gone)
# dies again before it has a guard of its own: still counted, up to three times, and the last line tells the truth
$env:DRIFTDOCK_GUARD = "1"; Start-Process $exe; $p = Await 0; $n = Last; $seen = @{ $p.Id = 1 }; Stop-Process -Id $p.Id -Force; $w = [Diagnostics.Stopwatch]::StartNew()
while ($w.Elapsed.TotalSeconds -lt 22 -and (Last) -notlike "*stays closed*") { foreach ($d in Mine Driftdock) { if (-not $seen[$d.Id]) { $seen[$d.Id] = 1; $null = [K]::Finish([int]$d.Id, [uint32]3221225495) } }; Start-Sleep -Milliseconds 15 }
$n = Last; $g = Gone; Say "        $n (opened $($seen.Count - 1) times, all gone $g)"; Check "dying at once every time: three tries, then it stays closed and says so" ($seen.Count -eq 4 -and $n -like "*no memory left*stays closed*" -and $g)
Check "nothing in the error log" (-not (Test-Path "$data\errors.log"))
} catch { $script:bad++; Say "FAILED  $_ $($_.InvocationInfo.PositionMessage)" }
finally { foreach ($k in 1, 2, 3) { Mine DriftdockGuard | Stop-Process -Force -ErrorAction SilentlyContinue; Mine Driftdock | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 300 }
if ($data) { if (Test-Path "$data\errors.log") { Say ([IO.File]::ReadAllText("$data\errors.log")) }; Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue } }
exit $script:bad
