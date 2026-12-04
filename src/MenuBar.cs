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
        bool appBar;
        const int AppBarMsg = 0x0400 + 78;
        readonly List<KeyValuePair<RectangleF, Action>> spots = new List<KeyValuePair<RectangleF, Action>>();
        int hot = -1;
        float k;
        int H { get { return (int)(28 * k); } }

        public MenuBar(App app)
        {
            this.app = app;
            k = app.DpiScale;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            Text = "GlassDesk Menu bar";
            tick = new Timer { Interval = 1000 };
            tick.Tick += delegate { Draw(); };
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
            canvas.Dispose(); liquid.Dispose();
            Hide();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }
            if (m.Msg == AppBarMsg && m.WParam.ToInt32() == 1) BeginInvoke(new Action(Place));
            if (m.Msg == AppBarMsg && m.WParam.ToInt32() == 2) { bool fs = m.LParam != IntPtr.Zero; if (fs) { if (glass != null) glass.Hide(); Hide(); } else { Show(); Draw(); } }
            base.WndProc(ref m);
        }

        // ---------------------------------------------------------------- drawing
        void Draw()
        {
            if (!IsHandleCreated || Width <= 0 || (!Visible && !app.Preview)) return;
            if (S.DockRealBlur && Environment.TickCount - liquidAt > (S.LowPower ? 3000 : 500)) UpdateLiquid();
            var bmp = canvas.Ensure(Width, Height);
            using (var g = Graphics.FromImage(bmp)) { Gfx.Setup(g); g.Clear(Color.Transparent); Paint(g); }
            canvas.Push(Handle, Left, Top, 255);
        }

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

        bool Dark { get { return S.DockLook == "light" ? false : S.DockLook == "auto" ? app.Theme.Dark : true; } }

        void Paint(Graphics g)
        {
            spots.Clear();
            bool dark = Dark;
            Color ink = dark ? Color.White : Color.FromArgb(28, 28, 32), sub = dark ? Color.FromArgb(185, 255, 255, 255) : Color.FromArgb(150, 28, 28, 32);
            var all = new RectangleF(0, 0, Width, Height);
            // the glass: Windows blurs what's behind it; a light tint on top, like macOS
            bool real = S.DockRealBlur && liquid.Image != null;
            if (real) liquid.Draw(g, all, 0);
            else
                try { var blur = Backdrop.For(app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.PrimaryScreen.Bounds, 3); if (blur != null) g.DrawImage(blur, Rectangle.Round(all), new Rectangle(Left, Top, Width, Height), GraphicsUnit.Pixel); } catch { }
            using (var b = new SolidBrush(dark ? Color.FromArgb(real ? 70 : 120, 20, 20, 24) : Color.FromArgb(real ? 90 : 150, 246, 246, 248))) g.FillRectangle(b, all);

            var f = Gfx.F("Segoe UI", 13f * k, FontStyle.Regular);
            var fb = Gfx.F("Segoe UI Semibold", 13f * k, FontStyle.Bold);
            float pad = 14 * k, cy = Height / 2f;

            // left: the GlassDesk mark, the app in front in bold, its window title like menu items
            var logo = new RectangleF(pad, cy - 7.5f * k, 15 * k, 15 * k);
            Glyph.Logo(g, logo, ink);
            Spot(new RectangleF(0, 0, logo.Right + 9 * k, Height), delegate { app.ShowTrayMenuAt(Cursor.Position); });
            string front, title; FrontApp(out front, out title);
            float x = logo.Right + 16 * k;
            using (var b = new SolidBrush(ink)) g.DrawString(front, fb, b, new PointF(x, cy - g.MeasureString(front, fb).Height / 2));
            x += g.MeasureString(front, fb).Width + 14 * k;
            float maxTitle = Width / 2f - IslandWidth / 2f - x - 30 * k;
            if (title.Length > 0 && maxTitle > 60 * k)
                using (var b = new SolidBrush(sub)) g.DrawString(title, f, b, new RectangleF(x, 0, maxTitle, Height), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });

            // right: clock, then small white icons like on a Mac
            float rx = Width - pad;
            string clock = app.Now.ToString("ddd d MMM", CultureInfo.CurrentCulture) + "  " + app.Now.ToString(S.Clock24 ? "HH:mm" : "h:mm tt", CultureInfo.CurrentCulture);
            rx = Right(g, clock, f, ink, rx, delegate { Open("ms-actioncenter:"); });
            rx = Icon(g, rx - 10 * k, ink, (gg, r) => Glyph.Toggles(gg, r, ink), delegate { Open("ms-actioncenter:controlcenter/&showFooter=true"); });
            rx = Icon(g, rx - 8 * k, ink, (gg, r) => Glyph.Search(gg, r, ink), delegate { app.ShowSpotlight(); });
            bool muted; float vol = app.Preview ? 0.6f : Sound.Get(out muted);
            if (vol >= 0) rx = Icon(g, rx - 8 * k, ink, (gg, r) => Glyph.Speaker(gg, r, ink, vol), delegate { Open("ms-settings:sound"); });
            rx = Icon(g, rx - 8 * k, ink, (gg, r) => Glyph.Wifi(gg, r, ink, app.Preview || System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()), delegate { Open("ms-availablenetworks:"); });
            int bat = app.Stats.Battery;
            if (bat >= 0)
            {
                rx = Right(g, bat + "%", f, ink, rx - 8 * k, delegate { Open("ms-settings:batterysaver"); });
                rx = Icon(g, rx - 4 * k, ink, (gg, r) => Glyph.Battery(gg, r, ink, bat, app.Stats.Charging), delegate { Open("ms-settings:batterysaver"); }, 26);
            }
            Island(g, cy, f);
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

        float Icon(Graphics g, float right, Color ink, Action<Graphics, RectangleF> draw, Action click, int w = 18)
        {
            float iw = w * k, ih = 16 * k;
            var r = new RectangleF(right - iw, Height / 2f - ih / 2, iw, ih);
            int i = spots.Count;
            if (hot == i) Gfx.FillRound(g, Color.FromArgb(Dark ? 50 : 30, Dark ? 255 : 0, Dark ? 255 : 0, Dark ? 255 : 0), RectangleF.Inflate(r, 5 * k, 3 * k), 6 * k);
            draw(g, r);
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

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = spots.FindIndex(s => s.Key.Contains(e.Location));
            if (h != hot) { hot = h; Draw(); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Draw(); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right) { app.ShowTrayMenuAt(Cursor.Position); return; }
            var s = spots.FindIndex(x => x.Key.Contains(e.Location));
            if (s >= 0) spots[s].Value();
        }
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void Dispose(bool disposing) { if (disposing) tick.Dispose(); base.Dispose(disposing); }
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
        public static void Battery(Graphics g, RectangleF r, Color c, int pct, bool charging)
        {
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
