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
Check "nothing in the error log" (-not (Test-Path "$data\errors.log"))
} catch { $script:bad++; Say "FAILED  $_ $($_.InvocationInfo.PositionMessage)" }
finally { foreach ($k in 1, 2, 3) { Mine DriftdockGuard | Stop-Process -Force -ErrorAction SilentlyContinue; Mine Driftdock | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 300 }
if ($data) { if (Test-Path "$data\errors.log") { Say ([IO.File]::ReadAllText("$data\errors.log")) }; Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue } }
exit $script:bad
