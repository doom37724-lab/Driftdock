# Clicks through the real app on its own invisible desktop. Pictures (without the glass) land in -Out when given.
# -Only files runs just the file window's part, -Only back just the part about opening again. -Only stress is the rough treatment; it takes a while and only runs when asked.
# "-Only files" may run at the same time as "-Only steps". "-Only back" must run alone: it closes every test copy, file windows too.
param([string]$Out = "", [string]$Only = "", [int]$Minutes = 5)
$log = Join-Path ([IO.Path]::GetTempPath()) "driftdock-ui-test$(if ($Only) { "-$Only" }).txt"; Remove-Item $log -ErrorAction SilentlyContinue
Add-Type -Path "$PSScriptRoot\OwnDesktop.cs"
# Once a mistake here filled 180 GB with zeros. Now a watcher ends the test as soon as it uses more than 2 GB of the disk, and leftovers always go.
$temp = [IO.Path]::GetTempPath(); $disk = New-Object IO.DriveInfo ([IO.Path]::GetPathRoot($temp)); $free = $disk.AvailableFreeSpace; $bad = 0
$guard = New-Object Threading.Timer ([OwnDesktop]::DiskGuard($disk.Name, $free - 2GB)), $null, 500, 500
try {
  foreach ($part in $(if ($Only -eq "stress") { "stress-steps" } else { "steps", "files-steps", "back-steps" | Where-Object { -not $Only -or $_ -like "$Only*" } })) {
    $code = [OwnDesktop]::Run("powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\$part.ps1`" -Log `"$log`" -Out `"$Out`"$(if ($part -like "stress*") { " -Minutes $Minutes" })", $(if ($part -like "stress*") { 900 + $Minutes * 60 } else { 240 }))
    if ([OwnDesktop]::DiskTrouble) { $bad++; [IO.File]::AppendAllText($log, "$part STOPPED: it was filling the disk`r`n"); break }
    if ($code -ne 0) { $bad++; [IO.File]::AppendAllText($log, "$part FAILED ($code)`r`n") }
  }
} finally { $guard.Dispose(); Start-Sleep 1; Get-ChildItem $temp -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match "^driftdock-($(switch ($Only) { 'files' { 'files' } 'stress' { 'files' } 'steps' { 'ui' } 'back' { 'back' } default { 'ui|files|back' } }))-[0-9a-f]{32}`$" } | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue }
Get-Content $log -ErrorAction SilentlyContinue; if ($bad) { "UI test FAILED" } else { "UI test passed" }; exit $bad
