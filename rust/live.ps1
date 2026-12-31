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
# 2. one film for the README: pull the sun, feed the fish, play a few notes, roll the dice, drink some water
$scene = ($live | Where-Object { $_ -notmatch "^(pos\.|mywidget\.wbricks)" }) + "pos.wpixelweather=60,60,324,393", "pos.wfishtank=434,60,360,230", "pos.wpiano=404,310,420,190", "pos.wdice=844,60,170,170", "pos.wwater=844,310,170,170", "ShowClock=0", "ShowCalendar=0", "ShowWeather=0", "ShowTodo=0", "ShowSystem=0", "ShowCountdown=0", "HideDesktopIcons=1", "WidgetSounds=0"
Open-It ($scene + $base + "Theme=Dark") "" 20; [U]::HideIcons(); $s = Place "Pixel weather"; $f = Place "Fish tank"; $k = Place "Piano"; $d = Place "Dice"; $g = Place "Water"; & $note "places: sun $($s -join ',') fish $($f -join ',') piano $($k -join ',') dice $($d -join ',') water $($g -join ',')"
# the mouse goes along some places, slower at both ends
function Along($l, $ms) { $n = $l.Count - 1; $c = [Diagnostics.Stopwatch]::StartNew(); while ($c.ElapsedMilliseconds -lt $ms) { $q = $c.ElapsedMilliseconds / $ms; $t = $q * $q * (3 - 2 * $q) * $n; $i = [Math]::Min([int][Math]::Floor($t), $n - 1); $q = $t - $i; [Rec2]::Go([int]($l[$i][0] + ($l[$i + 1][0] - $l[$i][0]) * $q), [int]($l[$i][1] + ($l[$i + 1][1] - $l[$i][1]) * $q)); Start-Sleep -Milliseconds 8 } }
# the weather has to be there
foreach ($n in 1..8) { $bad = Get-Item "$env:GLASSDESK_HOME\net.txt" -ErrorAction SilentlyContinue; if (-not $bad -or ((Get-Date) - $bad.LastWriteTime).TotalSeconds -gt 50) { break }; Start-Sleep 10 }
$tap = { [U]::Down(); [U]::Up() }; $y = $s[1] + 340 + 16; $sx = $s[0] + 16; $sy = $s[1] + 16; $x0 = $sx + 22 + 12 * [DateTime]::UtcNow.Hour; [Rec2]::Clean($p.Id); [Rec2]::Go($sx + 60, $sy + 420); Start-Sleep 1; [Rec]::Start(40, 40, 994, 480, 20); Start-Sleep -Milliseconds 500
# from now back to noon, then take the sun and pull it down into the sea
Glide ($sx + 60) ($sy + 420) $x0 $y 600; [U]::Down(); Glide $x0 $y ($sx + 178) $y 1900; [U]::Up(); Start-Sleep -Milliseconds 450; Glide ($sx + 178) $y ($sx + 212) ($sy + 91) 650; Start-Sleep -Milliseconds 250; [U]::Down()
Along @(@(($sx + 212), ($sy + 91)), @(($sx + 226), ($sy + 99)), @(($sx + 240), ($sy + 117)), @(($sx + 254), ($sy + 141)), @(($sx + 267), ($sy + 171)), @(($sx + 273), ($sy + 184))) 2600; Start-Sleep -Milliseconds 500; [U]::Up(); Start-Sleep -Milliseconds 500
Glide ($sx + 273) ($sy + 184) ($f[0] + 120) ($f[1] + 120) 500; & $tap; Start-Sleep -Milliseconds 800; Glide ($f[0] + 120) ($f[1] + 120) ($f[0] + 260) ($f[1] + 80) 450; & $tap; Start-Sleep -Milliseconds 900
$x0 = $f[0] + 260; $y0 = $f[1] + 80; foreach ($n in 0, 0, 4, 4, 5, 5, 4) { $x1 = $k[0] + 46 + $n * 40; $y1 = $k[1] + 168; Glide $x0 $y0 $x1 $y1 $(if ($y0 -lt $k[1]) { 500 } else { 90 }); & $tap; $x0 = $x1; $y0 = $y1 }; Start-Sleep -Milliseconds 200
Glide $x0 $y0 ($g[0] + 85) ($g[1] + 100) 500; foreach ($n in 1..3) { & $tap; Start-Sleep -Milliseconds 230 }; Start-Sleep -Milliseconds 400
Glide ($g[0] + 85) ($g[1] + 100) ($d[0] + 85) ($d[1] + 70) 500; & $tap; Start-Sleep -Milliseconds 1500; Film "live"; Frames "the film"
# 3. the whole desktop, with what's in the README about memory and processor time
$hero = $base + $full + "Theme=Dark", "LiveWidgets=1", "News=3.8", "WidgetSounds=0"
Open-It $hero "" 60; Work "the desktop of the README" 60; Frames "that desktop"
Open-It ($hero + ($live -match "wpixelweather|wfishtank" -notmatch "^pos") + "pos.wpixelweather=430,48,324,393", "pos.wfishtank=780,48,360,230") "" 30; Work "the same with Pixel weather and Fish tank" 30; [Rec2]::Go(877, 1040); Start-Sleep 2; Snap "desktop"
# 4. clicks that are remembered
Open-It ($live + $base + $full + "Theme=Dark") "" 16; $w = Place "Water"; $old = Kept "wwater"; foreach ($k in 1..3) { [U]::Click([int](($w[0] + $w[2]) / 2), [int](($w[1] + $w[3]) / 2)) }; Start-Sleep 7; & $note "water before: $old after: $(Kept "wwater")"; if ((Kept "wwater") -eq $old) { & $wrong "Clicks in Water aren't kept." }
$w = Place "Weather"; [U]::Move($w[0] + 160, $w[1] + 250); Start-Sleep 1; foreach ($k in 1..3) { [U]::Wheel(-120); Start-Sleep -Milliseconds 200 }; Start-Sleep 1; Snap "live-weather"; Frames "the weather"
# 5. the windows
Open-It ($plain + $base + "Theme=Dark") "gd:news" 12; Snap "news"
Open-It ($plain + $base + "Theme=Dark") "gd:studio today" 12; $w = Place "GlassDesk Widget Studio"; $x = $w[0] + 8; $y = $w[1] + 31; & $note "studio at $($w -join ',')"; [Rec2]::Go($x + 600, $y + 700); [Rec2]::Clean($p.Id); Start-Sleep 1
[Rec]::Start($w[0], $w[1], ($w[2] - $w[0]), ($w[3] - $w[1]), 15); Start-Sleep -Milliseconds 300; Glide ($x + 600) ($y + 700) ($x + 113) ($y + 752) 700; [U]::Down(); Glide ($x + 113) ($y + 752) ($x + 440) ($y + 590) 1100; [U]::Up(); Start-Sleep -Milliseconds 500; Glide ($x + 440) ($y + 590) ($x + 624) ($y + 88) 700; [U]::Down(); [U]::Up(); Start-Sleep -Milliseconds 400
Glide ($x + 624) ($y + 88) ($x + 342) ($y + 341) 600; [U]::Down(); [U]::Up(); Start-Sleep -Milliseconds 500; Glide ($x + 342) ($y + 341) ($x + 813) ($y + 384) 600; foreach ($k in 1..3) { [U]::Down(); [U]::Up(); Start-Sleep -Milliseconds 250 }; Glide ($x + 813) ($y + 384) ($x + 734) ($y + 530) 500; [U]::Down(); [U]::Up(); Start-Sleep -Milliseconds 1500; Film "studio"; Snap "studio"
Open-It ($plain + $base + "Theme=Dark") "gd:code" 12; [System.Windows.Forms.SendKeys]::SendWait("^{END}ani"); Start-Sleep 1; Snap "code"
Open-It ($plain + $base + "Theme=Dark") "gd:market" 20; Snap "market"
# 6. a widget that freezes everything: GlassDesk starts again without it, and what wasn't saved in the editor is still there
if ($p.HasExited) { & $wrong "It closed by itself with code $($p.ExitCode)." }; Remove-Item "$env:GLASSDESK_HOME\error.log", "$env:GLASSDESK_HOME\unsaved-*.txt" -ErrorAction SilentlyContinue
[IO.File]::WriteAllText("$data\ice.glasswidget", "GlassWidget=1`r`nName=Ice`r`nSize=170,170`r`nRefresh=3`r`nCode=widget({ name: 'Ice', size: 'small', refresh: 3 })\nfunction draw() { let n = store.get('n', 0) + 1; store.set('n', n); text('run ' + n, 20, 20); if (n > 5) [1].concat(new Array(4e9 - 1)) }`r`n")
Open-It ($plain + $base + "Theme=Dark" + "mywidget.ice=1" + "pos.ice=60,60,170,170") "gd:code" 8; $first = $p.Id; [System.Windows.Forms.SendKeys]::SendWait("^{END}// my own work"); Start-Sleep 38
$q = @(Get-Process glassdesk -ErrorAction SilentlyContinue); & $note "frozen: the first one $(if ($p.HasExited) { "ended" } else { "is still there" }), now running: $($q.Id -join ','), frozen.txt: $(Get-Content "$env:GLASSDESK_HOME\frozen.txt" -ErrorAction SilentlyContinue)"
if ($q.Count -ne 1 -or $q[0].Id -eq $first) { & $wrong "GlassDesk didn't start again." } else { $l = [U]::Windows($q[0].Id); $l | Write-Host; if (-not ($l -match "code editor")) { & $wrong "The editor didn't come back." }; if (-not ((Get-Content "$env:GLASSDESK_HOME\unsaved-code.txt" -Raw -ErrorAction SilentlyContinue) -match "my own work")) { & $wrong "The unsaved work is gone." }; $script:p = $q[0]; Snap "frozen"; Stop-Process -Id $q[0].Id }
if ((Get-Content "$env:GLASSDESK_HOME\error.log" -Raw -ErrorAction SilentlyContinue) -notmatch "froze") { & $wrong "error.log says something else." }
if (Test-Path "$env:GLASSDESK_HOME\net.txt") { Get-Content "$env:GLASSDESK_HOME\net.txt" | Select-Object -Last 12 | ForEach-Object { & $note "not loaded: $_" } }
