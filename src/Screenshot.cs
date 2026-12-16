// GlassDesk 3.3 - screenshots the Mac way:
//  - Whole screen, a window, or an area you drag (Space switches between area and window, Esc cancels)
//  - A glass toolbar with the three choices, where to save, and a 5 or 10 second timer
//  - Saved as "Screenshot 2026-12-16 at 16.47.12.png" (on the Desktop by default); hold Ctrl to copy it instead
//  - A small picture of it floats at the bottom right for a few seconds: click to open, right-click for more
// Optional keys Ctrl + Shift + 3 / 4 / 5 (off by default, because some apps such as Excel use them).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace GlassDesk
{
    internal static class Screenshots
    {
        static ShotOverlay open;

        /// <summary>mode: screen (right away), area, window, toolbar.</summary>
        public static void Start(App app, string mode)
        {
            if (open != null && !open.IsDisposed) { open.Activate(); return; }
            if (mode == "screen" && !app.Preview)
            {
                // give a menu or Spotlight a moment to fade away first
                var t = new Timer { Interval = 180 };
                t.Tick += delegate { t.Stop(); t.Dispose(); var r = Screen.FromPoint(Cursor.Position).Bounds; using (var b = Grab(r)) Done(app, b, Control.ModifierKeys.HasFlag(Keys.Control)); };
                t.Start();
                return;
            }
            var wait = new Timer { Interval = app.Preview ? 1 : 180 };
            wait.Tick += delegate { wait.Stop(); wait.Dispose(); open = new ShotOverlay(app, mode); if (!app.Preview) open.Show(); };
            wait.Start();
        }

        public static Bitmap Grab(Rectangle r)
        {
            var b = new Bitmap(Math.Max(1, r.Width), Math.Max(1, r.Height), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size, CopyPixelOperation.SourceCopy);
            return b;
        }

        public static string FolderPath(App app)
        {
            switch (app.Settings.ShotSave)
            {
                case "documents": return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                case "pictures": { string p = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures); string s = Path.Combine(p, "Screenshots"); return Directory.Exists(s) ? s : p; }
                default: return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            }
        }

        /// <summary>Saves (or copies) the picture and shows the floating thumbnail.</summary>
        public static void Done(App app, Bitmap shot, bool toClipboard)
        {
            if (shot == null) return;
            string file = null;
            try
            {
                if (toClipboard || app.Settings.ShotSave == "clipboard") Clipboard.SetImage(shot);
                else
                {
                    string dir = FolderPath(app);
                    Directory.CreateDirectory(dir);
                    DateTime now = DateTime.Now;
                    string name = string.Format(Lang.L("Screenshot {0} at {1}"), now.ToString("yyyy-MM-dd"), now.ToString("HH.mm.ss"));
                    file = Path.Combine(dir, name + ".png");
                    for (int i = 2; File.Exists(file); i++) file = Path.Combine(dir, name + " (" + i + ").png");
                    shot.Save(file, ImageFormat.Png);
                }
            }
            catch (Exception ex) { Program.Log(ex); MessageBox.Show(Lang.L("Could not save the screenshot.") + "\n\n" + ex.Message, "GlassDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (app.Settings.ShotThumb) new ShotThumb(app, shot, file).Appear();
        }
    }

    // =====================================================================================================
    /// <summary>The frozen screen you pick from: drag an area, click a window, or use the toolbar.</summary>
    internal class ShotOverlay : Form
    {
        readonly App app; readonly float k;
        readonly Rectangle virt;            // all screens together, in screen coordinates
        readonly Bitmap frozen, dim;
        string mode;                        // area | window | screen
        readonly bool toolbar;
        Point dragFrom; bool dragging; Rectangle sel = Rectangle.Empty;   // in form coordinates
        Rectangle hoverWin = Rectangle.Empty;
        List<Rectangle> wins;
        int hotBtn = -1;
        bool optionsOpen;

        public ShotOverlay(App app, string mode)
        {
            this.app = app; k = app.DpiScale;
            this.mode = mode == "toolbar" ? "area" : mode; toolbar = mode == "toolbar";
            virt = app.Preview ? new Rectangle(0, 0, 1920, 1080) : SystemInformation.VirtualScreen;
            if (app.Preview) { frozen = new Bitmap(virt.Width, virt.Height); using (var g = Graphics.FromImage(frozen)) g.DrawImage(Backdrop.For(virt, -1), Point.Empty); }
            else frozen = Screenshots.Grab(virt);
            dim = new Bitmap(frozen.Width, frozen.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(dim)) { g.DrawImageUnscaled(frozen, 0, 0); using (var b = new SolidBrush(Color.FromArgb(95, 8, 10, 20))) g.FillRectangle(b, 0, 0, dim.Width, dim.Height); }
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; KeyPreview = true;
            Bounds = virt; Text = Lang.L("Screenshot");
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = this.mode == "window" ? Cursors.Hand : Cursors.Cross;
            Shown += delegate { Activate(); DockNative.Activate(Handle); };
        }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80; return cp; } }   // TOOLWINDOW: not in Alt+Tab
        protected override void OnFormClosed(FormClosedEventArgs e) { frozen.Dispose(); dim.Dispose(); base.OnFormClosed(e); }

        // ---------------------------------------------------------------- toolbar
        static readonly string[] Btns = { "screen", "window", "area", "options", "capture", "close" };
        Rectangle Home { get { var s = app.Preview ? virt : Screen.FromPoint(Cursor.Position).Bounds; s.Offset(-virt.X, -virt.Y); return s; } }
        RectangleF BarRect { get { var h = Home; float w = 560 * k, bh = 58 * k; return new RectangleF(h.X + (h.Width - w) / 2, h.Bottom - bh - 70 * k, w, bh); } }
        RectangleF BtnRect(int i)
        {
            var b = BarRect; float s = 44 * k, y = b.Y + (b.Height - s) / 2;
            switch (i)
            {
                case 0: return new RectangleF(b.X + 12 * k, y, s, s);
                case 1: return new RectangleF(b.X + 12 * k + (s + 6 * k), y, s, s);
                case 2: return new RectangleF(b.X + 12 * k + 2 * (s + 6 * k), y, s, s);
                case 3: return new RectangleF(b.X + 12 * k + 3 * (s + 6 * k) + 18 * k, y, 120 * k, s);
                case 4: return new RectangleF(b.Right - 12 * k - s - 8 * k - 120 * k, y, 120 * k, s);
                default: return new RectangleF(b.Right - 12 * k - s, y, s, s);
            }
        }
        RectangleF OptRect { get { var o = BtnRect(3); return new RectangleF(o.X - 20 * k, BarRect.Y - 8 * k - 228 * k, 240 * k, 228 * k); } }
        readonly string[][] Opts =
        {
            new[] { "save", "desktop", "Desktop" }, new[] { "save", "documents", "Documents" }, new[] { "save", "pictures", "Pictures" }, new[] { "save", "clipboard", "Clipboard" },
            new[] { "timer", "0", "No timer" }, new[] { "timer", "5", "5 seconds" }, new[] { "timer", "10", "10 seconds" },
        };
        RectangleF OptRow(int i) { var r = OptRect; return new RectangleF(r.X + 8 * k, r.Y + 10 * k + i * 30 * k + (i >= 4 ? 6 * k : 0), r.Width - 16 * k, 28 * k); }

        // ---------------------------------------------------------------- picking
        List<Rectangle> Windows()
        {
            if (wins != null) return wins;
            wins = new List<Rectangle>();
            if (app.Preview) { wins.Add(new Rectangle(420, 180, 1080, 640)); return wins; }
            foreach (var h in DockNative.AppWindows())
            {
                if (DockNative.IsIconic(h) || h == Handle) continue;
                var r = DockNative.Bounds(h);
                if (r.Width < 20 || r.Height < 20) continue;
                r.Offset(-virt.X, -virt.Y);
                wins.Add(r);
            }
            return wins;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (toolbar && OverUi(e.Location)) return;
            if (mode == "area") { dragFrom = e.Location; dragging = true; sel = new Rectangle(e.Location, Size.Empty); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hb = -1;
            if (toolbar) for (int i = 0; i < Btns.Length; i++) if (BtnRect(i).Contains(e.Location)) hb = i;
            if (toolbar && optionsOpen) for (int i = 0; i < Opts.Length; i++) if (OptRow(i).Contains(e.Location)) hb = 100 + i;
            if (hb != hotBtn) { hotBtn = hb; Invalidate(); }
            if (dragging)
            {
                sel = Rectangle.FromLTRB(Math.Min(dragFrom.X, e.X), Math.Min(dragFrom.Y, e.Y), Math.Max(dragFrom.X, e.X), Math.Max(dragFrom.Y, e.Y));
                Invalidate();
            }
            else if (mode == "window")
            {
                var w = Rectangle.Empty;
                foreach (var r in Windows()) if (r.Contains(e.Location)) { w = r; break; }
                if (w != hoverWin) { hoverWin = w; Invalidate(); }
            }
            Cursor = toolbar && OverUi(e.Location) ? Cursors.Default : mode == "window" ? Cursors.Hand : mode == "screen" ? Cursors.Default : Cursors.Cross;
        }
        bool OverUi(Point p) { return BarRect.Contains(p) || (optionsOpen && OptRect.Contains(p)); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right) { Close(); return; }
            if (toolbar && OverUi(e.Location) && !dragging) { Click2(e.Location); return; }
            if (dragging)
            {
                dragging = false;
                if (sel.Width < 4 || sel.Height < 4) { sel = Rectangle.Empty; Invalidate(); return; }
                if (!toolbar) Capture2(sel);
                else Invalidate();   // with the toolbar: adjust, then press Capture or Enter
                return;
            }
            if (mode == "window" && !hoverWin.IsEmpty) Capture2(hoverWin);
            else if (mode == "screen") Capture2(Home);
        }

        void Click2(Point p)
        {
            if (optionsOpen)
                for (int i = 0; i < Opts.Length; i++)
                    if (OptRow(i).Contains(p))
                    {
                        if (Opts[i][0] == "save") app.Settings.ShotSave = Opts[i][1]; else app.Settings.ShotTimer = int.Parse(Opts[i][1]);
                        app.Settings.Save(); optionsOpen = false; Invalidate(); return;
                    }
            for (int i = 0; i < Btns.Length; i++)
            {
                if (!BtnRect(i).Contains(p)) continue;
                switch (Btns[i])
                {
                    case "screen": case "window": case "area": mode = Btns[i]; sel = Rectangle.Empty; hoverWin = Rectangle.Empty; optionsOpen = false; break;
                    case "options": optionsOpen = !optionsOpen; break;
                    case "capture": if (mode == "screen") Capture2(Home); else if (mode == "area" && !sel.IsEmpty) Capture2(sel); break;
                    case "close": Close(); return;
                }
                Invalidate();
                return;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { if (optionsOpen) { optionsOpen = false; Invalidate(); } else Close(); }
            else if (e.KeyCode == Keys.Space) { mode = mode == "window" ? "area" : "window"; sel = Rectangle.Empty; hoverWin = Rectangle.Empty; dragging = false; OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, PointToClient(Cursor.Position).X, PointToClient(Cursor.Position).Y, 0)); Invalidate(); }
            else if (e.KeyCode == Keys.Enter) { if (mode == "screen") Capture2(Home); else if (!sel.IsEmpty) Capture2(sel); }
        }

        /// <summary>r is in form coordinates.</summary>
        void Capture2(Rectangle r)
        {
            r.Intersect(new Rectangle(0, 0, frozen.Width, frozen.Height));
            if (r.Width < 2 || r.Height < 2) return;
            bool clip = ModifierKeys.HasFlag(Keys.Control);
            int delay = toolbar ? app.Settings.ShotTimer : 0;
            Hide();
            if (delay > 0 && !app.Preview)
            {
                // a timer: take a fresh picture of the same place when the countdown ends
                var screenR = new Rectangle(r.X + virt.X, r.Y + virt.Y, r.Width, r.Height);
                new ShotCountdown(app, delay, delegate { using (var b = Screenshots.Grab(screenR)) Screenshots.Done(app, b, clip); }).Show();
                Close();
                return;
            }
            using (var b = frozen.Clone(r, PixelFormat.Format32bppArgb)) Screenshots.Done(app, b, clip);
            Close();
        }

        // ---------------------------------------------------------------- drawing
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { Paint2(e.Graphics); }
        void Paint2(Graphics g)
        {
            g.DrawImageUnscaled(dim, 0, 0);
            Gfx.Setup(g);
            var accent = Color.FromArgb(255, 124, 156, 255);
            Rectangle clear = Rectangle.Empty;
            if (mode == "area" && !sel.IsEmpty) clear = sel;
            else if (mode == "window" && !hoverWin.IsEmpty) clear = hoverWin;
            else if (mode == "screen" && toolbar) clear = Home;
            if (!clear.IsEmpty)
            {
                g.DrawImage(frozen, clear, clear, GraphicsUnit.Pixel);
                if (mode == "window") using (var b = new SolidBrush(Color.FromArgb(50, accent))) g.FillRectangle(b, clear);
                using (var pen = new Pen(mode == "area" ? Color.White : accent, (mode == "area" ? 1.2f : 3f) * k)) g.DrawRectangle(pen, clear);
                if (mode == "area")
                {
                    // the size, like the Mac shows next to the crosshair
                    string sz = sel.Width + " × " + sel.Height;
                    var f = Gfx.F("Segoe UI", 11 * k, FontStyle.Bold);
                    var m = g.MeasureString(sz, f);
                    var lr = new RectangleF(Math.Min(sel.Right + 8 * k, Width - m.Width - 20 * k), Math.Min(sel.Bottom + 8 * k, Height - 30 * k), m.Width + 14 * k, 24 * k);
                    Gfx.FillRound(g, Color.FromArgb(200, 20, 22, 30), lr, 12 * k);
                    using (var b = new SolidBrush(Color.White)) g.DrawString(sz, f, b, lr, Gfx.Center);
                }
            }
            // a hint at the top of the screen you're on
            if (!toolbar || sel.IsEmpty)
            {
                string hint = mode == "window" ? Lang.L("Click a window · Space: drag an area instead · Esc: cancel")
                            : mode == "screen" ? Lang.L("Click Capture, or press Enter · Esc: cancel")
                            : Lang.L("Drag over what you want · Space: pick a window · hold Ctrl to copy · Esc: cancel");
                var f = Gfx.F("Segoe UI", 12 * k, FontStyle.Regular);
                var m = g.MeasureString(hint, f);
                var h = Home;
                var hr = new RectangleF(h.X + (h.Width - m.Width) / 2 - 18 * k, h.Y + 60 * k, m.Width + 36 * k, 34 * k);
                Gfx.FillRound(g, Color.FromArgb(190, 20, 22, 30), hr, 17 * k);
                using (var b = new SolidBrush(Color.White)) g.DrawString(hint, f, b, hr, Gfx.Center);
            }
            if (toolbar) PaintBar(g, accent);
        }

        void PaintBar(Graphics g, Color accent)
        {
            var b = BarRect;
            using (var p = Gfx.Round(b, 18 * k))
            {
                using (var br = new SolidBrush(Color.FromArgb(225, 28, 30, 40))) g.FillPath(br, p);
                using (var pen = new Pen(Color.FromArgb(60, 255, 255, 255), 1f)) g.DrawPath(pen, p);
            }
            var white = Color.White;
            for (int i = 0; i < Btns.Length; i++)
            {
                var r = BtnRect(i);
                bool on = Btns[i] == mode || (Btns[i] == "options" && optionsOpen);
                if (Btns[i] == "capture")
                {
                    bool can = mode == "screen" || (mode == "area" && !sel.IsEmpty);
                    using (var p = Gfx.Round(r, r.Height / 2)) using (var br = new SolidBrush(can ? (hotBtn == i ? Color.FromArgb(255, 146, 174, 255) : accent) : Color.FromArgb(50, 255, 255, 255))) g.FillPath(br, p);
                    using (var br = new SolidBrush(can ? white : Color.FromArgb(140, 255, 255, 255))) g.DrawString(mode == "window" ? Lang.L("Click a window") : Lang.L("Capture"), Gfx.F("Segoe UI", 11.5f * k, FontStyle.Bold), br, r, Gfx.Center);
                    continue;
                }
                if (on || hotBtn == i) Gfx.FillRound(g, Color.FromArgb(on ? 70 : 35, 255, 255, 255), r, 12 * k);
                if (Btns[i] == "options")
                {
                    string t = Lang.L("Options") + "  ▴";
                    using (var br = new SolidBrush(white)) g.DrawString(t, Gfx.F("Segoe UI", 11.5f * k, FontStyle.Regular), br, r, Gfx.Center);
                    continue;
                }
                Icon2(g, Btns[i], r, white);
            }
            // the separators
            using (var pen = new Pen(Color.FromArgb(60, 255, 255, 255), 1f))
            {
                float x1 = BtnRect(2).Right + 9 * k, x2 = BtnRect(4).X - 9 * k;
                g.DrawLine(pen, x1, b.Y + 14 * k, x1, b.Bottom - 14 * k); g.DrawLine(pen, x2, b.Y + 14 * k, x2, b.Bottom - 14 * k);
            }
            if (!optionsOpen) return;
            var o = OptRect;
            using (var p = Gfx.Round(o, 14 * k)) { using (var br = new SolidBrush(Color.FromArgb(235, 28, 30, 40))) g.FillPath(br, p); using (var pen = new Pen(Color.FromArgb(60, 255, 255, 255), 1f)) g.DrawPath(pen, p); }
            var f = Gfx.F("Segoe UI", 11 * k, FontStyle.Regular);
            for (int i = 0; i < Opts.Length; i++)
            {
                var r = OptRow(i);
                if (hotBtn == 100 + i) Gfx.FillRound(g, Color.FromArgb(255, accent), r, 7 * k);
                bool chk = Opts[i][0] == "save" ? app.Settings.ShotSave == Opts[i][1] : app.Settings.ShotTimer.ToString() == Opts[i][1];
                string label = (i == 0 ? Lang.L("Save to") + ": " : i == 4 ? Lang.L("Timer") + ": " : "") + Lang.L(Opts[i][2]);
                using (var br = new SolidBrush(white)) g.DrawString((chk ? "✓  " : "     ") + label, f, br, new RectangleF(r.X + 8 * k, r.Y, r.Width - 8 * k, r.Height), new StringFormat(Gfx.Left));
            }
        }

        /// <summary>Line drawings: a full screen, a window, a dashed area, and a close cross.</summary>
        void Icon2(Graphics g, string what, RectangleF r, Color c)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = r.Width * 0.26f;
            using (var pen = new Pen(c, 1.8f * k) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                switch (what)
                {
                    case "screen":
                        using (var p = Gfx.Round(new RectangleF(cx - s * 1.2f, cy - s * 0.85f, s * 2.4f, s * 1.6f), 2.5f * k)) g.DrawPath(pen, p);
                        g.DrawLine(pen, cx - s * 0.45f, cy + s * 1.05f, cx + s * 0.45f, cy + s * 1.05f); break;
                    case "window":
                        using (var p = Gfx.Round(new RectangleF(cx - s * 1.15f, cy - s * 0.85f, s * 2.3f, s * 1.7f), 3f * k)) g.DrawPath(pen, p);
                        g.DrawLine(pen, cx - s * 1.15f, cy - s * 0.4f, cx + s * 1.15f, cy - s * 0.4f); break;
                    case "area":
                        pen.DashStyle = DashStyle.Dash;
                        g.DrawRectangle(pen, cx - s * 1.1f, cy - s * 0.8f, s * 2.2f, s * 1.6f); break;
                    case "close":
                        g.DrawLine(pen, cx - s * 0.6f, cy - s * 0.6f, cx + s * 0.6f, cy + s * 0.6f); g.DrawLine(pen, cx + s * 0.6f, cy - s * 0.6f, cx - s * 0.6f, cy + s * 0.6f); break;
                }
        }

        /// <summary>For screenshots of GlassDesk itself.</summary>
        public Bitmap Render(Rectangle sample)
        {
            sel = sample;
            var b = new Bitmap(Width, Height);
            using (var g = Graphics.FromImage(b)) Paint2(g);
            return b;
        }
        public void SampleOptions() { optionsOpen = true; }
    }

    /// <summary>The 5 or 10 second countdown, as a small glass circle in the middle of the screen.</summary>
    internal class ShotCountdown : Form
    {
        int left; readonly Timer t; readonly Action then; readonly float k;
        public ShotCountdown(App app, int seconds, Action then)
        {
            left = seconds; this.then = then; k = app.DpiScale;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            var s = Screen.FromPoint(Cursor.Position).Bounds; int d = (int)(120 * k);
            Bounds = new Rectangle(s.X + (s.Width - d) / 2, s.Y + (s.Height - d) / 2, d, d);
            BackColor = Color.FromArgb(28, 30, 40); Opacity = 0.9;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            using (var p = new GraphicsPath()) { p.AddEllipse(0, 0, d, d); Region = new Region(p); }
            t = new Timer { Interval = 1000 };
            t.Tick += delegate
            {
                left--;
                if (left > 0) { Invalidate(); return; }
                t.Stop(); Hide();
                var go = new Timer { Interval = 150 };   // let the circle disappear before the picture is taken
                go.Tick += delegate { go.Stop(); go.Dispose(); try { then(); } catch (Exception ex) { Program.Log(ex); } Close(); };
                go.Start();
            };
            Shown += delegate { t.Start(); };
            FormClosed += delegate { t.Dispose(); };
        }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x20 | 0x08000000; return cp; } }   // tool window, click-through, never active
        protected override void OnPaint(PaintEventArgs e)
        {
            Gfx.Setup(e.Graphics);
            using (var b = new SolidBrush(Color.White)) e.Graphics.DrawString(left.ToString(), Gfx.F("Segoe UI", 40 * k, FontStyle.Bold), b, new RectangleF(0, 0, Width, Height), Gfx.Center);
        }
    }

    // =====================================================================================================
    /// <summary>The little picture that floats at the bottom right after a screenshot.</summary>
    internal class ShotThumb : Form
    {
        readonly App app; readonly float k;
        readonly Bitmap pic; readonly string file;
        readonly Timer life, slide;
        int born; bool hover; int targetX;

        public ShotThumb(App app, Bitmap shot, string file)
        {
            this.app = app; k = app.DpiScale; this.file = file;
            int w = (int)(220 * k), h = (int)Math.Max(60 * k, Math.Min(220 * k, w * (double)shot.Height / Math.Max(1, shot.Width)));
            pic = new Bitmap(w, h);
            using (var g = Graphics.FromImage(pic)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; Rectangle src = Fit(shot.Size, w, h); g.DrawImage(shot, new Rectangle(0, 0, w, h), src, GraphicsUnit.Pixel); }
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            var wa = app.Preview ? new Rectangle(0, 0, 1920, 1040) : Screen.FromPoint(Cursor.Position).WorkingArea;
            int pad = (int)(8 * k);
            Size = new Size(w + 2 * pad, h + 2 * pad);
            targetX = wa.Right - Width - (int)(20 * k);
            Location = new Point(wa.Right, wa.Bottom - Height - (int)(20 * k));
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Color.FromArgb(240, 240, 244);
            using (var p = Gfx.Round(new RectangleF(0, 0, Width, Height), 12 * k)) Region = new Region(p);
            Cursor = Cursors.Hand;
            life = new Timer { Interval = 250 };
            life.Tick += delegate { if (!hover && Environment.TickCount - born > 5500) { life.Stop(); slideOut = true; slide.Start(); } };
            slide = new Timer { Interval = 15 };
            slide.Tick += delegate
            {
                int goal = slideOut ? (app.Preview ? targetX : Screen.FromHandle(Handle).WorkingArea.Right + 4) : targetX;
                int nx = Left + (int)Math.Round((goal - Left) * 0.25);
                if (Math.Abs(goal - nx) <= 2) nx = goal;
                Left = nx;
                if (nx == goal) { slide.Stop(); if (slideOut) Close(); }
            };
            FormClosed += delegate { life.Dispose(); slide.Dispose(); pic.Dispose(); };
            MouseEnter += delegate { hover = true; };
            MouseLeave += delegate { hover = false; born = Environment.TickCount - 3000; };
        }
        bool slideOut;
        static Rectangle Fit(Size s, int w, int h)
        {
            double want = (double)w / h, have = (double)s.Width / s.Height;
            if (have > want) { int cw = (int)(s.Height * want); return new Rectangle((s.Width - cw) / 2, 0, cw, s.Height); }
            int ch = (int)(s.Width / want); return new Rectangle(0, (s.Height - ch) / 2, s.Width, ch);
        }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x08000000; return cp; } }   // tool window, never takes focus
        protected override bool ShowWithoutActivation { get { return true; } }

        public void Appear() { born = Environment.TickCount; if (app.Preview) { Left = targetX; return; } Show(); life.Start(); slide.Start(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Gfx.Setup(g);
            int pad = (int)(8 * k);
            using (var p = Gfx.Round(new RectangleF(pad, pad, pic.Width, pic.Height), 6 * k)) { var st = g.Save(); g.SetClip(p); g.DrawImageUnscaled(pic, pad, pad); g.Restore(st); }
            if (file == null)
                using (var b = new SolidBrush(Color.FromArgb(200, 20, 22, 30)))
                {
                    var r = new RectangleF(pad + 6 * k, Height - pad - 28 * k, 112 * k, 22 * k);
                    using (var p = Gfx.Round(r, 11 * k)) g.FillPath(b, p);
                    using (var w = new SolidBrush(Color.White)) g.DrawString(Lang.L("Copied"), Gfx.F("Segoe UI", 9.5f * k, FontStyle.Bold), w, r, Gfx.Center);
                }
        }
        public Bitmap Render() { var b = new Bitmap(Width, Height); using (var g = Graphics.FromImage(b)) { g.Clear(BackColor); OnPaint(new PaintEventArgs(g, ClientRectangle)); } return b; }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) { if (file != null) MacUI.Start(file); Close(); return; }
            if (e.Button != MouseButtons.Right) return;
            hover = true;
            var m = app.NewMenu();
            if (file != null)
            {
                m.Items.Add(Lang.L("Open"), null, delegate { MacUI.Start(file); Close(); });
                m.Items.Add(Lang.L("Quick Look"), null, delegate { QuickLookForm.Show(app, file); Close(); });
                m.Items.Add(Lang.L("Show in File Explorer"), null, delegate { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + file + "\""); } catch { } Close(); });
                m.Items.Add(Lang.L("Copy"), null, delegate { try { using (var b = new Bitmap(file)) Clipboard.SetImage(b); } catch { } Close(); });
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(Lang.L("Delete"), null, delegate { try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); } catch { } Close(); });
            }
            else m.Items.Add(Lang.L("Close"), null, delegate { Close(); });
            m.Closed += delegate { hover = false; born = Environment.TickCount - 3000; };
            m.Show(this, e.Location);
        }
    }
}
