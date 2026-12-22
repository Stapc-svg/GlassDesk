// GlassDesk 3.5 - how every widget is drawn in the macOS look. (The Glass look is still drawn in each widget's own file.)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace GlassDesk
{
    internal abstract partial class Widget
    {
        /// <summary>Text the Apple way: exact left edge, the right cut of the typeface for its size. align: 0 left, 1 middle, 2 right.</summary>
        protected float Say(Graphics g, string s, float px, string weight, Color c, float x, float y, float w, int align)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            var f = MacType.For(s, MacType.Pick(T, T.Sf(px), weight, px));
            var r = new RectangleF(x, y, Math.Max(1, w), f.Size * 1.36f);
            if (!CardLook && T.Dark) using (var sh = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.DrawString(s, f, sh, new RectangleF(r.X, r.Y + T.Sf(1), r.Width, r.Height), MacType.Fmt(align, false, false));
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, r, MacType.Fmt(align, false, false));
            return Math.Min(w, MacType.Width(g, s, f));
        }
        protected void Wrap(Graphics g, string s, float px, string weight, Color c, RectangleF r)
        {
            var f = MacType.For(s, MacType.Pick(T, T.Sf(px), weight, px));
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, r, MacType.Fmt(0, false, true));
        }
        protected void Arc(Graphics g, RectangleF r, float pw, float v, Color c, Color track)
        {
            var i = RectangleF.Inflate(r, -pw / 2, -pw / 2);
            using (var pen = new Pen(track, pw)) g.DrawEllipse(pen, i);
            v = Math.Max(0, Math.Min(1, v));
            if (v > 0.004f) using (var pen = new Pen(c, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, i, -90, 360 * v);
        }
        protected Color SysC(string n) { return Sys.Get(n, T.Dark); }
        protected Color Faint(Color c) { return Color.FromArgb(T.Dark ? 54 : 38, c); }
        /// <summary>The colored round badge with a small white picture, like the one on Reminders.</summary>
        protected void Badge(Graphics g, string icon, float x, float y, float d, Color c)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, x, y, d, d);
            WRender.Glyph(g, icon, new RectangleF(x + d * 0.24f, y + d * 0.24f, d * 0.52f, d * 0.52f), Color.White);
        }
        protected void Curve(Graphics g, RectangleF r, float[] h, Color c)
        {
            int n = h.Length; var pts = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                float a = h[Math.Max(0, i - 1)], b = h[i], d = h[Math.Min(n - 1, i + 1)];
                pts[i] = new PointF(r.X + r.Width * i / (n - 1), r.Bottom - 1 - (r.Height - 3) * Math.Max(0, Math.Min(1, (a + 2 * b + d) / 4)));
            }
            using (var p = new GraphicsPath())
            {
                p.AddCurve(pts, 0.4f); p.AddLine(r.Right, r.Bottom, r.X, r.Bottom); p.CloseFigure();
                using (var lg = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Bottom + 1), Color.FromArgb(110, c), Color.FromArgb(0, c))) g.FillPath(lg, p);
            }
            using (var pen = new Pen(c, T.Sf(1.8f)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawCurve(pen, pts, 0.4f);
        }
        /// <summary>Rings with a small picture inside and the number under them, like Batteries.</summary>
        protected void Rings(Graphics g, RectangleF r, List<RingItem> items)
        {
            float cw = r.Width / 4f, d = Math.Min(T.Sf(56), cw - T.Sf(14)), rowH = T.Sf(104);
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i]; int row = i / 4, inRow = Math.Min(4, items.Count - row * 4);
                float left = r.X + (r.Width - cw * inRow) / 2, cx = left + cw * (i % 4) + cw / 2, y = r.Y + row * rowH;
                Arc(g, new RectangleF(cx - d / 2, y, d, d), T.Sf(5.5f), it.V, it.C, Faint(it.C));
                WRender.Glyph(g, it.Icon, new RectangleF(cx - d * 0.19f, y + d * 0.31f, d * 0.38f, d * 0.38f), T.Text);
                Say(g, it.Value, 14, "semibold", T.Text, cx - cw / 2, y + d + T.Sf(6), cw, 1);
                Say(g, it.Label, 10.5f, "regular", T.SubText, cx - cw / 2, y + d + T.Sf(24), cw, 1);
            }
        }
        protected class RingItem { public string Icon, Value, Label; public float V; public Color C; }
    }

    internal partial class ClockWidget
    {
        void PaintCard(Graphics g, DateTime now)
        {
            Rectangle r = Inner; float d = Math.Min(r.Height + T.Sf(6), r.Width * 0.44f);
            var face = new RectangleF(r.X - T.Sf(4), r.Y + (r.Height - d) / 2f, d, d);
            Dial(g, face, now, true);
            float x = face.Right + T.Sf(20), w = r.Right - x + T.Sf(4), y = r.Y + (r.Height - T.Sf(86)) / 2;
            Say(g, now.ToString("dddd", CultureInfo.CurrentCulture).ToUpper(CultureInfo.CurrentCulture), 11.5f, "semibold", SysC("orange"), x, y, w, 0);
            Say(g, Cfg.Clock24 ? now.ToString("HH:mm", CultureInfo.InvariantCulture) : now.ToString("h:mm", CultureInfo.InvariantCulture), 42, "light", T.Text, x - T.Sf(1), y + T.Sf(12), w, 0);
            Say(g, now.ToString("d MMMM", CultureInfo.CurrentCulture) + (Cfg.Clock24 ? "" : "  " + now.ToString("tt", CultureInfo.InvariantCulture)), 13, "regular", T.SubText, x, y + T.Sf(67), w, 0);
        }
    }

    internal partial class SystemWidget
    {
        void PaintCard(Graphics g)
        {
            var st = App.Stats; var items = new List<RingItem>();
            float mem = st.RamTotal > 0 ? (float)st.RamUsed / st.RamTotal : 0;
            items.Add(new RingItem { Icon = "chip", Label = Lang.L("CPU"), Value = (st.Cpu * 100).ToString("0") + "%", V = st.Cpu, C = st.Cpu > 0.9f ? SysC("red") : SysC("green") });
            items.Add(new RingItem { Icon = "memory", Label = Lang.L("Memory"), Value = st.RamTotal > 0 ? (mem * 100).ToString("0") + "%" : "—", V = mem, C = mem > 0.9f ? SysC("red") : SysC("blue") });
            var drives = App.Settings.AllDrives && st.Drives.Count > 0 ? st.Drives : new List<Tuple<string, long, long>> { Tuple.Create(st.DiskName, st.DiskTotal, st.DiskFree) };
            foreach (var d in drives)
            {
                float used = d.Item2 > 0 ? 1f - (float)d.Item3 / d.Item2 : 0;
                items.Add(new RingItem { Icon = "disk", Label = d.Item1.Split(' ')[0] + " " + Lang.L("free"), Value = GB(d.Item3).Replace(".0 GB", " GB"), V = used, C = used > 0.9f ? SysC("red") : SysC("orange") });
            }
            if (st.Battery >= 0) items.Add(new RingItem { Icon = st.Charging ? "bolt" : "battery", Label = Lang.L("Battery"), Value = st.Battery + "%", V = st.Battery / 100f, C = st.Battery <= 20 && !st.Charging ? SysC("red") : SysC("green") });
            int rows = (items.Count + 3) / 4; Rectangle r = Inner; float h = rows * T.Sf(104) - T.Sf(8);
            Rings(g, new RectangleF(r.X - T.Sf(4), r.Y + Math.Max(0, (r.Height - h) / 2), r.Width + T.Sf(8), h), items);
        }
    }

    internal partial class NotesWidget
    {
        protected override void PaintMacBack(Graphics g, GraphicsPath path, RectangleF pr)
        {
            base.PaintMacBack(g, path, pr); if (!CardLook || IsRolled) return;
            var st = g.Save(); g.SetClip(new RectangleF(pr.X, pr.Y, pr.Width, T.Sf(38) + TabH), CombineMode.Intersect);
            MacCard.Fill(g, path, new RectangleF(pr.X, pr.Y, pr.Width, T.Sf(38) + TabH), Color.FromArgb(255, 255, 214, 60), Color.FromArgb(255, 250, 192, 20));
            g.Restore(st);
        }
        void PaintCard(Graphics g)
        {
            float x = Panel.X + T.Sf(18), w = Panel.Width - T.Sf(36), y = Panel.Y + TabH;
            Color head = CardLook ? Color.FromArgb(255, 74, 52, 0) : SysC("yellow");
            WRender.Glyph(g, "note", new RectangleF(x, y + T.Sf(11), T.Sf(16), T.Sf(16)), head);
            Say(g, Lang.L("Notes"), 13.5f, "semibold", head, x + T.Sf(23), y + T.Sf(10.5f), w, 0);
            string text = (Cfg.NotesText ?? "").Replace("\r", "").Trim();
            string first = text, rest = ""; int nl = text.IndexOf('\n'); if (nl > 0) { first = text.Substring(0, nl).Trim(); rest = text.Substring(nl + 1).Trim(); }
            if (first.Length == 0) first = Lang.L("Double-click to write a note.");
            y += T.Sf(38) + T.Sf(13);
            Say(g, first, 15, "semibold", T.Text, x, y, w, 0);
            Say(g, App.Now.ToString("d MMMM", CultureInfo.CurrentCulture), 11.5f, "regular", T.SubText, x, y + T.Sf(21), w, 0);
            if (rest.Length > 0) Wrap(g, rest, 13, "regular", T.Dark ? Color.FromArgb(255, 214, 214, 220) : Color.FromArgb(255, 60, 60, 66), new RectangleF(x, y + T.Sf(43), w, Panel.Bottom - T.Sf(14) - y - T.Sf(43)));
        }
    }

    internal partial class WeatherWidget
    {
        void Sky(out Color top, out Color bot)
        {
            bool snow = code >= 71 && code <= 77 || code == 85 || code == 86, wet = code >= 51 && !snow;
            if (code >= 95) { top = Color.FromArgb(255, 38, 44, 62); bot = Color.FromArgb(255, 84, 92, 118); }
            else if (!isDay) { top = Color.FromArgb(255, 10, 18, 48); bot = Color.FromArgb(255, 52, 62, 112); if (code >= 3) { top = Color.FromArgb(255, 28, 34, 54); bot = Color.FromArgb(255, 70, 78, 104); } }
            else if (wet) { top = Color.FromArgb(255, 62, 84, 116); bot = Color.FromArgb(255, 112, 138, 168); }
            else if (snow) { top = Color.FromArgb(255, 104, 138, 178); bot = Color.FromArgb(255, 160, 186, 212); }
            else if (code >= 3) { top = Color.FromArgb(255, 78, 108, 150); bot = Color.FromArgb(255, 128, 158, 194); }
            else { top = Color.FromArgb(255, 30, 104, 206); bot = Color.FromArgb(255, 96, 172, 244); }
        }
        string HL { get { return days.Count > 0 ? string.Format(Lang.L("H {0}°  L {1}°"), Math.Round(days[0].Max), Math.Round(days[0].Min)) : ""; } }

        void PaintCard(Graphics g, string city)
        {
            Rectangle r = Inner; Color ink = Color.White, soft = Color.FromArgb(200, 255, 255, 255); float x = r.X, w = r.Width;
            string t = Math.Round(temp).ToString(CultureInfo.InvariantCulture) + "°";
            if (IsSmall)
            {
                Say(g, city, 14, "semibold", ink, x, r.Y, w, 0); Say(g, t, 42, "light", ink, x - T.Sf(1), r.Y + T.Sf(15), w, 0);
                WeatherIcon(g, new RectangleF(x - T.Sf(1), r.Bottom - T.Sf(60), T.Sf(24), T.Sf(24)), code, isDay);
                Say(g, Describe(code), 12.5f, "semibold", ink, x, r.Bottom - T.Sf(32), w, 0); Say(g, HL, 12, "regular", ink, x, r.Bottom - T.Sf(15), w, 0); return;
            }
            Say(g, city, 15, "semibold", ink, x, r.Y, w * 0.6f, 0); Say(g, t, 46, "light", ink, x - T.Sf(1), r.Y + T.Sf(15), w * 0.5f, 0);
            WeatherIcon(g, new RectangleF(r.Right - T.Sf(25), r.Y - T.Sf(2), T.Sf(25), T.Sf(25)), code, isDay);
            Say(g, Describe(code), 13, "semibold", ink, x + w * 0.4f, r.Y + T.Sf(29), w * 0.6f, 2); Say(g, HL, 12.5f, "regular", ink, x + w * 0.4f, r.Y + T.Sf(47), w * 0.6f, 2);
            float y = r.Y + T.Sf(IsMedium ? 73 : 86); int n = Math.Min(IsMedium ? 6 : 5, hours.Count > 0 ? hours.Count : days.Count);
            for (int i = 0; i < n; i++)
            {
                float cw = w / n, cx = x + i * cw; string top, v; int c; bool lit = true;
                if (hours.Count > 0) { var h = hours[i]; top = h.Time.ToString(Cfg.Clock24 ? "HH" : "h tt", CultureInfo.InvariantCulture); c = h.Code; v = Math.Round(h.Temp) + "°"; lit = sunrise == DateTime.MinValue || h.Time.TimeOfDay > sunrise.TimeOfDay && h.Time.TimeOfDay < sunset.TimeOfDay; }
                else { var d = days[i]; top = d.Date.ToString("ddd", CultureInfo.CurrentCulture); c = d.Code; v = Math.Round(d.Max) + "°"; }
                Say(g, top, 11, "semibold", soft, cx, y, cw, 1); WeatherIcon(g, new RectangleF(cx + cw / 2 - T.Sf(12), y + T.Sf(17), T.Sf(24), T.Sf(24)), c, lit); Say(g, v, 13, "semibold", ink, cx, y + T.Sf(44), cw, 1);
            }
            if (IsMedium || days.Count == 0) return;
            y += T.Sf(72);
            // each day: low, high, and a bar showing where they sit in the whole range
            double lo = double.MaxValue, hi = double.MinValue; foreach (var d in days) { lo = Math.Min(lo, d.Min); hi = Math.Max(hi, d.Max); }
            float rh = Math.Min(T.Sf(33), (r.Bottom + T.Sf(4) - y) / days.Count);
            for (int i = 0; i < days.Count; i++)
            {
                var d = days[i]; float cy = y + i * rh + rh / 2;
                using (var pen = new Pen(Color.FromArgb(46, 255, 255, 255), 1f)) g.DrawLine(pen, x, y + i * rh, r.Right, y + i * rh);
                Say(g, i == 0 ? Lang.L("Today") : d.Date.ToString("ddd", CultureInfo.CurrentCulture), 13, "semibold", ink, x, cy - T.Sf(8.5f), T.Sf(64), 0);
                WeatherIcon(g, new RectangleF(x + T.Sf(70), cy - T.Sf(11), T.Sf(22), T.Sf(22)), d.Code, true);
                Say(g, Math.Round(d.Min) + "°", 13, "regular", soft, x + T.Sf(98), cy - T.Sf(8.5f), T.Sf(32), 2);
                Say(g, Math.Round(d.Max) + "°", 13, "semibold", ink, r.Right - T.Sf(32), cy - T.Sf(8.5f), T.Sf(32), 2);
                var bar = new RectangleF(x + T.Sf(142), cy - T.Sf(2.5f), r.Right - T.Sf(40) - x - T.Sf(142), T.Sf(5));
                Gfx.FillRound(g, Color.FromArgb(60, 0, 0, 0), bar, bar.Height / 2);
                float a = (float)((d.Min - lo) / Math.Max(1, hi - lo)), b = (float)((d.Max - lo) / Math.Max(1, hi - lo));
                var fill = new RectangleF(bar.X + bar.Width * a, bar.Y, Math.Max(bar.Height, bar.Width * (b - a)), bar.Height);
                using (var p = Gfx.Round(fill, fill.Height / 2)) using (var lg = new LinearGradientBrush(new PointF(bar.X - 1, 0), new PointF(bar.Right + 1, 0), Heat(Cfg.WeatherF ? (lo - 32) / 1.8 : lo), Heat(Cfg.WeatherF ? (hi - 32) / 1.8 : hi))) g.FillPath(lg, p);
            }
        }
        static Color Heat(double c) { return c < 0 ? Color.FromArgb(255, 110, 200, 255) : c < 10 ? Color.FromArgb(255, 100, 214, 230) : c < 16 ? Color.FromArgb(255, 122, 220, 160) : c < 22 ? Color.FromArgb(255, 212, 220, 90) : c < 28 ? Color.FromArgb(255, 255, 190, 60) : Color.FromArgb(255, 255, 112, 60); }
    }

    internal partial class CountdownWidget
    {
        protected override void PaintMacBack(Graphics g, GraphicsPath path, RectangleF pr)
        {
            if (!CardLook) { base.PaintMacBack(g, path, pr); return; }
            MacCard.Fill(g, path, pr, Color.FromArgb(255, 255, 122, 74), Color.FromArgb(255, 236, 52, 104));
        }
        void PaintCard(Graphics g)
        {
            Rectangle r = Inner; Color ink = Color.White, soft = Color.FromArgb(215, 255, 255, 255); DateTime target;
            if (!TryTarget(out target) || string.IsNullOrEmpty(Cfg.CountdownTitle))
            {
                WRender.Glyph(g, "calendar", new RectangleF(r.X, r.Y, T.Sf(24), T.Sf(24)), ink);
                Wrap(g, Lang.L("Double-click to count down to a birthday, a trip or the holidays"), 14, "semibold", ink, new RectangleF(r.X, r.Y + T.Sf(36), r.Width, r.Height - T.Sf(36))); return;
            }
            int days = (int)(target.Date - App.Now.Date).TotalDays;
            Say(g, Cfg.CountdownTitle, 15, "semibold", ink, r.X, r.Y, r.Width * 0.66f, 0);
            Say(g, target.ToString("d MMM", CultureInfo.CurrentCulture), 13, "regular", soft, r.X, r.Y + T.Sf(1), r.Width, 2);
            float y = r.Bottom - T.Sf(62);
            if (days == 0) { Say(g, Lang.L("Today"), 46, "bold", ink, r.X - T.Sf(1), y, r.Width, 0); return; }
            float w = Say(g, Math.Abs(days).ToString(CultureInfo.InvariantCulture), 56, "bold", ink, r.X - T.Sf(2), y - T.Sf(4), r.Width, 0);
            Say(g, Lang.L(days > 0 ? days == 1 ? "day" : "days" : "days ago"), 17, "semibold", soft, r.X + w + T.Sf(7), y + T.Sf(30), r.Width - w, 0);
        }
    }

    internal partial class QuoteWidget
    {
        void PaintCard(Graphics g)
        {
            Rectangle r = Inner; var q = Current; Color c = SysC("purple");
            using (var b = new SolidBrush(c)) for (int i = 0; i < 2; i++)
            {
                float x = r.X + i * T.Sf(12), d = T.Sf(9.5f); g.FillEllipse(b, x, r.Y + T.Sf(8), d, d);
                using (var pen = new Pen(c, T.Sf(3)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, x + T.Sf(1.5f), r.Y + T.Sf(3), T.Sf(12), T.Sf(18), 180, 62);
            }
            Wrap(g, q[0], 16.5f, "semibold", T.Text, new RectangleF(r.X, r.Y + T.Sf(29), r.Width, r.Height - T.Sf(29) - T.Sf(20)));
            Say(g, q[1], 12.5f, "regular", T.SubText, r.X, r.Bottom - T.Sf(15), r.Width, 0);
        }
    }

    internal partial class TodoWidget
    {
        void Header(Graphics g, Rectangle r, int left)
        {
            Badge(g, "list", r.X, r.Y - T.Sf(2), T.Sf(26), SysC("blue"));
            Say(g, Lang.L("To-do"), 15, "semibold", SysC("blue"), r.X + T.Sf(34), r.Y + T.Sf(1), r.Width, 0);
            Say(g, left.ToString(CultureInfo.InvariantCulture), 24, "bold", T.Text, r.X, r.Y - T.Sf(5), r.Width, 2);
        }
    }

    internal partial class PhotoWidget
    {
        void PaintEmpty(Graphics g)
        {
            Rectangle r = Inner; float d = T.Sf(46), cx = r.X + r.Width / 2f, y = r.Y + r.Height / 2f - T.Sf(46);
            Badge(g, "photo", cx - d / 2, y, d, SysC("purple"));
            Say(g, Lang.L("Photos"), 15, "semibold", T.Text, r.X, y + d + T.Sf(10), r.Width, 1);
            Say(g, Lang.L("Double-click to choose a folder of photos"), 12, "regular", T.SubText, r.X, y + d + T.Sf(30), r.Width, 1);
        }
    }

    internal partial class GitHubWidget
    {
        void PaintCard(Graphics g)
        {
            Rectangle r = Inner; Color green = SysC("green");
            Badge(g, "branch", r.X, r.Y - T.Sf(2), T.Sf(26), T.Dark ? Color.FromArgb(255, 88, 88, 94) : Color.FromArgb(255, 44, 44, 48));
            Say(g, "GitHub", 15, "semibold", T.Text, r.X + T.Sf(34), r.Y + T.Sf(1), r.Width, 0);
            if (st == null || status.Length > 0) { Wrap(g, status.Length > 0 ? status : busy ? Lang.L("Loading…") : "Double-click to add your GitHub username", 13, "regular", T.SubText, new RectangleF(r.X, r.Y + T.Sf(38), r.Width, T.Sf(60))); if (st == null || status.Length > 0) return; }
            Say(g, "@" + st.Login, 12, "regular", T.SubText, r.X + r.Width * 0.4f, r.Y + T.Sf(3), r.Width * 0.6f, 2);
            string[] v = { K(st.Stars), K(st.Followers), K(st.Repos) }, n = { "Stars", "Followers", "Repos" }; float cw = r.Width / 3f, y = r.Y + T.Sf(40);
            for (int i = 0; i < 3; i++) { Say(g, v[i], 25, "bold", T.Text, r.X + i * cw, y, cw, 0); Say(g, Lang.L(n[i]), 11.5f, "regular", T.SubText, r.X + i * cw, y + T.Sf(31), cw, 0); }
            int max = 1, total = 0; foreach (int d in st.Days) { max = Math.Max(max, d); total += d; }
            float by = y + T.Sf(82), bh = r.Bottom - T.Sf(18) - by, gap = T.Sf(5), bw = (r.Width - gap * 13) / 14f;
            for (int i = 0; i < 14; i++)
            {
                float h = Math.Max(bw, bh * st.Days[i] / max);
                Gfx.FillRound(g, st.Days[i] == 0 ? T.Track : Color.FromArgb(120 + 135 * st.Days[i] / max, green), new RectangleF(r.X + i * (bw + gap), by + bh - h, bw, h), bw / 2.6f);
            }
            Say(g, Lang.L("Last 14 days"), 11, "regular", T.SubText, r.X, r.Bottom - T.Sf(12), r.Width, 0); Say(g, total.ToString(CultureInfo.InvariantCulture), 11, "semibold", green, r.X, r.Bottom - T.Sf(12), r.Width, 2);
        }
    }

    internal partial class NetworkWidget
    {
        void PaintCard(Graphics g)
        {
            Rectangle r = Inner; float gap = T.Sf(20), w = (r.Width - gap) / 2f;
            Half(g, "down", Lang.L("Download"), Down, histDown, new RectangleF(r.X, r.Y, w, r.Height), SysC("blue"));
            Half(g, "up", Lang.L("Upload"), Up, histUp, new RectangleF(r.X + w + gap, r.Y, w, r.Height), SysC("green"));
        }
        void Half(Graphics g, string icon, string label, double v, float[] h, RectangleF b, Color c)
        {
            Badge(g, icon, b.X, b.Y - T.Sf(2), T.Sf(22), c);
            Say(g, label, 12.5f, "semibold", c, b.X + T.Sf(29), b.Y + T.Sf(1), b.Width - T.Sf(29), 0);
            string s = Speed(v); int sp = s.IndexOf(' ');
            float w = Say(g, s.Substring(0, sp), 30, "bold", T.Text, b.X - T.Sf(1), b.Y + T.Sf(27), b.Width, 0);
            Say(g, s.Substring(sp + 1), 13, "semibold", T.SubText, b.X + w + T.Sf(4), b.Y + T.Sf(45), b.Width - w, 0);
            Curve(g, new RectangleF(b.X, b.Y + T.Sf(76), b.Width, b.Bottom - b.Y - T.Sf(76)), h, c);
        }
    }

    internal partial class FocusWidget
    {
        void PaintCard(Graphics g)
        {
            Rectangle r = Inner; Color c = onBreak ? SysC("green") : SysC("orange"); float d = r.Height - T.Sf(4);
            var ring = new RectangleF(r.Right - d, r.Y + T.Sf(2), d, d); Arc(g, ring, T.Sf(8), 1f - (float)left / Total, c, Faint(c));
            WRender.Glyph(g, running ? "pause" : "play", new RectangleF(ring.X + d * 0.35f + (running ? 0 : T.Sf(2)), ring.Y + d * 0.35f, d * 0.3f, d * 0.3f), c);
            float w = ring.X - r.X - T.Sf(12);
            Say(g, Lang.L(onBreak ? "Break" : "Focus"), 15, "semibold", c, r.X, r.Y, w, 0);
            Say(g, (left / 60).ToString("0") + ":" + (left % 60).ToString("00"), 50, "light", T.Text, r.X - T.Sf(2), r.Y + (r.Height - T.Sf(62)) / 2, w + T.Sf(10), 0);
            Say(g, running || sessions > 0 ? string.Format(Lang.L(sessions == 1 ? "{0} session today" : "{0} sessions today"), sessions) : Lang.L("Click to start"), 12.5f, "regular", T.SubText, r.X, r.Bottom - T.Sf(15), w, 0);
        }
    }

    internal partial class DayWidget
    {
        void PaintCard(Graphics g, double[] v, string[] names)
        {
            Rectangle r = Inner; Color[] cs = { Color.FromArgb(255, 250, 17, 79), Color.FromArgb(255, 146, 232, 20), Color.FromArgb(255, 0, 214, 240), Color.FromArgb(255, 191, 90, 242) };
            if (!T.Dark) { cs[1] = Color.FromArgb(255, 96, 196, 0); cs[2] = Color.FromArgb(255, 0, 176, 208); }
            float d = r.Height + T.Sf(4), pw = d * 0.086f, gap = d * 0.012f; var o = new RectangleF(r.X - T.Sf(2), r.Y - T.Sf(2), d, d);
            for (int i = 0; i < 4; i++) Arc(g, RectangleF.Inflate(o, -i * (pw + gap), -i * (pw + gap)), pw, (float)v[i], cs[i], Faint(cs[i]));
            float x = o.Right + T.Sf(24), cw = (r.Right - x) / 2f, rh = r.Height / 2f;
            for (int i = 0; i < 4; i++)
            {
                float cx = x + (i % 2) * cw, cy = r.Y + (i / 2) * rh + (rh - T.Sf(43)) / 2;
                Say(g, Lang.L(names[i]), 12, "regular", T.Text, cx, cy, cw, 0); Say(g, (int)Math.Floor(v[i] * 100) + "%", 23, "bold", cs[i], cx, cy + T.Sf(14), cw, 0);
            }
        }
    }

    internal partial class MusicWidget
    {
        protected override void PaintMacBack(Graphics g, GraphicsPath path, RectangleF pr)
        {
            if (!CardLook) { base.PaintMacBack(g, path, pr); return; }
            Color t = cover != null ? Tone(cover) : Color.FromArgb(255, 190, 40, 70); float h = t.GetHue(), s = Math.Min(0.62f, t.GetSaturation()), l = t.GetBrightness();
            MacCard.Fill(g, path, pr, Hsl(h, s, Math.Max(0.3f, Math.Min(0.42f, l))), Hsl(h, s, Math.Max(0.16f, Math.Min(0.26f, l * 0.6f))));
        }
        static Color Hsl(float h, float s, float l)
        {
            float c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2, r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; } else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromArgb(255, (int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
        }
        void PaintCard(Graphics g)
        {
            Rectangle r = Inner; bool live = status != "" && title.Length > 0; string song = live ? title : Cfg.LastSong, by = live ? artist : Cfg.LastArtist; bool any = !string.IsNullOrEmpty(song);
            Color ink = Color.White, soft = Color.FromArgb(180, 255, 255, 255); float d = r.Height; var art = new RectangleF(r.X, r.Y, d, d);
            for (int i = 5; i >= 1; i--) Gfx.FillRound(g, Color.FromArgb(12, 0, 0, 0), new RectangleF(art.X - i, art.Y - i + T.Sf(3), d + 2 * i, d + 2 * i), T.Sf(12) + i);
            using (var p = MacCard.Smooth(art, T.Sf(12)))
            {
                var bmp = any ? cover : null;
                if (bmp != null) { float s = Math.Min(bmp.Width, bmp.Height); var st = g.Save(); g.SetClip(p, CombineMode.Intersect); g.DrawImage(bmp, art, new RectangleF((bmp.Width - s) / 2, (bmp.Height - s) / 2, s, s), GraphicsUnit.Pixel); g.Restore(st); }
                else { MacCard.Fill(g, p, art, Color.FromArgb(255, 252, 92, 116), Color.FromArgb(255, 250, 35, 59)); WRender.Glyph(g, "music", RectangleF.Inflate(art, -d * 0.3f, -d * 0.3f), ink); }
            }
            float x = art.Right + T.Sf(18), w = r.Right - x;
            Say(g, any ? song : Lang.L("Nothing played yet"), 16, "semibold", ink, x, r.Y + T.Sf(1), w, 0);
            Say(g, any ? string.IsNullOrEmpty(by) ? Lang.L("Unknown artist") : by : Lang.L("Play a song in Spotify, YouTube or any player"), 13.5f, "regular", soft, x, r.Y + T.Sf(22), w, 0);
            int now = pos + (Playing ? (int)(DateTime.Now - posAt).TotalSeconds : 0); float py = r.Y + T.Sf(53);
            var bar = new RectangleF(x, py, w, T.Sf(5)); Gfx.FillRound(g, Color.FromArgb(60, 255, 255, 255), bar, bar.Height / 2);
            if (live && dur > 0)
            {
                now = Math.Max(0, Math.Min(now, dur)); Gfx.FillRound(g, Color.FromArgb(235, 255, 255, 255), new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * now / dur), bar.Height), bar.Height / 2);
                Say(g, now / 60 + ":" + (now % 60).ToString("00"), 10.5f, "semibold", soft, x, py + T.Sf(9), w, 0); Say(g, "-" + (dur - now) / 60 + ":" + ((dur - now) % 60).ToString("00"), 10.5f, "semibold", soft, x, py + T.Sf(9), w, 2);
            }
            float cy = r.Bottom - T.Sf(12), mid = x + w / 2, s2 = T.Sf(26), off = T.Sf(48);
            rPlay = new RectangleF(mid - s2 / 2, cy - s2 / 2, s2, s2); rPrev = new RectangleF(mid - off - s2 / 2, cy - s2 / 2, s2, s2); rNext = new RectangleF(mid + off - s2 / 2, cy - s2 / 2, s2, s2); rVol = new RectangleF(r.Right - s2, cy - s2 / 2, s2, s2);
            WRender.Glyph(g, Playing ? "pause" : "play", RectangleF.Inflate(rPlay, -T.Sf(2), -T.Sf(2)), ink); Skip(g, rPrev, -1); Skip(g, rNext, 1);
            WRender.Glyph(g, "speaker", RectangleF.Inflate(rVol, -T.Sf(5), -T.Sf(5)), soft);
        }
        void Skip(Graphics g, RectangleF r, int dir)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, h = T.Sf(7), w = T.Sf(11);
            using (var b = new SolidBrush(Color.White)) for (int i = 0; i < 2; i++) { float x0 = cx + dir * (i * w - w); g.FillPolygon(b, new[] { new PointF(x0, cy - h), new PointF(x0 + dir * w, cy), new PointF(x0, cy + h) }); }
        }
    }

    internal partial class GameWidget
    {
        void PaintCard(Graphics g)
        {
            Rectangle r = Inner; float cpu = App.Stats != null ? App.Stats.Cpu : 0; var items = new List<RingItem>();
            Say(g, Lang.L("Game stats"), 15, "semibold", T.Text, r.X, r.Y, r.Width * 0.5f, 0); Say(g, sName.Length > 0 ? sName : Lang.L("Graphics card"), 11.5f, "regular", T.SubText, r.X + r.Width * 0.4f, r.Y + T.Sf(2), r.Width * 0.6f, 2);
            items.Add(new RingItem { Icon = "game", Label = Lang.L("GPU"), Value = sLoad < 0 ? "—" : sLoad.ToString("0") + "%", V = Math.Max(0, sLoad) / 100f, C = SysC("green") });
            items.Add(new RingItem { Icon = "memory", Label = Lang.L("GPU memory"), Value = sUsed < 0 ? "—" : Gb(sUsed) + " GB", V = sTotal > 0 && sUsed > 0 ? (float)sUsed / sTotal : 0, C = SysC("blue") });
            items.Add(new RingItem { Icon = "heat", Label = Lang.L("GPU temp"), Value = sTemp < 0 ? "—" : sTemp.ToString("0") + "°", V = sTemp < 0 ? 0 : sTemp / 100f, C = sTemp > 82 ? SysC("red") : sTemp > 70 ? SysC("orange") : SysC("cyan") });
            items.Add(new RingItem { Icon = "chip", Label = Lang.L("CPU"), Value = (cpu * 100).ToString("0") + "%", V = cpu, C = SysC("orange") });
            Rings(g, new RectangleF(r.X - T.Sf(4), r.Y + T.Sf(36), r.Width + T.Sf(8), T.Sf(100)), items);
            float y = r.Bottom - T.Sf(27); Curve(g, new RectangleF(r.X, y, r.Width * 0.52f, T.Sf(27)), hist, SysC("green"));
            Say(g, Lang.L("Fan") + "  " + (sFan < 0 ? "—" : sFan.ToString("0") + "%"), 11.5f, "regular", T.SubText, r.X, y - T.Sf(3), r.Width, 2); Say(g, Lang.L("PC temp") + "  " + (sPc < 0 ? "—" : sPc.ToString("0") + "°"), 11.5f, "regular", T.SubText, r.X, y + T.Sf(14), r.Width, 2);
        }
    }
}
