// GlassDesk 2.5 - live liquid glass for the dock, the menu bar and Spotlight.
// A few times a second it copies what is on screen behind the glass (apps included; when Windows puts the
// glass's own window in the copy, it is taken back out), blurs it, makes the colors a little richer (about 1.4x, like Apple's
// recipe), and bends it near the rounded rim like a thick lens: what is just outside the glass shows up
// squeezed inside the edge, with a hint of rainbow. Drawn with a hairline highlight on top.
// The work is done at half size on a small strip, so it stays cheap.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace GlassDesk
{
    internal sealed class LiquidSurface : IDisposable
    {
        public Bitmap Image;                 // the finished glass (shape size, half resolution)
        public float Brightness = 0.5f;      // how bright it is behind (for picking text color)
        public float Bend = 1f;              // how strongly the rim bends what's outside into the glass (big panels: less)
        float bend2 = 1f;
        int w, h; float radius;              // the map was made for this size
        float[] mapX, mapY, mapR, mapB;      // where each pixel looks (middle, red and blue for the rim rainbow)
        byte[] mapA;                         // inside the shape (anti-aliased edge)
        float[] mapL;                        // extra light near the rim

        /// <summary>The wallpaper under that rectangle. (GlassDesk no longer takes pictures of the screen:
        /// antivirus apps treat screen capture as spying, so the glass shows your wallpaper.)</summary>
        public static Bitmap Capture(Rectangle r)
        {
            var b = new Bitmap(Math.Max(1, r.Width), Math.Max(1, r.Height), PixelFormat.Format32bppRgb);
            try
            {
                var scr = System.Windows.Forms.Screen.FromRectangle(r).Bounds;
                var wp = Backdrop.For(scr, -2);   // softly frosted: reads as glass, not as a hole in the bar
                using (var g = Graphics.FromImage(b))
                {
                    g.Clear(Color.FromArgb(40, 44, 54));
                    if (wp != null) g.DrawImage(wp, new Rectangle(0, 0, r.Width, r.Height), new Rectangle(r.X - scr.X, r.Y - scr.Y, r.Width, r.Height), GraphicsUnit.Pixel);
                }
            }
            catch { }
            return b;
        }

        /// <summary>Makes the glass for a shape of size sw x sh (screen pixels) from a picture of what's behind it.
        /// back covers the shape plus margin pixels on every side (the rim borrows from just outside).
        /// clear: 0 = frosted (regular), 1 = clear glass.</summary>
        public bool Update(Bitmap back, int margin, int sw, int sh, float rad, float clear)
        {
            // half resolution: four times less work, and the blur hides it
            int W = Math.Max(2, sw / 2), H = Math.Max(2, sh / 2), M = margin / 2;
            float R = rad / 2f;
            bool fresh = false;
            if (W != w || H != h || Math.Abs(R - radius) > 0.5f || M != margin2 || Math.Abs(clear - clear2) > 0.01f || bend2 != Bend) { BuildMap(W, H, R, M); fresh = true; margin2 = M; clear2 = clear; bend2 = Bend; }
            int BW = W + 2 * M, BH = H + 2 * M;
            using (var small = new Bitmap(BW, BH, PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.Bilinear; g.DrawImage(back, new Rectangle(0, 0, BW, BH)); }
                int[] px = Read(small);
                // nothing behind changed: keep the glass as it is (saves the work and a redraw)
                long sum = 0; for (int i = 0; i < px.Length; i += 7) sum = sum * 31 + px[i];
                if (!fresh && sum == lastSum && Image != null) return false;
                lastSum = sum;
                int blur = (int)Math.Round((1f - clear) * 9f + 3f);   // ~ 6 to 24 px at full size
                BoxBlur(px, BW, BH, blur); BoxBlur(px, BW, BH, blur);
                long lum = 0;
                var outp = new int[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int i = y * W + x;
                        byte a = mapA[i];
                        if (a == 0) { outp[i] = 0; continue; }
                        int cR = Sample(px, BW, BH, mapR[i * 2] + M, mapR[i * 2 + 1] + M) >> 16 & 255;
                        int cg = Sample(px, BW, BH, mapX[i] + M, mapY[i] + M);
                        int cB = Sample(px, BW, BH, mapB[i * 2] + M, mapB[i * 2 + 1] + M) & 255;
                        float r = cR, gg = cg >> 8 & 255, b = cB;
                        // richer colors (saturation 1.4)
                        float l = 0.299f * r + 0.587f * gg + 0.114f * b;
                        r = l + (r - l) * 1.4f; gg = l + (gg - l) * 1.4f; b = l + (b - l) * 1.4f;
                        // light gathers in the curved rim
                        float lift = mapL[i];
                        r += (255 - r) * lift; gg += (255 - gg) * lift; b += (255 - b) * lift;
                        lum += (long)l;
                        outp[i] = (a << 24) | (Clamp(r * a / 255f) << 16) | (Clamp(gg * a / 255f) << 8) | Clamp(b * a / 255f);
                    }
                Brightness = lum / (float)Math.Max(1, W * H) / 255f;
                if (Image == null || Image.Width != W || Image.Height != H) { if (Image != null) Image.Dispose(); Image = new Bitmap(W, H, PixelFormat.Format32bppPArgb); }
                var bd = Image.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try { for (int y = 0; y < H; y++) Marshal.Copy(outp, y * W, bd.Scan0 + y * bd.Stride, W); }
                finally { Image.UnlockBits(bd); }
            }
            return true;
        }
        long lastSum; int margin2 = -1; float clear2 = -1;

        static int Clamp(float v) { return v < 0 ? 0 : v > 255 ? 255 : (int)v; }

        static int[] Read(Bitmap b)
        {
            var px = new int[b.Width * b.Height];
            var bd = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try { for (int y = 0; y < b.Height; y++) Marshal.Copy(bd.Scan0 + y * bd.Stride, px, y * b.Width, b.Width); }
            finally { b.UnlockBits(bd); }
            return px;
        }

        static int Sample(int[] px, int w, int h, float x, float y)
        {
            int ix = (int)x, iy = (int)y;
            if (ix < 0) ix = 0; else if (ix >= w) ix = w - 1;
            if (iy < 0) iy = 0; else if (iy >= h) iy = h - 1;
            return px[iy * w + ix];
        }

        /// <summary>A fast blur (running sums), horizontal then vertical.</summary>
        static void BoxBlur(int[] px, int w, int h, int r)
        {
            if (r < 1) return;
            var tmp = new int[px.Length];
            int div = 2 * r + 1;
            for (int y = 0; y < h; y++)
            {
                int row = y * w, sr = 0, sg = 0, sb = 0;
                for (int i = -r; i <= r; i++) { int c = px[row + Math.Min(w - 1, Math.Max(0, i))]; sr += c >> 16 & 255; sg += c >> 8 & 255; sb += c & 255; }
                for (int x = 0; x < w; x++)
                {
                    tmp[row + x] = (sr / div) << 16 | (sg / div) << 8 | (sb / div);
                    int a = px[row + Math.Min(w - 1, x + r + 1)], b = px[row + Math.Max(0, x - r)];
                    sr += (a >> 16 & 255) - (b >> 16 & 255); sg += (a >> 8 & 255) - (b >> 8 & 255); sb += (a & 255) - (b & 255);
                }
            }
            for (int x = 0; x < w; x++)
            {
                int sr = 0, sg = 0, sb = 0;
                for (int i = -r; i <= r; i++) { int c = tmp[Math.Min(h - 1, Math.Max(0, i)) * w + x]; sr += c >> 16 & 255; sg += c >> 8 & 255; sb += c & 255; }
                for (int y = 0; y < h; y++)
                {
                    px[y * w + x] = (sr / div) << 16 | (sg / div) << 8 | (sb / div);
                    int a = tmp[Math.Min(h - 1, y + r + 1) * w + x], b = tmp[Math.Max(0, y - r) * w + x];
                    sr += (a >> 16 & 255) - (b >> 16 & 255); sg += (a >> 8 & 255) - (b >> 8 & 255); sb += (a & 255) - (b & 255);
                }
            }
        }

        /// <summary>The lens: for each pixel of the rounded shape, where it looks. Near the rim it looks outward
        /// (the glass is thick and curved there), a little more for red than for blue.</summary>
        void BuildMap(int W, int H, float R, int M)
        {
            w = W; h = H; radius = R;
            int n = W * H;
            mapX = new float[n]; mapY = new float[n]; mapR = new float[n * 2]; mapB = new float[n * 2]; mapA = new byte[n]; mapL = new float[n];
            R = Math.Min(R, Math.Min(W, H) / 2f);
            float band = Math.Max(3f, Math.Min(Math.Min(W, H) * 0.42f, R * 1.1f + 2));
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float px = x + 0.5f, py = y + 0.5f;
                    // nearest point of the inner rectangle (the shape is that rectangle grown by R)
                    float cx = Math.Max(R, Math.Min(W - R, px)), cy = Math.Max(R, Math.Min(H - R, py));
                    float dx = px - cx, dy = py - cy, len = (float)Math.Sqrt(dx * dx + dy * dy);
                    float d;              // distance to the edge, inside positive
                    float nx, ny;
                    if (len > 0.001f) { d = R - len; nx = dx / len; ny = dy / len; }
                    else
                    {
                        // in the flat middle: the nearest straight side
                        float l = px - R, r = W - R - px, t = py - R, b = H - R - py, m = Math.Min(Math.Min(l, r), Math.Min(t, b));
                        d = R + m;
                        if (m == l) { nx = -1; ny = 0; } else if (m == r) { nx = 1; ny = 0; } else if (m == t) { nx = 0; ny = -1; } else { nx = 0; ny = 1; }
                    }
                    float a = Math.Max(0f, Math.Min(1f, d + 0.5f));
                    mapA[i] = (byte)(a * 255);
                    float tt = Math.Max(0f, 1f - d / band);          // 0 in the middle, 1 at the edge
                    float off = band * 0.95f * tt * tt * tt * Bend;   // how far outward it looks
                    mapX[i] = px + nx * off; mapY[i] = py + ny * off;
                    mapR[i * 2] = px + nx * off * 1.12f; mapR[i * 2 + 1] = py + ny * off * 1.12f;
                    mapB[i * 2] = px + nx * off * 0.86f; mapB[i * 2 + 1] = py + ny * off * 0.86f;
                    // brighter toward the top-left rim, where light falls on it
                    float facing = Math.Max(0f, -0.6f * nx - 0.8f * ny);
                    mapL[i] = tt * tt * (0.10f + 0.22f * facing);
                }
        }

        /// <summary>Draws the glass into r. When r is wider or taller than the glass was made for (icons growing),
        /// the ends keep their shape and only the middle stretches.</summary>
        public void Draw(Graphics g, RectangleF r, float rad)
        {
            if (Image == null) return;
            var st = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float iw = Image.Width, ih = Image.Height;
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);   // no light seams where the pieces meet
                if (Math.Abs(r.Width - iw * 2) < 4 && Math.Abs(r.Height - ih * 2) < 4)
                {
                    g.DrawImage(Image, Rectangle.Round(r), 0, 0, iw, ih, GraphicsUnit.Pixel, ia);
                    g.Restore(st);
                    return;
                }
            }
            bool horiz = r.Width >= r.Height;
            float cap = Math.Min(horiz ? iw / 2f : ih / 2f, Math.Max(2f, rad / 2f + 2));   // in image pixels
            if (horiz)
            {
                float capD = cap * r.Height / ih;
                g.DrawImage(Image, new RectangleF(r.X, r.Y, capD, r.Height), new RectangleF(0, 0, cap, ih), GraphicsUnit.Pixel);
                g.DrawImage(Image, new RectangleF(r.X + capD, r.Y, Math.Max(0, r.Width - 2 * capD), r.Height), new RectangleF(cap, 0, Math.Max(1, iw - 2 * cap), ih), GraphicsUnit.Pixel);
                g.DrawImage(Image, new RectangleF(r.Right - capD, r.Y, capD, r.Height), new RectangleF(iw - cap, 0, cap, ih), GraphicsUnit.Pixel);
            }
            else
            {
                float capD = cap * r.Width / iw;
                g.DrawImage(Image, new RectangleF(r.X, r.Y, r.Width, capD), new RectangleF(0, 0, iw, cap), GraphicsUnit.Pixel);
                g.DrawImage(Image, new RectangleF(r.X, r.Y + capD, r.Width, Math.Max(0, r.Height - 2 * capD)), new RectangleF(0, cap, iw, Math.Max(1, ih - 2 * cap)), GraphicsUnit.Pixel);
                g.DrawImage(Image, new RectangleF(r.X, r.Bottom - capD, r.Width, capD), new RectangleF(0, ih - cap, iw, cap), GraphicsUnit.Pixel);
            }
            g.Restore(st);
        }

        /// <summary>The finishing touches every liquid glass shape gets: a soft shadow under it, a bright hairline
        /// that is strongest at the top, a fainter inner line, and a small glint on the top-left curve.</summary>
        public static void Rim(Graphics g, RectangleF r, float rad, bool dark, float k)
        {
            using (var p = Gfx.Round(RectangleF.Inflate(r, -0.5f, -0.5f), Math.Max(0, rad - 0.5f)))
            using (var lg = new LinearGradientBrush(new PointF(r.X, r.Y - 1), new PointF(r.X, r.Bottom + 1), Color.FromArgb(dark ? 150 : 220, 255, 255, 255), Color.FromArgb(dark ? 40 : 90, 255, 255, 255)))
            using (var pen = new Pen(lg, Math.Max(1f, 1.1f * k))) g.DrawPath(pen, p);
            var inner = RectangleF.Inflate(r, -2.2f * k, -2.2f * k);
            using (var p = Gfx.Round(inner, Math.Max(0, rad - 2.2f * k)))
            using (var lg = new LinearGradientBrush(new PointF(r.X, r.Y - 1), new PointF(r.X, r.Bottom + 1), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(dark ? 45 : 70, 255, 255, 255)))
            using (var pen = new Pen(lg, Math.Max(1f, 0.9f * k))) g.DrawPath(pen, p);
            float gl = Math.Min(r.Height, r.Width) * 0.9f;
            var st = g.Save();
            using (var clip = Gfx.Round(r, rad)) g.SetClip(clip, CombineMode.Intersect);
            Gfx.Glow(g, new PointF(r.X + rad * 0.9f, r.Y + rad * 0.35f), gl * 0.7f, Color.FromArgb(dark ? 50 : 80, 255, 255, 255));
            using (var lg = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Y + r.Height * 0.5f), Color.FromArgb(dark ? 26 : 45, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                g.FillRectangle(lg, r.X, r.Y, r.Width, r.Height * 0.5f);
            g.Restore(st);
        }

        /// <summary>A barely-there edge (no white outline, no glint): for the dock.</summary>
        public static void SoftRim(Graphics g, RectangleF r, float rad, bool dark, float k)
        {
            using (var p = Gfx.Round(RectangleF.Inflate(r, -0.5f, -0.5f), Math.Max(0, rad - 0.5f)))
            using (var pen = new Pen(dark ? Color.FromArgb(34, 255, 255, 255) : Color.FromArgb(28, 0, 0, 0), Math.Max(1f, 0.8f * k))) g.DrawPath(pen, p);
        }

        public static void Shadow(Graphics g, RectangleF r, float rad, float k)
        {
            for (int i = 1; i <= 6; i++)
                using (var p = Gfx.Round(new RectangleF(r.X - i, r.Y - i + 2 * k, r.Width + 2 * i, r.Height + 2 * i), rad + i))
                using (var pen = new Pen(Color.FromArgb(14 - i * 2, 0, 0, 0), 1.4f)) g.DrawPath(pen, p);
        }

        public void Dispose() { if (Image != null) { Image.Dispose(); Image = null; } }
    }

    /// <summary>A drawing surface that Windows shows directly as a layered window: drawn into once, no copies.</summary>
    internal sealed class LayeredCanvas : IDisposable
    {
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }
        IntPtr mem, hbmp, old, bits;
        public Bitmap Bmp;
        public int Width, Height;

        /// <summary>A canvas of this size (made again only when the size changes).</summary>
        public Bitmap Ensure(int w, int h)
        {
            w = Math.Max(1, w); h = Math.Max(1, h);
            if (Bmp != null && w == Width && h == Height) return Bmp;
            Dispose();
            Width = w; Height = h;
            if (!Native.IsWindows) { Bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb); return Bmp; }
            IntPtr scr = Native.GetDC(IntPtr.Zero);
            mem = Native.CreateCompatibleDC(scr);
            Native.ReleaseDC(IntPtr.Zero, scr);
            var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            hbmp = CreateDIBSection(mem, ref bi, 0, out bits, IntPtr.Zero, 0);
            old = Native.SelectObject(mem, hbmp);
            Bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
            return Bmp;
        }

        public int PushedAt; public Point PushedTo; public byte PushedAlpha = 255;
        bool? inCapture;           // does a screen copy include this window? (it depends on the Windows version)
        int[] px, mine; float[] sr, sg, sb, sw, tmp;

        /// <summary>A copy of the screen around this window may contain the window itself (newer Windows copies
        /// layered windows too). Then the glass would blur its own icons, again and again: smears of the apps
        /// inside the dock. This takes the window's last picture back out: where it was see-through, what was
        /// behind is worked out exactly; where it was solid (icons, the glass), it is filled in from around it,
        /// which the blur that follows makes look the same. Parts of the copy that are off the screen are filled too.</summary>
        public void Clean(Bitmap cap, Rectangle capRect, Rectangle screen)
        {
            if (cap == null || Bmp == null) return;
            int W = cap.Width, H = cap.Height;
            var o = Rectangle.Intersect(capRect, new Rectangle(PushedTo.X, PushedTo.Y, Width, Height));
            int ow = Math.Max(0, o.Width), oh = Math.Max(0, o.Height);
            bool off = !screen.Contains(capRect);
            if ((ow == 0 || oh == 0) && !off) return;
            var bd = cap.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
            try
            {
                int stride = bd.Stride / 4;
                if (px == null || px.Length < stride * H) px = new int[stride * H];
                Marshal.Copy(bd.Scan0, px, 0, stride * H);
                float ga = PushedAlpha / 255f;
                bool un = false;
                if (ow > 0 && oh > 0)
                {
                    ReadMine(o, ow, oh);
                    long diff = 0; int n = 0;
                    for (int y = 0; y < oh; y += 2)
                        for (int x = 0; x < ow; x += 3)
                        {
                            int m = mine[y * ow + x];
                            if (((m >> 24) & 255) * ga < 250) continue;
                            int c = px[(o.Y - capRect.Y + y) * stride + (o.X - capRect.X + x)];
                            diff += Math.Abs(((c >> 16) & 255) - ((m >> 16) & 255)) + Math.Abs(((c >> 8) & 255) - ((m >> 8) & 255)) + Math.Abs((c & 255) - (m & 255));
                            n++;
                        }
                    if (n >= 40) inCapture = diff < 16L * 3 * n;
                    un = inCapture == true;
                }
                if (!un && !off) return;
                // small grid (1/4 size) of what we know, used to fill the rest
                int q = 4, gw = (W + q - 1) / q, gh = (H + q - 1) / q, gn = gw * gh;
                if (sr == null || sr.Length < gn) { sr = new float[gn]; sg = new float[gn]; sb = new float[gn]; sw = new float[gn]; tmp = new float[gn]; }
                Array.Clear(sr, 0, gn); Array.Clear(sg, 0, gn); Array.Clear(sb, 0, gn); Array.Clear(sw, 0, gn);
                var known = new bool[W * H];
                for (int y = 0; y < H; y++)
                {
                    int sy = capRect.Y + y;
                    for (int x = 0; x < W; x++)
                    {
                        int sx = capRect.X + x, i = y * stride + x;
                        if (!screen.Contains(sx, sy)) continue;
                        int c = px[i];
                        float r = (c >> 16) & 255, g = (c >> 8) & 255, b = c & 255;
                        if (un && o.Contains(sx, sy))
                        {
                            int m = mine[(sy - o.Y) * ow + (sx - o.X)];
                            float a = ((m >> 24) & 255) * ga / 255f;
                            if (a > 0.82f) continue;
                            if (a > 0.004f)
                            {
                                float inv = 1f / (1f - a);
                                r = Clamp((r - ((m >> 16) & 255) * ga) * inv); g = Clamp((g - ((m >> 8) & 255) * ga) * inv); b = Clamp((b - (m & 255) * ga) * inv);
                                px[i] = (255 << 24) | ((int)r << 16) | ((int)g << 8) | (int)b;
                            }
                        }
                        known[y * W + x] = true;
                        int gi = (y / q) * gw + x / q;
                        sr[gi] += r; sg[gi] += g; sb[gi] += b; sw[gi] += 1;
                    }
                }
                // spread what we know over the gaps (a wide blur that only counts known pixels), twice
                int rad = Math.Max(3, Math.Min(gw, gh) / 2);
                for (int pass = 0; pass < 2; pass++)
                    foreach (var a in new[] { sr, sg, sb, sw }) { BoxH(a, gw, gh, rad); BoxV(a, gw, gh, rad); }
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        if (known[y * W + x]) continue;
                        // bilinear from the grid
                        float fx = Math.Max(0, Math.Min(gw - 1.001f, (x + 0.5f) / q - 0.5f)), fy = Math.Max(0, Math.Min(gh - 1.001f, (y + 0.5f) / q - 0.5f));
                        int x0 = (int)fx, y0 = (int)fy, x1 = Math.Min(gw - 1, x0 + 1), y1 = Math.Min(gh - 1, y0 + 1);
                        float tx = fx - x0, ty = fy - y0;
                        float r = 0, g = 0, b = 0, w = 0;
                        Acc(y0 * gw + x0, (1 - tx) * (1 - ty), ref r, ref g, ref b, ref w);
                        Acc(y0 * gw + x1, tx * (1 - ty), ref r, ref g, ref b, ref w);
                        Acc(y1 * gw + x0, (1 - tx) * ty, ref r, ref g, ref b, ref w);
                        Acc(y1 * gw + x1, tx * ty, ref r, ref g, ref b, ref w);
                        if (w > 1e-4f) { r /= w; g /= w; b /= w; } else { r = g = b = 40; }
                        px[y * stride + x] = (255 << 24) | ((int)Clamp(r) << 16) | ((int)Clamp(g) << 8) | (int)Clamp(b);
                    }
                Marshal.Copy(px, 0, bd.Scan0, stride * H);
            }
            finally { cap.UnlockBits(bd); }
        }
        void Acc(int i, float f, ref float r, ref float g, ref float b, ref float w) { r += sr[i] * f; g += sg[i] * f; b += sb[i] * f; w += sw[i] * f; }
        static float Clamp(float v) { return v < 0 ? 0 : v > 255 ? 255 : v; }

        /// <summary>The window's last picture (premultiplied 0xAARRGGBB) in that part of the screen.</summary>
        public int[] ReadPushed(Rectangle screenPart)
        {
            var o = Rectangle.Intersect(screenPart, new Rectangle(PushedTo.X, PushedTo.Y, Width, Height));
            if (o.Width <= 0 || o.Height <= 0 || Bmp == null) return null;
            ReadMine(o, o.Width, o.Height);
            var r = new int[o.Width * o.Height];
            Array.Copy(mine, r, r.Length);
            return r;
        }

        void ReadMine(Rectangle o, int ow, int oh)
        {
            if (mine == null || mine.Length < ow * oh) mine = new int[ow * oh];
            if (bits != IntPtr.Zero)
            {
                for (int y = 0; y < oh; y++)
                    Marshal.Copy(new IntPtr(bits.ToInt64() + (((long)(o.Y - PushedTo.Y + y)) * Width + (o.X - PushedTo.X)) * 4), mine, y * ow, ow);
                return;
            }
            var bd = Bmp.LockBits(new Rectangle(o.X - PushedTo.X, o.Y - PushedTo.Y, ow, oh), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try { for (int y = 0; y < oh; y++) Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), mine, y * ow, ow); }
            finally { Bmp.UnlockBits(bd); }
        }

        void BoxH(float[] a, int w, int h, int r)
        {
            for (int y = 0; y < h; y++)
            {
                int o = y * w; float sum = 0;
                for (int x = -r; x <= r; x++) sum += a[o + Math.Max(0, Math.Min(w - 1, x))];
                for (int x = 0; x < w; x++)
                {
                    tmp[o + x] = sum;
                    sum += a[o + Math.Min(w - 1, x + r + 1)] - a[o + Math.Max(0, x - r)];
                }
            }
            Array.Copy(tmp, a, w * h);
        }
        void BoxV(float[] a, int w, int h, int r)
        {
            for (int x = 0; x < w; x++)
            {
                float sum = 0;
                for (int y = -r; y <= r; y++) sum += a[Math.Max(0, Math.Min(h - 1, y)) * w + x];
                for (int y = 0; y < h; y++)
                {
                    tmp[y * w + x] = sum;
                    sum += a[Math.Min(h - 1, y + r + 1) * w + x] - a[Math.Max(0, y - r) * w + x];
                }
            }
            Array.Copy(tmp, a, w * h);
        }

        public void Push(IntPtr window, int x, int y, byte alpha)
        {
            PushedAt = Environment.TickCount; PushedTo = new Point(x, y); PushedAlpha = alpha;
            if (mem == IntPtr.Zero) return;
            IntPtr scr = Native.GetDC(IntPtr.Zero);
            try
            {
                var size = new Native.SIZE(Width, Height); var src = new Native.POINT(0, 0); var dst = new Native.POINT(x, y);
                var blend = new Native.BLENDFUNCTION { BlendOp = Native.AC_SRC_OVER, SourceConstantAlpha = alpha, AlphaFormat = Native.AC_SRC_ALPHA };
                Native.UpdateLayeredWindow(window, scr, ref dst, ref size, mem, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally { Native.ReleaseDC(IntPtr.Zero, scr); }
        }

        public void Dispose()
        {
            if (Bmp != null) { Bmp.Dispose(); Bmp = null; }
            if (mem != IntPtr.Zero) { Native.SelectObject(mem, old); Native.DeleteObject(hbmp); Native.DeleteDC(mem); mem = IntPtr.Zero; }
        }
    }
}
