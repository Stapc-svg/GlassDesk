// GlassDesk 1.8 - the search launcher (Ctrl + Alt + F) and the welcome screen.
// Both are drawn in the theme the user picked: the blurred wallpaper, the theme's glass colors and glow.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GlassDesk
{
    /// <summary>A borderless window painted like a GlassDesk panel.</summary>
    internal class GlassForm : Form
    {
        protected readonly App app; protected readonly Theme T; protected readonly Palette P; protected readonly float k;
        protected int Radius;

        public GlassForm(App app)
        {
            this.app = app; T = app.Theme; P = Palette.From(T); k = app.DpiScale;
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false; KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = P.Bg;
            Radius = (int)(Math.Max(8, Math.Min(18, app.Settings.Radius)) * k);
            Text = "GlassDesk";
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Native.IsWindows && Native.WinBuild >= 22000) Native.SetRoundCorners(Handle);
            else UpdateRegion();
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (!(Native.IsWindows && Native.WinBuild >= 22000)) UpdateRegion(); }
        void UpdateRegion()
        {
            if (Width < 4 || Height < 4) return;
            using (var p = Gfx.Round(new RectangleF(0, 0, Width, Height), Radius)) { var old = Region; Region = new Region(p); if (old != null) old.Dispose(); }
        }

        /// <summary>Blurred wallpaper, the theme's tint, its glow and a soft light from the top.</summary>
        Bitmap glassCache; Size glassFor;
        /// <summary>The glass background never changes while the window is open, so it is drawn once and reused:
        /// repainting the blur on every scroll step is what made scrolling stutter.</summary>
        protected void PaintGlass(Graphics g)
        {
            if (glassCache == null || glassFor != Size)
            {
                if (glassCache != null) glassCache.Dispose();
                glassCache = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var cg = Graphics.FromImage(glassCache)) { Gfx.Setup(cg); PaintGlassNow(cg); }
                glassFor = Size;
            }
            g.DrawImageUnscaled(glassCache, 0, 0);
        }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (glassCache != null) { glassCache.Dispose(); glassCache = null; }
            winGlass.Dispose(); foreach (var v in chipGlass.Values) v.Dispose(); chipGlass.Clear();
            live.Dispose(); liveRim.Dispose(); if (behind != null) { behind.Dispose(); behind = null; }
            base.OnFormClosed(e);
        }
        // ---- liquid glass for the search window (and its tiles) when you use liquid glass on the desktop ----
        protected bool Liquid
        {
            get
            {
                if (T.Solid) return false;
                if (app.Settings.GlassStyle == "liquid") return true;
                foreach (var v in app.Settings.WidgetStyles.Values) if (v == "mac") return true;
                return false;
            }
        }
        readonly LiquidGlass winGlass = new LiquidGlass();
        readonly Dictionary<string, LiquidGlass> chipGlass = new Dictionary<string, LiquidGlass>();
        /// <summary>While the list glides, tiles use the plain look; liquid tiles are worked out once they stop.</summary>
        protected virtual bool Moving { get { return false; } }

        // ---- live glass: a copy of what is really behind the window (apps too), taken just before it shows ----
        Bitmap behind; int behindM;
        readonly LiquidSurface live = new LiquidSurface();
        /// <summary>Call when the window's place and size are set and it is about to show.</summary>
        public void CaptureBehind(Action<Bitmap, Rectangle> clean)
        {
            if (T.Solid) return;
            try
            {
                behindM = (int)(Math.Min(Width, Height) * 0.2f + 12 * k);
                var at = new Rectangle(Left - behindM, Top - behindM, Width + 2 * behindM, Height + 2 * behindM);
                if (behind != null) behind.Dispose();
                if (app.Preview)
                {
                    behind = new Bitmap(at.Width, at.Height);
                    using (var g = Graphics.FromImage(behind)) g.DrawImage(Backdrop.For(new Rectangle(0, 0, 1920, 1080), -1), new Rectangle(0, 0, at.Width, at.Height), at, GraphicsUnit.Pixel);
                }
                else
                {
                    // (3.3) liquid glass bends what is really behind (a copy of the screen, taken once, kept in memory)
                    behind = GlassBehind.LiquidOn && GlassBehind.CopyScreen ? ScreenBehind.Snapshot(at) : null;
                    if (behind != null) { if (clean != null) clean(behind, at); }
                    else behind = LiquidSurface.Capture(at);
                }
                behindAt = at; behindPx = null;
                glassFor = Size.Empty;
            }
            catch (Exception ex) { Program.Log(ex); behind = null; }
        }
        Rectangle behindAt; int[] behindPx; readonly LiquidRim liveRim = new LiquidRim();
        /// <summary>(3.3) Liquid glass: what's behind, sharp (no blur), a light tint so the text reads, and the rim bending it.</summary>
        bool PaintLiquid(Graphics g)
        {
            g.DrawImageUnscaled(behind, -behindM, -behindM);
            int la = T.Dark ? 118 : 138;
            var tint = T.Dark ? Color.FromArgb(22, 24, 30) : Color.FromArgb(250, 250, 252);
            using (var b = new SolidBrush(Color.FromArgb(la, tint))) g.FillRectangle(b, 0, 0, Width, Height);
            if (behindPx == null)
            {
                behindPx = new int[behind.Width * behind.Height];
                var bd = behind.LockBits(new Rectangle(0, 0, behind.Width, behind.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try { for (int y = 0; y < behind.Height; y++) System.Runtime.InteropServices.Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), behindPx, y * behind.Width, behind.Width); }
                finally { behind.UnlockBits(bd); }
            }
            float rr = Native.IsWindows && Native.WinBuild >= 22000 ? 8 * k : Radius;
            var area = new Rectangle(behindAt.X, behindAt.Y, behind.Width, behind.Height);
            liveRim.Make(new RectangleF(behindAt.X + behindM, behindAt.Y + behindM, Width, Height), Math.Max(rr, 14 * k), 13 * k, 1.4f, behindPx, area, 1, tint, la / 255f, 1f, true, false);
            if (liveRim.Image != null) g.DrawImageUnscaled(liveRim.Image, liveRim.Origin.X - (behindAt.X + behindM), liveRim.Origin.Y - (behindAt.Y + behindM));
            return true;
        }

        bool PaintLive(Graphics g)
        {
            if (behind == null || behind.Width != Width + 2 * behindM || behind.Height != Height + 2 * behindM) return false;
            if (GlassBehind.LiquidOn) try { return PaintLiquid(g); } catch (Exception ex) { Program.Log(ex); }
            var r = new RectangleF(0, 0, Width, Height);
            live.Bend = 0.18f;   // a big panel: only a hint of bending at the edge, no band of outside content
            live.Update(behind, behindM, Width, Height, Native.IsWindows && Native.WinBuild >= 22000 ? 8 * k : Radius, 0.1f);
            if (live.Image == null) return false;
            // Windows 11 rounds the window's corners itself (8 px), smaller than our radius: the glass must fill the
            // whole window (no dark corners) and the rim must follow Windows' corner
            float rr = Native.IsWindows && Native.WinBuild >= 22000 ? 8 * k : Radius;
            live.Draw(g, r, rr);
            // Apple's regular glass: a soft fill so the text stays easy to read (more on bright backgrounds)
            int la = (T.Dark ? 92 : 104) + (int)(Math.Max(0, T.Dark ? live.Brightness - 0.4f : 0.6f - live.Brightness) * 150);
            using (var b = new SolidBrush(Color.FromArgb(Math.Min(165, la), T.Dark ? Color.FromArgb(16, 18, 26) : Color.FromArgb(250, 250, 252)))) g.FillRectangle(b, r);
            LiquidSurface.Rim(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), rr, T.Dark, k);
            return true;
        }

        void PaintGlassNow(Graphics g)
        {
            var r = new Rectangle(0, 0, Width, Height);
            try { if (PaintLive(g)) return; } catch (Exception ex) { Program.Log(ex); }
            using (var b = new SolidBrush(P.Bg)) g.FillRectangle(b, r);
            if (Liquid)
                try
                {
                    Rectangle scr = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.FromControl(this).Bounds;
                    bool regular = app.Settings.LiquidKind == "regular";
                    winGlass.Update(Backdrop.For(scr, regular ? -2 : -1), Backdrop.For(scr, regular ? 1 : -2), new Rectangle(Left - scr.X, Top - scr.Y, Width, Height),
                        Width, Height, Radius, k, T.Dark, regular ? 0.45f : 0.3f);
                    if (winGlass.Glass != null)
                    {
                        g.DrawImageUnscaled(winGlass.Glass, 0, 0);
                        // enough tint that the names stay easy to read, more on bright wallpapers
                        int la = (T.Dark ? 96 : 100) + (int)(Math.Max(0, T.Dark ? winGlass.Brightness - 0.4f : 0.6f - winGlass.Brightness) * 160) + (regular ? 20 : 0);
                        using (var b = new SolidBrush(Color.FromArgb(Math.Min(170, la), T.Dark ? Color.FromArgb(14, 16, 24) : Color.White))) g.FillRectangle(b, r);
                        return;
                    }
                }
                catch (Exception ex) { Program.Log(ex); }
            if (!T.Solid)
                try
                {
                    Rectangle scr = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.FromControl(this).Bounds;
                    Bitmap blur = Backdrop.For(scr, 3);   // full blur
                    if (blur != null)
                    {
                        g.InterpolationMode = InterpolationMode.Bilinear;
                        g.DrawImage(blur, r, new Rectangle(Left - scr.X, Top - scr.Y, Width, Height), GraphicsUnit.Pixel);
                    }
                }
                catch (Exception ex) { Program.Log(ex); }
            // a stronger tint than desktop panels so text stays easy to read
            int a = T.Solid ? 255 : Math.Max(T.Dark ? 135 : 125, Math.Min(200, (int)T.TintTop.A));
            using (var b = new LinearGradientBrush(new Point(0, -1), new Point(0, Height + 1), Color.FromArgb(a, T.TintTop), Color.FromArgb(a, T.TintBottom))) g.FillRectangle(b, r);
            if (!T.Glow.IsEmpty) Gfx.Glow(g, new PointF(Width * 0.92f, -Height * 0.05f), Math.Max(Width, Height) * 0.6f, T.Glow);
            if (!T.Glow2.IsEmpty) Gfx.Glow(g, new PointF(Width * 0.05f, Height * 1.05f), Math.Max(Width, Height) * 0.45f, T.Glow2);
            if (!T.Flat)
                using (var b = new LinearGradientBrush(new Point(0, 0), new Point(0, (int)(Height * 0.45f) + 1), Color.FromArgb(T.Dark ? 16 : 40, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                    g.FillRectangle(b, 0, 0, Width, (int)(Height * 0.45f));
            Color rim = T.Neon ? Gfx.WithAlpha(T.Accent, 200) : (T.Dark ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0));
            using (var p = Gfx.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius)) using (var pen = new Pen(rim, T.Neon ? 1.6f * k : 1f)) g.DrawPath(pen, p);
        }

        /// <summary>A soft rounded "chip": the search field, buttons and tiles.</summary>
        protected void Chip(Graphics g, RectangleF r, float radius, bool hot)
        {
            if (Liquid && !Moving && glassCache != null && r.Width >= 24 && r.Height >= 24 && TryLiquidChip(g, r, radius, hot)) return;
            Color fill = T.Dark ? Color.FromArgb(hot ? 34 : 20, 255, 255, 255) : Color.FromArgb(hot ? 150 : 110, 255, 255, 255);
            Color line = T.Dark ? Color.FromArgb(hot ? 50 : 28, 255, 255, 255) : Color.FromArgb(hot ? 34 : 20, 0, 0, 0);
            using (var p = Gfx.Round(r, radius)) { using (var b = new SolidBrush(fill)) g.FillPath(b, p); using (var pen = new Pen(line, 1f)) g.DrawPath(pen, p); }
        }

        /// <summary>A tile or field made of a small lens of liquid glass over the window's own glass.</summary>
        bool TryLiquidChip(Graphics g, RectangleF r, float radius, bool hot)
        {
            try
            {
                var ri = Rectangle.Round(r);
                if (ri.X < 0 || ri.Y < 0 || ri.Right > glassCache.Width || ri.Bottom > glassCache.Height) return false;
                string key = ri.ToString();
                LiquidGlass lg;
                if (!chipGlass.TryGetValue(key, out lg))
                {
                    if (chipGlass.Count > 60) { foreach (var v in chipGlass.Values) v.Dispose(); chipGlass.Clear(); }
                    lg = new LiquidGlass();
                    chipGlass[key] = lg;
                }
                lg.Update(glassCache, glassCache, ri, ri.Width, ri.Height, radius, k * 0.6f, T.Dark, 0.1f);
                if (lg.Glass == null) return false;
                g.DrawImageUnscaled(lg.Glass, ri.X, ri.Y);
                using (var p = Gfx.Round(r, radius))
                {
                    using (var b = new SolidBrush(T.Dark ? Color.FromArgb(hot ? 34 : 16, 255, 255, 255) : Color.FromArgb(hot ? 90 : 50, 255, 255, 255))) g.FillPath(b, p);
                    using (var pen = new Pen(T.Dark ? Color.FromArgb(hot ? 60 : 30, 255, 255, 255) : Color.FromArgb(hot ? 40 : 22, 0, 0, 0), 1f)) g.DrawPath(pen, p);
                }
                return true;
            }
            catch { return false; }
        }

        protected void AccentButton(Graphics g, RectangleF r, string text, Font f, bool hot)
        {
            using (var p = Gfx.Round(r, r.Height / 2))
            {
                using (var b = new LinearGradientBrush(r, P.Accent, P.Accent2, 0f)) g.FillPath(b, p);
                if (hot) using (var b = new SolidBrush(Color.FromArgb(36, 255, 255, 255))) g.FillPath(b, p);
            }
            using (var b = new SolidBrush(Color.White)) g.DrawString(text, f, b, r, Gfx.Center);
        }

        protected void Close(Graphics g, RectangleF r, bool hot)
        {
            if (hot) Chip(g, r, r.Height / 2, true);
            float s = r.Width * 0.18f, cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            using (var pen = new Pen(hot ? P.Text : P.Sub, 1.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            { g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s); g.DrawLine(pen, cx + s, cy - s, cx - s, cy + s); }
        }

        protected override void OnPaint(PaintEventArgs e) { Gfx.Setup(e.Graphics); PaintAll(e.Graphics); }
        protected virtual void PaintAll(Graphics g) { PaintGlass(g); }

        /// <summary>The window as a picture (used for screenshots).</summary>
        public Bitmap Render()
        {
            var bmp = new Bitmap(Width, Height);
            using (var g = Graphics.FromImage(bmp)) { Gfx.Setup(g); PaintAll(g); }
            return bmp;
        }
    }

    // =================================================================== search launcher
    internal class LauncherForm : GlassForm
    {
        public const string AppsTag = "::apps";
        readonly List<KeyValuePair<DesktopItem, string>> all;
        readonly List<DesktopItem> shown = new List<DesktopItem>();
        readonly HashSet<DesktopItem> appSet = new HashSet<DesktopItem>();
        int filter;                       // 0 everything, 1 desktop, 2 apps, 3 widgets
        int pressIndex = -1; Point pressAt; bool dragging, hotChip;
        int[] chipCount = new int[4];
        string query = "";
        int sel, hot = -1, scroll;
        float scrollTarget, scrollPos;                    // smooth scrolling: the grid glides to scrollTarget
        readonly Timer glide, preload;
        protected override bool Moving { get { return (glide != null && glide.Enabled) || draggingThumb; } }
        int preloadAt;
        bool draggingThumb; int thumbGrab;
        readonly List<GlassWindow> wshown = new List<GlassWindow>();   // the Widgets tab
        readonly Dictionary<GlassWindow, Bitmap> thumbs = new Dictionary<GlassWindow, Bitmap>();
        int Count { get { return filter == 3 ? wshown.Count : shown.Count; } }
        bool caretOn = true, closing, hotClose, hotSettings;
        readonly Timer caret;
        const int Cols = 7;

        public LauncherForm(App app, List<KeyValuePair<DesktopItem, string>> items) : base(app)
        {
            all = items;
            foreach (var kv in items) if (kv.Value == AppsTag) appSet.Add(kv.Key);
            chipCount[0] = items.Count; chipCount[2] = appSet.Count; chipCount[1] = items.Count - appSet.Count;
            TopMost = true;
            int w = (int)(700 * k), h = (int)(520 * k);
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            Bounds = new Rectangle(wa.X + (wa.Width - w) / 2, wa.Y + Math.Max(0, (wa.Height - h) / 3), w, h);
            glide = new Timer { Interval = 15 };
            glide.Tick += delegate
            {
                float d = scrollTarget - scrollPos;
                if (Math.Abs(d) < 0.6f) { scrollPos = scrollTarget; glide.Stop(); }
                else scrollPos += d * 0.28f;
                int ns = (int)Math.Round(scrollPos);
                if (ns != scroll) { scroll = ns; InvalidateGrid(); }
            };
            // fetch icons a few at a time in the background, so scrolling never waits for Windows to hand one over
            preload = new Timer { Interval = 20 };
            preload.Tick += delegate
            {
                for (int n = 0; n < 6 && preloadAt < all.Count; n++, preloadAt++) { try { var ic = all[preloadAt].Key.Icon; } catch { } }
                if (preloadAt >= all.Count) preload.Stop();
            };
            caret = new Timer { Interval = 530 };
            caret.Tick += delegate { caretOn = !caretOn; Invalidate(SearchRect); };
            Filter();
            Load += delegate { caret.Start(); preload.Start(); };
            Deactivate += delegate { if (!dragging) Finish(); };
            FormClosed += delegate { caret.Dispose(); glide.Dispose(); preload.Dispose(); foreach (var b in thumbs.Values) if (b != null) b.Dispose(); thumbs.Clear(); };
        }

        // ---------- layout ----------
        int Pad { get { return (int)(16 * k); } }
        Rectangle SearchRect { get { return new Rectangle(Pad, Pad, Width - 2 * Pad - (int)(48 * k), (int)(46 * k)); } }
        Rectangle CloseRect { get { var s = SearchRect; return new Rectangle(s.Right + (int)(10 * k), s.Y + (s.Height - (int)(36 * k)) / 2, (int)(36 * k), (int)(36 * k)); } }
        // ---------- quick actions: a calculator, themes, commands and web search ----------
        class Act { public string Glyph, Title, Hint; public Action Run; }
        readonly List<Act> acts = new List<Act>();
        int ActH { get { return (int)(46 * k); } }
        Rectangle ActRect(int i) { return new Rectangle(Pad, SearchRect.Bottom + (int)(12 * k) + i * (ActH + (int)(6 * k)), Width - 2 * Pad, ActH); }
        int hotAct = -1;

        void BuildActs()
        {
            acts.Clear();
            string q = query.Trim();
            if (q.Length == 0) return;
            double v;
            if (Calc.TryEval(q, out v))
            {
                string res = Math.Abs(v) >= 1e15 || (Math.Abs(v) < 1e-6 && v != 0) ? v.ToString("G6", System.Globalization.CultureInfo.InvariantCulture) : Math.Round(v, 8).ToString("#,0.########", System.Globalization.CultureInfo.InvariantCulture);
                acts.Add(new Act { Glyph = "=", Title = "= " + res, Hint = Lang.L("Enter to copy"), Run = delegate { try { Clipboard.SetText(res.Replace(",", "")); } catch { } Finish(); } });
            }
            string ql = q.ToLowerInvariant();
            foreach (var list in new[] { Themes.All, Themes.Windows })
                foreach (var l in list)
                    if (acts.Count < 3 && ql.Length >= 3 && (l.Name.ToLowerInvariant().StartsWith(ql) || ("theme " + l.Name.ToLowerInvariant()).StartsWith(ql)))
                    {
                        var look = l;
                        acts.Add(new Act { Glyph = "◐", Title = string.Format(Lang.L("Switch to the {0} theme"), l.Name), Hint = l.Desc, Run = delegate { Finish(); Themes.Apply(app.Settings, look); app.Settings.Save(); app.ApplySettings(); } });
                    }
            string[][] cmds =
            {
                new[] { "settings", Lang.L("Open Settings") }, new[] { "organize", Lang.L("Organize desktop") }, new[] { "hide", Lang.L("Hide or show all panels") },
                new[] { "new fence", Lang.L("Make a new fence") }, new[] { "dark", Lang.L("Dark mode") }, new[] { "light", Lang.L("Light mode") },
                new[] { "widget studio", Lang.L("Widget Studio: make your own widget") }, new[] { "marketplace", Lang.L("Marketplace: get more widgets") }, new[] { "code editor", Lang.L("Code editor: write your own widget") },
            };
            foreach (var c in cmds)
                if (acts.Count < 3 && ql.Length >= 3 && c[0].StartsWith(ql))
                {
                    string id = c[0];
                    acts.Add(new Act { Glyph = "›", Title = c[1], Hint = Lang.L("GlassDesk command"), Run = delegate
                    {
                        Finish();
                        if (id == "settings") app.ShowSettings();
                        else if (id == "organize") app.ShowOrganize();
                        else if (id == "hide") app.ToggleVisible();
                        else if (id == "new fence") app.NewFence();
                        else if (id == "widget studio") app.OpenStudio(null); else if (id == "marketplace") app.OpenMarket(null); else if (id == "code editor") app.OpenCode(null);
                        else { app.Settings.Theme = id == "dark" ? "Dark" : "Light"; app.Settings.Save(); app.ApplySettings(); }
                    } });
                }
            if (acts.Count < 3)
                acts.Add(new Act { Glyph = "⌕", Title = string.Format(Lang.L("Search the web for \"{0}\""), q), Hint = shown.Count == 0 ? "Enter" : "Ctrl + Enter", Run = delegate
                {
                    Finish();
                    try { Process.Start(new ProcessStartInfo("https://www.google.com/search?q=" + Uri.EscapeDataString(q)) { UseShellExecute = true }); } catch { }
                } });
        }

        void RunFirstAct() { if (acts.Count > 0) acts[0].Run(); }

        Rectangle GridRect { get { int top = SearchRect.Bottom + (int)(14 * k) + acts.Count * (ActH + (int)(6 * k)); return new Rectangle(Pad, top, Width - 2 * Pad, FooterTop - top - (int)(4 * k)); } }
        int FooterTop { get { return Height - (int)(54 * k); } }
        Rectangle SettingsRect { get { int bw = (int)(140 * k), bh = (int)(34 * k); return new Rectangle(Width - Pad - bw, FooterTop + ((Height - FooterTop) - bh) / 2, bw, bh); } }
        int CellW { get { return (GridRect.Width - (int)(10 * k)) / Cols; } }
        int CellH { get { return (int)(96 * k); } }
        int Rows { get { return (Count + Cols - 1) / Cols; } }
        int CellHFor { get { return CellH; } }
        void InvalidateGrid() { var gr = GridRect; Invalidate(new Rectangle(gr.X, gr.Y, Width - gr.X, gr.Height)); }
        void ScrollTo(float target, bool smooth)
        {
            scrollTarget = Math.Max(0, Math.Min(MaxScroll, target));
            if (!smooth) { scrollPos = scrollTarget; scroll = (int)scrollTarget; glide.Stop(); InvalidateGrid(); }
            else if (!glide.Enabled) glide.Start();
        }
        int MaxScroll { get { return Math.Max(0, Rows * CellH - GridRect.Height); } }
        Rectangle Cell(int i)
        {
            var gr = GridRect;
            return new Rectangle(gr.X + (i % Cols) * CellW, gr.Y + (i / Cols) * CellH - scroll, CellW, CellH);
        }

        // ---------- data ----------
        void Filter()
        {
            string q = query.Trim();
            var starts = new List<DesktopItem>(); var has = new List<DesktopItem>(); var loose = new List<DesktopItem>();
            foreach (var kv in all)
            {
                bool isApp = kv.Value == AppsTag;
                if ((filter == 1 && isApp) || (filter == 2 && !isApp)) continue;
                string n = kv.Key.Name;
                if (q.Length == 0 || n.StartsWith(q, StringComparison.CurrentCultureIgnoreCase)) starts.Add(kv.Key);
                else if (n.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0) has.Add(kv.Key);
                else if (Loose(q, n)) loose.Add(kv.Key);
            }
            shown.Clear(); shown.AddRange(starts); shown.AddRange(has); shown.AddRange(loose);
            wshown.Clear();
            foreach (var w in app.Windows)
                if (w is Widget && (q.Length == 0 || app.PanelName(w).IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0)) wshown.Add(w);
            chipCount[3] = 0; foreach (var w in app.Windows) if (w is Widget) chipCount[3]++;
            BuildActs();
            sel = 0; hot = -1; scroll = 0; scrollPos = scrollTarget = 0; if (glide != null) glide.Stop();
            Invalidate();
        }

        /// <summary>"bdg" finds "Budget 2026" - letters in order, gaps allowed.</summary>
        static bool Loose(string q, string name)
        {
            int j = 0; q = q.ToLowerInvariant(); name = name.ToLowerInvariant();
            foreach (char c in name) if (j < q.Length && c == q[j]) j++;
            return q.Length >= 2 && j == q.Length;
        }

        public void SetQuery(string q) { query = q; Filter(); }
        public void SetFilter(int f) { filter = f; Filter(); }

        // ---------- painting ----------
        protected override void PaintAll(Graphics g)
        {
            PaintGlass(g);
            var fBig = Gfx.F(T.FontName, 16 * k, FontStyle.Regular);
            var fName = Gfx.F(T.FontName, 12 * k, FontStyle.Regular);
            var fSmall = Gfx.F(T.FontName, 11.5f * k, FontStyle.Regular);

            // search field
            var s = SearchRect;
            Chip(g, s, s.Height / 2f, true);
            float ic = 18 * k, ix = s.X + 18 * k, iy = s.Y + (s.Height - ic) / 2;
            using (var pen = new Pen(P.Accent, 2.2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawEllipse(pen, ix, iy, ic * 0.72f, ic * 0.72f);
                g.DrawLine(pen, ix + ic * 0.64f, iy + ic * 0.64f, ix + ic * 0.95f, iy + ic * 0.95f);
            }
            float tx = ix + ic + 14 * k;
            string kbd = "Ctrl + Alt + F";
            SizeF ks = g.MeasureString(kbd, fSmall);
            var kr = new RectangleF(s.Right - ks.Width - 30 * k, s.Y + (s.Height - 24 * k) / 2, ks.Width + 16 * k, 24 * k);
            Chip(g, kr, 7 * k, false);
            using (var b = new SolidBrush(P.Text)) g.DrawString(kbd, fSmall, b, kr, Gfx.Center);
            var textR = new RectangleF(tx, s.Y, kr.X - tx - 10 * k, s.Height);
            if (query.Length == 0)
                using (var b = new SolidBrush(Gfx.WithAlpha(P.Sub, 200))) g.DrawString(Lang.L("Search your desktop and apps…"), fBig, b, textR, Gfx.Left);
            else
                using (var b = new SolidBrush(P.Text)) g.DrawString(query, fBig, b, textR, Gfx.Left);
            if (caretOn)
            {
                float cw = query.Length == 0 ? 0 : g.MeasureString(query, fBig, PointF.Empty, StringFormat.GenericTypographic).Width;
                float cx = Math.Min(textR.Right, tx + cw + 2 * k);
                using (var pen = new Pen(P.Accent, 1.8f * k)) g.DrawLine(pen, cx, s.Y + s.Height * 0.28f, cx, s.Y + s.Height * 0.72f);
            }
            Close(g, CloseRect, hotClose);

            // quick actions
            for (int i = 0; i < acts.Count; i++)
            {
                var ar = ActRect(i);
                bool firstAct = i == 0 && (shown.Count == 0 || acts[0].Glyph == "=");
                if (firstAct)
                    using (var p = Gfx.Round(ar, 12 * k))
                    {
                        using (var b = new LinearGradientBrush(ar, Gfx.WithAlpha(P.Accent, T.Dark ? 70 : 55), Gfx.WithAlpha(P.Accent2, T.Dark ? 40 : 30), 0f)) g.FillPath(b, p);
                        using (var pen = new Pen(Gfx.WithAlpha(P.Accent, 150), 1.2f * k)) g.DrawPath(pen, p);
                    }
                else Chip(g, ar, 12 * k, i == hotAct);
                var gr0 = new RectangleF(ar.X + 10 * k, ar.Y + (ar.Height - 28 * k) / 2, 28 * k, 28 * k);
                using (var p = Gfx.Round(gr0, 8 * k)) using (var b = new LinearGradientBrush(gr0, P.Accent, P.Accent2, 45f)) g.FillPath(b, p);
                using (var b = new SolidBrush(Color.White)) g.DrawString(acts[i].Glyph, Gfx.F(T.FontName, 19 * k, FontStyle.Bold), b, gr0, Gfx.Center);
                var fT = Gfx.F(T.FontName, acts[i].Glyph == "=" ? 17 * k : 14 * k, FontStyle.Bold);
                float hx = ar.Right - 230 * k;
                using (var b = new SolidBrush(P.Text)) g.DrawString(acts[i].Title, fT, b, new RectangleF(gr0.Right + 12 * k, ar.Y, hx - gr0.Right - 16 * k, ar.Height), Gfx.Left);
                using (var b = new SolidBrush(P.Sub)) g.DrawString(acts[i].Hint, fSmall, b, new RectangleF(hx, ar.Y, 218 * k, ar.Height), Gfx.Right);
            }

            // grid of icons
            var gr = GridRect;
            var st = g.Save();
            g.SetClip(gr);
            if (filter == 3) { PaintWidgets(g, gr, fName, fSmall); goto bar; }
            if (shown.Count == 0 && acts.Count == 0)
                using (var b = new SolidBrush(P.Sub)) g.DrawString(query.Length == 0 ? Lang.L("Your desktop is empty") : string.Format(Lang.L("Nothing on your desktop matches \"{0}\""), query), fBig, b, gr, Gfx.Center);
            int first = Math.Max(0, scroll / CellH * Cols), last = Math.Min(shown.Count, ((scroll + gr.Height) / CellH + 1) * Cols);
            for (int i = first; i < last; i++)
            {
                var c = Cell(i);
                var box = new RectangleF(c.X + 3 * k, c.Y + 3 * k, c.Width - 6 * k, c.Height - 6 * k);
                if (Liquid && !Moving)
                {
                    // liquid glass: every app sits on its own little lens of glass
                    Chip(g, box, 12 * k, i == hot || i == sel);
                    if (i == sel) using (var p = Gfx.Round(box, 12 * k)) using (var pen = new Pen(Gfx.WithAlpha(P.Accent, 170), 1.4f * k)) g.DrawPath(pen, p);
                }
                else if (i == sel)
                    using (var p = Gfx.Round(box, 12 * k))
                    {
                        using (var b = new LinearGradientBrush(box, Gfx.WithAlpha(P.Accent, T.Dark ? 70 : 55), Gfx.WithAlpha(P.Accent2, T.Dark ? 40 : 30), 45f)) g.FillPath(b, p);
                        using (var pen = new Pen(Gfx.WithAlpha(P.Accent, 150), 1.2f * k)) g.DrawPath(pen, p);
                    }
                else if (i == hot) Chip(g, box, 12 * k, false);
                var it = shown[i];
                int isz = (int)(44 * k);
                var ir = new Rectangle(c.X + (c.Width - isz) / 2, c.Y + (int)(12 * k), isz, isz);
                var icon = it.Icon;
                if (icon != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(icon, ir); }
                else
                {
                    // no icon (only in screenshots): a tile with the first letter
                    using (var p = Gfx.Round(ir, 10 * k)) using (var b = new LinearGradientBrush(ir, P.Accent, P.Accent2, 45f)) g.FillPath(b, p);
                    using (var b = new SolidBrush(Color.White)) g.DrawString(it.Name.Substring(0, Math.Min(1, it.Name.Length)).ToUpperInvariant(), Gfx.F(T.FontName, 18 * k, FontStyle.Bold), b, ir, Gfx.Center);
                }
                using (var b = new SolidBrush(P.Text))
                    g.DrawString(it.Name, fName, b, new RectangleF(c.X + 6 * k, ir.Bottom + 6 * k, c.Width - 12 * k, 20 * k), new StringFormat(Gfx.Center) { Trimming = StringTrimming.EllipsisCharacter });
            }
            bar:
            g.Restore(st);
            // scroll bar (drag it, or click the track to jump)
            if (MaxScroll > 0)
            {
                var th = ThumbRect;
                bool big = draggingThumb || new RectangleF(th.X - 8 * k, gr.Y, th.Width + 16 * k, gr.Height).Contains(PointToClient(Cursor.Position));
                float w0 = big ? 6 * k : 4 * k;
                Gfx.FillRound(g, Gfx.WithAlpha(P.Text, big ? 120 : 60), new RectangleF(th.Right - w0, th.Y, w0, th.Height), w0 / 2);
            }

            // footer
            using (var pen = new Pen(T.Dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(18, 0, 0, 0))) g.DrawLine(pen, Pad, FooterTop, Width - Pad, FooterTop);
            // filter chips: everything / desktop / installed apps
            for (int c = 0; c < 4; c++)
            {
                var cr = ChipRect(c);
                if (c == filter)
                    using (var p = Gfx.Round(cr, cr.Height / 2)) using (var b = new LinearGradientBrush(cr, Gfx.WithAlpha(P.Accent, 200), Gfx.WithAlpha(P.Accent2, 200), 0f)) g.FillPath(b, p);
                else Chip(g, cr, cr.Height / 2, cr.Contains(PointToClient(Cursor.Position)));
                using (var b = new SolidBrush(c == filter ? Color.White : P.Text))
                    g.DrawString(ChipLabel(c), fSmall, b, cr, Gfx.Center);
            }
            using (var b = new SolidBrush(P.Sub))
                g.DrawString(Lang.L(filter == 3 ? "Click a widget to add or remove it" : "Drag an app onto a fence to add it"), fSmall, b,
                    new RectangleF(ChipRect(3).Right + 12 * k, FooterTop, SettingsRect.X - ChipRect(3).Right - 16 * k, Height - FooterTop), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter });
            var sr = SettingsRect;
            Chip(g, sr, 9 * k, hotSettings);
            DrawGear(g, new PointF(sr.X + 20 * k, sr.Y + sr.Height / 2f), 6.5f * k);
            using (var b = new SolidBrush(P.Text)) g.DrawString(Lang.L("Open Settings"), fSmall, b, new RectangleF(sr.X + 32 * k, sr.Y, sr.Width - 36 * k, sr.Height), Gfx.Left);
        }

        string ChipLabel(int c) { return Lang.L(c == 0 ? "All" : c == 1 ? "Desktop" : c == 2 ? "Apps" : "Widgets") + "  " + chipCount[c]; }
        RectangleF[] chipRects;
        /// <summary>Measured once: measuring text on every paint made the window slow.</summary>
        RectangleF ChipRect(int c)
        {
            if (chipRects == null) { chipRects = new RectangleF[4]; for (int i = 0; i < 4; i++) chipRects[i] = MeasureChip(i); }
            return chipRects[c];
        }
        RectangleF MeasureChip(int c)
        {
            float x = Pad;
            using (var g = CreateGraphics())
                for (int i = 0; i < c; i++) x += g.MeasureString(ChipLabel(i), Gfx.F(T.FontName, 11.5f * k, FontStyle.Regular)).Width + 26 * k + 6 * k;
            float w;
            using (var g = CreateGraphics()) w = g.MeasureString(ChipLabel(c), Gfx.F(T.FontName, 11.5f * k, FontStyle.Regular)).Width + 26 * k;
            float h = 30 * k;
            return new RectangleF(x, FooterTop + ((Height - FooterTop) - h) / 2, w, h);
        }

        RectangleF ThumbRect
        {
            get
            {
                var gr = GridRect;
                float trackH = gr.Height, thumbH = Math.Max(30 * k, trackH * gr.Height / Math.Max(1, Rows * CellH));
                float y = gr.Y + (trackH - thumbH) * scroll / Math.Max(1, MaxScroll);
                return new RectangleF(Width - Pad / 2f - 7 * k, y, 8 * k, thumbH);
            }
        }

        // ---------- the Widgets tab: a live picture of every widget; click to put it on the desktop or take it off ----------
        void PaintWidgets(Graphics g, Rectangle gr, Font fName, Font fSmall)
        {
            if (wshown.Count == 0) { using (var b = new SolidBrush(P.Sub)) g.DrawString(Lang.L("No widget matches"), fName, b, gr, Gfx.Center); return; }
            int first = Math.Max(0, scroll / CellH * Cols), last = Math.Min(wshown.Count, ((scroll + gr.Height) / CellH + 1) * Cols);
            for (int i = first; i < last; i++)
            {
                var c = Cell(i);
                var box = new RectangleF(c.X + 3 * k, c.Y + 3 * k, c.Width - 6 * k, c.Height - 6 * k);
                var w = wshown[i];
                bool on = app.WantsShown(w);
                if (Liquid && !Moving || i == sel || i == hot) Chip(g, box, 12 * k, i == sel || i == hot);
                // a small live picture of the widget
                Bitmap th;
                if (!thumbs.TryGetValue(w, out th))
                {
                    th = null;
                    try { if (w.Width > 4) th = w.RenderBitmap(); } catch { }
                    thumbs[w] = th;
                }
                var ir = new RectangleF(c.X + 8 * k, c.Y + 8 * k, c.Width - 16 * k, c.Height - 36 * k);
                if (th != null)
                {
                    float sc = Math.Min(ir.Width / th.Width, ir.Height / th.Height);
                    var dst = new RectangleF(ir.X + (ir.Width - th.Width * sc) / 2, ir.Y + (ir.Height - th.Height * sc) / 2, th.Width * sc, th.Height * sc);
                    var cm = new System.Drawing.Imaging.ColorMatrix { Matrix33 = on ? 1f : 0.45f };
                    using (var ia = new System.Drawing.Imaging.ImageAttributes())
                    {
                        ia.SetColorMatrix(cm);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(th, Rectangle.Round(dst), 0, 0, th.Width, th.Height, GraphicsUnit.Pixel, ia);
                    }
                }
                else
                {
                    var tile = new RectangleF(ir.X + ir.Width * 0.2f, ir.Y + 4 * k, ir.Width * 0.6f, ir.Height - 8 * k);
                    using (var pp = Gfx.Round(tile, 12 * k)) using (var b = new LinearGradientBrush(tile, Gfx.WithAlpha(P.Accent, on ? 230 : 110), Gfx.WithAlpha(P.Accent2, on ? 230 : 110), 45f)) g.FillPath(b, pp);
                    string nm = app.PanelName(w);
                    using (var b = new SolidBrush(Color.White)) g.DrawString(nm.Substring(0, Math.Min(1, nm.Length)), Gfx.F(T.FontName, 20 * k, FontStyle.Bold), b, tile, Gfx.Center);
                }
                // on / off badge
                float bs = 18 * k; var badge = new RectangleF(box.Right - bs - 4 * k, box.Y + 4 * k, bs, bs);
                using (var b = new SolidBrush(on ? P.Accent : Color.FromArgb(150, 90, 90, 100))) g.FillEllipse(b, badge);
                using (var pen = new Pen(Color.White, 1.8f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    float cx = badge.X + bs / 2, cy = badge.Y + bs / 2, q = bs * 0.24f;
                    if (on) g.DrawLines(pen, new[] { new PointF(cx - q, cy), new PointF(cx - q * 0.2f, cy + q * 0.8f), new PointF(cx + q * 1.1f, cy - q * 0.8f) });
                    else { g.DrawLine(pen, cx - q, cy, cx + q, cy); g.DrawLine(pen, cx, cy - q, cx, cy + q); }
                }
                using (var b = new SolidBrush(on ? P.Text : P.Sub))
                    g.DrawString(app.PanelName(w), fName, b, new RectangleF(c.X + 4 * k, c.Bottom - 28 * k, c.Width - 8 * k, 20 * k), new StringFormat(Gfx.Center) { Trimming = StringTrimming.EllipsisCharacter });
            }
        }

        void ToggleWidget(int i)
        {
            if (i < 0 || i >= wshown.Count) return;
            var w = wshown[i];
            app.SetWidgetShown(w, !app.WantsShown(w));
            Bitmap old; if (thumbs.TryGetValue(w, out old) && old != null) old.Dispose();
            thumbs.Remove(w);
            Invalidate();
        }

        void DrawGear(Graphics g, PointF c, float r)
        {
            using (var pen = new Pen(P.Sub, 1.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawEllipse(pen, c.X - r * 0.62f, c.Y - r * 0.62f, r * 1.24f, r * 1.24f);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    g.DrawLine(pen, c.X + (float)Math.Cos(a) * r * 0.78f, c.Y + (float)Math.Sin(a) * r * 0.78f, c.X + (float)Math.Cos(a) * r * 1.1f, c.Y + (float)Math.Sin(a) * r * 1.1f);
                }
            }
        }

        // ---------- input ----------
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar)) { query += e.KeyChar; caretOn = true; Filter(); e.Handled = true; }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int n = Count;
            switch (e.KeyCode)
            {
                case Keys.Escape: if (query.Length > 0) SetQuery(""); else Finish(); break;
                case Keys.Back:
                    if (query.Length > 0)
                    {
                        if (e.Control) { string t = query.TrimEnd(); int i = t.LastIndexOf(' '); query = i < 0 ? "" : t.Substring(0, i + 1); }
                        else query = query.Substring(0, query.Length - 1);
                        Filter();
                    }
                    break;
                case Keys.V: if (e.Control) { try { string t = Clipboard.GetText(); if (!string.IsNullOrEmpty(t)) SetQuery(query + t.Split('\r', '\n')[0]); } catch { } } else return; break;
                case Keys.Right: Move(1); break;
                case Keys.Left: Move(-1); break;
                case Keys.Down: Move(Cols); break;
                case Keys.Up: Move(-Cols); break;
                case Keys.Enter:
                    if (e.Control || (acts.Count > 0 && (shown.Count == 0 || acts[0].Glyph == "="))) RunFirstAct();
                    else if (filter == 3) ToggleWidget(sel);
                    else Open(sel, e.Shift);
                    break;
                default: return;
            }
            e.Handled = true; e.SuppressKeyPress = e.KeyCode != Keys.V || e.Control;
        }

        void Move(int d)
        {
            if (Count == 0) return;
            sel = Math.Max(0, Math.Min(Count - 1, sel + d));
            int top = (sel / Cols) * CellH, gh = GridRect.Height;
            float t = scrollTarget;
            if (top < t) t = top;
            else if (top + CellH > t + gh) t = top + CellH - gh;
            ScrollTo(t, true);
            Invalidate();
        }

        int HitItem(Point p)
        {
            if (!GridRect.Contains(p)) return -1;
            var gr = GridRect;
            int col = (p.X - gr.X) / CellW, row = (p.Y - gr.Y + scroll) / CellH;
            if (col < 0 || col >= Cols) return -1;
            int i = row * Cols + col;
            return i < Count ? i : -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (MaxScroll > 0)
            {
                var th = ThumbRect; var gr = GridRect;
                var track = new RectangleF(th.X - 6 * k, gr.Y, th.Width + 12 * k, gr.Height);
                if (track.Contains(e.Location))
                {
                    if (!th.Contains(e.Location))   // clicked the track: jump so the thumb centers there
                        ScrollTo((e.Y - gr.Y - th.Height / 2) / Math.Max(1f, gr.Height - th.Height) * MaxScroll, false);
                    draggingThumb = true; thumbGrab = e.Y - (int)ThumbRect.Y; Capture = true; pressIndex = -1; return;
                }
            }
            pressIndex = filter == 3 ? -1 : HitItem(e.Location); pressAt = e.Location;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

        /// <summary>Drag an app or file out onto a fence. The launcher turns see-through and click-through while you drag.</summary>
        void StartDrag(int i)
        {
            var it = shown[i];
            if (it.IsRecycleBin) return;
            dragging = true;
            int ex = 0;
            try
            {
                if (Native.IsWindows) { ex = GetWindowLong(Handle, -20); SetWindowLong(Handle, -20, ex | 0x20 | 0x80000); }
                Opacity = 0.25;
                var data = new DataObject(DataFormats.FileDrop, new[] { it.Path });
                // an app's Start menu shortcut is copied (never moved); a desktop item can also be pinned
                var eff = appSet.Contains(it) ? DragDropEffects.Copy : DragDropEffects.Copy | DragDropEffects.Link;
                var result = DoDragDrop(data, eff);
                if (result != DragDropEffects.None) { Finish(); return; }
            }
            catch (Exception exn) { Program.Log(exn); }
            finally
            {
                dragging = false; pressIndex = -1;
                if (!closing && IsHandleCreated)
                {
                    if (Native.IsWindows) SetWindowLong(Handle, -20, ex);
                    Opacity = 1; Activate();
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (draggingThumb)
            {
                var gr = GridRect; float thH = ThumbRect.Height;
                ScrollTo((e.Y - thumbGrab - gr.Y) / Math.Max(1f, gr.Height - thH) * MaxScroll, false);
                return;
            }
            if (pressIndex >= 0 && e.Button == MouseButtons.Left && !dragging &&
                (Math.Abs(e.X - pressAt.X) > 6 || Math.Abs(e.Y - pressAt.Y) > 6)) { StartDrag(pressIndex); return; }
            int ha = -1; for (int a = 0; a < acts.Count; a++) if (ActRect(a).Contains(e.Location)) ha = a;
            if (ha != hotAct) { hotAct = ha; Invalidate(); }
            int h = HitItem(e.Location);
            bool hc = CloseRect.Contains(e.Location), hs = SettingsRect.Contains(e.Location);
            if (h != hot || hc != hotClose || hs != hotSettings) { hot = h; hotClose = hc; hotSettings = hs; Invalidate(); }
            Cursor = h >= 0 || hc || hs || ha >= 0 ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; hotClose = hotSettings = false; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (draggingThumb) { draggingThumb = false; Capture = false; InvalidateGrid(); pressIndex = -1; return; }
            base.OnMouseUp(e);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            // one notch moves about a row, gliding there; touchpads send small steps and move smoothly too
            ScrollTo(scrollTarget - e.Delta * CellH * 0.9f / 120f, true);
            hot = -1;
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            bool wasPress = pressIndex >= 0 || HitItem(e.Location) < 0; pressIndex = -1;
            if (!wasPress) return;   // the mouse went down somewhere else (or a drag just ended)
            if (CloseRect.Contains(e.Location)) { Finish(); return; }
            for (int c = 0; c < 4; c++) if (ChipRect(c).Contains(e.Location)) { filter = c; Filter(); return; }
            for (int a = 0; a < acts.Count; a++) if (ActRect(a).Contains(e.Location)) { acts[a].Run(); return; }
            if (SettingsRect.Contains(e.Location)) { Finish(); app.ShowSettings(); return; }
            int i = HitItem(e.Location);
            if (i >= 0 && filter == 3) { ToggleWidget(i); return; }
            if (i >= 0) Open(i, ModifierKeys == Keys.Shift);
        }

        void Open(int i, bool reveal)
        {
            if (i < 0 || i >= shown.Count) return;
            var it = shown[i];
            try
            {
                if (it.IsRecycleBin) Process.Start("explorer.exe", "shell:RecycleBinFolder");
                else if (reveal) Process.Start("explorer.exe", "/select,\"" + it.Path + "\"");
                else Process.Start(new ProcessStartInfo(it.Path) { UseShellExecute = true });
            }
            catch (Exception ex) { MessageBox.Show("Could not open \"" + it.Name + "\".\n\n" + ex.Message, "GlassDesk"); }
            Finish();
        }

        void Finish() { if (closing) return; closing = true; Close(); }
    }

    // =================================================================== welcome screen
    internal class WelcomeForm : GlassForm
    {
        int hotBtn = -1;   // 0 close, 1 settings, 2 get started
        readonly Timer fade;
        Point dragFrom; bool dragging;
        /// <summary>One card: an icon name (see DrawTipIcon), a title and a sentence.</summary>
        public class Tip { public string Icon, Title, Text; public Tip(string icon, string title, string text) { Icon = icon; Title = title; Text = text; } }
        readonly List<Tip> Tips;
        readonly string head, sub, okText;

        public WelcomeForm(App app) : this(app, string.Format(Lang.L("Welcome to GlassDesk {0}"), App.Version), Lang.L("A few things to try first."), new List<Tip>
        {
            new Tip("dock", Lang.L("Your dock is on"), Lang.L("Apps, open windows, fences and widgets at the bottom. Right-click it for options.")),
            new Tip("fences", Lang.L("Fences tidy your desktop"), Lang.L("Icons are sorted by type. Drag a fence's title onto the dock to keep it there.")),
            new Tip("palette", Lang.L("Make it yours"), Lang.L("Themes, liquid glass and a style for each widget. Right-click a widget → Style.")),
            new Tip("shield", Lang.L("Something wrong? Ctrl + Alt + X"), Lang.L("Turns the dock off and brings the taskbar and every panel back on screen.")),
        }, Lang.L("Get started")) { }

        /// <summary>The same window, used after an update to show what's new since the version you had.</summary>
        public WelcomeForm(App app, string head, string sub, List<Tip> tips, string okText) : base(app)
        {
            this.head = head; this.sub = sub; Tips = tips; this.okText = okText;
            ShowInTaskbar = true; TopMost = true;
            if (app.AppIcon != null) Icon = app.AppIcon;
            int rows = Math.Max(2, (tips.Count + 1) / 2);
            int w = (int)(640 * k), h = (int)((500 + (rows - 2) * 120) * k);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            h = Math.Min(h, wa.Height - 20);
            Bounds = new Rectangle(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2, w, h);
            Opacity = app.Preview ? 1 : 0;
            fade = new Timer { Interval = 15 };
            fade.Tick += delegate { Opacity = Math.Min(1, Opacity + 0.08); if (Opacity >= 1) fade.Stop(); };
            // the intro: title slides down, the four cards rise in one after another, the logo keeps a soft glow
            anim = new Timer { Interval = 16 };
            anim.Tick += delegate { Invalidate(); if (AnimT > 6f && app.Settings.LowPower) anim.Stop(); };
            Shown += delegate { fade.Start(); animStart = Environment.TickCount; anim.Start(); };
            FormClosed += delegate { fade.Dispose(); anim.Dispose(); };
            if (app.Preview) { float pt; animStart = Environment.TickCount - (float.TryParse(Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_ANIM"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pt) ? (int)(pt * 1000) : 100000); }   // screenshots: the finished screen
        }
        readonly Timer anim;
        int animStart = Environment.TickCount;
        float AnimT { get { return (Environment.TickCount - animStart) / 1000f; } }
        /// <summary>0..1 progress of a piece of the intro that starts at <paramref name="delay"/> seconds, eased with a little overshoot.</summary>
        float Step(float delay, float len)
        {
            float t = Math.Max(0, Math.Min(1, (AnimT - delay) / len));
            float c = 1.6f; t -= 1; return 1 + (c + 1) * t * t * t + c * t * t;   // ease-out-back
        }
        static float Clamp01(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

        int Pad { get { return (int)(34 * k); } }
        Rectangle CloseRect { get { return new Rectangle(Width - (int)(50 * k), (int)(14 * k), (int)(36 * k), (int)(36 * k)); } }
        Rectangle StartRect { get { int bw = (int)(150 * k), bh = (int)(42 * k); return new Rectangle(Width - Pad - bw, Height - Pad - bh, bw, bh); } }
        int settingsW;
        Rectangle SettingsRect
        {
            get
            {
                if (settingsW == 0) using (var bm = new Bitmap(1, 1)) using (var mg = Graphics.FromImage(bm)) settingsW = (int)Math.Max(140 * k, mg.MeasureString(Lang.L("Open Settings"), Gfx.F(T.FontName, 13.5f * k, FontStyle.Bold)).Width + 36 * k);
                var s = StartRect; return new Rectangle(s.X - settingsW - (int)(12 * k), s.Y, settingsW, s.Height);
            }
        }

        protected override void PaintAll(Graphics g)
        {
            PaintGlass(g);
            // logo with a glow behind it
            int ls = (int)(64 * k);
            var lr = new Rectangle(Pad, Pad + (int)(6 * k), ls, ls);
            float pulse = 0.5f + 0.5f * (float)Math.Sin(AnimT * 2.2), pop = Step(0f, 0.6f);
            Gfx.Glow(g, new PointF(lr.X + ls / 2f, lr.Y + ls / 2f), ls * (1.1f + 0.35f * pulse), Gfx.WithAlpha(P.Accent, (int)(Clamp01(pop) * (50 + 50 * pulse))));
            using (var logo = App.LogoBitmap(256, P.Accent))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                float s = Math.Max(0.01f, pop), cx = lr.X + ls / 2f, cy = lr.Y + ls / 2f;
                var st0 = g.Save(); g.TranslateTransform(cx, cy); g.RotateTransform((1 - Clamp01(pop)) * -25); g.ScaleTransform(s, s); g.TranslateTransform(-cx, -cy);
                g.DrawImage(logo, lr); g.Restore(st0);
            }
            float tx = lr.Right + 18 * k;
            var stT = g.Save(); float tIn = Step(0.15f, 0.55f);
            g.TranslateTransform((1 - tIn) * 40 * k, 0);
            if (tIn < 1) g.SetClip(new RectangleF(tx, 0, (Width - tx) * Clamp01(tIn * 1.2f), Height));
            using (var b = new SolidBrush(P.Text))
                g.DrawString(head, Gfx.F(T.DisplayFont, 28 * k, FontStyle.Bold), b, new RectangleF(tx, lr.Y - 2 * k, Width - tx - 60 * k, 40 * k), Gfx.Left);
            using (var b = new SolidBrush(P.Sub))
                g.DrawString(sub, Gfx.F(T.FontName, 14.5f * k, FontStyle.Regular), b, new RectangleF(tx, lr.Y + 38 * k, Width - tx - 40 * k, 24 * k), Gfx.Left);
            g.Restore(stT);
            Close(g, CloseRect, hotBtn == 0);

            // the tips, two in a row
            int rows = Math.Max(2, (Tips.Count + 1) / 2);
            float gap = 14 * k, top = lr.Bottom + 30 * k;
            float tw = (Width - 2 * Pad - gap) / 2f, th = (StartRect.Y - 26 * k - top - gap * (rows - 1)) / rows;
            var fT = Gfx.F(T.FontName, 15 * k, FontStyle.Bold); var fD = Gfx.F(T.FontName, 12.5f * k, FontStyle.Regular);
            for (int i = 0; i < Tips.Count; i++)
            {
                var r = new RectangleF(Pad + (i % 2) * (tw + gap), top + (i / 2) * (th + gap), tw, th);
                float ci = Step(0.35f + i * 0.12f, 0.6f);
                if (ci <= 0.001f) continue;
                var stC = g.Save();
                float ccx = r.X + r.Width / 2, ccy = r.Y + r.Height / 2, sc = 0.85f + 0.15f * ci;
                g.TranslateTransform(ccx, ccy + (1 - ci) * 40 * k); g.ScaleTransform(sc, sc); g.TranslateTransform(-ccx, -ccy);
                Chip(g, r, 14 * k, false);
                // a light sweeps across each card once, just after it lands
                float sw = Clamp01((AnimT - 0.75f - i * 0.12f) / 0.7f);
                if (sw > 0 && sw < 1)
                    using (var path = Gfx.Round(r, 14 * k))
                    {
                        var stS = g.Save(); g.SetClip(path, CombineMode.Intersect);
                        float bx = r.X - r.Width * 0.3f + r.Width * 1.6f * sw;
                        using (var lg = new LinearGradientBrush(new PointF(bx - 40 * k, 0), new PointF(bx + 40 * k, 0), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                        {
                            var cb = new ColorBlend(3); cb.Colors = new[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb((int)(60 * (1 - sw)), 255, 255, 255), Color.FromArgb(0, 255, 255, 255) }; cb.Positions = new[] { 0f, 0.5f, 1f };
                            lg.InterpolationColors = cb; g.FillRectangle(lg, bx - 40 * k, r.Y, 80 * k, r.Height);
                        }
                        g.Restore(stS);
                    }
                float d = 40 * k;
                var ic = new RectangleF(r.X + 16 * k, r.Y + 16 * k, d, d);
                using (var p = Gfx.Round(ic, 11 * k)) using (var b = new LinearGradientBrush(ic, P.Accent, P.Accent2, 45f)) g.FillPath(b, p);
                DrawTipIcon(g, Tips[i].Icon, ic);
                float x = ic.Right + 14 * k;
                // long titles (other languages) get a slightly smaller font instead of being cut off
                var ft = fT; float avail = r.Right - x - 12 * k;
                for (float sz = 15; sz > 11 && g.MeasureString(Tips[i].Title, ft).Width > avail; sz -= 0.5f) ft = Gfx.F(T.FontName, sz * k, FontStyle.Bold);
                using (var b = new SolidBrush(P.Text)) g.DrawString(Tips[i].Title, ft, b, new RectangleF(x, r.Y + 14 * k, avail, 22 * k), Gfx.Left);
                using (var b = new SolidBrush(P.Sub)) g.DrawString(Tips[i].Text, fD, b, new RectangleF(x, r.Y + 38 * k, r.Right - x - 14 * k, r.Height - 44 * k), Gfx.TopLeftWrap);
                g.Restore(stC);
            }

            // buttons
            var fB = Gfx.F(T.FontName, 13.5f * k, FontStyle.Bold);
            using (var b = new SolidBrush(P.Sub))
                g.DrawString("GlassDesk " + App.Version, Gfx.F(T.FontName, 12 * k, FontStyle.Regular), b, new RectangleF(Pad, StartRect.Y, SettingsRect.X - Pad, StartRect.Height), Gfx.Left);
            var sr = SettingsRect;
            Chip(g, sr, sr.Height / 2f, hotBtn == 1);
            using (var b = new SolidBrush(P.Text)) g.DrawString(Lang.L("Open Settings"), fB, b, sr, Gfx.Center);
            AccentButton(g, StartRect, okText, fB, hotBtn == 2);
        }

        void DrawTipIcon(Graphics g, string icon, RectangleF r)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = r.Width * 0.24f;
            using (var pen = new Pen(Color.White, 2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var b = new SolidBrush(Color.White))
            {
                int i = icon == "drop" ? 4 : icon == "palette" ? 3 : icon == "clock" ? 1 : icon == "search" ? 2 : icon == "fences" ? 0 : 5;
                if (i == 5) { MoreIcons(g, icon, cx, cy, s, pen, b); return; }
                if (i == 4)        // liquid glass: a drop
                {
                    using (var p = new GraphicsPath())
                    {
                        p.AddBezier(cx, cy - s * 1.25f, cx + s * 0.35f, cy - s * 0.6f, cx + s, cy - s * 0.1f, cx + s, cy + s * 0.35f);
                        p.AddArc(cx - s, cy - s * 0.65f, 2 * s, 2 * s, 0, 180);
                        p.AddBezier(cx - s, cy + s * 0.35f, cx - s, cy - s * 0.1f, cx - s * 0.35f, cy - s * 0.6f, cx, cy - s * 1.25f);
                        g.DrawPath(pen, p);
                    }
                }
                else if (i == 0)        // fences: four little boxes
                    for (int j = 0; j < 4; j++)
                        using (var p = Gfx.Round(new RectangleF(cx - s + (j % 2) * s * 1.1f, cy - s + (j / 2) * s * 1.1f, s * 0.9f, s * 0.9f), 2.5f * k)) g.DrawPath(pen, p);
                else if (i == 1)   // widgets: a clock
                {
                    g.DrawEllipse(pen, cx - s, cy - s, 2 * s, 2 * s);
                    g.DrawLine(pen, cx, cy, cx, cy - s * 0.6f); g.DrawLine(pen, cx, cy, cx + s * 0.45f, cy + s * 0.2f);
                }
                else if (i == 2)   // search: a magnifier
                {
                    g.DrawEllipse(pen, cx - s, cy - s, s * 1.5f, s * 1.5f);
                    g.DrawLine(pen, cx + s * 0.35f, cy + s * 0.35f, cx + s, cy + s);
                }
                else               // themes: three color drops
                {
                    float d = s * 1.05f;
                    g.FillEllipse(b, cx - d, cy - d * 0.9f, d, d);
                    using (var b2 = new SolidBrush(Color.FromArgb(200, 255, 255, 255))) g.FillEllipse(b2, cx, cy - d * 0.9f, d, d);
                    using (var b3 = new SolidBrush(Color.FromArgb(150, 255, 255, 255))) g.FillEllipse(b3, cx - d / 2, cy - d * 0.05f, d, d);
                }
            }
        }

        /// <summary>Icons for the cards of newer versions.</summary>
        void MoreIcons(Graphics g, string icon, float cx, float cy, float s, Pen pen, Brush b)
        {
            switch (icon)
            {
                case "peek":      // an eye
                case "hide":      // an eye with a line through it
                    using (var p = new GraphicsPath())
                    {
                        p.AddBezier(cx - s * 1.2f, cy, cx - s * 0.6f, cy - s * 0.9f, cx + s * 0.6f, cy - s * 0.9f, cx + s * 1.2f, cy);
                        p.AddBezier(cx + s * 1.2f, cy, cx + s * 0.6f, cy + s * 0.9f, cx - s * 0.6f, cy + s * 0.9f, cx - s * 1.2f, cy);
                        g.DrawPath(pen, p);
                    }
                    g.FillEllipse(b, cx - s * 0.35f, cy - s * 0.35f, s * 0.7f, s * 0.7f);
                    if (icon == "hide") g.DrawLine(pen, cx - s, cy + s, cx + s, cy - s);
                    break;
                case "sliders":   // two sliders
                    g.DrawLine(pen, cx - s, cy - s * 0.45f, cx + s, cy - s * 0.45f); g.FillEllipse(b, cx + s * 0.1f, cy - s * 0.8f, s * 0.7f, s * 0.7f);
                    g.DrawLine(pen, cx - s, cy + s * 0.55f, cx + s, cy + s * 0.55f); g.FillEllipse(b, cx - s * 0.75f, cy + s * 0.2f, s * 0.7f, s * 0.7f);
                    break;
                case "game":      // a gamepad
                    using (var p = Gfx.Round(new RectangleF(cx - s * 1.2f, cy - s * 0.6f, s * 2.4f, s * 1.3f), s * 0.6f)) g.DrawPath(pen, p);
                    g.DrawLine(pen, cx - s * 0.75f, cy, cx - s * 0.25f, cy); g.DrawLine(pen, cx - s * 0.5f, cy - s * 0.25f, cx - s * 0.5f, cy + s * 0.25f);
                    g.FillEllipse(b, cx + s * 0.35f, cy - s * 0.25f, s * 0.3f, s * 0.3f); g.FillEllipse(b, cx + s * 0.65f, cy + s * 0.02f, s * 0.3f, s * 0.3f);
                    break;
                case "broom":     // a sparkle: things made tidy
                    using (var p = new GraphicsPath())
                    {
                        p.AddLines(new[] { new PointF(cx, cy - s * 1.1f), new PointF(cx + s * 0.28f, cy - s * 0.28f), new PointF(cx + s * 1.1f, cy), new PointF(cx + s * 0.28f, cy + s * 0.28f),
                            new PointF(cx, cy + s * 1.1f), new PointF(cx - s * 0.28f, cy + s * 0.28f), new PointF(cx - s * 1.1f, cy), new PointF(cx - s * 0.28f, cy - s * 0.28f) });
                        p.CloseFigure(); g.FillPath(b, p);
                    }
                    break;
                case "shield":    // a shield with a tick
                    using (var p = new GraphicsPath())
                    {
                        p.AddLines(new[] { new PointF(cx, cy - s * 1.15f), new PointF(cx + s, cy - s * 0.7f), new PointF(cx + s * 0.85f, cy + s * 0.3f), new PointF(cx, cy + s * 1.15f),
                            new PointF(cx - s * 0.85f, cy + s * 0.3f), new PointF(cx - s, cy - s * 0.7f) });
                        p.CloseFigure(); g.DrawPath(pen, p);
                    }
                    g.DrawLines(pen, new[] { new PointF(cx - s * 0.4f, cy), new PointF(cx - s * 0.08f, cy + s * 0.32f), new PointF(cx + s * 0.45f, cy - s * 0.3f) });
                    break;
                case "dock":      // a bar with three icons, the middle one bigger
                    using (var p = Gfx.Round(new RectangleF(cx - s * 1.3f, cy + s * 0.25f, s * 2.6f, s * 0.75f), s * 0.3f)) g.DrawPath(pen, p);
                    g.FillRectangle(b, cx - s * 1.0f, cy - s * 0.05f, s * 0.5f, s * 0.5f);
                    g.FillRectangle(b, cx - s * 0.33f, cy - s * 0.55f, s * 0.66f, s * 0.66f);
                    g.FillRectangle(b, cx + s * 0.5f, cy - s * 0.05f, s * 0.5f, s * 0.5f);
                    break;
                case "sizes":     // three squares: small, medium, large
                    using (var p = Gfx.Round(new RectangleF(cx - s * 1.15f, cy + s * 0.25f, s * 0.7f, s * 0.7f), 2 * k)) g.DrawPath(pen, p);
                    using (var p = Gfx.Round(new RectangleF(cx - s * 0.25f, cy - s * 1.0f, s * 1.4f, s * 0.7f), 2 * k)) g.DrawPath(pen, p);
                    using (var p = Gfx.Round(new RectangleF(cx - s * 0.25f, cy - s * 0.05f, s * 1.4f, s * 1.0f), 2 * k)) g.DrawPath(pen, p);
                    break;
                case "vinyl":     // a record
                    g.DrawEllipse(pen, cx - s, cy - s, 2 * s, 2 * s); g.FillEllipse(b, cx - s * 0.3f, cy - s * 0.3f, s * 0.6f, s * 0.6f);
                    break;
                case "photo":     // a picture: a sun over hills
                    using (var p = Gfx.Round(new RectangleF(cx - s * 1.1f, cy - s * 0.85f, s * 2.2f, s * 1.7f), 3 * k)) g.DrawPath(pen, p);
                    g.DrawLines(pen, new[] { new PointF(cx - s * 0.9f, cy + s * 0.6f), new PointF(cx - s * 0.2f, cy - s * 0.1f), new PointF(cx + s * 0.3f, cy + s * 0.35f), new PointF(cx + s * 0.9f, cy - s * 0.2f) });
                    g.FillEllipse(b, cx + s * 0.35f, cy - s * 0.65f, s * 0.4f, s * 0.4f);
                    break;
                case "roll":      // a bar with an arrow up
                    using (var p = Gfx.Round(new RectangleF(cx - s * 1.1f, cy + s * 0.4f, s * 2.2f, s * 0.6f), 3 * k)) g.DrawPath(pen, p);
                    g.DrawLine(pen, cx, cy + s * 0.1f, cx, cy - s * 1.1f); g.DrawLines(pen, new[] { new PointF(cx - s * 0.45f, cy - s * 0.65f), new PointF(cx, cy - s * 1.1f), new PointF(cx + s * 0.45f, cy - s * 0.65f) });
                    break;
                default:          // a star
                    g.FillEllipse(b, cx - s * 0.5f, cy - s * 0.5f, s, s);
                    break;
            }
        }

        int Hit(Point p) { return CloseRect.Contains(p) ? 0 : SettingsRect.Contains(p) ? 1 : StartRect.Contains(p) ? 2 : -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) { Location = new Point(Left + e.X - dragFrom.X, Top + e.Y - dragFrom.Y); return; }
            int h = Hit(e.Location);
            if (h != hotBtn) { hotBtn = h; Invalidate(); }
            Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Hit(e.Location) < 0) { dragging = true; dragFrom = e.Location; }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging) { dragging = false; Invalidate(); return; }
            if (e.Button != MouseButtons.Left) return;
            int h = Hit(e.Location);
            if (h == 0 || h == 2) Close();
            else if (h == 1) { Close(); app.ShowSettings(); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hotBtn != -1) { hotBtn = -1; Invalidate(); } }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) Close(); base.OnKeyDown(e); }
        protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); Invalidate(); }   // the blurred wallpaper behind it moves
    }

    /// <summary>A tiny calculator for the search box: + - * / ^ %, brackets and decimals.</summary>
    internal static class Calc
    {
        public static bool TryEval(string text, out double v)
        {
            v = 0;
            string q = text.Replace(" ", "").Replace("×", "*").Replace("÷", "/").Replace(",", ".");
            if (q.Length < 3) return false;
            bool op = false, digit = false;
            foreach (char c in q)
            {
                if (char.IsDigit(c)) digit = true;
                else if ("+-*/^%".IndexOf(c) >= 0) op = true;
                else if (c != '.' && c != '(' && c != ')') return false;
            }
            if (!op || !digit) return false;
            try
            {
                int i = 0;
                v = Sum(q, ref i);
                return i == q.Length && !double.IsNaN(v) && !double.IsInfinity(v);
            }
            catch { return false; }
        }
        static double Sum(string s, ref int i)
        {
            double v = Prod(s, ref i);
            while (i < s.Length && (s[i] == '+' || s[i] == '-')) { char o = s[i++]; double r = Prod(s, ref i); v = o == '+' ? v + r : v - r; }
            return v;
        }
        static double Prod(string s, ref int i)
        {
            double v = Pow(s, ref i);
            while (i < s.Length && (s[i] == '*' || s[i] == '/' || s[i] == '%'))
            {
                char o = s[i++];
                if (o == '%' && (i >= s.Length || "+-*/)".IndexOf(s[i]) >= 0)) { v /= 100; continue; }   // "20%" = 0.2
                double r = Pow(s, ref i); v = o == '*' ? v * r : o == '/' ? v / r : v % r;
            }
            return v;
        }
        static double Pow(string s, ref int i)
        {
            double v = Unary(s, ref i);
            if (i < s.Length && s[i] == '^') { i++; v = Math.Pow(v, Pow(s, ref i)); }
            return v;
        }
        static double Unary(string s, ref int i)
        {
            if (i < s.Length && s[i] == '-') { i++; return -Unary(s, ref i); }
            if (i < s.Length && s[i] == '+') { i++; return Unary(s, ref i); }
            if (i < s.Length && s[i] == '(') { i++; double v = Sum(s, ref i); if (i >= s.Length || s[i] != ')') throw new FormatException(); i++; return v; }
            int st = i;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
            if (st == i) throw new FormatException();
            return double.Parse(s.Substring(st, i - st), System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
