// GlassDesk 3.4 - your own widgets, made in Widget Studio.
//
// A widget is a list of blocks (text, the time, a ring, a picture, a button...) on a glass panel. It is saved as a
// small text file, %AppData%\GlassDesk\widgets\<id>.glasswidget, with its pictures inside, so it can be shared.
// A widget made of blocks has no code: it can only show things and, with a button, open an app, a file, a folder or a
// web page. Buttons in a widget you imported ask you once before they open anything.
// (3.5) A widget can also be written in code: then Code holds its script, which runs in our own sandbox (Script.cs, WidgetCode.cs).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace GlassDesk
{
    /// <summary>One thing on a widget.</summary>
    internal class WBlock
    {
        public string Kind = "text";
        public float X, Y, W = 160, H = 30;
        public string Text = "";
        public string Color = "auto";       // auto, sub, accent, white, or #RRGGBB
        public float Size = 16;              // font size in px at 100%
        public bool Bold;
        public string Align = "left";        // left, center, right
        public string Source = "cpu";        // cpu, memory, battery, disk, day, week, month, year
        public string Format = "";
        public string Shape = "round";       // round, circle, line
        public float Radius = 14;
        public int Opacity = 100;            // 0..100
        public string Icon = "";
        public string Target = "";           // a button opens this: an app, a file, a folder or a web address
        public DateTime When = DateTime.Today.AddDays(30);
        public float Thick = 10;
        public bool Seconds = true;
        public string Image = "";            // a PNG or JPEG, as base64, so the widget carries its own pictures
        Bitmap bmp; string bmpOf;

        public RectangleF Rect { get { return new RectangleF(X, Y, W, H); } }

        public Bitmap Picture
        {
            get
            {
                if (string.IsNullOrEmpty(Image)) return null;
                if (bmp != null && ReferenceEquals(bmpOf, Image)) return bmp;
                if (bmp != null) bmp.Dispose();
                bmp = null; bmpOf = Image;
                try { using (var ms = new MemoryStream(Convert.FromBase64String(Image))) using (var b = new Bitmap(ms)) bmp = new Bitmap(b); }
                catch { bmp = null; }
                return bmp;
            }
        }

        public WBlock Clone()
        {
            var b = (WBlock)MemberwiseClone();
            b.bmp = null; b.bmpOf = null;
            return b;
        }

        public static readonly string[] Kinds = { "text", "time", "date", "analog", "value", "ring", "bar", "countdown", "weather", "music", "icon", "shape", "image", "button" };
        public static string KindName(string k)
        {
            switch (k)
            {
                case "text": return "Text"; case "time": return "Time"; case "date": return "Date"; case "analog": return "Clock face";
                case "value": return "Number"; case "ring": return "Ring"; case "bar": return "Bar"; case "countdown": return "Countdown";
                case "weather": return "Weather"; case "music": return "Music"; case "icon": return "Icon"; case "shape": return "Shape";
                case "image": return "Picture"; case "button": return "Button";
            }
            return k;
        }

        /// <summary>A new block of a kind, with sizes and settings that look right straight away.</summary>
        public static WBlock New(string kind)
        {
            var b = new WBlock { Kind = kind };
            switch (kind)
            {
                case "text": b.Text = Lang.L("Your text"); b.Size = 18; b.Bold = true; b.W = 170; b.H = 30; break;
                case "time": b.Format = "auto"; b.Size = 46; b.Bold = true; b.W = 200; b.H = 58; break;
                case "date": b.Format = "dddd, d MMMM"; b.Size = 15; b.Color = "sub"; b.W = 220; b.H = 24; break;
                case "analog": b.W = 120; b.H = 120; b.Seconds = true; break;
                case "value": b.Source = "cpu"; b.Text = "CPU"; b.Size = 18; b.Bold = true; b.W = 140; b.H = 30; break;
                case "ring": b.Source = "cpu"; b.Text = "CPU"; b.Color = "accent"; b.Thick = 10; b.W = 104; b.H = 104; break;
                case "bar": b.Source = "memory"; b.Text = Lang.L("Memory"); b.Color = "accent"; b.Thick = 8; b.W = 220; b.H = 36; break;
                case "countdown": b.Text = Lang.L("Holidays"); b.Size = 34; b.Bold = true; b.W = 150; b.H = 80; b.When = NextDate(12, 25); break;
                case "weather": b.Format = "icon"; b.Size = 26; b.W = 170; b.H = 56; break;
                case "music": b.Size = 14; b.W = 240; b.H = 44; break;
                case "icon": b.Icon = "heart"; b.Color = "accent"; b.W = 44; b.H = 44; break;
                case "shape": b.Shape = "round"; b.Color = "accent"; b.Opacity = 35; b.Radius = 16; b.W = 140; b.H = 80; break;
                case "image": b.Format = "cover"; b.Radius = 14; b.W = 120; b.H = 120; break;
                case "button": b.Text = Lang.L("Open"); b.Format = "glass"; b.Size = 14; b.Bold = true; b.W = 130; b.H = 38; break;
            }
            return b;
        }

        static DateTime NextDate(int month, int day)
        {
            var t = DateTime.Today;
            var d = new DateTime(t.Year, month, day);
            return d < t ? d.AddYears(1) : d;
        }
    }

    /// <summary>A whole widget: its name, its size and its blocks (first is at the back).</summary>
    internal class WDesign
    {
        public string Id = NewId();
        public string Name = "My widget";
        public int W = 320, H = 170;
        public bool Imported;
        public readonly HashSet<string> Allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // what you let an imported widget open
        public List<WBlock> Blocks = new List<WBlock>();
        // (3.5) widgets written in code, and widgets from the marketplace
        public string Code = "", Author = "", About = "", Category = "", StoreId = "", StoreHash = "";
        public int Refresh = 60;                                    // seconds between runs of draw()
        public List<string> Hosts = new List<string>();             // the only sites the script may read
        public List<string> Uses2 = new List<string>();             // music, weather: what else it may see
        public bool IsCode { get { return Code.Length > 0; } }

        public static string NewId() { return Guid.NewGuid().ToString("N").Substring(0, 10); }
        public static string Folder { get { return Path.Combine(Settings.Folder, "widgets"); } }
        public string FilePath { get { return Path.Combine(Folder, Id + ".glasswidget"); } }
        public string WidgetId { get { return "my." + Id; } }

        public WDesign Clone()
        {
            var d = (WDesign)MemberwiseClone();
            d.Blocks = new List<WBlock>();
            foreach (var b in Blocks) d.Blocks.Add(b.Clone());
            d.Hosts = new List<string>(Hosts); d.Uses2 = new List<string>(Uses2);
            return d;
        }

        public bool Uses(string kind) { if (Uses2.Contains(kind)) return true; foreach (var b in Blocks) if (b.Kind == kind) return true; return false; }
        public bool UsesStats { get { if (IsCode) return Market.Says(Code, "system"); foreach (var b in Blocks) if ((b.Kind == "value" || b.Kind == "ring" || b.Kind == "bar") && (b.Source == "cpu" || b.Source == "memory" || b.Source == "battery" || b.Source == "disk")) return true; return false; } }
        public bool UsesSeconds { get { foreach (var b in Blocks) if (b.Kind == "analog" && b.Seconds || b.Kind == "time" && b.Format.Contains("ss") || b.Kind == "music") return true; return false; } }

        // ---- the file ----
        static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n"); }
        static string Unesc(string s)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length) { i++; sb.Append(s[i] == 'n' ? '\n' : s[i]); }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }
        static string N(float v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

        public string Serialize()
        {
            var sb = new StringBuilder();
            Action<string, string> w = (k, v) => sb.Append(k).Append('=').Append(Esc(v)).Append("\r\n");
            w("GlassWidget", "1"); w("Id", Id); w("Name", Name); w("Size", W + "," + H);
            if (Imported) { w("Imported", "1"); w("Allowed", string.Join("|", new List<string>(Allowed).ToArray())); }
            if (Author != "") w("Author", Author); if (About != "") w("About", About); if (Category != "") w("Category", Category);
            if (StoreId != "") { w("Store", StoreId); w("StoreHash", StoreHash); }
            if (IsCode)
            {
                w("Refresh", Refresh.ToString(CultureInfo.InvariantCulture));
                if (Hosts.Count > 0) w("Sites", string.Join("|", Hosts.ToArray())); if (Uses2.Count > 0) w("Uses", string.Join("|", Uses2.ToArray()));
                w("Code", Code); return sb.ToString();
            }
            foreach (var b in Blocks)
            {
                sb.Append("[block]\r\n");
                w("Kind", b.Kind); w("Rect", N(b.X) + "," + N(b.Y) + "," + N(b.W) + "," + N(b.H));
                if (b.Text != "") w("Text", b.Text);
                w("Color", b.Color); w("FontSize", N(b.Size)); if (b.Bold) w("Bold", "1"); if (b.Align != "left") w("Align", b.Align);
                if (b.Kind == "value" || b.Kind == "ring" || b.Kind == "bar") w("Source", b.Source);
                if (b.Format != "") w("Format", b.Format);
                if (b.Kind == "shape") w("Shape", b.Shape);
                if (b.Kind == "shape" || b.Kind == "image") w("Radius", N(b.Radius));
                if (b.Opacity != 100) w("Opacity", b.Opacity.ToString(CultureInfo.InvariantCulture));
                if (b.Icon != "") w("Icon", b.Icon);
                if (b.Target != "") w("Target", b.Target);
                if (b.Kind == "countdown") w("When", b.When.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                if (b.Kind == "ring" || b.Kind == "bar" || b.Kind == "shape") w("Thick", N(b.Thick));
                if (b.Kind == "analog") w("Seconds", b.Seconds ? "1" : "0");
                if (b.Image != "") w("Image", b.Image);
            }
            return sb.ToString();
        }

        /// <summary>Reads a widget file. Anything odd in it is ignored or kept within limits, never trusted.</summary>
        public static WDesign Parse(string text)
        {
            var d = new WDesign();
            d.Blocks.Clear();
            WBlock b = null;
            bool ok = false;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line == "[block]")
                {
                    if (d.Blocks.Count >= 200) break;
                    b = new WBlock(); d.Blocks.Add(b); continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq), v = Unesc(line.Substring(eq + 1));
                try
                {
                    if (b == null)
                    {
                        if (k == "GlassWidget") ok = true;
                        else if (k == "Id" && IsId(v)) d.Id = v;
                        else if (k == "Name") d.Name = Clip(v, 60);
                        else if (k == "Size") { var p = v.Split(','); d.W = Clamp(int.Parse(p[0], CultureInfo.InvariantCulture), 80, 1200); d.H = Clamp(int.Parse(p[1], CultureInfo.InvariantCulture), 50, 1200); }
                        else if (k == "Author") d.Author = Clip(v, 40); else if (k == "About") d.About = Clip(v, 300); else if (k == "Category") d.Category = Clip(v, 20);
                        else if (k == "Store") d.StoreId = Clip(v, 60); else if (k == "StoreHash") d.StoreHash = Clip(v, 64);
                        else if (k == "Refresh") d.Refresh = Clamp(int.Parse(v, CultureInfo.InvariantCulture), 1, 86400);
                        else if (k == "Sites") { foreach (var a in v.Split('|')) if (WidgetNet.IsHost(a) && d.Hosts.Count < 5 && !d.Hosts.Contains(a)) d.Hosts.Add(a); }
                        else if (k == "Uses") { foreach (var a in v.Split('|')) if ((a == "music" || a == "weather") && !d.Uses2.Contains(a)) d.Uses2.Add(a); }
                        else if (k == "Code") { if (v.Length <= 200000) d.Code = v; }
                        else if (k == "Imported") d.Imported = v == "1";
                        else if (k == "Allowed") foreach (var a in v.Split('|')) if (a.Length > 0) d.Allowed.Add(a);
                        continue;
                    }
                    switch (k)
                    {
                        case "Kind": b.Kind = Array.IndexOf(WBlock.Kinds, v) >= 0 ? v : "text"; break;
                        case "Rect":
                            var p = v.Split(',');
                            b.X = F(p[0], -2000, 2000); b.Y = F(p[1], -2000, 2000); b.W = F(p[2], 4, 2400); b.H = F(p[3], 4, 2400); break;
                        case "Text": b.Text = Clip(v, 2000); break;
                        case "Color": b.Color = Clip(v, 12); break;
                        case "FontSize": b.Size = F(v, 4, 400); break;
                        case "Bold": b.Bold = v == "1"; break;
                        case "Align": b.Align = v == "center" || v == "right" ? v : "left"; break;
                        case "Source": b.Source = Clip(v, 16); break;
                        case "Format": b.Format = Clip(v, 40); break;
                        case "Shape": b.Shape = Clip(v, 16); break;
                        case "Radius": b.Radius = F(v, 0, 600); break;
                        case "Opacity": b.Opacity = Clamp(int.Parse(v, CultureInfo.InvariantCulture), 0, 100); break;
                        case "Icon": b.Icon = Clip(v, 20); break;
                        case "Target": b.Target = Clip(v, 1000); break;
                        case "When": b.When = DateTime.ParseExact(v, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); break;
                        case "Thick": b.Thick = F(v, 1, 200); break;
                        case "Seconds": b.Seconds = v == "1"; break;
                        case "Image": if (v.Length < 12 * 1024 * 1024) b.Image = v; break;
                    }
                }
                catch { }
            }
            if (!ok) throw new InvalidDataException("This isn't a GlassDesk widget file.");
            return d;
        }

        static bool IsId(string v) { if (v.Length < 4 || v.Length > 32) return false; foreach (char c in v) if (!char.IsLetterOrDigit(c)) return false; return true; }
        static string Clip(string s, int n) { return s.Length > n ? s.Substring(0, n) : s; }
        static int Clamp(int v, int a, int b) { return Math.Max(a, Math.Min(b, v)); }
        static float F(string s, float a, float b) { float v = float.Parse(s.Trim(), CultureInfo.InvariantCulture); if (float.IsNaN(v)) v = a; return Math.Max(a, Math.Min(b, v)); }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, Serialize(), new UTF8Encoding(false));
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);
        }

        public static WDesign Load(string path)
        {
            var fi = new FileInfo(path);
            if (fi.Length > 16 * 1024 * 1024) throw new InvalidDataException("This widget file is too big.");
            return Parse(File.ReadAllText(path, Encoding.UTF8));
        }

        public static List<WDesign> All()
        {
            var list = new List<WDesign>();
            try
            {
                if (!Directory.Exists(Folder)) return list;
                foreach (var f in Directory.GetFiles(Folder, "*.glasswidget"))
                    try
                    {
                        var d = Load(f);
                        d.Id = Path.GetFileNameWithoutExtension(f);   // the file name wins, so two files never share an id
                        list.Add(d);
                    }
                    catch (Exception ex) { Program.Log(new Exception("Widget file " + f, ex)); }
            }
            catch (Exception ex) { Program.Log(ex); }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }
    }

    /// <summary>Draws a widget's blocks: the same drawing on the desktop and in Widget Studio.</summary>
    internal static class WRender
    {
        public static Color ColorOf(string c, Theme T)
        {
            switch (c)
            {
                case "auto": case "": case null: return T.Text;
                case "sub": return T.SubText;
                case "accent": return Color.FromArgb(255, T.Accent);
                case "white": return Color.White;
                case "black": return Color.FromArgb(20, 22, 30);
            }
            try
            {
                string h = c.TrimStart('#');
                int v = int.Parse(h, NumberStyles.HexNumber);
                return h.Length == 8 ? Color.FromArgb(v) : Color.FromArgb(255, Color.FromArgb(v));
            }
            catch { return T.Text; }
        }

        public static float ValueOf(string source, App app, DateTime now)
        {
            var s = app.Stats;
            switch (source)
            {
                case "cpu": return s.Cpu;
                case "memory": return s.RamTotal > 0 ? (float)((double)s.RamUsed / s.RamTotal) : 0;
                case "battery": return s.Battery < 0 ? -1 : s.Battery / 100f;
                case "disk": return s.DiskTotal > 0 ? (float)((double)(s.DiskTotal - s.DiskFree) / s.DiskTotal) : 0;
                case "day": return (float)(now.TimeOfDay.TotalSeconds / 86400.0);
                case "week": { int dow = ((int)now.DayOfWeek + 6) % 7; return (float)((dow * 86400.0 + now.TimeOfDay.TotalSeconds) / (7 * 86400.0)); }
                case "month": { int dim = DateTime.DaysInMonth(now.Year, now.Month); return (float)(((now.Day - 1) * 86400.0 + now.TimeOfDay.TotalSeconds) / (dim * 86400.0)); }
                case "year": { var y0 = new DateTime(now.Year, 1, 1); return (float)((now - y0).TotalSeconds / (y0.AddYears(1) - y0).TotalSeconds); }
            }
            return 0;
        }

        public static readonly string[][] Sources =
        {
            new[] { "cpu", "CPU" }, new[] { "memory", "Memory" }, new[] { "battery", "Battery" }, new[] { "disk", "Disk" },
            new[] { "day", "Today" }, new[] { "week", "This week" }, new[] { "month", "This month" }, new[] { "year", "This year" },
        };

        /// <summary>Draws every block. area: where the widget's 0,0 .. W,H go; s: how many pixels one design unit is.</summary>
        public static void Draw(Graphics g, WDesign d, RectangleF area, float s, Theme T, App app, bool shadowText)
        {
            DateTime now = app.Now;
            var st = g.Save();
            g.SetClip(area, CombineMode.Intersect);
            foreach (var b in d.Blocks)
            {
                var r = new RectangleF(area.X + b.X * s, area.Y + b.Y * s, b.W * s, b.H * s);
                try { DrawBlock(g, b, r, s, T, app, now, shadowText); }
                catch (Exception ex) { Program.Log(ex); }
            }
            g.Restore(st);
        }

        static Font Fnt(Theme T, float px, bool bold) { if (MacType.Is(T.FontName)) return MacType.Pick(T, Math.Max(4f, px), bold ? "bold" : "regular", px); return Gfx.F(T.FontName, Math.Max(4f, px), bold ? FontStyle.Bold : FontStyle.Regular); }
        static StringFormat Fmt(string align, bool wrap)
        {
            var f = new StringFormat
            {
                Alignment = align == "center" ? StringAlignment.Center : align == "right" ? StringAlignment.Far : StringAlignment.Near,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter
            };
            if (!wrap) f.FormatFlags = StringFormatFlags.NoWrap;
            return f;
        }

        static void Txt(Graphics g, string text, Font f, Color c, RectangleF r, StringFormat sf, bool shadow, Theme T)
        {
            f = MacType.For(text, f);
            if (shadow)
                using (var sh = new SolidBrush(Color.FromArgb(T.Dark ? 140 : 90, 0, 0, 0)))
                    g.DrawString(text, f, sh, new RectangleF(r.X, r.Y + Math.Max(1f, f.Size * 0.05f), r.Width, r.Height), sf);
            using (var b = new SolidBrush(c)) g.DrawString(text, f, b, r, sf);
        }

        static int A(WBlock b) { return (int)Math.Round(255 * Math.Max(0, Math.Min(100, b.Opacity)) / 100.0); }

        public static string TimeText(WBlock b, App app, DateTime now)
        {
            string f = b.Format;
            if (string.IsNullOrEmpty(f) || f == "auto") f = app.Settings.Clock24 ? "HH:mm" : "h:mm";
            try { return now.ToString(f, CultureInfo.CurrentCulture); } catch { return now.ToString("HH:mm"); }
        }

        static void DrawBlock(Graphics g, WBlock b, RectangleF r, float s, Theme T, App app, DateTime now, bool shadow)
        {
            Color c = ColorOf(b.Color, T);
            if (b.Opacity < 100 && b.Kind != "shape" && b.Kind != "image") c = Color.FromArgb(A(b) * c.A / 255, c);
            switch (b.Kind)
            {
                case "text":
                    using (var sf = Fmt(b.Align, true)) Txt(g, b.Text, Fnt(T, b.Size * s, b.Bold), c, r, sf, shadow, T);
                    break;
                case "time":
                    using (var sf = Fmt(b.Align, false)) Txt(g, TimeText(b, app, now), Fnt(T, b.Size * s, b.Bold), c, r, sf, shadow, T);
                    break;
                case "date":
                {
                    string f = string.IsNullOrEmpty(b.Format) ? "dddd, d MMMM" : b.Format, t;
                    try { t = now.ToString(f, CultureInfo.CurrentCulture); } catch { t = now.ToLongDateString(); }
                    using (var sf = Fmt(b.Align, false)) Txt(g, t, Fnt(T, b.Size * s, b.Bold), c, r, sf, shadow, T);
                    break;
                }
                case "analog": Analog(g, b, r, c, T, now); break;
                case "value":
                {
                    float v = ValueOf(b.Source, app, now);
                    string num = v < 0 ? "—" : Math.Round(v * 100) + "%";
                    string t = string.IsNullOrEmpty(b.Text) ? num : b.Text + "  " + num;
                    using (var sf = Fmt(b.Align, false)) Txt(g, t, Fnt(T, b.Size * s, b.Bold), c, r, sf, shadow, T);
                    break;
                }
                case "ring": Ring(g, b, r, s, c, T, app, now, shadow); break;
                case "bar": Bar(g, b, r, s, c, T, app, now, shadow); break;
                case "countdown": Countdown(g, b, r, s, c, T, now, shadow); break;
                case "weather": Weather(g, b, r, s, c, T, app, shadow); break;
                case "music": Music(g, b, r, s, c, T, app, shadow); break;
                case "icon": Glyph(g, b.Icon, r, c); break;
                case "shape": ShapeBlock(g, b, r, s, T); break;
                case "image": Picture(g, b, r, s); break;
                case "button": Button(g, b, r, s, c, T, shadow, false); break;
            }
        }

        static void Analog(Graphics g, WBlock b, RectangleF r, Color c, Theme T, DateTime now)
        {
            float d = Math.Min(r.Width, r.Height), cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, rad = d / 2;
            using (var br = new SolidBrush(Color.FromArgb(T.Dark ? 40 : 90, 255, 255, 255))) g.FillEllipse(br, cx - rad, cy - rad, d, d);
            using (var pen = new Pen(Color.FromArgb(T.Dark ? 70 : 60, T.Dark ? Color.White : Color.Black), Math.Max(1f, d * 0.012f))) g.DrawEllipse(pen, cx - rad, cy - rad, d, d);
            for (int i = 0; i < 12; i++)
            {
                double a = i * Math.PI / 6;
                float r1 = rad * (i % 3 == 0 ? 0.74f : 0.8f), r2 = rad * 0.88f;
                using (var pen = new Pen(Color.FromArgb(i % 3 == 0 ? 220 : 120, c), Math.Max(1f, d * (i % 3 == 0 ? 0.03f : 0.018f))) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(pen, cx + (float)Math.Sin(a) * r1, cy - (float)Math.Cos(a) * r1, cx + (float)Math.Sin(a) * r2, cy - (float)Math.Cos(a) * r2);
            }
            double sec = now.Second + now.Millisecond / 1000.0, min = now.Minute + sec / 60.0, hr = now.Hour % 12 + min / 60.0;
            Action<double, float, float, Color> hand = (ang, len, w, col) =>
            {
                using (var pen = new Pen(col, Math.Max(1f, w)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(pen, cx - (float)Math.Sin(ang) * rad * 0.12f, cy + (float)Math.Cos(ang) * rad * 0.12f, cx + (float)Math.Sin(ang) * len, cy - (float)Math.Cos(ang) * len);
            };
            hand(hr * Math.PI / 6, rad * 0.5f, d * 0.05f, c);
            hand(min * Math.PI / 30, rad * 0.72f, d * 0.035f, c);
            if (b.Seconds) hand(Math.Floor(sec) * Math.PI / 30, rad * 0.8f, d * 0.016f, Color.FromArgb(255, T.Accent));
            using (var br = new SolidBrush(b.Seconds ? Color.FromArgb(255, T.Accent) : c)) g.FillEllipse(br, cx - d * 0.035f, cy - d * 0.035f, d * 0.07f, d * 0.07f);
        }

        static void Ring(Graphics g, WBlock b, RectangleF r, float s, Color c, Theme T, App app, DateTime now, bool shadow)
        {
            float v = ValueOf(b.Source, app, now);
            float d = Math.Min(r.Width, r.Height), th = Math.Max(1f, Math.Min(b.Thick * s, d / 2.2f));
            var rr = new RectangleF(r.X + (r.Width - d) / 2 + th / 2, r.Y + (r.Height - d) / 2 + th / 2, d - th, d - th);
            using (var pen = new Pen(Color.FromArgb(T.Dark ? 46 : 40, T.Dark ? Color.White : Color.Black), th)) g.DrawEllipse(pen, rr);
            if (v > 0.001f)
                using (var pen = new Pen(c, th) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(pen, rr, -90, Math.Max(1f, 360f * Math.Min(1f, v)));
            string num = v < 0 ? "—" : Math.Round(v * 100) + "%";
            bool label = !string.IsNullOrEmpty(b.Text) && d > 60 * s;
            float big = d * (label ? 0.22f : 0.26f);
            var tr = new RectangleF(rr.X, rr.Y + (label ? -big * 0.28f : 0), rr.Width, rr.Height);
            Txt(g, num, Fnt(T, big, true), T.Text, tr, Gfx.Center, shadow, T);
            if (label) Txt(g, b.Text, Fnt(T, d * 0.11f, false), T.SubText, new RectangleF(rr.X, rr.Y + rr.Height / 2 + big * 0.2f, rr.Width, big * 0.9f), Gfx.Center, shadow, T);
        }

        static void Bar(Graphics g, WBlock b, RectangleF r, float s, Color c, Theme T, App app, DateTime now, bool shadow)
        {
            float v = ValueOf(b.Source, app, now);
            float th = Math.Max(2f, Math.Min(b.Thick * s, r.Height));
            bool label = !string.IsNullOrEmpty(b.Text) && r.Height >= th + 12 * s;
            var track = new RectangleF(r.X, r.Bottom - th, r.Width, th);
            if (label)
            {
                var lr = new RectangleF(r.X, r.Y, r.Width, r.Height - th - 3 * s);
                Font f = Fnt(T, Math.Min(14 * s, lr.Height * 0.85f), false);
                Txt(g, b.Text, f, T.Text, lr, Gfx.Left, shadow, T);
                Txt(g, v < 0 ? "—" : Math.Round(v * 100) + "%", f, T.SubText, lr, Gfx.Right, shadow, T);
            }
            else track = new RectangleF(r.X, r.Y + (r.Height - th) / 2, r.Width, th);
            Gfx.FillRound(g, Color.FromArgb(T.Dark ? 46 : 40, T.Dark ? Color.White : Color.Black), track, th / 2);
            if (v > 0.001f) Gfx.FillRound(g, c, new RectangleF(track.X, track.Y, Math.Max(th, track.Width * Math.Min(1f, v)), th), th / 2);
        }

        public static string CountdownText(DateTime when, DateTime now, out string unit)
        {
            var left = when - now;
            if (left.TotalSeconds <= 0) { unit = when.Date == now.Date ? "today" : "ago"; return when.Date == now.Date ? "Today" : Math.Max(1, (int)Math.Floor((now - when).TotalDays)).ToString(); }
            if (left.TotalDays >= 1) { int n = (int)Math.Ceiling((when.Date - now.Date).TotalDays); unit = n == 1 ? "day" : "days"; return n.ToString(); }
            if (left.TotalHours >= 1) { int n = (int)Math.Floor(left.TotalHours); unit = n == 1 ? "hour" : "hours"; return n.ToString(); }
            int m = Math.Max(1, (int)Math.Ceiling(left.TotalMinutes)); unit = m == 1 ? "minute" : "minutes"; return m.ToString();
        }

        static void Countdown(Graphics g, WBlock b, RectangleF r, float s, Color c, Theme T, DateTime now, bool shadow)
        {
            string unit;
            string n = CountdownText(b.When, now, out unit);
            if (unit == "ago") unit = "days ago";
            bool label = !string.IsNullOrEmpty(b.Text);
            float lh = label ? Math.Min(r.Height * 0.3f, 15 * s) : 0;
            var top = new RectangleF(r.X, r.Y, r.Width, r.Height - lh);
            Font big = Fnt(T, b.Size * s, b.Bold), small = Fnt(T, Math.Max(9 * s, b.Size * s * 0.38f), false);
            string u = unit == "today" ? "" : Lang.L(unit);
            SizeF ns = g.MeasureString(n, big), us = u == "" ? SizeF.Empty : g.MeasureString(u, small);
            float tw = ns.Width + us.Width, x = b.Align == "center" ? top.X + (top.Width - tw) / 2 : b.Align == "right" ? top.Right - tw : top.X;
            Txt(g, Lang.L(n), big, c, new RectangleF(x, top.Y, ns.Width + 2, top.Height), Gfx.Left, shadow, T);
            if (u != "") Txt(g, u, small, T.SubText, new RectangleF(x + ns.Width, top.Y + (ns.Height - us.Height) * 0.32f, us.Width + 4, top.Height), Gfx.Left, shadow, T);
            if (label) using (var sf = Fmt(b.Align, false)) Txt(g, b.Text, Fnt(T, lh * 0.82f, false), T.SubText, new RectangleF(r.X, r.Bottom - lh, r.Width, lh), sf, shadow, T);
        }

        static void Weather(Graphics g, WBlock b, RectangleF r, float s, Color c, Theme T, App app, bool shadow)
        {
            var w = app.WeatherW;
            bool have = w != null && !double.IsNaN(w.NowTemp);
            string temp = have ? Math.Round(w.NowTemp) + "°" : "--°";
            float x = r.X;
            if (b.Format != "place" && w != null)
            {
                float ic = Math.Min(r.Height, b.Size * s * 1.5f);
                if (have) w.DrawIcon(g, new RectangleF(x, r.Y + (r.Height - ic) / 2, ic, ic));
                x += ic + 6 * s;
            }
            string t = temp + (b.Format == "place" || b.Format == "both" ? "  " + (w != null ? w.Place : "") : "");
            Txt(g, t, Fnt(T, b.Size * s, b.Bold), c, new RectangleF(x, r.Y, r.Right - x, r.Height), Gfx.Left, shadow, T);
        }

        static void Music(Graphics g, WBlock b, RectangleF r, float s, Color c, Theme T, App app, bool shadow)
        {
            var m = app.MusicW;
            string title = m != null ? m.SongTitle : "", artist = m != null ? m.SongArtist : "";
            bool playing = m != null && m.SongPlaying;
            float bs = Math.Min(r.Height, 34 * s);
            var btn = new RectangleF(r.Right - bs, r.Y + (r.Height - bs) / 2, bs, bs);
            float tx = r.X;
            var cover = m != null ? m.SongCover : null;
            if (cover != null && r.Height >= 30 * s)
            {
                float cs = r.Height;
                using (var p = Gfx.Round(new RectangleF(r.X, r.Y, cs, cs), 6 * s))
                {
                    var st = g.Save(); g.SetClip(p, CombineMode.Intersect);
                    g.DrawImage(cover, new RectangleF(r.X, r.Y, cs, cs));
                    g.Restore(st);
                }
                tx += cs + 8 * s;
            }
            var tr = new RectangleF(tx, r.Y, btn.X - tx - 6 * s, r.Height);
            if (string.IsNullOrEmpty(title)) Txt(g, Lang.L("Nothing playing"), Fnt(T, b.Size * s, false), T.SubText, tr, Gfx.Left, shadow, T);
            else
            {
                Txt(g, title, Fnt(T, b.Size * s, true), c, new RectangleF(tr.X, tr.Y, tr.Width, tr.Height * 0.55f), Gfx.Left, shadow, T);
                Txt(g, artist, Fnt(T, b.Size * s * 0.85f, false), T.SubText, new RectangleF(tr.X, tr.Y + tr.Height * 0.5f, tr.Width, tr.Height * 0.5f), Gfx.Left, shadow, T);
            }
            using (var br = new SolidBrush(Color.FromArgb(T.Dark ? 40 : 70, 255, 255, 255))) g.FillEllipse(br, btn);
            Glyph(g, playing ? "pause" : "play", RectangleF.Inflate(btn, -bs * 0.28f, -bs * 0.28f), T.Text);
        }

        static void ShapeBlock(Graphics g, WBlock b, RectangleF r, float s, Theme T)
        {
            Color c = ColorOf(b.Color, T);
            c = Color.FromArgb(A(b) * c.A / 255, c);
            if (b.Shape == "circle") using (var br = new SolidBrush(c)) g.FillEllipse(br, r);
            else if (b.Shape == "line")
            {
                using (var pen = new Pen(c, Math.Max(1f, b.Thick * s * 0.3f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    if (r.Width >= r.Height) g.DrawLine(pen, r.X, r.Y + r.Height / 2, r.Right, r.Y + r.Height / 2);
                    else g.DrawLine(pen, r.X + r.Width / 2, r.Y, r.X + r.Width / 2, r.Bottom);
            }
            else Gfx.FillRound(g, c, r, Math.Min(b.Radius * s, Math.Min(r.Width, r.Height) / 2));
        }

        static void Picture(Graphics g, WBlock b, RectangleF r, float s)
        {
            var bmp = b.Picture;
            if (bmp == null)
            {
                using (var pen = new Pen(Color.FromArgb(120, 255, 255, 255), 1.5f) { DashStyle = DashStyle.Dash })
                using (var p = Gfx.Round(r, Math.Min(b.Radius * s, Math.Min(r.Width, r.Height) / 2))) g.DrawPath(pen, p);
                Glyph(g, "photo", RectangleF.Inflate(new RectangleF(r.X + r.Width / 2 - 14 * s, r.Y + r.Height / 2 - 14 * s, 28 * s, 28 * s), 0, 0), Color.FromArgb(160, 255, 255, 255));
                return;
            }
            RectangleF src;
            float ir = bmp.Width / (float)bmp.Height, rr = r.Width / Math.Max(1f, r.Height);
            RectangleF dst = r;
            if (b.Format == "contain")
            {
                src = new RectangleF(0, 0, bmp.Width, bmp.Height);
                if (ir > rr) { float h = r.Width / ir; dst = new RectangleF(r.X, r.Y + (r.Height - h) / 2, r.Width, h); }
                else { float w = r.Height * ir; dst = new RectangleF(r.X + (r.Width - w) / 2, r.Y, w, r.Height); }
            }
            else if (ir > rr) { float w = bmp.Height * rr; src = new RectangleF((bmp.Width - w) / 2, 0, w, bmp.Height); }
            else { float h = bmp.Width / rr; src = new RectangleF(0, (bmp.Height - h) / 2, bmp.Width, h); }
            using (var p = Gfx.Round(dst, Math.Min(b.Radius * s, Math.Min(dst.Width, dst.Height) / 2)))
            {
                var st = g.Save(); g.SetClip(p, CombineMode.Intersect);
                if (b.Opacity >= 100) g.DrawImage(bmp, dst, src, GraphicsUnit.Pixel);
                else
                    using (var ia = new ImageAttributes())
                    {
                        ia.SetColorMatrix(new ColorMatrix { Matrix33 = b.Opacity / 100f });
                        g.DrawImage(bmp, new[] { dst.Location, new PointF(dst.Right, dst.Y), new PointF(dst.X, dst.Bottom) }, src, GraphicsUnit.Pixel, ia);
                    }
                g.Restore(st);
            }
        }

        public static void Button(Graphics g, WBlock b, RectangleF r, float s, Color c, Theme T, bool shadow, bool hot)
        {
            float rad = Math.Min(r.Height / 2, 22 * s);
            bool accent = b.Format == "accent", link = b.Format == "text";
            if (accent)
            {
                Gfx.FillRound(g, Color.FromArgb(255, T.Accent), r, rad);
                if (hot) Gfx.FillRound(g, Color.FromArgb(40, 255, 255, 255), r, rad);
                c = Color.White;
            }
            else if (!link)
            {
                Gfx.FillRound(g, T.Dark ? Color.FromArgb(hot ? 60 : 38, 255, 255, 255) : Color.FromArgb(hot ? 170 : 120, 255, 255, 255), r, rad);
                using (var p = Gfx.Round(r, rad)) using (var pen = new Pen(T.Dark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(40, 0, 0, 0))) g.DrawPath(pen, p);
            }
            Font f = Fnt(T, b.Size * s, b.Bold);
            float ic = string.IsNullOrEmpty(b.Icon) ? 0 : Math.Min(r.Height * 0.5f, b.Size * s * 1.15f);
            SizeF ts = string.IsNullOrEmpty(b.Text) ? SizeF.Empty : g.MeasureString(b.Text, f);
            float gap = ic > 0 && ts.Width > 0 ? 6 * s : 0, tw = ic + gap + ts.Width;
            float x = r.X + (r.Width - tw) / 2;
            if (ic > 0) Glyph(g, b.Icon, new RectangleF(x, r.Y + (r.Height - ic) / 2, ic, ic), c);
            if (ts.Width > 0) Txt(g, b.Text, f, c, new RectangleF(x + ic + gap, r.Y, ts.Width + 4, r.Height), Gfx.Left, shadow && !accent, T);
            if (link && hot) using (var pen = new Pen(c, Math.Max(1f, s))) g.DrawLine(pen, x + ic + gap, r.Y + r.Height / 2 + ts.Height * 0.38f, x + tw, r.Y + r.Height / 2 + ts.Height * 0.38f);
        }

        // ---- a small set of icons, drawn (no icon fonts needed) ----
        public static readonly string[] Icons = { "heart", "star", "sun", "moon", "cloud", "bolt", "music", "home", "mail", "bell", "check", "play", "folder", "gear", "game", "coffee", "photo", "globe",
            "drop", "flame", "leaf", "clock", "calendar", "chart", "up", "down", "plus", "minus", "x", "refresh", "list", "note", "book", "person", "pin", "chip", "memory", "disk", "battery", "heat", "speaker", "next", "pause" };

        public static void Glyph(Graphics g, string name, RectangleF r, Color c)
        {
            float d = Math.Min(r.Width, r.Height), x = r.X + (r.Width - d) / 2, y = r.Y + (r.Height - d) / 2;
            Func<float, float, PointF> P = (u, v) => new PointF(x + u * d, y + v * d);
            using (var br = new SolidBrush(c))
            using (var pen = new Pen(c, Math.Max(1.2f, d * 0.085f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var p = new GraphicsPath())
            {
                switch (name)
                {
                    case "heart":
                        p.AddBezier(P(0.5f, 0.88f), P(0.1f, 0.6f), P(-0.05f, 0.3f), P(0.22f, 0.15f));
                        p.AddBezier(P(0.22f, 0.15f), P(0.38f, 0.06f), P(0.5f, 0.2f), P(0.5f, 0.28f));
                        p.AddBezier(P(0.5f, 0.28f), P(0.5f, 0.2f), P(0.62f, 0.06f), P(0.78f, 0.15f));
                        p.AddBezier(P(0.78f, 0.15f), P(1.05f, 0.3f), P(0.9f, 0.6f), P(0.5f, 0.88f));
                        g.FillPath(br, p); break;
                    case "star":
                    {
                        var pts = new PointF[10];
                        for (int i = 0; i < 10; i++) { double a = -Math.PI / 2 + i * Math.PI / 5; float rr = i % 2 == 0 ? 0.48f : 0.2f; pts[i] = P(0.5f + (float)Math.Cos(a) * rr, 0.54f + (float)Math.Sin(a) * rr); }
                        p.AddPolygon(pts); g.FillPath(br, p); break;
                    }
                    case "sun":
                        g.FillEllipse(br, x + d * 0.3f, y + d * 0.3f, d * 0.4f, d * 0.4f);
                        for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; g.DrawLine(pen, P(0.5f + (float)Math.Cos(a) * 0.3f, 0.5f + (float)Math.Sin(a) * 0.3f), P(0.5f + (float)Math.Cos(a) * 0.44f, 0.5f + (float)Math.Sin(a) * 0.44f)); }
                        break;
                    case "moon":
                        p.AddEllipse(x + d * 0.12f, y + d * 0.12f, d * 0.76f, d * 0.76f);
                        using (var cut = new GraphicsPath()) { cut.AddEllipse(x + d * 0.38f, y + d * 0.02f, d * 0.6f, d * 0.6f); using (var reg = new Region(p)) { reg.Exclude(cut); g.FillRegion(br, reg); } }
                        break;
                    case "cloud":
                        g.FillEllipse(br, x + d * 0.08f, y + d * 0.42f, d * 0.36f, d * 0.36f);
                        g.FillEllipse(br, x + d * 0.24f, y + d * 0.2f, d * 0.46f, d * 0.46f);
                        g.FillEllipse(br, x + d * 0.56f, y + d * 0.38f, d * 0.36f, d * 0.36f);
                        g.FillRectangle(br, x + d * 0.26f, y + d * 0.56f, d * 0.48f, d * 0.22f);
                        break;
                    case "bolt":
                        p.AddPolygon(new[] { P(0.58f, 0.04f), P(0.2f, 0.56f), P(0.46f, 0.56f), P(0.38f, 0.96f), P(0.8f, 0.4f), P(0.54f, 0.4f) });
                        g.FillPath(br, p); break;
                    case "music":
                        g.FillEllipse(br, x + d * 0.12f, y + d * 0.66f, d * 0.26f, d * 0.2f);
                        g.FillEllipse(br, x + d * 0.58f, y + d * 0.58f, d * 0.26f, d * 0.2f);
                        g.DrawLines(pen, new[] { P(0.36f, 0.74f), P(0.36f, 0.18f), P(0.82f, 0.1f), P(0.82f, 0.66f) });
                        break;
                    case "home":
                        g.DrawLines(pen, new[] { P(0.12f, 0.5f), P(0.5f, 0.14f), P(0.88f, 0.5f) });
                        g.DrawLines(pen, new[] { P(0.24f, 0.42f), P(0.24f, 0.86f), P(0.76f, 0.86f), P(0.76f, 0.42f) });
                        break;
                    case "mail":
                        using (var rp = Gfx.Round(new RectangleF(x + d * 0.1f, y + d * 0.22f, d * 0.8f, d * 0.56f), d * 0.08f)) g.DrawPath(pen, rp);
                        g.DrawLines(pen, new[] { P(0.14f, 0.28f), P(0.5f, 0.54f), P(0.86f, 0.28f) });
                        break;
                    case "bell":
                        p.AddBezier(P(0.2f, 0.72f), P(0.3f, 0.5f), P(0.22f, 0.16f), P(0.5f, 0.14f));
                        p.AddBezier(P(0.5f, 0.14f), P(0.78f, 0.16f), P(0.7f, 0.5f), P(0.8f, 0.72f));
                        p.CloseFigure(); g.FillPath(br, p);
                        g.FillEllipse(br, x + d * 0.42f, y + d * 0.74f, d * 0.16f, d * 0.14f);
                        break;
                    case "check": g.DrawLines(pen, new[] { P(0.16f, 0.52f), P(0.4f, 0.76f), P(0.86f, 0.26f) }); break;
                    case "play": p.AddPolygon(new[] { P(0.26f, 0.14f), P(0.86f, 0.5f), P(0.26f, 0.86f) }); g.FillPath(br, p); break;
                    case "pause": g.FillRectangle(br, x + d * 0.22f, y + d * 0.14f, d * 0.2f, d * 0.72f); g.FillRectangle(br, x + d * 0.58f, y + d * 0.14f, d * 0.2f, d * 0.72f); break;
                    case "folder":
                        p.AddPolygon(new[] { P(0.08f, 0.22f), P(0.4f, 0.22f), P(0.48f, 0.32f), P(0.92f, 0.32f), P(0.92f, 0.82f), P(0.08f, 0.82f) });
                        g.FillPath(br, p); break;
                    case "gear":
                        for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; g.DrawLine(pen, P(0.5f + (float)Math.Cos(a) * 0.24f, 0.5f + (float)Math.Sin(a) * 0.24f), P(0.5f + (float)Math.Cos(a) * 0.42f, 0.5f + (float)Math.Sin(a) * 0.42f)); }
                        g.DrawEllipse(pen, x + d * 0.27f, y + d * 0.27f, d * 0.46f, d * 0.46f);
                        break;
                    case "game":
                        using (var rp = Gfx.Round(new RectangleF(x + d * 0.06f, y + d * 0.28f, d * 0.88f, d * 0.46f), d * 0.22f)) g.FillPath(br, rp);
                        using (var dark = new Pen(c.GetBrightness() < 0.4f ? Color.FromArgb(230, 255, 255, 255) : Color.FromArgb(200, 0, 0, 0), d * 0.07f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        { g.DrawLine(dark, P(0.2f, 0.51f), P(0.36f, 0.51f)); g.DrawLine(dark, P(0.28f, 0.43f), P(0.28f, 0.59f)); }
                        using (var dark = new SolidBrush(c.GetBrightness() < 0.4f ? Color.FromArgb(230, 255, 255, 255) : Color.FromArgb(200, 0, 0, 0))) { g.FillEllipse(dark, x + d * 0.62f, y + d * 0.4f, d * 0.09f, d * 0.09f); g.FillEllipse(dark, x + d * 0.72f, y + d * 0.52f, d * 0.09f, d * 0.09f); }
                        break;
                    case "coffee":
                        using (var rp = Gfx.Round(new RectangleF(x + d * 0.14f, y + d * 0.34f, d * 0.54f, d * 0.5f), d * 0.1f)) g.FillPath(br, rp);
                        g.DrawArc(pen, x + d * 0.56f, y + d * 0.42f, d * 0.26f, d * 0.24f, -90, 180);
                        g.DrawLine(pen, P(0.32f, 0.08f), P(0.32f, 0.22f)); g.DrawLine(pen, P(0.5f, 0.08f), P(0.5f, 0.22f));
                        break;
                    case "photo":
                        using (var rp = Gfx.Round(new RectangleF(x + d * 0.08f, y + d * 0.18f, d * 0.84f, d * 0.64f), d * 0.1f)) g.DrawPath(pen, rp);
                        g.DrawLines(pen, new[] { P(0.16f, 0.72f), P(0.4f, 0.46f), P(0.58f, 0.62f), P(0.7f, 0.52f), P(0.86f, 0.68f) });
                        g.FillEllipse(br, x + d * 0.62f, y + d * 0.28f, d * 0.12f, d * 0.12f);
                        break;
                    case "globe":
                        g.DrawEllipse(pen, x + d * 0.1f, y + d * 0.1f, d * 0.8f, d * 0.8f);
                        g.DrawEllipse(pen, x + d * 0.32f, y + d * 0.1f, d * 0.36f, d * 0.8f);
                        g.DrawLine(pen, P(0.1f, 0.5f), P(0.9f, 0.5f));
                        break;
                    case "drop":
                        p.AddBezier(P(0.5f, 0.06f), P(0.62f, 0.26f), P(0.82f, 0.44f), P(0.82f, 0.62f)); p.AddArc(x + d * 0.18f, y + d * 0.3f, d * 0.64f, d * 0.64f, 0, 180); p.AddBezier(P(0.18f, 0.62f), P(0.18f, 0.44f), P(0.38f, 0.26f), P(0.5f, 0.06f));
                        g.FillPath(br, p); break;
                    case "flame":
                        p.AddBezier(P(0.54f, 0.04f), P(0.6f, 0.26f), P(0.86f, 0.4f), P(0.84f, 0.66f)); p.AddBezier(P(0.84f, 0.66f), P(0.82f, 0.86f), P(0.66f, 0.96f), P(0.5f, 0.96f)); p.AddBezier(P(0.5f, 0.96f), P(0.3f, 0.96f), P(0.15f, 0.84f), P(0.16f, 0.62f));
                        p.AddBezier(P(0.16f, 0.62f), P(0.16f, 0.48f), P(0.26f, 0.4f), P(0.3f, 0.28f)); p.AddBezier(P(0.3f, 0.28f), P(0.36f, 0.36f), P(0.38f, 0.42f), P(0.4f, 0.46f)); p.AddBezier(P(0.4f, 0.46f), P(0.52f, 0.34f), P(0.55f, 0.2f), P(0.54f, 0.04f));
                        g.FillPath(br, p); break;
                    case "leaf":
                        p.AddBezier(P(0.88f, 0.12f), P(0.4f, 0.1f), P(0.1f, 0.3f), P(0.18f, 0.72f)); p.AddBezier(P(0.18f, 0.72f), P(0.6f, 0.86f), P(0.92f, 0.6f), P(0.88f, 0.12f)); g.FillPath(br, p); g.DrawLine(pen, P(0.12f, 0.9f), P(0.26f, 0.68f)); break;
                    case "clock": g.DrawEllipse(pen, x + d * 0.1f, y + d * 0.1f, d * 0.8f, d * 0.8f); g.DrawLines(pen, new[] { P(0.5f, 0.28f), P(0.5f, 0.52f), P(0.66f, 0.62f) }); break;
                    case "calendar": using (var rp = Gfx.Round(new RectangleF(x + d * 0.1f, y + d * 0.16f, d * 0.8f, d * 0.74f), d * 0.14f)) g.DrawPath(pen, rp); g.DrawLine(pen, P(0.12f, 0.4f), P(0.88f, 0.4f)); g.DrawLine(pen, P(0.32f, 0.06f), P(0.32f, 0.22f)); g.DrawLine(pen, P(0.68f, 0.06f), P(0.68f, 0.22f)); break;
                    case "chart": for (int i = 0; i < 3; i++) { float hh = i == 0 ? 0.36f : i == 1 ? 0.6f : 0.84f; using (var rp = Gfx.Round(new RectangleF(x + d * (0.1f + i * 0.29f), y + d * (0.94f - hh), d * 0.21f, d * hh), d * 0.06f)) g.FillPath(br, rp); } break;
                    case "up": g.DrawLine(pen, P(0.5f, 0.88f), P(0.5f, 0.14f)); g.DrawLines(pen, new[] { P(0.18f, 0.44f), P(0.5f, 0.12f), P(0.82f, 0.44f) }); break;
                    case "down": g.DrawLine(pen, P(0.5f, 0.12f), P(0.5f, 0.86f)); g.DrawLines(pen, new[] { P(0.18f, 0.56f), P(0.5f, 0.88f), P(0.82f, 0.56f) }); break;
                    case "plus": g.DrawLine(pen, P(0.5f, 0.12f), P(0.5f, 0.88f)); g.DrawLine(pen, P(0.12f, 0.5f), P(0.88f, 0.5f)); break;
                    case "minus": g.DrawLine(pen, P(0.12f, 0.5f), P(0.88f, 0.5f)); break;
                    case "x": g.DrawLine(pen, P(0.2f, 0.2f), P(0.8f, 0.8f)); g.DrawLine(pen, P(0.8f, 0.2f), P(0.2f, 0.8f)); break;
                    case "refresh": g.DrawArc(pen, x + d * 0.14f, y + d * 0.14f, d * 0.72f, d * 0.72f, -30, 290); g.DrawLines(pen, new[] { P(0.86f, 0.1f), P(0.84f, 0.34f), P(0.6f, 0.32f) }); break;
                    case "list": for (int i = 0; i < 3; i++) { float ly = 0.2f + i * 0.3f; g.FillEllipse(br, x + d * 0.04f, y + d * (ly - 0.07f), d * 0.14f, d * 0.14f); g.DrawLine(pen, P(0.34f, ly), P(0.94f, ly)); } break;
                    case "note": using (var rp = Gfx.Round(new RectangleF(x + d * 0.1f, y + d * 0.08f, d * 0.8f, d * 0.84f), d * 0.14f)) g.DrawPath(pen, rp); g.DrawLine(pen, P(0.3f, 0.36f), P(0.7f, 0.36f)); g.DrawLine(pen, P(0.3f, 0.58f), P(0.58f, 0.58f)); break;
                    case "book": g.DrawLine(pen, P(0.5f, 0.24f), P(0.5f, 0.86f)); p.AddBezier(P(0.5f, 0.24f), P(0.36f, 0.12f), P(0.2f, 0.12f), P(0.08f, 0.16f)); p.AddLine(P(0.08f, 0.16f), P(0.08f, 0.78f)); p.AddBezier(P(0.08f, 0.78f), P(0.2f, 0.74f), P(0.36f, 0.74f), P(0.5f, 0.86f)); p.AddBezier(P(0.5f, 0.86f), P(0.64f, 0.74f), P(0.8f, 0.74f), P(0.92f, 0.78f)); p.AddLine(P(0.92f, 0.78f), P(0.92f, 0.16f)); p.AddBezier(P(0.92f, 0.16f), P(0.8f, 0.12f), P(0.64f, 0.12f), P(0.5f, 0.24f)); g.DrawPath(pen, p); break;
                    case "person": g.FillEllipse(br, x + d * 0.3f, y + d * 0.08f, d * 0.4f, d * 0.4f); p.AddArc(x + d * 0.12f, y + d * 0.56f, d * 0.76f, d * 0.76f, 180, 180); p.CloseFigure(); g.FillPath(br, p); break;
                    case "pin": p.AddArc(x + d * 0.2f, y + d * 0.06f, d * 0.6f, d * 0.6f, 160, 220); p.AddLine(P(0.78f, 0.46f), P(0.5f, 0.96f)); p.CloseFigure(); p.AddEllipse(x + d * 0.39f, y + d * 0.25f, d * 0.22f, d * 0.22f); g.FillPath(br, p); break;
                    case "branch": g.DrawLine(pen, P(0.28f, 0.3f), P(0.28f, 0.7f)); g.DrawBezier(pen, P(0.74f, 0.36f), P(0.74f, 0.56f), P(0.28f, 0.44f), P(0.28f, 0.68f)); g.DrawEllipse(pen, x + d * 0.17f, y + d * 0.07f, d * 0.22f, d * 0.22f); g.DrawEllipse(pen, x + d * 0.17f, y + d * 0.71f, d * 0.22f, d * 0.22f); g.DrawEllipse(pen, x + d * 0.63f, y + d * 0.13f, d * 0.22f, d * 0.22f); break;
                    case "next": p.AddPolygon(new[] { P(0.08f, 0.2f), P(0.5f, 0.5f), P(0.08f, 0.8f) }); p.AddPolygon(new[] { P(0.48f, 0.2f), P(0.9f, 0.5f), P(0.48f, 0.8f) }); g.FillPath(br, p); break;
                    case "chip": using (var rp = Gfx.Round(new RectangleF(x + d * 0.22f, y + d * 0.22f, d * 0.56f, d * 0.56f), d * 0.1f)) g.DrawPath(pen, rp); g.FillRectangle(br, x + d * 0.4f, y + d * 0.4f, d * 0.2f, d * 0.2f); for (int i = 0; i < 2; i++) { float q = 0.38f + i * 0.24f; g.DrawLine(pen, P(q, 0.06f), P(q, 0.2f)); g.DrawLine(pen, P(q, 0.8f), P(q, 0.94f)); g.DrawLine(pen, P(0.06f, q), P(0.2f, q)); g.DrawLine(pen, P(0.8f, q), P(0.94f, q)); } break;
                    case "memory": using (var rp = Gfx.Round(new RectangleF(x + d * 0.04f, y + d * 0.24f, d * 0.92f, d * 0.44f), d * 0.08f)) g.DrawPath(pen, rp); for (int i = 0; i < 3; i++) { g.FillRectangle(br, x + d * (0.17f + i * 0.25f), y + d * 0.36f, d * 0.15f, d * 0.2f); g.DrawLine(pen, P(0.24f + i * 0.25f, 0.7f), P(0.24f + i * 0.25f, 0.84f)); } break;
                    case "disk": using (var rp = Gfx.Round(new RectangleF(x + d * 0.08f, y + d * 0.2f, d * 0.84f, d * 0.6f), d * 0.14f)) g.DrawPath(pen, rp); g.DrawLine(pen, P(0.1f, 0.56f), P(0.9f, 0.56f)); g.FillEllipse(br, x + d * 0.7f, y + d * 0.63f, d * 0.1f, d * 0.1f); break;
                    case "battery": using (var rp = Gfx.Round(new RectangleF(x + d * 0.04f, y + d * 0.28f, d * 0.8f, d * 0.44f), d * 0.12f)) g.DrawPath(pen, rp); g.FillRectangle(br, x + d * 0.14f, y + d * 0.38f, d * 0.5f, d * 0.24f); g.DrawLine(pen, P(0.94f, 0.44f), P(0.94f, 0.56f)); break;
                    case "heat": g.DrawArc(pen, x + d * 0.38f, y + d * 0.06f, d * 0.24f, d * 0.24f, 180, 180); g.DrawLine(pen, P(0.38f, 0.18f), P(0.38f, 0.56f)); g.DrawLine(pen, P(0.62f, 0.18f), P(0.62f, 0.56f)); g.DrawArc(pen, x + d * 0.28f, y + d * 0.5f, d * 0.44f, d * 0.44f, -57, 294); g.FillEllipse(br, x + d * 0.4f, y + d * 0.62f, d * 0.2f, d * 0.2f); g.DrawLine(pen, P(0.5f, 0.36f), P(0.5f, 0.66f)); break;
                    case "speaker": p.AddPolygon(new[] { P(0.04f, 0.36f), P(0.22f, 0.36f), P(0.46f, 0.14f), P(0.46f, 0.86f), P(0.22f, 0.64f), P(0.04f, 0.64f) }); g.FillPath(br, p); g.DrawArc(pen, x + d * 0.36f, y + d * 0.32f, d * 0.36f, d * 0.36f, -50, 100); g.DrawArc(pen, x + d * 0.24f, y + d * 0.14f, d * 0.72f, d * 0.72f, -50, 100); break;
                    default:
                        g.FillEllipse(br, x + d * 0.3f, y + d * 0.3f, d * 0.4f, d * 0.4f); break;
                }
            }
        }
    }

    /// <summary>One of your own widgets on the desktop.</summary>
    internal class CustomWidget : Widget
    {
        public WDesign Design;
        WBlock hotBtn;

        /// <summary>(3.5) The running script of a widget written in code (null for one made of blocks).</summary>
        public WidgetCode Code; string codeOf; WidgetCode.TapArea hotTap;
        public CustomWidget(App app, WDesign d) : base(app, d.WidgetId) { Design = d; MinPanel = new Size(60, 40); }
        void EnsureCode()
        {
            if (!Design.IsCode) { Code = null; return; }
            string key = Design.Serialize(); if (Code != null && codeOf == key) return;
            if (Code != null) { Code.Changed = null; Code.SaveStore(true); }
            codeOf = key; hotTap = null; Code = new WidgetCode(App, Design) { Sample = App.Preview };
            Code.Changed = delegate { try { if (IsHandleCreated) BeginInvoke(new Action(delegate { if (Code != null) { Code.Run(T.Dark); Redraw(); } })); } catch { } };
        }
        /// <summary>Once a second: runs the script again when its time has come.</summary>
        public void CodeTick(bool slowPc) { EnsureCode(); if (Code == null) return; Code.SaveStore(false); if (Code.Due(App.Now) && (!slowPc || App.Now.Second % 5 == 0)) { Code.Run(T.Dark); Redraw(); } }
        protected override void Dispose(bool disposing) { if (disposing && Code != null) { Code.Changed = null; Code.SaveStore(true); } base.Dispose(disposing); }
        PointF Unit(Point p) { float s; var a = Area(out s); return new PointF((p.X - a.X) / s, (p.Y - a.Y) / s); }
        protected override Size BaseSize { get { return new Size(Design.W, Design.H); } }
        protected override string RolledHint() { return Design.Uses("time") ? App.Now.ToString(Cfg.Clock24 ? "HH:mm" : "h:mm tt", CultureInfo.CurrentCulture) : ""; }

        /// <summary>The design's 0,0 .. W,H inside the panel (scaled, below a tab strip when stacked).</summary>
        RectangleF Area(out float s)
        {
            float top = TabH;
            var room = new RectangleF(Panel.X, Panel.Y + top, Panel.Width, Panel.Height - top);
            s = Math.Min(room.Width / Math.Max(1f, Design.W), room.Height / Math.Max(1f, Design.H));
            float w = Design.W * s, h = Design.H * s;
            return new RectangleF(room.X + (room.Width - w) / 2, room.Y + (room.Height - h) / 2, w, h);
        }

        protected override void PaintContent(Graphics g)
        {
            float s;
            var area = Area(out s);
            EnsureCode();
            if (Code != null)
            {
                if (!Code.Ready || codeDark != T.Dark) { codeDark = T.Dark; Code.Run(T.Dark); }
                if (Code.HasBack)
                {
                    var pr = new RectangleF(Panel.X, Panel.Y, Panel.Width, Panel.Height); float rad = T.S(PanelRadius); var st0 = g.Save();
                    if (TabH > 0) g.SetClip(new RectangleF(pr.X, pr.Y + TabH, pr.Width, pr.Height - TabH), CombineMode.Intersect);
                    using (var path = CardLook ? MacCard.Smooth(pr, rad) : Gfx.Round(pr, rad)) Code.PaintBack(g, path, pr, T);
                    g.Restore(st0); if (CardLook) MacCard.Edge(g, pr, rad, T.Dark);
                }
                using (var card = CardLook ? MacCard.Smooth(new RectangleF(Panel.X, Panel.Y, Panel.Width, Panel.Height), T.S(PanelRadius)) : Gfx.Round(new RectangleF(Panel.X, Panel.Y, Panel.Width, Panel.Height), T.S(PanelRadius))) Code.Paint(g, area, s, T, hotTap, card);
                return;
            }
            bool shadow = !CardLook && (Cfg.GlassStyle == "transparent" || (MacLook || Cfg.GlassStyle == "liquid") && T.Dark);
            WRender.Draw(g, Design, area, s, T, App, shadow);
            if (hotBtn != null && hotBtn.Kind == "button")
            {
                var st = g.Save(); g.SetClip(area, CombineMode.Intersect);
                var r = new RectangleF(area.X + hotBtn.X * s, area.Y + hotBtn.Y * s, hotBtn.W * s, hotBtn.H * s);
                WRender.Button(g, hotBtn, r, s, WRender.ColorOf(hotBtn.Color, T), T, shadow, true);
                g.Restore(st);
            }
        }

        bool codeDark = true;
        WBlock ClickableAt(Point p)
        {
            float s;
            var area = Area(out s);
            for (int i = Design.Blocks.Count - 1; i >= 0; i--)
            {
                var b = Design.Blocks[i];
                if (b.Kind != "button" && b.Kind != "music") continue;
                if (b.Kind == "button" && string.IsNullOrEmpty(b.Target)) continue;
                var r = new RectangleF(area.X + b.X * s, area.Y + b.Y * s, b.W * s, b.H * s);
                if (r.Contains(p)) return b;
            }
            return null;
        }

        protected override bool IsDragArea(Point p) { if (Code != null) return Code.Error == null && Code.TapAt(Unit(p)) == null; return ClickableAt(p) == null; }
        protected override void OnHover(Point p)
        {
            if (Code != null) { var t = Code.TapAt(Unit(p)); Cursor = t != null || Code.Error != null ? Cursors.Hand : Cursors.Default; if (!ReferenceEquals(t, hotTap)) { hotTap = t; Redraw(); } return; }
            var b = ClickableAt(p);
            Cursor = b != null ? Cursors.Hand : Cursors.Default;
            if (!ReferenceEquals(b, hotBtn)) { hotBtn = b; Redraw(); }
        }

        protected override void OnClickAt(Point p, MouseButtons btn)
        {
            if (btn == MouseButtons.Left && Code != null)
            {
                if (Code.Error != null) { Code.Reset(); Redraw(); return; }
                if (Code.Click(Unit(p))) { hotTap = Code.TapAt(Unit(p)); Redraw(); string to = Code.TakeOpening(); if (to != null) MyWidgets.Run(App, Design, new WBlock { Target = to }); return; }
            }
            else if (btn == MouseButtons.Left)
            {
                var b = ClickableAt(p);
                if (b != null && b.Kind == "music") { var m = App.MusicW; if (m != null) m.PlayPause(); return; }
                if (b != null) { MyWidgets.Run(App, Design, b); return; }
            }
            base.OnClickAt(p, btn);
        }
        protected override void OnDoubleClickAt(Point p) { if (Code != null ? Code.TapAt(Unit(p)) == null : ClickableAt(p) == null) App.OpenStudio(Design.Id); }
    }

    /// <summary>Your widgets: which are on the desktop, opening buttons safely, importing and exporting.</summary>
    internal static class MyWidgets
    {
        /// <summary>What a button opens: a web address, or a file, folder or app on this PC.</summary>
        public static void Run(App app, WDesign d, WBlock b)
        {
            string t = (b.Target ?? "").Trim().Trim('"');
            if (t == "") return;
            bool web = t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || t.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            if (!web && !File.Exists(Environment.ExpandEnvironmentVariables(t)) && !Directory.Exists(Environment.ExpandEnvironmentVariables(t)))
            {
                MessageBox.Show(string.Format(Lang.L("This button opens “{0}”, but it isn't on this PC."), t), d.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            // a widget someone else made asks first, once for each thing its buttons open
            if (d.Imported && !d.Allowed.Contains(t))
            {
                var ans = MessageBox.Show(string.Format(Lang.L("“{0}” came from someone else. Its button wants to open:\n\n{1}\n\nOpen it? (You'll only be asked once.)"), d.Name, t),
                    "GlassDesk", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (ans != DialogResult.Yes) return;
                d.Allowed.Add(t);
                try { d.Save(); } catch (Exception ex) { Program.Log(ex); }
            }
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(web ? t : Environment.ExpandEnvironmentVariables(t)) { UseShellExecute = true }); }
            catch (Exception ex) { Program.Log(ex); MessageBox.Show(string.Format(Lang.L("Couldn't open “{0}”."), t), d.Name); }
        }

        public static string ExportTo(WDesign d, string path)
        {
            var copy = d.Clone();
            copy.Imported = false; copy.Allowed.Clear(); copy.StoreId = copy.StoreHash = "";
            File.WriteAllText(path, copy.Serialize(), new UTF8Encoding(false));
            return path;
        }

        /// <summary>Brings in a widget file someone shared: it gets a new id and is marked as not yours, so its
        /// buttons ask before opening anything.</summary>
        public static WDesign Import(string path)
        {
            var d = WDesign.Load(path);
            d.Id = WDesign.NewId();
            d.Imported = true; d.StoreId = d.StoreHash = "";
            d.Allowed.Clear();
            d.Save();
            return d;
        }

        /// <summary>What an imported widget's buttons would open, to show before you add it.</summary>
        public static List<string> Targets(WDesign d)
        {
            var l = new List<string>();
            if (d.IsCode) return l;
            foreach (var b in d.Blocks) if (b.Kind == "button" && !string.IsNullOrEmpty(b.Target) && !l.Contains(b.Target)) l.Add(b.Target);
            return l;
        }

        /// <summary>Makes a picture small enough to live inside a widget file (at most 900 px, PNG or JPEG).</summary>
        public static string PictureData(string file)
        {
            using (var src = new Bitmap(file))
            {
                float k = Math.Min(1f, 900f / Math.Max(src.Width, src.Height));
                int w = Math.Max(1, (int)(src.Width * k)), h = Math.Max(1, (int)(src.Height * k));
                using (var b = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(src, 0, 0, w, h); }
                    using (var ms = new MemoryStream())
                    {
                        bool alpha = Image.IsAlphaPixelFormat(src.PixelFormat);
                        if (alpha) b.Save(ms, ImageFormat.Png);
                        else
                        {
                            var enc = Array.Find(ImageCodecInfo.GetImageEncoders(), e => e.FormatID == ImageFormat.Jpeg.Guid);
                            using (var ep = new EncoderParameters(1)) { ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 88L); b.Save(ms, enc, ep); }
                        }
                        return Convert.ToBase64String(ms.ToArray());
                    }
                }
            }
        }

        // ---- ready-made widgets to start from ----
        public static readonly string[][] Templates =
        {
            new[] { "clock", "Big clock" }, new[] { "stats", "PC at a glance" }, new[] { "countdown", "Countdown" },
            new[] { "links", "Quick links" }, new[] { "day", "Day progress" }, new[] { "music", "Now playing" },
        };

        public static WDesign Template(string id)
        {
            var d = new WDesign();
            Func<string, float, float, float, float, WBlock> add = (kind, x, y, w, h) => { var b = WBlock.New(kind); b.X = x; b.Y = y; b.W = w; b.H = h; d.Blocks.Add(b); return b; };
            switch (id)
            {
                case "clock":
                {
                    d.Name = Lang.L("Big clock"); d.W = 360; d.H = 170;
                    var t = add("time", 22, 30, 200, 70); t.Size = 58;
                    var dt = add("date", 24, 104, 200, 24); dt.Format = "dddd, d MMMM";
                    add("analog", 236, 33, 104, 104);
                    break;
                }
                case "stats":
                {
                    d.Name = Lang.L("PC at a glance"); d.W = 360; d.H = 170;
                    var a = add("ring", 20, 33, 100, 100); a.Source = "cpu"; a.Text = "CPU";
                    var b = add("ring", 130, 33, 100, 100); b.Source = "memory"; b.Text = Lang.L("Memory"); b.Color = "#30D158";
                    var c = add("ring", 240, 33, 100, 100); c.Source = "disk"; c.Text = Lang.L("Disk"); c.Color = "#FF9F0A";
                    break;
                }
                case "countdown":
                {
                    d.Name = Lang.L("Countdown"); d.W = 170; d.H = 170;
                    var ic = add("icon", 20, 20, 34, 34); ic.Icon = "star";
                    var c = add("countdown", 20, 62, 140, 88); c.Text = Lang.L("Holidays");
                    break;
                }
                case "links":
                {
                    d.Name = Lang.L("Quick links"); d.W = 360; d.H = 170;
                    var t = add("text", 20, 16, 200, 26); t.Text = Lang.L("Quick links"); t.Size = 16;
                    var names = new[] { new[] { Lang.L("Downloads"), "folder", "%USERPROFILE%\\Downloads" }, new[] { Lang.L("Documents"), "folder", "%USERPROFILE%\\Documents" },
                                        new[] { Lang.L("Pictures"), "photo", "%USERPROFILE%\\Pictures" }, new[] { "GitHub", "globe", "https://github.com" } };
                    for (int i = 0; i < 4; i++)
                    {
                        var bt = add("button", 20 + (i % 2) * 164, 56 + (i / 2) * 50, 156, 40);
                        bt.Text = names[i][0]; bt.Icon = names[i][1]; bt.Target = names[i][2]; bt.Size = 13;
                    }
                    break;
                }
                case "day":
                {
                    d.Name = Lang.L("Day progress"); d.W = 360; d.H = 170;
                    var t = add("text", 20, 16, 200, 26); t.Text = Lang.L("Where the time goes"); t.Size = 16;
                    var b1 = add("bar", 20, 48, 320, 32); b1.Source = "day"; b1.Text = Lang.L("Today");
                    var b2 = add("bar", 20, 86, 320, 32); b2.Source = "week"; b2.Text = Lang.L("This week"); b2.Color = "#30D158";
                    var b3 = add("bar", 20, 124, 320, 32); b3.Source = "year"; b3.Text = Lang.L("This year"); b3.Color = "#FF9F0A";
                    break;
                }
                case "music":
                {
                    d.Name = Lang.L("Now playing"); d.W = 360; d.H = 110;
                    var ic = add("icon", 20, 16, 22, 22); ic.Icon = "music";
                    var t = add("text", 48, 14, 200, 26); t.Text = Lang.L("Now playing"); t.Size = 14; t.Color = "sub";
                    add("music", 20, 48, 320, 46);
                    break;
                }
                default:
                {
                    d.Name = Lang.L("My widget"); d.W = 320; d.H = 170;
                    var t = add("text", 22, 22, 240, 30); t.Text = Lang.L("My widget"); t.Size = 20;
                    var s = add("text", 22, 56, 270, 60); s.Text = Lang.L("Drag blocks here from the left, then put it on your desktop."); s.Size = 13; s.Bold = false; s.Color = "sub";
                    break;
                }
            }
            return d;
        }
    }
}
