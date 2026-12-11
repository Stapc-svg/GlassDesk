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
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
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
            FormClosed += delegate { t.Dispose(); };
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
        }
        void Paint(Graphics g, float a)
        {
            float k = app.DpiScale;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var r = new RectangleF(2, 2, Width - 4, Height - 4);
            Gfx.FillRound(g, Color.FromArgb(225, 26, 26, 32), r, r.Height / 2);
            using (var p = Gfx.Round(r, r.Height / 2)) using (var pen = new Pen(Color.FromArgb(80, 255, 255, 255), Math.Max(1f, k))) g.DrawPath(pen, p);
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
