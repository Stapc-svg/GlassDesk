// GlassDesk 3.3 - what is behind the dock, for its liquid glass.
// You chose "everything on screen": the glass bends your windows too, not only the wallpaper. A thread keeps a
// copy of the thin strip of screen around the dock's bar:
//   * strong PCs: the graphics card hands it over (DirectX desktop duplication, only when the screen changed);
//   * other PCs: a normal screen copy, often while things change behind the dock and rarely when nothing does.
// The copy shows the dock too, so its own last picture is taken back out (where it was see-through, what was
// behind is worked out exactly; where it was solid, the last known picture stays). The middle of the glass is
// see-through anyway: Windows itself shows what's behind there, live. Only the rim needs the copy.
// If copying doesn't work on a PC, the wallpaper is used instead.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace GlassDesk
{
    internal sealed class ScreenBehind : IDisposable
    {
        public Rectangle Area;                 // the strip of screen we keep (screen pixels)
        public int[] Clean = new int[0];       // Area.Width × Area.Height, 0xFFRRGGBB, without the dock in it
        public int Version;                    // goes up when Clean changed enough to draw again
        public volatile string Source = "wallpaper";   // "directx", "copy" or "wallpaper"
        public string Error = "";

        // ---- what the dock wants (set on the dock's thread) ----
        volatile bool want, useDx, useCopy; volatile bool lowPower;
        Rectangle wantArea;
        readonly object gate = new object();
        Thread thread; volatile bool stop;
        readonly AutoResetEvent wake = new AutoResetEvent(false);

        // ---- handed over by the thread ----
        int[] fresh; Rectangle freshArea; bool freshNew; int freshAt; bool freshFromDx;

        bool? copyHasUs;                       // does the normal screen copy contain layered windows? (depends on Windows)
        int lastSig;
        public bool Vertical;                  // the dock stands at the left or right (fill gaps sideways)
        byte[] unk = new byte[0];

        /// <summary>Turns the copying on or off, for this strip of screen.</summary>
        public void Want(bool on, Rectangle area, bool directX, bool copy, bool low)
        {
            lock (gate) { wantArea = area; }
            useDx = directX; useCopy = copy; lowPower = low;
            bool was = want; want = on && (directX || copy) && Native.IsWindows;
            if (want && thread == null)
            {
                thread = new Thread(Run) { IsBackground = true, Name = "GlassDesk glass copy", Priority = ThreadPriority.BelowNormal };
                thread.Start();
            }
            if (want != was) wake.Set();
            if (!want && Source != "wallpaper") Source = "wallpaper";
        }

        /// <summary>Starts the strip from the wallpaper (until a real copy comes in, and where the copy can't see).</summary>
        public void Seed(Rectangle area, Rectangle screen)
        {
            if (area == Area && Clean.Length == area.Width * area.Height) return;
            Area = area;
            Clean = new int[Math.Max(1, area.Width * area.Height)];
            try
            {
                var wp = Backdrop.For(screen, -3);
                if (wp != null)
                {
                    var r = Rectangle.Intersect(new Rectangle(area.X - screen.X, area.Y - screen.Y, area.Width, area.Height), new Rectangle(0, 0, wp.Width, wp.Height));
                    if (r.Width > 0 && r.Height > 0)
                    {
                        var bd = wp.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                        try
                        {
                            for (int y = 0; y < r.Height; y++)
                                Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), Clean, (r.Y - (area.Y - screen.Y) + y) * area.Width + (r.X - (area.X - screen.X)), r.Width);
                        }
                        finally { wp.UnlockBits(bd); }
                    }
                }
            }
            catch (Exception ex) { Program.Log(ex); }
            for (int i = 0; i < Clean.Length; i++) Clean[i] |= unchecked((int)0xFF000000);
            Version++;
        }

        /// <summary>On the dock's thread: takes in the newest copy (minus the dock's own picture). True when the glass
        /// should be drawn again.</summary>
        public bool Pump(LayeredCanvas me)
        {
            int[] cap; Rectangle at; int capAt; bool dx;
            lock (gate)
            {
                if (!freshNew) return false;
                freshNew = false; cap = fresh; at = freshArea; capAt = freshAt; dx = freshFromDx;
                fresh = null;
            }
            if (cap == null || at != Area || Clean.Length != at.Width * at.Height) { Recycle(cap); return false; }
            try { TakeIn(cap, me, capAt, dx); }
            catch (Exception ex) { Program.Log(ex); }
            Recycle(cap);
            // has it changed enough to be seen? (every 4th pixel, colors rounded)
            int sig = 17, W = Area.Width, H = Area.Height;
            for (int y = 1; y < H; y += 4)
                for (int x = 1; x < W; x += 4)
                {
                    int c = Clean[y * W + x];
                    sig = sig * 31 + ((c >> 4) & 0x0F0F0F);
                }
            if (sig == lastSig) return false;
            lastSig = sig; Version++;
            return true;
        }

        int[] spare;
        void Recycle(int[] b) { if (b != null) lock (gate) spare = b; }

        void TakeIn(int[] cap, LayeredCanvas me, int capAt, bool dx)
        {
            int W = Area.Width, H = Area.Height;
            var mine = me != null && me.Bmp != null ? Rectangle.Intersect(Area, new Rectangle(me.PushedTo.X, me.PushedTo.Y, me.Width, me.Height)) : Rectangle.Empty;
            int[] m = null;
            if (mine.Width > 0 && mine.Height > 0) m = me.ReadPushed(mine);
            float ga = me != null ? me.PushedAlpha / 255f : 1f;
            bool hasUs = dx;
            if (!dx && m != null)
            {
                // does this kind of copy show layered windows? compare where the dock is solid
                long diff = 0; int n = 0;
                for (int y = 0; y < mine.Height; y += 2)
                    for (int x = 0; x < mine.Width; x += 3)
                    {
                        int mm = m[y * mine.Width + x];
                        if ((((mm >> 24) & 255) * ga) < 250) continue;
                        int c = cap[(mine.Y - Area.Y + y) * W + (mine.X - Area.X + x)];
                        diff += Math.Abs(((c >> 16) & 255) - ((mm >> 16) & 255)) + Math.Abs(((c >> 8) & 255) - ((mm >> 8) & 255)) + Math.Abs((c & 255) - (mm & 255));
                        n++;
                    }
                if (n >= 40) copyHasUs = diff < 18L * 3 * n;
                hasUs = copyHasUs != false;
            }
            // the dock may have drawn a new frame since the copy was made: then only trust what was see-through
            bool unsure = me != null && Math.Abs(unchecked(capAt - me.PushedAt)) < 60;
            if (unk.Length != W * H) unk = new byte[W * H]; else Array.Clear(unk, 0, unk.Length);
            bool anyUnknown = false;
            for (int y = 0; y < H; y++)
            {
                int sy = Area.Y + y;
                int row = y * W;
                bool inRows = m != null && sy >= mine.Y && sy < mine.Bottom;
                for (int x = 0; x < W; x++)
                {
                    int c = cap[row + x];
                    int sx = Area.X + x;
                    if (hasUs && inRows && sx >= mine.X && sx < mine.Right)
                    {
                        int mm = m[(sy - mine.Y) * mine.Width + (sx - mine.X)];
                        float a = ((mm >> 24) & 255) * ga / 255f;
                        if (a > 0.004f)
                        {
                            if (a > 0.7f || unsure) { unk[row + x] = 1; anyUnknown = true; continue; }   // solid there (an icon, the rim): filled in below
                            float inv = 1f / (1f - a);
                            int r = Cl((((c >> 16) & 255) - ((mm >> 16) & 255) * ga) * inv), g = Cl((((c >> 8) & 255) - ((mm >> 8) & 255) * ga) * inv), b = Cl(((c & 255) - (mm & 255) * ga) * inv);
                            Clean[row + x] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
                            continue;
                        }
                    }
                    Clean[row + x] = c | unchecked((int)0xFF000000);
                }
            }
            if (anyUnknown) FillGaps(W, H);
        }

        /// <summary>Where the dock itself was solid we can't see what's behind: blend across from the nearest pixels
        /// we do know, above and below (or left and right for a dock at the side). Only the rim borrows from there.</summary>
        void FillGaps(int W, int H)
        {
            int outer = Vertical ? H : W, inner = Vertical ? W : H;
            for (int o = 0; o < outer; o++)
            {
                int i = 0;
                while (i < inner)
                {
                    int idx = Vertical ? o * W + i : i * W + o;
                    if (unk[idx] == 0) { i++; continue; }
                    int start = i;
                    while (i < inner && unk[Vertical ? o * W + i : i * W + o] != 0) i++;
                    int before = start - 1, after = i;   // known neighbours (or outside)
                    int cb = before >= 0 ? Clean[Vertical ? o * W + before : before * W + o] : 0;
                    int ca = after < inner ? Clean[Vertical ? o * W + after : after * W + o] : 0;
                    if (before < 0 && after >= inner) continue;   // nothing known in this line: keep what we had
                    if (before < 0) cb = ca; if (after >= inner) ca = cb;
                    int n = after - before;
                    for (int j = start; j < i; j++)
                    {
                        float t = (j - before) / (float)n;
                        int r = (int)(((cb >> 16) & 255) * (1 - t) + ((ca >> 16) & 255) * t), g = (int)(((cb >> 8) & 255) * (1 - t) + ((ca >> 8) & 255) * t), b = (int)((cb & 255) * (1 - t) + (ca & 255) * t);
                        Clean[Vertical ? o * W + j : j * W + o] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
                    }
                }
            }
        }
        static int Cl(float v) { return v <= 0 ? 0 : v >= 255 ? 255 : (int)v; }

        // ================================================================ the copying thread
        void Run()
        {
            DxCapture dxc = null; bool dxBroken = false;
            Bitmap gdi = null;
            int[] last = null; int interval = 40, sameCount = 0;
            while (!stop)
            {
                try
                {
                    if (!want) { if (dxc != null) { dxc.Dispose(); dxc = null; } wake.WaitOne(1000); continue; }
                    Rectangle area; lock (gate) area = wantArea;
                    if (area.Width < 4 || area.Height < 4) { wake.WaitOne(200); continue; }
                    int[] buf; lock (gate) { buf = spare; spare = null; }
                    if (buf == null || buf.Length != area.Width * area.Height) buf = new int[area.Width * area.Height];
                    int got = 0; bool fromDx = false;
                    int t0 = Environment.TickCount;
                    if (useDx && !dxBroken)
                    {
                        if (dxc == null)
                        {
                            dxc = new DxCapture();
                            if (!dxc.Init(area)) { Error = "DirectX: " + dxc.Error; Program.Log(new Exception("Glass copy: " + Error)); dxc.Dispose(); dxc = null; dxBroken = true; }
                        }
                        if (dxc != null)
                        {
                            got = dxc.Grab(area, buf, 120);
                            if (got < 0) { Error = "DirectX: " + dxc.Error; Program.Log(new Exception("Glass copy: " + Error)); dxc.Dispose(); dxc = null; dxBroken = true; got = 0; }
                            else { fromDx = true; Source = "directx"; }
                            if (got == 1)
                            {
                                if (last != null && Same(buf, last)) got = 0;
                                else { if (last == null || last.Length != buf.Length) last = new int[buf.Length]; Array.Copy(buf, last, buf.Length); }
                                // at most 60 copies a second
                                int spent = Environment.TickCount - t0; if (spent < 16) Thread.Sleep(16 - spent);
                            }
                        }
                    }
                    if (dxc == null && useCopy)
                    {
                        // the normal copy: quick while things change behind the dock, slow when nothing does
                        if (gdi == null || gdi.Width != area.Width || gdi.Height != area.Height) { if (gdi != null) gdi.Dispose(); gdi = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb); }
                        try
                        {
                            using (var g = Graphics.FromImage(gdi)) g.CopyFromScreen(area.X, area.Y, 0, 0, area.Size, CopyPixelOperation.SourceCopy);
                            var bd = gdi.LockBits(new Rectangle(0, 0, gdi.Width, gdi.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                            try { for (int y = 0; y < area.Height; y++) Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), buf, y * area.Width, area.Width); }
                            finally { gdi.UnlockBits(bd); }
                            Source = "copy";
                            if (last != null && last.Length == buf.Length && Same(buf, last)) { got = 0; sameCount++; }
                            else { got = 1; sameCount = 0; if (last == null || last.Length != buf.Length) last = new int[buf.Length]; Array.Copy(buf, last, buf.Length); }
                        }
                        catch { got = 0; sameCount = 100; }   // locked screen, UAC... try again a bit later
                        int baseMs = lowPower ? 150 : 50;   // up to 20 copies a second (DirectX: up to 60)
                        interval = sameCount == 0 ? baseMs : Math.Min(lowPower ? 800 : 350, baseMs + sameCount * 20);
                    }
                    else if (dxc == null) { Source = "wallpaper"; wake.WaitOne(500); }
                    if (got == 1)
                    {
                        lock (gate)
                        {
                            if (fresh != null) spare = fresh;
                            fresh = buf; freshArea = area; freshNew = true; freshAt = Environment.TickCount; freshFromDx = fromDx;
                        }
                    }
                    else lock (gate) { if (spare == null) spare = buf; }
                    if (dxc == null && useCopy) wake.WaitOne(interval);
                }
                catch (Exception ex) { Program.Log(ex); Thread.Sleep(500); }
            }
            if (dxc != null) dxc.Dispose();
            if (gdi != null) gdi.Dispose();
        }

        static bool Same(int[] a, int[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i += 7) if (((a[i] ^ b[i]) & 0xF8F8F8) != 0) return false;
            return true;
        }

        public void Dispose() { stop = true; want = false; wake.Set(); }
    }
}
