// GlassDesk 3.5 - the code editor: write a widget on the left, see it live on the right, with every function explained below it.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace GlassDesk
{
    /// <summary>A calm, solid window with a title row, for the code editor and the marketplace. Everything in it is drawn by hand.</summary>
    internal class PlainForm : GlassForm
    {
        protected class Hit { public RectangleF R; public Action Click; public Cursor C; public string Tip; }
        protected readonly List<Hit> hits = new List<Hit>(); protected Point mouse = new Point(-1, -1); protected Theme CT; bool winDrag; Point from, at;
        protected virtual float HeadH { get { return 60 * k; } }
        protected Color Bg, Side, Line, Ink, Sub, Fill, Blue;
        public PlainForm(App app) : base(app)
        {
            ShowInTaskbar = true; if (app.AppIcon != null) Icon = app.AppIcon; CT = app.CardTheme; bool d = T.Dark;
            Bg = d ? Color.FromArgb(28, 28, 31) : Color.FromArgb(255, 255, 255); Side = d ? Color.FromArgb(38, 38, 42) : Color.FromArgb(244, 244, 247); Line = d ? Color.FromArgb(255, 56, 56, 61) : Color.FromArgb(255, 226, 226, 231);
            Ink = CT.Text; Sub = CT.SubText; Fill = d ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(16, 0, 0, 0); Blue = Sys.Get("blue", d); BackColor = Bg;
        }
        protected void Center(int w, int h) { var wa = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.FromPoint(Cursor.Position).WorkingArea; w = Math.Min((int)(w * k), wa.Width - 20); h = Math.Min((int)(h * k), wa.Height - 20); Size = new Size(w, h); Location = new Point(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2); }
        protected bool Hot(RectangleF r) { return r.Contains(mouse); }
        protected void On(RectangleF r, Action click) { hits.Add(new Hit { R = r, Click = click, C = Cursors.Hand }); }
        protected float Say(Graphics g, string s, float px, string weight, Color c, float x, float y, float w, int align) { if (string.IsNullOrEmpty(s) || w < 1) return 0; var f = MacType.For(s, MacType.Pick(CT, px * k, weight, px)); using (var b = new SolidBrush(c)) g.DrawString(s, f, b, new RectangleF(x, y, w, f.Size * 1.36f), MacType.Fmt(align, false, false)); return Math.Min(w, MacType.Width(g, s, f)); }
        protected float Para(Graphics g, string s, float px, string weight, Color c, float x, float y, float w, float maxH) { var f = MacType.For(s, MacType.Pick(CT, px * k, weight, px)); float h = Math.Min(maxH, g.MeasureString(s, f, new SizeF(w, 10000), MacType.Fmt(0, false, true)).Height + 2); using (var b = new SolidBrush(c)) g.DrawString(s, f, b, new RectangleF(x, y, w, h), MacType.Fmt(0, false, true)); return h; }
        protected float WidthOf(Graphics g, string s, float px, string weight) { return MacType.Width(g, s, MacType.Pick(CT, px * k, weight, px)); }
        /// <summary>A pill button. Returns its left edge; x is its right edge.</summary>
        protected float Pill(Graphics g, string s, float right, float y, bool main, Action click) { float w = WidthOf(g, s, 13, "semibold") + 28 * k; var r = new RectangleF(right - w, y, w, 32 * k); PillAt(g, s, r, main, click); return r.X; }
        protected void PillAt(Graphics g, string s, RectangleF r, bool main, Action click)
        {
            Color c = main ? Blue : Fill; Gfx.FillRound(g, c, r, r.Height / 2); if (click != null && Hot(r)) Gfx.FillRound(g, Color.FromArgb(24, T.Dark || main ? Color.White : Color.Black), r, r.Height / 2);
            var f = MacType.For(s, MacType.Pick(CT, 13 * k, "semibold", 13)); using (var b = new SolidBrush(main ? Color.White : click == null ? Sub : Ink)) g.DrawString(s, f, b, r, MacType.Fmt(1, true, false)); if (click != null) On(r, click);
        }
        protected override void PaintAll(Graphics g) { hits.Clear(); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; g.Clear(Bg); Body(g); var c = new RectangleF(Width - 44 * k, (HeadH - 30 * k) / 2, 30 * k, 30 * k); Close(g, c, Hot(c)); On(c, delegate { Close(); }); using (var pen = new Pen(Line)) using (var p = Gfx.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Native.IsWindows && Native.WinBuild >= 22000 ? 8 * k : Radius)) g.DrawPath(pen, p); }
        protected virtual void Body(Graphics g) { }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); if (winDrag) { Location = new Point(at.X + Cursor.Position.X - from.X, at.Y + Cursor.Position.Y - from.Y); return; }
            mouse = e.Location; Cursor c = Cursors.Default; for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].R.Contains(mouse)) { c = hits[i].C; break; } if (Cursor != c) Cursor = c; Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); mouse = new Point(-1, -1); Invalidate(); }
        protected virtual bool Pressed(Point p) { return false; }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return; mouse = e.Location;
            for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].R.Contains(e.Location)) { hits[i].Click(); Invalidate(); return; }
            if (Pressed(e.Location)) return; if (e.Y < HeadH) { winDrag = true; from = Cursor.Position; at = Location; Capture = true; }
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); winDrag = false; }
    }

    internal class CodeStudio : PlainForm
    {
        readonly CodeBox box = new CodeBox(); readonly Timer wait = new Timer { Interval = 350 }, second = new Timer { Interval = 1000 };
        WDesign doc; string saved; bool isNew; WidgetCode run; bool light; string note, problem; int problemLine; string toast; float docScroll, docH; RectangleF view, info, docs, wArea; float ws; WidgetCode.TapArea hotTap;
        float LeftW { get { return (float)Math.Round(Width * 0.56f); } }
        float StatusH { get { return 38 * k; } }

        public CodeStudio(App app) : base(app)
        {
            Text = Lang.L("Code editor"); Center(1220, 780); light = !T.Dark; box.K = k; box.Dark = T.Dark; box.Accent = Blue; Controls.Add(box); Place();
            box.Edited = delegate { wait.Stop(); wait.Start(); Invalidate(); }; wait.Tick += delegate { wait.Stop(); Check(); };
            second.Tick += delegate { if (run == null) return; if (doc.UsesStats && !app.Paused) app.Stats.Sample(); if (run.Due(app.Now)) { run.Run(!light); Problem(); } Invalidate(Rectangle.Round(view)); }; second.Start();
            New(Template("hello"));
        }
        protected override void Dispose(bool d) { if (d) { wait.Dispose(); second.Dispose(); } base.Dispose(d); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (box != null) Place(); }
        void Place() { if (Width < 100) return; box.Bounds = Rectangle.FromLTRB((int)(1 * k), (int)HeadH + 1, (int)LeftW, Height - (int)StatusH); }

        // ---- documents ----
        public static readonly string[][] Templates = { new[] { "hello", "Hello" }, new[] { "clock", "Clock with a ring" }, new[] { "counter", "Buttons that remember" }, new[] { "internet", "Data from the internet" }, new[] { "chart", "Chart" } };
        public static string Template(string id) { using (var s = typeof(CodeStudio).Assembly.GetManifestResourceStream("GlassDesk.code." + id + ".js")) { if (s == null) return "function draw() {\n  text(\"Hello\", 20, 20)\n}\n"; using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd().Replace("\r", ""); } }
        void New(string code) { doc = new WDesign { Code = code, Name = Lang.L("My widget") }; doc.Blocks.Clear(); isNew = true; saved = null; box.Code = code; Check(); }
        public void Open(WDesign d, bool copy) { if (!AskSave()) return; doc = d.Clone(); isNew = copy; if (copy) { doc.Id = WDesign.NewId(); doc.Imported = false; doc.Allowed.Clear(); doc.StoreId = doc.StoreHash = ""; } saved = copy ? null : doc.Code; box.Code = doc.Code; Check(); }
        public void LoadForTest(string code) { New(code); }
        public CodeBox Box { get { return box; } }
        public string TestState { get { return "error=" + problem + "\nline=" + problemLine + "\nname=" + doc.Name + "\nsize=" + doc.W + "x" + doc.H + "\nview=" + wArea.X + "," + wArea.Y + "," + ws.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\ntaps=" + (run != null ? run.Taps.Count : 0) + "\nsaved=" + (saved == box.Code) + "\n"; } }
        bool Dirty { get { return saved == null ? box.CanUndo : saved != box.Code; } }
        bool AskSave()
        {
            if (app.Preview || doc == null || !Dirty) return true;
            var r = MessageBox.Show(string.Format(Lang.L("Save the changes to “{0}”?"), doc.Name), Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question); if (r == DialogResult.Cancel) return false; return r != DialogResult.Yes || Save(false);
        }
        protected override void OnFormClosing(FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing && !AskSave()) { e.Cancel = true; return; } base.OnFormClosing(e); }

        /// <summary>Reads the script, and if it's fine, shows it. If not, the last good picture stays and the mistake is explained below the code.</summary>
        void Check()
        {
            string code = box.Code; problem = null; problemLine = 0;
            try { var m = WidgetCode.Inspect(app, code); doc.Code = code; string nm = doc.Name; WidgetCode.Apply(doc, m); if (string.IsNullOrEmpty(m.Name)) doc.Name = nm; if (run != null) { run.Changed = null; run.SaveStore(true); } run = new WidgetCode(app, doc) { Sample = app.Preview }; var mine = run; run.Changed = delegate { try { if (IsHandleCreated) BeginInvoke(new Action(delegate { if (run != mine) return; run.Run(!light); Problem(); Invalidate(); })); } catch { } }; run.Run(!light); Problem(); hotTap = null; }
            catch (ScriptError ex) { problem = ex.Message; problemLine = ex.Line; }
            catch (Exception ex) { Program.Log(ex); problem = ex.Message; }
            box.ErrorLine = problemLine; box.Invalidate(); Invalidate();
        }
        void Problem() { if (run != null && run.Error != null) { problem = run.Error; problemLine = run.ErrorLine; } else { problem = null; problemLine = 0; } if (box.ErrorLine != problemLine) { box.ErrorLine = problemLine; box.Invalidate(); } }
        bool Save(bool show)
        {
            wait.Stop(); Check(); if (problem != null && doc.Code != box.Code) { Toast(Lang.L("Fix the mistake first, then save")); return false; }
            try { doc.Blocks.Clear(); app.PutOnDesktop(doc.Clone(), show || !isNew && app.IsOnDesktop(doc.Id)); saved = box.Code; isNew = false; Toast(Lang.L(show ? "It's on your desktop" : "Saved")); return true; }
            catch (Exception ex) { Program.Log(ex); MessageBox.Show(Lang.L("Couldn't save the widget.") + "\n" + ex.Message, Text); return false; }
        }
        void Toast(string s) { toast = s; Invalidate(); var t = new Timer { Interval = 2000 }; t.Tick += delegate { t.Dispose(); toast = null; Invalidate(); }; t.Start(); }

        protected override bool ProcessCmdKey(ref Message m, Keys d)
        {
            if (d == (Keys.Control | Keys.S)) { Save(false); return true; } if (d == Keys.F5) { Check(); return true; } if (d == Keys.Escape && !box.Focused) { Close(); return true; } return base.ProcessCmdKey(ref m, d);
        }
        void NewMenu2() { var m = app.NewMenu(); foreach (var t in Templates) { string id = t[0]; m.Items.Add(Lang.L(t[1]), null, delegate { if (AskSave()) New(Template(id)); }); } m.Items.Add(new ToolStripSeparator()); m.Items.Add(Lang.L("With blocks, no code…"), null, delegate { app.OpenStudio(null); }); m.Show(Cursor.Position); }
        void OpenMenu() { var m = app.NewMenu(); int n = 0; foreach (var d in app.MyDesigns()) { if (!d.IsCode) continue; n++; var dd = d; m.Items.Add(d.Name, null, delegate { Open(dd, false); }); } if (n == 0) m.Items.Add(new ToolStripMenuItem(Lang.L("You haven't made a widget yet")) { Enabled = false }); m.Show(Cursor.Position); }
        void ShareMenu()
        {
            var m = app.NewMenu(); m.Items.Add(Lang.L("Submit to the marketplace…"), null, delegate { if (problem == null) app.SubmitWidget(doc, this); else Toast(Lang.L("Fix the mistake first, then save")); }); m.Items.Add(Lang.L("Export this widget…"), null, delegate { app.ExportMine(doc); }); m.Items.Add(Lang.L("Copy the code"), null, delegate { try { Clipboard.SetText(box.Code); } catch { } });
            if (!isNew) { m.Items.Add(new ToolStripSeparator()); m.Items.Add(Lang.L("Delete this widget…"), null, delegate { if (MessageBox.Show(string.Format(Lang.L("Delete “{0}”? This can't be undone (export it first to keep a copy)."), doc.Name), Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return; app.DeleteMine(doc.Id); New(Template("hello")); }); } m.Show(Cursor.Position);
        }

        // ---- drawing ----
        Bitmap wall; Size wallFor;
        protected override void Body(Graphics g)
        {
            float lw = LeftW, hh = HeadH; using (var b = new SolidBrush(Side)) { g.FillRectangle(b, 0, 0, Width, hh); g.FillRectangle(b, lw, hh, Width - lw, Height - hh); g.FillRectangle(b, 0, Height - StatusH, lw, StatusH); }
            using (var pen = new Pen(Line)) { g.DrawLine(pen, 0, hh, Width, hh); g.DrawLine(pen, lw, hh, lw, Height); g.DrawLine(pen, 0, Height - StatusH, lw, Height - StatusH); }
            var ic = new RectangleF(18 * k, hh / 2 - 15 * k, 30 * k, 30 * k); using (var p = MacCard.Smooth(ic, 8 * k)) MacCard.Fill(g, p, ic, Sys.Get("indigo", true), Sys.Get("purple", true)); Say(g, "{ }", 14, "bold", Color.White, ic.X, ic.Y + 5.5f * k, ic.Width, 1);
            Say(g, doc.Name + (Dirty ? "  •" : ""), 16, "semibold", Ink, 60 * k, hh / 2 - 19 * k, 300 * k, 0); Say(g, Lang.L("Code editor"), 11.5f, "regular", Sub, 60 * k, hh / 2 + 3 * k, 300 * k, 0);
            float x = Width - 56 * k, y = (hh - 32 * k) / 2; x = Pill(g, Lang.L("Put on desktop"), x, y, true, delegate { Save(true); }) - 8 * k; x = Pill(g, Lang.L("Save"), x, y, false, delegate { Save(false); }) - 16 * k; x = Pill(g, Lang.L("Share") + "  ▾", x, y, false, ShareMenu) - 8 * k; x = Pill(g, Lang.L("Open") + "  ▾", x, y, false, OpenMenu) - 8 * k; Pill(g, Lang.L("New") + "  ▾", x, y, false, NewMenu2);

            // status under the code
            float sy = Height - StatusH; Color sc = problem != null ? Sys.Get("red", T.Dark) : Sys.Get("green", T.Dark); using (var b = new SolidBrush(sc)) g.FillEllipse(b, 18 * k, sy + StatusH / 2 - 4 * k, 8 * k, 8 * k);
            string st = problem == null ? Lang.L("Running") : (problemLine > 0 ? string.Format(Lang.L("Line {0}"), problemLine) + ":  " : "") + problem; Say(g, st, 12.5f, problem != null ? "semibold" : "regular", problem != null ? sc : Sub, 34 * k, sy + StatusH / 2 - 8.5f * k, lw - 50 * k, 0); if (problemLine > 0) { int pl = problemLine; On(new RectangleF(0, sy, lw, StatusH), delegate { box.GoTo(pl); }); }

            // the widget, live, on your wallpaper
            view = new RectangleF(lw + 1, hh + 1, Width - lw - 2, (Height - hh) * 0.46f); if (wall == null || wallFor != Size) { if (wall != null) wall.Dispose(); wallFor = Size; wall = new Bitmap((int)view.Width, (int)view.Height); using (var q = Graphics.FromImage(wall)) { var scr = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.PrimaryScreen.Bounds; var src = Backdrop.For(scr, 1); float z = Math.Max(view.Width / src.Width, view.Height / src.Height); q.InterpolationMode = InterpolationMode.HighQualityBicubic; q.DrawImage(src, (view.Width - src.Width * z) / 2, (view.Height - src.Height * z) / 2, src.Width * z, src.Height * z); } }
            g.DrawImageUnscaled(wall, (int)view.X, (int)view.Y);
            ws = Math.Min(k * 1.2f, Math.Min((view.Width - 60 * k) / doc.W, (view.Height - 50 * k) / doc.H)); wArea = new RectangleF((float)Math.Round(view.X + (view.Width - doc.W * ws) / 2), (float)Math.Round(view.Y + (view.Height - doc.H * ws) / 2), doc.W * ws, doc.H * ws);
            if (run != null) CodePicture.Draw(g, run, wArea, ws, app.CardVariant(!light), hotTap);
            var lr = new RectangleF(view.Right - 42 * k, view.Y + 12 * k, 30 * k, 30 * k); Gfx.FillRound(g, Color.FromArgb(Hot(lr) ? 150 : 110, 20, 20, 24), lr, 15 * k); WRender.Glyph(g, light ? "moon" : "sun", RectangleF.Inflate(lr, -8 * k, -8 * k), Color.White); On(lr, delegate { light = !light; if (run != null) run.Run(!light); });
            if (toast != null) { float tw = WidthOf(g, toast, 13, "semibold") + 32 * k; var tr = new RectangleF(view.X + (view.Width - tw) / 2, view.Bottom - 46 * k, tw, 32 * k); Gfx.FillRound(g, Color.FromArgb(230, 24, 24, 28), tr, 16 * k); Say(g, toast, 13, "semibold", Color.White, tr.X, tr.Y + 7 * k, tw, 1); }

            // what the widget may do
            float ix = lw + 20 * k, iy = view.Bottom + 13 * k, iw = Width - ix - 20 * k; info = new RectangleF(lw, view.Bottom, Width - lw, 44 * k);
            string facts = doc.W + " × " + doc.H + "   ·   " + string.Format(Lang.L(doc.Refresh == 1 ? "every second" : "every {0} seconds"), doc.Refresh) + "   ·   " + (doc.Hosts.Count > 0 ? string.Join(", ", doc.Hosts.ToArray()) : Lang.L("no internet")) + (doc.Uses2.Count > 0 ? "   ·   " + string.Join(", ", doc.Uses2.ToArray()) : ""); Say(g, facts, 12, "regular", Sub, ix, iy + 1 * k, iw, 0);
            using (var pen = new Pen(Line)) g.DrawLine(pen, lw, info.Bottom, Width, info.Bottom);

            // every function; a click writes it into the code
            docs = new RectangleF(lw + 1, info.Bottom + 1, Width - lw - 2, Height - info.Bottom - 2); var cs = g.Save(); g.SetClip(docs); float dy = docs.Y + 14 * k - docScroll; string group = null;
            foreach (var d in Docs)
            {
                if (d[0] != group) { if (group != null) dy += 10 * k; group = d[0]; if (dy > docs.Y - 30 * k && dy < docs.Bottom) Say(g, Lang.L(group), 14, "semibold", Ink, ix, dy, iw, 0); dy += 26 * k; }
                var rr = new RectangleF(lw + 10 * k, dy - 4 * k, Width - lw - 26 * k, 40 * k);
                if (rr.Bottom > docs.Y && rr.Y < docs.Bottom)
                {
                    if (Hot(rr) && docs.Contains(mouse)) Gfx.FillRound(g, Fill, rr, 9 * k);
                    var mf = Gfx.F(Theme.Pick("Cascadia Mono", "Consolas", "DejaVu Sans Mono"), 12.5f * k, FontStyle.Regular); using (var b = new SolidBrush(T.Dark ? Color.FromArgb(103, 183, 220) : Color.FromArgb(11, 98, 150))) g.DrawString(d[1], mf, b, new RectangleF(ix, dy, iw - 10 * k, 18 * k), MacType.Fmt(0, false, false));
                    Say(g, Lang.L(d[2]), 12, "regular", Sub, ix, dy + 17 * k, iw - 10 * k, 0); string snip = d[3]; if (rr.Y > docs.Y - 10 * k) On(rr, delegate { box.Insert(snip + "\n"); });
                }
                dy += 42 * k;
            }
            docH = dy + docScroll - docs.Y + 10 * k; g.Restore(cs); if (docH > docs.Height) { float th = Math.Max(30 * k, docs.Height * docs.Height / docH); Gfx.FillRound(g, Color.FromArgb(60, T.Dark ? Color.White : Color.Black), new RectangleF(Width - 10 * k, docs.Y + 4 * k + (docs.Height - 8 * k - th) * docScroll / Math.Max(1, docH - docs.Height), 5 * k, th), 2.5f * k); }
        }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (docs.Contains(e.Location)) { docScroll = Math.Max(0, Math.Min(Math.Max(0, docH - docs.Height), docScroll - e.Delta * 0.6f * k)); Invalidate(); } }
        PointF Unit(Point p) { return new PointF((p.X - wArea.X) / ws, (p.Y - wArea.Y) / ws); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); var t = run != null && wArea.Contains(e.Location) ? run.TapAt(Unit(e.Location)) : null; if (t != null) Cursor = Cursors.Hand; hotTap = t; }
        protected override bool Pressed(Point p)
        {
            if (run == null || !wArea.Contains(p)) return view.Contains(p); if (run.Click(Unit(p))) { Problem(); string to = run.TakeOpening(); if (to != null) MyWidgets.Run(app, doc, new WBlock { Target = to }); hotTap = run.TapAt(Unit(p)); Invalidate(); } return true;
        }

        /// <summary>Group, how it's written, what it does, and what a click adds.</summary>
        public static readonly string[][] Docs =
        {
            new[] { "Start here", "widget({ name, size, refresh })", "About your widget. size: small, medium, large or [w, h]", "widget({ name: \"My widget\", size: \"medium\", refresh: 60 })" },
            new[] { "Start here", "function draw() { … }", "Draws the widget. Runs again every “refresh” seconds", "function draw() {\n  text(\"Hello\", 20, 20)\n}" },
            new[] { "Start here", "width, height, dark", "The widget's size, and whether it's on the dark look", "rect(0, 0, width, height, { color: dark ? \"#111\" : \"#eee\" })" },
            new[] { "Draw", "text(words, x, y, { size, weight, color, align, width })", "Words. weight: light, regular, semibold, bold", "text(\"Hello\", 20, 20, { size: 18, weight: \"semibold\" })" },
            new[] { "Draw", "rect(x, y, w, h, { color, radius, stroke, line })", "A box, with round corners if you like", "rect(20, 20, 80, 40, { color: \"blue\", radius: 12 })" },
            new[] { "Draw", "circle(x, y, r, { color, stroke, line })", "A circle around x, y", "circle(60, 60, 20, { color: \"orange\" })" },
            new[] { "Draw", "line(x1, y1, x2, y2, { color, line, dash })", "A line", "line(20, 80, 200, 80, { color: \"track\", line: 1 })" },
            new[] { "Draw", "shape(points, { color, fill, line, smooth, closed })", "A line through many points: charts, waves", "shape([[20, 90], [80, 40], [140, 70]], { color: \"green\", smooth: true })" },
            new[] { "Draw", "ring(x, y, r, value, { color, line, from, sweep })", "A progress ring. value goes from 0 to 1", "ring(70, 70, 40, 0.6, { color: \"green\", line: 9 })" },
            new[] { "Draw", "bar(x, y, w, value, { color, height })", "A progress bar. value goes from 0 to 1", "bar(20, 120, 200, 0.4, { color: \"blue\" })" },
            new[] { "Draw", "icon(name, x, y, size, { color })", "heart, star, sun, moon, bolt, check, clock, drop, flame, leaf…", "icon(\"star\", 20, 20, 24, { color: \"yellow\" })" },
            new[] { "Draw", "background(color)", "Fills the whole widget with a color or a gradient", "background(gradient([\"#5e5ce6\", \"#bf5af2\"]))" },
            new[] { "Colors", "text, secondary, track, accent, white, black", "Change with the light and dark look by themselves", "\"secondary\"" },
            new[] { "Colors", "red orange yellow green mint teal cyan blue …", "Also indigo, purple, pink, brown, gray, or \"#ff8800\"", "\"orange\"" },
            new[] { "Colors", "gradient([a, b], angle)", "From one color to the next", "gradient([\"#ff7a4a\", \"#ec3468\"], 90)" },
            new[] { "Colors", "alpha(color, 0.5)", "The same color, see-through", "alpha(\"blue\", 0.3)" },
            new[] { "Clicks", "button(words, x, y, w, h, () => { … }, { color, icon, style })", "A button. style: tinted, filled or plain", "button(\"Click\", 20, 110, 90, 32, () => {\n  store.set(\"count\", store.get(\"count\", 0) + 1)\n})" },
            new[] { "Clicks", "tap(x, y, w, h, () => { … })", "Makes any place clickable", "tap(0, 0, width, height, () => { })" },
            new[] { "Clicks", "open(\"https://…\")", "Opens a web page. Only inside a button or tap", "open(\"https://example.com\")" },
            new[] { "Remember", "store.get(name, start, example)   store.set(name, value)", "Kept even after a restart. example is for the marketplace picture", "store.get(\"count\", 0)" },
            new[] { "Time", "now()   format(date, \"HH:mm\")", "The time. Also \"dddd\", \"d MMMM\", \"HH:mm:ss\"", "format(now(), \"HH:mm\")" },
            new[] { "Time", "timeIn(\"Tokyo\")", "The time in another city: London, New York, Dubai, Sydney…", "timeIn(\"Tokyo\")" },
            new[] { "Your PC", "system().cpu  .memory  .disk  .battery", "Numbers from 0 to 1. battery is null without one", "system().cpu" },
            new[] { "Your PC", "weather().temp  .high  .low  .city  .text", "Needs uses: [\"weather\"] in widget({ … })", "weather()" },
            new[] { "Your PC", "music().title  .artist  .playing", "Needs uses: [\"music\"] in widget({ … })", "music()" },
            new[] { "Internet", "load(\"https://…\", seconds)", "Data from a site (null until it's there). Needs sites: [\"…\"]", "const data = load(\"https://api.example.com/data\", 300)\n  if (!data) { text(\"Loading…\", 20, 20); return }" },
        };
    }

    internal static class CodePicture
    {
        /// <summary>A code widget on its card, anywhere: the editor, the marketplace.</summary>
        public static void Draw(Graphics g, WidgetCode run, RectangleF a, float s, Theme t, WidgetCode.TapArea hot)
        {
            float rad = MacCard.Radius * s; var old = g.TextRenderingHint; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; MacCard.Draw(g, a, rad, t.Dark, s);
            using (var p = MacCard.Smooth(a, rad)) { if (run.HasBack) { run.PaintBack(g, p, a, t); MacCard.Edge(g, a, rad, t.Dark); } run.Paint(g, a, s, t, hot, p); } g.TextRenderingHint = old;
        }
        public static void Draw(Graphics g, WDesign d, WidgetCode run, App app, RectangleF a, float s, Theme t) { if (run != null) { Draw(g, run, a, s, t, null); return; } var old = g.TextRenderingHint; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; MacCard.Draw(g, a, MacCard.Radius * s, t.Dark, s); WRender.Draw(g, d, a, s, t, app, false); g.TextRenderingHint = old; }
    }
}
