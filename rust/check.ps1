# Used by .github/workflows/rust.yml: starts the new build on a clean Windows, uses it a little, and saves pictures in "out".
# Don't run this on your own PC: it puts test files on the desktop.
if (-not $env:GITHUB_ACTIONS) { Write-Host "Only for GitHub Actions."; exit 1 }
$ErrorActionPreference = "Stop"
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force; Start-Sleep 3 } catch { Write-Host "The screen stays as it is: $_" }
New-Item -ItemType Directory -Force out, home | Out-Null
$desk = [Environment]::GetFolderPath("Desktop")
foreach ($f in "Budget 2026.xlsx", "Ideas.md", "Invoice-1042.pdf", "Notes.txt", "Report final.docx", "backup.zip", "clip.mp4", "podcast.mp3", "Screenshot 9.png", "Screenshot 10.png", "sketch.png", "photo.jpg", "עבודה בהיסטוריה.docx") { Set-Content (Join-Path $desk $f) "test" }
foreach ($f in "School", "Projects") { New-Item -ItemType Directory -Force (Join-Path $desk $f) | Out-Null }
$s = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $desk "Paint.lnk")); $s.TargetPath = "$env:WINDIR\System32\notepad.exe"; $s.Save()
Set-Content home\settings.ini "ShowFences=1`r`nTheme=Dark`r`nClock24=1`r`nShowNotes=1`r`nShowFocus=1`r`nShowNetwork=1`r`nNotesText=Weekend trip\n- Pack the tent`r`nWeatherCity=Haifa`r`n"
$env:GLASSDESK_HOME = (Resolve-Path home).Path

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices; using System.Text; using System.Collections.Generic;
public static class U {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool r);
  [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, int d, IntPtr e);
  [DllImport("user32.dll")] static extern bool EnumWindows(P p, IntPtr l); delegate bool P(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder b, int n);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r); public struct R { public int l, t, r, b; }
  public static void Move(int x, int y) { SetCursorPos(x, y); mouse_event(1, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(40); }
  public static void Down() { mouse_event(2, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(80); }
  public static void Up() { mouse_event(4, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(80); }
  [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, IntPtr e);
  public static void Keys(params byte[] k) { foreach (var x in k) { keybd_event(x, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(30); } for (int i = k.Length - 1; i >= 0; i--) { keybd_event(k[i], 0, 2, IntPtr.Zero); System.Threading.Thread.Sleep(30); } }
  public static void Click(int x, int y) { Move(x, y); System.Threading.Thread.Sleep(200); Down(); Up(); System.Threading.Thread.Sleep(700); }
  public static void Right() { mouse_event(8, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(80); mouse_event(16, 0, 0, 0, IntPtr.Zero); }
  public static List<string> Windows(int pid) { var l = new List<string>(); EnumWindows((h, x) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) { var b = new StringBuilder(200); GetWindowText(h, b, 200); R r; GetWindowRect(h, out r); l.Add(b + "|" + r.l + "|" + r.t + "|" + r.r + "|" + r.b); } return true; }, IntPtr.Zero); return l; }
}
"@
[U]::SetProcessDPIAware() | Out-Null
function Shot($name, $r = $null) {
  $b = if ($r) { New-Object Drawing.Rectangle $r[0], $r[1], ($r[2] - $r[0]), ($r[3] - $r[1]) } else { [Windows.Forms.SystemInformation]::VirtualScreen }
  $i = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($i)
  $g.CopyFromScreen($b.X, $b.Y, 0, 0, $i.Size); $i.Save((Join-Path (Resolve-Path out).Path "$name.png"))
  # a small copy in the log, for people who can't download the pictures
  $m = New-Object IO.MemoryStream; $q = New-Object Drawing.Imaging.EncoderParameters 1; $q.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), 70L
  $i.Save($m, ([Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq "image/jpeg"), $q); $t = [Convert]::ToBase64String($m.ToArray())
  Write-Host "::group::Picture $name"; for ($k = 0; $k -lt $t.Length; $k += 4000) { Write-Host "PIC $name $($t.Substring($k, [Math]::Min(4000, $t.Length - $k)))" }; Write-Host "::endgroup::"
  $g.Dispose(); $i.Dispose()
}
function Place($id) { $w = [U]::Windows($p.Id) | Where-Object { $_.StartsWith("$id|") } | Select-Object -First 1; if (-not $w) { throw "The window '$id' is missing." }; $q = $w.Split("|"); return @([int]$q[1], [int]$q[2], [int]$q[3], [int]$q[4]) }

# only the Windows key, in a few ways
if ((git log -1 --format=%s) -like "*start test*") {
  Start-Process notepad; Start-Sleep 3
  foreach ($way in "A", "B") {
    Set-Content home\settings.ini "DockOn=1`r`nDockShow=always`r`nTheme=Dark"
    $p = Start-Process target\release\glassdesk.exe -PassThru; Start-Sleep 9; $np = Get-Process notepad | Select-Object -First 1; [U]::SetForegroundWindow($np.MainWindowHandle) | Out-Null; Start-Sleep 1
    [U]::Keys(0x5B); Start-Sleep 3; [Windows.Forms.SendKeys]::SendWait("cal"); Start-Sleep 1; Shot "start-$way"
    [U]::Keys(0x5B); Start-Sleep 2; Shot "start-$way-again"; [U]::Keys(0x5B); Start-Sleep 2; Shot "start-$way-third"; [Windows.Forms.SendKeys]::SendWait("{ESC}"); Stop-Process -Id $p.Id; Start-Sleep 2
  }
  exit 0
}

(New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 2
Shot "0-before"
$p = Start-Process target\release\glassdesk.exe -PassThru
Start-Sleep 15
if ($p.HasExited) { throw "It closed by itself with code $($p.ExitCode)." }
Shot "1-started"
Start-Sleep 20   # as long as the other version gets, so both are measured when they are quiet
[U]::Windows($p.Id) | Set-Content out\windows.txt; Get-Content out\windows.txt
$p.Refresh(); $cpu = $p.TotalProcessorTime.TotalSeconds
Start-Sleep 20; $p.Refresh()
"Rust version: exe {0:n2} MB   private memory: {1:n1} MB   in RAM: {2:n1} MB   processor in 20 quiet seconds: {3:n2} s   first 35 seconds: {4:n2} s" -f ((Get-Item target\release\glassdesk.exe).Length / 1MB), ($p.PrivateMemorySize64 / 1MB), ($p.WorkingSet64 / 1MB), ($p.TotalProcessorTime.TotalSeconds - $cpu), $cpu | Tee-Object out\numbers.txt

# drag the first document into the pictures panel
$d = Place "Documents"; $m = Place "Images"
[U]::Move($d[0] + 60, $d[1] + 70); [U]::Down()
1..12 | ForEach-Object { [U]::Move($d[0] + 60 + ($m[0] + 200 - $d[0] - 60) * $_ / 12, $d[1] + 70 + ($m[1] + 90 - $d[1] - 70) * $_ / 12); Start-Sleep -Milliseconds 80 }
Shot "2-dragging"; [U]::Up(); Start-Sleep 2; Shot "3-dropped"
# the menu of a file
[U]::Move($d[0] + 60, $d[1] + 70); [U]::Right(); Start-Sleep 3; Shot "4-file-menu"
[Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 1
Start-Sleep 5; Get-Content home\settings.ini | Tee-Object out\settings.txt
if (-not (Select-String -Path home\settings.ini -Pattern "^pin\.0=cat\.images" -Quiet)) { Write-Host "::warning::Dragging a file to another panel didn't work." }
if ($p.HasExited) { throw "It closed by itself with code $($p.ExitCode)." }
# Explorer crashes and starts again: everything has to come back
$n = [U]::Windows($p.Id).Count
Stop-Process -Name explorer -Force; Start-Sleep 4; if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe }
Start-Sleep 12; Shot "5-explorer-restarted"
$k = [U]::Windows($p.Id).Count; "windows before Explorer restarted: $n, after: $k" | Tee-Object -Append out\numbers.txt
if ($k -lt $n) { Write-Host "::warning::Panels are missing after Explorer restarted." }
# the settings window: starting GlassDesk a second time opens it
$startup = Join-Path ([Environment]::GetFolderPath("Startup")) "GlassDesk Rust.lnk"
Start-Process target\release\glassdesk.exe; Start-Sleep 4
$w = Place "GlassDesk settings"; $x = $w[0] + 8; $y = $w[1] + 31   # where the inside of the window starts
Shot "a-general" $w
[U]::Click($x + 847, $y + 157); Start-Sleep 1; "starts with Windows after the first click: $(Test-Path $startup)" | Tee-Object -Append out\numbers.txt
[U]::Click($x + 847, $y + 157); Start-Sleep 1; "and after the second: $(Test-Path $startup)" | Tee-Object -Append out\numbers.txt
[U]::Click($x + 118, $y + 172); Shot "b-appearance" $w
[U]::Click($x + 118, $y + 217); Start-Sleep 1; Shot "c-widgets" $w
[U]::Click($x + 118, $y + 251); Shot "d-panels" $w
[U]::Click($x + 118, $y + 477); Start-Sleep 6; Shot "e-energy" $w
[U]::Keys(17, 70); [Windows.Forms.SendKeys]::SendWait("drag files into"); Start-Sleep 1
[U]::Click($x + 694, $y + 139); Start-Sleep 1; [Windows.Forms.SendKeys]::SendWait("School"); Start-Sleep 1; Shot "f-new-panel"
[Windows.Forms.SendKeys]::SendWait("{ENTER}"); Start-Sleep 2
[U]::Click($x + 118, $y + 172); [U]::Click($x + 570, $y + 180); Start-Sleep 2; Shot "g-light"
[U]::Keys(17, 18, 32); Start-Sleep 2; Shot "h-peek"
[U]::Keys(27); Start-Sleep 2; Shot "i-peek-off"
[U]::Keys(17, 18, 71); Start-Sleep 2; $k = [U]::Windows($p.Id).Count; [U]::Keys(17, 18, 71); Start-Sleep 2; "windows while hidden: $k, and shown again: $([U]::Windows($p.Id).Count)" | Tee-Object -Append out\numbers.txt
Start-Sleep 6; $t = Get-Content home\settings.ini; $t
if (-not ($t -match "^title\.cust\..*=School")) { Write-Host "::warning::The new panel is missing." }
if (-not ($t -match "^Theme=Light")) { Write-Host "::warning::The theme didn't change." }
if ($p.HasExited) { throw "It closed by itself with code $($p.ExitCode)." }
if (Test-Path home\error.log) { Get-Content home\error.log; Write-Host "::warning::There is an error log." }
# the dock, the top bar and everything that opens over the desktop
[U]::Click($x + 740, $y + 180); [U]::Click($x + 118, $y + 330); [U]::Click($x + 847, $y + 160); Start-Sleep 3
Start-Process notepad; Start-Sleep 5; Shot "j-dock"
$dk = Place "GlassDesk Dock"; "dock window: $dk" | Tee-Object -Append out\numbers.txt
$mid = [int](($dk[0] + $dk[2]) / 2); foreach ($o in -40, -30, -20) { [U]::Move($mid + $o, $dk[3] - 40) }; Start-Sleep 2; Shot "k-dock-mouse"
[U]::Move(900, 400); Start-Sleep 1
[U]::Keys(17, 18, 70); Start-Sleep 3; [Windows.Forms.SendKeys]::SendWait("not"); Start-Sleep 3; Shot "l-search"; [Windows.Forms.SendKeys]::SendWait("{ESC}{ESC}"); Start-Sleep 1
[U]::Keys(17, 18, 76); Start-Sleep 5; Shot "m-apps"; [Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 1
[U]::Keys(17, 18, 70); Start-Sleep 1; [Windows.Forms.SendKeys]::SendWait("control cen"); Start-Sleep 1; [Windows.Forms.SendKeys]::SendWait("{ENTER}"); Start-Sleep 5; Shot "n-control"; [Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 1
[U]::Keys(17, 18, 38); Start-Sleep 3; Shot "o-mission"; [Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 1
$p.Refresh(); $cpu = $p.TotalProcessorTime.TotalSeconds; Start-Sleep 20; $p.Refresh(); "with the dock and the top bar: private memory {0:n1} MB   processor in 20 quiet seconds: {1:n2} s" -f ($p.PrivateMemorySize64 / 1MB), ($p.TotalProcessorTime.TotalSeconds - $cpu) | Tee-Object -Append out\numbers.txt
[U]::Keys(17, 18, 88); Start-Sleep 3; Shot "p-rescued"; Get-Content home\settings.ini | Select-String "^dock|^Dock"
if ($p.HasExited) { throw "It closed by itself with code $($p.ExitCode)." }
if (Test-Path home\error.log) { Get-Content home\error.log; Write-Host "::warning::There is an error log." }
Stop-Process -Id $p.Id

# the other windows, and liquid glass
(New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 2
$keep = Get-Content home\settings.ini
$new = "ShowFences=1","Theme=Dark","Clock24=1","MarketTerms=2","GlassStyle=liquid","Look=ocean","Accent=4FC3F7","Opacity=40","Radius=18","WidgetLook=mac","ShowNotes=1","ShowQuick=1","ShowGame=1","ShowClip=1","ShowMusic=1","ShowGitHub=1","GitHubUser=Stapc-svg","ShowPhotos=1","PhotoFolder=$($env:WINDIR.Replace('\','\\'))\\Web\\Wallpaper\\Windows","ShowWeather=1","WeatherCity=Haifa","group.0=quick,clip","col.music=1","CalendarIcs=https://www.gov.uk/bank-holidays/england-and-wales.ics","NotesText=Weekend trip\n- Pack the tent"
foreach ($t in @("q-liquid", "", 22), @("q2-menu", "gd:menu", 10), @("r-market", "gd:market", 14), @("s-code", "gd:code", 8), @("t-studio", "gd:studio clock", 8), @("u-organize", "gd:organize", 8), @("v-cleanup", "gd:cleanup", 8), @("w-welcome", "gd:welcome", 8), @("x-appearance", "gd:settings 1", 8), @("y-hebrew", "gd:settings 2", 8), @("y2-dock", "", 12), @("y5-live", "gd:widgets", 10), @("y8-liquid", "gd:apps", 10)) {
  Remove-Item home\error.log -ErrorAction SilentlyContinue; $l = $new; if ($t[0] -eq "y-hebrew") { $l += "Language=he" }; if ($t[0] -eq "y2-dock") { $l += "DockOn=1", "DockShow=always", "DockLook=dark" }
  # settings from an older version, with a look of its own for everything: they all have to become the same liquid glass
  if ($t[0] -eq "q-liquid") { $l += "DockOn=1", "DockShow=always", "DockLook=frosted", "wstyle.clock=glass", "wstyle.weather=card" }
  if ($t[0] -eq "q2-menu") { $l += "DockOn=1", "DockShow=always"; [U]::Move(640, 330) }
  if ($t[0] -in "y5-live", "y8-liquid") { $l += "OneLook=1" }
  if ($t[0] -eq "y5-live") { $l = @("DockOn=1", "DockShow=always", "DockReserve=0", "DockStartSize=70", "DockWidgetSize=80", "WidgetLook=glass", "wsize.calendar=medium", "wsize.clock=large", "wsize.weather=small") + $l }; if ($t[0] -eq "y8-liquid") { $l = @("DockOn=1", "DockShow=always", "DockReserve=0", "DockLook=clear", "MenuBarLook=clear", "WidgetLook=glass", "ClockStyle=drawn", "DockOpacity=25") + $l }
  if ($t[0] -in "q2-menu", "y5-live", "y8-liquid") { $np = Get-Process notepad | Select-Object -First 1; [U]::ShowWindow($np.MainWindowHandle, 9) | Out-Null; [U]::MoveWindow($np.MainWindowHandle, 500, 420, 1360, 650, $true) | Out-Null; [U]::SetForegroundWindow($np.MainWindowHandle) | Out-Null; [System.Windows.Forms.SendKeys]::SendWait("GlassDesk Rust. Your windows are behind the glass now. " * 12) }
  Set-Content home\settings.ini ($l -join "`r`n"); $env:GLASSDESK_DO = $t[1]; $p = Start-Process target\release\glassdesk.exe -PassThru; Start-Sleep $t[2]
  if ($p.HasExited) { Write-Host "::warning::It closed by itself while showing $($t[0])." } else { Shot $t[0] }
  if (Test-Path home\error.log) { Get-Content home\error.log; Write-Host "::warning::There is an error log after $($t[0])." }
  if ($t[0] -eq "q2-menu") {
    # the menu with the keyboard: Theme, its own menu, and another theme
    foreach ($q in "t", "t", "t") { [System.Windows.Forms.SendKeys]::SendWait($q); Start-Sleep -Milliseconds 300 }; [System.Windows.Forms.SendKeys]::SendWait("{RIGHT}"); Start-Sleep 1; [System.Windows.Forms.SendKeys]::SendWait("{DOWN 5}"); Start-Sleep 1; Shot "q3-submenu"
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}"); Start-Sleep 7; Shot "q4-other-theme"; if (-not (Select-String -Path home\settings.ini -Pattern "^Look=midnight" -Quiet)) { Write-Host "::warning::The menu didn't change the theme." }
    # and one on a panel, closed with a click somewhere else
    $d = Place "Documents"; [U]::Move($d[0] + 150, $d[1] + 36); [U]::Right(); Start-Sleep 2; Shot "q5-panel-menu"; [U]::Click(1000, 1000); Start-Sleep 1; if ([U]::Windows($p.Id) | Where-Object { $_.StartsWith("GlassDesk menu|") }) { Write-Host "::warning::The menu stayed open." }
  }
  if ($t[0] -eq "y2-dock") {
    # a minimized window keeps its picture, and a folder fans out
    $np = Get-Process notepad | Select-Object -First 1; [U]::ShowWindow($np.MainWindowHandle, 9) | Out-Null; [U]::SetForegroundWindow($np.MainWindowHandle) | Out-Null; Start-Sleep 4; [U]::ShowWindow($np.MainWindowHandle, 6) | Out-Null; Start-Sleep 3
    $dk = Place "GlassDesk Dock"; Shot "y3-minimized"
    foreach ($q in 1..14) { [U]::Click([int]($dk[0] + ($dk[2] - $dk[0]) * (0.5 + $q * 0.03)), $dk[3] - 38); if ([U]::Windows($p.Id) | Where-Object { $_.StartsWith("Files|") }) { break } }
    Start-Sleep 1; Shot "y4-fan"
  }
  if ($t[0] -in "y5-live", "y8-liquid") {
    # only the dock over a window, then the Windows key
    [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 2; Shot "$($t[0])-dock"
    if ($t[0] -eq "y5-live") { [System.Windows.Forms.SendKeys]::SendWait("^{ESC}"); Start-Sleep 3; Shot "y7-winkey"; [System.Windows.Forms.SendKeys]::SendWait("calc"); Start-Sleep 2; Shot "y7b-typed"; [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 1; [U]::Click(960, 8); Start-Sleep 2; Shot "y9-tasks"; [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 1 }
  }
  if ($t[0] -eq "q-liquid") { $p.Refresh(); $cpu = $p.TotalProcessorTime.TotalSeconds; Start-Sleep 20; $p.Refresh(); "with liquid glass and 14 widgets: private memory {0:n1} MB   processor in 20 quiet seconds: {1:n2} s" -f ($p.PrivateMemorySize64 / 1MB), ($p.TotalProcessorTime.TotalSeconds - $cpu) | Tee-Object -Append out\numbers.txt }
  if (-not $p.HasExited) { Stop-Process -Id $p.Id }; Start-Sleep 1
}
$env:GLASSDESK_DO = ""; Set-Content home\settings.ini $keep

# the installer: install, is it running, close it, uninstall
try {
  $wix = Get-ChildItem "C:\Program Files (x86)\WiX Toolset*\bin\candle.exe" | Select-Object -First 1; $bin = $wix.DirectoryName; $ver = (Select-String -Path Cargo.toml -Pattern '^version = "(.+)"').Matches[0].Groups[1].Value
  & "$bin\candle.exe" -nologo -arch x64 "-dVersion=$ver" "-dExe=$((Resolve-Path target\release\glassdesk.exe).Path)" "-dIcon=$((Resolve-Path assets\GlassDesk.ico).Path)" -o out\gd.wixobj installer\GlassDeskRust.wxs
  & "$bin\light.exe" -nologo -sval -o out\GlassDesk-Rust-$ver-x64.msi out\gd.wixobj
  Remove-Item Env:GLASSDESK_HOME; $rust = "$env:LOCALAPPDATA\Programs\GlassDesk Rust\GlassDeskRust.exe"
  $m = Start-Process msiexec -ArgumentList "/i", "`"$((Resolve-Path out).Path)\GlassDesk-Rust-$ver-x64.msi`"", "/qn", "/l*v", "out\install.log" -Wait -PassThru; Start-Sleep 10
  "installer: code $($m.ExitCode), app there: $(Test-Path $rust), running: $([bool](Get-Process GlassDeskRust -ErrorAction SilentlyContinue)), in the Start menu: $(Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\GlassDesk Rust.lnk"), settings: $(Test-Path "$env:APPDATA\GlassDesk Rust\settings.ini")" | Tee-Object -Append out\numbers.txt
  Shot "z-installed"
  $m = Start-Process msiexec -ArgumentList "/x", "`"$((Resolve-Path out).Path)\GlassDesk-Rust-$ver-x64.msi`"", "/qn" -Wait -PassThru; Start-Sleep 3
  "uninstaller: code $($m.ExitCode), app still there: $(Test-Path $rust), still running: $([bool](Get-Process GlassDeskRust -ErrorAction SilentlyContinue))" | Tee-Object -Append out\numbers.txt
} catch { Write-Host "::warning::The installer didn't work: $_" }
Get-Process GlassDeskRust -ErrorAction SilentlyContinue | Stop-Process; $env:GLASSDESK_HOME = (Resolve-Path home).Path

# the same desktop and settings in the version people download today, to compare
try {
  gh release download -R Stapc-svg/GlassDesk --pattern "GlassDesk-Setup-*.msi" --dir old --clobber
  $msi = (Get-ChildItem old\*.msi | Select-Object -First 1).FullName
  Start-Process msiexec -ArgumentList "/i", "`"$msi`"", "/qn" -Wait
  $exe = "$env:LOCALAPPDATA\Programs\GlassDesk\GlassDesk.exe"
  Get-Process GlassDesk -ErrorAction SilentlyContinue | Stop-Process; Start-Sleep 1
  New-Item -ItemType Directory -Force "$env:APPDATA\GlassDesk" | Out-Null
  (Get-Content home\settings.ini) -replace "^Theme=.*", "Theme=Dark" | Set-Content home\settings.ini
  Copy-Item home\settings.ini "$env:APPDATA\GlassDesk\settings.ini"; Add-Content "$env:APPDATA\GlassDesk\settings.ini" ("AutoUpdate=0", "DockOn=0", "DockAsked=1", "ShowDay=0", "ShowCountdown=0", "ShowQuote=0", "ShowMusic=0", "ShowGitHub=0", "ShowQuick=0")
  $o = Start-Process $exe -PassThru -ArgumentList "--startup"
  Start-Sleep 12; [U]::Move(1170, 711); [U]::Down(); [U]::Up()   # its welcome window: "Get started"
  Start-Sleep 25; $o.Refresh(); $cpu = $o.TotalProcessorTime.TotalSeconds; Start-Sleep 20; $o.Refresh()
  "today's version ($([IO.Path]::GetFileName($msi))): exe {0:n2} MB   private memory: {1:n1} MB   in RAM: {2:n1} MB   processor in 20 quiet seconds: {3:n2} s   first 37 seconds: {4:n2} s" -f ((Get-Item $exe).Length / 1MB), ($o.PrivateMemorySize64 / 1MB), ($o.WorkingSet64 / 1MB), ($o.TotalProcessorTime.TotalSeconds - $cpu), $cpu | Tee-Object -Append out\numbers.txt
  Shot "6-todays-version"
  Stop-Process -Id $o.Id
} catch { Write-Host "::warning::Couldn't compare with today's version: $_" }
exit 0
