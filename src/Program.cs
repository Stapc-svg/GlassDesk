// GlassDesk - entry point
using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("GlassDesk")]
[assembly: System.Reflection.AssemblyCompany("Stapc-svg")]
[assembly: System.Reflection.AssemblyCopyright("Copyright (c) 2026 Stapc-svg")]
[assembly: System.Reflection.AssemblyProduct("GlassDesk")]
[assembly: System.Reflection.AssemblyDescription("Glass desktop organizer with widgets")]
[assembly: System.Reflection.AssemblyVersion("3.6.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("3.6.1.0")]

namespace GlassDesk
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--preview") return Preview(args[1], args.Length > 2 && args[2] == "light");
            if (args.Length >= 2 && args[0] == "--preview-forms") return PreviewForms(args[1], args.Length > 2 && args[2] == "light");
            if (args.Length >= 2 && args[0] == "--preview-settings") return PreviewSettings(args[1], args.Length > 2 && args[2] == "light");
            if (args.Length >= 2 && args[0] == "--preview-dock") return PreviewDock(args[1], args.Length > 2 && args[2] == "light");
            if (args.Length >= 2 && args[0] == "--preview-studio") return PreviewStudio(args[1], args.Length > 2 && args[2] == "light");
            if (args.Length >= 3 && args[0] == "--pack-widget") return PackWidget(args[1], args[2]);
            if (args.Length >= 2 && args[0] == "--widget-pictures") return WidgetPictures(args[1]);
            if (args.Length >= 2 && args[0] == "--preview-market") return PreviewMarket(args[1], args.Length > 2 && args[2] == "light");
            if (args.Length >= 3 && args[0] == "--test-window") return TestWindow(args[1], args[2]);
            if (args.Length >= 2 && args[0] == "--test-studio") return TestStudio(args[1]);

            bool first;
            string user = Environment.UserName.Replace("\\", "_");
            bool quiet = Array.IndexOf(args, "--startup") >= 0 || Array.IndexOf(args, "--restart") >= 0;
            if (Array.IndexOf(args, "--restart") >= 0)   // "Restart GlassDesk": wait (up to 10 s) for the old copy to close
                for (int i = 0; i < 100; i++)
                {
                    Mutex old;
                    if (!Mutex.TryOpenExisting("GlassDesk_SingleInstance_" + user, out old)) break;
                    old.Dispose(); Thread.Sleep(100);
                }
            if (Array.IndexOf(args, "--exit") >= 0) return AskRunningToExit(user);
            // --restore: close GlassDesk and give Windows back its desktop icons and taskbar
            // (the uninstaller runs this, and anyone can run it by hand)
            if (Array.IndexOf(args, "--restore") >= 0) { AskRunningToExit(user); RestoreWindows(); return 0; }
            using (var mutex = new Mutex(true, "GlassDesk_SingleInstance_" + user, out first))
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, "GlassDesk_ShowSettings_" + user))
            using (var exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "GlassDesk_Exit_" + user))
            {
                if (!first) { if (!quiet) signal.Set(); return 0; }   // already running: ask it to open settings

                Native.MakeDpiAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Log(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    Log(e.ExceptionObject as Exception);
                    App.RestoreTaskbar();   // never leave the Windows taskbar hidden
                    ShowCrash(e.ExceptionObject as Exception);
                };

                var app = new App(false);
                try { app.Start(); }
                catch (Exception ex)
                {
                    Log(ex);
                    App.RestoreTaskbar();
                    ShowCrash(ex);
                    return 1;
                }
                var invoker = new Control(); invoker.CreateControl();
                ThreadPool.RegisterWaitForSingleObject(signal, delegate
                {
                    try { invoker.BeginInvoke(new Action(delegate { app.ShowSettings(); })); } catch { }
                }, null, Timeout.Infinite, false);
                ThreadPool.RegisterWaitForSingleObject(exitSignal, delegate
                {
                    try { invoker.BeginInvoke(new Action(delegate { app.Exit(); })); } catch { }
                }, null, Timeout.Infinite, true);
                Application.Run(app);
                App.RestoreTaskbar();
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        /// <summary>Used by the uninstaller / upgrades: closes a running GlassDesk cleanly.</summary>
        /// <summary>Turns the Windows desktop icons back on and puts the taskbar back the way it was.</summary>
        internal static void RestoreWindows()
        {
            try { Native.SetDesktopIconsVisible(true); } catch (Exception ex) { Log(ex); }
            try { App.RestoreTaskbar(); } catch (Exception ex) { Log(ex); }
        }

        static int AskRunningToExit(string user)
        {
            try
            {
                EventWaitHandle ev;
                if (!EventWaitHandle.TryOpenExisting("GlassDesk_Exit_" + user, out ev)) return 0;
                using (ev) ev.Set();
                for (int i = 0; i < 50; i++)   // wait up to 5 s for it to close
                {
                    Mutex m;
                    if (!Mutex.TryOpenExisting("GlassDesk_SingleInstance_" + user, out m)) break;
                    m.Dispose();
                    Thread.Sleep(100);
                }
            }
            catch { }
            return 0;
        }

        static void ShowCrash(Exception ex)
        {
            try
            {
                MessageBox.Show("GlassDesk ran into a problem and has to close.\n\n" + (ex == null ? "Unknown error" : ex.GetType().Name + ": " + ex.Message) +
                    "\n\nDetails were saved to:\n" + Path.Combine(Settings.Folder, "error.log"), "GlassDesk", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }

        internal static void Log(Exception ex)
        {
            if (ex == null) return;
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                File.AppendAllText(Path.Combine(Settings.Folder, "error.log"), DateTime.Now.ToString("s") + "  " + ex + "\r\n\r\n", Encoding.UTF8);
            }
            catch { }
        }

        // Renders every panel to PNG files (used to make the screenshots in the guide).
        static int Preview(string dir, bool light)
        {
            Directory.CreateDirectory(dir);
            var app = new App(true);
            app.StartPreview(!light);
            var sb = new StringBuilder();
            foreach (var w in app.Windows)
            {
                if (!w.Wanted) continue;
                using (var bmp = w.RenderBitmap()) bmp.Save(Path.Combine(dir, w.Id + ".png"), ImageFormat.Png);
                sb.AppendLine(w.Id + " " + w.Left + " " + w.Top + " " + w.Width + " " + w.Height);
            }
            File.WriteAllText(Path.Combine(dir, "layout.txt"), sb.ToString());
            using (var logo = App.LogoBitmap(256, app.Theme.Accent)) logo.Save(Path.Combine(dir, "logo.png"), ImageFormat.Png);
            return 0;
        }

        /// <summary>(3.5) Turns a script into a .glasswidget file, the same way the code editor does (for the marketplace folder).</summary>
        static int PackWidget(string js, string file)
        {
            try
            {
                var app = new App(true); app.StartPreview(true); var d = new WDesign { Code = File.ReadAllText(js).Replace("\r", ""), Id = "store" }; WidgetCode.Apply(d, WidgetCode.Inspect(app, d.Code));
                foreach (bool dark in new[] { true, false }) { var c = new WidgetCode(app, d) { Sample = true }; c.Run(dark); if (c.Error != null) throw new ScriptError(c.Error, c.ErrorLine); foreach (var t in c.Taps.ToArray()) { c.Click(new System.Drawing.PointF(t.R.X + t.R.Width / 2, t.R.Y + t.R.Height / 2)); if (c.Error != null) throw new ScriptError("click: " + c.Error, c.ErrorLine); } }
                MyWidgets.ExportTo(d, file); return 0;
            }
            catch (Exception ex) { var se = ex as ScriptError; Console.Error.WriteLine(js + ": " + (se != null ? "line " + se.Line + ": " + se.Message : ex.ToString())); return 1; }
        }
        /// <summary>A picture of every marketplace widget for the website: ID-dark.png and ID-light.png, twice the normal size.</summary>
        static int WidgetPictures(string dir)
        {
            Directory.CreateDirectory(dir);
            foreach (bool dark in new[] { true, false })
            {
                var app = new App(true); app.StartPreview(dark); app.FixedNow = new DateTime(2026, 12, 22, 14, 32, 41); app.Stats.Cpu = 0.34f; app.Stats.RamTotal = 16UL << 30; app.Stats.RamUsed = 9UL << 30; app.Stats.DiskTotal = 512L << 30; app.Stats.DiskFree = 190L << 30;
                foreach (var i in Market.Offline())
                {
                    Market.Fetch(i); var c = new WidgetCode(app, i.Design) { Sample = true }; c.Run(dark);
                    using (var b = new System.Drawing.Bitmap(i.W * 2, i.H * 2, PixelFormat.Format32bppArgb)) { using (var g = System.Drawing.Graphics.FromImage(b)) { Gfx.Setup(g); CodePicture.Draw(g, c, new System.Drawing.RectangleF(0, 0, i.W * 2, i.H * 2), 2, app.CardVariant(dark), null); } b.Save(Path.Combine(dir, i.Id + (dark ? "-dark.png" : "-light.png")), ImageFormat.Png); }
                }
            }
            // the icons, white on nothing, for the website's live previews: 9 in a row, then the weather ones
            int n = WRender.Icons.Length, cell = 72; int[] codes = { 0, 100, 1, 101, 3, 45, 51, 61, 71, 95 };
            using (var b = new System.Drawing.Bitmap(cell * 9, cell * ((n + codes.Length + 8) / 9), PixelFormat.Format32bppArgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(b)) { Gfx.Setup(g); for (int i = 0; i < n + codes.Length; i++) { var r = new System.Drawing.RectangleF(i % 9 * cell + 4, i / 9 * cell + 4, cell - 8, cell - 8); if (i < n) WRender.Glyph(g, WRender.Icons[i], r, System.Drawing.Color.White); else WeatherWidget.WeatherIcon(g, r, codes[i - n] % 100, codes[i - n] < 100); } }
                b.Save(Path.Combine(dir, "icons.png"), ImageFormat.Png);
            }
            return 0;
        }
        /// <summary>(3.5) Pictures of the marketplace, the code editor and every marketplace widget.</summary>
        static int PreviewMarket(string dir, bool light)
        {
            Directory.CreateDirectory(dir); var app = new App(true); app.StartPreview(!light); app.FixedNow = new DateTime(2026, 12, 22, 14, 32, 41); app.Stats.Cpu = 0.34f; app.Stats.RamTotal = 16UL << 30; app.Stats.RamUsed = 9UL << 30; app.Stats.DiskTotal = 512L << 30; app.Stats.DiskFree = 190L << 30;
            var f = app.MakeMarket(); Action<string> shot = n => { using (var b = f.Render()) b.Save(Path.Combine(dir, n + ".png"), ImageFormat.Png); }; shot("discover"); f.Go("all", null); shot("all"); f.Go("all", "crypto"); shot("detail"); f.Go("all", "tic-tac-toe"); shot("detail-safe"); f.Go("c:Time", null); shot("time"); string srv = Environment.GetEnvironmentVariable("GLASSDESK_TEST_SERVER"); f.Go("people", null); shot("people-empty"); if (!string.IsNullOrEmpty(srv)) { f.WithPeople(srv); f.Go("people", null); shot("people"); f.Go("people", f.FirstPerson); shot("people-detail"); } f.Go("mine", null); shot("mine");
            app.Settings.MarketTerms = 0; shot("terms"); app.Settings.MarketTerms = Market.Terms; f.Go("all", null); f.AskFor("crypto"); shot("warning"); using (var s = new PasteForm(app)) using (var b = s.Render()) b.Save(Path.Combine(dir, "paste.png"), ImageFormat.Png); using (var s = new SubmitForm(app, new WDesign { Name = "My clock", Code = "x" })) using (var b = s.Render()) b.Save(Path.Combine(dir, "submit.png"), ImageFormat.Png);
            foreach (var i in Market.Offline()) { Market.Fetch(i); var run = new WidgetCode(app, i.Design) { Sample = true }; run.Run(!light); using (var b = new System.Drawing.Bitmap(i.W + 32, i.H + 32)) { using (var g = System.Drawing.Graphics.FromImage(b)) { Gfx.Setup(g); CodePicture.Draw(g, run, new System.Drawing.RectangleF(16, 16, i.W, i.H), 1, app.CardVariant(!light), null); } b.Save(Path.Combine(dir, "w-" + i.Id + ".png"), ImageFormat.Png); } }
            foreach (var t in CodeStudio.Templates) { var d = new WDesign { Code = CodeStudio.Template(t[0]) }; WidgetCode.Apply(d, WidgetCode.Inspect(app, d.Code)); var run = new WidgetCode(app, d) { Sample = true }; for (int i = 0; i < 30; i++) { app.Stats.Cpu = 0.3f + 0.25f * (float)Math.Sin(i * 0.7) + i * 0.004f; run.Run(!light); } using (var b = new System.Drawing.Bitmap(d.W + 32, d.H + 32)) { using (var g = System.Drawing.Graphics.FromImage(b)) { Gfx.Setup(g); CodePicture.Draw(g, run, new System.Drawing.RectangleF(16, 16, d.W, d.H), 1, app.CardVariant(!light), null); } b.Save(Path.Combine(dir, "t-" + t[0] + ".png"), ImageFormat.Png); } }
            return 0;
        }
        /// <summary>(3.5) Opens the marketplace or the code editor for real, and keeps writing its state to a file, for tests with a real mouse and keyboard.</summary>
        static int TestWindow(string what, string dump)
        {
            var app = new App(true); app.StartPreview(Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_LIGHT") != "1"); GlassForm f = what == "code" ? (GlassForm)new CodeStudio(app) : app.MakeMarket(); f.StartPosition = System.Windows.Forms.FormStartPosition.Manual; f.Location = new System.Drawing.Point(300, 120);
            var t = new System.Windows.Forms.Timer { Interval = 200 }; t.Tick += delegate { try { var c = f as CodeStudio; File.WriteAllText(dump, c != null ? c.TestState + "code=\n" + c.Box.Code : ((MarketForm)f).TestState); } catch { } }; t.Start(); System.Windows.Forms.Application.Run(f); return 0;
        }

        /// <summary>(3.4) Opens Widget Studio for real (with the preview desktop) and keeps writing the open widget to a
        /// file, so tests can drive it with the mouse and check what happened.</summary>
        static int TestStudio(string dump)
        {
            var app = new App(true);
            app.StartPreview(true);
            var st = app.MakeStudio();
            st.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
            st.Location = new System.Drawing.Point(370, 150);
            var t = new System.Windows.Forms.Timer { Interval = 250 };
            t.Tick += delegate
            {
                try
                {
                    var d = st.Doc;
                    var sb = new StringBuilder();
                    sb.AppendLine("selected=" + st.SelectedIndex);
                    sb.AppendLine("canvas=" + st.CanvasInfo);
                    sb.Append(d.Serialize());
                    File.WriteAllText(dump + ".tmp", sb.ToString()); File.Copy(dump + ".tmp", dump, true);
                }
                catch { }
            };
            t.Start();
            System.Windows.Forms.Application.Run(st);
            return 0;
        }

        /// <summary>(3.4) Pictures of Widget Studio, and of widgets made with it on the desktop.</summary>
        static int PreviewStudio(string dir, bool light)
        {
            Directory.CreateDirectory(dir);
            var app = new App(true);
            app.StartPreview(!light);
            app.FixedNow = new DateTime(2026, 12, 18, 14, 32, 41);
            app.Stats.Cpu = 0.34f; app.Stats.RamTotal = 16UL << 30; app.Stats.RamUsed = 9UL << 30; app.Stats.DiskTotal = 512L << 30; app.Stats.DiskFree = 190L << 30;
            var st = app.MakeStudio();
            st.Location = new System.Drawing.Point(370, 150);
            string only = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_STUDIO") ?? "";
            Action<string, string, int> shot = (template, name, select) =>
            {
                if (only != "" && !only.Contains(name)) return;
                st.LoadForTest(MyWidgets.Template(template));
                st.Select(select);
                using (var b = st.Render()) b.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
            };
            shot("clock", "studio-clock", -1);
            shot("clock", "studio-clock-time", 0);
            shot("stats", "studio-stats-ring", 1);
            shot("links", "studio-links-button", 2);
            shot("countdown", "studio-countdown", 1);
            shot("day", "studio-day", 2);
            shot("music", "studio-music", -1);
            shot("blank", "studio-blank", -1);
            // and on the desktop
            var d2 = Path.Combine(dir, "desk"); Directory.CreateDirectory(d2);
            foreach (var t in new[] { "clock", "stats", "links", "countdown", "day" }) app.PutOnDesktop(MyWidgets.Template(t), true);
            var sb = new StringBuilder();
            foreach (var w in app.Windows)
            {
                if (!(w is CustomWidget) || !w.Wanted) continue;
                using (var bmp = w.RenderBitmap()) bmp.Save(Path.Combine(d2, w.Id + ".png"), ImageFormat.Png);
                sb.AppendLine(w.Id + " " + w.Left + " " + w.Top + " " + w.Width + " " + w.Height);
            }
            File.WriteAllText(Path.Combine(d2, "layout.txt"), sb.ToString());
            return 0;
        }

        static int PreviewForms(string dir, bool light)
        {
            Directory.CreateDirectory(dir);
            var app = new App(true);
            app.StartPreview(!light);
            var l = app.MakeLauncher(); l.Location = new System.Drawing.Point(610, 230);
            using (var b = l.Render()) b.Save(Path.Combine(dir, "launcher.png"), ImageFormat.Png);
            l.SetQuery("o");
            using (var b = l.Render()) b.Save(Path.Combine(dir, "launcher-search.png"), ImageFormat.Png);
            l.SetQuery("12*(3+4)");
            using (var b = l.Render()) b.Save(Path.Combine(dir, "launcher-calc.png"), ImageFormat.Png);
            l.SetQuery("ocea");
            using (var b = l.Render()) b.Save(Path.Combine(dir, "launcher-theme.png"), ImageFormat.Png);
            l.SetQuery(""); l.SetFilter(3); using (var b = l.Render()) b.Save(Path.Combine(dir, "launcher-widgets.png"), ImageFormat.Png);
            var o = app.MakeOrganize(); o.Location = new System.Drawing.Point(500, 220);
            using (var b = o.Render()) b.Save(Path.Combine(dir, "organize.png"), ImageFormat.Png);
            var w = new WelcomeForm(app); w.Location = new System.Drawing.Point(640, 290);
            using (var b = w.Render()) b.Save(Path.Combine(dir, "welcome.png"), ImageFormat.Png);
            var fb = new FeedbackForm(app); fb.Location = new System.Drawing.Point(660, 260); fb.Sample();
            using (var b = fb.Render()) b.Save(Path.Combine(dir, "feedback.png"), ImageFormat.Png);
            {
                var from = new Version(2, 0, 0);
                var wn = new WelcomeForm(app, string.Format(Lang.L("GlassDesk {0} is here"), App.Version), string.Format(Lang.L("What's new since version {0}, the one you had."), WhatsNew.Short(from)), WhatsNew.Since(from, App.VersionNumber), Lang.L("Got it"));
                using (var b = wn.Render()) b.Save(Path.Combine(dir, "whatsnew.png"), ImageFormat.Png);
                var from2 = new Version(2, 1, 1);
                var wn2 = new WelcomeForm(app, string.Format(Lang.L("GlassDesk {0} is here"), App.Version), string.Format(Lang.L("What's new since version {0}, the one you had."), WhatsNew.Short(from2)), WhatsNew.Since(from2, App.VersionNumber), Lang.L("Got it"));
                using (var b = wn2.Render()) b.Save(Path.Combine(dir, "whatsnew-from-2.1.1.png"), ImageFormat.Png);
            }
            {
                var items = new List<CleanItem>();
                Func<string, string, string, int, long, CleanItem> it = (n, rule, target, days, size) => new CleanItem { Path = Path.Combine(Path.GetTempPath(), n), Rule = rule, Target = target, When = DateTime.Now.AddDays(-days), Size = size };
                items.Add(it("Screenshot 2026-09-02 181455.png", "shots", "x", 85, 412000)); items.Add(it("Screenshot 2026-10-11 092210.png", "shots", "x", 46, 1210000));
                items.Add(it("Screenshot 2026-10-28 204512.png", "shots", "x", 29, 880000)); items.Add(it("Capture.PNG", "shots", "x", 21, 230000));
                items.Add(it("SteamSetup.exe", "installers", "x", 120, 2400000)); items.Add(it("ChromeSetup.exe", "installers", "x", 64, 1350000)); items.Add(it("python-3.13.0-amd64.exe", "installers", "x", 40, 27300000)); items.Add(it("GlassDesk-Setup-2.0.0.msi", "installers", "x", 16, 814000));
                items.Add(it("old notes.txt", "desktop", "x", 140, 4000)); items.Add(it("Report draft v1.docx", "desktop", "x", 95, 61000));
                items.Add(it("ubuntu-26.04-desktop-amd64.iso", "big", null, 62, 6482409472));
                var c = new CleanupForm(app, items);
                using (var b = c.Render()) b.Save(Path.Combine(dir, "cleanup.png"), ImageFormat.Png);
            }
            return 0;
        }

        /// <summary>Pictures of the dock for the guide: GLASSDESK_PREVIEW_DOCK=look,edge,hoverIndex,extra</summary>
        static int PreviewDock(string dir, bool light)
        {
            Directory.CreateDirectory(dir);
            var app = new App(true);
            app.StartPreview(!light);
            string[] o = (Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_DOCK") ?? "auto,bottom,4,").Split(',');
            var S = app.Settings;
            S.DockLook = o[0]; S.DockEdge = o[1];
            if (o.Length > 4 && o[4].Length > 0) S.DockEffect = o[4];
            if (o.Length > 5 && o[5].Length > 0) { S.DockIconStyle = o[5]; if (o.Length > 6) S.DockIconTint = o[6]; }
            var dock = new DockWindow(app);
            string extra = o.Length > 3 ? o[3] : "";
            if (extra.Contains("fence")) dock.Items.Insert(dock.Items.Count - 2, new DockItem { Kind = DockKind.Fence, Path = "cust.demo", Name = "School" });
            if (extra.Contains("widgets"))
            {
                dock.Items.RemoveAll(x => x.Kind == DockKind.Widget);
                int at = dock.Items.FindIndex(x => x.Kind == DockKind.Folder);
                foreach (var w in new[] { "clock", "date", "weather", "system", "network", "battery", "timer", "media" }) dock.Items.Insert(at++, new DockItem { Kind = DockKind.Widget, Path = w, Name = w });
            }
            if (extra.Contains("group"))
            {
                var a = dock.Items.Find(x => x.Name == "Games"); var b = dock.Items.Find(x => x.Name == "Chat");
                if (a != null && b != null) { int i = dock.Items.IndexOf(a); dock.Items.Remove(a); dock.Items.Remove(b); dock.Items.Insert(i, new DockItem { Kind = DockKind.Group, Name = "Play", Members = new List<DockItem> { a, b, new DockItem { Kind = DockKind.App, Path = "Music.lnk", Name = "Music" } } }); }
            }
            if (extra.Contains("lite")) dock.Lite = true;
            if (extra.Contains("min"))
            {
                var owner = dock.Items.Find(x => x.Kind == DockKind.App && x.Name == "Notes") ?? dock.Items.Find(x => x.Kind == DockKind.App);
                if (owner != null) { owner.SetIcon(DockTiles.SampleIcon(owner.Name, 3)); dock.SampleMinimized(owner, "Shopping list"); }
            }
            { string bl = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_BARLOOK"); if (!string.IsNullOrEmpty(bl)) S.MenuBarLook = bl; }
            { string il = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_ISLAND"); if (!string.IsNullOrEmpty(il)) S.MenuBarIsland = il; }
            if (extra.Contains("sizes")) { S.DockStartSize = 70; S.DockWidgetSize = 75; S.DockAppSize = 100; dock.Relayout(); }
            float hoverF = -1; float.TryParse(o.Length > 2 ? o[2] : "-1", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hoverF);
            int hover = hoverF < 0 ? -1 : (int)Math.Floor(hoverF);
            dock.Sample(-1);
            int mainAt = -1;
            if (hover >= 0 && hover < dock.Shown.Count)
            {
                // a position between two icons (for smooth pictures of the mouse gliding along the dock)
                Func<int, float> center = i => { var b = dock.Shown[Math.Min(dock.Shown.Count - 1, i)].Box; return o[1] == "bottom" ? b.X + b.Width / 2 : b.Y + b.Height / 2; };
                float fr = hoverF - hover;
                mainAt = (int)(center(hover) + (center(hover + 1) - center(hover)) * fr);
            }
            dock.Sample(mainAt);
            using (var bmp = dock.RenderBitmap()) bmp.Save(Path.Combine(dir, "dock.png"), ImageFormat.Png);
            var sb = new StringBuilder();
            sb.AppendLine("dock " + dock.Left + " " + dock.Top + " " + dock.Width + " " + dock.Height);
            if (extra.Contains("preview") && hover >= 0)
            {
                var it = dock.Shown[hover];
                var pf = new DockPreviewForm(app, dock, it);
                pf.Place(new System.Drawing.Rectangle((int)(dock.Left + it.Box.X), (int)(dock.Top + it.Box.Y), (int)it.Box.Width, (int)it.Box.Height), o[1]);
                using (var b = pf.Render()) b.Save(Path.Combine(dir, "popup.png"), ImageFormat.Png);
                sb.AppendLine("popup " + pf.Left + " " + pf.Top + " " + pf.Width + " " + pf.Height);
            }
            if (extra.Contains("stack"))
            {
                string wantW = extra.Contains("stackweather") ? "weather" : extra.Contains("stackmedia") ? "media" : extra.Contains("stackclock") ? "clock" : extra.Contains("stacksystem") ? "system" : null;
                var it = wantW != null ? dock.Shown.Find(x => x.Kind == DockKind.Widget && x.Path == wantW) : dock.Shown.Find(x => x.Kind == (extra.Contains("stackgroup") ? DockKind.Group : extra.Contains("stackfolder") ? DockKind.Folder : DockKind.Fence));
                if (it != null)
                {
                    var sf = new DockStackForm(app, dock, it);
                    sf.Place(new System.Drawing.Rectangle((int)(dock.Left + it.Box.X), (int)(dock.Top + it.Box.Y), (int)it.Box.Width, (int)it.Box.Height), o[1]);
                    using (var b = sf.Render()) b.Save(Path.Combine(dir, "popup.png"), ImageFormat.Png);
                    sb.AppendLine("popup " + sf.Left + " " + sf.Top + " " + sf.Width + " " + sf.Height);
                }
            }
            if (extra.Contains("fan"))
            {
                var it = dock.Shown.Find(x => x.Kind == (extra.Contains("fanfence") ? DockKind.Fence : DockKind.Folder));
                if (it != null)
                {
                    var ff = new DockFanForm(app, dock, it);
                    ff.Place(dock.ScreenBoxOf(it), dock.IconSize);
                    string at = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_FANAT");
                    if (!string.IsNullOrEmpty(at)) DockFanForm.PreviewAt = float.Parse(at, System.Globalization.CultureInfo.InvariantCulture);
                    ff.CreateControl();
                    using (var b = ff.Render()) b.Save(Path.Combine(dir, "popup.png"), ImageFormat.Png);
                    sb.AppendLine("popup " + ff.Left + " " + ff.Top + " " + ff.Width + " " + ff.Height);
                }
            }
            if (extra.Contains("ask"))
            {
                var af = new DockAskForm(app, delegate { });
                using (var b = af.Render()) b.Save(Path.Combine(dir, "popup.png"), ImageFormat.Png);
                sb.AppendLine("popup " + af.Left + " " + af.Top + " " + af.Width + " " + af.Height);
            }
            if (extra.Contains("good"))
            {
                var gf = new GoodToKnowForm(app); gf.Location = new System.Drawing.Point((1920 - gf.Width) / 2, 120); gf.CreateControl();
                using (var b = gf.Render()) b.Save(Path.Combine(dir, "good.png"), ImageFormat.Png);
                sb.AppendLine("good " + gf.Left + " " + gf.Top + " " + gf.Width + " " + gf.Height);
            }
            if (extra.Contains("spot"))
            {
                app.Dock = dock; var sp = new SpotlightForm(app); sp.CreateControl();
                sp.Open(); sp.SampleQuery(Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_QUERY") ?? "s", "");
                using (var b = sp.Render()) b.Save(Path.Combine(dir, "spot.png"), ImageFormat.Png);
                sb.AppendLine("spot " + sp.Left + " " + sp.Top + " " + sp.Width + " " + sp.Height);
            }
            { string dcol = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_DOCKCOLOR"); if (!string.IsNullOrEmpty(dcol)) { S.DockColor = dcol; dock.Sample(mainAt); using (var bmp3 = dock.RenderBitmap()) bmp3.Save(Path.Combine(dir, "dock.png"), ImageFormat.Png); } }
            if (Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_BENCH") == "1")
            {
                var sw = System.Diagnostics.Stopwatch.StartNew(); int frames = 0;
                for (int i = 0; i < 120; i++) { dock.Sample(200 + (i * 7) % 700); using (dock.RenderBitmap()) { } frames++; }
                sw.Stop(); Console.WriteLine("BENCH ms/frame " + (sw.Elapsed.TotalMilliseconds / frames).ToString("0.0"));
            }
            { string th = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_THEME"); if (!string.IsNullOrEmpty(th)) { S.DockTheme = th; dock.Sample(mainAt); using (var bmp2 = dock.RenderBitmap()) bmp2.Save(Path.Combine(dir, "dock.png"), ImageFormat.Png); } }
            if (extra.Contains("launchpad"))
            {
                app.Dock = dock; var lp = new LaunchpadForm(app); lp.CreateControl(); lp.Open();
                string q = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_QUERY"); if (!string.IsNullOrEmpty(q)) lp.SampleQuery(q);
                string lc = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_LPCAT"); if (!string.IsNullOrEmpty(lc)) lp.SampleCategory(lc);
                string lh = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_LPHOT"); if (!string.IsNullOrEmpty(lh)) lp.SampleHot(int.Parse(lh));
                using (var b = lp.Render()) b.Save(Path.Combine(dir, "launchpad.png"), ImageFormat.Png);
                sb.AppendLine("launchpad " + lp.Left + " " + lp.Top + " " + lp.Width + " " + lp.Height);
            }
            if (extra.Contains("mission"))
            {
                app.Dock = dock; var mc = new MissionControlForm(app); mc.CreateControl(); mc.Open(); mc.SampleHot(0);
                using (var b = mc.Render()) b.Save(Path.Combine(dir, "full.png"), ImageFormat.Png);
                sb.AppendLine("full 0 0 1920 1080");
            }
            if (extra.Contains("ccanim"))
            {
                app.Dock = dock; var ca = new ControlCenterForm(app); ca.CreateControl(); ca.Open();
                for (int f = 0; f <= 12; f++)
                {
                    MacLayer.PreviewAt = f / 12f;
                    using (var b = ca.Render()) b.Save(Path.Combine(dir, "cc" + f.ToString("00") + ".png"), ImageFormat.Png);
                    sb.AppendLine("ccframe " + f + " " + (ca.Left + ca.LastShift.X) + " " + (ca.Top + ca.LastShift.Y) + " " + ca.LastAlpha.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                MacLayer.PreviewAt = -1f;
            }
            if (extra.Contains("cc"))
            {
                app.Dock = dock; var cc = new ControlCenterForm(app); cc.CreateControl(); cc.Open();
                using (var b = cc.Render()) b.Save(Path.Combine(dir, "cc.png"), ImageFormat.Png);
                sb.AppendLine("cc " + cc.Left + " " + cc.Top + " " + cc.Width + " " + cc.Height);
            }
            if (extra.Contains("panel"))
            {
                app.Dock = dock; var wp = new WidgetPanelForm(app); wp.CreateControl(); wp.Open();
                using (var b = wp.Render()) b.Save(Path.Combine(dir, "panel.png"), ImageFormat.Png);
                sb.AppendLine("panel " + wp.Left + " " + wp.Top + " " + wp.Width + " " + wp.Height);
            }
            if (extra.Contains("game")) using (var b = GameBanner.Sample(app)) b.Save(Path.Combine(dir, "game.png"), ImageFormat.Png);
            if (extra.Contains("bar"))
            {
                string bs = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_BARSHOWS"); if (!string.IsNullOrEmpty(bs)) app.Settings.MenuBarShows = bs;
                string bb = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_BATTERY"); if (!string.IsNullOrEmpty(bb)) app.Settings.MenuBarBattery = bb;
                var mb = new MenuBar(app); mb.CreateControl(); mb.Bounds = new System.Drawing.Rectangle(0, 0, 1920, (int)(30 * app.DpiScale));
                using (var b = mb.Render()) b.Save(Path.Combine(dir, "bar.png"), ImageFormat.Png);
                sb.AppendLine("bar 0 0 1920 " + mb.Height);
            }
            File.WriteAllText(Path.Combine(dir, "layout.txt"), sb.ToString());
            return 0;
        }

        static int PreviewSettings(string dir, bool light)
        {
            Directory.CreateDirectory(dir);
            Application.EnableVisualStyles();
            var app = new App(true);
            app.StartPreview(!light);
            app.Dock = new DockWindow(app);
            if (Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_MINE") == "1") { foreach (var i in Market.Offline()) if (i.Id == "tic-tac-toe" || i.Id == "world-clock") { Market.Fetch(i); var d = i.Design.Clone(); d.Id = WDesign.NewId(); app.PutOnDesktop(d, i.Id == "world-clock"); } app.Settings.CustomFences.Add("cust.x"); app.Settings.Titles["cust.x"] = "Homework"; }
            var f = new SettingsForm(app, 0);
            f.StartPosition = FormStartPosition.Manual; f.Location = new System.Drawing.Point(0, 0);
            f.Show();
            string tall = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_HEIGHT");
            if (tall != null) f.Height = int.Parse(tall);
            for (int i = 0; i < 11; i++)
            {
                f.ShowPage(i);
                var until = DateTime.Now.AddMilliseconds(700);
                while (DateTime.Now < until) { Application.DoEvents(); Thread.Sleep(20); }
                var psi = new System.Diagnostics.ProcessStartInfo("import", "-window root -crop " + f.Width + "x" + f.Height + "+" + f.Left + "+" + f.Top + " " + Path.Combine(dir, "settings" + i + ".png")) { UseShellExecute = false };
                using (var pr = System.Diagnostics.Process.Start(psi)) pr.WaitForExit();
            }
            string sq = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_SEARCH");
            if (!string.IsNullOrEmpty(sq))
            {
                f.SetSearch(sq);
                var until2 = DateTime.Now.AddMilliseconds(900);
                while (DateTime.Now < until2) { Application.DoEvents(); Thread.Sleep(20); }
                var psi2 = new System.Diagnostics.ProcessStartInfo("import", "-window root -crop " + f.Width + "x" + f.Height + "+" + f.Left + "+" + f.Top + " " + Path.Combine(dir, "search.png")) { UseShellExecute = false };
                using (var pr = System.Diagnostics.Process.Start(psi2)) pr.WaitForExit();
            }
            return 0;
        }
    }
}
