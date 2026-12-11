// GlassDesk 3.1 - more of the Mac: Launchpad (all your apps on glass), Mission Control (every open window at once),
// hot corners, Control Center (Wi-Fi, Bluetooth, dark mode, brightness, sound, music) and the widget panel on the right.
// Ideas from macOS; everything here is drawn by GlassDesk itself.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace GlassDesk
{
    internal static class MacUI
    {
        /// <summary>What's on the screen there (for screenshots: the wallpaper).</summary>
        public static Bitmap Behind(App app, Rectangle r)
        {
            if (!app.Preview) return LiquidSurface.Capture(r);
            var b = new Bitmap(Math.Max(1, r.Width), Math.Max(1, r.Height));
            using (var g = Graphics.FromImage(b)) g.DrawImage(Backdrop.For(new Rectangle(0, 0, 1920, 1080), -1), new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
            return b;
        }

        /// <summary>A strong, soft blur: shrink a lot, then grow back smoothly (fast enough for a whole screen).</summary>
        public static Bitmap Frost(Bitmap src, int f)
        {
            int sw = Math.Max(2, src.Width / f), sh = Math.Max(2, src.Height / f);
            var mid = new Bitmap(Math.Max(2, src.Width / 4), Math.Max(2, src.Height / 4), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(mid)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(src, new Rectangle(0, 0, mid.Width, mid.Height)); }
            var small = new Bitmap(sw, sh, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(mid, new Rectangle(0, 0, sw, sh)); }
            mid.Dispose();
            var big = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(big)) using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(small, new Rectangle(0, 0, big.Width, big.Height), 0, 0, sw, sh, GraphicsUnit.Pixel, ia);
            }
            small.Dispose();
            return big;
        }

        public static Rectangle ScreenNow(App app) { return app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.FromPoint(Cursor.Position).Bounds; }
        public static int BarBottom(App app, Rectangle scr)
        {
            int h = app.Settings.MenuBarOn ? (int)(app.Settings.MenuBarHeight * app.DpiScale) : 0;
            return scr.Top + h;
        }

        public static void Start(string what)
        {
            try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true }); }
            catch (Exception ex) { Program.Log(ex); }
        }

        /// <summary>The app's icon the way the dock draws it (your icon style and pack), or Windows' icon.</summary>
        public static Bitmap Look(App app, string path, Bitmap fallback)
        {
            var d = app.Dock;
            if (d != null && !d.IsDisposed && !string.IsNullOrEmpty(path)) { var b = d.LookOf(path, false); if (b != null) return b; }
            return fallback;
        }
        /// <summary>Draws a dock look (72 units, the icon in 64 of them) or a plain icon into r.</summary>
        public static void DrawLook(Graphics g, Bitmap look, bool isDockLook, RectangleF r)
        {
            if (look == null) return;
            if (isDockLook) { float s = r.Width / 64f; g.DrawImage(look, new RectangleF(r.X - 4 * s, r.Y - 3 * s, 72 * s, 72 * s)); }
            else g.DrawImage(look, r);
        }

        // ---- keep the PC awake (Control Center) ----
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        public static bool Awake;
        public static void SetAwake(bool on)
        {
            Awake = on;
            if (!Native.IsWindows) return;
            try { SetThreadExecutionState(on ? 0x80000000u | 0x1u | 0x2u : 0x80000000u); } catch { }
        }

        /// <summary>Show the desktop (the same as clicking the far corner of the Windows taskbar).</summary>
        public static void ShowDesktop()
        {
            if (!Native.IsWindows) return;
            try
            {
                var t = Type.GetTypeFromProgID("Shell.Application");
                object o = Activator.CreateInstance(t);
                t.InvokeMember("ToggleDesktop", BindingFlags.InvokeMethod, null, o, null);
                Marshal.ReleaseComObject(o);
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        public static void Glyph(Graphics g, string what, RectangleF r, Color c, float k)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = Math.Min(r.Width, r.Height) * 0.3f;
            using (var pen = new Pen(c, Math.Max(1.6f, 2f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var b = new SolidBrush(c))
                switch (what)
                {
                    case "wifi":
                        for (int i = 1; i <= 3; i++) { float rr = s * 0.42f * i; g.DrawArc(pen, cx - rr, cy + s * 0.55f - rr, 2 * rr, 2 * rr, 225, 90); }
                        g.FillEllipse(b, cx - 1.6f * k, cy + s * 0.55f - 1.6f * k, 3.2f * k, 3.2f * k); break;
                    case "bt":
                        g.DrawLines(pen, new[] { new PointF(cx - s * 0.5f, cy - s * 0.45f), new PointF(cx + s * 0.5f, cy + s * 0.4f), new PointF(cx, cy + s * 0.9f), new PointF(cx, cy - s * 0.9f), new PointF(cx + s * 0.5f, cy - s * 0.4f), new PointF(cx - s * 0.5f, cy + s * 0.45f) }); break;
                    case "moon":
                        using (var p = new GraphicsPath())
                        {
                            p.AddEllipse(cx - s * 0.85f, cy - s * 0.85f, s * 1.7f, s * 1.7f);
                            using (var cut = new GraphicsPath()) { cut.AddEllipse(cx - s * 0.25f, cy - s * 1.15f, s * 1.6f, s * 1.6f); var reg = new Region(p); reg.Exclude(cut); g.FillRegion(b, reg); reg.Dispose(); }
                        }
                        break;
                    case "dark":
                        g.DrawEllipse(pen, cx - s * 0.85f, cy - s * 0.85f, s * 1.7f, s * 1.7f);
                        g.FillPie(b, cx - s * 0.85f, cy - s * 0.85f, s * 1.7f, s * 1.7f, 90, 180); break;
                    case "cup":
                        g.DrawLines(pen, new[] { new PointF(cx - s * 0.8f, cy - s * 0.35f), new PointF(cx - s * 0.65f, cy + s * 0.75f), new PointF(cx + s * 0.45f, cy + s * 0.75f), new PointF(cx + s * 0.6f, cy - s * 0.35f), new PointF(cx - s * 0.8f, cy - s * 0.35f) });
                        g.DrawArc(pen, cx + s * 0.35f, cy - s * 0.2f, s * 0.6f, s * 0.6f, -90, 180);
                        g.DrawLine(pen, cx - s * 0.3f, cy - s * 0.9f, cx - s * 0.3f, cy - s * 0.6f); g.DrawLine(pen, cx + s * 0.1f, cy - s * 0.9f, cx + s * 0.1f, cy - s * 0.6f); break;
                    case "shot":
                        float q = s * 0.4f;
                        g.DrawLines(pen, new[] { new PointF(cx - s, cy - s + q), new PointF(cx - s, cy - s), new PointF(cx - s + q, cy - s) });
                        g.DrawLines(pen, new[] { new PointF(cx + s - q, cy - s), new PointF(cx + s, cy - s), new PointF(cx + s, cy - s + q) });
                        g.DrawLines(pen, new[] { new PointF(cx - s, cy + s - q), new PointF(cx - s, cy + s), new PointF(cx - s + q, cy + s) });
                        g.DrawLines(pen, new[] { new PointF(cx + s - q, cy + s), new PointF(cx + s, cy + s), new PointF(cx + s, cy + s - q) });
                        g.FillEllipse(b, cx - s * 0.3f, cy - s * 0.3f, s * 0.6f, s * 0.6f); break;
                    case "sun":
                        g.FillEllipse(b, cx - s * 0.45f, cy - s * 0.45f, s * 0.9f, s * 0.9f);
                        for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; g.DrawLine(pen, cx + (float)Math.Cos(a) * s * 0.75f, cy + (float)Math.Sin(a) * s * 0.75f, cx + (float)Math.Cos(a) * s * 1.0f, cy + (float)Math.Sin(a) * s * 1.0f); }
                        break;
                    case "speaker":
                        g.FillPolygon(b, new[] { new PointF(cx - s, cy - s * 0.35f), new PointF(cx - s * 0.5f, cy - s * 0.35f), new PointF(cx, cy - s * 0.85f), new PointF(cx, cy + s * 0.85f), new PointF(cx - s * 0.5f, cy + s * 0.35f), new PointF(cx - s, cy + s * 0.35f) });
                        g.DrawArc(pen, cx - s * 0.3f, cy - s * 0.5f, s * 1f, s * 1f, -50, 100); break;
                    case "prev": g.FillPolygon(b, new[] { new PointF(cx, cy - s * 0.6f), new PointF(cx, cy + s * 0.6f), new PointF(cx - s * 0.75f, cy) }); g.FillPolygon(b, new[] { new PointF(cx + s * 0.75f, cy - s * 0.6f), new PointF(cx + s * 0.75f, cy + s * 0.6f), new PointF(cx, cy) }); break;
                    case "next": g.FillPolygon(b, new[] { new PointF(cx, cy - s * 0.6f), new PointF(cx, cy + s * 0.6f), new PointF(cx + s * 0.75f, cy) }); g.FillPolygon(b, new[] { new PointF(cx - s * 0.75f, cy - s * 0.6f), new PointF(cx - s * 0.75f, cy + s * 0.6f), new PointF(cx, cy) }); break;
                    case "play": g.FillPolygon(b, new[] { new PointF(cx - s * 0.45f, cy - s * 0.7f), new PointF(cx - s * 0.45f, cy + s * 0.7f), new PointF(cx + s * 0.7f, cy) }); break;
                    case "pause": g.FillRectangle(b, cx - s * 0.5f, cy - s * 0.65f, s * 0.35f, s * 1.3f); g.FillRectangle(b, cx + s * 0.15f, cy - s * 0.65f, s * 0.35f, s * 1.3f); break;
                    case "note": g.FillEllipse(b, cx - s * 0.7f, cy + s * 0.2f, s * 0.7f, s * 0.55f); g.DrawLine(pen, cx - s * 0.02f, cy + s * 0.45f, cx - s * 0.02f, cy - s * 0.8f); g.DrawLine(pen, cx - s * 0.02f, cy - s * 0.8f, cx + s * 0.6f, cy - s * 0.55f); break;
                }
        }
    }

    /// <summary>Real glass without taking any picture: a window that Windows itself blurs (the same blur as
    /// the Start menu's), shaped like the panel's tiles, placed right under the panel. What's on screen
    /// shows through it, blurred; GlassDesk never sees it.</summary>
    internal class BlurUnder : Form
    {
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern int CombineRgn(IntPtr dst, IntPtr a, IntPtr b, int mode);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        static readonly HashSet<IntPtr> all = new HashSet<IntPtr>();
        /// <summary>True when one of our blur windows is the active window (then a panel must not think you clicked away).</summary>
        public static bool IsForeground() { try { return all.Contains(GetForegroundWindow()); } catch { return false; } }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        /// <summary>Is the active window another program's? Only then did you really click somewhere else.
        /// (One of GlassDesk's own windows, like a glass window, the dock or the top bar, doesn't count.)</summary>
        public static bool OtherAppInFront()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return true;
                uint pid; GetWindowThreadProcessId(fg, out pid);
                return pid != (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            }
            catch { return true; }
        }
        bool on;
        /// <summary>Shown without ever taking the focus (Form.Show would make it the active window).</summary>
        public bool On { get { return on; } }
        public void Off() { if (!on || !IsHandleCreated) return; on = false; Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0080 /*HIDE*/ | 0x0010 | 0x0001 | 0x0002 | 0x0004); }
        GpuGlass.Glass gpu; int gen;
        /// <summary>The DirectX glass setting changed since this window was made: throw it away and make a new one.</summary>
        public bool Stale { get { return gen != GpuGlass.Gen; } }
        protected override void OnHandleDestroyed(EventArgs e) { all.Remove(Handle); if (gpu != null) { gpu.Dispose(); gpu = null; } base.OnHandleDestroyed(e); }
        public BlurUnder()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black; Text = "GlassDesk glass";
            // not TopMost = true: WinForms then puts the new window on top in a way that also makes it the active
            // window, and every panel above it thought you had clicked away and closed. WS_EX_TOPMOST below does it quietly.
        }
        /// <summary>For finding bugs: who closed a glass window, and why.</summary>
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason != CloseReason.None) Program.Log(new Exception("A glass window was closed by " + e.CloseReason));
            base.OnFormClosing(e);
        }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/ | 0x8 /*TOPMOST*/ | 0x20 /*TRANSPARENT*/; return cp; }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e); all.Add(Handle); gen = GpuGlass.Gen;
            gpu = GpuGlass.Attach(Handle);                 // DirectX glass for strong PCs, when it's on and works here
            if (gpu == null) Native.SetGlass(Handle, 3, 0); // otherwise Windows' normal blur
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }      // never take the focus
            if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; }     // clicks go to the panel
            base.WndProc(ref m);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Color.Black); }

        /// <summary>Puts it at bounds (screen), shaped as these rounded rectangles (inside bounds), just under 'above'.</summary>
        public void Put(Rectangle bounds, IList<RectangleF> parts, IList<float> radii, IntPtr above)
        {
            IntPtr all = Native.CreateRoundRectRgn(0, 0, 0, 0, 0, 0);
            for (int i = 0; i < parts.Count; i++)
            {
                var r = parts[i]; int d = (int)(radii[i] * 2);
                IntPtr one = Native.CreateRoundRectRgn((int)r.X, (int)r.Y, (int)r.Right + 1, (int)r.Bottom + 1, d, d);
                CombineRgn(all, all, one, 2 /*RGN_OR*/);
                Native.DeleteObject(one);
            }
            Native.SetWindowRgn(Handle, all, true);   // Windows owns the region now
            // SHOWWINDOW + NOACTIVATE: appears without taking the focus from the panel above it
            Native.SetWindowPos(Handle, above, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x0010 /*NOACTIVATE*/ | (on ? 0 : 0x0040u /*SHOWWINDOW*/));
            on = true;
        }
    }

    /// <summary>A glass window like Spotlight: layered (we draw every pixel), takes the keyboard, closes when you click elsewhere.</summary>
    internal abstract class MacLayer : Form
    {
        protected readonly App app;
        protected float k;
        protected readonly LayeredCanvas canvas = new LayeredCanvas();
        protected Bitmap back; protected Rectangle backAt;
        protected int openedAt;
        protected readonly Timer anim;
        protected bool dark = true;
        protected int AnimMs = 220;
        protected int BackMargin = 40;
        protected bool keepOpen;          // a menu of ours is open: don't close when it takes the focus
        readonly List<LiquidSurface> made = new List<LiquidSurface>();
        // ---- (3.2) real glass: Windows' blur under the panel's shape, once it has settled ----
        readonly GlassBehind glassBehind = new GlassBehind();
        /// <summary>Does this panel sit on real glass?</summary>
        protected virtual bool BlurBehind { get { return false; } }
        /// <summary>The shapes that get the blur (window coordinates).</summary>
        protected virtual void BlurShape(List<RectangleF> rects, List<float> radii) { rects.Add(new RectangleF(0, 0, Width, Height)); radii.Add(26 * k); }
        /// <summary>Draw the see-through look (the blur shows through)?</summary>
        protected bool ClearLook { get { return BlurBehind && GlassBehind.ClearLook(app); } }
        protected void SyncGlass()
        {
            if (!BlurBehind || IsDisposed) return;
            bool want = GlassBehind.Available(app) && Visible && !Closing && Environment.TickCount - openedAt >= AnimMs;
            var rects = new List<RectangleF>(); var radii = new List<float>();
            if (want) BlurShape(rects, radii);
            glassBehind.Sync(this, want && rects.Count > 0, Bounds, rects, radii);
        }

        protected MacLayer(App app)
        {
            this.app = app; k = app.DpiScale;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; KeyPreview = true;
            anim = new Timer { Interval = 15 };
            anim.Tick += delegate
            {
                if (closingAt != 0 && Environment.TickCount - closingAt >= CloseMs) { anim.Stop(); Close(); return; }
                if (closingAt == 0 && Environment.TickCount - openedAt > AnimMs + 30 && !Animating) anim.Stop();
                Draw();
            };
            Deactivate += delegate
            {
                if (app.Preview || keepOpen || Environment.TickCount - openedAt <= 150) return;
                // wait a moment, then close only if another program is in front; one of GlassDesk's own windows
                // (like the glass under the panel) is not "you clicked somewhere else": take the focus back
                var t = new Timer { Interval = 60 };
                t.Tick += delegate
                {
                    t.Stop(); t.Dispose();
                    if (IsDisposed || Closing || keepOpen || ContainsFocus) return;
                    if (BlurUnder.OtherAppInFront()) CloseAnimated();
                    else try { Activate(); DockNative.Activate(Handle); } catch { }
                };
                t.Start();
            };
            FormClosed += delegate { anim.Dispose(); canvas.Dispose(); foreach (var s in made) s.Dispose(); if (back != null) back.Dispose(); glassBehind.Dispose(); Closed2(); };
            // the blur comes in once the panel has settled and goes as soon as it starts closing
            var settle = new Timer { Interval = 40 };
            settle.Tick += delegate { if (IsDisposed) { settle.Dispose(); return; } if (BlurBehind) SyncGlass(); else settle.Stop(); };
            Shown += delegate { settle.Start(); };
            FormClosed += delegate { settle.Dispose(); };
        }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80 /*LAYERED, TOOLWINDOW*/; return cp; } }
        protected virtual bool Animating { get { return false; } }
        protected virtual void Closed2() { }
        protected virtual void Prepare() { }
        protected abstract void Paint(Graphics g);

        public void Open()
        {
            openedAt = Environment.TickCount;
            if (!IsHandleCreated) CreateHandle();
            int m = (int)(BackMargin * k);
            backAt = Rectangle.Inflate(Bounds, m, m);
            back = MacUI.Behind(app, backAt);
            Prepare();
            if (!app.Preview) { Show(); Activate(); DockNative.Activate(Handle); anim.Start(); }
            Draw();
        }

        protected float Ease { get { if (app.Preview) return 1f; float t = Math.Min(1f, (Environment.TickCount - openedAt) / (float)AnimMs); return 1 - (float)Math.Pow(1 - t, 3); } }
        /// <summary>How "open" it is right now: 0 → 1 while opening (with a tiny overshoot where Bouncy), 1 → 0 while closing.</summary>
        /// <summary>For screenshots of the animation: how far it is (0..1), or -1.</summary>
        public static float PreviewAt = -1f;
        protected float Vis
        {
            get
            {
                if (app.Preview) return PreviewAt >= 0 ? 1 - (float)Math.Pow(1 - PreviewAt, 3) : 1f;
                if (closingAt != 0) { float t = Math.Min(1f, (Environment.TickCount - closingAt) / (float)CloseMs); return 1f - t * t; }
                return Ease;
            }
        }
        /// <summary>The same, with a soft spring on the way in (goes a hair past 1 and settles), for the size.</summary>
        protected float Spring
        {
            get
            {
                if (app.Preview && PreviewAt < 0) return 1f;
                if (closingAt != 0) return Vis;
                if (app.Preview) { float u = PreviewAt; const float d1 = 1.4f, d3 = d1 + 1; return 1 + d3 * (float)Math.Pow(u - 1, 3) + d1 * (float)Math.Pow(u - 1, 2); }
                float t = Math.Min(1f, (Environment.TickCount - openedAt) / (float)AnimMs);
                const float c1 = 1.4f, c3 = c1 + 1;
                return 1 + c3 * (float)Math.Pow(t - 1, 3) + c1 * (float)Math.Pow(t - 1, 2);   // ease-out-back
            }
        }
        public float LastAlpha = 1f; public Point LastShift;
        protected int CloseMs = 170;
        int closingAt;
        protected bool Closing { get { return closingAt != 0; } }
        /// <summary>Plays the closing animation, then closes.</summary>
        public void CloseAnimated()
        {
            if (closingAt != 0 || IsDisposed) return;
            if (app.Preview || !Visible) { Close(); return; }
            closingAt = Environment.TickCount;
            if (closingAt == 0) closingAt = 1;
            anim.Start();
        }
        protected virtual Point Shift { get { return Point.Empty; } }
        /// <summary>Grows from this size (1 = no growing) around the Anchor point.</summary>
        protected virtual float ScaleFrom { get { return 1f; } }
        protected virtual PointF Anchor { get { return new PointF(Width / 2f, Height / 2f); } }

        public void Draw()
        {
            if (!IsHandleCreated || IsDisposed) return;
            SyncGlass();
            var bmp = canvas.Ensure(Width, Height);
            using (var g = Graphics.FromImage(bmp))
            {
                Gfx.Setup(g); g.Clear(Color.Transparent);
                float from = ScaleFrom;
                if (from < 0.999f && (!app.Preview || PreviewAt >= 0))
                {
                    float sc = from + (1f - from) * Spring;
                    var a = Anchor;
                    g.TranslateTransform(a.X, a.Y); g.ScaleTransform(sc, sc); g.TranslateTransform(-a.X, -a.Y);
                }
                Paint(g);
            }
            if (app.Preview && PreviewAt >= 0) { LastAlpha = Math.Max(0f, Math.Min(1f, Vis)); LastShift = Shift; }
            if (!app.Preview) { var s = Shift; canvas.Push(Handle, Left + s.X, Top + s.Y, (byte)(255 * Math.Max(0f, Math.Min(1f, Vis)))); }
        }
        public Bitmap Render() { Draw(); return (Bitmap)canvas.Bmp.Clone(); }

        /// <summary>A new piece of glass for this shape, cut from the picture of what's behind.</summary>
        protected LiquidSurface Make(RectangleF shape, float rad, float clear) { var s = new LiquidSurface(); made.Add(s); Make(s, shape, rad, clear); return s; }
        protected void Make(LiquidSurface s, RectangleF shape, float rad, float clear)
        {
            if (back == null || shape.Width < 4 || shape.Height < 4) return;
            int m = (int)Math.Min(BackMargin * k, Math.Min(shape.Width, shape.Height) * 0.5f);
            var src = new Rectangle((int)(Left - backAt.X + shape.X) - m, (int)(Top - backAt.Y + shape.Y) - m, (int)shape.Width + 2 * m, (int)shape.Height + 2 * m);
            using (var part = new Bitmap(src.Width, src.Height))
            {
                using (var g = Graphics.FromImage(part)) g.DrawImage(back, new Rectangle(0, 0, src.Width, src.Height), src, GraphicsUnit.Pixel);
                s.Update(part, m, (int)shape.Width, (int)shape.Height, rad, clear);
            }
        }
        protected void Glass(Graphics g, LiquidSurface s, RectangleF r, float rad, int fill)
        {
            LiquidSurface.Shadow(g, r, rad, k);
            if (s != null && s.Image != null) using (var clip = Gfx.Round(r, rad)) { var st = g.Save(); g.SetClip(clip, CombineMode.Intersect); s.Draw(g, r, rad); g.Restore(st); }
            using (var p = Gfx.Round(r, rad)) using (var b = new SolidBrush(dark ? Color.FromArgb(fill, 28, 28, 34) : Color.FromArgb(Math.Min(255, fill + 40), 255, 250, 246))) g.FillPath(b, p);
            LiquidSurface.Rim(g, r, rad, dark, k);
        }
        protected Color Ink { get { return dark ? Color.White : Color.FromArgb(255, 34, 32, 32); } }
        protected Color Sub { get { return dark ? Color.FromArgb(175, 255, 255, 255) : Color.FromArgb(150, 34, 32, 32); } }
        protected static readonly Color Blue = Color.FromArgb(255, 10, 132, 255);

        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }
    }

    // =====================================================================================================
    /// <summary>Launchpad: every app you have, as big icons on frosted glass over the whole screen. Type to find one.</summary>
    internal class LaunchpadForm : MacLayer
    {
        /// <summary>One spot in the grid: an app, or a folder of apps (3.2).</summary>
        class Entry
        {
            public DesktopItem App; public string Folder; public List<DesktopItem> Members;
            public bool IsFolder { get { return Folder != null; } }
            public string Name { get { return IsFolder ? Folder : App.Name; } }
            public string Key { get { return IsFolder ? "folder:" + Folder : App.Path; } }
        }
        List<DesktopItem> apps = new List<DesktopItem>();
        List<Entry> entries = new List<Entry>(), list = new List<Entry>();
        string query = "";
        int page, sel = -1, hot = -1, wheelAt;
        float pageX;                       // follows page smoothly
        Bitmap bg;                         // the frosted screen, made once
        LiquidSurface pill;
        readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>();
        readonly List<KeyValuePair<RectangleF, int>> cells = new List<KeyValuePair<RectangleF, int>>();
        readonly List<KeyValuePair<RectangleF, int>> dots = new List<KeyValuePair<RectangleF, int>>();
        // an open folder, and dragging
        Entry openFolder; RectangleF folderPanel; int folderHot = -1;
        readonly List<KeyValuePair<RectangleF, int>> folderCells = new List<KeyValuePair<RectangleF, int>>();
        int downIdx = -1, dropTarget = -1, edgeAt; Point downPt, dragPos; bool dragging, dropMerge, overDock;
        string toast = ""; int toastUntil;
        const int Cols = 7, Rows = 5;
        int PerPage { get { return Cols * Rows; } }
        int Pages { get { return Math.Max(1, (list.Count + PerPage - 1) / PerPage); } }
        Settings S { get { return app.Settings; } }

        public LaunchpadForm(App app) : base(app)
        {
            Text = "Launchpad"; BackMargin = 0; AnimMs = 260;
            Bounds = MacUI.ScreenNow(app);
            FormClosed += delegate { if (bg != null) bg.Dispose(); foreach (var b in icons.Values) b.Dispose(); };
        }
        protected override bool Animating { get { return Math.Abs(pageX - page) > 0.002f || dragging || Environment.TickCount < toastUntil; } }
        protected override bool BlurBehind { get { return true; } }
        protected override void BlurShape(List<RectangleF> rects, List<float> radii) { rects.Add(new RectangleF(0, 0, Width, Height)); radii.Add(0); }

        protected override void Prepare()
        {
            apps = new List<DesktopItem>(app.InstalledApps());
            apps.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            BuildEntries();
            list = entries;
            using (var fr = ClearLook ? null : MacUI.Frost(back, 26))
            {
                bg = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bg))
                {
                    // real glass: Windows blurs the whole screen behind (your windows too); otherwise the frosted wallpaper
                    if (fr != null) g.DrawImageUnscaled(fr, 0, 0);
                    else using (var b = new SolidBrush(Color.FromArgb(70, 18, 18, 26))) g.FillRectangle(b, 0, 0, Width, Height);
                    using (var b = new SolidBrush(Color.FromArgb(92, 12, 12, 18))) g.FillRectangle(b, 0, 0, Width, Height);
                    using (var lg = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), Color.FromArgb(40, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 90f)) g.FillRectangle(lg, 0, 0, Width, Height);
                }
            }
            pill = Make(PillRect, PillRect.Height / 2, 0.5f);
            dark = true;
        }

        // ---- your own order and folders (saved in the settings) ----
        void BuildEntries()
        {
            var byPath = new Dictionary<string, DesktopItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in apps) if (!byPath.ContainsKey(a.Path)) byPath[a.Path] = a;
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var made = new List<Entry>();
            foreach (var f in (S.LaunchpadFolders ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = f.Split('*'); if (p.Length < 2) continue;
                var e = new Entry { Folder = p[0], Members = new List<DesktopItem>() };
                for (int i = 1; i < p.Length; i++) { DesktopItem a; if (byPath.TryGetValue(p[i], out a) && used.Add(a.Path)) e.Members.Add(a); }
                if (e.Members.Count >= 2) made.Add(e); else foreach (var a in e.Members) used.Remove(a.Path);   // a folder needs two apps
            }
            foreach (var a in apps) if (!used.Contains(a.Path)) made.Add(new Entry { App = a });
            var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var keys = (S.LaunchpadOrder ?? "").Split(new[] { '*' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < keys.Length; i++) if (!order.ContainsKey(keys[i])) order[keys[i]] = i;
            // apps you placed keep their spot; new ones come after them, A to Z
            var withIndex = made.ConvertAll(e => { int o; return new KeyValuePair<Entry, int>(e, order.TryGetValue(e.Key, out o) ? o : int.MaxValue); });
            withIndex.Sort((a, b) => a.Value != b.Value ? a.Value.CompareTo(b.Value) : string.Compare(a.Key.Name, b.Key.Name, StringComparison.CurrentCultureIgnoreCase));
            entries = withIndex.ConvertAll(x => x.Key);
        }
        void SaveLayout()
        {
            S.LaunchpadOrder = string.Join("*", entries.ConvertAll(e => e.Key).ToArray());
            var fs = new List<string>();
            foreach (var e in entries) if (e.IsFolder) fs.Add(e.Folder.Replace("|", " ").Replace("*", " ") + "*" + string.Join("*", e.Members.ConvertAll(m => m.Path).ToArray()));
            S.LaunchpadFolders = string.Join("|", fs.ToArray());
            S.Save();
        }

        RectangleF PillRect { get { float w = 260 * k, h = 34 * k; return new RectangleF((Width - w) / 2, 56 * k, w, h); } }
        RectangleF Grid
        {
            get
            {
                float top = PillRect.Bottom + 46 * k, bottom = Height - 96 * k;
                float gw = Math.Min(Width * 0.8f, Cols * 168 * k);
                return new RectangleF((Width - gw) / 2, top, gw, bottom - top);
            }
        }

        void Filter()
        {
            string q = query.Trim().ToLowerInvariant();
            if (q.Length == 0) list = entries;
            else
            {
                // searching looks inside folders too
                var found = apps.FindAll(a => (a.Name ?? "").ToLowerInvariant().Contains(q) || Initials(a.Name).StartsWith(q));
                found.Sort((a, b) => Rank(b.Name, q).CompareTo(Rank(a.Name, q)));
                list = found.ConvertAll(a => new Entry { App = a });
            }
            page = 0; pageX = 0; sel = q.Length > 0 && list.Count > 0 ? 0 : -1; hot = -1; openFolder = null;
            Draw();
        }
        static string Initials(string n) { string s = ""; foreach (var w in (n ?? "").ToLowerInvariant().Split(' ')) if (w.Length > 0) s += w[0]; return s; }
        static int Rank(string n, string q) { n = (n ?? "").ToLowerInvariant(); return n == q ? 4 : n.StartsWith(q) ? 3 : (" " + n).Contains(" " + q) ? 2 : 1; }

        Bitmap IconFor(DesktopItem a, int px)
        {
            string key = a.Path + "|" + px;
            Bitmap b;
            if (icons.TryGetValue(key, out b)) return b;
            var look = MacUI.Look(app, a.Path, null);
            b = new Bitmap(px, px, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.SmoothingMode = SmoothingMode.AntiAlias;
                float inner = px / 1.125f;   // room for the dock look's shadow
                var r = new RectangleF((px - inner) / 2, (px - inner) / 2 - px * 0.02f, inner, inner);
                if (look != null) MacUI.DrawLook(g, look, true, r);
                else if (a.Icon != null)
                {
                    // a plain Windows icon sits on a soft light tile, so every app has the same shape
                    using (var p = Gfx.Round(r, inner * 0.225f)) using (var lg = new LinearGradientBrush(r, Color.FromArgb(255, 252, 252, 254), Color.FromArgb(255, 226, 228, 234), 90f)) g.FillPath(lg, p);
                    var ir = RectangleF.Inflate(r, -inner * 0.2f, -inner * 0.2f);
                    g.DrawImage(a.Icon, ir);
                }
                else DockTiles.Letter(g, r, a.Name ?? "?", null);
            }
            icons[key] = b;
            return b;
        }
        /// <summary>A folder: a frosted square with its first four apps, 2 × 2.</summary>
        void DrawFolder(Graphics g, Entry e, RectangleF ir)
        {
            float inner = ir.Width / 1.125f;
            var r = new RectangleF(ir.X + (ir.Width - inner) / 2, ir.Y + (ir.Height - inner) / 2 - ir.Width * 0.02f, inner, inner);
            Gfx.FillRound(g, Color.FromArgb(70, 255, 255, 255), r, inner * 0.225f);
            using (var p = Gfx.Round(r, inner * 0.225f)) using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), Math.Max(1f, k))) g.DrawPath(pen, p);
            float pad = inner * 0.12f, gap = inner * 0.07f, cell = (inner - 2 * pad - gap) / 2;
            for (int i = 0; i < Math.Min(4, e.Members.Count); i++)
            {
                var cr = new RectangleF(r.X + pad + (i % 2) * (cell + gap), r.Y + pad + (i / 2) * (cell + gap), cell, cell);
                g.DrawImage(IconFor(e.Members[i], Math.Max(16, (int)(cell * 1.125f))), RectangleF.Inflate(cr, cell * 0.06f, cell * 0.06f));
            }
        }
        void DrawEntry(Graphics g, Entry e, RectangleF ir, int px)
        {
            if (e.IsFolder) DrawFolder(g, e, ir); else g.DrawImage(IconFor(e.App, px), ir);
        }

        protected override void Paint(Graphics g)
        {
            if (Math.Abs(pageX - page) > 0.002f) pageX += (page - pageX) * 0.28f; else pageX = page;
            g.DrawImageUnscaled(bg, 0, 0);
            float e = Vis;
            // the search field
            var pr = PillRect;
            Glass(g, pill, pr, pr.Height / 2, 70);
            float mx = pr.X + 18 * k, my = pr.Y + pr.Height / 2;
            using (var pen = new Pen(Sub, 1.8f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            { g.DrawEllipse(pen, mx - 6 * k, my - 7 * k, 10.5f * k, 10.5f * k); g.DrawLine(pen, mx + 3 * k, my + 2 * k, mx + 7 * k, my + 6 * k); }
            var f = Gfx.F("Segoe UI", 13.5f * k, FontStyle.Regular);
            var tr = new RectangleF(pr.X + 34 * k, pr.Y, pr.Width - 46 * k, pr.Height);
            if (query.Length == 0) using (var b = new SolidBrush(Sub)) g.DrawString(Lang.L("Search"), f, b, tr, Gfx.Left);
            else
            {
                using (var b = new SolidBrush(Ink)) g.DrawString(query, f, b, tr, new StringFormat(Gfx.Left) { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
                float cw = Math.Min(tr.Width, g.MeasureString(query, f, PointF.Empty, StringFormat.GenericTypographic).Width + 2 * k);
                using (var pen = new Pen(Ink, 1.6f * k)) g.DrawLine(pen, tr.X + cw + 1 * k, my - 9 * k, tr.X + cw + 1 * k, my + 9 * k);
            }

            // the apps, page by page (the pages slide sideways)
            cells.Clear();
            var gr = Grid;
            float cw2 = gr.Width / Cols, ch = gr.Height / Rows;
            int ipx = (int)Math.Min(cw2 * 0.6f, Math.Min(ch * 0.62f, 96 * k));
            var lf = Gfx.F("Segoe UI", 12.5f * k, FontStyle.Regular);
            // opening: everything starts a little bigger and settles (like macOS)
            float zoom = 1.08f - 0.08f * e;
            var st = g.Save();
            g.TranslateTransform(Width / 2f, gr.Y + gr.Height / 2f); g.ScaleTransform(zoom, zoom); g.TranslateTransform(-Width / 2f, -(gr.Y + gr.Height / 2f));
            g.InterpolationMode = InterpolationMode.Bilinear;
            int first = Math.Max(0, (int)Math.Floor(pageX)), last = Math.Min(Pages - 1, (int)Math.Ceiling(pageX));
            for (int pg = first; pg <= last; pg++)
            {
                float ox = (pg - pageX) * Width;
                for (int i = 0; i < PerPage; i++)
                {
                    int idx = pg * PerPage + i;
                    if (idx >= list.Count) break;
                    var a = list[idx];
                    int col = i % Cols, row = i / Cols;
                    var cell = new RectangleF(gr.X + ox + col * cw2, gr.Y + row * ch, cw2, ch);
                    if (cell.Right < 0 || cell.X > Width) continue;
                    var ir = new RectangleF(cell.X + (cw2 - ipx) / 2, cell.Y + (ch - ipx - 22 * k) / 2, ipx, ipx);
                    if (dragging && idx == dropTarget && idx != downIdx)
                    {
                        if (dropMerge) Gfx.FillRound(g, Color.FromArgb(80, 255, 255, 255), RectangleF.Inflate(ir, 8 * k, 8 * k), 22 * k);   // drop here: make a folder
                        else using (var b = new SolidBrush(Color.FromArgb(200, 255, 255, 255))) g.FillRectangle(b, cell.X + 2 * k, ir.Y, 3 * k, ipx);   // drop here: goes in front
                    }
                    else if (!dragging && (idx == sel || idx == hot)) Gfx.FillRound(g, Color.FromArgb(idx == sel ? 70 : 38, 255, 255, 255), RectangleF.Inflate(new RectangleF(ir.X, ir.Y, ir.Width, ir.Height + 24 * k), 10 * k, 8 * k), 18 * k);
                    if (dragging && idx == downIdx)
                    {
                        // the one you're dragging leaves a faint copy behind
                        using (var ia = new ImageAttributes()) { ia.SetColorMatrix(new ColorMatrix { Matrix33 = 0.3f }); if (!a.IsFolder) g.DrawImage(IconFor(a.App, ipx), Rectangle.Round(ir), 0, 0, ipx, ipx, GraphicsUnit.Pixel, ia); }
                    }
                    else DrawEntry(g, a, ir, ipx);
                    var lr = new RectangleF(cell.X + 4 * k, ir.Bottom + 4 * k, cw2 - 8 * k, 20 * k);
                    var sf = new StringFormat(Gfx.Center) { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    using (var sh = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.DrawString(a.Name, lf, sh, new RectangleF(lr.X, lr.Y + 1 * k, lr.Width, lr.Height), sf);
                    using (var b = new SolidBrush(Color.White)) g.DrawString(a.Name, lf, b, lr, sf);
                    if (pg == page) cells.Add(new KeyValuePair<RectangleF, int>(new RectangleF(ir.X - 10 * k, ir.Y - 8 * k, ir.Width + 20 * k, ir.Height + 32 * k), idx));
                }
            }
            g.Restore(st);
            if (list.Count == 0)
                using (var b = new SolidBrush(Color.FromArgb(200, 255, 255, 255))) g.DrawString(Lang.L("No Results"), Gfx.F("Segoe UI", 20 * k, FontStyle.Regular), b, gr, Gfx.Center);

            // page dots
            dots.Clear();
            if (Pages > 1)
            {
                float d = 8 * k, gap = 10 * k, tw = Pages * d + (Pages - 1) * gap, x = (Width - tw) / 2, y = Height - 62 * k;
                for (int i = 0; i < Pages; i++)
                {
                    var r = new RectangleF(x + i * (d + gap), y, d, d);
                    using (var b = new SolidBrush(i == page ? Color.White : Color.FromArgb(90, 255, 255, 255))) g.FillEllipse(b, r);
                    dots.Add(new KeyValuePair<RectangleF, int>(RectangleF.Inflate(r, 6 * k, 8 * k), i));
                }
            }

            if (openFolder != null) PaintFolder(g, ipx);
            if (dragging) PaintDrag(g, ipx);
            if (Environment.TickCount < toastUntil && toast.Length > 0)
            {
                var tf = Gfx.F("Segoe UI Semibold", 13 * k, FontStyle.Bold);
                var sz = g.MeasureString(toast, tf);
                var r = new RectangleF((Width - sz.Width) / 2 - 18 * k, Height - 140 * k, sz.Width + 36 * k, sz.Height + 14 * k);
                Gfx.FillRound(g, Color.FromArgb(200, 30, 30, 36), r, r.Height / 2);
                using (var b = new SolidBrush(Color.White)) g.DrawString(toast, tf, b, r, Gfx.Center);
            }
        }

        // ---- an open folder: its apps on a glass panel in the middle ----
        void PaintFolder(Graphics g, int ipx)
        {
            using (var b = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillRectangle(b, 0, 0, Width, Height);
            int n = openFolder.Members.Count, cols = Math.Min(5, Math.Max(3, n)), rows = (n + cols - 1) / cols;
            float cell = 132 * k, pw = cols * cell + 48 * k, ph = rows * cell + 84 * k;
            folderPanel = new RectangleF((Width - pw) / 2, (Height - ph) / 2, pw, ph);
            Gfx.FillRound(g, Color.FromArgb(150, 52, 52, 62), folderPanel, 30 * k);
            using (var p = Gfx.Round(folderPanel, 30 * k)) using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1f, k))) g.DrawPath(pen, p);
            using (var b = new SolidBrush(Color.White)) g.DrawString(openFolder.Folder, Gfx.F("Segoe UI Semibold", 20 * k, FontStyle.Bold), b, new RectangleF(folderPanel.X, folderPanel.Y + 14 * k, pw, 40 * k), Gfx.Center);
            folderCells.Clear();
            var lf = Gfx.F("Segoe UI", 12f * k, FontStyle.Regular);
            int px = (int)Math.Min(ipx, 84 * k);
            for (int i = 0; i < n; i++)
            {
                var c = new RectangleF(folderPanel.X + 24 * k + (i % cols) * cell, folderPanel.Y + 62 * k + (i / cols) * cell, cell, cell);
                var ir = new RectangleF(c.X + (cell - px) / 2, c.Y + 6 * k, px, px);
                if (i == folderHot) Gfx.FillRound(g, Color.FromArgb(40, 255, 255, 255), RectangleF.Inflate(new RectangleF(ir.X, ir.Y, ir.Width, ir.Height + 24 * k), 10 * k, 6 * k), 16 * k);
                g.DrawImage(IconFor(openFolder.Members[i], px), ir);
                using (var b = new SolidBrush(Color.White)) g.DrawString(openFolder.Members[i].Name, lf, b, new RectangleF(c.X + 4 * k, ir.Bottom + 4 * k, cell - 8 * k, 20 * k), new StringFormat(Gfx.Center) { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
                folderCells.Add(new KeyValuePair<RectangleF, int>(new RectangleF(ir.X - 10 * k, ir.Y - 6 * k, ir.Width + 20 * k, ir.Height + 30 * k), i));
            }
        }

        // ---- dragging an app: onto the dock to keep it there, onto another app to make a folder, between apps to move it ----
        Rectangle DockRect()
        {
            try
            {
                if (app.Dock == null || app.Dock.IsDisposed || !app.Dock.Visible) return Rectangle.Empty;
                var r = RectangleToClient(app.Dock.BarScreenRect(0));
                return Rectangle.Inflate(r, (int)(14 * k), (int)(14 * k));
            }
            catch { return Rectangle.Empty; }
        }
        void PaintDrag(Graphics g, int ipx)
        {
            var dr = DockRect();
            if (!dr.IsEmpty && !list[downIdx].IsFolder)
            {
                using (var p = Gfx.Round(dr, Math.Min(dr.Height / 2f, 26 * k)))
                {
                    using (var b = new SolidBrush(Color.FromArgb(overDock ? 90 : 40, 255, 255, 255))) g.FillPath(b, p);
                    using (var pen = new Pen(Color.FromArgb(overDock ? 230 : 120, 255, 255, 255), 2f * k) { DashStyle = overDock ? DashStyle.Solid : DashStyle.Dash }) g.DrawPath(pen, p);
                }
                var hf = Gfx.F("Segoe UI Semibold", 12.5f * k, FontStyle.Bold);
                using (var b = new SolidBrush(Color.White)) g.DrawString(Lang.L("Drop here to keep it in the dock"), hf, b, new RectangleF(dr.X, dr.Y - 30 * k, dr.Width, 26 * k), Gfx.Center);
            }
            var a = list[downIdx];
            float s = ipx * 1.1f;
            var ir = new RectangleF(dragPos.X - s / 2, dragPos.Y - s / 2, s, s);
            DrawEntry(g, a, ir, ipx);
        }
        void UpdateDrag(Point p)
        {
            dragPos = p;
            var dr = DockRect();
            overDock = !dr.IsEmpty && dr.Contains(p) && !list[downIdx].IsFolder;
            dropTarget = overDock ? -1 : HitCell(p);
            dropMerge = false;
            if (dropTarget >= 0 && dropTarget != downIdx && query.Length == 0 && !list[downIdx].IsFolder)
            {
                foreach (var c in cells) if (c.Value == dropTarget)
                    {
                        // the middle of an icon makes a folder; its edges move the app in front of it
                        var mid = RectangleF.Inflate(c.Key, -c.Key.Width * 0.28f, -c.Key.Height * 0.28f);
                        dropMerge = mid.Contains(p);
                    }
            }
            // at the screen's edge, go to the next page
            if (Environment.TickCount - edgeAt > 700 && query.Length == 0)
            {
                if (p.X < 30 * k && page > 0) { edgeAt = Environment.TickCount; GoPage(page - 1); }
                else if (p.X > Width - 30 * k) { edgeAt = Environment.TickCount; if (page + 1 >= Pages && downIdx >= 0) { } else GoPage(page + 1); }
            }
            anim.Start(); Draw();
        }
        void Drop()
        {
            if (downIdx < 0 || downIdx >= list.Count) return;
            var src = list[downIdx];
            if (overDock && !src.IsFolder)
            {
                if (app.Dock != null && !app.Dock.IsDisposed)
                {
                    var it = DockItem.App(src.App.Path); it.Name = src.App.Name;
                    app.Dock.AddItem(it, null);
                    Toast(string.Format(Lang.L("{0} is in the dock"), src.App.Name));
                }
                return;
            }
            if (query.Length > 0 || dropTarget < 0 || dropTarget == downIdx || dropTarget >= entries.Count) return;
            var target = entries[dropTarget];
            if (dropMerge && !src.IsFolder)
            {
                if (target.IsFolder) { target.Members.Add(src.App); entries.Remove(src); Toast(string.Format(Lang.L("Added to {0}"), target.Folder)); }
                else
                {
                    var folder = new Entry { Folder = Lang.L("Folder"), Members = new List<DesktopItem> { target.App, src.App } };
                    int at = entries.IndexOf(target);
                    entries[at] = folder; entries.Remove(src);
                    Toast(Lang.L("Folder made · right-click it to rename"));
                }
            }
            else
            {
                entries.Remove(src);
                int at = Math.Min(entries.Count, dropTarget > downIdx ? dropTarget - 1 : dropTarget);
                entries.Insert(Math.Max(0, at), src);
            }
            list = entries;
            SaveLayout();
        }
        void Toast(string t) { toast = t; toastUntil = Environment.TickCount + 1800; anim.Start(); }

        void GoPage(int p) { p = Math.Max(0, Math.Min(Pages - 1, p)); if (p == page) return; page = p; hot = -1; anim.Start(); Draw(); }
        void Launch(int idx)
        {
            if (idx < 0 || idx >= list.Count) return;
            if (list[idx].IsFolder) { openFolder = list[idx]; folderHot = -1; Draw(); return; }
            Start(list[idx].App.Path);
        }
        void Start(string path) { Hide(); MacUI.Start(path); Close(); }

        // ---- right-click menus ----
        void CellMenu(int idx, int member)
        {
            var m = app.NewMenu();
            if (member >= 0)
            {
                var f = openFolder; var a = f.Members[member];
                m.Items.Add(Lang.L("Keep in the dock"), null, delegate { if (app.Dock != null) { var it = DockItem.App(a.Path); it.Name = a.Name; app.Dock.AddItem(it, null); } });
                m.Items.Add(Lang.L("Take out of the folder"), null, delegate
                {
                    f.Members.Remove(a);
                    int at = entries.IndexOf(f);
                    entries.Insert(at + 1, new Entry { App = a });
                    if (f.Members.Count < 2) { entries[at] = new Entry { App = f.Members[0] }; openFolder = null; }
                    list = entries; SaveLayout(); Draw();
                });
            }
            else
            {
                var e = list[idx];
                if (e.IsFolder)
                {
                    m.Items.Add(Lang.L("Rename folder…"), null, delegate
                    {
                        string n = InputBox.Ask(Lang.L("Rename folder"), e.Folder, app.Theme);
                        if (!string.IsNullOrEmpty(n) && n.Trim().Length > 0) { e.Folder = n.Trim().Replace("|", " ").Replace("*", " "); SaveLayout(); Draw(); }
                    });
                    m.Items.Add(Lang.L("Ungroup"), null, delegate
                    {
                        int at = entries.IndexOf(e); entries.RemoveAt(at);
                        entries.InsertRange(at, e.Members.ConvertAll(x => new Entry { App = x }));
                        list = entries; SaveLayout(); Draw();
                    });
                }
                else
                {
                    m.Items.Add(Lang.L("Open"), null, delegate { Start(e.App.Path); });
                    m.Items.Add(Lang.L("Keep in the dock"), null, delegate { if (app.Dock != null) { var it = DockItem.App(e.App.Path); it.Name = e.App.Name; app.Dock.AddItem(it, null); Toast(string.Format(Lang.L("{0} is in the dock"), e.App.Name)); } });
                }
                if (query.Length == 0 && (S.LaunchpadOrder.Length > 0 || S.LaunchpadFolders.Length > 0))
                {
                    m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(Lang.L("Sort A to Z (keep folders)"), null, delegate
                    {
                        entries.Sort((x, y) => string.Compare(x.Name, y.Name, StringComparison.CurrentCultureIgnoreCase));
                        list = entries; SaveLayout(); Draw();
                    });
                }
            }
            keepOpen = true;
            m.Closed += delegate { keepOpen = false; if (!IsDisposed) { Activate(); DockNative.Activate(Handle); } };
            m.Opened += delegate { try { Native.SetWindowPos(m.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); } catch { } };
            m.Show(Cursor.Position);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Escape: if (openFolder != null) { openFolder = null; Draw(); } else if (query.Length > 0) { query = ""; Filter(); } else CloseAnimated(); e.Handled = true; break;
                case Keys.Enter: Launch(sel >= 0 ? sel : (list.Count > 0 && query.Length > 0 ? 0 : -1)); e.Handled = true; break;
                case Keys.Back: if (query.Length > 0) { query = e.Control ? "" : query.Substring(0, query.Length - 1); Filter(); } e.Handled = true; break;
                case Keys.PageDown: GoPage(page + 1); e.Handled = true; break;
                case Keys.PageUp: GoPage(page - 1); e.Handled = true; break;
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                    {
                        if (list.Count == 0 || openFolder != null) break;
                        if (sel < 0) sel = page * PerPage;
                        else
                        {
                            int d = e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : e.KeyCode == Keys.Up ? -Cols : Cols;
                            sel = Math.Max(0, Math.Min(list.Count - 1, sel + d));
                        }
                        int want = sel / PerPage; if (want != page) GoPage(want); else Draw();
                        e.Handled = true;
                    }
                    break;
            }
            if (e.Handled) e.SuppressKeyPress = true;
        }
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (char.IsControl(e.KeyChar)) return;
            query += e.KeyChar; Filter();
        }
        int HitCell(Point p) { foreach (var c in cells) if (c.Key.Contains(p)) return c.Value; return -1; }
        int HitFolder(Point p) { foreach (var c in folderCells) if (c.Key.Contains(p)) return c.Value; return -1; }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && openFolder == null) { downIdx = HitCell(e.Location); downPt = e.Location; }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (downIdx >= 0 && (e.Button & MouseButtons.Left) != 0)
            {
                if (!dragging && (Math.Abs(e.X - downPt.X) > 8 * k || Math.Abs(e.Y - downPt.Y) > 8 * k)) { dragging = true; sel = -1; hot = -1; }
                if (dragging) { UpdateDrag(e.Location); return; }
            }
            if (openFolder != null) { int fh = HitFolder(e.Location); if (fh != folderHot) { folderHot = fh; Draw(); } return; }
            int h = HitCell(e.Location); if (h != hot) { hot = h; Draw(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging) { dragging = false; Drop(); downIdx = -1; dropTarget = -1; overDock = false; Draw(); return; }
            downIdx = -1;
            if (openFolder != null)
            {
                int fm = HitFolder(e.Location);
                if (e.Button == MouseButtons.Right) { if (fm >= 0) CellMenu(-1, fm); return; }
                if (fm >= 0) Start(openFolder.Members[fm].Path);
                else if (!folderPanel.Contains(e.Location)) { openFolder = null; Draw(); }
                return;
            }
            int c = HitCell(e.Location);
            if (e.Button == MouseButtons.Right) { if (c >= 0) CellMenu(c, -1); else CloseAnimated(); return; }
            if (e.Button != MouseButtons.Left) { CloseAnimated(); return; }
            foreach (var d in dots) if (d.Key.Contains(e.Location)) { GoPage(d.Value); return; }
            if (RectangleF.Inflate(PillRect, 8 * k, 8 * k).Contains(e.Location)) return;
            if (c >= 0) Launch(c); else CloseAnimated();
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (openFolder != null || Environment.TickCount - wheelAt < 280) return;
            wheelAt = Environment.TickCount;
            GoPage(page + (e.Delta > 0 ? -1 : 1));
        }

        /// <summary>For screenshots.</summary>
        public void SampleQuery(string q) { query = q ?? ""; Filter(); }
        /// <summary>For screenshots: a folder made of the first apps, opened or not.</summary>
        public void SampleFolder(bool open)
        {
            if (entries.Count < 6) return;
            var f = new Entry { Folder = "Utilities", Members = new List<DesktopItem> { entries[1].App, entries[2].App, entries[3].App, entries[4].App } };
            entries.RemoveRange(1, 4); entries.Insert(1, f); list = entries;
            if (open) openFolder = f;
            Draw();
        }
    }

    // =====================================================================================================
    /// <summary>Mission Control: every open window side by side (live pictures from Windows). Click one to go to it.</summary>
    internal class MissionControlForm : Form
    {
        class Win { public IntPtr H, Thumb; public string Title, Exe; public RectangleF Pic, Cell, CloseBtn; public Rectangle From; public Bitmap Look; public bool Min; public Size Src; public Color Fake; }
        readonly App app; readonly float k;
        readonly List<Win> wins = new List<Win>();
        Bitmap bg;
        int hot = -1, openedAt;
        readonly Timer anim;
        bool closing;

        public MissionControlForm(App app)
        {
            this.app = app; k = app.DpiScale;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; KeyPreview = true;
            Text = "Mission Control"; DoubleBuffered = true; BackColor = Color.Black;
            Bounds = MacUI.ScreenNow(app);
            anim = new Timer { Interval = 15 };
            anim.Tick += delegate
            {
                if (closingAt != 0)
                {
                    float c = CloseT;
                    if (!IsDisposed) Opacity = Math.Max(0.0, 1.0 - c);
                    PlaceThumbs();
                    if (c >= 1f) { anim.Stop(); var go = goTo; Close(); if (go != IntPtr.Zero) DockNative.Activate(go); }
                    return;
                }
                float t = T;
                Opacity = Math.Min(1.0, 0.05 + t * 0.95);
                PlaceThumbs();
                if (t >= 1f) anim.Stop();
            };
            Deactivate += delegate { if (!app.Preview && Environment.TickCount - openedAt > 200) CloseAnimated(IntPtr.Zero); };
            FormClosing += delegate { closing = true; foreach (var w in wins) DockNative.ThumbStop(w.Thumb); };
            FormClosed += delegate { anim.Dispose(); if (bg != null) bg.Dispose(); };
        }
        float T { get { return app.Preview ? 1f : Math.Min(1f, (Environment.TickCount - openedAt) / 260f); } }
        int closingAt; IntPtr goTo;
        const float CloseMs = 220f;
        float CloseT { get { return closingAt == 0 ? 0f : Math.Min(1f, (Environment.TickCount - closingAt) / CloseMs); } }
        /// <summary>Every window flies back to where it really is while the background fades away; then the one
        /// you picked (if any) comes to the front.</summary>
        public void CloseAnimated(IntPtr pick)
        {
            if (closingAt != 0 || IsDisposed) return;
            if (app.Preview || !Visible) { Close(); if (pick != IntPtr.Zero) DockNative.Activate(pick); return; }
            goTo = pick; hot = -1;
            closingAt = Environment.TickCount; if (closingAt == 0) closingAt = 1;
            Invalidate();
            anim.Start();
        }

        public void Open()
        {
            openedAt = Environment.TickCount;
            using (var shot = MacUI.Behind(app, Bounds))
            using (var fr = MacUI.Frost(shot, 22))
            {
                bg = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bg)) { g.DrawImageUnscaled(fr, 0, 0); using (var b = new SolidBrush(Color.FromArgb(110, 10, 10, 16))) g.FillRectangle(b, 0, 0, Width, Height); }
            }
            if (!IsHandleCreated) CreateHandle();
            Collect();
            Layout2();
            if (!app.Preview)
            {
                Opacity = 0.05;
                Show(); Activate(); DockNative.Activate(Handle);
                foreach (var w in wins) if (!w.Min) { w.Thumb = DockNative.ThumbStart(Handle, w.H); if (w.Thumb != IntPtr.Zero) { var s = DockNative.ThumbSource(w.Thumb); if (s.Width > 0) w.Src = s; } }
                Layout2();
                PlaceThumbs(); anim.Start();
            }
            Invalidate();
        }

        void Collect()
        {
            wins.Clear();
            if (app.Preview)
            {
                string[][] fake = { new[] { "Browser", "Weekend trip ideas" }, new[] { "Music", "Now playing" }, new[] { "Notes", "Shopping list" }, new[] { "File Explorer", "Documents" }, new[] { "Mail", "Inbox" }, new[] { "Photos", "Summer 2026" } };
                Color[] cols = { Color.FromArgb(70, 120, 220), Color.FromArgb(230, 70, 110), Color.FromArgb(240, 190, 60), Color.FromArgb(70, 170, 220), Color.FromArgb(60, 140, 240), Color.FromArgb(120, 200, 120) };
                Size[] sizes = { new Size(1400, 900), new Size(1000, 700), new Size(800, 900), new Size(1200, 760), new Size(1300, 850), new Size(1100, 800) };
                for (int i = 0; i < fake.Length; i++) wins.Add(new Win { Title = fake[i][1], Exe = fake[i][0], Src = sizes[i], Fake = cols[i], From = new Rectangle(200 + i * 60, 120 + i * 40, sizes[i].Width / 2, sizes[i].Height / 2) });
                return;
            }
            int me = Process.GetCurrentProcess().Id;
            foreach (var h in DockNative.AppWindows())
            {
                if (h == Handle || DockNative.ProcessId(h) == me) continue;
                var w = new Win { H = h, Title = DockNative.Title(h), Exe = DockNative.ExeOf(h), Min = DockNative.IsIconic(h) };
                var b = DockNative.Bounds(h);
                w.From = new Rectangle(b.X - Left, b.Y - Top, b.Width, b.Height);
                var shot = w.Min ? WindowShots.Get(h) : null;
                w.Src = shot != null ? shot.Size : w.Min || b.Width < 50 ? new Size(1200, 780) : b.Size;
                w.Look = MacUI.Look(app, w.Exe, null);
                wins.Add(w);
                if (wins.Count >= 30) break;
            }
        }

        /// <summary>A grid that makes the windows as big as possible.</summary>
        void Layout2()
        {
            int n = wins.Count; if (n == 0) return;
            var area = new RectangleF(60 * k, 80 * k, Width - 120 * k, Height - 150 * k);
            float label = 34 * k, gap = 28 * k;
            int bestCols = 1; float best = 0;
            for (int c = 1; c <= n; c++)
            {
                int r = (n + c - 1) / c;
                float cw = area.Width / c - gap, ch = area.Height / r - gap - label;
                float s = Math.Min(cw / 16f, ch / 10f);
                if (s > best) { best = s; bestCols = c; }
            }
            int cols = bestCols, rows = (n + cols - 1) / cols;
            float cellW = area.Width / cols, cellH = area.Height / rows;
            for (int i = 0; i < n; i++)
            {
                int row = i / cols, col = i % cols;
                int inRow = row == rows - 1 ? n - row * cols : cols;
                float rowX = area.X + (area.Width - inRow * cellW) / 2;
                var cell = new RectangleF(rowX + col * cellW, area.Y + row * cellH, cellW, cellH);
                var w = wins[i];
                float maxW = cell.Width - gap, maxH = cell.Height - gap - label;
                float sc = Math.Min(0.85f, Math.Min(maxW / Math.Max(1, w.Src.Width), maxH / Math.Max(1, w.Src.Height)));
                float pw = w.Src.Width * sc, ph = w.Src.Height * sc;
                w.Cell = cell;
                w.Pic = new RectangleF(cell.X + (cell.Width - pw) / 2, cell.Y + gap / 2 + (maxH - ph) / 2, pw, ph);
                w.CloseBtn = new RectangleF(w.Pic.X - 11 * k, w.Pic.Y - 11 * k, 22 * k, 22 * k);
            }
        }

        RectangleF Now(Win w)
        {
            float t = T, e = 1 - (float)Math.Pow(1 - t, 3);
            if (closingAt != 0)
            {
                float c = CloseT; e = 1f - c * c * (3 - 2 * c);   // smooth back to where it lives
            }
            if (e >= 1f || w.From.Width < 10) return w.Pic;
            return new RectangleF(w.From.X + (w.Pic.X - w.From.X) * e, w.From.Y + (w.Pic.Y - w.From.Y) * e, w.From.Width + (w.Pic.Width - w.From.Width) * e, w.From.Height + (w.Pic.Height - w.From.Height) * e);
        }
        void PlaceThumbs()
        {
            if (closing) return;
            byte a = (byte)(closingAt != 0 ? 255 * Math.Max(0.15f, 1f - CloseT * 0.85f) : 255 * Math.Min(1f, 0.3f + T));
            foreach (var w in wins) if (w.Thumb != IntPtr.Zero) DockNative.ThumbPlace(w.Thumb, Rectangle.Round(Now(w)), true, w.H == goTo && closingAt != 0 ? (byte)255 : a);
            if (T >= 1f && closingAt == 0) Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { Paint2(e.Graphics); }
        void Paint2(Graphics g)
        {
            Gfx.Setup(g);
            if (bg != null) g.DrawImageUnscaled(bg, 0, 0);
            var tf = Gfx.F("Segoe UI", 12.5f * k, FontStyle.Regular);
            if (wins.Count == 0)
            {
                using (var b = new SolidBrush(Color.FromArgb(210, 255, 255, 255))) g.DrawString(Lang.L("No open windows"), Gfx.F("Segoe UI", 20 * k, FontStyle.Regular), b, new RectangleF(0, 0, Width, Height), Gfx.Center);
                return;
            }
            bool settled = T >= 1f && closingAt == 0;
            if (closingAt != 0) return;
            for (int i = 0; i < wins.Count; i++)
            {
                var w = wins[i]; var r = w.Pic;
                if (settled || app.Preview)
                {
                    LiquidSurface.Shadow(g, r, 10 * k, k);
                    if (i == hot) using (var p = Gfx.Round(RectangleF.Inflate(r, 5 * k, 5 * k), 14 * k)) using (var pen = new Pen(Color.FromArgb(255, 10, 132, 255), 3.5f * k)) g.DrawPath(pen, p);
                    if (w.Thumb == IntPtr.Zero) Card(g, w, r);
                }
                // the name under it, with the app's icon
                float iy = r.Bottom + 10 * k, isz = 22 * k;
                var name = w.Title ?? "";
                var sz = g.MeasureString(name, tf);
                float tw = Math.Min(sz.Width, w.Cell.Width - 60 * k), x0 = r.X + r.Width / 2 - (tw + isz + 8 * k) / 2;
                if (w.Look != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; MacUI.DrawLook(g, w.Look, true, new RectangleF(x0, iy, isz, isz)); }
                else Gfx.FillRound(g, Color.FromArgb(200, w.Fake.IsEmpty ? Color.Gray : w.Fake), new RectangleF(x0, iy, isz, isz), 6 * k);
                var lr = new RectangleF(x0 + isz + 8 * k, iy, tw + 4 * k, isz);
                using (var b = new SolidBrush(Color.FromArgb(i == hot ? 255 : 215, 255, 255, 255))) g.DrawString(name, tf, b, lr, new StringFormat(Gfx.Left) { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
                if (i == hot && settled)
                {
                    using (var b = new SolidBrush(Color.FromArgb(235, 60, 60, 66))) g.FillEllipse(b, w.CloseBtn);
                    using (var pen = new Pen(Color.White, 1.8f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    { var c = w.CloseBtn; float q = c.Width * 0.3f; g.DrawLine(pen, c.X + q, c.Y + q, c.Right - q, c.Bottom - q); g.DrawLine(pen, c.Right - q, c.Y + q, c.X + q, c.Bottom - q); }
                }
            }
            using (var b = new SolidBrush(Color.FromArgb(150, 255, 255, 255))) g.DrawString(Lang.L("Mission Control") + "   ·   " + Lang.L("Esc to go back"), Gfx.F("Segoe UI", 11 * k, FontStyle.Regular), b, new RectangleF(0, 26 * k, Width, 24 * k), Gfx.Center);
        }

        /// <summary>A window Windows can't show live (minimized, or a screenshot): its icon on glass, or a sketch of a window.</summary>
        void Card(Graphics g, Win w, RectangleF r)
        {
            float rad = 10 * k;
            if (!w.Fake.IsEmpty)
            {
                using (var p = Gfx.Round(r, rad)) using (var b = new SolidBrush(Color.FromArgb(250, 246, 246, 248))) g.FillPath(b, p);
                var head = new RectangleF(r.X, r.Y, r.Width, Math.Max(18 * k, r.Height * 0.09f));
                using (var p = Gfx.Round(head, rad)) using (var b = new SolidBrush(Color.FromArgb(255, 232, 232, 236))) g.FillPath(b, p);
                Color[] lights = { Color.FromArgb(255, 95, 87), Color.FromArgb(255, 189, 46), Color.FromArgb(40, 200, 64) };
                for (int i = 0; i < 3; i++) using (var b = new SolidBrush(lights[i])) g.FillEllipse(b, head.X + 10 * k + i * 16 * k, head.Y + head.Height / 2 - 5 * k, 10 * k, 10 * k);
                var body = new RectangleF(r.X + r.Width * 0.06f, head.Bottom + r.Height * 0.06f, r.Width * 0.88f, r.Height * 0.36f);
                using (var lg = new LinearGradientBrush(body, w.Fake, Color.FromArgb(255, Math.Min(255, w.Fake.R + 60), Math.Min(255, w.Fake.G + 60), Math.Min(255, w.Fake.B + 60)), 30f)) using (var p = Gfx.Round(body, 8 * k)) g.FillPath(lg, p);
                for (int i = 0; i < 4; i++)
                    Gfx.FillRound(g, Color.FromArgb(40, 0, 0, 0), new RectangleF(body.X, body.Bottom + 12 * k + i * r.Height * 0.09f, body.Width * (i % 2 == 0 ? 0.9f : 0.6f), Math.Max(4, r.Height * 0.035f)), 3 * k);
                return;
            }
            var shot = w.H != IntPtr.Zero ? WindowShots.Get(w.H) : null;
            if (shot != null)
            {
                // the last picture GlassDesk kept of it before it was minimized
                var st = g.Save();
                using (var p = Gfx.Round(r, rad)) { g.SetClip(p, CombineMode.Intersect); g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(shot, r); }
                g.Restore(st);
                return;
            }
            using (var p = Gfx.Round(r, rad)) using (var b = new SolidBrush(Color.FromArgb(120, 255, 255, 255))) g.FillPath(b, p);
            float s = Math.Min(r.Width, r.Height) * 0.4f;
            if (w.Look != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; MacUI.DrawLook(g, w.Look, true, new RectangleF(r.X + (r.Width - s) / 2, r.Y + (r.Height - s) / 2, s, s)); }
        }

        int Hit(Point p) { for (int i = 0; i < wins.Count; i++) { var w = wins[i]; if (RectangleF.Inflate(w.Pic, 6 * k, 6 * k).Contains(p) || w.CloseBtn.Contains(p) || new RectangleF(w.Pic.X, w.Pic.Bottom, w.Pic.Width, 40 * k).Contains(p)) return i; } return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = Hit(e.Location); if (h != hot) { hot = h; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (closingAt != 0) return;
            int i = Hit(e.Location);
            if (i < 0 || e.Button != MouseButtons.Left) { CloseAnimated(IntPtr.Zero); return; }
            var w = wins[i];
            if (w.CloseBtn.Contains(e.Location))
            {
                DockNative.ThumbStop(w.Thumb); DockNative.CloseWindow(w.H); wins.RemoveAt(i); hot = -1;
                Layout2(); PlaceThumbs(); Invalidate();
                return;
            }
            CloseAnimated(w.H);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (closingAt != 0) return;
            if (e.KeyCode == Keys.Escape) { CloseAnimated(IntPtr.Zero); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter && hot >= 0 && hot < wins.Count) { CloseAnimated(wins[hot].H); }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Tab) { hot = wins.Count == 0 ? -1 : (hot + 1) % wins.Count; Invalidate(); }
            else if (e.KeyCode == Keys.Left) { hot = wins.Count == 0 ? -1 : (hot - 1 + wins.Count) % wins.Count; Invalidate(); }
        }

        public Bitmap Render()
        {
            var b = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b)) Paint2(g);
            return b;
        }
        public void SampleHot(int i) { hot = i; }
    }

    // =====================================================================================================
    /// <summary>Hot corners: push the mouse into a corner of the screen to open something.</summary>
    internal class HotCorners
    {
        readonly App app;
        readonly Timer t;
        int corner = -1, since; bool fired;
        public static readonly string[][] Actions =
        {
            new[] { "none", "Nothing" }, new[] { "mission", "Mission Control" }, new[] { "launchpad", "Launchpad" }, new[] { "spotlight", "Spotlight" },
            new[] { "desktop", "Show desktop" }, new[] { "widgets", "Widgets" }, new[] { "control", "Control Center" },
        };
        public static readonly string[] CornerNames = { "Top left", "Top right", "Bottom left", "Bottom right" };

        public HotCorners(App app) { this.app = app; t = new Timer { Interval = 90 }; t.Tick += delegate { Tick(); }; }
        public static string[] Get(Settings S)
        {
            var p = (S.HotCorners ?? "").Split(',');
            var r = new string[4];
            for (int i = 0; i < 4; i++) r[i] = i < p.Length && p[i].Trim().Length > 0 ? p[i].Trim() : "none";
            return r;
        }
        public static void Set(Settings S, int corner, string action) { var r = Get(S); r[corner] = action; S.HotCorners = string.Join(",", r); S.Save(); }
        public static string NameOf(string action) { foreach (var a in Actions) if (a[0] == action) return a[1]; return "Nothing"; }

        public void Apply()
        {
            bool any = false; foreach (var a in Get(app.Settings)) if (a != "none") any = true;
            t.Enabled = any && Native.IsWindows && !app.Preview;
        }
        public void Stop() { t.Stop(); t.Dispose(); }

        void Tick()
        {
            try
            {
                var p = Cursor.Position;
                var s = Screen.FromPoint(p).Bounds;
                const int e = 1;
                int c = -1;
                bool left = p.X <= s.Left + e, right = p.X >= s.Right - 1 - e, top = p.Y <= s.Top + e, bottom = p.Y >= s.Bottom - 1 - e;
                if (top && left) c = 0; else if (top && right) c = 1; else if (bottom && left) c = 2; else if (bottom && right) c = 3;
                if (c != corner) { corner = c; since = Environment.TickCount; fired = false; return; }
                if (c < 0 || fired || Environment.TickCount - since < 150) return;
                if (Control.MouseButtons != MouseButtons.None) return;   // dragging something into the corner
                fired = true;
                if (Native.FullScreenAppRunning() || DockNative.FullscreenInFront()) return;   // games and videos: never
                Run(app, Get(app.Settings)[c]);
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        public static void Run(App app, string what)
        {
            switch (what)
            {
                case "mission": app.ShowMissionControl(); break;
                case "launchpad": app.ShowLaunchpad(); break;
                case "spotlight": app.ShowSpotlight(); break;
                case "desktop": MacUI.ShowDesktop(); break;
                case "widgets": app.ShowWidgetPanel(); break;
                case "control": app.ShowControlCenter(); break;
            }
        }
    }

    // =====================================================================================================
    /// <summary>Control Center: glass tiles under the top bar for Wi-Fi, Bluetooth, dark mode, keep awake, focus,
    /// a screenshot, brightness and sound sliders and what's playing.</summary>
    internal class ControlCenterForm : MacLayer
    {
        class Part { public string Id; public RectangleF R; public float Rad; public LiquidSurface Glass; }
        readonly List<Part> parts = new List<Part>();
        readonly List<KeyValuePair<RectangleF, Action>> spots = new List<KeyValuePair<RectangleF, Action>>();
        int wifi = -1, bt = -1, bright = -1; float vol = -1; bool isDark, muted;
        string dragging; int setAt; int hotSpot = -1;
        readonly Timer live;
        protected override bool BlurBehind { get { return true; } }
        protected override void BlurShape(List<RectangleF> rects, List<float> radii) { foreach (var p in parts) { rects.Add(p.R); radii.Add(p.Rad); } }
        bool ClearTiles { get { return ClearLook; } }

        public ControlCenterForm(App app) : base(app)
        {
            Text = "Control Center"; BackMargin = 30;
            float w = 330 * k, pad = 0, gap = 10 * k;
            float x = 0, y = 0;
            Func<string, float, float, float, float, Part> add = (id, px, py, pw, ph) => { var p = new Part { Id = id, R = new RectangleF(px, py, pw, ph), Rad = Math.Min(22 * k, ph / 2) }; parts.Add(p); return p; };
            float half = (w - gap) / 2, small = 58 * k;
            add("net", x, y, half, small * 2 + gap);
            add("dark", x + half + gap, y, half, small);
            add("awake", x + half + gap, y + small + gap, half, small);
            y += small * 2 + gap * 2;
            add("focus", x, y, half, small);
            add("shot", x + half + gap, y, half, small);
            y += small + gap;
            add("display", x, y, w, 66 * k); y += 66 * k + gap;
            add("sound", x, y, w, 66 * k); y += 66 * k + gap;
            add("music", x, y, w, 72 * k); y += 72 * k;
            var scr = MacUI.ScreenNow(app);
            int top = MacUI.BarBottom(app, scr) + (int)(8 * k);
            Bounds = new Rectangle(scr.Right - (int)(w + pad) - (int)(10 * k), top, (int)w, (int)y + 2);
            live = new Timer { Interval = 1500 }; live.Tick += delegate { ReadQuick(); };
        }
        protected override void Closed2() { live.Dispose(); }
        protected override Point Shift { get { return new Point(0, (int)(-(1 - Vis) * 14 * k)); } }

        protected override float ScaleFrom { get { return 0.86f; } }
        protected override PointF Anchor { get { return new PointF(Width - 40 * k, 0); } }   // grows out of the switches icon

        protected override void Prepare()
        {
            foreach (var p in parts) p.Glass = Make(p.R, p.Rad, 0.45f);
            float avg = 0; int n = 0; foreach (var p in parts) if (p.Glass != null && p.Glass.Image != null) { avg += p.Glass.Brightness; n++; }
            dark = n == 0 || avg / n < 0.6f;
            if (ClearTiles) dark = app.Theme.Dark;
            if (app.Preview) { isDark = true; wifi = 1; bt = 1; bright = 72; vol = 0.6f; return; }
            try { isDark = DarkMode.IsDark(); } catch { }
            bright = -2;   // reading
            var t = new Thread(() =>
            {
                int w2 = -1, b2 = -1, br = -1;
                try { Radios.Read(out w2, out b2); } catch { }
                try { br = Brightness.Get(); } catch { }
                try { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(delegate { wifi = w2; bt = b2; bright = br; Draw(); })); } catch { }
            }) { IsBackground = true };
            t.Start();
            ReadQuick();
            live.Start();
        }
        bool reading;
        /// <summary>Sound and music are read on another thread: a busy sound driver must never freeze GlassDesk.</summary>
        void ReadQuick()
        {
            if (app.Preview || reading) return;
            reading = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                float v = -1; bool mu = false;
                try { v = Sound.Get(out mu); } catch { }
                try { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(delegate { vol = v; muted = mu; reading = false; try { DockTiles.Music.Need(app); } catch { } Draw(); })); else reading = false; } catch { reading = false; }
            });
        }

        protected override void Paint(Graphics g)
        {
            spots.Clear();
            foreach (var p in parts)
            {
                if (ClearTiles) GlassBehind.Paint(g, p.R, p.Rad, dark, k, 0);
                else Glass(g, p.Glass, p.R, p.Rad, 78);
                switch (p.Id)
                {
                    case "net":
                        {
                            float rh = (p.R.Height - 20 * k) / 2;
                            Toggle(g, new RectangleF(p.R.X + 10 * k, p.R.Y + 10 * k, p.R.Width - 20 * k, rh), "wifi", Lang.L("Wi-Fi"), wifi, () => Radio(1), () => MacUI.Start("ms-availablenetworks:"));
                            Toggle(g, new RectangleF(p.R.X + 10 * k, p.R.Y + 10 * k + rh, p.R.Width - 20 * k, rh), "bt", Lang.L("Bluetooth"), bt, () => Radio(3), () => MacUI.Start("ms-settings:bluetooth"));
                        }
                        break;
                    case "dark": Toggle(g, Inner(p), "dark", Lang.L("Dark mode"), isDark ? 1 : 0, () => { isDark = !isDark; bool want = isDark; Draw(); ThreadPool.QueueUserWorkItem(delegate { try { DarkMode.Set(want); } catch { } }); }, null); break;
                    case "awake": Toggle(g, Inner(p), "cup", Lang.L("Keep awake"), MacUI.Awake ? 1 : 0, () => { MacUI.SetAwake(!MacUI.Awake); Draw(); }, null); break;
                    case "focus": Toggle(g, Inner(p), "moon", Lang.L("Focus"), -3, () => { Close(); MacUI.Start(Native.WinBuild >= 22000 ? "ms-settings:quiethours" : "ms-settings:quiethours"); }, null); break;
                    case "shot": Toggle(g, Inner(p), "shot", Lang.L("Screenshot"), -3, () => { Close(); MacUI.Start("ms-screenclip:"); }, null); break;
                    case "display": Slider(g, p.R, "display", Lang.L("Display"), "sun", bright < 0 ? -1 : bright / 100f); break;
                    case "sound": Slider(g, p.R, "sound", Lang.L("Sound"), "speaker", vol); break;
                    case "music": Music(g, p.R); break;
                }
            }
        }
        RectangleF Inner(Part p) { return new RectangleF(p.R.X + 10 * k, p.R.Y, p.R.Width - 20 * k, p.R.Height); }

        void Radio(int kind)
        {
            int cur = kind == 1 ? wifi : bt;
            if (cur < 0 || app.Preview) { MacUI.Start(kind == 1 ? "ms-availablenetworks:" : "ms-settings:bluetooth"); return; }
            bool want = cur != 1;
            if (kind == 1) wifi = want ? 1 : 0; else bt = want ? 1 : 0;
            Draw();
            var t = new Thread(() =>
            {
                bool ok = false; try { ok = Radios.Set(kind, want); } catch { }
                if (!ok) try { BeginInvoke(new Action(delegate { if (kind == 1) wifi = cur; else bt = cur; Draw(); MacUI.Start(kind == 1 ? "ms-availablenetworks:" : "ms-settings:bluetooth"); })); } catch { }
            }) { IsBackground = true };
            t.Start();
        }

        /// <summary>A round icon (blue when on) and its name. state: 1 on, 0 off, -1 unknown, -3 a button.</summary>
        void Toggle(Graphics g, RectangleF r, string glyph, string name, int state, Action click, Action open)
        {
            float d = 34 * k;
            var c = new RectangleF(r.X, r.Y + (r.Height - d) / 2, d, d);
            bool on = state == 1;
            int si = spots.Count;
            using (var b = new SolidBrush(on ? Blue : Color.FromArgb(dark ? 50 : 40, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0))) g.FillEllipse(b, c);
            if (hotSpot == si) using (var b = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillEllipse(b, c);
            MacUI.Glyph(g, glyph, RectangleF.Inflate(c, -2 * k, -2 * k), on ? Color.White : Ink, k);
            spots.Add(new KeyValuePair<RectangleF, Action>(RectangleF.Inflate(c, 4 * k, 4 * k), click));
            float tx = c.Right + 9 * k;
            var tr = new RectangleF(tx, r.Y, r.Right - tx, r.Height);
            string sub = state == 1 ? Lang.L("On") : state == 0 ? Lang.L("Off") : state == -1 ? "" : null;
            var ft = Gfx.F("Segoe UI Semibold", 11.5f * k, FontStyle.Bold);
            if (string.IsNullOrEmpty(sub)) using (var b = new SolidBrush(Ink)) g.DrawString(name, ft, b, tr, new StringFormat(Gfx.Left) { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
            else
            {
                using (var b = new SolidBrush(Ink)) g.DrawString(name, ft, b, new RectangleF(tx, r.Y + r.Height / 2 - 17 * k, tr.Width, 18 * k), new StringFormat(Gfx.Left) { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
                using (var b = new SolidBrush(Sub)) g.DrawString(sub, Gfx.F("Segoe UI", 10.5f * k, FontStyle.Regular), b, new RectangleF(tx, r.Y + r.Height / 2, tr.Width, 16 * k), Gfx.Left);
            }
            spots.Add(new KeyValuePair<RectangleF, Action>(tr, open ?? click));
        }

        RectangleF Track(RectangleF r) { return new RectangleF(r.X + 14 * k, r.Y + 34 * k, r.Width - 28 * k, 22 * k); }
        void Slider(Graphics g, RectangleF r, string id, string name, string glyph, float v)
        {
            using (var b = new SolidBrush(Ink)) g.DrawString(name, Gfx.F("Segoe UI Semibold", 11.5f * k, FontStyle.Bold), b, new PointF(r.X + 14 * k, r.Y + 9 * k));
            var t = Track(r);
            Gfx.FillRound(g, Color.FromArgb(dark ? 55 : 45, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0), t, t.Height / 2);
            if (v < 0)
            {
                using (var b = new SolidBrush(Sub)) g.DrawString(bright == -2 && id == "display" ? "…" : Lang.L("Not available on this screen"), Gfx.F("Segoe UI", 10.5f * k, FontStyle.Regular), b, t, Gfx.Center);
                return;
            }
            float fw = Math.Max(t.Height, t.Width * Math.Max(0, Math.Min(1, v)));
            Gfx.FillRound(g, Color.FromArgb(245, 255, 255, 255), new RectangleF(t.X, t.Y, fw, t.Height), t.Height / 2);
            MacUI.Glyph(g, glyph, new RectangleF(t.X + 2 * k, t.Y, t.Height, t.Height), Color.FromArgb(170, 40, 40, 46), k);
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, t.X + fw - t.Height, t.Y, t.Height, t.Height);
            using (var pen = new Pen(Color.FromArgb(40, 0, 0, 0), 1f)) g.DrawEllipse(pen, t.X + fw - t.Height, t.Y, t.Height, t.Height);
        }

        void Music(Graphics g, RectangleF r)
        {
            var m = DockTiles.Music;
            bool has = m.Has || app.Preview;
            string title = app.Preview ? "Weekend Drive" : m.Title, artist = app.Preview ? "GlassDesk Radio" : m.Artist;
            bool playing = app.Preview || m.Playing;
            var art = new RectangleF(r.X + 12 * k, r.Y + (r.Height - 48 * k) / 2, 48 * k, 48 * k);
            if (m.Cover != null && !app.Preview) { using (var p = Gfx.Round(art, 10 * k)) { var st = g.Save(); g.SetClip(p, CombineMode.Intersect); g.DrawImage(m.Cover, art); g.Restore(st); } }
            else { using (var p = Gfx.Round(art, 10 * k)) using (var lg = new LinearGradientBrush(art, Color.FromArgb(255, 255, 90, 120), Color.FromArgb(255, 160, 80, 255), 45f)) g.FillPath(lg, p); MacUI.Glyph(g, "note", art, Color.White, k); }
            float tx = art.Right + 12 * k, bw = 30 * k, right = r.Right - 12 * k - 3 * bw;
            using (var b = new SolidBrush(Ink)) g.DrawString(has ? title : Lang.L("Not playing"), Gfx.F("Segoe UI Semibold", 11.5f * k, FontStyle.Bold), b, new RectangleF(tx, r.Y + r.Height / 2 - 18 * k, right - tx, 18 * k), new StringFormat(Gfx.Left) { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
            if (has) using (var b = new SolidBrush(Sub)) g.DrawString(artist, Gfx.F("Segoe UI", 10.5f * k, FontStyle.Regular), b, new RectangleF(tx, r.Y + r.Height / 2 + 1 * k, right - tx, 16 * k), new StringFormat(Gfx.Left) { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
            string[] btn = { "prev", playing ? "pause" : "play", "next" };
            byte[] keys = { 0xB1, 0xB3, 0xB0 };
            for (int i = 0; i < 3; i++)
            {
                var br = new RectangleF(right + i * bw, r.Y + (r.Height - bw) / 2, bw, bw);
                if (hotSpot == spots.Count) using (var b = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillEllipse(b, br);
                MacUI.Glyph(g, btn[i], RectangleF.Inflate(br, -3 * k, -3 * k), Ink, k);
                byte key = keys[i];
                spots.Add(new KeyValuePair<RectangleF, Action>(br, () => { MusicWidget.Key(key); if (key == 0xB3) DockTiles.Music.Toggled(); Draw(); }));
            }
        }

        Part SliderAt(Point p) { foreach (var x in parts) if ((x.Id == "display" || x.Id == "sound") && RectangleF.Inflate(Track(x.R), 4 * k, 10 * k).Contains(p)) return x; return null; }
        void SetSlider(string id, float x)
        {
            var p = parts.Find(q => q.Id == id); var t = Track(p.R);
            float v = Math.Max(0, Math.Min(1, (x - t.X) / t.Width));
            if (id == "sound") { vol = v; bool unmute = muted && v > 0; muted = muted && !unmute; if (!app.Preview) ThreadPool.QueueUserWorkItem(delegate { try { Sound.Set(v); if (unmute) Sound.SetMute(false); } catch { } }); }
            else if (bright >= 0)
            {
                bright = (int)Math.Round(v * 100);
                if (Environment.TickCount - setAt > 60 || dragging == null) { setAt = Environment.TickCount; int b2 = bright; ThreadPool.QueueUserWorkItem(delegate { try { Brightness.Set(b2); } catch { } }); }
            }
            Draw();
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var s = SliderAt(e.Location);
            if (s != null && e.Button == MouseButtons.Left) { dragging = s.Id; Capture = true; SetSlider(s.Id, e.X); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging != null) { SetSlider(dragging, e.X); return; }
            int h = -1; for (int i = 0; i < spots.Count; i++) if (spots[i].Key.Contains(e.Location)) { h = i; break; }
            if (h != hotSpot) { hotSpot = h; Draw(); }
            Cursor = h >= 0 || SliderAt(e.Location) != null ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging != null) { string d = dragging; dragging = null; Capture = false; if (d == "display" && bright >= 0) { int b2 = bright; ThreadPool.QueueUserWorkItem(delegate { try { Brightness.Set(b2); } catch { } }); } return; }
            if (e.Button != MouseButtons.Left) return;
            foreach (var s in spots) if (s.Key.Contains(e.Location)) { s.Value(); return; }
        }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Escape) CloseAnimated(); }
    }

    // =====================================================================================================
    /// <summary>The widget panel: a tall glass sheet that slides in from the right with your widgets in it
    /// (like the Notification Center's widgets on a Mac). Click the clock in the top bar to open it.</summary>
    internal class WidgetPanelForm : MacLayer
    {
        LiquidSurface sheet;
        readonly Timer live;
        readonly List<KeyValuePair<RectangleF, GlassWindow>> placed = new List<KeyValuePair<RectangleF, GlassWindow>>();
        readonly Dictionary<GlassWindow, KeyValuePair<Rectangle, float>> map = new Dictionary<GlassWindow, KeyValuePair<Rectangle, float>>();
        float scroll, contentH;
        RectangleF editBtn;
        bool editHot;

        public WidgetPanelForm(App app) : base(app)
        {
            Text = "Widgets"; BackMargin = 30; AnimMs = 260;
            var scr = MacUI.ScreenNow(app);
            int top = MacUI.BarBottom(app, scr) + (int)(8 * k);
            int w = (int)(372 * k), h = scr.Bottom - top - (int)(12 * k);
            if (!app.Preview) { var wa = Screen.FromPoint(Cursor.Position).WorkingArea; h = Math.Min(h, wa.Bottom - top - (int)(12 * k)); }
            Bounds = new Rectangle(scr.Right - w - (int)(10 * k), top, w, Math.Max((int)(300 * k), h));
            live = new Timer { Interval = 2000 }; live.Tick += delegate { Draw(); };
        }
        protected override void Closed2() { live.Dispose(); }
        protected override Point Shift { get { return new Point((int)((1 - Vis) * 70 * k), 0); } }
        protected override bool BlurBehind { get { return true; } }

        protected override void Prepare()
        {
            sheet = new LiquidSurface { Bend = 0.18f };
            Make(sheet, new RectangleF(0, 0, Width, Height), 26 * k, 0.3f);
            dark = app.Theme.Dark;   // the widgets draw in the app's theme, so the panel does too
            if (!app.Preview) live.Start();
        }

        List<GlassWindow> Chosen()
        {
            var l = new List<GlassWindow>();
            foreach (var id in app.Settings.WidgetPanelShows.Split(','))
            {
                var w = app.Windows.Find(x => x.Id == id.Trim());
                if (w != null) l.Add(w);
            }
            return l;
        }

        protected override void Paint(Graphics g)
        {
            var all = new RectangleF(0, 0, Width, Height);
            float rad = 26 * k;
            if (ClearLook) GlassBehind.Paint(g, all, rad, dark, k, 15);   // Windows blurs what's behind; a see-through tint on top
            else
            {
                LiquidSurface.Shadow(g, all, rad, k);
                if (sheet != null && sheet.Image != null) using (var clip = Gfx.Round(all, rad)) { var st0 = g.Save(); g.SetClip(clip, CombineMode.Intersect); sheet.Draw(g, all, rad); g.Restore(st0); }
                using (var p = Gfx.Round(all, rad)) using (var b = new SolidBrush(dark ? Color.FromArgb(120, 22, 22, 28) : Color.FromArgb(150, 250, 248, 246))) g.FillPath(b, p);
                LiquidSurface.Rim(g, all, rad, dark, k);
            }

            float pad = 16 * k;
            // the date, big, at the top
            using (var b = new SolidBrush(Ink)) g.DrawString(app.Now.ToString("dddd", CultureInfo.CurrentCulture), Gfx.F("Segoe UI Semibold", 20 * k, FontStyle.Bold), b, new PointF(pad, 14 * k));
            using (var b = new SolidBrush(Sub)) g.DrawString(app.Now.ToString("d MMMM", CultureInfo.CurrentCulture), Gfx.F("Segoe UI", 13 * k, FontStyle.Regular), b, new PointF(pad + 1 * k, 46 * k));
            float top = 82 * k, bottom = Height - 54 * k;

            placed.Clear(); map.Clear();
            var st = g.Save();
            g.SetClip(new RectangleF(0, top - 4 * k, Width, bottom - top + 8 * k));
            float y = top - scroll, maxW = Width - 2 * pad;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            foreach (var w in Chosen())
            {
                Rectangle pnl;
                // only widgets that are set up on the desktop: drawing one that never was would have to move it first
                if (!w.IsHandleCreated || w.IsDisposed || !w.HasPanel) continue;
                try
                {
                    using (var bmp = w.RenderContent(out pnl))
                    {
                        if (pnl.Width < 10 || pnl.Height < 10) continue;
                        float s = Math.Min(1.15f, maxW / pnl.Width);
                        float dw = pnl.Width * s, dh = pnl.Height * s;
                        var card = new RectangleF(pad, y, maxW, dh + 16 * k);
                        if (card.Bottom > top - 20 * k && card.Y < bottom + 20 * k)
                        {
                            Gfx.FillRound(g, dark ? Color.FromArgb(120, 16, 16, 22) : Color.FromArgb(150, 255, 255, 255), card, 20 * k);
                            using (var pth = Gfx.Round(card, 20 * k)) using (var pen = new Pen(Color.FromArgb(dark ? 36 : 60, 255, 255, 255), 1f)) g.DrawPath(pen, pth);
                            var dst = new RectangleF(card.X + (card.Width - dw) / 2, card.Y + 8 * k, dw, dh);
                            g.DrawImage(bmp, dst, pnl, GraphicsUnit.Pixel);
                            placed.Add(new KeyValuePair<RectangleF, GlassWindow>(dst, w));
                            map[w] = new KeyValuePair<Rectangle, float>(pnl, s);
                        }
                        y += card.Height + 12 * k;
                    }
                }
                catch (Exception ex) { Program.Log(ex); }
            }
            contentH = y + scroll - top;
            g.Restore(st);
            if (placed.Count == 0 && contentH <= 0)
                using (var b = new SolidBrush(Sub)) g.DrawString(Lang.L("No widgets yet"), Gfx.F("Segoe UI", 13 * k, FontStyle.Regular), b, new RectangleF(0, top, Width, 60 * k), Gfx.Center);

            // "Edit Widgets"
            var f = Gfx.F("Segoe UI Semibold", 11.5f * k, FontStyle.Bold);
            string et = Lang.L("Edit Widgets");
            var sz = g.MeasureString(et, f);
            editBtn = new RectangleF((Width - sz.Width - 32 * k) / 2, Height - 42 * k, sz.Width + 32 * k, 28 * k);
            Gfx.FillRound(g, Color.FromArgb(editHot ? 90 : 55, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0), editBtn, 14 * k);
            using (var b = new SolidBrush(Ink)) g.DrawString(et, f, b, editBtn, Gfx.Center);
        }

        void EditMenu()
        {
            var m = app.NewMenu();
            var have = new List<string>(app.Settings.WidgetPanelShows.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            foreach (var w in app.Windows)
            {
                if (w is FenceWindow) continue;
                string id = w.Id, name = App.WidgetName(id);
                if (name == id && id.StartsWith("fence")) continue;
                bool on = have.Contains(id);
                m.Items.Add(new ToolStripMenuItem(Lang.L(name), null, delegate
                {
                    var l = new List<string>(app.Settings.WidgetPanelShows.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                    if (on) l.Remove(id); else l.Add(id);
                    app.Settings.WidgetPanelShows = string.Join(",", l.ToArray()); app.Settings.Save();
                    scroll = 0; Draw();
                }) { Checked = on });
            }
            keepOpen = true;
            m.Closed += delegate { keepOpen = false; if (!IsDisposed) { Activate(); DockNative.Activate(Handle); } };
            m.Show(PointToScreen(new Point((int)editBtn.X, (int)editBtn.Y)), ToolStripDropDownDirection.AboveRight);
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); bool h = editBtn.Contains(e.Location); if (h != editHot) { editHot = h; Draw(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (editBtn.Contains(e.Location)) { EditMenu(); return; }
            foreach (var kv in placed)
            {
                if (!kv.Key.Contains(e.Location)) continue;
                KeyValuePair<Rectangle, float> m;
                if (!map.TryGetValue(kv.Value, out m)) return;
                var p = new Point((int)((e.X - kv.Key.X) / m.Value + m.Key.X), (int)((e.Y - kv.Key.Y) / m.Value + m.Key.Y));
                kv.Value.ClickAt(p, e.Button);
                Draw();
                return;
            }
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            float view = Height - 54 * k - 82 * k;
            scroll = Math.Max(0, Math.Min(Math.Max(0, contentH - view), scroll - e.Delta / 120f * 60 * k));
            Draw();
        }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Escape) CloseAnimated(); }
    }
}
