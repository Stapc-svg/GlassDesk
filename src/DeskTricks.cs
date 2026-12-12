// GlassDesk 2.2 - two desktop tricks:
//  • Double-click an empty spot on the desktop: every fence, widget and desktop icon fades away, for a
//    clean wallpaper (screenshots, video calls). Double-click again and they come back.
//  • Peek (Ctrl + Alt + Space): your fences and widgets come up on top of your open apps for a moment.
//    Pick a file, press Esc or click outside them, and they go back behind your windows.
// GlassDesk does not hook the mouse or change Explorer: it only checks, a few times a second, whether the
// left button went down over the desktop itself, and asks the desktop whether an icon is selected.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace GlassDesk
{
    internal sealed class PeekShade : Form
    {
        readonly Timer fade;
        public PeekShade(Action done)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black; Opacity = 0; TopMost = true; KeyPreview = true;
            Bounds = SystemInformation.VirtualScreen;
            Text = "GlassDesk peek";
            MouseDown += delegate { done(); };
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) done(); };
            fade = new Timer { Interval = 15 };
            int start = Environment.TickCount;
            fade.Tick += delegate { double t = Math.Min(1, (Environment.TickCount - start) / 160.0); Opacity = 0.45 * t; if (t >= 1) fade.Stop(); };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnShown(EventArgs e) { base.OnShown(e); fade.Start(); }
        protected override void Dispose(bool disposing) { if (disposing) fade.Dispose(); base.Dispose(disposing); }
    }
}
