// The last picture of each app window, so a minimized window still shows what it looked like in the dock's
// window preview (Windows has no live picture of a minimized window). Only the app's own window is copied
// (PrintWindow), never the screen; pictures stay in memory, small, and are never saved.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;

namespace GlassDesk
{
    internal static class WindowShots
    {
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
        static readonly Dictionary<IntPtr, Bitmap> shots = new Dictionary<IntPtr, Bitmap>();
        static readonly object gate = new object();
        static int busy;
        const int MaxW = 640, MaxKeep = 24;

        /// <summary>The last picture of this window, or null.</summary>
        public static Bitmap Get(IntPtr h) { lock (gate) { Bitmap b; return shots.TryGetValue(h, out b) ? b : null; } }

        /// <summary>Takes a new picture of the window in the background (skipped if one is already being taken).</summary>
        public static void TakeSoon(IntPtr h)
        {
            if (!Native.IsWindows || h == IntPtr.Zero || DockNative.IsIconic(h)) return;
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate { try { Take(h); } catch { } finally { busy = 0; } });
        }

        /// <summary>Takes it now, on this thread (used right before GlassDesk minimizes a window itself).</summary>
        public static void Take(IntPtr h)
        {
            if (!Native.IsWindows || h == IntPtr.Zero || DockNative.IsIconic(h) || !Native.IsWindowVisible(h)) return;
            var r = DockNative.Bounds(h);
            if (r.Width < 80 || r.Height < 60 || r.Width > 8000 || r.Height > 8000) return;
            Bitmap small = null;
            using (var full = new Bitmap(r.Width, r.Height))
            {
                bool ok;
                using (var g = Graphics.FromImage(full))
                {
                    IntPtr dc = g.GetHdc();
                    try { ok = PrintWindow(h, dc, 2 /*PW_RENDERFULLCONTENT: apps drawn with the graphics card too*/); }
                    finally { g.ReleaseHdc(dc); }
                }
                if (!ok || LooksEmpty(full)) return;
                float s = Math.Min(1f, MaxW / (float)r.Width);
                small = new Bitmap(Math.Max(1, (int)(r.Width * s)), Math.Max(1, (int)(r.Height * s)));
                using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(full, 0, 0, small.Width, small.Height); }
            }
            lock (gate)
            {
                Bitmap old; if (shots.TryGetValue(h, out old)) old.Dispose();
                shots[h] = small;
                if (shots.Count > MaxKeep) Forget();
            }
        }

        /// <summary>Some apps answer with an all-black picture; that is no use.</summary>
        static bool LooksEmpty(Bitmap b)
        {
            int dark = 0, n = 0;
            for (int y = b.Height / 8; y < b.Height; y += Math.Max(1, b.Height / 8))
                for (int x = b.Width / 8; x < b.Width; x += Math.Max(1, b.Width / 8)) { var c = b.GetPixel(x, y); n++; if (c.R + c.G + c.B < 12) dark++; }
            return n > 0 && dark == n;
        }

        /// <summary>Drops pictures of windows that are gone.</summary>
        public static void Forget()
        {
            lock (gate)
            {
                var gone = new List<IntPtr>();
                foreach (var h in shots.Keys) if (!DockNative.IsWindow(h)) gone.Add(h);
                foreach (var h in gone) { shots[h].Dispose(); shots.Remove(h); }
            }
        }
    }
}
