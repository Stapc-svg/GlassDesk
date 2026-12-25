# Opens the installer the way a double-click does (with its windows), over versions that are running, and looks for error messages.
param([string]$new)
$ErrorActionPreference = "Continue"
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type 'using System; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices; public static class W { delegate bool P(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumWindows(P p, IntPtr l); [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr w, P p, IntPtr l); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint i); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder b, int n); public static string[] Of(int id) { var l = new List<string>(); EnumWindows((h, x) => { uint p; GetWindowThreadProcessId(h, out p); if (p == id && IsWindowVisible(h)) { var b = new StringBuilder(500); GetWindowText(h, b, 500); string s = b.ToString(); EnumChildWindows(h, (c, y) => { var t = new StringBuilder(500); GetWindowText(c, t, 500); if (t.Length > 0) s += " | " + t; return true; }, IntPtr.Zero); l.Add(s.Replace("\r", " ").Replace("\n", " ")); } return true; }, IntPtr.Zero); return l.ToArray(); } }'
$exe = "$env:LOCALAPPDATA\Programs\GlassDesk\GlassDesk.exe"; $bad = 0
function Get-Msi($tag, $v) { $f = "$env:TEMP\GlassDesk-Setup-$v.msi"; if (-not (Test-Path $f)) { gh release download $tag -R Stapc-svg/GlassDesk -p "GlassDesk-Setup-$v.msi" -D $env:TEMP }; $f }
function Clean { Get-Process GlassDesk -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1; foreach ($k in Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*", "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*" -ErrorAction SilentlyContinue | Where-Object DisplayName -like "GlassDesk*") { Start-Process msiexec "/x $($k.PSChildName) /qn" -Wait }; Remove-Item "$env:APPDATA\GlassDesk" -Recurse -Force -ErrorAction SilentlyContinue }
function Quiet($msi) { Start-Process msiexec "/i `"$msi`" /qn" -Wait; Start-Sleep 5; if (-not (Get-Process GlassDesk -ErrorAction SilentlyContinue)) { Start-Process $exe }; Start-Sleep 8 }
function Try-It($what, $msi, $good, $how = "") {
  $was = @(Get-Process GlassDesk -ErrorAction SilentlyContinue); $log = "$env:TEMP\i.log"; Remove-Item $log -ErrorAction SilentlyContinue
  $p = Start-Process msiexec "/i `"$msi`" $how /l*v `"$log`"" -PassThru; $seen = ""
  foreach ($k in 1..120) { if ($p.HasExited) { break }; foreach ($t in [W]::Of($p.Id)) { if ($t -match "error|in use|must be|restart|\bOK\b" -and -not $seen) { $seen = $t } }; if ($seen) { break }; Start-Sleep -Milliseconds 500 }
  if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force; $code = "stuck" } else { $code = $p.ExitCode }; Start-Sleep 6
  $now = @(Get-Process GlassDesk -ErrorAction SilentlyContinue); $v = if (Test-Path $exe) { (Get-Item $exe).VersionInfo.FileVersion } else { "none" }
  $ok = $code -eq 0 -and -not $seen -and $now.Count -eq 1; Write-Host "$(if ($ok) { 'GOOD ' } else { 'ERROR' }) $what : running before $($was.Count), exit code $code, running now $($now.Count), program $v, message: $seen"
  if (-not $ok) { Get-Content $log -ErrorAction SilentlyContinue | Select-String "2229|2262|in use|being held|Note: 1|Return value 3|CloseOldApp" | Select-Object -First 25 | ForEach-Object { Write-Host "      $($_.Line)" }; if ($good) { $script:bad++ } }
}
$old = Get-Msi "v3.7" "3.7.0"; $cs = Get-Msi "v3.6.1" "3.6.1"; $ini = "$env:APPDATA\GlassDesk\settings.ini"
Write-Host "--- the public 3.7.0"
Clean; Try-It "3.7.0 on a clean PC" $old $false
Clean; Quiet $cs; Try-It "3.7.0 over 3.6.1 that runs" $old $false
Clean; Quiet $old; Try-It "3.7.0 over 3.7.0 that runs" $old $false
Write-Host "--- the new installer"
Clean; Try-It "new on a clean PC" $new $true
Clean; Quiet $cs; Try-It "new over 3.6.1 that runs" $new $true
Try-It "new over itself while it runs" $new $true
$m = Get-ChildItem $env:TEMP -Filter "GlassDesk-Setup-3.4.0.msi"; $m = Get-Msi "v3.4.0" "3.4.0"
Clean; Quiet $m; Try-It "new over 3.4.0 that runs" $new $true
Write-Host "--- the new installer, started by the updater"
Clean; New-Item -ItemType Directory -Force (Split-Path $ini) | Out-Null; [IO.File]::WriteAllText($ini, "StartupV2=1`r`nNotesText=Keep me`r`nShowNotes=1`r`npos.notes=300,200,300,260`r`n"); Quiet $cs; Try-It "new over 3.6.1, by itself" $new $true "/passive /norestart"
$t = Get-Content $ini; foreach ($k in "NotesText=Keep me", "ShowNotes=1", "MovedToRust=*") { if (-not ($t -like $k)) { Write-Host "ERROR lost: $k"; $bad++ } }; $t | Select-String "pos.notes|MovedToRust|NotesText" | ForEach-Object { Write-Host "      $_" }
Write-Host "      copy: $(Get-ChildItem "$env:APPDATA\GlassDesk\backups" -ErrorAction SilentlyContinue | ForEach-Object Name)"
$keys = @(Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*", "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*" -ErrorAction SilentlyContinue | Where-Object DisplayName -like "GlassDesk*"); Write-Host "      installed: $($keys | ForEach-Object { $_.DisplayName + ' ' + $_.DisplayVersion })"; if ($keys.Count -ne 1) { $bad++ }
Clean; Quiet $cs; Get-Process GlassDesk | Stop-Process -Force; Start-Sleep 1; Try-It "new over 3.6.1 that is closed" $new $true
Clean; if ($bad) { throw "$bad went wrong" }
