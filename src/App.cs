// GlassDesk - the application: owns settings, panels, tray icon, timers and file watchers.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GlassDesk
{
    internal class App : ApplicationContext
    {
        public Settings Settings;
        public Theme Theme;
        Theme macTheme, macFrom;
        /// <summary>The macOS widget look, made from the current theme (light or dark, size).</summary>
        Theme cardTheme, cardFrom, cardDark, cardLight, variantFrom;
        public Theme CardVariant(bool dark) { if (!ReferenceEquals(variantFrom, Theme)) { variantFrom = Theme; cardDark = Theme.Card2(true); cardLight = Theme.Card2(false); } return dark ? cardDark : cardLight; }
        public Theme CardTheme { get { if (cardTheme == null || !ReferenceEquals(cardFrom, Theme)) { cardTheme = Theme.CardTheme(); cardFrom = Theme; } return cardTheme; } }
        public Theme MacTheme { get { if (macTheme == null || !ReferenceEquals(macFrom, Theme)) { macTheme = Theme.Mac(); macFrom = Theme; } return macTheme; } }
        public float DpiScale = 1f;
        public readonly SysStats Stats = new SysStats();
        public readonly List<GlassWindow> Windows = new List<GlassWindow>();
        public Icon AppIcon;
        public bool Paused;

        /// <summary>Where the updater looks for new versions ("owner/repo" on GitHub). Can also be changed in Settings > About.</summary>
        public const string DefaultRepo = "Stapc-svg/GlassDesk";
        public static Version VersionNumber { get { return typeof(App).Assembly.GetName().Version; } }
        public static string Version { get { return Updater.Short(VersionNumber); } }
        public bool Preview { get { return preview; } }
        public Control Invoker { get { return invoker; } }
        public Updater Updates;
        public CleanupWatch Cleanup;
        public WeatherWidget WeatherW { get { return weather; } }
        public DockWindow Dock;
        SpotlightForm spotlight;
        /// <summary>The key that opens Spotlight on this PC ("Win + Space", or another one when Windows keeps that one).</summary>
        public string SpotlightKey = "Win + Space"; bool spotKeySet;
        public void ShowSpotlight()
        {
            if (spotlight != null && !spotlight.IsDisposed) { spotlight.Close(); return; }
            if (Peeking) EndPeek();
            spotlight = new SpotlightForm(this);
            spotlight.FormClosed += delegate { spotlight = null; };
            spotlight.Open();
        }
        public MenuBar Bar;
        // ---- 3.1: Launchpad, Mission Control, Control Center, the widget panel, hot corners ----
        LaunchpadForm launchpad; MissionControlForm mission; ControlCenterForm control; WidgetPanelForm widgetPanel; HotCorners corners;
        public void ShowLaunchpad()
        {
            if (launchpad != null && !launchpad.IsDisposed) { launchpad.CloseAnimated(); return; }
            if (Peeking) EndPeek();
            Safe("launchpad", delegate { launchpad = new LaunchpadForm(this); launchpad.FormClosed += delegate { launchpad = null; }; launchpad.Open(); });
        }
        /// <summary>(3.2) The Start menu came up (Windows key): Launchpad instead. Bringing Launchpad to the front closes
        /// the Start menu; if Windows doesn't let it come forward at once, it tries again a moment later.
        /// Pressed again while Launchpad is open: Launchpad closes, like on a Mac.</summary>
        public void LaunchpadInsteadOfStart(IntPtr startWindow)
        {
            if (launchpad != null && !launchpad.IsDisposed) { launchpad.CloseAnimated(); return; }
            ShowLaunchpad();
            foreach (int ms in new[] { 120, 350 })
            {
                var t = new Timer { Interval = ms };
                t.Tick += delegate
                {
                    t.Stop(); t.Dispose();
                    if (launchpad == null || launchpad.IsDisposed) return;
                    if (DockNative.GetForegroundWindow() == startWindow) { try { launchpad.Activate(); DockNative.Activate(launchpad.Handle); } catch { } }
                };
                t.Start();
            }
        }
        public void ShowMissionControl()
        {
            if (mission != null && !mission.IsDisposed) { mission.CloseAnimated(IntPtr.Zero); return; }
            if (Peeking) EndPeek();
            Safe("mission control", delegate { mission = new MissionControlForm(this); mission.FormClosed += delegate { mission = null; }; mission.Open(); });
        }
        public void ShowControlCenter()
        {
            if (control != null && !control.IsDisposed) { control.CloseAnimated(); return; }
            Safe("control center", delegate { control = new ControlCenterForm(this); control.FormClosed += delegate { control = null; }; control.Open(); });
        }
        public void ShowWidgetPanel()
        {
            if (widgetPanel != null && !widgetPanel.IsDisposed) { widgetPanel.CloseAnimated(); return; }
            Safe("widget panel", delegate { widgetPanel = new WidgetPanelForm(this); widgetPanel.FormClosed += delegate { widgetPanel = null; }; widgetPanel.Open(); });
        }
        public void ShowTrayMenuAt(Point p) { if (tray != null && tray.ContextMenuStrip != null) tray.ContextMenuStrip.Show(p); }
        public PhotoWidget PhotosW { get { return photos; } }
        public TodoWidget TodoW { get { return todo; } }
        public CountdownWidget CountdownW { get { return countdown; } }
        public MusicWidget MusicW { get { return music; } }
        public CalendarWidget CalendarW { get { return calendar; } }

        readonly bool preview;
        public DateTime? FixedNow;
        public DateTime Now { get { return FixedNow ?? DateTime.Now; } }

        ClockWidget clock; SystemWidget system; CalendarWidget calendar; NotesWidget notes;
        WeatherWidget weather; TodoWidget todo; PhotoWidget photos;
        CountdownWidget countdown; QuoteWidget quote; GitHubWidget github; NetworkWidget network; FocusWidget focus; MusicWidget music; DayWidget day; QuickWidget quick; GameWidget game;
        internal GitHubWidget GitHubW { get { return github; } } internal FocusWidget FocusW { get { return focus; } }
        public WallpaperChanger Wallpaper;
        readonly Dictionary<string, FenceWindow> fences = new Dictionary<string, FenceWindow>();
        NotifyIcon tray;
        HotkeyWindow hotkey;
        Control invoker;
        Timer clockTimer, statsTimer, trimTimer, rescanTimer;
        readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        string watchKey = "";
        SettingsForm settingsForm;
        bool hiddenByUser, iconsHiddenByUs;
        readonly HashSet<GlassWindow> dirty = new HashSet<GlassWindow>();
        DateTime lastDay;

        public static App Current;
        public App(bool preview) { this.preview = preview; Current = this; }

        // =============================================================== start
        public void Start()
        {
            string settingsBefore = "";   // read before anything saves it again: tells which version wrote it
            try { string sf = Path.Combine(Settings.Folder, "settings.ini"); if (File.Exists(sf)) settingsBefore = File.ReadAllText(sf); } catch { }
            Settings = Settings.Load();
            Lang.Init(Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_LANG") ?? Settings.Language);
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) DpiScale = g.DpiX / 96f; } catch { DpiScale = 1f; }
            Safe("wallpaper accent", PickWallpaperAccent);
            Theme = Theme.From(Settings, DpiScale);
            AppIcon = MakeIcon(Theme.Accent);
            Safe("monitor layout", delegate { SwitchDisplayLayout(); });

            invoker = new Control(); invoker.CreateControl();

            tray = new NotifyIcon { Icon = AppIcon, Text = "GlassDesk", Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };
            tray.BalloonTipClicked += delegate { var a = balloonClick; balloonClick = null; if (a != null) a(); };
            tray.BalloonTipClosed += delegate { balloonClick = null; };
            BuildTrayMenu();

            CreateWidgets();
            Safe("stats", delegate { Stats.Sample(); });
            Safe("layout", Rebuild);

            clockTimer = new Timer(); clockTimer.Tick += delegate { ClockTick(); }; ScheduleClock(); clockTimer.Start();
            statsTimer = new Timer(); statsTimer.Tick += delegate { StatsTick(); }; statsTimer.Interval = Settings.LowPower ? 5000 : 2000; statsTimer.Start();
            mineTimer = new Timer { Interval = 1000 }; mineTimer.Tick += delegate { MineTick(); }; mineTimer.Start();
            if (!Preview) WatchRecycleBin();
            trimTimer = new Timer { Interval = 15000 }; trimTimer.Tick += delegate { trimTimer.Interval = 300000; if (Settings.TrimMemory && !hiddenByUser) Native.TrimMemory(); }; trimTimer.Start();
            rescanTimer = new Timer { Interval = 700 }; rescanTimer.Tick += delegate { rescanTimer.Stop(); Rebuild(); };
            lastDay = Now.Date;

            Safe("taskbar", delegate { RestoreTaskbar(); });   // GlassDesk closed without putting the taskbar back last time
            Safe("system settings", ApplySystemSettings);
            Safe("dock", ApplyDock);
            // at sign-in the desktop may not exist yet: try hiding its icons again shortly
            var again = new Timer { Interval = 4000 };
            again.Tick += delegate { again.Stop(); again.Dispose(); Safe("desktop icons", ApplySystemSettings); };
            again.Start();
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SystemEvents.UserPreferenceChanged += OnUserPrefChanged;
            // Windows shutting down or restarting closes GlassDesk without Exit(): give the desktop icons and the
            // taskbar back first, so they're never left hidden (GlassDesk hides them again when it starts)
            SystemEvents.SessionEnding += delegate { try { if (iconsHiddenByUs) { Native.SetDesktopIconsVisible(true); iconsHiddenByUs = false; } RestoreTaskbar(); } catch { } };
            Updates = new Updater(this);
            Updates.Start();
            Wallpaper = new WallpaperChanger(this);
            Safe("backup", delegate { Backup.Daily(this); });
            Cleanup = new CleanupWatch(this);

            FeedbackForm.MaybeAsk(this);   // (3.2) once ever, a few minutes in, after a couple of days with GlassDesk
            // the welcome screen shows once ever: the marker file stays when GlassDesk is updated
            string mark = Path.Combine(Settings.Folder, "welcome-screen-shown");
            string seen = ""; try { if (File.Exists(mark)) seen = File.ReadAllText(mark).Trim(); } catch { }
            // shown on first run, and once more after updating to 2.0 to show what's new
            Version updatedFrom = WhatsNew.JustUpdatedFrom(mark, settingsBefore);
            if (!File.Exists(mark) || !seen.StartsWith("2."))
            {
                try { Directory.CreateDirectory(Settings.Folder); File.WriteAllText(mark, Version); } catch { }
                var wt = new Timer { Interval = 1200 };
                wt.Tick += delegate { wt.Stop(); wt.Dispose(); ShowWelcome(); if (!Settings.DockAsked) AskAboutDock(null); };
                wt.Start();
            }
            else if (updatedFrom != null || !Settings.DockAsked)
            {
                // you updated: first the question about the new dock, then what's new since the version you had
                // (people new to GlassDesk get the welcome screen instead, with the dock already on)
                var from = updatedFrom;
                var wt = new Timer { Interval = 1500 };
                wt.Tick += delegate
                {
                    wt.Stop(); wt.Dispose();
                    Action next = delegate { if (from != null) ShowWhatsNew(from); };
                    if (!Settings.DockAsked) AskAboutDock(next); else next();
                };
                wt.Start();
            }

        }

        /// <summary>Runs one start-up step; a failure is logged instead of closing the app.</summary>
        public static void Safe(string what, Action a)
        {
            try { a(); } catch (Exception ex) { Program.Log(new Exception("Step failed: " + what, ex)); }
        }

        void CreateWidgets()
        {
            clock = new ClockWidget(this); system = new SystemWidget(this);
            calendar = new CalendarWidget(this); notes = new NotesWidget(this);
            Windows.Add(clock); Windows.Add(system); Windows.Add(calendar); Windows.Add(notes);
            weather = new WeatherWidget(this); todo = new TodoWidget(this); photos = new PhotoWidget(this);
            Windows.Add(weather); Windows.Add(todo); Windows.Add(photos);
            countdown = new CountdownWidget(this); quote = new QuoteWidget(this);
            Windows.Add(countdown); Windows.Add(quote);
            github = new GitHubWidget(this); network = new NetworkWidget(this); focus = new FocusWidget(this);
            Windows.Add(github); Windows.Add(network); Windows.Add(focus);
            music = new MusicWidget(this); Windows.Add(music);
            day = new DayWidget(this); Windows.Add(day);
            quick = new QuickWidget(this); Windows.Add(quick);
            game = new GameWidget(this); Windows.Add(game);
            LoadMine();
        }

        // =============================================================== (3.4) your own widgets, from Widget Studio
        readonly Dictionary<string, CustomWidget> mine = new Dictionary<string, CustomWidget>();
        Timer mineTimer; int mineTick, mineMinute = -1;
        WidgetStudio studio;

        void LoadMine()
        {
            foreach (var d in WDesign.All())
            {
                if (mine.ContainsKey(d.Id)) continue;
                var w = new CustomWidget(this, d);
                mine[d.Id] = w; Windows.Add(w);
                customNames[w.Id] = d.Name;
            }
        }

        public List<WDesign> MyDesigns() { var l = new List<WDesign>(); foreach (var w in mine.Values) l.Add(w.Design); l.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase)); return l; }
        public bool IsOnDesktop(string designId) { return Settings.MyWidgets.Contains(designId); }

        /// <summary>Saves a design and puts it on the desktop (or updates it there).</summary>
        public void PutOnDesktop(WDesign d, bool show)
        {
            if (!preview) d.Save();
            CustomWidget w;
            if (!mine.TryGetValue(d.Id, out w))
            {
                w = new CustomWidget(this, d);
                mine[d.Id] = w; Windows.Add(w);
            }
            else w.Design = d;
            customNames[w.Id] = d.Name;
            if (show) Settings.MyWidgets.Add(d.Id);
            if (!preview) { Settings.Save(); ApplySettings(); }
            else Rebuild();
            if (w.Visible) { PlaceWindow(w); w.Redraw(); }
        }

        public void SetMineShown(string designId, bool on)
        {
            if (on) Settings.MyWidgets.Add(designId); else Settings.MyWidgets.Remove(designId);
            if (preview) { Rebuild(); return; }
            Settings.Save(); ApplySettings();
        }

        public void DeleteMine(string designId)
        {
            CustomWidget w;
            if (mine.TryGetValue(designId, out w))
            {
                mine.Remove(designId); Windows.Remove(w);
                customNames.Remove(w.Id);
                Settings.Positions.Remove(w.Id); Settings.WidgetZoom.Remove(w.Id); Settings.WidgetStyles.Remove(w.Id); Settings.Collapsed.Remove("w:" + w.Id);
                foreach (var g in Settings.Groups) g.Remove(w.Id);
                Settings.Groups.RemoveAll(g => g.Count < 2);
                w.Close(); w.Dispose();
            }
            Settings.MyWidgets.Remove(designId);
            try { var f = Path.Combine(WDesign.Folder, designId + ".glasswidget"); if (File.Exists(f)) File.Delete(f); f = Path.Combine(WDesign.Folder, designId + ".data"); if (File.Exists(f)) File.Delete(f); } catch (Exception ex) { Program.Log(ex); }
            if (preview) { Rebuild(); return; }
            Settings.Save(); ApplySettings();
        }

        CodeStudio codeStudio; MarketForm market;
        static void Front(Form f) { f.Show(); if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal; f.Activate(); }
        CodeStudio Code2() { if (codeStudio == null || codeStudio.IsDisposed) { codeStudio = new CodeStudio(this); codeStudio.FormClosed += delegate { codeStudio = null; }; } return codeStudio; }
        /// <summary>(3.5) The code editor, with one of your widgets (null = a new one).</summary>
        public void OpenCode(string designId) { var c = Code2(); if (designId != null) foreach (var d in MyDesigns()) if (d.Id == designId) { c.Open(d, false); break; } Front(c); }
        /// <summary>Someone else's widget, as a copy of your own to look at and change.</summary>
        public void OpenCodeCopy(WDesign d) { var c = Code2(); c.Open(d, true); Front(c); }
        /// <summary>(3.5) The marketplace. id: a widget to show straight away.</summary>
        public void OpenMarket(string id) { if (market == null || market.IsDisposed) { market = new MarketForm(this); market.FormClosed += delegate { market = null; }; } if (id != null) market.Go("all", id); Front(market); }
        public void SubmitWidget(WDesign d, Form owner)
        {
            if (d.Imported) { MessageBox.Show(Lang.L("This widget was made by someone else, so you can't share it as yours."), "GlassDesk"); return; }
            using (var f = new SubmitForm(this, d)) f.ShowDialog(owner);
        }

        public void OpenStudio(string designId)
        {
            if (designId != null) foreach (var d in MyDesigns()) if (d.Id == designId && d.IsCode) { OpenCode(designId); return; }
            if (studio == null || studio.IsDisposed)
            {
                studio = new WidgetStudio(this);
                studio.FormClosed += delegate { studio = null; };
            }
            if (designId != null) studio.OpenDesign(designId);
            studio.Show();
            if (studio.WindowState == FormWindowState.Minimized) studio.WindowState = FormWindowState.Normal;
            studio.Activate();
        }
        public MarketForm MakeMarket() { return market = new MarketForm(this); }
        public WidgetStudio MakeStudio() { return new WidgetStudio(this); }

        /// <summary>(3.5.1) Adds a widget from a share code. It goes through the same warning as a file.</summary>
        public void AddShared(Form owner)
        {
            byte[] b; using (var f = new PasteForm(this)) { if (f.ShowDialog(owner) != DialogResult.OK) return; b = f.Result; }
            string t = Path.GetTempFileName(); try { File.WriteAllBytes(t, b); ImportMine(t); } catch (Exception ex) { Program.Log(ex); } finally { try { File.Delete(t); } catch { } }
        }

        public void ExportMine(WDesign d)
        {
            using (var dlg = new SaveFileDialog { Filter = Lang.L("GlassDesk widget") + " (*.glasswidget)|*.glasswidget", FileName = SafeName(d.Name) + ".glasswidget" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                try { MyWidgets.ExportTo(d, dlg.FileName); }
                catch (Exception ex) { Program.Log(ex); MessageBox.Show(Lang.L("Couldn't save the file.") + "\n" + ex.Message, "GlassDesk"); }
            }
        }
        static string SafeName(string n) { foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_'); return n.Trim().Length == 0 ? "widget" : n.Trim(); }

        /// <summary>Adds a widget file someone shared. Shows what its buttons would open first.</summary>
        public WDesign ImportMine(string file)
        {
            try
            {
                var peek = WDesign.Load(file);
                var targets = MyWidgets.Targets(peek);
                string msg = string.Format(Lang.L("Add the widget “{0}”?"), peek.Name);
                if (peek.IsCode) { msg += "\n\n" + Lang.L("What it can do") + ":"; foreach (var r in Market.Rights(peek)) msg += "\n  •  " + r[1]; }
                if (targets.Count > 0)
                    msg += "\n\n" + Lang.L("Its buttons open:") + "\n  " + string.Join("\n  ", targets.ToArray()) + "\n\n" + Lang.L("Each one asks you before it opens the first time.");
                msg += "\n\n" + Lang.L("Widgets can contain mistakes or show wrong information. Only add this one if you trust who made it.");
                if (MessageBox.Show(msg, "GlassDesk", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return null;
                var d = MyWidgets.Import(file);
                PutOnDesktop(d, true);
                return d;
            }
            catch (Exception ex) { Program.Log(ex); MessageBox.Show(Lang.L("This file isn't a GlassDesk widget, or it's damaged.") + "\n" + ex.Message, "GlassDesk"); return null; }
        }

        /// <summary>Keeps your widgets current: every second for seconds, a clock face or music, every couple of
        /// seconds for CPU and memory, and when the minute changes for the time and the date.</summary>
        void MineTick()
        {
            if (Paused || hiddenByUser) return;
            mineTick++;
            var now = Now;
            bool minute = now.Minute != mineMinute;
            mineMinute = now.Minute;
            bool stats = false;
            foreach (var w in mine.Values)
            {
                if (!w.Visible || w.IsRolled) continue;
                var d = w.Design;
                bool slow = Settings.LowPower;
                if (d.IsCode)
                {
                    if (d.UsesStats) stats = true; if (d.Uses("music") && music != null) music.Listen(); if (d.Uses("weather") && weather != null && !preview) weather.Wake();
                    w.CodeTick(slow); continue;
                }
                bool redraw = (d.UsesSeconds && (!slow || mineTick % 5 == 0))
                    || ((d.UsesStats || d.Uses("music") || d.Uses("weather")) && mineTick % (slow ? 5 : 2) == 0)
                    || minute;
                if (d.UsesStats) stats = true;
                if (d.Uses("music") && music != null) music.Listen();
                if (d.Uses("weather") && weather != null && !preview) weather.Wake();
                if (redraw) w.Redraw();
            }
            if (stats && !system.Visible && mineTick % (Settings.LowPower ? 5 : 2) == 0) Stats.Sample();
        }

        /// <summary>The "What's new" window after an update.</summary>
        public void ShowWhatsNew(Version from)
        {
            var tips = WhatsNew.Since(from, VersionNumber);
            if (tips.Count == 0) return;
            var w = new WelcomeForm(this, string.Format(Lang.L("GlassDesk {0} is here"), Version),
                string.Format(Lang.L("What's new since version {0}, the one you had."), WhatsNew.Short(from)), tips, Lang.L("Got it"));
            w.Show(); w.Activate();
        }

        /// <summary>Asks people who updated whether they want the new dock (once).</summary>
        public void AskAboutDock(Action then)
        {
            var f = new DockAskForm(this, yes =>
            {
                Settings.DockAsked = true;
                if (yes) Settings.DockOn = true;
                Settings.Save();
                if (yes) ApplyDock();
                if (then != null) then();
            });
            f.Show(); f.Activate();
        }

        // =============================================================== the dock
        /// <summary>Starts, updates or stops the dock to match the settings.</summary>
        public void ApplyDock()
        {
            if (preview) return;
            if (Settings.DockOn && Native.IsWindows)
            {
                if (Dock == null || Dock.IsDisposed)
                {
                    if (dockStarting) return;
                    // step 1: the Windows taskbar goes away; step 2 (a moment later, once Windows has given
                    // the screen back): the dock appears at the very bottom
                    dockStarting = true;
                    taskbarFirst = true; ApplyTaskbar(); taskbarFirst = false;
                    var wait = new Timer { Interval = Settings.DockTaskbar == "keep" ? 10 : 650 };
                    wait.Tick += delegate
                    {
                        wait.Stop(); wait.Dispose(); dockStarting = false;
                        if (!Settings.DockOn || (Dock != null && !Dock.IsDisposed)) return;
                        Dock = new DockWindow(this); Dock.Start();
                        ApplyTaskbar();
                        ApplyDock();   // the menu bar and fences
                    };
                    wait.Start();
                    return;
                }
                else { Dock.Relayout(); Dock.Kick(); }
            }
            else if (Dock != null)
            {
                var d = Dock; Dock = null;
                d.Shutdown(); d.Close(); d.Dispose();
            }
            // the menu bar comes with the dock
            bool bar = Settings.DockOn && Settings.MenuBarOn && Native.IsWindows;
            if (bar && (Bar == null || Bar.IsDisposed)) { Bar = new MenuBar(this); Bar.Start(); }
            else if (bar) Bar.Place();
            else if (Bar != null) { var b = Bar; Bar = null; b.Shutdown(); b.Close(); b.Dispose(); }
            ApplyTaskbar();
            // fences that live in the dock leave the desktop (and come back when the dock is off)
            bool any = false;
            foreach (var f in fences.Values) if (Settings.DockFences.Contains(f.Id)) any = true;
            if (any) Rebuild();
        }

        static string TaskbarMark { get { return Path.Combine(Settings.Folder, "taskbar-hidden-by-glassdesk"); } }
        /// <summary>Hides the Windows taskbar while the dock replaces it (and only then).</summary>
        bool dockStarting, taskbarFirst;
        public void ApplyTaskbar()
        {
            if (preview || !Native.IsWindows) return;
            string mode = Settings.DockOn && (Dock != null || taskbarFirst) ? Settings.DockTaskbar : "keep";
            if (mode != "keep")
            {
                if (!File.Exists(TaskbarMark))
                {
                    // remember how the taskbar was, so it can always be put back exactly
                    try { Directory.CreateDirectory(Settings.Folder); File.WriteAllText(TaskbarMark, DockNative.TaskbarAutoHidden() ? "auto" : "normal"); } catch { }
                }
                DockNative.TaskbarAutoHide(true);     // windows get the whole screen; the dock takes the taskbar's place
                DockNative.ShowTaskbar(mode != "hide");
            }
            else RestoreTaskbar();
        }
        /// <summary>Windows 11 brings its taskbar back by itself now and then (Start, notifications, a new monitor);
        /// once a second this puts it away again while the dock replaces it.</summary>
        public void KeepTaskbarHidden()
        {
            if (preview || !Native.IsWindows || !Settings.DockOn || Dock == null) return;
            string mode = Settings.DockTaskbar;
            if (mode == "keep") return;
            if (!DockNative.TaskbarAutoHidden()) DockNative.TaskbarAutoHide(true);
            if (mode == "hide")
            {
                IntPtr t = DockNative.Taskbar();
                if (t != IntPtr.Zero && Native.IsWindowVisible(t)) DockNative.ShowTaskbar(false);
            }
        }

        /// <summary>Brings the taskbar back the way it was before GlassDesk hid it.</summary>
        public static void RestoreTaskbar()
        {
            if (!Native.IsWindows) return;
            try
            {
                if (!File.Exists(TaskbarMark)) return;
                string was = File.ReadAllText(TaskbarMark).Trim();
                DockNative.ShowTaskbar(true);
                DockNative.TaskbarAutoHide(was == "auto");
                File.Delete(TaskbarMark);
            }
            catch { DockNative.ShowTaskbar(true); }
        }

        /// <summary>Ctrl + Alt + X: when something looks wrong. Turns the dock off, brings the taskbar back
        /// and puts every fence and widget back on the screen.</summary>
        public void Rescue()
        {
            Safe("rescue", delegate
            {
                if (Peeking) EndPeek();
                if (Dock != null) Dock.ClosePopups();
                Settings.DockOn = false;
                Settings.DockHideTaskbar = false; Settings.DockTaskbar = "keep";
                Settings.Save();
                ApplyDock();
                RestoreTaskbar();
                DockNative.ShowTaskbar(true);
                if (hiddenByUser) FinishToggle();
                // panels that ended up off the screen get a new spot
                foreach (var w in Windows)
                {
                    Rectangle r;
                    if (Settings.Positions.TryGetValue(w.Id, out r) && !OnSomeScreen(r)) Settings.Positions.Remove(w.Id);
                }
                Settings.Save();
                Rebuild();
                if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.RefreshPage();
            });
            Notify(Lang.L("GlassDesk: everything is back"), Lang.L("The dock is off and the taskbar is back. Turn the dock on again in Settings › Dock."), delegate { ShowSettings(SettingsForm.DockPage); });
        }

        Action escAction;
        /// <summary>While a dock popup is open, Esc closes it.</summary>
        public void SetEscape(Action a)
        {
            escAction = a;
            if (hotkey != null) hotkey.Set(6, a != null, Keys.Escape, 0);
        }
        void OnEscape()
        {
            var a = escAction;
            if (a != null) { SetEscape(null); a(); }
            else EndPeek();
        }

        public FenceWindow FenceById(string id) { FenceWindow f; return id != null && fences.TryGetValue(id, out f) ? f : null; }
        public List<FenceWindow> AllFences() { var l = new List<FenceWindow>(fences.Values); l.Sort((a, b) => string.Compare(a.Caption, b.Caption, StringComparison.CurrentCultureIgnoreCase)); return l; }

        /// <summary>The list of old files GlassDesk could tidy. Nothing moves until you press Tidy.</summary>
        public void ShowCleanup(bool fromReminder)
        {
            Cleanup.Review(fromReminder);
        }

        Action balloonClick;
        /// <summary>A Windows notification from the tray icon; clicking it runs onClick.</summary>
        public void Notify(string title, string text, Action onClick)
        {
            balloonClick = onClick;
            tray.ShowBalloonTip(8000, title, text, ToolTipIcon.Info);
        }

        // =============================================================== rules + search
        /// <summary>Fences that can hold desktop items, as (id, name) pairs for menus and dialogs.</summary>
        /// <summary>After importing a layout: read settings again and redraw everything.</summary>
        public void ReloadSettings()
        {
            Settings = Settings.Load();
            ApplySettings();
            PlaceAll();
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.RestyleSoon();
        }

        /// <summary>The wallpaper changed: make a new blurred copy and repaint every panel.</summary>
        public void RefreshBackdrop()
        {
            Backdrop.Clear();
            if (Settings.WallAccent) { ApplySettings(); return; }
            foreach (var w in Windows) if (w.Visible) w.Redraw();
            if (Dock != null && !Dock.IsDisposed) Dock.Kick();
        }

        public List<KeyValuePair<string, string>> FenceChoices()
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (string id in Settings.CustomFences) { string t; list.Add(new KeyValuePair<string, string>(id, Settings.Titles.TryGetValue(id, out t) ? t : "My fence")); }
            foreach (var c in Organizer.Categories) { string t; list.Add(new KeyValuePair<string, string>("cat." + c[0], Settings.Titles.TryGetValue("cat." + c[0], out t) ? t : c[1])); }
            return list;
        }
        public string FenceName(string id)
        {
            foreach (var kv in FenceChoices()) if (kv.Key == id) return kv.Value;
            return "a deleted fence";
        }

        public void AddRule(string preselect)
        {
            using (var d = new RuleDialog(this, FenceChoices(), preselect))
                if (d.ShowDialog() == DialogResult.OK)
                {
                    Settings.Rules.Add(new[] { d.Pattern, d.FenceId });
                    Settings.Save(); Rebuild();
                    if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.RefreshPage();
                }
        }

        LauncherForm search;
        public LauncherForm MakeLauncher()
        {
            var items = new List<KeyValuePair<DesktopItem, string>>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in fences.Values)
                foreach (var it in f.Items)
                    if (seen.Add(it.Path)) items.Add(new KeyValuePair<DesktopItem, string>(it, f.Caption));
            items.Sort((a, b) => string.Compare(a.Key.Name, b.Key.Name, StringComparison.CurrentCultureIgnoreCase));
            // every app installed on the PC (its Start menu shortcut), after the desktop items
            var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            foreach (var kv in items) names.Add(kv.Key.Name);
            var apps = new List<KeyValuePair<DesktopItem, string>>();
            foreach (var it in InstalledApps()) if (names.Add(it.Name)) apps.Add(new KeyValuePair<DesktopItem, string>(it, LauncherForm.AppsTag));
            apps.Sort((a, b) => string.Compare(a.Key.Name, b.Key.Name, StringComparison.CurrentCultureIgnoreCase));
            items.AddRange(apps);
            return new LauncherForm(this, items);
        }

        List<DesktopItem> appCache; DateTime appCacheAt;
        /// <summary>The apps in the Start menu (for everyone and for you), without uninstallers and help files.</summary>
        internal List<DesktopItem> InstalledApps()
        {
            if (preview) return PreviewData.Apps();
            if (appCache != null && (DateTime.Now - appCacheAt).TotalMinutes < 5) return appCache;
            var list = new List<DesktopItem>();
            var seen = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            string[] roots =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            };
            string[] skip = { "uninstall", "deinstall", "remove ", "readme", "read me", "help", "documentation", "manual", "license", "website", "release notes", "changelog" };
            foreach (string root in roots)
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                try
                {
                    foreach (string f in Directory.GetFiles(root, "*.*", SearchOption.AllDirectories))
                    {
                        string ext = Path.GetExtension(f).ToLowerInvariant();
                        if (ext != ".lnk" && ext != ".url" && ext != ".appref-ms") continue;
                        string n = Path.GetFileNameWithoutExtension(f), nl = n.ToLowerInvariant();
                        bool bad = false; foreach (string s in skip) if (nl.Contains(s)) { bad = true; break; }
                        if (bad || !seen.Add(n)) continue;
                        list.Add(new DesktopItem(f, false));
                    }
                }
                catch (Exception ex) { Program.Log(ex); }
            }
            if (appCache != null) foreach (var it in appCache) it.Dispose();
            appCache = list; appCacheAt = DateTime.Now;
            return list;
        }

        public const string UnsortedId = "cust.unsorted";

        public void ShowOrganize() { MakeOrganize().Show(); }

        public OrganizeForm MakeOrganize()
        {
            var groups = new List<OrganizeForm.Group>();
            var ticked = new HashSet<DesktopItem>();
            var byId = new Dictionary<string, OrganizeForm.Group>();
            foreach (var f in fences.Values)
            {
                if (!f.HoldsDesktopItems || f.Id == UnsortedId) continue;
                var g = new OrganizeForm.Group { Id = f.Id, Title = f.Caption };
                foreach (var it in f.Items) if (!it.IsRecycleBin) { g.Items.Add(it); ticked.Add(it); }
                groups.Add(g); byId[f.Id] = g;
            }
            FenceWindow un;
            if (fences.TryGetValue(UnsortedId, out un))
                foreach (var it in un.Items)
                {
                    string id = "cat." + Organizer.CategoryOf(it);
                    OrganizeForm.Group g;
                    if (!byId.TryGetValue(id, out g)) { g = new OrganizeForm.Group { Id = id, Title = Organizer.CategoryName(Organizer.CategoryOf(it)) }; groups.Add(g); byId[id] = g; }
                    g.Items.Add(it);
                }
            groups.Sort((a, b) => b.Items.Count.CompareTo(a.Items.Count));
            return new OrganizeForm(this, groups, ticked, ApplyOrganize);
        }

        void ApplyOrganize(HashSet<DesktopItem> sorted, List<DesktopItem> unsorted)
        {
            foreach (var it in sorted)
            {
                string pin;
                if (Settings.Pins.TryGetValue(it.Path, out pin) && pin == UnsortedId) Settings.Pins.Remove(it.Path);
            }
            foreach (var it in unsorted) if (!it.IsRecycleBin) Settings.Pins[it.Path] = UnsortedId;
            bool anyUnsorted = Settings.Pins.ContainsValue(UnsortedId);
            if (anyUnsorted && !Settings.CustomFences.Contains(UnsortedId)) { Settings.CustomFences.Add(UnsortedId); Settings.Titles[UnsortedId] = "Unsorted"; }
            if (!anyUnsorted && Settings.CustomFences.Contains(UnsortedId)) { Settings.CustomFences.Remove(UnsortedId); Settings.Positions.Remove(UnsortedId); }
            Settings.Save();
            Rebuild();
        }

        /// <summary>Liquid glass keeps full-size copies of the wallpaper in memory; ask before turning it on.</summary>
        /// <summary>Asks for a folder of your own photos for the clock, and switches the clock to them.</summary>
        /// <summary>Rolls every widget up to a small bar, or opens them all again.</summary>
        public void RollAll(bool up)
        {
            foreach (var w in Windows.ToArray()) { var wd = w as Widget; if (wd != null && !wd.IsDisposed) wd.Roll(up); }
        }

        public bool ChooseClockPhotos()
        {
            using (var fb = new FolderBrowserDialog { Description = Lang.L("Choose a folder with your photos for the clock") })
            {
                if (!string.IsNullOrEmpty(Settings.ClockPhotos)) fb.SelectedPath = Settings.ClockPhotos;
                else fb.SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                if (fb.ShowDialog() != DialogResult.OK) return false;
                Settings.ClockPhotos = fb.SelectedPath; Settings.ClockStyle = "mine"; Settings.Save(); ApplySettings();
                return true;
            }
        }

        public bool ConfirmLiquid()
        {
            if (Settings.GlassStyle == "liquid") return true;
            foreach (var v in Settings.WidgetStyles.Values) if (v == "mac") return true;   // already using it
            var r = MessageBox.Show(Lang.L("Liquid glass bends and blurs your wallpaper through every panel. To do that, GlassDesk keeps extra copies of your wallpaper in memory, so it uses more RAM (about 100–200 MB more, depending on your screen size).\n\nTurn on liquid glass?"),
                "GlassDesk", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            return r == DialogResult.Yes;
        }

        public void ShowWelcome()
        {
            var w = new WelcomeForm(this);
            w.Show(); w.Activate();
        }

        public void ShowSearch()
        {
            if (search != null && !search.IsDisposed) { search.Activate(); return; }
            search = MakeLauncher();
            search.FormClosed += delegate { search = null; };
            search.Show(); search.Activate();
        }

        // =============================================================== organizer
        public void RescanSoon()
        {
            if (rescanTimer == null) return;
            rescanTimer.Stop(); rescanTimer.Start();
        }

        public void Rebuild()
        {
            // 1. everything on the desktop (+ the Recycle Bin, since the Windows icons are hidden)
            var all = new List<DesktopItem>();
            if (!preview)
            {
                foreach (string folder in Organizer.DesktopFolders()) all.AddRange(Organizer.List(folder));
                all.Add(DesktopItem.RecycleBin());
            }
            else PreviewData.Fill(all);

            // 2. which fences can hold desktop items
            var holders = new Dictionary<string, List<DesktopItem>>();
            if (Settings.ShowFences)
            {
                foreach (var c in Organizer.Categories) if (Settings.CategoryOn(c[0])) holders["cat." + c[0]] = new List<DesktopItem>();
                foreach (string id in Settings.CustomFences) holders[id] = new List<DesktopItem>();
            }

            // 3. put each item where you dragged it, otherwise in its category
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in all)
            {
                present.Add(it.Path);
                string pin;
                string ruled = null;
                if (!it.IsRecycleBin)
                    foreach (var rule in Settings.Rules)
                        if (holders.ContainsKey(rule[1]) && Organizer.Matches(rule[0], Path.GetFileName(it.Path))) { ruled = rule[1]; break; }
                if (Settings.Pins.TryGetValue(it.Path, out pin) && holders.ContainsKey(pin)) holders[pin].Add(it);
                else if (ruled != null) holders[ruled].Add(it);
                else
                {
                    string id = "cat." + Organizer.CategoryOf(it);
                    if (holders.ContainsKey(id)) holders[id].Add(it);
                }
            }
            if (!preview)
            {
                bool pruned = false;
                foreach (string path in new List<string>(Settings.Pins.Keys))
                    if (!present.Contains(path)) { Settings.Pins.Remove(path); pruned = true; }
                if (pruned) Settings.Save();
            }

            // 4. create / update fence windows
            var keep = new HashSet<string>();
            foreach (var c in Organizer.Categories)
            {
                string id = "cat." + c[0];
                List<DesktopItem> items;
                if (!holders.TryGetValue(id, out items)) continue;
                if (Settings.HideEmptyFences && items.Count == 0) continue;
                keep.Add(id);
                GetFence(id, c[0], c[1], FenceKind.Category).SetItems(items);
            }
            foreach (string id in Settings.CustomFences)
            {
                List<DesktopItem> items;
                if (!holders.TryGetValue(id, out items)) continue;
                keep.Add(id);
                GetFence(id, id, "New fence", FenceKind.Custom).SetItems(items);
            }
            foreach (string folder in Settings.FolderFences)
            {
                string id = "fold." + Organizer.Hash(folder);
                keep.Add(id);
                string name = Path.GetFileName(folder.TrimEnd('\\', '/'));
                GetFence(id, folder, string.IsNullOrEmpty(name) ? folder : name, FenceKind.Folder)
                    .SetItems(preview ? new List<DesktopItem>() : Organizer.List(folder));
            }
            foreach (var id in new List<string>(fences.Keys))
                if (!keep.Contains(id))
                {
                    var f = fences[id]; fences.Remove(id); Windows.Remove(f);
                    foreach (var it in f.Items) it.Dispose();
                    f.Close(); f.Dispose();
                }
            groupHidden.Clear();   // every panel gets its own wanted state again right below
            foreach (var f in fences.Values) f.Wanted = !(Settings.DockOn && Settings.DockFences.Contains(f.Id) && !preview);
            clock.Wanted = Settings.ShowClock; system.Wanted = Settings.ShowSystem;
            calendar.Wanted = Settings.ShowCalendar; notes.Wanted = Settings.ShowNotes;
            weather.Wanted = Settings.ShowWeather; todo.Wanted = Settings.ShowTodo; photos.Wanted = Settings.ShowPhotos;
            countdown.Wanted = Settings.ShowCountdown; quote.Wanted = Settings.ShowQuote; github.Wanted = Settings.ShowGitHub; network.Wanted = Settings.ShowNetwork; focus.Wanted = Settings.ShowFocus; music.Wanted = Settings.ShowMusic; day.Wanted = Settings.ShowDay; quick.Wanted = Settings.ShowQuick; game.Wanted = Settings.ShowGame;
            foreach (var w in mine.Values) w.Wanted = Settings.MyWidgets.Contains(w.Design.Id);
            ApplyGroups();
            if (!preview) UpdateWatchers();
            PlaceAll();
        }

        FenceWindow GetFence(string id, string key, string caption, FenceKind kind)
        {
            FenceWindow f;
            if (!fences.TryGetValue(id, out f))
            {
                f = new FenceWindow(this, id, key, caption, kind);
                fences[id] = f; Windows.Add(f);
            }
            string t;
            f.Caption = Settings.Titles.TryGetValue(id, out t) ? t : caption;
            return f;
        }

        /// <summary>Fences that hold desktop items (categories + your own), in screen order.</summary>
        public List<FenceWindow> DesktopFences()
        {
            var list = new List<FenceWindow>();
            foreach (var f in fences.Values) if (f.HoldsDesktopItems) list.Add(f);
            list.Sort((a, b) => a.Kind != b.Kind ? (a.Kind == FenceKind.Custom ? -1 : 1) : string.Compare(a.Caption, b.Caption, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        public void Pin(string path, string fenceId)
        {
            // pinning an item back into its own category is the same as no pin
            if (fenceId.StartsWith("cat.") && fenceId == "cat." + Organizer.CategoryOf(new DesktopItem(path, Directory.Exists(path) || path == DesktopItem.RecycleBinPath)))
                Settings.Pins.Remove(path);
            else Settings.Pins[path] = fenceId;
        }

        public void Unpin(string path) { Settings.Pins.Remove(path); }

        /// <summary>Moves an item into a fence (from the right-click menu).</summary>
        public void MoveToFence(string path, FenceWindow target)
        {
            if (target.IsFolder) return;
            if (path == DesktopItem.RecycleBinPath || Organizer.IsOnDesktop(path))
            {
                Pin(path, target.Id); Settings.Save(); Rebuild();
                return;
            }
            string desk = Organizer.UserDesktop;
            if (Native.ShellTransfer(IntPtr.Zero, new[] { path }, desk, false))
            {
                Pin(Path.Combine(desk, Path.GetFileName(path.TrimEnd('\\'))), target.Id);
                Settings.Save();
            }
            RescanSoon();
        }

        /// <summary>Asks for a name and creates a new empty fence. Returns it, or null if cancelled.</summary>
        public FenceWindow NewFence()
        {
            string name = InputBox.Ask("New fence", "My fence", Theme);
            if (name == null) return null;
            name = name.Trim();
            if (name.Length == 0) name = "My fence";
            string id = "cust." + Guid.NewGuid().ToString("N").Substring(0, 8);
            Settings.CustomFences.Add(id);
            Settings.Titles[id] = name;
            if (!Settings.ShowFences) { Settings.ShowFences = Settings.HideDesktopIcons = true; if (!preview) ApplySystemSettings(); }
            Settings.Save();
            Rebuild();
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.RefreshPage();
            FenceWindow f;
            return fences.TryGetValue(id, out f) ? f : null;
        }

        public void DeleteCustomFence(string id)
        {
            string name;
            Settings.Titles.TryGetValue(id, out name);
            if (MessageBox.Show("Delete the fence \"" + (name ?? "fence") + "\"?\n\nIts items go back to their normal fences. No files are deleted.", "GlassDesk",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Settings.CustomFences.Remove(id);
            foreach (var kv in new List<KeyValuePair<string, string>>(Settings.Pins)) if (kv.Value == id) Settings.Pins.Remove(kv.Key);
            Settings.Titles.Remove(id); Settings.Positions.Remove(id); Settings.Collapsed.Remove(id);
            Settings.Save();
            Rebuild();
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.RefreshPage();
        }

        void UpdateWatchers()
        {
            var folders = new List<string>(Organizer.DesktopFolders());
            foreach (string f in Settings.FolderFences) if (Directory.Exists(f)) folders.Add(f);
            string key = string.Join("|", folders.ToArray());
            if (key == watchKey) return;
            watchKey = key;
            foreach (var w in watchers) w.Dispose();
            watchers.Clear();
            foreach (string f in folders)
            {
                try
                {
                    var w = new FileSystemWatcher(f) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes, InternalBufferSize = 8192 };
                    FileSystemEventHandler h = (s, e) => { try { invoker.BeginInvoke(new Action(RescanSoon)); } catch { } };
                    w.Created += h; w.Deleted += h; w.Changed += h;
                    w.Renamed += (s, e) => { try { invoker.BeginInvoke(new Action(RescanSoon)); } catch { } };
                    w.EnableRaisingEvents = true;
                    watchers.Add(w);
                }
                catch { }
            }
        }

        // =============================================================== layout
        public Rectangle WorkArea
        {
            get { return preview ? new Rectangle(0, 0, 1920, 1032) : Screen.PrimaryScreen.WorkingArea; }
        }

        static bool OnSomeScreen(Rectangle r)
        {
            foreach (var s in Screen.AllScreens)
            {
                var i = Rectangle.Intersect(s.WorkingArea, r);
                if (i.Width > 60 && i.Height > 30) return true;
            }
            return false;
        }

        public void PlaceAll()
        {
            Rectangle wa = WorkArea;
            int m = Theme.S(18);
            bool changed = false;
            var taken = new List<Rectangle>();
            var pending = new List<GlassWindow>();
            var placed = new List<KeyValuePair<GlassWindow, Rectangle>>();
            var toHide = new List<GlassWindow>();

            // windows you already placed keep their spot
            foreach (var w in Windows)
            {
                bool show = w.Wanted && !hiddenByUser;
                if (!show) { if (w.Visible) toHide.Add(w); continue; }
                Rectangle saved;
                if (Settings.Positions.TryGetValue(w.Id, out saved) && (preview || OnSomeScreen(saved)))
                {
                    var r = new Rectangle(saved.Location, w.PreferredPanelSize(saved.Size));
                    if (!preview) r = KeepOnScreen(r);
                    taken.Add(r); placed.Add(new KeyValuePair<GlassWindow, Rectangle>(w, r));
                }
                else pending.Add(w);
            }
            // new ones go into free space: widgets from the right, fences from the left
            foreach (var w in pending)
            {
                Size size = w.PreferredPanelSize(Size.Empty);
                var r = new Rectangle(FindFreeSpot(size, w is Widget, taken, wa, m), size);
                taken.Add(r); placed.Add(new KeyValuePair<GlassWindow, Rectangle>(w, r));
                Size store = size;
                if (w is FenceWindow && Settings.Collapsed.Contains(w.Id)) store.Height = Theme.S(220);
                Settings.Positions[w.Id] = new Rectangle(r.Location, store);
                changed = true;
            }
            foreach (var kv in placed)
            {
                var win = kv.Key; var rect = kv.Value;
                Safe("panel " + win.Id, delegate
                {
                    // move and draw it first, then show it: no flash of an old picture in an old spot
                    win.SetPanelBounds(rect);
                    if (!preview && !win.Visible)
                    {
                        win.RedrawBeforeShow();   // a hidden window isn't drawn by SetPanelBounds; without this it would show empty
                        win.Show();
                        win.Redraw();
                    }
                });
            }
            // hide after the others are showing, so switching inside a stack never leaves a gap
            foreach (var w in toHide) w.Hide();
            if (changed && !preview) Settings.Save();
        }

        /// <summary>A panel that hangs past the edge of its screen (after a resolution or monitor change) is moved fully back on.</summary>
        static Rectangle KeepOnScreen(Rectangle r)
        {
            Rectangle wa = Screen.FromRectangle(r).WorkingArea;
            int w = Math.Min(r.Width, wa.Width), h = Math.Min(r.Height, wa.Height);
            int x = Math.Max(wa.Left, Math.Min(r.X, wa.Right - w));
            int y = Math.Max(wa.Top, Math.Min(r.Y, wa.Bottom - h));
            return new Rectangle(x, y, r.Width, r.Height);
        }

        Point FindFreeSpot(Size s, bool fromRight, List<Rectangle> taken, Rectangle wa, int m)
        {
            int colStep = Math.Max(s.Width, Theme.S(fromRight ? 320 : 372)) + m;
            for (int col = 0; col < 20; col++)
            {
                int x = fromRight ? wa.Right - m - s.Width - col * colStep : wa.Left + m + col * colStep;
                if (x < wa.Left || x + s.Width > wa.Right) break;
                int y = wa.Top + m;
                while (y + s.Height <= wa.Bottom - m || y == wa.Top + m)
                {
                    var r = new Rectangle(x, y, s.Width, s.Height);
                    int blockBottom = -1;
                    foreach (var t in taken)
                        if (Rectangle.Inflate(t, m - 1, m - 1).IntersectsWith(r)) blockBottom = Math.Max(blockBottom, t.Bottom);
                    if (blockBottom < 0) return r.Location;
                    y = blockBottom + m;
                    if (y + s.Height > wa.Bottom - m) break;
                }
            }
            return new Point(wa.Left + m + Theme.S(40), wa.Top + m + Theme.S(40));   // screen is full: overlap a little
        }

        public void PlaceWindow(GlassWindow w)
        {
            Rectangle saved;
            if (!Settings.Positions.TryGetValue(w.Id, out saved)) { PlaceAll(); return; }
            w.SetPanelBounds(new Rectangle(saved.Location, w.PreferredPanelSize(saved.Size)));
        }

        public void SaveZoom(string id, float zoom)
        {
            int pct = (int)Math.Round(zoom * 100);
            if (pct == 100) Settings.WidgetZoom.Remove(id); else Settings.WidgetZoom[id] = pct;
        }

        /// <summary>Widgets with their own layouts switch layout; the others zoom (Small 80%, Large 130%).</summary>
        public void SetWidgetSize(Widget w, string kind)
        {
            if (w.HasLayouts) { Settings.WidgetSizes[w.Id] = kind; Settings.WidgetZoom.Remove(w.Id); }
            else { int pct = kind == "small" ? 80 : kind == "large" ? 130 : 100; if (pct == 100) Settings.WidgetZoom.Remove(w.Id); else Settings.WidgetZoom[w.Id] = pct; }
            Settings.Save();
            PlaceWindow(w);
            w.Redraw();
        }

        public void ResetZoom(Widget w)
        {
            Settings.WidgetZoom.Remove(w.Id);
            Settings.Save();
            PlaceWindow(w);
        }

        public void SavePosition(string id, Rectangle r)
        {
            Rectangle old;
            if (Settings.Collapsed.Contains(id) && Settings.Positions.TryGetValue(id, out old)) r.Height = old.Height;
            Settings.Positions[id] = r;
            Settings.Save();
        }

        public void ResetLayout(bool fencesToo)
        {
            foreach (var w in Windows)
                if (fencesToo ? w is FenceWindow : w is Widget) Settings.Positions.Remove(w.Id);
            if (fencesToo) Settings.Collapsed.Clear();
            Settings.Save();
            PlaceAll();
        }

        public int VisibleCount { get { int n = 0; foreach (var w in Windows) if (w.Visible) n++; return n; } }

        // =============================================================== settings
        /// <summary>"Match my wallpaper": take the accent from the wallpaper of the main screen.</summary>
        void PickWallpaperAccent()
        {
            if (!Settings.WallAccent) return;
            try
            {
                Rectangle scr = preview ? new Rectangle(0, 0, 1920, 1080) : Screen.PrimaryScreen.Bounds;
                Color c = Backdrop.Accent(scr);
                if (!c.IsEmpty) Settings.Accent = c;
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        /// <summary>Glass or macOS look for one widget (null id = every widget).</summary>
        public void SetWidgetStyle(string id, string style)
        {
            if (id == null) { foreach (var w in AllWidgetIds()) Settings.WidgetStyles[w] = style; }
            else Settings.WidgetStyles[id] = style;
            Settings.Save(); ApplySettings();
        }
        public string[] AllWidgetIds()
        {
            var l = new List<string> { "clock", "system", "calendar", "notes", "todo", "countdown", "quote", "github", "network", "focus", "music", "day", "quick", "game", "weather", "photos" };
            foreach (var w in mine.Values) l.Add(w.Id);
            return l.ToArray();
        }

        public void ApplySettings()
        {
            GlassBehind.Look = Settings.GlassLook; GlassBehind.Amount = Settings.GlassAmount;
            if (!preview) { ScreenCorners.Apply(this); DynamicWallpaper.Check(this); StartKey.Start(this); }
            // (3.3) DirectX on strong PCs: the graphics card blurs the glass and hands over the picture behind the dock.
            // If either crashed GlassDesk last time, it stays off.
            if (!preview)
            {
                if (GpuGlass.CheckLastRun()) { Settings.DockGraphics = "standard"; Settings.DockGpuGlass = false; Settings.Save(); }
                if (DxCapture.CrashedLastTime()) { Settings.DockDxCrashed = true; Settings.Save(); }
                GpuInfo.Detect();
            }
            bool gpu = Settings.DockGraphics == "directx" || (Settings.DockGraphics == "auto" && GpuInfo.HighEnd);
            if (GpuGlass.Wanted != gpu) { GpuGlass.Wanted = gpu; GpuGlass.Gen++; }
            // (3.3) liquid glass everywhere (the dock, the top bar and the panels): no blur, a bent rim
            GlassBehind.LiquidOn = Settings.RealGlass && (Settings.GlassLook == "" || Settings.GlassLook == "liquid");
            GlassBehind.CopyScreen = Settings.DockCapture != "wallpaper";
            GlassBehind.UseDx = !Settings.DockDxCrashed && (Settings.DockGraphics == "directx" || (Settings.DockGraphics == "auto" && GpuInfo.HighEnd));
            GlassBehind.LowPower = Settings.LowPower;
            GlassBehind.Scale = DpiScale;
            PickWallpaperAccent();
            bool wasDark = Theme.Dark; Color oldAccent = Theme.Accent; float oldScale = Theme.Scale;
            Theme = Theme.From(Settings, DpiScale);
            if (oldScale != Theme.Scale) Gfx.ClearFonts();
            if (oldAccent.ToArgb() != Theme.Accent.ToArgb())
            {
                var old = AppIcon; AppIcon = MakeIcon(Theme.Accent); tray.Icon = AppIcon;
                if (settingsForm != null) settingsForm.Icon = AppIcon;
                if (old != null) old.Dispose();
            }
            Rebuild();
            ScheduleClock();
            statsTimer.Interval = Settings.LowPower ? 5000 : 2000;
            photos.IntervalChanged();
            if (Wallpaper != null) Wallpaper.Apply();
            ApplySystemSettings();
            if (Dock != null && !Dock.IsDisposed) { Dock.Relayout(); Dock.Kick(); }
            if (Bar != null && !Bar.IsDisposed) Bar.Place();
            if (wasDark != Theme.Dark || oldAccent.ToArgb() != Theme.Accent.ToArgb())
            {
                BuildTrayMenu();
                if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.RestyleSoon();
            }
        }

        void ApplySystemSettings()
        {
            // hotkey
            if (hotkey == null && Native.IsWindows) hotkey = new HotkeyWindow(this);
            if (hotkey != null) { hotkey.Set(1, Settings.Hotkey, Keys.G); hotkey.Set(2, Settings.SearchHotkey, Keys.F); hotkey.Set(3, Settings.PeekHotkey, Keys.Space); hotkey.Set(5, true, Keys.X); hotkey.Set(8, true, Keys.L); hotkey.Set(9, true, Keys.Up);
                hotkey.Set(10, Settings.CycleKey, Keys.Oemtilde, 0x8 /*WIN*/);   // (3.2) Win + ` : the app's next window
                // Spotlight: Win + Space, or Ctrl + Shift + Space when Windows keeps Win + Space for itself
                if (Settings.SpotlightOn) { if (spotKeySet) { } else if (!hotkey.Set(7, true, Keys.Space, 0x8 /*WIN*/)) { hotkey.Set(7, false, Keys.Space, 0); SpotlightKey = hotkey.Set(7, true, Keys.Space, 0x2 | 0x4) ? "Ctrl + Shift + Space" : ""; } else SpotlightKey = "Win + Space"; spotKeySet = true; }
                else { hotkey.Set(7, false, Keys.Space, 0); spotKeySet = false; } }
            // hot corners
            if (corners == null && !preview) corners = new HotCorners(this);
            if (corners != null) corners.Apply();
            // double-click the desktop to hide everything
            // desktop icons
            if (Settings.HideDesktopIcons) { Native.SetDesktopIconsVisible(false); iconsHiddenByUs = true; }
            else if (iconsHiddenByUs) { Native.SetDesktopIconsVisible(true); iconsHiddenByUs = false; }
        }

        /// <summary>(3.5.1) Fences take the place of the normal desktop icons, so the two always change together.</summary>
        public void SetFences(bool on) { Settings.ShowFences = Settings.HideDesktopIcons = on; Settings.Save(); ApplySettings(); BuildTrayMenu(); }
        /// <summary>(3.5.1) Just the widgets: no dock, no top bar, no fences, and your normal desktop icons and taskbar.</summary>
        public void OnlyWidgets() { Settings.DockOn = false; Settings.DockAsked = true; SetFences(false); ApplyDock(); BuildTrayMenu(); }

        public void ShowSettings() { ShowSettings(-1); }
        public void ShowSettings(int page)
        {
            if (settingsForm == null || settingsForm.IsDisposed)
            {
                settingsForm = new SettingsForm(this, page < 0 ? 0 : page);
                settingsForm.FormClosed += delegate { settingsForm = null; };
                settingsForm.Show();
            }
            else
            {
                if (page >= 0) settingsForm.ShowPage(page);
                if (settingsForm.WindowState == FormWindowState.Minimized) settingsForm.WindowState = FormWindowState.Normal;
            }
            settingsForm.Activate();
        }

        // =============================================================== timers
        void ScheduleClock()
        {
            if (clockTimer == null) return;
            DateTime n = DateTime.Now;
            int ms = Settings.ShowSeconds && Settings.ShowClock ? 1000 - n.Millisecond : (60 - n.Second) * 1000 - n.Millisecond;
            clockTimer.Interval = Math.Max(50, ms + 15);
        }

        int iconCheck;
        void ClockTick()
        {
            ScheduleClock();
            CheckPause();
            if (!Paused && Backdrop.Changed()) RefreshBackdrop();   // e.g. a slideshow changed the wallpaper
            // keep the Windows desktop icons hidden (Explorer can bring them back when it restarts)
            if (Settings.HideDesktopIcons && !hiddenByUser && (++iconCheck % (Settings.ShowSeconds ? 30 : 1)) == 0)
            {
                Native.SetDesktopIconsVisible(false); iconsHiddenByUs = true;
            }
            if (Paused || hiddenByUser) return;
            if (clock.Visible) clock.Redraw();
            if (Now.Date != lastDay) { lastDay = Now.Date; if (calendar.Visible) calendar.Redraw(); if (countdown.Visible) countdown.Redraw(); if (quote.Visible) quote.Redraw(); Backup.Daily(this); }
        }

        bool? binFull;
        int binTick;
        /// <summary>The Recycle Bin can fill or empty without the desktop changing (deleting from Explorer,
        /// emptying it), so check it every few seconds and swap the full/empty icon when it changes.</summary>
        readonly List<System.IO.FileSystemWatcher> binWatchers = new List<System.IO.FileSystemWatcher>();
        /// <summary>Watch the bin folders too, so the icon changes right away instead of on the next check.</summary>
        void WatchRecycleBin()
        {
            foreach (string dir in Native.RecycleBinFolders())
                try
                {
                    var w = new System.IO.FileSystemWatcher(dir) { IncludeSubdirectories = false, NotifyFilter = System.IO.NotifyFilters.FileName | System.IO.NotifyFilters.DirectoryName };
                    System.IO.FileSystemEventHandler h = delegate { try { BeginInvokeUi(delegate { CheckRecycleBin(true); }); } catch { } };
                    w.Created += h; w.Deleted += h; w.Renamed += delegate { try { BeginInvokeUi(delegate { CheckRecycleBin(true); }); } catch { } };
                    w.EnableRaisingEvents = true;
                    binWatchers.Add(w);
                }
                catch { }
        }
        void BeginInvokeUi(Action a)
        {
            foreach (var f in fences.Values) if (f.IsHandleCreated && !f.IsDisposed) { f.BeginInvoke(a); return; }
            // no fences (dock only): any other GlassDesk window will do
            if (Dock != null && !Dock.IsDisposed && Dock.IsHandleCreated) { Dock.BeginInvoke(a); return; }
            if (Bar != null && !Bar.IsDisposed && Bar.IsHandleCreated) { Bar.BeginInvoke(a); return; }
            foreach (Form f in Application.OpenForms) if (f.IsHandleCreated && !f.IsDisposed) { f.BeginInvoke(a); return; }
        }
        /// <summary>Check the bin now and again in a moment (Windows takes a little while to finish emptying it).</summary>
        public void RecycleBinChangedSoon()
        {
            CheckRecycleBin(true);
            var t = new Timer { Interval = 900 };
            t.Tick += delegate { t.Stop(); t.Dispose(); CheckRecycleBin(true); };
            t.Start();
        }

        public void CheckRecycleBin(bool force = false)
        {
            if (!force && ++binTick % 2 != 0 && binFull.HasValue) return;
            bool full = Native.RecycleBinFull();
            if (binFull.HasValue && binFull.Value == full) return;
            binFull = full;
            foreach (var f in fences.Values)
            {
                bool hit = false;
                foreach (var it in f.Items) if (it.IsRecycleBin) { it.ResetIcon(); hit = true; }
                if (hit) f.Redraw();
            }
            if (Dock != null && !Dock.IsDisposed) Dock.BinChanged();
        }

        void StatsTick()
        {
            CheckPause();
            if (!preview) { GameBanner.Check(this); DynamicWallpaper.Check(this); if (Settings.ScreenCorners > 0) ScreenCorners.KeepOnTop(); }
            CheckRecycleBin();   // (3.2.6) always: a maximized window counts as "full screen" now the taskbar is hidden
            bool dockStats = Dock != null && !Dock.IsDisposed && Dock.WantsStats;
            if (Paused || (hiddenByUser || !system.Visible) && !dockStats) return;
            Stats.Sample();
            if (system.Visible && !hiddenByUser) system.Redraw();
        }

        void CheckPause()
        {
            bool p = Settings.PauseFullscreen && Native.FullScreenAppRunning();
            if (p == Paused) return;
            Paused = p;
            if (!Paused)
            {
                CheckRecycleBin(true);
                var list = new List<GlassWindow>(dirty); dirty.Clear();
                foreach (var w in list) w.Redraw();
                clock.Redraw();
            }
        }

        public void MarkDirty(GlassWindow w) { dirty.Add(w); }

        bool cleanRequest, cleanHidIcons;
        /// <summary>Double-click on the desktop: hide (or bring back) every panel and the desktop icons.</summary>
        public void ToggleClean()
        {
            if (fadingOut || Peeking) return;
            cleanRequest = !hiddenByUser;
            ToggleVisible();
        }

        // ---- peek: panels on top of your apps for a moment (Ctrl + Alt + Space) ----
        public static bool Peeking;
        PeekShade shade;
        public void Peek()
        {
            if (Peeking) { EndPeek(); return; }
            if (hiddenByUser) { ToggleVisible(); return; }
            var vis = Windows.FindAll(x => x.Visible && x.IsHandleCreated);
            if (vis.Count == 0 || !Native.IsWindows) return;
            Peeking = true;
            shade = new PeekShade(EndPeek);
            shade.Show();
            foreach (var w in vis)
            {
                Native.SetOwner(w.Handle, IntPtr.Zero);
                Native.SetWindowPos(w.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            if (hotkey != null) hotkey.Set(4, true, Keys.Escape, 0);
        }
        public void EndPeek()
        {
            if (!Peeking) return;
            Peeking = false;
            if (hotkey != null) hotkey.Set(4, false, Keys.Escape, 0);
            foreach (var w in Windows.ToArray())
            {
                if (w.IsDisposed || !w.IsHandleCreated) continue;
                Native.SetWindowPos(w.Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                w.ApplyStyle();
            }
            var s = shade; shade = null;
            if (s != null) { s.Close(); s.Dispose(); }
        }

        bool fadingOut;
        public void ToggleVisible()
        {
            if (fadingOut) return;
            if (!hiddenByUser && !Settings.LowPower)
            {
                // fade every panel out together, then hide them
                var vis = Windows.FindAll(x => x.Visible && x.IsHandleCreated);
                if (vis.Count > 0)
                {
                    fadingOut = true;
                    int left = vis.Count;
                    foreach (var w in vis) w.FadeTo(0f, 170, delegate { if (--left == 0) { fadingOut = false; FinishToggle(); } });
                    return;
                }
            }
            FinishToggle();
        }
        void FinishToggle()
        {
            hiddenByUser = !hiddenByUser;
            PlaceAll();
            if (Settings.HideDesktopIcons) Native.SetDesktopIconsVisible(hiddenByUser);
            // a double-click on the desktop hides the Windows icons too, for a clean wallpaper
            if (hiddenByUser && cleanRequest) { Native.SetDesktopIconsVisible(false); cleanHidIcons = true; }
            else if (!hiddenByUser && cleanHidIcons) { Native.SetDesktopIconsVisible(!Settings.HideDesktopIcons); cleanHidIcons = false; }
            cleanRequest = false;
            if (hiddenByUser && Settings.TrimMemory) Native.TrimMemory();
            BuildTrayMenu();
        }

        void OnDisplayChanged(object s, EventArgs e)
        {
            try { invoker.BeginInvoke(new Action(delegate { Theme = Theme.From(Settings, DpiScale); Gfx.ClearFonts(); SwitchDisplayLayout(); PlaceAll(); if (!preview) ScreenCorners.Apply(this); if (Dock != null && !Dock.IsDisposed) Dock.Relayout(); })); } catch { }
        }

        /// <summary>A short name for the monitors plugged in right now (their sizes and places).</summary>
        static string CurrentDisplayKey()
        {
            var parts = new List<string>();
            foreach (var sc in Screen.AllScreens) parts.Add(sc.Bounds.X + "_" + sc.Bounds.Y + "_" + sc.Bounds.Width + "_" + sc.Bounds.Height);
            parts.Sort(StringComparer.Ordinal);
            uint h = 2166136261;
            foreach (char c in string.Join("|", parts.ToArray())) { h ^= c; h *= 16777619; }
            return "d" + h.ToString("x8");
        }
        public int DisplayCount { get { return Screen.AllScreens.Length; } }
        public int SavedLayouts { get { return Settings.Layouts.Count; } }

        /// <summary>Docked or undocked: keep the old layout for the old monitors, and bring back the one saved for these monitors.</summary>
        void SwitchDisplayLayout()
        {
            if (preview || !Settings.PerDisplayLayouts) return;
            string key = CurrentDisplayKey();
            if (key == Settings.DisplayKey) return;
            if (!string.IsNullOrEmpty(Settings.DisplayKey)) Settings.Layouts[Settings.DisplayKey] = new Dictionary<string, Rectangle>(Settings.Positions);
            Dictionary<string, Rectangle> saved;
            if (Settings.Layouts.TryGetValue(key, out saved) && saved.Count > 0) Settings.Positions = new Dictionary<string, Rectangle>(saved);
            Settings.DisplayKey = key;
            Settings.Save();
        }

        // =============================================================== widget groups
        static readonly Dictionary<string, string> widgetNames = new Dictionary<string, string>
        {
            { "clock", "Clock" }, { "system", "System" }, { "calendar", "Calendar" }, { "notes", "Notes" }, { "weather", "Weather" },
            { "todo", "To-do" }, { "photos", "Photos" }, { "countdown", "Countdown" }, { "quote", "Quote" }, { "github", "GitHub" },
            { "network", "Network" }, { "focus", "Focus timer" }, { "music", "Music" }, { "day", "Today" }, { "quick", "Quick settings" }, { "game", "Game stats" },
        };
        static readonly Dictionary<string, string> customNames = new Dictionary<string, string>();
        public static string WidgetName(string id) { string n; return widgetNames.TryGetValue(id, out n) ? n : customNames.TryGetValue(id, out n) ? n : id; }

        /// <summary>The fences stacked with this one (as tabs), or null.</summary>
        public List<string> StackOf(string id) { var g = GroupOf(id); return g == null ? null : new List<string>(g); }
        List<string> GroupOf(string id) { foreach (var g in Settings.Groups) if (g.Contains(id)) return g; return null; }
        readonly HashSet<string> groupHidden = new HashSet<string>();   // panels hidden only because another one of their stack shows
        readonly Dictionary<string, List<string>> liveGroups = new Dictionary<string, List<string>>();   // id -> wanted members of its group

        /// <summary>Only the first wanted widget of each group shows; the rest wait in the same spot.</summary>
        void ApplyGroups()
        {
            // panels whose tabs may change must be drawn again, or they keep showing the old title
            var touched = new HashSet<string>(liveGroups.Keys);
            liveGroups.Clear();
            var byId = new Dictionary<string, GlassWindow>();
            foreach (var w in Windows) byId[w.Id] = w;
            // panels this hid last time are wanted again before working out the stacks anew;
            // otherwise switching one stack would break every other stack (and lose its tabs)
            foreach (string id in groupHidden) { GlassWindow hw; if (byId.TryGetValue(id, out hw)) hw.Wanted = true; }
            groupHidden.Clear();
            foreach (var g in Settings.Groups)
            {
                var wanted = new List<string>();
                foreach (string id in g) { GlassWindow w; if (byId.TryGetValue(id, out w) && w.Wanted) wanted.Add(id); }
                if (wanted.Count < 2) continue;
                foreach (string id in wanted) liveGroups[id] = wanted;
                for (int i = 1; i < wanted.Count; i++) { byId[wanted[i]].Wanted = false; groupHidden.Add(wanted[i]); }
            }
            foreach (string id in liveGroups.Keys) touched.Add(id);
            Action redraw = delegate { foreach (string id in touched) { GlassWindow w; if (byId.TryGetValue(id, out w) && w.Visible) w.Redraw(); } };
            // after this, the caller places and shows the panels; draw once that is done
            try { if (invoker != null && invoker.IsHandleCreated) invoker.BeginInvoke(redraw); else redraw(); } catch { redraw(); }
        }

        /// <summary>Which member this is (0-based) and how many show in its group; false when not grouped.</summary>
        public bool GroupInfo(string id, out int index, out int count)
        {
            List<string> g; index = 0; count = 0;
            if (!liveGroups.TryGetValue(id, out g)) return false;
            index = g.IndexOf(id); count = g.Count; return true;
        }

        /// <summary>Whether this panel is switched on in Settings (used by the preview in Settings).</summary>
        public bool WantsShown(GlassWindow w)
        {
            if (!(w is Widget)) return w.Visible || preview;
            if (w == null) return false;
            var S = Settings;
            if (w == clock) return S.ShowClock; if (w == system) return S.ShowSystem; if (w == calendar) return S.ShowCalendar; if (w == notes) return S.ShowNotes;
            if (w == countdown) return S.ShowCountdown; if (w == quote) return S.ShowQuote; if (w == github) return S.ShowGitHub; if (w == network) return S.ShowNetwork;
            if (w == focus) return S.ShowFocus; if (w == music) return S.ShowMusic; if (w == day) return S.ShowDay; if (w == quick) return S.ShowQuick; if (w == game) return S.ShowGame;
            if (w == weather) return S.ShowWeather; if (w == todo) return S.ShowTodo; if (w == photos) return S.ShowPhotos;
            var cw = w as CustomWidget; if (cw != null) return S.MyWidgets.Contains(cw.Design.Id);
            return w.Visible;
        }
        /// <summary>Puts a widget on the desktop or takes it off (from the search window's Widgets tab).</summary>
        public void SetWidgetShown(GlassWindow w, bool on)
        {
            var S = Settings;
            if (w == clock) S.ShowClock = on; else if (w == system) S.ShowSystem = on; else if (w == calendar) S.ShowCalendar = on; else if (w == notes) S.ShowNotes = on;
            else if (w == countdown) S.ShowCountdown = on; else if (w == quote) S.ShowQuote = on; else if (w == github) S.ShowGitHub = on; else if (w == network) S.ShowNetwork = on;
            else if (w == focus) S.ShowFocus = on; else if (w == music) S.ShowMusic = on; else if (w == day) S.ShowDay = on; else if (w == quick) S.ShowQuick = on; else if (w == game) S.ShowGame = on;
            else if (w == weather) S.ShowWeather = on; else if (w == todo) S.ShowTodo = on; else if (w == photos) S.ShowPhotos = on;
            else if (w is CustomWidget) { var did = ((CustomWidget)w).Design.Id; if (on) S.MyWidgets.Add(did); else S.MyWidgets.Remove(did); }
            else return;
            S.Save(); ApplySettings();
        }
        public string PanelName(GlassWindow w) { var f = w as FenceWindow; if (w is CustomWidget) return ((CustomWidget)w).Design.Name; return Lang.L(f != null ? f.Caption : WidgetName(w.Id)); }

        public void AddGroupItems(ContextMenuStrip m, GlassWindow w)
        {
            int gi, gc;
            var grp = new ToolStripMenuItem(Lang.L("Stack with"));
            foreach (var o in Windows)
                if (o != w && o.Visible && (o is Widget) == (w is Widget)) { var ow = o; grp.DropDownItems.Add(PanelName(ow), null, delegate { JoinGroup(w, ow); }); }
            if (grp.DropDownItems.Count > 0) m.Items.Add(grp);
            if (GroupInfo(w.Id, out gi, out gc)) { m.Items.Add(Lang.L("Next in stack"), null, delegate { SwitchGroup(w, 1); }); m.Items.Add(Lang.L("Take out of stack"), null, delegate { LeaveGroup(w); }); }
            if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
        }

        // ---- drag a panel onto another of the same kind: offer to stack them ----
        GlassWindow dropTarget;
        GlassWindow TargetUnder(GlassWindow w)
        {
            Point c = Cursor.Position;
            foreach (var o in Windows)
                if (o != w && o.Visible && (o is Widget) == (w is Widget) && o.PanelBounds.Contains(c)) return o;
            return null;
        }
        public void DragOver(GlassWindow w)
        {
            if (Dock != null && !Dock.IsDisposed) Dock.PanelDragOver(w);
            var t = TargetUnder(w);
            if (t == dropTarget) return;
            if (dropTarget != null) { dropTarget.DropHint = false; dropTarget.Redraw(); }
            dropTarget = t;
            if (t != null) { t.DropHint = true; t.Redraw(); }
        }
        public void DragEnded(GlassWindow w)
        {
            if (Dock != null && !Dock.IsDisposed && Dock.PanelDropped(w))
            {
                if (dropTarget != null) { dropTarget.DropHint = false; dropTarget.Redraw(); dropTarget = null; }
                return;
            }
            var t = dropTarget; dropTarget = null;
            if (t == null) return;
            t.DropHint = false; t.Redraw();
            var mine = GroupOf(w.Id);
            if (mine != null && mine.Contains(t.Id)) return;
            var m = NewMenu();
            m.Items.Add(new ToolStripMenuItem(Lang.L("Stack \u201C") + PanelName(w) + "\u201D with \u201C" + PanelName(t) + "\u201D?") { Enabled = false });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Stack them"), null, delegate
            {
                Rectangle spot = t.PanelBounds;
                JoinGroup(w, t);
                // the one you dropped shows on top, in the other one's spot
                var g = GroupOf(w.Id); g.Remove(w.Id); g.Insert(0, w.Id);
                Settings.Positions[w.Id] = new Rectangle(spot.Location, w.PanelBounds.Size);
                Settings.Save(); ApplySettings();
            });
            m.Items.Add(Lang.L("No, just put it here"), null, delegate { });
            m.Show(Cursor.Position);
        }

        /// <summary>The ids and names in this panel's stack, in order (empty when it isn't stacked).</summary>
        public List<KeyValuePair<string, string>> GroupMembers(string id)
        {
            var list = new List<KeyValuePair<string, string>>();
            List<string> live;
            if (!liveGroups.TryGetValue(id, out live)) return list;
            foreach (string m in live)
                foreach (var w in Windows) if (w.Id == m) { list.Add(new KeyValuePair<string, string>(m, PanelName(w))); break; }
            return list;
        }

        public Size GroupSize(string id)
        {
            List<string> live;
            if (!liveGroups.TryGetValue(id, out live)) return Size.Empty;
            int w = 0, h = 0;
            foreach (var win in Windows) { var wd = win as Widget; if (wd != null && live.Contains(wd.Id)) { var s = wd.NaturalSize(); w = Math.Max(w, s.Width); h = Math.Max(h, s.Height); } }
            return new Size(w, h);
        }

        public void SwitchTo(GlassWindow w, string target)
        {
            List<string> live;
            if (!liveGroups.TryGetValue(w.Id, out live) || !live.Contains(target)) return;
            SwitchGroup(w, live.IndexOf(target) - live.IndexOf(w.Id));
        }

        public void SwitchGroup(GlassWindow w, int dir)
        {
            List<string> live; var g = GroupOf(w.Id);
            if (g == null || !liveGroups.TryGetValue(w.Id, out live)) return;
            string next = live[((live.IndexOf(w.Id) + dir) % live.Count + live.Count) % live.Count];
            if (next == w.Id) return;
            // the next one takes this one's spot and moves to the front (stacked fences also keep the same size)
            Rectangle cur = new Rectangle(w.PanelBounds.Location, w.PanelBounds.Size), old;
            Rectangle stored; if (Settings.Positions.TryGetValue(w.Id, out stored) && w is FenceWindow) cur.Size = stored.Size;
            if (w is FenceWindow) Settings.Positions[next] = cur;
            else Settings.Positions[next] = Settings.Positions.TryGetValue(next, out old) ? new Rectangle(cur.Location, old.Size) : new Rectangle(cur.Location, Size.Empty);
            g.Remove(next); g.Insert(0, next);
            Settings.Save();
            // quick: only re-pick who shows in the stack, no full rescan
            foreach (var win in Windows) if (live.Contains(win.Id)) win.Wanted = true;
            // start the slide before it is shown, so its very first picture is already the first frame
            foreach (var win in Windows) if (win.Id == next) { win.PlayEnter(dir, w.Id); break; }
            ApplyGroups();
            PlaceAll();
        }

        public void JoinGroup(GlassWindow w, GlassWindow target)
        {
            var mine = GroupOf(w.Id); if (mine != null) { mine.Remove(w.Id); if (mine.Count < 2) Settings.Groups.Remove(mine); }
            var g = GroupOf(target.Id);
            if (g == null) { g = new List<string> { target.Id }; Settings.Groups.Add(g); }
            g.Add(w.Id);
            Settings.Save();
            ApplySettings();
        }

        public void LeaveGroup(GlassWindow w)
        {
            var g = GroupOf(w.Id); if (g == null) return;
            g.Remove(w.Id); if (g.Count < 2) Settings.Groups.Remove(g);
            Settings.Positions.Remove(w.Id);   // find it a free spot of its own
            Settings.Save();
            ApplySettings();
        }

        void OnUserPrefChanged(object s, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.Desktop) { try { invoker.BeginInvoke(new Action(RefreshBackdrop)); } catch { } return; }
            if (e.Category != UserPreferenceCategory.General || Settings.Theme != "Auto") return;
            try { invoker.BeginInvoke(new Action(delegate { if (Theme.Dark == Native.AppsUseLightTheme()) ApplySettings(); })); } catch { }
        }

        // =============================================================== menus
        public ContextMenuStrip NewMenu()
        {
            var m = new ContextMenuStrip
            {
                Renderer = new MenuRenderer(Palette.From(Theme)), ShowImageMargin = false,
                Font = Gfx.SafeFont(Theme.FontName, 13.5f * DpiScale, FontStyle.Regular),
                Padding = new Padding(2, 4, 2, 4)
            };
            m.Opening += delegate { Lang.Menu(m); };
            m.Opened += delegate { Native.SetRoundCorners(m.Handle); };
            m.Closed += delegate { try { invoker.BeginInvoke(new Action(delegate { var f = m.Font; m.Dispose(); f.Dispose(); })); } catch { } };
            return m;
        }

        void BuildTrayMenu()
        {
            if (tray == null) return;
            var m = new ContextMenuStrip
            {
                Renderer = new MenuRenderer(Palette.From(Theme)), ShowImageMargin = false,
                Font = Gfx.SafeFont(Theme.FontName, 13.5f * DpiScale, FontStyle.Regular),
                Padding = new Padding(2, 4, 2, 4)
            };
            m.Opened += delegate { Native.SetRoundCorners(m.Handle); };
            m.Items.Add(Lang.L("Settings"), null, delegate { ShowSettings(); });
            m.Items.Add((hiddenByUser ? "Show" : "Hide") + " panels    Ctrl+Alt+G", null, delegate { ToggleVisible(); });
            m.Items.Add(Lang.L("Find on desktop…    Ctrl+Alt+F"), null, delegate { ShowSearch(); });
            m.Items.Add(Lang.L("Peek at desktop    Ctrl+Alt+Space"), null, delegate { Peek(); });
            m.Items.Add(Lang.L("Spotlight") + (SpotlightKey.Length > 0 ? "    " + SpotlightKey.Replace(" ", "") : ""), null, delegate { ShowSpotlight(); });
            m.Items.Add(new ToolStripMenuItem(Lang.L("Dock"), null, delegate { Settings.DockOn = !Settings.DockOn; Settings.DockAsked = true; Settings.Save(); ApplyDock(); BuildTrayMenu(); }) { Checked = Settings.DockOn });
            m.Items.Add(new ToolStripMenuItem(Lang.L("Fences"), null, delegate { SetFences(!Settings.ShowFences); }) { Checked = Settings.ShowFences });
            if (Settings.DockOn || Settings.ShowFences) m.Items.Add(Lang.L("Show only widgets"), null, delegate { OnlyWidgets(); });
            m.Items.Add(Lang.L("Rescue: dock off, taskbar back    Ctrl+Alt+X"), null, delegate { Rescue(); });
            m.Items.Add(Lang.L("New fence…"), null, delegate { NewFence(); });
            var mk = new ToolStripMenuItem(Lang.L("Widgets")); mk.DropDownItems.Add(Lang.L("Marketplace…"), null, delegate { OpenMarket(null); }); mk.DropDownItems.Add(Lang.L("Widget Studio…"), null, delegate { OpenStudio(null); }); mk.DropDownItems.Add(Lang.L("Code editor…"), null, delegate { OpenCode(null); }); m.Items.Add(mk);
            m.Items.Add(Lang.L("Add a rule…"), null, delegate { AddRule(null); });
            m.Items.Add(Lang.L("Edit note"), null, delegate { if (!notes.Visible) { Settings.ShowNotes = true; ApplySettings(); } notes.Edit(); });
            m.Items.Add(Lang.L("Organize desktop…"), null, delegate { ShowOrganize(); });
            m.Items.Add(Lang.L("Tidy up old files…"), null, delegate { ShowCleanup(false); });
            m.Items.Add(Lang.L("Rescan desktop"), null, delegate { Rebuild(); });
            m.Items.Add(Lang.L("Check for updates"), null, delegate { Updates.Check(true); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Restart GlassDesk"), null, delegate { Restart(); });
            m.Items.Add(Lang.L("Exit GlassDesk"), null, delegate { Exit(); });
            var old = tray.ContextMenuStrip;
            tray.ContextMenuStrip = m;
            if (old != null) old.Dispose();
        }

        public void ShowWidgetMenu(Widget w)
        {
            var m = NewMenu();
            var mw = w as CustomWidget;
            if (mw != null)
            {
                string did = mw.Design.Id;
                m.Items.Add(Lang.L(mw.Design.IsCode ? "Edit the code…" : "Edit in Widget Studio…"), null, delegate { OpenStudio(did); });
                m.Items.Add(Lang.L("Duplicate"), null, delegate { var c = mw.Design.Clone(); c.Id = WDesign.NewId(); c.StoreId = c.StoreHash = ""; c.Name = mw.Design.Name + " 2"; PutOnDesktop(c, true); });
                m.Items.Add(Lang.L("Export…"), null, delegate { ExportMine(mw.Design); });
                if (!mw.Design.Imported) m.Items.Add(Lang.L("Share this widget…"), null, delegate { SubmitWidget(mw.Design, null); });
                if (mw.Design.StoreId.Length > 0) m.Items.Add(Lang.L("Show in the marketplace"), null, delegate { OpenMarket(mw.Design.StoreId); });
                m.Items.Add(new ToolStripSeparator());
            }
            if (w == notes) m.Items.Add(Lang.L("Edit note"), null, delegate { notes.Edit(); });
            if (w == countdown) m.Items.Add(Lang.L("Change event…"), null, delegate { countdown.Edit(); });
            if (w == calendar)
            {
                m.Items.Add(Lang.L(calendar.Connected ? "Change calendar link…" : "Connect a calendar…"), null, delegate { calendar.ChooseFeed(); });
                if (calendar.Connected) { m.Items.Add(Lang.L("Refresh now"), null, delegate { calendar.Fetch(); }); m.Items.Add(Lang.L("Disconnect calendar"), null, delegate { calendar.Disconnect(); }); }
            }
            if (w == quote) m.Items.Add(Lang.L("Another quote"), null, delegate { quote.Next(); });
            if (w == github) { m.Items.Add(Lang.L("Open profile"), null, delegate { github.OpenProfile(); }); m.Items.Add(Lang.L("Change username…"), null, delegate { github.ChooseUser(); }); m.Items.Add(Lang.L("Refresh now"), null, delegate { github.Fetch(); }); }
            m.Items.Add(Lang.L(w.IsRolled ? "Expand" : "Roll up"), null, delegate { w.Roll(!w.IsRolled); });
            m.Items.Add(Lang.L("Roll up all widgets"), null, delegate { RollAll(true); });
            m.Items.Add(Lang.L("Expand all widgets"), null, delegate { RollAll(false); });
            AddGroupItems(m, w);
            if (w == music) { m.Items.Add(Lang.L("Play / pause"), null, delegate { music.PlayPause(); }); m.Items.Add(Lang.L("Next song"), null, delegate { music.Next(); }); m.Items.Add(Lang.L("Previous song"), null, delegate { music.Previous(); }); m.Items.Add(Lang.L("Volume mixer"), null, delegate { music.OpenMixer(); }); }
            if (w == focus) { m.Items.Add(Lang.L("Start / pause"), null, delegate { focus.Toggle(); }); m.Items.Add(Lang.L("Reset"), null, delegate { focus.Reset(); }); }
            if (w == todo) { m.Items.Add(Lang.L("Edit list"), null, delegate { todo.Edit(); }); m.Items.Add(Lang.L("Clear finished tasks"), null, delegate { todo.ClearDone(); }); }
            if (w == weather)
            {
                m.Items.Add(Lang.L("Refresh"), null, delegate { weather.Fetch(); });
                m.Items.Add(Lang.L("Change city…"), null, delegate { weather.ChooseCity(); });
                m.Items.Add(Settings.WeatherF ? "Use °C" : "Use °F", null, delegate { Settings.WeatherF = !Settings.WeatherF; Settings.Save(); weather.UnitsChanged(); });
            }
            if (w == photos) { m.Items.Add(Lang.L("Next photo"), null, delegate { photos.Next(); }); m.Items.Add(Lang.L("Choose folder…"), null, delegate { photos.ChooseFolder(); }); }
            if (w == clock)
            {
                m.Items.Add((Settings.ShowSeconds ? "Hide" : "Show") + " seconds", null, delegate { Settings.ShowSeconds = !Settings.ShowSeconds; Settings.Save(); ApplySettings(); });
                m.Items.Add(Settings.Clock24 ? "Use 12-hour time" : "Use 24-hour time", null, delegate { Settings.Clock24 = !Settings.Clock24; Settings.Save(); ApplySettings(); });
                m.Items.Add(Lang.L("Choose my clock photos…"), null, delegate { ChooseClockPhotos(); });
            }
            // each widget picks its own look
            var style = new ToolStripMenuItem(Lang.L("Style"));
            foreach (var opt in new[] { new[] { "card", "macOS" }, new[] { "mac", "Liquid glass" }, new[] { "glass", "Glass" } })
            {
                string id = opt[0];
                var it = new ToolStripMenuItem(Lang.L(opt[1])) { Checked = Settings.StyleOf(w.Id) == id };
                it.Click += delegate { if (id == "mac" && !ConfirmLiquid()) return; SetWidgetStyle(w.Id, id); };
                style.DropDownItems.Add(it);
            }
            if (w == clock && Settings.StyleOf("clock") == "glass")
            {
                style.DropDownItems.Add(new ToolStripSeparator());
                foreach (var opt in new[] { new[] { "photo", "Photos" }, new[] { "mine", "My photos" }, new[] { "drawn", "Drawn sky" }, new[] { "off", "No picture" } })
                {
                    string id = opt[0];
                    var it = new ToolStripMenuItem(Lang.L(opt[1])) { Checked = Settings.ClockStyle == id };
                    it.Click += delegate { if (id == "mine" && string.IsNullOrEmpty(Settings.ClockPhotos) && !ChooseClockPhotos()) return; Settings.ClockStyle = id; Settings.Save(); ApplySettings(); };
                    style.DropDownItems.Add(it);
                }
            }
            if (w == weather && Settings.StyleOf("weather") == "glass")
            {
                style.DropDownItems.Add(new ToolStripSeparator());
                var it = new ToolStripMenuItem(Lang.L("Weather picture")) { Checked = Settings.WeatherScene };
                it.Click += delegate { Settings.WeatherScene = !Settings.WeatherScene; Settings.Save(); ApplySettings(); };
                style.DropDownItems.Add(it);
            }
            m.Items.Add(style);
            // Small / Medium / Large, like widgets on an iPhone or a Mac
            {
                var sizes = new[] { new KeyValuePair<string, string>("small", Lang.L("Small")), new KeyValuePair<string, string>("medium", Lang.L("Medium")), new KeyValuePair<string, string>("large", Lang.L("Large")) };
                int zoom; if (!Settings.WidgetZoom.TryGetValue(w.Id, out zoom)) zoom = 100;
                m.Items.Add(new ToolStripSeparator());
                bool any = false;
                foreach (var sz in sizes)
                {
                    string kind = sz.Key;
                    bool on = w.HasLayouts ? w.SizeKind == kind && zoom == 100 : zoom == (kind == "small" ? 80 : kind == "large" ? 130 : 100);
                    any |= on;
                    var it = new ToolStripMenuItem(sz.Value) { Checked = on };
                    it.Click += delegate { SetWidgetSize(w, kind); };
                    m.Items.Add(it);
                }
                if (!any) m.Items.Add(new ToolStripMenuItem(Lang.L("Custom size") + " (" + zoom + "%)") { Checked = true, Enabled = false });
                m.Items.Add(new ToolStripSeparator());
            }
            m.Items.Add(Lang.L("Hide this widget"), null, delegate
            {
                if (w == clock) Settings.ShowClock = false; else if (w == system) Settings.ShowSystem = false;
                else if (w == calendar) Settings.ShowCalendar = false; else if (w == notes) Settings.ShowNotes = false;
                else if (w == countdown) Settings.ShowCountdown = false; else if (w == quote) Settings.ShowQuote = false; else if (w == github) Settings.ShowGitHub = false; else if (w == network) Settings.ShowNetwork = false; else if (w == focus) Settings.ShowFocus = false; else if (w == music) Settings.ShowMusic = false; else if (w == day) Settings.ShowDay = false; else if (w == quick) Settings.ShowQuick = false; else if (w == game) Settings.ShowGame = false;
                else if (w == weather) Settings.ShowWeather = false; else if (w == todo) Settings.ShowTodo = false; else if (w == photos) Settings.ShowPhotos = false;
                else if (mw != null) Settings.MyWidgets.Remove(mw.Design.Id);
                Settings.Save(); ApplySettings();
            });
            if (mw != null)
                m.Items.Add(Lang.L("Delete this widget…"), null, delegate
                {
                    if (MessageBox.Show(string.Format(Lang.L("Delete “{0}”? This can't be undone (export it first to keep a copy)."), mw.Design.Name), "GlassDesk",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK) DeleteMine(mw.Design.Id);
                });
            m.Items.Add(Lang.L("Get more widgets…"), null, delegate { OpenMarket(null); });
            m.Items.Add(Lang.L("New widget…"), null, delegate { OpenStudio(null); });
            m.Items.Add(Lang.L("New widget with code…"), null, delegate { OpenCode(null); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Settings…"), null, delegate { ShowSettings(SettingsForm.WidgetsPage); });
            m.Show(Cursor.Position);
        }

        /// <summary>(3.2) Restarts only GlassDesk (dock, top bar, desktop), not the PC: a fresh copy starts once this one has closed.</summary>
        public void Restart()
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath, "--restart") { UseShellExecute = false }); }
            catch (Exception ex) { Program.Log(ex); return; }
            Exit();
        }

        // =============================================================== exit
        public void Exit()
        {
            try
            {
                Settings.Save();
                SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
                SystemEvents.UserPreferenceChanged -= OnUserPrefChanged;
                if (iconsHiddenByUs) Native.SetDesktopIconsVisible(true);
                if (Peeking) EndPeek();
                if (Dock != null) { Dock.Shutdown(); Dock.Close(); Dock = null; }
                if (Bar != null) { Bar.Shutdown(); Bar.Close(); Bar = null; }
                RestoreTaskbar();
                ScreenCorners.Close(); StartKey.Stop();
                DockTiles.Music.Stop();
                if (corners != null) { corners.Stop(); corners = null; } if (MacUI.Awake) MacUI.SetAwake(false);
                if (hotkey != null) { hotkey.Set(1, false, Keys.G); hotkey.Set(2, false, Keys.F); hotkey.Set(3, false, Keys.Space); hotkey.Set(5, false, Keys.X); hotkey.Set(6, false, Keys.Escape, 0); hotkey.Set(7, false, Keys.Space, 0); hotkey.Set(8, false, Keys.L); hotkey.Set(9, false, Keys.Up); hotkey.Set(10, false, Keys.Oemtilde, 0); hotkey.Destroy(); }
                foreach (var w in watchers) w.Dispose();
                tray.Visible = false; tray.Dispose();
                if (settingsForm != null) settingsForm.Close();
                foreach (var w in Windows.ToArray()) w.Close();
            }
            catch { }
            ExitThread();
        }

        // =============================================================== logo / icon
        static Image logoImg; static bool logoTried;
        public static void DrawLogo(Graphics g, RectangleF r, Color accent)
        {
            if (!logoTried) { logoTried = true; try { var st = typeof(App).Assembly.GetManifestResourceStream("GlassDesk.logo.png"); if (st != null) logoImg = Image.FromStream(st); } catch { } }
            if (logoImg != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(logoImg, r); return;
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color light = Color.FromArgb(255, Math.Min(255, accent.R + 70), Math.Min(255, accent.G + 70), Math.Min(255, accent.B + 70));
            Color dark = Color.FromArgb(255, accent.R * 7 / 10, accent.G * 7 / 10, accent.B * 7 / 10);
            using (var path = Gfx.Round(r, r.Width * 0.26f))
            using (var lg = new LinearGradientBrush(new PointF(r.X, r.Y), new PointF(r.Right, r.Bottom), light, dark))
                g.FillPath(lg, path);
            float p = r.Width * 0.2f, gap = r.Width * 0.09f, cell = (r.Width - 2 * p - gap) / 2;
            for (int i = 0; i < 4; i++)
            {
                float x = r.X + p + (i % 2) * (cell + gap), y = r.Y + p + (i / 2) * (cell + gap);
                Gfx.FillRound(g, Color.FromArgb(i == 3 ? 120 : 235, 255, 255, 255), new RectangleF(x, y, cell, cell), cell * 0.3f);
            }
        }

        public static Bitmap LogoBitmap(int size, Color accent)
        {
            var b = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b)) { g.Clear(Color.Transparent); DrawLogo(g, new RectangleF(0.5f, 0.5f, size - 1, size - 1), accent); }
            return b;
        }

        static Icon MakeIcon(Color accent)
        {
            try
            {
                using (var b = LogoBitmap(32, accent)) return Icon.FromHandle(b.GetHicon());
            }
            catch { return SystemIcons.Application; }
        }

        // =============================================================== hotkey
        class HotkeyWindow : Control
        {
            readonly App app;
            public HotkeyWindow(App app) { this.app = app; CreateControl(); }
            public void Destroy() { Dispose(); }
            readonly bool[] on = new bool[12];
            /// <summary>Turns Ctrl + Alt + key on or off for the given id.</summary>
            public void Set(int id, bool want, Keys key) { Set(id, want, key, (uint)(0x1 | 0x2)); }
            public bool Set(int id, bool want, Keys key, uint mods)
            {
                if (!IsHandleCreated) return false;
                if (want == on[id]) return on[id];
                if (want) on[id] = Native.RegisterHotKey(Handle, id, mods | 0x4000, (uint)key);
                else { Native.UnregisterHotKey(Handle, id); on[id] = false; }
                return on[id];
            }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x312 && m.WParam.ToInt32() == 1) app.ToggleVisible();
                if (m.Msg == 0x312 && m.WParam.ToInt32() == 2) app.ShowSearch();
                if (m.Msg == 0x312 && m.WParam.ToInt32() == 3) app.Peek();
                if (m.Msg == 0x312 && m.WParam.ToInt32() == 4) app.EndPeek();
                if (m.Msg == 0x312 && m.WParam.ToInt32() == 5) app.Rescue();
                if (m.Msg == 0x312 && m.WParam.ToInt32() == 6) app.OnEscape();
                if (m.Msg == 0x312 && m.WParam.ToInt32() == 7) app.ShowSpotlight();
                if (m.Msg == 0x312 && m.WParam.ToInt32() == 8) app.ShowLaunchpad();
                if (m.Msg == 0x312 && m.WParam.ToInt32() == 9) app.ShowMissionControl();
                if (m.Msg == 0x312 && m.WParam.ToInt32() == 10) WindowCycle.Next();
                base.WndProc(ref m);
            }
        }

        // =============================================================== preview (used to make screenshots)
        public void StartPreview(bool dark)
        {
            Settings = new Settings { ShowFences = true, HideDesktopIcons = true, DockOn = true, MarketTerms = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_TERMS") == "0" ? 0 : Market.Terms };      // pictures show everything
            Lang.Init(Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_LANG") ?? "en");
            Settings.Theme = dark ? "Dark" : "Light";
            Settings.GlassStyle = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_CLEAR") == "1" ? "clear" : (Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_STYLE") ?? "frosted");
            Settings.Opacity = dark ? 30 : 34;
            Settings.FolderFences.Clear();
            DpiScale = 1f;
            Backdrop.PreviewWallpaper = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_WALL");
            // screenshots of the liquid glass look (3.3.1)
            GlassBehind.LiquidOn = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_CLEARGLASS") == "1";
            GlassBehind.Amount = Settings.GlassAmount; GlassBehind.Look = Settings.GlassLook;
            var look = Themes.Find(Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_LOOK") ?? "");
            string ws = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_SIZES");   // e.g. weather:small,calendar:medium
            if (!string.IsNullOrEmpty(ws)) foreach (string part in ws.Split(',')) { var kv = part.Split(':'); if (kv.Length == 2) Settings.WidgetSizes[kv[0]] = kv[1]; }
            string zs = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_ZOOM");   // e.g. clock:150,todo:70
            if (!string.IsNullOrEmpty(zs)) foreach (string part in zs.Split(',')) { var kv = part.Split(':'); if (kv.Length == 2) Settings.WidgetZoom[kv[0]] = int.Parse(kv[1]); }
            if (look != null) { Settings.Look = look.Id; Settings.Accent = look.Accent; Settings.Radius = look.Radius; Settings.Opacity = look.Tint; }
            Theme = Theme.From(Settings, DpiScale);
            FixedNow = new DateTime(2026, 10, 22, 9, 41, 0);
            { int ph; if (int.TryParse(Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_HOUR"), out ph)) FixedNow = new DateTime(2026, 10, 22, ph, 41, 0); }
            PreviewData.FakeStats(Stats);
            string demoDesk = Path.Combine(Path.GetTempPath(), "Desktop");
            Settings.CustomFences.Add("cust.demo");
            Settings.Titles["cust.demo"] = "School";
            foreach (string n in new[] { "Report final.docx", "Notes.txt", "School", "Budget 2026.xlsx" })
                Settings.Pins[Path.Combine(demoDesk, n)] = "cust.demo";
            Settings.Rules.Add(new[] { "*.pdf", "cust.demo" });
            Settings.Sort["cat.images"] = "date";
            Settings.FenceColor["cust.demo"] = "22BE82";
            Settings.FenceIcons["cat.folders"] = "large";
            Settings.CountdownTitle = "Summer trip"; Settings.CountdownDate = "2026-11-29";
            Settings.ShowWeather = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_WEATHER") == "1"; Settings.ShowPhotos = false;
            if (Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_MAC") != null) foreach (var wid in AllWidgetIds()) Settings.WidgetStyles[wid] = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_MAC") == "0" ? "glass" : "mac";
            Settings.LiquidKind = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_LIQUID") ?? Settings.LiquidKind;
            string cp = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_CLOCKPHOTOS");
            if (!string.IsNullOrEmpty(cp)) { Settings.ClockPhotos = cp; Settings.ClockStyle = "mine"; }
            string rl = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_ROLL");
            if (!string.IsNullOrEmpty(rl)) foreach (var id in rl.Split(',')) Settings.Collapsed.Add("w:" + id);
            Settings.ShowPhotos = true;
            Settings.ShowGame = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_GAME") != "0";
            Settings.TodoText = "[ ] Science project slides\n[ ] Return library books\n[x] Pay phone bill\n[ ] Back up photos\n[x] Install GlassDesk 1.3";
            string grp = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_GROUP");   // e.g. music,quote
            if (!string.IsNullOrEmpty(grp)) Settings.Groups.Add(new List<string>(grp.Split(',')));
            CreateWidgets();
            weather.SetSample(); calendar.SetSample(); github.SetSample(); network.SetSample(); focus.SetSample(); music.SetSample(); quick.SetSample(); game.SetSample();
            Rebuild();
            string sample = Environment.GetEnvironmentVariable("GLASSDESK_SAMPLE_PHOTO");
            if (!string.IsNullOrEmpty(sample) && File.Exists(sample)) photos.SetSampleFile(sample);
        }
    }

    internal static class PreviewData
    {
        public static void Fill(List<DesktopItem> all)
        {
            all.Add(DesktopItem.RecycleBin());
            Action<string, string[], bool> add = (cat, names, dir) => { foreach (var n in names) all.Add(new DesktopItem(Path.Combine(Path.Combine(Path.GetTempPath(), "Desktop"), n), dir)); };
            add("apps", new[] { "Chrome.lnk", "Spotify.lnk", "Visual Studio Code.lnk", "Steam.lnk", "Roblox Studio.lnk", "Discord.lnk", "Blender.lnk", "OBS Studio.lnk" }, false);
            add("folders", new[] { "Projects", "School", "Screenshots", "Game assets" }, true);
            add("docs", new[] { "Budget 2026.xlsx", "Notes.txt", "Report final.docx", "Invoice-1042.pdf", "Ideas.md" }, false);
            add("images", new[] { "wallpaper.jpg", "logo.png", "sketch.png", "icon.png", "screenshot-1.png", "photo-0912.heic", "banner.webp" }, false);
            add("media", new[] { "podcast.mp3", "clip.mp4" }, false);
            add("archives", new[] { "backup.zip", "assets.7z" }, false);
        }

        public static List<DesktopItem> Apps()
        {
            var l = new List<DesktopItem>();
            foreach (var n in new[] { "Calculator", "Firefox", "GIMP", "Microsoft Edge", "Notepad", "Paint", "Photos", "Terminal", "VLC media player", "Word", "Excel", "PowerPoint", "Zoom", "WhatsApp", "Minecraft Launcher", "Epic Games Launcher", "Audacity", "Blender", "Clock", "Discord", "OBS Studio", "Spotify", "Steam", "Telegram", "Visual Studio Code", "Weather", "7-Zip", "Maps", "Snipping Tool", "Task Manager", "Roblox Player", "Krita", "Obsidian", "Notion", "Python", "Git Bash" })
                l.Add(new DesktopItem(Path.Combine(Path.GetTempPath(), "StartMenu", n + ".lnk"), false));
            return l;
        }

        public static void FakeStats(SysStats s)
        {
            for (int i = 0; i < s.CpuHistory.Length; i++)
                s.CpuHistory[i] = (float)(0.16 + 0.09 * Math.Sin(i * 0.55) + 0.06 * Math.Sin(i * 1.7 + 1) + (i > 28 && i < 33 ? 0.18 : 0));
            s.Cpu = s.CpuHistory[s.CpuHistory.Length - 1];
            s.RamTotal = 16UL * 1073741824; s.RamUsed = (ulong)(9.4 * 1073741824);
            s.DiskTotal = 476L * 1073741824; s.DiskFree = 212L * 1073741824; s.DiskName = "C:"; s.Drives = new List<Tuple<string, long, long>> { Tuple.Create("C:", s.DiskTotal, s.DiskFree), Tuple.Create("D: Games", 1863L * 1073741824, 640L * 1073741824), Tuple.Create("E: USB", 58L * 1073741824, 41L * 1073741824) };
            s.Battery = 82; s.Charging = true;
        }
    }
}
