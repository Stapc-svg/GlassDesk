// GlassDesk 3.3 - the rim of a piece of liquid glass.
// Clear glass (no blur): in the middle you simply see through it (Windows shows what's behind, live). Toward the
// edge the glass curves like a thick lens and bends what is just outside it into the rim: lines and colors behind
// the dock bend as they reach the edge, with a hint of rainbow, and light catches the top-left and bottom-right.
// This draws only that rim band, from a copy of what is behind (ScreenBehind), into a small picture.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace GlassDesk
{
    internal sealed class LiquidRim : IDisposable
    {
        public Bitmap Image;            // the rim, premultiplied, the size of the glass's box (+1 px)
        int[] px = new int[0];
        int iw, ih;
        string madeFor = "";

        /// <summary>Makes the rim for a rounded rectangle r (in screen pixels, fractions allowed) from src (srcArea on screen).
        /// Returns false if nothing changed since last time.</summary>
        public bool Make(RectangleF r, float rad, float band, float bend, int[] src, Rectangle srcArea, int srcVersion,
                         Color tint, float tintA, float shine, bool edgeLine, bool fast)
        {
            int ox = (int)Math.Floor(r.X) - 1, oy = (int)Math.Floor(r.Y) - 1;
            int w = (int)Math.Ceiling(r.Right) + 1 - ox, h = (int)Math.Ceiling(r.Bottom) + 1 - oy;
            if (w < 4 || h < 4 || src == null || src.Length < srcArea.Width * srcArea.Height || srcArea.Width < 2) return false;
            string key = r.ToString() + rad + "|" + band + "|" + bend + "|" + srcVersion + "|" + tint.ToArgb() + "|" + tintA + "|" + shine + edgeLine + fast;
            if (key == madeFor && Image != null) return false;
            madeFor = key;
            if (Image == null || iw != w || ih != h)
            {
                if (Image != null) Image.Dispose();
                Image = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                iw = w; ih = h; px = new int[w * h];
            }
            else Array.Clear(px, 0, px.Length);

            rad = Math.Max(1f, Math.Min(rad, Math.Min(r.Width, r.Height) / 2f));
            band = Math.Max(2f, Math.Min(band, rad * 0.92f));
            float cx = r.X + r.Width / 2f - ox, cy = r.Y + r.Height / 2f - oy;
            float hx = r.Width / 2f - rad, hy = r.Height / 2f - rad;
            float tr = tint.R, tg = tint.G, tb = tint.B;
            const float lx = -0.55f, ly = -0.835f;      // light from the top left
            int sw = srcArea.Width, sh = srcArea.Height;
            float sx0 = ox - srcArea.X, sy0 = oy - srcArea.Y;
            for (int y = 0; y < h; y++)
            {
                float py = y + 0.5f - cy, ay = Math.Abs(py), qy = ay - hy;
                // rows deep inside: only the two ends of the row are near the rim
                float innerX = ay < r.Height / 2f - band ? r.Width / 2f - band : -1f;
                for (int x = 0; x < w; x++)
                {
                    float px0 = x + 0.5f - cx, ax = Math.Abs(px0);
                    if (innerX > 0 && ax < innerX) { int jump = (int)(cx + innerX - 0.5f) - 1; if (jump > x) x = jump; continue; }
                    float qx = ax - hx, d, nx, ny;
                    if (qx > 0 && qy > 0) { float L = (float)Math.Sqrt(qx * qx + qy * qy); d = L - rad; nx = qx / L; ny = qy / L; }
                    else if (qx > qy) { d = qx - rad; nx = 1; ny = 0; }
                    else { d = qy - rad; nx = 0; ny = 1; }
                    if (px0 < 0) nx = -nx;
                    if (py < 0) ny = -ny;
                    if (d > 0.7f) continue;                     // outside
                    float depth = -d;
                    if (depth > band) continue;                 // the clear middle
                    float cov = Math.Max(0f, Math.Min(1f, 0.5f - d));
                    float u = Math.Max(0f, Math.Min(1f, 1f - depth / band));
                    // the lens: near the edge it shows what is outside, squeezed in
                    float off = band * bend * u * u;
                    float bx = sx0 + x + 0.5f, by = sy0 + y + 0.5f;
                    float cr, cg, cb;
                    if (fast) Sample(src, sw, sh, bx + nx * off, by + ny * off, out cr, out cg, out cb);
                    else
                    {
                        float t1, t2;
                        Sample(src, sw, sh, bx + nx * off * 1.09f, by + ny * off * 1.09f, out cr, out t1, out t2);   // red bends a little more
                        Sample(src, sw, sh, bx + nx * off, by + ny * off, out t1, out cg, out t2);
                        Sample(src, sw, sh, bx + nx * off * 0.91f, by + ny * off * 0.91f, out t1, out t2, out cb);   // blue a little less
                    }
                    // the glass's own tint
                    cr += (tr - cr) * tintA; cg += (tg - cg) * tintA; cb += (tb - cb) * tintA;
                    // light: bright where the rim faces the light, a softer glint on the far side, a thin bright edge
                    float lam = nx * lx + ny * ly;
                    float e = u * u * u * u;
                    float hl = e * ((lam > 0 ? lam * lam * 0.62f : 0f) + (lam < 0 ? lam * lam * 0.24f : 0f) + 0.09f) * shine;
                    if (edgeLine && depth < 1.4f) hl += 0.30f * (1f - depth / 1.4f) * Math.Max(0.35f, shine);
                    // a touch of depth inside the rim
                    float mid = u * (1 - u) * 4f * 0.05f;
                    cr = (cr + (255 - cr) * hl) * (1 - mid); cg = (cg + (255 - cg) * hl) * (1 - mid); cb = (cb + (255 - cb) * hl) * (1 - mid);
                    // fades out toward the middle, where the real screen shows through
                    float a = cov * Math.Min(1f, u * 2.4f + (depth < 1f ? 1f : 0f));
                    if (a <= 0.003f) continue;
                    int A = (int)(a * 255 + 0.5f);
                    px[y * w + x] = (A << 24) | (Cl(cr * a) << 16) | (Cl(cg * a) << 8) | Cl(cb * a);
                }
            }
            var bd = Image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try { for (int y = 0; y < h; y++) Marshal.Copy(px, y * w, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), w); }
            finally { Image.UnlockBits(bd); }
            Origin = new Point(ox, oy);
            return true;
        }
        public Point Origin;

        static int Cl(float v) { return v <= 0 ? 0 : v >= 255 ? 255 : (int)(v + 0.5f); }

        /// <summary>Bilinear sample, clamped to the picture's edges.</summary>
        static void Sample(int[] s, int w, int h, float x, float y, out float r, out float g, out float b)
        {
            x -= 0.5f; y -= 0.5f;
            if (x < 0) x = 0; else if (x > w - 1.001f) x = w - 1.001f;
            if (y < 0) y = 0; else if (y > h - 1.001f) y = h - 1.001f;
            int x0 = (int)x, y0 = (int)y;
            float fx = x - x0, fy = y - y0;
            int i = y0 * w + x0;
            int c00 = s[i], c10 = s[i + 1], c01 = s[i + w], c11 = s[i + w + 1];
            float w00 = (1 - fx) * (1 - fy), w10 = fx * (1 - fy), w01 = (1 - fx) * fy, w11 = fx * fy;
            r = ((c00 >> 16) & 255) * w00 + ((c10 >> 16) & 255) * w10 + ((c01 >> 16) & 255) * w01 + ((c11 >> 16) & 255) * w11;
            g = ((c00 >> 8) & 255) * w00 + ((c10 >> 8) & 255) * w10 + ((c01 >> 8) & 255) * w01 + ((c11 >> 8) & 255) * w11;
            b = (c00 & 255) * w00 + (c10 & 255) * w10 + (c01 & 255) * w01 + (c11 & 255) * w11;
        }

        public void Dispose() { if (Image != null) { Image.Dispose(); Image = null; } madeFor = ""; }
    }
}
