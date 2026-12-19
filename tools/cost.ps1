# Measures CPU and memory of running programs by id, plus Windows' own drawing process (dwm) for comparison.
param([int[]]$Id, [int]$Seconds = 10)
function Cpu($i) { (Get-Process -Id $i -ErrorAction SilentlyContinue | ForEach-Object { $_.TotalProcessorTime.TotalMilliseconds } | Measure-Object -Sum).Sum }
$a = Cpu $Id; Start-Sleep $Seconds; $b = Cpu $Id
$one = ($b - $a) / ($Seconds * 10)
"CPU {0:N2}% of one core = {1:N3}% of the whole PC" -f $one, ($one / [Environment]::ProcessorCount)
"Memory {0:N0} MB private, {1:N0} MB in use" -f ((Get-Process -Id $Id | Measure-Object PrivateMemorySize64 -Sum).Sum / 1MB), ((Get-Process -Id $Id | Measure-Object WorkingSet64 -Sum).Sum / 1MB)
