// GlassDesk 2.3 - how the dock draws things that aren't plain app icons: Start, groups, fences,
// widgets (clock, date, weather, CPU and memory, network, battery, focus timer, now playing),
// and a neat letter tile for apps without an icon.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Windows.Forms;

namespace GlassDesk
{
    internal static class DockTiles
    {
        static readonly Color[] tones =
        {
            Color.FromArgb(255, 79, 124, 255), Color.FromArgb(255, 34, 190, 130), Color.FromArgb(255, 255, 122, 69), Color.FromArgb(255, 236, 72, 153),
            Color.FromArgb(255, 138, 99, 255), Color.FromArgb(255, 234, 170, 30), Color.FromArgb(255, 20, 176, 196), Color.FromArgb(255, 229, 72, 77),
        };
        public static Color ToneOf(string s) { int h = 0; foreach (char c in s ?? "") h = h * 31 + c; return tones[Math.Abs(h) % tones.Length]; }
        static Color Lighter(Color c, float f) { return Color.FromArgb(c.A, (int)(c.R + (255 - c.R) * f), (int)(c.G + (255 - c.G) * f), (int)(c.B + (255 - c.B) * f)); }
        static Color Darker(Color c, float f) { return Color.FromArgb(c.A, (int)(c.R * (1 - f)), (int)(c.G * (1 - f)), (int)(c.B * (1 - f))); }
        static float R(RectangleF r) { return Math.Min(r.Width, r.Height) * 0.24f; }

        /// <summary>A rounded tile with a soft gradient: the base of every drawn icon.</summary>
        public static void Tile(Graphics g, RectangleF r, Color top, Color bottom)
        {
            using (var p = Gfx.Round(r, R(r)))
            {
                using (var lg = new LinearGradientBrush(new PointF(r.X, r.Y - 1), new PointF(r.X, r.Bottom + 1), top, bottom)) g.FillPath(lg, p);
                var st = g.Save(); g.SetClip(p, CombineMode.Intersect);
                // a soft glow from the top-left, like light on a glossy icon
                Gfx.Glow(g, new PointF(r.X + r.Width * 0.3f, r.Y + r.Height * 0.05f), r.Width * 0.75f, Color.FromArgb(46, 255, 255, 255));
                using (var lg = new LinearGradientBrush(new PointF(r.X, r.Y - 1), new PointF(r.X, r.Y + r.Height * 0.45f), Color.FromArgb(70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                    g.FillRectangle(lg, r.X, r.Y, r.Width, r.Height * 0.45f);
                g.Restore(st);
                var inner = RectangleF.Inflate(r, -0.8f, -0.8f);
                using (var pi = Gfx.Round(inner, Math.Max(0, R(r) - 0.8f)))
                using (var lg = new LinearGradientBrush(new PointF(r.X, r.Y - 1), new PointF(r.X, r.Bottom + 1), Color.FromArgb(110, 255, 255, 255), Color.FromArgb(18, 255, 255, 255)))
                using (var pen = new Pen(lg, Math.Max(1f, r.Width * 0.018f))) g.DrawPath(pen, pi);
                using (var pen = new Pen(Color.FromArgb(50, 0, 0, 0), 1f)) g.DrawPath(pen, p);
            }
        }

        static readonly Dictionary<Bitmap, Color> tileColor = new Dictionary<Bitmap, Color>();
        /// <summary>The icon's main color (so its tile matches it).</summary>
        static Color MainColor(Bitmap b)
        {
            Color c;
            if (tileColor.TryGetValue(b, out c)) return c;
            long r = 0, gg = 0, bb = 0, n = 0;
            try
            {
                int step = Math.Max(1, b.Width / 16);
                for (int y = 0; y < b.Height; y += step) for (int x = 0; x < b.Width; x += step)
                {
                    var p = b.GetPixel(x, y); if (p.A < 200) continue;
                    int mx = Math.Max(p.R, Math.Max(p.G, p.B)), mn = Math.Min(p.R, Math.Min(p.G, p.B));
                    int w = 1 + (mx - mn) / 16;   // colorful pixels count more
                    r += p.R * w; gg += p.G * w; bb += p.B * w; n += w;
                }
            }
            catch { }
            c = n == 0 ? Color.FromArgb(255, 120, 130, 150) : Color.FromArgb(255, (int)(r / n), (int)(gg / n), (int)(bb / n));
            tileColor[b] = c;
            return c;
        }

        /// <summary>A Mac-style icon: the app's icon centered on a glossy rounded tile tinted with its own color.
        /// Icons that already fill their square (like a game's logo) are rounded off instead.</summary>
        public static void AppTile(Graphics g, RectangleF r, Bitmap ic, bool dark)
        {
            bool fills = false;
            // already a square or rounded-square icon (its edges are filled)? then it only gets rounded corners
            try
            {
                int w = ic.Width, h = ic.Height, i = w / 14;
                fills = ic.GetPixel(w / 2, i).A > 200 && ic.GetPixel(w / 2, h - 1 - i).A > 200 && ic.GetPixel(i, h / 2).A > 200 && ic.GetPixel(w - 1 - i, h / 2).A > 200;
            }
            catch { }
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (fills)
            {
                using (var p = Gfx.Round(r, R(r))) { var st = g.Save(); g.SetClip(p, CombineMode.Intersect); g.DrawImage(ic, r); g.Restore(st); }
                Tile(g, r, Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 0, 0, 0));
                return;
            }
            Color c = MainColor(ic);
            Color top = Lighter(c, dark ? 0.72f : 0.86f), bottom = Lighter(c, dark ? 0.5f : 0.7f);
            Tile(g, r, top, bottom);
            float inset = r.Width * 0.16f;
            g.DrawImage(ic, RectangleF.Inflate(r, -inset, -inset));
        }

        // drawing a glossy tile is slow; each app's tile is drawn once (with its shadow) and reused every frame
        static readonly Dictionary<string, Bitmap> tileCache = new Dictionary<string, Bitmap>();
        public static void AppTileCached(Graphics g, RectangleF r, Bitmap ic, bool dark, bool shadow)
        {
            string key = ic.GetHashCode() + (dark ? "d" : "l") + (shadow ? "s" : "");
            Bitmap t;
            if (!tileCache.TryGetValue(key, out t))
            {
                if (tileCache.Count > 200) { foreach (var b in tileCache.Values) b.Dispose(); tileCache.Clear(); }
                t = new Bitmap(160, 160, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var tg = Graphics.FromImage(t))
                {
                    Gfx.Setup(tg);
                    var tr = new RectangleF(16, 12, 128, 128);
                    if (shadow) Gfx.Glow(tg, new PointF(80, 136), 62, Color.FromArgb(80, 0, 0, 0));
                    AppTile(tg, tr, ic, dark);
                }
                tileCache[key] = t;
            }
            float s = r.Width / 128f;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(t, new RectangleF(r.X - 16 * s, r.Y - 12 * s, 160 * s, 160 * s));
        }

        public static void Letter(Graphics g, RectangleF r, string name, string kind)
        {
            if (kind == "folder")
            {
                Color c = Color.FromArgb(255, 86, 160, 255);
                using (var p = Gfx.Round(new RectangleF(r.X + r.Width * 0.06f, r.Y + r.Height * 0.16f, r.Width * 0.42f, r.Height * 0.2f), r.Width * 0.05f)) using (var b = new SolidBrush(Darker(c, 0.12f))) g.FillPath(b, p);
                var body = new RectangleF(r.X + r.Width * 0.06f, r.Y + r.Height * 0.26f, r.Width * 0.88f, r.Height * 0.6f);
                using (var p = Gfx.Round(body, r.Width * 0.08f)) using (var lg = new LinearGradientBrush(body, Lighter(c, 0.25f), c, 90f)) g.FillPath(lg, p);
                return;
            }
            if (kind == "trash")
            {
                var body = new RectangleF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.24f, r.Width * 0.56f, r.Height * 0.66f);
                using (var p = Gfx.Round(body, r.Width * 0.06f)) using (var lg = new LinearGradientBrush(body, Color.FromArgb(235, 235, 240, 248), Color.FromArgb(235, 190, 198, 212), 90f)) g.FillPath(lg, p);
                using (var b = new SolidBrush(Color.FromArgb(220, 210, 216, 228))) g.FillRectangle(b, r.X + r.Width * 0.16f, r.Y + r.Height * 0.14f, r.Width * 0.68f, r.Height * 0.08f);
                return;
            }
            Color t = ToneOf(name);
            Tile(g, r, Lighter(t, 0.18f), Darker(t, 0.12f));
            string ch = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant();
            using (var b = new SolidBrush(Color.White)) g.DrawString(ch, Gfx.F("Segoe UI", r.Height * 0.46f, FontStyle.Bold), b, r, Gfx.Center);
        }

        /// <summary>Start: four glass squares on the accent color.</summary>
        public static void Start(Graphics g, RectangleF r, Color accent)
        {
            Tile(g, r, Lighter(accent, 0.22f), Darker(accent, 0.25f));
            float p = r.Width * 0.25f, gap = r.Width * 0.07f, cell = (r.Width - 2 * p - gap) / 2;
            for (int i = 0; i < 4; i++)
            {
                float x = r.X + p + (i % 2) * (cell + gap), y = r.Y + p + (i / 2) * (cell + gap);
                Gfx.FillRound(g, Color.FromArgb(i == 3 ? 150 : 240, 255, 255, 255), new RectangleF(x, y, cell, cell), cell * 0.25f);
            }
        }

        /// <summary>A group: its first four apps in a frosted square, like a folder on a phone.</summary>
        public static void Group(Graphics g, RectangleF r, DockItem it, bool dark)
        {
            using (var p = Gfx.Round(r, R(r)))
            {
                using (var b = new SolidBrush(dark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(120, 255, 255, 255))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(dark ? 60 : 40, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0), 1f)) g.DrawPath(pen, p);
            }
            Mini(g, r, it.Members.Count, i => it.Members[i].Icon, i => it.Members[i].Name);
        }

        static void Mini(Graphics g, RectangleF r, int count, Func<int, Bitmap> icon, Func<int, string> name)
        {
            float p = r.Width * 0.14f, gap = r.Width * 0.08f, cell = (r.Width - 2 * p - gap) / 2;
            for (int i = 0; i < Math.Min(4, count); i++)
            {
                var c = new RectangleF(r.X + p + (i % 2) * (cell + gap), r.Y + p + (i / 2) * (cell + gap), cell, cell);
                var ic = icon(i);
                if (ic != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(ic, c); }
                else Letter(g, c, name(i), null);
            }
        }

        /// <summary>A fence: a tile in the fence's color with its first items inside.</summary>
        public static void Fence(Graphics g, RectangleF r, FenceWindow f, Color accent, bool dark)
        {
            Color c = f != null && !f.Tint.IsEmpty ? f.Tint : accent;
            Tile(g, r, Color.FromArgb(235, Lighter(c, 0.35f)), Color.FromArgb(235, Darker(c, 0.05f)));
            if (f == null) return;
            var items = f.Items;
            if (items.Count == 0)
            {
                using (var pen = new Pen(Color.FromArgb(220, 255, 255, 255), Math.Max(1.5f, r.Width * 0.05f)) { DashStyle = DashStyle.Dash })
                using (var p = Gfx.Round(RectangleF.Inflate(r, -r.Width * 0.22f, -r.Height * 0.22f), r.Width * 0.08f)) g.DrawPath(pen, p);
                return;
            }
            Mini(g, r, items.Count, i => items[i].Icon, i => items[i].Name);
            // a little badge with how many things are inside
            if (items.Count > 4 && r.Width > 30)
            {
                string n = items.Count > 99 ? "99+" : items.Count.ToString(CultureInfo.InvariantCulture);
                var f2 = Gfx.F("Segoe UI", r.Width * 0.2f, FontStyle.Bold);
                float bw = Math.Max(r.Width * 0.34f, g.MeasureString(n, f2).Width + r.Width * 0.08f), bh = r.Width * 0.3f;
                var br = new RectangleF(r.Right - bw * 0.8f, r.Y - bh * 0.25f, bw, bh);
                Gfx.FillRound(g, Color.FromArgb(255, 229, 57, 70), br, bh / 2);
                using (var b = new SolidBrush(Color.White)) g.DrawString(n, f2, b, br, Gfx.Center);
            }
        }

        // ================================================================ widgets
        public static void Widget(Graphics g, RectangleF r, App app, DockItem it, bool dark)
        {
            switch (it.Path)
            {
                case "clock": Clock(g, r, app.Now); break;
                case "date": Date(g, r, app.Now); break;
                case "weather": Weather(g, r, app); break;
                case "system": SystemTile(g, r, app); break;
                case "network": Network(g, r, app); break;
                case "battery": Battery(g, r, app); break;
                case "timer": Timer(g, r, app); break;
                case "media": Media(g, r, app); break;
                default: Letter(g, r, it.Name, null); break;
            }
        }

        static void Clock(Graphics g, RectangleF r, DateTime now)
        {
            Tile(g, r, Color.FromArgb(255, 44, 46, 56), Color.FromArgb(255, 22, 23, 30));
            var face = RectangleF.Inflate(r, -r.Width * 0.09f, -r.Height * 0.09f);
            using (var b = new SolidBrush(Color.FromArgb(255, 250, 250, 252))) g.FillEllipse(b, face);
            float cx = face.X + face.Width / 2, cy = face.Y + face.Height / 2, rad = face.Width / 2;
            if (r.Width >= 40)
            {
                var fnum = Gfx.F("Segoe UI", rad * 0.27f, FontStyle.Bold);
                using (var b = new SolidBrush(Color.FromArgb(255, 30, 30, 36)))
                    for (int i = 1; i <= 12; i++)
                    {
                        double a = i * Math.PI / 6; float n = rad * 0.74f;
                        var c = new PointF(cx + (float)Math.Sin(a) * n, cy - (float)Math.Cos(a) * n);
                        g.DrawString(i.ToString(CultureInfo.InvariantCulture), fnum, b, new RectangleF(c.X - rad * 0.3f, c.Y - rad * 0.2f, rad * 0.6f, rad * 0.4f), Gfx.Center);
                    }
            }
            else
                using (var pen = new Pen(Color.FromArgb(255, 40, 40, 48), Math.Max(1f, r.Width * 0.025f)))
                    for (int i = 0; i < 12; i++)
                    {
                        double a = i * Math.PI / 6; float o = rad * 0.9f, n = rad * (i % 3 == 0 ? 0.72f : 0.8f);
                        g.DrawLine(pen, cx + (float)Math.Sin(a) * n, cy - (float)Math.Cos(a) * n, cx + (float)Math.Sin(a) * o, cy - (float)Math.Cos(a) * o);
                    }
            Action<double, float, float, Color> hand = (ang, len, w, col) =>
            {
                using (var pen = new Pen(col, w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(pen, cx, cy, cx + (float)Math.Sin(ang) * len, cy - (float)Math.Cos(ang) * len);
            };
            double h = (now.Hour % 12 + now.Minute / 60.0) * Math.PI / 6, m = (now.Minute + now.Second / 60.0) * Math.PI / 30, s = now.Second * Math.PI / 30;
            hand(h, rad * 0.5f, Math.Max(1.5f, r.Width * 0.06f), Color.FromArgb(255, 30, 30, 36));
            hand(m, rad * 0.75f, Math.Max(1.2f, r.Width * 0.045f), Color.FromArgb(255, 30, 30, 36));
            hand(s, rad * 0.8f, Math.Max(1f, r.Width * 0.018f), Color.FromArgb(255, 255, 59, 48));
            using (var b = new SolidBrush(Color.FromArgb(255, 255, 59, 48))) g.FillEllipse(b, cx - r.Width * 0.035f, cy - r.Width * 0.035f, r.Width * 0.07f, r.Width * 0.07f);
        }

        static void Date(Graphics g, RectangleF r, DateTime now)
        {
            Tile(g, r, Color.White, Color.FromArgb(255, 238, 240, 245));
            using (var b = new SolidBrush(Color.FromArgb(255, 229, 57, 70)))
                g.DrawString(now.ToString("ddd", CultureInfo.CurrentCulture).ToUpperInvariant(), Gfx.F("Segoe UI", r.Height * 0.17f, FontStyle.Bold), b, new RectangleF(r.X, r.Y + r.Height * 0.08f, r.Width, r.Height * 0.25f), Gfx.Center);
            using (var b = new SolidBrush(Color.FromArgb(255, 30, 30, 36)))
                g.DrawString(now.Day.ToString(CultureInfo.InvariantCulture), Gfx.F("Segoe UI", r.Height * 0.44f, FontStyle.Regular), b, new RectangleF(r.X, r.Y + r.Height * 0.28f, r.Width, r.Height * 0.62f), Gfx.Center);
        }

        static void Weather(Graphics g, RectangleF r, App app)
        {
            var w = app.WeatherW;
            bool day = w == null || w.NowDay;
            Tile(g, r, day ? Color.FromArgb(255, 92, 170, 250) : Color.FromArgb(255, 36, 48, 110), day ? Color.FromArgb(255, 30, 104, 214) : Color.FromArgb(255, 10, 16, 44));
            using (var p = Gfx.Round(r, R(r)))
            {
                var st = g.Save(); g.SetClip(p, CombineMode.Intersect);
                if (day) Gfx.Glow(g, new PointF(r.Right - r.Width * 0.1f, r.Y + r.Height * 0.1f), r.Width * 0.7f, Color.FromArgb(90, 255, 236, 170));
                else for (int i = 0; i < 6; i++) using (var b = new SolidBrush(Color.FromArgb(160, 255, 255, 255))) g.FillEllipse(b, r.X + r.Width * (0.12f + 0.15f * i), r.Y + r.Height * (0.1f + 0.07f * (i % 3)), Math.Max(1f, r.Width * 0.025f), Math.Max(1f, r.Width * 0.025f));
                g.Restore(st);
            }
            if (w == null) return;
            if (!app.Preview) w.Wake();
            var ir = new RectangleF(r.X + r.Width * 0.28f, r.Y + r.Height * 0.12f, r.Width * 0.44f, r.Height * 0.44f);
            try { w.DrawIcon(g, ir); } catch { }
            string t = double.IsNaN(w.NowTemp) ? "--°" : Math.Round(w.NowTemp).ToString(CultureInfo.InvariantCulture) + "°";
            using (var b = new SolidBrush(Color.White)) g.DrawString(t, Gfx.F("Segoe UI", r.Height * 0.27f, FontStyle.Bold), b, new RectangleF(r.X, r.Y + r.Height * 0.52f, r.Width, r.Height * 0.4f), Gfx.Center);
        }

        static void SystemTile(Graphics g, RectangleF r, App app)
        {
            Tile(g, r, Color.FromArgb(255, 72, 76, 92), Color.FromArgb(255, 38, 40, 52));
            var st = app.Stats;
            float ram = st.RamTotal > 0 ? (float)st.RamUsed / st.RamTotal : 0f;
            bool wide = r.Width > r.Height * 1.4f;
            if (!wide)
            {
                for (int i = 0; i < 2; i++)
                {
                    float v = i == 0 ? st.Cpu : ram, w = Math.Max(2f, r.Width * 0.07f);
                    var ring = RectangleF.Inflate(r, -r.Width * (0.13f + i * 0.13f), -r.Height * (0.13f + i * 0.13f));
                    Color c = i == 0 ? Color.FromArgb(255, 94, 230, 160) : Color.FromArgb(255, 110, 170, 255);
                    using (var pen = new Pen(Color.FromArgb(60, 255, 255, 255), w)) g.DrawEllipse(pen, ring);
                    if (v > 0.005f) using (var pen = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, ring, -90, 360 * Math.Min(1f, v));
                }
                using (var b = new SolidBrush(Color.White)) g.DrawString((int)Math.Round(st.Cpu * 100) + "%", Gfx.F("Segoe UI", r.Height * 0.15f, FontStyle.Bold), b, r, Gfx.Center);
                return;
            }
            var f = Gfx.F("Segoe UI", r.Height * 0.21f, FontStyle.Bold);
            float px = r.Width * (wide ? 0.07f : 0.1f), bw = r.Width - 2 * px, bh = Math.Max(2f, r.Height * 0.07f);
            for (int i = 0; i < 2; i++)
            {
                float v = i == 0 ? st.Cpu : ram;
                string label = (i == 0 ? "CPU " : "RAM ") + (int)Math.Round(v * 100) + "%";
                float y = r.Y + r.Height * (i == 0 ? 0.12f : 0.54f);
                using (var b = new SolidBrush(Color.White)) g.DrawString(label, f, b, new RectangleF(r.X + px, y, bw, r.Height * 0.26f), Gfx.Left);
                var track = new RectangleF(r.X + px, y + r.Height * 0.27f, bw, bh);
                Gfx.FillRound(g, Color.FromArgb(70, 255, 255, 255), track, bh / 2);
                Color c = v > 0.85f ? Color.FromArgb(255, 255, 99, 99) : v > 0.6f ? Color.FromArgb(255, 255, 190, 80) : (i == 0 ? Color.FromArgb(255, 94, 230, 160) : Color.FromArgb(255, 110, 170, 255));
                var fill = new RectangleF(track.X, track.Y, Math.Max(bh, bw * Math.Min(1f, v)), bh);
                using (var p = Gfx.Round(fill, bh / 2)) using (var lg = new LinearGradientBrush(new PointF(fill.X - 1, 0), new PointF(fill.Right + 1, 0), Color.FromArgb(255, Math.Min(255, c.R + 40), Math.Min(255, c.G + 20), Math.Min(255, c.B + 20)), c)) g.FillPath(lg, p);
            }
        }

        // ---- network speed, measured by the dock itself (so the desktop widget can stay off) ----
        static long lastRx = -1, lastTx = -1; static DateTime lastNet; public static double Down, Up;
        public static void SampleNet()
        {
            if ((DateTime.Now - lastNet).TotalSeconds < 1.5) return;
            try
            {
                long rx = 0, tx = 0;
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var s = n.GetIPv4Statistics(); rx += s.BytesReceived; tx += s.BytesSent;
                }
                var now = DateTime.Now;
                if (lastRx >= 0) { double sec = Math.Max(0.5, (now - lastNet).TotalSeconds); Down = Math.Max(0, (rx - lastRx) / sec); Up = Math.Max(0, (tx - lastTx) / sec); }
                lastRx = rx; lastTx = tx; lastNet = now;
            }
            catch { }
        }
        public static string Speed(double bps)
        {
            if (bps >= 1048576) return (bps / 1048576).ToString(bps >= 10485760 ? "0" : "0.0", CultureInfo.InvariantCulture) + " MB/s";
            if (bps >= 1024) return (bps / 1024).ToString("0", CultureInfo.InvariantCulture) + " KB/s";
            return ((int)bps).ToString(CultureInfo.InvariantCulture) + " B/s";
        }

        static void Network(Graphics g, RectangleF r, App app)
        {
            if (!app.Preview) SampleNet(); else { Down = 4.1 * 1024; Up = 1.6 * 1024; }
            Tile(g, r, Color.FromArgb(255, 56, 206, 230), Color.FromArgb(255, 18, 150, 196));
            bool wide = r.Width > r.Height * 1.4f;
            var f = Gfx.F("Segoe UI", r.Height * (wide ? 0.24f : 0.16f), FontStyle.Bold);
            var f2 = Gfx.F("Segoe UI", r.Height * (wide ? 0.19f : 0.14f), FontStyle.Bold);
            using (var b = new SolidBrush(Color.White)) g.DrawString("↓ " + Speed(Down), f, b, new RectangleF(r.X, r.Y + r.Height * 0.14f, r.Width, r.Height * 0.38f), Gfx.Center);
            using (var b = new SolidBrush(Color.FromArgb(220, 255, 255, 255))) g.DrawString("↑ " + Speed(Up), f2, b, new RectangleF(r.X, r.Y + r.Height * 0.5f, r.Width, r.Height * 0.34f), Gfx.Center);
        }

        static void Battery(Graphics g, RectangleF r, App app)
        {
            int pct = app.Stats.Battery; bool chg = app.Stats.Charging;
            Color top = pct >= 0 && pct <= 15 && !chg ? Color.FromArgb(255, 255, 92, 92) : Color.FromArgb(255, 62, 214, 120);
            Tile(g, r, top, Darker(top, 0.22f));
            string t = pct < 0 ? "AC" : pct + "%";
            var body = new RectangleF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.16f, r.Width * 0.5f, r.Height * 0.24f);
            using (var p = Gfx.Round(body, body.Height * 0.3f)) using (var pen = new Pen(Color.FromArgb(230, 255, 255, 255), Math.Max(1f, r.Width * 0.03f))) g.DrawPath(pen, p);
            Gfx.FillRound(g, Color.FromArgb(230, 255, 255, 255), new RectangleF(body.Right + r.Width * 0.02f, body.Y + body.Height * 0.3f, r.Width * 0.05f, body.Height * 0.4f), r.Width * 0.02f);
            float lvl = pct < 0 ? 1f : pct / 100f;
            Gfx.FillRound(g, Color.White, new RectangleF(body.X + r.Width * 0.04f, body.Y + r.Width * 0.04f, Math.Max(1f, (body.Width - r.Width * 0.08f) * lvl), body.Height - r.Width * 0.08f), body.Height * 0.18f);
            using (var b = new SolidBrush(Color.White)) g.DrawString(t, Gfx.F("Segoe UI", r.Height * (t.Length > 3 ? 0.2f : 0.23f), FontStyle.Bold), b, new RectangleF(r.X, r.Y + r.Height * 0.4f, r.Width, r.Height * 0.3f), Gfx.Center);
            string s = pct < 0 ? Lang.L("plugged in") : chg ? Lang.L("charging") : Lang.L("battery");
            using (var b = new SolidBrush(Color.FromArgb(225, 255, 255, 255))) g.DrawString(s, Gfx.F("Segoe UI", r.Height * 0.13f, FontStyle.Bold), b, new RectangleF(r.X, r.Y + r.Height * 0.66f, r.Width, r.Height * 0.24f), Gfx.Center);
        }

        static void Timer(Graphics g, RectangleF r, App app)
        {
            var f = app.FocusW;
            bool on = f != null && f.IsRunning, brk = f != null && f.OnBreak;
            Color c = brk ? Color.FromArgb(255, 34, 190, 130) : Color.FromArgb(255, 255, 112, 67);
            Tile(g, r, on ? Lighter(c, 0.1f) : Color.FromArgb(255, 70, 72, 84), on ? Darker(c, 0.2f) : Color.FromArgb(255, 40, 42, 52));
            float done = f == null ? 0f : f.Done;
            var ring = RectangleF.Inflate(r, -r.Width * 0.14f, -r.Height * 0.14f);
            float w = Math.Max(2f, r.Width * 0.07f);
            using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), w)) g.DrawEllipse(pen, ring);
            if (done > 0.001f) using (var pen = new Pen(Color.White, w) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, ring, -90, 360 * done);
            int left = f == null ? app.Settings.FocusMinutes * 60 : f.SecondsLeft;
            string t = (left / 60).ToString(CultureInfo.InvariantCulture) + ":" + (left % 60).ToString("00", CultureInfo.InvariantCulture);
            using (var b = new SolidBrush(Color.White)) g.DrawString(t, Gfx.F("Segoe UI", r.Height * (t.Length > 4 ? 0.17f : 0.2f), FontStyle.Bold), b, r, Gfx.Center);
        }

        // ---- now playing, read by the dock itself ----
        public static DockMedia Music = new DockMedia();
        static void Media(Graphics g, RectangleF r, App app)
        {
            var m = Music; m.Need(app);
            Tile(g, r, Color.FromArgb(255, 58, 50, 78), Color.FromArgb(255, 26, 22, 38));
            bool wide = r.Width > r.Height * 1.4f;
            var cov = new RectangleF(r.X + r.Height * 0.12f, r.Y + r.Height * 0.12f, r.Height * 0.76f, r.Height * 0.76f);
            if (!wide) cov = RectangleF.Inflate(r, -r.Width * 0.12f, -r.Height * 0.12f);
            if (m.Cover != null) using (var p = Gfx.Round(cov, cov.Width * 0.18f)) { var st = g.Save(); g.SetClip(p, CombineMode.Intersect); g.DrawImage(m.Cover, cov); g.Restore(st); }
            else Note(g, cov, Color.FromArgb(255, 250, 45, 72));
            if (!wide)
            {
                if (m.Has) PlayGlyph(g, new RectangleF(r.X + r.Width * 0.6f, r.Y + r.Height * 0.6f, r.Width * 0.34f, r.Height * 0.34f), m.Playing, true);
                return;
            }
            float tx = cov.Right + r.Height * 0.1f, tw = r.Right - tx - r.Height * 0.5f;
            string title = m.Has ? m.Title : Lang.L("Nothing playing");
            using (var b = new SolidBrush(Color.White)) g.DrawString(title, Gfx.F("Segoe UI", r.Height * 0.16f, FontStyle.Bold), b, new RectangleF(tx, r.Y + r.Height * 0.2f, tw, r.Height * 0.3f), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter });
            using (var b = new SolidBrush(Color.FromArgb(190, 255, 255, 255))) g.DrawString(m.Has ? m.Artist : "", Gfx.F("Segoe UI", r.Height * 0.15f, FontStyle.Regular), b, new RectangleF(tx, r.Y + r.Height * 0.5f, tw, r.Height * 0.28f), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter });
            PlayGlyph(g, new RectangleF(r.Right - r.Height * 0.5f, r.Y + r.Height * 0.27f, r.Height * 0.46f, r.Height * 0.46f), m.Playing, false);
        }

        static void Note(Graphics g, RectangleF r, Color c)
        {
            Tile(g, r, Lighter(c, 0.15f), Darker(c, 0.15f));
            float s = r.Width;
            using (var b = new SolidBrush(Color.White))
            {
                g.FillEllipse(b, r.X + s * 0.25f, r.Y + s * 0.58f, s * 0.2f, s * 0.15f);
                g.FillEllipse(b, r.X + s * 0.55f, r.Y + s * 0.52f, s * 0.2f, s * 0.15f);
                g.FillRectangle(b, r.X + s * 0.41f, r.Y + s * 0.22f, s * 0.045f, s * 0.42f);
                g.FillRectangle(b, r.X + s * 0.71f, r.Y + s * 0.16f, s * 0.045f, s * 0.42f);
                g.FillPolygon(b, new[] { new PointF(r.X + s * 0.41f, r.Y + s * 0.22f), new PointF(r.X + s * 0.755f, r.Y + s * 0.16f), new PointF(r.X + s * 0.755f, r.Y + s * 0.26f), new PointF(r.X + s * 0.41f, r.Y + s * 0.32f) });
            }
        }

        public static void PlayGlyph(Graphics g, RectangleF r, bool playing, bool disc)
        {
            if (disc) using (var b = new SolidBrush(Color.FromArgb(220, 0, 0, 0))) g.FillEllipse(b, r);
            float s = r.Width, cx = r.X + s / 2, cy = r.Y + r.Height / 2;
            using (var b = new SolidBrush(Color.White))
            {
                if (playing) { g.FillRectangle(b, cx - s * 0.2f, cy - s * 0.22f, s * 0.13f, s * 0.44f); g.FillRectangle(b, cx + s * 0.07f, cy - s * 0.22f, s * 0.13f, s * 0.44f); }
                else g.FillPolygon(b, new[] { new PointF(cx - s * 0.14f, cy - s * 0.24f), new PointF(cx + s * 0.24f, cy), new PointF(cx - s * 0.14f, cy + s * 0.24f) });
            }
        }

        public static string Tooltip(App app, DockItem it)
        {
            switch (it.Path)
            {
                case "clock": return app.Now.ToString(app.Settings.Clock24 ? "HH:mm" : "h:mm tt", CultureInfo.CurrentCulture);
                case "date": return app.Now.ToString("D", CultureInfo.CurrentCulture);
                case "weather": { var w = app.WeatherW; if (w == null || double.IsNaN(w.NowTemp)) return Lang.L("Weather") + (string.IsNullOrEmpty(app.Settings.WeatherCity) ? " — " + Lang.L("right-click to choose a city") : ""); return w.Place + "  ·  " + WeatherWidget.Describe(w.NowCode); }
                case "system": return Lang.L("CPU and memory") + "  ·  " + Lang.L("click for Task Manager");
                case "network": return Lang.L("Network speed");
                case "battery": return Lang.L("Battery");
                case "timer": { var f = app.FocusW; return f != null && f.IsRunning ? Lang.L("Focus timer — click to pause") : Lang.L("Focus timer — click to start"); }
                case "media": return Music.Has ? Music.Title + (Music.Artist.Length > 0 ? " — " + Music.Artist : "") : Lang.L("Nothing playing");
            }
            return it.Name;
        }

        public static void Click(App app, DockWindow dock, DockItem it, PointF at)
        {
            try
            {
                switch (it.Path)
                {
                    case "clock": case "date": Process.Start(new ProcessStartInfo("ms-clock:") { UseShellExecute = true }); break;
                    case "weather": if (app.WeatherW != null) { if (string.IsNullOrEmpty(app.Settings.WeatherCity)) app.WeatherW.ChooseCity(); else app.WeatherW.Fetch(); } break;
                    case "system": Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }); break;
                    case "network": Process.Start(new ProcessStartInfo("ms-settings:network") { UseShellExecute = true }); break;
                    case "battery": Process.Start(new ProcessStartInfo("ms-settings:batterysaver") { UseShellExecute = true }); break;
                    case "timer": if (app.FocusW != null) app.FocusW.Toggle(); break;
                    case "media":
                        MusicWidget.Key(0xB3);   // play / pause, like the key on a keyboard
                        Music.Toggled();
                        break;
                }
            }
            catch { }
        }

        public static void Menu(App app, ContextMenuStrip m, DockItem it)
        {
            switch (it.Path)
            {
                case "weather":
                    m.Items.Add(Lang.L("Refresh"), null, delegate { if (app.WeatherW != null) app.WeatherW.Fetch(); });
                    m.Items.Add(Lang.L("Change city…"), null, delegate { if (app.WeatherW != null) app.WeatherW.ChooseCity(); });
                    break;
                case "timer":
                    m.Items.Add(Lang.L("Start / pause"), null, delegate { if (app.FocusW != null) app.FocusW.Toggle(); });
                    m.Items.Add(Lang.L("Reset"), null, delegate { if (app.FocusW != null) app.FocusW.Reset(); });
                    break;
                case "media":
                    m.Items.Add(Lang.L("Play / pause"), null, delegate { MusicWidget.Key(0xB3); Music.Toggled(); });
                    m.Items.Add(Lang.L("Next song"), null, delegate { MusicWidget.Key(0xB0); });
                    m.Items.Add(Lang.L("Previous song"), null, delegate { MusicWidget.Key(0xB1); });
                    break;
                default: return;
            }
            m.Items.Add(new ToolStripSeparator());
        }

        /// <summary>Made-up app icons for the screenshots.</summary>
        public static Bitmap SampleIcon(string name, int i)
        {
            var b = new Bitmap(96, 96, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                Gfx.Setup(g); var r = new RectangleF(2, 2, 92, 92);
                Color c = tones[(i * 3 + 1) % tones.Length];
                switch (name)
                {
                    case "File Explorer": Letter(g, r, "", "folder"); break;
                    case "Browser":
                        Tile(g, r, Color.White, Color.FromArgb(255, 232, 236, 244));
                        using (var pen = new Pen(Color.FromArgb(255, 48, 130, 246), 9)) g.DrawEllipse(pen, 22, 22, 52, 52);
                        using (var pen = new Pen(Color.FromArgb(255, 48, 130, 246), 5)) { g.DrawEllipse(pen, 36, 22, 24, 52); g.DrawLine(pen, 22, 48, 74, 48); }
                        break;
                    case "Music":   // headphones on a violet-to-pink tile (GlassDesk's own, not a copy of any app's icon)
                        Tile(g, r, Color.FromArgb(255, 255, 120, 190), Color.FromArgb(255, 124, 92, 255));
                        using (var pen = new Pen(Color.White, 7) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, 24, 22, 48, 48, 180, 180);
                        using (var bb = new SolidBrush(Color.White)) { using (var p1 = Gfx.Round(new RectangleF(20, 46, 14, 24), 6)) g.FillPath(bb, p1); using (var p2 = Gfx.Round(new RectangleF(62, 46, 14, 24), 6)) g.FillPath(bb, p2); }
                        break;
                    case "Mail":
                        Tile(g, r, Color.FromArgb(255, 70, 160, 255), Color.FromArgb(255, 26, 110, 230));
                        using (var bb = new SolidBrush(Color.White)) g.FillRectangle(bb, 22, 32, 52, 34);
                        using (var pen = new Pen(Color.FromArgb(255, 26, 110, 230), 4)) g.DrawLines(pen, new[] { new PointF(22, 32), new PointF(48, 52), new PointF(74, 32) });
                        break;
                    case "Photos":  // a sun over hills on a teal tile
                        Tile(g, r, Color.FromArgb(255, 100, 220, 210), Color.FromArgb(255, 20, 150, 170));
                        using (var bb = new SolidBrush(Color.FromArgb(255, 255, 214, 10))) g.FillEllipse(bb, 54, 22, 18, 18);
                        using (var bb = new SolidBrush(Color.White)) g.FillPolygon(bb, new[] { new PointF(18, 72), new PointF(40, 42), new PointF(56, 60), new PointF(64, 52), new PointF(78, 72) });
                        break;
                    case "Code":
                        Tile(g, r, Color.FromArgb(255, 40, 150, 240), Color.FromArgb(255, 18, 90, 190));
                        using (var pen = new Pen(Color.White, 8) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        { g.DrawLines(pen, new[] { new PointF(36, 32), new PointF(22, 48), new PointF(36, 64) }); g.DrawLines(pen, new[] { new PointF(60, 32), new PointF(74, 48), new PointF(60, 64) }); }
                        break;
                    case "Games":
                        Tile(g, r, Color.FromArgb(255, 40, 44, 60), Color.FromArgb(255, 18, 20, 30));
                        using (var p = Gfx.Round(new RectangleF(18, 34, 60, 32), 16)) using (var bb = new SolidBrush(Color.FromArgb(255, 124, 156, 255))) g.FillPath(bb, p);
                        using (var bb = new SolidBrush(Color.White)) { g.FillRectangle(bb, 28, 47, 14, 5); g.FillRectangle(bb, 32, 43, 5, 13); g.FillEllipse(bb, 58, 42, 7, 7); g.FillEllipse(bb, 64, 49, 7, 7); }
                        break;
                    case "Chat":
                        Tile(g, r, Color.FromArgb(255, 110, 120, 255), Color.FromArgb(255, 80, 70, 220));
                        using (var bb = new SolidBrush(Color.White)) { using (var p = Gfx.Round(new RectangleF(20, 24, 56, 38), 14)) g.FillPath(bb, p); g.FillPolygon(bb, new[] { new PointF(30, 58), new PointF(26, 74), new PointF(44, 60) }); }
                        break;
                    default: Letter(g, r, name, null); break;
                }
            }
            return b;
        }
    }

    /// <summary>"What's playing" for the dock: the same Windows media service the music widget uses.</summary>
    internal class DockMedia
    {
        public string Title = "", Artist = "", Status = "", Source = "";
        public Bitmap Cover;
        MediaNow reader; int wantedAt;
        public bool Has { get { return Status.Length > 0 && Title.Length > 0; } }
        public bool Playing { get { return Status == "Playing"; } }
        static string CoverFile { get { return Path.Combine(Settings.Folder, "dock-cover.png"); } }

        /// <summary>Starts reading when the dock shows a media tile or a player's preview.</summary>
        public void Need(App app)
        {
            wantedAt = Environment.TickCount;
            if (app.Preview) { if (Title.Length == 0) { Title = "Neon Avenue"; Artist = "Glass Echoes"; Status = "Playing"; } return; }
            if (reader != null || !Native.IsWindows) return;
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                var inv = app.Invoker;
                reader = new MediaNow(CoverFile, line => { try { inv.BeginInvoke(new Action(delegate { OnLine(line); })); } catch { } });
                reader.Start();
            }
            catch (Exception ex) { Program.Log(ex); reader = null; }
        }
        public void Stop() { if (reader != null) { reader.Stop(); reader = null; } }
        public void Toggled() { if (Status == "Playing") Status = "Paused"; else if (Status.Length > 0) Status = "Playing"; }

        void OnLine(string line)
        {
            // nobody looked for a minute: stop asking Windows
            if (Environment.TickCount - wantedAt > 60000) { Stop(); return; }
            if (line == "N") { Status = ""; return; }
            string[] p = line.Split('\t');
            if (p.Length < 7 || p[0] != "S") return;
            Status = p[1]; Title = p[2].Trim(); Artist = p[3].Trim(); Source = p.Length > 7 ? p[7] : "";
            if (p[6] == "1") { try { using (var fs = new FileStream(CoverFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var img = Image.FromStream(fs)) { var c = new Bitmap(img); if (Cover != null) Cover.Dispose(); Cover = c; } } catch { } }
            else if (p[6] == "-") { if (Cover != null) Cover.Dispose(); Cover = null; }
        }

        /// <summary>True when this program is the one playing (Spotify.exe and "Spotify", msedge.exe and "MSEdge"...).</summary>
        public bool PlayedBy(string exe)
        {
            if (!Has || string.IsNullOrEmpty(exe) || Source.Length == 0) return false;
            string n = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
            return n.Length > 2 && Source.ToLowerInvariant().Contains(n);
        }
    }
}
