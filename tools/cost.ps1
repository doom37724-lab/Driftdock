# Measures CPU and memory of running programs by id. Counts processor cycles: Windows' usual CPU time misses work that comes in
# very short bursts (the music waves showed as 0%), or counts it far too high.
param([int[]]$Id, [int]$Seconds = 10)
Add-Type 'using System; using System.Runtime.InteropServices; public static class Cycles { [DllImport("kernel32.dll")] static extern bool QueryProcessCycleTime(IntPtr h, out ulong c); public static double Of(IntPtr h) { ulong c; return QueryProcessCycleTime(h, out c) ? c : 0; } }'
$all = Get-Process -Id $Id; $hz = (Get-CimInstance Win32_Processor | Select-Object -First 1).MaxClockSpeed * 1e6
function Sum-Cycles { ($all | ForEach-Object { [Cycles]::Of($_.Handle) } | Measure-Object -Sum).Sum }
$a = Sum-Cycles; $t = [Diagnostics.Stopwatch]::StartNew(); Start-Sleep $Seconds; $one = 100 * ((Sum-Cycles) - $a) / $t.Elapsed.TotalSeconds / $hz
"CPU {0:N2}% of one core = {1:N3}% of the whole PC" -f $one, ($one / [Environment]::ProcessorCount)
$all = Get-Process -Id $Id; "Memory {0:N0} MB private, {1:N0} MB in use" -f (($all | Measure-Object PrivateMemorySize64 -Sum).Sum / 1MB), (($all | Measure-Object WorkingSet64 -Sum).Sum / 1MB)
