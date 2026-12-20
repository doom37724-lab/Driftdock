# Builds dist\Driftdock-Setup-<version>.exe with .NET included: checks packages for known security problems, runs the tests,
# publishes the app, its file window and its guard, packs them and writes the SHA-256 next to it. Put both files on the GitHub release.
param([switch]$SkipTests)
$ErrorActionPreference = "Stop"; $repo = Split-Path $PSScriptRoot -Parent; Set-Location $repo
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "C:\Program Files (x86)\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 wasn't found." }
$version = ([xml](Get-Content src\Directory.Build.props -Raw)).Project.PropertyGroup[0].Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "No plain version number in src\Directory.Build.props." }
if (-not (Select-String -Path CHANGELOG.md -SimpleMatch "## $version" -Quiet)) { throw "CHANGELOG.md says nothing about $version yet." }
dotnet restore src\Driftdock -v q; if ($LASTEXITCODE) { throw "Restore failed." }
$bad = (dotnet list src\Driftdock package --vulnerable --include-transitive) -join "`n"
if ($LASTEXITCODE) { throw "The package security check failed (it needs internet)." }
if ($bad -match "has the following vulnerable") { throw $bad }
if (-not $SkipTests) { dotnet test tests\Driftdock.Tests --nologo -v q; if ($LASTEXITCODE) { throw "Tests failed: no installer built." } }
if (Test-Path publish) { Remove-Item publish -Recurse -Force }
foreach ($p in "DriftdockGuard", "DriftdockFiles", "Driftdock") { dotnet publish src\$p -c Release -r win-x64 --self-contained true -p:SelfContained=true -o publish\Driftdock --nologo -v q; if ($LASTEXITCODE) { throw "Publish failed: $p" } }
& $iscc /Q "/DAppVersion=$version" installer\Driftdock.iss; if ($LASTEXITCODE) { throw "Inno Setup failed." }
$setup = Get-Item "dist\Driftdock-Setup-$version.exe"; $hash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$($setup.FullName).sha256.txt", "$hash  $($setup.Name)`n")
"{0}: {1:N1} MB" -f $setup.Name, ($setup.Length / 1MB)
