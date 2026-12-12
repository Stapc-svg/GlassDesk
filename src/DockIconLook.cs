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
        public static readonly string[][] Styles =
        {
            new[] { "auto", "Automatic (dark in dark mode)" }, new[] { "wallpaper", "Tinted from wallpaper" },
            new[] { "default", "Default" }, new[] { "dark", "Dark" }, new[] { "clear", "Clear" }, new[] { "tinted", "Tinted" },
            new[] { "glass", "Color glass" }, new[] { "mono", "Mono" }, new[] { "vivid", "Vivid" }, new[] { "pastel", "Pastel" },
        };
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
            if (style == "auto") style = darkBar ? "dark" : "default";
            if (style == "wallpaper") style = "tinted";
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
                    else if (style == "mono")
                    {
                        // black and white, a little more contrast
                        float l = Math.Max(0, Math.Min(1, (lum - 0.5f) * 1.15f + 0.5f));
                        nr = ng = nb = l;
                    }
                    else if (style == "vivid")
                    {
                        // richer colors and a touch more contrast
                        float s2 = 1.45f;
                        nr = lum + (r - lum) * s2; ng = lum + (g - lum) * s2; nb = lum + (b - lum) * s2;
                        nr = (nr - 0.5f) * 1.08f + 0.5f; ng = (ng - 0.5f) * 1.08f + 0.5f; nb = (nb - 0.5f) * 1.08f + 0.5f;
                    }
                    else if (style == "pastel")
                    {
                        // soft, light colors
                        float s2 = 0.55f;
                        nr = lum + (r - lum) * s2; ng = lum + (g - lum) * s2; nb = lum + (b - lum) * s2;
                        nr = nr * 0.7f + 0.3f; ng = ng * 0.7f + 0.3f; nb = nb * 0.7f + 0.3f;
                    }
                    else if (style == "glass")
                    {
                        // see-through colored glass: the icon's own colors, lighter, and you see the dock through it
                        nr = r * 0.62f + 0.38f; ng = g * 0.62f + 0.38f; nb = b * 0.62f + 0.38f;
                        na *= 0.5f + 0.38f * Smooth(0.1f, 0.6f, Math.Max(sat, 1f - lum));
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
        /// <summary>unit: the icon's size in the picture (made about as big as it is drawn, so drawing it is a plain copy).
        /// shadow: a soft shadow under it, drawn into the picture too (nothing left to work out on every frame).</summary>
        public static Bitmap Get(string key, Action<Graphics, RectangleF> draw, string style, Color tint, bool darkBar, float aspect = 1f, long stamp = 0, int unit = 128, bool shadow = false)
        {
            Bitmap b; long old;
            key = key + "|" + unit + (shadow ? "s" : "");
            if (cache.TryGetValue(key, out b) && stamps.TryGetValue(key, out old) && old == stamp) return b;
            if (b == null && cache.Count > 900) Clear();
            float f = unit / 128f;
            int w = (int)Math.Round((32 + 128 * aspect) * f), h = (int)Math.Round(160 * f);
            if (b == null || b.Width != w || b.Height != h) { if (b != null) b.Dispose(); b = new Bitmap(w, h, PixelFormat.Format32bppPArgb); }
            var icon = new RectangleF(16 * f, 12 * f, 128 * aspect * f, 128 * f);
            using (var layer = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(layer)) { Gfx.Setup(g); g.Clear(Color.Transparent); draw(g, icon); }
                Apply(layer, style, tint, darkBar);
                using (var g = Graphics.FromImage(b))
                {
                    Gfx.Setup(g); g.Clear(Color.Transparent);
                    if (shadow) Gfx.Glow(g, new PointF(icon.X + icon.Width / 2, icon.Bottom - icon.Height * 0.01f), icon.Width * 0.45f, Color.FromArgb(60, 0, 0, 0));
                    g.DrawImageUnscaled(layer, 0, 0);
                    if (style == "clear" || style == "glass")
                    {
                        // the bright edge of a glass tile
                        var r = RectangleF.Inflate(icon, -0.5f, -0.5f);
                        using (var p = Gfx.Round(r, icon.Height * 0.225f)) using (var pen = new Pen(Color.FromArgb(110, 255, 255, 255), 2.2f * f)) g.DrawPath(pen, p);
                    }
                }
            }
            cache[key] = b; stamps[key] = stamp;
            return b;
        }
        public static void Clear() { foreach (var v in cache.Values) v.Dispose(); cache.Clear(); stamps.Clear(); }
    }
}
