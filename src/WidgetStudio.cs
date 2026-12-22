// GlassDesk 3.4 - Widget Studio: make your own widgets by dragging blocks onto a glass panel.
//
// Left: the blocks. Middle: your widget on your wallpaper, exactly as big as it will be. Right: the selected block's
// settings (or the widget's, when nothing is selected). Moving snaps to the edges and middles of the widget and of
// the other blocks. Ctrl+Z / Ctrl+Y undo and redo, Ctrl+D duplicates, Delete removes, the arrow keys nudge.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace GlassDesk
{
    internal class WidgetStudio : GlassForm
    {
        WDesign doc;
        string savedText;
        bool isNew = true;
        WBlock sel, hover;
        readonly List<string> undo = new List<string>(), redo = new List<string>();

        // layout
        RectangleF header, palette, canvas, props;
        RectangleF wArea;     // where the widget is drawn
        float cs = 1f;        // screen pixels per design unit

        // controls drawn by hand: each frame lists what can be clicked
        class Hit { public RectangleF R; public Action Click; public Action<int> Wheel; public Cursor Cur; }
        readonly List<Hit> hits = new List<Hit>();
        Point mouse = new Point(-1, -1);

        // dragging
        enum Drag { None, Move, Resize, WidgetResize, Palette, Window }
        Drag drag;
        int corner;                      // 0 TL, 1 TR, 2 BR, 3 BL
        PointF dragStart; RectangleF startRect; bool dragSnapped; Point winFrom;
        string palKind; Point palFrom; bool palMoved;
        readonly List<float> guideX = new List<float>(), guideY = new List<float>();
        float propScroll, propContentH;

        readonly TextBox editor;
        Action<string> editCommit;
        readonly Timer tick;
        int ticks;

        public WidgetStudio(App app) : base(app)
        {
            Text = Lang.L("Widget Studio");
            ShowInTaskbar = true;
            if (app.AppIcon != null) Icon = app.AppIcon;
            int w = (int)(1180 * k), h = (int)(760 * k);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            w = Math.Min(w, wa.Width - 20); h = Math.Min(h, wa.Height - 20);
            Size = new Size(w, h);
            Location = new Point(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2);
            editor = new TextBox { BorderStyle = BorderStyle.None, Visible = false, BackColor = P.Card, ForeColor = P.Text, Font = Gfx.F(T.FontName, 13 * k, FontStyle.Regular) };
            editor.KeyDown += EditorKey;
            editor.Leave += delegate { CommitEdit(); };
            Controls.Add(editor);
            New(MyWidgets.Template("blank"));
            tick = new Timer { Interval = 1000 };
            tick.Tick += delegate { Tick(); };
            tick.Start();
            AllowDrop = true;
            DragEnter += delegate(object s, DragEventArgs e) { e.Effect = FilesIn(e).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None; };
            DragDrop += delegate(object s, DragEventArgs e) { DropFiles(FilesIn(e), PointToClient(new Point(e.X, e.Y))); };
        }

        protected override void Dispose(bool disposing) { if (disposing) tick.Dispose(); base.Dispose(disposing); }

        void Tick()
        {
            ticks++;
            if (doc.UsesStats && ticks % 2 == 0 && !app.Paused) app.Stats.Sample();
            if (doc.Uses("music") && app.MusicW != null) app.MusicW.Listen();
            if (doc.Uses("weather") && app.WeatherW != null && !app.Preview) app.WeatherW.Wake();
            if (drag == Drag.None) Invalidate(Rectangle.Round(canvas));
        }

        // ================================================================ documents
        void New(WDesign d)
        {
            CommitEdit();
            doc = d; sel = null; isNew = true;
            savedText = null;
            undo.Clear(); redo.Clear();
            Invalidate();
        }

        public void OpenDesign(string id)
        {
            if (!AskSave()) return;
            foreach (var d in app.MyDesigns())
                if (d.Id == id)
                {
                    if (d.IsCode) { app.OpenCode(id); return; }
                    New(d.Clone());
                    isNew = false;
                    savedText = doc.Serialize();
                    return;
                }
        }

        public void LoadForTest(WDesign d) { New(d); }
        public int SelectedIndex { get { return sel != null ? doc.Blocks.IndexOf(sel) : -1; } }
        public string CanvasInfo { get { Layout2(); return wArea.X + "," + wArea.Y + "," + cs.ToString(CultureInfo.InvariantCulture); } }
        /// <summary>The open widget, for screenshots and tests.</summary>
        public WDesign Doc { get { return doc; } }
        public void Select(int i) { sel = i >= 0 && i < doc.Blocks.Count ? doc.Blocks[i] : null; Invalidate(); }

        bool Dirty { get { return savedText == null ? doc.Blocks.Count > 0 && undo.Count > 0 : doc.Serialize() != savedText; } }

        /// <summary>Before closing or opening another: offers to save. False = stay.</summary>
        bool AskSave()
        {
            CommitEdit();
            if (app.Preview) return true;
            if (!Dirty) return true;
            var r = MessageBox.Show(string.Format(Lang.L("Save the changes to “{0}”?"), doc.Name), Lang.L("Widget Studio"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return false;
            if (r == DialogResult.Yes) Save(false);
            return true;
        }

        void Save(bool show)
        {
            CommitEdit();
            try
            {
                app.PutOnDesktop(doc.Clone(), show || !isNew && app.IsOnDesktop(doc.Id));
                savedText = doc.Serialize();
                isNew = false;
                Toast(show ? Lang.L("It's on your desktop") : Lang.L("Saved"));
            }
            catch (Exception ex) { Program.Log(ex); MessageBox.Show(Lang.L("Couldn't save the widget.") + "\n" + ex.Message, Lang.L("Widget Studio")); }
            Invalidate();
        }

        string toast;
        void Toast(string s) { toast = s; Invalidate(); var t = new Timer { Interval = 1800 }; t.Tick += delegate { t.Stop(); t.Dispose(); toast = null; Invalidate(); }; t.Start(); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !AskSave()) { e.Cancel = true; return; }
            base.OnFormClosing(e);
        }

        // ---- undo ----
        void Snap()
        {
            string s = doc.Serialize();
            if (undo.Count > 0 && undo[undo.Count - 1] == s) return;
            undo.Add(s); if (undo.Count > 80) undo.RemoveAt(0);
            redo.Clear();
        }
        void Undo(bool back)
        {
            CommitEdit();
            var from = back ? undo : redo; var to = back ? redo : undo;
            if (from.Count == 0) return;
            int si = sel != null ? doc.Blocks.IndexOf(sel) : -1;
            to.Add(doc.Serialize());
            string s = from[from.Count - 1]; from.RemoveAt(from.Count - 1);
            var d = WDesign.Parse(s);
            d.Id = doc.Id;
            doc = d;
            sel = si >= 0 && si < doc.Blocks.Count ? doc.Blocks[si] : null;
            Invalidate();
        }

        // ================================================================ layout
        void Layout2()
        {
            float hh = 64 * k, pw = 214 * k, rw = 310 * k;
            header = new RectangleF(0, 0, Width, hh);
            palette = new RectangleF(0, hh, pw, Height - hh);
            props = new RectangleF(Width - rw, hh, rw, Height - hh);
            canvas = new RectangleF(pw, hh, Width - pw - rw, Height - hh);
            float room = 0.84f;
            cs = Math.Min(k * 1.15f, Math.Min(canvas.Width * room / doc.W, canvas.Height * room / doc.H));
            float w = doc.W * cs, h = doc.H * cs;
            wArea = new RectangleF((float)Math.Round(canvas.X + (canvas.Width - w) / 2), (float)Math.Round(canvas.Y + (canvas.Height - h) / 2 - 10 * k), w, h);
        }

        RectangleF ScrRect(WBlock b) { return new RectangleF(wArea.X + b.X * cs, wArea.Y + b.Y * cs, b.W * cs, b.H * cs); }

        // ================================================================ painting
        protected override void PaintAll(Graphics g)
        {
            Layout2();
            PaintGlass(g);
            hits.Clear();
            PaintCanvas(g);
            PaintHeader(g);
            PaintPalette(g);
            PaintProps(g);
            if (drag == Drag.Palette && palMoved && palKind != null)
            {
                var r = new RectangleF(mouse.X - 40 * k, mouse.Y - 26 * k, 80 * k, 52 * k);
                Gfx.FillRound(g, Color.FromArgb(220, P.Accent), r, 12 * k);
                Txt(g, Lang.L(WBlock.KindName(palKind)), F(12, true), Color.White, r, Gfx.Center);
            }
            if (toast != null)
            {
                var f = F(13, true);
                var sz = g.MeasureString(toast, f);
                var r = new RectangleF(canvas.X + (canvas.Width - sz.Width - 36 * k) / 2, canvas.Bottom - 58 * k, sz.Width + 36 * k, 36 * k);
                Gfx.FillRound(g, Color.FromArgb(235, 24, 26, 34), r, r.Height / 2);
                Txt(g, toast, f, Color.White, r, Gfx.Center);
            }
        }

        Font F(float px, bool bold) { return Gfx.F(T.FontName, px * k, bold ? FontStyle.Bold : FontStyle.Regular); }
        static void Txt(Graphics g, string s, Font f, Color c, RectangleF r, StringFormat sf) { using (var b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf); }
        bool Hot(RectangleF r) { return drag == Drag.None && r.Contains(mouse); }
        void AddHit(RectangleF r, Action click, Action<int> wheel = null, Cursor cur = null) { hits.Add(new Hit { R = r, Click = click, Wheel = wheel, Cur = cur }); }

        void PaintHeader(Graphics g)
        {
            using (var b = new SolidBrush(Color.FromArgb(P.Dark ? 40 : 60, P.Dark ? Color.Black : Color.White))) g.FillRectangle(b, header);
            using (var pen = new Pen(P.Line)) g.DrawLine(pen, 0, header.Bottom, Width, header.Bottom);
            // the studio's mark and the widget's name (click to rename)
            var mark = new RectangleF(18 * k, 16 * k, 32 * k, 32 * k);
            using (var lb = new LinearGradientBrush(mark, P.Accent, P.Accent2, 45f)) using (var p = Gfx.Round(mark, 9 * k)) g.FillPath(lb, p);
            WRender.Glyph(g, "star", RectangleF.Inflate(mark, -8 * k, -8 * k), Color.White);
            Txt(g, Lang.L("Widget Studio"), F(11, false), P.Sub, new RectangleF(60 * k, 12 * k, 300 * k, 18 * k), Gfx.Left);
            string name = doc.Name + (Dirty ? "  •" : "");
            var nf = F(17, true);
            float nw = Math.Min(320 * k, g.MeasureString(name, nf).Width + 14 * k);
            var nr = new RectangleF(54 * k, 29 * k, nw, 28 * k);
            if (Hot(nr)) Chip(g, nr, 8 * k, true);
            Txt(g, name, nf, P.Text, new RectangleF(nr.X + 6 * k, nr.Y, nr.Width, nr.Height), Gfx.Left);
            AddHit(nr, delegate { StartEdit(nr, doc.Name, false, v => { if (v.Trim().Length > 0) { Snap(); doc.Name = v.Trim(); } }); }, null, Cursors.IBeam);

            // buttons, from the right
            float x = Width - 16 * k, y = 14 * k, bh = 36 * k;
            var close = new RectangleF(x - bh, y, bh, bh); x -= bh + 10 * k;
            Close(g, close, Hot(close)); AddHit(close, delegate { Close(); });
            x = HeadBtn(g, ref x, y, bh, Lang.L("Put on desktop"), true, delegate { Save(true); });
            x = HeadBtn(g, ref x, y, bh, Lang.L("Save"), false, delegate { Save(false); });
            x -= 6 * k;
            x = HeadBtn(g, ref x, y, bh, Lang.L("Share") + "  ▾", false, delegate { ShareMenu(); });
            x = HeadBtn(g, ref x, y, bh, Lang.L("Open") + "  ▾", false, delegate { OpenMenu(); });
            x = HeadBtn(g, ref x, y, bh, Lang.L("New") + "  ▾", false, delegate { NewMenu(); });
            x -= 6 * k;
            var rd = new RectangleF(x - bh, y, bh, bh); x -= bh + 4 * k;
            var ud = new RectangleF(x - bh, y, bh, bh);
            IconBtn(g, ud, "undo", undo.Count > 0, delegate { Undo(true); });
            IconBtn(g, rd, "redo", redo.Count > 0, delegate { Undo(false); });
        }

        float HeadBtn(Graphics g, ref float x, float y, float h, string text, bool primary, Action click)
        {
            var f = F(13, primary);
            float w = g.MeasureString(text, f).Width + 30 * k;
            var r = new RectangleF(x - w, y, w, h);
            if (primary) AccentButton(g, r, text, f, Hot(r));
            else { Chip(g, r, h / 2, Hot(r)); Txt(g, text, f, P.Text, r, Gfx.Center); }
            AddHit(r, click);
            x -= w + 8 * k;
            return x;
        }

        void IconBtn(Graphics g, RectangleF r, string what, bool on, Action click)
        {
            if (on && Hot(r)) Chip(g, r, r.Height / 2, true);
            Color c = on ? P.Text : Color.FromArgb(90, P.Sub);
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = r.Width * 0.22f;
            using (var pen = new Pen(c, 1.8f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                bool back = what == "undo";
                var ar = new RectangleF(cx - s, cy - s * 0.55f, 2 * s, 1.8f * s);
                g.DrawArc(pen, ar, 180, 180);
                float ax = back ? ar.X : ar.Right, ay = ar.Y + ar.Height / 2;
                g.DrawLines(pen, new[] { new PointF(ax - s * 0.45f, ay - s * 0.4f), new PointF(ax, ay + s * 0.05f), new PointF(ax + s * 0.45f, ay - s * 0.4f) });
            }
            if (on) AddHit(r, click);
        }

        void PaintPalette(Graphics g)
        {
            using (var b = new SolidBrush(Color.FromArgb(P.Dark ? 26 : 40, P.Dark ? Color.Black : Color.White))) g.FillRectangle(b, palette);
            using (var pen = new Pen(P.Line)) g.DrawLine(pen, palette.Right, palette.Y, palette.Right, palette.Bottom);
            Txt(g, Lang.L("BLOCKS"), F(10.5f, true), P.Sub, new RectangleF(palette.X + 18 * k, palette.Y + 14 * k, palette.Width, 18 * k), Gfx.Left);
            float tw = (palette.Width - 18 * k * 2 - 10 * k) / 2, th = 64 * k, y0 = palette.Y + 40 * k;
            for (int i = 0; i < WBlock.Kinds.Length; i++)
            {
                string kind = WBlock.Kinds[i];
                var r = new RectangleF(palette.X + 18 * k + (i % 2) * (tw + 10 * k), y0 + (i / 2) * (th + 10 * k), tw, th);
                Chip(g, r, 12 * k, Hot(r));
                PaletteIcon(g, kind, new RectangleF(r.X + (r.Width - 24 * k) / 2, r.Y + 10 * k, 24 * k, 24 * k));
                Txt(g, Lang.L(WBlock.KindName(kind)), F(11, false), P.Text, new RectangleF(r.X, r.Y + 38 * k, r.Width, 20 * k), Gfx.Center);
                string kk = kind;
                AddHit(r, null, null, Cursors.SizeAll);
                hits[hits.Count - 1].Click = delegate { };
                paletteRects[kk] = r;
            }
            float yb = y0 + ((WBlock.Kinds.Length + 1) / 2) * (th + 10 * k) + 6 * k;
            Txt(g, Lang.L("Drag a block onto your widget, or click it."), F(10.5f, false), P.Sub, new RectangleF(palette.X + 18 * k, yb, palette.Width - 36 * k, palette.Bottom - yb - 10 * k), Gfx.TopLeftWrap);
        }
        readonly Dictionary<string, RectangleF> paletteRects = new Dictionary<string, RectangleF>();

        void PaletteIcon(Graphics g, string kind, RectangleF r)
        {
            Color c = P.Accent;
            var wide = RectangleF.Inflate(r, r.Width * 0.6f, 0);
            switch (kind)
            {
                case "text": Txt(g, "Aa", Gfx.F(T.FontName, r.Height * 0.62f, FontStyle.Bold), c, wide, Gfx.Center); break;
                case "time": Txt(g, "9:41", Gfx.F(T.FontName, r.Height * 0.46f, FontStyle.Bold), c, wide, Gfx.Center); break;
                case "date": using (var pen = new Pen(c, 1.6f * k)) { using (var p = Gfx.Round(RectangleF.Inflate(r, -2 * k, -2 * k), 4 * k)) g.DrawPath(pen, p); g.DrawLine(pen, r.X + 2 * k, r.Y + 9 * k, r.Right - 2 * k, r.Y + 9 * k); } break;
                case "analog":
                    using (var pen = new Pen(c, 1.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    { g.DrawEllipse(pen, RectangleF.Inflate(r, -2 * k, -2 * k)); g.DrawLine(pen, r.X + r.Width / 2, r.Y + r.Height / 2, r.X + r.Width / 2, r.Y + 6 * k); g.DrawLine(pen, r.X + r.Width / 2, r.Y + r.Height / 2, r.Right - 7 * k, r.Y + r.Height / 2); }
                    break;
                case "value": Txt(g, "42%", Gfx.F(T.FontName, r.Height * 0.46f, FontStyle.Bold), c, wide, Gfx.Center); break;
                case "ring":
                    using (var pen = new Pen(Color.FromArgb(70, c), 3.4f * k)) g.DrawEllipse(pen, RectangleF.Inflate(r, -3 * k, -3 * k));
                    using (var pen = new Pen(c, 3.4f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, RectangleF.Inflate(r, -3 * k, -3 * k), -90, 240);
                    break;
                case "bar":
                    Gfx.FillRound(g, Color.FromArgb(70, c), new RectangleF(r.X, r.Y + r.Height / 2 - 3 * k, r.Width, 6 * k), 3 * k);
                    Gfx.FillRound(g, c, new RectangleF(r.X, r.Y + r.Height / 2 - 3 * k, r.Width * 0.62f, 6 * k), 3 * k);
                    break;
                case "countdown": Txt(g, "12d", Gfx.F(T.FontName, r.Height * 0.46f, FontStyle.Bold), c, wide, Gfx.Center); break;
                case "weather": WRender.Glyph(g, "cloud", r, c); break;
                case "music": WRender.Glyph(g, "music", r, c); break;
                case "icon": WRender.Glyph(g, "heart", r, c); break;
                case "shape": Gfx.FillRound(g, Color.FromArgb(120, c), RectangleF.Inflate(r, -2 * k, -4 * k), 5 * k); break;
                case "image": WRender.Glyph(g, "photo", r, c); break;
                case "button":
                    Gfx.FillRound(g, c, new RectangleF(r.X - 4 * k, r.Y + 5 * k, r.Width + 8 * k, r.Height - 10 * k), (r.Height - 10 * k) / 2);
                    break;
            }
        }

        void PaintCanvas(Graphics g)
        {
            // your wallpaper behind, a little dimmed, so the widget looks like it will on the desktop
            Rectangle scr = app.Preview ? new Rectangle(0, 0, 1920, 1080) : System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            var st = g.Save();
            g.SetClip(canvas);
            MakeCanvasCache(scr);
            if (canvasBg != null) g.DrawImageUnscaled(canvasBg, (int)canvas.X, (int)canvas.Y);
            // the panel: a macOS card or glass, whatever this widget has on the desktop
            bool card = app.Settings.StyleOf(doc.WidgetId) == "card"; var hint = g.TextRenderingHint;
            if (card) { g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; MacCard.Draw(g, wArea, MacCard.Radius * cs, T.Dark, cs); }
            float r = Math.Max(10, app.Settings.Radius) * cs;
            if (!card)
            for (int i = 6; i >= 1; i--)
                using (var p = Gfx.Round(RectangleF.Inflate(new RectangleF(wArea.X, wArea.Y + 4 * k, wArea.Width, wArea.Height), i * 2.4f * k, i * 2.4f * k), r + i * 2.4f * k))
                using (var b = new SolidBrush(Color.FromArgb(10, 0, 0, 0))) g.FillPath(b, p);
            if (!card) using (var p = Gfx.Round(wArea, r))
            {
                var st2 = g.Save();
                g.SetClip(p, CombineMode.Intersect);
                if (canvasBlur != null && !T.Solid) g.DrawImageUnscaled(canvasBlur, (int)canvas.X, (int)canvas.Y);
                int a = T.Solid ? 255 : Math.Max(T.Dark ? 70 : 60, (int)T.TintTop.A);
                using (var lb = new LinearGradientBrush(new PointF(0, wArea.Y - 1), new PointF(0, wArea.Bottom + 1), Color.FromArgb(a, T.TintTop), Color.FromArgb(a, T.TintBottom))) g.FillRectangle(lb, wArea);
                using (var lb = new LinearGradientBrush(new PointF(0, wArea.Y), new PointF(0, wArea.Y + wArea.Height * 0.45f + 1), Color.FromArgb(T.Dark ? 18 : 44, 255, 255, 255), Color.FromArgb(0, 255, 255, 255))) g.FillRectangle(lb, wArea.X, wArea.Y, wArea.Width, wArea.Height * 0.45f);
                g.Restore(st2);
                using (var pen = new Pen(T.Dark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(120, 255, 255, 255), 1f)) g.DrawPath(pen, p);
            }
            // the blocks, drawn exactly as on the desktop
            WRender.Draw(g, doc, wArea, cs, card ? app.CardTheme : T, app, !card && T.Dark); g.TextRenderingHint = hint;
            if (doc.Blocks.Count == 0)
                Txt(g, Lang.L("Drag blocks here"), F(14, false), Color.FromArgb(180, T.Text), wArea, Gfx.Center);
            // selection, hover and the snapping guides
            if (hover != null && hover != sel && drag == Drag.None)
                using (var pen = new Pen(Color.FromArgb(120, P.Accent), 1f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, Rectangle.Round(ScrRect(hover)));
            if (sel != null)
            {
                var sr = ScrRect(sel);
                using (var pen = new Pen(P.Accent, 1.5f * k)) g.DrawRectangle(pen, sr.X, sr.Y, sr.Width, sr.Height);
                for (int i = 0; i < 4; i++)
                {
                    var h = HandleRect(sr, i);
                    using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, h);
                    using (var pen = new Pen(P.Accent, 1.5f * k)) g.DrawEllipse(pen, h);
                }
                // the size, while you change it
                if (drag == Drag.Move || drag == Drag.Resize)
                {
                    string info = drag == Drag.Move ? Math.Round(sel.X) + ", " + Math.Round(sel.Y) : Math.Round(sel.W) + " × " + Math.Round(sel.H);
                    var f = F(10.5f, true);
                    var sz = g.MeasureString(info, f);
                    var ir = new RectangleF(sr.X + (sr.Width - sz.Width - 14 * k) / 2, sr.Bottom + 8 * k, sz.Width + 14 * k, 22 * k);
                    Gfx.FillRound(g, Color.FromArgb(230, P.Accent), ir, 11 * k);
                    Txt(g, info, f, Color.White, ir, Gfx.Center);
                }
            }
            using (var pen = new Pen(Color.FromArgb(220, 255, 70, 170), 1f))
            {
                foreach (float gx in guideX) { float x = wArea.X + gx * cs; g.DrawLine(pen, x, wArea.Y - 14 * k, x, wArea.Bottom + 14 * k); }
                foreach (float gy in guideY) { float y = wArea.Y + gy * cs; g.DrawLine(pen, wArea.X - 14 * k, y, wArea.Right + 14 * k, y); }
            }
            // the widget's own size handle and size, under it
            var wh = WidgetHandle();
            using (var b = new SolidBrush(Color.FromArgb(Hot(wh) || drag == Drag.WidgetResize ? 255 : 170, 255, 255, 255))) g.FillEllipse(b, wh);
            string ws = doc.W + " × " + doc.H;
            Txt(g, ws, F(11, false), Color.FromArgb(230, 255, 255, 255), new RectangleF(wArea.X, wArea.Bottom + 10 * k, wArea.Width, 20 * k), Gfx.Center);
            g.Restore(st);
        }

        Bitmap canvasBg, canvasBlur; Size cacheFor;
        /// <summary>The wallpaper (dimmed) and its blur, made once at the canvas size so dragging stays smooth.</summary>
        void MakeCanvasCache(Rectangle scr)
        {
            var size = new Size(Math.Max(1, (int)canvas.Width), Math.Max(1, (int)canvas.Height));
            if (canvasBg != null && cacheFor == size) return;
            if (canvasBg != null) canvasBg.Dispose();
            if (canvasBlur != null) canvasBlur.Dispose();
            canvasBg = canvasBlur = null;
            cacheFor = size;
            try
            {
                Func<Bitmap, bool, Bitmap> fit = (src, dim) =>
                {
                    var b = new Bitmap(size.Width, size.Height);
                    using (var g = Graphics.FromImage(b))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        if (src != null)
                        {
                            float sc = Math.Max(size.Width / (float)src.Width, size.Height / (float)src.Height);
                            float w = src.Width * sc, h = src.Height * sc;
                            g.DrawImage(src, (size.Width - w) / 2, (size.Height - h) / 2, w, h);
                        }
                        else using (var br = new SolidBrush(P.Bg)) g.FillRectangle(br, 0, 0, size.Width, size.Height);
                        if (dim) using (var br = new SolidBrush(Color.FromArgb(P.Dark ? 60 : 30, 0, 0, 0))) g.FillRectangle(br, 0, 0, size.Width, size.Height);
                    }
                    return b;
                };
                canvasBg = fit(Backdrop.For(scr, -3), true);
                canvasBlur = fit(Backdrop.For(scr, 3), false);
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (canvasBg != null) canvasBg.Dispose();
            if (canvasBlur != null) canvasBlur.Dispose();
            canvasBg = canvasBlur = null;
            base.OnFormClosed(e);
        }

        RectangleF HandleRect(RectangleF r, int i)
        {
            float s = 10 * k;
            float x = i == 0 || i == 3 ? r.X : r.Right, y = i < 2 ? r.Y : r.Bottom;
            return new RectangleF(x - s / 2, y - s / 2, s, s);
        }
        RectangleF WidgetHandle() { float s = 14 * k; return new RectangleF(wArea.Right - s / 2, wArea.Bottom - s / 2, s, s); }

        // ================================================================ the settings panel
        float py;   // where the next row goes
        void PaintProps(Graphics g)
        {
            using (var b = new SolidBrush(Color.FromArgb(P.Dark ? 26 : 40, P.Dark ? Color.Black : Color.White))) g.FillRectangle(b, props);
            using (var pen = new Pen(P.Line)) g.DrawLine(pen, props.X, props.Y, props.X, props.Bottom);
            var st = g.Save();
            g.SetClip(props);
            py = props.Y + 16 * k - propScroll;
            int first = hits.Count;
            if (sel == null) WidgetProps(g); else BlockProps(g, sel);
            for (int i = hits.Count - 1; i >= first; i--)
            {
                var r = RectangleF.Intersect(hits[i].R, props);
                if (r.Width <= 0 || r.Height <= 0) hits.RemoveAt(i); else hits[i].R = r;
            }
            propContentH = py + propScroll - props.Y + 20 * k;
            g.Restore(st);
            float max = Math.Max(0, propContentH - props.Height);
            if (propScroll > max) propScroll = max;
        }

        float L { get { return props.X + 18 * k; } }
        float RW { get { return props.Width - 36 * k; } }

        void Title(Graphics g, string t, string sub)
        {
            Txt(g, t, F(15, true), P.Text, new RectangleF(L, py, RW, 24 * k), Gfx.Left);
            py += 26 * k;
            if (!string.IsNullOrEmpty(sub))
            {
                var f = F(11, false);
                var sz = g.MeasureString(sub, f, (int)RW);
                Txt(g, sub, f, P.Sub, new RectangleF(L, py, RW, sz.Height + 4), Gfx.TopLeftWrap);
                py += sz.Height + 8 * k;
            }
            py += 6 * k;
        }
        void Section(Graphics g, string t)
        {
            py += 6 * k;
            Txt(g, t.ToUpper(CultureInfo.CurrentCulture), F(10, true), P.Sub, new RectangleF(L, py, RW, 16 * k), Gfx.Left);
            py += 22 * k;
        }
        RectangleF Row(Graphics g, string label, float h = 34)
        {
            float rh = h * k;
            Txt(g, label, F(12, false), P.Text, new RectangleF(L, py, RW * 0.4f, rh), Gfx.Left);
            var r = new RectangleF(L + RW * 0.4f, py + (rh - 30 * k) / 2, RW * 0.6f, 30 * k);
            py += rh + 6 * k;
            return r;
        }

        void Stepper(Graphics g, string label, float value, float min, float max, float step, Action<float> set)
        {
            var r = Row(g, label);
            Chip(g, r, 9 * k, false);
            var minus = new RectangleF(r.X, r.Y, 30 * k, r.Height);
            var plus = new RectangleF(r.Right - 30 * k, r.Y, 30 * k, r.Height);
            var mid = new RectangleF(minus.Right, r.Y, plus.X - minus.Right, r.Height);
            if (Hot(minus)) Gfx.FillRound(g, P.Hover, minus, 9 * k);
            if (Hot(plus)) Gfx.FillRound(g, P.Hover, plus, 9 * k);
            Txt(g, "−", F(15, false), P.Text, minus, Gfx.Center);
            Txt(g, "+", F(15, false), P.Text, plus, Gfx.Center);
            Txt(g, Math.Round(value, 1).ToString(CultureInfo.CurrentCulture), F(12.5f, true), P.Text, mid, Gfx.Center);
            Action<float> apply = v => { Snap(); set(Math.Max(min, Math.Min(max, v))); };
            AddHit(minus, delegate { apply(value - step); });
            AddHit(plus, delegate { apply(value + step); });
            AddHit(mid, delegate { StartEdit(mid, Math.Round(value, 1).ToString(CultureInfo.CurrentCulture), false, s => { float v; if (float.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out v) || float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) apply(v); }); },
                d => apply(value + (d > 0 ? step : -step)), Cursors.IBeam);
        }

        void Choice(Graphics g, string label, string current, string[][] options, Action<string> set)
        {
            var r = Row(g, label);
            Chip(g, r, 9 * k, Hot(r));
            string shown = current;
            foreach (var o in options) if (o[0] == current) shown = Lang.L(o[1]);
            Txt(g, shown, F(12, false), P.Text, new RectangleF(r.X + 10 * k, r.Y, r.Width - 30 * k, r.Height), Gfx.Left);
            Txt(g, "▾", F(11, false), P.Sub, new RectangleF(r.Right - 24 * k, r.Y, 18 * k, r.Height), Gfx.Center);
            AddHit(r, delegate
            {
                var m = app.NewMenu();
                foreach (var o in options)
                {
                    string id = o[0];
                    var it = new ToolStripMenuItem(Lang.L(o[1])) { Checked = id == current };
                    it.Click += delegate { Snap(); set(id); Invalidate(); };
                    m.Items.Add(it);
                }
                m.Show(this, Point.Round(new PointF(r.X, r.Bottom + 2)));
            });
        }

        void Toggle(Graphics g, string label, bool on, Action<bool> set)
        {
            var r = Row(g, label);
            var sw = new RectangleF(r.Right - 44 * k, r.Y + (r.Height - 24 * k) / 2, 44 * k, 24 * k);
            Gfx.FillRound(g, on ? P.Accent : P.Off, sw, sw.Height / 2);
            float d = sw.Height - 6 * k;
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, on ? sw.Right - d - 3 * k : sw.X + 3 * k, sw.Y + 3 * k, d, d);
            AddHit(new RectangleF(r.X, r.Y, r.Width, r.Height), delegate { Snap(); set(!on); Invalidate(); });
        }

        void Segments(Graphics g, string label, string current, string[][] options, Action<string> set)
        {
            RectangleF r;
            if (options.Length >= 4)
            {
                Txt(g, label, F(12, false), P.Text, new RectangleF(L, py, RW, 20 * k), Gfx.Left);
                py += 24 * k;
                r = new RectangleF(L, py, RW, 30 * k);
                py += 36 * k;
            }
            else r = Row(g, label);
            Chip(g, r, 9 * k, false);
            float w = r.Width / options.Length;
            for (int i = 0; i < options.Length; i++)
            {
                var c = new RectangleF(r.X + i * w, r.Y, w, r.Height);
                bool on = options[i][0] == current;
                if (on) Gfx.FillRound(g, P.Accent, RectangleF.Inflate(c, -2 * k, -2 * k), 7 * k);
                else if (Hot(c)) Gfx.FillRound(g, P.Hover, RectangleF.Inflate(c, -2 * k, -2 * k), 7 * k);
                Txt(g, Lang.L(options[i][1]), F(11, on), on ? Color.White : P.Text, c, Gfx.Center);
                string id = options[i][0];
                AddHit(c, delegate { Snap(); set(id); Invalidate(); });
            }
        }

        void TextField(Graphics g, string label, string value, bool multi, Action<string> set)
        {
            Txt(g, label, F(12, false), P.Text, new RectangleF(L, py, RW, 20 * k), Gfx.Left);
            py += 22 * k;
            float h = multi ? 64 * k : 32 * k;
            var r = new RectangleF(L, py, RW, h);
            Chip(g, r, 9 * k, Hot(r));
            Txt(g, string.IsNullOrEmpty(value) ? Lang.L("(empty)") : value.Replace("\n", " ⏎ "), F(12, false), string.IsNullOrEmpty(value) ? P.Sub : P.Text,
                new RectangleF(r.X + 10 * k, r.Y + (multi ? 6 * k : 0), r.Width - 20 * k, multi ? r.Height - 12 * k : r.Height), multi ? Gfx.TopLeftWrap : Gfx.Left);
            AddHit(r, delegate { StartEdit(r, value, multi, v => { Snap(); set(v); }); }, null, Cursors.IBeam);
            py += h + 10 * k;
        }

        static readonly string[] Swatches = { "auto", "sub", "accent", "white", "black", "#FF453A", "#FF9F0A", "#FFD60A", "#30D158", "#64D2FF", "#0A84FF", "#BF5AF2", "#FF375F" };
        void Colors(Graphics g, string label, string current, Action<string> set)
        {
            Txt(g, label, F(12, false), P.Text, new RectangleF(L, py, RW, 20 * k), Gfx.Left);
            py += 24 * k;
            float s = 24 * k, gap = 8 * k;
            int perRow = Math.Max(1, (int)((RW + gap) / (s + gap)));
            int n = Swatches.Length + 1;
            for (int i = 0; i < n; i++)
            {
                var r = new RectangleF(L + (i % perRow) * (s + gap), py + (i / perRow) * (s + gap), s, s);
                if (i < Swatches.Length)
                {
                    string c = Swatches[i];
                    Color col = WRender.ColorOf(c, T);
                    using (var b = new SolidBrush(col)) g.FillEllipse(b, r);
                    using (var pen = new Pen(Color.FromArgb(80, P.Dark ? Color.White : Color.Black))) g.DrawEllipse(pen, r);
                    if (c == "auto" || c == "sub") Txt(g, c == "auto" ? "A" : "a", F(10, true), P.Dark ? Color.Black : Color.White, r, Gfx.Center);
                    if (string.Equals(c, current, StringComparison.OrdinalIgnoreCase))
                        using (var pen = new Pen(P.Accent, 2.2f * k)) g.DrawEllipse(pen, RectangleF.Inflate(r, 3 * k, 3 * k));
                    AddHit(r, delegate { Snap(); set(c); Invalidate(); });
                }
                else
                {
                    bool custom = Array.IndexOf(Swatches, current) < 0;
                    using (var b = new LinearGradientBrush(r, Color.FromArgb(255, 90, 90), Color.FromArgb(90, 140, 255), 45f)) g.FillEllipse(b, r);
                    Txt(g, "…", F(11, true), Color.White, r, Gfx.Center);
                    if (custom) using (var pen = new Pen(P.Accent, 2.2f * k)) g.DrawEllipse(pen, RectangleF.Inflate(r, 3 * k, 3 * k));
                    AddHit(r, delegate
                    {
                        using (var dlg = new ColorDialog { FullOpen = true, Color = WRender.ColorOf(current, T) })
                            if (dlg.ShowDialog(this) == DialogResult.OK) { Snap(); set("#" + (dlg.Color.ToArgb() & 0xFFFFFF).ToString("X6")); Invalidate(); }
                    });
                }
            }
            py += ((n + perRow - 1) / perRow) * (s + gap) + 6 * k;
        }

        void ActionRow(Graphics g, string label, string text, Action click)
        {
            var r = Row(g, label);
            Chip(g, r, 9 * k, Hot(r));
            Txt(g, text, F(11.5f, false), P.Text, new RectangleF(r.X + 10 * k, r.Y, r.Width - 20 * k, r.Height), Gfx.Left);
            AddHit(r, click);
        }

        void Note(Graphics g, string text)
        {
            var f = F(11, false);
            var sz = g.MeasureString(text, f, (int)RW);
            Txt(g, text, f, P.Sub, new RectangleF(L, py, RW, sz.Height + 4), Gfx.TopLeftWrap);
            py += sz.Height + 10 * k;
        }

        void WidgetProps(Graphics g)
        {
            Title(g, Lang.L("Your widget"), Lang.L("Click a block to change it. Drag the white dot at the corner to resize the widget."));
            TextField(g, Lang.L("Name"), doc.Name, false, v => { if (v.Trim().Length > 0) doc.Name = v.Trim(); });
            Section(g, Lang.L("Size"));
            string cur = doc.W == 170 && doc.H == 170 ? "small" : doc.W == 360 && doc.H == 170 ? "medium" : doc.W == 360 && doc.H == 360 ? "large" : doc.W == 360 && doc.H == 110 ? "wide" : "";
            Segments(g, Lang.L("Shape"), cur, new[] { new[] { "small", "Small" }, new[] { "medium", "Medium" }, new[] { "large", "Large" }, new[] { "wide", "Wide" } }, v =>
            {
                if (v == "small") { doc.W = 170; doc.H = 170; } else if (v == "medium") { doc.W = 360; doc.H = 170; } else if (v == "large") { doc.W = 360; doc.H = 360; } else { doc.W = 360; doc.H = 110; }
            });
            Stepper(g, Lang.L("Width"), doc.W, 80, 900, 10, v => doc.W = (int)v);
            Stepper(g, Lang.L("Height"), doc.H, 50, 900, 10, v => doc.H = (int)v);
            Section(g, Lang.L("Blocks"));
            if (doc.Blocks.Count == 0) Note(g, Lang.L("Nothing yet. Drag a block from the left."));
            for (int i = doc.Blocks.Count - 1; i >= 0; i--)
            {
                var b = doc.Blocks[i];
                var r = new RectangleF(L, py, RW, 30 * k);
                if (Hot(r)) Chip(g, r, 8 * k, true);
                PaletteIcon(g, b.Kind, new RectangleF(r.X + 8 * k, r.Y + 6 * k, 18 * k, 18 * k));
                string what = Lang.L(WBlock.KindName(b.Kind)) + (b.Kind == "text" || b.Kind == "button" ? ":  " + b.Text.Replace("\n", " ") : "");
                Txt(g, what, F(11.5f, false), P.Text, new RectangleF(r.X + 34 * k, r.Y, r.Width - 40 * k, r.Height), Gfx.Left);
                var bb = b;
                AddHit(r, delegate { sel = bb; Invalidate(); });
                py += 32 * k;
            }
            Section(g, Lang.L("Good to know"));
            Note(g, Lang.L("Arrow keys nudge a block (Shift: 10 at a time). Ctrl+D duplicates, Delete removes, Ctrl+Z undoes. Hold Alt while dragging to turn off snapping."));
            Note(g, Lang.L("Widgets made here run no code: they show things, and buttons open an app, a file, a folder or a web page. A widget someone shares with you asks before its buttons open anything."));
        }

        static readonly string[][] AlignOpts = { new[] { "left", "Left" }, new[] { "center", "Center" }, new[] { "right", "Right" } };

        void BlockProps(Graphics g, WBlock b)
        {
            // the block's name, with duplicate and delete
            Txt(g, Lang.L(WBlock.KindName(b.Kind)), F(15, true), P.Text, new RectangleF(L, py, RW - 90 * k, 26 * k), Gfx.Left);
            var dup = new RectangleF(L + RW - 82 * k, py - 2 * k, 38 * k, 30 * k);
            var del = new RectangleF(L + RW - 38 * k, py - 2 * k, 38 * k, 30 * k);
            Chip(g, dup, 9 * k, Hot(dup)); Chip(g, del, 9 * k, Hot(del));
            DupIcon(g, dup, P.Text);
            TrashIcon(g, del, Color.FromArgb(255, 255, 99, 90));
            AddHit(dup, Duplicate); AddHit(del, DeleteSel);
            py += 36 * k;
            var back = new RectangleF(L, py - 6 * k, RW, 20 * k);
            Txt(g, "‹  " + Lang.L("Back to the widget"), F(11, false), Hot(back) ? P.Accent : P.Sub, back, Gfx.Left);
            AddHit(back, delegate { sel = null; Invalidate(); });
            py += 18 * k;

            switch (b.Kind)
            {
                case "text":
                    TextField(g, Lang.L("Text"), b.Text, true, v => b.Text = v);
                    FontRows(g, b);
                    break;
                case "time":
                    Choice(g, Lang.L("Shows"), b.Format, new[] { new[] { "auto", "Like my clock" }, new[] { "HH:mm", "24-hour (14:30)" }, new[] { "h:mm", "12-hour (2:30)" },
                        new[] { "h:mm tt", "12-hour with AM/PM" }, new[] { "HH:mm:ss", "With seconds" } }, v => b.Format = v);
                    FontRows(g, b);
                    break;
                case "date":
                    Choice(g, Lang.L("Shows"), b.Format, DateOptions(), v => b.Format = v);
                    FontRows(g, b);
                    break;
                case "analog":
                    Toggle(g, Lang.L("Second hand"), b.Seconds, v => b.Seconds = v);
                    Colors(g, Lang.L("Hands"), b.Color, v => b.Color = v);
                    break;
                case "value":
                    Choice(g, Lang.L("Shows"), b.Source, WRender.Sources, v => { b.Source = v; b.Text = Lang.L(SourceLabel(v)); });
                    TextField(g, Lang.L("Label"), b.Text, false, v => b.Text = v);
                    FontRows(g, b);
                    break;
                case "ring":
                case "bar":
                    Choice(g, Lang.L("Shows"), b.Source, WRender.Sources, v => { b.Source = v; b.Text = Lang.L(SourceLabel(v)); });
                    TextField(g, Lang.L("Label"), b.Text, false, v => b.Text = v);
                    Stepper(g, Lang.L("Thickness"), b.Thick, 2, 40, 1, v => b.Thick = v);
                    Colors(g, Lang.L("Color"), b.Color, v => b.Color = v);
                    break;
                case "countdown":
                    ActionRow(g, Lang.L("Counts down to"), b.When.ToString("d MMM yyyy  HH:mm", CultureInfo.CurrentCulture), delegate { PickDate(b); });
                    TextField(g, Lang.L("Label"), b.Text, false, v => b.Text = v);
                    FontRows(g, b);
                    break;
                case "weather":
                    Choice(g, Lang.L("Shows"), b.Format, new[] { new[] { "icon", "Icon and temperature" }, new[] { "both", "Icon, temperature and place" }, new[] { "place", "Temperature and place" } }, v => b.Format = v);
                    Stepper(g, Lang.L("Size"), b.Size, 8, 120, 1, v => b.Size = v);
                    Toggle(g, Lang.L("Bold"), b.Bold, v => b.Bold = v);
                    Colors(g, Lang.L("Color"), b.Color, v => b.Color = v);
                    Note(g, Lang.L("It uses the city of the Weather widget (right-click that widget › Change city)."));
                    break;
                case "music":
                    Stepper(g, Lang.L("Size"), b.Size, 8, 40, 1, v => b.Size = v);
                    Colors(g, Lang.L("Color"), b.Color, v => b.Color = v);
                    Note(g, Lang.L("Shows what's playing in any music app. Click it on the desktop to play or pause."));
                    break;
                case "icon":
                    IconPicker(g, b.Icon, v => b.Icon = v, false);
                    Colors(g, Lang.L("Color"), b.Color, v => b.Color = v);
                    Stepper(g, Lang.L("Opacity (%)"), b.Opacity, 5, 100, 5, v => b.Opacity = (int)v);
                    break;
                case "shape":
                    Segments(g, Lang.L("Shape"), b.Shape, new[] { new[] { "round", "Rounded" }, new[] { "circle", "Circle" }, new[] { "line", "Line" } }, v => b.Shape = v);
                    if (b.Shape == "round") Stepper(g, Lang.L("Corners"), b.Radius, 0, 200, 2, v => b.Radius = v);
                    if (b.Shape == "line") Stepper(g, Lang.L("Thickness"), b.Thick, 1, 40, 1, v => b.Thick = v);
                    Colors(g, Lang.L("Color"), b.Color, v => b.Color = v);
                    Stepper(g, Lang.L("Opacity (%)"), b.Opacity, 5, 100, 5, v => b.Opacity = (int)v);
                    break;
                case "image":
                    ActionRow(g, Lang.L("Picture"), string.IsNullOrEmpty(b.Image) ? Lang.L("Choose a picture…") : Lang.L("Change picture…"), delegate { PickPicture(b); });
                    Segments(g, Lang.L("Fit"), b.Format == "contain" ? "contain" : "cover", new[] { new[] { "cover", "Fill" }, new[] { "contain", "Whole picture" } }, v => b.Format = v);
                    Stepper(g, Lang.L("Corners"), b.Radius, 0, 200, 2, v => b.Radius = v);
                    Stepper(g, Lang.L("Opacity (%)"), b.Opacity, 5, 100, 5, v => b.Opacity = (int)v);
                    break;
                case "button":
                    TextField(g, Lang.L("Label"), b.Text, false, v => b.Text = v);
                    IconPicker(g, b.Icon, v => b.Icon = v, true);
                    ActionRow(g, Lang.L("Opens"), string.IsNullOrEmpty(b.Target) ? Lang.L("Choose what it opens…") : ShortTarget(b.Target), delegate { PickTarget(b); });
                    Segments(g, Lang.L("Style"), b.Format, new[] { new[] { "glass", "Glass" }, new[] { "accent", "Color" }, new[] { "text", "Text" } }, v => b.Format = v);
                    Stepper(g, Lang.L("Size"), b.Size, 8, 40, 1, v => b.Size = v);
                    Colors(g, Lang.L("Text color"), b.Color, v => b.Color = v);
                    break;
            }
            Section(g, Lang.L("Place"));
            Stepper(g, "X", b.X, -1000, 2000, 1, v => b.X = v);
            Stepper(g, "Y", b.Y, -1000, 2000, 1, v => b.Y = v);
            Stepper(g, Lang.L("Width"), b.W, 4, 2000, 2, v => b.W = v);
            Stepper(g, Lang.L("Height"), b.H, 4, 2000, 2, v => b.H = v);
            ActionRow(g, Lang.L("Order"), Lang.L("Front or back…"), delegate { OrderMenu(b, null); });
        }

        void DupIcon(Graphics g, RectangleF r, Color c)
        {
            float s = Math.Min(r.Width, r.Height) * 0.3f, cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            using (var pen = new Pen(c, 1.5f * k))
            {
                using (var p = Gfx.Round(new RectangleF(cx - s * 0.9f, cy - s * 0.5f, s * 1.4f, s * 1.4f), 3 * k)) g.DrawPath(pen, p);
                using (var p = Gfx.Round(new RectangleF(cx - s * 0.5f, cy - s * 0.9f, s * 1.4f, s * 1.4f), 3 * k)) g.DrawPath(pen, p);
            }
        }
        void TrashIcon(Graphics g, RectangleF r, Color c)
        {
            float s = Math.Min(r.Width, r.Height) * 0.3f, cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            using (var pen = new Pen(c, 1.5f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.DrawLine(pen, cx - s, cy - s * 0.7f, cx + s, cy - s * 0.7f);
                g.DrawLine(pen, cx - s * 0.35f, cy - s, cx + s * 0.35f, cy - s);
                g.DrawLines(pen, new[] { new PointF(cx - s * 0.75f, cy - s * 0.7f), new PointF(cx - s * 0.6f, cy + s), new PointF(cx + s * 0.6f, cy + s), new PointF(cx + s * 0.75f, cy - s * 0.7f) });
                g.DrawLine(pen, cx - s * 0.2f, cy - s * 0.3f, cx - s * 0.2f, cy + s * 0.6f);
                g.DrawLine(pen, cx + s * 0.2f, cy - s * 0.3f, cx + s * 0.2f, cy + s * 0.6f);
            }
        }

        void FontRows(Graphics g, WBlock b)
        {
            Stepper(g, Lang.L("Text size"), b.Size, 6, 200, 1, v => b.Size = v);
            Toggle(g, Lang.L("Bold"), b.Bold, v => b.Bold = v);
            Segments(g, Lang.L("Align"), b.Align, AlignOpts, v => b.Align = v);
            Colors(g, Lang.L("Color"), b.Color, v => b.Color = v);
            Stepper(g, Lang.L("Opacity (%)"), b.Opacity, 5, 100, 5, v => b.Opacity = (int)v);
        }

        static string SourceLabel(string s) { foreach (var o in WRender.Sources) if (o[0] == s) return o[1]; return s; }

        string[][] DateOptions()
        {
            var now = app.Now;
            var l = new List<string[]>();
            foreach (var f in new[] { "dddd, d MMMM", "d MMMM", "dddd", "ddd d MMM", "d MMMM yyyy", "dd/MM/yyyy", "MM/dd/yyyy", "yyyy-MM-dd", "MMMM yyyy", "MMMM" })
                l.Add(new[] { f, now.ToString(f, CultureInfo.CurrentCulture) });
            return l.ToArray();
        }

        void IconPicker(Graphics g, string current, Action<string> set, bool allowNone)
        {
            Txt(g, Lang.L("Icon"), F(12, false), P.Text, new RectangleF(L, py, RW, 20 * k), Gfx.Left);
            py += 24 * k;
            float s = 30 * k, gap = 6 * k;
            int perRow = Math.Max(1, (int)((RW + gap) / (s + gap)));
            var names = new List<string>();
            if (allowNone) names.Add("");
            names.AddRange(WRender.Icons);
            for (int i = 0; i < names.Count; i++)
            {
                var r = new RectangleF(L + (i % perRow) * (s + gap), py + (i / perRow) * (s + gap), s, s);
                bool on = names[i] == current;
                if (on) Gfx.FillRound(g, P.Accent, r, 8 * k); else Chip(g, r, 8 * k, Hot(r));
                if (names[i] == "") Txt(g, "∅", F(12, false), on ? Color.White : P.Sub, r, Gfx.Center);
                else WRender.Glyph(g, names[i], RectangleF.Inflate(r, -7 * k, -7 * k), on ? Color.White : P.Text);
                string n = names[i];
                AddHit(r, delegate { Snap(); set(n); Invalidate(); });
            }
            py += ((names.Count + perRow - 1) / perRow) * (s + gap) + 8 * k;
        }

        static string ShortTarget(string t)
        {
            if (t.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return t.Length > 34 ? t.Substring(0, 33) + "…" : t;
            string x = t.TrimEnd('\\', '/');
            int cut = Math.Max(x.LastIndexOf('\\'), x.LastIndexOf('/'));
            string n = cut >= 0 ? x.Substring(cut + 1) : x;
            return string.IsNullOrEmpty(n) ? t : n;
        }

        // ================================================================ choosing things
        void PickPicture(WBlock b)
        {
            using (var dlg = new OpenFileDialog { Filter = Lang.L("Pictures") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try { string data = MyWidgets.PictureData(dlg.FileName); Snap(); b.Image = data; }
                catch (Exception ex) { Program.Log(ex); MessageBox.Show(Lang.L("Couldn't open that picture."), Lang.L("Widget Studio")); }
            }
            Invalidate();
        }

        void PickTarget(WBlock b)
        {
            var m = app.NewMenu();
            m.Items.Add(Lang.L("An app or a file…"), null, delegate
            {
                using (var dlg = new OpenFileDialog { Filter = Lang.L("Apps and files") + "|*.*", DereferenceLinks = false })
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        Snap(); b.Target = dlg.FileName;
                        if ((b.Text == "Open" || b.Text == Lang.L("Open")) || b.Text == "") b.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
                        Invalidate();
                    }
            });
            m.Items.Add(Lang.L("A folder…"), null, delegate
            {
                using (var dlg = new FolderBrowserDialog())
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        Snap(); b.Target = dlg.SelectedPath;
                        if ((b.Text == "Open" || b.Text == Lang.L("Open")) || b.Text == "") b.Text = Path.GetFileName(dlg.SelectedPath.TrimEnd('\\'));
                        if (b.Icon == "") b.Icon = "folder";
                        Invalidate();
                    }
            });
            m.Items.Add(Lang.L("A web page…"), null, delegate
            {
                string v = InputBox.Ask(Lang.L("Web address"), b.Target.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? b.Target : "https://", T);
                if (string.IsNullOrEmpty(v)) return;
                v = v.Trim();
                if (!v.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !v.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) v = "https://" + v;
                Snap(); b.Target = v;
                if (b.Icon == "") b.Icon = "globe";
                Invalidate();
            });
            if (!string.IsNullOrEmpty(b.Target))
            {
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(Lang.L("Try it"), null, delegate { MyWidgets.Run(app, doc, b); });
                m.Items.Add(Lang.L("Nothing"), null, delegate { Snap(); b.Target = ""; Invalidate(); });
            }
            m.Show(Cursor.Position);
        }

        void PickDate(WBlock b)
        {
            using (var f = new Form { Text = Lang.L("Counts down to"), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false })
            {
                f.ClientSize = new Size((int)(300 * k), (int)(120 * k));
                var dt = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "d MMMM yyyy   HH:mm", Value = b.When, Location = new Point((int)(16 * k), (int)(20 * k)), Width = (int)(268 * k) };
                var ok = new Button { Text = Lang.L("OK"), DialogResult = DialogResult.OK, Location = new Point((int)(116 * k), (int)(70 * k)), Width = (int)(80 * k) };
                var no = new Button { Text = Lang.L("Cancel"), DialogResult = DialogResult.Cancel, Location = new Point((int)(204 * k), (int)(70 * k)), Width = (int)(80 * k) };
                f.Controls.Add(dt); f.Controls.Add(ok); f.Controls.Add(no);
                f.AcceptButton = ok; f.CancelButton = no;
                if (f.ShowDialog(this) == DialogResult.OK) { Snap(); b.When = dt.Value; }
            }
            Invalidate();
        }

        // ================================================================ menus in the header
        void NewMenu()
        {
            var m = app.NewMenu();
            m.Items.Add(Lang.L("Blank widget"), null, delegate { if (AskSave()) New(MyWidgets.Template("blank")); });
            m.Items.Add(new ToolStripSeparator());
            foreach (var t in MyWidgets.Templates)
            {
                string id = t[0];
                m.Items.Add(Lang.L(t[1]), null, delegate { if (AskSave()) { New(MyWidgets.Template(id)); Snap(); } });
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Write one with code…"), null, delegate { app.OpenCode(null); });
            m.Items.Add(Lang.L("Get one from the marketplace…"), null, delegate { app.OpenMarket(null); });
            m.Show(Cursor.Position);
        }

        void OpenMenu()
        {
            var m = app.NewMenu();
            var mine = app.MyDesigns();
            if (mine.Count == 0) m.Items.Add(new ToolStripMenuItem(Lang.L("You haven't made a widget yet")) { Enabled = false });
            foreach (var d in mine)
            {
                string id = d.Id;
                var it = new ToolStripMenuItem(d.Name + (app.IsOnDesktop(d.Id) ? "" : "   (" + Lang.L("not on the desktop") + ")")) { Checked = id == doc.Id };
                it.Click += delegate { OpenDesign(id); };
                m.Items.Add(it);
            }
            m.Show(Cursor.Position);
        }

        void ShareMenu()
        {
            var m = app.NewMenu();
            m.Items.Add(Lang.L("Export this widget…"), null, delegate { CommitEdit(); app.ExportMine(doc); });
            m.Items.Add(Lang.L("Share in the marketplace…"), null, delegate { CommitEdit(); if (doc.Blocks.Count > 0) app.SubmitWidget(doc, this); });
            m.Items.Add(Lang.L("Import a widget file…"), null, delegate { ImportDialog(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Open the widgets folder"), null, delegate
            {
                try { Directory.CreateDirectory(WDesign.Folder); System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(WDesign.Folder) { UseShellExecute = true }); } catch (Exception ex) { Program.Log(ex); }
            });
            if (!isNew)
            {
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(Lang.L("Delete this widget…"), null, delegate
                {
                    if (MessageBox.Show(string.Format(Lang.L("Delete “{0}”? This can't be undone (export it first to keep a copy)."), doc.Name), Lang.L("Widget Studio"),
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
                    app.DeleteMine(doc.Id);
                    savedText = null; undo.Clear();
                    New(MyWidgets.Template("blank"));
                });
            }
            m.Show(Cursor.Position);
        }

        void ImportDialog()
        {
            using (var dlg = new OpenFileDialog { Filter = Lang.L("GlassDesk widget") + " (*.glasswidget)|*.glasswidget" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (!AskSave()) return;
                var d = app.ImportMine(dlg.FileName);
                if (d != null && d.IsCode) app.OpenCode(d.Id);
                else if (d != null) { New(d.Clone()); isNew = false; savedText = doc.Serialize(); }
            }
        }

        void OrderMenu(WBlock b, Point? at)
        {
            var m = app.NewMenu();
            Action<int> move = to => { Snap(); doc.Blocks.Remove(b); doc.Blocks.Insert(Math.Max(0, Math.Min(doc.Blocks.Count, to)), b); Invalidate(); };
            int i = doc.Blocks.IndexOf(b);
            m.Items.Add(Lang.L("Bring to front"), null, delegate { move(doc.Blocks.Count); });
            m.Items.Add(Lang.L("Bring forward"), null, delegate { move(i + 1); });
            m.Items.Add(Lang.L("Send backward"), null, delegate { move(i - 1); });
            m.Items.Add(Lang.L("Send to back"), null, delegate { move(0); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Duplicate") + "   Ctrl+D", null, delegate { Duplicate(); });
            m.Items.Add(Lang.L("Delete") + "   Del", null, delegate { DeleteSel(); });
            m.Show(at.HasValue ? PointToScreen(at.Value) : Cursor.Position);
        }

        // ================================================================ editing blocks
        WBlock AddBlock(string kind, PointF? center)
        {
            Snap();
            var b = WBlock.New(kind);
            b.W = Math.Min(b.W, doc.W - 16); b.H = Math.Min(b.H, doc.H - 16);
            if (kind == "analog" || kind == "ring" || kind == "icon") { float s = Math.Min(b.W, b.H); b.W = b.H = s; }
            if (center.HasValue) { b.X = center.Value.X - b.W / 2; b.Y = center.Value.Y - b.H / 2; }
            else
            {
                int n = doc.Blocks.Count % 6;
                b.X = (doc.W - b.W) / 2 + n * 8; b.Y = (doc.H - b.H) / 2 + n * 8;
            }
            b.X = (float)Math.Round(Math.Max(-b.W / 2, Math.Min(doc.W - b.W / 2, b.X)));
            b.Y = (float)Math.Round(Math.Max(-b.H / 2, Math.Min(doc.H - b.H / 2, b.Y)));
            doc.Blocks.Add(b);
            sel = b;
            Invalidate();
            if (!app.Preview && IsHandleCreated)
            {
                if (kind == "image") BeginInvoke(new Action(delegate { PickPicture(b); }));
                if (kind == "button") BeginInvoke(new Action(delegate { PickTarget(b); }));
            }
            return b;
        }

        public WBlock AddForTest(string kind, float x, float y) { var b = AddBlock(kind, null); b.X = x; b.Y = y; return b; }

        void Duplicate()
        {
            if (sel == null) return;
            Snap();
            var c = sel.Clone();
            c.X += 12; c.Y += 12;
            doc.Blocks.Insert(doc.Blocks.IndexOf(sel) + 1, c);
            sel = c;
            Invalidate();
        }

        void DeleteSel()
        {
            if (sel == null) return;
            Snap();
            doc.Blocks.Remove(sel);
            sel = null;
            Invalidate();
        }

        // ---- the text box that appears over a field while you type ----
        void StartEdit(RectangleF r, string value, bool multi, Action<string> commit)
        {
            CommitEdit();
            editCommit = commit;
            editor.Multiline = multi;
            editor.AcceptsReturn = multi;
            editor.ScrollBars = multi ? ScrollBars.Vertical : ScrollBars.None;
            editor.Text = (value ?? "").Replace("\n", "\r\n");
            editor.BackColor = P.Card; editor.ForeColor = P.Text;
            var rr = Rectangle.Round(RectangleF.Inflate(r, -8 * k, multi ? -6 * k : 0));
            if (!multi) { int h = editor.PreferredHeight; rr = new Rectangle(rr.X, rr.Y + (rr.Height - h) / 2, rr.Width, h); }
            editor.Bounds = rr;
            editor.Visible = true;
            editor.Focus();
            editor.SelectAll();
        }

        void CommitEdit()
        {
            if (editCommit == null) return;
            var c = editCommit; editCommit = null;
            string v = editor.Text.Replace("\r\n", "\n");
            editor.Visible = false;
            c(v);
            Invalidate();
        }

        void EditorKey(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { editCommit = null; editor.Visible = false; Focus(); e.SuppressKeyPress = true; Invalidate(); }
            else if (e.KeyCode == Keys.Enter && (!editor.Multiline || e.Control)) { CommitEdit(); Focus(); e.SuppressKeyPress = true; }
        }

        // ================================================================ the mouse
        WBlock BlockAt(PointF p)
        {
            for (int i = doc.Blocks.Count - 1; i >= 0; i--)
                if (RectangleF.Inflate(ScrRect(doc.Blocks[i]), 3 * k, 3 * k).Contains(p)) return doc.Blocks[i];
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (editor.Visible) { CommitEdit(); Focus(); }
            Focus();
            mouse = e.Location;
            Layout2();
            if (e.Button == MouseButtons.Left)
            {
                // the block palette: start dragging a new block
                foreach (var kv in paletteRects)
                    if (kv.Value.Contains(e.Location)) { drag = Drag.Palette; palKind = kv.Key; palFrom = e.Location; palMoved = false; return; }
                // the selected block's corners
                if (sel != null)
                    for (int i = 0; i < 4; i++)
                        if (RectangleF.Inflate(HandleRect(ScrRect(sel), i), 4 * k, 4 * k).Contains(e.Location))
                        { drag = Drag.Resize; corner = i; dragStart = e.Location; startRect = sel.Rect; dragSnapped = false; return; }
                if (RectangleF.Inflate(WidgetHandle(), 4 * k, 4 * k).Contains(e.Location)) { drag = Drag.WidgetResize; dragStart = e.Location; startRect = new RectangleF(0, 0, doc.W, doc.H); dragSnapped = false; return; }
            }
            foreach (var h in hits)
                if (h.R.Contains(e.Location) && h.Click != null)
                {
                    if (e.Button == MouseButtons.Left) h.Click();
                    Invalidate();
                    return;
                }
            if (canvas.Contains(e.Location))
            {
                var b = BlockAt(e.Location);
                if (e.Button == MouseButtons.Right) { if (b != null) { sel = b; Invalidate(); OrderMenu(b, e.Location); } return; }
                if (e.Button != MouseButtons.Left) return;
                sel = b;
                if (b != null) { drag = Drag.Move; dragStart = e.Location; startRect = b.Rect; dragSnapped = false; }
                Invalidate();
                return;
            }
            if (e.Button == MouseButtons.Left && header.Contains(e.Location)) { drag = Drag.Window; winFrom = e.Location; }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (!canvas.Contains(e.Location)) return;
            var b = BlockAt(e.Location);
            if (b != null && (b.Kind == "text" || b.Kind == "button" || b.Kind == "value" || b.Kind == "ring" || b.Kind == "bar" || b.Kind == "countdown"))
            {
                drag = Drag.None;
                var r = ScrRect(b);
                StartEdit(new RectangleF(r.X, r.Y, Math.Max(r.Width, 160 * k), Math.Max(r.Height, 34 * k)), b.Text, b.Kind == "text", v => { Snap(); b.Text = v; });
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = e.Location;
            bool noSnap = (ModifierKeys & Keys.Alt) != 0;
            switch (drag)
            {
                case Drag.Window: Location = new Point(Left + e.X - winFrom.X, Top + e.Y - winFrom.Y); return;
                case Drag.Palette:
                    if (!palMoved && Math.Abs(e.X - palFrom.X) + Math.Abs(e.Y - palFrom.Y) > 6 * k) palMoved = true;
                    Invalidate(); return;
                case Drag.Move:
                {
                    if (!dragSnapped) { Snap(); dragSnapped = true; }
                    float x = startRect.X + (e.X - dragStart.X) / cs, y = startRect.Y + (e.Y - dragStart.Y) / cs;
                    if ((ModifierKeys & Keys.Shift) != 0) { if (Math.Abs(e.X - dragStart.X) > Math.Abs(e.Y - dragStart.Y)) y = startRect.Y; else x = startRect.X; }
                    guideX.Clear(); guideY.Clear();
                    if (!noSnap) { x = SnapX(x, sel.W, sel); y = SnapY(y, sel.H, sel); }
                    sel.X = (float)Math.Round(x); sel.Y = (float)Math.Round(y);
                    Invalidate(); return;
                }
                case Drag.Resize:
                {
                    if (!dragSnapped) { Snap(); dragSnapped = true; }
                    float dx = (e.X - dragStart.X) / cs, dy = (e.Y - dragStart.Y) / cs;
                    float l = startRect.Left, t = startRect.Top, r = startRect.Right, btm = startRect.Bottom;
                    if (corner == 0 || corner == 3) l += dx; else r += dx;
                    if (corner < 2) t += dy; else btm += dy;
                    guideX.Clear(); guideY.Clear();
                    if (!noSnap)
                    {
                        if (corner == 0 || corner == 3) l = SnapEdge(l, true, sel); else r = SnapEdge(r, true, sel);
                        if (corner < 2) t = SnapEdge(t, false, sel); else btm = SnapEdge(btm, false, sel);
                    }
                    float min = 8;
                    if (r - l < min) { if (corner == 0 || corner == 3) l = r - min; else r = l + min; }
                    if (btm - t < min) { if (corner < 2) t = btm - min; else btm = t + min; }
                    bool square = sel.Kind == "analog" || sel.Kind == "ring" || sel.Kind == "icon" || (ModifierKeys & Keys.Shift) != 0;
                    if (square)
                    {
                        float ratio = startRect.Width / Math.Max(1f, startRect.Height);
                        float w = r - l, h = btm - t;
                        if (w / Math.Max(1f, h) > ratio) w = h * ratio; else h = w / ratio;
                        if (corner == 0 || corner == 3) l = r - w; else r = l + w;
                        if (corner < 2) t = btm - h; else btm = t + h;
                    }
                    sel.X = (float)Math.Round(l); sel.Y = (float)Math.Round(t); sel.W = (float)Math.Round(r - l); sel.H = (float)Math.Round(btm - t);
                    Invalidate(); return;
                }
                case Drag.WidgetResize:
                {
                    if (!dragSnapped) { Snap(); dragSnapped = true; }
                    // the canvas keeps its scale while you drag, so the corner follows the mouse
                    doc.W = (int)Math.Max(80, Math.Min(900, Math.Round((startRect.Width + (e.X - dragStart.X) / cs) / 2) * 2));
                    doc.H = (int)Math.Max(50, Math.Min(900, Math.Round((startRect.Height + (e.Y - dragStart.Y) / cs) / 2) * 2));
                    Invalidate(); return;
                }
            }
            // hover
            var hb = canvas.Contains(e.Location) ? BlockAt(e.Location) : null;
            Cursor cur = Cursors.Default;
            foreach (var h in hits) if (h.R.Contains(e.Location)) { cur = h.Cur ?? Cursors.Hand; break; }
            if (sel != null) for (int i = 0; i < 4; i++) if (RectangleF.Inflate(HandleRect(ScrRect(sel), i), 4 * k, 4 * k).Contains(e.Location)) cur = i == 0 || i == 2 ? Cursors.SizeNWSE : Cursors.SizeNESW;
            if (RectangleF.Inflate(WidgetHandle(), 4 * k, 4 * k).Contains(e.Location)) cur = Cursors.SizeNWSE;
            else if (hb != null && cur == Cursors.Default) cur = Cursors.SizeAll;
            Cursor = cur;
            if (!ReferenceEquals(hb, hover)) hover = hb;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var was = drag;
            drag = Drag.None;
            guideX.Clear(); guideY.Clear();
            if (was == Drag.Palette)
            {
                if (!palMoved) AddBlock(palKind, null);
                else if (wArea.Contains(e.Location)) AddBlock(palKind, new PointF((e.X - wArea.X) / cs, (e.Y - wArea.Y) / cs));
                else if (canvas.Contains(e.Location)) AddBlock(palKind, new PointF(Math.Max(0, Math.Min(doc.W, (e.X - wArea.X) / cs)), Math.Max(0, Math.Min(doc.H, (e.Y - wArea.Y) / cs))));
                palKind = null;
            }
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            foreach (var h in hits)
                if (h.Wheel != null && h.R.Contains(e.Location)) { h.Wheel(e.Delta); Invalidate(); return; }
            if (props.Contains(e.Location))
            {
                propScroll = Math.Max(0, Math.Min(Math.Max(0, propContentH - props.Height), propScroll - e.Delta * 0.5f * k));
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); mouse = new Point(-1, -1); hover = null; Invalidate(); }

        // ---- snapping: to the widget's edges and middle, and to the other blocks' edges and middles ----
        List<float> Lines(bool xAxis, WBlock skip)
        {
            var l = new List<float> { 0, (xAxis ? doc.W : doc.H) / 2f, xAxis ? doc.W : doc.H, 12, (xAxis ? doc.W : doc.H) - 12 };
            foreach (var o in doc.Blocks)
            {
                if (o == skip) continue;
                if (xAxis) { l.Add(o.X); l.Add(o.X + o.W / 2); l.Add(o.X + o.W); }
                else { l.Add(o.Y); l.Add(o.Y + o.H / 2); l.Add(o.Y + o.H); }
            }
            return l;
        }
        float SnapX(float x, float w, WBlock b) { return Snap1(x, w, true, b, guideX); }
        float SnapY(float y, float h, WBlock b) { return Snap1(y, h, false, b, guideY); }
        float Snap1(float v, float size, bool xAxis, WBlock b, List<float> guides)
        {
            float tol = 6 * k / cs, best = tol + 1, at = v, line = 0;
            foreach (float ln in Lines(xAxis, b))
                foreach (float off in new[] { 0f, size / 2, size })
                {
                    float d = Math.Abs(v + off - ln);
                    if (d < best) { best = d; at = ln - off; line = ln; }
                }
            if (best <= tol) { guides.Add(line); return at; }
            return (float)Math.Round(v / 2) * 2;
        }
        float SnapEdge(float v, bool xAxis, WBlock b)
        {
            float tol = 6 * k / cs, best = tol + 1, at = v;
            foreach (float ln in Lines(xAxis, b)) { float d = Math.Abs(v - ln); if (d < best) { best = d; at = ln; } }
            if (best <= tol) { (xAxis ? guideX : guideY).Add(at); return at; }
            return (float)Math.Round(v / 2) * 2;
        }

        // ---- files dropped from Explorer: pictures become picture blocks, widget files are imported ----
        static List<string> FilesIn(DragEventArgs e)
        {
            var l = new List<string>();
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                foreach (var f in (string[])e.Data.GetData(DataFormats.FileDrop))
                {
                    string x = Path.GetExtension(f).ToLowerInvariant();
                    if (x == ".png" || x == ".jpg" || x == ".jpeg" || x == ".bmp" || x == ".gif" || x == ".glasswidget") l.Add(f);
                }
            return l;
        }
        void DropFiles(List<string> files, Point at)
        {
            foreach (var f in files)
            {
                if (f.EndsWith(".glasswidget", StringComparison.OrdinalIgnoreCase))
                {
                    if (!AskSave()) return;
                    var d = app.ImportMine(f);
                    if (d != null) { New(d.Clone()); isNew = false; savedText = doc.Serialize(); }
                    return;
                }
                try
                {
                    string data = MyWidgets.PictureData(f);
                    Layout2();
                    var b = AddBlockQuiet("image", wArea.Contains(at) ? new PointF((at.X - wArea.X) / cs, (at.Y - wArea.Y) / cs) : (PointF?)null);
                    b.Image = data;
                }
                catch (Exception ex) { Program.Log(ex); }
            }
            Invalidate();
        }
        WBlock AddBlockQuiet(string kind, PointF? c)
        {
            Snap();
            var b = WBlock.New(kind);
            b.X = c.HasValue ? c.Value.X - b.W / 2 : (doc.W - b.W) / 2; b.Y = c.HasValue ? c.Value.Y - b.H / 2 : (doc.H - b.H) / 2;
            doc.Blocks.Add(b); sel = b;
            return b;
        }

        // ================================================================ keys
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (editor.Visible && editor.Focused) return base.ProcessCmdKey(ref msg, keyData);
            Keys key = keyData & Keys.KeyCode;
            bool ctrl = (keyData & Keys.Control) != 0, shift = (keyData & Keys.Shift) != 0;
            if (ctrl && key == Keys.Z) { Undo(!shift); return true; }
            if (ctrl && key == Keys.Y) { Undo(false); return true; }
            if (ctrl && key == Keys.S) { Save(false); return true; }
            if (ctrl && key == Keys.D) { Duplicate(); return true; }
            if (sel != null)
            {
                float step = shift ? 10 : 1;
                if (key == Keys.Delete || key == Keys.Back) { DeleteSel(); return true; }
                if (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down)
                {
                    if (lastNudge.AddSeconds(1) < DateTime.Now) Snap();
                    lastNudge = DateTime.Now;
                    if (key == Keys.Left) sel.X -= step; else if (key == Keys.Right) sel.X += step;
                    else if (key == Keys.Up) sel.Y -= step; else sel.Y += step;
                    Invalidate(); return true;
                }
                if (key == Keys.Escape) { sel = null; Invalidate(); return true; }
            }
            else if (key == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        DateTime lastNudge = DateTime.MinValue;
    }
}
