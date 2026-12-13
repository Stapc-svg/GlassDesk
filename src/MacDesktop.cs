using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GlassDesk
{
    /// <summary>A small see-through window that clicks go through, drawn with a layered canvas.</summary>
    internal class Overlay : Form
    {
        protected readonly LayeredCanvas canvas = new LayeredCanvas();
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        readonly bool hideFromCaptures;
        public Overlay(bool hideFromCaptures)
        {
            this.hideFromCaptures = hideFromCaptures;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            // always on top through WS_EX_TOPMOST (below), not TopMost = true, which also makes it the active window
            FormClosed += delegate { canvas.Dispose(); };
        }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 /*LAYERED*/ | 0x20 /*TRANSPARENT*/ | 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/ | 0x8 /*TOPMOST*/; return cp; }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // screen corners are part of the screen, not of what you capture (Windows 10 2004 and newer)
            if (hideFromCaptures) try { SetWindowDisplayAffinity(Handle, 0x11 /*WDA_EXCLUDEFROMCAPTURE*/); } catch { }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }      // MA_NOACTIVATE
            if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; }     // HTTRANSPARENT: clicks go to what's below
            base.WndProc(ref m);
        }
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        public void Push(byte alpha) { canvas.Push(Handle, Left, Top, alpha); }
        public Bitmap Surface(int w, int h) { return canvas.Ensure(w, h); }
        /// <summary>Back on top of other always-on-top windows, without taking the focus.</summary>
        public void KeepOnTop() { try { if (IsHandleCreated && Visible) Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); } catch { } }
    }

    /// <summary>(3.2) Rounded screen corners, like a Mac's display: four small black corners on every screen.</summary>
    internal static class ScreenCorners
    {
        static readonly List<Overlay> wins = new List<Overlay>();
        static string made = "";

        public static void Apply(App app)
        {
            int rad = app.Preview ? 0 : app.Settings.ScreenCorners;
            string want = rad <= 0 ? "" : rad + "|" + string.Join(";", Array.ConvertAll(Screen.AllScreens, s => s.Bounds.ToString()));
            if (want == made) { KeepOnTop(); return; }
            Close();
            made = want;
            if (rad <= 0) return;
            int r = (int)Math.Round(rad * app.DpiScale);
            foreach (var s in Screen.AllScreens)
                for (int c = 0; c < 4; c++)
                {
                    var w = new Overlay(true);
                    var b = s.Bounds;
                    w.Bounds = new Rectangle(c % 2 == 0 ? b.Left : b.Right - r, c < 2 ? b.Top : b.Bottom - r, r, r);
                    w.Show();
                    Draw(w, r, c);
                    wins.Add(w);
                }
        }
        // black outside a quarter circle, see-through inside
        static void Draw(Overlay w, int r, int corner)
        {
            var bmp = w.Surface(r, r);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var p = new GraphicsPath())
                {
                    p.AddRectangle(new Rectangle(0, 0, r, r));
                    float cx = corner % 2 == 0 ? r : 0, cy = corner < 2 ? r : 0;
                    p.AddEllipse(cx - r, cy - r, r * 2, r * 2);
                    p.FillMode = FillMode.Alternate;
                    using (var b = new SolidBrush(Color.Black)) g.FillPath(b, p);
                }
            }
            w.Push(255);
        }
        public static void KeepOnTop() { foreach (var w in wins) w.KeepOnTop(); }
        public static void Close() { foreach (var w in wins) try { w.Close(); } catch { } wins.Clear(); made = ""; }
    }

    /// <summary>(3.2) A light wallpaper and a dark one: Windows' wallpaper follows light and dark mode by itself.</summary>
    internal static class DynamicWallpaper
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(int action, int param, string value, int winIni);
        static string applied = "";
        public static void Check(App app)
        {
            var S = app.Settings;
            if (app.Preview || !Native.IsWindows || S.WallpaperLight.Length == 0 || S.WallpaperDark.Length == 0) { applied = ""; return; }
            string want = Native.AppsUseLightTheme() ? S.WallpaperLight : S.WallpaperDark;
            if (want == applied || !System.IO.File.Exists(want)) return;
            applied = want;
            try { SystemParametersInfo(20 /*SPI_SETDESKWALLPAPER*/, 0, want, 1 | 2); } catch (Exception ex) { Program.Log(ex); }
        }
        public static void Reset() { applied = ""; }
    }

    /// <summary>(3.2) "Game Mode on": a small glass banner at the top for a few seconds when a game comes to the front.</summary>
    internal sealed class GameBanner : Overlay
    {
        static GameBanner shown; static bool wasGame;
        readonly Timer t = new Timer { Interval = 30 };
        readonly int start = Environment.TickCount;
        readonly App app;
        readonly GlassBehind behind = new GlassBehind();   // real glass under the pill

        /// <summary>Called every couple of seconds.</summary>
        public static void Check(App app)
        {
            bool game = app.Settings.GameBanner && !app.Preview && DockNative.GameInFront();
            if (game && !wasGame && (shown == null || shown.IsDisposed)) { shown = new GameBanner(app); shown.Show(); }
            wasGame = game;
        }
        public GameBanner(App app) : base(false)
        {
            this.app = app;
            float k = app.DpiScale;
            var scr = Screen.FromPoint(Cursor.Position).Bounds;
            int w = (int)(330 * k), h = (int)(58 * k);
            Bounds = new Rectangle(scr.X + (scr.Width - w) / 2, scr.Y + (int)(26 * k), w, h);
            t.Tick += delegate { Frame(); };
            t.Start();
            FormClosed += delegate { t.Dispose(); behind.Dispose(); };
        }
        /// <summary>For screenshots.</summary>
        public static Bitmap Sample(App app) { var b = new GameBanner(app); var bmp = new Bitmap(b.Width, b.Height); using (var g = Graphics.FromImage(bmp)) b.Paint(g, 1f); b.Dispose(); return bmp; }
        void Frame()
        {
            int el = Environment.TickCount - start;
            float a = el < 250 ? el / 250f : el > 3200 ? Math.Max(0, 1 - (el - 3200) / 400f) : 1f;
            if (el > 3650) { t.Stop(); Close(); return; }
            var bmp = canvas.Ensure(Width, Height);
            using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.Transparent); Paint(g, a); }
            Push((byte)Math.Round(255 * a));
            var pr = new RectangleF(2, 2, Width - 4, Height - 4);
            behind.Sync(this, GlassBehind.Available(app) && a > 0.97f, Bounds, pr, pr.Height / 2);
        }
        void Paint(Graphics g, float a)
        {
            float k = app.DpiScale;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var r = new RectangleF(2, 2, Width - 4, Height - 4);
            if (GlassBehind.ClearLook(app) || GlassBehind.Liquid(app)) behind.Paint(g, this, r, r.Height / 2, true, k, 45);   // real glass under it
            else
            {
                Gfx.FillRound(g, Color.FromArgb(225, 26, 26, 32), r, r.Height / 2);
                using (var p = Gfx.Round(r, r.Height / 2)) using (var pen = new Pen(Color.FromArgb(80, 255, 255, 255), Math.Max(1f, k))) g.DrawPath(pen, p);
            }
            // a little game controller
            float cx = r.X + 32 * k, cy = r.Y + r.Height / 2;
            var body = new RectangleF(cx - 15 * k, cy - 8 * k, 30 * k, 16 * k);
            Gfx.FillRound(g, Color.FromArgb(255, 52, 199, 89), body, 8 * k);
            using (var b = new SolidBrush(Color.FromArgb(255, 26, 26, 32)))
            {
                g.FillRectangle(b, cx - 10 * k, cy - 1 * k, 7 * k, 2 * k); g.FillRectangle(b, cx - 7.5f * k, cy - 3.5f * k, 2 * k, 7 * k);
                g.FillEllipse(b, cx + 5 * k, cy - 4 * k, 3.5f * k, 3.5f * k); g.FillEllipse(b, cx + 8.5f * k, cy - 0.5f * k, 3.5f * k, 3.5f * k);
            }
            using (var b = new SolidBrush(Color.White)) g.DrawString(Lang.L("Game Mode on"), Gfx.F("Segoe UI Semibold", 13 * k, FontStyle.Bold), b, new PointF(r.X + 60 * k, r.Y + 8 * k));
            using (var b = new SolidBrush(Color.FromArgb(180, 255, 255, 255))) g.DrawString(Lang.L("GlassDesk is resting while you play"), Gfx.F("Segoe UI", 10.5f * k, FontStyle.Regular), b, new PointF(r.X + 60 * k, r.Y + 29 * k));
        }
    }

    /// <summary>(3.2) Win + ` : the next window of the app in front, like Cmd + ` on a Mac.</summary>
    internal static class WindowCycle
    {
        public static void Next()
        {
            try
            {
                IntPtr fg = DockNative.GetForegroundWindow();
                string exe = DockNative.ExeOf(fg);
                if (string.IsNullOrEmpty(exe)) return;
                var same = DockNative.AppWindows().FindAll(h => !DockNative.IsIconic(h) && string.Equals(DockNative.ExeOf(h), exe, StringComparison.OrdinalIgnoreCase));
                if (same.Count < 2) return;
                // windows come front to back: bringing the one at the back forward walks through all of them
                DockNative.Activate(same[same.Count - 1]);
            }
            catch (Exception ex) { Program.Log(ex); }
        }
    }
}

namespace GlassDesk
{
    /// <summary>
    /// (3.2) Real glass for any GlassDesk surface: Windows' own blur (or DirectX glass, when on) in a window shaped
    /// like the surface, kept just under it. GlassDesk never sees what's behind. Use Sync() after each draw.
    /// </summary>
    internal sealed class GlassBehind : IDisposable
    {
        BlurUnder blur; string key = "";
        /// <summary>Can it run here? (Windows only; screenshots of the look use GLASSDESK_PREVIEW_CLEARGLASS=1.)</summary>
        public static bool Available(App app) { return !app.Preview && Native.IsWindows && app.Settings.RealGlass && app.Settings.GlassLook != "solid"; }
        /// <summary>The shared glass look and transparency (set from the settings by App.ApplySettings).</summary>
        public static string Look = ""; public static int Amount = 50;
        /// <summary>Draw the see-through look? True on Windows, and in screenshots when asked for.</summary>
        public static bool ClearLook(App app) { return Available(app) || (app.Preview && Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_CLEARGLASS") == "1" && app.Settings.GlassLook != "solid"); }
        public bool On { get { return blur != null && blur.On; } }

        // ---- (3.3) liquid glass everywhere: no blur. You see through the glass and its rim bends what's behind it,
        // from a copy of the screen around it (ScreenBehind), like the dock. Set by App.ApplySettings. ----
        public static bool LiquidOn;                     // the glass look is Liquid glass (or the default) and Real glass is on
        public static bool CopyScreen = true, UseDx, LowPower;
        public static float Scale = 1f;
        public static bool Liquid(App app) { return LiquidOn && (Available(app) || (app.Preview && Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_CLEARGLASS") == "1")); }
        ScreenBehind copy;
        readonly Dictionary<string, LiquidRim> rims = new Dictionary<string, LiquidRim>();
        bool liquidLive;
        /// <summary>Liquid glass: keep a copy of the screen around these parts of the window.</summary>
        public void SyncLiquid(Form owner, bool want, Rectangle bounds, IList<RectangleF> parts, float reach)
        {
            liquidLive = want && LiquidOn && owner != null && !owner.IsDisposed && parts.Count > 0;
            if (!liquidLive) { if (copy != null) copy.Want(false, Rectangle.Empty, false, false, false); return; }
            try
            {
                RectangleF u = parts[0];
                for (int i = 1; i < parts.Count; i++) u = RectangleF.Union(u, parts[i]);
                u.Offset(bounds.X, bounds.Y);
                var scr = Screen.FromRectangle(bounds).Bounds;
                var area = Rectangle.Intersect(Rectangle.Round(RectangleF.Inflate(u, reach, reach)), scr);
                if (copy == null) copy = new ScreenBehind();
                copy.Vertical = false;
                copy.Seed(area, scr);
                copy.Want(true, area, UseDx, CopyScreen, LowPower);
            }
            catch (Exception ex) { Program.Log(ex); }
        }
        /// <summary>Takes in the newest copy (minus this window). True when the glass should be drawn again.</summary>
        public bool Pump(LayeredCanvas me) { return liquidLive && copy != null && copy.Pump(me); }

        /// <summary>Glass for one part of the window: liquid (see-through, a bent rim) or the look over Windows' blur.
        /// r is in window coordinates; owner is the window.</summary>
        public void Paint(Graphics g, Form owner, RectangleF r, float rad, bool dark, float k, int extra)
        {
            if (!LiquidOn || copy == null || copy.Clean.Length < 4 || owner == null) { Paint(g, r, rad, dark, k, extra); return; }
            // the tint: lighter than over the blur (the Transparency slider moves it), so text still reads
            int e = extra + (int)((50 - Amount) * 1.4f);
            e = Math.Max(-70, Math.Min(140, e));
            int a = Math.Max(10, Math.Min(235, (dark ? 88 : 92) + e));
            var tint = dark ? Color.FromArgb(30, 30, 36) : Color.FromArgb(255, 255, 255);
            bool straight = rad <= 0.5f;
            using (var p = straight ? null : Gfx.Round(r, rad))
            using (var b = new SolidBrush(Color.FromArgb(a, tint)))
            { if (straight) g.FillRectangle(b, r); else g.FillPath(b, p); }
            try
            {
                // a straight bar (the top bar): only its bottom edge is a rim, the rest goes past the screen's edges
                float band = straight ? Math.Max(6f, r.Height * 0.36f) : Math.Max(4f, Math.Min(16 * k, rad * 0.9f));
                var shape = straight ? new RectangleF(r.X - band * 3, r.Y - band * 3, r.Width + band * 6, r.Height + band * 3) : r;
                float rr = straight ? band * 1.2f : rad;
                string key = Rectangle.Round(shape).ToString();
                LiquidRim rim;
                if (!rims.TryGetValue(key, out rim)) { if (rims.Count > 24) { foreach (var v in rims.Values) v.Dispose(); rims.Clear(); } rim = new LiquidRim(); rims[key] = rim; }
                var sr = new RectangleF(shape.X + owner.Left, shape.Y + owner.Top, shape.Width, shape.Height);
                rim.Make(sr, rr, band, 1.45f, copy.Clean, copy.Area, copy.Version, tint, a / 255f, 1f, true, !UseDx);
                if (rim.Image != null)
                {
                    var st = g.Save();
                    if (straight) g.SetClip(r, System.Drawing.Drawing2D.CombineMode.Intersect);
                    g.DrawImageUnscaled(rim.Image, rim.Origin.X - owner.Left, rim.Origin.Y - owner.Top);
                    g.Restore(st);
                }
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        public void Sync(Form owner, bool want, Rectangle bounds, IList<RectangleF> parts, IList<float> radii)
        {
            // liquid glass has no blur under it
            if (LiquidOn) { Off(); SyncLiquid(owner, want, bounds, parts, 48 * Scale); return; }
            SyncLiquid(owner, false, bounds, parts, 0);
            if (!want || owner == null || owner.IsDisposed || !owner.IsHandleCreated) { Off(); return; }
            try
            {
                var sb = new System.Text.StringBuilder(bounds.ToString());
                for (int i = 0; i < parts.Count; i++) sb.Append('|').Append(Rectangle.Round(parts[i])).Append(':').Append((int)radii[i]);
                string k = sb.ToString();
                if (blur != null && (blur.Stale || blur.IsDisposed)) { try { blur.Dispose(); } catch { } blur = null; key = ""; }   // setting changed, or it was closed
                if (blur == null) blur = new BlurUnder();
                if (blur.On && k == key) return;
                key = k;
                blur.Put(bounds, parts, radii, owner.Handle);
            }
            catch (Exception ex) { Program.Log(ex); }
        }
        public void Sync(Form owner, bool want, Rectangle bounds, RectangleF part, float radius)
        {
            Sync(owner, want, bounds, new[] { part }, new[] { radius });
        }
        public void Off() { if (blur != null && !blur.IsDisposed && blur.On) { blur.Off(); key = ""; } }
        public void Dispose()
        {
            if (blur != null) { try { blur.Close(); blur.Dispose(); } catch { } blur = null; }
            if (copy != null) { copy.Dispose(); copy = null; }
            foreach (var v in rims.Values) v.Dispose(); rims.Clear();
        }

        /// <summary>The look on top of the blur: a light see-through tint, light along the top and a bright rim.</summary>
        public static void Paint(Graphics g, RectangleF r, float rad, bool dark, float k, int extra)
        {
            // the one glass look: liquid is clearer, frosted and Leopard milkier, dark glass always dark;
            // the Transparency slider (50 = normal) moves all of them
            if (Look == "dark") { dark = true; extra += 25; }
            else if (Look == "liquid") extra -= 35;
            else if (Look == "frosted" || Look == "leopard") extra += 45;
            extra += (int)((50 - Amount) * 1.4f);
            extra = Math.Max(-90, Math.Min(140, extra));
            using (var p = Gfx.Round(r, rad))
            {
                using (var b = new SolidBrush(dark ? Color.FromArgb(Math.Min(255, 105 + extra), 30, 30, 36) : Color.FromArgb(Math.Min(255, 95 + extra), 255, 255, 255))) g.FillPath(b, p);
                var st = g.Save(); g.SetClip(p, CombineMode.Intersect);
                using (var lg = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Y + r.Height * 0.55f + 1), Color.FromArgb(dark ? 40 : 70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                    g.FillRectangle(lg, r.X, r.Y, r.Width, r.Height * 0.55f);
                g.Restore(st);
            }
            if (rad <= 0.5f) return;   // straight bars (the top bar) have no rim
            using (var p = Gfx.Round(RectangleF.Inflate(r, -0.5f, -0.5f), Math.Max(1f, rad - 0.5f)))
            using (var lg = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Bottom + 1), Color.FromArgb(dark ? 130 : 210, 255, 255, 255), Color.FromArgb(dark ? 35 : 80, 255, 255, 255)))
            using (var pen = new Pen(lg, Math.Max(1f, k))) g.DrawPath(pen, p);
        }
    }
}

namespace GlassDesk
{
    /// <summary>
    /// (3.2) The Windows key opens Launchpad instead of the Start menu. GlassDesk can't catch the key itself without
    /// a keyboard hook (which antivirus apps flag), so it watches for the Start menu coming to the front (the same
    /// window-event notice screen readers use) and puts Launchpad in front of it, which closes the Start menu.
    /// Opening Start on purpose (the dock's menu) is let through.
    /// </summary>
    internal static class StartKey
    {
        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        static WinEventProc keep; static IntPtr hook; static App app;
        static int letThroughUntil;
        static readonly Dictionary<uint, bool> isStart = new Dictionary<uint, bool>();

        public static void Start(App a)
        {
            app = a;
            if (hook != IntPtr.Zero || a.Preview || !Native.IsWindows) return;
            keep = OnEvent;
            hook = SetWinEventHook(3 /*EVENT_SYSTEM_FOREGROUND*/, 3, IntPtr.Zero, keep, 0, 0, 0 /*WINEVENT_OUTOFCONTEXT*/);
        }
        public static void Stop() { if (hook != IntPtr.Zero) { UnhookWinEvent(hook); hook = IntPtr.Zero; } }
        /// <summary>Opening the real Start menu on purpose: don't swap it for Launchpad.</summary>
        public static void LetThrough() { letThroughUntil = Environment.TickCount + 1500; }

        static bool IsStartMenu(IntPtr hwnd)
        {
            uint pid; GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0) return false;
            bool r;
            if (isStart.TryGetValue(pid, out r)) return r;
            try { using (var p = System.Diagnostics.Process.GetProcessById((int)pid)) r = string.Equals(p.ProcessName, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase); }
            catch { r = false; }
            if (isStart.Count > 200) isStart.Clear();
            isStart[pid] = r;
            return r;
        }
        static void OnEvent(IntPtr h, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            try
            {
                if (app == null || !app.Settings.WinKeyLaunchpad || Environment.TickCount < letThroughUntil) return;
                if (!IsStartMenu(hwnd)) return;
                app.LaunchpadInsteadOfStart(hwnd);
            }
            catch (Exception ex) { Program.Log(ex); }
        }
    }
}

namespace GlassDesk
{
    /// <summary>(3.2) One glass look for everything: the dock, the top bar, the panels and the desktop widgets.</summary>
    internal static class GlassLooks
    {
        public static readonly string[][] All =
        {
            new[] { "liquid", "Liquid glass" }, new[] { "frosted", "Frosted" }, new[] { "dark", "Dark glass" },
            new[] { "leopard", "Leopard" }, new[] { "solid", "Solid" },
        };
        /// <summary>Sets every surface's look at once.</summary>
        public static void Apply(Settings S, string id, bool darkMode)
        {
            S.GlassLook = id;
            switch (id)
            {
                case "liquid":
                    S.DockTheme = "tahoe"; S.DockLook = "clear"; S.MenuBarLook = "clear"; S.GlassStyle = "clear"; S.LiquidKind = "clear";
                    S.Opacity = 30; S.DockOpacity = 25; S.DockColor = ""; S.RealGlass = true; S.DockRealBlur = true; S.GlassAmount = 70; break;
                case "frosted":
                    S.DockTheme = "sequoia"; S.DockLook = "glass"; S.MenuBarLook = "auto"; S.GlassStyle = "frosted";
                    S.Opacity = 60; S.DockOpacity = 55; S.DockColor = ""; S.RealGlass = true; S.DockRealBlur = true; S.GlassAmount = 40; break;
                case "dark":
                    S.DockTheme = "tahoe"; S.DockLook = "glass"; S.MenuBarLook = "dark"; S.GlassStyle = "blur";
                    S.Opacity = 70; S.DockOpacity = 65; S.DockColor = "#1C1C22"; S.RealGlass = true; S.DockRealBlur = true; S.GlassAmount = 45; break;
                case "leopard":
                    S.DockTheme = "leopard"; S.DockLook = "glass"; S.MenuBarLook = "auto"; S.GlassStyle = "frosted";
                    S.Opacity = 60; S.DockOpacity = 55; S.DockColor = ""; S.RealGlass = true; S.DockRealBlur = true; S.GlassAmount = 45; break;
                default: // solid: nothing see-through
                    S.GlassLook = "solid";
                    S.DockTheme = "tahoe"; S.DockLook = darkMode ? "dark" : "light"; S.MenuBarLook = darkMode ? "black" : "light"; S.GlassStyle = "frosted";
                    S.Opacity = 92; S.DockOpacity = 95; S.DockColor = ""; S.RealGlass = false; S.DockRealBlur = false; S.GlassAmount = 0; break;
            }
        }
    }
}
