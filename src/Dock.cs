// GlassDesk 2.3 - the dock: a glass bar at the bottom (or left / right) of the screen with your apps,
// the apps that are open, groups, fences, folders, widgets and the Recycle Bin.
// It is one layered window drawn as a single picture, like the desktop panels. It only animates while
// you use it; when nothing moves it checks the mouse a few times a second and uses no CPU otherwise.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GlassDesk
{
    internal partial class DockWindow : Form
    {
        readonly App app;
        Settings S { get { return app.Settings; } }
        Theme T { get { return app.Theme; } }

        public List<DockItem> Items = new List<DockItem>();          // what you put in the dock (saved)
        List<DockItem> running = new List<DockItem>();               // open apps that aren't pinned
        List<DockItem> shown = new List<DockItem>();                 // what is drawn, in order

        // ---------------------------------------------------------------- geometry
        string edge = "bottom";
        Rectangle screen;          // the whole monitor
        Rectangle area;            // where the dock sits (the work area, or the strip kept free for it)
        float I;                   // icon size
        float pad, gap, margin;
        float BarThick { get { return I + 2 * pad; } }
        float MagMax { get { return lite ? 1f : S.DockEffect == "magnify" || S.DockEffect == "grow" ? Math.Max(1f, S.DockMag / 100f) : 1f; } }
        int winMain, winCross;
        bool Vertical { get { return edge != "bottom"; } }

        // ---------------------------------------------------------------- state
        float hideT = 0f, hideTarget = 0f;     // 0 = showing, 1 = tucked away
        bool over;                             // the mouse is over the dock
        Point cursor;                          // mouse in window coordinates
        DockItem hoverItem;
        int hoverSince;
        readonly Timer tick;
        bool animating;
        int lastFrame = Environment.TickCount;
        byte alpha = 255;
        bool fullscreenHidden;
        bool lite;                 // light mode (full screen or a game in front)
        public bool Lite { get { return lite; } set { lite = value; } }

        // ---- the PC is busy: CPU and memory both high for a few seconds -> light mode, until it calms down ----
        bool busy; int busyFrom, calmFrom;
        public bool Busy { get { return busy; } }
        bool CheckBusy(int now)
        {
            if (!S.DockLiteBusy || app.Preview) { busy = false; return false; }
            var st = app.Stats;
            float cpu = st.Cpu, ram = st.RamTotal > 0 ? (float)st.RamUsed / st.RamTotal : 0f;
            bool high = cpu * 100f >= S.DockLiteCpu && ram * 100f >= S.DockLiteRam;
            bool low = cpu * 100f < S.DockLiteCpu * 0.75f || ram * 100f < S.DockLiteRam - 5;
            if (!busy)
            {
                if (high) { if (busyFrom == 0) busyFrom = now; if (now - busyFrom >= 3000) { busy = true; calmFrom = 0; } }
                else busyFrom = 0;
            }
            else
            {
                if (low) { if (calmFrom == 0) calmFrom = now; if (now - calmFrom >= 8000) { busy = false; busyFrom = 0; } }
                else calmFrom = 0;
            }
            return busy;
        }

        public DockWindow(App app)
        {
            this.app = app;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            Text = "GlassDesk Dock";
            AllowDrop = true; TopMost = true;
            DockItem.IconFolder = PackFolder();
            LoadItems();
            tick = new Timer { Interval = 100 };
            tick.Tick += delegate { Tick(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 /*LAYERED*/ | 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/ | 0x8 /*TOPMOST*/;
                return cp;
            }
        }
        protected override bool ShowWithoutActivation { get { return true; } }

        // ================================================================ items
        void LoadItems()
        {
            Items.Clear();
            if (S.DockItems.Count == 0) Items.AddRange(DockItem.Defaults(app));
            else foreach (string line in S.DockItems) { var it = DockItem.Parse(line); if (it != null) Items.Add(it); }
            if (S.DockItems.Count == 0 && !app.Preview) SaveItems();
            if (!app.Preview) foreach (var it in Items) if (it.Kind == DockKind.Fence) S.DockFences.Add(it.Path);
            if (!app.Preview && !S.DockPinsImported) ImportTaskbarPins(false);
            bool changed = RemoveDuplicates();
            // a fence of a stack that came in alone (before 2.5.3): bring the rest of its stack next to it
            if (!app.Preview)
                for (int i = 0; i < Items.Count; i++)
                {
                    if (Items[i].Kind != DockKind.Fence) continue;
                    var stack = app.StackOf(Items[i].Path);
                    if (stack == null) continue;
                    int at = i + 1;
                    foreach (string fid in stack)
                    {
                        if (HasFence(fid)) continue;
                        var f = app.FenceById(fid);
                        if (f == null) continue;
                        S.DockFences.Add(fid);
                        Items.Insert(at++, new DockItem { Kind = DockKind.Fence, Path = fid, Name = f.Caption });
                        changed = true;
                    }
                }
            if (changed && !app.Preview) SaveItems();
        }

        /// <summary>Keeps one of each app (the first one), so nothing shows twice in the dock.</summary>
        bool RemoveDuplicates()
        {
            var seen = new HashSet<string>();
            foreach (var g in Items) if (g.Kind == DockKind.Group && g.Members != null) foreach (var m in g.Members) { string k = m.SameKey; if (k.Length > 0) seen.Add(k); }
            int before = Items.Count;
            Items.RemoveAll(it => { string k = it.SameKey; if (k.Length == 0) return false; return !seen.Add(k); });
            return Items.Count != before;
        }
        public void SaveItems()
        {
            S.DockItems.Clear();
            foreach (var it in Items) if (it.Kind != DockKind.Running) S.DockItems.Add(it.Save());
            S.Save();
        }
        public void ResetItems()
        {
            foreach (var it in Items) if (it.Kind == DockKind.Fence) S.DockFences.Remove(it.Path);
            S.DockItems.Clear();
            LoadItems(); SaveItems();
            app.Rebuild();
            Relayout(); Kick();
        }

        void BuildShown()
        {
            var l = new List<DockItem>();
            int lastApp = -1;
            foreach (var it in Items)
            {
                if (it.Kind == DockKind.Fence && app.FenceById(it.Path) == null) continue;   // a fence that is gone (category turned off)
                l.Add(it);
                if (it.AppLike) lastApp = l.Count - 1;
            }
            if (S.DockRunning && running.Count > 0) l.InsertRange(lastApp + 1, running);
            shown = l;
        }

        /// <summary>Gives every app its open windows (a few times a second).</summary>
        void RefreshWindows()
        {
            if (app.Preview) return;
            running = DockApps.Update(Items, running);
            foreach (var it in Items)
                if (it.Kind == DockKind.Group)
                {
                    foreach (var m in it.Members) { it.Windows.AddRange(m.Windows); if (m.Active) it.Active = true; }
                }
            // apps that just opened stop bouncing
            foreach (var it in Items) if (it.Running && it.BounceUntil > 0) it.BounceUntil = Math.Min(it.BounceUntil, Environment.TickCount + 250);
            BuildShown();
        }

        // ================================================================ placing the dock
        bool appBar;
        const int AppBarMsg = 0x0400 + 77;
        Rectangle reserved;

        public void Relayout()
        {
            edge = S.DockEdge == "left" || S.DockEdge == "right" ? S.DockEdge : "bottom";
            float k = app.DpiScale;
            screen = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.PrimaryScreen.Bounds;
            Rectangle wa = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.PrimaryScreen.WorkingArea;
            // the taskbar is hidden for the dock: sit on the real bottom of the screen, even if Windows
            // hasn't given that space back yet
            if (!app.Preview && S.DockTaskbar != "keep") { var sb = Screen.PrimaryScreen.Bounds; wa = Rectangle.FromLTRB(sb.Left, wa.Top, sb.Right, sb.Bottom); }
            I = Math.Max(24, Math.Min(96, S.DockIcon)) * k;
            pad = I * 0.16f; gap = I * 0.18f; margin = 8 * k;
            BuildShown();
            // too many items for the screen: smaller icons, like a Mac
            float len = Vertical ? wa.Height : wa.Width;
            float need = BaseLength(I) + 2.6f * I * (MagMax - 1f);
            if (need > len * 0.96f) { float f = len * 0.96f / need; I *= f; pad *= f; gap *= f; }
            // keep the strip for the dock free of windows ("Always" with the space kept)
            if (!app.Preview && S.DockShow == "always" && S.DockReserve && IsHandleCreated)
            {
                int thick = (int)Math.Ceiling(margin + BarThick + 2 * k);
                reserved = DockNative.ReserveEdge(Handle, AppBarMsg, edge == "left" ? 0 : edge == "right" ? 2 : 3, screen, thick, ref appBar);
            }
            else if (appBar && IsHandleCreated) { DockNative.ReleaseEdge(Handle, ref appBar); reserved = Rectangle.Empty; }
            if (appBar && !reserved.IsEmpty)
            {
                if (edge == "bottom") area = Rectangle.FromLTRB(wa.Left, wa.Top, wa.Right, reserved.Bottom);
                else if (edge == "left") area = Rectangle.FromLTRB(reserved.Left, wa.Top, wa.Right, wa.Bottom);
                else area = Rectangle.FromLTRB(wa.Left, wa.Top, reserved.Right, wa.Bottom);
            }
            else area = wa;
            float mainLen = Vertical ? area.Height : area.Width;
            winMain = (int)Math.Min(mainLen, BaseLength(I) + 2 * I * (MagMax - 1f) * 1.7f + 4 * I);
            float label = Vertical ? 230 * k : 46 * k;
            winCross = (int)(margin + pad + I * MagMax + I * 0.55f + label);
            Rectangle r;
            if (edge == "bottom") r = new Rectangle(area.Left + (area.Width - winMain) / 2, area.Bottom - winCross, winMain, winCross);
            else if (edge == "left") r = new Rectangle(area.Left, area.Top + (area.Height - winMain) / 2, winCross, winMain);
            else r = new Rectangle(area.Right - winCross, area.Top + (area.Height - winMain) / 2, winCross, winMain);
            Bounds = r;
            if (buffer != null && buffer.Size != r.Size) { buffer.Dispose(); buffer = null; }
            Draw();
        }

        float SlotOf(DockItem it) { return (it.Wide && !Vertical ? (it.Path == "media" ? 2.6f : 2.15f) : 1f) * SizeOf(it); }
        /// <summary>Apps, the Start button and widgets each have their own size (a share of the dock's size).</summary>
        float SizeOf(DockItem it)
        {
            int p = it.Kind == DockKind.Start ? S.DockStartSize : it.Kind == DockKind.Widget ? S.DockWidgetSize : S.DockAppSize;
            return Math.Max(0.4f, Math.Min(1f, p / 100f));
        }
        float BaseLength(float icon)
        {
            float n = 0; DockItem prev = null;
            foreach (var it in shown) { n += icon * SlotOf(it) + icon * 0.18f; if (prev != null && Separated(prev, it)) n += icon * 0.32f; prev = it; }
            return n + 2 * icon * 0.16f;
        }
        static bool Separated(DockItem a, DockItem b)
        {
            if (a.SepAfter || a.AppLike != b.AppLike) return true;
            return a.Kind != DockKind.Running && b.Kind == DockKind.Running || a.Kind == DockKind.Running && b.Kind != DockKind.Running;
        }

        // ---- dock space: "main" runs along the dock, "cross" goes from the screen edge inward ----
        RectangleF Map(float main, float cross, float wMain, float hCross)
        {
            cross -= hideT * (margin + BarThick + I * 0.4f);
            if (edge == "bottom") return new RectangleF(main, winCross - cross - hCross, wMain, hCross);
            if (edge == "left") return new RectangleF(cross, main, hCross, wMain);
            return new RectangleF(winCross - cross - hCross, main, hCross, wMain);
        }
        float MainOf(Point p) { return Vertical ? p.Y : p.X; }
        float CrossOf(Point p) { return edge == "bottom" ? winCross - p.Y : edge == "left" ? p.X : winCross - p.X; }

        // ================================================================ the loop
        public void Start()
        {
            if (!IsHandleCreated) CreateHandle();
            Relayout();
            if (!app.Preview) { Show(); RefreshWindows(); Relayout(); }
            tick.Start();
            Kick();
        }

        /// <summary>Starts the smooth (60 fps) animation until everything settles again.</summary>
        Point drawnCursor; bool needDraw; float frameMs;
        public void Kick()
        {
            needDraw = true;
            if (tick == null) return;
            if (!animating) { animating = true; lastFrame = Environment.TickCount; tick.Interval = 15; FineTimer(true); }
        }

        int slowAt, winAt, fsAt, tbAt, shotAt, forgetAt;
        bool shownHasWindow(IntPtr h) { foreach (var it in shown) if (it.Windows.Contains(h)) return true; return false; }
        Point lastMouse; int movedAt;
        /// <summary>The mouse has stopped on the dock (not just passing over it).</summary>
        bool Resting { get { return Environment.TickCount - movedAt > 140; } }
        void Tick()
        {
            if (IsDisposed || app.Preview) return;
            int now = Environment.TickCount;
            float dt = Math.Min(0.06f, Math.Max(0.001f, (now - lastFrame) / 1000f)); lastFrame = now;
            Point c = Cursor.Position;
            if (Math.Abs(c.X - lastMouse.X) > 2 || Math.Abs(c.Y - lastMouse.Y) > 2) { lastMouse = c; movedAt = now; }
            cursor = new Point(c.X - Left, c.Y - Top);
            bool wasOver = over;
            over = MouseOverDock(c);
            if (now - winAt > (over ? 1500 : 900)) { winAt = now; int before = shown.Count; RefreshWindows(); if (shown.Count != before) { Relayout(); Kick(); } }
            // the hidden taskbar tries to slide up when the mouse is near the bottom: check often then
            if ((over || EdgeTouched(c)) && now - tbAt > 120) { tbAt = now; app.KeepTaskbarHidden(); }
            if (!lite && now - shotAt > 3000)
            {
                shotAt = now;
                IntPtr fg = DockNative.GetForegroundWindow();
                if (fg != IntPtr.Zero && fg != Handle && shownHasWindow(fg)) WindowShots.TakeSoon(fg);
                if (now - forgetAt > 60000) { forgetAt = now; WindowShots.Forget(); }
            }
            if (now - fsAt > 1000)
            {
                fsAt = now; app.KeepTaskbarHidden();
                bool full = Native.FullScreenAppRunning() || DockNative.FullscreenInFront();
                bool fs = full && !over; if (fs != fullscreenHidden) { fullscreenHidden = fs; Kick(); }
                // light mode: a full screen video or a game in front gets every bit of the PC; the dock has no glass and no animations
                bool l = (S.DockLiteGames && (full || DockNative.GameInFront())) || CheckBusy(now);
                if (l != lite) { lite = l; if (l) { ClosePopups(); if (glass != null && glass.Visible) glass.Hide(); } needDraw = true; Kick(); }
            }
            UpdateHideTarget(c);
            KeepTaskbarAway(c);
            if (Live) { UpdateLiquid(false); if (!animating && needDraw) { needDraw = false; Draw(); } }
            if (over != wasOver) Kick();
            if (over) UpdateHover();
            else if (hoverItem != null && !PopupHasMouse(c)) { hoverItem = null; Kick(); }
            ManagePopups(c);
            if (!animating)
            {
                if (hideT != hideTarget || over) Kick();
                else
                {
                    // tucked away: look for the mouse at the edge a little more often, draw nothing
                    tick.Interval = hideT > 0.99f ? 40 : 100;
                    if (hideT < 0.99f && now - slowAt > 1000) { slowAt = now; if (HasLiveTiles) Draw(); }
                    return;
                }
            }
            bool moving = Step(dt);
            if (moving || cursor != drawnCursor || needDraw)
            {
                needDraw = false; drawnCursor = cursor;
                var sw = Stopwatch.StartNew(); Draw(); sw.Stop();
                // a slow PC gets 30 frames a second instead of 60, so the rest of Windows stays smooth
                frameMs = frameMs * 0.8f + (float)sw.Elapsed.TotalMilliseconds * 0.2f;
                // with every item already a ready picture a frame takes a few ms; only a really slow PC drops to 30
                tick.Interval = frameMs > 12f || S.LowPower ? 33 : 16;
            }
            if (!moving && !over && dragItem == null && panelDrag == null && oleDrag == false) { animating = false; tick.Interval = 100; FineTimer(false); }
        }

        // Windows' timers tick every 15.6 ms by default, which makes 16 ms frames uneven (some 15, some 31 ms).
        // While the dock moves it asks for 1 ms timing, and gives it back as soon as it stops.
        [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
        bool fine;
        void FineTimer(bool on)
        {
            if (on == fine || !Native.IsWindows) return;
            fine = on;
            try { if (on) timeBeginPeriod(1); else timeEndPeriod(1); } catch { }
        }

        bool HasLiveTiles { get { foreach (var it in shown) if (it.Kind == DockKind.Widget) return true; return false; } }
        /// <summary>The CPU / memory or battery tile needs the PC's numbers.</summary>
        public bool WantsStats { get { return (Visible && S.DockLiteBusy) || Visible && (app.Bar != null || Items.Exists(x => x.Kind == DockKind.Widget && (x.Path == "system" || x.Path == "battery"))); } }
        public void BinChanged() { foreach (var it in Items) if (it.Kind == DockKind.Trash) it.ResetIcon(); Kick(); }

        /// <summary>Moves every animated value a step toward where it wants to be. True while anything still moves.</summary>
        bool Step(float dt)
        {
            bool moving = false;
            float k = 1f - (float)Math.Pow(0.0008, dt);   // smooth spring-like follow, the same speed at any frame rate
            float kMag = lite ? 1f : 1f - (float)Math.Pow(0.0000001, dt);   // the icons under the mouse: tight, like macOS (about 60 ms)
            float ht = hideTarget;
            if (lite) k = 1f;   // light mode: everything jumps straight to where it goes
            if (Math.Abs(hideT - ht) > 0.002f) { hideT += (ht - hideT) * Math.Min(1f, k * 1.1f); moving = true; } else hideT = ht;
            byte want = (byte)(fullscreenHidden || hideT > 0.98f ? 0 : 255);
            if (alpha != want) { alpha = want; }
            float mag = MagMax;
            float mx = MainOf(cursor);
            float R = I * 2.8f;
            // centers along the dock without magnification
            float x = (winMain - BaseLength(I)) / 2f + pad; DockItem prev = null;
            foreach (var it in shown)
            {
                if (prev != null && Separated(prev, it)) x += I * 0.32f;
                float w = I * SlotOf(it);
                float c = x + w / 2f;
                float target = 1f;
                if ((over || dragItem != null || oleDrag || panelDrag != null) && it != dragItem && hideT < 0.5f)
                {
                    if (S.DockEffect == "magnify" && !it.Wide) { float d = Math.Abs(mx - c); if (d < R) target = 1f + (mag - 1f) * (float)(Math.Cos(Math.PI * d / R) + 1) / 2f; }
                    else if (S.DockEffect == "grow" && it == hoverItem && !it.Wide) target = mag;
                }
                if (Math.Abs(it.Scale - target) > 0.002f) { it.Scale += (target - it.Scale) * kMag; moving = true; } else it.Scale = target;
                if (it.Appear < 1f) { it.Appear = lite ? 1f : Math.Min(1f, it.Appear + dt * 4f); moving = true; }
                float pre = it == dropBefore ? I + gap : 0f;
                if (Math.Abs(it.Pre - pre) > 0.3f) { it.Pre += (pre - it.Pre) * k; moving = true; } else it.Pre = pre;
                if (it.BounceUntil > Environment.TickCount) moving = true;
                x += w + gap; prev = it;
            }
            float endPre = dropAtEnd ? I + gap : 0f;
            if (Math.Abs(endGap - endPre) > 0.3f) { endGap += (endPre - endGap) * k; moving = true; } else endGap = endPre;
            if (dragItem != null || panelDrag != null || oleDrag) moving = true;
            if (envLabel != null && Environment.TickCount < envLabelUntil + 50) moving = true;
            return moving;
        }
        float endGap;

        bool MouseOverDock(Point c)
        {
            if (hideT > 0.9f && !EdgeTouched(c)) return false;
            if (!Bounds.Contains(c)) return false;
            float cr = CrossOf(new Point(c.X - Left, c.Y - Top)), mn = MainOf(new Point(c.X - Left, c.Y - Top));
            float reach = margin + BarThick + (over ? I * (MagMax - 1f) + I * 0.2f : 0);
            return cr >= -2 && cr <= reach && mn >= barStart - pad && mn <= barEnd + pad;
        }

        bool EdgeTouched(Point c)
        {
            // the last few pixels before the taskbar (or the screen's edge when there is no taskbar there)
            int t = (int)Math.Max(3, 6 * app.DpiScale);
            Rectangle a = area;
            if (edge == "bottom") return (c.Y >= a.Bottom - t && c.Y <= a.Bottom || c.Y >= screen.Bottom - 2) && c.X >= a.Left && c.X <= a.Right;
            if (edge == "left") return (c.X <= a.Left + t && c.X >= a.Left || c.X <= screen.Left + 1) && c.Y >= a.Top && c.Y <= a.Bottom;
            return (c.X >= a.Right - t && c.X <= a.Right || c.X >= screen.Right - 2) && c.Y >= a.Top && c.Y <= a.Bottom;
        }

        // An auto-hidden taskbar slides up whenever the mouse reaches the bottom of the screen, which is
        // exactly where the dock is. While you use the dock, the taskbar is kept out of the way.
        bool taskbarAway;
        void KeepTaskbarAway(Point c)
        {
            bool want = S.DockTaskbar == "autohide" && edge == "bottom" && (over || EdgeTouched(c) || PopupOpen || dragItem != null || menuOpen);
            if (want == taskbarAway) return;
            taskbarAway = want;
            DockNative.ShowTaskbar(!want);
        }

        int smartAt; bool smartCovered;
        void UpdateHideTarget(Point c)
        {
            float t = 0f;
            bool busy = over || dragItem != null || panelDrag != null || oleDrag || PopupOpen || menuOpen;
            if (S.DockShow == "auto")
            {
                if (!busy && !EdgeTouched(c)) t = 1f;
            }
            else if (S.DockShow == "smart")
            {
                if (Environment.TickCount - smartAt > 300) { smartAt = Environment.TickCount; smartCovered = ForegroundCoversDock(); }
                if (smartCovered && !busy && !EdgeTouched(c)) t = 1f;
            }
            if (fullscreenHidden) t = 1f;
            if (t != hideTarget) { hideTarget = t; Kick(); }
        }

        /// <summary>"Smart": is the window in front reaching into the dock's space?</summary>
        bool ForegroundCoversDock()
        {
            try
            {
                IntPtr fg = DockNative.GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == Handle) return false;
                if (DockNative.IsIconic(fg)) return false;
                string cls = DockNative.ClassOf(fg);
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return false;
                if (DockNative.ProcessId(fg) == (uint)Process.GetCurrentProcess().Id) return false;
                Rectangle wr = DockNative.Bounds(fg);
                var bar = BarScreenRect(0f);
                return wr.IntersectsWith(bar);
            }
            catch { return false; }
        }

        /// <summary>The bar's rectangle on screen as it is when showing.</summary>
        internal Rectangle BarScreenRect(float extra)
        {
            float len = BaseLength(I);
            float st = (winMain - len) / 2f;
            float save = hideT; hideT = 0;
            var r = Map(st, margin, len, BarThick + extra);
            hideT = save;
            return new Rectangle((int)(Left + r.X), (int)(Top + r.Y), (int)r.Width, (int)r.Height);
        }

        void UpdateHover()
        {
            DockItem h = HitItem(cursor);
            if (h != hoverItem) { hoverItem = h; hoverSince = Environment.TickCount; Kick(); }
        }

        DockItem HitItem(Point p)
        {
            foreach (var it in shown) if (it != dragItem && it.Hit.Contains(p)) return it;
            return null;
        }

        // ================================================================ drawing
        Bitmap buffer; readonly LayeredCanvas canvas = new LayeredCanvas();
        float barStart, barEnd;

        void Draw()
        {
            if (!IsHandleCreated || Width <= 0 || Height <= 0) return;
            if (!Visible && !app.Preview) return;
            try
            {
                var bmp = canvas.Ensure(Width, Height);
                barDrawn = RectangleF.Empty;
                using (var g = Graphics.FromImage(bmp)) { Gfx.Setup(g); g.Clear(Color.Transparent); Paint(g); }
                canvas.Push(Handle, Left, Top, alpha);
                SyncDockBlur();
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        /// <summary>The dock as a picture (screenshots and the preview in Settings).</summary>
        bool rendering;
        public Bitmap RenderBitmap()
        {
            rendering = true; try { return RenderBitmap2(); } finally { rendering = false; }
        }
        Bitmap RenderBitmap2()
        {
            var b = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b)) { Gfx.Setup(g); g.Clear(Color.Transparent); Paint(g); }
            return b;
        }

        void Push(Bitmap bmp)
        {
            IntPtr scr = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(scr), hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hb = bmp.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(mem, hb);
                var size = new Native.SIZE(bmp.Width, bmp.Height); var src = new Native.POINT(0, 0); var dst = new Native.POINT(Left, Top);
                var blend = new Native.BLENDFUNCTION { BlendOp = Native.AC_SRC_OVER, SourceConstantAlpha = alpha, AlphaFormat = Native.AC_SRC_ALPHA };
                Native.UpdateLayeredWindow(Handle, scr, ref dst, ref size, mem, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, scr);
                if (hb != IntPtr.Zero) { Native.SelectObject(mem, old); Native.DeleteObject(hb); }
                Native.DeleteDC(mem);
            }
        }

        bool DarkBar
        {
            get
            {
                if (S.DockColor.Length > 0) { var dc = IconLook.Parse(S.DockColor); return dc.R * 0.299 + dc.G * 0.587 + dc.B * 0.114 < 150; }
                switch (S.DockLook) { case "dark": case "aurora": case "midnight": return true; case "light": return false; default: return T.Dark; }
            }
        }

        void Paint(Graphics g)
        {
            // lay the items out along the dock, magnified
            float total = 0; DockItem prev = null;
            foreach (var it in shown)
            {
                if (prev != null && Separated(prev, it)) total += I * 0.32f;
                prev = it;
                total += it.Pre;
                if (it == dragItem) continue;
                total += (I * SlotOf(it) * it.Scale + gap) * it.Appear;
            }
            total += endGap - gap + 2 * pad;
            float start = (winMain - total) / 2f;
            barStart = start; barEnd = start + total;

            // the bar (and the real blurred glass under it)
            var barR = Map(start, margin, total, BarThick);
            if (!rendering) PlaceGlass(barR, Math.Min(barR.Height / 2f, Math.Min(barR.Width / 2f, S.DockRadius * app.DpiScale)));
            DrawBar(g, barR);

            float x = start + pad; prev = null;
            DockItem label = null; RectangleF labelBox = RectangleF.Empty;
            foreach (var it in shown)
            {
                if (prev != null && Separated(prev, it))
                {
                    var sr = Map(x + I * 0.16f - 0.5f, margin + pad * 0.9f, Math.Max(1f, app.DpiScale), I - pad * 0.2f);
                    using (var b = new SolidBrush(DarkBar ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(60, 0, 0, 0))) g.FillRectangle(b, sr);
                    x += I * 0.32f;
                }
                prev = it;
                x += it.Pre;
                if (it == dragItem) { it.Hit = RectangleF.Empty; continue; }
                float s = it.Scale * it.Appear;
                float w = I * SlotOf(it) * s, h = I * s * SizeOf(it);
                float lift = (I * s - h) / 2f;   // smaller ones sit in the middle of the dock
                if (it.BounceUntil > Environment.TickCount)
                {
                    float t = (it.BounceUntil - Environment.TickCount) / 1000f;
                    lift = (float)Math.Abs(Math.Sin(t * Math.PI * 2.4)) * I * 0.45f * Math.Min(1f, t * 1.5f);
                }
                if (S.DockEffect == "bounce" && it == hoverItem && over) lift += I * 0.18f;
                var box = Map(x, margin + pad + lift, w, h);
                it.Box = box;
                it.Hit = Map(x - gap / 2f, margin - 2, w + gap, h + pad + 4 + lift);
                if (w > 1)
                {
                    float fade = it.Appear;
                    if (groupTarget == it) { using (var p = Gfx.Round(RectangleF.Inflate(box, I * 0.08f, I * 0.08f), I * 0.3f)) using (var pen = new Pen(T.Accent, 2.5f * app.DpiScale)) g.DrawPath(pen, p); }
                    if (oleTarget == it || panelTarget == it) Gfx.FillRound(g, Gfx.WithAlpha(T.Accent, 90), RectangleF.Inflate(box, I * 0.08f, I * 0.08f), I * 0.3f);
                    if (it == hoverItem && over && dragItem == null && !lite && S.DockIconGlow && !it.Wide && (it.Kind == DockKind.App || it.Kind == DockKind.Running)) HoverGlow(g, it, box);
                    DrawItem(g, it, box, fade);
                    if (Leopard && !Vertical && !lite && !plainIcons) Reflect(g, it, box, fade, barR);
                    if (it.Running && S.DockDots) DrawDots(g, it, x + w / 2f, lift);
                    if (it == hoverItem && over && !menuOpen && dragItem == null && S.DockLabels && !PopupFor(it)) { label = it; labelBox = box; }
                }
                x += w + gap * it.Appear;
            }
            // dragging: the icon under the mouse
            if (dragItem != null) DrawDragGhost(g);
            if (panelDrag != null) DrawPanelHint(g);
            if (label != null) DrawLabel(g, label, labelBox);
            if (envLabel != null && Environment.TickCount < envLabelUntil)
            {
                var f = Gfx.F(T.FontName, 13 * app.DpiScale, FontStyle.Bold);
                SizeF sz = g.MeasureString(envLabel, f);
                float w = sz.Width + 30 * app.DpiScale, h = sz.Height + 12 * app.DpiScale;
                var bar = Map(barStart, margin + BarThick + 8 * app.DpiScale, barEnd - barStart, h);
                var r = Vertical ? new RectangleF(bar.X, bar.Y + bar.Height / 2 - h / 2, w, h) : new RectangleF(bar.X + bar.Width / 2 - w / 2, bar.Y, w, h);
                Gfx.FillRound(g, Color.FromArgb(235, T.Accent), r, h / 2);
                using (var b = new SolidBrush(Color.White)) g.DrawString(envLabel, f, b, r, Gfx.Center);
            }
        }

        // ---- real glass: a window behind the bar that Windows itself blurs (apps behind the dock get blurred too) ----
        DockGlass glass; int glassAt;
        bool RealBlur { get { return !lite && S.DockRealBlur && !S.LowPower && Native.IsWindows && !app.Preview && Native.WinBuild >= 10240 && S.DockLook != "dark" && S.DockLook != "light"; } }
        void PlaceGlass(RectangleF bar, float rad)
        {
            bool want = RealBlur && !Live && Visible && hideT < 0.04f && !fullscreenHidden && alpha > 0 && bar.Width > 8;
            if (!want) { if (glass != null && glass.Visible) glass.Hide(); return; }
            if (glass == null || glass.IsDisposed) glass = new DockGlass();
            // moving a blurred window every frame is expensive for Windows: while icons animate, follow
            // the bar a few times a second; the exact size is set when the animation settles
            if (glass.Visible && animating && Environment.TickCount - glassAt < 120) return;
            glassAt = Environment.TickCount;
            var r = new Rectangle((int)Math.Round(Left + bar.X), (int)Math.Round(Top + bar.Y), (int)Math.Round(bar.Width), (int)Math.Round(bar.Height));
            glass.Put(r, (int)Math.Round(rad), Handle);
        }

        // ---- live liquid glass (2.5) ----
        readonly LiquidSurface liquid = new LiquidSurface();
        int liquidAt; Rectangle liquidFor;
        bool Live { get { return !lite && S.DockRealBlur && S.DockLook != "dark" && S.DockLook != "light" && (Native.IsWindows || app.Preview); } }

        /// <summary>Copies what's behind the bar (at its resting size) and turns it into glass.</summary>
        void UpdateLiquid(bool force)
        {
            if (!Live || !Leopard || (!Visible && !app.Preview) || hideT > 0.05f || fullscreenHidden) return;
            int now = Environment.TickCount;
            if (!force && now - liquidAt < (S.LowPower ? 1500 : 120)) return;
            // only when the dock has stood still for a moment, so the copy shows its newest picture
            if (!force && !app.Preview && now - canvas.PushedAt < 70) return;
            liquidAt = now;
            Rectangle bar = BarScreenRect(0);
            if (bar.Width < 8 || bar.Height < 8) return;
            int m = (int)(BarThick * 0.6f);
            var src = Rectangle.Inflate(bar, m, m);
            try
            {
                Bitmap back;
                if (app.Preview)
                {
                    back = new Bitmap(src.Width, src.Height);
                    using (var g = Graphics.FromImage(back)) g.DrawImage(Backdrop.For(screen, -1), new Rectangle(0, 0, src.Width, src.Height), src, GraphicsUnit.Pixel);
                }
                else back = LiquidSurface.Capture(src);
                liquid.Bend = Sequoia ? 0f : 1f;
                bool changed; using (back) changed = liquid.Update(back, m, bar.Width, bar.Height, BarRadius(bar.Height, bar.Width), S.DockLook == "clear" ? 1f : S.DockLook == "glass" ? 0.15f : 0.55f);
                liquidFor = bar;
                if (changed && !rendering) needDraw = true;
            }
            catch (Exception ex) { Program.Log(ex); }
        }
        /// <summary>Takes the dock back out of a copy of the screen (for the popups' glass).</summary>
        public void CleanCapture(Bitmap back, Rectangle at) { try { if (!app.Preview && Visible) canvas.Clean(back, at, screen); } catch (Exception ex) { Program.Log(ex); } }
        float BarRadius(float h, float w) { return Math.Min(h / 2f, Math.Min(w / 2f, S.DockRadius * app.DpiScale)); }

        /// <summary>Liquid glass bulge: under the icon you point at, the glass swells like a lens. What is behind it
        /// shows a little bigger, with its own bright rim.</summary>
        void Bulge(Graphics g, RectangleF r, float lr, bool darkL, int fa)
        {
            var h = hoverItem;
            if (!over || h == null || dragItem != null || menuOpen || h.Box.Width < 4) return;
            float k = app.DpiScale, m = 4 * k;
            RectangleF lens;
            if (Vertical) { float cy = h.Box.Y + h.Box.Height / 2, lh = h.Box.Height + I * 0.45f; lens = new RectangleF(r.X + m, cy - lh / 2, r.Width - 2 * m, lh); }
            else { float cx = h.Box.X + h.Box.Width / 2, lw = h.Box.Width + I * 0.45f; lens = new RectangleF(cx - lw / 2, r.Y + m, lw, r.Height - 2 * m); }
            lens.Intersect(RectangleF.Inflate(r, -m, -m));
            if (lens.Width < 8 || lens.Height < 8) return;
            float rad = Math.Min(lens.Width, lens.Height) / 2f;
            float lcx = lens.X + lens.Width / 2, lcy = lens.Y + lens.Height / 2, s = 1.35f;
            var big = new RectangleF(lcx - (lcx - r.X) * s, lcy - (lcy - r.Y) * s, r.Width * s, r.Height * s);
            using (var clip = Gfx.Round(lens, rad))
            {
                var st = g.Save(); g.SetClip(clip, CombineMode.Intersect);
                liquid.Draw(g, big, lr * s);
                using (var b = new SolidBrush(Color.FromArgb(Math.Min(160, fa / 2), darkL ? 18 : 255, darkL ? 20 : 255, darkL ? 28 : 255))) g.FillRectangle(b, lens);
                // light gathers in the middle of the lens
                Gfx.Glow(g, new PointF(lcx, lcy - lens.Height * 0.15f), Math.Max(lens.Width, lens.Height) * 0.55f, Color.FromArgb(darkL ? 16 : 24, 255, 255, 255));
                g.Restore(st);
            }
            LiquidSurface.SoftRim(g, lens, rad, darkL, k);
        }

        void DrawBar(Graphics g, RectangleF r)
        {
            if (r.Width < 4 || r.Height < 4) return;
            if (lite)
            {
                // light mode: a plain solid bar, nothing behind it is copied or blurred
                float lr = BarRadius(r.Height, r.Width);
                Gfx.FillRound(g, DarkBar ? Color.FromArgb(240, 26, 28, 36) : Color.FromArgb(240, 240, 240, 244), r, lr);
                using (var p = Gfx.Round(r, lr)) using (var pen = new Pen(DarkBar ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(40, 0, 0, 0), 1f)) g.DrawPath(pen, p);
                return;
            }
            if (Leopard) { DrawShelf(g, r); return; }
            if (!rendering) barDrawn = r;
            AppleGlass(g, r);
        }

        // ---- 3.2.9: real glass. Windows itself blurs what is behind the bar (the Start menu's blur), in a window
        // shaped like the bar just under the dock. GlassDesk never takes a picture of the screen for it. ----
        BlurUnder blur; Rectangle blurAt; int blurRad; RectangleF barDrawn;
        bool DockBlur { get { return !lite && !Leopard && GlassBehind.Available(app) && S.DockLook != "dark" && S.DockLook != "light"; } }
        bool ClearBar { get { return DockBlur || (app.Preview && Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_CLEARGLASS") == "1"); } }
        void SyncDockBlur()
        {
            if (!DockBlur || IsDisposed) { HideDockBlur(); return; }
            try
            {
                bool show = Visible && !fullscreenHidden && alpha > 200 && hideT < 0.02f && barDrawn.Width > 8 && barDrawn.Height > 8;
                if (!show) { HideDockBlur(); return; }
                // 1px inside the bar, so while it grows or shrinks the blur never peeks out past the rim
                var r = RectangleF.Inflate(barDrawn, -1, -1);
                var at = new Rectangle(Left + (int)r.X, Top + (int)r.Y, (int)r.Width, (int)r.Height);
                int rad = (int)BarRadius(r.Height, r.Width);
                if (blur != null && (blur.Stale || blur.IsDisposed)) { try { blur.Dispose(); } catch { } blur = null; blurAt = Rectangle.Empty; }
                if (blur == null) blur = new BlurUnder();
                if (at == blurAt && rad == blurRad && blur.On) return;
                blurAt = at; blurRad = rad;
                blur.Put(at, new[] { new RectangleF(0, 0, at.Width, at.Height) }, new[] { (float)rad }, Handle);
            }
            catch (Exception ex) { Program.Log(ex); }
        }
        void HideDockBlur() { if (blur != null && !blur.IsDisposed && blur.On) { blur.Off(); blurAt = Rectangle.Empty; } }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible) HideDockBlur(); }
        protected override void OnFormClosed(FormClosedEventArgs e) { if (blur != null) { blur.Dispose(); blur = null; } base.OnFormClosed(e); }

        /// <summary>What makes it read as glass on any wallpaper: a thin white frost (more over dark wallpaper),
        /// light catching the top edge and a fine bright rim.</summary>
        void Frost(Graphics g, RectangleF r, float rad, float behind)
        {
            float k = app.DpiScale;
            int frost = behind < 0.25f ? 46 : behind < 0.45f ? 32 : 18;
            using (var p = Gfx.Round(r, rad))
            {
                using (var b = new SolidBrush(Color.FromArgb(frost, 255, 255, 255))) g.FillPath(b, p);
                var st = g.Save(); g.SetClip(p, CombineMode.Intersect);
                using (var lg = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Y + r.Height * 0.55f), Color.FromArgb(behind < 0.45f ? 54 : 36, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                    g.FillRectangle(lg, r.X, r.Y, r.Width, r.Height * 0.55f);
                g.Restore(st);
            }
            using (var p = Gfx.Round(RectangleF.Inflate(r, -0.5f, -0.5f), rad))
            using (var lg = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Bottom + 1), Color.FromArgb(150, 255, 255, 255), Color.FromArgb(40, 255, 255, 255)))
            using (var pen = new Pen(lg, Math.Max(1f, 1.1f * k))) g.DrawPath(pen, p);
        }

        // ---- 3.1: Mac themes. Tahoe = liquid glass (the usual look), Sequoia = flat frosted glass, Leopard = a 3D glass shelf ----
        bool Leopard { get { return S.DockTheme == "leopard"; } }
        bool Sequoia { get { return S.DockTheme == "sequoia"; } }

        /// <summary>Leopard's shelf: a slab of frosted glass seen from above, the icons standing on it.</summary>
        void DrawShelf(Graphics g, RectangleF r)
        {
            float k = app.DpiScale;
            GraphicsPath shelf;
            RectangleF face;
            if (!Vertical)
            {
                float depth = r.Height * 0.62f, inset = depth * 0.8f, front = Math.Max(3f, 4 * k);
                float top = r.Bottom - depth - front;
                shelf = new GraphicsPath();
                shelf.AddPolygon(new[] { new PointF(r.X + inset, top), new PointF(r.Right - inset, top), new PointF(r.Right, r.Bottom - front), new PointF(r.X, r.Bottom - front) });
                face = new RectangleF(r.X, r.Bottom - front, r.Width, front);
            }
            else
            {
                shelf = Gfx.Round(r, Math.Min(12 * k, r.Width / 3));
                face = RectangleF.Empty;
            }
            using (shelf)
            {
                var b0 = shelf.GetBounds();
                // a soft shadow under it
                for (int i = 5; i >= 1; i--) using (var pen = new Pen(Color.FromArgb(9 * (6 - i), 0, 0, 0), i * 1.6f)) g.DrawPath(pen, shelf);
                var st = g.Save(); g.SetClip(shelf, CombineMode.Intersect);
                if (Live && liquid.Image != null) liquid.Draw(g, r, 0);
                using (var lg = new LinearGradientBrush(new PointF(0, b0.Y - 1), new PointF(0, b0.Bottom + 1), Color.FromArgb(150, 236, 240, 248), Color.FromArgb(200, 196, 204, 218))) g.FillPath(lg, shelf);
                // the bright sheen across the glass
                using (var lg = new LinearGradientBrush(new PointF(0, b0.Y), new PointF(0, b0.Y + b0.Height * 0.5f), Color.FromArgb(120, 255, 255, 255), Color.FromArgb(0, 255, 255, 255))) g.FillRectangle(lg, b0.X, b0.Y, b0.Width, b0.Height * 0.5f);
                g.Restore(st);
                using (var pen = new Pen(Color.FromArgb(235, 255, 255, 255), 1.2f * k)) { if (!Vertical) { var pts = shelf.PathPoints; g.DrawLine(pen, pts[0], pts[1]); } else g.DrawPath(pen, shelf); }
                using (var pen = new Pen(Color.FromArgb(70, 60, 70, 90), 1f)) g.DrawPath(pen, shelf);
            }
            if (!face.IsEmpty)
            {
                using (var lg = new LinearGradientBrush(new PointF(0, face.Y - 1), new PointF(0, face.Bottom + 1), Color.FromArgb(235, 150, 158, 172), Color.FromArgb(235, 96, 104, 120))) g.FillRectangle(lg, face);
                using (var pen = new Pen(Color.FromArgb(200, 255, 255, 255), 1f)) g.DrawLine(pen, face.X, face.Y, face.Right, face.Y);
            }
        }

        /// <summary>Leopard: a faint mirror picture of the icon in the glass shelf under it.</summary>
        void Reflect(Graphics g, DockItem it, RectangleF box, float fade, RectangleF bar)
        {
            if (box.Width < 6 || fade <= 0.05f) return;
            var st = g.Save();
            g.SetClip(new RectangleF(bar.X, box.Bottom, bar.Width, Math.Max(0, bar.Bottom - box.Bottom - 4 * app.DpiScale)), CombineMode.Intersect);
            g.TranslateTransform(0, box.Bottom * 2); g.ScaleTransform(1, -1);
            DrawStyled(g, it, box, fade, 0.26f);
            g.Restore(st);
        }

        // =================== 3.2: the dock's glass, rebuilt from scratch, the way macOS draws its dock ===================
        // Your wallpaper, frosted strongly and made a little more colorful (Apple calls it vibrancy), under a thin
        // light or dark tint, with light catching the top edge and a hairline rim. No screen capture.
        static Bitmap vibrant; static object vibrantFrom;
        static Bitmap Vibrant(Rectangle scr)
        {
            var fr = Backdrop.For(scr, 3);
            if (fr == null) return null;
            if (vibrant != null && ReferenceEquals(vibrantFrom, fr)) return vibrant;
            var v = new Bitmap(fr.Width, fr.Height, PixelFormat.Format32bppPArgb);
            const float s = 1.6f, lr = 0.2126f, lg = 0.7152f, lb = 0.0722f;   // saturation 160 %
            float a = (1 - s) * lr, b = (1 - s) * lg, c = (1 - s) * lb;
            var cm = new ColorMatrix(new[]
            {
                new[] { a + s, a, a, 0f, 0f }, new[] { b, b + s, b, 0f, 0f }, new[] { c, c, c + s, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f }, new[] { 0.02f, 0.02f, 0.02f, 0f, 1f },
            });
            using (var g = Graphics.FromImage(v)) using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                g.DrawImage(fr, new Rectangle(0, 0, v.Width, v.Height), 0, 0, fr.Width, fr.Height, GraphicsUnit.Pixel, ia);
            }
            if (vibrant != null) vibrant.Dispose();
            vibrant = v; vibrantFrom = fr;
            return v;
        }

        Bitmap barBack; Rectangle barBackAt; object barBackFrom;
        void AppleGlass(Graphics g, RectangleF r)
        {
            float k = app.DpiScale;
            float rad = BarRadius(r.Height, r.Width);
            bool dark = DarkBar;
            // 1) a soft shadow under it
            LiquidSurface.Shadow(g, r, rad, k);
            using (var path = Gfx.Round(r, rad))
            {
                var st = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                // 2) the frosted, colorful wallpaper right behind it
                var scr = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.FromHandle(Handle).Bounds;
                var v = ClearBar ? null : Vibrant(scr);   // with Windows' blur, what's behind already shows through
                if (v != null)
                {
                    var src = new Rectangle((int)(Left + r.X - scr.X), (int)(Top + r.Y - scr.Y), (int)Math.Ceiling(r.Width) + 1, (int)Math.Ceiling(r.Height) + 1);
                    if (barBack == null || barBackAt != src || !ReferenceEquals(barBackFrom, v))
                    {
                        if (barBack != null) barBack.Dispose();
                        barBack = new Bitmap(Math.Max(1, src.Width), Math.Max(1, src.Height), PixelFormat.Format32bppPArgb);
                        using (var bg = Graphics.FromImage(barBack)) { bg.CompositingMode = CompositingMode.SourceCopy; bg.DrawImage(v, new Rectangle(0, 0, src.Width, src.Height), src, GraphicsUnit.Pixel); }
                        barBackAt = src; barBackFrom = v;
                    }
                    g.DrawImageUnscaled(barBack, (int)r.X, (int)r.Y);
                }
                // 3) the tint: light glass in light mode, smoky glass in dark mode (more if you raise the opacity)
                int op = Math.Max(0, Math.Min(100, S.DockOpacity));
                int ta = dark ? 70 + op : 92 + op;
                if (S.DockLook == "clear") ta = (int)(ta * 0.55f);
                if (ClearBar) ta = (int)(ta * 0.62f);
                Color tint = dark ? Color.FromArgb(28, 28, 32) : Color.FromArgb(250, 250, 252);
                if (S.DockColor.Length > 0) { tint = IconLook.Parse(S.DockColor); ta = Math.Min(235, ta + 40); }   // your color: a bit stronger, so it shows
                using (var b = new SolidBrush(Color.FromArgb(Math.Min(235, ta), tint))) g.FillPath(b, path);
                if (S.DockLook == "aurora") using (var lgb = new LinearGradientBrush(new PointF(r.X - 1, r.Y), new PointF(r.Right + 1, r.Bottom), Color.FromArgb(60, T.Accent), Color.FromArgb(60, 20, 184, 166))) g.FillPath(lgb, path);
                if (S.DockLook == "midnight") using (var b = new SolidBrush(Color.FromArgb(80, 14, 24, 56))) g.FillPath(b, path);
                // 4) light from above: a bright top that fades out, and a touch of shade at the bottom
                using (var lgb = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Y + r.Height * 0.6f), Color.FromArgb(dark ? 34 : 70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                    g.FillRectangle(lgb, r.X, r.Y, r.Width, r.Height * 0.6f);
                using (var lgb = new LinearGradientBrush(new PointF(0, r.Bottom - r.Height * 0.35f), new PointF(0, r.Bottom + 1), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(dark ? 30 : 14, 0, 0, 0)))
                    g.FillRectangle(lgb, r.X, r.Bottom - r.Height * 0.35f, r.Width, r.Height * 0.35f);
                g.Restore(st);
            }
            // 5) the rim: a hairline that is brightest along the top, and a faint dark line outside it
            using (var p = Gfx.Round(RectangleF.Inflate(r, 0.5f, 0.5f), rad + 0.5f)) using (var pen = new Pen(Color.FromArgb(dark ? 70 : 34, 0, 0, 0), 1f)) g.DrawPath(pen, p);
            using (var p = Gfx.Round(RectangleF.Inflate(r, -0.5f, -0.5f), Math.Max(1f, rad - 0.5f)))
            using (var lgb = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Bottom + 1), Color.FromArgb(dark ? 120 : 200, 255, 255, 255), Color.FromArgb(dark ? 30 : 70, 255, 255, 255)))
            using (var pen = new Pen(lgb, Math.Max(1f, 1f * k))) g.DrawPath(pen, p);
        }

        // ---- 3.2: every icon's own color (for the dots and the glow under the icon you point at) ----
        readonly Dictionary<DockItem, Color> iconColor = new Dictionary<DockItem, Color>();
        readonly Dictionary<DockItem, string> colorKey = new Dictionary<DockItem, string>();
        Color wallAccent; object wallAccentFrom;

        // ---- 3.2: icons that change color by themselves, like macOS ----
        // "auto": dark icons when Windows is dark, normal icons when it is light.
        // "wallpaper": every icon tinted in the main color of your wallpaper (macOS 26 "Tinted"), and it follows a new wallpaper.
        string IconStyleNow
        {
            get
            {
                if (S.DockIconStyle == "auto") return T.Dark ? "dark" : "default";
                if (S.DockIconStyle == "wallpaper") return "tinted";
                return S.DockIconStyle;
            }
        }
        Color IconTintNow
        {
            get
            {
                if (S.DockIconStyle != "wallpaper") return IconLook.Parse(S.DockIconTint);
                try
                {
                    var scr = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.FromHandle(Handle).Bounds;
                    var wp = Backdrop.For(scr, 1);   // cached; a new picture means a new wallpaper
                    if (!ReferenceEquals(wp, wallAccentFrom)) { wallAccentFrom = wp; wallAccent = Backdrop.Accent(scr); }
                    if (!wallAccent.IsEmpty) return wallAccent;
                }
                catch { }
                return IconLook.Parse(S.DockIconTint);
            }
        }
        /// <summary>The icon's main color: the most common strong, bright color in it.</summary>
        static Color MainColor(Bitmap b)
        {
            if (b == null) return Color.Empty;
            var score = new double[24]; var sr = new double[24]; var sg = new double[24]; var sb = new double[24];
            int step = Math.Max(1, Math.Min(b.Width, b.Height) / 24);
            try
            {
                for (int y = step / 2; y < b.Height; y += step)
                    for (int x = step / 2; x < b.Width; x += step)
                    {
                        var c = b.GetPixel(x, y);
                        if (c.A < 160) continue;
                        float sat = c.GetSaturation(), bri = c.GetBrightness();
                        if (sat < 0.28f || bri < 0.2f || bri > 0.92f) continue;
                        int h = (int)(c.GetHue() / 15f) % 24;
                        double w = sat * (1 - Math.Abs(bri - 0.55f));
                        score[h] += w; sr[h] += c.R * w; sg[h] += c.G * w; sb[h] += c.B * w;
                    }
            }
            catch { return Color.Empty; }
            int best = 0; for (int i = 1; i < 24; i++) if (score[i] > score[best]) best = i;
            if (score[best] <= 0.5) return Color.Empty;   // a grey or black icon: no color of its own
            return Color.FromArgb(255, (int)(sr[best] / score[best]), (int)(sg[best] / score[best]), (int)(sb[best] / score[best]));
        }
        Color ColorOf(DockItem it) { Color c; return iconColor.TryGetValue(it, out c) ? c : Color.Empty; }

        /// <summary>The soft light under the icon you point at, in that icon's own color.</summary>
        void HoverGlow(Graphics g, DockItem it, RectangleF box)
        {
            var c = ColorOf(it);
            if (c.IsEmpty) c = DarkBar ? Color.White : Color.FromArgb(120, 140, 160);
            var cp = new PointF(box.X + box.Width / 2, box.Y + box.Height * 0.62f);
            Gfx.Glow(g, cp, Math.Max(box.Width, box.Height) * 0.78f, Color.FromArgb(DarkBar ? 120 : 95, c));
        }

        void DrawDots(Graphics g, DockItem it, float centerMain, float lift)
        {
            float d = Math.Max(3f, I * 0.085f);
            int n = Math.Min(3, it.Windows.Count);
            Color c = it.Active ? (DarkBar ? Color.White : Color.FromArgb(40, 40, 48)) : (DarkBar ? Color.FromArgb(170, 255, 255, 255) : Color.FromArgb(150, 40, 40, 48));
            float cross = margin + pad * 0.28f;
            if (Leopard)
            {
                // Leopard: one glowing blue light under every open app
                var c0 = Map(centerMain - d * 0.7f, margin + pad * 0.12f, d * 1.4f, d * 1.4f);
                var cc = new PointF(c0.X + c0.Width / 2, c0.Y + c0.Height / 2);
                Gfx.Glow(g, cc, d * 2.4f, Color.FromArgb(150, 90, 180, 255));
                using (var b = new SolidBrush(Color.FromArgb(255, 170, 225, 255))) g.FillEllipse(b, c0);
                using (var b = new SolidBrush(Color.FromArgb(255, 255, 255, 255))) g.FillEllipse(b, RectangleF.Inflate(c0, -c0.Width * 0.3f, -c0.Height * 0.3f));
                return;
            }
            var own = S.DockIconGlow ? ColorOf(it) : Color.Empty;
            if (!own.IsEmpty) c = it.Active ? own : Color.FromArgb(220, own);
            if (it.Active)
            {
                var r = Map(centerMain - d * 1.6f, cross, d * 3.2f, d);
                var ac = own.IsEmpty ? Gfx.WithAlpha(T.Accent, 255) : own;
                if (!lite) Gfx.Glow(g, new PointF(r.X + r.Width / 2, r.Y + r.Height / 2), d * 2.2f, Color.FromArgb(110, ac));
                Gfx.FillRound(g, ac, r, d / 2f);
                return;
            }
            float span = n * d + (n - 1) * d * 0.7f;
            for (int i = 0; i < n; i++)
            {
                var r = Map(centerMain - span / 2f + i * d * 1.7f, cross, d, d);
                using (var b = new SolidBrush(c)) g.FillEllipse(b, r);
            }
        }

        void DrawLabel(Graphics g, DockItem it, RectangleF box)
        {
            string text = LabelOf(it);
            if (string.IsNullOrEmpty(text)) return;
            var f = Gfx.F(T.FontName, 12.5f * app.DpiScale, FontStyle.Bold);
            SizeF sz = g.MeasureString(text, f);
            float w = Math.Min(sz.Width + 22 * app.DpiScale, 320 * app.DpiScale), h = sz.Height + 10 * app.DpiScale;
            float gapL = 8 * app.DpiScale;
            RectangleF r;
            if (edge == "bottom") r = new RectangleF(box.X + box.Width / 2 - w / 2, box.Y - gapL - h, w, h);
            else if (edge == "left") r = new RectangleF(box.Right + gapL, box.Y + box.Height / 2 - h / 2, w, h);
            else r = new RectangleF(box.X - gapL - w, box.Y + box.Height / 2 - h / 2, w, h);
            r.X = Math.Max(2, Math.Min(Width - w - 2, r.X)); r.Y = Math.Max(2, r.Y);
            bool dark = DarkBar;
            Gfx.FillRound(g, dark ? Color.FromArgb(225, 28, 30, 40) : Color.FromArgb(235, 250, 250, 252), r, h / 2);
            using (var p = Gfx.Round(r, h / 2)) using (var pen = new Pen(dark ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0))) g.DrawPath(pen, p);
            using (var b = new SolidBrush(dark ? Color.White : Color.FromArgb(24, 24, 30)))
                g.DrawString(text, f, b, r, new StringFormat(Gfx.Center) { Trimming = StringTrimming.EllipsisCharacter });
        }

        string LabelOf(DockItem it)
        {
            switch (it.Kind)
            {
                case DockKind.Start: return Lang.L("Start");
                case DockKind.Trash: return Lang.L("Recycle Bin");
                case DockKind.Fence: { var f = app.FenceById(it.Path); return f == null ? it.Name : f.Caption + "  ·  " + f.Items.Count; }
                case DockKind.Widget: return DockTiles.Tooltip(app, it);
                case DockKind.Group: return it.Name + "  ·  " + it.Members.Count;
                default: return string.IsNullOrEmpty(it.Name) ? Path.GetFileNameWithoutExtension(it.Path) : it.Name;
            }
        }

        bool plainIcons;   // drawing an icon to recolor it: no shadow under it
        void DrawItem(Graphics g, DockItem it, RectangleF r, float fade)
        {
            bool styleable = true;   // apps, folders, fences, groups and widgets all take the icon colors
            if (!plainIcons && styleable && r.Width > 4) { DrawStyled(g, it, r, fade); return; }
            bool cachedTile = S.DockTiles && string.IsNullOrEmpty(it.CustomIcon) && (it.Kind == DockKind.App || it.Kind == DockKind.Running) && it.Icon != null && !it.PackIcon;
            bool shine = S.DockShine && !plainIcons;
            if (shine && r.Width > 8 && !cachedTile)
            {
                var sh = new RectangleF(r.X + r.Width * 0.08f, r.Bottom - r.Height * 0.1f, r.Width * 0.84f, r.Height * 0.18f);
                Gfx.Glow(g, new PointF(sh.X + sh.Width / 2, sh.Y + sh.Height / 2), r.Width * 0.45f, Color.FromArgb((int)(70 * fade), 0, 0, 0));
            }
            var st = g.Save();
            if (fade < 1f) { float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2; g.TranslateTransform(cx, cy); g.ScaleTransform(Math.Max(0.01f, fade), Math.Max(0.01f, fade)); g.TranslateTransform(-cx, -cy); }
            switch (it.Kind)
            {
                case DockKind.Start: if (it.Icon != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(it.Icon, r); } else DockTiles.Start(g, r, T.Accent); break;
                case DockKind.Group: DockTiles.Group(g, r, it, DarkBar); break;
                case DockKind.Fence: DockTiles.Fence(g, r, app.FenceById(it.Path), T.Accent, DarkBar); break;
                case DockKind.Widget: DockTiles.Widget(g, r, app, it, DarkBar); break;
                default:
                    var ic = it.Icon;
                    if (cachedTile) DockTiles.AppTileCached(g, r, ic, DarkBar, shine);
                    else if (ic != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(ic, r); }
                    else DockTiles.Letter(g, r, it.Kind == DockKind.Trash ? "🗑" : it.Kind == DockKind.Folder ? "" : LabelOf(it), it.Kind == DockKind.Folder ? "folder" : it.Kind == DockKind.Trash ? "trash" : null);
                    break;
            }
            g.Restore(st);
        }

        /// <summary>The icon in the chosen macOS-style color (dark, clear or tinted), made once and reused.</summary>
        /// <summary>Every item is drawn once into a picture about as big as it shows (in your icon colors, with its
        /// shadow) and reused: a frame is then only copies, which keeps the dock at 60 frames a second. Widgets are
        /// drawn again once a second, groups and fences when what's in them changes.</summary>
        static readonly int[] Units = { 40, 48, 56, 64, 72, 84, 96, 112, 128, 150, 176, 208, 240 };
        void DrawStyled(Graphics g, DockItem it, RectangleF r, float fade, float alpha = 1f)
        {
            var ic = it.Icon;
            bool live = it.Kind == DockKind.Widget || it.Kind == DockKind.Group || it.Kind == DockKind.Fence;
            string key = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(it) + "|" + (ic == null || live ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(ic)) + "|" + IconStyleNow + "|" + IconLook.Hex(IconTintNow) + "|" + DarkBar + S.DockTiles + it.CustomIcon + "|" + (int)I;
            long stamp = it.Kind == DockKind.Widget ? Environment.TickCount / 1000 : live ? LabelOf(it).GetHashCode() : 0;
            float aspect = Math.Max(0.4f, SlotOf(it) / SizeOf(it));
            // a picture a little bigger than it shows right now (a few fixed sizes, so growing icons reuse them):
            // then a quick bilinear copy looks sharp. The slow "high quality" filters are what made frames take long.
            float now = r.Height / Math.Max(0.01f, fade);
            int unit = 48; foreach (int u in Units) { unit = u; if (u >= now) break; }
            var pic = IconLook.Get(key, (lg, lr) => { plainIcons = true; try { DrawItem(lg, it, lr, 1f); } finally { plainIcons = false; } }, IconStyleNow, IconTintNow, DarkBar, aspect, stamp, unit, S.DockShine);
            // remember the icon's own color once (from the original icon, before any tint)
            string ck; if (!colorKey.TryGetValue(it, out ck) || ck != key)
            {
                colorKey[it] = key;
                iconColor[it] = MainColor(ic != null && !live ? ic : pic);
            }
            var st = g.Save();
            if (fade < 1f) { float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2; g.TranslateTransform(cx, cy); g.ScaleTransform(Math.Max(0.01f, fade), Math.Max(0.01f, fade)); g.TranslateTransform(-cx, -cy); }
            float sc = r.Height / (float)unit;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            var dst = new RectangleF(r.X - 16 * sc * unit / 128f, r.Y - 12 * sc * unit / 128f, pic.Width * sc, pic.Height * sc);
            if (alpha >= 0.999f) g.DrawImage(pic, dst);
            else using (var ia = new ImageAttributes()) { ia.SetColorMatrix(new ColorMatrix { Matrix33 = alpha }); g.DrawImage(pic, new[] { dst.Location, new PointF(dst.Right, dst.Y), new PointF(dst.X, dst.Bottom) }, new RectangleF(0, 0, pic.Width, pic.Height), GraphicsUnit.Pixel, ia); }
            g.Restore(st);
        }

        public void SetIconStyle(string style, string tint)
        {
            S.DockIconStyle = style; if (tint != null) S.DockIconTint = tint;
            S.Save(); IconLook.Clear(); ClearLooks(); Kick();
        }

        // ---- icons for Spotlight: the same as in the dock (your icon pack, Mac tiles, icon colors) ----
        readonly Dictionary<string, Bitmap> looks = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        void ClearLooks() { foreach (var b in looks.Values) if (b != null) b.Dispose(); looks.Clear(); }
        public Bitmap LookOf(string path, bool folder)
        {
            Bitmap b;
            if (string.IsNullOrEmpty(path) || looks.TryGetValue(path, out b)) return looks.ContainsKey(path ?? "") ? looks[path] : null;
            if (looks.Count > 400) ClearLooks();
            b = null;
            try
            {
                var it = folder ? new DockItem { Kind = DockKind.Folder, Path = path, Name = Path.GetFileName(path.TrimEnd('\\')) } : DockItem.App(path);
                if (it.Icon != null || folder)
                {
                    b = new Bitmap(72, 72, PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(b)) { Gfx.Setup(g); DrawItem(g, it, new RectangleF(4, 3, 64, 64), 1f); }
                }
            }
            catch (Exception ex) { Program.Log(ex); b = null; }
            looks[path] = b;
            return b;
        }

        void DrawDragGhost(Graphics g)
        {
            float s = 1.1f, w = I * SlotOf(dragItem) * s, h = I * s;
            var r = new RectangleF(cursor.X - w / 2, cursor.Y - h / 2, w, h);
            bool removing = dragRemove;
            using (var ia = new ImageAttributes())
            {
                var layer = new Bitmap((int)Math.Ceiling(w) + 2, (int)Math.Ceiling(h) + 2, PixelFormat.Format32bppArgb);
                using (var lg = Graphics.FromImage(layer)) { Gfx.Setup(lg); DrawItem(lg, dragItem, new RectangleF(1, 1, w, h), 1f); }
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = removing ? 0.45f : 0.92f });
                g.DrawImage(layer, new Rectangle((int)r.X - 1, (int)r.Y - 1, layer.Width, layer.Height), 0, 0, layer.Width, layer.Height, GraphicsUnit.Pixel, ia);
                layer.Dispose();
            }
            if (removing)
            {
                string t = dragItem.Kind == DockKind.Fence ? Lang.L("Back to the desktop") : dragItem.Kind == DockKind.Widget ? Lang.L("Back to the desktop") : dragItem.Kind == DockKind.Running ? Lang.L("Open apps stay in the dock") : Lang.L("Remove");
                var f = Gfx.F(T.FontName, 12 * app.DpiScale, FontStyle.Bold);
                SizeF sz = g.MeasureString(t, f);
                var lr = new RectangleF(r.X + r.Width / 2 - sz.Width / 2 - 10 * app.DpiScale, r.Y - sz.Height - 14 * app.DpiScale, sz.Width + 20 * app.DpiScale, sz.Height + 8 * app.DpiScale);
                Gfx.FillRound(g, Color.FromArgb(230, dragItem.Kind == DockKind.Running ? Color.FromArgb(90, 90, 100) : Color.FromArgb(220, 60, 70)), lr, lr.Height / 2);
                using (var b = new SolidBrush(Color.White)) g.DrawString(t, f, b, lr, Gfx.Center);
            }
        }

        void DrawPanelHint(Graphics g)
        {
            if (!panelOver) return;
            string t = string.Format(Lang.L("Add “{0}” to the dock"), app.PanelName(panelDrag));
            if (panelDrag is Widget && DockItem.WidgetFor(panelDrag.Id) == null) t = Lang.L("This widget can't go in the dock yet");
            var f = Gfx.F(T.FontName, 12.5f * app.DpiScale, FontStyle.Bold);
            SizeF sz = g.MeasureString(t, f);
            float w = sz.Width + 26 * app.DpiScale, h = sz.Height + 12 * app.DpiScale;
            var bar = Map(barStart, margin + BarThick + 10 * app.DpiScale, barEnd - barStart, h);
            RectangleF r = edge == "bottom" ? new RectangleF(bar.X + bar.Width / 2 - w / 2, bar.Y, w, h) : edge == "left" ? new RectangleF(bar.X, bar.Y + bar.Height / 2 - h / 2, w, h) : new RectangleF(bar.Right - w, bar.Y + bar.Height / 2 - h / 2, w, h);
            Gfx.FillRound(g, Color.FromArgb(235, T.Accent), r, h / 2);
            using (var b = new SolidBrush(Color.White)) g.DrawString(t, f, b, r, Gfx.Center);
        }

        // ================================================================ mouse
        DockItem pressItem; Point pressPt; bool pressed;
        DockItem dragItem; bool dragRemove;
        DockItem dropBefore; bool dropAtEnd;
        DockItem groupTarget, groupCandidate; int groupSince;
        bool menuOpen;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            pressItem = HitItem(e.Location); pressPt = e.Location; pressed = true;
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            cursor = e.Location;
            if (pressed && dragItem == null && pressItem != null && !S.DockLocked && pressItem.Kind != DockKind.Start)
            {
                Size ds = SystemInformation.DragSize;
                if (Math.Abs(e.X - pressPt.X) > ds.Width * 2 || Math.Abs(e.Y - pressPt.Y) > ds.Height * 2) BeginDrag(pressItem);
            }
            if (dragItem != null) UpdateDrag();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Capture = false;
            if (dragItem != null) { EndDrag(); pressed = false; return; }
            var it = pressed ? pressItem : null;
            pressed = false; pressItem = null;
            if (e.Button == MouseButtons.Right) { var h = HitItem(e.Location); ShowMenu(h); return; }
            if (e.Button == MouseButtons.Middle) { var h = HitItem(e.Location); if (h != null && (h.Kind == DockKind.App || h.Kind == DockKind.Running)) Launch(h, null); return; }
            if (it != null && it == HitItem(e.Location)) Click(it, e.Location);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (preview != null && !preview.IsDisposed) { preview.Wheel(e.Delta); return; }
            // the wheel on the dock switches between your docks (environments)
            if (Envs().Count > 1) SwitchEnv(e.Delta < 0 ? 1 : -1);
        }

        // ================================================================ environments: one dock per moment (Work, Study, Games…)
        public List<string> Envs()
        {
            var l = new List<string> { S.DockEnv };
            foreach (var k in S.DockEnvs.Keys) if (!l.Contains(k)) l.Add(k);
            l.Sort(StringComparer.CurrentCultureIgnoreCase);
            return l;
        }
        string envLabel; int envLabelUntil;
        public void SwitchEnv(int step) { var l = Envs(); int i = l.IndexOf(S.DockEnv); ShowEnv(l[((i + step) % l.Count + l.Count) % l.Count]); }
        public void ShowEnv(string name)
        {
            if (name == S.DockEnv) return;
            ClosePopups();
            // put this dock away, take the other one out
            S.DockEnvs[S.DockEnv] = new List<string>(Items.ConvertAll(x => x.Save()));
            foreach (var it in Items) if (it.Kind == DockKind.Fence) S.DockFences.Remove(it.Path);
            List<string> next;
            if (!S.DockEnvs.TryGetValue(name, out next)) next = new List<string>();
            S.DockEnvs.Remove(name);
            S.DockEnv = name;
            S.DockItems = new List<string>(next);
            Items.Clear();
            if (next.Count == 0) Items.AddRange(DockItem.Defaults(app)); else foreach (var l in next) { var it = DockItem.Parse(l); if (it != null) Items.Add(it); }
            foreach (var it in Items) { it.Appear = 0f; if (it.Kind == DockKind.Fence) S.DockFences.Add(it.Path); }
            SaveItems(); app.Rebuild();
            envLabel = name; envLabelUntil = Environment.TickCount + 1400;
            BuildShown(); Relayout(); Kick();
        }
        public void NewEnv()
        {
            string n = InputBox.Ask(Lang.L("Name of the new dock (for example Work, Study or Games)"), "", T);
            if (string.IsNullOrEmpty(n)) return;
            n = n.Replace("=", "").Trim();
            if (n.Length == 0 || Envs().Contains(n)) return;
            S.DockEnvs[n] = new List<string>();
            ShowEnv(n);
        }
        public void DeleteEnv()
        {
            var l = Envs(); if (l.Count < 2) return;
            if (MessageBox.Show(string.Format(Lang.L("Delete the dock \"{0}\"?"), S.DockEnv), "GlassDesk", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string gone = S.DockEnv; string to = l[(l.IndexOf(gone) + 1) % l.Count];
            ShowEnv(to); S.DockEnvs.Remove(gone); S.Save();
        }
        public void RenameEnv()
        {
            string n = InputBox.Ask(Lang.L("Rename this dock"), S.DockEnv, T);
            if (string.IsNullOrEmpty(n)) return; n = n.Replace("=", "").Trim();
            if (n.Length == 0 || Envs().Contains(n)) return;
            S.DockEnv = n; S.Save(); envLabel = n; envLabelUntil = Environment.TickCount + 1400; Kick();
        }

        // ================================================================ backup: take your docks to another PC
        public void Export()
        {
            using (var d = new SaveFileDialog { Filter = "GlassDesk dock|*.glassdock", FileName = "My dock.glassdock" })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                var lines = new List<string> { "glassdock 1", "env\t" + S.DockEnv };
                foreach (var it in Items) lines.Add("item\t" + S.DockEnv + "\t" + it.Save());
                foreach (var kv in S.DockEnvs) { lines.Add("env\t" + kv.Key); foreach (var l in kv.Value) lines.Add("item\t" + kv.Key + "\t" + l); }
                File.WriteAllLines(d.FileName, lines.ToArray(), System.Text.Encoding.UTF8);
            }
        }
        public void Import()
        {
            using (var d = new OpenFileDialog { Filter = "GlassDesk dock|*.glassdock" })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                var envs = new Dictionary<string, List<string>>(); string first = null;
                foreach (var line in File.ReadAllLines(d.FileName, System.Text.Encoding.UTF8))
                {
                    var p = line.Split(new[] { '\t' }, 3);
                    if (p[0] == "env" && p.Length > 1) { if (first == null) first = p[1]; if (!envs.ContainsKey(p[1])) envs[p[1]] = new List<string>(); }
                    else if (p[0] == "item" && p.Length > 2) { List<string> l; if (!envs.TryGetValue(p[1], out l)) envs[p[1]] = l = new List<string>(); l.Add(p[2]); }
                }
                if (first == null) { MessageBox.Show(Lang.L("That file isn't a GlassDesk dock."), "GlassDesk"); return; }
                foreach (var kv in envs) if (kv.Key != first) S.DockEnvs[kv.Key] = kv.Value;
                S.DockEnvs[first] = envs[first];
                string keep = S.DockEnv; S.DockEnv = keep == first ? keep + " (old)" : keep;
                ShowEnv(first);
            }
        }

        void BeginDrag(DockItem it)
        {
            ClosePopups();
            dragItem = it; dragRemove = false;
            Kick();
        }

        void UpdateDrag()
        {
            float cr = CrossOf(cursor);
            dragRemove = cr > margin + BarThick + I * 1.3f || cr < -I || MainOf(cursor) < barStart - I * 1.5f || MainOf(cursor) > barEnd + I * 1.5f;
            DockItem before = null; bool atEnd = false;
            groupCandidate = null;
            if (!dragRemove)
            {
                float m = MainOf(cursor);
                foreach (var it in shown)
                {
                    if (it == dragItem) continue;
                    float c = Vertical ? it.Box.Y + it.Box.Height / 2 : it.Box.X + it.Box.Width / 2;
                    float half = (Vertical ? it.Box.Height : it.Box.Width) / 2;
                    // hold an app over another app to make a group
                    if ((dragItem.Kind == DockKind.App || dragItem.Kind == DockKind.Running) && (it.Kind == DockKind.App || it.Kind == DockKind.Group) && Math.Abs(m - c) < half * 0.45f)
                        groupCandidate = it;
                    if (m < c && before == null) before = it;
                }
                if (before == null) atEnd = true;
            }
            if (groupCandidate != groupTarget)
            {
                if (groupCandidate == null) { groupTarget = null; }
                else if (groupSince == 0 || groupCandidateWas != groupCandidate) { groupSince = Environment.TickCount; groupCandidateWas = groupCandidate; }
                else if (Environment.TickCount - groupSince > 450) groupTarget = groupCandidate;
            }
            if (groupCandidate == null) { groupSince = 0; groupCandidateWas = null; }
            if (groupTarget != null) { before = null; atEnd = false; }
            dropBefore = before; dropAtEnd = atEnd;
            Kick();
        }
        DockItem groupCandidateWas;

        void EndDrag()
        {
            var it = dragItem; dragItem = null;
            var target = groupTarget; groupTarget = null; groupSince = 0;
            var before = dropBefore; dropBefore = null; dropAtEnd = false;
            if (dragRemove)
            {
                dragRemove = false;
                if (it.Kind != DockKind.Running) RemoveItem(it, true);
                Kick(); return;
            }
            if (target != null && target != it)
            {
                MakeGroup(target, it);
                Kick(); return;
            }
            // reorder: rebuild the pinned list in the new order (an open app you drag in gets pinned)
            var order = new List<DockItem>(shown);
            order.Remove(it);
            int idx = before != null ? order.IndexOf(before) : order.Count;
            if (idx < 0) idx = order.Count;
            if (it.Kind == DockKind.Running) { var pin = DockItem.App(it.Path); pin.Name = it.Name; running.Remove(it); it = pin; }
            order.Insert(idx, it);
            Items = order.FindAll(x => x.Kind != DockKind.Running);
            SaveItems();
            BuildShown(); Relayout(); Kick();
        }

        void MakeGroup(DockItem target, DockItem dragged)
        {
            DockItem member = dragged.Kind == DockKind.Running ? DockItem.App(dragged.Path) : dragged;
            if (dragged.Kind == DockKind.Running) member.Name = dragged.Name;
            Items.Remove(dragged);
            if (target.Kind == DockKind.Group) target.Members.Add(member);
            else
            {
                var g = new DockItem { Kind = DockKind.Group, Name = Lang.L("Apps"), Members = new List<DockItem> { target, member } };
                int i = Items.IndexOf(target);
                if (i >= 0) Items[i] = g; else Items.Add(g);
            }
            SaveItems(); BuildShown(); Relayout();
        }

        public void RemoveItem(DockItem it, bool toCursor)
        {
            Items.Remove(it);
            if (it.Kind == DockKind.Fence)
            {
                S.DockFences.Remove(it.Path);
                if (toCursor)
                {
                    var f = app.FenceById(it.Path);
                    Rectangle old; Size sz = S.Positions.TryGetValue(it.Path, out old) ? old.Size : (f != null ? f.PreferredPanelSize(Size.Empty) : new Size(372, 220));
                    Point c = Cursor.Position;
                    S.Positions[it.Path] = new Rectangle(c.X - sz.Width / 2, c.Y - (int)(20 * app.DpiScale), sz.Width, sz.Height);
                }
                SaveItems(); app.Rebuild();
            }
            else if (it.Kind == DockKind.Widget && toCursor)
            {
                string desk = DesktopWidgetFor(it.Path);
                var w = app.Windows.Find(x => x.Id == desk);
                if (w != null && !app.WantsShown(w))
                {
                    Rectangle old; Size sz = S.Positions.TryGetValue(desk, out old) ? old.Size : Size.Empty;
                    Point c = Cursor.Position;
                    S.Positions[desk] = new Rectangle(c.X - (int)(60 * app.DpiScale), c.Y - (int)(30 * app.DpiScale), sz.Width, sz.Height);
                    SaveItems(); app.SetWidgetShown(w, true);
                }
                else SaveItems();
            }
            else SaveItems();
            BuildShown(); Relayout();
        }

        internal static string DesktopWidgetFor(string dockId)
        {
            switch (dockId) { case "date": return "calendar"; case "timer": return "focus"; case "media": return "music"; case "battery": return "system"; default: return dockId; }
        }

        // ================================================================ clicks
        void Click(DockItem it, Point p)
        {
            switch (it.Kind)
            {
                case DockKind.Start:
                    if (S.LaunchpadOn) { app.ShowLaunchpad(); break; }
                    // the same message the Windows key sends: opens Start
                    StartKey.LetThrough(); Native.SendMessage(Handle, 0x0112 /*WM_SYSCOMMAND*/, new IntPtr(0xF130 /*SC_TASKLIST*/), IntPtr.Zero);
                    break;
                case DockKind.App:
                case DockKind.Running:
                    if (it.Windows.Count == 0) { Launch(it, null); break; }
                    IntPtr fg = DockNative.GetForegroundWindow();
                    if (it.Windows.Contains(fg) && it.Windows.Count == 1) { DockNative.Minimize(fg); break; }   // the app in front: minimize it, like the taskbar
                    if (it.Windows.Contains(fg))
                    {
                        // several windows: the next one comes to the front
                        int i = it.Windows.IndexOf(fg);
                        DockNative.Activate(it.Windows[(i + it.Windows.Count - 1) % it.Windows.Count]);
                    }
                    else DockNative.Activate(it.Windows[0]);
                    ClosePopups();
                    break;
                case DockKind.Folder:
                    try { Process.Start("explorer.exe", "\"" + it.Path + "\""); } catch { }
                    ClosePopups();
                    break;
                case DockKind.Group:
                case DockKind.Fence:
                    if (stack != null && !stack.IsDisposed && stack.Item == it) { ClosePopups(); break; }
                    OpenStack(it);
                    break;
                case DockKind.Trash:
                    try { Process.Start("explorer.exe", "shell:RecycleBinFolder"); } catch { }
                    break;
                case DockKind.Widget:
                    DockTiles.Click(app, this, it, PointInBox(it, p));
                    Kick();
                    break;
            }
        }

        /// <summary>Where in an item (0..1 across, 0..1 down) a point is.</summary>
        static PointF PointInBox(DockItem it, Point p)
        {
            var b = it.Box; if (b.Width < 1 || b.Height < 1) return new PointF(0.5f, 0.5f);
            return new PointF((p.X - b.X) / b.Width, (p.Y - b.Y) / b.Height);
        }

        public void Launch(DockItem it, string[] files)
        {
            try
            {
                if (App.Peeking) app.EndPeek();
                string path = it.Path;
                var psi = new ProcessStartInfo(path) { UseShellExecute = true };
                if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && files != null && it.ExeKey.Length > 0) psi = new ProcessStartInfo(it.ExeKey) { UseShellExecute = true };
                if (files != null && files.Length > 0)
                {
                    var sb = new System.Text.StringBuilder();
                    foreach (var f in files) sb.Append('"').Append(f).Append("\" ");
                    psi.Arguments = sb.ToString().Trim();
                }
                Process.Start(psi);
                it.BounceUntil = Environment.TickCount + 2500;
                Kick();
            }
            catch (Exception ex) { MessageBox.Show(string.Format(Lang.L("Could not open \"{0}\"."), it.Name) + "\n\n" + ex.Message, "GlassDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        // ================================================================ adding things
        public void AddItem(DockItem it, DockItem before)
        {
            it.Appear = 0f;
            int i = before != null ? Items.IndexOf(before) : -1;
            if (i < 0)
            {
                // apps go after the other apps; everything else before the Recycle Bin
                if (it.AppLike) { i = Items.FindLastIndex(x => x.AppLike) + 1; }
                else { i = Items.FindIndex(x => x.Kind == DockKind.Trash); if (i < 0) i = Items.Count; }
            }
            Items.Insert(Math.Max(0, Math.Min(Items.Count, i)), it);
            SaveItems(); BuildShown(); Relayout(); Kick();
        }

        /// <summary>Copies the apps pinned to the Windows taskbar into the dock (skipping ones already there).</summary>
        public void ImportTaskbarPins() { ImportTaskbarPins(true); }
        void ImportTaskbarPins(bool refresh)
        {
            int at = Items.FindLastIndex(x => x.AppLike) + 1;
            foreach (string lnk in DockItem.TaskbarPins())
            {
                var it = DockItem.App(lnk);
                string key = it.ExeKey;
                string same = it.SameKey;
                bool have = Items.Exists(x => string.Equals(x.Path, lnk, StringComparison.OrdinalIgnoreCase) || (key.Length > 0 && x.ExeKey == key) || (same.Length > 0 && x.SameKey == same)
                    || (x.Members != null && x.Members.Exists(m => (key.Length > 0 && m.ExeKey == key) || (same.Length > 0 && m.SameKey == same))));
                if (have) continue;
                it.Appear = 0f;
                Items.Insert(Math.Min(at++, Items.Count), it);
            }
            S.DockPinsImported = true;
            SaveItems();
            if (refresh) { BuildShown(); Relayout(); Kick(); }
        }

        public bool HasFence(string id) { return Items.Exists(x => x.Kind == DockKind.Fence && x.Path == id); }

        /// <summary>Moves a fence from the desktop into the dock.</summary>
        public void AddFence(string id, DockItem before)
        {
            // a stack of fences (tabs) comes in whole: every fence of the stack, side by side
            var ids = new List<string> { id };
            var stack = app.StackOf(id);
            if (stack != null) foreach (string x in stack) if (!ids.Contains(x)) ids.Add(x);
            bool added = false;
            foreach (string fid in ids)
            {
                if (HasFence(fid)) continue;
                var f = app.FenceById(fid);
                if (f == null && fid != id) continue;
                S.DockFences.Add(fid);
                AddItem(new DockItem { Kind = DockKind.Fence, Path = fid, Name = f != null ? f.Caption : "Fence" }, before);
                added = true;
            }
            if (added) app.Rebuild();
        }

        public void AddWidget(string id, DockItem before)
        {
            if (Items.Exists(x => x.Kind == DockKind.Widget && x.Path == id)) return;
            AddItem(new DockItem { Kind = DockKind.Widget, Path = id, Name = DockItem.WidgetName(id) }, before);
        }

        public void AddFolderDialog()
        {
            using (var d = new FolderBrowserDialog { Description = Lang.L("Choose a folder for the dock") })
                if (d.ShowDialog() == DialogResult.OK) AddItem(new DockItem { Kind = DockKind.Folder, Path = d.SelectedPath, Name = Path.GetFileName(d.SelectedPath.TrimEnd('\\')) }, null);
        }

        public void AddAppDialog()
        {
            using (var d = new OpenFileDialog { Filter = Lang.L("Apps and shortcuts") + "|*.exe;*.lnk;*.url|" + Lang.L("All files") + "|*.*", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) })
                if (d.ShowDialog() == DialogResult.OK) AddItem(DockItem.App(d.FileName), null);
        }

        // ---- a fence or widget dragged from the desktop ----
        GlassWindow panelDrag; bool panelOver; DockItem panelTarget;
        public void PanelDragOver(GlassWindow w)
        {
            if (!Visible) return;
            panelDrag = w;
            Point c = Cursor.Position;
            var bar = BarScreenRect(I * 0.8f);
            bar.Inflate((int)I, (int)(I * 0.5f));
            bool on = bar.Contains(c);
            if (on && hideTarget > 0) { hideTarget = 0; }
            if (on != panelOver) { panelOver = on; }
            cursor = new Point(c.X - Left, c.Y - Top);
            DockItem before = null; bool atEnd = false;
            if (on && Acceptable(w))
            {
                float m = MainOf(cursor);
                foreach (var it in shown) { float cc = Vertical ? it.Box.Y + it.Box.Height / 2 : it.Box.X + it.Box.Width / 2; if (m < cc) { before = it; break; } }
                atEnd = before == null;
            }
            dropBefore = before; dropAtEnd = atEnd;
            Kick();
        }
        bool Acceptable(GlassWindow w) { return w is FenceWindow ? !HasFence(w.Id) : DockItem.WidgetFor(w.Id) != null; }

        /// <summary>True when the panel was dropped on the dock (and went into it).</summary>
        public bool PanelDropped(GlassWindow w)
        {
            bool on = panelOver && panelDrag == w;
            var before = dropBefore;
            panelDrag = null; panelOver = false; dropBefore = null; dropAtEnd = false; panelTarget = null;
            Kick();
            if (!on) return false;
            // the panel goes back to where it was picked up; it lives in the dock now
            app.SavePosition(w.Id, w.DragStartBounds);
            if (w is FenceWindow) { if (!HasFence(w.Id)) AddFence(w.Id, before); return true; }
            string wid = DockItem.WidgetFor(w.Id);
            if (wid == null) { app.PlaceAll(); return true; }
            AddWidget(wid, before);
            app.SetWidgetShown(w, false);
            return true;
        }

        // ================================================================ files dropped from File Explorer
        bool oleDrag; DockItem oleTarget;
        protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); oleDrag = true; Kick(); OleOver(e); }
        protected override void OnDragOver(DragEventArgs e) { base.OnDragOver(e); OleOver(e); }
        protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); oleDrag = false; oleTarget = null; dropBefore = null; dropAtEnd = false; Kick(); }

        static string[] Files(IDataObject d)
        {
            try { if (d != null && d.GetDataPresent(DataFormats.FileDrop)) return d.GetData(DataFormats.FileDrop) as string[]; } catch { }
            return null;
        }

        void OleOver(DragEventArgs e)
        {
            var files = Files(e.Data);
            Point p = PointToClient(new Point(e.X, e.Y)); cursor = p;
            oleTarget = null; dropBefore = null; dropAtEnd = false;
            if (files == null || files.Length == 0) { e.Effect = DragDropEffects.None; return; }
            var it = HitItem(p);
            bool ctrl = (e.KeyState & 8) != 0;
            DragDropEffects eff = DragDropEffects.None;
            if (it != null)
            {
                switch (it.Kind)
                {
                    case DockKind.App: case DockKind.Running: eff = DragDropEffects.Copy; break;              // open the files with it
                    case DockKind.Folder: eff = ctrl ? DragDropEffects.Copy : DragDropEffects.Move; break;   // move them in
                    case DockKind.Trash: eff = DragDropEffects.Move; break;
                    case DockKind.Fence: eff = DragDropEffects.Move; break;
                }
                if (eff != DragDropEffects.None) oleTarget = it;
            }
            if (eff == DragDropEffects.None)
            {
                // a gap: pin programs, shortcuts and folders to the dock
                bool pinnable = Array.TrueForAll(files, f => Directory.Exists(f) || f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".url", StringComparison.OrdinalIgnoreCase));
                if (pinnable)
                {
                    eff = DragDropEffects.Link;
                    float m = MainOf(p);
                    foreach (var x in shown) { float c = Vertical ? x.Box.Y + x.Box.Height / 2 : x.Box.X + x.Box.Width / 2; if (m < c) { dropBefore = x; break; } }
                    dropAtEnd = dropBefore == null;
                }
            }
            foreach (var f in new[] { eff, DragDropEffects.Copy, DragDropEffects.Link, DragDropEffects.Move })
                if (eff != DragDropEffects.None && (e.AllowedEffect & f) != 0) { e.Effect = f; Kick(); return; }
            e.Effect = DragDropEffects.None;
            Kick();
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            var files = Files(e.Data);
            var target = oleTarget; var before = dropBefore; bool atEnd = dropAtEnd;
            bool copy = (e.KeyState & 8) != 0;
            oleDrag = false; oleTarget = null; dropBefore = null; dropAtEnd = false;
            Kick();
            if (files == null || files.Length == 0) return;
            e.Effect = DragDropEffects.Copy;   // we do the file work ourselves; the source must never delete anything
            string[] list = (string[])files.Clone();
            BeginInvoke(new Action(delegate { DropFiles(target, before, atEnd, list, copy); }));
        }

        public void DropFiles(DockItem target, DockItem before, bool atEnd, string[] files, bool copy)
        {
            try
            {
                if (target == null)
                {
                    foreach (var f in files)
                    {
                        if (Items.Exists(x => string.Equals(x.Path, f, StringComparison.OrdinalIgnoreCase))) continue;
                        var it = Directory.Exists(f) ? new DockItem { Kind = DockKind.Folder, Path = f, Name = Path.GetFileName(f.TrimEnd('\\')) } : DockItem.App(f);
                        it.Appear = 0f;
                        int i = before != null ? Items.IndexOf(before) : -1;
                        if (i < 0) i = atEnd ? (Items.Count > 0 && Items[Items.Count - 1].Kind == DockKind.Trash ? Items.Count - 1 : Items.Count) : Items.FindLastIndex(x => x.AppLike) + 1;
                        Items.Insert(i, it);
                    }
                    SaveItems(); BuildShown(); Relayout(); Kick();
                    return;
                }
                switch (target.Kind)
                {
                    case DockKind.App: case DockKind.Running: Launch(target, files); break;
                    case DockKind.Folder: if (Native.ShellTransfer(Handle, files, target.Path, copy)) app.RescanSoon(); break;
                    case DockKind.Trash: RecycleWithConfirm(files); break;
                    case DockKind.Fence: { var f = app.FenceById(target.Path); if (f != null) f.TakeFiles(files, copy); } break;
                }
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        public void RecycleWithConfirm(string[] paths)
        {
            string what = paths.Length == 1 ? "\"" + Path.GetFileName(paths[0].TrimEnd('\\')) + "\"" : string.Format(Lang.L("{0} items"), paths.Length);
            if (MessageBox.Show(string.Format(Lang.L("Move {0} to the Recycle Bin?"), what), "GlassDesk", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            foreach (string s in paths) Native.RecycleFile(s);
            foreach (var it in Items) if (it.Kind == DockKind.Trash) it.ResetIcon();
            app.RescanSoon(); Kick();
        }

        // ================================================================ menus
        void ShowMenu(DockItem it)
        {
            ClosePopups();
            var m = app.NewMenu();
            menuOpen = true;
            m.Closed += delegate { menuOpen = false; Kick(); };
            if (it != null) ItemMenu(m, it);
            // (3.2) your own separator lines, anywhere in the dock
            if (it != null && it.Kind != DockKind.Running && Items.Contains(it) && Items.IndexOf(it) < Items.Count - 1)
            {
                var item = it;
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(item.SepAfter ? Lang.L("Remove separator") : Lang.L("Add separator after this"), null, delegate { item.SepAfter = !item.SepAfter; SaveItems(); Relayout(); Kick(); });
            }
            if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
            DockMenu(m);
            // open the menu next to the dock, never on top of it, and keep it above the dock
            m.Opened += delegate { try { Native.SetWindowPos(m.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); } catch { } };
            var bar = BarScreenRect(0); var c = Cursor.Position; int gap = (int)(8 * app.DpiScale);
            if (edge == "bottom") m.Show(new Point(c.X, bar.Top - gap), ToolStripDropDownDirection.AboveRight);
            else if (edge == "top") m.Show(new Point(c.X, bar.Bottom + gap), ToolStripDropDownDirection.BelowRight);
            else if (edge == "left") m.Show(new Point(bar.Right + gap, c.Y), ToolStripDropDownDirection.BelowRight);
            else m.Show(new Point(bar.Left - gap, c.Y), ToolStripDropDownDirection.BelowLeft);
        }

        void ItemMenu(ContextMenuStrip m, DockItem it)
        {
            switch (it.Kind)
            {
                case DockKind.App:
                case DockKind.Running:
                    {
                        foreach (var h in it.Windows)
                        {
                            IntPtr hw = h; string t = DockNative.Title(hw);
                            if (t.Length > 60) t = t.Substring(0, 57) + "…";
                            m.Items.Add(t, null, delegate { DockNative.Activate(hw); });
                        }
                        if (it.Windows.Count > 0) m.Items.Add(new ToolStripSeparator());
                        m.Items.Add(it.Windows.Count > 0 ? Lang.L("New window") : Lang.L("Open"), null, delegate { Launch(it, null); });
                        if (it.Kind == DockKind.App) IconItems(m, it);
                        if (it.Kind == DockKind.Running) m.Items.Add(Lang.L("Keep in the dock"), null, delegate { var pin = DockItem.App(it.Path); pin.Name = it.Name; running.Remove(it); AddItem(pin, null); });
                        else m.Items.Add(Lang.L("Remove from the dock"), null, delegate { RemoveItem(it, false); });
                        if (it.Path.Length > 0 && !it.Path.Contains("://")) m.Items.Add(Lang.L("Show in File Explorer"), null, delegate { try { Process.Start("explorer.exe", "/select,\"" + it.Path + "\""); } catch { } });
                        if (it.Windows.Count > 0)
                            m.Items.Add(it.Windows.Count == 1 ? Lang.L("Close window") : string.Format(Lang.L("Close all {0} windows"), it.Windows.Count), null, delegate { foreach (var h in it.Windows.ToArray()) DockNative.CloseWindow(h); });
                    }
                    break;
                case DockKind.Group:
                    m.Items.Add(Lang.L("Rename group…"), null, delegate { string n = InputBox.Ask(Lang.L("Rename group"), it.Name, T); if (!string.IsNullOrEmpty(n)) { it.Name = n.Trim(); SaveItems(); } });
                    m.Items.Add(Lang.L("Ungroup"), null, delegate { int i = Items.IndexOf(it); Items.Remove(it); Items.InsertRange(Math.Max(0, i), it.Members); SaveItems(); BuildShown(); Relayout(); });
                    m.Items.Add(Lang.L("Remove from the dock"), null, delegate { RemoveItem(it, false); });
                    break;
                case DockKind.Fence:
                    m.Items.Add(Lang.L("Open"), null, delegate { OpenStack(it); });
                    m.Items.Add(Lang.L("Back to the desktop"), null, delegate { RemoveItem(it, false); });
                    break;
                case DockKind.Folder:
                    // (3.2) the newest files first, like a Mac stack's right-click
                    try
                    {
                        var di = new DirectoryInfo(it.Path);
                        var recent = new List<FileSystemInfo>(di.GetFileSystemInfos());
                        recent.RemoveAll(x => (x.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || x.Name.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase) || x.Name.EndsWith(".part", StringComparison.OrdinalIgnoreCase) || x.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
                        recent.Sort((a, b) => b.LastWriteTime.CompareTo(a.LastWriteTime));
                        if (recent.Count > 0)
                        {
                            m.Items.Add(new ToolStripMenuItem(Lang.L("Recent")) { Enabled = false });
                            for (int i = 0; i < Math.Min(8, recent.Count); i++)
                            {
                                string fp = recent[i].FullName, nm = recent[i].Name;
                                if (nm.Length > 48) nm = nm.Substring(0, 45) + "…";
                                m.Items.Add(nm, null, delegate { try { Process.Start(new ProcessStartInfo(fp) { UseShellExecute = true }); } catch { } });
                            }
                            m.Items.Add(new ToolStripSeparator());
                        }
                    }
                    catch { }
                    IconItems(m, it);
                    m.Items.Add(Lang.L("Open folder"), null, delegate { try { Process.Start("explorer.exe", "\"" + it.Path + "\""); } catch { } });
                    m.Items.Add(Lang.L("Remove from the dock"), null, delegate { RemoveItem(it, false); });
                    break;
                case DockKind.Trash:
                    IconItems(m, it);
                    m.Items.Add(Lang.L("Open"), null, delegate { try { Process.Start("explorer.exe", "shell:RecycleBinFolder"); } catch { } });
                    m.Items.Add(Lang.L("Empty Recycle Bin"), null, delegate { Native.EmptyRecycleBin(Handle); app.RecycleBinChangedSoon(); app.RescanSoon(); Kick(); });
                    break;
                case DockKind.Widget:
                    DockTiles.Menu(app, m, it);
                    m.Items.Add(Lang.L("Back to the desktop"), null, delegate { RemoveItem(it, false); var w = app.Windows.Find(x => x.Id == DesktopWidgetFor(it.Path)); if (w != null) app.SetWidgetShown(w, true); });
                    m.Items.Add(Lang.L("Remove from the dock"), null, delegate { RemoveItem(it, false); });
                    break;
                case DockKind.Start:
                    m.Items.Add(Lang.L(S.LaunchpadOn ? "Windows Start menu" : "Launchpad"), null, delegate { if (S.LaunchpadOn) { StartKey.LetThrough(); Native.SendMessage(Handle, 0x0112, new IntPtr(0xF130), IntPtr.Zero); } else app.ShowLaunchpad(); });
                    m.Items.Add(Lang.L("Mission Control"), null, delegate { app.ShowMissionControl(); });
                    m.Items.Add(new ToolStripMenuItem(Lang.L("Click opens Launchpad"), null, delegate { S.LaunchpadOn = !S.LaunchpadOn; S.Save(); }) { Checked = S.LaunchpadOn });
                    m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(Lang.L("GlassDesk settings"), null, delegate { app.ShowSettings(); });
                    m.Items.Add(Lang.L("Find on desktop…    Ctrl+Alt+F"), null, delegate { app.ShowSearch(); });
                    m.Items.Add(Lang.L("Remove from the dock"), null, delegate { RemoveItem(it, false); });
                    break;
            }
        }

        /// <summary>Use your own picture for an icon (for example a PNG you downloaded from an icon site).</summary>
        void IconItems(ContextMenuStrip m, DockItem it)
        {
            m.Items.Add(Lang.L("Change icon…"), null, delegate
            {
                using (var d = new OpenFileDialog { Filter = Lang.L("Pictures") + "|*.png;*.ico;*.jpg;*.jpeg" })
                    if (d.ShowDialog() == DialogResult.OK) { it.CustomIcon = d.FileName; it.ResetIcon(); SaveItems(); Kick(); }
            });
            if (!string.IsNullOrEmpty(it.CustomIcon)) m.Items.Add(Lang.L("Original icon"), null, delegate { it.CustomIcon = ""; it.ResetIcon(); SaveItems(); Kick(); });
        }

        /// <summary>The icon pack folder changed: every icon is looked up again.</summary>
        public void ReloadIcons()
        {
            DockItem.IconFolder = PackFolder();
            foreach (var it in Items) { it.ResetIcon(); if (it.Members != null) foreach (var mm in it.Members) mm.ResetIcon(); }
            foreach (var it in running) it.ResetIcon();
            IconLook.Clear(); ClearLooks();
            Kick();
        }

        /// <summary>The icon pack: the folder you chose, or "icons" inside GlassDesk's own folder.</summary>
        string PackFolder()
        {
            if (app.Preview && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_PACK"))) return Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_PACK");
            if (S.DockIconPack == "none") return "";
            if (S.DockIconPack.Length > 0)
                try { string p = Path.Combine(Path.Combine(Settings.Folder, "icons"), S.DockIconPack); if (Directory.Exists(p)) return p; } catch { }
            if (!string.IsNullOrEmpty(S.DockIconFolder)) return S.DockIconFolder;
            try { string d = Path.Combine(Settings.Folder, "icons"); return Directory.Exists(d) ? d : ""; } catch { return ""; }
        }

        void DockMenu(ContextMenuStrip m)
        {
            var add = new ToolStripMenuItem(Lang.L("Add to the dock"));
            add.DropDownItems.Add(Lang.L("An app…"), null, delegate { AddAppDialog(); });
            add.DropDownItems.Add(Lang.L("A folder…"), null, delegate { AddFolderDialog(); });
            var fences = new ToolStripMenuItem(Lang.L("A fence"));
            foreach (var f in app.AllFences())
            {
                if (HasFence(f.Id)) continue;
                var ff = f; fences.DropDownItems.Add(f.Caption, null, delegate { AddFence(ff.Id, null); });
            }
            if (fences.DropDownItems.Count == 0) fences.DropDownItems.Add(new ToolStripMenuItem(Lang.L("Every fence is in the dock")) { Enabled = false });
            add.DropDownItems.Add(fences);
            var widgets = new ToolStripMenuItem(Lang.L("A widget"));
            foreach (var w in DockItem.Widgets)
            {
                string id = w[0];
                bool has = Items.Exists(x => x.Kind == DockKind.Widget && x.Path == id);
                widgets.DropDownItems.Add(new ToolStripMenuItem(Lang.L(w[1]), null, delegate { if (has) RemoveItem(Items.Find(x => x.Kind == DockKind.Widget && x.Path == id), false); else AddWidget(id, null); }) { Checked = has });
            }
            add.DropDownItems.Add(widgets);
            if (!Items.Exists(x => x.Kind == DockKind.Trash)) add.DropDownItems.Add(Lang.L("Recycle Bin"), null, delegate { AddItem(new DockItem { Kind = DockKind.Trash, Name = "Recycle Bin" }, null); });
            if (!Items.Exists(x => x.Kind == DockKind.Start)) add.DropDownItems.Add(Lang.L("Start button"), null, delegate { Items.Insert(0, new DockItem { Kind = DockKind.Start, Name = "Start", Appear = 0 }); SaveItems(); BuildShown(); Relayout(); Kick(); });
            if (DockItem.DownloadsFolder() != null && !Items.Exists(x => x.Kind == DockKind.Folder && string.Equals(x.Path, DockItem.DownloadsFolder(), StringComparison.OrdinalIgnoreCase)))
                add.DropDownItems.Add(Lang.L("Downloads"), null, delegate { AddItem(new DockItem { Kind = DockKind.Folder, Path = DockItem.DownloadsFolder(), Name = "Downloads" }, null); });
            m.Items.Add(add);
            var pos = new ToolStripMenuItem(Lang.L("Position on screen"));
            foreach (var o in new[] { new[] { "left", "Left" }, new[] { "bottom", "Bottom" }, new[] { "right", "Right" } })
            {
                string v = o[0]; pos.DropDownItems.Add(new ToolStripMenuItem(Lang.L(o[1]), null, delegate { S.DockEdge = v; S.Save(); Relayout(); Kick(); }) { Checked = S.DockEdge == v });
            }
            m.Items.Add(pos);
            var vis = new ToolStripMenuItem(Lang.L("Show the dock"));
            foreach (var o in new[] { new[] { "always", "Always" }, new[] { "smart", "Hide when a window needs the space" }, new[] { "auto", "Hide until I point at the edge" } })
            {
                string v = o[0]; vis.DropDownItems.Add(new ToolStripMenuItem(Lang.L(o[1]), null, delegate { S.DockShow = v; S.Save(); Relayout(); Kick(); }) { Checked = S.DockShow == v });
            }
            m.Items.Add(vis);
            var look = new ToolStripMenuItem(Lang.L("Look"));
            foreach (var o in Looks)
            {
                string v = o[0]; look.DropDownItems.Add(new ToolStripMenuItem(Lang.L(o[1]), null, delegate { S.DockLook = v; S.Save(); Kick(); Draw(); }) { Checked = S.DockLook == v });
            }
            m.Items.Add(look);
            m.Items.Add(IconColorsMenu());
            m.Items.Add(DockColorMenu());
            m.Items.Add(IconPackMenu());
            var envs = new ToolStripMenuItem(Lang.L("Docks") + "  ·  " + S.DockEnv);
            foreach (var n in Envs()) { string nn = n; envs.DropDownItems.Add(new ToolStripMenuItem(n, null, delegate { ShowEnv(nn); }) { Checked = n == S.DockEnv }); }
            envs.DropDownItems.Add(new ToolStripSeparator());
            envs.DropDownItems.Add(Lang.L("New dock…"), null, delegate { NewEnv(); });
            envs.DropDownItems.Add(Lang.L("Rename this dock…"), null, delegate { RenameEnv(); });
            if (Envs().Count > 1) envs.DropDownItems.Add(Lang.L("Delete this dock"), null, delegate { DeleteEnv(); });
            envs.DropDownItems.Add(new ToolStripSeparator());
            envs.DropDownItems.Add(Lang.L("Export docks…"), null, delegate { Export(); });
            envs.DropDownItems.Add(Lang.L("Import docks…"), null, delegate { Import(); });
            m.Items.Add(envs);
            m.Items.Add(new ToolStripMenuItem(Lang.L("Lock the dock"), null, delegate { S.DockLocked = !S.DockLocked; S.Save(); }) { Checked = S.DockLocked });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.L("Dock settings…"), null, delegate { app.ShowSettings(SettingsForm.DockPage); });
            m.Items.Add(Lang.L("Good to know…"), null, delegate { GoodToKnowForm.Show(app); });
            m.Items.Add(Lang.L("Turn off the dock"), null, delegate { S.DockOn = false; S.Save(); app.ApplyDock(); });
        }

        /// <summary>The icon packs to pick from: each folder in GlassDesk\icons, your own folder, or Windows' icons.</summary>
        public List<string[]> Packs()
        {
            var l = new List<string[]>();
            try
            {
                string root = Path.Combine(Settings.Folder, "icons");
                if (Directory.Exists(root))
                    foreach (string d in Directory.GetDirectories(root)) l.Add(new[] { Path.GetFileName(d), Path.GetFileName(d) });
            }
            catch { }
            l.Add(new[] { "", string.IsNullOrEmpty(S.DockIconFolder) ? Lang.L("Pictures in the icons folder") : Path.GetFileName(S.DockIconFolder.TrimEnd('\\')) });
            l.Add(new[] { "none", Lang.L("Windows icons") });
            return l;
        }
        public void SetPack(string id)
        {
            S.DockIconPack = id; S.Save();
            DockItem.ForgetPacks(); ReloadIcons();
        }
        public ToolStripMenuItem IconPackMenu()
        {
            var m = new ToolStripMenuItem(Lang.L("Icon pack"));
            foreach (var p in Packs()) { string id = p[0]; m.DropDownItems.Add(new ToolStripMenuItem(p[1], null, delegate { SetPack(id); }) { Checked = S.DockIconPack == id }); }
            m.DropDownItems.Add(new ToolStripSeparator());
            m.DropDownItems.Add(Lang.L("Open the icons folder"), null, delegate
            {
                try { string root = Path.Combine(Settings.Folder, "icons"); Directory.CreateDirectory(root); Process.Start("explorer.exe", "\"" + root + "\""); } catch { }
            });
            return m;
        }

        /// <summary>"Icon colors": Default, Dark, Clear, Tinted with a few colors and your own.</summary>
        public static readonly string[][] DockColors =
        {
            new[] { "#1C1C20", "Black" }, new[] { "#FAFAFC", "White" }, new[] { "#0A84FF", "Blue" }, new[] { "#5E5CE6", "Indigo" },
            new[] { "#BF5AF2", "Purple" }, new[] { "#FF375F", "Pink" }, new[] { "#FF453A", "Red" }, new[] { "#FF9F0A", "Orange" },
            new[] { "#FFD60A", "Yellow" }, new[] { "#30D158", "Green" }, new[] { "#64D2FF", "Teal" }, new[] { "#8E8E93", "Graphite" },
        };
        public void SetDockColor(string hex)
        {
            S.DockColor = hex ?? ""; S.Save();
            IconLook.Clear(); iconColor.Clear(); colorKey.Clear();   // light/dark icons may change with it
            needDraw = true; Kick();
        }
        /// <summary>Right-click › Dock color: automatic, a ready color, or your own.</summary>
        public ToolStripMenuItem DockColorMenu()
        {
            var m = new ToolStripMenuItem(Lang.L("Dock color"));
            ((ToolStripDropDownMenu)m.DropDown).ShowImageMargin = true;
            m.DropDownItems.Add(new ToolStripMenuItem(Lang.L("Automatic"), null, delegate { SetDockColor(""); }) { Checked = S.DockColor.Length == 0 });
            m.DropDownItems.Add(new ToolStripSeparator());
            foreach (var c in DockColors)
            {
                string hex = c[0];
                m.DropDownItems.Add(new ToolStripMenuItem(Lang.L(c[1]), Swatch(IconLook.Parse(hex)), delegate { SetDockColor(hex); }) { Checked = string.Equals(S.DockColor, hex, StringComparison.OrdinalIgnoreCase) });
            }
            m.DropDownItems.Add(new ToolStripSeparator());
            m.DropDownItems.Add(Lang.L("Pick a color…"), S.DockColor.Length > 0 ? Swatch(IconLook.Parse(S.DockColor)) : null, delegate
            {
                using (var d = new ColorDialog { Color = S.DockColor.Length > 0 ? IconLook.Parse(S.DockColor) : Color.FromArgb(28, 28, 32), FullOpen = true })
                    if (d.ShowDialog() == DialogResult.OK) SetDockColor(IconLook.Hex(d.Color));
            });
            return m;
        }

        public ToolStripMenuItem IconColorsMenu()
        {
            var ic = new ToolStripMenuItem(Lang.L("Icon colors"));
            foreach (var o in IconLook.Styles)
            {
                string v = o[0];
                if (v == "tinted")
                {
                    var t = new ToolStripMenuItem(Lang.L(o[1])) { Checked = S.DockIconStyle == v };
                    ((ToolStripDropDownMenu)t.DropDown).ShowImageMargin = true;
                    foreach (var c in IconLook.Tints)
                    {
                        string hex = c[0];
                        t.DropDownItems.Add(new ToolStripMenuItem(Lang.L(c[1]), Swatch(IconLook.Parse(hex)), delegate { SetIconStyle("tinted", hex); }) { Checked = S.DockIconStyle == "tinted" && string.Equals(S.DockIconTint, hex, StringComparison.OrdinalIgnoreCase) });
                    }
                    t.DropDownItems.Add(new ToolStripSeparator());
                    t.DropDownItems.Add(Lang.L("Pick a color…"), Swatch(IconLook.Parse(S.DockIconTint)), delegate
                    {
                        using (var d = new ColorDialog { Color = IconLook.Parse(S.DockIconTint), FullOpen = true })
                            if (d.ShowDialog() == DialogResult.OK) SetIconStyle("tinted", IconLook.Hex(d.Color));
                    });
                    ic.DropDownItems.Add(t);
                }
                else ic.DropDownItems.Add(new ToolStripMenuItem(Lang.L(o[1]), null, delegate { SetIconStyle(v, null); }) { Checked = S.DockIconStyle == v });
            }
            return ic;
        }
        static Bitmap Swatch(Color c)
        {
            var b = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(b)) { g.SmoothingMode = SmoothingMode.AntiAlias; using (var br = new SolidBrush(c)) g.FillEllipse(br, 1, 1, 14, 14); }
            return b;
        }

        public static readonly string[][] Looks =
        {
            new[] { "auto", "Follow Windows" }, new[] { "glass", "Frosted glass" }, new[] { "clear", "Clear" }, new[] { "dark", "Dark" },
            new[] { "light", "Light" }, new[] { "midnight", "Midnight" }, new[] { "aurora", "Aurora" },
        };

        // ================================================================ messages
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21 /*WM_MOUSEACTIVATE*/) { m.Result = new IntPtr(3); return; }
            if (m.Msg == AppBarMsg)
            {
                int code = m.WParam.ToInt32();
                if (code == 1 /*ABN_POSCHANGED*/) BeginInvoke(new Action(Relayout));
                if (code == 2 /*ABN_FULLSCREENAPP*/) { fullscreenHidden = m.LParam != IntPtr.Zero; Kick(); }
            }
            if (taskbarCreated != 0 && m.Msg == taskbarCreated) BeginInvoke(new Action(delegate { app.ApplyTaskbar(); Relayout(); }));
            base.WndProc(ref m);
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
        int taskbarCreated;
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Native.IsWindows) try { taskbarCreated = RegisterWindowMessage("TaskbarCreated"); } catch { }
        }

        public void Shutdown()
        {
            tick.Stop(); FineTimer(false);
            ClosePopups();
            if (taskbarAway) { taskbarAway = false; DockNative.ShowTaskbar(true); }
            if (glass != null) { glass.Close(); glass = null; }
            liquid.Dispose(); canvas.Dispose();
            if (IsHandleCreated) DockNative.ReleaseEdge(Handle, ref appBar);
            Hide();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { tick.Dispose(); if (buffer != null) buffer.Dispose(); }
            base.Dispose(disposing);
        }
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        // ================================================================ preview (screenshots)
        /// <summary>Fills the dock with sample apps and open windows so it can be drawn without Windows.</summary>
        public void Sample(int hoverX)
        {
            app.Settings.DockShow = "always";
            int n = 0;
            foreach (var it in Items)
            {
                it.Windows.Clear(); it.Active = false;
                if (it.Kind == DockKind.App) { if (n % 3 != 2) it.Windows.Add(new IntPtr(1 + n)); if (n == 1) { it.Windows.Add(new IntPtr(99)); it.Active = true; } n++; }
                if (it.Kind == DockKind.App && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GLASSDESK_PREVIEW_PACK"))) it.SetIcon(DockTiles.SampleIcon(it.Name, n));
                if (it.Kind == DockKind.Group) foreach (var m in it.Members) m.SetIcon(DockTiles.SampleIcon(m.Name, n++));
            }
            CreateHandle();
            Relayout();
            UpdateLiquid(true);
            if (hoverX >= 0)
            {
                over = true;
                int cr = (int)(margin + I * 0.6f);
                cursor = edge == "left" ? new Point(cr, hoverX) : edge == "right" ? new Point(winCross - cr, hoverX) : new Point(hoverX, winCross - cr);
                for (int i = 0; i < 80; i++) Step(0.016f);
                // a few passes so the hit boxes match the layout
                using (var b = RenderBitmap()) { }
                hoverItem = HitItem(new Point(cursor.X, cursor.Y));
            }
        }
        public Rectangle ScreenBounds { get { return Bounds; } }
        public DockItem ItemAtMain(int main) { foreach (var it in shown) if ((Vertical ? it.Box.Y : it.Box.X) <= main && main <= (Vertical ? it.Box.Bottom : it.Box.Right)) return it; return null; }
        public List<DockItem> Shown { get { return shown; } }
    }

    /// <summary>A plain window that sits right under the dock's bar; Windows blurs everything behind it.</summary>
    internal class DockGlass : Form
    {
        Rectangle at; int atRad = -1;
        public DockGlass()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black; TopMost = true; Text = "GlassDesk Dock glass";
        }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/ | 0x8 /*TOPMOST*/ | 0x20 /*TRANSPARENT*/; return cp; }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // acrylic: the frosted glass of the Start menu (falls back to plain blur on old Windows 10)
            Native.SetGlass(Handle, 3, 0);   // plain blur: acrylic made the whole PC lag on some machines
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }      // never take the focus
            if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; }     // clicks go through to the dock
            base.WndProc(ref m);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Color.Black); }

        /// <summary>Moves it under the bar, with the bar's rounded corners, just below the dock window.</summary>
        public void Put(Rectangle r, int rad, IntPtr dock)
        {
            if (r != at || rad != atRad)
            {
                if (r.Size != at.Size || rad != atRad)
                {
                    IntPtr rgn = Native.CreateRoundRectRgn(0, 0, r.Width + 1, r.Height + 1, rad * 2, rad * 2);
                    Native.SetWindowRgn(Handle, rgn, true);
                }
                at = r; atRad = rad;
                Native.SetWindowPos(Handle, dock, r.X, r.Y, r.Width, r.Height, 0x0010 /*NOACTIVATE*/);
            }
            if (!Visible) { Show(); Native.SetWindowPos(Handle, dock, r.X, r.Y, r.Width, r.Height, 0x0010); }
            // the bar itself must stay above its glass (a newly shown window would cover it)
            Native.SetWindowPos(dock, new IntPtr(-1) /*TOPMOST*/, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 /*NOSIZE NOMOVE NOACTIVATE*/);
        }
    }
}
