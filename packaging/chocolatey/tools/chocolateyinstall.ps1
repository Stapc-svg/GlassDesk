$ErrorActionPreference = 'Stop'

$packageArgs = @{
  packageName    = $env:ChocolateyPackageName
  softwareName   = 'GlassDesk'
  fileType       = 'msi'
  url64bit       = 'https://github.com/Stapc-svg/GlassDesk/releases/download/v3.7_Windows/GlassDesk-Setup-3.7.1.msi'
  checksum64     = '7788d707cfc686c65ff3ac0176260e40d97b3d8ea3cd46684401805c0384dced'
  checksumType64 = 'sha256'
  silentArgs     = "/qn /norestart /l*v `"$($env:TEMP)\$($env:ChocolateyPackageName).MsiInstall.log`""
  validExitCodes = @(0, 3010, 1641)
}
Install-ChocolateyPackage @packageArgs

# The installer opens GlassDesk when it's done. Chocolatey runs as administrator, and files can't be dragged from a normal window onto a program that does,
# so it is opened again as a normal program
$exe = Join-Path $env:LOCALAPPDATA 'Programs\GlassDesk\GlassDesk.exe'
if (Test-Path $exe) {
  Start-Sleep -Seconds 3
  Start-Process $exe '--exit' -Wait
  Start-Process "$env:WINDIR\explorer.exe" "`"$exe`""
}
