// GlassDesk 2.4.3 - picture choices for the Dock settings: instead of a word in a list, every option
// shows a small drawing of what it does (where the dock goes, how it hides, how it looks...).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GlassDesk
{
    internal class PicChoice : Control
    {
        public class Option { public string Id, Label; public Action<Graphics, RectangleF> Draw; }
        readonly List<Option> options;
        readonly Palette P; readonly float k;
        string selected; int hot = -1;
        public event Action<string> Picked;
        int cols;

        public PicChoice(Palette p, float k, int width, List<Option> options, string selected, int perRow)
        {
            P = p; this.k = k; this.options = options; this.selected = selected;
            cols = Math.Max(1, Math.Min(perRow, options.Count));
            int rows = (options.Count + cols - 1) / cols;
            Size = new Size(width, (int)(rows * CellH + (rows - 1) * Gap));
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }
        float Gap { get { return 10 * k; } }
        float CellW { get { return (Width - (cols - 1) * Gap) / cols; } }
        float CellH { get { return 104 * k; } }
        RectangleF Cell(int i) { return new RectangleF((i % cols) * (CellW + Gap), (i / cols) * (CellH + Gap), CellW, CellH); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Gfx.Setup(g);
            var f = Gfx.F("Segoe UI", 11.5f * k, FontStyle.Bold);
            for (int i = 0; i < options.Count; i++)
            {
                var c = Cell(i); var o = options[i];
                bool sel = o.Id == selected;
                Gfx.FillRound(g, sel ? Color.FromArgb(P.Dark ? 70 : 40, P.Accent) : Color.FromArgb(hot == i ? (P.Dark ? 30 : 20) : (P.Dark ? 16 : 10), P.Dark ? 255 : 0, P.Dark ? 255 : 0, P.Dark ? 255 : 0), c, 12 * k);
                using (var pth = Gfx.Round(RectangleF.Inflate(c, -0.5f, -0.5f), 12 * k)) using (var pen = new Pen(sel ? P.Accent : Color.FromArgb(P.Dark ? 40 : 30, P.Dark ? 255 : 0, P.Dark ? 255 : 0, P.Dark ? 255 : 0), sel ? 2f * k : 1f)) g.DrawPath(pen, pth);
                var pic = new RectangleF(c.X + 8 * k, c.Y + 8 * k, c.Width - 16 * k, c.Height - 34 * k);
                var st = g.Save();
                using (var clip = Gfx.Round(pic, 8 * k)) g.SetClip(clip, CombineMode.Intersect);
                try { o.Draw(g, pic); } catch { }
                g.Restore(st);
                using (var b = new SolidBrush(sel ? P.Text : P.Sub)) g.DrawString(o.Label, f, b, new RectangleF(c.X, c.Bottom - 26 * k, c.Width, 22 * k), new StringFormat(Gfx.Center) { Trimming = StringTrimming.EllipsisCharacter });
            }
        }
        int Hit(Point p) { for (int i = 0; i < options.Count; i++) if (Cell(i).Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = Hit(e.Location); if (h != hot) { hot = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int h = Hit(e.Location);
            if (h < 0 || options[h].Id == selected) return;
            selected = options[h].Id; Invalidate();
            if (Picked != null) Picked(selected);
        }
    }

    /// <summary>The little drawings in those choices.</summary>
    internal static class Sketch
    {
        public static void Wall(Graphics g, RectangleF r)
        {
            using (var lg = new LinearGradientBrush(r, Color.FromArgb(255, 70, 110, 200), Color.FromArgb(255, 220, 120, 150), 30f)) g.FillRectangle(lg, r);
            Gfx.Glow(g, new PointF(r.Right - r.Width * 0.2f, r.Y + r.Height * 0.2f), r.Width * 0.5f, Color.FromArgb(120, 255, 210, 140));
        }
        static readonly Color[] icons = { Color.FromArgb(255, 79, 124, 255), Color.FromArgb(255, 34, 190, 130), Color.FromArgb(255, 255, 122, 69), Color.FromArgb(255, 236, 72, 153), Color.FromArgb(255, 138, 99, 255) };

        /// <summary>A mini dock. edge: bottom/left/right; scale of each icon; offset lifts an icon (bounce).</summary>
        public static void Dock(Graphics g, RectangleF r, string edge, float[] scale, float[] lift, Color bar, Color rim, float alpha)
        {
            int n = scale.Length; float ic = Math.Min(r.Width, r.Height) * 0.12f, gap = ic * 0.3f;
            float len = 0; for (int i = 0; i < n; i++) len += ic * scale[i] + gap; len += gap;
            bool v = edge != "bottom";
            float thick = ic + gap * 1.4f;
            RectangleF b = v ? new RectangleF(edge == "left" ? r.X + 4 : r.Right - 4 - thick, r.Y + (r.Height - len) / 2, thick, len) : new RectangleF(r.X + (r.Width - len) / 2, r.Bottom - 4 - thick, len, thick);
            Gfx.FillRound(g, Color.FromArgb((int)(bar.A * alpha), bar), b, thick * 0.35f);
            using (var p = Gfx.Round(b, thick * 0.35f)) using (var pen = new Pen(Color.FromArgb((int)(rim.A * alpha), rim))) g.DrawPath(pen, p);
            float pos = (v ? b.Y : b.X) + gap;
            for (int i = 0; i < n; i++)
            {
                float s = ic * scale[i], up = lift == null ? 0 : lift[i] * ic;
                RectangleF ir = v ? new RectangleF(edge == "left" ? b.X + gap * 0.7f + up : b.Right - gap * 0.7f - s - up, pos, s, s) : new RectangleF(pos, b.Bottom - gap * 0.7f - s - up, s, s);
                Gfx.FillRound(g, Color.FromArgb((int)(255 * alpha), icons[i % icons.Length]), ir, s * 0.25f);
                pos += s + gap;
            }
        }
        public static float[] Flat(int n) { var a = new float[n]; for (int i = 0; i < n; i++) a[i] = 1; return a; }
        public static void Window(Graphics g, RectangleF r)
        {
            Gfx.FillRound(g, Color.FromArgb(245, 250, 250, 252), r, 5);
            using (var b = new SolidBrush(Color.FromArgb(255, 220, 224, 232))) g.FillRectangle(b, r.X, r.Y, r.Width, Math.Min(10, r.Height * 0.12f));
        }
        public static void Arrow(Graphics g, PointF a, PointF b, Color c)
        {
            using (var p = new Pen(c, 2.2f) { EndCap = LineCap.ArrowAnchor, StartCap = LineCap.Round }) g.DrawLine(p, a, b);
        }
        public static void TopBar(Graphics g, RectangleF r, string island) { TopBar(g, r, island, "dark"); }
        public static void TopBar(Graphics g, RectangleF r, string island, string look)
        {
            var bar = new RectangleF(r.X, r.Y, r.Width, r.Height * 0.16f);
            Color fill = look == "light" ? Color.FromArgb(200, 246, 246, 248) : look == "clear" ? Color.FromArgb(40, 255, 255, 255) : look == "black" ? Color.Black : Color.FromArgb(150, 20, 20, 26);
            using (var b = new SolidBrush(fill)) g.FillRectangle(b, bar);
            if (look == "clear") using (var pen = new Pen(Color.FromArgb(140, 255, 255, 255), 1f)) g.DrawLine(pen, bar.X, bar.Bottom - 0.5f, bar.Right, bar.Bottom - 0.5f);
            using (var b = new SolidBrush(look == "light" ? Color.FromArgb(255, 30, 30, 36) : Color.White)) { g.FillRectangle(b, bar.X + 6, bar.Y + bar.Height * 0.4f, bar.Width * 0.12f, bar.Height * 0.2f); g.FillRectangle(b, bar.Right - bar.Width * 0.18f, bar.Y + bar.Height * 0.4f, bar.Width * 0.14f, bar.Height * 0.2f); }
            if (island == "off") return;
            float w = r.Width * 0.3f;
            var isl = island == "notch" ? new RectangleF(r.X + (r.Width - w) / 2, r.Y, w, bar.Height * 1.25f) : new RectangleF(r.X + (r.Width - w) / 2, r.Y + bar.Height * 0.12f, w, bar.Height * 0.76f);
            using (var p = island == "notch" ? Glyph.Notch(isl, isl.Height * 0.4f, isl.Height * 0.25f) : Gfx.Round(isl, isl.Height / 2)) using (var b = new SolidBrush(Color.Black)) g.FillPath(b, p);
            using (var pen = new Pen(Color.FromArgb(255, 255, 140, 80), 2)) g.DrawEllipse(pen, isl.X + isl.Width * 0.15f, isl.Y + isl.Height * 0.22f, isl.Height * 0.5f, isl.Height * 0.5f);
            using (var pen = new Pen(Color.FromArgb(255, 100, 170, 255), 2)) g.DrawEllipse(pen, isl.X + isl.Width * 0.55f, isl.Y + isl.Height * 0.22f, isl.Height * 0.5f, isl.Height * 0.5f);
        }
    }
}
