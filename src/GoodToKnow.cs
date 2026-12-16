// GlassDesk 2.5.7 - "Good to know": the keys and tricks of the dock, the top bar and Spotlight on one page.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace GlassDesk
{
    internal class GoodToKnowForm : GlassForm
    {
        static GoodToKnowForm open;
        public static void Show(App app)
        {
            if (open != null && !open.IsDisposed) { open.Activate(); return; }
            open = new GoodToKnowForm(app);
            open.Show();
        }

        string[][] Tips()
        {
            return new[]
            {
                new[] { "Ctrl + Alt + X", Lang.L("Something wrong? Turns the dock off and brings the Windows taskbar and your panels back.") },
                new[] { app.SpotlightKey.Length > 0 ? app.SpotlightKey : "Win + Space", Lang.L("Spotlight: find apps, files, settings, do math or search the web.") },
                new[] { "Ctrl + Alt + Space", Lang.L("Peek at the desktop: your panels come to the front. Esc puts them back.") },
                new[] { "Ctrl + Alt + G", Lang.L("Hide or show all panels.") },
                new[] { "Ctrl + Alt + Esc", Lang.L("Force Quit Apps: end an app that stopped responding.") },
                new[] { app.Settings.ShotKeys ? "Ctrl + Shift + 5" : Lang.L("Screenshot"), Lang.L("Screenshots: whole screen, a window or an area. Space switches between area and window, hold Ctrl to copy.") },
                new[] { "Ctrl + Y", Lang.L("In Spotlight: Quick Look at the file you picked. Ctrl + Enter shows it in File Explorer.") },
                new[] { Lang.L("Drag"), Lang.L("Drag apps, files, fences or widgets onto the dock. Drag them off to remove them.") },
                new[] { Lang.L("Point"), Lang.L("Point at an app to see its windows, at a fence, folder or widget to open it.") },
                new[] { Lang.L("Right-click"), Lang.L("Right-click the dock or the top bar to change them: look, icon colors, what they show.") },
                new[] { Lang.L("Scroll"), Lang.L("Scroll on the dock to switch between your docks (Work, Games…).") },
                new[] { Lang.L("Light mode"), Lang.L("Games, full screen, or a busy PC: no glass, no blur and no animations until it calms down.") },
            };
        }

        float rowH;
        internal GoodToKnowForm(App app) : base(app)
        {
            Text = Lang.L("Good to know");
            ShowInTaskbar = true; TopMost = true; StartPosition = FormStartPosition.CenterScreen;
            rowH = 50 * k;
            Size = new Size((int)(760 * k), (int)(96 * k + Tips().Length * rowH + 20 * k));
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { open = null; base.OnFormClosed(e); }

        RectangleF CloseBox { get { return new RectangleF(Width - 44 * k, 14 * k, 28 * k, 28 * k); } }

        protected override void PaintAll(Graphics g)
        {
            PaintGlass(g);
            float pad = 24 * k;
            using (var b = new SolidBrush(P.Text)) g.DrawString(Lang.L("Good to know"), Gfx.F(T.FontName, 20 * k, FontStyle.Bold), b, new PointF(pad, 18 * k));
            using (var b = new SolidBrush(P.Sub)) g.DrawString(Lang.L("Keys and tricks for the dock, the top bar and Spotlight"), Gfx.F(T.FontName, 12.5f * k, FontStyle.Regular), b, new PointF(pad, 52 * k));
            var cb = CloseBox;
            using (var p = new Pen(P.Sub, 2f * k)) { g.DrawLine(p, cb.X + 8 * k, cb.Y + 8 * k, cb.Right - 8 * k, cb.Bottom - 8 * k); g.DrawLine(p, cb.Right - 8 * k, cb.Y + 8 * k, cb.X + 8 * k, cb.Bottom - 8 * k); }
            float y = 86 * k;
            var fk = Gfx.F(T.FontName, 12.5f * k, FontStyle.Bold); var ft = Gfx.F(T.FontName, 12.5f * k, FontStyle.Regular);
            foreach (var t in Tips())
            {
                var chip = new RectangleF(pad, y + 8 * k, 150 * k, 30 * k);
                Chip(g, chip, 9 * k, false);
                using (var b = new SolidBrush(P.Text)) g.DrawString(t[0], fk, b, chip, Gfx.Center);
                using (var b = new SolidBrush(P.Text)) g.DrawString(t[1], ft, b, new RectangleF(chip.Right + 16 * k, y, Width - chip.Right - 16 * k - pad, rowH), new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord });
                y += rowH;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (CloseBox.Contains(e.Location)) Close();
        }
        // drag it by anywhere
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && !CloseBox.Contains(e.Location)) { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); }
        }
    }
}
