// GlassDesk 2.5.1 - icon colors like macOS: Default, Dark, Clear and Tinted (with a color you pick).
// Each icon is redrawn once in the chosen look and kept, so it costs nothing while the dock moves.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;

namespace GlassDesk
{
    internal static class IconLook
    {
        public static readonly string[][] Styles = { new[] { "default", "Default" }, new[] { "dark", "Dark" }, new[] { "clear", "Clear" }, new[] { "tinted", "Tinted" } };
        public static readonly string[][] Tints =
        {
            new[] { "#3D8BFF", "Blue" }, new[] { "#A35BFF", "Purple" }, new[] { "#FF5FA2", "Pink" }, new[] { "#FF453A", "Red" },
            new[] { "#FF9F0A", "Orange" }, new[] { "#FFD60A", "Yellow" }, new[] { "#30D158", "Green" }, new[] { "#8E8E93", "Graphite" },
        };

        public static Color Parse(string hex)
        {
            try
            {
                string h = (hex ?? "").Trim().TrimStart('#');
                if (h.Length == 6) return Color.FromArgb(255, Color.FromArgb(int.Parse(h, NumberStyles.HexNumber)));
            }
            catch { }
            return Color.FromArgb(255, 61, 139, 255);
        }
        public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        static float Smooth(float a, float b, float x) { float t = Math.Max(0, Math.Min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t); }

        /// <summary>Recolors a picture (32-bit, not premultiplied) in place.</summary>
        public static void Apply(Bitmap bmp, string style, Color tint, bool darkBar)
        {
            if (style == "default") return;
            var bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int n = bd.Stride / 4 * bmp.Height;
                var px = new int[n];
                Marshal.Copy(bd.Scan0, px, 0, n);
                float tr = tint.R / 255f, tg = tint.G / 255f, tb = tint.B / 255f;
                for (int i = 0; i < n; i++)
                {
                    int c = px[i];
                    int a = (c >> 24) & 255;
                    if (a == 0) continue;
                    float r = ((c >> 16) & 255) / 255f, g = ((c >> 8) & 255) / 255f, b = (c & 255) / 255f;
                    float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                    float sat = max <= 0.001f ? 0 : (max - min) / max;
                    float lum = 0.2126f * r + 0.7152f * g + 0.0722f * b;
                    float nr, ng, nb, na = a / 255f;
                    if (style == "dark")
                    {
                        // whites and light grays (the backgrounds) turn dark, dark lines turn light; colors stay, a little deeper
                        float neutral = 1f - Smooth(0.16f, 0.42f, sat);
                        float gray = 0.11f + (1f - max) * 0.62f;
                        nr = r * 0.9f * (1 - neutral) + gray * neutral;
                        ng = g * 0.9f * (1 - neutral) + gray * neutral;
                        nb = b * 0.9f * (1 - neutral) + (gray + 0.012f) * neutral;
                    }
                    else if (style == "tinted")
                    {
                        // one color: colored backgrounds go deep and dark, white symbols take the color, bright
                        float l = max * (1f - 0.85f * sat);
                        l = l * l * (3 - 2 * l);
                        if (l < 0.5f) { float t = l / 0.5f; nr = tr * (0.13f + 0.87f * t); ng = tg * (0.13f + 0.87f * t); nb = tb * (0.13f + 0.87f * t); }
                        else { float t = (l - 0.5f) / 0.5f * 0.45f; nr = tr + (1 - tr) * t; ng = tg + (1 - tg) * t; nb = tb + (1 - tb) * t; }
                        nr = nr * 0.95f + 0.04f; ng = ng * 0.95f + 0.04f; nb = nb * 0.95f + 0.05f;
                    }
                    else // clear: frosted see-through glass with a bright symbol
                    {
                        float contrast = Math.Max(sat, 1f - lum);
                        float v = 0.82f + 0.18f * lum;
                        nr = ng = v; nb = Math.Min(1f, v + 0.02f);
                        na *= 0.24f + 0.7f * Smooth(0.08f, 0.6f, contrast);
                    }
                    px[i] = ((int)(Math.Max(0, Math.Min(1, na)) * 255) << 24) | ((int)(Math.Max(0, Math.Min(1, nr)) * 255) << 16) | ((int)(Math.Max(0, Math.Min(1, ng)) * 255) << 8) | (int)(Math.Max(0, Math.Min(1, nb)) * 255);
                }
                Marshal.Copy(px, 0, bd.Scan0, n);
            }
            finally { bmp.UnlockBits(bd); }
        }

        // ---- one finished picture per icon and look ----
        static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
        static readonly Dictionary<string, long> stamps = new Dictionary<string, long>();
        /// <summary>The icon drawn once in the look and kept. Live tiles (widgets) pass a stamp that changes when
        /// what they show changes (every second for a clock); then the picture is made again in the same place.
        /// aspect: width / height (wide widgets are 2 wide).</summary>
        public static Bitmap Get(string key, Action<Graphics, RectangleF> draw, string style, Color tint, bool darkBar, float aspect = 1f, long stamp = 0)
        {
            Bitmap b; long old;
            if (cache.TryGetValue(key, out b) && stamps.TryGetValue(key, out old) && old == stamp) return b;
            if (b == null && cache.Count > 300) Clear();
            int w = 32 + (int)Math.Round(128 * aspect);
            if (b == null || b.Width != w) { if (b != null) b.Dispose(); b = new Bitmap(w, 160, PixelFormat.Format32bppArgb); }
            using (var g = Graphics.FromImage(b)) { Gfx.Setup(g); g.Clear(Color.Transparent); draw(g, new RectangleF(16, 12, 128 * aspect, 128)); }
            Apply(b, style, tint, darkBar);
            if (style == "clear")
                using (var g = Graphics.FromImage(b))
                {
                    // the bright edge of a glass tile
                    Gfx.Setup(g);
                    var r = new RectangleF(16.5f, 12.5f, 128 * aspect - 1, 127);
                    using (var p = Gfx.Round(r, 128 * 0.225f)) using (var pen = new Pen(Color.FromArgb(110, 255, 255, 255), 2.2f)) g.DrawPath(pen, p);
                }
            cache[key] = b; stamps[key] = stamp;
            return b;
        }
        public static void Clear() { foreach (var v in cache.Values) v.Dispose(); cache.Clear(); stamps.Clear(); }
    }
}
