// GlassDesk - settings stored as a tiny text file in %AppData%\GlassDesk\settings.ini
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace GlassDesk
{
    internal class Settings
    {
        // General
        public bool StartWithWindows = true;
        public bool Hotkey = true;               // Ctrl + Alt + G shows / hides everything
        public bool LockPositions = false;
        public bool KeepBehindWindows = true;
        public bool SingleClickOpen = false;
        public bool Stacks = true;
        public bool WallAccent = false;            // take the accent color from the wallpaper
        /// <summary>Each widget's look: "card" (macOS-style cards, the default since 3.5), "mac" (liquid glass) or "glass".</summary>
        public Dictionary<string, string> WidgetStyles = new Dictionary<string, string>();
        public string StyleOf(string id) { string v; return WidgetStyles.TryGetValue(id, out v) ? v : id == "clock" && ClockStyle == "mine" ? "glass" : "card"; }      // your own clock photos stay after the update
        public bool ShowDay = true, ShowClip = true, AllDrives = true; public string CalendarIcs = ""; public List<string> CalendarFeeds { get { var l = new List<string>(); foreach (var x in (CalendarIcs ?? "").Split(' ')) if (x.Trim().Length > 0) l.Add(x.Trim()); return l; } }                // the "Today" progress rings widget                 // 4+ files of the same type in a fence become one stack
        public bool PerDisplayLayouts = true;      // remember a layout for each monitor setup
        public string DisplayKey = "";             // the monitor setup the current layout belongs to
        public Dictionary<string, Dictionary<string, Rectangle>> Layouts = new Dictionary<string, Dictionary<string, Rectangle>>();
        public List<List<string>> Groups = new List<List<string>>();   // widget groups; the first id is the one showing

        // Appearance
        public string Look = "glassdesk";        // theme from the gallery (see Themes in Extras.cs)
        public string Theme = "Auto";            // Auto | Dark | Light
        public Color Accent = Color.FromArgb(124, 156, 255);
        public bool Blur = true;                 // kept for older settings files; GlassStyle decides
        public string LiquidKind = "clear";      // liquid glass: "regular" (a little frosted, easier to read) or "clear"
        public string GlassStyle = "frosted";    // frosted | blur | clear
        public bool GlassOn { get { return GlassStyle != "clear" && GlassStyle != "transparent" && GlassStyle != "liquid"; } }
        public int Opacity = 30;                 // 5..95 (%) tint over the glass
        public int Radius = 16;                  // 0..28 px
        public int UiScale = 100;                // 80..150 (%)

        // Widgets
        public bool ShowClock = true, ShowSeconds = false, Clock24 = true;
        public string ClockStyle = "photo";     // photo / mine (your own photos) / drawn / off
        public string ClockPhotos = "";         // the folder of your own clock photos
        public string Language = "auto";      // auto = the Windows display language   // photo, drawn or off
        public bool ShowSystem = true, ShowCalendar = true, ShowNotes = true;
        public string NotesText = "Double-click to write a note.\n\n- Tidy desktop\n- Try the settings (tray icon)";
        public bool ShowWeather = true, WeatherF = false, WeatherScene = true;
        public string WeatherCity = "", WeatherPlace = "";          // what you typed / what Open-Meteo found
        public double WeatherLat = double.NaN, WeatherLon = double.NaN;
        public bool ShowTodo = true;
        public string TodoText = "[ ] Try dragging an icon to another fence\n[ ] Make a rule in Settings > Organizer\n[x] Install GlassDesk";
        public bool ShowPhotos = false;
        public bool ShowCountdown = true, ShowQuote = true, ShowMusic = true;
        public string LastSong = "", LastArtist = "";   // the music widget shows these when nothing is playing
        public bool ShowGitHub = true, ShowNetwork = true, ShowFocus = true; public string GitHubUser = ""; public int FocusMinutes = 25, BreakMinutes = 5;
        public string CountdownTitle = "", CountdownDate = "";      // date as yyyy-MM-dd
        public bool WallpaperOn = false;
        public string WallpaperFolder = "";
        public int WallpaperMinutes = 30;
        public bool AutoBackup = true;
        public Dictionary<string, string> FenceColor = new Dictionary<string, string>();   // fence id -> RRGGBB
        public Dictionary<string, string> FenceIcons = new Dictionary<string, string>();   // fence id -> small | medium | large
        public HashSet<string> AutoHide = new HashSet<string>();                           // fences that roll up until hovered
        public string PhotoFolder = "";
        public int PhotoMinutes = 10;

        // Organizer
        public bool ShowFences = false, HideEmptyFences = true, HideDesktopIcons = false;     // (3.5.1) new installs start with only the widgets; the fences and the dock are one click away
        public Dictionary<string, bool> Categories = new Dictionary<string, bool>();
        public List<string> FolderFences = new List<string>();
        public List<string> CustomFences = new List<string>();     // ids of fences you made yourself
        public Dictionary<string, string> Pins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // item path -> fence id
        public List<string[]> Rules = new List<string[]>();          // { name pattern, fence id }, first match wins
        public Dictionary<string, string> Sort = new Dictionary<string, string>();   // fence id -> name | type | date | size
        public bool SearchHotkey = true;                              // Ctrl + Alt + F
        // 2.2
        public bool ShowQuick = true, ShowGame = false;
        public bool DoubleClickHide = true;                           // double-click the desktop to hide everything
        public bool PeekHotkey = true;                                // Ctrl + Alt + Space
        public bool SmartCleanup = false;                             // suggest tidying old files (nothing moves without you)
        public bool CleanShots = true, CleanInstallers = true, CleanDesktop = true, CleanBig = true;
        public string CleanLastAsk = "";                              // yyyy-MM-dd of the last reminder
        // 2.3: the dock
        public bool DockOn = false;                                   // (3.5.1) off on new installs; people who update keep what they had
        public int MarketTerms = 0;                                   // (3.5.1) the version of the marketplace terms you agreed to
        public bool DockAsked = true;
        public string DockEdge = "bottom";                            // bottom | left | right
        public string DockShow = "smart";                             // always | smart (hide when a window needs the space) | auto
        public bool DockReserve = true;                               // "always": keep its space free of windows
        public int DockIcon = 48;                                     // icon size in px (at 100%)
        public int DockMag = 150;                                     // how big icons grow under the mouse (100 = not at all)
        public string DockEffect = "magnify";                         // magnify | grow | bounce | none
        public string DockLook = "auto";                              // auto | glass | clear | dark | light | midnight | aurora
        public string DockIconStyle = "default";                      // like macOS: default | dark | clear | tinted
        public string DockIconTint = "#3D8BFF";                       // the color of tinted icons
        public string MenuBarLook = "auto";                           // auto (like the dock) | dark | light | clear | black
        public string MenuBarBattery = "percent";
        public string LaunchpadOrder = "", LaunchpadFolders = "";
        public int ScreenCorners = 0;                                   // (3.2) rounded screen corners, radius in px (0 = off)
        public string WallpaperLight = "", WallpaperDark = "";          // (3.2) wallpaper that follows light / dark mode
        public bool GameBanner = true, CycleKey = true;
        public bool WinKeyLaunchpad = true;
        public string GlassLook = "";                                   // (3.2) one glass look for everything (GlassLooks); "" = your own mix
        public bool RealGlass = true;                                   // (3.2) Windows' blur under every glass surface
        public int GlassAmount = 50;                                    // (3.2) how see-through the panels' glass is (0-100)                             // (3.2) the Windows key opens Launchpad instead of Start                 // (3.2) "Game Mode on" banner; Win + ` cycles the app's windows      // (3.2) your own Launchpad order and folders                       // (3.2) "percent", "icon" or "inside"
        public string MenuBarShows = "app,title,tray,battery,wifi,volume,search,control,date"; // what the top bar shows
        public string MenuBarTrayHidden = "";                         // background apps you took off the top bar (exe names)
        public int MenuBarHeight = 28;                                // px at 100%
        public int DockOpacity = 45;                                  // tint of the glass, 0..100
        public int DockRadius = 22;                                   // corners
        public bool DockBorder = true, DockShine = true, DockLabels = true, DockDots = true, DockRunning = true, DockPreviews = true, DockLocked = false;
        public bool DockHideTaskbar = false;                          // (2.3.0) kept for old settings files; DockTaskbar decides
        bool taskbarV32;
        public string DockTaskbar = "hide";                          // the Windows taskbar while the dock is on: autohide | hide | keep
        public bool DockPinsImported = false;
        public bool DockRealBlur = true;
        public bool DockLiteGames = true;
        public bool DockLiteBusy = true;                              // the PC is busy (CPU and memory high): the same light mode
        public int DockLiteCpu = 30, DockLiteRam = 50;                // what counts as busy, in %
        public bool DockBulge = true;
        public string DockColor = "";                                 // (3.2.6) the dock glass color, "#RRGGBB"; empty = automatic (light or dark)
        public bool DockGpuGlass = false;                              // (3.2) DirectX glass for strong PCs
        public string DockGraphics = "auto";                          // (3.3) auto | directx | standard: who makes the dock's glass
        public bool DockDxCrashed = false;                            // (3.3) DirectX copying crashed once: stay on the normal copy
        public string DockCapture = "screen";                         // (3.3) screen | wallpaper: what the liquid glass bends
        public string DockStackView = "fan";                          // (3.3) fan | grid: how folders and fences open from the dock
        public bool DockMinimized = true;                             // (3.3) minimized windows go into the dock
        public bool DockIconGlow = true;                              // (3.2) dots and the hover glow take each icon's own color
        public string DockTheme = "tahoe";                            // (3.1) tahoe | sequoia | leopard: the look of the dock and the top bar
        public bool LaunchpadOn = true;                               // (3.1) the dock's Start button opens Launchpad (right-click: Windows Start)
        public string HotCorners = "none,none,none,none";            // (3.1) top-left, top-right, bottom-left, bottom-right: none | mission | launchpad | spotlight | desktop | widgets | control
        public string WidgetPanelShows = "clock,calendar,weather,system,music,todo";   // (3.1) the widgets in the panel on the right
        public string DockIconPack = "";                            // "" = your icon folder, "none" = Windows icons, else a folder in GlassDesk\\icons
        public int DockAppSize = 100, DockStartSize = 100, DockWidgetSize = 100;   // % of the dock's size                                 // the glass bulges like a lens under the icon you point at                             // full screen or a game in front: no glass, no animations
        public bool DockTiles = true;
        // 2.4
        public bool SpotlightOn = true;                               // Win + Space opens Spotlight
        public bool MenuBarOn = true;                                 // the bar at the top of the screen (with the dock)
        public bool MenuBarStats = true;                              // (2.4.0) replaced by MenuBarIsland
        public string MenuBarIsland = "notch";                        // notch | pill | off
        public string MenuBarIslandShows = "cpu,ram";                 // what the island shows: cpu, ram, net, music
        public string DockEnv = "Main";                               // which dock (environment) is showing
        public Dictionary<string, List<string>> DockEnvs = new Dictionary<string, List<string>>();   // the other environments' items                                 // every app icon sits on the same rounded glass tile, like on a Mac                              // Windows blurs whatever is behind the dock (windows too), not just the wallpaper
        public string DockIconFolder = "";                            // a folder of PNG icons (an icon pack) matched to apps by name                         // the apps pinned to the taskbar were copied into the dock
        public List<string> DockItems = new List<string>();           // what is in the dock, in order
        public HashSet<string> DockFences = new HashSet<string>();    // fences that live in the dock
        public HashSet<string> MyWidgets = new HashSet<string>();     // (3.4) your own widgets that are on the desktop (design ids)

        // Updates
        public bool AutoUpdate = true;
        public string UpdateRepo = App.DefaultRepo;                   // "owner/repo" on GitHub
        public long LastUpdateCheck = 0;                              // UTC ticks
        public string SkipVersion = "";

        // Performance
        public bool LowPower = false, PauseFullscreen = true, TrimMemory = true;

        // Layout: id -> x,y,w,h  and collapsed fences
        public Dictionary<string, Rectangle> Positions = new Dictionary<string, Rectangle>();
        public Dictionary<string, string> WidgetSizes = new Dictionary<string, string>();   // widget id -> small / medium / large
        public Dictionary<string, int> WidgetZoom = new Dictionary<string, int>();   // widget id -> size in % (60..220)
        public HashSet<string> Collapsed = new HashSet<string>();
        public Dictionary<string, string> Titles = new Dictionary<string, string>();

        public static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GlassDesk"); }
        }
        static string FilePath { get { return Path.Combine(Folder, "settings.ini"); } }

        bool startupV2, iconsV2, glassV2, lookSeen, anyKey, dockOnSeen, dockAskedSeen, dockTaskbarSeen;

        public bool CategoryOn(string key) { bool v; return !Categories.TryGetValue(key, out v) || v; }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim(), v = raw.Substring(eq + 1);
                    try { s.Apply(k, v); } catch { }
                }
            }
            catch { }
            if (!s.startupV2) s.StartWithWindows = true;   // 1.1: run on startup by default
            if (!s.iconsV2) s.HideDesktopIcons = true;     // 1.2: fences replace the Windows desktop icons
            if (!s.glassV2)                                  // 1.4: real frosted glass, with a lighter tint so it shows
            {
                s.GlassStyle = s.Blur ? "frosted" : "clear";
                if (s.Opacity == 55) s.Opacity = 30;
            }
            if (s.GlassStyle != "frosted" && s.GlassStyle != "blur" && s.GlassStyle != "clear" && s.GlassStyle != "transparent" && s.GlassStyle != "liquid") s.GlassStyle = "frosted";
            s.Blur = s.GlassOn;
            if (s.anyKey && !s.lookSeen) s.Look = "classic";   // 1.8: people updating keep the look they had
            if (Themes.Find(s.Look) == null) s.Look = "glassdesk";
            s.DockItems.RemoveAll(x => string.IsNullOrEmpty(x));
            if (!s.dockTaskbarSeen && s.DockHideTaskbar) s.DockTaskbar = "hide";
            if (!s.taskbarV32) { s.taskbarV32 = true; s.DockTaskbar = "hide"; }   // (3.2) 3.1.2 turned hiding off for everyone; back to hidden
            // 2.3: people who update keep their desktop as it was and are asked about the dock once
            if (s.anyKey && !s.dockAskedSeen) { s.DockAsked = false; if (!s.dockOnSeen) s.DockOn = false; }
            return s;
        }

        static bool B(string v) { return v.Trim() == "1"; }
        static int I(string v) { return int.Parse(v.Trim(), CultureInfo.InvariantCulture); }
        static string Esc(string v) { return v.Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n"); }
        static string Unesc(string v)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < v.Length; i++)
            {
                if (v[i] == '\\' && i + 1 < v.Length) { i++; sb.Append(v[i] == 'n' ? '\n' : v[i]); }
                else sb.Append(v[i]);
            }
            return sb.ToString();
        }

        void Apply(string k, string v)
        {
            anyKey = true;
            switch (k)
            {
                case "Look": Look = v.Trim(); lookSeen = true; return;
                case "StartWithWindows": StartWithWindows = B(v); return;
                case "StartupV2": startupV2 = true; return;
                case "IconsV2": iconsV2 = true; return;
                case "Hotkey": Hotkey = B(v); return;
                case "LockPositions": LockPositions = B(v); return;
                case "KeepBehindWindows": KeepBehindWindows = B(v); return;
                case "SingleClickOpen": SingleClickOpen = B(v); return;
                case "Stacks": Stacks = B(v); return;
                case "WallAccent": WallAccent = B(v); return;
                case "ShowDay": ShowDay = B(v); return;
                case "ShowClip": ShowClip = B(v); return;
                case "AllDrives": AllDrives = B(v); return;
                case "CalendarIcs": CalendarIcs = v; return;
                case "PerDisplayLayouts": PerDisplayLayouts = B(v); return;
                case "DisplayKey": DisplayKey = v.Trim(); return;
                case "Theme": Theme = v.Trim(); return;
                case "Accent": Accent = Color.FromArgb(255, Color.FromArgb(int.Parse(v.Trim(), NumberStyles.HexNumber))); return;
                case "Blur": Blur = B(v); return;
                case "Opacity": Opacity = Math.Max(5, Math.Min(95, I(v))); return;
                case "GlassStyle": GlassStyle = v.Trim(); glassV2 = true; return;
                case "LiquidKind": LiquidKind = v.Trim() == "regular" ? "regular" : "clear"; return;
                case "Radius": Radius = Math.Max(0, Math.Min(28, I(v))); return;
                case "UiScale": UiScale = Math.Max(80, Math.Min(150, I(v))); return;
                case "ShowClock": ShowClock = B(v); return;
                case "ShowSeconds": ShowSeconds = B(v); return;
                case "ClockStyle": ClockStyle = v.Trim(); return;
                case "ClockPhotos": ClockPhotos = v; return;
                case "Language": Language = v.Trim(); return;
                case "Clock24": Clock24 = B(v); return;
                case "ShowSystem": ShowSystem = B(v); return;
                case "ShowCalendar": ShowCalendar = B(v); return;
                case "ShowNotes": ShowNotes = B(v); return;
                case "NotesText": NotesText = Unesc(v); return;
                case "ShowFences": ShowFences = B(v); return;
                case "HideEmptyFences": HideEmptyFences = B(v); return;
                case "HideDesktopIcons": HideDesktopIcons = B(v); return;
                case "LowPower": LowPower = B(v); return;
                case "PauseFullscreen": PauseFullscreen = B(v); return;
                case "TrimMemory": TrimMemory = B(v); return;
                case "ShowWeather": ShowWeather = B(v); return;
                case "WeatherScene": WeatherScene = B(v); return;
                case "WeatherF": WeatherF = B(v); return;
                case "WeatherCity": WeatherCity = Unesc(v); return;
                case "WeatherPlace": WeatherPlace = Unesc(v); return;
                case "WeatherLat": WeatherLat = double.Parse(v, CultureInfo.InvariantCulture); return;
                case "WeatherLon": WeatherLon = double.Parse(v, CultureInfo.InvariantCulture); return;
                case "ShowTodo": ShowTodo = B(v); return;
                case "TodoText": TodoText = Unesc(v); return;
                case "ShowPhotos": ShowPhotos = B(v); return;
                case "PhotoFolder": PhotoFolder = Unesc(v); return;
                case "PhotoMinutes": PhotoMinutes = Math.Max(1, Math.Min(240, I(v))); return;
                case "SearchHotkey": SearchHotkey = B(v); return;
                case "ShowQuick": ShowQuick = B(v); return; case "ShowGame": ShowGame = B(v); return;
                case "DoubleClickHide": DoubleClickHide = B(v); return; case "PeekHotkey": PeekHotkey = B(v); return;
                case "SmartCleanup": SmartCleanup = B(v); return; case "CleanShots": CleanShots = B(v); return; case "CleanInstallers": CleanInstallers = B(v); return;
                case "CleanDesktop": CleanDesktop = B(v); return; case "CleanBig": CleanBig = B(v); return; case "CleanLastAsk": CleanLastAsk = v.Trim(); return;
                case "DockOn": DockOn = B(v); dockOnSeen = true; return;
                case "MarketTerms": int.TryParse(v, out MarketTerms); return;
                case "DockAsked": DockAsked = B(v); dockAskedSeen = true; return;
                case "DockEdge": { string e = v.Trim(); if (e == "bottom" || e == "left" || e == "right") DockEdge = e; } return;
                case "DockShow": { string e = v.Trim(); if (e == "always" || e == "smart" || e == "auto") DockShow = e; } return;
                case "DockReserve": DockReserve = B(v); return;
                case "DockIcon": DockIcon = Math.Max(28, Math.Min(96, I(v))); return;
                case "DockMag": DockMag = Math.Max(100, Math.Min(250, I(v))); return;
                case "DockEffect": DockEffect = v.Trim(); return;
                case "DockLook": DockLook = v.Trim(); return;
                case "DockIconStyle": DockIconStyle = v.Trim(); return; case "DockIconTint": DockIconTint = v.Trim(); return;
                case "MenuBarLook": MenuBarLook = v.Trim(); return; case "MenuBarShows": MenuBarShows = v.Trim(); return; case "MenuBarBattery": MenuBarBattery = v.Trim(); return; case "LaunchpadOrder": LaunchpadOrder = v; return; case "LaunchpadFolders": LaunchpadFolders = v; return; case "ScreenCorners": ScreenCorners = I(v); return; case "WallpaperLight": WallpaperLight = v.Trim(); return; case "WallpaperDark": WallpaperDark = v.Trim(); return; case "GameBanner": GameBanner = B(v); return; case "CycleKey": CycleKey = B(v); return; case "WinKeyLaunchpad": WinKeyLaunchpad = B(v); return; case "GlassLook": GlassLook = v.Trim(); return; case "RealGlass": RealGlass = B(v); return; case "GlassAmount": GlassAmount = I(v); return;
                case "MenuBarTrayHidden": MenuBarTrayHidden = v.Trim(); return;
                case "MenuBarHeight": { int n; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) MenuBarHeight = Math.Max(22, Math.Min(44, n)); return; }
                case "DockOpacity": DockOpacity = Math.Max(0, Math.Min(100, I(v))); return;
                case "DockRadius": DockRadius = Math.Max(0, Math.Min(40, I(v))); return;
                case "DockBorder": DockBorder = B(v); return; case "DockShine": DockShine = B(v); return; case "DockLabels": DockLabels = B(v); return;
                case "DockDots": DockDots = B(v); return; case "DockRunning": DockRunning = B(v); return; case "DockPreviews": DockPreviews = B(v); return;
                case "DockLocked": DockLocked = B(v); return; case "DockHideTaskbar": DockHideTaskbar = B(v); return;
                case "DockTaskbar": { string e = v.Trim(); if (e == "autohide" || e == "hide" || e == "keep") DockTaskbar = e; dockTaskbarSeen = true; } return;
                case "DockPinsImported": DockPinsImported = B(v); return;
                case "MenuBarOn": MenuBarOn = B(v); return; case "SpotlightOn": SpotlightOn = B(v); return; case "MenuBarStats": MenuBarStats = B(v); if (!MenuBarStats) MenuBarIsland = "off"; return;
                case "MenuBarIsland": MenuBarIsland = v.Trim(); return; case "MenuBarIslandShows": MenuBarIslandShows = v.Trim(); return;
                case "DockEnv": DockEnv = Unesc(v); return;
                case "DockRealBlur": DockRealBlur = B(v); return; case "DockLiteGames": DockLiteGames = B(v); return; case "DockLiteBusy": DockLiteBusy = B(v); return; case "DockBulge": DockBulge = B(v); return; case "DockIconPack": DockIconPack = Unesc(v); return;
                case "DockTheme": DockTheme = v.Trim(); return; case "TaskbarV32": taskbarV32 = B(v); return; case "DockIconGlow": DockIconGlow = B(v); return; case "DockGpuGlass": DockGpuGlass = B(v); return; case "DockGraphics": DockGraphics = v.Trim(); return; case "DockDxCrashed": DockDxCrashed = B(v); return; case "DockCapture": DockCapture = v.Trim(); return; case "DockStackView": DockStackView = v.Trim(); return; case "DockMinimized": DockMinimized = B(v); return; case "DockColor": DockColor = v.Trim(); return; case "LaunchpadOn": LaunchpadOn = B(v); return; case "HotCorners": HotCorners = v.Trim(); return; case "WidgetPanelShows": WidgetPanelShows = v.Trim(); return;
                case "DockAppSize": { int n; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) DockAppSize = Math.Max(40, Math.Min(100, n)); return; }
                case "DockStartSize": { int n; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) DockStartSize = Math.Max(40, Math.Min(100, n)); return; }
                case "DockWidgetSize": { int n; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) DockWidgetSize = Math.Max(40, Math.Min(100, n)); return; }
                case "DockLiteCpu": { int n; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) DockLiteCpu = Math.Max(5, Math.Min(100, n)); return; }
                case "DockLiteRam": { int n; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) DockLiteRam = Math.Max(5, Math.Min(100, n)); return; } case "DockTiles": DockTiles = B(v); return; case "DockIconFolder": DockIconFolder = Unesc(v); return;
                case "AutoUpdate": AutoUpdate = B(v); return;
                case "UpdateRepo": UpdateRepo = v.Trim(); return;
                case "LastUpdateCheck": LastUpdateCheck = long.Parse(v.Trim(), CultureInfo.InvariantCulture); return;
                case "SkipVersion": SkipVersion = v.Trim(); return;
                case "ShowCountdown": ShowCountdown = B(v); return;
                case "ShowQuote": ShowQuote = B(v); return;
                case "ShowMusic": ShowMusic = B(v); return;
                case "LastSong": LastSong = Unesc(v); return;
                case "LastArtist": LastArtist = Unesc(v); return;
                case "ShowGitHub": ShowGitHub = B(v); return; case "ShowNetwork": ShowNetwork = B(v); return; case "ShowFocus": ShowFocus = B(v); return;
                case "GitHubUser": GitHubUser = v; return;
                case "FocusMinutes": { int n; if (int.TryParse(v, out n)) FocusMinutes = Math.Max(1, Math.Min(120, n)); } return;
                case "BreakMinutes": { int n; if (int.TryParse(v, out n)) BreakMinutes = Math.Max(1, Math.Min(60, n)); } return;
                case "CountdownTitle": CountdownTitle = Unesc(v); return;
                case "CountdownDate": CountdownDate = v.Trim(); return;
                case "WallpaperOn": WallpaperOn = B(v); return;
                case "WallpaperFolder": WallpaperFolder = Unesc(v); return;
                case "WallpaperMinutes": WallpaperMinutes = Math.Max(1, Math.Min(1440, I(v))); return;
                case "AutoBackup": AutoBackup = B(v); return;
            }
            if (k.StartsWith("cat.")) Categories[k.Substring(4)] = B(v);
            else if (k.StartsWith("wstyle.")) { if (v == "mac" || v == "glass" || v == "card") WidgetStyles[k.Substring(7)] = v; }
            else if (k.StartsWith("folder.")) { string p = Unesc(v); if (p.Length > 0 && !FolderFences.Contains(p)) FolderFences.Add(p); }
            else if (k.StartsWith("custom.")) { string id = v.Trim(); if (id.Length > 0 && !CustomFences.Contains(id)) CustomFences.Add(id); }
            else if (k.StartsWith("pin."))
            {
                int bar = v.IndexOf('|');
                if (bar > 0) Pins[Unesc(v.Substring(bar + 1))] = v.Substring(0, bar);
            }
            else if (k.StartsWith("rule."))
            {
                int bar = v.IndexOf('|');
                if (bar > 0) Rules.Add(new[] { Unesc(v.Substring(bar + 1)), v.Substring(0, bar) });
            }
            else if (k.StartsWith("sort.")) Sort[k.Substring(5)] = v.Trim();
            else if (k.StartsWith("dock.")) { int n; if (int.TryParse(k.Substring(5), out n)) { while (DockItems.Count <= n) DockItems.Add(null); DockItems[n] = Unesc(v); } }
            else if (k.StartsWith("dockenv."))
            {
                // dockenv.<n>.<name> = item line
                string rest = k.Substring(8); int dot = rest.IndexOf('.');
                if (dot > 0) { string name = Unesc(rest.Substring(dot + 1)); List<string> l; if (!DockEnvs.TryGetValue(name, out l)) DockEnvs[name] = l = new List<string>(); if (v.Length > 0) l.Add(Unesc(v)); }
            }
            else if (k.StartsWith("dockfence.")) { if (B(v)) DockFences.Add(k.Substring(10)); }
            else if (k.StartsWith("mywidget.")) { if (B(v)) MyWidgets.Add(k.Substring(9)); }
            else if (k.StartsWith("fcolor.")) FenceColor[k.Substring(7)] = v.Trim();
            else if (k.StartsWith("ficon.")) FenceIcons[k.Substring(6)] = v.Trim();
            else if (k.StartsWith("fauto.")) { if (B(v)) AutoHide.Add(k.Substring(6)); }
            else if (k.StartsWith("col.")) { if (B(v)) Collapsed.Add(k.Substring(4)); }
            else if (k.StartsWith("title.")) Titles[k.Substring(6)] = Unesc(v);
            else if (k.StartsWith("wsize.")) { string z = v.Trim().ToLowerInvariant(); if (z == "small" || z == "medium" || z == "large") WidgetSizes[k.Substring(6)] = z; }
            else if (k.StartsWith("zoom.")) WidgetZoom[k.Substring(5)] = Math.Max(60, Math.Min(220, I(v)));
            else if (k.StartsWith("group.")) { var ids = new List<string>(); foreach (string id in v.Split(',')) if (id.Trim().Length > 0) ids.Add(id.Trim()); if (ids.Count >= 2) Groups.Add(ids); }
            else if (k.StartsWith("lay."))
            {
                // lay.<monitor setup>.<panel id> = x,y,w,h
                string rest = k.Substring(4); int dot = rest.IndexOf('.');
                string[] p = v.Split(',');
                if (dot > 0 && p.Length == 4)
                {
                    string key = rest.Substring(0, dot);
                    Dictionary<string, Rectangle> d;
                    if (!Layouts.TryGetValue(key, out d)) Layouts[key] = d = new Dictionary<string, Rectangle>();
                    d[rest.Substring(dot + 1)] = new Rectangle(I(p[0]), I(p[1]), I(p[2]), I(p[3]));
                }
            }
            else if (k.StartsWith("pos."))
            {
                string[] p = v.Split(',');
                if (p.Length == 4) Positions[k.Substring(4)] = new Rectangle(I(p[0]), I(p[1]), I(p[2]), I(p[3]));
            }
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var sb = new StringBuilder();
                Action<string, string> w = (k, v) => sb.Append(k).Append('=').Append(v).Append("\r\n");
                Func<bool, string> b = x => x ? "1" : "0";
                w("StartWithWindows", b(StartWithWindows)); w("StartupV2", "1"); w("IconsV2", "1"); w("Hotkey", b(Hotkey)); w("LockPositions", b(LockPositions));
                w("KeepBehindWindows", b(KeepBehindWindows)); w("SingleClickOpen", b(SingleClickOpen));
                w("Look", Look); w("Theme", Theme); w("Accent", (Accent.ToArgb() & 0xFFFFFF).ToString("X6"));
                w("Blur", b(GlassOn)); w("GlassStyle", GlassStyle); w("LiquidKind", LiquidKind); w("Opacity", Opacity.ToString(CultureInfo.InvariantCulture));
                w("Radius", Radius.ToString(CultureInfo.InvariantCulture)); w("UiScale", UiScale.ToString(CultureInfo.InvariantCulture));
                w("ShowClock", b(ShowClock)); w("ShowSeconds", b(ShowSeconds)); w("Clock24", b(Clock24)); w("ClockStyle", ClockStyle); w("ClockPhotos", ClockPhotos ?? ""); w("Language", Language);
                w("ShowSystem", b(ShowSystem)); w("ShowCalendar", b(ShowCalendar)); w("ShowNotes", b(ShowNotes));
                w("NotesText", Esc(NotesText));
                w("ShowFences", b(ShowFences)); w("HideEmptyFences", b(HideEmptyFences)); w("HideDesktopIcons", b(HideDesktopIcons));
                w("LowPower", b(LowPower)); w("PauseFullscreen", b(PauseFullscreen)); w("TrimMemory", b(TrimMemory));
                w("ShowWeather", b(ShowWeather)); w("WeatherScene", b(WeatherScene)); w("WeatherF", b(WeatherF)); w("WeatherCity", Esc(WeatherCity)); w("WeatherPlace", Esc(WeatherPlace));
                if (!double.IsNaN(WeatherLat)) { w("WeatherLat", WeatherLat.ToString("R", CultureInfo.InvariantCulture)); w("WeatherLon", WeatherLon.ToString("R", CultureInfo.InvariantCulture)); }
                w("ShowTodo", b(ShowTodo)); w("TodoText", Esc(TodoText));
                w("ShowPhotos", b(ShowPhotos)); w("PhotoFolder", Esc(PhotoFolder)); w("PhotoMinutes", PhotoMinutes.ToString(CultureInfo.InvariantCulture));
                w("SearchHotkey", b(SearchHotkey));
                w("ShowQuick", b(ShowQuick)); w("ShowGame", b(ShowGame)); w("DoubleClickHide", b(DoubleClickHide)); w("PeekHotkey", b(PeekHotkey));
                w("SmartCleanup", b(SmartCleanup)); w("CleanShots", b(CleanShots)); w("CleanInstallers", b(CleanInstallers)); w("CleanDesktop", b(CleanDesktop)); w("CleanBig", b(CleanBig)); w("CleanLastAsk", CleanLastAsk ?? "");
                w("MarketTerms", MarketTerms.ToString()); w("DockOn", b(DockOn)); w("DockAsked", b(DockAsked)); w("DockEdge", DockEdge); w("DockShow", DockShow); w("DockReserve", b(DockReserve));
                w("DockIcon", DockIcon.ToString(CultureInfo.InvariantCulture)); w("DockMag", DockMag.ToString(CultureInfo.InvariantCulture)); w("DockEffect", DockEffect); w("DockLook", DockLook); w("DockIconStyle", DockIconStyle); w("DockIconTint", DockIconTint); w("MenuBarLook", MenuBarLook); w("MenuBarShows", MenuBarShows); w("MenuBarBattery", MenuBarBattery); w("LaunchpadOrder", LaunchpadOrder); w("LaunchpadFolders", LaunchpadFolders); w("ScreenCorners", ScreenCorners.ToString(CultureInfo.InvariantCulture)); w("WallpaperLight", WallpaperLight); w("WallpaperDark", WallpaperDark); w("GameBanner", b(GameBanner)); w("CycleKey", b(CycleKey)); w("WinKeyLaunchpad", b(WinKeyLaunchpad)); w("GlassLook", GlassLook); w("RealGlass", b(RealGlass)); w("GlassAmount", GlassAmount.ToString(CultureInfo.InvariantCulture)); w("MenuBarTrayHidden", MenuBarTrayHidden); w("MenuBarHeight", MenuBarHeight.ToString(CultureInfo.InvariantCulture));
                w("DockOpacity", DockOpacity.ToString(CultureInfo.InvariantCulture)); w("DockRadius", DockRadius.ToString(CultureInfo.InvariantCulture));
                w("DockBorder", b(DockBorder)); w("DockShine", b(DockShine)); w("DockLabels", b(DockLabels)); w("DockDots", b(DockDots)); w("DockRunning", b(DockRunning)); w("DockPreviews", b(DockPreviews));
                w("DockLocked", b(DockLocked)); w("DockHideTaskbar", b(DockHideTaskbar)); w("DockTaskbar", DockTaskbar); w("DockPinsImported", b(DockPinsImported)); w("DockRealBlur", b(DockRealBlur)); w("DockLiteGames", b(DockLiteGames)); w("DockLiteBusy", b(DockLiteBusy)); w("DockBulge", b(DockBulge)); w("DockIconPack", Esc(DockIconPack)); w("DockTheme", DockTheme); w("TaskbarV32", b(taskbarV32)); w("DockIconGlow", b(DockIconGlow)); w("DockGpuGlass", b(DockGpuGlass)); w("DockGraphics", DockGraphics); w("DockDxCrashed", b(DockDxCrashed)); w("DockCapture", DockCapture); w("DockStackView", DockStackView); w("DockMinimized", b(DockMinimized)); w("DockColor", DockColor); w("LaunchpadOn", b(LaunchpadOn)); w("HotCorners", HotCorners); w("WidgetPanelShows", WidgetPanelShows); w("DockAppSize", DockAppSize.ToString(CultureInfo.InvariantCulture)); w("DockStartSize", DockStartSize.ToString(CultureInfo.InvariantCulture)); w("DockWidgetSize", DockWidgetSize.ToString(CultureInfo.InvariantCulture)); w("DockLiteCpu", DockLiteCpu.ToString(CultureInfo.InvariantCulture)); w("DockLiteRam", DockLiteRam.ToString(CultureInfo.InvariantCulture)); w("MenuBarOn", b(MenuBarOn)); w("SpotlightOn", b(SpotlightOn)); w("MenuBarStats", b(MenuBarStats)); w("MenuBarIsland", MenuBarIsland); w("MenuBarIslandShows", MenuBarIslandShows); w("DockEnv", Esc(DockEnv));
                { int en = 0; foreach (var kv in DockEnvs) { if (kv.Value.Count == 0) w("dockenv." + (en++) + "." + Esc(kv.Key), ""); foreach (string d in kv.Value) w("dockenv." + (en++) + "." + Esc(kv.Key), Esc(d)); } } w("DockTiles", b(DockTiles)); w("DockIconFolder", Esc(DockIconFolder ?? ""));
                { int dn = 0; foreach (string d in DockItems) if (d != null) w("dock." + (dn++), Esc(d)); }
                foreach (string d in DockFences) w("dockfence." + d, "1");
                foreach (string d in MyWidgets) w("mywidget." + d, "1");
                w("AutoUpdate", b(AutoUpdate)); w("UpdateRepo", UpdateRepo); w("LastUpdateCheck", LastUpdateCheck.ToString(CultureInfo.InvariantCulture)); w("SkipVersion", SkipVersion);
                for (int i = 0; i < Rules.Count; i++) w("rule." + i, Rules[i][1] + "|" + Esc(Rules[i][0]));
                foreach (var kv in Sort) w("sort." + kv.Key, kv.Value);
                w("ShowGitHub", b(ShowGitHub)); w("ShowNetwork", b(ShowNetwork)); w("ShowFocus", b(ShowFocus)); w("GitHubUser", GitHubUser ?? ""); w("FocusMinutes", FocusMinutes.ToString()); w("BreakMinutes", BreakMinutes.ToString());
                w("ShowCountdown", b(ShowCountdown)); w("ShowQuote", b(ShowQuote)); w("ShowMusic", b(ShowMusic)); w("LastSong", Esc(LastSong ?? "")); w("LastArtist", Esc(LastArtist ?? "")); w("CountdownTitle", Esc(CountdownTitle)); w("CountdownDate", CountdownDate);
                w("WallpaperOn", b(WallpaperOn)); w("WallpaperFolder", Esc(WallpaperFolder)); w("WallpaperMinutes", WallpaperMinutes.ToString(CultureInfo.InvariantCulture));
                w("AutoBackup", b(AutoBackup));
                foreach (var kv in FenceColor) w("fcolor." + kv.Key, kv.Value);
                foreach (var kv in FenceIcons) w("ficon." + kv.Key, kv.Value);
                foreach (string a in AutoHide) w("fauto." + a, "1");
                foreach (var kv in Categories) w("cat." + kv.Key, b(kv.Value));
                for (int i = 0; i < FolderFences.Count; i++) w("folder." + i, Esc(FolderFences[i]));
                foreach (var kv in WidgetStyles) w("wstyle." + kv.Key, kv.Value);
                for (int i = 0; i < CustomFences.Count; i++) w("custom." + i, CustomFences[i]);
                int pn = 0;
                foreach (var kv in Pins) w("pin." + (pn++), kv.Value + "|" + Esc(kv.Key));
                foreach (string c in Collapsed) w("col." + c, "1");
                foreach (var kv in Titles) w("title." + kv.Key, Esc(kv.Value));
                foreach (var kv in WidgetSizes) w("wsize." + kv.Key, kv.Value);
                foreach (var kv in WidgetZoom) if (kv.Value != 100) w("zoom." + kv.Key, kv.Value.ToString(CultureInfo.InvariantCulture));
                w("Stacks", b(Stacks)); w("WallAccent", b(WallAccent)); w("ShowDay", b(ShowDay)); w("ShowClip", b(ShowClip)); w("AllDrives", b(AllDrives)); w("CalendarIcs", CalendarIcs ?? ""); w("PerDisplayLayouts", b(PerDisplayLayouts)); w("DisplayKey", DisplayKey ?? "");
                for (int i = 0; i < Groups.Count; i++) w("group." + i, string.Join(",", Groups[i].ToArray()));
                if (PerDisplayLayouts && !string.IsNullOrEmpty(DisplayKey)) Layouts[DisplayKey] = new Dictionary<string, Rectangle>(Positions);
                foreach (var lay in Layouts)
                    foreach (var kv in lay.Value)
                        w("lay." + lay.Key + "." + kv.Key, string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", kv.Value.X, kv.Value.Y, kv.Value.Width, kv.Value.Height));
                foreach (var kv in Positions)
                    w("pos." + kv.Key, string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", kv.Value.X, kv.Value.Y, kv.Value.Width, kv.Value.Height));
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch { }
        }
    }

    /// <summary>Colors and fonts derived from the settings.</summary>
    internal class Theme
    {
        public bool Dark;
        public Color Accent, Text, SubText, Tint, Border, Hover, Track;
        /// <summary>Glass gradient (top to bottom), corner glows and special styles from the chosen theme.</summary>
        public Color TintTop, TintBottom, Glow = Color.Empty, Glow2 = Color.Empty;
        public bool Solid, Flat, Neon;
        public string LookId = "classic";
        public float Scale = 1f;
        public string FontName = "Segoe UI";
        public string DisplayFont = "Segoe UI";

        public int S(float v) { return (int)Math.Round(v * Scale); }
        /// <summary>The same theme drawn bigger or smaller (for a widget you resized).</summary>
        public Theme Zoomed(float z) { var t = (Theme)MemberwiseClone(); t.Scale = Scale * z; return t; }
        public float Sf(float v) { return v * Scale; }

        public static Theme From(Settings s, float dpiScale)
        {
            var t = new Theme();
            t.Dark = s.Theme == "Dark" || (s.Theme == "Auto" && !Native.AppsUseLightTheme());
            t.Scale = dpiScale * s.UiScale / 100f;
            t.Accent = s.Accent;
            int a = (int)(255 * s.Opacity / 100f);
            if (s.GlassStyle == "transparent") a = (int)(a * 0.3f);
            if (s.GlassStyle == "liquid") a = (int)(a * 0.15f);   // liquid glass is clear: the bending does the work   // see-through: only a whisper of tint
            var look = Themes.Find(s.Look) ?? Themes.Find("classic");
            t.LookId = look.Id; t.Solid = look.Solid; t.Flat = look.Flat; t.Neon = look.Neon;
            if (t.Solid) a = 255;
            Color top = t.Dark ? look.DarkTop : look.LightTop, bot = t.Dark ? look.DarkBottom : look.LightBottom;
            // tinted looks carry a little of their color even when the tint slider is low
            int a2 = look.Id == "classic" || t.Solid ? a : Math.Min(255, a + 40);
            t.TintTop = Color.FromArgb(a2, top); t.TintBottom = Color.FromArgb(a2, bot);
            if (look.Glow) { t.Glow = Color.FromArgb(t.Dark ? 92 : 54, s.Accent); t.Glow2 = look.Glow2.IsEmpty ? Color.Empty : Color.FromArgb(t.Dark ? 52 : 36, look.Glow2); }
            if (t.Dark)
            {
                t.Tint = Color.FromArgb(a, 18, 20, 28);
                t.Text = Color.FromArgb(240, 244, 246, 252);
                t.SubText = Color.FromArgb(150, 220, 226, 240);
                t.Border = Color.FromArgb(55, 255, 255, 255);
                t.Hover = Color.FromArgb(34, 255, 255, 255);
                t.Track = Color.FromArgb(40, 255, 255, 255);
            }
            else
            {
                t.Tint = Color.FromArgb(a, 248, 249, 252);
                t.Text = Color.FromArgb(240, 18, 20, 28);
                t.SubText = Color.FromArgb(160, 40, 46, 60);
                t.Border = Color.FromArgb(70, 255, 255, 255);
                t.Hover = Color.FromArgb(28, 0, 0, 0);
                t.Track = Color.FromArgb(30, 0, 0, 0);
            }
            if (t.Solid)
            {
                t.Border = t.Dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(22, 0, 0, 0);
                t.SubText = t.Dark ? Color.FromArgb(255, 152, 152, 158) : Color.FromArgb(255, 110, 110, 116);
            }
            if (look.Id == "paper") { t.Text = t.Dark ? Color.FromArgb(245, 238, 232, 220) : Color.FromArgb(245, 46, 40, 32); }
            t.Tint = t.TintTop;
            t.FontName = Lang.Font(Pick("Segoe UI", "DejaVu Sans"));
            t.DisplayFont = Lang.Font(Pick("Segoe UI", "DejaVu Sans"));
            return t;
        }

        /// <summary>The macOS widget look: solid rounded cards, SF-style type and system colors.</summary>
        /// <summary>The same theme with another highlight color.</summary>
        public Theme WithAccent(Color c) { var t = (Theme)MemberwiseClone(); t.Accent = c; return t; }
        public Theme Mac()
        {
            var t = (Theme)MemberwiseClone();
            t.Solid = true; t.Flat = true; t.Neon = false; t.Glow = Color.Empty; t.Glow2 = Color.Empty; t.LookId = "mac";
            if (Dark)
            {
                t.TintTop = t.TintBottom = t.Tint = Color.FromArgb(24, 16, 18, 26);
                t.Text = Color.FromArgb(255, 255, 255, 255); t.SubText = Color.FromArgb(235, 222, 224, 232);
                t.Accent = Color.FromArgb(255, 10, 132, 255);
                t.Border = Color.FromArgb(30, 255, 255, 255); t.Hover = Color.FromArgb(30, 255, 255, 255); t.Track = Color.FromArgb(46, 255, 255, 255);
            }
            else
            {
                t.TintTop = t.TintBottom = t.Tint = Color.FromArgb(46, 255, 255, 255);
                t.Text = Color.FromArgb(255, 29, 29, 31); t.SubText = Color.FromArgb(255, 134, 134, 139);
                t.Accent = Color.FromArgb(255, 0, 122, 255);
                t.Border = Color.FromArgb(18, 0, 0, 0); t.Hover = Color.FromArgb(14, 0, 0, 0); t.Track = Color.FromArgb(22, 0, 0, 0);
            }
            t.FontName = Lang.Font(Pick("SF Pro Text", "Segoe UI Variable Text", "Segoe UI", "DejaVu Sans"));
            t.DisplayFont = Lang.Font(Pick("SF Pro Display", "Segoe UI Variable Display", "Segoe UI", "DejaVu Sans"));
            return t;
        }

        /// <summary>The same theme, but dark or light, for the switch in the code editor.</summary>
        public Theme Card2(bool dark) { var t = (Theme)MemberwiseClone(); t.Dark = dark; return t.CardTheme(); }
        /// <summary>(3.5) The macOS card: solid black or white, our own typeface.</summary>
        public Theme CardTheme()
        {
            var t = Mac(); t.LookId = "card";
            t.TintTop = t.TintBottom = t.Tint = Dark ? Color.FromArgb(255, 36, 36, 38) : Color.FromArgb(255, 252, 252, 254);
            t.Text = Dark ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(255, 0, 0, 0);
            t.SubText = Dark ? Color.FromArgb(255, 157, 157, 164) : Color.FromArgb(255, 124, 124, 130);
            t.Track = Dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(20, 0, 0, 0);
            if (MacType.Ready && Lang.Code != "zh" && Lang.Code != "zh-TW" && Lang.Code != "ja" && Lang.Code != "he") { t.FontName = MacType.Text; t.DisplayFont = MacType.Display; }
            return t;
        }

        static string[] installed;
        internal static string Pick(params string[] names)
        {
            if (installed == null)
            {
                try
                {
                    var list = new List<string>();
                    foreach (var f in FontFamily.Families) list.Add(f.Name);
                    installed = list.ToArray();
                }
                catch { installed = new string[0]; }
            }
            foreach (string n in names) if (Array.IndexOf(installed, n) >= 0) return n;
            return names[names.Length - 1];
        }
    }
}
