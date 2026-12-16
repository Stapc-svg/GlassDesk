// GlassDesk 2.4 - the menu bar: a thin glass bar along the top of the screen with the app in front,
// a middle "island" with CPU, memory and network, and battery, volume and the clock on the right.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Windows.Forms;

namespace GlassDesk
{
    internal class MenuBar : Form
    {
        readonly App app;
        Settings S { get { return app.Settings; } }
        readonly Timer tick;
        DockGlass glass;
        // (3.2) real glass: Windows blurs what's behind the whole bar (maximized windows too, not just the wallpaper)
        readonly GlassBehind behind = new GlassBehind();
        bool RealBar { get { return GlassBehind.ClearLook(app) && !lite && Look != "black" && S.DockTheme != "leopard"; } }
        bool appBar;
        const int AppBarMsg = 0x0400 + 78;
        readonly List<KeyValuePair<RectangleF, Action>> spots = new List<KeyValuePair<RectangleF, Action>>();
        int hot = -1;
        float k;
        int H { get { return (int)(S.MenuBarHeight * k); } }
        float hs { get { return Math.Max(0.85f, Math.Min(1.4f, S.MenuBarHeight / 28f)); } }   // text and icons grow with the bar
        bool Has(string what) { return Shows(S, what); }
        /// <summary>Is this part of the top bar turned on? Parts added in later versions are on unless turned off ("-part").</summary>
        public static bool Shows(Settings S, string what)
        {
            string all = "," + S.MenuBarShows + ",";
            if (what == "taskmgr") return !all.Contains(",-taskmgr,");
            return all.Contains("," + what + ",");
        }
        readonly Dictionary<int, Action> rights = new Dictionary<int, Action>();
        readonly Dictionary<int, string> tips = new Dictionary<int, string>();
        readonly ToolTip tip = new ToolTip { InitialDelay = 400, ShowAlways = true };

        public MenuBar(App app)
        {
            this.app = app;
            k = app.DpiScale;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            Text = "GlassDesk Menu bar";
            tick = new Timer { Interval = 1000 };
            tick.Tick += delegate { CheckFullscreen(); Draw(); };
        }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80 | 0x08000000 | 0x8; return cp; }
        }
        protected override bool ShowWithoutActivation { get { return true; } }

        public void Start()
        {
            CreateHandle();
            Place();
            Show();
            tick.Start();
            Draw();
        }

        public void Place()
        {
            k = app.DpiScale;
            Rectangle scr = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.PrimaryScreen.Bounds;
            Rectangle r = new Rectangle(scr.X, scr.Y, scr.Width, H);
            if (!app.Preview && IsHandleCreated)
            {
                var got = DockNative.ReserveEdge(Handle, AppBarMsg, 1, scr, H, ref appBar);
                if (!got.IsEmpty) r = new Rectangle(got.X, got.Y, got.Width, H);
            }
            Bounds = r;
            Draw();
        }

        public void Shutdown()
        {
            tick.Stop();
            if (IsHandleCreated) DockNative.ReleaseEdge(Handle, ref appBar);
            if (glass != null) { glass.Close(); glass = null; }
            behind.Dispose();
            canvas.Dispose(); liquid.Dispose();
            Hide();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }
            if (m.Msg == AppBarMsg && m.WParam.ToInt32() == 1) BeginInvoke(new Action(Place));
            if (m.Msg == AppBarMsg && m.WParam.ToInt32() == 2) { bool fs = m.LParam != IntPtr.Zero; if (fs) { fsHidden = true; if (glass != null) glass.Hide(); Hide(); } else { BeginInvoke(new Action(delegate { CheckFullscreen(); if (!fsHidden) { Show(); Draw(); } })); } }
            base.WndProc(ref m);
        }

        // ---- full screen: the bar steps aside; a game in front: no glass ----
        bool fsHidden, lite;
        void CheckFullscreen()
        {
            if (app.Preview) return;
            bool full = Native.FullScreenAppRunning() || DockNative.FullscreenInFront();
            if (full && !fsHidden) { fsHidden = true; if (glass != null) glass.Hide(); Hide(); hot = -1; }
            else if (!full && fsHidden) { fsHidden = false; Show(); Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); }
            lite = (S.DockLiteGames && (full || DockNative.GameInFront())) || (app.Dock != null && !app.Dock.IsDisposed && app.Dock.Busy);
        }

        // ---------------------------------------------------------------- drawing
        /// <summary>After a change in Settings: a new height moves the bar, anything else just redraws it.</summary>
        public void Refresh() { if (Height != H) Place(); else Draw(); }

        void Draw()
        {
            if (!IsHandleCreated || Width <= 0 || (!Visible && !app.Preview)) return;
            if (!app.Preview && Height != H) { Place(); return; }
            if (S.DockRealBlur && !lite && Environment.TickCount - liquidAt > (S.LowPower ? 3000 : 500) && (app.Preview || Environment.TickCount - canvas.PushedAt > 70 || liquid.Image == null)) UpdateLiquid();
            var bmp = canvas.Ensure(Width, Height);
            using (var g = Graphics.FromImage(bmp)) { Gfx.Setup(g); g.Clear(Color.Transparent); Paint(g); }
            canvas.Push(Handle, Left, Top, 255);
            behind.Sync(this, RealBar && GlassBehind.Available(app) && Visible && !fsHidden, Bounds, new RectangleF(0, 0, Width, Height), 0);
        }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible) behind.Off(); }

        readonly LayeredCanvas canvas = new LayeredCanvas();
        readonly LiquidSurface liquid = new LiquidSurface();
        int liquidAt;
        /// <summary>The live glass: what's behind the bar, blurred and bent at its bottom edge.</summary>
        void UpdateLiquid()
        {
            liquidAt = Environment.TickCount;
            try
            {
                int m = Height / 2;
                var src = new Rectangle(Left - m, Top - m, Width + 2 * m, Height + 2 * m);
                Bitmap back;
                if (app.Preview) { back = new Bitmap(src.Width, src.Height); using (var g = Graphics.FromImage(back)) g.DrawImage(Backdrop.For(new Rectangle(0, 0, 1920, 1080), -1), new Rectangle(0, 0, src.Width, src.Height), src, GraphicsUnit.Pixel); }
                else back = LiquidSurface.Capture(src);
                using (back) liquid.Update(back, m, Width, Height, 0, 0.4f);
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        public Bitmap Render()
        {
            if (app.Preview && S.DockRealBlur) UpdateLiquid();
            var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp)) { Gfx.Setup(g); g.Clear(Color.Transparent); Paint(g); }
            return bmp;
        }

        void Push(Bitmap bmp)
        {
            IntPtr scr = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(scr), hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hb = bmp.GetHbitmap(Color.FromArgb(0)); old = Native.SelectObject(mem, hb);
                var size = new Native.SIZE(bmp.Width, bmp.Height); var src = new Native.POINT(0, 0); var dst = new Native.POINT(Left, Top);
                var blend = new Native.BLENDFUNCTION { BlendOp = Native.AC_SRC_OVER, SourceConstantAlpha = 255, AlphaFormat = Native.AC_SRC_ALPHA };
                Native.UpdateLayeredWindow(Handle, scr, ref dst, ref size, mem, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally { Native.ReleaseDC(IntPtr.Zero, scr); if (hb != IntPtr.Zero) { Native.SelectObject(mem, old); Native.DeleteObject(hb); } Native.DeleteDC(mem); }
        }

        string Look { get { return S.MenuBarLook == "auto" ? (S.DockLook == "light" ? "light" : S.DockLook == "clear" ? "clear" : S.DockLook == "auto" && !app.Theme.Dark ? "light" : "dark") : S.MenuBarLook; } }
        bool Dark { get { if (lite) return true; if (S.DockTheme == "leopard" && S.MenuBarLook != "black") return false; string l = Look; return l == "light" ? false : l == "clear" ? (RealBar ? app.Theme.Dark : liquid.Image == null || liquid.Brightness < 0.62f) : true; } }

        void Paint(Graphics g)
        {
            spots.Clear(); rights.Clear(); tips.Clear();
            bool dark = Dark;
            Color ink = dark ? Color.White : Color.FromArgb(28, 28, 32), sub = dark ? Color.FromArgb(185, 255, 255, 255) : Color.FromArgb(150, 28, 28, 32);
            var all = new RectangleF(0, 0, Width, Height);
            // the glass: Windows blurs what's behind it; a light tint on top, like macOS
            string look = Look;
            bool real = S.DockRealBlur && liquid.Image != null && !lite;
            if (look == "black" || lite) using (var b = new SolidBrush(Color.Black)) g.FillRectangle(b, all);
            else if (S.DockTheme == "leopard")
            {
                // Leopard: a glossy light-grey bar, brighter at the top, with a fine line under it
                if (real) liquid.Draw(g, all, 0);
                using (var lg = new LinearGradientBrush(new PointF(0, -1), new PointF(0, Height + 1), Color.FromArgb(real ? 200 : 245, 246, 247, 250), Color.FromArgb(real ? 215 : 250, 212, 216, 224))) g.FillRectangle(lg, all);
                using (var lg = new LinearGradientBrush(new PointF(0, -1), new PointF(0, Height * 0.5f), Color.FromArgb(150, 255, 255, 255), Color.FromArgb(0, 255, 255, 255))) g.FillRectangle(lg, 0, 0, Width, Height * 0.5f);
                using (var pen = new Pen(Color.FromArgb(120, 90, 96, 110), 1f)) g.DrawLine(pen, 0, Height - 0.5f, Width, Height - 0.5f);
            }
            else if (RealBar)
            {
                // Windows' blur is under the bar: just a see-through tint (a bit stronger so the text always reads)
                int a = look == "clear" ? 45 : dark ? 95 : 120;
                if (S.DockTheme == "sequoia") a = Math.Min(235, a + 60);   // Sequoia: more frosted
                using (var b = new SolidBrush(dark ? Color.FromArgb(a, 20, 20, 24) : Color.FromArgb(a, 246, 246, 248))) g.FillRectangle(b, all);
                using (var pen = new Pen(Color.FromArgb(dark ? 40 : 60, 255, 255, 255), 1f)) g.DrawLine(pen, 0, Height - 0.5f, Width, Height - 0.5f);
            }
            else
            {
                if (real) liquid.Draw(g, all, 0);
                else
                    try { var blur = Backdrop.For(app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.PrimaryScreen.Bounds, 3); if (blur != null) g.DrawImage(blur, Rectangle.Round(all), new Rectangle(Left, Top, Width, Height), GraphicsUnit.Pixel); } catch { }
                int a = look == "clear" ? (real ? 18 : 60) : dark ? (real ? 70 : 120) : (real ? 90 : 150);
                if (S.DockTheme == "sequoia") a = Math.Min(235, a + (look == "clear" ? 40 : 70));   // Sequoia: flatter, more frosted
                using (var b = new SolidBrush(dark ? Color.FromArgb(a, 20, 20, 24) : Color.FromArgb(a, 246, 246, 248))) g.FillRectangle(b, all);
                if (look == "clear") using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1f)) g.DrawLine(pen, 0, Height - 0.5f, Width, Height - 0.5f);
            }

            var f = Gfx.F("Segoe UI", 13f * k * hs, FontStyle.Regular);
            var fb = Gfx.F("Segoe UI Semibold", 13f * k * hs, FontStyle.Bold);
            float pad = 14 * k, cy = Height / 2f;

            // left: the GlassDesk mark, the app in front in bold, its window title like menu items
            var logo = new RectangleF(pad, cy - 7.5f * k * hs, 15 * k * hs, 15 * k * hs);
            Glyph.Logo(g, logo, ink);
            Spot(new RectangleF(0, 0, logo.Right + 9 * k, Height), delegate { SystemMenu(); });
            string front, title; FrontApp(out front, out title);
            float x = logo.Right + 16 * k;
            if (Has("app"))
            {
                using (var b = new SolidBrush(ink)) g.DrawString(front, fb, b, new PointF(x, cy - g.MeasureString(front, fb).Height / 2));
                x += g.MeasureString(front, fb).Width + 14 * k;
            }
            leftEnd = x;
            float maxTitle = Width / 2f - IslandWidth / 2f - x - 30 * k;
            if (title.Length > 0 && maxTitle > 60 * k && Has("title"))
                using (var b = new SolidBrush(sub)) g.DrawString(title, f, b, new RectangleF(x, 0, maxTitle, Height), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });

            // right: clock, then small white icons like on a Mac
            float rx = Width - pad;
            string clock = (Has("date") ? app.Now.ToString("ddd d MMM", CultureInfo.CurrentCulture) + "  " : "") + app.Now.ToString(S.Clock24 ? "HH:mm" : "h:mm tt", CultureInfo.CurrentCulture);
            rights[spots.Count] = delegate { Open("ms-actioncenter:"); };
            tips[spots.Count] = Lang.L("Widgets") + "  ·  " + Lang.L("right-click: notifications");
            rx = Right(g, clock, f, ink, rx, delegate { app.ShowWidgetPanel(); });
            rx -= 2 * k;
            if (Has("control")) rx = Icon(g, rx - 8 * k, ink, (gg, r) => Glyph.Toggles(gg, r, ink), delegate { app.ShowControlCenter(); }, 18, Lang.L("Control Center"), delegate { Open("ms-actioncenter:controlcenter/&showFooter=true"); });
            if (Has("search")) rx = Icon(g, rx - 8 * k, ink, (gg, r) => Glyph.Search(gg, r, ink), delegate { app.ShowSpotlight(); });
            if (Has("taskmgr")) rx = Icon(g, rx - 8 * k, ink, (gg, r) => Glyph.Activity(gg, r, ink, app.Stats.Cpu), delegate { TaskMenu(); }, 20, Lang.L("Task Manager"), delegate { Open("taskmgr.exe"); });
            bool muted; float vol = app.Preview ? 0.6f : Sound.Get(out muted);
            volumeSpot = RectangleF.Empty;
            if (vol >= 0 && Has("volume")) { int at = spots.Count; rx = Icon(g, rx - 8 * k, ink, (gg, r) => Glyph.Speaker(gg, r, ink, vol), delegate { Open("ms-settings:sound"); }); if (spots.Count > at) { volumeSpot = spots[at].Key; tips[at] = Lang.L("Volume") + " " + (int)Math.Round(vol * 100) + "%  ·  " + Lang.L("scroll to change it"); } }
            if (Has("wifi")) rx = Icon(g, rx - 8 * k, ink, (gg, r) => Glyph.Wifi(gg, r, ink, app.Preview || System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()), delegate { WifiMenu(); }, 18, Lang.L("Wi-Fi"), delegate { Open("ms-settings:network-wifi"); });
            int bat = app.Stats.Battery;
            if (bat >= 0 && Has("battery"))
            {
                // three styles: icon + number (default), icon only, number inside a bigger battery
                string bs = S.MenuBarBattery;
                if (bs == "inside") rx = Icon(g, rx - 8 * k, ink, (gg, r) => Glyph.Battery(gg, r, ink, bat, app.Stats.Charging, true), delegate { Open("ms-settings:batterysaver"); }, 34);
                else
                {
                    if (bs != "icon") rx = Right(g, bat + "%", f, ink, rx - 8 * k, delegate { Open("ms-settings:batterysaver"); });
                    rx = Icon(g, rx - (bs == "icon" ? 8 : 4) * k, ink, (gg, r) => Glyph.Battery(gg, r, ink, bat, app.Stats.Charging), delegate { Open("ms-settings:batterysaver"); }, 26);
                }
            }
            if (Has("net"))
            {
                if (!app.Preview) DockTiles.SampleNet(); else { DockTiles.Down = 1.2 * 1048576; DockTiles.Up = 86 * 1024; }
                var fs = Gfx.F("Segoe UI", 9.5f * k * hs, FontStyle.Bold);
                string dn = "↓ " + DockTiles.Speed(DockTiles.Down), up = "↑ " + DockTiles.Speed(DockTiles.Up);
                float w = Math.Max(g.MeasureString(dn, fs).Width, g.MeasureString(up, fs).Width);
                float nx = rx - 10 * k - w;
                using (var b = new SolidBrush(ink)) { g.DrawString(up, fs, b, new PointF(nx, cy - fs.Height + 1 * k)); g.DrawString(dn, fs, b, new PointF(nx, cy - 1 * k)); }
                Spot(new RectangleF(nx - 4 * k, 0, w + 8 * k, Height), delegate { TaskMenu(); });
                rx = nx;
            }
            if (Has("tray")) rx = Tray(g, rx - 14 * k, ink);
            Island(g, cy, f);
        }

        float leftEnd;
        // ---- background apps (the icons by the Windows clock), right to left ----
        float Tray(Graphics g, float right, Color ink)
        {
            var all = TrayApps.Get(app);
            if (all.Count == 0) return right;
            float step = 16 * k * hs + 14 * k;
            float limit = S.MenuBarIsland == "off" ? Math.Max(leftEnd + 40 * k, Width / 2f) : Width / 2f + IslandWidth / 2f + 24 * k;
            int fit = (int)Math.Max(0, Math.Floor((right - limit) / step));
            if (fit <= 0) return right;
            int shown = all.Count <= fit ? all.Count : Math.Max(0, fit - 1);
            float rx = right;
            if (shown < all.Count)
            {
                var rest = all.GetRange(shown, all.Count - shown);
                rx = Icon(g, rx, ink, (gg, r) => { using (var p = new Pen(ink, Math.Max(1.4f, r.Height * 0.11f)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) gg.DrawLines(p, new[] { new PointF(r.X + r.Width * 0.3f, r.Y + r.Height * 0.38f), new PointF(r.X + r.Width * 0.5f, r.Y + r.Height * 0.6f), new PointF(r.X + r.Width * 0.7f, r.Y + r.Height * 0.38f) }); },
                    delegate { TrayList(rest); }, 16, Lang.L("More background apps"));
                rx -= 14 * k;
            }
            for (int i = shown - 1; i >= 0; i--)
            {
                var e = all[i];
                rx = Icon(g, rx, ink, (gg, r) =>
                {
                    if (e.Icon != null) { gg.InterpolationMode = InterpolationMode.HighQualityBicubic; float s = Math.Min(r.Width, r.Height) + 2 * k; gg.DrawImage(e.Icon, new RectangleF(r.X + r.Width / 2 - s / 2, r.Y + r.Height / 2 - s / 2, s, s)); }
                    else Gfx.FillRound(gg, Color.FromArgb(160, ink), r, 4 * k);
                }, delegate { TrayApps.Open(e); }, 16, e.Name, delegate { TrayMenu(e); });
                rx -= 14 * k;
            }
            return rx + 14 * k;
        }

        void TrayList(List<TrayApps.Entry> rest)
        {
            var m = app.NewMenu();
            m.ShowImageMargin = true;
            foreach (var e in rest) { var ee = e; m.Items.Add(e.Name, e.Icon, delegate { TrayApps.Open(ee); }); }
            m.Show(Cursor.Position);
        }

        void TrayMenu(TrayApps.Entry e)
        {
            var m = app.NewMenu();
            m.Items.Add(new ToolStripMenuItem(e.Name) { Enabled = false });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Open"), null, delegate { TrayApps.Open(e); });
            if (System.IO.File.Exists(e.Exe)) m.Items.Add(Lang.L("Show in File Explorer"), null, delegate { try { Process.Start("explorer.exe", "/select,\"" + e.Exe + "\""); } catch { } });
            m.Items.Add(Lang.L("Hide from the top bar"), null, delegate
            {
                var l = new List<string>(S.MenuBarTrayHidden.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)); l.Add(e.Key);
                S.MenuBarTrayHidden = string.Join(",", l.ToArray()); S.Save(); TrayApps.Forget(); Draw();
            });
            m.Show(Cursor.Position);
        }

        // ---- Task Manager: CPU and memory, the apps using the most memory, End task ----
        static readonly HashSet<string> SystemParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Idle", "System", "Registry", "Memory Compression", "dwm", "csrss", "winlogon", "fontdrvhost", "sihost", "ctfmon", "svchost", "RuntimeBroker",
            "taskhostw", "conhost", "dllhost", "SearchHost", "StartMenuExperienceHost", "TextInputHost", "ShellExperienceHost", "smartscreen", "SecurityHealthSystray",
            "LockApp", "SearchIndexer", "WidgetService", "Widgets", "ShellHost", "ApplicationFrameHost", "SystemSettingsBroker", "UserOOBEBroker", "audiodg", "smss", "lsass", "services", "wininit",
        };
        void TaskMenu()
        {
            var m = app.NewMenu();
            m.ShowImageMargin = true;
            var st = app.Stats;
            float ram = st.RamTotal > 0 ? (float)st.RamUsed / st.RamTotal : 0;
            m.Items.Add(new ToolStripMenuItem(Lang.L("CPU") + "  " + (int)Math.Round(st.Cpu * 100) + "%     " + Lang.L("Memory") + "  " + (int)Math.Round(ram * 100) + "%" +
                (st.RamTotal > 0 ? "  (" + Gb((long)st.RamUsed) + " / " + Gb((long)st.RamTotal) + ")" : "")) { Enabled = false });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(new ToolStripMenuItem(Lang.L("Using the most memory")) { Enabled = false });
            var apps = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int session = -1;
            try { using (var me = Process.GetCurrentProcess()) session = me.SessionId; } catch { }
            if (app.Preview) { apps["chrome"] = 2100L << 20; apps["Discord"] = 640L << 20; apps["Code"] = 820L << 20; apps["Spotify"] = 310L << 20; }
            else
                foreach (var p in Process.GetProcesses())
                    try
                    {
                        if (p.SessionId != session || SystemParts.Contains(p.ProcessName)) continue;
                        long ws = p.WorkingSet64; long have;
                        apps[p.ProcessName] = apps.TryGetValue(p.ProcessName, out have) ? have + ws : ws;
                        if (!paths.ContainsKey(p.ProcessName)) try { paths[p.ProcessName] = p.MainModule.FileName; } catch { paths[p.ProcessName] = ""; }
                    }
                    catch { }
                    finally { p.Dispose(); }
            var list = new List<KeyValuePair<string, long>>(apps);
            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            for (int i = 0; i < Math.Min(9, list.Count); i++)
            {
                string pn = list[i].Key, path; paths.TryGetValue(pn, out path);
                string name = !string.IsNullOrEmpty(path) ? DockApps.FriendlyName(path) : pn;
                if (name.EndsWith(".Root")) name = name.Substring(0, name.Length - 5);
                Bitmap icon = null;
                if (!string.IsNullOrEmpty(path)) try { using (var ic = System.Drawing.Icon.ExtractAssociatedIcon(path)) icon = new Bitmap(ic.ToBitmap(), new Size((int)(16 * k), (int)(16 * k))); } catch { }
                var item = new ToolStripMenuItem(name + "     " + Gb(list[i].Value), icon);
                string pp = path, nn = name;
                item.DropDownItems.Add(Lang.L("Switch to it"), null, delegate
                {
                    foreach (var h in DockNative.AppWindows()) if (string.Equals(System.IO.Path.GetFileNameWithoutExtension(DockNative.ExeOf(h)), pn, StringComparison.OrdinalIgnoreCase)) { DockNative.Activate(h); return; }
                    if (!string.IsNullOrEmpty(pp)) Open(pp);
                });
                m.Items.Add(item);
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Open Task Manager"), null, delegate { Open("taskmgr.exe"); });
            m.Items.Add(Lang.L("Startup apps"), null, delegate { Open("ms-settings:startupapps"); });
            m.Show(new Point(Cursor.Position.X, Bottom + (int)(4 * k)));
        }
        static string Gb(long bytes) { double g = bytes / 1073741824.0; return g >= 1 ? g.ToString("0.0", CultureInfo.CurrentCulture) + " GB" : (bytes >> 20) + " MB"; }

        // ---- right-click on the bar: change it right here ----
        public static readonly string[][] Looks = { new[] { "auto", "Like the dock" }, new[] { "dark", "Dark glass" }, new[] { "light", "Light glass" }, new[] { "clear", "Clear glass" }, new[] { "black", "Black" } };
        public static readonly string[][] Parts =
        {
            new[] { "app", "App in front" }, new[] { "title", "Window title" }, new[] { "tray", "Background apps" }, new[] { "battery", "Battery" }, new[] { "net", "Network speed" }, new[] { "wifi", "Wi-Fi" },
            new[] { "volume", "Volume" }, new[] { "taskmgr", "Task Manager" }, new[] { "search", "Spotlight button" }, new[] { "control", "Quick settings" }, new[] { "date", "Date" },
        };
        public static readonly string[][] Themes = { new[] { "tahoe", "Tahoe (liquid glass)" }, new[] { "sequoia", "Sequoia (frosted)" }, new[] { "leopard", "Leopard (3D shelf)" } };
        public static void SetTheme(App app, string v)
        {
            app.Settings.DockTheme = v; app.Settings.Save();
            if (app.Bar != null && !app.Bar.IsDisposed) app.Bar.Refresh();
            if (app.Dock != null && !app.Dock.IsDisposed) app.Dock.Kick();
        }
        public static void TogglePart(Settings S, string id, bool on)
        {
            var l = new List<string>(S.MenuBarShows.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            l.Remove(id); l.Remove("-" + id);
            if (id == "taskmgr") { if (!on) l.Add("-taskmgr"); } else if (on) l.Add(id);
            S.MenuBarShows = string.Join(",", l.ToArray()); S.Save();
        }
        /// <summary>(3.3) The logo menu: about this PC, settings, recent items, force quit and the power choices.</summary>
        void SystemMenu()
        {
            var m = app.NewMenu();
            m.Items.Add(Lang.L("About This PC"), null, delegate { AboutPcForm.Show(app); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Windows Settings…"), null, delegate { Open("ms-settings:"); });
            m.Items.Add(Lang.L("GlassDesk Settings…"), null, delegate { app.ShowSettings(); });
            m.Items.Add(Lang.L("Microsoft Store…"), null, delegate { Open("ms-windows-store:"); });
            m.Items.Add(new ToolStripSeparator());
            var recent = new ToolStripMenuItem(Lang.L("Recent Items"));
            try
            {
                var dir = new System.IO.DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent));
                var lnks = new List<System.IO.FileInfo>(dir.GetFiles("*.lnk"));
                lnks.Sort((a, b) => b.LastWriteTime.CompareTo(a.LastWriteTime));
                int n = 0;
                foreach (var f in lnks)
                {
                    if (n >= 12) break;
                    string t = DockNative.LinkTarget(f.FullName);
                    if (t.Length == 0 || !(System.IO.File.Exists(t) || System.IO.Directory.Exists(t))) continue;
                    string tt = t; recent.DropDownItems.Add(System.IO.Path.GetFileName(t.TrimEnd('\\')), null, delegate { Open(tt); }); n++;
                }
            }
            catch { }
            if (recent.DropDownItems.Count == 0) recent.DropDownItems.Add(new ToolStripMenuItem(Lang.L("Nothing yet")) { Enabled = false });
            m.Items.Add(recent);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Force Quit Apps…") + (S.ForceQuitKey ? "    Ctrl+Alt+Esc" : ""), null, delegate { ForceQuitForm.Show(app); });
            m.Items.Add(Lang.L("Screenshot…") + (S.ShotKeys ? "    Ctrl+Shift+5" : ""), null, delegate { Screenshots.Start(app, "toolbar"); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Sleep"), null, delegate { Power.Sleep(); });
            m.Items.Add(Lang.L("Restart…"), null, delegate { Power.Restart(); });
            m.Items.Add(Lang.L("Shut Down…"), null, delegate { Power.ShutDown(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Lock Screen") + "    Win+L", null, delegate { Power.Lock(); });
            m.Items.Add(string.Format(Lang.L("Log Out {0}…"), Environment.UserName), null, delegate { Power.LogOut(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("GlassDesk menu"), null, delegate { app.ShowTrayMenuAt(Cursor.Position); });
            m.Show(Cursor.Position);
        }

        void BarMenu()
        {
            var m = app.NewMenu();
            var look = new ToolStripMenuItem(Lang.L("Look"));
            foreach (var o in Looks) { string v = o[0]; look.DropDownItems.Add(new ToolStripMenuItem(Lang.L(o[1]), null, delegate { S.MenuBarLook = v; S.Save(); Draw(); }) { Checked = S.MenuBarLook == v }); }
            m.Items.Add(look);
            var show = new ToolStripMenuItem(Lang.L("Show"));
            foreach (var o in Parts) { string v = o[0]; bool on = Has(v); show.DropDownItems.Add(new ToolStripMenuItem(Lang.L(o[1]), null, delegate { TogglePart(S, v, !on); Draw(); }) { Checked = on }); }
            if (S.MenuBarTrayHidden.Length > 0)
            {
                show.DropDownItems.Add(new ToolStripSeparator());
                show.DropDownItems.Add(Lang.L("Show hidden background apps again"), null, delegate { S.MenuBarTrayHidden = ""; S.Save(); TrayApps.Forget(); Draw(); });
            }
            m.Items.Add(show);
            var batt = new ToolStripMenuItem(Lang.L("Battery"));
            foreach (var o in new[] { new[] { "percent", "Icon and number" }, new[] { "icon", "Icon only" }, new[] { "inside", "Number inside" } }) { string v = o[0]; batt.DropDownItems.Add(new ToolStripMenuItem(Lang.L(o[1]), null, delegate { S.MenuBarBattery = v; S.Save(); Draw(); }) { Checked = S.MenuBarBattery == v }); }
            m.Items.Add(batt);
            var notch = new ToolStripMenuItem(Lang.L("Notch"));
            foreach (var o in new[] { new[] { "notch", "Notch" }, new[] { "pill", "Pill" }, new[] { "off", "Off" } }) { string v = o[0]; notch.DropDownItems.Add(new ToolStripMenuItem(Lang.L(o[1]), null, delegate { S.MenuBarIsland = v; S.Save(); Draw(); }) { Checked = S.MenuBarIsland == v }); }
            m.Items.Add(notch);
            var size = new ToolStripMenuItem(Lang.L("Height"));
            foreach (var o in new[] { new object[] { 24, "Thin" }, new object[] { 28, "Normal" }, new object[] { 34, "Tall" } }) { int v = (int)o[0]; size.DropDownItems.Add(new ToolStripMenuItem(Lang.L((string)o[1]), null, delegate { S.MenuBarHeight = v; S.Save(); Place(); }) { Checked = S.MenuBarHeight == v }); }
            m.Items.Add(size);
            var theme = new ToolStripMenuItem(Lang.L("Mac theme"));
            foreach (var o in Themes) { string v = o[0]; theme.DropDownItems.Add(new ToolStripMenuItem(Lang.L(o[1]), null, delegate { SetTheme(app, v); }) { Checked = S.DockTheme == v }); }
            m.Items.Add(theme);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Launchpad") + "    Ctrl+Alt+L", null, delegate { app.ShowLaunchpad(); });
            m.Items.Add(Lang.L("Mission Control") + "    Ctrl+Alt+↑", null, delegate { app.ShowMissionControl(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Top bar settings…"), null, delegate { app.ShowSettings(SettingsForm.MenuBarPage); });
            m.Items.Add(Lang.L("Good to know…"), null, delegate { GoodToKnowForm.Show(app); });
            m.Items.Add(Lang.L("GlassDesk menu"), null, delegate { app.ShowTrayMenuAt(Cursor.Position); });
            m.Items.Add(Lang.L("Turn off the top bar"), null, delegate { S.MenuBarOn = false; S.Save(); app.ApplyDock(); });
            m.Show(new Point(Cursor.Position.X, Bottom + (int)(4 * k)));
        }

        // ---- the island (notch) in the middle ----
        float IslandWidth { get { if (S.MenuBarIsland == "off") return 0; int n = 0; foreach (var p in S.MenuBarIslandShows.Split(',')) if (p.Length > 0) n++; return Math.Max(1, n) * 104 * k + 24 * k; } }
        void Island(Graphics g, float cy, Font f)
        {
            if (S.MenuBarIsland == "off") return;
            float iw = IslandWidth, ih = S.MenuBarIsland == "notch" ? Height + 4 * k : Height - 6 * k;
            var isl = new RectangleF(Width / 2f - iw / 2, S.MenuBarIsland == "notch" ? 0 : 3 * k, iw, ih);
            using (var path = S.MenuBarIsland == "notch" ? Glyph.Notch(isl, 11 * k, 7 * k) : Gfx.Round(isl, ih / 2))
            using (var b = new SolidBrush(Color.FromArgb(S.MenuBarIsland == "notch" ? 255 : 225, 0, 0, 0))) g.FillPath(b, path);
            var st = app.Stats;
            float ram = st.RamTotal > 0 ? (float)st.RamUsed / st.RamTotal : 0;
            float x = isl.X + 14 * k;
            foreach (var part in S.MenuBarIslandShows.Split(','))
            {
                switch (part.Trim())
                {
                    case "cpu": Ring(g, new PointF(x + 8 * k, cy), st.Cpu, Color.FromArgb(255, 255, 140, 80), (int)Math.Round(st.Cpu * 100) + "%", f); break;
                    case "ram": Ring(g, new PointF(x + 8 * k, cy), ram, Color.FromArgb(255, 100, 170, 255), (int)Math.Round(ram * 100) + "%", f); break;
                    case "net": using (var b = new SolidBrush(Color.White)) g.DrawString("↓" + DockTiles.Speed(DockTiles.Down), Gfx.F("Segoe UI", 11.5f * k, FontStyle.Regular), b, new PointF(x, cy - 8 * k)); break;
                    case "music":
                        { var m = DockTiles.Music; m.Need(app); using (var b = new SolidBrush(Color.White)) g.DrawString(m.Has ? "♪ " + m.Title : "♪", Gfx.F("Segoe UI", 11.5f * k, FontStyle.Regular), b, new RectangleF(x, 0, 100 * k, Height), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }); }
                        break;
                    default: continue;
                }
                x += 104 * k;
            }
            if (!app.Preview) DockTiles.SampleNet();
            Spot(isl, delegate { Open("taskmgr.exe"); });
        }

        float Icon(Graphics g, float right, Color ink, Action<Graphics, RectangleF> draw, Action click, int w = 18, string tipText = null, Action right2 = null)
        {
            float iw = w * k * hs, ih = 16 * k * hs;
            var r = new RectangleF(right - iw, Height / 2f - ih / 2, iw, ih);
            int i = spots.Count;
            if (hot == i) Gfx.FillRound(g, Color.FromArgb(Dark ? 50 : 30, Dark ? 255 : 0, Dark ? 255 : 0, Dark ? 255 : 0), RectangleF.Inflate(r, 5 * k, 3 * k), 6 * k);
            draw(g, r);
            if (tipText != null) tips[spots.Count] = tipText;
            if (right2 != null) rights[spots.Count] = right2;
            Spot(RectangleF.Inflate(r, 5 * k, Height), click);
            return r.X;
        }

        void Ring(Graphics g, PointF c, float v, Color col, string text, Font f)
        {
            float r = 6.5f * k, w = 2.6f * k;
            var rr = new RectangleF(c.X - r, c.Y - r, 2 * r, 2 * r);
            using (var p = new Pen(Color.FromArgb(70, 255, 255, 255), w)) g.DrawEllipse(p, rr);
            if (v > 0.005f) using (var p = new Pen(col, w) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, rr, -90, 360 * Math.Min(1f, v));
            using (var b = new SolidBrush(Color.White)) g.DrawString(text, f, b, new PointF(c.X + r + 6 * k, c.Y - g.MeasureString(text, f).Height / 2));
        }

        float Right(Graphics g, string s, Font f, Color c, float right, Action click)
        {
            var sz = g.MeasureString(s, f);
            float x = right - sz.Width;
            var r = new RectangleF(x - 4 * k, 0, sz.Width + 8 * k, Height);
            int i = spots.Count;
            if (hot == i) Gfx.FillRound(g, Color.FromArgb(Dark ? 50 : 30, Dark ? 255 : 0, Dark ? 255 : 0, Dark ? 255 : 0), RectangleF.Inflate(r, 0, -3 * k), 6 * k);
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, new PointF(x, Height / 2f - sz.Height / 2));
            Spot(r, click);
            return x;
        }
        void Spot(RectangleF r, Action a) { spots.Add(new KeyValuePair<RectangleF, Action>(r, a)); }

        void FrontApp(out string name, out string title)
        {
            name = Lang.L("Desktop"); title = "";
            if (app.Preview) { name = "Browser"; title = "Weekend trip ideas"; return; }
            try
            {
                IntPtr fg = DockNative.GetForegroundWindow();
                string cls = DockNative.ClassOf(fg);
                if (fg == IntPtr.Zero || cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return;
                string exe = DockNative.ExeOf(fg);
                title = DockNative.Title(fg);
                name = exe.Length > 0 ? DockApps.FriendlyName(exe) : title;
                if (title == name) title = "";
                if (title.EndsWith(" - " + name)) title = title.Substring(0, title.Length - name.Length - 3);
                if (title.EndsWith(" — " + name)) title = title.Substring(0, title.Length - name.Length - 3);
            }
            catch { }
        }

        static void Open(string what) { try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true }); } catch { } }

        // ---- scroll over the sound icon to change the volume, like a Mac ----
        RectangleF volumeSpot;
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (volumeSpot.IsEmpty || !volumeSpot.Contains(e.Location)) return;
            bool muted; float v = Sound.Get(out muted); if (v < 0) return;
            v = Math.Max(0, Math.Min(1, (float)Math.Round((v + (e.Delta > 0 ? 0.04f : -0.04f)) * 50) / 50f));
            Sound.Set(v); if (muted && v > 0) Sound.SetMute(false);
            Draw();
            tip.Show(Lang.L("Volume") + " " + (int)Math.Round(v * 100) + "%", this, (int)volumeSpot.X, Height + (int)(6 * k), 900);
        }

        // ---- Wi-Fi: the networks around you, right in the menu bar ----
        void WifiMenu()
        {
            var m = app.NewMenu();
            List<Wlan.Net> nets = app.Preview ? Wlan.Sample() : Wlan.List();
            if (nets == null) { Open("ms-availablenetworks:"); return; }   // no Wi-Fi card, or Windows said no: Windows' own list
            m.Items.Add(new ToolStripMenuItem(Lang.L("Wi-Fi")) { Enabled = false, Font = Gfx.F("Segoe UI Semibold", 9.5f, FontStyle.Bold) });
            if (nets.Count == 0) m.Items.Add(new ToolStripMenuItem(Lang.L("No networks found")) { Enabled = false });
            foreach (var n in nets)
            {
                var net = n;
                string bars = net.Signal >= 75 ? "▂▄▆█" : net.Signal >= 50 ? "▂▄▆" : net.Signal >= 25 ? "▂▄" : "▂";
                var it = new ToolStripMenuItem((net.Connected ? "✓  " : "     ") + net.Ssid + (net.Secured ? "  🔒" : "") + "     " + bars);
                if (net.Connected) it.Font = Gfx.F("Segoe UI Semibold", 9f, FontStyle.Bold);
                it.Click += delegate
                {
                    if (net.Connected) return;
                    if (net.Profile.Length == 0 || !Wlan.Connect(net)) Open("ms-availablenetworks:");   // new network: Windows asks for the password
                };
                m.Items.Add(it);
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Other networks…"), null, delegate { Open("ms-availablenetworks:"); });
            m.Items.Add(Lang.L("Wi-Fi settings…"), null, delegate { Open("ms-settings:network-wifi"); });
            m.Show(new Point(Cursor.Position.X - (int)(120 * k), Bottom + (int)(4 * k)));
            if (!app.Preview) Wlan.Scan();   // look again in the background, so the list is fresh next time
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = spots.FindIndex(s => s.Key.Contains(e.Location));
            if (h != hot)
            {
                hot = h; Draw();
                string t;
                if (h >= 0 && tips.TryGetValue(h, out t)) tip.Show(t, this, e.X, Height + (int)(6 * k), 2500); else tip.Hide(this);
            }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Draw(); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var s = spots.FindIndex(x => x.Key.Contains(e.Location));
            if (e.Button == MouseButtons.Right) { Action r; if (s >= 0 && rights.TryGetValue(s, out r)) r(); else BarMenu(); return; }
            if (s >= 0) spots[s].Value();
        }
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void Dispose(bool disposing) { if (disposing) { tick.Dispose(); tip.Dispose(); } base.Dispose(disposing); }
    }

    /// <summary>The small white symbols of the menu bar, drawn as shapes so they stay sharp at any size.</summary>
    internal static class Glyph
    {
        public static void Logo(Graphics g, RectangleF r, Color c)
        {
            float gap = r.Width * 0.14f, cell = (r.Width - gap) / 2;
            for (int i = 0; i < 4; i++) Gfx.FillRound(g, Color.FromArgb(i == 3 ? 150 : 255, c), new RectangleF(r.X + (i % 2) * (cell + gap), r.Y + (i / 2) * (cell + gap), cell, cell), cell * 0.3f);
        }
        public static void Wifi(Graphics g, RectangleF r, Color c, bool on)
        {
            float cx = r.X + r.Width / 2, by = r.Bottom - r.Height * 0.08f, w = Math.Max(1.4f, r.Height * 0.12f);
            for (int i = 0; i < 3; i++)
            {
                float rad = r.Height * (0.3f + i * 0.32f);
                using (var p = new Pen(Color.FromArgb(on ? 255 : 90, c), w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(p, cx - rad, by - rad, rad * 2, rad * 2, 225, 90);
            }
            using (var b = new SolidBrush(Color.FromArgb(on ? 255 : 90, c))) g.FillEllipse(b, cx - w, by - w * 1.6f, w * 2, w * 2);
        }
        public static void Battery(Graphics g, RectangleF r, Color c, int pct, bool charging) { Battery(g, r, c, pct, charging, false); }
        public static void Battery(Graphics g, RectangleF r, Color c, int pct, bool charging, bool inside)
        {
            if (inside)
            {
                // the number inside a bigger battery, filled in proportion behind it
                var bd = new RectangleF(r.X, r.Y + r.Height * 0.08f, r.Width * 0.9f, r.Height * 0.84f);
                using (var p = Gfx.Round(bd, bd.Height * 0.28f)) using (var pen = new Pen(Color.FromArgb(150, c), Math.Max(1f, r.Height * 0.07f))) g.DrawPath(pen, p);
                Gfx.FillRound(g, Color.FromArgb(150, c), new RectangleF(bd.Right + r.Width * 0.02f, bd.Y + bd.Height * 0.32f, r.Width * 0.05f, bd.Height * 0.36f), r.Width * 0.02f);
                float pad = r.Height * 0.1f;
                Color fl = charging ? Color.FromArgb(255, 52, 199, 89) : pct <= 15 ? Color.FromArgb(255, 255, 69, 58) : Color.FromArgb(110, c);
                Gfx.FillRound(g, fl, new RectangleF(bd.X + pad, bd.Y + pad, Math.Max(1f, (bd.Width - 2 * pad) * Math.Max(0, Math.Min(100, pct)) / 100f), bd.Height - 2 * pad), bd.Height * 0.18f);
                using (var b = new SolidBrush(c)) g.DrawString(pct.ToString(CultureInfo.InvariantCulture), Gfx.F("Segoe UI", bd.Height * 0.5f, FontStyle.Bold), b, bd, Gfx.Center);
                return;
            }
            var body = new RectangleF(r.X, r.Y + r.Height * 0.2f, r.Width * 0.86f, r.Height * 0.6f);
            using (var p = Gfx.Round(body, body.Height * 0.3f)) using (var pen = new Pen(Color.FromArgb(150, c), Math.Max(1f, r.Height * 0.07f))) g.DrawPath(pen, p);
            Gfx.FillRound(g, Color.FromArgb(150, c), new RectangleF(body.Right + r.Width * 0.03f, body.Y + body.Height * 0.32f, r.Width * 0.07f, body.Height * 0.36f), r.Width * 0.03f);
            float inset = r.Height * 0.12f;
            Color fill = pct <= 15 && !charging ? Color.FromArgb(255, 255, 69, 58) : c;
            Gfx.FillRound(g, fill, new RectangleF(body.X + inset, body.Y + inset, Math.Max(1f, (body.Width - 2 * inset) * Math.Max(0, Math.Min(100, pct)) / 100f), body.Height - 2 * inset), body.Height * 0.18f);
            if (charging)
                using (var b = new SolidBrush(Color.FromArgb(255, 52, 199, 89)))
                {
                    float cx = body.X + body.Width / 2, cy = body.Y + body.Height / 2, h = body.Height * 0.8f;
                    g.FillPolygon(b, new[] { new PointF(cx + h * 0.1f, cy - h / 2), new PointF(cx - h * 0.3f, cy + h * 0.08f), new PointF(cx, cy + h * 0.08f), new PointF(cx - h * 0.1f, cy + h / 2), new PointF(cx + h * 0.3f, cy - h * 0.08f), new PointF(cx, cy - h * 0.08f) });
                }
        }
        public static void Speaker(Graphics g, RectangleF r, Color c, float vol)
        {
            float h = r.Height, x = r.X, cy = r.Y + h / 2;
            using (var b = new SolidBrush(c))
                g.FillPolygon(b, new[] { new PointF(x, cy - h * 0.16f), new PointF(x + h * 0.22f, cy - h * 0.16f), new PointF(x + h * 0.48f, cy - h * 0.4f), new PointF(x + h * 0.48f, cy + h * 0.4f), new PointF(x + h * 0.22f, cy + h * 0.16f), new PointF(x, cy + h * 0.16f) });
            int waves = vol <= 0.01f ? 0 : vol < 0.34f ? 1 : vol < 0.67f ? 2 : 3;
            for (int i = 0; i < 3; i++)
            {
                float rad = h * (0.2f + i * 0.17f);
                using (var p = new Pen(Color.FromArgb(i < waves ? 255 : 70, c), Math.Max(1.2f, h * 0.09f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(p, x + h * 0.42f - rad, cy - rad, rad * 2, rad * 2, -45, 90);
            }
        }
        public static void Search(Graphics g, RectangleF r, Color c)
        {
            float s = r.Height;
            using (var p = new Pen(c, Math.Max(1.4f, s * 0.11f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            { g.DrawEllipse(p, r.X + s * 0.12f, r.Y + s * 0.08f, s * 0.6f, s * 0.6f); g.DrawLine(p, r.X + s * 0.62f, r.Y + s * 0.6f, r.X + s * 0.88f, r.Y + s * 0.88f); }
        }
        /// <summary>Task Manager: a little window with a heartbeat line, a bar inside fills with the CPU use.</summary>
        public static void Activity(Graphics g, RectangleF r, Color c, float cpu)
        {
            var box = new RectangleF(r.X + r.Width * 0.04f, r.Y + r.Height * 0.08f, r.Width * 0.92f, r.Height * 0.84f);
            float w = Math.Max(1.2f, r.Height * 0.09f);
            using (var p = Gfx.Round(box, box.Height * 0.22f)) using (var pen = new Pen(c, w)) g.DrawPath(pen, p);
            float y = box.Y + box.Height * 0.55f, x = box.X + box.Width * 0.12f, bw = box.Width * 0.76f;
            using (var pen = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(x, y), new PointF(x + bw * 0.28f, y), new PointF(x + bw * 0.4f, box.Y + box.Height * 0.25f), new PointF(x + bw * 0.55f, box.Bottom - box.Height * 0.22f), new PointF(x + bw * 0.68f, y), new PointF(x + bw, y) });
        }
        public static void Toggles(Graphics g, RectangleF r, Color c)
        {
            float h = r.Height * 0.34f, w = r.Width * 0.9f, x = r.X + r.Width * 0.05f;
            for (int i = 0; i < 2; i++)
            {
                var pill = new RectangleF(x, r.Y + r.Height * (0.1f + i * 0.48f), w, h);
                using (var p = Gfx.Round(pill, h / 2)) using (var pen = new Pen(c, Math.Max(1f, r.Height * 0.07f))) g.DrawPath(pen, p);
                float d = h * 0.7f, dx = i == 0 ? pill.Right - h * 0.15f - d : pill.X + h * 0.15f;
                using (var b = new SolidBrush(c)) g.FillEllipse(b, dx, pill.Y + h * 0.15f, d, d);
            }
        }
        /// <summary>A notch: hangs from the top edge, rounded at the bottom, with soft flared top corners.</summary>
        public static GraphicsPath Notch(RectangleF r, float bottomR, float flare)
        {
            var p = new GraphicsPath();
            p.AddLine(r.X - flare, r.Y, r.Right + flare, r.Y);
            p.AddArc(r.Right, r.Y, flare * 2, flare * 2, 270, -90);
            p.AddLine(r.Right, r.Y + flare, r.Right, r.Bottom - bottomR);
            p.AddArc(r.Right - bottomR * 2, r.Bottom - bottomR * 2, bottomR * 2, bottomR * 2, 0, 90);
            p.AddLine(r.Right - bottomR, r.Bottom, r.X + bottomR, r.Bottom);
            p.AddArc(r.X, r.Bottom - bottomR * 2, bottomR * 2, bottomR * 2, 90, 90);
            p.AddLine(r.X, r.Bottom - bottomR, r.X, r.Y + flare);
            p.AddArc(r.X - flare * 2, r.Y, flare * 2, flare * 2, 0, -90);
            p.CloseFigure();
            return p;
        }
    }
}
