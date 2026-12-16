// GlassDesk 3.3 - Quick Look: a quick glass preview of a file without opening an app.
// Pictures, text and code, what's in a folder, or the file's details. Space or Esc closes it, Enter opens the file.
// Open it from Spotlight (Ctrl + Y on a file) or from a screenshot's little picture.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace GlassDesk
{
    internal class QuickLookForm : GlassForm
    {
        static QuickLookForm open;
        public static void Show(App app, string path)
        {
            if (open != null && !open.IsDisposed) open.Close();
            open = new QuickLookForm(app, path);
            open.Show();
            if (!app.Preview) { open.Activate(); DockNative.Activate(open.Handle); }
        }

        static readonly string[] PicExt = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".ico" };
        static readonly string[] TextExt = { ".txt", ".md", ".log", ".csv", ".json", ".xml", ".html", ".htm", ".css", ".js", ".ts", ".cs", ".py", ".java", ".c", ".cpp", ".h", ".hpp", ".go", ".rs", ".rb", ".php", ".sh", ".bat", ".ps1", ".ini", ".cfg", ".yml", ".yaml", ".toml", ".sql", ".lua", ".kt", ".swift", ".srt", ".tex" };

        readonly string path;
        readonly bool isDir;
        Bitmap picture, bigIcon;
        string[] lines;
        readonly List<KeyValuePair<string, bool>> entries = new List<KeyValuePair<string, bool>>();
        readonly Dictionary<string, Bitmap> entryIcons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        string info = "";
        int scroll, hot = -1;

        internal QuickLookForm(App app, string path) : base(app)
        {
            this.path = path;
            isDir = Directory.Exists(path);
            Text = Lang.L("Quick Look") + " · " + Name2;
            ShowInTaskbar = true; TopMost = true;
            if (app.AppIcon != null) Icon = app.AppIcon;
            var wa = app.Preview ? new Rectangle(0, 0, 1920, 1040) : Screen.FromPoint(Cursor.Position).WorkingArea;
            Load2();
            int w = Math.Min((int)(1000 * k), (int)(wa.Width * 0.7)), h = Math.Min((int)(720 * k), (int)(wa.Height * 0.8));
            if (picture != null)
            {
                // fit the window around the picture
                float s = Math.Min(1f, Math.Min((w - 40 * k) / picture.Width, (h - Head - 30 * k) / picture.Height));
                w = Math.Max((int)(460 * k), (int)(picture.Width * s + 40 * k)); h = Math.Max((int)(300 * k), (int)(picture.Height * s + Head + 30 * k));
            }
            else if (lines == null && entries.Count == 0) { w = (int)(520 * k); h = (int)(340 * k); }
            Bounds = new Rectangle(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2, w, h);
            KeyDown += OnKeys;
        }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (open == this) open = null;
            if (picture != null) picture.Dispose();
            if (bigIcon != null) bigIcon.Dispose();
            foreach (var b in entryIcons.Values) if (b != null) b.Dispose();
            base.OnFormClosed(e);
        }

        string Name2 { get { string n = Path.GetFileName(path.TrimEnd('\\', '/')); return n.Length > 0 ? n : path; } }
        float Head { get { return 64 * k; } }

        void Load2()
        {
            try
            {
                if (isDir)
                {
                    var di = new DirectoryInfo(path);
                    foreach (var d in di.GetDirectories()) if ((d.Attributes & FileAttributes.Hidden) == 0) entries.Add(new KeyValuePair<string, bool>(d.FullName, true));
                    foreach (var f in di.GetFiles()) if ((f.Attributes & FileAttributes.Hidden) == 0) entries.Add(new KeyValuePair<string, bool>(f.FullName, false));
                    info = string.Format(Lang.L("Folder · {0} items"), entries.Count) + " · " + di.LastWriteTime.ToString("g", CultureInfo.CurrentCulture);
                    return;
                }
                var fi = new FileInfo(path);
                string ext = fi.Extension.ToLowerInvariant();
                info = Kind(ext) + " · " + Size2(fi.Length) + " · " + Lang.L("Modified") + " " + fi.LastWriteTime.ToString("g", CultureInfo.CurrentCulture);
                if (Array.IndexOf(PicExt, ext) >= 0 && fi.Length < 80L * 1024 * 1024)
                {
                    // a copy, so the file isn't kept open (or locked) while you look at it
                    using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var img = Image.FromStream(s)) { picture = new Bitmap(img); info = Kind(ext) + " · " + img.Width + " × " + img.Height + " · " + Size2(fi.Length); }
                    return;
                }
                if (Array.IndexOf(TextExt, ext) >= 0 || (fi.Length < 2 * 1024 * 1024 && LooksLikeText(path)))
                {
                    var buf = new char[256 * 1024]; int n;
                    using (var r = new StreamReader(path, Encoding.UTF8, true)) n = r.Read(buf, 0, buf.Length);
                    lines = new string(buf, 0, n).Replace("\t", "    ").Replace("\r\n", "\n").Split('\n');
                    return;
                }
            }
            catch (Exception ex) { Program.Log(ex); info = Lang.L("Can't preview this file.") + " " + ex.Message; }
        }

        static bool LooksLikeText(string p)
        {
            try
            {
                var b = new byte[4096]; int n;
                using (var s = File.OpenRead(p)) n = s.Read(b, 0, b.Length);
                if (n == 0) return true;
                int odd = 0; for (int i = 0; i < n; i++) { if (b[i] == 0) return false; if (b[i] < 9 || (b[i] > 13 && b[i] < 32)) odd++; }
                return odd < n / 50;
            }
            catch { return false; }
        }
        static string Kind(string ext)
        {
            if (ext.Length == 0) return Lang.L("File");
            return string.Format(Lang.L("{0} file"), ext.TrimStart('.').ToUpperInvariant());
        }
        static string Size2(long b)
        {
            if (b < 1000) return b + " " + Lang.L("bytes");
            if (b < 1000 * 1000) return (b / 1000.0).ToString("0.#", CultureInfo.CurrentCulture) + " KB";
            if (b < 1000L * 1000 * 1000) return (b / 1e6).ToString("0.#", CultureInfo.CurrentCulture) + " MB";
            return (b / 1e9).ToString("0.##", CultureInfo.CurrentCulture) + " GB";
        }

        RectangleF CloseBox { get { return new RectangleF(Width - 44 * k, 18 * k, 28 * k, 28 * k); } }
        RectangleF OpenBtn { get { return new RectangleF(Width - 44 * k - 10 * k - 92 * k, 17 * k, 92 * k, 30 * k); } }
        RectangleF Body { get { return new RectangleF(18 * k, Head, Width - 36 * k, Height - Head - 18 * k); } }
        float LineH { get { return 18 * k; } }
        int VisibleLines { get { return Math.Max(1, (int)((Body.Height - 16 * k) / LineH)); } }
        int Cols { get { return Math.Max(1, (int)((Body.Width - 16 * k) / (110 * k))); } }

        Bitmap IconOf(string p)
        {
            Bitmap b;
            if (entryIcons.TryGetValue(p, out b)) return b;
            try { b = app.Preview ? null : Native.GetShellIcon(p); } catch { b = null; }
            entryIcons[p] = b;
            return b;
        }

        protected override void PaintAll(Graphics g)
        {
            PaintGlass(g);
            // header: icon, name, details, Open and close
            var ir = new RectangleF(20 * k, 14 * k, 36 * k, 36 * k);
            if (bigIcon == null && !app.Preview) try { bigIcon = Native.GetShellIcon(path); } catch { }
            if (bigIcon != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(bigIcon, ir); }
            else using (var p = Gfx.Round(ir, 8 * k)) using (var b = new LinearGradientBrush(ir, P.Accent, P.Accent2, 45f)) g.FillPath(b, p);
            float tx = ir.Right + 12 * k, tw = OpenBtn.X - tx - 10 * k;
            using (var b = new SolidBrush(P.Text)) g.DrawString(Name2, Gfx.F(T.FontName, 14 * k, FontStyle.Bold), b, new RectangleF(tx, 12 * k, tw, 22 * k), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
            using (var b = new SolidBrush(P.Sub)) g.DrawString(info, Gfx.F(T.FontName, 11 * k, FontStyle.Regular), b, new RectangleF(tx, 34 * k, tw, 20 * k), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
            AccentButton(g, OpenBtn, Lang.L("Open"), Gfx.F(T.FontName, 11.5f * k, FontStyle.Bold), hot == 1);
            Close(g, CloseBox, hot == 2);

            var body = Body;
            if (picture != null)
            {
                float s = Math.Min(body.Width / picture.Width, body.Height / picture.Height); if (s > 1) s = 1;
                var pr = new RectangleF(body.X + (body.Width - picture.Width * s) / 2, body.Y + (body.Height - picture.Height * s) / 2, picture.Width * s, picture.Height * s);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                using (var p = Gfx.Round(pr, 8 * k)) { var st = g.Save(); g.SetClip(p); g.DrawImage(picture, pr); g.Restore(st); }
                return;
            }
            using (var p = Gfx.Round(body, 12 * k)) using (var b = new SolidBrush(P.Dark ? Color.FromArgb(80, 0, 0, 0) : Color.FromArgb(150, 255, 255, 255))) g.FillPath(b, p);
            if (lines != null)
            {
                var f = Gfx.SafeFont("Consolas", 10.5f * k, FontStyle.Regular);
                var nf = Gfx.SafeFont("Consolas", 9.5f * k, FontStyle.Regular);
                float y = body.Y + 8 * k, gutter = 48 * k;
                var st = g.Save(); g.SetClip(body);
                for (int i = scroll; i < lines.Length && i < scroll + VisibleLines; i++, y += LineH)
                {
                    using (var b = new SolidBrush(Color.FromArgb(120, P.Sub))) g.DrawString((i + 1).ToString(), nf, b, new RectangleF(body.X, y + 1 * k, gutter - 10 * k, LineH), Gfx.Right);
                    using (var b = new SolidBrush(P.Text)) g.DrawString(lines[i], f, b, new RectangleF(body.X + gutter, y, body.Width - gutter - 10 * k, LineH), new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter });
                }
                g.Restore(st);
                return;
            }
            if (entries.Count > 0)
            {
                int cols = Cols; float cw = (body.Width - 16 * k) / cols, ch = 104 * k;
                var st = g.Save(); g.SetClip(body);
                var fs = Gfx.F(T.FontName, 10 * k, FontStyle.Regular);
                for (int i = scroll * cols; i < entries.Count; i++)
                {
                    int row = i / cols - scroll, col = i % cols;
                    float x = body.X + 8 * k + col * cw, y = body.Y + 8 * k + row * ch;
                    if (y > body.Bottom) break;
                    var ic = new RectangleF(x + (cw - 52 * k) / 2, y + 6 * k, 52 * k, 52 * k);
                    var bmp = IconOf(entries[i].Key);
                    if (bmp != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(bmp, ic); }
                    else using (var p = Gfx.Round(ic, 10 * k)) using (var b = new SolidBrush(entries[i].Value ? Color.FromArgb(255, 110, 168, 255) : Color.FromArgb(120, P.Sub))) g.FillPath(b, p);
                    using (var b = new SolidBrush(P.Text)) g.DrawString(Path.GetFileName(entries[i].Key), fs, b, new RectangleF(x + 4 * k, ic.Bottom + 4 * k, cw - 8 * k, 34 * k), new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter });
                }
                g.Restore(st);
                return;
            }
            // nothing to show inside: a big icon and the details
            var bi = new RectangleF(body.X + (body.Width - 112 * k) / 2, body.Y + 26 * k, 112 * k, 112 * k);
            if (bigIcon != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(bigIcon, bi); }
            else using (var p = Gfx.Round(bi, 22 * k)) using (var b = new LinearGradientBrush(bi, P.Accent, P.Accent2, 45f)) g.FillPath(b, p);
            using (var b = new SolidBrush(P.Sub)) g.DrawString(Path.GetDirectoryName(path) ?? "", Gfx.F(T.FontName, 11 * k, FontStyle.Regular), b, new RectangleF(body.X + 20 * k, bi.Bottom + 18 * k, body.Width - 40 * k, 40 * k), new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisPath });
        }

        void OnKeys(object s, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Escape: case Keys.Space: Close(); break;
                case Keys.Enter: Open2(); break;
                case Keys.Down: Scroll2(1); break;
                case Keys.Up: Scroll2(-1); break;
                case Keys.PageDown: Scroll2(10); break;
                case Keys.PageUp: Scroll2(-10); break;
                default: return;
            }
            e.Handled = true; e.SuppressKeyPress = true;
        }
        void Scroll2(int d)
        {
            int max = lines != null ? Math.Max(0, lines.Length - VisibleLines) : entries.Count > 0 ? Math.Max(0, (entries.Count + Cols - 1) / Cols - (int)(Body.Height / (104 * k))) : 0;
            scroll = Math.Max(0, Math.Min(max, scroll + d)); Invalidate();
        }
        void Open2() { MacUI.Start(path); Close(); }

        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Scroll2(e.Delta > 0 ? -3 : 3); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = OpenBtn.Contains(e.Location) ? 1 : CloseBox.Contains(e.Location) ? 2 : -1;
            if (h != hot) { hot = h; Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (CloseBox.Contains(e.Location)) Close();
            else if (OpenBtn.Contains(e.Location)) Open2();
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.Y < Head && !CloseBox.Contains(e.Location) && !OpenBtn.Contains(e.Location))
            { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); }
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (entries.Count == 0 || !Body.Contains(e.Location)) return;
            var body = Body; int cols = Cols; float cw = (body.Width - 16 * k) / cols, ch = 104 * k;
            int col = (int)((e.X - body.X - 8 * k) / cw), row = (int)((e.Y - body.Y - 8 * k) / ch) + scroll;
            int i = row * cols + col;
            if (col >= 0 && col < cols && i >= 0 && i < entries.Count) Show(app, entries[i].Key);
        }
    }
}
