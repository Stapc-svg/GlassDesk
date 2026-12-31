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
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
  static IntPtr Icons() { IntPtr v = FindWindowEx(FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null), w = IntPtr.Zero; while (v == IntPtr.Zero && (w = FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero) v = FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null); return FindWindowEx(v, IntPtr.Zero, "SysListView32", null); }
  public static bool IconsShown() { return IsWindowVisible(Icons()); }
  public static void ShowIcons() { ShowWindow(Icons(), 5); }
  public static void HideIcons() { ShowWindow(Icons(), 0); }
  public static void Move(int x, int y) { SetCursorPos(x, y); mouse_event(1, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(40); }
  public static void Wheel(int d) { mouse_event(0x800, 0, 0, d, IntPtr.Zero); System.Threading.Thread.Sleep(20); }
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

# people who come from the C# version: 3.6.1 and 3.1 with a full desktop, updated the way their updater does it. Then someone from a test version, and going away again
function Moving {
  $ErrorActionPreference = "Continue"; $put = { param($f, $l) [IO.File]::WriteAllText($f, ($l -join "`r`n") + "`r`n") }; $read = { param($f) [IO.File]::ReadAllLines($f) }
  $note = { param($t) $t | Tee-Object -Append out\numbers.txt }; $wrong = { param($t) Write-Host "::warning::$t"; "WRONG: $t" | Tee-Object -Append out\numbers.txt }
  $wix = Get-ChildItem "C:\Program Files (x86)\WiX Toolset*\bin\candle.exe" | Select-Object -First 1; $bin = $wix.DirectoryName; $ver = (Select-String -Path Cargo.toml -Pattern '^version = "(.+)"').Matches[0].Groups[1].Value
  & "$bin\candle.exe" -nologo -arch x64 "-dVersion=$ver" "-dExe=$((Resolve-Path target\release\glassdesk.exe).Path)" "-dIcon=$((Resolve-Path assets\GlassDesk.ico).Path)" -o out\gd.wixobj installer\GlassDesk.wxs
  & "$bin\light.exe" -nologo -sval -o "out\GlassDesk-Setup-$ver.msi" out\gd.wixobj; $new = "$((Resolve-Path out).Path)\GlassDesk-Setup-$ver.msi"
  $keephome = $env:GLASSDESK_HOME; Remove-Item Env:GLASSDESK_HOME, Env:GLASSDESK_DO -ErrorAction SilentlyContinue
  $data = "$env:APPDATA\GlassDesk"; $exe = "$env:LOCALAPPDATA\Programs\GlassDesk\GlassDesk.exe"; $lnk = Join-Path ([Environment]::GetFolderPath("Startup")) "GlassDesk.lnk"; $desk = [Environment]::GetFolderPath("Desktop")
  $listed = { @(Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*", "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*", "HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*" -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -like "GlassDesk*" } | ForEach-Object { "$($_.DisplayName) $($_.DisplayVersion)" }) }
  $e = { param($t) $t.Replace('\', '\\') }
  foreach ($from in "v3.6.1", "v3.1") {
    & $note "--- from $from"; Get-Process GlassDesk* -ErrorAction SilentlyContinue | Stop-Process -Force; Remove-Item -Recurse -Force $data, old -ErrorAction SilentlyContinue
    gh release download $from -R Stapc-svg/GlassDesk --pattern "GlassDesk-Setup-*.msi" --dir old --clobber; $msi = (Get-ChildItem old\*.msi | Select-Object -First 1).FullName
    Start-Process msiexec -ArgumentList "/i", "`"$msi`"", "/qn" -Wait; Start-Sleep 6; Get-Process GlassDesk -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
    # a desktop someone made: own panels with files in them, a rule, a folder as a panel, a stack, colors, sizes, places, notes, and a widget with its memory
    New-Item -ItemType Directory -Force "$data\widgets" | Out-Null; Copy-Item ..\marketplace\widgets\water.glasswidget "$data\widgets\wmine1.glasswidget"; [IO.File]::WriteAllText("$data\widgets\wmine1.data", '{"n":5}')
    $f = Get-ChildItem $desk -File | Select-Object -First 1 -ExpandProperty Name
    & $put "$data\settings.ini" (("StartupV2=1","IconsV2=1","Look=classic","Theme=Dark","Accent=FF3D8BFF","GlassStyle=frosted","Opacity=40","Radius=16","UiScale=100","Clock24=1","AutoUpdate=0","TaskbarV32=1","MarketTerms=2","ShowFences=1","HideDesktopIcons=1","HideEmptyFences=0","ShowClock=1","ShowCalendar=1","ShowSystem=0","ShowTodo=1","TodoText=[ ] Buy milk\n[x] Call Dana","ShowNotes=1","NotesText=My notes\nsecond line","ShowCountdown=1","CountdownTitle=Trip","CountdownDate=2027-05-01","ShowWeather=0","ShowPhotos=0","ShowDay=0","ShowQuote=0","ShowMusic=0","ShowGitHub=0","ShowQuick=0","DockAsked=1","DockOn=0","MenuBarOn=0","mywidget.wmine1=1",
      "cat.apps=1","cat.folders=1","cat.docs=1","cat.images=1","cat.media=1","cat.archives=0","cat.other=1","custom.0=cust.school","custom.1=cust.games","title.cust.school=School work","title.cust.games=Games","title.cat.docs=My papers","folder.0=$(& $e "$env:PUBLIC\Documents")","pin.0=cust.school|$(& $e $f)","rule.0=cust.games|*.lnk","sort.cat.docs=size","fcolor.cust.school=FF5FA2","col.cust.games=1","wsize.calendar=large","wstyle.clock=glass","zoom.notes=120","group.0=cat.docs,cat.images",
      "pos.cust.school=60,80,372,220","pos.cust.games=60,330,372,40","pos.cat.docs=460,80,372,260","pos.clock=1450,60,330,150","pos.notes=1040,60,300,260","pos.todo=1100,400,300,260") -join "`r`n")
    # the old one opens it, saves it its own way, and keeps running
    $o = Start-Process $exe -PassThru -ArgumentList "--startup"; Start-Sleep 14; Shot "m1-before-$from"; Start-Process $exe -ArgumentList "--exit" -Wait; Start-Sleep 2; Get-Process GlassDesk -ErrorAction SilentlyContinue | Stop-Process -Force
    $before = @(& $read "$data\settings.ini"); $o = Start-Process $exe -PassThru -ArgumentList "--startup"; Start-Sleep 25; $o.Refresh(); $mem = $o.PrivateMemorySize64 / 1MB
    # what "Update now" does
    $m = Start-Process msiexec -ArgumentList "/i", "`"$new`"", "/passive", "/norestart", "/l*v", "out\install-$from.log" -Wait -PassThru; Start-Sleep 14
    $p = Get-Process GlassDesk -ErrorAction SilentlyContinue; & $note "code $($m.ExitCode), program $((Get-Item $exe).VersionInfo.FileVersion), running: $(@($p).Count), listed: $((& $listed) -join ', '), starts with Windows: $(Test-Path $lnk), config file left: $(Test-Path "$exe.config")"
    if (@($p).Count -ne 1 -or (Get-Item $exe).VersionInfo.FileVersion -notlike "$ver*" -or @(& $listed).Count -ne 1) { & $wrong "The update from $from didn't end with one new GlassDesk." }; Shot "m2-popup-$from"
    if ($p) { $w = [U]::Windows($p[0].Id); $w | Write-Host; if (-not ($w | Where-Object { $_ -like "GlassDesk is now made in Rust*" })) { & $wrong "No window about the move." }; foreach ($t in "School work", "Games", "Documents", "Clock", "Calendar", "To-do", "Notes") { if (-not ($w | Where-Object { $_ -like "$t|*" })) { & $note "not a window of its own: $t" } } }
    # no widget may lie on another one that it didn't lie on before
    $b = @(); foreach ($q in $w) { $z = $q.Split("|"); if ($z[0] -in "Clock", "Calendar", "To-do", "Notes", "Countdown", "Network", "Focus timer", "Clipboard", "Water") { $b += ,$z } }; foreach ($x in $b) { foreach ($y in $b) { if ($x[0] -lt $y[0] -and [int]$x[1] + 44 -lt [int]$y[3] -and [int]$y[1] + 44 -lt [int]$x[3] -and [int]$x[2] + 44 -lt [int]$y[4] -and [int]$y[2] + 44 -lt [int]$x[4]) { & $wrong "$($x[0]) and $($y[0]) lie on each other." } } }; if ($w | Where-Object { $_ -like "Clipboard|*" }) { & $wrong "A widget came along that wasn't there." }
    # nothing that belongs to panels and widgets may be different
    $after = @{}; (& $read "$data\settings.ini") | ForEach-Object { $k, $v = $_.Split("=", 2); $after[$k] = $v }; $lost = 0; $n = 0
    foreach ($l in $before) { $k, $v = $l.Split("=", 2); if ($k -match "^(cat|custom|title|folder|pin|rule|sort|fcolor|ficon|fauto|col|wsize|zoom|group|pos|lay|dock|dockenv|dockfence|mywidget)\." -or $k -match "^(Show|Todo|Notes|Countdown|Weather|Photo|Calendar|GitHub|Focus|Break|Clock)") { $n++; if ($after[$k] -ne $v) { $lost++; if ($k -notmatch "^(pos|lay)\.|^ShowClip") { & $wrong "$k is different." }; & $note "  changed: $k  was '$v'  is '$($after[$k])'" } } }
    & $note "$n settings of panels and widgets, $lost different"; $c = "$data\backups\before-3.7"
    foreach ($q in "$data\widgets\wmine1.glasswidget", "$data\widgets\wmine1.data", "$c\settings.ini", "$c\widgets\wmine1.glasswidget") { if (-not (Test-Path $q)) { & $wrong "$q isn't there." } }; if (Compare-Object $before (& $read "$c\settings.ini")) { & $note "the copy has what the old one saved last" }
    [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 2; Shot "m3-after-$from"; Start-Sleep 15; $p = Get-Process GlassDesk; $p.Refresh(); & $note ("memory: {0:n1} MB before, {1:n1} MB now" -f $mem, ($p.PrivateMemorySize64 / 1MB))
    # a second start: no window about the move any more
    Start-Process $exe -ArgumentList "--exit" -Wait; Start-Sleep 1; if (Get-Process GlassDesk -ErrorAction SilentlyContinue) { & $wrong "It doesn't close when the installer asks." }; Start-Process $exe -ArgumentList "--startup"; Start-Sleep 6; if ([U]::Windows((Get-Process GlassDesk).Id) | Where-Object { $_ -like "GlassDesk is now made in Rust*" }) { & $wrong "The window about the move comes back." }
    $m = Start-Process msiexec -ArgumentList "/x", "`"$new`"", "/qn" -Wait -PassThru; Start-Sleep 3; & $note "uninstalled: code $($m.ExitCode), program there: $(Test-Path $exe), running: $([bool](Get-Process GlassDesk -ErrorAction SilentlyContinue)), shortcut: $(Test-Path $lnk), settings kept: $(Test-Path "$data\settings.ini")"
  }
  # someone from a test version: its folder is newer, so its things count
  & $note "--- from a test version"; $t = "$env:APPDATA\GlassDesk Rust"; New-Item -ItemType Directory -Force "$t\widgets" | Out-Null; $old = @($before); & $put "$data\settings.ini" $old; Remove-Item -Recurse -Force "$data\backups" -ErrorAction SilentlyContinue; Start-Sleep 2
  & $put "$t\settings.ini" (($old -replace "^NotesText=.*", "NotesText=From the test version") + "mywidget.wmine2=1"); Copy-Item ..\marketplace\widgets\moon.glasswidget "$t\widgets\wmine2.glasswidget"; Copy-Item $env:WINDIR\System32\notepad.exe out\x.exe; & $put (Join-Path ([Environment]::GetFolderPath("Startup")) "GlassDesk Rust.lnk") "x"
  Start-Process msiexec -ArgumentList "/i", "`"$new`"", "/passive" -Wait; Start-Sleep 12; Shot "m4-from-test"
  & $note "notes: $((Select-String -Path "$data\settings.ini" -Pattern '^NotesText=(.*)').Matches[0].Groups[1].Value), its widget: $(Test-Path "$data\widgets\wmine2.glasswidget"), the C# one's widget: $(Test-Path "$data\widgets\wmine1.glasswidget"), old shortcut: $(Test-Path (Join-Path ([Environment]::GetFolderPath("Startup")) "GlassDesk Rust.lnk")), shortcut: $(Test-Path $lnk)"
  if (Test-Path "$data\error.log") { Get-Content "$data\error.log"; & $wrong "There is an error log." }
  Start-Process msiexec -ArgumentList "/x", "`"$new`"", "/qn" -Wait; Remove-Item out\x.exe
  # from the first Rust version: everything stays, and a window shows what's new, once
  & $note "--- from 3.7.1"; Get-Process GlassDesk* -ErrorAction SilentlyContinue | Stop-Process -Force; Remove-Item -Recurse -Force $data, old -ErrorAction SilentlyContinue; gh release download v3.7_Windows -R Stapc-svg/GlassDesk --pattern "GlassDesk-Setup-3.7.1.msi" --dir old --clobber
  Start-Process msiexec -ArgumentList "/i", "`"$((Get-ChildItem old\*.msi | Select-Object -First 1).FullName)`"", "/qn" -Wait; Start-Sleep 8; [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 1; Start-Process $exe -ArgumentList "--exit" -Wait; Start-Sleep 2
  New-Item -ItemType Directory -Force "$data\widgets" | Out-Null; Copy-Item ..\marketplace\widgets\water.glasswidget "$data\widgets\wmine1.glasswidget"; [IO.File]::WriteAllText("$data\widgets\wmine1.data", '{"n":5}'); $l = @(& $read "$data\settings.ini") | Where-Object { $_ -notmatch "^(ShowNotes|NotesText|mywidget)" }; & $put "$data\settings.ini" ($l + "ShowNotes=1" + "NotesText=Still here" + "mywidget.wmine1=1")
  Start-Process $exe; Start-Sleep 9; Shot "m5-with-3.7.1"; $before = @(& $read "$data\settings.ini"); $m = Start-Process msiexec -ArgumentList "/i", "`"$new`"", "/passive", "/norestart" -Wait -PassThru; Start-Sleep 14; $p = @(Get-Process GlassDesk -ErrorAction SilentlyContinue)
  & $note "code $($m.ExitCode), program $((Get-Item $exe).VersionInfo.FileVersion), running: $($p.Count), listed: $((& $listed) -join ', ')"; if ($p.Count -ne 1 -or @(& $listed).Count -ne 1) { & $wrong "The update from 3.7.1 didn't end with one new GlassDesk." }; Shot "m6-new"
  $w = [U]::Windows($p[0].Id); $w | Write-Host; if (-not ($w | Where-Object { $_ -like "What's new|*" })) { & $wrong "No window with what's new." }; if (-not ($w | Where-Object { $_ -like "Water|*" })) { & $wrong "The own widget is gone." }
  $after = @{}; (& $read "$data\settings.ini") | ForEach-Object { $k, $v = $_.Split("=", 2); $after[$k] = $v }; foreach ($l in $before) { $k, $v = $l.Split("=", 2); if ($after[$k] -ne $v) { & $note "  changed: $k was '$v', is '$($after[$k])'" } }; & $note "the widget remembers: $(Get-Content "$data\widgets\wmine1.data" -Raw)"
  Start-Process $exe -ArgumentList "--exit" -Wait; Start-Sleep 1; Start-Process $exe; Start-Sleep 7; if ([U]::Windows((Get-Process GlassDesk).Id) | Where-Object { $_ -like "What's new|*" }) { & $wrong "The window with what's new comes back." }
  if (Test-Path "$data\error.log") { Get-Content "$data\error.log"; & $wrong "There is an error log." }; Start-Process msiexec -ArgumentList "/x", "`"$new`"", "/qn" -Wait; $env:GLASSDESK_HOME = $keephome
}
if ((git log -1 --format=%s) -like "*move test*") { Moving; exit 0 }

# a day like the ones people have: settings from the other version, windows as large as the screen, widgets you can click, the dock, notifications
function Daily {
  (New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 2; Remove-Item home\error.log, home\frames.txt, home\notes.txt -ErrorAction SilentlyContinue
  $note = { param($t) $t | Tee-Object -Append out\numbers.txt }; $wrong = { param($t) Write-Host "::warning::$t"; "WRONG: $t" | Tee-Object -Append out\numbers.txt }
  # an icon pack that only the other version has
  New-Item -ItemType Directory -Force GlassDesk\icons\Test | Out-Null; $i = New-Object Drawing.Bitmap 256, 256; $g = [Drawing.Graphics]::FromImage($i); $g.Clear([Drawing.Color]::Transparent); $g.FillEllipse([Drawing.Brushes]::OrangeRed, 8, 8, 240, 240); $i.Save((Join-Path (Resolve-Path GlassDesk\icons\Test).Path "Notepad.png")); $g.Dispose(); $i.Dispose()
  $win = $env:WINDIR.Replace('\', '\\'); $me = $env:USERPROFILE.Replace('\', '\\')
  $store = Get-ChildItem "$env:ProgramFiles\WindowsApps" -Directory -ErrorAction SilentlyContinue | Select-Object -First 40 -ExpandProperty Name; & $note "store apps here: $($store -join ', ')"
  Set-Content home\settings.ini (("MovedToRust=1","ShowFences=1","HideDesktopIcons=0","Theme=Dark","Clock24=1","MarketTerms=2","MenuBarOn=1","MenuBarHeight=24","DockOn=1","DockShow=smart","DockReserve=1","DockTaskbar=hide","DockIcon=40","DockMag=150","DockAppSize=70","DockStartSize=65","DockWidgetSize=70","DockIconPack=Test","DockLiteBusy=1","DockLiteCpu=1","DockLiteRam=1","DockStackView=fan","WeatherCity=kiryat yam","WeatherPlace=Qiryat Yam, Israel","WeatherLat=31.60998","WeatherLon=34.76422","ShowQuick=1","ShowTodo=1","ShowGitHub=1","GitHubUser=Stapc-svg","WidgetPanelShows=clock,calendar,todo,github",
    "dock.0=start||Start","dock.1=app|$win\\explorer.exe|File Explorer","dock.2=app|$win\\System32\\notepad.exe|Notepad","dock.3=app|$win\\System32\\charmap.exe|Characters","dock.4=fence|cat.docs|Documents","dock.5=fence|cat.apps|Apps","dock.6=folder|$me\\Pictures|Pictures","dock.7=folder|$win\\Web\\Wallpaper\\Windows|Wallpapers","dock.8=widget|clock|Clock","dock.9=trash||Recycle Bin") -join "`r`n")
  $env:GLASSDESK_DO = ""; $script:p = Start-Process target\release\glassdesk.exe -PassThru; Start-Sleep 14; Shot "da-desktop"
  if ([U]::IconsShown()) { & $wrong "Windows' own icons are still there." }; [U]::ShowIcons(); Start-Sleep 5; if ([U]::IconsShown()) { & $wrong "Windows' own icons came back and stayed." }
  # the dock: the mouse over it, away again, an icon taken to another place
  $dk = Place "GlassDesk Dock"; $mid = [int](($dk[0] + $dk[2]) / 2); foreach ($x in -200..200) { if ($x % 5 -eq 0) { [U]::Move($mid + $x, $dk[3] - 36) } }; Shot "db-dock" @(($dk[0] - 40), ($dk[1] - 40), ($dk[2] + 40), $dk[3]); [U]::Move(960, 400); Start-Sleep 1
  $dk = Place "GlassDesk Dock"; Shot "dc-dock-quiet" @(($dk[0] - 40), ($dk[1] - 40), ($dk[2] + 40), $dk[3])
  # a widget you can click: moving it doesn't click it, and a click still works
  $w = Place "To-do"; $x = $w[0] + 60; $y = $w[1] + 88; [U]::Move($x, $y); Start-Sleep -Milliseconds 300; [U]::Down(); foreach ($k in 1..20) { [U]::Move($x - $k * 12, $y + $k * 4) }; [U]::Up(); Start-Sleep 1
  $v = Place "To-do"; & $note "to-do moved from $($w -join ',') to $($v -join ',')"; if ([Math]::Abs($v[0] - $w[0]) -lt 100) { & $wrong "A widget with things to click can't be moved." }
  if (Select-String -Path home\settings.ini -Pattern "^TodoText=\[x\]" -Quiet) { & $wrong "Moving a widget clicked it." }; [U]::Click($v[0] + 60, $v[1] + 88); Start-Sleep 6; if (-not (Select-String -Path home\settings.ini -Pattern "^TodoText=\[x\]" -Quiet)) { & $wrong "A click in a widget does nothing." }
  # the other version kept the place of another Kiryat
  $lat = (Select-String -Path home\settings.ini -Pattern "^WeatherLat=(.*)").Matches[0].Groups[1].Value; & $note "Kiryat Yam is at $lat now"; if (-not $lat.StartsWith("32.8")) { & $wrong "The weather is still for the wrong city." }
  # windows as large as the screen, and going from one to the other
  Start-Process explorer.exe $env:PUBLIC; $np = Get-Process notepad -ErrorAction SilentlyContinue | Select-Object -First 1; if (-not $np) { $np = Start-Process notepad -PassThru }; Start-Sleep 4; $np.Refresh()
  [U]::ShowWindow($np.MainWindowHandle, 3) | Out-Null; [U]::SetForegroundWindow($np.MainWindowHandle) | Out-Null; Start-Sleep 4; Shot "dd-maximized"
  $away = 0; $all = 0; foreach ($k in 1..6) {
    [U]::SetForegroundWindow($np.MainWindowHandle) | Out-Null; foreach ($q in 1..12) { $all++; if (-not ([U]::Windows($p.Id) | Where-Object { $_.StartsWith("GlassDesk top bar|") })) { $away++ }; Start-Sleep -Milliseconds 90 }
    [U]::Click(700, 1000); [System.Windows.Forms.SendKeys]::SendWait("%{ESC}"); foreach ($q in 1..8) { $all++; if (-not ([U]::Windows($p.Id) | Where-Object { $_.StartsWith("GlassDesk top bar|") })) { $away++ }; Start-Sleep -Milliseconds 90 }
  }
  & $note "the top bar was away in $away of $all looks"; if ($away) { & $wrong "The top bar went away while changing windows." }; Start-Sleep 2; Shot "de-other-window"
  # a real full screen: there it has to go
  $edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"; if (Test-Path $edge) { $e = Start-Process $edge "--start-fullscreen --no-first-run --user-data-dir=$env:TEMP\e about:blank" -PassThru; Start-Sleep 12; $on = [bool]([U]::Windows($p.Id) | Where-Object { $_ -like "GlassDesk top bar|*" }); & $note "the top bar over a browser in full screen: $on"; Shot "df-fullscreen"; Get-Process msedge -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $edge } | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep 3 }
  (New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 3
  # a folder fans out, with real pictures
  $dk = Place "GlassDesk Dock"; foreach ($q in 0..16) { [U]::Click([int]($dk[0] + ($dk[2] - $dk[0]) * (0.35 + $q * 0.03)), $dk[3] - 34); if ([U]::Windows($p.Id) | Where-Object { $_.StartsWith("Files|") }) { break } }; Start-Sleep 3; Shot "dg-fan"; [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 1
  # two notifications, the panel at the right, and clearing them
  $toast = '[void][Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime]; [void][Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime]; foreach ($t in @("Lunch on Friday?", "Are you free around one? The new place near the office finally opened."), @("Backup finished", "Everything is safe.")) { $x = New-Object Windows.Data.Xml.Dom.XmlDocument; $x.LoadXml("<toast><visual><binding template=''ToastGeneric''><text>$($t[0])</text><text>$($t[1])</text></binding></visual></toast>"); [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier("{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe").Show((New-Object Windows.UI.Notifications.ToastNotification $x)); Start-Sleep 1 }'
  try { powershell.exe -NoProfile -Command $toast 2>&1 | Out-String | Write-Host } catch { Write-Host $_ }; Start-Sleep 3; [U]::Click(1850, 10); Start-Sleep 4; Shot "dh-notifications"
  # this Windows starts with "no" for everyone: this does what the switch in its settings does
  foreach ($k in "HKLM", "HKCU") { $q = "${k}:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\userNotificationListener"; & $note "$k may read notifications: $((Get-ItemProperty $q -ErrorAction SilentlyContinue).Value) $((Get-ItemProperty "$q\NonPackaged" -ErrorAction SilentlyContinue).Value)"; try { New-Item -Force $q | Out-Null; Set-ItemProperty $q Value Allow; New-Item -Force "$q\NonPackaged" | Out-Null; Set-ItemProperty "$q\NonPackaged" Value Allow } catch { Write-Host $_ } }
  Start-Sleep 4; Shot "dh2-allowed"
  $s = [U]::Windows($p.Id) | Where-Object { $_.StartsWith("Your widgets|") }; & $note "the panel: $s"; if ($s) { $q = $s.Split("|"); $z = ([int]$q[3] - [int]$q[1]) / 404.0; [U]::Click([int]([int]$q[1] + 329 * $z), [int]([int]$q[2] + 107 * $z)); Start-Sleep 3; Shot "di-cleared" }; if (Test-Path home\notes.txt) { & $note "what Windows said about notifications:"; Get-Content home\notes.txt | Select-Object -First 12 | Tee-Object -Append out\numbers.txt }
  [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 1; if (Test-Path home\frames.txt) { & $note "how the dock moved:"; Get-Content home\frames.txt | Select-Object -Last 30 | Tee-Object -Append out\numbers.txt }
  # the dock's page in the settings: it stays in sight over a window, and the page changes it
  Stop-Process -Id $p.Id; Start-Sleep 1; $env:GLASSDESK_DO = "gd:settings 4"; $script:p = Start-Process target\release\glassdesk.exe -PassThru; Start-Sleep 11; $env:GLASSDESK_DO = ""; Shot "dj-dock-settings"
  $w = Place "GlassDesk settings"; if (-not ([U]::Windows($p.Id) | Where-Object { $_.StartsWith("GlassDesk Dock|") })) { & $wrong "The dock hides while you change it." }
  [U]::Move($w[0] + 600, $w[1] + 500); foreach ($q in 1..60) { [U]::Wheel(-120) }; Start-Sleep 1; Shot "dk-dock-settings-end"
  [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); [System.Windows.Forms.SendKeys]::SendWait("edge of the screen"); Start-Sleep 1; [U]::Click($w[0] + 600, $w[1] + 215); Start-Sleep 3; Shot "dl-left"
  if (-not (Select-String -Path home\settings.ini -Pattern "^DockEdge=left" -Quiet)) { Start-Sleep 5 }; if (-not (Select-String -Path home\settings.ini -Pattern "^DockEdge=left" -Quiet)) { & $wrong "The picture for the left edge does nothing." }
  if ($p.HasExited) { & $wrong "It closed by itself with code $($p.ExitCode)." } else { Stop-Process -Id $p.Id }; if (Test-Path home\error.log) { Get-Content home\error.log; & $wrong "There is an error log." }; Start-Sleep 2
}
if ((git log -1 --format=%s) -like "*daily test*") { Daily; exit 0 }
# the pictures in the README
if ((git log -1 --format=%s) -like "*readme photos*") { . .\photos.ps1; exit 0 }
if ((git log -1 --format=%s) -like "*live photos*") { . .\live.ps1; exit 0 }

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
$startup = Join-Path ([Environment]::GetFolderPath("Startup")) "GlassDesk.lnk"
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
Daily
$env:GLASSDESK_DO = ""; Set-Content home\settings.ini $keep

Moving
exit 0
