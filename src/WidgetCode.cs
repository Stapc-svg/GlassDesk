// GlassDesk 3.5 - widgets written in code: what a script can draw, read and do.
//
// A script gets exactly the functions in Install() below and nothing else. It draws into a list of commands that we
// paint; it never touches the screen, a file or a program itself.
//   * The internet: only https, only the sites named in the widget's file (you see them before you add someone else's
//     widget), only reading, no cookies or sign-ins, never your home network.
//   * What's playing and the weather: only when the widget's file says so, and you saw that too.
//   * Opening a web page: only after you click, and a widget from someone else asks first.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace GlassDesk
{
    /// <summary>What widget({…}) at the top of a script says.</summary>
    internal class CodeMeta { public string Name; public int W = 360, H = 170, Refresh = 60; public List<string> Hosts = new List<string>(), Uses = new List<string>(); public string About, Author, Category; }

    internal class WidgetCode
    {
        class Ctx { public Graphics G; public RectangleF A; public float S; public Theme T; public bool Hot; public PointF P(double x, double y) { return new PointF(A.X + (float)x * S, A.Y + (float)y * S); } public RectangleF R(double x, double y, double w, double h) { return new RectangleF(A.X + (float)x * S, A.Y + (float)y * S, (float)w * S, (float)h * S); } }
        class Cmd { public Action<Ctx> Do; public int Tap = -1; }
        public class TapArea { public RectangleF R; public JsFn F; }

        readonly App app; readonly WDesign d; Interp it; JsFn draw;
        readonly List<Cmd> cmds = new List<Cmd>(); public readonly List<TapArea> Taps = new List<TapArea>();
        object back; bool inTap, inMeta; CodeMeta meta; int points;
        public string Error; public int ErrorLine; int failures; DateTime lastRun = DateTime.MinValue, lastTry = DateTime.MinValue; bool started, dark;
        /// <summary>For pictures in the marketplace: made-up data, no internet, nothing is kept.</summary>
        public bool Sample;
        public Action Changed;       // new data arrived: draw again
        JsObj store; bool storeDirty; DateTime storeSaved = DateTime.MinValue;

        public WidgetCode(App app, WDesign d) { this.app = app; this.d = d; }

        // ================================================================ running
        public bool Due(DateTime now) { if (Error != null) return failures < 5 && (now - lastTry).TotalSeconds >= 60; return (now - lastRun).TotalSeconds >= Math.Max(1, d.Refresh) - 0.2 || lastRun > now; }
        public bool Ready { get { return started; } }

        /// <summary>Runs draw() and keeps what it drew. If something goes wrong the last picture is replaced by a short explanation.</summary>
        public void Run(bool darkNow)
        {
            dark = darkNow; lastTry = app.Now;
            try
            {
                if (it == null)
                {
                    it = new Interp { Clock = () => app.Now }; Install(it);
                    var tree = Parser.Parse(d.Code);
                    it.Budget(1500000, 1500, delegate { it.Load(tree); return null; });
                    object f; it.Globals.Try("draw", out f); draw = f as JsFn;
                    if (draw == null) throw new ScriptError("This widget needs a function called draw. Add: function draw() { … }", 1);
                }
                if (it.TooHeavy) throw new ScriptError("This widget keeps collecting more and more data, so it was stopped.", 0, true);
                Begin();
                it.Budget(started ? 700000 : 1500000, started ? 250 : 1500, () => it.Call(draw, new object[] { Size() }, 0));
                Error = null; ErrorLine = 0; failures = 0;
            }
            catch (Exception ex) { Fail(ex); }
            started = true; lastRun = app.Now; SaveStore(false);
        }
        void Begin() { cmds.Clear(); Taps.Clear(); back = null; points = 0; it.Library.Declare("width", (double)d.W, true); it.Library.Declare("height", (double)d.H, true); it.Library.Declare("dark", dark, true); }
        JsObj Size() { return new JsObj().With("width", (double)d.W).With("height", (double)d.H).With("dark", dark); }
        void Fail(Exception ex)
        {
            var se = ex as ScriptError; Error = se != null ? se.Message : "Something in this widget went wrong."; ErrorLine = se != null ? se.Line : 0; failures++; cmds.Clear(); Taps.Clear(); back = null;
            if (se == null) Program.Log(new Exception("Code widget " + d.Name, ex));
        }
        /// <summary>Starts over, e.g. after an edit or a click on the error.</summary>
        public void Reset() { SaveStore(true); it = null; draw = null; Error = null; failures = 0; started = false; lastRun = DateTime.MinValue; }

        public TapArea TapAt(PointF p) { for (int i = Taps.Count - 1; i >= 0; i--) if (Taps[i].R.Contains(p)) return Taps[i]; return null; }
        /// <summary>A click inside the widget, in the widget's own units. True when something was there.</summary>
        public bool Click(PointF p)
        {
            var t = TapAt(p); if (t == null || t.F == null || it == null) return false;
            inTap = true;
            try { it.Budget(700000, 400, () => it.Call(t.F, new object[] { new JsObj().With("x", (double)(p.X - t.R.X)).With("y", (double)(p.Y - t.R.Y)) }, 0)); }
            catch (Exception ex) { Fail(ex); return true; }
            finally { inTap = false; }
            Run(dark); return true;
        }

        /// <summary>Runs only the top of a script to read its widget({…}). Throws a ScriptError when the script is wrong.</summary>
        public static CodeMeta Inspect(App app, string code)
        {
            var c = new WidgetCode(app, new WDesign { Code = code }) { Sample = true, inMeta = true, meta = new CodeMeta() };
            c.it = new Interp { Clock = () => app.Now }; c.Install(c.it); var tree = Parser.Parse(code);
            c.it.Library.Declare("width", 360.0, true); c.it.Library.Declare("height", 170.0, true); c.it.Library.Declare("dark", true, true);
            c.it.Budget(1500000, 1500, delegate { c.it.Load(tree); return null; });
            return c.meta;
        }
        /// <summary>Copies what the script says about itself into the widget's file. From then on only the file counts.</summary>
        public static void Apply(WDesign d, CodeMeta m) { d.W = m.W; d.H = m.H; d.Refresh = m.Refresh; d.Hosts = new List<string>(m.Hosts); d.Uses2 = new List<string>(m.Uses); if (!string.IsNullOrEmpty(m.Name)) d.Name = m.Name; if (m.About != null) d.About = m.About; if (m.Author != null) d.Author = m.Author; if (m.Category != null) d.Category = m.Category; }

        // ================================================================ painting
        /// <summary>Paints the widget. "shape" is the card it's on: nothing is drawn over its round corners.</summary>
        public void Paint(Graphics g, RectangleF area, float s, Theme T, TapArea hot, GraphicsPath shape)
        {
            if (shape == null || Error != null) { Paint(g, area, s, T, hot); return; }
            var o = new PointF((float)Math.Floor(area.X) - 1, (float)Math.Floor(area.Y) - 1); int w = (int)Math.Ceiling(area.Right - o.X) + 1, h = (int)Math.Ceiling(area.Bottom - o.Y) + 1;
            if (w < 1 || h < 1 || w > 6000 || h > 6000) { Paint(g, area, s, T, hot); return; }
            using (var layer = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            {
                using (var lg = Graphics.FromImage(layer)) { Gfx.Setup(lg); lg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; Paint(lg, new RectangleF(area.X - o.X, area.Y - o.Y, area.Width, area.Height), s, T, hot); }
                using (var b = new TextureBrush(layer, WrapMode.Clamp)) { b.TranslateTransform(o.X, o.Y); g.FillPath(b, shape); }      // a clip would leave jagged corners; this doesn't
            }
        }
        public void Paint(Graphics g, RectangleF area, float s, Theme T, TapArea hot)
        {
            if (Error != null) { PaintError(g, area, s, T); return; }
            var c = new Ctx { G = g, A = area, S = s, T = T }; var st = g.Save(); g.SetClip(area, CombineMode.Intersect);
            var watch = System.Diagnostics.Stopwatch.StartNew(); int hi = hot != null ? Taps.IndexOf(hot) : -1;
            foreach (var cmd in cmds)
            {
                if (watch.ElapsedMilliseconds > 500) break;
                c.Hot = hi >= 0 && cmd.Tap == hi;
                try { cmd.Do(c); } catch (ArgumentException) { } catch (OverflowException) { } catch (OutOfMemoryException) { }      // GDI+ says "out of memory" for shapes it can't draw
            }
            g.Restore(st);
        }
        public bool HasBack { get { return back != null && Error == null; } }
        public void PaintBack(Graphics g, GraphicsPath path, RectangleF r, Theme T) { if (HasBack) using (var b = Brush(back, r, T, "clear")) g.FillPath(b, path); }

        void PaintError(Graphics g, RectangleF a, float s, Theme T)
        {
            float p = 16 * s; var r = RectangleF.Inflate(a, -p, -p); Color c = Sys.Get("orange", T.Dark);
            WRender.Glyph(g, "bell", new RectangleF(r.X, r.Y, 16 * s, 16 * s), c);
            var f = MacType.Pick(T, 13 * s, "semibold", 13); var f2 = MacType.Pick(T, 11.5f * s, "regular", 11);
            using (var b = new SolidBrush(c)) g.DrawString(ErrorLine > 0 ? string.Format(Lang.L("Problem on line {0}"), ErrorLine) : Lang.L("This widget has a problem"), f, b, new RectangleF(r.X + 22 * s, r.Y, r.Width - 22 * s, 18 * s), MacType.Fmt(0, true, false));
            using (var b = new SolidBrush(T.SubText)) g.DrawString(Error, MacType.For(Error, f2), b, new RectangleF(r.X, r.Y + 26 * s, r.Width, r.Height - 26 * s), MacType.Fmt(0, false, true));
        }

        // ---- colors ----
        static Color Col(object v, Theme T, string def)
        {
            var o = v as JsObj; if (o != null && o.P.ContainsKey("color")) { Color b = Col(o.Get("color"), T, def); return Color.FromArgb((int)(b.A * Clamp(Js.Num(o.Get("alpha")), 0, 1)), b); }
            string s = Js.Nullish(v) ? def : v as string; if (s == null) s = def;
            switch (s)
            {
                case "text": return T.Text; case "secondary": return T.SubText; case "track": return T.Track; case "accent": return Color.FromArgb(255, T.Accent); case "white": return Color.White; case "black": return Color.Black; case "clear": case "transparent": return Color.Transparent;
            }
            Color n = Sys.Get(s, T.Dark); if (!n.IsEmpty) return n;
            if (s.Length > 0 && s[0] == '#')
            {
                string h = s.Substring(1); uint u;
                if (h.Length == 3 || h.Length == 4) { var sb = new StringBuilder(); foreach (char ch in h) sb.Append(ch).Append(ch); h = sb.ToString(); }
                if ((h.Length == 6 || h.Length == 8) && uint.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out u)) return h.Length == 6 ? Color.FromArgb(255, (int)(u >> 16) & 255, (int)(u >> 8) & 255, (int)u & 255) : Color.FromArgb((int)u & 255, (int)(u >> 24) & 255, (int)(u >> 16) & 255, (int)(u >> 8) & 255);
            }
            return s == def ? T.Text : Col(def, T, "text");
        }
        static Brush Brush(object v, RectangleF r, Theme T, string def)
        {
            var o = v as JsObj; var l = o != null ? o.Get("gradient") as JsArr : null;
            if (l == null || l.L.Count == 0) return new SolidBrush(Col(v, T, def));
            if (l.L.Count == 1 || r.Width < 1 || r.Height < 1) return new SolidBrush(Col(l.L[0], T, def));
            double a = Js.Num(o.Get("angle")); if (double.IsNaN(a) || double.IsInfinity(a)) a = 90;
            var b = new LinearGradientBrush(RectangleF.Inflate(r, 1, 1), Color.Black, Color.White, (float)(a % 360)) { WrapMode = WrapMode.TileFlipXY };
            int n = Math.Min(12, l.L.Count); var cb = new ColorBlend(n); for (int i = 0; i < n; i++) { cb.Colors[i] = Col(l.L[i], T, def); cb.Positions[i] = i / (float)(n - 1); }
            b.InterpolationColors = cb; return b;
        }
        static double Clamp(double v, double a, double b) { return double.IsNaN(v) ? a : Math.Max(a, Math.Min(b, v)); }

        // ================================================================ what a script can call
        static double Arg(object[] a, int i, double def) { if (i >= a.Length || a[i] is Undef) return def; double v = Js.Num(a[i]); return double.IsNaN(v) ? def : Math.Max(-20000, Math.Min(20000, v)); }
        static JsObj Opt(object[] a, int i) { return i < a.Length && a[i] is JsObj ? (JsObj)a[i] : null; }
        static object O(JsObj o, string k) { return o == null ? Undef.V : o.Get(k); }
        static double On(JsObj o, string k, double def, double lo, double hi) { object v = O(o, k); if (v is Undef || v == null) return def; double n = Js.Num(v); return double.IsNaN(n) ? def : Math.Max(lo, Math.Min(hi, n)); }
        static string Os(JsObj o, string k, string def) { return O(o, k) as string ?? def; }
        void Add(Action<Ctx> f) { if (inMeta) return; if (cmds.Count >= 3000) throw new ScriptError("This draws too many things (more than 3000).", 0, true); cmds.Add(new Cmd { Do = f }); }
        static float Px(double v) { return (float)Math.Round(v * 2) / 2f; }      // half steps, so a script can't fill the memory with font sizes

        void Install(Interp it)
        {
            Action<string, NativeFn> def = delegate(string n, NativeFn f) { it.Library.Declare(n, new JsFn(n, f), true); };

            def("widget", (i, a) => { if (inMeta) ReadMeta(Opt(a, 0)); return Undef.V; });
            def("background", (i, a) => { back = a.Length > 0 ? a[0] : null; return Undef.V; });
            def("gradient", (i, a) => { var l = a.Length > 0 ? a[0] as JsArr : null; if (l == null) throw new ScriptError("gradient() needs a list of colors, like gradient([\"#ff7a4a\", \"#ec3468\"]).", 0); return new JsObj().With("gradient", new JsArr(new List<object>(l.L))).With("angle", Arg(a, 1, 90)); });
            def("alpha", (i, a) => new JsObj().With("color", a.Length > 0 ? a[0] : null).With("alpha", Arg(a, 1, 1)));

            def("text", (i, a) =>
            {
                string s = a.Length > 0 ? Js.Str(a[0]) : ""; if (s.Length > 2000) s = s.Substring(0, 2000); double x = Arg(a, 1, 0), y = Arg(a, 2, 0); var o = Opt(a, 3);
                float size = Px(On(o, "size", 14, 4, 300)); string weight = Os(o, "weight", "regular"), align = Os(o, "align", "left"); object col = O(o, "color"); bool wrap = Js.Truthy(O(o, "wrap")); double w = On(o, "width", -1, 1, 5000), h = On(o, "height", -1, 1, 5000);
                Add(c =>
                {
                    if (s.Length == 0) return; var f = MacType.For(s, MacType.Pick(c.T, size * c.S, weight, size)); int al = align == "center" ? 1 : align == "right" ? 2 : 0;
                    double ww = w > 0 ? w : 4000, xx = w > 0 ? x : al == 1 ? x - 2000 : al == 2 ? x - 4000 : x;      // without a width, x is the middle or the right end
                    var r = c.R(xx, y, ww, h > 0 ? h : wrap ? 4000 : size * 1.4);
                    using (var b = Brush(col, w > 0 ? r : new RectangleF(c.A.X, r.Y, c.A.Width, r.Height), c.T, "text")) c.G.DrawString(s, f, b, r, MacType.Fmt(al, false, wrap));
                });
                return Undef.V;
            });
            def("textWidth", (i, a) =>
            {
                string s = a.Length > 0 ? Js.Str(a[0]) : ""; if (s.Length > 2000) s = s.Substring(0, 2000); var o = Opt(a, 1); float size = Px(On(o, "size", 14, 4, 300)); i.Spend(50);
                using (var b = new Bitmap(1, 1)) using (var g = Graphics.FromImage(b)) { g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; return (double)MacType.Width(g, s, MacType.Pick(app.CardTheme, size, Os(o, "weight", "regular"), size)); }
            });
            def("rect", (i, a) =>
            {
                double x = Arg(a, 0, 0), y = Arg(a, 1, 0), w = Arg(a, 2, 0), h = Arg(a, 3, 0); var o = Opt(a, 4); double rad = On(o, "radius", 0, 0, 5000), line = On(o, "line", 1, 0.2, 200); object col = O(o, "color"), stroke = O(o, "stroke");
                if (w <= 0 || h <= 0) return Undef.V;
                Add(c =>
                {
                    var r = c.R(x, y, w, h); using (var p = MacCard.Smooth(r, (float)rad * c.S))
                    { if (!Js.Nullish(col) || Js.Nullish(stroke)) using (var b = Brush(col, r, c.T, "text")) c.G.FillPath(b, p); if (!Js.Nullish(stroke)) using (var b = Brush(stroke, r, c.T, "text")) using (var pen = new Pen(b, (float)line * c.S)) c.G.DrawPath(pen, p); }
                });
                return Undef.V;
            });
            def("circle", (i, a) =>
            {
                double x = Arg(a, 0, 0), y = Arg(a, 1, 0), rr = Arg(a, 2, 0); var o = Opt(a, 3); object col = O(o, "color"), stroke = O(o, "stroke"); double line = On(o, "line", 1, 0.2, 200); if (rr <= 0) return Undef.V;
                Add(c => { var r = c.R(x - rr, y - rr, rr * 2, rr * 2); if (!Js.Nullish(col) || Js.Nullish(stroke)) using (var b = Brush(col, r, c.T, "text")) c.G.FillEllipse(b, r); if (!Js.Nullish(stroke)) using (var b = Brush(stroke, r, c.T, "text")) using (var pen = new Pen(b, (float)line * c.S)) c.G.DrawEllipse(pen, r); });
                return Undef.V;
            });
            def("line", (i, a) =>
            {
                double x1 = Arg(a, 0, 0), y1 = Arg(a, 1, 0), x2 = Arg(a, 2, 0), y2 = Arg(a, 3, 0); var o = Opt(a, 4); object col = O(o, "color"); double line = On(o, "line", 1, 0.2, 200); bool dash = Js.Truthy(O(o, "dash"));
                Add(c => { using (var pen = new Pen(Col(col, c.T, "text"), (float)line * c.S) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { if (dash) pen.DashPattern = new[] { 3f, 3f }; c.G.DrawLine(pen, c.P(x1, y1), c.P(x2, y2)); } });
                return Undef.V;
            });
            def("shape", (i, a) =>
            {
                var l = a.Length > 0 ? a[0] as JsArr : null; var o = Opt(a, 1); if (l == null) throw new ScriptError("shape() needs a list of points, like [[0, 10], [20, 30]].", 0);
                var pts = new List<double[]>(); foreach (var q in l.L) { var p = q as JsArr; if (p == null || p.L.Count < 2) throw new ScriptError("Each point in shape() is a pair, like [10, 20].", 0); pts.Add(new[] { Clamp(Js.Num(p.L[0]), -20000, 20000), Clamp(Js.Num(p.L[1]), -20000, 20000) }); }
                points += pts.Count; i.Spend(pts.Count); if (points > 20000) throw new ScriptError("This draws too many points.", 0, true); if (pts.Count < 2) return Undef.V;
                object fill = O(o, "fill"), col = O(o, "color"); double line = On(o, "line", 2, 0.2, 200); bool smooth = Js.Truthy(O(o, "smooth")), closed = Js.Truthy(O(o, "closed"));
                Add(c =>
                {
                    var p = new PointF[pts.Count]; for (int k = 0; k < p.Length; k++) p[k] = c.P(pts[k][0], pts[k][1]);
                    using (var path = new GraphicsPath())
                    {
                        if (smooth && p.Length > 2) { if (closed) path.AddClosedCurve(p, 0.4f); else path.AddCurve(p, 0.4f); } else path.AddLines(p); if (closed) path.CloseFigure();
                        if (!Js.Nullish(fill)) using (var b = Brush(fill, path.GetBounds(), c.T, "text")) c.G.FillPath(b, path);
                        if (!Js.Nullish(col) || Js.Nullish(fill)) using (var pen = new Pen(Col(col, c.T, "text"), (float)line * c.S) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) c.G.DrawPath(pen, path);
                    }
                });
                return Undef.V;
            });
            def("ring", (i, a) =>
            {
                double x = Arg(a, 0, 0), y = Arg(a, 1, 0), rr = Arg(a, 2, 0), v = Arg(a, 3, 0); var o = Opt(a, 4); object col = O(o, "color"), track = O(o, "track"); double line = On(o, "line", 8, 0.5, 400); if (rr <= 0) return Undef.V;
                double from = On(o, "from", 0, -3600, 3600), sweep = On(o, "sweep", 360, -360, 360);
                Add(c =>
                {
                    float lw = (float)Math.Min(line, rr) * c.S; var r = RectangleF.Inflate(c.R(x - rr, y - rr, rr * 2, rr * 2), -lw / 2, -lw / 2); if (r.Width < 0.5f) return; Color k = Col(col, c.T, "accent"); var grad = O(col as JsObj, "gradient") as JsArr; if (grad != null && grad.L.Count > 0) k = Col(grad.L[0], c.T, "accent");
                    Color tk = Color.FromArgb(c.T.Dark ? 54 : 38, k); if (!Js.Nullish(track)) tk = Col(track, c.T, "track");
                    using (var pen = new Pen(tk, lw) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { if (Math.Abs(sweep) >= 360) c.G.DrawEllipse(pen, r); else c.G.DrawArc(pen, r, (float)(from - 90), (float)sweep); }
                    double f = Clamp(v, 0, 1); if (f > 0.003) using (var b = Brush(col, RectangleF.Inflate(r, lw / 2, lw / 2), c.T, "accent")) using (var pen = new Pen(b, lw) { StartCap = LineCap.Round, EndCap = LineCap.Round }) c.G.DrawArc(pen, r, (float)(from - 90), (float)(sweep * f));
                });
                return Undef.V;
            });
            def("bar", (i, a) =>
            {
                double x = Arg(a, 0, 0), y = Arg(a, 1, 0), w = Arg(a, 2, 0), v = Arg(a, 3, 0); var o = Opt(a, 4); double h = On(o, "height", 6, 0.5, 1000); object col = O(o, "color"), track = O(o, "track"); if (w <= 0) return Undef.V;
                Add(c => { var r = c.R(x, y, w, h); using (var b = Brush(track, r, c.T, "track")) using (var p = Gfx.Round(r, r.Height / 2)) c.G.FillPath(b, p); double f = Clamp(v, 0, 1); if (f > 0.003) { var q = new RectangleF(r.X, r.Y, Math.Max(r.Height, (float)(r.Width * f)), r.Height); using (var b = Brush(col, r, c.T, "accent")) using (var p = Gfx.Round(q, q.Height / 2)) c.G.FillPath(b, p); } });
                return Undef.V;
            });
            def("icon", (i, a) => { string n = a.Length > 0 ? Js.Str(a[0]) : ""; double x = Arg(a, 1, 0), y = Arg(a, 2, 0), s = Clamp(Arg(a, 3, 20), 2, 2000); object col = O(Opt(a, 4), "color"); if (Array.IndexOf(WRender.Icons, n) < 0) throw new ScriptError("There's no icon called “" + n + "”.", 0); Add(c => WRender.Glyph(c.G, n, c.R(x, y, s, s), Col(col, c.T, "text"))); return Undef.V; });
            def("weatherIcon", (i, a) => { double x = Arg(a, 0, 0), y = Arg(a, 1, 0), s = Clamp(Arg(a, 2, 24), 2, 1000); int code = a.Length > 3 ? (int)Clamp(Arg(a, 3, 0), 0, 99) : -1; bool day = a.Length < 5 || Js.Truthy(a[4]); Add(c => { if (code >= 0) WeatherWidget.WeatherIcon(c.G, c.R(x, y, s, s), code, day); else if (Can("weather")) { if (Sample || app.WeatherW == null || app.WeatherW.NowCode < 0) WeatherWidget.WeatherIcon(c.G, c.R(x, y, s, s), 1, true); else app.WeatherW.DrawIcon(c.G, c.R(x, y, s, s)); } }); return Undef.V; });

            def("tap", (i, a) => { AddTap(a, 4); return Undef.V; });
            def("button", (i, a) =>
            {
                string s = a.Length > 0 ? Js.Str(a[0]) : ""; if (s.Length > 200) s = s.Substring(0, 200); double x = Arg(a, 1, 0), y = Arg(a, 2, 0), w = Arg(a, 3, 80), h = Arg(a, 4, 30); int fi = a.Length > 5 && a[5] is JsFn ? 5 : 6; var o = Opt(a, 5); if (o == null) o = Opt(a, 6);
                object col = O(o, "color"), ink = O(o, "textColor"); string ic = Os(o, "icon", ""), style = Os(o, "style", "tinted"), weight = Os(o, "weight", "semibold"); float size = Px(On(o, "size", 13, 4, 100)); double rad = On(o, "radius", 1000, 0, 1000); if (w <= 0 || h <= 0) return Undef.V;
                if (inMeta) return Undef.V;
                int tap = AddTap(new object[] { x, y, w, h, fi < a.Length ? a[fi] : null }, 4);
                Add(c =>
                {
                    var r = c.R(x, y, w, h); Color k = Col(col, c.T, "accent"), t = Js.Nullish(ink) ? style == "filled" ? Color.White : k : Col(ink, c.T, "text");
                    using (var p = MacCard.Smooth(r, (float)Math.Min(rad, Math.Min(w, h) / 2) * c.S))
                    {
                        if (style == "filled") using (var b = Brush(col, r, c.T, "accent")) c.G.FillPath(b, p); else if (style != "plain") using (var b = new SolidBrush(Color.FromArgb(c.T.Dark ? 56 : 34, k))) c.G.FillPath(b, p);
                        if (c.Hot) using (var b = new SolidBrush(Color.FromArgb(28, c.T.Dark || style == "filled" ? Color.White : Color.Black))) c.G.FillPath(b, p);
                    }
                    var f = MacType.For(s, MacType.Pick(c.T, size * c.S, weight, size)); float isz = ic.Length > 0 ? size * 1.15f * c.S : 0, tw = s.Length > 0 ? MacType.Width(c.G, s, f) : 0, gap = isz > 0 && tw > 0 ? 6 * c.S : 0, x0 = r.X + (r.Width - isz - gap - tw) / 2;
                    if (isz > 0) WRender.Glyph(c.G, ic, new RectangleF(x0, r.Y + (r.Height - isz) / 2, isz, isz), t);
                    if (s.Length > 0) using (var b = new SolidBrush(t)) c.G.DrawString(s, f, b, new RectangleF(tw + isz + gap > r.Width ? r.X : x0 + isz + gap, r.Y, Math.Min(r.Width, tw + 2 * c.S), r.Height), MacType.Fmt(0, true, false));
                });
                if (cmds.Count > 0) cmds[cmds.Count - 1].Tap = tap;
                return Undef.V;
            });

            def("now", (i, a) => new JsDate(app.Now));
            def("format", (i, a) =>
            {
                var o = a.Length > 0 ? a[0] : null; string f = a.Length > 1 ? Js.Str(a[1]) : null; if (f != null && f.Length > 60) f = f.Substring(0, 60);
                var dt = o as JsDate; if (dt != null) return dt.D.ToString(f == null ? "g" : f.Length == 1 ? "%" + f : f, CultureInfo.CurrentCulture);
                return Js.Num(o).ToString(f ?? "#,0.##", CultureInfo.CurrentCulture);
            });
            def("timeIn", (i, a) => { string c = a.Length > 0 ? Js.Str(a[0]) : ""; string[] z; if (!Zones.TryGetValue(c, out z)) throw new ScriptError("I don't know the time in “" + c + "”. Try: " + string.Join(", ", new List<string>(Zones.Keys).ToArray()) + ".", 0); return new JsDate(InZone(app.Now, z)); });
            def("clock24", (i, a) => app.Settings.Clock24);
            def("system", (i, a) =>
            {
                var s = app.Stats; if (Sample) return new JsObj().With("cpu", 0.34).With("memory", 0.58).With("disk", 0.63).With("battery", 0.82).With("charging", false);
                return new JsObj().With("cpu", Math.Round(s.Cpu, 3)).With("memory", s.RamTotal > 0 ? Math.Round((double)s.RamUsed / s.RamTotal, 3) : 0.0).With("disk", s.DiskTotal > 0 ? Math.Round(1 - (double)s.DiskFree / s.DiskTotal, 3) : 0.0).With("battery", s.Battery < 0 ? null : (object)(s.Battery / 100.0)).With("charging", s.Charging);
            });
            def("weather", (i, a) => { if (inMeta) return null; Need("weather"); return Sample || app.WeatherW == null ? new JsObj().With("temp", 21.0).With("high", 24.0).With("low", 15.0).With("city", "Lisbon").With("text", Lang.L("Partly cloudy")).With("code", 1.0) : app.WeatherW.Info(); });
            def("music", (i, a) => { if (inMeta) return null; Need("music"); var m = app.MusicW; if (Sample || m == null) return new JsObj().With("title", "Neon Avenue").With("artist", "Glass Echoes").With("playing", true); m.Listen(); return string.IsNullOrEmpty(m.SongTitle) ? null : new JsObj().With("title", m.SongTitle).With("artist", m.SongArtist ?? "").With("playing", m.SongPlaying); });
            def("playPause", (i, a) => { InTap("playPause"); Need("music"); if (!Sample && app.MusicW != null) app.MusicW.PlayPause(); return Undef.V; });
            def("nextSong", (i, a) => { InTap("nextSong"); Need("music"); if (!Sample && app.MusicW != null) app.MusicW.Next(); return Undef.V; });
            def("open", (i, a) =>
            {
                InTap("open"); string t = a.Length > 0 ? Js.Str(a[0]).Trim() : ""; if (t.Length > 2000 || Sample) return Undef.V;
                bool web = t.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || t.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
                if (!web && d.Imported) throw new ScriptError("A widget made by someone else can only open web pages.", 0);
                opening = t; return Undef.V;
            });

            def("load", (i, a) => { if (inMeta) return null; string u = a.Length > 0 ? Js.Str(a[0]) : ""; if (Sample) return a.Length > 2 ? a[2] : null; return Net(u, Arg(a, 1, 300)).Value(); });
            def("loadError", (i, a) => { if (inMeta || Sample) return null; string u = a.Length > 0 ? Js.Str(a[0]) : ""; WidgetNet.Entry e; return nets.TryGetValue(u, out e) ? e.Error : null; });
            var st = new JsObj();
            st.Set("get", new JsFn("get", (i, a) => { LoadStore(); object v = store.Get(a.Length > 0 ? Js.Str(a[0]) : ""); if (v is Undef && Sample && a.Length > 2) return a[2]; return v is Undef && a.Length > 1 ? a[1] : v; }));
            st.Set("set", new JsFn("set", (i, a) => { if (inMeta) return Undef.V; LoadStore(); string k = a.Length > 0 ? Js.Str(a[0]) : ""; if (k.Length > 200) throw new ScriptError("This name is too long.", 0); string j = Js.ToJson(a.Length > 1 ? a[1] : null); if (j.Length > 60000) throw new ScriptError("store can keep about 60,000 letters per widget.", 0); i.Spend(j.Length / 8); store.Set(k, Js.ParseJson(j)); storeDirty = true; return Undef.V; }));
            st.Set("remove", new JsFn("remove", (i, a) => { LoadStore(); store.Remove(a.Length > 0 ? Js.Str(a[0]) : ""); storeDirty = true; return Undef.V; }));
            st.Frozen = true; it.Library.Declare("store", st, true);
        }
        // name -> Windows' name for the time zone, and the name everyone else uses
        static readonly Dictionary<string, string[]> Zones = new Dictionary<string, string[]> { { "Los Angeles", new[] { "Pacific Standard Time", "America/Los_Angeles" } }, { "Denver", new[] { "Mountain Standard Time", "America/Denver" } }, { "Chicago", new[] { "Central Standard Time", "America/Chicago" } }, { "New York", new[] { "Eastern Standard Time", "America/New_York" } }, { "São Paulo", new[] { "E. South America Standard Time", "America/Sao_Paulo" } }, { "London", new[] { "GMT Standard Time", "Europe/London" } }, { "Paris", new[] { "Romance Standard Time", "Europe/Paris" } }, { "Berlin", new[] { "W. Europe Standard Time", "Europe/Berlin" } }, { "Madrid", new[] { "Romance Standard Time", "Europe/Madrid" } }, { "Rome", new[] { "W. Europe Standard Time", "Europe/Rome" } }, { "Moscow", new[] { "Russian Standard Time", "Europe/Moscow" } }, { "Istanbul", new[] { "Turkey Standard Time", "Europe/Istanbul" } }, { "Jerusalem", new[] { "Israel Standard Time", "Asia/Jerusalem" } }, { "Cairo", new[] { "Egypt Standard Time", "Africa/Cairo" } }, { "Johannesburg", new[] { "South Africa Standard Time", "Africa/Johannesburg" } }, { "Dubai", new[] { "Arabian Standard Time", "Asia/Dubai" } }, { "Delhi", new[] { "India Standard Time", "Asia/Kolkata" } }, { "Bangkok", new[] { "SE Asia Standard Time", "Asia/Bangkok" } }, { "Singapore", new[] { "Singapore Standard Time", "Asia/Singapore" } }, { "Beijing", new[] { "China Standard Time", "Asia/Shanghai" } }, { "Seoul", new[] { "Korea Standard Time", "Asia/Seoul" } }, { "Tokyo", new[] { "Tokyo Standard Time", "Asia/Tokyo" } }, { "Sydney", new[] { "AUS Eastern Standard Time", "Australia/Sydney" } }, { "Auckland", new[] { "New Zealand Standard Time", "Pacific/Auckland" } }, { "UTC", new[] { "UTC", "UTC" } } };
        static DateTime InZone(DateTime local, string[] z)
        {
            foreach (var n in z) try { return DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeZoneInfo.Local, TimeZoneInfo.FindSystemTimeZoneById(n)), DateTimeKind.Local); } catch (TimeZoneNotFoundException) { } catch (InvalidTimeZoneException) { } catch (ArgumentException) { }
            return local;
        }
        string opening;
        /// <summary>The page a click asked to open (once).</summary>
        public string TakeOpening() { var o = opening; opening = null; return o; }

        int AddTap(object[] a, int fn)
        {
            if (inMeta) return -1; var f = fn < a.Length ? a[fn] as JsFn : null; if (f == null) throw new ScriptError("A button needs something to do: add () => { … } at the end.", 0);
            if (Taps.Count >= 500) throw new ScriptError("This has too many buttons (more than 500).", 0, true);
            Taps.Add(new TapArea { R = new RectangleF((float)Arg(a, 0, 0), (float)Arg(a, 1, 0), (float)Math.Max(0, Arg(a, 2, 0)), (float)Math.Max(0, Arg(a, 3, 0))), F = f }); return Taps.Count - 1;
        }
        void InTap(string n) { if (!inTap) throw new ScriptError(n + "() only works when someone clicks: put it in a button.", 0); }
        bool Can(string what) { return d.Uses2.Contains(what); }
        void Need(string what) { if (!Can(what)) throw new ScriptError("Add uses: [\"" + what + "\"] to widget({ … }) at the top first.", 0); }

        // ---- widget({…}) ----
        public static readonly string[] Categories = { "Time", "Productivity", "System", "Weather", "Finance", "News", "Health", "Fun", "Other" };
        void ReadMeta(JsObj o)
        {
            if (o == null) return; var m = meta; object sz = o.Get("size"); var l = sz as JsArr;
            if (l != null && l.L.Count == 2) { m.W = (int)Clamp(Js.Num(l.L[0]), 100, 800); m.H = (int)Clamp(Js.Num(l.L[1]), 60, 800); }
            else switch (sz as string) { case "small": m.W = m.H = 170; break; case "medium": m.W = 360; m.H = 170; break; case "large": m.W = m.H = 360; break; case null: break; default: throw new ScriptError("size is \"small\", \"medium\", \"large\" or [width, height].", 0); }
            m.Refresh = (int)On(o, "refresh", 60, 1, 86400);
            m.Name = Clip(Os(o, "name", ""), 60); m.About = o.Get("about") is string ? Clip((string)o.Get("about"), 300) : null; m.Author = o.Get("author") is string ? Clip((string)o.Get("author"), 40) : null;
            string cat = Os(o, "category", null); if (cat != null) { if (Array.IndexOf(Categories, cat) < 0) throw new ScriptError("category is one of: " + string.Join(", ", Categories) + ".", 0); m.Category = cat; }
            var h = o.Get("sites") as JsArr; if (h != null) foreach (var x in h.L) { string s = Js.Str(x).Trim().ToLowerInvariant(); if (s.StartsWith("https://")) s = s.Substring(8).TrimEnd('/'); if (!WidgetNet.IsHost(s)) throw new ScriptError("sites needs plain names, like \"api.example.com\".", 0); if (m.Hosts.Count >= 5) throw new ScriptError("A widget can use up to 5 sites.", 0); if (!m.Hosts.Contains(s)) m.Hosts.Add(s); }
            var u = o.Get("uses") as JsArr; if (u != null) foreach (var x in u.L) { string s = Js.Str(x); if (s != "music" && s != "weather") throw new ScriptError("uses can have \"music\" and \"weather\".", 0); if (!m.Uses.Contains(s)) m.Uses.Add(s); }
        }
        static string Clip(string s, int n) { s = s.Replace("\n", " ").Replace("\r", ""); return s.Length > n ? s.Substring(0, n) : s; }

        // ---- the internet ----
        readonly Dictionary<string, WidgetNet.Entry> nets = new Dictionary<string, WidgetNet.Entry>();
        WidgetNet.Entry Net(string url, double seconds)
        {
            WidgetNet.Entry e;
            if (!nets.TryGetValue(url, out e))
            {
                Uri u; if (url.Length > 2000 || !Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "https") throw new ScriptError("load() needs a web address that starts with https://", 0);
                if (!WidgetNet.Allowed(u, d.Hosts)) throw new ScriptError("Add sites: [\"" + u.Host + "\"] to widget({ … }) at the top first.", 0);
                if (nets.Count >= 12) nets.Clear();      // addresses that change all the time (with the date in them, say)
                nets[url] = e = new WidgetNet.Entry { Url = u };
            }
            if (!e.Busy && (DateTime.UtcNow - e.At).TotalSeconds >= Math.Max(e.Error != null ? 60 : d.Imported ? 30 : 10, seconds)) WidgetNet.Fetch(e, d.Hosts, d.Imported, delegate { var c = Changed; if (c != null) c(); });
            return e;
        }

        // ---- what a widget remembers ----
        string StoreFile { get { return Path.Combine(WDesign.Folder, d.Id + ".data"); } }
        void LoadStore()
        {
            if (store != null) return; store = new JsObj(); if (Sample) return;
            try { var f = new FileInfo(StoreFile); if (f.Exists && f.Length < 400000) { var o = Js.ParseJson(File.ReadAllText(StoreFile, Encoding.UTF8)) as JsObj; if (o != null) store = o; } } catch (Exception ex) { Program.Log(ex); }
        }
        public void SaveStore(bool now)
        {
            if (!storeDirty || Sample || store == null || !now && (DateTime.UtcNow - storeSaved).TotalSeconds < 5) return;
            try { string j = Js.ToJson(store); if (j.Length > 100000) { store = null; storeDirty = false; return; } Directory.CreateDirectory(WDesign.Folder); File.WriteAllText(StoreFile, j, new UTF8Encoding(false)); storeDirty = false; storeSaved = DateTime.UtcNow; }
            catch (Exception ex) { Program.Log(ex); storeSaved = DateTime.UtcNow; }
        }
    }

    /// <summary>Getting data for a widget, carefully.</summary>
    internal static class WidgetNet
    {
        public class Entry { public Uri Url; public object Data; public string Error; public DateTime At = DateTime.MinValue; public volatile bool Busy; public object Value() { return Data; } }
        const int MaxBytes = 1024 * 1024;

        public static bool IsHost(string s)
        {
            if (s.Length < 4 || s.Length > 100 || s.IndexOf('.') < 1 || s.EndsWith(".")) return false;
            foreach (char c in s) if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '.' || c == '-')) return false;
            IPAddress ip; return !IPAddress.TryParse(s, out ip);
        }
        public static bool Allowed(Uri u, List<string> hosts) { return u.Scheme == "https" && u.Port == 443 && string.IsNullOrEmpty(u.UserInfo) && u.HostNameType == UriHostNameType.Dns && hosts.Contains(u.Host.ToLowerInvariant()); }
        /// <summary>Addresses at home or on this PC, which a widget from someone else has no business reaching.</summary>
        public static bool Private(IPAddress ip)
        {
            if (IPAddress.IsLoopback(ip)) return true; if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4(); var b = ip.GetAddressBytes();
            if (ip.AddressFamily == AddressFamily.InterNetwork) return b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] == 169 && b[1] == 254 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 192 && b[1] == 168 || b[0] == 100 && b[1] >= 64 && b[1] < 128 || b[0] >= 224;
            return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || (b[0] & 0xFE) == 0xFC || ip.Equals(IPAddress.IPv6Any);
        }

        public static void Fetch(Entry e, List<string> hosts, bool stranger, Action done)
        {
            e.Busy = true; var allow = new List<string>(hosts);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null; object data = null;
                try
                {
                    string s = Get(e.Url, allow, stranger, 0); string t = s.TrimStart();
                    if (t.StartsWith("{") || t.StartsWith("[")) data = Js.ParseJson(s); else data = s.Length > Js.MaxText ? s.Substring(0, Js.MaxText) : s;
                }
                catch (WebException ex) { var r = ex.Response as HttpWebResponse; err = r != null ? "The site answered " + (int)r.StatusCode : "The site can't be reached"; }
                catch (Exception ex) { err = ex is InvalidOperationException || ex is FormatException ? ex.Message : "This couldn't be loaded"; }
                if (err == null) e.Data = data; e.Error = err; e.At = DateTime.UtcNow; e.Busy = false;
                try { done(); } catch { }
            });
        }
        static string Get(Uri u, List<string> hosts, bool stranger, int hop)
        {
            if (!Allowed(u, hosts)) throw new InvalidOperationException("The site sent us on to " + u.Host + ", which isn't in this widget's list");
            if (stranger) foreach (var ip in Dns.GetHostAddresses(u.Host)) if (Private(ip)) throw new InvalidOperationException("This address is on your own network");
            Http.Ready(); var r = (HttpWebRequest)WebRequest.Create(u);
            r.Method = "GET"; r.AllowAutoRedirect = false; r.UseDefaultCredentials = false; r.Credentials = null; r.CookieContainer = null; r.Timeout = 15000; r.ReadWriteTimeout = 15000; r.UserAgent = "GlassDesk-Widget/" + App.Version; r.Accept = "application/json, text/plain, */*"; r.AutomaticDecompression = DecompressionMethods.GZip; r.KeepAlive = false;
            using (var a = (HttpWebResponse)r.GetResponse())
            {
                int c = (int)a.StatusCode;
                if (c >= 300 && c < 400) { string to = a.Headers["Location"]; Uri n; if (hop >= 3 || string.IsNullOrEmpty(to) || !Uri.TryCreate(u, to, out n)) throw new InvalidOperationException("The site sent us in circles"); return Get(n, hosts, stranger, hop + 1); }
                using (var s = a.GetResponseStream()) using (var ms = new MemoryStream())
                {
                    var b = new byte[16384]; int k; var w = System.Diagnostics.Stopwatch.StartNew();
                    while ((k = s.Read(b, 0, b.Length)) > 0) { ms.Write(b, 0, k); if (ms.Length > MaxBytes) throw new InvalidOperationException("The answer is too big (over 1 MB)"); if (w.ElapsedMilliseconds > 30000) throw new InvalidOperationException("The site is too slow"); }
                    return Encoding.UTF8.GetString(ms.ToArray()).TrimStart('\uFEFF');
                }
            }
        }
    }

    internal partial class WeatherWidget
    {
        /// <summary>For code widgets.</summary>
        public JsObj Info()
        {
            if (double.IsNaN(temp)) return null; string p = Place ?? ""; int c = p.IndexOf(',');
            return new JsObj().With("temp", Math.Round(temp, 1)).With("high", days.Count > 0 ? Math.Round(days[0].Max, 1) : temp).With("low", days.Count > 0 ? Math.Round(days[0].Min, 1) : temp).With("city", c > 0 ? p.Substring(0, c) : p).With("text", Describe(code)).With("code", (double)code);
        }
    }
}
