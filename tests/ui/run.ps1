# Clicks through the real app on its own invisible desktop. Pictures (without the glass) land in -Out when given.
# -Only files runs just the file window's part.
param([string]$Out = "", [string]$Only = "")
$log = Join-Path ([IO.Path]::GetTempPath()) "driftdock-ui-test.txt"; Remove-Item $log -ErrorAction SilentlyContinue
Add-Type -Path "$PSScriptRoot\OwnDesktop.cs"
# Once a mistake here filled 180 GB with zeros. Now a watcher ends the test as soon as it uses more than 2 GB of the disk, and leftovers always go.
$temp = [IO.Path]::GetTempPath(); $disk = New-Object IO.DriveInfo ([IO.Path]::GetPathRoot($temp)); $free = $disk.AvailableFreeSpace; $bad = 0
$guard = New-Object Threading.Timer ([OwnDesktop]::DiskGuard($disk.Name, $free - 2GB)), $null, 500, 500
try {
  foreach ($part in @("steps", "files-steps") | Where-Object { -not $Only -or $_ -like "$Only*" }) {
    $code = [OwnDesktop]::Run("powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\$part.ps1`" -Log `"$log`" -Out `"$Out`"", 240)
    if ([OwnDesktop]::DiskTrouble) { $bad++; [IO.File]::AppendAllText($log, "$part STOPPED: it was filling the disk`r`n"); break }
    if ($code -ne 0) { $bad++; [IO.File]::AppendAllText($log, "$part FAILED ($code)`r`n") }
  }
} finally { $guard.Dispose(); Start-Sleep 1; Get-ChildItem $temp -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^driftdock-(ui|files)-[0-9a-f]{32}$' } | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue }
Get-Content $log -ErrorAction SilentlyContinue; if ($bad) { "UI test FAILED" } else { "UI test passed" }; exit $bad
