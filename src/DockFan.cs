// GlassDesk 3.3 - the fan: click a fence or a folder in the dock and its files fan out above it, like macOS.
// The newest file sits at the bottom, right above the dock; the column curves gently to the side as it rises.
// Each file has its icon with its name on a dark pill beside it. On top: "Open in File Explorer" (a folder) or
// "Back to the desktop" (a fence), with a round arrow button. Click a file to open it, drag it out to move it,
// right-click it for more, drop files on the fan to put them in.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace GlassDesk
{
    internal sealed class DockFanForm : Form
    {
        public readonly DockItem Item;
        readonly App app; readonly DockWindow dock;
        readonly float k;
        class Entry { public string Name, Path; public Bitmap Icon; public bool Dir; }
        readonly List<Entry> entries = new List<Entry>();
        int more;                                   // files that didn't fit
        readonly LayeredCanvas canvas = new LayeredCanvas();
        readonly Timer anim = new Timer { Interval = 15 };
        int openedAt, closingAt;
        int hot = -1, pressIdx = -1; Point pressPt; bool dropping;
        const int TopRow = -2;                      // "hot" on the top button
        float S, pitch;                             // icon size, distance between rows
        PointF anchor;                              // the dock icon's top middle (window coordinates)
        bool curveLeft;
        RectangleF[] icons, pills; string[] names; RectangleF topPill, topBtn; string topText;
        public static float PreviewAt = -1f;

        public DockFanForm(App app, DockWindow dock, DockItem item)
        {
            this.app = app; this.dock = dock; Item = item; k = app.DpiScale;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            Text = "GlassDesk stack"; AllowDrop = true;
            Load();
            anim.Tick += delegate { Step(); };
            FormClosed += delegate { anim.Dispose(); canvas.Dispose(); };
        }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 /*LAYERED*/ | 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/ | 0x8 /*TOPMOST*/; return cp; } }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21 /*MOUSEACTIVATE*/) { m.Result = new IntPtr(3); return; }
            base.WndProc(ref m);
        }
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        void Load()
        {
            List<DesktopItem> list;
            if (Item.Kind == DockKind.Fence)
            {
                var f = app.FenceById(Item.Path);
                list = f != null ? new List<DesktopItem>(f.Items) : new List<DesktopItem>();
            }
            else
            {
                list = app.Preview ? PreviewFiles() : Organizer.List(Item.Path);
                list.Sort((a, b) => b.Modified.CompareTo(a.Modified));   // newest first, at the bottom
            }
            foreach (var d in list) entries.Add(new Entry { Name = d.Name, Path = d.Path, Icon = d.Icon, Dir = d.IsDir });
        }

        static List<DesktopItem> PreviewFiles()
        {
            var l = new List<DesktopItem>();
            string dir = Path.Combine(Path.GetTempPath(), "Downloads");
            int i = 0;
            foreach (var n in new[] { "inter_medium.otf", "Setup-0.2.7.exe", "Holiday photos.zip", "Lisbon itinerary.pdf", "Harbor poster.png", "Launch board.png", "Lemon pasta.pdf", "Packing list.txt", "Song demo.mp3", "Notes.docx" })
            {
                var d = new DesktopItem(Path.Combine(dir, n), false) { Modified = DateTime.Now.AddHours(-i++ * 7) };
                d.SetIcon(SampleFileIcon(Path.GetExtension(n)));
                l.Add(d);
            }
            return l;
        }

        /// <summary>For screenshots: a plain page with a colored band and the file type (GlassDesk's own drawing).</summary>
        static Bitmap SampleFileIcon(string ext)
        {
            ext = (ext ?? "").TrimStart('.').ToUpperInvariant();
            Color c;
            switch (ext)
            {
                case "PDF": c = Color.FromArgb(232, 72, 72); break;
                case "PNG": case "JPG": c = Color.FromArgb(52, 170, 120); break;
                case "ZIP": c = Color.FromArgb(150, 110, 70); break;
                case "MP3": c = Color.FromArgb(230, 70, 150); break;
                case "DOCX": c = Color.FromArgb(50, 110, 230); break;
                case "EXE": c = Color.FromArgb(110, 110, 125); break;
                case "OTF": c = Color.FromArgb(120, 90, 220); break;
                default: c = Color.FromArgb(130, 140, 160); break;
            }
            var b = new Bitmap(96, 96, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                Gfx.Setup(g);
                var page = new RectangleF(18, 6, 60, 82);
                using (var sh = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillRectangle(sh, page.X + 1, page.Y + 2, page.Width, page.Height);
                using (var path = new GraphicsPath())
                {
                    float f = 16;
                    path.AddLine(page.X, page.Y, page.Right - f, page.Y); path.AddLine(page.Right - f, page.Y, page.Right, page.Y + f);
                    path.AddLine(page.Right, page.Y + f, page.Right, page.Bottom); path.AddLine(page.Right, page.Bottom, page.X, page.Bottom); path.CloseFigure();
                    using (var w = new LinearGradientBrush(page, Color.White, Color.FromArgb(232, 234, 240), 90f)) g.FillPath(w, path);
                    using (var pen = new Pen(Color.FromArgb(60, 0, 0, 0), 1f)) g.DrawPath(pen, path);
                    using (var fold = new SolidBrush(Color.FromArgb(214, 218, 228))) g.FillPolygon(fold, new[] { new PointF(page.Right - f, page.Y), new PointF(page.Right - f, page.Y + f), new PointF(page.Right, page.Y + f) });
                }
                using (var lb = new SolidBrush(Color.FromArgb(200, 205, 215))) for (int i = 0; i < 3; i++) g.FillRectangle(lb, page.X + 9, page.Y + 22 + i * 9, i == 2 ? 26 : 42, 3);
                var band = new RectangleF(page.X - 4, page.Y + 52, page.Width + 8, 22);
                using (var p = Gfx.Round(band, 5)) using (var bb = new SolidBrush(c)) g.FillPath(bb, p);
                using (var f = new Font("DejaVu Sans", ext.Length > 3 ? 9.5f : 11f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var tb = new SolidBrush(Color.White)) g.DrawString(ext, f, tb, band, Gfx.Center);
            }
            return b;
        }

        /// <summary>Lays the fan out above the dock icon (screen box) and sizes the window to it.</summary>
        public void Place(Rectangle iconBox, float dockIcon)
        {
            var scr = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.FromRectangle(iconBox).WorkingArea;
            S = Math.Max(44 * k, Math.Min(84 * k, dockIcon * 1.12f));
            pitch = S * 1.3f;
            float above = iconBox.Top - scr.Top - S * 1.2f;
            int rows = Math.Max(1, Math.Min(12, (int)(above / pitch) - 1));
            int n = Math.Min(rows, entries.Count);
            more = entries.Count - n;
            topText = Item.Kind == DockKind.Fence
                ? (more > 0 ? string.Format(Lang.L("{0} more…"), more) : Lang.L("Back to the desktop"))
                : (more > 0 ? Lang.L("Open in File Explorer") + "  ·  +" + more : Lang.L("Open in File Explorer"));
            if (entries.Count == 0) topText = Item.Kind == DockKind.Fence ? Lang.L("Back to the desktop") : Lang.L("Open in File Explorer");
            // curve toward the side with more room
            float bend = 0.0157f * pitch;
            float spread = bend * (n + 1) * (n + 1);
            curveLeft = iconBox.X + iconBox.Width / 2f + spread + S * 2 > scr.Right;
            var font = Gfx.F(app.Theme.FontName, 12.5f * k, FontStyle.Bold);
            float pillH = Math.Max(24 * k, S * 0.38f), maxPill = 330 * k;
            icons = new RectangleF[n]; pills = new RectangleF[n]; names = new string[n];
            float ax = iconBox.X + iconBox.Width / 2f, ay = iconBox.Top - S * 0.28f;
            using (var b = new Bitmap(1, 1)) using (var g = Graphics.FromImage(b))
            {
                for (int j = 0; j <= n; j++)
                {
                    float dx = bend * j * j * (curveLeft ? -1 : 1);
                    float cx = ax + dx, cy = ay - S / 2f - j * pitch;
                    if (j == n)
                    {
                        float d = S * 0.6f;
                        topBtn = new RectangleF(cx - d / 2, cy - d / 2 + S * 0.1f, d, d);
                        float tw = Math.Min(maxPill, g.MeasureString(topText, font).Width + pillH * 0.9f);
                        topPill = new RectangleF(topBtn.X - S * 0.16f - tw, topBtn.Y + (d - pillH) / 2f, tw, pillH);
                        break;
                    }
                    icons[j] = new RectangleF(cx - S / 2, cy - S / 2, S, S);
                    names[j] = entries[j].Name;
                    float w = Math.Min(maxPill, g.MeasureString(names[j], font).Width + pillH * 0.9f);
                    pills[j] = new RectangleF(icons[j].X - S * 0.14f - w, cy - pillH / 2, w, pillH);
                }
            }
            // the window: around all of it
            RectangleF all = RectangleF.Union(topPill, topBtn);
            for (int j = 0; j < n; j++) all = RectangleF.Union(all, RectangleF.Union(icons[j], pills[j]));
            all = RectangleF.Union(all, new RectangleF(ax - S / 2, ay - S / 2, S, S));
            var win = Rectangle.Round(RectangleF.Inflate(all, 14 * k, 14 * k));
            win.Height = Math.Max(win.Height, (int)(iconBox.Top - win.Top));
            if (win.X < scr.X) win.X = scr.X;
            Bounds = win;
            // to window coordinates
            for (int j = 0; j < n; j++) { icons[j].Offset(-win.X, -win.Y); pills[j].Offset(-win.X, -win.Y); }
            topPill.Offset(-win.X, -win.Y); topBtn.Offset(-win.X, -win.Y);
            anchor = new PointF(ax - win.X, iconBox.Top + iconBox.Height * 0.4f - win.Y);
        }

        public void Open()
        {
            openedAt = Environment.TickCount;
            if (!IsHandleCreated) CreateHandle();
            if (!app.Preview) { Show(); anim.Start(); }
            Draw();
        }
        public void CloseAnimated()
        {
            if (closingAt != 0 || IsDisposed) return;
            if (app.Preview || !Visible) { Close(); return; }
            closingAt = Environment.TickCount; if (closingAt == 0) closingAt = 1;
            anim.Start();
        }
        public bool Closing { get { return closingAt != 0; } }

        const int OpenMs = 230, CloseMs = 130, Stagger = 13, Each = 170;
        void Step()
        {
            if (IsDisposed) return;
            int now = Environment.TickCount;
            if (closingAt != 0 && now - closingAt >= CloseMs) { anim.Stop(); Close(); return; }
            if (closingAt == 0 && now - openedAt > OpenMs + Stagger * icons.Length + 40 && !dropping) anim.Stop();
            Draw();
        }

        /// <summary>How far row j has come out (0..1).</summary>
        float Out(int j)
        {
            if (app.Preview) return PreviewAt >= 0 ? Ease(Math.Max(0f, Math.Min(1f, (PreviewAt * (OpenMs + Stagger * icons.Length) - j * Stagger) / Each))) : 1f;
            int now = Environment.TickCount;
            if (closingAt != 0) { float t = Math.Min(1f, (now - closingAt) / (float)CloseMs); return 1f - t * t; }
            float u = Math.Max(0f, Math.Min(1f, (now - openedAt - j * Stagger) / (float)Each));
            return Ease(u);
        }
        static float Ease(float t) { return 1 - (float)Math.Pow(1 - t, 3); }

        public bool HitsMouse(Point screen)
        {
            var p = new Point(screen.X - Left, screen.Y - Top);
            return Hit(p) != -1 || dropping;
        }
        int Hit(Point p)
        {
            if (icons == null) return -1;
            var tp = RectangleF.Union(topPill, topBtn); tp.Inflate(4 * k, 4 * k);
            if (tp.Contains(p)) return TopRow;
            for (int j = 0; j < icons.Length; j++)
            {
                var r = RectangleF.Union(icons[j], pills[j]); r.Inflate(2 * k, pitch * 0.12f);
                if (r.Contains(p)) return j;
            }
            return -1;
        }

        // ================================================================ drawing
        void Draw()
        {
            if (IsDisposed || (!IsHandleCreated && !app.Preview)) return;
            var bmp = canvas.Ensure(Width, Height);
            using (var g = Graphics.FromImage(bmp)) { Gfx.Setup(g); g.Clear(Color.Transparent); Paint(g); }
            if (!app.Preview) canvas.Push(Handle, Left, Top, 255);
        }
        public Bitmap Render() { Draw(); return (Bitmap)canvas.Bmp.Clone(); }

        void Paint(Graphics g)
        {
            if (icons == null) return;
            var font = Gfx.F(app.Theme.FontName, 12.5f * k, FontStyle.Bold);
            var sf = new StringFormat(Gfx.Center) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            int n = icons.Length;
            for (int j = 0; j <= n; j++)
            {
                float o = Out(j);
                if (o <= 0.01f) continue;
                // each row flies out of the dock icon
                float sc = 0.35f + 0.65f * o;
                RectangleF ic = j < n ? icons[j] : topBtn, pl = j < n ? pills[j] : topPill;
                float cx = ic.X + ic.Width / 2, cy = ic.Y + ic.Height / 2;
                float px = anchor.X + (cx - anchor.X) * o, py = anchor.Y + (cy - anchor.Y) * o;
                var st = g.Save();
                g.TranslateTransform(px, py); g.ScaleTransform(sc, sc); g.TranslateTransform(-cx, -cy);
                int a = (int)(255 * Math.Min(1f, o * 1.4f));
                bool isHot = hot == (j < n ? j : TopRow);
                // the name on its pill
                Pill(g, pl, isHot, a);
                using (var b = new SolidBrush(Color.FromArgb(a, 255, 255, 255)))
                {
                    var tr = RectangleF.Inflate(pl, -pl.Height * 0.4f, 0);
                    g.DrawString(Fit(g, j < n ? names[j] : topText, font, tr.Width + 4 * k), font, b, tr, sf);
                }
                if (j < n)
                {
                    var e = entries[j];
                    // a soft shadow, then the icon (darker while you press it)
                    Gfx.Glow(g, new PointF(cx, ic.Bottom - ic.Height * 0.08f), ic.Width * 0.42f, Color.FromArgb(a / 5, 0, 0, 0));
                    float dim = pressIdx == j && isHot ? 0.62f : 1f;
                    using (var ia = new ImageAttributes())
                    {
                        ia.SetColorMatrix(new ColorMatrix { Matrix00 = dim, Matrix11 = dim, Matrix22 = dim, Matrix33 = a / 255f });
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        if (e.Icon != null) g.DrawImage(e.Icon, Rectangle.Round(ic), 0, 0, e.Icon.Width, e.Icon.Height, GraphicsUnit.Pixel, ia);
                        else using (var tmp = new Bitmap((int)ic.Width + 1, (int)ic.Height + 1, PixelFormat.Format32bppArgb))
                        {
                            using (var tg = Graphics.FromImage(tmp)) { Gfx.Setup(tg); DockTiles.Letter(tg, new RectangleF(0, 0, ic.Width, ic.Height), e.Dir ? "" : e.Name, e.Dir ? "folder" : null); }
                            g.DrawImage(tmp, Rectangle.Round(ic), 0, 0, tmp.Width - 1, tmp.Height - 1, GraphicsUnit.Pixel, ia);
                        }
                    }
                }
                else
                {
                    // the round arrow button
                    Pill(g, ic, isHot, a);
                    float m = ic.Width * 0.32f;
                    using (var pen = new Pen(Color.FromArgb(a, 255, 255, 255), Math.Max(1.6f, 2f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    {
                        if (Item.Kind == DockKind.Fence && more == 0)
                        {
                            // back to the desktop: an arrow going down-left into a corner
                            g.DrawLine(pen, ic.Right - m, ic.Y + m, ic.X + m, ic.Bottom - m);
                            g.DrawLines(pen, new[] { new PointF(ic.X + m, ic.Bottom - m - ic.Width * 0.22f), new PointF(ic.X + m, ic.Bottom - m), new PointF(ic.X + m + ic.Width * 0.22f, ic.Bottom - m) });
                        }
                        else
                        {
                            g.DrawLine(pen, ic.X + m, ic.Bottom - m, ic.Right - m, ic.Y + m);
                            g.DrawLines(pen, new[] { new PointF(ic.Right - m - ic.Width * 0.22f, ic.Y + m), new PointF(ic.Right - m, ic.Y + m), new PointF(ic.Right - m, ic.Y + m + ic.Width * 0.22f) });
                        }
                    }
                }
                g.Restore(st);
            }
            if (dropping)
            {
                var all = RectangleF.Union(topPill, topBtn);
                foreach (var r in icons) all = RectangleF.Union(all, r);
                using (var p = Gfx.Round(RectangleF.Inflate(all, 8 * k, 8 * k), 16 * k)) using (var pen = new Pen(Color.FromArgb(230, 10, 132, 255), 2.5f * k)) g.DrawPath(pen, p);
            }
        }

        /// <summary>The text, cut with "…" so it fits in w.</summary>
        internal static string Fit(Graphics g, string s, Font f, float w)
        {
            if (string.IsNullOrEmpty(s) || g.MeasureString(s, f).Width <= w) return s ?? "";
            int lo = 0, hi = s.Length;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (g.MeasureString(s.Substring(0, mid) + "…", f).Width <= w) lo = mid; else hi = mid - 1; }
            return s.Substring(0, Math.Max(1, lo)).TrimEnd() + "…";
        }

        /// <summary>The dark glass pill behind a name (blue while you point at it, like macOS).</summary>
        void Pill(Graphics g, RectangleF r, bool hotPill, int a)
        {
            float rad = Math.Min(r.Width, r.Height) / 2f;
            for (int i = 1; i <= 3; i++)
                using (var p = Gfx.Round(new RectangleF(r.X - i, r.Y - i + 1.2f * k, r.Width + 2 * i, r.Height + 2 * i), rad + i))
                using (var pen = new Pen(Color.FromArgb(a * (12 - i * 3) / 255, 0, 0, 0), 1.6f)) g.DrawPath(pen, p);
            Color fill = hotPill ? Color.FromArgb(a * 245 / 255, 10, 122, 245) : Color.FromArgb(a * 212 / 255, 34, 34, 38);
            Gfx.FillRound(g, fill, r, rad);
            using (var p = Gfx.Round(RectangleF.Inflate(r, -0.5f, -0.5f), Math.Max(1f, rad - 0.5f)))
            using (var lg = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Bottom + 1), Color.FromArgb(a * 60 / 255, 255, 255, 255), Color.FromArgb(a * 14 / 255, 255, 255, 255)))
            using (var pen = new Pen(lg, 1f)) g.DrawPath(pen, p);
        }

        // ================================================================ mouse
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (pressIdx >= 0 && (e.Button & MouseButtons.Left) != 0)
            {
                Size ds = SystemInformation.DragSize;
                if (Math.Abs(e.X - pressPt.X) > ds.Width || Math.Abs(e.Y - pressPt.Y) > ds.Height) { int i = pressIdx; pressIdx = -1; DragOut(i); return; }
            }
            int h = Hit(e.Location);
            if (h != hot) { hot = h; Draw(); }
            Cursor = h != -1 ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hot != -1) { hot = -1; Draw(); } }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { int h = Hit(e.Location); pressIdx = h >= 0 ? h : -1; pressPt = e.Location; Draw(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int h = Hit(e.Location); int was = pressIdx; pressIdx = -1;
            if (h == TopRow && e.Button == MouseButtons.Left) { TopAction(); return; }
            if (h < 0 || h >= entries.Count) { Draw(); return; }
            var en = entries[h];
            if (e.Button == MouseButtons.Right) { EntryMenu(en); return; }
            if (e.Button != MouseButtons.Left || was != h) { Draw(); return; }
            OpenPath(en.Path);
            dock.ClosePopups();
        }

        void TopAction()
        {
            if (Item.Kind == DockKind.Fence)
            {
                if (more > 0) { dock.ClosePopups(); dock.OpenGrid(Item); return; }
                dock.ClosePopups(); dock.RemoveItem(Item, false);
                return;
            }
            try { Process.Start("explorer.exe", "\"" + Item.Path + "\""); } catch { }
            dock.ClosePopups();
        }

        static void OpenPath(string path)
        {
            try
            {
                if (path == DesktopItem.RecycleBinPath) Process.Start("explorer.exe", "shell:RecycleBinFolder");
                else Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex) { MessageBox.Show(string.Format(Lang.L("Could not open \"{0}\"."), Path.GetFileName(path)) + "\n\n" + ex.Message, "GlassDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        bool menuOpen;
        public bool MenuOpen { get { return menuOpen; } }
        void EntryMenu(Entry en)
        {
            var m = app.NewMenu();
            menuOpen = true;
            m.Closed += delegate { menuOpen = false; };
            m.Items.Add(Lang.L("Open"), null, delegate { OpenPath(en.Path); dock.ClosePopups(); });
            if (en.Path != DesktopItem.RecycleBinPath)
            {
                m.Items.Add(Lang.L("Show in File Explorer"), null, delegate { try { Process.Start("explorer.exe", "/select,\"" + en.Path + "\""); } catch { } dock.ClosePopups(); });
                m.Items.Add(Lang.L("Delete (Recycle Bin)"), null, delegate { dock.ClosePopups(); dock.RecycleWithConfirm(new[] { en.Path }); });
            }
            m.Show(Cursor.Position);
        }

        /// <summary>Drag a file out of the fan into any app or folder.</summary>
        void DragOut(int i)
        {
            if (i < 0 || i >= entries.Count) return;
            var en = entries[i];
            if (en.Path == DesktopItem.RecycleBinPath) return;
            var data = new DataObject();
            var files = new System.Collections.Specialized.StringCollection(); files.Add(en.Path);
            data.SetFileDropList(files);
            data.SetData(FenceWindow.ItemFormat, en.Path);
            try { DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); } catch (Exception ex) { Program.Log(ex); }
            app.RescanSoon();
            dock.ClosePopups();
        }

        // files dropped onto the fan go into the folder or fence
        protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); Over(e); }
        protected override void OnDragOver(DragEventArgs e) { base.OnDragOver(e); Over(e); }
        protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); dropping = false; Draw(); }
        void Over(DragEventArgs e)
        {
            bool ok = e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop);
            e.Effect = ok ? ((e.KeyState & 8) != 0 ? DragDropEffects.Copy : DragDropEffects.Move) & e.AllowedEffect : DragDropEffects.None;
            if (ok && e.Effect == DragDropEffects.None) e.Effect = e.AllowedEffect & DragDropEffects.Copy;
            if (dropping != ok) { dropping = ok; Draw(); }
        }
        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            dropping = false; Draw();
            string[] files = null;
            try { files = e.Data.GetData(DataFormats.FileDrop) as string[]; } catch { }
            if (files == null || files.Length == 0) return;
            bool copy = (e.KeyState & 8) != 0;
            e.Effect = DragDropEffects.Copy;
            string[] list = (string[])files.Clone();
            BeginInvoke(new Action(delegate { dock.DropFiles(Item, null, false, list, copy); dock.ClosePopups(); }));
        }
    }
}
