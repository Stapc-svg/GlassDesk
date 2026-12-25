# Packs the package, installs it, looks if GlassDesk runs, and uninstalls it
$ErrorActionPreference = "Continue"; Set-Location $PSScriptRoot; $bad = 0; $exe = "$env:LOCALAPPDATA\Programs\GlassDesk\GlassDesk.exe"
Write-Host "NAME taken: $(choco search glassdesk --exact --limit-output)"
choco pack --limit-output; if ($LASTEXITCODE) { $bad++ }
choco install glassdesk -y --source "'.;https://community.chocolatey.org/api/v2/'" --no-progress; Write-Host "INSTALL exit $LASTEXITCODE"; if ($LASTEXITCODE) { $bad++ }
Start-Sleep 8; $p = @(Get-Process GlassDesk -ErrorAction SilentlyContinue); Write-Host "RUNNING $($p.Count), $((Get-Item $exe -ErrorAction SilentlyContinue).VersionInfo.FileVersion)"; if ($p.Count -ne 1) { $bad++ }
choco uninstall glassdesk -y; Write-Host "UNINSTALL exit $LASTEXITCODE"; if ($LASTEXITCODE) { $bad++ }
Start-Sleep 4; Write-Host "LEFT program: $(Test-Path $exe), running: $(@(Get-Process GlassDesk -ErrorAction SilentlyContinue).Count)"; if (Test-Path $exe) { $bad++ }
$f = Get-Item *.nupkg; Write-Host "NUPKG $($f.Name) $([Convert]::ToBase64String([IO.File]::ReadAllBytes($f.FullName)))"
if ($bad) { throw "$bad went wrong" }
