// GlassDesk 3.3 - more of the Mac's system menu, drawn by GlassDesk itself:
//  - Power: Lock Screen, Sleep, Restart…, Shut Down…, Log Out… (the last three ask first)
//  - About This PC: your Windows, processor, memory, graphics, disk and display on one glass card
//  - Force Quit Apps (Ctrl + Alt + Esc): every app with a window, the ones that stopped responding marked in red
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace GlassDesk
{
    internal static class Power
    {
        [DllImport("user32.dll")] static extern bool LockWorkStation();

        public static void Lock() { if (Native.IsWindows) try { LockWorkStation(); } catch (Exception ex) { Program.Log(ex); } }
        public static void Sleep() { if (Native.IsWindows) try { Application.SetSuspendState(PowerState.Suspend, false, false); } catch (Exception ex) { Program.Log(ex); } }
        public static void Restart() { if (Ask(Lang.L("Restart your PC now?"), Lang.L("Restart"))) Run("/r /t 0"); }
        public static void ShutDown() { if (Ask(Lang.L("Shut down your PC now?"), Lang.L("Shut Down"))) Run("/s /t 0"); }
        public static void LogOut() { if (Ask(Lang.L("Sign out now? Your apps will be closed."), Lang.L("Log Out"))) Run("/l"); }

        static bool Ask(string q, string what)
        {
            return MessageBox.Show(q + "\n\n" + Lang.L("Save your work first: apps that are still open may lose changes you haven't saved."),
                what, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.OK;
        }
        static void Run(string args)
        {
            if (!Native.IsWindows) return;
            try { Process.Start(new ProcessStartInfo("shutdown.exe", args) { CreateNoWindow = true, UseShellExecute = false }); }
            catch (Exception ex) { Program.Log(ex); }
        }
    }

    // =====================================================================================================
    /// <summary>About This PC: one glass card with what's inside your computer.</summary>
    internal class AboutPcForm : GlassForm
    {
        static AboutPcForm open;
        public static void Show(App app)
        {
            if (open != null && !open.IsDisposed) { open.Activate(); return; }
            open = new AboutPcForm(app);
            open.Show();
        }

        readonly List<string[]> rows = new List<string[]>();
        string title = "Windows", version = "";
        int hot = -1;
        readonly string[][] buttons = { new[] { "More Info…", "ms-settings:about" }, new[] { "Storage…", "ms-settings:storagesense" }, new[] { "System Report…", "msinfo32.exe" } };

        internal AboutPcForm(App app) : base(app)
        {
            Text = Lang.L("About This PC");
            ShowInTaskbar = true; TopMost = true; StartPosition = FormStartPosition.CenterScreen;
            if (app.AppIcon != null) Icon = app.AppIcon;
            Size = new Size((int)(660 * k), (int)(400 * k));
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            if (app.Preview) Sample();
            else
            {
                rows.Add(new[] { Lang.L("Processor"), Lang.L("Looking…") });
                var t = new Thread(delegate () { var r = Read(); try { BeginInvoke(new Action(delegate { rows.Clear(); rows.AddRange(r); Invalidate(); })); } catch { } }) { IsBackground = true };
                t.Start();
            }
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { open = null; base.OnFormClosed(e); }

        void Sample()
        {
            title = "Windows 11 Pro"; version = Lang.L("Version") + " 24H2 · build 26100.2605";
            rows.Add(new[] { Lang.L("Processor"), "AMD Ryzen 7 7840U w/ Radeon 780M Graphics" });
            rows.Add(new[] { Lang.L("Memory"), "32 GB" });
            rows.Add(new[] { Lang.L("Graphics"), "AMD Radeon 780M" });
            rows.Add(new[] { Lang.L("Startup disk"), "C:  ·  412 GB free of 953 GB" });
            rows.Add(new[] { Lang.L("Display"), "2880 × 1800  ·  120 Hz" });
            rows.Add(new[] { Lang.L("Computer"), "DESKTOP-GLASS  ·  Framework Laptop 13" });
        }

        List<string[]> Read()
        {
            var r = new List<string[]>();
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    if (key != null)
                    {
                        string name = (key.GetValue("ProductName") as string) ?? "Windows";
                        string build = (key.GetValue("CurrentBuild") as string) ?? "";
                        int bn; if (int.TryParse(build, out bn) && bn >= 22000) name = name.Replace("Windows 10", "Windows 11");   // Windows 11 still says 10 here
                        object ubr = key.GetValue("UBR");
                        string disp = (key.GetValue("DisplayVersion") as string) ?? (key.GetValue("ReleaseId") as string) ?? "";
                        title = name;
                        version = (disp.Length > 0 ? Lang.L("Version") + " " + disp + " · " : "") + "build " + build + (ubr != null ? "." + ubr : "");
                    }
            }
            catch (Exception ex) { Program.Log(ex); }
            Func<string, string, string> wmi = (cls, prop) =>
            {
                try
                {
                    using (var s = new System.Management.ManagementObjectSearcher("SELECT " + prop + " FROM " + cls))
                        foreach (System.Management.ManagementObject o in s.Get()) { object v = o[prop]; if (v != null && v.ToString().Trim().Length > 0) return v.ToString().Trim(); }
                }
                catch { }
                return "";
            };
            string cpu = wmi("Win32_Processor", "Name");
            r.Add(new[] { Lang.L("Processor"), cpu.Length > 0 ? cpu : Environment.ProcessorCount + " " + Lang.L("cores") });
            r.Add(new[] { Lang.L("Memory"), Gb(new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory) });
            var gpus = new List<string>();
            try
            {
                using (var s = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                    foreach (System.Management.ManagementObject o in s.Get()) { string n = (o["Name"] ?? "").ToString().Trim(); if (n.Length > 0 && !n.Contains("Basic Display") && !gpus.Contains(n)) gpus.Add(n); }
            }
            catch { }
            if (gpus.Count > 0) r.Add(new[] { Lang.L("Graphics"), string.Join("  ·  ", gpus.ToArray()) });
            try
            {
                var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                r.Add(new[] { Lang.L("Startup disk"), d.Name.TrimEnd('\\') + "  ·  " + string.Format(Lang.L("{0} free of {1}"), Gb(d.AvailableFreeSpace), Gb(d.TotalSize)) });
            }
            catch { }
            try
            {
                var sc = Screen.PrimaryScreen.Bounds;
                string hz = wmi("Win32_VideoController", "CurrentRefreshRate");
                r.Add(new[] { Lang.L("Display"), sc.Width + " × " + sc.Height + (hz.Length > 0 && hz != "0" && hz != "1" ? "  ·  " + hz + " Hz" : "") + (Screen.AllScreens.Length > 1 ? "  ·  " + string.Format(Lang.L("{0} screens"), Screen.AllScreens.Length) : "") });
            }
            catch { }
            string model = wmi("Win32_ComputerSystem", "Model"), maker = wmi("Win32_ComputerSystem", "Manufacturer");
            string pc = Environment.MachineName;
            if (model.Length > 0 && !model.ToLowerInvariant().Contains("system product name")) pc += "  ·  " + (maker.Length > 0 && !model.StartsWith(maker, StringComparison.OrdinalIgnoreCase) && !maker.ToLowerInvariant().Contains("system manufacturer") ? maker + " " : "") + model;
            r.Add(new[] { Lang.L("Computer"), pc });
            return r;
        }
        static string Gb(double bytes)
        {
            double gb = bytes / (1024.0 * 1024 * 1024);
            if (gb >= 1000) return (gb / 1024).ToString("0.#", CultureInfo.CurrentCulture) + " TB";
            return gb >= 10 ? Math.Round(gb).ToString(CultureInfo.CurrentCulture) + " GB" : gb.ToString("0.#", CultureInfo.CurrentCulture) + " GB";
        }

        RectangleF CloseBox { get { return new RectangleF(Width - 44 * k, 14 * k, 28 * k, 28 * k); } }
        RectangleF BtnRect(int i)
        {
            float bw = 140 * k, bh = 34 * k, gap = 12 * k, total = buttons.Length * bw + (buttons.Length - 1) * gap;
            float x0 = (Width - total) / 2;
            return new RectangleF(x0 + i * (bw + gap), Height - 28 * k - bh, bw, bh);
        }

        protected override void PaintAll(Graphics g)
        {
            PaintGlass(g);
            // the PC: a screen and a stand, in your accent colors, with GlassDesk's mark on the screen
            var scr = new RectangleF(42 * k, 92 * k, 150 * k, 104 * k);
            using (var p = Gfx.Round(scr, 14 * k))
            {
                using (var b = new LinearGradientBrush(scr, P.Accent, P.Accent2, 55f)) g.FillPath(b, p);
                using (var b = new LinearGradientBrush(scr, Color.FromArgb(90, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f)) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(P.Dark ? 70 : 40, P.Dark ? 255 : 0, P.Dark ? 255 : 0, P.Dark ? 255 : 0), 1.5f * k)) g.DrawPath(pen, p);
            }
            App.DrawLogo(g, new RectangleF(scr.X + scr.Width / 2 - 20 * k, scr.Y + scr.Height / 2 - 20 * k, 40 * k, 40 * k), Color.FromArgb(70, 255, 255, 255));
            using (var b = new SolidBrush(Color.FromArgb(P.Dark ? 120 : 90, P.Sub)))
            {
                g.FillPolygon(b, new[] { new PointF(scr.X + scr.Width / 2 - 14 * k, scr.Bottom), new PointF(scr.X + scr.Width / 2 + 14 * k, scr.Bottom), new PointF(scr.X + scr.Width / 2 + 20 * k, scr.Bottom + 28 * k), new PointF(scr.X + scr.Width / 2 - 20 * k, scr.Bottom + 28 * k) });
                using (var p = Gfx.Round(new RectangleF(scr.X + scr.Width / 2 - 42 * k, scr.Bottom + 26 * k, 84 * k, 8 * k), 4 * k)) g.FillPath(b, p);
            }

            float x = 230 * k, w = Width - x - 28 * k;
            using (var b = new SolidBrush(P.Text)) g.DrawString(title, Gfx.F(T.FontName, 24 * k, FontStyle.Bold), b, new RectangleF(x, 34 * k, w - 30 * k, 40 * k), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
            using (var b = new SolidBrush(P.Sub)) g.DrawString(version, Gfx.F(T.FontName, 12 * k, FontStyle.Regular), b, new PointF(x + 2 * k, 74 * k));
            var fl = Gfx.F(T.FontName, 12.5f * k, FontStyle.Bold); var fv = Gfx.F(T.FontName, 12.5f * k, FontStyle.Regular);
            float y = 110 * k;
            foreach (var r in rows)
            {
                using (var b = new SolidBrush(P.Text)) g.DrawString(r[0], fl, b, new RectangleF(x, y, 118 * k, 30 * k), new StringFormat(Gfx.Left) { FormatFlags = StringFormatFlags.NoWrap });
                using (var b = new SolidBrush(P.Sub)) g.DrawString(r[1], fv, b, new RectangleF(x + 120 * k, y, w - 120 * k, 30 * k), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
                y += 32 * k;
            }
            for (int i = 0; i < buttons.Length; i++)
            {
                var br = BtnRect(i);
                Chip(g, br, br.Height / 2, hot == i);
                using (var b = new SolidBrush(P.Text)) g.DrawString(Lang.L(buttons[i][0]), Gfx.F(T.FontName, 12 * k, FontStyle.Regular), b, br, Gfx.Center);
            }
            Close(g, CloseBox, hot == 99);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = CloseBox.Contains(e.Location) ? 99 : -1;
            for (int i = 0; i < buttons.Length; i++) if (BtnRect(i).Contains(e.Location)) h = i;
            if (h != hot) { hot = h; Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (CloseBox.Contains(e.Location)) { Close(); return; }
            for (int i = 0; i < buttons.Length; i++) if (BtnRect(i).Contains(e.Location)) MacUI.Start(buttons[i][1]);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || CloseBox.Contains(e.Location)) return;
            for (int i = 0; i < buttons.Length; i++) if (BtnRect(i).Contains(e.Location)) return;
            Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        }
    }

    // =====================================================================================================
    /// <summary>Force Quit Apps (Ctrl + Alt + Esc): pick an app and end it. Apps that stopped responding are
    /// marked in red. For File Explorer the button says Relaunch: it ends Explorer and starts it again.</summary>
    internal class ForceQuitForm : GlassForm
    {
        static ForceQuitForm open;
        public static void Show(App app)
        {
            if (open != null && !open.IsDisposed) { open.Activate(); return; }
            open = new ForceQuitForm(app);
            open.Show();
            if (!app.Preview) { open.Activate(); DockNative.Activate(open.Handle); }
        }

        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);

        class Entry { public int Pid; public string Name, Exe; public Bitmap Icon; public bool Hung, Explorer; }
        readonly List<Entry> list = new List<Entry>();
        readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        int sel, hot = -1, scroll;
        readonly Timer refresh;
        const int Rows = 8;

        internal ForceQuitForm(App app) : base(app)
        {
            Text = Lang.L("Force Quit Apps");
            ShowInTaskbar = true; TopMost = true; StartPosition = FormStartPosition.CenterScreen;
            if (app.AppIcon != null) Icon = app.AppIcon;
            Size = new Size((int)(480 * k), (int)(Top0 + Rows * RowH + 96 * k));
            KeyDown += OnKeys;
            if (app.Preview) Sample(); else Load2();
            refresh = new Timer { Interval = 1500 };
            refresh.Tick += delegate { if (!app.Preview) { Load2(); Invalidate(); } };
            if (!app.Preview) refresh.Start();
        }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            open = null; refresh.Dispose();
            foreach (var b in icons.Values) if (b != null) b.Dispose();
            icons.Clear();
            base.OnFormClosed(e);
        }

        float Top0 { get { return 96 * k; } }
        float RowH { get { return 44 * k; } }
        RectangleF ListRect { get { return new RectangleF(22 * k, Top0, Width - 44 * k, Rows * RowH + 8 * k); } }
        RectangleF RowRect(int i) { var l = ListRect; return new RectangleF(l.X + 4 * k, l.Y + 4 * k + i * RowH, l.Width - 8 * k, RowH); }
        RectangleF QuitRect { get { float bw = 150 * k, bh = 36 * k; return new RectangleF(Width - 22 * k - bw, Height - 22 * k - bh, bw, bh); } }
        RectangleF TaskRect { get { var q = QuitRect; return new RectangleF(22 * k, q.Y, 170 * k, q.Height); } }
        RectangleF CloseBox { get { return new RectangleF(Width - 44 * k, 14 * k, 28 * k, 28 * k); } }

        void Sample()
        {
            Func<string, bool, Entry> e = (n, hung) => new Entry { Pid = n.GetHashCode(), Name = n, Hung = hung, Explorer = n == "File Explorer" };
            list.Add(e("Code", false)); list.Add(e("File Explorer", false)); list.Add(e("Firefox", false)); list.Add(e("Photo Editor", true));
            list.Add(e("Spotify", false)); list.Add(e("Steam", false)); list.Add(e("Terminal", false));
            sel = 3;
        }

        void Load2()
        {
            int selPid = sel >= 0 && sel < list.Count ? list[sel].Pid : -1;
            var byPid = new Dictionary<int, Entry>();
            var order = new List<Entry>();
            int me = Process.GetCurrentProcess().Id;
            foreach (var h in DockNative.AppWindows())
            {
                int pid = (int)DockNative.ProcessId(h);
                if (pid == me || pid == 0) continue;
                bool hung = false; try { hung = IsHungAppWindow(h); } catch { }
                Entry en;
                if (byPid.TryGetValue(pid, out en)) { en.Hung |= hung; continue; }
                string exe = DockNative.ExeOf(h);
                string file = Path.GetFileName(exe).ToLowerInvariant();
                en = new Entry { Pid = pid, Exe = exe, Hung = hung, Explorer = file == "explorer.exe" };
                if (en.Explorer) en.Name = Lang.L("File Explorer");
                else if (file == "applicationframehost.exe") en.Name = DockNative.Title(h);   // Store apps live in a frame host: use the window's name
                else
                {
                    string desc = "";
                    try { if (File.Exists(exe)) desc = FileVersionInfo.GetVersionInfo(exe).FileDescription ?? ""; } catch { }
                    en.Name = desc.Trim().Length > 1 ? desc.Trim() : Path.GetFileNameWithoutExtension(exe);
                    if (string.IsNullOrEmpty(en.Name)) en.Name = DockNative.Title(h);
                }
                byPid[pid] = en; order.Add(en);
            }
            order.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            list.Clear(); list.AddRange(order);
            sel = 0;
            for (int i = 0; i < list.Count; i++) if (list[i].Pid == selPid) sel = i;
            scroll = Math.Max(0, Math.Min(scroll, list.Count - Rows));
        }

        Bitmap IconFor(Entry e)
        {
            if (string.IsNullOrEmpty(e.Exe)) return null;
            Bitmap b;
            if (icons.TryGetValue(e.Exe, out b)) return b;
            b = MacUI.Look(app, e.Exe, null);
            if (b == null) try { b = Native.GetShellIcon(e.Exe); } catch { b = null; }
            icons[e.Exe] = b;
            return b;
        }

        protected override void PaintAll(Graphics g)
        {
            PaintGlass(g);
            float pad = 24 * k;
            using (var b = new SolidBrush(P.Text)) g.DrawString(Lang.L("Force Quit Apps"), Gfx.F(T.FontName, 19 * k, FontStyle.Bold), b, new PointF(pad, 18 * k));
            using (var b = new SolidBrush(P.Sub)) g.DrawString(Lang.L("If an app doesn't respond for a while, select it and click Force Quit."), Gfx.F(T.FontName, 11.5f * k, FontStyle.Regular), b, new RectangleF(pad, 50 * k, Width - 2 * pad - 30 * k, 40 * k));
            Close(g, CloseBox, hot == 98);
            var lr = ListRect;
            using (var p = Gfx.Round(lr, 14 * k)) using (var b = new SolidBrush(P.Dark ? Color.FromArgb(70, 0, 0, 0) : Color.FromArgb(120, 255, 255, 255))) g.FillPath(b, p);
            var fn = Gfx.F(T.FontName, 13 * k, FontStyle.Regular); var fs = Gfx.F(T.FontName, 10.5f * k, FontStyle.Bold);
            if (list.Count == 0) using (var b = new SolidBrush(P.Sub)) g.DrawString(Lang.L("No apps are open."), fn, b, lr, Gfx.Center);
            for (int i = 0; i < Rows; i++)
            {
                int idx = scroll + i; if (idx >= list.Count) break;
                var e = list[idx]; var r = RowRect(i);
                if (idx == sel) using (var p = Gfx.Round(RectangleF.Inflate(r, 0, -2 * k), 10 * k)) using (var b = new LinearGradientBrush(r, P.Accent, P.Accent2, 0f)) g.FillPath(b, p);
                else if (idx == hot) Chip(g, RectangleF.Inflate(r, 0, -2 * k), 10 * k, true);
                Color ink = idx == sel ? Color.White : P.Text;
                var ir = new RectangleF(r.X + 10 * k, r.Y + r.Height / 2 - 14 * k, 28 * k, 28 * k);
                var icon = IconFor(e);
                if (icon != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; MacUI.DrawLook(g, icon, icon.Width == 72 || icon.Height == 72, ir); }
                else
                {
                    using (var p = Gfx.Round(ir, 7 * k)) using (var b = new LinearGradientBrush(ir, P.Accent, P.Accent2, 45f)) g.FillPath(b, p);
                    using (var b = new SolidBrush(Color.White)) g.DrawString(e.Name.Length > 0 ? e.Name.Substring(0, 1).ToUpperInvariant() : "?", Gfx.F(T.FontName, 13 * k, FontStyle.Bold), b, ir, Gfx.Center);
                }
                float tx = ir.Right + 12 * k;
                float tagW = 0;
                if (e.Hung)
                {
                    string tag = Lang.L("Not responding");
                    var sz = g.MeasureString(tag, fs);
                    var tr = new RectangleF(r.Right - sz.Width - 26 * k, r.Y + r.Height / 2 - 11 * k, sz.Width + 14 * k, 22 * k);
                    using (var p = Gfx.Round(tr, 11 * k)) using (var b = new SolidBrush(idx == sel ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(230, 232, 72, 72))) g.FillPath(b, p);
                    using (var b = new SolidBrush(Color.White)) g.DrawString(tag, fs, b, tr, Gfx.Center);
                    tagW = tr.Width + 16 * k;
                }
                using (var b = new SolidBrush(ink)) g.DrawString(e.Name, fn, b, new RectangleF(tx, r.Y, r.Right - tx - tagW - 8 * k, r.Height), new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
            }
            if (list.Count > Rows)
            {
                float th = lr.Height * Rows / list.Count, ty = lr.Y + (lr.Height - th) * scroll / Math.Max(1, list.Count - Rows);
                using (var p = Gfx.Round(new RectangleF(lr.Right - 6 * k, ty + 4 * k, 3 * k, th - 8 * k), 1.5f * k)) using (var b = new SolidBrush(Color.FromArgb(90, P.Sub))) g.FillPath(b, p);
            }
            var tr2 = TaskRect;
            Chip(g, tr2, tr2.Height / 2, hot == 97);
            using (var b = new SolidBrush(P.Text)) g.DrawString(Lang.L("Open Task Manager"), Gfx.F(T.FontName, 11.5f * k, FontStyle.Regular), b, tr2, Gfx.Center);
            bool canQuit = sel >= 0 && sel < list.Count;
            var q = QuitRect;
            string label = canQuit && list[sel].Explorer ? Lang.L("Relaunch") : Lang.L("Force Quit");
            if (canQuit && list[sel].Hung)
                using (var p = Gfx.Round(q, q.Height / 2)) { using (var b = new LinearGradientBrush(q, Color.FromArgb(255, 240, 84, 84), Color.FromArgb(255, 214, 52, 92), 0f)) g.FillPath(b, p); if (hot == 96) using (var b = new SolidBrush(Color.FromArgb(36, 255, 255, 255))) g.FillPath(b, p); using (var b = new SolidBrush(Color.White)) g.DrawString(label, Gfx.F(T.FontName, 12.5f * k, FontStyle.Bold), b, q, Gfx.Center); }
            else if (canQuit) AccentButton(g, q, label, Gfx.F(T.FontName, 12.5f * k, FontStyle.Bold), hot == 96);
            else { Chip(g, q, q.Height / 2, false); using (var b = new SolidBrush(P.Sub)) g.DrawString(label, Gfx.F(T.FontName, 12.5f * k, FontStyle.Bold), b, q, Gfx.Center); }
        }

        void Quit()
        {
            if (sel < 0 || sel >= list.Count || app.Preview) return;
            var e = list[sel];
            string q = e.Explorer ? Lang.L("Relaunch File Explorer? Your desktop and Explorer windows will close and come back.")
                                  : string.Format(Lang.L("Force “{0}” to quit?"), e.Name) + "\n\n" + Lang.L("You'll lose any changes you haven't saved.");
            if (MessageBox.Show(this, q, Lang.L(e.Explorer ? "Relaunch" : "Force Quit"), MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            try
            {
                using (var p = Process.GetProcessById(e.Pid)) { p.Kill(); p.WaitForExit(3000); }
                if (e.Explorer)
                {
                    var t = new Timer { Interval = 1500 };
                    t.Tick += delegate { t.Stop(); t.Dispose(); if (Process.GetProcessesByName("explorer").Length == 0) MacUI.Start("explorer.exe"); };
                    t.Start();
                }
            }
            catch (Exception ex) { MessageBox.Show(this, string.Format(Lang.L("Could not quit “{0}”."), e.Name) + "\n\n" + ex.Message, "GlassDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            Load2(); Invalidate();
        }

        void OnKeys(object s, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Escape: Close(); break;
                case Keys.Down: if (list.Count > 0) { sel = Math.Min(list.Count - 1, sel + 1); if (sel >= scroll + Rows) scroll = sel - Rows + 1; Invalidate(); } break;
                case Keys.Up: if (list.Count > 0) { sel = Math.Max(0, sel - 1); if (sel < scroll) scroll = sel; Invalidate(); } break;
                case Keys.Enter: Quit(); break;
                default: return;
            }
            e.Handled = true;
        }
        int HitRow(Point p) { for (int i = 0; i < Rows; i++) if (RowRect(i).Contains(p) && scroll + i < list.Count) return scroll + i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitRow(e.Location);
            if (CloseBox.Contains(e.Location)) h = 98; else if (TaskRect.Contains(e.Location)) h = 97; else if (QuitRect.Contains(e.Location)) h = 96;
            if (h != hot) { hot = h; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hot != -1) { hot = -1; Invalidate(); } }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int r = HitRow(e.Location);
            if (r >= 0) { sel = r; Invalidate(); return; }
            if (e.Button == MouseButtons.Left && !CloseBox.Contains(e.Location) && !TaskRect.Contains(e.Location) && !QuitRect.Contains(e.Location) && !ListRect.Contains(e.Location))
            { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (CloseBox.Contains(e.Location)) Close();
            else if (TaskRect.Contains(e.Location)) MacUI.Start("taskmgr.exe");
            else if (QuitRect.Contains(e.Location)) Quit();
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (HitRow(e.Location) >= 0) Quit(); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            scroll = Math.Max(0, Math.Min(Math.Max(0, list.Count - Rows), scroll + (e.Delta > 0 ? -1 : 1))); Invalidate();
        }
    }
}
