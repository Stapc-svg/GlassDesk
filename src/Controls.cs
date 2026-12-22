// GlassDesk - small modern controls for the settings window (toggle, slider, segmented, swatch, card, nav item)
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace GlassDesk
{
    internal class Palette
    {
        public bool Dark;
        public Color Bg, Side, Side2, Card, Card2, Text, Sub, Line, Accent, Accent2, Off, Hover;
        static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
        public static Palette From(Theme t)
        {
            var p = new Palette { Dark = t.Dark, Accent = Color.FromArgb(255, t.Accent) };
            // a second, related color for gradients: the accent leaning toward violet
            p.Accent2 = Mix(p.Accent, Color.FromArgb(176, 108, 255), 0.45f);
            var look = Themes.Find(t.LookId) ?? Themes.Find("glassdesk");
            Color black = Color.Black, white = Color.White;
            if (t.Dark)
            {
                Color top = look.DarkTop, bot = look.DarkBottom;
                p.Bg = Mix(bot, top, 0.3f); p.Side = Mix(bot, black, 0.15f); p.Side2 = Mix(bot, black, 0.4f);
                p.Card = Mix(top, white, 0.035f); p.Card2 = Mix(top, bot, 0.5f);
                p.Text = Color.FromArgb(240, 242, 250); p.Sub = Mix(Color.FromArgb(160, 166, 186), top, 0.15f); p.Line = Mix(top, white, 0.11f);
                p.Off = Mix(top, white, 0.22f); p.Hover = Mix(Mix(top, white, 0.07f), p.Accent, 0.12f);
            }
            else
            {
                Color top = look.LightTop, bot = look.LightBottom;
                p.Bg = Mix(bot, top, 0.4f); p.Side = Mix(bot, black, 0.03f); p.Side2 = top;
                p.Card = Mix(top, white, 0.65f); p.Card2 = Mix(top, bot, 0.5f);
                p.Text = Color.FromArgb(20, 22, 34); p.Sub = Color.FromArgb(100, 106, 128); p.Line = Mix(bot, black, 0.09f);
                p.Off = Mix(bot, black, 0.2f); p.Hover = Mix(Mix(bot, black, 0.04f), p.Accent, 0.1f);
            }
            return p;
        }
    }

    internal abstract class SmoothControl : Control
    {
        protected SmoothControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        }
        protected Graphics Prep(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (BackColor.A == 255) g.Clear(BackColor);   // see-through controls let the panel behind them show
            return g;
        }
    }

    internal class ToggleSwitch : SmoothControl
    {
        bool on;
        public Palette P;
        public event EventHandler CheckedChanged;
        public ToggleSwitch(Palette p, float k) { P = p; Size = new Size((int)(44 * k), (int)(24 * k)); Cursor = Cursors.Hand; }
        public bool Checked
        {
            get { return on; }
            set { if (on == value) return; on = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); }
        }
        public void SetSilently(bool v) { on = v; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var r = new RectangleF(1, 1, Width - 2, Height - 2);
            if (on)
                using (var path = Gfx.Round(r, r.Height / 2))
                using (var lg = new LinearGradientBrush(r, P.Accent, P.Accent2, 0f)) g.FillPath(lg, path);
            else Gfx.FillRound(g, P.Off, r, r.Height / 2);
            float d = r.Height - 6;
            float x = on ? r.Right - d - 3 : r.X + 3;
            using (var b = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillEllipse(b, x, r.Y + 4, d, d);
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x, r.Y + 3, d, d);
        }
        protected override void OnClick(EventArgs e) { base.OnClick(e); Checked = !Checked; }
    }

    internal class Slider : SmoothControl
    {
        public int Min, Max, Step = 1; int val;
        public Palette P;
        public event EventHandler ValueChanged;
        bool down;
        public Slider(Palette p, float k, int min, int max, int v) { P = p; Min = min; Max = max; val = v; Size = new Size((int)(200 * k), (int)(24 * k)); Cursor = Cursors.Hand; }
        public int Value
        {
            get { return val; }
            set { int v = Math.Max(Min, Math.Min(Max, (int)Math.Round(value / (double)Step) * Step)); if (v == val) return; val = v; Invalidate(); if (ValueChanged != null) ValueChanged(this, EventArgs.Empty); }
        }
        float Knob { get { return Height - 6; } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float k = Knob, x0 = k / 2 + 1, x1 = Width - k / 2 - 1, cy = Height / 2f;
            float f = (val - Min) / (float)Math.Max(1, Max - Min);
            float kx = x0 + (x1 - x0) * f;
            Gfx.FillRound(g, P.Off, new RectangleF(x0, cy - 2, x1 - x0, 4), 2);
            if (kx - x0 > 2)
                using (var lg = new LinearGradientBrush(new PointF(x0 - 1, 0), new PointF(kx + 1, 0), P.Accent2, P.Accent))
                using (var path = Gfx.Round(new RectangleF(x0, cy - 2.5f, kx - x0, 5), 2.5f)) g.FillPath(lg, path);
            Gfx.Glow(g, new PointF(kx, cy), k * 0.95f, Color.FromArgb(90, P.Accent));
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, kx - k / 2, cy - k / 2, k, k);
            using (var pen = new Pen(P.Accent, Math.Max(2f, k * 0.18f))) g.DrawEllipse(pen, kx - k / 2 + 1, cy - k / 2 + 1, k - 2, k - 2);
        }
        void SetFromX(int x)
        {
            float k = Knob, x0 = k / 2 + 1, x1 = Width - k / 2 - 1;
            float f = Math.Max(0, Math.Min(1, (x - x0) / (x1 - x0)));
            Value = Min + (int)Math.Round(f * (Max - Min));
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; SetFromX(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (down) SetFromX(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; }
    }

    internal class Segmented : SmoothControl
    {
        public string[] Options; int sel;
        public Palette P;
        public event EventHandler SelectionChanged;
        public Segmented(Palette p, float k, string[] options, int selected) { P = p; Options = options; sel = selected; Size = new Size((int)(84 * k * options.Length), (int)(34 * k)); Cursor = Cursors.Hand; }
        public int SelectedIndex
        {
            get { return sel; }
            set { if (value == sel) return; sel = value; Invalidate(); if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Gfx.FillRound(g, P.Dark ? Color.FromArgb(12, 15, 30) : Color.FromArgb(236, 238, 246), r, Height / 2f);
            using (var path = Gfx.Round(r, Height / 2f)) using (var pen = new Pen(P.Line)) g.DrawPath(pen, path);
            float w = r.Width / Options.Length;
            var pill = new RectangleF(r.X + sel * w + 3, r.Y + 3, w - 6, r.Height - 6);
            if (sel >= 0) using (var path = Gfx.Round(pill, pill.Height / 2f))
            using (var lg = new LinearGradientBrush(new PointF(pill.X - 1, pill.Y), new PointF(pill.Right + 1, pill.Bottom), P.Accent, P.Accent2)) g.FillPath(lg, path);
            for (int i = 0; i < Options.Length; i++)
                using (var b = new SolidBrush(i == sel ? Color.White : P.Text))
                    g.DrawString(Options[i], Font, b, new RectangleF(r.X + i * w, r.Y, w, r.Height), Gfx.Center);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            SelectedIndex = Math.Max(0, Math.Min(Options.Length - 1, e.X * Options.Length / Math.Max(1, Width)));
        }
    }

    internal class Swatch : SmoothControl
    {
        public Color Color; public bool Selected; public Palette P; public bool IsCustom;
        public Swatch(Palette p, float k, Color c) { P = p; Color = c; Size = new Size((int)(30 * k), (int)(30 * k)); Cursor = Cursors.Hand; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float pad = Width * 0.16f;
            if (IsCustom)
            {
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(pad, pad, Width - 2 * pad, Height - 2 * pad);
                    using (var pgb = new PathGradientBrush(path) { CenterColor = Color.White, SurroundColors = new[] { Color.FromArgb(255, 120, 120) } })
                        g.FillPath(pgb, path);
                }
                using (var b = new SolidBrush(Color.FromArgb(60, 60, 70))) g.DrawString("+", Font, b, new RectangleF(0, 0, Width, Height), Gfx.Center);
            }
            else using (var b = new SolidBrush(Color)) g.FillEllipse(b, pad, pad, Width - 2 * pad, Height - 2 * pad);
            if (Selected) using (var pen = new Pen(P.Text, 2f)) g.DrawEllipse(pen, 2, 2, Width - 4, Height - 4);
        }
    }

    /// <summary>A theme in the gallery: a tiny glass panel drawn in that theme's colors, with its name.</summary>
    internal class LookCard : SmoothControl
    {
        readonly Palette P; readonly float k; readonly Themes.Look L; readonly bool dark; public bool Selected; bool hover;
        public LookCard(Palette p, float k, Themes.Look look, bool dark, bool selected)
        {
            P = p; this.k = k; L = look; this.dark = dark; Selected = selected; Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            bool d = L.Mode == "Light" ? false : L.Mode == "Dark" ? true : dark;
            float nameH = 40 * k;
            var stage = new RectangleF(1.5f, 1.5f, Width - 3, Height - nameH - 3);
            // wallpaper behind the glass
            using (var path = Gfx.Round(stage, 12 * k))
            {
                using (var lg = new LinearGradientBrush(stage, d ? Color.FromArgb(40, 52, 120) : Color.FromArgb(150, 190, 250),
                                                        d ? Color.FromArgb(110, 36, 90) : Color.FromArgb(244, 182, 210), 35f))
                    g.FillPath(lg, path);
                var st = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                Gfx.Glow(g, new PointF(stage.Right, stage.Y), stage.Width * 0.8f, Color.FromArgb(120, d ? 90 : 255, d ? 130 : 220, 255));
                Gfx.Glow(g, new PointF(stage.X, stage.Bottom), stage.Width * 0.7f, Color.FromArgb(110, 255, 120, 170));
                // the glass panel
                var pr = new RectangleF(stage.X + stage.Width * 0.12f, stage.Y + stage.Height * 0.16f, stage.Width * 0.76f, stage.Height * 0.68f);
                float r = Math.Min(L.Radius, 22) * k * 0.6f;
                int a = L.Solid ? 255 : Math.Min(255, (int)(255 * L.Tint / 100f) + 70);
                Color top = d ? L.DarkTop : L.LightTop, bot = d ? L.DarkBottom : L.LightBottom;
                using (var pp = Gfx.Round(pr, r))
                {
                    using (var lg = new LinearGradientBrush(new PointF(0, pr.Y - 1), new PointF(0, pr.Bottom + 1), Color.FromArgb(a, top), Color.FromArgb(a, bot)))
                        g.FillPath(lg, pp);
                    var s2 = g.Save();
                    g.SetClip(pp, CombineMode.Intersect);
                    if (L.Glow) Gfx.Glow(g, new PointF(pr.Right, pr.Y), pr.Width * 0.7f, Color.FromArgb(d ? 110 : 70, L.Accent));
                    if (!L.Glow2.IsEmpty) Gfx.Glow(g, new PointF(pr.X, pr.Bottom), pr.Width * 0.5f, Color.FromArgb(d ? 70 : 50, L.Glow2));
                    if (!L.Flat)
                        using (var sheen = new LinearGradientBrush(pr, Color.FromArgb(d ? 34 : 80, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 60f)) g.FillPath(sheen, pp);
                    g.Restore(s2);
                    Color ink = L.Id == "paper" && !d ? Color.FromArgb(46, 40, 32) : d ? Color.FromArgb(240, 244, 246, 252) : Color.FromArgb(230, 18, 20, 28);
                    float px = pr.X + pr.Width * 0.12f, lh = pr.Height * 0.12f;
                    using (var b = new SolidBrush(L.Accent)) g.FillEllipse(b, px, pr.Y + pr.Height * 0.16f, lh, lh);
                    Gfx.FillRound(g, Color.FromArgb(d ? 70 : 90, ink), new RectangleF(px + lh * 1.6f, pr.Y + pr.Height * 0.16f + lh * 0.15f, pr.Width * 0.38f, lh * 0.7f), lh * 0.35f);
                    Gfx.FillRound(g, Color.FromArgb(d ? 105 : 130, ink), new RectangleF(px, pr.Y + pr.Height * 0.42f, pr.Width * 0.5f, lh * 1.25f), lh * 0.4f);
                    Gfx.FillRound(g, Color.FromArgb(d ? 40 : 30, ink), new RectangleF(px, pr.Y + pr.Height * 0.72f, pr.Width * 0.76f, lh * 0.55f), lh * 0.3f);
                    Gfx.FillRound(g, L.Accent, new RectangleF(px, pr.Y + pr.Height * 0.72f, pr.Width * 0.46f, lh * 0.55f), lh * 0.3f);
                    if (L.Neon)
                    {
                        for (int i = 3; i >= 1; i--) using (var pen = new Pen(Color.FromArgb(28 * (4 - i), L.Accent), 1f + i * 1.3f)) g.DrawPath(pen, pp);
                        using (var pen = new Pen(L.Accent, 1.2f)) g.DrawPath(pen, pp);
                    }
                    else if (L.Flat)
                        using (var pen = new Pen(d ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(26, 0, 0, 0), 1f)) g.DrawPath(pen, pp);
                    else
                        using (var lg = new LinearGradientBrush(pr, Color.FromArgb(200, 255, 255, 255), Color.FromArgb(40, 255, 255, 255), 70f))
                        using (var pen = new Pen(lg, 1.1f)) g.DrawPath(pen, pp);
                }
                g.Restore(st);
            }
            // name and description
            using (var b = new SolidBrush(P.Text)) using (var f = new Font(Font.FontFamily, Font.Size, FontStyle.Bold, Font.Unit))
                g.DrawString(L.Name, f, b, new RectangleF(2, stage.Bottom + 6 * k, Width - 4, 18 * k), Gfx.Left);
            using (var b = new SolidBrush(P.Sub))
                g.DrawString(Lang.L(L.Desc), Font, b, new RectangleF(2, stage.Bottom + 22 * k, Width - 4, 16 * k), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
            // selection ring
            if (Selected || hover)
                using (var path = Gfx.Round(new RectangleF(1, 1, Width - 2, stage.Height + 1), 12.5f * k))
                using (var pen = new Pen(Selected ? P.Accent : Color.FromArgb(90, P.Text), Selected ? 2.5f * k : 1.2f * k)) g.DrawPath(pen, path);
            if (Selected)
            {
                float cs = 20 * k, cx = Width - cs - 8 * k, cy = 8 * k;
                using (var b = new SolidBrush(P.Accent)) g.FillEllipse(b, cx, cy, cs, cs);
                using (var pen = new Pen(Color.White, 2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[] { new PointF(cx + cs * 0.27f, cy + cs * 0.52f), new PointF(cx + cs * 0.44f, cy + cs * 0.68f), new PointF(cx + cs * 0.74f, cy + cs * 0.34f) });
            }
        }
    }

    /// <summary>The sidebar: a deep gradient with a soft glow of your accent color at the top.</summary>
    internal class GlowPanel : Panel
    {
        readonly Palette P;
        public Action<Graphics, Control> Back;   // paints glass behind the side bar
        public GlowPanel(Palette p)
        {
            P = p;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Back != null) Back(g, this);
            int sa = Back != null ? (P.Dark ? 120 : 110) : 255;
            using (var lg = new LinearGradientBrush(new Point(0, 0), new Point(0, Math.Max(2, Height)), Color.FromArgb(sa, P.Side), Color.FromArgb(sa, P.Side2))) g.FillRectangle(lg, ClientRectangle);
            Gfx.Glow(g, new PointF(Width * 0.25f, -Width * 0.15f), Width * 1.1f, Color.FromArgb(P.Dark ? 70 : 50, P.Accent));
            Gfx.Glow(g, new PointF(Width * 0.9f, Height + Width * 0.1f), Width * 0.9f, Color.FromArgb(P.Dark ? 40 : 30, P.Accent2));
            using (var pen = new Pen(P.Line)) g.DrawLine(pen, Width - 1, 0, Width - 1, Height);
        }
    }

    /// <summary>The colorful banner at the top of each settings page.</summary>
    internal class HeroBanner : SmoothControl
    {
        readonly Palette P; readonly float k; readonly string title, sub, glyph; readonly Font titleFont, subFont, glyphFont;
        public HeroBanner(Palette p, float k, string title, string sub, string glyph, Font titleFont, Font subFont, Font glyphFont)
        {
            P = p; this.k = k; this.title = title; this.sub = sub; this.glyph = glyph; this.titleFont = titleFont; this.subFont = subFont; this.glyphFont = glyphFont;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var path = Gfx.Round(r, 18 * k))
            {
                Color deep = P.Dark ? Color.FromArgb(18, 22, 52) : Color.FromArgb(70, 84, 170);
                using (var lg = new LinearGradientBrush(r, deep, deep, 20f))
                {
                    var cb = new ColorBlend(3);
                    cb.Colors = new[] { Color.FromArgb(255, P.Accent), P.Accent2, deep };
                    cb.Positions = new[] { 0f, 0.55f, 1f };
                    lg.InterpolationColors = cb;
                    g.FillPath(lg, path);
                }
                var st = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                Gfx.Glow(g, new PointF(r.Right - r.Width * 0.12f, r.Y - r.Height * 0.2f), r.Height * 1.6f, Color.FromArgb(110, 255, 255, 255));
                Gfx.Glow(g, new PointF(r.X + r.Width * 0.3f, r.Bottom + r.Height * 0.4f), r.Height * 1.4f, Color.FromArgb(70, 255, 140, 200));
                // glassy sheen on the top half
                var top = new RectangleF(r.X, r.Y, r.Width, r.Height * 0.6f);
                using (var sheen = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, top.Bottom + 1), Color.FromArgb(46, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                    g.FillRectangle(sheen, top);
                if (glyphFont != null && !string.IsNullOrEmpty(glyph))
                    using (var gf = new Font(glyphFont.FontFamily, Height * 0.55f, GraphicsUnit.Pixel))
                    using (var b = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
                        g.DrawString(glyph, gf, b, new RectangleF(r.Right - Height * 1.15f, 0, Height, Height), Gfx.Center);
                g.Restore(st);
                using (var lg = new LinearGradientBrush(r, Color.FromArgb(150, 255, 255, 255), Color.FromArgb(30, 255, 255, 255), 70f))
                using (var pen = new Pen(lg, 1.2f)) g.DrawPath(pen, path);
            }
            float x = 26 * k;
            using (var b = new SolidBrush(Color.White)) g.DrawString(title, titleFont, b, new PointF(x, Height * 0.2f));
            using (var b = new SolidBrush(Color.FromArgb(215, 255, 255, 255)))
                g.DrawString(sub, subFont, b, new RectangleF(x + 2 * k, Height * 0.58f, Width - x - Height * 1.2f, Height * 0.38f), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisWord });
        }
    }

    /// <summary>A rounded card that holds setting rows separated by thin lines.</summary>
    internal class Card : Panel
    {
        public Palette P; public float Radius; public int Alpha = 255;
        public System.Collections.Generic.List<int> Dividers = new System.Collections.Generic.List<int>();
        public Card(Palette p, float k)
        {
            P = p; Radius = 16 * k;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (BackColor.A == 255) g.Clear(Parent != null && Parent.BackColor.A == 255 ? Parent.BackColor : P.Bg);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var path = Gfx.Round(r, Radius))
            {
                using (var lg = new LinearGradientBrush(new PointF(0, 0), new PointF(0, Math.Max(2, Height)), Color.FromArgb(Alpha, P.Card), Color.FromArgb(Alpha, P.Card2))) g.FillPath(lg, path);
                using (var pen = new Pen(P.Line)) g.DrawPath(pen, path);
            }
            // a soft highlight along the top edge
            using (var lg = new LinearGradientBrush(new PointF(Radius, 0), new PointF(Width - Radius, 0), Color.FromArgb(P.Dark ? 60 : 0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
            using (var pen = new Pen(lg)) g.DrawLine(pen, Radius, 1.5f, Width - Radius, 1.5f);
            g.SmoothingMode = SmoothingMode.None;
            using (var pen = new Pen(P.Line)) foreach (int y in Dividers) g.DrawLine(pen, (int)(16 * Radius / 12), y, Width - (int)(16 * Radius / 12), y);
        }
    }

    /// <summary>(3.2) Settings sidebar row, like macOS System Settings: a colored rounded square with a white symbol,
    /// the name, and the selected row filled with the accent color.</summary>
    internal class NavItem : SmoothControl
    {
        public string Icon, Label; public Color IconColor; public bool Selected; bool hot;
        public Palette P;
        public NavItem(Palette p, float k, string icon, string label, Color iconColor)
        {
            P = p; Icon = icon; Label = label; IconColor = iconColor;
            Size = new Size((int)(214 * k), (int)(34 * k)); Cursor = Cursors.Hand;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float k = Height / 34f;
            var box = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            if (Selected) Gfx.FillRound(g, P.Accent, box, 8 * k);
            else if (hot) Gfx.FillRound(g, P.Hover, box, 8 * k);
            var ic = new RectangleF(9 * k, (Height - 22 * k) / 2, 22 * k, 22 * k);
            using (var lg = new LinearGradientBrush(ic, ControlPaint.Light(IconColor, 0.25f), IconColor, 90f)) using (var path = Gfx.Round(ic, 6 * k)) g.FillPath(lg, path);
            SettingsIcons.Draw(g, Icon, RectangleF.Inflate(ic, -4.5f * k, -4.5f * k), Color.White);
            using (var b = new SolidBrush(Selected ? Color.White : P.Text)) g.DrawString(Label, Font, b, new RectangleF(40 * k, 0, Width - 44 * k, Height), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
    }

    /// <summary>(3.2) The small white symbols in the Settings sidebar, drawn as shapes (sharp at any size, no icon font needed).</summary>
    internal static class SettingsIcons
    {
        public static void Draw(Graphics g, string id, RectangleF r, Color c)
        {
            float w = Math.Max(1.2f, r.Width * 0.12f), cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            using (var pen = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var b = new SolidBrush(c))
            {
                switch (id)
                {
                    case "market":   // a shopping bag
                        using (var p = Gfx.Round(new RectangleF(r.X + r.Width * 0.08f, r.Y + r.Height * 0.32f, r.Width * 0.84f, r.Height * 0.66f), r.Width * 0.16f)) g.FillPath(b, p);
                        g.DrawArc(pen, cx - r.Width * 0.22f, r.Y + r.Height * 0.04f, r.Width * 0.44f, r.Height * 0.5f, 180, 180);
                        break;
                    case "general":   // a gear: ring, teeth and a hole
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4;
                            g.DrawLine(pen, cx + (float)Math.Cos(a) * r.Width * 0.3f, cy + (float)Math.Sin(a) * r.Width * 0.3f, cx + (float)Math.Cos(a) * r.Width * 0.48f, cy + (float)Math.Sin(a) * r.Width * 0.48f);
                        }
                        g.FillEllipse(b, cx - r.Width * 0.34f, cy - r.Width * 0.34f, r.Width * 0.68f, r.Width * 0.68f);
                        using (var hole = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillEllipse(hole, cx - r.Width * 0.13f, cy - r.Width * 0.13f, r.Width * 0.26f, r.Width * 0.26f);
                        break;
                    case "appearance":   // a circle, half filled
                        g.DrawEllipse(pen, r.X + w / 2, r.Y + w / 2, r.Width - w, r.Height - w);
                        g.FillPie(b, r.X + w / 2, r.Y + w / 2, r.Width - w, r.Height - w, 90, 180);
                        break;
                    case "glass":   // a drop
                        using (var p = new GraphicsPath())
                        {
                            p.AddBezier(cx, r.Y, cx + r.Width * 0.1f, r.Y + r.Height * 0.25f, r.Right - r.Width * 0.08f, cy, r.Right - r.Width * 0.12f, r.Bottom - r.Height * 0.35f);
                            p.AddArc(r.X + r.Width * 0.12f, r.Y + r.Height * 0.3f, r.Width * 0.76f, r.Height * 0.7f, 0, 180);
                            p.AddBezier(r.X + r.Width * 0.12f, r.Bottom - r.Height * 0.35f, r.X + r.Width * 0.08f, cy, cx - r.Width * 0.1f, r.Y + r.Height * 0.25f, cx, r.Y);
                            g.FillPath(b, p);
                        }
                        using (var hl = new Pen(Color.FromArgb(140, 0, 0, 0), w * 0.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(hl, r.X + r.Width * 0.28f, r.Y + r.Height * 0.5f, r.Width * 0.3f, r.Height * 0.3f, 100, 80);
                        break;
                    case "widgets":   // four tiles
                        { float gp = r.Width * 0.12f, cl = (r.Width - gp) / 2; for (int i = 0; i < 4; i++) Gfx.FillRound(g, c, new RectangleF(r.X + (i % 2) * (cl + gp), r.Y + (i / 2) * (cl + gp), cl, cl), cl * 0.3f); }
                        break;
                    case "organizer":   // a folder
                        using (var p = new GraphicsPath())
                        {
                            float t = r.Y + r.Height * 0.18f;
                            p.AddLines(new[] { new PointF(r.X, r.Bottom - r.Height * 0.1f), new PointF(r.X, t), new PointF(r.X + r.Width * 0.38f, t), new PointF(r.X + r.Width * 0.48f, t + r.Height * 0.12f), new PointF(r.Right, t + r.Height * 0.12f), new PointF(r.Right, r.Bottom - r.Height * 0.1f) });
                            p.CloseFigure(); g.FillPath(b, p);
                        }
                        break;
                    case "dock":   // a dock with icons
                        Gfx.FillRound(g, c, new RectangleF(r.X, r.Bottom - r.Height * 0.36f, r.Width, r.Height * 0.36f), r.Height * 0.1f);
                        using (var ib = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) for (int i = 0; i < 3; i++) g.FillRectangle(ib, r.X + r.Width * (0.14f + i * 0.27f), r.Bottom - r.Height * 0.28f, r.Width * 0.18f, r.Height * 0.2f);
                        g.DrawRectangle(pen, r.X + w / 2, r.Y + w / 2, r.Width - w, r.Height * 0.5f);
                        break;
                    case "menubar":   // a screen with a bar at the top
                        g.DrawRectangle(pen, r.X + w / 2, r.Y + w / 2, r.Width - w, r.Height - w);
                        g.FillRectangle(b, r.X, r.Y, r.Width, r.Height * 0.3f);
                        break;
                    case "spotlight":   // a magnifier
                        g.DrawEllipse(pen, r.X + w / 2, r.Y + w / 2, r.Width * 0.66f, r.Height * 0.66f);
                        g.DrawLine(pen, r.X + r.Width * 0.6f, r.Y + r.Height * 0.6f, r.Right - w / 2, r.Bottom - w / 2);
                        break;
                    case "desktop":   // a monitor
                        g.DrawRectangle(pen, r.X + w / 2, r.Y + r.Height * 0.08f, r.Width - w, r.Height * 0.62f);
                        g.DrawLine(pen, cx, r.Y + r.Height * 0.72f, cx, r.Bottom - r.Height * 0.12f);
                        g.DrawLine(pen, r.X + r.Width * 0.25f, r.Bottom - r.Height * 0.08f, r.Right - r.Width * 0.25f, r.Bottom - r.Height * 0.08f);
                        break;
                    case "energy":   // a bolt
                        g.FillPolygon(b, new[] { new PointF(r.X + r.Width * 0.6f, r.Y), new PointF(r.X + r.Width * 0.15f, r.Y + r.Height * 0.58f), new PointF(r.X + r.Width * 0.48f, r.Y + r.Height * 0.58f), new PointF(r.X + r.Width * 0.38f, r.Bottom), new PointF(r.X + r.Width * 0.85f, r.Y + r.Height * 0.4f), new PointF(r.X + r.Width * 0.52f, r.Y + r.Height * 0.4f) });
                        break;
                    case "about":   // an "i" in a circle
                        g.DrawEllipse(pen, r.X + w / 2, r.Y + w / 2, r.Width - w, r.Height - w);
                        g.FillEllipse(b, cx - w * 0.7f, r.Y + r.Height * 0.22f, w * 1.4f, w * 1.4f);
                        g.DrawLine(pen, cx, r.Y + r.Height * 0.45f, cx, r.Bottom - r.Height * 0.25f);
                        break;
                    default:
                        g.FillEllipse(b, cx - r.Width * 0.2f, cy - r.Width * 0.2f, r.Width * 0.4f, r.Width * 0.4f);
                        break;
                }
            }
        }
    }

    /// <summary>(3.2) The top of a Settings page, like macOS: back and forward, then the page's name and a short line about it.</summary>
    internal class PageHeader : SmoothControl
    {
        readonly Palette P; readonly string title, sub; readonly Font titleFont, subFont;
        public bool CanBack, CanForward; public event Action Back, Forward;
        RectangleF backR, fwdR; int hot = -1;
        public PageHeader(Palette p, float k, string title, string sub, Font titleFont, Font subFont)
        { P = p; this.title = title; this.sub = sub; this.titleFont = titleFont; this.subFont = subFont; Cursor = Cursors.Default; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float k = Height / 74f, bh = 30 * k;
            var pill = new RectangleF(0.5f, 2 * k, 64 * k, bh);
            Gfx.FillRound(g, P.Dark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(18, 0, 0, 0), pill, bh / 2);
            backR = new RectangleF(pill.X, pill.Y, pill.Width / 2, bh); fwdR = new RectangleF(pill.X + pill.Width / 2, pill.Y, pill.Width / 2, bh);
            if (hot == 0 && CanBack) Gfx.FillRound(g, P.Hover, backR, bh / 2);
            if (hot == 1 && CanForward) Gfx.FillRound(g, P.Hover, fwdR, bh / 2);
            using (var pen = new Pen(CanBack ? P.Text : Color.FromArgb(70, P.Text), 1.8f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, new[] { new PointF(backR.X + backR.Width * 0.56f, backR.Y + bh * 0.3f), new PointF(backR.X + backR.Width * 0.4f, backR.Y + bh * 0.5f), new PointF(backR.X + backR.Width * 0.56f, backR.Y + bh * 0.7f) });
            using (var pen = new Pen(CanForward ? P.Text : Color.FromArgb(70, P.Text), 1.8f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, new[] { new PointF(fwdR.X + fwdR.Width * 0.44f, fwdR.Y + bh * 0.3f), new PointF(fwdR.X + fwdR.Width * 0.6f, fwdR.Y + bh * 0.5f), new PointF(fwdR.X + fwdR.Width * 0.44f, fwdR.Y + bh * 0.7f) });
            using (var b = new SolidBrush(P.Text)) g.DrawString(title, titleFont, b, new PointF(pill.Right + 14 * k, pill.Y + bh / 2 - titleFont.GetHeight(g) / 2));
            if (!string.IsNullOrEmpty(sub))
                using (var b = new SolidBrush(P.Sub)) g.DrawString(sub, subFont, b, new RectangleF(2 * k, pill.Bottom + 10 * k, Width - 4 * k, Height - pill.Bottom - 10 * k), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisWord });
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = backR.Contains(e.Location) ? 0 : fwdR.Contains(e.Location) ? 1 : -1; if (h != hot) { hot = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (backR.Contains(e.Location) && CanBack && Back != null) Back(); else if (fwdR.Contains(e.Location) && CanForward && Forward != null) Forward(); }
    }

    /// <summary>(3.2) A rounded search field for the Settings sidebar.</summary>
    internal class SearchField : SmoothControl
    {
        public readonly TextBox Box = new TextBox { BorderStyle = BorderStyle.None };
        readonly Palette P; readonly float k; readonly string hint;
        public SearchField(Palette p, float k, string hint, Font f)
        {
            P = p; this.k = k; this.hint = hint;
            Height = (int)(30 * k);
            Box.Font = f; Box.BackColor = p.Dark ? Color.FromArgb(52, 54, 62) : Color.FromArgb(226, 226, 232); Box.ForeColor = p.Text;
            Controls.Add(Box);
            Box.TextChanged += delegate { Invalidate(); };
            // the hint shows until you click in; the box hides again when it's empty and you leave it
            Box.Visible = false;
            Cursor = Cursors.IBeam; Click += delegate { Box.Visible = true; Box.Focus(); Invalidate(); };
            Box.LostFocus += delegate { if (Box.Text.Length == 0) { Box.Visible = false; Invalidate(); } };
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Box.Location = new Point((int)(30 * k), (Height - Box.PreferredHeight) / 2 + 1); Box.Width = Math.Max(10, Width - (int)(40 * k)); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Gfx.FillRound(g, Box.BackColor, r, Height / 2f);
            float mx = 15 * k, my = Height / 2f;
            using (var pen = new Pen(P.Sub, 1.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { g.DrawEllipse(pen, mx - 6 * k, my - 6 * k, 9.5f * k, 9.5f * k); g.DrawLine(pen, mx + 2.5f * k, my + 2.5f * k, mx + 6 * k, my + 6 * k); }
            if (!Box.Visible) using (var b = new SolidBrush(P.Sub)) g.DrawString(hint, Box.Font, b, new RectangleF(Box.Left, 0, Width - Box.Left, Height), Gfx.Left);
        }
    }

    internal class FlatBtn : SmoothControl
    {
        public Palette P; public bool Primary, Danger; bool hot;
        public FlatBtn(Palette p, float k, string text, bool primary) { P = p; Text = text; Primary = primary; Height = (int)(34 * k); Cursor = Cursors.Hand; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var br = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            if (Primary && !Danger)
                using (var path = Gfx.Round(br, Height / 2f))
                using (var lg = new LinearGradientBrush(br, hot ? ControlPaint.Light(P.Accent, 0.15f) : P.Accent, P.Accent2, 0f)) g.FillPath(lg, path);
            else
            {
                Color bg = Danger ? Color.FromArgb(220, 70, 80) : (P.Dark ? Color.FromArgb(34, 39, 64) : Color.FromArgb(234, 236, 245));
                if (hot) bg = ControlPaint.Light(bg, 0.12f);
                Gfx.FillRound(g, bg, br, Height / 2f);
                if (!Danger) using (var path = Gfx.Round(br, Height / 2f)) using (var pen = new Pen(P.Line)) g.DrawPath(pen, path);
            }
            using (var b = new SolidBrush(Primary || Danger ? Color.White : P.Text)) g.DrawString(Text, Font, b, new RectangleF(0, 0, Width, Height), Gfx.Center);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
    }

    /// <summary>Dark / light renderer for context menus.</summary>
    internal class MenuRenderer : ToolStripProfessionalRenderer
    {
        readonly Palette p;
        public MenuRenderer(Palette p) : base(new MenuColors(p)) { this.p = p; RoundedEdges = true; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? p.Text : p.Sub;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(5, 1, e.Item.Width - 10, e.Item.Height - 2);
            using (var path = Gfx.Round(r, 6))
            using (var b = new LinearGradientBrush(r, Gfx.WithAlpha(p.Accent, p.Dark ? 120 : 70), Gfx.WithAlpha(p.Accent2, p.Dark ? 80 : 45), 0f))
                e.Graphics.FillPath(b, path);
        }
        class MenuColors : ProfessionalColorTable
        {
            readonly Palette p;
            public MenuColors(Palette p) { this.p = p; UseSystemColors = false; }
            Color Bg { get { return p.Card; } }
            public override Color ToolStripDropDownBackground { get { return Bg; } }
            public override Color ImageMarginGradientBegin { get { return Bg; } }
            public override Color ImageMarginGradientMiddle { get { return Bg; } }
            public override Color ImageMarginGradientEnd { get { return Bg; } }
            public override Color MenuBorder { get { return p.Line; } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color MenuItemSelected { get { return p.Hover; } }
            public override Color SeparatorDark { get { return p.Line; } }
            public override Color SeparatorLight { get { return p.Line; } }
        }
    }
}
