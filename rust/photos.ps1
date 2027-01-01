# The pictures in the README, taken by the program itself on a real Windows. check.ps1 runs this when the subject of a commit has "readme photos" in it.
. .\record.ps1

# 1. the desktop, the mouse in the dock
Open-It ($base + $full + "Theme=Dark") "" 22; [U]::Windows($p.Id) | Write-Host; Snap "hero-quiet"
$p.Refresh(); $c = $p.TotalProcessorTime.TotalSeconds; Start-Sleep 60; $p.Refresh(); Write-Host ("QUIET {0:n1} MB private memory, {1:n1} MB in RAM, {2:n3} s of processor time in 60 s, {3} processors, exe {4:n1} MB" -f ($p.PrivateMemorySize64 / 1MB), ($p.WorkingSet64 / 1MB), ($p.TotalProcessorTime.TotalSeconds - $c), $env:NUMBER_OF_PROCESSORS, ((Get-Item target\release\glassdesk.exe).Length / 1MB))
$dk = Place "GlassDesk Dock"; $y = $dk[3] - 40; $l = $dk[0] + 40; $r = $dk[2] - 40; Glide $l $y ([int]($l + ($r - $l) * 0.36)) $y 500; Start-Sleep 1; Snap "hero-dock"
# 2. the dock and a folder that opens, as a film
[Rec2]::Go($l - 60, $y - 170); Start-Sleep 2; $at = 0; foreach ($x in 1049, 1062, 1036, 1076, 1022, 1090) { [U]::Click($x, $y); Start-Sleep 1; $f = [U]::Windows($p.Id) | Where-Object { $_.StartsWith("Files|") }; Write-Host "at ${x}: $f"; if ($f) { $q = $f.Split("|"); if ([int]$q[4] - [int]$q[2] -gt 0) { $at = $x; Snap "fan"; [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 1; break } } }
Write-Host "folder at $at of $l..$r"; $l = 709; $r = 1213; [Rec2]::Go($l - 60, $y - 170); Start-Sleep 2; [Rec2]::Clean($p.Id); Start-Sleep 1
[Rec]::Start(530, 560, 860, 520, 20); Start-Sleep -Milliseconds 300; Glide ($l - 60) ($y - 170) $l $y 400; Glide $l $y $r $y 1300; Glide $r $y $at $y 700; [U]::Down(); [U]::Up(); Start-Sleep -Milliseconds 1700; [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep -Milliseconds 300; Glide $at $y ($l - 60) ($y - 170) 500; Start-Sleep -Milliseconds 500; Film "dock"
# 3. everything that opens
Open-It ($base + $full + "Theme=Dark") "gd:control"; Snap "control"
Open-It ($base + $full + "Theme=Dark") "gd:search" 12; [System.Windows.Forms.SendKeys]::SendWait("trip"); Start-Sleep 1; Snap "search"
Open-It ($base + "Theme=Dark") "gd:market" 20; Snap "market"
Open-It ($base + "Theme=Dark") "gd:make" 14; Snap "studio"
Open-It ($base + "Theme=Dark") "gd:code" 14; Snap "code"
Open-It ($base + "Theme=Dark") "gd:settings 4" 14; Snap "settings"
# 4. light
Open-It ($base + $full + "Theme=Light") "" 20; Snap "light"
# 5. the glass: a clock that is dragged over the sun
Open-It ("MovedToRust=1", "StartupV2=1", "OneLook=1", "ShowFences=0", "HideDesktopIcons=1", "Clock24=1", "AutoUpdate=0", "MarketTerms=2", "Theme=Dark", "GlassLook=liquid", "ShowClock=1", "ShowCalendar=0", "ShowWeather=0", "ShowTodo=0", "ShowSystem=0", "ShowNotes=0", "pos.clock=640,470,320,150") "" 14
Get-Content "$env:GLASSDESK_HOME\settings.ini" | Write-Host; $w = Place "Clock"; $x = $w[0] + 300; $y = $w[1] + 40; [Rec2]::Go($x, $y); [Rec2]::Clean($p.Id); Start-Sleep 1; [Rec]::Start(560, 400, 900, 460, 20); Start-Sleep -Milliseconds 400; [U]::Down(); Glide $x $y ($x + 330) ($y + 70) 1500; Glide ($x + 330) ($y + 70) ($x + 420) ($y + 190) 900; Glide ($x + 420) ($y + 190) ($x + 60) ($y + 200) 1300; Glide ($x + 60) ($y + 200) $x $y 1000; [U]::Up(); Start-Sleep -Milliseconds 300; Film "glass"
Snap "glass-end"; if (Test-Path "$env:GLASSDESK_HOME\error.log") { Get-Content "$env:GLASSDESK_HOME\error.log" }
Stop-Process -Id $p.Id
