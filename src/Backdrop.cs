// GlassDesk 1.6 - our own blur: a blurred copy of your wallpaper, painted behind each panel.
// Works on every Windows version, doesn't depend on Windows' blur features, and costs almost nothing
// because the blurred picture is made once and reused until the wallpaper changes.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GlassDesk
{
    internal static class Backdrop
    {
        static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
        static string sourceKey;                 // which wallpaper file + date the cache was made from
        public static string PreviewWallpaper;   // used only to make screenshots

        /// <summary>The blurred wallpaper for one monitor, sized to that monitor. strength: 1 = light, 2 = frosted.</summary>
        public static Bitmap For(Rectangle screen, int strength)
        {
            string src = SourceKey();
            if (src != sourceKey) Clear();
            sourceKey = src;
            string key = screen.ToString() + "|" + strength;
            Bitmap b;
            if (cache.TryGetValue(key, out b)) return b;
            b = Build(screen.Size, strength);
            cache[key] = b;
            return b;
        }

        /// <summary>The wallpaper's strongest color: the most common bright, colorful shade.</summary>
        public static Color Accent(Rectangle screen)
        {
            var b = For(screen, 1);
            if (b == null) return Color.Empty;
            var score = new double[24]; var sumR = new double[24]; var sumG = new double[24]; var sumB = new double[24];
            int step = Math.Max(4, Math.Min(b.Width, b.Height) / 60);
            for (int y = step / 2; y < b.Height; y += step)
                for (int x = step / 2; x < b.Width; x += step)
                {
                    Color c = b.GetPixel(x, y);
                    float sat = c.GetSaturation(), bri = c.GetBrightness();
                    if (sat < 0.25f || bri < 0.18f || bri > 0.92f) continue;
                    int h = (int)(c.GetHue() / 15) % 24;
                    double w = sat * (1 - Math.Abs(bri - 0.55));
                    score[h] += w; sumR[h] += c.R * w; sumG[h] += c.G * w; sumB[h] += c.B * w;
                }
            int best = -1;
            for (int i = 0; i < 24; i++) if (score[i] > 0 && (best < 0 || score[i] > score[best])) best = i;
            if (best < 0) return Color.Empty;
            Color avg = Color.FromArgb(255, (int)(sumR[best] / score[best]), (int)(sumG[best] / score[best]), (int)(sumB[best] / score[best]));
            // make it vivid enough to read as an accent
            float hh = avg.GetHue(), ss = Math.Max(0.6f, avg.GetSaturation()), ll = Math.Max(0.55f, Math.Min(0.68f, avg.GetBrightness()));
            return FromHsl(hh, ss, ll);
        }

        static Color FromHsl(float h, float s, float l)
        {
            float c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2;
            float r = 0, g = 0, bl = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; bl = x; }
            else if (h < 240) { g = x; bl = c; } else if (h < 300) { r = x; bl = c; } else { r = c; bl = x; }
            return Color.FromArgb(255, (int)((r + m) * 255), (int)((g + m) * 255), (int)((bl + m) * 255));
        }

        public static void Clear()
        {
            foreach (var b in cache.Values) if (b != null) b.Dispose();
            cache.Clear();
        }

        /// <summary>True when the wallpaper changed since we last blurred it.</summary>
        public static bool Changed() { return SourceKey() != sourceKey; }

        static string WallpaperFile()
        {
            if (!string.IsNullOrEmpty(PreviewWallpaper)) return PreviewWallpaper;
            try
            {
                // Windows keeps the picture it is actually showing here (also for slideshows and Spotlight)
                string t = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
                if (File.Exists(t)) return t;
            }
            catch { }
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                {
                    string p = k == null ? null : k.GetValue("WallPaper") as string;
                    if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
                }
            }
            catch { }
            return null;
        }

        static string lastKey; static int lastKeyAt = -100000;
        /// <summary>Which wallpaper is showing. Looking it up touches the disk and the registry, so it is
        /// checked at most every 2 seconds (the dock asks on every frame).</summary>
        static string SourceKey()
        {
            int now = Environment.TickCount;
            if (lastKey != null && now - lastKeyAt < 2000 && now >= lastKeyAt) return lastKey;
            string f = WallpaperFile();
            string k;
            try { k = f == null ? "color" : f + "|" + File.GetLastWriteTimeUtc(f).Ticks + "|" + Style(); } catch { k = "color"; }
            lastKey = k; lastKeyAt = now;
            return k;
        }

        static string Style()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                    return (k == null ? "10" : (k.GetValue("WallpaperStyle") as string ?? "10")) + "/" + (k == null ? "0" : (k.GetValue("TileWallpaper") as string ?? "0"));
            }
            catch { return "10/0"; }
        }

        static Color DesktopColor()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors"))
                {
                    string[] p = ((k == null ? null : k.GetValue("Background") as string) ?? "0 0 0").Split(' ');
                    return Color.FromArgb(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]));
                }
            }
            catch { return Color.FromArgb(20, 24, 32); }
        }

        static Bitmap Build(Size size, int strength)
        {
            // work on a small copy: blurring 1/10 of the pixels is ~100x cheaper and looks the same once scaled up
            int div = strength >= 3 ? 16 : strength >= 2 ? 10 : strength >= 1 ? 6 : strength == 0 ? 2 : strength == -2 ? 3 : 1;   // -2 = softly blurred, for liquid glass   // 0 = the plain wallpaper, small; -1 = full size for liquid glass
            int sw = Math.Max(8, size.Width / div), sh = Math.Max(8, size.Height / div);
            var small = new Bitmap(sw, sh, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(small))
            {
                g.Clear(DesktopColor());
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                string f = WallpaperFile();
                if (f != null)
                {
                    try
                    {
                        using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (var img = Image.FromStream(fs, false, false))
                        {
                            string st = Style().Split('/')[0];
                            float kx = (float)sw / img.Width, ky = (float)sh / img.Height;
                            float k = st == "6" ? Math.Min(kx, ky) : Math.Max(kx, ky);          // 6 = fit, else fill
                            if (st == "2") g.DrawImage(img, 0, 0, sw, sh);                      // 2 = stretch
                            else { float dw = img.Width * k, dh = img.Height * k; g.DrawImage(img, (sw - dw) / 2, (sh - dh) / 2, dw, dh); }
                        }
                    }
                    catch { }
                }
            }
            if (strength == -1) BoxBlur(small, 1, 2);   // liquid glass: nearly clear, just softened
            if (strength == -2) BoxBlur(small, 2, 3);   // liquid glass: a soft frost (about 8 pixels)
            if (strength > 0) BoxBlur(small, strength >= 3 ? 6 : strength >= 2 ? 4 : 2, strength >= 3 ? 4 : 3);
            // scale back up smoothly to the monitor's size
            var big = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(big))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var ia = new ImageAttributes()) { ia.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(small, new Rectangle(0, 0, size.Width, size.Height), 0, 0, sw, sh, GraphicsUnit.Pixel, ia); }
            }
            small.Dispose();
            return big;
        }

        /// <summary>Repeated box blur (3 passes looks like a gaussian blur).</summary>
        static void BoxBlur(Bitmap b, int radius, int passes)
        {
            var rect = new Rectangle(0, 0, b.Width, b.Height);
            var data = b.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int w = b.Width, h = b.Height, stride = data.Stride;
            var px = new byte[stride * h];
            Marshal.Copy(data.Scan0, px, 0, px.Length);
            var tmp = new byte[px.Length];
            for (int p = 0; p < passes; p++)
            {
                Pass(px, tmp, w, h, stride, radius, true);
                Pass(tmp, px, w, h, stride, radius, false);
            }
            Marshal.Copy(px, 0, data.Scan0, px.Length);
            b.UnlockBits(data);
        }

        static void Pass(byte[] src, byte[] dst, int w, int h, int stride, int r, bool horizontal)
        {
            int n = horizontal ? h : w, len = horizontal ? w : h, win = r * 2 + 1;
            for (int line = 0; line < n; line++)
            {
                for (int c = 0; c < 4; c++)
                {
                    int sum = 0;
                    for (int i = -r; i <= r; i++) sum += src[Idx(line, Clamp(i, len), c, horizontal, stride)];
                    for (int i = 0; i < len; i++)
                    {
                        dst[Idx(line, i, c, horizontal, stride)] = (byte)(sum / win);
                        sum += src[Idx(line, Clamp(i + r + 1, len), c, horizontal, stride)] - src[Idx(line, Clamp(i - r, len), c, horizontal, stride)];
                    }
                }
            }
        }
        static int Clamp(int i, int len) { return i < 0 ? 0 : i >= len ? len - 1 : i; }
        static int Idx(int line, int i, int c, bool horizontal, int stride) { return horizontal ? line * stride + i * 4 + c : i * stride + line * 4 + c; }
    }
}
