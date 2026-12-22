// GlassDesk 3.5 - the text editor inside the code editor: colors, line numbers, undo, and a mark on the line with a mistake.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using System.Windows.Forms;

namespace GlassDesk
{
    internal class CodeBox : Control
    {
        readonly List<string> L = new List<string> { "" };
        int cx, cy, ax, ay, wantX = -1;                 // the caret and the other end of the selection (column, line)
        float scX; int top; bool selecting, barDrag; float barOff; bool caretOn = true;
        class State { public string T; public int X, Y; }
        readonly List<State> undo = new List<State>(), redo = new List<State>(); string lastKind = ""; int lastAt;
        readonly Timer blink = new Timer { Interval = 530 };
        public bool Dark = true; public float K = 1; public int ErrorLine; public Color Accent = Color.DodgerBlue;
        public Action Edited;
        Font font; float cw, lh; readonly StringFormat sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap };

        public CodeBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.IBeam; TabStop = true; blink.Tick += delegate { caretOn = !caretOn; Invalidate(); };
        }
        protected override void Dispose(bool d) { if (d) blink.Dispose(); base.Dispose(d); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); caretOn = true; blink.Start(); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); blink.Stop(); caretOn = false; Invalidate(); }

        public string Code
        {
            get { return string.Join("\n", L.ToArray()); }
            set { Fill(value); undo.Clear(); redo.Clear(); cx = cy = ax = ay = 0; top = 0; scX = 0; lastKind = ""; Invalidate(); }
        }
        void Fill(string s) { L.Clear(); L.AddRange((s ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "  ").Split('\n')); }
        public bool CanUndo { get { return undo.Count > 0; } }
        public bool CanRedo { get { return redo.Count > 0; } }
        public int CaretLine { get { return cy + 1; } }

        // ---- fonts and places ----
        void Fonts(Graphics g)
        {
            if (font != null) return; string n = "Consolas"; foreach (var c in new[] { "Cascadia Mono", "Cascadia Code", "Consolas", "DejaVu Sans Mono", "Courier New" }) if (Theme.Pick(c, "") == c) { n = c; break; }
            font = Gfx.F(n, 13.5f * K, FontStyle.Regular); cw = g.MeasureString("0000000000", font, PointF.Empty, sf).Width / 10f; lh = (float)Math.Ceiling(font.GetHeight(g) * 1.28f);
        }
        void Need() { if (font == null) using (var g = CreateGraphics()) Fonts(g); }
        float Gut { get { return 46 * K; } }
        int Rows { get { return Math.Max(1, (int)((Height - 12 * K) / Math.Max(1, lh))); } }
        static bool Plain(string s) { foreach (char c in s) if (c > 0x24f) return false; return true; }
        float XOf(Graphics g, string s, int col) { col = Math.Min(col, s.Length); if (Plain(s)) return col * cw; return col == 0 ? 0 : g.MeasureString(s.Substring(0, col), font, PointF.Empty, sf).Width; }
        void At(Point p, out int x, out int y)
        {
            Need(); y = Math.Max(0, Math.Min(L.Count - 1, top + (int)Math.Floor((p.Y - 8 * K) / lh))); float px = p.X - Gut - 10 * K + scX; string s = L[y];
            if (Plain(s)) { x = Math.Max(0, Math.Min(s.Length, (int)Math.Round(px / cw))); return; }
            using (var g = CreateGraphics()) { x = 0; while (x < s.Length && XOf(g, s, x + 1) - cw / 2 < px) x++; }
        }
        void Show2()
        {
            Need(); if (cy < top) top = cy; if (cy >= top + Rows) top = cy - Rows + 1; top = Math.Max(0, Math.Min(top, Math.Max(0, L.Count - 1)));
            float x; using (var g = CreateGraphics()) x = XOf(g, L[cy], cx); float w = Width - Gut - 40 * K; if (x < scX) scX = Math.Max(0, x - 40 * K); if (x > scX + w) scX = x - w; caretOn = true; Invalidate();
        }

        // ---- selection and edits ----
        bool Has { get { return cx != ax || cy != ay; } }
        void Order(out int x0, out int y0, out int x1, out int y1) { bool f = ay < cy || ay == cy && ax <= cx; x0 = f ? ax : cx; y0 = f ? ay : cy; x1 = f ? cx : ax; y1 = f ? cy : ay; }
        string Selected()
        {
            int x0, y0, x1, y1; Order(out x0, out y0, out x1, out y1); if (y0 == y1) return L[y0].Substring(x0, x1 - x0);
            var b = new StringBuilder(L[y0].Substring(x0)); for (int i = y0 + 1; i < y1; i++) b.Append('\n').Append(L[i]); return b.Append('\n').Append(L[y1].Substring(0, x1)).ToString();
        }
        void Mark(string kind)
        {
            // typing one word is one step back, not one step for each letter
            if (kind != "type" || lastKind != "type" || Environment.TickCount - lastAt > 1200) { undo.Add(new State { T = Code, X = cx, Y = cy }); if (undo.Count > 200) undo.RemoveAt(0); }
            lastKind = kind; lastAt = Environment.TickCount; redo.Clear();
        }
        void Cut0() { if (!Has) return; int x0, y0, x1, y1; Order(out x0, out y0, out x1, out y1); string s = L[y0].Substring(0, x0) + L[y1].Substring(x1); L.RemoveRange(y0, y1 - y0 + 1); L.Insert(y0, s); cx = ax = x0; cy = ay = y0; }
        void Put(string s)
        {
            Cut0(); var p = s.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "  ").Split('\n'); string l = L[cy], tail = l.Substring(cx);
            if (p.Length == 1) { L[cy] = l.Substring(0, cx) + p[0] + tail; cx += p[0].Length; }
            else { L[cy] = l.Substring(0, cx) + p[0]; for (int i = 1; i < p.Length; i++) L.Insert(cy + i, p[i]); cy += p.Length - 1; cx = p[p.Length - 1].Length; L[cy] += tail; }
            ax = cx; ay = cy;
        }
        void Done() { ErrorLine = 0; wantX = -1; Show2(); if (Edited != null) Edited(); }
        public void Insert(string s) { Mark("insert"); if (cx > 0 && L[cy].Trim().Length > 0 && s.EndsWith("\n")) { cx = ax = L[cy].Length; ay = cy; s = "\n" + Indent(L[cy]) + s.TrimEnd('\n'); } else s = s.TrimEnd('\n'); Put(s); Done(); Focus(); }
        static string Indent(string l) { int n = 0; while (n < l.Length && l[n] == ' ') n++; return l.Substring(0, n); }
        public void Undo(bool back)
        {
            var from = back ? undo : redo; var to = back ? redo : undo; if (from.Count == 0) return; to.Add(new State { T = Code, X = cx, Y = cy });
            var s = from[from.Count - 1]; from.RemoveAt(from.Count - 1); Fill(s.T); cy = ay = Math.Min(s.Y, L.Count - 1); cx = ax = Math.Min(s.X, L[cy].Length); lastKind = ""; Done();
        }
        public void GoTo(int line) { cy = ay = Math.Max(0, Math.Min(L.Count - 1, line - 1)); cx = ax = L[cy].Length; top = Math.Max(0, cy - Rows / 2); Show2(); Focus(); }

        protected override bool IsInputKey(Keys k) { return true; }
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e); char c = e.KeyChar; if (c < 32 || c == 127 || (ModifierKeys & Keys.Control) != 0 && (ModifierKeys & Keys.Alt) == 0) return; e.Handled = true;
            Mark(c == ' ' ? "space" : "type"); string l = L[cy];
            if ((c == '}' || c == ']') && !Has && l.Trim().Length == 0 && cx == l.Length && cx >= 2) { L[cy] = l.Substring(2); cx -= 2; ax = cx; }      // a closing bracket moves back out
            Put(c.ToString()); Done();
        }
        void Move2(int x, int y, bool keep) { cy = Math.Max(0, Math.Min(L.Count - 1, y)); cx = Math.Max(0, Math.Min(L[cy].Length, x)); if (!keep) { ax = cx; ay = cy; } lastKind = ""; Show2(); }
        static bool Word(char c) { return char.IsLetterOrDigit(c) || c == '_' || c == '$'; }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if (e.Handled) return; bool sh = e.Shift, ctl = e.Control && !e.Alt; int x = cx, y = cy; e.Handled = true;
            if (e.KeyCode != Keys.Up && e.KeyCode != Keys.Down && e.KeyCode != Keys.PageUp && e.KeyCode != Keys.PageDown) wantX = -1; else if (wantX < 0) wantX = cx;
            switch (e.KeyCode)
            {
                case Keys.Left: if (Has && !sh && !ctl) { int x0, y0, x1, y1; Order(out x0, out y0, out x1, out y1); Move2(x0, y0, false); break; } if (x == 0) { if (y > 0) Move2(int.MaxValue, y - 1, sh); else Move2(0, 0, sh); break; } if (ctl) { x--; while (x > 0 && !Word(L[y][x])) x--; while (x > 0 && Word(L[y][x - 1])) x--; } else x--; Move2(x, y, sh); break;
                case Keys.Right: if (Has && !sh && !ctl) { int x0, y0, x1, y1; Order(out x0, out y0, out x1, out y1); Move2(x1, y1, false); break; } if (x == L[y].Length) { if (y < L.Count - 1) Move2(0, y + 1, sh); else Move2(x, y, sh); break; } if (ctl) { while (x < L[y].Length && Word(L[y][x])) x++; while (x < L[y].Length && !Word(L[y][x])) x++; } else x++; Move2(x, y, sh); break;
                case Keys.Up: Move2(wantX, y - 1, sh); break; case Keys.Down: Move2(wantX, y + 1, sh); break; case Keys.PageUp: top = Math.Max(0, top - Rows); Move2(wantX, y - Rows, sh); break; case Keys.PageDown: top += Rows; Move2(wantX, y + Rows, sh); break;
                case Keys.Home: { int ind = Indent(L[y]).Length; Move2(ctl ? 0 : x == ind ? 0 : ind, ctl ? 0 : y, sh); break; } case Keys.End: Move2(int.MaxValue, ctl ? L.Count - 1 : y, sh); break;
                case Keys.Back: Mark("back"); if (!Has) { if (x == 0) { if (y == 0) return; ax = L[y - 1].Length; ay = y - 1; } else { int n = 1; if (ctl) { while (x - n > 0 && !Word(L[y][x - n])) n++; while (x - n > 0 && Word(L[y][x - n - 1])) n++; } else if (x >= 2 && x % 2 == 0 && L[y].Substring(0, x).Trim().Length == 0) n = 2; ax = x - n; ay = y; } } Cut0(); Done(); break;
                case Keys.Delete: Mark("del"); if (!Has) { if (x == L[y].Length) { if (y == L.Count - 1) return; ax = 0; ay = y + 1; } else ax = x + 1; } Cut0(); Done(); break;
                case Keys.Enter: { Mark("enter"); Cut0(); string l = L[cy], before = l.Substring(0, cx), ind = Indent(before); bool open = before.TrimEnd().EndsWith("{") || before.TrimEnd().EndsWith("[") || before.TrimEnd().EndsWith("("); string rest = l.Substring(cx).TrimStart(); if (open && rest.Length > 0 && "}])".IndexOf(rest[0]) >= 0) { Put("\n" + ind + "  \n" + ind); cy--; cx = ax = ind.Length + 2; ay = cy; } else Put("\n" + ind + (open ? "  " : "")); Done(); break; }
                case Keys.Tab:
                {
                    Mark("tab"); if (!Has && !sh) { Put(x % 2 == 0 ? "  " : " "); Done(); break; }
                    int x0, y0, x1, y1; Order(out x0, out y0, out x1, out y1); if (y1 > y0 && x1 == 0) y1--;
                    for (int i = y0; i <= y1; i++) if (sh) L[i] = L[i].StartsWith("  ") ? L[i].Substring(2) : L[i].TrimStart(' '); else if (L[i].Length > 0) L[i] = "  " + L[i];
                    cx = Math.Min(cx, L[cy].Length); ax = Math.Min(ax, L[ay].Length); if (y1 > y0) { ay = y0; ax = 0; cy = y1; cx = L[y1].Length; } Done(); break;
                }
                default:
                    if (!ctl) { e.Handled = false; return; }
                    switch (e.KeyCode)
                    {
                        case Keys.A: ax = ay = 0; cy = L.Count - 1; cx = L[cy].Length; Invalidate(); break;
                        case Keys.C: case Keys.Insert: Copy(); break; case Keys.X: if (Has) { Copy(); Mark("cut"); Cut0(); Done(); } break;
                        case Keys.V: { string t = ""; try { t = Clipboard.GetText(); } catch { } if (t.Length > 0 && t.Length < 200000) { Mark("paste"); Put(t); Done(); } break; }
                        case Keys.Z: Undo(!sh); break; case Keys.Y: Undo(false); break;
                        case Keys.OemQuestion: case Keys.Divide: { Mark("note"); int x0, y0, x1, y1; Order(out x0, out y0, out x1, out y1); bool all = true; for (int i = y0; i <= y1; i++) if (L[i].Trim().Length > 0 && !L[i].TrimStart().StartsWith("//")) all = false; for (int i = y0; i <= y1; i++) { if (L[i].Trim().Length == 0) continue; int n = Indent(L[i]).Length; L[i] = all ? L[i].Substring(0, n) + L[i].Substring(n + 2).TrimStart() : L[i].Substring(0, n) + "// " + L[i].Substring(n); } cx = Math.Min(cx, L[cy].Length); ax = Math.Min(ax, L[ay].Length); Done(); break; }
                        default: e.Handled = false; return;
                    }
                    break;
            }
            e.SuppressKeyPress = e.Handled;
        }
        void Copy() { if (Has) try { Clipboard.SetText(Selected()); } catch { } }

        RectangleF Thumb { get { float h = Height - 8 * K; if (L.Count <= Rows) return RectangleF.Empty; float t = Math.Max(30 * K, h * Rows / (L.Count + Rows / 2f)); return new RectangleF(Width - 10 * K, 4 * K + (h - t) * Math.Min(1, top / (float)Math.Max(1, L.Count - Rows / 2)), 6 * K, t); } }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); Focus(); var th = Thumb; if (!th.IsEmpty && e.X >= Width - 14 * K) { barDrag = true; barOff = th.Contains(e.X, e.Y) ? e.Y - th.Y : th.Height / 2; Bar(e.Y); return; }
            if (e.Button == MouseButtons.Right)
            {
                var m = new ContextMenuStrip(); m.Items.Add(Lang.L("Cut"), null, delegate { OnKeyDown(new KeyEventArgs(Keys.X | Keys.Control)); }); m.Items.Add(Lang.L("Copy"), null, delegate { Copy(); }); m.Items.Add(Lang.L("Paste"), null, delegate { OnKeyDown(new KeyEventArgs(Keys.V | Keys.Control)); }); m.Items.Add(Lang.L("Select all"), null, delegate { OnKeyDown(new KeyEventArgs(Keys.A | Keys.Control)); }); m.Show(this, e.Location); return;
            }
            int x, y; At(e.Location, out x, out y); selecting = true; Move2(x, y, (ModifierKeys & Keys.Shift) != 0);
        }
        void Bar(int y) { var t = Thumb; float h = Height - 8 * K - t.Height; top = (int)Math.Max(0, Math.Min(L.Count - Rows / 2, Math.Round((y - barOff - 4 * K) / Math.Max(1, h) * (L.Count - Rows / 2)))); Invalidate(); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Cursor = !barDrag && e.X < Width - 14 * K && e.X > Gut ? Cursors.IBeam : Cursors.Default; if (barDrag) { Bar(e.Y); return; } if (!selecting) return; int x, y; At(e.Location, out x, out y); if (x != cx || y != cy) Move2(x, y, true); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); selecting = barDrag = false; }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (e.X >= Width - 14 * K) return; int x, y; At(e.Location, out x, out y); string s = L[y]; int a = x, b = x; while (a > 0 && Word(s[a - 1])) a--; while (b < s.Length && Word(s[b])) b++; ay = cy = y; ax = a; cx = b; selecting = false; Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); top = Math.Max(0, Math.Min(Math.Max(0, L.Count - Rows / 2), top - Math.Sign(e.Delta) * 3)); Invalidate(); }

        // ---- drawing ----
        static readonly HashSet<string> Keys1 = new HashSet<string> { "let", "const", "var", "function", "return", "if", "else", "for", "while", "do", "break", "continue", "new", "typeof", "delete", "in", "of", "switch", "case", "default", "try", "catch", "finally", "throw" };
        static readonly HashSet<string> Vals = new HashSet<string> { "true", "false", "null", "undefined", "NaN", "Infinity" };
        public static readonly HashSet<string> Calls = new HashSet<string> { "widget", "draw", "background", "gradient", "alpha", "text", "textWidth", "rect", "circle", "line", "shape", "ring", "bar", "icon", "weatherIcon", "tap", "button", "now", "format", "clock24", "timeIn", "system", "weather", "music", "playPause", "nextSong", "open", "load", "loadError", "store", "Math", "JSON", "Object", "Array", "Number", "String", "Date", "width", "height", "dark" };
        struct Run { public int A, B; public int C; }
        /// <summary>Splits one line into colored pieces. mode: 0 code, 1 inside /* */, 2 inside `…`.</summary>
        static List<Run> Paint1(string s, ref int mode)
        {
            var r = new List<Run>(); int i = 0; Action<int, int, int> add = (a, b, c) => { if (b > a) r.Add(new Run { A = a, B = b, C = c }); };
            while (i < s.Length)
            {
                int st = i; char c = s[i];
                if (mode == 1) { int e = s.IndexOf("*/", i, StringComparison.Ordinal); if (e < 0) { add(i, s.Length, 1); return r; } i = e + 2; mode = 0; add(st, i, 1); continue; }
                if (mode == 2) { while (i < s.Length && s[i] != '`') { if (s[i] == '\\') i++; i++; } i = Math.Min(s.Length, i); if (i < s.Length) { i++; mode = 0; } add(st, i, 2); continue; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { add(i, s.Length, 1); return r; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '*') { mode = 1; continue; }
                if (c == '`') { i++; mode = 2; add(st, i, 2); continue; }
                if (c == '"' || c == '\'') { i++; while (i < s.Length && s[i] != c) { if (s[i] == '\\') i++; i++; } i = Math.Min(s.Length, i + 1); add(st, i, 2); continue; }
                if (char.IsDigit(c)) { while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '.')) i++; add(st, i, 3); continue; }
                if (Word(c)) { while (i < s.Length && Word(s[i])) i++; string w = s.Substring(st, i - st); bool dot = st > 0 && s[st - 1] == '.'; add(st, i, dot ? 0 : Keys1.Contains(w) ? 4 : Vals.Contains(w) ? 3 : Calls.Contains(w) ? 5 : 0); continue; }
                while (i < s.Length && !Word(s[i]) && !char.IsDigit(s[i]) && "/`\"'".IndexOf(s[i]) < 0) i++; if (i == st) i++; add(st, i, 6);
            }
            return r;
        }
        Color[] Cols { get { return Dark ? new[] { Color.FromArgb(232, 232, 237), Color.FromArgb(124, 134, 146), Color.FromArgb(252, 106, 93), Color.FromArgb(208, 191, 105), Color.FromArgb(252, 95, 163), Color.FromArgb(103, 183, 220), Color.FromArgb(178, 180, 190) } : new[] { Color.FromArgb(30, 30, 34), Color.FromArgb(112, 122, 134), Color.FromArgb(196, 26, 22), Color.FromArgb(28, 0, 207), Color.FromArgb(155, 35, 147), Color.FromArgb(11, 98, 150), Color.FromArgb(84, 86, 96) }; } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Fonts(g); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit; g.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = Dark ? Color.FromArgb(31, 31, 36) : Color.White; g.Clear(bg); BackColor = bg; var cols = Cols; float x0 = Gut + 10 * K, y = 8 * K; int mode = 0, sx0, sy0, sx1, sy1; Order(out sx0, out sy0, out sx1, out sy1);
            for (int i = 0; i < top; i++) Paint1(L[i], ref mode);
            for (int i = top; i < L.Count && y < Height; i++, y += lh)
            {
                string s = L[i];
                if (i == cy && !Has) using (var b = new SolidBrush(Color.FromArgb(Dark ? 14 : 10, Dark ? Color.White : Color.Black))) g.FillRectangle(b, Gut, y, Width, lh);
                if (i + 1 == ErrorLine) using (var b = new SolidBrush(Color.FromArgb(Dark ? 46 : 28, 255, 69, 58))) g.FillRectangle(b, 0, y, Width, lh);
                g.SetClip(new RectangleF(Gut, 0, Width, Height));
                if (Has && i >= sy0 && i <= sy1) { float a = i == sy0 ? XOf(g, s, sx0) : 0, b2 = i == sy1 ? XOf(g, s, sx1) : XOf(g, s, s.Length) + cw * 0.6f; using (var b = new SolidBrush(Color.FromArgb(Dark ? 110 : 80, Accent))) g.FillRectangle(b, x0 + a - scX, y, b2 - a, lh); }
                bool pl = Plain(s); var runs = Paint1(s, ref mode); float ty = y + (lh - font.GetHeight(g)) / 2;
                foreach (var r in runs) { string p = s.Substring(r.A, r.B - r.A); if (p.Trim().Length == 0) continue; float rx = x0 - scX + (pl ? r.A * cw : XOf(g, s, r.A)); if (rx > Width) break; using (var b = new SolidBrush(cols[r.C])) g.DrawString(p.Length > 600 ? p.Substring(0, 600) : p, font, b, new PointF(rx, ty), sf); }
                if (i == cy && caretOn && Focused) using (var pen = new Pen(Accent, 2 * K)) { float px = x0 - scX + XOf(g, s, cx); g.DrawLine(pen, px, y + 1, px, y + lh - 2); }
                g.ResetClip();
                bool er = i + 1 == ErrorLine; using (var b = new SolidBrush(er ? Color.FromArgb(255, 255, 69, 58) : i == cy ? cols[0] : Color.FromArgb(Dark ? 100 : 150, cols[1]))) g.DrawString((i + 1).ToString(), font, b, new RectangleF(0, ty, Gut - 10 * K, lh), Far);
            }
            var t = Thumb; if (!t.IsEmpty) Gfx.FillRound(g, Color.FromArgb(Dark ? 60 : 50, Dark ? Color.White : Color.Black), t, 3 * K);
        }
        static readonly StringFormat Far = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Far };
    }
}
