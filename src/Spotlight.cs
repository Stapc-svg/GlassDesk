// GlassDesk 2.5 - Spotlight (Win + Space): a liquid glass search pill in the middle of the screen with four round
// buttons next to it (Apps, Files, Actions). Type to find apps, files on your desktop and recent files,
// Windows settings and GlassDesk commands, do quick math, or search the web. Enter opens the top result.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace GlassDesk
{
    internal class SpotlightForm : Form
    {
        class Hit { public string Title, Sub, Kind, Path, Words; public Bitmap Icon; public string Glyph; public Action Run; public float Score; public Color Swatch = Color.Empty; public IntPtr Win; }

        readonly App app;
        float k;
        string query = "";
        string filter = "";                  // "", apps, files, actions, clip
        readonly List<Hit> hits = new List<Hit>();
        int sel, hot = -1, hotBtn = -1, scroll;
        bool caretOn = true;
        readonly Timer caret, anim;
        int openedAt;
        readonly LayeredCanvas canvas = new LayeredCanvas();
        Bitmap back; Rectangle backAt;                    // what's on screen behind (taken once when it opens)
        readonly LiquidSurface pill = new LiquidSurface(), panel = new LiquidSurface();
        // (3.2) real glass: Windows blurs what's behind the search field, the buttons and the results
        readonly GlassBehind behind = new GlassBehind();
        bool Real { get { return GlassBehind.ClearLook(app); } }
        void SyncGlass()
        {
            bool want = GlassBehind.Available(app) && Visible && Environment.TickCount - openedAt >= 200;
            var rs = new List<RectangleF>(); var rad = new List<float>();
            if (want)
            {
                rs.Add(PillRect); rad.Add(PillRect.Height / 2);
                for (int i = 0; i < Buttons.Length; i++) { var b = BtnRect(i); rs.Add(b); rad.Add(b.Width / 2); }
                if (Shown > 0) { rs.Add(PanelRect); rad.Add(26 * k); }
            }
            behind.Sync(this, want, Bounds, rs, rad);
        }
        readonly LiquidSurface[] circles = { new LiquidSurface(), new LiquidSurface(), new LiquidSurface(), new LiquidSurface() };
        bool dark;                                        // white text on dark glass, or dark text on light glass
        List<DesktopItem> apps, files; List<string> clips;
        int panelBuiltFor = -1;

        static readonly string[] Buttons = { "apps", "files", "actions" };
        const int MaxRows = 7;

        public SpotlightForm(App app)
        {
            this.app = app; k = app.DpiScale;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            Text = "Spotlight"; KeyPreview = true;
            Rectangle wa = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.FromPoint(Cursor.Position).WorkingArea;
            int w = (int)(820 * k), h = (int)(PillH + 14 * k + MaxRows * RowH + 34 * k + 20 * k);
            Bounds = new Rectangle(wa.X + (wa.Width - w) / 2, wa.Y + (int)(wa.Height * 0.24f), w, h);
            caret = new Timer { Interval = 530 }; caret.Tick += delegate { caretOn = !caretOn; Draw(); };
            anim = new Timer { Interval = 15 }; anim.Tick += delegate { if (Environment.TickCount - openedAt > 220) anim.Stop(); Draw(); };
            Deactivate += delegate
            {
                if (app.Preview) return;
                // close only when another program came to the front (GlassDesk's own glass window doesn't count)
                var t = new Timer { Interval = 60 };
                t.Tick += delegate
                {
                    t.Stop(); t.Dispose();
                    if (IsDisposed || ContainsFocus) return;
                    if (BlurUnder.OtherAppInFront()) Close();
                    else try { Activate(); DockNative.Activate(Handle); } catch { }
                };
                t.Start();
            };
            FormClosed += delegate { caret.Dispose(); anim.Dispose(); canvas.Dispose(); pill.Dispose(); panel.Dispose(); foreach (var c in circles) c.Dispose(); if (back != null) back.Dispose(); };
        }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80 /*LAYERED, TOOLWINDOW*/; return cp; } }

        // ---------------------------------------------------------------- layout
        float PillH { get { return 64 * k; } }
        float RowH { get { return 50 * k; } }
        float Circle { get { return PillH * 0.94f; } }
        RectangleF PillRect { get { float cw = Buttons.Length * (Circle + 12 * k); return new RectangleF(0, 0, Width - cw - 4 * k, PillH); } }
        RectangleF BtnRect(int i) { var p = PillRect; float c = Circle; return new RectangleF(p.Right + 14 * k + i * (c + 12 * k), (PillH - c) / 2, c, c); }
        int Shown { get { return Math.Min(MaxRows, hits.Count); } }
        RectangleF PanelRect { get { return new RectangleF(0, PillH + 14 * k, Width, Shown == 0 ? 0 : Shown * RowH + 22 * k + (hits.Count > MaxRows ? 0 : 0)); } }
        RectangleF RowRect(int i) { var p = PanelRect; return new RectangleF(p.X + 10 * k, p.Y + 11 * k + i * RowH, p.Width - 20 * k, RowH); }

        public void Open()
        {
            openedAt = Environment.TickCount;
            if (!IsHandleCreated) CreateHandle();
            // what's behind, once: Spotlight is a layered window, so it is never in its own picture
            int m = (int)(PillH * 0.6f);
            backAt = Rectangle.Inflate(Bounds, m, m);
            back = TakeBack(backAt);
            var pr = PillRect;
            Make(pill, pr, pr.Height / 2, 0.45f);
            for (int i = 0; i < Buttons.Length; i++) Make(circles[i], BtnRect(i), Circle / 2, 0.45f);
            dark = Real ? app.Theme.Dark : pill.Brightness < 0.58f;   // over real glass, follow light / dark mode
            Search();
            if (!app.Preview) { Show(); Activate(); DockNative.Activate(Handle); caret.Start(); anim.Start(); }
            Draw();
        }

        Bitmap TakeBack(Rectangle r)
        {
            if (!app.Preview) return LiquidSurface.Capture(r);
            var b = new Bitmap(r.Width, r.Height);
            using (var g = Graphics.FromImage(b)) g.DrawImage(Backdrop.For(new Rectangle(0, 0, 1920, 1080), -1), new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
            return b;
        }

        /// <summary>Glass for one shape, cut from the picture of what's behind.</summary>
        void Make(LiquidSurface s, RectangleF shape, float rad, float clear)
        {
            if (back == null || shape.Width < 4 || shape.Height < 4) return;
            int m = (int)(Math.Min(shape.Width, shape.Height) * 0.5f);
            var src = new Rectangle((int)(Left - backAt.X + shape.X) - m, (int)(Top - backAt.Y + shape.Y) - m, (int)shape.Width + 2 * m, (int)shape.Height + 2 * m);
            using (var part = new Bitmap(src.Width, src.Height))
            {
                using (var g = Graphics.FromImage(part)) g.DrawImage(back, new Rectangle(0, 0, src.Width, src.Height), src, GraphicsUnit.Pixel);
                s.Update(part, m, (int)shape.Width, (int)shape.Height, rad, clear);
            }
        }

        // ---------------------------------------------------------------- searching
        void Search()
        {
            hits.Clear(); sel = 0; scroll = 0;
            string q = query.Trim(), ql = q.ToLowerInvariant();
            if (q.Length == 0 && filter.Length == 0) { Draw(); return; }
            // quick math
            double v;
            if (q.Length > 0 && (filter == "" || filter == "actions") && Calc.TryEval(q, out v))
            {
                string res = Math.Abs(v) >= 1e15 ? v.ToString("G6", CultureInfo.InvariantCulture) : Math.Round(v, 8).ToString("#,0.########", CultureInfo.InvariantCulture);
                hits.Add(new Hit { Title = "= " + res, Sub = Lang.L("Enter to copy"), Glyph = "=", Kind = "calc", Score = 100, Run = delegate { try { Clipboard.SetText(res.Replace(",", "")); } catch { } } });
            }
            // (3.3) answers right in the list: conversions, world clock, dates, colors, percentages
            if (q.Length > 0 && (filter == "" || filter == "actions"))
            {
                float top = 99;
                foreach (var a in Smarts.For(q, app.Now))
                {
                    var a2 = a;
                    hits.Add(new Hit { Title = a.Title, Sub = a.Sub, Glyph = a.Glyph, Swatch = a.Swatch, Kind = "calc", Score = top, Run = delegate { if (!string.IsNullOrEmpty(a2.Copy)) try { Clipboard.SetText(a2.Copy); } catch { } } });
                    top -= 0.01f;
                }
            }
            // (3.3) open windows: type part of a window's title to switch to it
            if (ql.Length >= 2 && (filter == "" || filter == "apps"))
            {
                if (wins == null) wins = OpenWindows();
                foreach (var w in wins) { float s = Math.Max(Score(w.Title, ql), Score(w.Sub, ql)); if (s > 0) { var w2 = w; hits.Add(new Hit { Title = w.Title, Sub = w.Sub, Icon = w.Icon, Kind = "window", Win = w.Win, Score = s + 2.5f, Run = delegate { DockNative.Activate(w2.Win); } }); } }
            }
            if (filter == "" || filter == "apps")
            {
                if (apps == null) apps = app.InstalledApps();
                foreach (var a in apps) { float s = Score(a.Name, ql); if (s > 0) { var a2 = a; hits.Add(new Hit { Title = a.Name, Sub = Lang.L("App"), Icon = a.Icon, Path = a.Path, Kind = "app", Score = s + 3, Run = delegate { Start(a2.Path); } }); } }
            }
            if (filter == "" || filter == "files")
            {
                if (files == null) files = Files();
                foreach (var f in files) { float s = Score(f.Name, ql); if (s > 0) { var f2 = f; hits.Add(new Hit { Title = f.Name, Sub = ShortDir(f.Path), Icon = f.Icon, Path = f.Path, Kind = f.IsDir ? "folder" : "file", Score = s + 1, Run = delegate { Start(f2.Path); } }); } }
            }
            if (filter == "" || filter == "actions")
                foreach (var a in Actions()) { float s = Math.Max(Score(a.Title, ql), a.Words == null ? 0 : Score(a.Words, ql) * 0.9f); if (s > 0 || (filter == "actions" && ql.Length == 0)) { a.Score = s + 2; hits.Add(a); } }
            hits.Sort((a, b) => b.Score.CompareTo(a.Score));
            if (q.Length > 0 && filter == "")
                hits.Add(new Hit { Title = string.Format(Lang.L("Search the web for \"{0}\""), q), Sub = "Google", Glyph = "⌕", Kind = "web", Run = delegate { Start("https://www.google.com/search?q=" + Uri.EscapeDataString(q)); } });
            if (hits.Count > 60) hits.RemoveRange(60, hits.Count - 60);
            Draw();
        }

        static float Score(string name, string q)
        {
            if (q.Length == 0) return 0.5f;
            if (name != null && name.IndexOf('|') >= 0) { float best = 0; foreach (var part in name.Split('|')) best = Math.Max(best, Score(part, q)); return best; }
            string n = (name ?? "").ToLowerInvariant();
            if (n == q) return 10;
            if (n.StartsWith(q)) return 8 - Math.Min(3, n.Length / 20f);
            foreach (var w in n.Split(' ', '-', '_', '.')) if (w.StartsWith(q)) return 6;
            if (n.Contains(q)) return 4;
            // initials: "vsc" finds "Visual Studio Code"
            string ini = ""; foreach (var w in n.Split(' ')) if (w.Length > 0) ini += w[0];
            if (q.Length >= 2 && ini.StartsWith(q)) return 5;
            return 0;
        }

        List<DesktopItem> Files()
        {
            var l = new List<DesktopItem>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in app.AllFences()) foreach (var it in f.Items) if (seen.Add(it.Path)) l.Add(it);
            if (app.Preview) return l;
            try
            {
                // your recent files (Windows keeps shortcuts to them)
                var recent = new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent));
                var lnks = new List<FileInfo>(recent.GetFiles("*.lnk"));
                lnks.Sort((a, b) => b.LastWriteTime.CompareTo(a.LastWriteTime));
                foreach (var f in lnks)
                {
                    if (l.Count > 400) break;
                    string t = DockNative.LinkTarget(f.FullName);
                    if (t.Length == 0 || !(File.Exists(t) || Directory.Exists(t)) || !seen.Add(t)) continue;
                    l.Add(new DesktopItem(t, Directory.Exists(t)));
                }
            }
            catch { }
            return l;
        }

        static string ShortDir(string p)
        {
            try { string d = Path.GetDirectoryName(p) ?? ""; string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); if (d.StartsWith(home, StringComparison.OrdinalIgnoreCase)) d = "~" + d.Substring(home.Length); return d; }
            catch { return ""; }
        }

        List<Hit> wins;
        List<Hit> OpenWindows()
        {
            var l = new List<Hit>();
            if (app.Preview || !Native.IsWindows) return l;
            int me = Process.GetCurrentProcess().Id;
            var icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in DockNative.AppWindows())
            {
                if ((int)DockNative.ProcessId(h) == me) continue;
                string exe = DockNative.ExeOf(h), title = DockNative.Title(h);
                Bitmap ic = null;
                if (exe.Length > 0 && !icons.TryGetValue(exe, out ic)) { try { ic = Native.GetShellIcon(exe); } catch { } icons[exe] = ic; }
                string appName = exe.Length > 0 ? System.IO.Path.GetFileNameWithoutExtension(exe) : "";
                try { if (File.Exists(exe)) { string d = FileVersionInfo.GetVersionInfo(exe).FileDescription; if (!string.IsNullOrEmpty(d) && d.Trim().Length > 1) appName = d.Trim(); } } catch { }
                l.Add(new Hit { Title = title, Sub = string.Format(Lang.L("Open window · {0}"), appName), Icon = ic, Win = h });
            }
            return l;
        }

        List<Hit> Actions()
        {
            var l = new List<Hit>();
            // (3.3) the Mac's system menu and more, by name or by a word you'd use for it
            Action<string, string, string, Action> mac = (title, words, glyph, run) => l.Add(new Hit { Title = title, Words = words, Sub = Lang.L("System"), Glyph = glyph, Kind = "action", Run = run });
            mac(Lang.L("About This PC"), "about this mac|about|specs|system info|my pc|computer|ram|processor|cpu", "ⓘ", delegate { AboutPcForm.Show(app); });
            mac(Lang.L("Force Quit Apps…"), "force quit|kill|end task|not responding|frozen|close app", "⊗", delegate { ForceQuitForm.Show(app); });
            mac(Lang.L("Take a screenshot"), "screenshot|screen shot|capture|print screen|snip", "⌗", delegate { Screenshots.Start(app, "toolbar"); });
            mac(Lang.L("Screenshot of an area"), "screenshot area|capture area|snip|crop", "⌗", delegate { Screenshots.Start(app, "area"); });
            mac(Lang.L("Screenshot of a window"), "screenshot window|capture window", "⌗", delegate { Screenshots.Start(app, "window"); });
            mac(Lang.L("Lock Screen"), "lock|lock screen|away", "⊡", delegate { Power.Lock(); });
            mac(Lang.L("Sleep"), "sleep|suspend|standby", "☾", delegate { Power.Sleep(); });
            mac(Lang.L("Restart…"), "restart|reboot|reset pc", "↻", delegate { Power.Restart(); });
            mac(Lang.L("Shut Down…"), "shut down|shutdown|power off|turn off", "⏻", delegate { Power.ShutDown(); });
            mac(Lang.L("Log Out…"), "log out|logout|sign out|signout", "⇥", delegate { Power.LogOut(); });
            mac(Lang.L("Empty Recycle Bin"), "empty trash|trash|bin|recycle", "⌫", delegate { Native.EmptyRecycleBin(IntPtr.Zero); });
            mac(DarkMode.IsDark() ? Lang.L("Turn off dark mode") : Lang.L("Turn on dark mode"), "dark mode|light mode|appearance|theme|night", "◐", delegate { DarkMode.Set(!DarkMode.IsDark()); });
            mac(MacUI.Awake ? Lang.L("Let the PC sleep again") : Lang.L("Keep the PC awake"), "caffeinate|awake|keep awake|amphetamine|no sleep", "☕", delegate { MacUI.SetAwake(!MacUI.Awake); });
            mac(Lang.L("Show Desktop"), "desktop|hide windows|show desktop", "▭", delegate { MacUI.ShowDesktop(); });
            mac(Lang.L("Launchpad"), "launchpad|all apps|apps", "▦", delegate { app.ShowLaunchpad(); });
            mac(Lang.L("Mission Control"), "mission control|expose|all windows|windows", "⊞", delegate { app.ShowMissionControl(); });
            Action<string, string, string> folder = (title, words, path) => l.Add(new Hit { Title = title, Words = words, Sub = Lang.L("Folder"), Glyph = "▤", Kind = "action", Run = delegate { Start(path); } });
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            folder(Lang.L("Downloads"), "downloads", Path.Combine(home, "Downloads"));
            folder(Lang.L("Documents"), "documents|docs", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            folder(Lang.L("Pictures"), "pictures|photos|images", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            folder(Lang.L("Desktop folder"), "desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            folder(Lang.L("Home folder"), "home|user", home);
            folder(Lang.L("Recycle Bin"), "trash|bin", "shell:RecycleBinFolder");
            folder(Lang.L("Applications"), "applications|apps folder|all apps", "shell:AppsFolder");
            Action<string, string, string> win = (title, uri, glyph) => l.Add(new Hit { Title = title, Sub = Lang.L("Windows setting"), Glyph = glyph, Kind = "action", Run = delegate { Start(uri); } });
            win(Lang.L("Wi-Fi"), "ms-settings:network-wifi", "≋"); win(Lang.L("Bluetooth"), "ms-settings:bluetooth", "ᛒ"); win(Lang.L("Display"), "ms-settings:display", "▭");
            win(Lang.L("Sound"), "ms-settings:sound", "♪"); win(Lang.L("Battery"), "ms-settings:batterysaver", "▮"); win(Lang.L("Apps"), "ms-settings:appsfeatures", "▦");
            win(Lang.L("Windows Update"), "ms-settings:windowsupdate", "↻"); win(Lang.L("Wallpaper"), "ms-settings:personalization-background", "▨"); win(Lang.L("Notifications"), "ms-settings:notifications", "◔");
            // (3.3) more of Windows' settings, like the Mac's System Settings panes
            win(Lang.L("Night light"), "ms-settings:nightlight", "☾"); win(Lang.L("Mouse"), "ms-settings:mousetouchpad", "◉"); win(Lang.L("Keyboard"), "ms-settings:typing", "⌨");
            win(Lang.L("Printers & scanners"), "ms-settings:printers", "⎙"); win(Lang.L("Storage"), "ms-settings:storagesense", "▤"); win(Lang.L("Privacy & security"), "ms-settings:privacy", "⊡");
            win(Lang.L("Date & time"), "ms-settings:dateandtime", "◷"); win(Lang.L("Language & region"), "ms-settings:regionlanguage", "Aa"); win(Lang.L("Default apps"), "ms-settings:defaultapps", "▦");
            win(Lang.L("Users & accounts"), "ms-settings:yourinfo", "☺"); win(Lang.L("Focus"), "ms-settings:quiethours", "◑"); win(Lang.L("VPN"), "ms-settings:network-vpn", "⛨");
            win(Lang.L("Startup apps"), "ms-settings:startupapps", "▶"); win(Lang.L("Power & sleep"), "ms-settings:powersleep", "⏻"); win(Lang.L("About your PC"), "ms-settings:about", "ⓘ");
            win(Lang.L("Accessibility"), "ms-settings:easeofaccess", "♿"); win(Lang.L("Colors"), "ms-settings:colors", "◐"); win(Lang.L("Windows settings"), "ms-settings:", "⚙");
            win(Lang.L("Task Manager"), "taskmgr.exe", "▥"); win(Lang.L("Control Panel"), "control.exe", "▦"); win(Lang.L("Microsoft Store"), "ms-windows-store:", "◈");
            Action<string, string, Action> gd = (title, glyph, run) => l.Add(new Hit { Title = title, Sub = Lang.L("GlassDesk"), Glyph = glyph, Kind = "action", Run = run });
            gd(Lang.L("GlassDesk settings"), "⚙", delegate { app.ShowSettings(); });
            gd(Lang.L("Dock settings"), "▬", delegate { app.ShowSettings(SettingsForm.DockPage); });
            gd(Lang.L("Organize desktop"), "▤", delegate { app.ShowOrganize(); });
            gd(Lang.L("Hide or show all panels"), "◐", delegate { app.ToggleVisible(); });
            gd(Lang.L("Make a new fence"), "+", delegate { app.NewFence(); });
            gd(Lang.L("Peek at desktop"), "◎", delegate { app.Peek(); });
            if (app.Dock != null && !app.Dock.IsDisposed) foreach (var e in app.Dock.Envs()) { string en = e; gd(string.Format(Lang.L("Switch to the {0} dock"), e), "▬", delegate { app.Dock.ShowEnv(en); }); }
            return l;
        }

        static void Start(string what)
        {
            try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(string.Format(Lang.L("Could not open \"{0}\"."), what) + "\n\n" + ex.Message, "GlassDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void Run(int i)
        {
            if (i < 0 || i >= hits.Count) return;
            var h = hits[i];
            if (h.Kind == "info") return;
            Hide();
            h.Run();
            Close();
        }

        // ---------------------------------------------------------------- keys
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Escape: if (query.Length > 0 || filter.Length > 0) { query = ""; filter = ""; Search(); } else Close(); e.Handled = true; break;
                case Keys.Down: if (hits.Count > 0) { sel = Math.Min(hits.Count - 1, sel + 1); Follow(); Draw(); } e.Handled = true; break;
                case Keys.Up: if (hits.Count > 0) { sel = Math.Max(0, sel - 1); Follow(); Draw(); } e.Handled = true; break;
                case Keys.Enter:
                    if (e.Control && sel < hits.Count && hits[sel].Path != null && (File.Exists(hits[sel].Path) || Directory.Exists(hits[sel].Path)))
                    { string pth = hits[sel].Path; Close(); try { Process.Start("explorer.exe", "/select,\"" + pth + "\""); } catch { } }   // (3.3) Ctrl + Enter: show in File Explorer
                    else Run(sel);
                    e.Handled = true; break;
                case Keys.Y:   // (3.3) Ctrl + Y: Quick Look, like Cmd + Y on a Mac
                    if (e.Control && sel < hits.Count && hits[sel].Path != null && (File.Exists(hits[sel].Path) || Directory.Exists(hits[sel].Path))) { string pth = hits[sel].Path; Close(); QuickLookForm.Show(app, pth); e.Handled = true; }
                    break;
                case Keys.Tab: { int i = Array.IndexOf(Buttons, filter); filter = e.Shift ? (i <= 0 ? "" : Buttons[i - 1]) : (i >= Buttons.Length - 1 ? "" : Buttons[i + 1]); Search(); e.Handled = true; } break;
                case Keys.Back:
                    if (query.Length > 0) { query = e.Control ? "" : query.Substring(0, query.Length - 1); Search(); }
                    else if (filter.Length > 0) { filter = ""; Search(); }
                    e.Handled = true; break;
                case Keys.V: if (e.Control) { try { string t = Clipboard.GetText(); if (!string.IsNullOrEmpty(t)) { query += t.Replace("\r", " ").Replace("\n", " "); Search(); } } catch { } e.Handled = true; } break;
            }
            if (e.Handled) e.SuppressKeyPress = true;
        }
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (char.IsControl(e.KeyChar)) return;
            query += e.KeyChar; caretOn = true; Search();
        }
        void Follow() { if (sel < scroll) scroll = sel; if (sel >= scroll + MaxRows) scroll = sel - MaxRows + 1; }

        // ---------------------------------------------------------------- mouse
        int HitRow(Point p) { for (int i = 0; i < Shown; i++) if (RowRect(i).Contains(p)) return scroll + i; return -1; }
        int HitBtn(Point p) { for (int i = 0; i < Buttons.Length; i++) if (BtnRect(i).Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = HitRow(e.Location), b = HitBtn(e.Location); if (h != hot || b != hotBtn) { hot = h; hotBtn = b; Draw(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int b = HitBtn(e.Location);
            if (b >= 0) { filter = filter == Buttons[b] ? "" : Buttons[b]; Search(); return; }
            int r = HitRow(e.Location);
            if (r >= 0) Run(r);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            scroll = Math.Max(0, Math.Min(Math.Max(0, hits.Count - MaxRows), scroll + (e.Delta > 0 ? -1 : 1))); Draw();
        }

        // ---------------------------------------------------------------- drawing
        public void Draw()
        {
            if (!IsHandleCreated) return;
            if (Shown != panelBuiltFor) { panelBuiltFor = Shown; if (Shown > 0) Make(panel, PanelRect, 26 * k, 0.2f); }
            var bmp = canvas.Ensure(Width, Height);
            using (var g = Graphics.FromImage(bmp)) { Gfx.Setup(g); g.Clear(Color.Transparent); Paint(g); }
            float t = Math.Min(1f, (Environment.TickCount - openedAt) / 200f);
            byte a = (byte)(255 * (app.Preview ? 1f : 1f - (float)Math.Pow(1 - t, 3)));
            int lift = app.Preview ? 0 : (int)((1 - t) * (1 - t) * 14 * k);
            if (!app.Preview) canvas.Push(Handle, Left, Top + lift, a);
            SyncGlass();
        }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible) behind.Off(); }
        protected override void OnFormClosed(FormClosedEventArgs e) { behind.Dispose(); base.OnFormClosed(e); }
        public Bitmap Render() { Draw(); return (Bitmap)canvas.Bmp.Clone(); }

        /// <summary>The highlight: your tint color when the dock's icons are tinted, otherwise soft blue.</summary>
        Color Accent { get { return app.Settings.DockIconStyle == "tinted" ? IconLook.Parse(app.Settings.DockIconTint) : Color.FromArgb(255, 124, 156, 255); } }
        Bitmap DockLook(string path, bool folder)
        {
            var d = app.Dock;
            if (d == null || d.IsDisposed) return null;
            return d.LookOf(path, folder);
        }
        Color Ink { get { return dark ? Color.White : Color.FromArgb(255, 40, 36, 34); } }
        Color Sub { get { return dark ? Color.FromArgb(185, 255, 255, 255) : Color.FromArgb(160, 40, 36, 34); } }

        void Glass(Graphics g, LiquidSurface s, RectangleF r, float rad, bool selected)
        {
            if (Real) { GlassBehind.Paint(g, r, rad, dark, k, selected ? 50 : 0); return; }
            LiquidSurface.Shadow(g, r, rad, k);
            using (var clip = Gfx.Round(r, rad)) { var st = g.Save(); g.SetClip(clip, CombineMode.Intersect); s.Draw(g, r, rad); g.Restore(st); }
            // regular glass: a soft fill so text reads on anything (Apple: ~60-80%, a little lighter here)
            using (var p = Gfx.Round(r, rad)) using (var b = new SolidBrush(dark ? Color.FromArgb(selected ? 120 : 70, 30, 30, 36) : Color.FromArgb(selected ? 170 : 105, 255, 250, 246))) g.FillPath(b, p);
            LiquidSurface.Rim(g, r, rad, dark, k);
        }

        void Paint(Graphics g)
        {
            var pr = PillRect;
            Glass(g, pill, pr, pr.Height / 2, false);
            // magnifier
            float mx = pr.X + 30 * k, my = pr.Y + pr.Height / 2;
            using (var pen = new Pen(Sub, 2.4f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            { g.DrawEllipse(pen, mx - 9 * k, my - 10 * k, 15 * k, 15 * k); g.DrawLine(pen, mx + 4 * k, my + 3 * k, mx + 10 * k, my + 9 * k); }
            var f = Gfx.F("Segoe UI", 22 * k, FontStyle.Regular);
            float tx = pr.X + 54 * k;
            string label = filter == "" ? "" : Lang.L(filter == "apps" ? "Apps" : filter == "files" ? "Files" : filter == "actions" ? "Actions" : "Clipboard") + "  ›  ";
            if (label.Length > 0) using (var b = new SolidBrush(Accent)) { g.DrawString(label, Gfx.F("Segoe UI", 18 * k, FontStyle.Bold), b, new PointF(tx, my - 15 * k)); tx += g.MeasureString(label, Gfx.F("Segoe UI", 18 * k, FontStyle.Bold)).Width; }
            var textR = new RectangleF(tx, pr.Y, pr.Right - tx - 24 * k, pr.Height);
            if (query.Length == 0) using (var b = new SolidBrush(Sub)) g.DrawString(Lang.L("Spotlight Search"), f, b, textR, new StringFormat(Gfx.Left) { FormatFlags = StringFormatFlags.NoWrap });
            else using (var b = new SolidBrush(Ink)) g.DrawString(query, f, b, textR, new StringFormat(Gfx.Left) { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
            if (caretOn)
            {
                float cw = query.Length == 0 ? 0 : Math.Min(textR.Width, g.MeasureString(query, f, PointF.Empty, StringFormat.GenericTypographic).Width + 2 * k);
                using (var pen = new Pen(Ink, 2f * k)) g.DrawLine(pen, tx + cw + 2 * k, my - 14 * k, tx + cw + 2 * k, my + 14 * k);
            }
            // the four round buttons
            for (int i = 0; i < Buttons.Length; i++)
            {
                var br = BtnRect(i);
                bool on = filter == Buttons[i];
                Glass(g, circles[i], br, br.Width / 2, on || hotBtn == i);
                if (on) using (var pen = new Pen(Accent, 2.2f * k)) g.DrawEllipse(pen, RectangleF.Inflate(br, -1.5f * k, -1.5f * k));
                ButtonGlyph(g, i, br, Sub);
            }
            // results
            if (Shown == 0) return;
            var pn = PanelRect;
            Glass(g, panel, pn, 26 * k, false);
            var ft = Gfx.F("Segoe UI", 14.5f * k, FontStyle.Bold); var fs = Gfx.F("Segoe UI", 12 * k, FontStyle.Regular);
            for (int i = 0; i < Shown; i++)
            {
                int idx = scroll + i; if (idx >= hits.Count) break;
                var h = hits[idx]; var r = RowRect(i);
                if (idx == sel) Gfx.FillRound(g, Accent, RectangleF.Inflate(r, 0, -3 * k), 12 * k);
                else if (idx == hot) Gfx.FillRound(g, Color.FromArgb(dark ? 40 : 60, dark ? 255 : 255, 255, 255), RectangleF.Inflate(r, 0, -3 * k), 12 * k);
                Color ink = idx == sel ? Color.White : Ink, sub = idx == sel ? Color.FromArgb(220, 255, 255, 255) : Sub;
                var ir = new RectangleF(r.X + 10 * k, r.Y + r.Height / 2 - 15 * k, 30 * k, 30 * k);
                Bitmap look = h.Path != null && (h.Kind == "app" || h.Kind == "folder") && !h.Path.StartsWith("::") ? DockLook(h.Path, h.Kind == "folder") : null;
                if (look != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; float s2 = ir.Width / 64f; g.DrawImage(look, new RectangleF(ir.X - 4 * s2, ir.Y - 3 * s2, 72 * s2, 72 * s2)); }
                else if (h.Icon != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(h.Icon, ir); }
                else if (!h.Swatch.IsEmpty) { using (var p = Gfx.Round(ir, 8 * k)) { using (var b = new SolidBrush(h.Swatch)) g.FillPath(b, p); using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), 1.4f * k)) g.DrawPath(pen, p); } }
                else { Gfx.FillRound(g, Color.FromArgb(idx == sel ? 60 : 30, dark || idx == sel ? 255 : 0, dark || idx == sel ? 255 : 0, dark || idx == sel ? 255 : 0), ir, 8 * k); using (var b = new SolidBrush(ink)) g.DrawString(h.Glyph ?? "•", Gfx.F("Segoe UI Symbol", 14 * k, FontStyle.Bold), b, ir, Gfx.Center); }
                float x = ir.Right + 12 * k;
                using (var b = new SolidBrush(ink)) g.DrawString(h.Title, ft, b, new RectangleF(x, r.Y + 5 * k, r.Right - x - 150 * k, 22 * k), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
                using (var b = new SolidBrush(sub)) g.DrawString(h.Sub ?? "", fs, b, new RectangleF(x, r.Y + 25 * k, r.Right - x - 150 * k, 18 * k), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisPath, FormatFlags = StringFormatFlags.NoWrap });
                if (idx == sel) using (var b = new SolidBrush(sub)) g.DrawString(h.Kind == "file" || h.Kind == "folder" ? Lang.L("Ctrl+Y Quick Look") : h.Kind == "window" ? Lang.L("Switch ↵") : Lang.L("Enter ↵"), fs, b, new RectangleF(r.Right - 180 * k, r.Y, 168 * k, r.Height), Gfx.Right);
            }
        }

        /// <summary>Line drawings for the four buttons: Apps (A), Files (folder), Actions (layers), Clipboard (two pages).</summary>
        void ButtonGlyph(Graphics g, int i, RectangleF r, Color c)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = r.Width * 0.2f;
            using (var pen = new Pen(c, 2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                switch (i)
                {
                    case 0:
                        g.DrawLine(pen, cx - s, cy + s, cx, cy - s); g.DrawLine(pen, cx + s, cy + s, cx, cy - s);
                        g.DrawLine(pen, cx - s * 1.15f, cy + s * 0.35f, cx + s * 1.15f, cy + s * 0.35f); break;
                    case 1:
                        g.DrawLines(pen, new[] { new PointF(cx - s * 1.2f, cy + s * 0.85f), new PointF(cx - s * 1.2f, cy - s * 0.85f), new PointF(cx - s * 0.35f, cy - s * 0.85f), new PointF(cx - s * 0.1f, cy - s * 0.55f), new PointF(cx + s * 1.2f, cy - s * 0.55f), new PointF(cx + s * 1.2f, cy + s * 0.85f), new PointF(cx - s * 1.2f, cy + s * 0.85f) });
                        g.DrawLine(pen, cx - s * 1.2f, cy - s * 0.25f, cx + s * 1.2f, cy - s * 0.25f); break;
                    case 2:
                        g.DrawPolygon(pen, new[] { new PointF(cx, cy - s * 1.1f), new PointF(cx + s * 1.1f, cy - s * 0.35f), new PointF(cx, cy + s * 0.4f), new PointF(cx - s * 1.1f, cy - s * 0.35f) });
                        g.DrawLines(pen, new[] { new PointF(cx - s * 1.1f, cy + s * 0.25f), new PointF(cx, cy + s * 1f), new PointF(cx + s * 1.1f, cy + s * 0.25f) }); break;
                    default:
                        using (var p = Gfx.Round(new RectangleF(cx - s * 0.9f, cy - s * 1.1f, s * 1.5f, s * 1.8f), s * 0.25f)) g.DrawPath(pen, p);
                        using (var p = Gfx.Round(new RectangleF(cx - s * 0.5f, cy - s * 0.7f, s * 1.5f, s * 1.8f), s * 0.25f)) { using (var b = new SolidBrush(Color.FromArgb(dark ? 60 : 150, dark ? 40 : 250, dark ? 40 : 248, dark ? 46 : 245))) g.FillPath(b, p); g.DrawPath(pen, p); }
                        break;
                }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
        }
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        /// <summary>For screenshots: a query and what it finds.</summary>
        public void SampleQuery(string q, string f) { query = q; filter = f; caretOn = true; Search(); }
    }
}
