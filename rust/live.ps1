# Live widgets on a real Windows: does everything move and answer the mouse, how smooth is it, and how much work is it? With films for the README.
# check.ps1 runs this when the subject of a commit has "live photos" in it.
. .\record.ps1
$note = { param($t) Write-Host "NOTE $t" }; $wrong = { param($t) Write-Host "::warning::$t"; Write-Host "NOTE WRONG: $t" }
$data = "$env:GLASSDESK_HOME\widgets"; New-Item -ItemType Directory -Force $data | Out-Null
foreach ($q in Get-ChildItem ..\marketplace\live\*.glasswidget) { Copy-Item $q "$data\w$($q.BaseName -replace '-').glasswidget" }
$live = "mywidget.wpixelweather=1", "mywidget.wfishtank=1", "mywidget.wpiano=1", "mywidget.wbricks=1", "mywidget.wwater=1", "mywidget.wdice=1", "News=3.8", "LiveWidgets=1", "ShowFences=0", "DockOn=0", "MenuBarOn=0", "DockTaskbar=keep",
  "pos.wpixelweather=60,60,324,393", "pos.wfishtank=410,60,360,230", "pos.wpiano=410,310,360,170", "pos.wbricks=800,60,320,340", "pos.wwater=60,480,170,170", "pos.wdice=250,500,170,170"
# this Windows is a server, and there animations are off at first, so the test turns the movement on itself. The first line of a setting counts
$plain = "LiveWidgets=1", "News=3.8", "ShowFences=0", "DockOn=0", "MenuBarOn=0", "DockTaskbar=keep", "ShowClock=0", "ShowCalendar=0", "ShowWeather=0", "ShowTodo=0", "ShowSystem=0", "ShowCountdown=0"
function Work($what, $s = 20) { $p.Refresh(); $c = $p.TotalProcessorTime.TotalSeconds; Start-Sleep $s; $p.Refresh(); & $note ("{0}: {1:n2} s of processor time in {2} s = {3:n1} % of one core, {4:n0} MB private memory" -f $what, ($p.TotalProcessorTime.TotalSeconds - $c), $s, (100 * ($p.TotalProcessorTime.TotalSeconds - $c) / $s), ($p.PrivateMemorySize64 / 1MB)) }
function Frames($what) { if (Test-Path "$env:GLASSDESK_HOME\frames.txt") { & $note "${what}:"; Get-Content "$env:GLASSDESK_HOME\frames.txt" | Select-Object -Last 14 | ForEach-Object { Write-Host "NOTE   $_" }; Remove-Item "$env:GLASSDESK_HOME\frames.txt" -ErrorAction SilentlyContinue } }
function Kept($id) { $f = "$data\$id.data"; if (Test-Path $f) { Get-Content $f -Raw } else { "" } }

# 1. everything at once
Open-It ($live + $base + $full + "Theme=Dark") "" 24; [U]::Windows($p.Id) | Write-Host; Snap "live-desktop"; Work "12 widgets, 6 of them moving"
$np = Start-Process notepad -PassThru; Start-Sleep 4; $np.Refresh(); [U]::ShowWindow($np.MainWindowHandle, 3) | Out-Null; [U]::SetForegroundWindow($np.MainWindowHandle) | Out-Null; Start-Sleep 3; Work "the same behind a large window"; Stop-Process -Id $np.Id; Start-Sleep 3; Frames "how it moved"
# 2. the sun: a film of someone who pulls it
$w = Place "Pixel weather"; [Rec2]::Clean($p.Id); $x = $w[0] + 162; $y = $w[1] + 340; [Rec2]::Go($w[0] + 160, $w[1] + 480); Start-Sleep 1; [Rec]::Start($w[0] - 30, $w[1] - 30, ($w[2] - $w[0] + 60), ($w[3] - $w[1] + 60), 25); Start-Sleep -Milliseconds 500
Glide ($w[0] + 160) ($w[1] + 480) ($w[0] + 90) $y 500; [U]::Down(); Glide ($w[0] + 90) $y ($w[0] + 292) $y 3200; Glide ($w[0] + 292) $y ($w[0] + 190) $y 1500; [U]::Up(); Start-Sleep -Milliseconds 900; Film "sun"; Frames "the sun"
# 3. the fish: they come to the mouse and eat
$w = Place "Fish tank"; $x = $w[0]; $y = $w[1]; [Rec2]::Go($x + 40, $y + 300); Start-Sleep 1; [Rec]::Start($x - 30, $y - 30, ($w[2] - $x + 60), ($w[3] - $y + 60), 25); Start-Sleep -Milliseconds 300; Glide ($x + 40) ($y + 300) ($x + 90) ($y + 110) 600; Start-Sleep -Milliseconds 900; Glide ($x + 90) ($y + 110) ($x + 270) ($y + 60) 700; [U]::Down(); [U]::Up(); Start-Sleep -Milliseconds 2600; Film "fish"; Frames "the fish"
# 4. clicks that are remembered
$w = Place "Water"; $old = Kept "wwater"; foreach ($k in 1..3) { [U]::Click([int](($w[0] + $w[2]) / 2), [int](($w[1] + $w[3]) / 2)) }; Start-Sleep 7; & $note "water before: $old after: $(Kept "wwater")"; if ((Kept "wwater") -eq $old) { & $wrong "Clicks in Water aren't kept." }
$w = Place "Weather"; [U]::Move($w[0] + 160, $w[1] + 250); Start-Sleep 1; foreach ($k in 1..3) { [U]::Wheel(-120); Start-Sleep -Milliseconds 200 }; Start-Sleep 1; Snap "live-weather"; Frames "the weather"
# 5. the windows
Open-It ($plain + $base + "Theme=Dark") "gd:news" 12; Snap "news"
Open-It ($plain + $base + "Theme=Dark") "gd:studio today" 12; $w = Place "GlassDesk Widget Studio"; $x = $w[0] + 8; $y = $w[1] + 31; & $note "studio at $($w -join ',')"; [Rec2]::Go($x + 600, $y + 700); [Rec2]::Clean($p.Id); Start-Sleep 1
[Rec]::Start($w[0], $w[1], ($w[2] - $w[0]), ($w[3] - $w[1]), 15); Start-Sleep -Milliseconds 300; Glide ($x + 600) ($y + 700) ($x + 113) ($y + 752) 700; [U]::Down(); Glide ($x + 113) ($y + 752) ($x + 440) ($y + 590) 1100; [U]::Up(); Start-Sleep -Milliseconds 500; Glide ($x + 440) ($y + 590) ($x + 624) ($y + 88) 700; [U]::Down(); [U]::Up(); Start-Sleep -Milliseconds 400
Glide ($x + 624) ($y + 88) ($x + 342) ($y + 341) 600; [U]::Down(); [U]::Up(); Start-Sleep -Milliseconds 500; Glide ($x + 342) ($y + 341) ($x + 813) ($y + 384) 600; foreach ($k in 1..3) { [U]::Down(); [U]::Up(); Start-Sleep -Milliseconds 250 }; Glide ($x + 813) ($y + 384) ($x + 734) ($y + 530) 500; [U]::Down(); [U]::Up(); Start-Sleep -Milliseconds 1500; Film "studio"; Snap "studio"
Open-It ($plain + $base + "Theme=Dark") "gd:code" 12; [System.Windows.Forms.SendKeys]::SendWait("^{END}ani"); Start-Sleep 1; Snap "code"
Open-It ($plain + $base + "Theme=Dark") "gd:market" 20; Snap "market"
if ($p.HasExited) { & $wrong "It closed by itself with code $($p.ExitCode)." } else { Stop-Process -Id $p.Id }; if (Test-Path "$env:GLASSDESK_HOME\error.log") { Get-Content "$env:GLASSDESK_HOME\error.log" | ForEach-Object { & $wrong $_ } }
