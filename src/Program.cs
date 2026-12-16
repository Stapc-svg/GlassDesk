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
[assembly: System.Reflection.AssemblyVersion("3.3.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("3.3.0.0")]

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
            // (3.3) the Mac's system tools
            {
                var ab = new AboutPcForm(app); using (var b = ab.Render()) b.Save(Path.Combine(dir, "about-pc.png"), ImageFormat.Png);
                var fq = new ForceQuitForm(app); using (var b = fq.Render()) b.Save(Path.Combine(dir, "force-quit.png"), ImageFormat.Png);
                string txt = Path.Combine(Path.GetTempPath(), "notes.md");
                File.WriteAllText(txt, "# Trip plan\n\n- Pack the charger\n- Book the train (Friday, 9:41)\n- Ask Sam about the camera\n\nBudget: 420 EUR\n");
                var ql = new QuickLookForm(app, txt); using (var b = ql.Render()) b.Save(Path.Combine(dir, "quicklook-text.png"), ImageFormat.Png);
                string pic = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_PIC");
                if (!string.IsNullOrEmpty(pic) && File.Exists(pic)) { var qp = new QuickLookForm(app, pic); using (var b = qp.Render()) b.Save(Path.Combine(dir, "quicklook-picture.png"), ImageFormat.Png); }
                var ov = new ShotOverlay(app, "toolbar"); using (var b = ov.Render(new System.Drawing.Rectangle(560, 260, 760, 430))) b.Save(Path.Combine(dir, "shot-toolbar.png"), ImageFormat.Png);
                ov.SampleOptions(); using (var b = ov.Render(System.Drawing.Rectangle.Empty)) b.Save(Path.Combine(dir, "shot-options.png"), ImageFormat.Png);
                var oa = new ShotOverlay(app, "area"); using (var b = oa.Render(new System.Drawing.Rectangle(560, 260, 760, 430))) b.Save(Path.Combine(dir, "shot-area.png"), ImageFormat.Png);
                var src = Backdrop.For(new System.Drawing.Rectangle(0, 0, 1920, 1080), -1); using (var crop = new System.Drawing.Bitmap(src, 960, 540))
                { var th = new ShotThumb(app, crop, "x.png"); using (var b = th.Render()) b.Save(Path.Combine(dir, "shot-thumb.png"), ImageFormat.Png); }
                app.Dock = null;
                int qi = 0;
                foreach (string q in new[] { "5 km in miles", "72 f", "time in tokyo", "days until christmas", "#7c9cff", "15% of 80", "shut", "force" })
                {
                    var sp = new SpotlightForm(app); sp.CreateControl(); sp.Open(); sp.SampleQuery(q, "");
                    using (var b = sp.Render()) b.Save(Path.Combine(dir, "spot-" + (qi++) + ".png"), ImageFormat.Png);
                }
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
                string lf = Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_LPFOLDER"); if (!string.IsNullOrEmpty(lf)) lp.SampleFolder(lf == "open");
                using (var b = lp.Render()) b.Save(Path.Combine(dir, "full.png"), ImageFormat.Png);
                sb.AppendLine("full 0 0 1920 1080");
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
