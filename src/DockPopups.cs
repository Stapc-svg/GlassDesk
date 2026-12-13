// GlassDesk 2.3 - what opens from the dock: live window previews when you point at an open app,
// the contents of a fence, folder or group when you click it, and the "turn on the dock?" window
// people who update from an older version see once.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace GlassDesk
{
    internal partial class DockWindow
    {
        DockPreviewForm preview;
        DockStackForm stack;
        DockFanForm fan;                  // (3.3) a fence or folder fanned out above the dock
        int leaveAt;

        bool Open(Form f) { return f != null && !f.IsDisposed && f.Visible; }
        bool PopupOpen { get { return Open(preview) || Open(stack) || Open(fan); } }
        bool PopupFor(DockItem it) { return (Open(preview) && preview.Item == it) || (Open(stack) && stack.Item == it) || (Open(fan) && !fan.Closing && fan.Item == it); }
        bool PopupHasMouse(Point c)
        {
            if (Open(preview) && Rectangle.Inflate(preview.Bounds, 10, 10).Contains(c)) return true;
            if (Open(stack) && Rectangle.Inflate(stack.Bounds, 10, 10).Contains(c)) return true;
            if (Open(fan) && fan.HitsMouse(c)) return true;
            return false;
        }

        public void ClosePopups()
        {
            if (preview != null) { var p = preview; preview = null; if (!p.IsDisposed) p.Close(); }
            if (stack != null) { var s = stack; stack = null; if (!s.IsDisposed) s.Close(); }
            if (fan != null) { var f = fan; fan = null; if (!f.IsDisposed) f.CloseAnimated(); }
            app.SetEscape(null);
            Kick();
        }

        void ManagePopups(Point c)
        {
            int now = Environment.TickCount;
            var hov = over ? hoverItem : null;
            // (3.3) the fan stays open until you click somewhere else, like macOS
            if (Open(fan))
            {
                bool down = (Control.MouseButtons & (MouseButtons.Left | MouseButtons.Right)) != 0;
                if (down && !fan.HitsMouse(c) && !(over && hov == fan.Item) && !fan.MenuOpen && !menuOpen) CloseFan();
                return;
            }
            // folders and fences open with a click (the fan); groups and widgets also when you rest on them
            bool fanned = S.DockStackView != "grid";
            bool stackable = hov != null && (((hov.Kind == DockKind.Folder || hov.Kind == DockKind.Fence) && !fanned) || hov.Kind == DockKind.Group || hov.Kind == DockKind.Widget);
            if (Open(stack))
            {
                bool down = (Control.MouseButtons & (MouseButtons.Left | MouseButtons.Right)) != 0;
                bool inside = Rectangle.Inflate(stack.Bounds, 10, 10).Contains(c) || (over && hov == stack.Item);
                if (stackable && hov != stack.Item && Resting) { OpenStack(hov); return; }   // stop on the next one: it opens instead
                if (inside || menuOpen || DragBusy) { leaveAt = 0; return; }
                // the mouse left (or you clicked somewhere else): close it
                if (down) { CloseStack(); return; }
                if (leaveAt == 0) leaveAt = now; else if (now - leaveAt > 220) CloseStack();
                return;
            }
            if (stackable && dragItem == null && !menuOpen && now - hoverSince > 260 && Resting && hideT < 0.5f) { if (Open(preview)) ClosePreview(); OpenStack(hov); return; }
            if (!S.DockPreviews || dragItem != null || menuOpen || oleDrag || panelDrag != null || hideT > 0.5f) { if (Open(preview)) ClosePreview(); return; }
            var it = over ? hoverItem : null;
            bool wants = it != null && it.Windows.Count > 0 && (it.Kind == DockKind.App || it.Kind == DockKind.Running || it.Kind == DockKind.Group);
            if (Open(preview))
            {
                if (Rectangle.Inflate(preview.Bounds, 8, 8).Contains(c)) { leaveAt = 0; return; }
                if (wants && it != preview.Item) { ClosePreview(); OpenPreview(it); return; }
                if (wants) { leaveAt = 0; preview.Sync(); return; }
                if (leaveAt == 0) leaveAt = now;
                else if (now - leaveAt > 320) ClosePreview();
            }
            else if (wants && now - hoverSince > 380 && Resting) OpenPreview(it);
        }

        bool DragBusy { get { return (Control.MouseButtons & MouseButtons.Left) != 0 && Open(stack) && stack.Bounds.Contains(Cursor.Position); } }
        void CloseStack()
        {
            if (stack == null) return;
            var s = stack; stack = null; leaveAt = 0;
            if (!s.IsDisposed) s.Close();
            if (!Open(preview)) app.SetEscape(null);
            Kick();
        }

        void CloseFan()
        {
            if (fan == null) return;
            var f = fan; fan = null;
            if (!f.IsDisposed) f.CloseAnimated();
            if (!Open(preview) && !Open(stack)) app.SetEscape(null);
            Kick();
        }

        /// <summary>(3.3) A fence or folder fans out above its dock icon. On a dock at the side it opens as a grid.</summary>
        void OpenFan(DockItem it)
        {
            if (Vertical) { OpenStack(it); return; }
            ClosePopups();
            try
            {
                fan = new DockFanForm(app, this, it);
                fan.Place(ScreenBox(it), I);
                fan.Open();
                app.SetEscape(ClosePopups);
                Kick();
            }
            catch (Exception ex) { Program.Log(ex); fan = null; }
        }
        /// <summary>The grid of everything in it (a fence with more files than the fan shows).</summary>
        public void OpenGrid(DockItem it) { OpenStack(it); }

        void ClosePreview()
        {
            if (preview == null) return;
            var p = preview; preview = null; leaveAt = 0;
            if (!p.IsDisposed) p.Close();
            if (!Open(stack)) app.SetEscape(null);
            Kick();
        }

        void OpenPreview(DockItem it)
        {
            try
            {
                preview = new DockPreviewForm(app, this, it);
                preview.Place(ScreenBox(it), edge);
                preview.Show();
                preview.Update();
                leaveAt = 0;
                app.SetEscape(ClosePopups);
                Kick();
            }
            catch (Exception ex) { Program.Log(ex); preview = null; }
        }

        void OpenStack(DockItem it)
        {
            if (preview != null) ClosePreview();
            if (stack != null) { var old = stack; stack = null; if (!old.IsDisposed) old.Close(); }
            leaveAt = 0;
            try
            {
                stack = new DockStackForm(app, this, it);
                stack.Place(ScreenBox(it), edge);
                stack.Show();
                stack.Update();   // paint now, so it never shows up as an empty dark box first
                app.SetEscape(ClosePopups);
                Kick();
            }
            catch (Exception ex) { Program.Log(ex); stack = null; }
        }

        /// <summary>The item's icon on screen.</summary>
        Rectangle ScreenBox(DockItem it)
        {
            var b = it.Box;
            return new Rectangle((int)(Left + b.X), (int)(Top + b.Y), (int)b.Width, (int)b.Height);
        }

        /// <summary>Takes an app out of a group (dragged out of the group's popup) and puts it right after the group.</summary>
        public void TakeOutOfGroup(DockItem group, DockItem member)
        {
            group.Members.Remove(member);
            int i = Items.IndexOf(group);
            member.Appear = 0f;
            if (group.Members.Count == 1) { var last = group.Members[0]; Items[i] = last; Items.Insert(i + 1, member); }
            else if (group.Members.Count == 0) Items[i] = member;
            else Items.Insert(i + 1, member);
            SaveItems(); BuildShown(); Relayout(); Kick();
        }
    }

    /// <summary>A borderless glass popup that never takes the keyboard away from your app.</summary>
    internal class DockPopup : GlassForm
    {
        protected readonly DockWindow dock;
        public readonly DockItem Item;
        public DockPopup(App app, DockWindow dock, DockItem item) : base(app) { this.dock = dock; Item = item; TopMost = true; }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/ | 0x8 /*TOPMOST*/; return cp; }
        }
        protected override bool ShowWithoutActivation { get { return true; } }

        // ---- it rises out of the dock and fades in ----
        Timer popIn; int popStart; Point home; string from = "bottom";
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (app.Preview || app.Settings.LowPower || dock.Lite) return;
            home = Location; popStart = Environment.TickCount; Opacity = 0;
            popIn = new Timer { Interval = 12 };
            popIn.Tick += delegate
            {
                float t = Math.Min(1f, (Environment.TickCount - popStart) / 200f);
                float e2 = 1f - (float)Math.Pow(1 - t, 3);
                int d = (int)((1 - e2) * 18 * k);
                Location = from == "left" ? new Point(home.X - d, home.Y) : from == "right" ? new Point(home.X + d, home.Y) : new Point(home.X, home.Y + d);
                Opacity = Math.Max(0.01, e2);
                if (t >= 1f) { popIn.Stop(); Location = home; Opacity = 1; }
            };
            popIn.Start();
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { if (popIn != null) popIn.Dispose(); base.OnFormClosed(e); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21 /*WM_MOUSEACTIVATE*/) { m.Result = new IntPtr(3); return; }
            base.WndProc(ref m);
        }

        /// <summary>Puts the popup next to the icon, on the side away from the screen edge.</summary>
        public void Place(Rectangle icon, string edge)
        {
            Rectangle wa = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.FromRectangle(icon).Bounds;
            int gap = (int)(14 * k);
            int x, y;
            if (edge == "left") { x = icon.Right + gap; y = icon.Y + icon.Height / 2 - Height / 2; }
            else if (edge == "right") { x = icon.X - gap - Width; y = icon.Y + icon.Height / 2 - Height / 2; }
            else { x = icon.X + icon.Width / 2 - Width / 2; y = icon.Y - gap - Height; }
            from = edge;
            x = Math.Max(wa.Left + 8, Math.Min(wa.Right - Width - 8, x));
            y = Math.Max(wa.Top + 8, Math.Min(wa.Bottom - Height - 8, y));
            Location = new Point(x, y);
            // the same live glass as Spotlight: what is really behind (apps too), copied before it shows
            if (!dock.Lite) CaptureBehind(dock.CleanCapture);
        }
    }

    // ==================================================================== live window previews
    internal class DockPreviewForm : DockPopup
    {
        List<IntPtr> wins = new List<IntPtr>();
        readonly Dictionary<IntPtr, IntPtr> thumbs = new Dictionary<IntPtr, IntPtr>();
        int first, visible, hot = -1, hotBtn = -1;   // hotBtn: 0 close, 1 minimize, 2..4 media
        float cw, ch, th, pad, head, media;
        bool hasMedia;

        public DockPreviewForm(App app, DockWindow dock, DockItem item) : base(app, dock, item)
        {
            wins = new List<IntPtr>(item.Windows);
            Measure();
        }

        void Measure()
        {
            pad = 12 * k; head = 38 * k; cw = 236 * k; th = 140 * k; ch = th + 34 * k;
            string exe = Item.Kind == DockKind.Group ? "" : (Item.Kind == DockKind.Running ? Item.Path : Item.ExeKey);
            DockTiles.Music.Need(app);
            hasMedia = DockTiles.Music.PlayedBy(exe);
            media = hasMedia ? 62 * k : 0;
            Rectangle wa = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.PrimaryScreen.WorkingArea;
            int fit = Math.Max(1, (int)((wa.Width - 60 * k - 2 * pad) / (cw + pad)));
            visible = Math.Min(fit, Math.Max(1, wins.Count));
            first = Math.Max(0, Math.Min(first, wins.Count - visible));
            int w = (int)(2 * pad + visible * cw + (visible - 1) * pad), h = (int)(head + ch + pad + media);
            Size = new Size(Math.Max(w, (int)(280 * k)), h);
        }

        /// <summary>Windows opened or closed while the preview is up.</summary>
        public void Sync()
        {
            var now = new List<IntPtr>(Item.Windows);
            bool same = now.Count == wins.Count;
            if (same) for (int i = 0; i < now.Count; i++) if (now[i] != wins[i]) { same = false; break; }
            if (same) return;
            if (now.Count == 0) { Close(); return; }
            wins = now; Point c = new Point(Left + Width / 2, Bottom);
            Measure(); Location = new Point(c.X - Width / 2, Location.Y + (c.Y - Bottom));
            Rethumb(); Invalidate();
        }

        RectangleF CardRect(int slot) { return new RectangleF(pad + slot * (cw + pad), head, cw, ch); }
        RectangleF ThumbRect(int slot) { var c = CardRect(slot); return new RectangleF(c.X + 6 * k, c.Y + 30 * k, c.Width - 12 * k, c.Height - 36 * k); }
        RectangleF BtnRect(int slot, int b) { var c = CardRect(slot); float s = 20 * k; return new RectangleF(c.Right - 8 * k - s - b * (s + 6 * k), c.Y + 5 * k, s, s); }
        RectangleF MediaBtn(int i) { float s = 34 * k; float x = Width - pad - (3 - i) * (s + 6 * k); return new RectangleF(x, head + ch + pad / 2 + (media - s) / 2 - 2 * k, s, s); }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Rethumb(); }
        protected override void OnFormClosed(FormClosedEventArgs e) { foreach (var t in thumbs.Values) DockNative.ThumbStop(t); thumbs.Clear(); base.OnFormClosed(e); }

        void Rethumb()
        {
            foreach (var t in thumbs.Values) DockNative.ThumbStop(t);
            thumbs.Clear();
            if (app.Preview) return;
            for (int s = 0; s < visible && first + s < wins.Count; s++)
            {
                IntPtr h = wins[first + s];
                if (DockNative.IsIconic(h)) continue;
                IntPtr t = DockNative.ThumbStart(Handle, h);
                if (t == IntPtr.Zero) continue;
                thumbs[h] = t;
                var box = ThumbRect(s);
                Size src = DockNative.ThumbSource(t);
                RectangleF fit = box;
                if (src.Width > 0 && src.Height > 0)
                {
                    float sc = Math.Min(box.Width / src.Width, box.Height / src.Height);
                    float w = src.Width * sc, hh = src.Height * sc;
                    fit = new RectangleF(box.X + (box.Width - w) / 2, box.Y + (box.Height - hh) / 2, w, hh);
                }
                DockNative.ThumbPlace(t, Rectangle.Round(fit), true);
            }
        }

        public void Wheel(int delta)
        {
            int n = first + (delta > 0 ? -1 : 1);
            n = Math.Max(0, Math.Min(wins.Count - visible, n));
            if (n != first) { first = n; Rethumb(); Invalidate(); }
        }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Wheel(e.Delta); }

        protected override void PaintAll(Graphics g)
        {
            PaintGlass(g);
            // the app's name and how many windows it has
            var ic = Item.Icon;
            var ir = new RectangleF(pad, 9 * k, 22 * k, 22 * k);
            if (ic != null) g.DrawImage(ic, ir); else DockTiles.Letter(g, ir, Item.Name, null);
            string title = Item.Name + (wins.Count > 1 ? "  ·  " + string.Format(Lang.L("{0} windows"), wins.Count) : "");
            using (var b = new SolidBrush(P.Text)) g.DrawString(title, Gfx.F(T.FontName, 14 * k, FontStyle.Bold), b, new RectangleF(ir.Right + 9 * k, 6 * k, Width - ir.Right - 30 * k, 28 * k), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter });
            if (wins.Count > visible)
                using (var b = new SolidBrush(P.Sub)) g.DrawString((first + 1) + "–" + (first + visible) + " / " + wins.Count, Gfx.F(T.FontName, 11.5f * k, FontStyle.Regular), b, new RectangleF(0, 6 * k, Width - pad, 28 * k), Gfx.Right);
            var fT = Gfx.F(T.FontName, 12 * k, FontStyle.Bold);
            for (int s = 0; s < visible && first + s < wins.Count; s++)
            {
                IntPtr h = wins[first + s];
                var c = CardRect(s);
                bool isHot = hot == s;
                Chip(g, c, 12 * k, isHot);
                if (isHot) using (var p = Gfx.Round(c, 12 * k)) using (var pen = new Pen(P.Accent, 2f * k)) g.DrawPath(pen, p);
                string wt = app.Preview ? SampleTitle(s) : DockNative.Title(h);
                using (var b = new SolidBrush(P.Text)) g.DrawString(wt, fT, b, new RectangleF(c.X + 10 * k, c.Y + 4 * k, c.Width - (isHot ? 70 : 20) * k, 24 * k), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter });
                var tr = ThumbRect(s);
                using (var p = Gfx.Round(tr, 8 * k)) using (var b = new SolidBrush(Color.FromArgb(P.Dark ? 60 : 30, 0, 0, 0))) g.FillPath(b, p);
                if (app.Preview) SampleWindow(g, tr, s);
                else if (!thumbs.ContainsKey(h))
                {
                    // minimized: Windows has no live picture, so show the last picture GlassDesk kept of it
                    var shot = WindowShots.Get(h);
                    if (shot != null)
                    {
                        float sc = Math.Min(tr.Width / shot.Width, tr.Height / shot.Height);
                        var fit = new RectangleF(tr.X + (tr.Width - shot.Width * sc) / 2, tr.Y + (tr.Height - shot.Height * sc) / 2, shot.Width * sc, shot.Height * sc);
                        var st = g.Save();
                        using (var p = Gfx.Round(fit, 6 * k)) { g.SetClip(p, CombineMode.Intersect); g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(shot, fit); }
                        g.Restore(st);
                    }
                    else
                    {
                        var big = new RectangleF(tr.X + tr.Width / 2 - 26 * k, tr.Y + tr.Height / 2 - 26 * k, 52 * k, 52 * k);
                        if (ic != null) g.DrawImage(ic, big); else DockTiles.Letter(g, big, Item.Name, null);
                    }
                }
                if (isHot)
                {
                    // close and minimize buttons
                    for (int bi = 0; bi < 2; bi++)
                    {
                        var br = BtnRect(s, bi);
                        bool hb = hotBtn == bi;
                        using (var b = new SolidBrush(bi == 0 ? Color.FromArgb(hb ? 255 : 220, 255, 95, 87) : Color.FromArgb(hb ? 255 : 220, 254, 188, 46))) g.FillEllipse(b, br);
                        using (var pen = new Pen(Color.FromArgb(200, 70, 20, 10), 1.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        {
                            float cx = br.X + br.Width / 2, cy = br.Y + br.Height / 2, q = br.Width * 0.22f;
                            if (bi == 0) { g.DrawLine(pen, cx - q, cy - q, cx + q, cy + q); g.DrawLine(pen, cx + q, cy - q, cx - q, cy + q); }
                            else g.DrawLine(pen, cx - q, cy, cx + q, cy);
                        }
                    }
                }
            }
            if (hasMedia) PaintMedia(g);
        }

        void PaintMedia(Graphics g)
        {
            var m = DockTiles.Music;
            var r = new RectangleF(pad, head + ch + pad / 2, Width - 2 * pad, media - pad / 2);
            Chip(g, r, 12 * k, false);
            var cov = new RectangleF(r.X + 8 * k, r.Y + 6 * k, r.Height - 12 * k, r.Height - 12 * k);
            if (m.Cover != null) using (var p = Gfx.Round(cov, 6 * k)) { var st = g.Save(); g.SetClip(p, CombineMode.Intersect); g.DrawImage(m.Cover, cov); g.Restore(st); }
            else DockTiles.Letter(g, cov, "♪", null);
            float tx = cov.Right + 10 * k, tw = MediaBtn(0).X - tx - 8 * k;
            using (var b = new SolidBrush(P.Text)) g.DrawString(m.Title, Gfx.F(T.FontName, 13 * k, FontStyle.Bold), b, new RectangleF(tx, r.Y + 6 * k, tw, 22 * k), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter });
            using (var b = new SolidBrush(P.Sub)) g.DrawString(m.Artist, Gfx.F(T.FontName, 12 * k, FontStyle.Regular), b, new RectangleF(tx, r.Y + 26 * k, tw, 20 * k), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter });
            for (int i = 0; i < 3; i++)
            {
                var br = MediaBtn(i);
                if (hotBtn == 2 + i) Chip(g, br, br.Height / 2, true);
                float cx = br.X + br.Width / 2, cy = br.Y + br.Height / 2, s = br.Width * 0.22f;
                using (var b = new SolidBrush(P.Text))
                {
                    if (i == 1) { var gr = RectangleF.Inflate(br, -br.Width * 0.12f, -br.Height * 0.12f); using (var b2 = new SolidBrush(P.Accent)) g.FillEllipse(b2, gr); DockTiles.PlayGlyph(g, gr, m.Playing, false); continue; }
                    float d = i == 0 ? -1 : 1;
                    g.FillPolygon(b, new[] { new PointF(cx - d * s, cy - s), new PointF(cx + d * s * 0.2f, cy), new PointF(cx - d * s, cy + s) });
                    g.FillPolygon(b, new[] { new PointF(cx + d * s * 0.2f, cy - s), new PointF(cx + d * s * 1.4f, cy), new PointF(cx + d * s * 0.2f, cy + s) });
                }
            }
        }

        static string SampleTitle(int i) { return new[] { "Weekend trip ideas — Browser", "Recipes: lemon pasta — Browser", "Class notes — Browser" }[i % 3]; }
        void SampleWindow(Graphics g, RectangleF r, int i)
        {
            Color[] heads = { Color.FromArgb(255, 245, 240, 232), Color.FromArgb(255, 30, 32, 40), Color.FromArgb(255, 232, 240, 236) };
            var inner = RectangleF.Inflate(r, -2 * k, -2 * k);
            using (var p = Gfx.Round(inner, 6 * k)) using (var b = new SolidBrush(heads[i % 3])) g.FillPath(b, p);
            using (var b = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillRectangle(b, inner.X + 6 * k, inner.Y + 6 * k, inner.Width - 12 * k, 10 * k);
            Color ink = i % 3 == 1 ? Color.FromArgb(230, 240, 240, 245) : Color.FromArgb(230, 30, 30, 36);
            using (var b = new SolidBrush(ink)) g.DrawString(new[] { "Lisbon in\nfour days", "Lemon pasta\nwith peas", "Biology:\ncells" }[i % 3], Gfx.F("Georgia", 15 * k, FontStyle.Bold), b, new RectangleF(inner.X + 10 * k, inner.Y + 26 * k, inner.Width * 0.55f, inner.Height - 30 * k));
            Color[] dots = { Color.FromArgb(255, 30, 80, 180), Color.FromArgb(255, 230, 190, 60), Color.FromArgb(255, 34, 160, 110) };
            for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++)
                using (var b = new SolidBrush(dots[(x + y + i) % 3])) g.FillEllipse(b, inner.Right - inner.Width * 0.38f + x * 18 * k, inner.Y + 30 * k + y * 22 * k, 13 * k, 13 * k);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = -1, hb = -1;
            for (int s = 0; s < visible; s++) if (CardRect(s).Contains(e.Location)) { h = s; for (int b = 0; b < 2; b++) if (BtnRect(s, b).Contains(e.Location)) hb = b; }
            if (hasMedia) for (int i = 0; i < 3; i++) if (MediaBtn(i).Contains(e.Location)) hb = 2 + i;
            if (h != hot || hb != hotBtn) { hot = h; hotBtn = hb; Invalidate(); }
            Cursor = h >= 0 || hb >= 0 ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; hotBtn = -1; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (hotBtn >= 2) { MusicWidget.Key(hotBtn == 2 ? (byte)0xB1 : hotBtn == 3 ? (byte)0xB3 : (byte)0xB0); if (hotBtn == 3) DockTiles.Music.Toggled(); Invalidate(); return; }
            if (hot < 0 || first + hot >= wins.Count) return;
            IntPtr h = wins[first + hot];
            if (e.Button == MouseButtons.Middle || hotBtn == 0) { DockNative.CloseWindow(h); return; }
            if (hotBtn == 1) { WindowShots.Take(h); DockNative.Minimize(h); return; }
            if (e.Button == MouseButtons.Left) { DockNative.Activate(h); dock.ClosePopups(); }
        }
    }

    // ==================================================================== a fence, folder or group, opened from the dock
    internal class DockStackForm : DockPopup
    {
        class Entry { public string Name, Path; public Bitmap Icon; public DockItem Member; public bool Dir; }
        readonly List<Entry> entries = new List<Entry>();
        int cols, rowsShown, scroll, hot = -1; bool hotHead;
        float cell, cellH, pad, head;
        string title, sub;
        Point pressPt; int pressIdx = -1;
        bool dropping;

        // ---- a widget in the dock: its full desktop version pops up, live ----
        GlassWindow desk; Timer live; Rectangle deskPanel; float deskScale = 1f; RectangleF deskDst;
        bool IsWidget { get { return Item.Kind == DockKind.Widget; } }
        void SetupWidget()
        {
            string id = DockWindow.DesktopWidgetFor(Item.Path);
            desk = app.Windows.Find(x => x.Id == id);
            title = Lang.L(DockItem.WidgetName(Item.Path)); sub = "";
            pad = 14 * k; head = 52 * k;
            Size cs = new Size((int)(300 * k), (int)(200 * k));
            if (desk != null)
            {
                Rectangle pnl = Rectangle.Empty;
                try { using (desk.RenderContent(out pnl)) { } } catch (Exception ex) { Program.Log(ex); }
                if (pnl.Width > 20 && pnl.Height > 20) cs = pnl.Size;
                // not taller than about half the screen
                float maxH = 460 * k, maxW = 520 * k;
                deskScale = Math.Min(1f, Math.Min(maxW / cs.Width, maxH / cs.Height));
                cs = new Size((int)(cs.Width * deskScale), (int)(cs.Height * deskScale));
            }
            Size = new Size(Math.Max((int)(260 * k), cs.Width + (int)(2 * pad)), (int)head + cs.Height + (int)pad);
            live = new Timer { Interval = Item.Path == "clock" || Item.Path == "timer" ? 250 : 1000 };
            live.Tick += delegate { Invalidate(); };
            live.Start();
        }
        void PaintWidget(Graphics g)
        {
            if (desk == null)
            {
                using (var b = new SolidBrush(P.Sub)) g.DrawString(Lang.L("Not available"), Gfx.F(T.FontName, 13 * k, FontStyle.Regular), b, new RectangleF(0, head, Width, Height - head - pad), Gfx.Center);
                return;
            }
            try
            {
                Rectangle pnl;
                using (var bmp = desk.RenderContent(out pnl))
                {
                    deskPanel = pnl;
                    float w = pnl.Width * deskScale, h = pnl.Height * deskScale;
                    var dst = new RectangleF((Width - w) / 2f, head - 6 * k, w, h); deskDst = dst;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bmp, dst, pnl, GraphicsUnit.Pixel);
                }
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        protected override void OnFormClosed(FormClosedEventArgs e) { if (live != null) { live.Stop(); live.Dispose(); live = null; } base.OnFormClosed(e); }

        public DockStackForm(App app, DockWindow dock, DockItem item) : base(app, dock, item)
        {
            if (item.Kind == DockKind.Widget) { SetupWidget(); return; }
            AllowDrop = item.Kind != DockKind.Group;
            Load();
            pad = 14 * k; head = 52 * k; cell = 96 * k; cellH = 100 * k;
            cols = Math.Max(3, Math.Min(5, (int)Math.Ceiling(Math.Sqrt(Math.Max(1, entries.Count) * 1.6))));
            int rows = Math.Max(1, (entries.Count + cols - 1) / cols);
            rowsShown = Math.Min(4, rows);
            Size = new Size((int)(2 * pad + cols * cell), (int)(head + rowsShown * cellH + pad + (entries.Count == 0 ? 30 * k : 0)));
        }

        void Load()
        {
            entries.Clear();
            if (Item.Kind == DockKind.Group)
            {
                title = Item.Name; sub = string.Format(Lang.L("{0} apps"), Item.Members.Count);
                foreach (var m in Item.Members) entries.Add(new Entry { Name = m.Name, Path = m.Path, Icon = m.Icon, Member = m });
                return;
            }
            List<DesktopItem> list;
            if (Item.Kind == DockKind.Fence)
            {
                var f = app.FenceById(Item.Path);
                title = f != null ? f.Caption : Item.Name;
                list = f != null ? new List<DesktopItem>(f.Items) : new List<DesktopItem>();
            }
            else
            {
                title = string.IsNullOrEmpty(Item.Name) ? Path.GetFileName(Item.Path) : Item.Name;
                list = app.Preview ? PreviewFiles() : Organizer.List(Item.Path);
                list.Sort((a, b) => b.Modified.CompareTo(a.Modified));   // newest first, like a Mac stack
                if (list.Count > 80) list.RemoveRange(80, list.Count - 80);
            }
            sub = list.Count == 1 ? Lang.L("1 item") : string.Format(Lang.L("{0} items"), list.Count);
            foreach (var d in list) entries.Add(new Entry { Name = d.Name, Path = d.Path, Icon = d.Icon, Dir = d.IsDir });
        }

        static List<DesktopItem> PreviewFiles()
        {
            var l = new List<DesktopItem>();
            string dir = Path.Combine(Path.GetTempPath(), "Downloads");
            int i = 0;
            foreach (var n in new[] { "Lisbon itinerary.pdf", "Harbor poster.png", "Launch board.png", "Lemon pasta.pdf", "Specimen.png", "Packing list.txt", "Setup.msi", "Song demo.mp3" })
                l.Add(new DesktopItem(Path.Combine(dir, n), false) { Modified = DateTime.Now.AddHours(-i++ * 7) });
            return l;
        }

        RectangleF CellRect(int i)
        {
            int r = i / cols - scroll, c = i % cols;
            return new RectangleF(pad + c * cell, head + r * cellH, cell, cellH);
        }
        RectangleF HeadBtn { get { float w = 92 * k; return new RectangleF(Width - pad - w, 14 * k, w, 28 * k); } }

        protected override void PaintAll(Graphics g)
        {
            PaintGlass(g);
            using (var b = new SolidBrush(P.Text)) g.DrawString(title, Gfx.F(T.FontName, 15 * k, FontStyle.Bold), b, new RectangleF(pad, 10 * k, Width - 2 * pad - 100 * k, 22 * k), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter });
            using (var b = new SolidBrush(P.Sub)) g.DrawString(sub, Gfx.F(T.FontName, 12 * k, FontStyle.Regular), b, new RectangleF(pad, 30 * k, Width - 2 * pad, 18 * k), Gfx.Left);
            if (Item.Kind != DockKind.Group)
            {
                var hb = HeadBtn;
                Chip(g, hb, hb.Height / 2, hotHead);
                using (var b = new SolidBrush(P.Text)) g.DrawString(Item.Kind == DockKind.Fence || IsWidget ? Lang.L("To desktop") : Lang.L("Open"), Gfx.F(T.FontName, 12 * k, FontStyle.Bold), b, hb, Gfx.Center);
            }
            if (IsWidget) { PaintWidget(g); return; }
            if (dropping) using (var p = Gfx.Round(new RectangleF(3, 3, Width - 7, Height - 7), 14 * k)) using (var pen = new Pen(P.Accent, 2.5f * k)) g.DrawPath(pen, p);
            if (entries.Count == 0)
            {
                using (var b = new SolidBrush(P.Sub)) g.DrawString(Lang.L("Empty — drop files here"), Gfx.F(T.FontName, 13 * k, FontStyle.Regular), b, new RectangleF(0, head, Width, Height - head - pad), Gfx.Center);
                return;
            }
            var st = g.Save();
            g.SetClip(new RectangleF(0, head - 2, Width, rowsShown * cellH + 4));
            var fN = Gfx.F(T.FontName, 11.5f * k, FontStyle.Regular);
            var sf = new StringFormat(Gfx.TopCenterWrap) { Trimming = StringTrimming.EllipsisCharacter };
            for (int i = 0; i < entries.Count; i++)
            {
                var r = CellRect(i);
                if (r.Bottom < head || r.Y > head + rowsShown * cellH) continue;
                if (i == hot) Chip(g, RectangleF.Inflate(r, -3 * k, -3 * k), 10 * k, true);
                var e = entries[i];
                var ir = new RectangleF(r.X + r.Width / 2 - 24 * k, r.Y + 8 * k, 48 * k, 48 * k);
                if (e.Icon != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(e.Icon, ir); }
                else DockTiles.Letter(g, ir, e.Dir ? "" : e.Name, e.Dir ? "folder" : null);
                using (var b = new SolidBrush(P.Text)) g.DrawString(e.Name, fN, b, new RectangleF(r.X + 4 * k, ir.Bottom + 4 * k, r.Width - 8 * k, 32 * k), sf);
            }
            g.Restore(st);
        }

        int HitEntry(Point p)
        {
            if (p.Y < head || p.Y > head + rowsShown * cellH) return -1;
            for (int i = 0; i < entries.Count; i++) if (CellRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (pressIdx >= 0 && (e.Button & MouseButtons.Left) != 0)
            {
                Size ds = SystemInformation.DragSize;
                if (Math.Abs(e.X - pressPt.X) > ds.Width || Math.Abs(e.Y - pressPt.Y) > ds.Height) { int i = pressIdx; pressIdx = -1; DragOut(i); return; }
            }
            int h = HitEntry(e.Location); bool hh = Item.Kind != DockKind.Group && HeadBtn.Contains(e.Location);
            if (h != hot || hh != hotHead) { hot = h; hotHead = hh; Invalidate(); }
            Cursor = h >= 0 || hh ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { pressIdx = HitEntry(e.Location); pressPt = e.Location; } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; hotHead = false; Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int rows = (entries.Count + cols - 1) / cols;
            int n = Math.Max(0, Math.Min(rows - rowsShown, scroll + (e.Delta > 0 ? -1 : 1)));
            if (n != scroll) { scroll = n; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            pressIdx = -1;
            if (hotHead && e.Button == MouseButtons.Left)
            {
                if (Item.Kind == DockKind.Fence) { dock.ClosePopups(); dock.RemoveItem(Item, false); }
                else if (IsWidget) { dock.ClosePopups(); dock.RemoveItem(Item, true); }
                else { try { Process.Start("explorer.exe", "\"" + Item.Path + "\""); } catch { } dock.ClosePopups(); }
                return;
            }
            // the widget's own buttons work here too (play, pause, start the timer...)
            if (IsWidget)
            {
                if (desk != null && e.Button == MouseButtons.Left && deskDst.Contains(e.Location))
                {
                    var p = new Point((int)((e.X - deskDst.X) / deskScale + deskPanel.X), (int)((e.Y - deskDst.Y) / deskScale + deskPanel.Y));
                    desk.ClickAt(p, e.Button); Invalidate();
                }
                return;
            }
            int i = HitEntry(e.Location);
            if (i < 0) return;
            var en = entries[i];
            if (e.Button == MouseButtons.Right) { EntryMenu(en); return; }
            if (e.Button != MouseButtons.Left) return;
            if (en.Member != null)
            {
                dock.ClosePopups();
                if (en.Member.Windows.Count > 0) DockNative.Activate(en.Member.Windows[0]); else dock.Launch(en.Member, null);
                return;
            }
            OpenPath(en.Path);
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

        void EntryMenu(Entry en)
        {
            var m = app.NewMenu();
            if (en.Member != null)
            {
                m.Items.Add(Lang.L("Open"), null, delegate { dock.ClosePopups(); dock.Launch(en.Member, null); });
                m.Items.Add(Lang.L("Take out of the group"), null, delegate { dock.ClosePopups(); dock.TakeOutOfGroup(Item, en.Member); });
            }
            else
            {
                m.Items.Add(Lang.L("Open"), null, delegate { OpenPath(en.Path); });
                if (en.Path != DesktopItem.RecycleBinPath)
                {
                    m.Items.Add(Lang.L("Show in File Explorer"), null, delegate { try { Process.Start("explorer.exe", "/select,\"" + en.Path + "\""); } catch { } });
                    m.Items.Add(Lang.L("Delete (Recycle Bin)"), null, delegate { dock.ClosePopups(); dock.RecycleWithConfirm(new[] { en.Path }); });
                }
            }
            m.Show(Cursor.Position);
        }

        /// <summary>Drag a file out of the stack into any app or folder; drag an app out of a group to put it back in the dock.</summary>
        void DragOut(int i)
        {
            var en = entries[i];
            if (en.Member != null) { dock.ClosePopups(); dock.TakeOutOfGroup(Item, en.Member); return; }
            if (en.Path == DesktopItem.RecycleBinPath) return;
            var data = new DataObject();
            var files = new System.Collections.Specialized.StringCollection(); files.Add(en.Path);
            data.SetFileDropList(files);
            data.SetData(FenceWindow.ItemFormat, en.Path);
            try { DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); } catch (Exception ex) { Program.Log(ex); }
            app.RescanSoon();
        }

        // files dropped onto the open stack go into it
        protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); Over(e); }
        protected override void OnDragOver(DragEventArgs e) { base.OnDragOver(e); Over(e); }
        protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); dropping = false; Invalidate(); }
        void Over(DragEventArgs e)
        {
            bool ok = e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop);
            e.Effect = ok ? ((e.KeyState & 8) != 0 ? DragDropEffects.Copy : DragDropEffects.Move) & e.AllowedEffect : DragDropEffects.None;
            if (ok && e.Effect == DragDropEffects.None) e.Effect = e.AllowedEffect & DragDropEffects.Copy;
            if (dropping != ok) { dropping = ok; Invalidate(); }
        }
        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            dropping = false; Invalidate();
            string[] files = null;
            try { files = e.Data.GetData(DataFormats.FileDrop) as string[]; } catch { }
            if (files == null || files.Length == 0) return;
            bool copy = (e.KeyState & 8) != 0;
            e.Effect = DragDropEffects.Copy;
            string[] list = (string[])files.Clone();
            BeginInvoke(new Action(delegate { dock.DropFiles(Item, null, false, list, copy); dock.ClosePopups(); }));
        }
    }

    // ==================================================================== asking people who update
    internal class DockAskForm : GlassForm
    {
        readonly Action<bool> done;
        int hotBtn = -1; bool answered;
        Point dragFrom; bool dragging;
        public DockAskForm(App app, Action<bool> done) : base(app)
        {
            this.done = done;
            ShowInTaskbar = true; TopMost = true;
            if (app.AppIcon != null) Icon = app.AppIcon;
            int w = (int)(620 * k), h = (int)(470 * k);
            Rectangle wa = app.Preview ? new Rectangle(0, 0, 1920, 1040) : Screen.PrimaryScreen.WorkingArea;
            Bounds = new Rectangle(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2, w, h);
            FormClosed += delegate { if (!answered) { answered = true; done(false); } };
        }
        int Pad { get { return (int)(32 * k); } }
        Rectangle YesRect { get { int bw = (int)(190 * k), bh = (int)(42 * k); return new Rectangle(Width - Pad - bw, Height - Pad - bh, bw, bh); } }
        Rectangle NoRect { get { var y = YesRect; int bw = (int)(120 * k); return new Rectangle(y.X - bw - (int)(12 * k), y.Y, bw, y.Height); } }

        protected override void PaintAll(Graphics g)
        {
            PaintGlass(g);
            using (var b = new SolidBrush(P.Text)) g.DrawString(Lang.L("Meet the GlassDesk dock"), Gfx.F(T.DisplayFont, 27 * k, FontStyle.Bold), b, new RectangleF(Pad, Pad - 4 * k, Width - 2 * Pad, 40 * k), Gfx.Left);
            using (var b = new SolidBrush(P.Sub)) g.DrawString(Lang.L("New in this update. Your apps, fences and widgets in one glass bar."), Gfx.F(T.FontName, 14 * k, FontStyle.Regular), b, new RectangleF(Pad, Pad + 38 * k, Width - 2 * Pad, 24 * k), Gfx.Left);
            // a small dock on a slice of wallpaper
            var stage = new RectangleF(Pad, Pad + 76 * k, Width - 2 * Pad, 130 * k);
            using (var p = Gfx.Round(stage, 14 * k))
            {
                var st = g.Save(); g.SetClip(p, CombineMode.Intersect);
                using (var lg = new LinearGradientBrush(stage, Color.FromArgb(255, 40, 60, 140), Color.FromArgb(255, 190, 80, 150), 20f)) g.FillRectangle(lg, stage);
                Gfx.Glow(g, new PointF(stage.Right - 60 * k, stage.Y + 10 * k), 160 * k, Color.FromArgb(140, 255, 190, 120));
                string[] names = { "File Explorer", "Browser", "Music", "Mail", "Photos", "Code" };
                float ic = 40 * k, gap = 10 * k, total = (names.Length + 3) * (ic + gap) + 3 * gap;
                var bar = new RectangleF(stage.X + (stage.Width - total) / 2, stage.Bottom - ic - 30 * k, total, ic + 16 * k);
                using (var bp = Gfx.Round(bar, 18 * k)) { using (var b = new SolidBrush(Color.FromArgb(90, 255, 255, 255))) g.FillPath(b, bp); using (var pen = new Pen(Color.FromArgb(120, 255, 255, 255), 1f)) g.DrawPath(pen, bp); }
                float x = bar.X + gap;
                DockTiles.Start(g, new RectangleF(x, bar.Y + 8 * k, ic, ic), P.Accent); x += ic + gap;
                for (int i = 0; i < names.Length; i++)
                {
                    float s = i == 3 ? 1.35f : i == 2 || i == 4 ? 1.15f : 1f;
                    using (var bmp = DockTiles.SampleIcon(names[i], i)) g.DrawImage(bmp, new RectangleF(x, bar.Bottom - 8 * k - ic * s, ic * s, ic * s));
                    x += ic * s + gap;
                }
                x += gap;
                DockTiles.Widget(g, new RectangleF(x, bar.Y + 8 * k, ic, ic), app, new DockItem { Kind = DockKind.Widget, Path = "clock" }, true); x += ic + gap;
                DockTiles.Letter(g, new RectangleF(x, bar.Y + 8 * k, ic, ic), "", "folder");
                g.Restore(st);
            }
            // what it does
            string[][] pts =
            {
                new[] { Lang.L("Open and switch apps"), Lang.L("Point at an open app to see its windows live.") },
                new[] { Lang.L("Drag a fence or widget onto it"), Lang.L("It lives in the dock and opens with a click.") },
                new[] { Lang.L("Make it yours"), Lang.L("Left, bottom or right, 7 looks, auto-hide, groups.") },
                new[] { Lang.L("Problem? Ctrl + Alt + X"), Lang.L("Turns the dock off and brings everything back.") },
            };
            float ty = stage.Bottom + 18 * k, colW = (Width - 2 * Pad - 16 * k) / 2f;
            for (int i = 0; i < pts.Length; i++)
            {
                float px = Pad + (i % 2) * (colW + 16 * k), py = ty + (i / 2) * 58 * k;
                using (var b = new SolidBrush(P.Accent)) g.FillEllipse(b, px, py + 6 * k, 8 * k, 8 * k);
                using (var b = new SolidBrush(P.Text)) g.DrawString(pts[i][0], Gfx.F(T.FontName, 13.5f * k, FontStyle.Bold), b, new RectangleF(px + 16 * k, py, colW - 16 * k, 22 * k), Gfx.Left);
                using (var b = new SolidBrush(P.Sub)) g.DrawString(pts[i][1], Gfx.F(T.FontName, 12 * k, FontStyle.Regular), b, new RectangleF(px + 16 * k, py + 22 * k, colW - 16 * k, 34 * k), Gfx.TopLeftWrap);
            }
            var fB = Gfx.F(T.FontName, 13.5f * k, FontStyle.Bold);
            Chip(g, NoRect, NoRect.Height / 2f, hotBtn == 0);
            using (var b = new SolidBrush(P.Text)) g.DrawString(Lang.L("Not now"), fB, b, NoRect, Gfx.Center);
            AccentButton(g, YesRect, Lang.L("Turn on the dock"), fB, hotBtn == 1);
            using (var b = new SolidBrush(P.Sub)) g.DrawString(Lang.L("Change it any time in Settings › Dock."), Gfx.F(T.FontName, 11.5f * k, FontStyle.Regular), b, new RectangleF(Pad, NoRect.Y, NoRect.X - Pad - 8 * k, NoRect.Height), Gfx.TopLeftWrap);
        }

        int Hit(Point p) { return NoRect.Contains(p) ? 0 : YesRect.Contains(p) ? 1 : -1; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) { Location = new Point(Left + e.X - dragFrom.X, Top + e.Y - dragFrom.Y); return; }
            int h = Hit(e.Location); if (h != hotBtn) { hotBtn = h; Invalidate(); }
            Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left && Hit(e.Location) < 0) { dragging = true; dragFrom = e.Location; } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging) { dragging = false; Invalidate(); return; }
            int h = Hit(e.Location);
            if (h < 0 || e.Button != MouseButtons.Left) return;
            answered = true; Close(); done(h == 1);
        }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); else if (e.KeyCode == Keys.Enter) { answered = true; Close(); done(true); } base.OnKeyDown(e); }
        protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); Invalidate(); }
    }
}
