using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace GlassDesk
{
    /// <summary>
    /// (3.2) Asked once ever: how you use GlassDesk, a rating, and a few words on how it helps you.
    /// GlassDesk has no server, so nothing is sent by itself: "Send" opens a GitHub issue already filled in with your
    /// answers, which you can read and change before you post it.
    /// </summary>
    internal class FeedbackForm : GlassForm
    {
        public const string Repo = "https://github.com/Stapc-svg/GlassDesk";
        static readonly string[][] Uses =
        {
            new[] { "dock", "The dock" }, new[] { "bar", "The top bar" }, new[] { "launchpad", "Launchpad & Spotlight" },
            new[] { "widgets", "Widgets" }, new[] { "fences", "Fences" }, new[] { "glass", "The glass look" }, new[] { "looks", "Just for looks" },
        };
        readonly HashSet<string> picked = new HashSet<string>();
        int stars, hotStar, hot = -1;          // hot: 0 close, 1 not now, 2 send, 3 star on GitHub, 10+ a use
        readonly TextBox text;
        readonly List<KeyValuePair<RectangleF, int>> spots = new List<KeyValuePair<RectangleF, int>>();
        readonly RectangleF[] starRects = new RectangleF[5];
        Point dragFrom; bool dragging;

        // ---- once ever, after you've had GlassDesk for a couple of days ----
        static string Mark { get { return Path.Combine(Settings.Folder, "feedback-asked"); } }
        /// <summary>Called at start: shows the questions a few minutes in, once ever.</summary>
        public static void MaybeAsk(App app)
        {
            try
            {
                if (app.Preview || File.Exists(Mark)) return;
                // only if you've had GlassDesk for at least two days (the welcome mark is from your first start)
                string first = Path.Combine(Settings.Folder, "welcome-screen-shown");
                if (!File.Exists(first) || (DateTime.Now - File.GetCreationTime(first)).TotalDays < 2) return;
                var t = new Timer { Interval = 4 * 60 * 1000 };
                t.Tick += delegate
                {
                    if (DockNative.GameInFront()) { t.Interval = 60 * 1000; return; }   // not in the middle of a game
                    t.Stop(); t.Dispose();
                    try { File.WriteAllText(Mark, App.Version); } catch { }
                    new FeedbackForm(app).Show();
                };
                t.Start();
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        public FeedbackForm(App app) : base(app)
        {
            Text = Lang.L("GlassDesk feedback");
            ShowInTaskbar = true; TopMost = true;
            if (app.AppIcon != null) Icon = app.AppIcon;
            int w = (int)(600 * k), h = (int)(560 * k);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Bounds = new Rectangle(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2, w, Math.Min(h, wa.Height - 20));
            text = new TextBox
            {
                Multiline = true, BorderStyle = BorderStyle.None, ScrollBars = ScrollBars.None, MaxLength = 1500,
                Font = Gfx.F(T.FontName, 12.5f * k, FontStyle.Regular), ForeColor = P.Text,
                BackColor = P.Dark ? Color.FromArgb(46, 48, 56) : Color.FromArgb(238, 238, 243),
            };
            Controls.Add(text);
            Layout2();
            Resize += delegate { Layout2(); Invalidate(); };
        }

        int Pad { get { return (int)(30 * k); } }
        RectangleF TextBoxRect { get { return new RectangleF(Pad, 360 * k, Width - 2 * Pad, 92 * k); } }
        RectangleF SendRect { get { float bw = 170 * k, bh = 40 * k; return new RectangleF(Width - Pad - bw, Height - Pad - bh, bw, bh); } }
        RectangleF LaterRect { get { var s = SendRect; return new RectangleF(s.X - 120 * k - 10 * k, s.Y, 120 * k, s.Height); } }
        RectangleF CloseRect { get { return new RectangleF(Width - 48 * k, 14 * k, 34 * k, 34 * k); } }
        void Layout2()
        {
            var r = TextBoxRect;
            text.Bounds = new Rectangle((int)(r.X + 12 * k), (int)(r.Y + 10 * k), (int)(r.Width - 24 * k), (int)(r.Height - 20 * k));
        }

        protected override void PaintAll(Graphics g)
        {
            PaintGlass(g);
            spots.Clear();
            var fH = Gfx.F(T.DisplayFont, 23 * k, FontStyle.Bold);
            var fQ = Gfx.F(T.FontName, 14 * k, FontStyle.Bold);
            var fS = Gfx.F(T.FontName, 12.5f * k, FontStyle.Regular);
            var fB = Gfx.F(T.FontName, 13 * k, FontStyle.Bold);
            int ls = (int)(52 * k);
            var lr = new Rectangle(Pad, Pad, ls, ls);
            using (var logo = App.LogoBitmap(256, P.Accent)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(logo, lr); }
            float tx = lr.Right + 16 * k;
            using (var b = new SolidBrush(P.Text)) g.DrawString(Lang.L("How's GlassDesk going?"), fH, b, new PointF(tx, lr.Y - 2 * k));
            using (var b = new SolidBrush(P.Sub)) g.DrawString(Lang.L("Three quick questions. It really helps a small free app."), fS, b, new RectangleF(tx, lr.Y + 32 * k, Width - tx - 50 * k, 24 * k), Gfx.Left);
            Close(g, CloseRect, hot == 0);

            // 1. how you use it (pick any)
            float y = lr.Bottom + 26 * k;
            using (var b = new SolidBrush(P.Text)) g.DrawString(Lang.L("How do you use GlassDesk?"), fQ, b, new PointF(Pad, y));
            using (var b = new SolidBrush(P.Sub)) g.DrawString(Lang.L("Pick any"), fS, b, new PointF(Pad + g.MeasureString(Lang.L("How do you use GlassDesk?"), fQ).Width + 8 * k, y + 2 * k));
            y += 30 * k;
            float x = Pad;
            for (int i = 0; i < Uses.Length; i++)
            {
                string label = Lang.L(Uses[i][1]);
                bool on = picked.Contains(Uses[i][0]);
                float cw = g.MeasureString(label, fS).Width + (on ? 40 : 26) * k, ch = 32 * k;
                if (x + cw > Width - Pad) { x = Pad; y += ch + 8 * k; }
                var cr = new RectangleF(x, y, cw, ch);
                if (on) { Gfx.FillRound(g, P.Accent, cr, ch / 2); using (var b = new SolidBrush(Color.White)) g.DrawString("✓ " + label, fS, b, cr, Gfx.Center); }
                else { Chip(g, cr, ch / 2, hot == 10 + i); using (var b = new SolidBrush(P.Text)) g.DrawString(label, fS, b, cr, Gfx.Center); }
                spots.Add(new KeyValuePair<RectangleF, int>(cr, 10 + i));
                x += cw + 8 * k;
            }

            // 2. a rating
            y += 32 * k + 22 * k;
            using (var b = new SolidBrush(P.Text)) g.DrawString(Lang.L("How many stars would you give it?"), fQ, b, new PointF(Pad, y));
            y += 30 * k;
            float sz = 34 * k;
            int show = hotStar > 0 ? hotStar : stars;
            for (int i = 0; i < 5; i++)
            {
                var sr = new RectangleF(Pad + i * (sz + 8 * k), y, sz, sz);
                starRects[i] = sr;
                Star(g, sr, i < show ? Color.FromArgb(255, 255, 204, 0) : (P.Dark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(60, 0, 0, 0)));
            }
            string[] words = { "", "Not good", "Okay", "Good", "Great", "Love it!" };
            if (show > 0) using (var b = new SolidBrush(P.Sub)) g.DrawString(Lang.L(words[show]), fS, b, new PointF(Pad + 5 * (sz + 8 * k) + 8 * k, y + sz / 2 - 9 * k));

            // 3. in your own words
            var tr = TextBoxRect;
            using (var b = new SolidBrush(P.Text)) g.DrawString(Lang.L("How does GlassDesk help you? What should we add?"), fQ, b, new PointF(Pad, tr.Y - 30 * k));
            Gfx.FillRound(g, text.BackColor, tr, 12 * k);
            using (var p = Gfx.Round(tr, 12 * k)) using (var pen = new Pen(text.Focused ? P.Accent : P.Line, text.Focused ? 1.6f * k : 1f)) g.DrawPath(pen, p);

            // buttons and a note
            var star = new RectangleF(Pad, SendRect.Y, LaterRect.X - Pad - 10 * k, SendRect.Height / 2);
            using (var b = new SolidBrush(hot == 3 ? P.Accent : P.Text)) g.DrawString("⭐ " + Lang.L("Star GlassDesk on GitHub"), Gfx.F(T.FontName, 12.5f * k, hot == 3 ? FontStyle.Underline : FontStyle.Regular), b, star, Gfx.Left);
            spots.Add(new KeyValuePair<RectangleF, int>(new RectangleF(star.X, star.Y, Math.Min(star.Width, g.MeasureString("⭐ " + Lang.L("Star GlassDesk on GitHub"), fS).Width + 6 * k), star.Height), 3));
            using (var b = new SolidBrush(P.Sub)) g.DrawString(Lang.L("Send opens GitHub with your answers. Nothing is sent without you."), Gfx.F(T.FontName, 10.5f * k, FontStyle.Regular), b, new RectangleF(Pad, star.Bottom + 2 * k, LaterRect.X - Pad - 10 * k, SendRect.Height / 2 + 6 * k), Gfx.TopLeftWrap);
            var lt = LaterRect; Chip(g, lt, lt.Height / 2, hot == 1);
            using (var b = new SolidBrush(P.Text)) g.DrawString(Lang.L("Not now"), fB, b, lt, Gfx.Center);
            spots.Add(new KeyValuePair<RectangleF, int>(lt, 1));
            AccentButton(g, SendRect, Lang.L("Send on GitHub"), fB, hot == 2);
            spots.Add(new KeyValuePair<RectangleF, int>(SendRect, 2));
            spots.Add(new KeyValuePair<RectangleF, int>(CloseRect, 0));
        }

        /// <summary>For screenshots: a few answers filled in.</summary>
        public void Sample() { picked.Add("dock"); picked.Add("glass"); stars = 5; text.Text = "My desktop finally looks like a Mac. Please add more widgets!"; }

        static void Star(Graphics g, RectangleF r, Color c)
        {
            var pts = new PointF[10];
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2 + r.Height * 0.04f, ro = r.Width / 2, ri = ro * 0.45f;
            for (int i = 0; i < 10; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI / 5; float rr = i % 2 == 0 ? ro : ri;
                pts[i] = new PointF(cx + (float)Math.Cos(a) * rr, cy + (float)Math.Sin(a) * rr);
            }
            using (var p = new GraphicsPath()) { p.AddPolygon(pts); using (var b = new SolidBrush(c)) g.FillPath(b, p); }
        }

        int Hit(Point p)
        {
            for (int i = spots.Count - 1; i >= 0; i--) if (spots[i].Key.Contains(p)) return spots[i].Value;
            return -1;
        }
        int StarAt(Point p) { for (int i = 0; i < 5; i++) if (RectangleF.Inflate(starRects[i], 4 * k, 4 * k).Contains(p)) return i + 1; return 0; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) { Location = new Point(Left + e.X - dragFrom.X, Top + e.Y - dragFrom.Y); return; }
            int h = Hit(e.Location), s = StarAt(e.Location);
            if (h != hot || s != hotStar) { hot = h; hotStar = s; Invalidate(); }
            Cursor = h >= 0 || s > 0 ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; hotStar = 0; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Hit(e.Location) < 0 && StarAt(e.Location) == 0 && !TextBoxRect.Contains(e.Location)) { dragging = true; dragFrom = e.Location; }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging) { dragging = false; return; }
            if (e.Button != MouseButtons.Left) return;
            int s = StarAt(e.Location);
            if (s > 0) { stars = s; Invalidate(); return; }
            if (TextBoxRect.Contains(e.Location)) { text.Focus(); return; }
            int h = Hit(e.Location);
            if (h >= 10) { string id = Uses[h - 10][0]; if (!picked.Remove(id)) picked.Add(id); Invalidate(); }
            else if (h == 0 || h == 1) Close();
            else if (h == 2) Send();
            else if (h == 3) Open(Repo);
        }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); base.OnKeyDown(e); }

        static void Open(string url) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception ex) { Program.Log(ex); } }

        /// <summary>Opens a new GitHub issue with the answers filled in. The person reads it and posts it themselves.</summary>
        void Send()
        {
            var uses = new List<string>();
            foreach (var u in Uses) if (picked.Contains(u[0])) uses.Add(u[1]);
            string said = text.Text.Trim();
            var body = new StringBuilder();
            body.Append("**Rating:** ").Append(stars > 0 ? new string('★', stars) + new string('☆', 5 - stars) + " (" + stars + "/5)" : "no rating").Append("\n\n");
            body.Append("**I use:** ").Append(uses.Count > 0 ? string.Join(", ", uses.ToArray()) : "—").Append("\n\n");
            body.Append("**How GlassDesk helps me / what to add:**\n\n").Append(said.Length > 0 ? said : "—").Append("\n\n");
            body.Append("---\nGlassDesk ").Append(App.Version).Append(" · Windows ").Append(Environment.OSVersion.Version.ToString(2)).Append(" · ").Append(Lang.Code);
            string title = "Feedback: " + (stars > 0 ? stars + "/5" : "GlassDesk") + (said.Length > 0 ? " · " + (said.Length > 50 ? said.Substring(0, 47) + "…" : said).Replace("\r", " ").Replace("\n", " ") : "");
            string url = Repo + "/issues/new?labels=feedback&title=" + Uri.EscapeDataString(title) + "&body=" + Uri.EscapeDataString(body.ToString());
            if (url.Length > 7000) url = url.Substring(0, 7000);
            Open(url);
            Close();
        }
    }
}
