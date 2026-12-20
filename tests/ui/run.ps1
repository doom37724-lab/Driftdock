# Clicks through the real app on its own invisible desktop. Pictures (without the glass) land in -Out when given.
# -Only files runs just the file window's part.
param([string]$Out = "", [string]$Only = "")
$log = Join-Path ([IO.Path]::GetTempPath()) "driftdock-ui-test.txt"; Remove-Item $log -ErrorAction SilentlyContinue
Add-Type -Path "$PSScriptRoot\OwnDesktop.cs"
$bad = 0
foreach ($part in @("steps", "files-steps") | Where-Object { -not $Only -or $_ -like "$Only*" }) {
  $code = [OwnDesktop]::Run("powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\$part.ps1`" -Log `"$log`" -Out `"$Out`"", 240)
  if ($code -ne 0) { $bad++; [IO.File]::AppendAllText($log, "$part FAILED ($code)`r`n") }
}
Get-Content $log -ErrorAction SilentlyContinue; if ($bad) { "UI test FAILED" } else { "UI test passed" }; exit $bad
