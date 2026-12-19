// GlassDesk 3.3 - the dock, drawn again from scratch the way macOS draws its dock.
//  * Liquid glass (the usual look): clear, no blur. You see straight through the middle (Windows shows what's
//    behind, live) and the rim bends what's behind it, like a thick lens (LiquidRim + ScreenBehind).
//  * Frosted, Dark and Light: the same rim over Windows' own smooth blur (on strong PCs the graphics card blurs it).
//  * Icons sit in one row with a single small dot under open apps, a glass label above the one you point at,
//    a thin line between apps and the rest, and minimized windows as live little pictures next to the Recycle Bin.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GlassDesk
{
    internal partial class DockWindow
    {
        // ================================================================ the look
        /// <summary>liquid | frosted | dark | light | solid (light mode for games and full screen)</summary>
        string LookNow
        {
            get
            {
                if (lite) return "solid";
                switch (S.DockLook)
                {
                    case "glass": case "frosted": case "aurora": case "midnight": return "frosted";
                    case "dark": return "dark";
                    case "light": return "light";
                    default: return "liquid";   // auto, clear, liquid
                }
            }
        }
        public static readonly string[][] Looks =
        {
            new[] { "liquid", "Liquid glass" }, new[] { "frosted", "Frosted glass" }, new[] { "dark", "Dark glass" }, new[] { "light", "Light glass" },
        };

        bool DarkBar
        {
            get
            {
                if (S.DockColor.Length > 0) { var dc = IconLook.Parse(S.DockColor); return dc.R * 0.299 + dc.G * 0.587 + dc.B * 0.114 < 150; }
                switch (LookNow) { case "dark": return true; case "light": return false; default: return T.Dark; }
            }
        }
        Color TintColor { get { return S.DockColor.Length > 0 ? IconLook.Parse(S.DockColor) : DarkBar ? Color.FromArgb(30, 30, 34) : Color.FromArgb(255, 255, 255); } }
        float TintAlpha
        {
            get
            {
                float op = Math.Max(0, Math.Min(100, S.DockOpacity)) / 100f;
                float a;
                switch (LookNow)
                {
                    case "liquid": a = 0.02f + op * 0.24f; break;
                    case "frosted": a = 0.16f + op * 0.42f; break;
                    case "dark": a = 0.40f + op * 0.40f; break;
                    case "light": a = 0.52f + op * 0.36f; break;
                    default: a = 0.95f; break;
                }
                if (S.DockColor.Length > 0 && LookNow != "solid") a = Math.Min(0.9f, a + 0.12f);
                return a;
            }
        }

        // ---- what's behind the dock (for the rim), and the rim itself ----
        readonly ScreenBehind behind = new ScreenBehind();
        readonly LiquidRim rim = new LiquidRim();
        float Band { get { return BarThick * (LookNow == "liquid" ? 0.32f : 0.2f); } }
        float Bend { get { return LookNow == "liquid" ? 1.8f : 1.0f; } }

        /// <summary>Which way GlassDesk gets the picture behind the dock: DirectX on strong PCs, a normal copy
        /// on the others, or only the wallpaper.</summary>
        public string GlassSource { get { return behind.Source; } }
        public bool UsesDirectX
        {
            get
            {
                if (S.DockGraphics == "standard" || S.DockDxCrashed) return false;
                if (S.DockGraphics == "directx") return true;
                GpuInfo.Detect();
                return GpuInfo.HighEnd;
            }
        }

        /// <summary>The strip of screen the rim can borrow from: around the bar, the whole length of the dock.</summary>
        Rectangle BehindArea()
        {
            var bar = BarScreenRect(0);
            int reach = (int)Math.Ceiling(Band * (1 + Bend) + 6 * app.DpiScale);
            Rectangle a = Vertical ? Rectangle.FromLTRB(bar.Left - reach, Top, bar.Right + reach, Bottom) : Rectangle.FromLTRB(Left, bar.Top - reach, Right, bar.Bottom + reach);
            return Rectangle.Intersect(a, screen);
        }

        void SyncBehind()
        {
            bool on = !lite && !app.Preview && Visible && !fullscreenHidden && hideT < 0.5f;
            var area = BehindArea();
            behind.Seed(area, screen);
            bool fromScreen = S.DockCapture != "wallpaper";
            behind.Vertical = Vertical;
            behind.Want(on && fromScreen, area, UsesDirectX, true, S.LowPower);
        }

        // ================================================================ drawing
        Bitmap buffer; readonly LayeredCanvas canvas = new LayeredCanvas();
        float barStart, barEnd;
        RectangleF barDrawn;
        readonly List<KeyValuePair<IntPtr, Rectangle>> thumbsWanted = new List<KeyValuePair<IntPtr, Rectangle>>();

        void Draw()
        {
            if (!IsHandleCreated || Width <= 0 || Height <= 0) return;
            if (!Visible && !app.Preview) return;
            try
            {
                var bmp = canvas.Ensure(Width, Height);
                barDrawn = RectangleF.Empty;
                thumbsWanted.Clear();
                using (var g = Graphics.FromImage(bmp)) { Gfx.Setup(g); g.Clear(Color.Transparent); Paint(g); }
                canvas.Push(Handle, Left, Top, alpha);
                SyncDockBlur();
                SyncThumbs();
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        /// <summary>The dock as a picture (screenshots and the preview in Settings).</summary>
        bool rendering;
        public Bitmap RenderBitmap()
        {
            rendering = true;
            try
            {
                var b = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), PixelFormat.Format32bppArgb);
                thumbsWanted.Clear();
                using (var g = Graphics.FromImage(b)) { Gfx.Setup(g); g.Clear(Color.Transparent); Paint(g); }
                return b;
            }
            finally { rendering = false; }
        }

        float SepW { get { return I * 0.34f; } }
        float SidePad { get { return pad * 1.15f; } }

        void Paint(Graphics g)
        {
            // lay the items out along the dock, magnified
            float total = 0; DockItem prev = null;
            foreach (var it in shown)
            {
                if (prev != null && Separated(prev, it)) total += SepW;
                prev = it;
                total += it.Pre;
                if (it == dragItem) continue;
                total += (I * SlotOf(it) * it.Scale + gap) * it.Appear;
            }
            total += endGap - gap + 2 * SidePad;
            float start = (winMain - total) / 2f;
            barStart = start; barEnd = start + total;

            var barR = Map(start, margin, total, BarThick);
            if (!rendering) barDrawn = barR;
            DrawGlass(g, barR);

            float x = start + SidePad; prev = null;
            DockItem label = null; RectangleF labelBox = RectangleF.Empty;
            bool dark = DarkBar;
            foreach (var it in shown)
            {
                if (prev != null && Separated(prev, it)) { DrawSeparator(g, x + SepW / 2f, dark); x += SepW; }
                prev = it;
                x += it.Pre;
                if (it == dragItem) { it.Hit = RectangleF.Empty; continue; }
                float s = it.Scale * it.Appear;
                float w = I * SlotOf(it) * s, h = I * s * SizeOf(it);
                float lift = (I * s - h) / 2f;   // smaller ones sit in the middle of the dock
                if (it.BounceUntil > Environment.TickCount)
                {
                    // the macOS launch bounce: quick hops that ease out at the top
                    float e = (2500 - (it.BounceUntil - Environment.TickCount)) / 1000f;
                    float ph = (e % 0.58f) / 0.58f;
                    lift += I * 0.46f * 4f * ph * (1 - ph);
                }
                if (S.DockEffect == "bounce" && it == hoverItem && over) lift += I * 0.18f;
                var box = Map(x, margin + pad + lift, w, h);
                it.Box = box;
                it.Hit = Map(x - gap / 2f, margin - 2, w + gap, h + pad + 4 + lift);
                if (w > 1)
                {
                    float fade = it.Appear;
                    if (groupTarget == it) { using (var p = Gfx.Round(RectangleF.Inflate(box, I * 0.08f, I * 0.08f), I * 0.3f)) using (var pen = new Pen(T.Accent, 2.5f * app.DpiScale)) g.DrawPath(pen, p); }
                    if (oleTarget == it || panelTarget == it) Gfx.FillRound(g, Gfx.WithAlpha(T.Accent, 90), RectangleF.Inflate(box, I * 0.08f, I * 0.08f), I * 0.3f);
                    bool hot = it == hoverItem && over && dragItem == null && !menuOpen && !lite;
                    if (hot || (fan != null && !fan.IsDisposed && fan.Item == it)) HoverPlate(g, box, dark);
                    if (it.Kind == DockKind.Minimized) DrawMinimized(g, it, box, fade);
                    else DrawItem(g, it, box, fade);
                    if (it.Running && S.DockDots && it.Kind != DockKind.Minimized) DrawDot(g, x + w / 2f, dark);
                    if (it == hoverItem && over && !menuOpen && dragItem == null && S.DockLabels && !PopupFor(it)) { label = it; labelBox = box; }
                }
                x += w + gap * it.Appear;
            }
            if (dragItem != null) DrawDragGhost(g);
            if (panelDrag != null) DrawPanelHint(g);
            if (label != null) DrawLabel(g, label, labelBox);
            if (envLabel != null && Environment.TickCount < envLabelUntil)
            {
                var f = Gfx.F(T.FontName, 13 * app.DpiScale, FontStyle.Bold);
                SizeF sz = g.MeasureString(envLabel, f);
                float w = sz.Width + 30 * app.DpiScale, h = sz.Height + 12 * app.DpiScale;
                var bar = Map(barStart, margin + BarThick + 8 * app.DpiScale, barEnd - barStart, h);
                var r = Vertical ? new RectangleF(bar.X, bar.Y + bar.Height / 2 - h / 2, w, h) : new RectangleF(bar.X + bar.Width / 2 - w / 2, bar.Y, w, h);
                Gfx.FillRound(g, Color.FromArgb(235, T.Accent), r, h / 2);
                using (var b = new SolidBrush(Color.White)) g.DrawString(envLabel, f, b, r, Gfx.Center);
            }
        }

        float BarRadius(float h, float w) { return Math.Min(h / 2f, Math.Min(w / 2f, Math.Max(S.DockRadius * app.DpiScale, h * 0.3f))); }

        /// <summary>The glass: a soft shadow outside it, its tint, and the bent rim.</summary>
        void DrawGlass(Graphics g, RectangleF r)
        {
            if (r.Width < 4 || r.Height < 4) return;
            float k = app.DpiScale, rad = BarRadius(r.Height, r.Width);
            string look = LookNow;
            bool dark = DarkBar;
            // 1) a soft shadow, only outside the glass (the middle stays clear)
            using (var path = Gfx.Round(r, rad))
            {
                var st = g.Save();
                g.SetClip(path, CombineMode.Exclude);
                for (int i = 1; i <= 7; i++)
                    using (var p = Gfx.Round(new RectangleF(r.X - i * 0.9f, r.Y - i * 0.9f + 2.5f * k, r.Width + i * 1.8f, r.Height + i * 1.8f), rad + i))
                    using (var pen = new Pen(Color.FromArgb(Math.Max(1, (dark ? 26 : 18) - i * 3), 0, 0, 0), 1.8f)) g.DrawPath(pen, p);
                g.Restore(st);
            }
            // 2) the tint
            float ta = TintAlpha;
            var tint = TintColor;
            using (var path = Gfx.Round(r, rad)) using (var b = new SolidBrush(Color.FromArgb((int)(ta * 255), tint))) g.FillPath(b, path);
            if (look == "solid")
            {
                using (var p = Gfx.Round(RectangleF.Inflate(r, -0.5f, -0.5f), Math.Max(1f, rad - 0.5f))) using (var pen = new Pen(dark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(40, 0, 0, 0), 1f)) g.DrawPath(pen, p);
                return;
            }
            // 3) the rim, bent from what is behind
            try
            {
                var sr = new RectangleF(r.X + Left, r.Y + Top, r.Width, r.Height);
                if (behind.Clean.Length < 4 || behind.Area.IsEmpty) behind.Seed(BehindArea(), screen);
                // strong PCs: the full rim with its rainbow edge; others: a lighter one (half the work)
                bool fast = S.LowPower || frameMs > 9f || behind.Source != "directx" && !(app.Preview && !S.LowPower);
                rim.Make(sr, rad, Band, Bend, behind.Clean, behind.Area, behind.Version, tint, ta, S.DockShine ? 1f : 0.45f, S.DockBorder, fast);
                if (rim.Image != null) g.DrawImageUnscaled(rim.Image, rim.Origin.X - Left, rim.Origin.Y - Top);
            }
            catch (Exception ex) { Program.Log(ex); }
            // 4) a hairline just outside, so the glass reads on white windows too
            using (var p = Gfx.Round(RectangleF.Inflate(r, 0.5f, 0.5f), rad + 0.5f)) using (var pen = new Pen(Color.FromArgb(dark ? 60 : 26, 0, 0, 0), 1f)) g.DrawPath(pen, p);
        }

        // ---- 3.2.9: under Frosted / Dark / Light, Windows itself blurs what is behind the bar, in a window shaped
        // like the bar just under the dock (on strong PCs the graphics card does it). No screen picture for that. ----
        BlurUnder blur; Rectangle blurAt; int blurRad;
        bool DockBlur { get { string l = LookNow; return !lite && (l == "frosted" || l == "dark" || l == "light") && GlassBehind.Available(app); } }
        void SyncDockBlur()
        {
            if (!DockBlur || IsDisposed) { HideDockBlur(); return; }
            try
            {
                bool show = Visible && !fullscreenHidden && alpha > 200 && hideT < 0.02f && barDrawn.Width > 8 && barDrawn.Height > 8;
                if (!show) { HideDockBlur(); return; }
                var r = RectangleF.Inflate(barDrawn, -1, -1);
                var at = new Rectangle(Left + (int)r.X, Top + (int)r.Y, (int)r.Width, (int)r.Height);
                int rad = (int)BarRadius(r.Height, r.Width);
                if (blur != null && (blur.Stale || blur.IsDisposed)) { try { blur.Dispose(); } catch { } blur = null; blurAt = Rectangle.Empty; }
                if (blur == null) blur = new BlurUnder();
                if (at == blurAt && rad == blurRad && blur.On) return;
                blurAt = at; blurRad = rad;
                blur.Put(at, new[] { new RectangleF(0, 0, at.Width, at.Height) }, new[] { (float)rad }, Handle);
            }
            catch (Exception ex) { Program.Log(ex); }
        }
        void HideDockBlur() { if (blur != null && !blur.IsDisposed && blur.On) { blur.Off(); blurAt = Rectangle.Empty; } }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible) { HideDockBlur(); if (thumbHost != null) thumbHost.Clear(); } }
        protected override void OnFormClosed(FormClosedEventArgs e) { if (blur != null) { blur.Dispose(); blur = null; } base.OnFormClosed(e); }

        /// <summary>Takes the dock back out of a copy of the screen (for the popups' glass).</summary>
        public void CleanCapture(Bitmap back, Rectangle at) { try { if (!app.Preview && Visible) canvas.Clean(back, at, screen); } catch (Exception ex) { Program.Log(ex); } }

        /// <summary>The soft plate of glass behind the icon you point at.</summary>
        void HoverPlate(Graphics g, RectangleF box, bool dark)
        {
            var r = RectangleF.Inflate(box, I * 0.07f, I * 0.07f);
            Gfx.FillRound(g, dark ? Color.FromArgb(34, 255, 255, 255) : Color.FromArgb(20, 0, 0, 0), r, Math.Min(r.Width, r.Height) * 0.27f);
        }

        void DrawSeparator(Graphics g, float main, bool dark)
        {
            float k = app.DpiScale, len = I * 0.62f;
            var r = Map(main - 0.5f * k, margin + pad + (I - len) / 2f, Math.Max(1f, k), len);
            using (var b = new SolidBrush(dark ? Color.FromArgb(80, 255, 255, 255) : Color.FromArgb(56, 0, 0, 0))) g.FillRectangle(b, r);
        }

        /// <summary>macOS: one small dot under an open app.</summary>
        void DrawDot(Graphics g, float centerMain, bool dark)
        {
            float d = Math.Max(3.2f * app.DpiScale, I * 0.066f);
            var r = Map(centerMain - d / 2f, margin + pad * 0.5f - d / 2f, d, d);
            using (var b = new SolidBrush(dark ? Color.FromArgb(225, 255, 255, 255) : Color.FromArgb(190, 20, 20, 24))) g.FillEllipse(b, r);
        }

        /// <summary>The name above the icon you point at, on a small glass capsule.</summary>
        void DrawLabel(Graphics g, DockItem it, RectangleF box)
        {
            string text = LabelOf(it);
            if (string.IsNullOrEmpty(text)) return;
            float k = app.DpiScale;
            var f = Gfx.F(T.FontName, 12.5f * k, FontStyle.Regular);
            SizeF sz = g.MeasureString(text, f);
            float w = Math.Min(sz.Width + 22 * k, 340 * k), h = sz.Height + 9 * k;
            float gapL = I * 0.22f + 4 * k;
            RectangleF r;
            if (edge == "bottom") r = new RectangleF(box.X + box.Width / 2 - w / 2, box.Y - gapL - h, w, h);
            else if (edge == "left") r = new RectangleF(box.Right + gapL, box.Y + box.Height / 2 - h / 2, w, h);
            else r = new RectangleF(box.X - gapL - w, box.Y + box.Height / 2 - h / 2, w, h);
            r.X = Math.Max(2, Math.Min(Width - w - 2, r.X)); r.Y = Math.Max(2, r.Y);
            bool dark = T.Dark || DarkBar;
            for (int i = 1; i <= 4; i++)
                using (var p = Gfx.Round(new RectangleF(r.X - i, r.Y - i + 1.5f * k, r.Width + 2 * i, r.Height + 2 * i), h / 2 + i))
                using (var pen = new Pen(Color.FromArgb(14 - i * 3, 0, 0, 0), 1.6f)) g.DrawPath(pen, p);
            Gfx.FillRound(g, dark ? Color.FromArgb(232, 38, 38, 42) : Color.FromArgb(240, 248, 248, 250), r, h / 2);
            using (var p = Gfx.Round(RectangleF.Inflate(r, -0.5f, -0.5f), h / 2 - 0.5f))
            using (var lg = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Bottom + 1), dark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(255, 255, 255, 255), dark ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(40, 0, 0, 0)))
            using (var pen = new Pen(lg, 1f)) g.DrawPath(pen, p);
            using (var b = new SolidBrush(dark ? Color.FromArgb(245, 255, 255, 255) : Color.FromArgb(240, 20, 20, 24)))
                g.DrawString(text, f, b, r, new StringFormat(Gfx.Center) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
        }

        string LabelOf(DockItem it)
        {
            switch (it.Kind)
            {
                case DockKind.Start: return Lang.L(S.LaunchpadOn ? "Launchpad" : "Start");
                case DockKind.Trash: return Lang.L("Recycle Bin");
                case DockKind.Fence: { var f = app.FenceById(it.Path); return f == null ? it.Name : f.Caption; }
                case DockKind.Widget: return DockTiles.Tooltip(app, it);
                case DockKind.Group: return it.Name;
                case DockKind.Minimized: return string.IsNullOrEmpty(it.Name) ? (it.Owner != null ? it.Owner.Name : "") : it.Name;
                default: return string.IsNullOrEmpty(it.Name) ? System.IO.Path.GetFileNameWithoutExtension(it.Path) : it.Name;
            }
        }

        // ================================================================ minimized windows (3.3)
        // Like macOS: a window you minimize goes into the dock, just before the Recycle Bin, as a small live
        // picture with its app's icon on the corner. Click it to bring the window back.
        readonly List<DockItem> minimized = new List<DockItem>();
        DockThumbHost thumbHost;

        void UpdateMinimized()
        {
            if (app.Preview) return;
            if (!S.DockMinimized) { minimized.Clear(); return; }
            var seen = new HashSet<IntPtr>();
            Action<DockItem, DockItem> look = (it, owner) =>
            {
                foreach (var h in it.Windows)
                {
                    if (!DockNative.IsIconic(h) || seen.Contains(h)) continue;
                    seen.Add(h);
                    var m = minimized.Find(x => x.Windows.Count > 0 && x.Windows[0] == h);
                    if (m == null) { m = new DockItem { Kind = DockKind.Minimized, Appear = 0f }; m.Windows.Add(h); minimized.Add(m); }
                    m.Owner = owner; m.Name = DockNative.Title(h);
                }
            };
            foreach (var it in Items)
            {
                if (it.Kind == DockKind.Group && it.Members != null) { foreach (var mm in it.Members) look(mm, mm); }
                else if (it.Kind == DockKind.App) look(it, it);
            }
            foreach (var it in running) look(it, it);
            minimized.RemoveAll(x => x.Windows.Count == 0 || !seen.Contains(x.Windows[0]));
        }

        // Windows tells us right away when a window is minimized or brought back
        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        WinEventProc minProc; IntPtr minHook;
        void HookMinimize(bool on)
        {
            if (!Native.IsWindows || app.Preview) return;
            try
            {
                if (on && minHook == IntPtr.Zero)
                {
                    minProc = (h, ev, hwnd, o, c, t, tm) =>
                    {
                        if (o != 0 || IsDisposed) return;
                        try { BeginInvoke(new Action(delegate { int before = shown.Count; RefreshWindows(); if (shown.Count != before) Relayout(); Kick(); })); } catch { }
                    };
                    minHook = SetWinEventHook(0x0016 /*MINIMIZESTART*/, 0x0017 /*MINIMIZEEND*/, IntPtr.Zero, minProc, 0, 0, 0 /*OUTOFCONTEXT*/);
                }
                else if (!on && minHook != IntPtr.Zero) { UnhookWinEvent(minHook); minHook = IntPtr.Zero; }
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        /// <summary>For screenshots: a minimized window of this app in the dock.</summary>
        public void SampleMinimized(DockItem owner, string title)
        {
            var m = new DockItem { Kind = DockKind.Minimized, Name = title, Owner = owner };
            m.Windows.Add(new IntPtr(500 + minimized.Count));
            minimized.Add(m);
            BuildShown(); Relayout();
        }
        public float IconSize { get { return I; } }
        public Rectangle ScreenBoxOf(DockItem it) { var b = it.Box; return new Rectangle((int)(Left + b.X), (int)(Top + b.Y), (int)b.Width, (int)b.Height); }

        static Bitmap sampleWindow;
        /// <summary>A minimized window: its live picture (Windows draws it), its app's icon on the corner.</summary>
        void DrawMinimized(Graphics g, DockItem it, RectangleF box, float fade)
        {
            float k = app.DpiScale;
            IntPtr h = it.Windows.Count > 0 ? it.Windows[0] : IntPtr.Zero;
            Size src = Size.Empty; bool live = false;
            if (!app.Preview && h != IntPtr.Zero)
            {
                if (thumbHost == null || thumbHost.IsDisposed) thumbHost = new DockThumbHost();
                src = thumbHost.SourceSize(h);
                live = !src.IsEmpty;
            }
            Bitmap shot = null;
            if (!live) { shot = app.Preview ? SampleWindowShot() : WindowShots.Get(h); if (shot != null) src = shot.Size; }
            float aspect = src.Width > 0 && src.Height > 0 ? Math.Max(0.6f, Math.Min(2.2f, src.Width / (float)src.Height)) : 1.5f;
            float tw = box.Width * 0.98f, th = tw / aspect;
            if (th > box.Height * 0.84f) { th = box.Height * 0.84f; tw = th * aspect; }
            var tr = new RectangleF(box.X + (box.Width - tw) / 2f, box.Y + (box.Height - th) / 2f + box.Height * 0.03f, tw, th);
            // shadow
            for (int i = 1; i <= 4; i++)
                using (var pen = new Pen(Color.FromArgb((int)((15 - i * 3) * fade), 0, 0, 0), 1.6f)) g.DrawRectangle(pen, tr.X - i, tr.Y - i + 1.5f * k, tr.Width + 2 * i, tr.Height + 2 * i);
            if (live)
            {
                // a hole in the dock: Windows draws the live picture there, in the window just under the dock.
                // (Not quite see-through, so clicks still come to the dock.)
                var st = g.Save();
                g.CompositingMode = CompositingMode.SourceCopy; g.SmoothingMode = SmoothingMode.None;
                using (var b = new SolidBrush(Color.FromArgb(1, 0, 0, 0))) g.FillRectangle(b, Rectangle.Round(tr));
                g.Restore(st);
                if (!rendering) thumbsWanted.Add(new KeyValuePair<IntPtr, Rectangle>(h, Rectangle.Round(tr)));
            }
            else if (shot != null) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(shot, tr); }
            else
            {
                using (var b = new SolidBrush(Color.FromArgb(235, 40, 42, 48))) g.FillRectangle(b, tr);
                if (it.Owner != null) { float s = Math.Min(tr.Width, tr.Height) * 0.6f; DrawItem(g, it.Owner, new RectangleF(tr.X + (tr.Width - s) / 2, tr.Y + (tr.Height - s) / 2, s, s), fade); }
            }
            using (var pen = new Pen(Color.FromArgb(70, 0, 0, 0), 1f)) g.DrawRectangle(pen, tr.X - 0.5f, tr.Y - 0.5f, tr.Width, tr.Height);
            // the app's icon on the bottom right corner
            if (it.Owner != null)
            {
                float bs = I * 0.4f * it.Scale * fade;
                var br = new RectangleF(tr.Right - bs * 0.72f, tr.Bottom - bs * 0.72f, bs, bs);
                DrawItem(g, it.Owner, br, 1f);
            }
        }

        static Bitmap SampleWindowShot()
        {
            if (sampleWindow != null) return sampleWindow;
            var b = new Bitmap(320, 200, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                Gfx.Setup(g);
                g.Clear(Color.FromArgb(250, 250, 252));
                using (var tb = new SolidBrush(Color.FromArgb(236, 236, 240))) g.FillRectangle(tb, 0, 0, 320, 30);
                Color[] dots = { Color.FromArgb(255, 95, 87), Color.FromArgb(254, 188, 46), Color.FromArgb(40, 200, 64) };
                for (int i = 0; i < 3; i++) using (var db = new SolidBrush(dots[i])) g.FillEllipse(db, 12 + i * 18, 9, 12, 12);
                using (var lb = new SolidBrush(Color.FromArgb(210, 212, 220)))
                    for (int i = 0; i < 7; i++) g.FillRectangle(lb, 24, 48 + i * 20, i % 3 == 2 ? 160 : 260, 8);
                using (var ab = new SolidBrush(Color.FromArgb(10, 132, 255))) g.FillRectangle(ab, 24, 48, 90, 8);
            }
            sampleWindow = b;
            return b;
        }

        void SyncThumbs()
        {
            if (app.Preview) return;
            try
            {
                if (thumbsWanted.Count == 0) { if (thumbHost != null && !thumbHost.IsDisposed) thumbHost.Clear(); return; }
                if (thumbHost == null || thumbHost.IsDisposed) thumbHost = new DockThumbHost();
                thumbHost.Sync(Handle, Bounds, thumbsWanted, alpha > 0 && hideT < 0.98f);
            }
            catch (Exception ex) { Program.Log(ex); }
        }
    }

    /// <summary>A plain window right under the dock where Windows draws the live pictures of minimized windows.
    /// It is cut to just those pictures, never takes clicks or the focus.</summary>
    internal sealed class DockThumbHost : Form
    {
        readonly Dictionary<IntPtr, IntPtr> thumbs = new Dictionary<IntPtr, IntPtr>();
        readonly HashSet<IntPtr> failed = new HashSet<IntPtr>();
        string regionKey = "";
        Rectangle at; bool up;

        public DockThumbHost()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(28, 28, 32); Text = "GlassDesk Dock windows";
        }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/ | 0x8 /*TOPMOST*/ | 0x20 /*TRANSPARENT*/; return cp; }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }      // never take the focus
            if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; }     // clicks go to the dock
            base.WndProc(ref m);
        }

        IntPtr Ensure(IntPtr win)
        {
            IntPtr t;
            if (thumbs.TryGetValue(win, out t)) return t;
            if (failed.Contains(win)) return IntPtr.Zero;
            if (!IsHandleCreated) CreateHandle();
            t = DockNative.ThumbStart(Handle, win);
            if (t == IntPtr.Zero) { failed.Add(win); return IntPtr.Zero; }
            thumbs[win] = t;
            return t;
        }

        /// <summary>The size of the window's picture, or empty when Windows can't show it live.</summary>
        public Size SourceSize(IntPtr win)
        {
            var t = Ensure(win);
            if (t == IntPtr.Zero) return Size.Empty;
            var s = DockNative.ThumbSource(t);
            return s.Width > 0 && s.Height > 0 ? s : Size.Empty;
        }

        public void Sync(IntPtr dock, Rectangle dockBounds, List<KeyValuePair<IntPtr, Rectangle>> want, bool show)
        {
            if (!IsHandleCreated) CreateHandle();
            var keep = new HashSet<IntPtr>();
            var sb = new System.Text.StringBuilder();
            foreach (var w in want)
            {
                keep.Add(w.Key);
                var t = Ensure(w.Key);
                if (t != IntPtr.Zero) DockNative.ThumbPlace(t, w.Value, show);
                sb.Append(w.Value.ToString());
            }
            foreach (var kv in new List<KeyValuePair<IntPtr, IntPtr>>(thumbs)) if (!keep.Contains(kv.Key)) { DockNative.ThumbStop(kv.Value); thumbs.Remove(kv.Key); }
            failed.IntersectWith(keep);
            string key = sb.ToString();
            if (key != regionKey)
            {
                regionKey = key;
                IntPtr rgn = Native.CreateRoundRectRgn(0, 0, 0, 0, 0, 0);
                foreach (var w in want)
                {
                    IntPtr one = Native.CreateRoundRectRgn(w.Value.X, w.Value.Y, w.Value.Right + 1, w.Value.Bottom + 1, 2, 2);
                    Native.CombineRgn(rgn, rgn, one, 2 /*OR*/);
                    Native.DeleteObject(one);
                }
                Native.SetWindowRgn(Handle, rgn, true);
            }
            if (dockBounds != at || !up)
            {
                at = dockBounds; up = true;
                Native.SetWindowPos(Handle, dock, at.X, at.Y, at.Width, at.Height, 0x0010 /*NOACTIVATE*/ | 0x0040 /*SHOWWINDOW*/);
                Native.SetWindowPos(dock, new IntPtr(-1) /*TOPMOST*/, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            }
        }

        public void Clear()
        {
            foreach (var t in thumbs.Values) DockNative.ThumbStop(t);
            thumbs.Clear(); failed.Clear(); regionKey = "";
            if (IsHandleCreated && up) Native.ShowWindow(Handle, 0);
            up = false;
        }

        protected override void Dispose(bool disposing) { if (disposing) Clear(); base.Dispose(disposing); }
    }

    /// <summary>A plain window that sits right under the dock's bar; Windows blurs everything behind it.</summary>
    internal class DockGlass : Form
    {
        Rectangle at; int atRad = -1;
        public DockGlass()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black; TopMost = true; Text = "GlassDesk Dock glass";
        }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/ | 0x8 /*TOPMOST*/ | 0x20 /*TRANSPARENT*/; return cp; }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // acrylic: the frosted glass of the Start menu (falls back to plain blur on old Windows 10)
            Native.SetGlass(Handle, 3, 0);   // plain blur: acrylic made the whole PC lag on some machines
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }      // never take the focus
            if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; }     // clicks go through to the dock
            base.WndProc(ref m);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Color.Black); }

        /// <summary>Moves it under the bar, with the bar's rounded corners, just below the dock window.</summary>
        public void Put(Rectangle r, int rad, IntPtr dock)
        {
            if (r != at || rad != atRad)
            {
                if (r.Size != at.Size || rad != atRad)
                {
                    IntPtr rgn = Native.CreateRoundRectRgn(0, 0, r.Width + 1, r.Height + 1, rad * 2, rad * 2);
                    Native.SetWindowRgn(Handle, rgn, true);
                }
                at = r; atRad = rad;
                Native.SetWindowPos(Handle, dock, r.X, r.Y, r.Width, r.Height, 0x0010 /*NOACTIVATE*/);
            }
            if (!Visible) { Show(); Native.SetWindowPos(Handle, dock, r.X, r.Y, r.Width, r.Height, 0x0010); }
            // the bar itself must stay above its glass (a newly shown window would cover it)
            Native.SetWindowPos(dock, new IntPtr(-1) /*TOPMOST*/, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 /*NOSIZE NOMOVE NOACTIVATE*/);
        }
    }
}
