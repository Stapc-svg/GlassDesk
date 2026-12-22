// GlassDesk 3.5 - the macOS look for widgets: the typeface, smooth ("continuous") corners and the solid card.
// The typeface is made from Inter (SIL Open Font License, see assets/fonts/LICENSE-Inter.txt).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace GlassDesk
{
    /// <summary>The widgets' own typeface, built into the .exe so it looks the same on every PC.</summary>
    internal static class MacType
    {
        public const string Text = "GlassDesk Sans", Display = "GlassDesk Sans Display", Light = "GlassDesk Sans Light";
        static PrivateFontCollection col; static readonly Dictionary<string, FontFamily> fams = new Dictionary<string, FontFamily>(); static bool tried;

        static void Load()
        {
            if (tried) return; tried = true;
            try
            {
                col = new PrivateFontCollection();
                foreach (var n in new[] { "Text-Regular", "Text-Bold", "Display-Regular", "Display-Bold", "Light-Regular" })
                    using (var s = typeof(MacType).Assembly.GetManifestResourceStream("GlassDesk.font." + n + ".ttf"))
                    {
                        if (s == null) continue;
                        var b = new byte[s.Length]; int at = 0, got; while (at < b.Length && (got = s.Read(b, at, b.Length - at)) > 0) at += got;
                        IntPtr p = Marshal.AllocCoTaskMem(b.Length);     // GDI+ keeps using this memory, so it is never freed
                        Marshal.Copy(b, 0, p, b.Length); col.AddMemoryFont(p, b.Length);
                    }
                foreach (var f in col.Families) fams[f.Name] = f;
            }
            catch (Exception ex) { Program.Log(ex); }
        }
        public static bool Ready { get { if (!Native.IsWindows) return true; Load(); return fams.ContainsKey(Text) && fams.ContainsKey(Display); } }
        public static Font Get(string name, float px, FontStyle st)
        {
            if (!Native.IsWindows) return new Font(name, px, st, GraphicsUnit.Pixel);      // our test pictures on Linux: the fonts are installed there
            Load(); FontFamily f; if (!fams.TryGetValue(name, out f)) return null;
            try { return new Font(f, px, f.IsStyleAvailable(st) ? st : FontStyle.Regular, GraphicsUnit.Pixel); } catch { return null; }
        }
        public static bool Is(string name) { return name.StartsWith(Text, StringComparison.Ordinal); }
        /// <summary>Our typeface has Latin and Cyrillic letters. Anything else (Hebrew, Arabic, Japanese, emoji…) is drawn with Windows' own font.</summary>
        static bool Covers(string s)
        {
            foreach (char c in s)
                if (c > 0x17f && !(c >= 0x400 && c < 0x460) && !(c >= 0x2010 && c <= 0x2265) && !(c >= 0x25a0 && c <= 0x25cf) && !(c >= 0x2c6 && c <= 0x304) && c != 0x2605 && c != 0x2606 && c != 0x2713 && c != 0x2717) return false;
            return true;
        }
        public static Font For(string s, Font f)
        {
            if (string.IsNullOrEmpty(s) || !Is(f.Name) || Covers(s)) return f;
            return Gfx.F(Lang.Font("Segoe UI"), f.Size, f.Style);
        }
        /// <summary>light, regular, medium, semibold or bold, at any size. Big text uses the display cut, like Apple's fonts do.</summary>
        public static Font Pick(Theme T, float px, string weight, float designPx)
        {
            bool bold = weight == "bold" || weight == "semibold" || weight == "medium" || weight == "heavy", big = designPx >= 20;
            if (!Is(T.FontName)) return Gfx.F(big ? T.DisplayFont : T.FontName, px, bold ? FontStyle.Bold : FontStyle.Regular);
            if (weight == "light" || weight == "thin") return Gfx.F(Light, px, FontStyle.Regular);
            if (weight == "semibold" || weight == "medium") return Gfx.F(Text, px, FontStyle.Bold);
            return Gfx.F(big ? Display : Text, px, bold ? FontStyle.Bold : FontStyle.Regular);
        }
        static readonly Dictionary<int, StringFormat> fmts = new Dictionary<int, StringFormat>();
        /// <summary>Text that starts exactly at its left edge (Windows normally adds a little space, which makes big and small lines look out of line).</summary>
        public static StringFormat Fmt(int align, bool middle, bool wrap)
        {
            int k = align + (middle ? 4 : 0) + (wrap ? 8 : 0); StringFormat f;
            if (fmts.TryGetValue(k, out f)) return f;
            f = new StringFormat(StringFormat.GenericTypographic) { Trimming = wrap ? StringTrimming.EllipsisWord : StringTrimming.EllipsisCharacter, Alignment = align == 1 ? StringAlignment.Center : align == 2 ? StringAlignment.Far : StringAlignment.Near, LineAlignment = middle ? StringAlignment.Center : StringAlignment.Near };
            f.FormatFlags = wrap ? StringFormatFlags.LineLimit : StringFormatFlags.NoWrap;
            fmts[k] = f; return f;
        }
        public static float Width(Graphics g, string s, Font f) { f = For(s, f); return g.MeasureString(s, f, 100000, MeasureFmt).Width; }
        static readonly StringFormat MeasureFmt = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap };
    }

    /// <summary>The colors macOS uses, a little brighter in the dark.</summary>
    internal static class Sys
    {
        static Color C(int v) { return Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255); }
        public static Color Get(string n, bool dark)
        {
            switch (n)
            {
                case "red": return C(dark ? 0xFF453A : 0xFF3B30); case "orange": return C(dark ? 0xFF9F0A : 0xFF9500); case "yellow": return C(dark ? 0xFFD60A : 0xFFCC00); case "green": return C(dark ? 0x30D158 : 0x34C759);
                case "mint": return C(dark ? 0x66D4CF : 0x00C7BE); case "teal": return C(dark ? 0x40C8E0 : 0x30B0C7); case "cyan": return C(dark ? 0x64D2FF : 0x32ADE6); case "blue": return C(dark ? 0x0A84FF : 0x007AFF);
                case "indigo": return C(dark ? 0x5E5CE6 : 0x5856D6); case "purple": return C(dark ? 0xBF5AF2 : 0xAF52DE); case "pink": return C(dark ? 0xFF375F : 0xFF2D55); case "brown": return C(dark ? 0xAC8E68 : 0xA2845E); case "gray": case "grey": return C(0x8E8E93);
            }
            return Color.Empty;
        }
    }

    internal static class MacCard
    {
        public const float Radius = 24;

        /// <summary>A rounded rectangle whose corners ease in, like the ones on a Mac, instead of starting suddenly.</summary>
        public static GraphicsPath Smooth(RectangleF r, float rad)
        {
            float lim = Math.Min(r.Width, r.Height) / 2;
            if (rad <= 0.5f || rad * 1.52866f > lim) return Gfx.Round(r, Math.Min(rad, lim));
            var p = new GraphicsPath();
            Action<float, float, float, float> corner = delegate(float ox, float oy, float dx, float dy)
            {
                // from the edge along x to the edge along y (dx, dy point into the shape); flip = walk it the other way
                Func<float, float, PointF> q = (a, b) => new PointF(ox + dx * a * rad, oy + dy * b * rad);
                PointF[] c = { q(1.52866f, 0), q(1.08849f, 0), q(0.86841f, 0), q(0.63149f, 0.07491f), q(0.37282f, 0.16906f), q(0.16906f, 0.37282f), q(0.07491f, 0.63149f), q(0, 0.86841f), q(0, 1.08849f), q(0, 1.52866f) };
                if (dx * dy > 0) Array.Reverse(c);      // keep going clockwise around the shape
                p.AddBezier(c[0], c[1], c[2], c[3]); p.AddBezier(c[3], c[4], c[5], c[6]); p.AddBezier(c[6], c[7], c[8], c[9]);
            };
            corner(r.X, r.Y, 1, 1); corner(r.Right, r.Y, -1, 1); corner(r.Right, r.Bottom, -1, -1); corner(r.X, r.Bottom, 1, -1);
            p.CloseFigure(); return p;
        }

        public static void Shadow(Graphics g, RectangleF r, float rad, int pad, float scale, float hover)
        {
            for (int i = pad; i >= 1; i--)
            {
                float f = 1f - (float)i / Math.Max(1, pad);
                var rr = new RectangleF(r.X - i * 0.8f, r.Y - i * 0.8f + 3 * scale, r.Width + i * 1.6f, r.Height + i * 1.6f);
                using (var p = Gfx.Round(rr, rad + i * 0.8f)) using (var pen = new Pen(Color.FromArgb((int)(f * f * (34 + 16 * hover)), 0, 0, 0), 1.9f)) g.DrawPath(pen, p);
            }
        }
        /// <summary>The card itself: near-black or white, with a barely visible light from above and a hairline edge.</summary>
        public static void Fill(Graphics g, GraphicsPath path, RectangleF r, bool dark)
        {
            Color a = dark ? Color.FromArgb(255, 44, 44, 47) : Color.FromArgb(255, 255, 255, 255), b = dark ? Color.FromArgb(255, 28, 28, 30) : Color.FromArgb(255, 247, 247, 250);
            using (var lg = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Bottom + 1), a, b)) g.FillPath(lg, path);
        }
        public static void Fill(Graphics g, GraphicsPath path, RectangleF r, Color a, Color b)
        {
            using (var lg = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Bottom + 1), a, b)) g.FillPath(lg, path);
        }
        public static void Edge(Graphics g, RectangleF r, float rad, bool dark)
        {
            var i = RectangleF.Inflate(r, -0.5f, -0.5f);
            using (var p = Smooth(i, rad - 0.5f))
            using (var lg = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Bottom + 1), Color.FromArgb(dark ? 46 : 150, 255, 255, 255), dark ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(20, 0, 0, 0)))
            using (var pen = new Pen(lg, 1f)) g.DrawPath(pen, p);
        }
        /// <summary>A whole empty card, for the marketplace and the editors.</summary>
        public static void Draw(Graphics g, RectangleF r, float rad, bool dark, float k)
        {
            Shadow(g, r, rad, (int)(12 * k), k, 0);
            using (var p = Smooth(r, rad)) Fill(g, p, r, dark);
            Edge(g, r, rad, dark);
        }
    }
}
