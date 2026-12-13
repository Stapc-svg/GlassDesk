// GlassDesk 3.3 - the new Launchpad: "Applications", like the Apps view of macOS 26.
// A glass window in the middle of the screen (not the whole screen any more) with every app you have:
//  * type to find an app (the title is the search box), Enter opens the first one;
//  * category chips: Productivity, Creativity, Utilities, Developer Tools, Entertainment, Social, Games, Other;
//  * a grid that scrolls smoothly with the mouse wheel, arrow keys to move, a right-click menu;
//  * drag an app down onto the dock to keep it there.
// It opens from the dock's Launchpad icon, the Windows key (if you chose that) and Ctrl+Alt+L.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GlassDesk
{
    internal class LaunchpadForm : MacLayer
    {
        class App2 { public DesktopItem Item; public string Cat; public string Name { get { return Item.Name ?? ""; } } }
        List<App2> apps = new List<App2>(), list = new List<App2>();
        readonly List<string> cats = new List<string>();
        string cat = "";                       // "" = all
        string query = "";
        int sel = -1, hot = -1, hotChip = -2;  // hotChip: -1 = "All", -2 = none, -3 = the … button
        float scroll, scrollTo; int scrollAt;
        RectangleF panel, gridArea, dots;
        readonly List<RectangleF> chips = new List<RectangleF>();
        readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>();
        readonly LiquidRim rim = new LiquidRim();
        int[] backPx; Rectangle backArea; Bitmap frosted;
        int cols = 7; float cellW, cellH, iconPx;
        int downIdx = -1; Point downPt;
        Settings S { get { return app.Settings; } }

        public static readonly string[] Categories = { "Productivity", "Creativity", "Utilities", "Developer Tools", "Entertainment", "Social", "Games", "Other" };

        public LaunchpadForm(App app) : base(app)
        {
            Text = "Launchpad"; BackMargin = 30; AnimMs = 170; CloseMs = 110;
            var scr = MacUI.ScreenNow(app);
            float W = Math.Min(900 * k, scr.Width * 0.64f), H = Math.Min(640 * k, scr.Height * 0.68f);
            float m = 28 * k;
            var win = new RectangleF(scr.X + (scr.Width - W) / 2f - m, scr.Y + scr.Height * 0.47f - H / 2f - m, W + 2 * m, H + 2 * m);
            Bounds = Rectangle.Round(win);
            panel = new RectangleF(m, m, W, H);
            FormClosed += delegate { foreach (var b in icons.Values) if (b != null) b.Dispose(); rim.Dispose(); if (frosted != null) frosted.Dispose(); };
        }
        protected override bool Animating { get { return Math.Abs(scroll - scrollTo) > 0.3f; } }
        protected override bool BlurBehind { get { return true; } }
        protected override void BlurShape(List<RectangleF> rects, List<float> radii) { rects.Add(panel); radii.Add(Radius); }
        protected override float ScaleFrom { get { return 0.94f; } }
        float Radius { get { return 26 * k; } }

        protected override void Prepare()
        {
            foreach (var d in app.InstalledApps()) apps.Add(new App2 { Item = d, Cat = CategoryOf(d) });
            apps.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            foreach (var c in Categories) if (apps.Exists(a => a.Cat == c)) cats.Add(c);
            dark = T.Dark || !ClearLook;
            if (LiquidLook) dark = T.Dark;
            if (!ClearLook && back != null) try { frosted = MacUI.Frost(back, 22); } catch (Exception ex) { Program.Log(ex); }
            // the wallpaper picture behind the panel, for the glass's bent rim
            if (back != null)
            {
                try
                {
                    backArea = backAt;
                    backPx = new int[back.Width * back.Height];
                    var bd = back.LockBits(new Rectangle(0, 0, back.Width, back.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try { for (int y = 0; y < back.Height; y++) Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), backPx, y * back.Width, back.Width); }
                    finally { back.UnlockBits(bd); }
                    backArea = new Rectangle(backAt.X, backAt.Y, back.Width, back.Height);
                }
                catch (Exception ex) { Program.Log(ex); backPx = null; }
            }
            Filter();
        }
        Theme T { get { return app.Theme; } }

        // ---- which kind of app it is (from its name and the Start menu folder it is in) ----
        static readonly string[][] Words =
        {
            new[] { "Games", "steam", "epic games", "roblox player", "minecraft", "xbox", "battle.net", "ea app", "origin", "ubisoft", "riot client", "valorant", "league of legends", "fortnite", "gog galaxy", "rockstar", "solitaire", "chess", "playnite", "itch", "game", "ludo", "sudoku", "mahjong" },
            new[] { "Developer Tools", "visual studio", "vs code", "code", "git", "github", "python", "node.js", "android studio", "intellij", "pycharm", "webstorm", "rider", "eclipse", "unity", "unreal", "godot", "terminal", "command prompt", "shell", "docker", "postman", "wsl", "ubuntu", "cmake", "sql", "arduino", "notepad++", "sublime", "cursor", "putty", "winscp", "filezilla", "developer", "sdk", "roblox studio", "jupyter", "anaconda", "java", "dotnet", ".net", "debug" },
            new[] { "Creativity", "photoshop", "illustrator", "premiere", "after effects", "lightroom", "indesign", "audition", "blender", "gimp", "krita", "inkscape", "paint", "obs", "davinci", "resolve", "capcut", "clipchamp", "canva", "figma", "audacity", "fl studio", "ableton", "cubase", "reaper", "studio one", "camera", "photos", "video editor", "sketchup", "autocad", "fusion 360", "affinity", "darktable", "handbrake", "kdenlive", "shotcut", "vegas", "procreate", "magix", "cakewalk", "pixel", "3d" },
            new[] { "Social", "discord", "whatsapp", "telegram", "signal", "messenger", "slack", "teams", "zoom", "skype", "instagram", "tiktok", "facebook", "twitter", "snapchat", "line", "viber", "wechat", "mastodon", "threads", "reddit", "element", "chat" },
            new[] { "Entertainment", "spotify", "netflix", "vlc", "media player", "groove", "itunes", "apple music", "apple tv", "prime video", "disney", "youtube", "twitch", "plex", "kodi", "deezer", "tidal", "soundcloud", "audible", "kindle", "crunchyroll", "hulu", "movies", "music", "potplayer", "foobar", "winamp", "podcast", "radio" },
            new[] { "Productivity", "word", "excel", "powerpoint", "outlook", "onenote", "access", "publisher", "office", "notion", "obsidian", "evernote", "acrobat", "pdf", "calendar", "mail", "notepad", "wordpad", "to do", "todo", "trello", "libreoffice", "onlyoffice", "chrome", "edge", "firefox", "opera", "brave", "vivaldi", "browser", "1password", "bitwarden", "keepass", "dropbox", "onedrive", "drive", "docs", "sheets", "slides", "planner", "copilot", "claude", "chatgpt", "translate", "dictionary", "notes", "zotero" },
            new[] { "Utilities", "calculator", "settings", "control panel", "task manager", "7-zip", "winrar", "winzip", "ccleaner", "everything", "powertoys", "snipping", "screenshot", "sharex", "anydesk", "teamviewer", "uninstall", "driver", "nvidia", "amd", "radeon", "intel", "realtek", "logitech", "razer", "corsair", "armoury", "cpu-z", "gpu-z", "hwmonitor", "crystaldisk", "defender", "security", "backup", "recovery", "disk", "cleanup", "character map", "magnifier", "narrator", "keyboard", "remote desktop", "registry", "event viewer", "services", "system", "tools", "glassdesk", "update", "clock", "weather", "maps", "store", "file explorer", "explorer", "print", "scan", "vpn", "antivirus" },
        };
        static string CategoryOf(DesktopItem a)
        {
            string n = " " + (a.Name ?? "").ToLowerInvariant() + " ";
            string folder = "";
            try { folder = (System.IO.Path.GetDirectoryName(a.Path ?? "") ?? "").ToLowerInvariant(); } catch { }
            if (folder.EndsWith("\\games") || folder.Contains("\\games\\") || folder.Contains("steam")) return "Games";
            if (folder.Contains("development") || folder.Contains("developer")) return "Developer Tools";
            if (folder.EndsWith("windows tools") || folder.EndsWith("system tools") || folder.EndsWith("accessibility") || folder.EndsWith("administrative tools")) return "Utilities";
            foreach (var group in Words)
                for (int i = 1; i < group.Length; i++)
                {
                    string w = group[i];
                    // whole words for short ones ("code" but not "unicode", "line" but not "online")
                    if (w.Length <= 4 ? n.Contains(" " + w + " ") || n.Contains(" " + w + ".") : n.Contains(w)) return group[0];
                }
            return "Other";
        }

        void Filter()
        {
            string q = query.Trim().ToLowerInvariant();
            list = apps.FindAll(a => (cat.Length == 0 || a.Cat == cat) && (q.Length == 0 || a.Name.ToLowerInvariant().Contains(q)));
            if (q.Length > 0)
                list.Sort((a, b) =>
                {
                    bool sa = a.Name.ToLowerInvariant().StartsWith(q), sb2 = b.Name.ToLowerInvariant().StartsWith(q);
                    if (sa != sb2) return sa ? -1 : 1;
                    return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                });
            sel = q.Length > 0 && list.Count > 0 ? 0 : -1;
            scroll = scrollTo = 0; hot = -1;
            Layout();
            Draw();
        }

        // ================================================================ layout
        float HeadH { get { return 56 * k; } }
        float ChipsY { get { return panel.Y + HeadH + 2 * k; } }
        void Layout()
        {
            float pad = 20 * k;
            gridArea = new RectangleF(panel.X + pad * 0.6f, ChipsY + 38 * k, panel.Width - pad * 1.2f, panel.Bottom - (ChipsY + 38 * k) - 10 * k);
            cols = Math.Max(4, (int)(gridArea.Width / (108 * k)));
            cellW = gridArea.Width / cols; cellH = 104 * k;
            iconPx = Math.Min(64 * k, cellW * 0.62f);
            dots = new RectangleF(panel.Right - 20 * k - 28 * k, panel.Y + (HeadH - 28 * k) / 2f + 4 * k, 28 * k, 28 * k);
            chips.Clear();
            using (var b = new Bitmap(1, 1)) using (var g = Graphics.FromImage(b))
            {
                var f = ChipFont; float x = panel.X + 18 * k, h = 26 * k;
                for (int i = -1; i < cats.Count; i++)
                {
                    string t = i < 0 ? Lang.L("All") : Lang.L(cats[i]);
                    float w = g.MeasureString(t, f).Width + 22 * k;
                    chips.Add(new RectangleF(x, ChipsY, w, h));
                    x += w + 6 * k;
                }
                // too wide: make them all a bit narrower
                float over = x - 6 * k - (panel.Right - 18 * k);
                if (over > 0 && chips.Count > 0)
                {
                    float cut = over / chips.Count; float xx = panel.X + 18 * k;
                    for (int i = 0; i < chips.Count; i++) { var r = chips[i]; r.X = xx; r.Width = Math.Max(30 * k, r.Width - cut); chips[i] = r; xx += r.Width + 6 * k; }
                }
            }
        }
        Font ChipFont { get { return Gfx.F(T.FontName, 11.5f * k, FontStyle.Regular); } }
        int Rows { get { return (list.Count + cols - 1) / cols; } }
        float MaxScroll { get { return Math.Max(0, Rows * cellH - gridArea.Height + 8 * k); } }
        RectangleF Cell(int i)
        {
            int r = i / cols, c = i % cols;
            return new RectangleF(gridArea.X + c * cellW, gridArea.Y + 4 * k + r * cellH - scroll, cellW, cellH);
        }

        Bitmap IconFor(DesktopItem a, int px)
        {
            string key = a.Path + "|" + px;
            Bitmap b;
            if (icons.TryGetValue(key, out b)) return b;
            var look = MacUI.Look(app, a.Path, null);
            b = new Bitmap(px, px, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.SmoothingMode = SmoothingMode.AntiAlias;
                float inner = px / 1.125f;
                var r = new RectangleF((px - inner) / 2, (px - inner) / 2 - px * 0.02f, inner, inner);
                if (look != null) MacUI.DrawLook(g, look, true, r);
                else if (a.Icon != null)
                {
                    using (var p = Gfx.Round(r, inner * 0.225f)) using (var lg = new LinearGradientBrush(r, Color.FromArgb(255, 252, 252, 254), Color.FromArgb(255, 226, 228, 234), 90f)) g.FillPath(lg, p);
                    g.DrawImage(a.Icon, RectangleF.Inflate(r, -inner * 0.2f, -inner * 0.2f));
                }
                else DockTiles.Letter(g, r, a.Name ?? "?", null);
            }
            icons[key] = b;
            return b;
        }

        // ================================================================ drawing
        protected override void Paint(Graphics g)
        {
            if (Math.Abs(scroll - scrollTo) > 0.3f)
            {
                float dt = Math.Min(0.05f, (Environment.TickCount - scrollAt) / 1000f); scrollAt = Environment.TickCount;
                scroll += (scrollTo - scroll) * (1f - (float)Math.Pow(0.00002, dt));
            }
            else scroll = scrollTo;
            float rad = Radius;
            bool clear = ClearLook;
            // shadow
            for (int i = 1; i <= 10; i++)
                using (var p = Gfx.Round(new RectangleF(panel.X - i, panel.Y - i + 6 * k, panel.Width + 2 * i, panel.Height + 2 * i), rad + i))
                using (var pen = new Pen(Color.FromArgb(Math.Max(1, 22 - i * 2), 0, 0, 0), 2f)) g.DrawPath(pen, p);
            // the glass: liquid (see-through, the rim bends what's behind), or Windows' blur under it, or the frosted wallpaper
            if (LiquidLook) GlassPaint(g, panel, rad, dark ? 58 : 62);   // a big panel full of names: a bit more tint so they read
            else using (var path = Gfx.Round(panel, rad))
            {
                if (!clear && frosted != null)
                {
                    var st = g.Save(); g.SetClip(path, CombineMode.Intersect);
                    g.DrawImage(frosted, new RectangleF(-(Left - backAt.X), -(Top - backAt.Y), frosted.Width, frosted.Height));
                    g.Restore(st);
                }
                int amount = Math.Max(0, Math.Min(100, S.GlassAmount));
                int ta = clear ? (int)(dark ? 120 - amount * 0.6f : 150 - amount * 0.7f) : (dark ? 150 : 175);
                using (var b = new SolidBrush(dark ? Color.FromArgb(ta, 24, 24, 30) : Color.FromArgb(ta, 250, 250, 252))) g.FillPath(b, path);
            }
            if (LiquidLook) { }
            else if (backPx != null)
            {
                var sr = new RectangleF(panel.X + Left, panel.Y + Top, panel.Width, panel.Height);
                rim.Make(sr, rad, 16 * k, 1.1f, backPx, backArea, 1, dark ? Color.FromArgb(24, 24, 30) : Color.White, clear ? 0.35f : 0.6f, 1f, true, false);
                if (rim.Image != null) g.DrawImageUnscaled(rim.Image, rim.Origin.X - Left, rim.Origin.Y - Top);
            }
            else LiquidSurface.Rim(g, panel, rad, dark, k);

            Color ink = Ink, sub = Sub;
            // ---- the header: a grid sign, the search ("Applications" until you type), the shortcut and the … button
            float hx = panel.X + 22 * k, hy = panel.Y + HeadH / 2f + 4 * k;
            using (var pen = new Pen(sub, 1.6f * k))
            {
                float s = 7 * k, gp = 2.6f * k, x0 = hx, y0 = hy - s - gp / 2;
                for (int i = 0; i < 4; i++) using (var p = Gfx.Round(new RectangleF(x0 + (i % 2) * (s + gp), y0 + (i / 2) * (s + gp), s, s), 1.8f * k)) g.DrawPath(pen, p);
            }
            var titleF = Gfx.F(T.FontName, 20 * k, FontStyle.Regular);
            var tr = new RectangleF(hx + 28 * k, panel.Y + 8 * k, panel.Width - 200 * k, HeadH - 4 * k);
            string shown = query.Length > 0 ? query : Lang.L("Applications");
            using (var b = new SolidBrush(query.Length > 0 ? ink : Color.FromArgb(dark ? 150 : 140, ink))) g.DrawString(shown, titleF, b, tr, new StringFormat(Gfx.Left) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
            if (query.Length > 0 && (Environment.TickCount / 530) % 2 == 0)
            {
                float tw = g.MeasureString(query, titleF, 2000, new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces }).Width;
                using (var pen = new Pen(Blue, 2f * k)) g.DrawLine(pen, tr.X + tw + 4 * k, hy - 11 * k, tr.X + tw + 4 * k, hy + 11 * k);
            }
            var smallF = Gfx.F(T.FontName, 11f * k, FontStyle.Regular);
            using (var b = new SolidBrush(sub)) g.DrawString("Ctrl+Alt+L", smallF, b, new RectangleF(dots.X - 110 * k, dots.Y, 102 * k, dots.Height), new StringFormat(Gfx.Center) { Alignment = StringAlignment.Far });
            Gfx.FillRound(g, hotChip == -3 ? Color.FromArgb(dark ? 60 : 40, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0) : Color.FromArgb(dark ? 30 : 18, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0), dots, dots.Width / 2);
            using (var b = new SolidBrush(ink)) for (int i = -1; i <= 1; i++) g.FillEllipse(b, dots.X + dots.Width / 2 + i * 5.5f * k - 1.6f * k, dots.Y + dots.Height / 2 - 1.6f * k, 3.2f * k, 3.2f * k);
            // a hairline under the header
            using (var pen = new Pen(Color.FromArgb(dark ? 30 : 26, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0), 1f)) g.DrawLine(pen, panel.X + 16 * k, panel.Y + HeadH, panel.Right - 16 * k, panel.Y + HeadH);

            // ---- the category chips
            var cf = ChipFont;
            for (int i = 0; i < chips.Count; i++)
            {
                var r = chips[i];
                string id = i == 0 ? "" : cats[i - 1];
                bool on = cat == id, h = hotChip == i - 1;
                Color fill = on ? (dark ? Color.FromArgb(235, 255, 255, 255) : Color.FromArgb(230, 30, 30, 36)) : Color.FromArgb(h ? (dark ? 46 : 34) : (dark ? 24 : 16), dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0);
                Gfx.FillRound(g, fill, r, r.Height / 2);
                if (!on) using (var p = Gfx.Round(RectangleF.Inflate(r, -0.5f, -0.5f), r.Height / 2 - 0.5f)) using (var pen = new Pen(Color.FromArgb(dark ? 40 : 30, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0), 1f)) g.DrawPath(pen, p);
                using (var b = new SolidBrush(on ? (dark ? Color.FromArgb(24, 24, 28) : Color.White) : ink))
                    g.DrawString(i == 0 ? Lang.L("All") : Lang.L(cats[i - 1]), cf, b, r, new StringFormat(Gfx.Center) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
            }

            // ---- the grid
            var st2 = g.Save();
            g.SetClip(new RectangleF(panel.X, gridArea.Y - 2 * k, panel.Width, gridArea.Height + 4 * k));
            var nameF = Gfx.F(T.FontName, 11.5f * k, FontStyle.Regular);
            var nsf = new StringFormat(Gfx.TopCenterWrap) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip };
            int px = (int)Math.Round(iconPx * 1.125f);
            int first = Math.Max(0, (int)(scroll / cellH) * cols), last = Math.Min(list.Count, first + (int)(gridArea.Height / cellH + 2) * cols);
            for (int i = first; i < last; i++)
            {
                var c = Cell(i);
                if (c.Bottom < gridArea.Y - cellH || c.Y > gridArea.Bottom) continue;
                if (i == hot || i == sel)
                {
                    var hr = new RectangleF(c.X + 6 * k, c.Y + 2 * k, c.Width - 12 * k, c.Height - 4 * k);
                    Gfx.FillRound(g, i == sel ? Color.FromArgb(dark ? 70 : 60, Blue) : Color.FromArgb(dark ? 28 : 18, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0), hr, 14 * k);
                }
                var ir = new RectangleF(c.X + (c.Width - iconPx) / 2f, c.Y + 9 * k, iconPx, iconPx);
                var bmp = IconFor(list[i].Item, px);
                float dim = downIdx == i && hot == i ? 0.62f : 1f;
                if (dim < 1f) using (var ia = new ImageAttributes()) { ia.SetColorMatrix(new ColorMatrix { Matrix00 = dim, Matrix11 = dim, Matrix22 = dim, Matrix33 = 1 }); g.DrawImage(bmp, Rectangle.Round(new RectangleF(ir.X + ir.Width / 2 - px / 2f, ir.Y + ir.Height / 2 - px / 2f, px, px)), 0, 0, px, px, GraphicsUnit.Pixel, ia); }
                else g.DrawImageUnscaled(bmp, (int)Math.Round(ir.X + ir.Width / 2 - px / 2f), (int)Math.Round(ir.Y + ir.Height / 2 - px / 2f));
                var lr = new RectangleF(c.X + 4 * k, ir.Bottom + 7 * k, c.Width - 8 * k, 18 * k);
                using (var b = new SolidBrush(ink)) g.DrawString(DockFanForm.Fit(g, list[i].Name, nameF, lr.Width), nameF, b, lr, nsf);
            }
            g.Restore(st2);
            if (list.Count == 0)
                using (var b = new SolidBrush(sub)) g.DrawString(Lang.L("No apps found"), Gfx.F(T.FontName, 14 * k, FontStyle.Regular), b, gridArea, Gfx.Center);
            // a thin scroll bar while there is more
            if (MaxScroll > 1)
            {
                float vh = gridArea.Height, th = Math.Max(30 * k, vh * vh / (vh + MaxScroll)), ty = gridArea.Y + (vh - th) * (scroll / MaxScroll);
                Gfx.FillRound(g, Color.FromArgb(dark ? 70 : 60, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0), new RectangleF(panel.Right - 9 * k, ty, 4 * k, th), 2 * k);
            }
        }

        // ================================================================ mouse and keys
        int HitCell(Point p)
        {
            if (!gridArea.Contains(p)) return -1;
            for (int i = 0; i < list.Count; i++) { var c = Cell(i); if (c.Contains(p)) return i; }
            return -1;
        }
        int HitChip(Point p)
        {
            if (dots.Contains(p)) return -3;
            for (int i = 0; i < chips.Count; i++) if (chips[i].Contains(p)) return i - 1;
            return -2;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (downIdx >= 0 && (e.Button & MouseButtons.Left) != 0)
            {
                Size ds = SystemInformation.DragSize;
                if (Math.Abs(e.X - downPt.X) > ds.Width * 2 || Math.Abs(e.Y - downPt.Y) > ds.Height * 2) { int i = downIdx; downIdx = -1; DragToDock(i); return; }
            }
            int h = HitCell(e.Location), hc = HitChip(e.Location);
            if (h != hot || hc != hotChip) { hot = h; hotChip = hc; Draw(); }
            Cursor = h >= 0 || hc != -2 ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { downIdx = HitCell(e.Location); downPt = e.Location; if (downIdx >= 0) Draw(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int was = downIdx; downIdx = -1;
            if (e.Button == MouseButtons.Left)
            {
                int c = HitChip(e.Location);
                if (c == -3) { Menu(); return; }
                if (c >= -1) { string id = c < 0 ? "" : cats[c]; cat = cat == id ? "" : id; Filter(); return; }
            }
            int i = HitCell(e.Location);
            if (e.Button == MouseButtons.Right && i >= 0) { CellMenu(i); return; }
            if (e.Button == MouseButtons.Left && i >= 0 && i == was) { Launch(i); return; }
            if (e.Button == MouseButtons.Left && !panel.Contains(e.Location)) CloseAnimated();
            Draw();
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            scrollTo = Math.Max(0, Math.Min(MaxScroll, scrollTo - e.Delta / 120f * cellH * 0.9f));
            scrollAt = Environment.TickCount;
            anim.Start(); Draw();
        }

        void Launch(int i)
        {
            if (i < 0 || i >= list.Count) return;
            string path = list[i].Item.Path;
            Hide(); MacUI.Start(path); Close();
        }

        void KeepInDock(DesktopItem a)
        {
            if (app.Dock == null || app.Dock.IsDisposed) return;
            var it = DockItem.App(a.Path); it.Name = a.Name; app.Dock.AddItem(it, null);
        }

        void CellMenu(int i)
        {
            var a = list[i].Item;
            var m = app.NewMenu();
            m.Items.Add(Lang.L("Open"), null, delegate { Launch(i); });
            m.Items.Add(Lang.L("Keep in the dock"), null, delegate { KeepInDock(a); });
            m.Items.Add(Lang.L("Show in File Explorer"), null, delegate { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + a.Path + "\""); } catch { } CloseAnimated(); });
            keepOpen = true;
            m.Closed += delegate { keepOpen = false; if (!IsDisposed) { Activate(); DockNative.Activate(Handle); } };
            m.Show(Cursor.Position);
        }

        void Menu()
        {
            var m = app.NewMenu();
            m.Items.Add(Lang.L("Launchpad settings…"), null, delegate { CloseAnimated(); app.ShowSettings(SettingsForm.SpotlightPage); });
            m.Items.Add(new ToolStripMenuItem(Lang.L("Windows key opens Launchpad"), null, delegate { S.WinKeyLaunchpad = !S.WinKeyLaunchpad; S.Save(); app.ApplySettings(); }) { Checked = S.WinKeyLaunchpad });
            keepOpen = true;
            m.Closed += delegate { keepOpen = false; if (!IsDisposed) { Activate(); DockNative.Activate(Handle); } };
            m.Show(this, Point.Round(new PointF(dots.Right - 4 * k, dots.Bottom + 4 * k)), ToolStripDropDownDirection.BelowLeft);
        }

        /// <summary>Drag an app out: drop it on the dock to keep it there.</summary>
        void DragToDock(int i)
        {
            if (i < 0 || i >= list.Count) return;
            var a = list[i].Item;
            var data = new DataObject();
            var files = new System.Collections.Specialized.StringCollection(); files.Add(a.Path);
            data.SetFileDropList(files);
            keepOpen = true;
            Hide();
            try { DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Link); } catch (Exception ex) { Program.Log(ex); }
            Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Escape: if (query.Length > 0) { query = ""; Filter(); } else CloseAnimated(); e.Handled = true; break;
                case Keys.Enter: Launch(sel >= 0 ? sel : (list.Count > 0 && query.Length > 0 ? 0 : -1)); e.Handled = true; break;
                case Keys.Back: if (query.Length > 0) { query = query.Substring(0, query.Length - 1); Filter(); } e.Handled = true; break;
                case Keys.Left: Move(-1); e.Handled = true; break;
                case Keys.Right: Move(1); e.Handled = true; break;
                case Keys.Up: Move(-cols); e.Handled = true; break;
                case Keys.Down: Move(cols); e.Handled = true; break;
                case Keys.Tab:
                    {
                        int at = cat.Length == 0 ? -1 : cats.IndexOf(cat);
                        at += e.Shift ? -1 : 1;
                        if (at < -1) at = cats.Count - 1; if (at >= cats.Count) at = -1;
                        cat = at < 0 ? "" : cats[at]; Filter(); e.Handled = true; break;
                    }
            }
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((keyData & Keys.KeyCode) == Keys.Tab || keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down)
            { OnKeyDown(new KeyEventArgs(keyData)); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        new void Move(int by)
        {
            if (list.Count == 0) return;
            sel = Math.Max(0, Math.Min(list.Count - 1, (sel < 0 ? 0 : sel + by)));
            // keep it in view
            var c = Cell(sel);
            if (c.Y < gridArea.Y) scrollTo = Math.Max(0, scrollTo - (gridArea.Y - c.Y));
            else if (c.Bottom > gridArea.Bottom) scrollTo = Math.Min(MaxScroll, scrollTo + (c.Bottom - gridArea.Bottom));
            scrollAt = Environment.TickCount; anim.Start(); Draw();
        }
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (char.IsControl(e.KeyChar)) return;
            query += e.KeyChar; cat = "";
            Filter(); e.Handled = true;
        }

        // ---- screenshots ----
        public void SampleQuery(string q) { query = q; Filter(); }
        public void SampleCategory(string c) { cat = c; Filter(); }
        public void SampleHot(int i) { hot = i; Draw(); }
    }
}
