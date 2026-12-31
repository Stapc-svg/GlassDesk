# For photos.ps1 and live.ps1: a tidy desktop with files of our own on a real Windows, and a recorder for pictures and films. They leave through the log.
$ErrorActionPreference = "Continue"
Add-Type -ReferencedAssemblies System.Drawing, System.Drawing.Common, System.Drawing.Primitives, System.Collections, System.Threading, System.Threading.Thread, System.Runtime, System.Runtime.InteropServices, System.Linq, System.Private.Windows.Core, System.Private.Windows.GdiPlus -IgnoreWarnings @"
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Imaging; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Threading;
public static class Rec {
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(uint a, uint b, string c, uint d);
  public static void Wall(string f) { SystemParametersInfo(20, 0, f, 3); }
  static volatile bool on; static Thread t; public static List<byte[]> All = new List<byte[]>(); public static double Seconds;
  [StructLayout(LayoutKind.Sequential)] struct CI { public int size, flags; public IntPtr h; public int x, y; } [StructLayout(LayoutKind.Sequential)] struct II { public int icon, x, y; public IntPtr mask, color; } [StructLayout(LayoutKind.Sequential)] struct PT { public int x, y; }
  [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CI c); [DllImport("user32.dll")] static extern bool GetCursorPos(out PT p); [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h, out II i); [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr m, IntPtr id); [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr i, int w, int h, int step, IntPtr brush, int how); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
  /* the mouse isn't in a picture of the screen, so it's drawn into it where it is */
  static void Mouse(Graphics g, int x, int y) { var c = new CI(); c.size = Marshal.SizeOf(typeof(CI)); GetCursorInfo(ref c); PT p; GetCursorPos(out p); IntPtr h = c.h != IntPtr.Zero ? c.h : LoadCursor(IntPtr.Zero, new IntPtr(32512)); II i; if (!GetIconInfo(h, out i)) return; var dc = g.GetHdc(); DrawIconEx(dc, p.x - x - i.x, p.y - y - i.y, h, 0, 0, 0, IntPtr.Zero, 3); g.ReleaseHdc(dc); if (i.mask != IntPtr.Zero) DeleteObject(i.mask); if (i.color != IntPtr.Zero) DeleteObject(i.color); }
  public static bool Pointer;
  public static byte[] Take(int x, int y, int w, int h, long q) { using (var b = new Bitmap(w, h)) { using (var g = Graphics.FromImage(b)) { g.CopyFromScreen(x, y, 0, 0, b.Size); if (Pointer) Mouse(g, x, y); } var m = new MemoryStream(); var p = new EncoderParameters(1); p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, q); b.Save(m, ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg"), p); return m.ToArray(); } }
  public static void Start(int x, int y, int w, int h, int fps) { All.Clear(); on = true; Pointer = true; t = new Thread(() => { var s = System.Diagnostics.Stopwatch.StartNew(); int n = 0; while (on) { All.Add(Take(x, y, w, h, 88)); n++; int left = (int)(n * 1000.0 / fps - s.ElapsedMilliseconds); if (left > 0) Thread.Sleep(left); } Seconds = s.Elapsed.TotalSeconds; }); t.Start(); }
  public static void Stop() { on = false; t.Join(); Pointer = false; }
}
"@
if (-not ("Rec" -as [type])) { throw "The recorder does not compile." }
function Send($name, [byte[]]$b) { $t = [Convert]::ToBase64String($b); Write-Host "::group::Picture $name"; for ($k = 0; $k -lt $t.Length; $k += 8000) { Write-Host "PIC $name $($t.Substring($k, [Math]::Min(8000, $t.Length - $k)))" }; Write-Host "::endgroup::" }
function Snap($name) { [Rec2]::Clean($p.Id); Start-Sleep 3; Send $name ([Rec]::Take(0, 0, 1920, 1080, 94)) }
function Film($name) { [Rec]::Stop(); Write-Host "FILM $name $([Rec]::All.Count) pictures in $([Rec]::Seconds) seconds"; $n = 0; foreach ($b in [Rec]::All) { Send ("{0}-{1:d3}" -f $name, $n) $b; $n++ } }
function Glide($x0, $y0, $x1, $y1, $ms) { $n = [int]($ms / 16); $s = [Diagnostics.Stopwatch]::StartNew(); while ($s.ElapsedMilliseconds -lt $ms) { $q = $s.ElapsedMilliseconds / $ms; $q = $q * $q * (3 - 2 * $q); [Rec2]::Go([int]($x0 + ($x1 - $x0) * $q), [int]($y0 + ($y1 - $y0) * $q)); Start-Sleep -Milliseconds 8 } }
Add-Type 'using System; using System.Runtime.InteropServices; public static class Rec2 { delegate bool P(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumWindows(P p, IntPtr l); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint id); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int n); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder b, int n);
  /* the windows of the machine itself (its console, messages) out of the picture */ public static void Clean(int keep) { EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); var c = new System.Text.StringBuilder(100); GetClassName(h, c, 100); string k = c.ToString(); if (p != keep && IsWindowVisible(h) && k != "Progman" && k != "WorkerW" && !k.StartsWith("Shell_")) ShowWindow(h, 0); return true; }, IntPtr.Zero); }
  [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, int d, IntPtr e); public static void Go(int x, int y) { SetCursorPos(x, y); mouse_event(1, 0, 0, 0, IntPtr.Zero); } }'

# a tidy desktop with files of our own, and a wallpaper of our own
foreach ($d in $desk, "$env:PUBLIC\Desktop") { Get-ChildItem $d -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue }
$wall = (Resolve-Path ..\docs\tools\wallpaper.jpg).Path; [Rec]::Wall($wall)
foreach ($f in "Budget 2027.txt", "Ideas.txt", "Trip plan.pdf", "Invoice 1042.pdf", "Packing list.txt", "Recipes.pdf") { Set-Content (Join-Path $desk $f) "GlassDesk" }
foreach ($f in "Projects", "School", "Travel") { New-Item -ItemType Directory -Force (Join-Path $desk $f) | Out-Null }
foreach ($f in "holiday.mp4", "podcast.mp3") { Set-Content (Join-Path $desk $f) "GlassDesk" }
$pics = "$env:USERPROFILE\Pictures"; Get-ChildItem $pics -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue; $src = [Drawing.Image]::FromFile($wall)
$parts = @(@("Sunset", 760, 330), @("Hills", 80, 560), @("Evening sky", 100, 60), @("Morning", 1180, 440), @("Mountains", 700, 640), @("Last light", 1250, 700)); $k = 0
foreach ($q in $parts) { $i = New-Object Drawing.Bitmap 640, 420; $g = [Drawing.Graphics]::FromImage($i); $g.DrawImage($src, (New-Object Drawing.Rectangle 0, 0, 640, 420), (New-Object Drawing.Rectangle $q[1], $q[2], 560, 368), [Drawing.GraphicsUnit]::Pixel); foreach ($to in @("$pics\$($q[0]).png") + $(if ($k -lt 3) { Join-Path $desk "$($q[0]).png" })) { $i.Save($to) }; $g.Dispose(); $i.Dispose(); $k++ }
# small pictures of photos instead of icons, as on every Windows at home
Set-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced IconsOnly 0; Stop-Process -Name explorer -Force; Start-Sleep 6; if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer; Start-Sleep 5 }; [Rec2]::Clean(0); Start-Sleep 2

$win = $env:WINDIR.Replace('\', '\\'); $me = $env:USERPROFILE.Replace('\', '\\')
$base = "MovedToRust=1", "StartupV2=1", "OneLook=1", "ShowFences=1", "HideDesktopIcons=1", "HideEmptyFences=1", "Clock24=1", "MarketTerms=2", "AutoUpdate=0", "MenuBarOn=1", "DockOn=1", "DockShow=always", "DockTaskbar=hide", "DockIcon=48", "DockMag=170", "DockStackView=fan", "DockLiteBusy=0", "DockLiteCpu=0", "DockLiteRam=0", "WeatherCity=Lisbon", "WeatherPlace=Lisbon, Portugal", "WeatherLat=38.7167", "WeatherLon=-9.1333",
  "TodoText=[ ] Book the train\n[ ] Water the plants\n[x] Call Dana", "NotesText=Weekend trip\n- Pack the tent\n- Ask Tom about the car", "CountdownTitle=Lisbon", "CountdownDate=2027-05-01",
  "dock.0=start||Start", "dock.1=app|$win\\explorer.exe|File Explorer", "dock.2=app|$win\\System32\\notepad.exe|Notepad", "dock.3=app|$win\\System32\\mspaint.exe|Paint", "dock.4=app|$win\\System32\\charmap.exe|Characters", "dock.5=fence|cat.docs|Documents", "dock.6=folder|$me\\Pictures|Pictures", "dock.7=widget|clock|Clock", "dock.8=widget|date|Calendar", "dock.9=trash||Recycle Bin"
$full = "ShowClock=1", "ShowCalendar=1", "ShowWeather=1", "ShowTodo=1", "ShowSystem=1", "ShowNotes=0", "ShowNetwork=0", "ShowCountdown=1", "pos.clock=1580,44,320,150", "pos.calendar=1580,214,320,356", "pos.system=1580,590,320,254", "pos.weather=1240,44,320,322", "pos.todo=1240,386,320,212", "pos.countdown=1240,618,320,132"
function Open-It($lines, $do, $wait = 14) {
  if ($script:p -and -not $script:p.HasExited) { Stop-Process -Id $script:p.Id; Start-Sleep 2 }; [IO.File]::WriteAllText("$env:GLASSDESK_HOME\settings.ini", ($lines -join "`r`n")); Remove-Item "$env:GLASSDESK_HOME\unsaved-*.txt" -ErrorAction SilentlyContinue; $env:GLASSDESK_DO = $do; [Rec2]::Go(960, 330)
  $script:p = Start-Process target\release\glassdesk.exe -PassThru; Start-Sleep $wait; $env:GLASSDESK_DO = ""
}
