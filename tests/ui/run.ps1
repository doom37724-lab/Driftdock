# Clicks through the real app on its own invisible desktop. Pictures (without the glass) land in -Out when given.
param([string]$Out = "")
$log = Join-Path ([IO.Path]::GetTempPath()) "driftdock-ui-test.txt"; Remove-Item $log -ErrorAction SilentlyContinue
Add-Type -Path "$PSScriptRoot\OwnDesktop.cs"
$code = [OwnDesktop]::Run("powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\steps.ps1`" -Log `"$log`" -Out `"$Out`"", 150)
Get-Content $log -ErrorAction SilentlyContinue; if ($code -ne 0) { "UI test FAILED ($code)" } else { "UI test passed" }; exit $code
