// GlassDesk - the settings window
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace GlassDesk
{
    internal class SettingsForm : Form
    {
        // paint the whole window (and everything in it) in one go: no flicker or half-drawn rows while scrolling
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; if (Native.IsWindows) cp.ExStyle |= 0x02000000; return cp; }   // WS_EX_COMPOSITED
        }

        readonly App app;
        Palette P;
        float k;
        Panel side, content, host;
        GlassScrollBar bar;
        bool glass;
        readonly List<NavItem> navs = new List<NavItem>();
        int page;
        Font fBody, fSmall, fH1, fSection, fGlyph, fBig;
        Timer perfTimer;
        Label perfRam, perfCpu, perfInfo;
        TimeSpan lastCpu; DateTime lastAt;

        /// <summary>(3.2) The pages, like macOS System Settings: icon, name, icon color, and the group they sit in.</summary>
        static readonly string[][] Pages =
        {
            new[] { "general", "General", "#8E8E93", "0" }, new[] { "appearance", "Appearance", "#3A3A40", "0" }, new[] { "glass", "Glass", "#30A8F0", "0" },
            new[] { "widgets", "Widgets", "#5E5CE6", "1" }, new[] { "organizer", "Organizer", "#FF9F0A", "1" },
            new[] { "dock", "Dock", "#0A84FF", "2" }, new[] { "menubar", "Menu Bar", "#64646E", "2" }, new[] { "spotlight", "Spotlight & Launchpad", "#BF5AF2", "2" }, new[] { "desktop", "Desktop & Windows", "#30B0C7", "2" },
            new[] { "energy", "Energy", "#34C759", "3" }, new[] { "about", "About", "#8E8E93", "3" },
        };
        public const int GeneralPage = 0, AppearancePage = 1, GlassPage = 2, WidgetsPage = 3, OrganizerPage = 4, DockPage = 5, MenuBarPage = 6, SpotlightPage = 7, DesktopPage = 8, EnergyPage = 9, AboutPage = 10;
        const int SearchPage = 99;
        // back and forward, like macOS
        readonly List<int> history = new List<int>(); int historyAt = -1; bool navigating;
        SearchField search; string searchText = "";
        // search: every page is built once, quietly, to learn the names of its settings
        List<string[]> collecting; string collectSection; List<string[]> searchIndex;

        Settings S { get { return app.Settings; } }

        public SettingsForm(App app, int startPage)
        {
            this.app = app; page = startPage;
            Text = "GlassDesk Settings";
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            Icon = app.AppIcon;
            ShowInTaskbar = true;
            perfTimer = new Timer { Interval = 2000 };
            perfTimer.Tick += delegate { UpdatePerf(); };
            Build();
            var moveTimer = new System.Windows.Forms.Timer { Interval = 40 };
            moveTimer.Tick += delegate { moveTimer.Stop(); if (glass) Invalidate(true); };
            Move += delegate { if (glass) { moveTimer.Stop(); moveTimer.Start(); } };
            Load += delegate { Native.ThemeTitleBar(Handle, P.Dark, P.Side, P.Text); Native.SetRoundCorners(Handle); };
            FormClosed += delegate { perfTimer.Stop(); perfTimer.Dispose(); Gfx.ClearFonts(); if (app.Settings.TrimMemory) Native.TrimMemory(); };
        }

        public int CurrentPage { get { return page; } }
        /// <summary>For screenshots: type into the search field.</summary>
        public void SetSearch(string q) { search.Box.Visible = true; search.Box.Text = q; }

        /// <summary>Rebuild colors after the theme or accent changed (deferred so the clicked control is not disposed mid-click).</summary>
        public void RestyleSoon()
        {
            if (IsHandleCreated) BeginInvoke(new Action(delegate { forceRebuild = true; keepScroll = true; Build(); }));
        }

        public void Build()
        {
            SuspendLayout();
            foreach (Control c in Controls) c.Dispose();
            Controls.Clear(); navs.Clear();
            P = Palette.From(app.Theme);
            k = app.DpiScale;
            string ui = Lang.Font(Theme.Pick("Segoe UI", "DejaVu Sans"));
            string semi = Lang.Font(Theme.Pick("Segoe UI Semibold", "Segoe UI", "DejaVu Sans"));
            string glyph = Theme.Pick("Segoe Fluent Icons", "Segoe MDL2 Assets", "");
            fBody = Gfx.SafeFont(ui, 14 * k, FontStyle.Regular);
            fSmall = Gfx.SafeFont(ui, 12.5f * k, FontStyle.Regular);
            fSection = Gfx.SafeFont(semi, 13 * k, FontStyle.Regular);
            fH1 = Gfx.SafeFont(semi, 27 * k, FontStyle.Regular);
            fBig = Gfx.SafeFont(semi, 30 * k, FontStyle.Regular);
            fGlyph = glyph.Length > 0 ? Gfx.SafeFont(glyph, 16 * k, FontStyle.Regular) : null;
            Font = fBody;
            BackColor = P.Bg; ForeColor = P.Text;
            ClientSize = new Size((int)(920 * k), (int)(660 * k));
            MinimumSize = new Size((int)(760 * k), (int)(520 * k));

            glass = !app.Theme.Solid;
            // The page scrolls inside "host". The panel is a scroll-bar's width wider than host so Windows'
            // own white scroll bar is hidden off the edge, and a thin glass bar is drawn on top instead.
            host = new GlassPanel { Dock = DockStyle.Fill, BackColor = glass ? Color.Transparent : P.Bg, Paint2 = PaintBack };
            content = new GlassPanel { AutoScroll = true, BackColor = glass ? Color.Transparent : P.Bg, Paint2 = PaintBack, Location = Point.Empty };
            bar = new GlassScrollBar(content, P, k) { Dock = DockStyle.Right, Width = (int)(12 * k), BackColor = Color.Transparent };
            host.Controls.Add(content); host.Controls.Add(bar); bar.BringToFront();
            host.Resize += delegate { content.Size = new Size(host.ClientSize.Width + SystemInformation.VerticalScrollBarWidth, host.ClientSize.Height); };
            content.Size = new Size(Math.Max(1, ClientSize.Width - (int)(248 * k)) + SystemInformation.VerticalScrollBarWidth, ClientSize.Height);
            side = new GlowPanel(P) { Dock = DockStyle.Left, Width = (int)(248 * k), BackColor = P.Side, Back = glass ? (Action<Graphics, Control>)PaintBack : null };
            Controls.Add(host); Controls.Add(side);

            // search, like macOS: type to find any setting
            search = new SearchField(P, k, Lang.L("Search"), fBody) { Location = new Point((int)(16 * k), (int)(16 * k)), Width = (int)(214 * k), BackColor = Color.Transparent };
            search.Box.Text = searchText;
            if (searchText.Length > 0) search.Box.Visible = true;
            search.Box.TextChanged += delegate
            {
                searchText = search.Box.Text;
                if (searchText.Trim().Length > 0) { forceRebuild = true; ShowPage(SearchPage); }
                else if (page == SearchPage) { forceRebuild = true; navigating = true; ShowPage(historyAt >= 0 ? history[historyAt] : 0); navigating = false; }
            };
            search.Box.KeyDown += (s2, e2) => { if (e2.KeyCode == Keys.Escape) { search.Box.Text = ""; e2.SuppressKeyPress = true; } };
            side.Controls.Add(search);
            // GlassDesk itself at the top, like the account card in macOS
            var head = new Panel { Location = new Point((int)(16 * k), (int)(58 * k)), Size = new Size((int)(214 * k), (int)(58 * k)), BackColor = Color.Transparent, Cursor = Cursors.Hand };
            var logo = new LogoBox(app, k) { Location = new Point((int)(6 * k), (int)(8 * k)), BackColor = Color.Transparent };
            var name = new Label { Text = "GlassDesk", Font = Gfx.SafeFont(semi, 15 * k, FontStyle.Regular), ForeColor = P.Text, AutoSize = true, Location = new Point((int)(50 * k), (int)(9 * k)), BackColor = Color.Transparent };
            var ver = new Label { Text = Lang.L("Version") + " " + App.Version, Font = fSmall, ForeColor = P.Sub, AutoSize = true, Location = new Point((int)(51 * k), (int)(31 * k)), BackColor = Color.Transparent };
            head.Controls.Add(logo); head.Controls.Add(name); head.Controls.Add(ver);
            foreach (Control c in new Control[] { head, logo, name, ver }) c.Click += delegate { ShowPage(AboutPage); };
            side.Controls.Add(head);
            int y = (int)(128 * k);
            for (int i = 0; i < Pages.Length; i++)
            {
                if (i > 0 && Pages[i][3] != Pages[i - 1][3]) y += (int)(14 * k);   // a little gap between groups
                var n = new NavItem(P, k, Pages[i][0], Lang.L(Pages[i][1]), ColorTranslator.FromHtml(Pages[i][2])) { Location = new Point((int)(16 * k), y), Font = fBody, BackColor = Color.Transparent };
                int idx = i;
                n.Click += delegate { if (search.Box.Text.Length > 0) { searchText = ""; search.Box.Text = ""; } ShowPage(idx); };
                navs.Add(n); side.Controls.Add(n);
                y += (int)(36 * k);
                if (i == OrganizerPage)      // (3.6.1) not a page: it opens the marketplace
                {
                    var mk = new NavItem(P, k, "market", Lang.L("Marketplace"), ColorTranslator.FromHtml("#FF375F")) { Location = new Point((int)(16 * k), y), Font = fBody, BackColor = Color.Transparent };
                    mk.Click += delegate { app.OpenMarket(null); }; side.Controls.Add(mk); y += (int)(36 * k);
                }
            }
            ResumeLayout();
            ShowPage(page);
            content.Resize += delegate { if (!rebuilding) { rebuilding = true; ShowPage(page); rebuilding = false; } };
            if (IsHandleCreated) { Native.ThemeTitleBar(Handle, P.Dark, P.Side, P.Text); Refresh(); }
        }
        bool rebuilding;
        int lastWidth;

        public void ShowPage(int i)
        {
            if (content == null) return;
            int w = content.ClientSize.Width;
            if (i == page && w == lastWidth && content.Controls.Count > 0 && !forceRebuild) return;
            forceRebuild = false;
            lastWidth = w;
            page = i;
            for (int n = 0; n < navs.Count; n++) { navs[n].Selected = n == i; navs[n].Invalidate(); }
            if (i != SearchPage && !navigating && (historyAt < 0 || history[historyAt] != i))
            {
                if (historyAt < history.Count - 1) history.RemoveRange(historyAt + 1, history.Count - historyAt - 1);
                history.Add(i); historyAt = history.Count - 1;
            }
            content.SuspendLayout();
            int scroll = content.VerticalScroll.Value;
            foreach (Control c in content.Controls) c.Dispose();
            content.Controls.Clear();
            content.AutoScrollPosition = Point.Empty;
            perfTimer.Stop(); perfRam = null;
            y = (int)(28 * k);
            switch (i)
            {
                case GeneralPage: PageGeneral(); break;
                case AppearancePage: PageAppearance(); break;
                case GlassPage: PageGlass(); break;
                case WidgetsPage: PageWidgets(); break;
                case OrganizerPage: PageOrganizer(); break;
                case DockPage: PageDock(); break;
                case MenuBarPage: PageMenuBar(); break;
                case SpotlightPage: PageSpotlight(); break;
                case DesktopPage: PageDesktop(); break;
                case EnergyPage: PagePerformance(); break;
                case SearchPage: PageSearch(); break;
                default: PageAbout(); break;
            }
            EndCard();
            content.Controls.Add(new Label { Location = new Point(0, y), Size = new Size(1, (int)(24 * k)) }); // bottom spacing
            content.ResumeLayout();
            if (keepScroll) { content.AutoScrollPosition = new Point(0, scroll); keepScroll = false; }
        }
        bool forceRebuild, keepScroll;
        void Refresh(int keep) { forceRebuild = true; keepScroll = true; ShowPage(page); }
        /// <summary>Re-reads the current page (after fences are added or removed elsewhere).</summary>
        public void RefreshPage() { if (IsHandleCreated) BeginInvoke(new Action(delegate { Refresh(0); })); }

        // ------------------------------------------------------------ page builders
        int y; Card card; int rowY;
        int CardWidth { get { return Math.Max((int)(380 * k), (host != null ? host.ClientSize.Width : content.ClientSize.Width) - (int)(64 * k)); } }

        void H1(string title, string sub)
        {
            title = Lang.L(title); sub = Lang.L(sub);
            if (collecting != null) return;
            var hd = new PageHeader(P, k, title, sub, Gfx.SafeFont(fSection.FontFamily.Name, 19 * k, FontStyle.Bold), fBody)
            { Location = new Point((int)(28 * k), y - (int)(8 * k)), Size = new Size(CardWidth, (int)(74 * k)), BackColor = Color.Transparent, CanBack = historyAt > 0, CanForward = historyAt >= 0 && historyAt < history.Count - 1 };
            hd.Back += delegate { if (historyAt > 0) { historyAt--; navigating = true; ShowPage(history[historyAt]); navigating = false; } };
            hd.Forward += delegate { if (historyAt < history.Count - 1) { historyAt++; navigating = true; ShowPage(history[historyAt]); navigating = false; } };
            content.Controls.Add(hd);
            y += hd.Height + (int)(6 * k);
        }

        void Section(string title)
        {
            title = Lang.L(title);
            EndCard();
            y += (int)(12 * k);
            if (collecting != null) collectSection = title;
            content.Controls.Add(new Label { UseMnemonic = false, Text = title, Font = Gfx.SafeFont(fSection.FontFamily.Name, 14 * k, FontStyle.Bold), ForeColor = P.Text, AutoSize = true, Location = new Point((int)(30 * k), y + (int)(2 * k)) });
            y += (int)(28 * k);
            card = new Card(P, k) { Location = new Point((int)(28 * k), y), Width = CardWidth, Height = 10, Alpha = glass ? (P.Dark ? 175 : 190) : 255 };
            if (glass) card.BackColor = Color.Transparent;
            content.Controls.Add(card);
            rowY = 0;
        }

        void EndCard()
        {
            if (card == null) return;
            if (card.Dividers.Count > 0) card.Dividers.RemoveAt(card.Dividers.Count - 1);
            card.Height = Math.Max(rowY, 10);
            y = card.Bottom + (int)(8 * k);
            card = null;
        }

        /// <summary>A full-width block inside the current card (used for the theme gallery).</summary>
        void Block(Control c)
        {
            int pad = (int)(16 * k);
            c.BackColor = Color.Transparent;
            c.Location = new Point(pad, rowY + pad);
            card.Controls.Add(c);
            rowY += c.Height + 2 * pad;
            card.Dividers.Add(rowY);
        }

        /// <summary>When set, the next Row shows a live picture of that widget on its left.</summary>
        string thumbFor;
        Label Row(string title, string sub, Control right)
        {
            title = Lang.L(title); sub = Lang.L(sub);
            if (collecting != null) collecting.Add(new[] { title, sub ?? "", collectSection ?? "" });
            int h = (int)((string.IsNullOrEmpty(sub) ? 56 : 68) * k);
            int pad = (int)(18 * k);
            string tid = thumbFor; thumbFor = null;
            if (tid != null)
            {
                var wv = app.Windows.Find(x => x.Id == tid);
                if (wv != null)
                {
                    h = Math.Max(h, (int)(84 * k));
                    var th = new WidgetThumb(app, wv, (int)(104 * k), (int)(64 * k)) { BackColor = Color.Transparent };
                    th.Location = new Point(pad, rowY + (h - th.Height) / 2);
                    card.Controls.Add(th);
                    pad += th.Width + (int)(14 * k);
                }
            }
            int lpad = pad; pad = (int)(18 * k);
            // two controls side by side: Windows only sizes such a panel later, so its size is worked out here (3.6.1)
            var pair = right as FlowLayoutPanel;
            if (pair != null && pair.AutoSize)
            {
                int tall = 0, wide = 0; foreach (Control c in pair.Controls) tall = Math.Max(tall, c.Height);
                foreach (Control c in pair.Controls) { int up = (tall - c.Height) / 2; c.Margin = new Padding(wide == 0 ? 0 : (int)(10 * k), up, 0, 0); wide += c.Margin.Left + c.Width; }
                pair.AutoSize = false; pair.Size = new Size(wide, tall);
            }
            int rw = right == null ? 0 : right.Width;
            var t = new Label { UseMnemonic = false, Text = title, Font = fBody, ForeColor = P.Text, BackColor = Color.Transparent, AutoSize = false, AutoEllipsis = true,
                Location = new Point(lpad, rowY + (string.IsNullOrEmpty(sub) ? (h - (int)(20 * k)) / 2 : h / 2 - (int)(20 * k))), Size = new Size(card.Width - rw - 2 * pad - lpad, (int)(20 * k)) };
            card.Controls.Add(t);
            Label s = null;
            if (!string.IsNullOrEmpty(sub))
            {
                s = new Label { UseMnemonic = false, Text = sub, Font = fSmall, ForeColor = P.Sub, BackColor = Color.Transparent, AutoSize = false, AutoEllipsis = true,
                    Location = new Point(lpad, rowY + h / 2 + (int)(2 * k)), Size = new Size(card.Width - rw - 2 * pad - lpad, (int)(20 * k)) };
                card.Controls.Add(s);
            }
            if (right != null)
            {
                right.BackColor = Color.Transparent;
                right.Location = new Point(card.Width - pad - rw, rowY + (h - right.Height) / 2);
                card.Controls.Add(right);
            }
            rowY += h;
            card.Dividers.Add(rowY);
            return s;
        }

        ToggleSwitch Toggle(bool value, Action<bool> set)
        {
            var t = new ToggleSwitch(P, k);
            t.SetSilently(value);
            t.CheckedChanged += delegate { set(t.Checked); S.Save(); app.ApplySettings(); };
            return t;
        }

        FlatBtn Button(string text, bool primary, EventHandler click)
        {
            var b = new FlatBtn(P, k, text, primary) { Font = fBody };
            using (var g = CreateGraphics()) b.Width = (int)(g.MeasureString(text, fBody).Width + 34 * k);
            b.Click += click;
            return b;
        }

        // ------------------------------------------------------------ pages
        void SetLanguage(string code)
        {
            S.Language = code; S.Save();
            Lang.Init(code);
            app.ReloadSettings();      // new fonts and texts everywhere
            Build();
        }

        void PageGeneral()
        {
            H1(Lang.L("General"), "How GlassDesk starts and behaves.");
            Section(Lang.L("Language"));
            string cur = "Auto (" + Lang.L("same as Windows") + ")";
            foreach (var l in Lang.Languages) if (l[0] == S.Language) cur = l[1];
            FlatBtn langBtn = null;
            langBtn = Button(cur + "  ▾", false, delegate
            {
                var m = app.NewMenu();
                m.Items.Add("Auto (" + Lang.L("same as Windows") + ")", null, delegate { SetLanguage("auto"); });
                foreach (var l in Lang.Languages) { string code = l[0]; m.Items.Add(l[1], null, delegate { SetLanguage(code); }); }
                m.Show(langBtn, new Point(0, langBtn.Height));
            });
            Row(Lang.L("Language"), Lang.L("The language of menus, Settings and widgets"), langBtn);
            Section(Lang.L("Startup"));
            if (AutoStart.On)
                Row(Lang.L("Start with Windows"), "GlassDesk opens by itself when you sign in", Button(Lang.L("Turn off"), false, delegate { AutoStart.Set(false); Refresh(0); }));
            else
                Row(Lang.L("Start with Windows"), "Recommended: open GlassDesk when you sign in", Button(Lang.L("Turn on"), true, delegate
                {
                    if (!AutoStart.Set(true)) try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true }); } catch { }
                    Refresh(0);
                }));
            Row(Lang.L("Show / hide shortcut"), "Press Ctrl + Alt + G to show or hide every panel", Toggle(S.Hotkey, v => S.Hotkey = v));
            Row(Lang.L("Quick search shortcut"), "Press Ctrl + Alt + F to find anything on your desktop", Toggle(S.SearchHotkey, v => S.SearchHotkey = v));
            Row(Lang.L("Peek shortcut"), "Press Ctrl + Alt + Space to bring your fences and widgets over your apps", Toggle(S.PeekHotkey, v => S.PeekHotkey = v));
            Section(Lang.L("Behavior"));
            Row(Lang.L("Lock positions"), "Stop panels from being moved or resized by accident", Toggle(S.LockPositions, v => S.LockPositions = v));
            Row(Lang.L("Keep behind windows"), "Panels stay on the desktop, underneath your apps", Toggle(S.KeepBehindWindows, v => S.KeepBehindWindows = v));
            Row(Lang.L("Open with a single click"), "Open fence items with one click instead of a double-click", Toggle(S.SingleClickOpen, v => S.SingleClickOpen = v));
        }

        void PageAppearance()
        {
            H1(Lang.L("Appearance"), "Light or dark, your accent color, themes and size.");
            Section(Lang.L("Appearance"));
            Pics(new[] { "Auto", "Light", "Dark" }, new[] { "Auto", "Light", "Dark" }, S.Theme, 3,
                (id, g, r) =>
                {
                    Sketch.Wall(g, r);
                    Action<RectangleF, bool> win = (wr, dk) =>
                    {
                        Gfx.FillRound(g, dk ? Color.FromArgb(240, 30, 30, 36) : Color.FromArgb(245, 250, 250, 252), wr, 5);
                        Gfx.FillRound(g, Color.FromArgb(255, 70, 120, 240), new RectangleF(wr.X + 6, wr.Y + 8, wr.Width * 0.55f, 5), 2);
                        Gfx.FillRound(g, dk ? Color.FromArgb(255, 70, 70, 80) : Color.FromArgb(255, 215, 215, 222), new RectangleF(wr.X + 6, wr.Y + 17, wr.Width * 0.75f, 4), 2);
                        float dx = wr.X + 6; foreach (var c in new[] { Color.FromArgb(255, 255, 95, 87), Color.FromArgb(255, 254, 188, 46), Color.FromArgb(255, 40, 200, 64) }) { using (var b = new SolidBrush(c)) g.FillEllipse(b, dx, wr.Bottom - 9, 5, 5); dx += 8; }
                    };
                    var w0 = new RectangleF(r.X + r.Width * 0.14f, r.Y + r.Height * 0.2f, r.Width * 0.72f, r.Height * 0.66f);
                    if (id == "Auto")
                    {
                        var st = g.Save(); g.SetClip(new RectangleF(r.X, r.Y, r.Width / 2, r.Height)); win(w0, false); g.Restore(st);
                        st = g.Save(); g.SetClip(new RectangleF(r.X + r.Width / 2, r.Y, r.Width / 2, r.Height)); win(w0, true); g.Restore(st);
                    }
                    else win(w0, id == "Dark");
                },
                id => { S.Theme = id; S.Save(); app.ApplySettings(); });
            DesktopPreviewCard();
            Section(Lang.L("Themes"));
            Block(ThemeGallery(Themes.All));

            Section(Lang.L("Windows themes"));
            Block(ThemeGallery(Themes.Windows));

            Section(Lang.L("Color"));

            Color[] colors = { Color.FromArgb(124, 156, 255), Color.FromArgb(0, 120, 212), Color.FromArgb(138, 99, 255), Color.FromArgb(236, 72, 153),
                               Color.FromArgb(255, 122, 69), Color.FromArgb(234, 170, 30), Color.FromArgb(34, 190, 130), Color.FromArgb(20, 176, 196) };
            var sw = new FlowLayoutPanel { AutoSize = false, WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty };
            var all = new List<Swatch>();
            bool matched = false;
            foreach (Color c in colors)
            {
                var s = new Swatch(P, k, c) { Margin = new Padding(0), BackColor = Color.Transparent, Selected = c.ToArgb() == S.Accent.ToArgb() };
                matched |= s.Selected;
                all.Add(s); sw.Controls.Add(s);
                Color cc = c;
                s.Click += delegate { S.Accent = cc; S.Save(); app.ApplySettings(); };
            }
            var custom = new Swatch(P, k, S.Accent) { IsCustom = true, Margin = new Padding(0), BackColor = Color.Transparent, Selected = !matched, Font = fBody };
            custom.Click += delegate
            {
                using (var cd = new ColorDialog { Color = S.Accent, FullOpen = true })
                    if (cd.ShowDialog(this) == DialogResult.OK) { S.Accent = cd.Color; S.Save(); app.ApplySettings(); }
            };
            sw.Controls.Add(custom);
            sw.Size = new Size(custom.Width * (colors.Length + 1), custom.Height);
            Row(Lang.L("Accent color"), "Highlights and bars", sw);
            Row(Lang.L("Match my wallpaper"), "Picks the accent color from your wallpaper, and changes with it", Toggle(S.WallAccent, v => S.WallAccent = v));

            Section(Lang.L("Size"));
            SliderRow(Lang.L("Corner radius"), "{0} px", 0, 28, 2, S.Radius, v => S.Radius = v);
            SliderRow(Lang.L("Panel size"), "{0}%  ·  scales text, icons and widgets", 80, 150, 5, S.UiScale, v => S.UiScale = v);

        }

        /// <summary>The widgets' own glass (desktop widgets and fences), on the Glass page.</summary>
        void WidgetGlassRows()
        {
            string[] styles = { "frosted", "blur", "clear", "transparent", "liquid" };
            var gs = new Segmented(P, k, new[] { Lang.L("Frosted"), Lang.L("Blur"), Lang.L("Clear"), Lang.L("See-through"), Lang.L("Liquid") }, Math.Max(0, Array.IndexOf(styles, S.GlassStyle))) { Font = fSmall };
            gs.SelectionChanged += delegate
            {
                if (styles[gs.SelectedIndex] == "liquid" && !app.ConfirmLiquid()) { gs.SelectedIndex = Math.Max(0, Array.IndexOf(styles, S.GlassStyle)); return; }
                S.GlassStyle = styles[gs.SelectedIndex]; S.Blur = S.GlassOn; S.Save(); app.ApplySettings(); };
            Row(Lang.L("Glass style"), S.GlassStyle == "liquid" ? "Liquid: clear glass that bends the wallpaper at its edges" : Native.AcrylicSupported || !Native.IsWindows ? "Real blurred glass, like the Start menu" : "Frosted needs Windows 10 1803+", gs);
            LiquidRows();
            SliderRow(Lang.L("Glass tint"), "{0}%  ·  lower is clearer glass", 5, 95, 5, S.Opacity, v => S.Opacity = v);
        }

        /// <summary>The wallpaper changer, on the Desktop &amp; Windows page.</summary>
        void WallpaperChanger()
        {
            Section(Lang.L("Wallpaper changer"));
            Row(Lang.L("Change my wallpaper"), "Rotates your desktop background from a folder of pictures", Toggle(S.WallpaperOn, v => S.WallpaperOn = v));
            Row(Lang.L("Folder"), app.Wallpaper != null ? app.Wallpaper.Folder : "", Button(Lang.L("Choose…"), false, delegate
            {
                using (var fb = new FolderBrowserDialog { Description = "Choose a folder of wallpapers" })
                    if (fb.ShowDialog(this) == DialogResult.OK) { S.WallpaperFolder = fb.SelectedPath; S.Save(); if (app.Wallpaper != null) app.Wallpaper.FolderChanged(); Refresh(0); }
            }));
            SliderRow(Lang.L("Change every"), "{0} minutes", 1, 120, 1, S.WallpaperMinutes, v => S.WallpaperMinutes = v);
            Row(Lang.L("Next wallpaper"), "Skip to the next picture now", Button(Lang.L("Next"), false, delegate { if (app.Wallpaper == null || !app.Wallpaper.Next()) MessageBox.Show("No pictures found in that folder (JPG, PNG or BMP).", "GlassDesk"); }));
        }

        /// <summary>One glass look for everything (3.2): the dock, the top bar, the panels and the widgets together.</summary>
        void GlassLookPics()
        {
            var ids = new List<string>(); var names = new List<string>();
            foreach (var o in GlassLooks.All) { ids.Add(o[0]); names.Add(o[1]); }
            Pics(ids.ToArray(), names.ToArray(), S.GlassLook, 5,
                (id, g, r) =>
                {
                    Sketch.Wall(g, r);
                    bool solid = id == "solid", dk = id == "dark" || (solid && P.Dark);
                    Color tint = solid ? (dk ? Color.FromArgb(245, 30, 30, 36) : Color.FromArgb(245, 246, 246, 248)) : id == "liquid" ? Color.FromArgb(45, 255, 255, 255) : id == "dark" ? Color.FromArgb(150, 22, 22, 28) : Color.FromArgb(150, 245, 245, 248);
                    using (var b = new SolidBrush(tint)) g.FillRectangle(b, r.X, r.Y, r.Width, r.Height * 0.09f);
                    var pnl = new RectangleF(r.Right - r.Width * 0.36f, r.Y + r.Height * 0.15f, r.Width * 0.3f, r.Height * 0.42f);
                    Gfx.FillRound(g, tint, pnl, 4);
                    using (var p2 = Gfx.Round(pnl, 4)) using (var pen = new Pen(Color.FromArgb(solid ? 40 : 140, 255, 255, 255))) g.DrawPath(pen, p2);
                    if (id == "leopard")
                    {
                        float sw = r.Width * 0.62f, sx = r.X + (r.Width - sw) / 2, sy = r.Bottom - r.Height * 0.16f;
                        using (var b = new SolidBrush(Color.FromArgb(200, 225, 230, 240))) g.FillPolygon(b, new[] { new PointF(sx + 10, sy), new PointF(sx + sw - 10, sy), new PointF(sx + sw, r.Bottom - 5), new PointF(sx, r.Bottom - 5) });
                        for (int i = 0; i < 5; i++) { var ic = new RectangleF(sx + 10 + i * (sw - 20) / 5f + 2, sy - 12, (sw - 20) / 5f - 4, (sw - 20) / 5f - 4); Gfx.FillRound(g, Color.FromArgb(255, 80 + i * 30, 140, 230 - i * 25), ic, 4); }
                    }
                    else Sketch.Dock(g, r, "bottom", Sketch.Flat(5), null, tint, Color.FromArgb(solid ? 60 : 200, 255, 255, 255), 1f);
                },
                id =>
                {
                    GlassLooks.Apply(S, id, app.Theme.Dark); S.Save(); app.ApplySettings();
                    if (app.Dock != null && !app.Dock.IsDisposed) app.Dock.Kick();
                    if (app.Bar != null) app.Bar.Refresh();
                    Refresh(0);
                });
            Row(Lang.L("The look of everything"), "Changes the dock, the top bar, Control Center, Spotlight, Launchpad and your widgets together", null);
        }

        void BuildSearchIndex()
        {
            if (searchIndex != null) return;
            searchIndex = new List<string[]>();
            var realContent = content; int realY = y; var realCard = card; int realRowY = rowY;
            for (int i = 0; i < Pages.Length; i++)
            {
                collecting = new List<string[]>(); collectSection = "";
                var temp = new Panel { Size = realContent.Size };
                content = temp; y = 0; card = null; rowY = 0;
                try
                {
                    switch (i)
                    {
                        case GeneralPage: PageGeneral(); break; case AppearancePage: PageAppearance(); break; case GlassPage: PageGlass(); break;
                        case WidgetsPage: PageWidgets(); break; case OrganizerPage: PageOrganizer(); break; case DockPage: PageDock(); break;
                        case MenuBarPage: PageMenuBar(); break; case SpotlightPage: PageSpotlight(); break; case DesktopPage: PageDesktop(); break;
                        case EnergyPage: PagePerformance(); break; default: PageAbout(); break;
                    }
                    EndCard();
                }
                catch (Exception ex) { Program.Log(ex); }
                perfTimer.Stop();
                searchIndex.Add(new[] { Lang.L(Pages[i][1]), "", "", i.ToString() });
                foreach (var e in collecting) if (e[0].Trim().Length > 0) searchIndex.Add(new[] { e[0], e[1], e[2], i.ToString() });
                temp.Dispose();
            }
            collecting = null; content = realContent; y = realY; card = realCard; rowY = realRowY;
        }

        /// <summary>Search results: every setting whose name, line or section has what you typed. Click to go there.</summary>
        void PageSearch()
        {
            BuildSearchIndex();
            string q = searchText.Trim().ToLowerInvariant();
            var hd = new PageHeader(P, k, Lang.L("Search"), string.Format(Lang.L("Settings that match \u201C{0}\u201D"), searchText.Trim()), Gfx.SafeFont(fSection.FontFamily.Name, 19 * k, FontStyle.Bold), fBody)
            { Location = new Point((int)(28 * k), y - (int)(8 * k)), Size = new Size(CardWidth, (int)(74 * k)), BackColor = Color.Transparent };
            content.Controls.Add(hd); y += hd.Height + (int)(6 * k);
            int shown = 0, lastPage = -1;
            foreach (var e in searchIndex)
            {
                string all = (e[0] + " " + e[1] + " " + e[2] + " " + Lang.L(Pages[int.Parse(e[3])][1])).ToLowerInvariant();
                if (!all.Contains(q)) continue;
                int pg = int.Parse(e[3]);
                if (pg != lastPage) { Section(Pages[pg][1]); lastPage = pg; }
                string where = e[2].Length > 0 ? e[2] : Lang.L(Pages[pg][1]);
                Row(e[0], where + (e[1].Length > 0 ? "  ·  " + e[1] : ""), Button(Lang.L("Show") + "  \u203A", false, delegate { searchText = ""; search.Box.Text = ""; ShowPage(pg); }));
                if (++shown >= 60) break;
            }
            if (shown == 0) { Section(Lang.L("No results")); Row(Lang.L("Nothing matches"), "Try another word, like dock, glass, battery or Wi-Fi", null); }
        }

        /// <summary>Every theme as a little live preview card. One click applies it.</summary>
        Control ThemeGallery(Themes.Look[] looks)
        {
            int pad = (int)(16 * k), gap = (int)(10 * k);
            int width = CardWidth - 2 * pad;
            int cols = width > (int)(640 * k) ? 5 : width > (int)(470 * k) ? 4 : 3;
            int cw = (width - gap * (cols - 1)) / cols, ch = (int)(cw * 0.66f) + (int)(42 * k);
            var box = new Panel { Size = new Size(width, 0), BackColor = Color.Transparent };
            bool dark = app.Theme.Dark;
            for (int i = 0; i < looks.Length; i++)
            {
                var look = looks[i];
                var c = new LookCard(P, k, look, dark, string.Equals(S.Look, look.Id, StringComparison.OrdinalIgnoreCase))
                { Size = new Size(cw, ch), Location = new Point((i % cols) * (cw + gap), (i / cols) * (ch + gap)), Font = fSmall };
                var tip = new ToolTip(); tip.SetToolTip(c, look.Name + ": " + look.Desc);
                c.Click += delegate
                {
                    Themes.Apply(S, look); S.Save(); app.ApplySettings();
                    BeginInvoke(new Action(delegate { Refresh(0); }));
                };
                box.Controls.Add(c);
            }
            int rows = (looks.Length + cols - 1) / cols;
            box.Height = rows * ch + (rows - 1) * gap;
            return box;
        }

        void SliderRow(string title, string fmt, int min, int max, int step, int value, Action<int> set)
        {
            var sl = new Slider(P, k, min, max, value) { Step = step };
            Label sub = Row(title, string.Format(fmt, value), sl);
            var t = new Timer { Interval = 120 };   // apply after the user pauses dragging (keeps CPU low)
            t.Tick += delegate { t.Stop(); S.Save(); app.ApplySettings(); };
            sl.ValueChanged += delegate { set(sl.Value); sub.Text = string.Format(fmt, sl.Value); t.Stop(); t.Start(); };
            sl.Disposed += delegate { t.Dispose(); };
        }

        /// <summary>A live picture of the desktop, so you see what each setting adds or changes.</summary>
        void DesktopPreviewCard()
        {
            Section(Lang.L("Your desktop"));
            var pv = new DesktopPreview(app, k, card.Width - (int)(32 * k)) { Font = fSmall };
            Block(pv);
            Row(Lang.L("Live preview"), "Updates as you change things — point at a panel to see its name", null);
        }

        /// <summary>The two liquid glass choices, on the Appearance and Widgets pages.</summary>
        void LiquidRows()
        {
            var lk = new Segmented(P, k, new[] { Lang.L("Regular"), Lang.L("Clear") }, S.LiquidKind == "regular" ? 0 : 1) { Font = fSmall };
            lk.SelectionChanged += delegate { S.LiquidKind = lk.SelectedIndex == 0 ? "regular" : "clear"; S.Save(); app.ApplySettings(); };
            Row(Lang.L("Liquid glass type"), "Regular is a little frosted and easy to read; Clear shows the most of your wallpaper", lk);
        }

        /// <summary>(3.4) Widget Studio and the widgets you made.</summary>
        void MyWidgetsSection()
        {
            if (S.DockOn || S.ShowFences) Row(Lang.L("Show only widgets"), "Turns off the dock, the top bar and the fences", Button(Lang.L("Only widgets"), false, delegate { app.OnlyWidgets(); Refresh(0); }));
            Section(Lang.L("Make your own"));
            Row(Lang.L("Widget Studio"), "Drag text, rings and pictures onto a card",
                Button(Lang.L("Open Widget Studio"), true, delegate { app.OpenStudio(null); }));
            Row(Lang.L("Code editor"), "Write a widget and watch it change as you type",
                Button(Lang.L("Open the code editor"), false, delegate { app.OpenCode(null); }));
            foreach (var d in app.MyDesigns())
            {
                string id = d.Id;
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty, Padding = Padding.Empty };
                row.Controls.Add(Button(Lang.L("Edit"), false, delegate { app.OpenStudio(id); }));
                row.Controls.Add(Toggle(app.IsOnDesktop(id), v => app.SetMineShown(id, v)));
                int n = d.Blocks.Count;
                Row(d.Name, (d.IsCode ? Lang.L("Made with code") : string.Format(Lang.L(n == 1 ? "{0} block" : "{0} blocks"), n)) + (d.StoreId.Length > 0 ? "  ·  " + Lang.L("from the marketplace") : d.Imported ? "  ·  " + Lang.L("from someone else") : ""), row);
            }
            Row(Lang.L("Add a share code"), "Paste a code someone sent you", Button(Lang.L("Paste a code…"), false, delegate { app.AddShared(this); Refresh(0); }));
            Row(Lang.L("Add a widget file"), "A .glasswidget file someone shared with you", Button(Lang.L("Import…"), false, delegate
            {
                using (var dlg = new OpenFileDialog { Filter = Lang.L("GlassDesk widget") + " (*.glasswidget)|*.glasswidget" })
                    if (dlg.ShowDialog(this) == DialogResult.OK && app.ImportMine(dlg.FileName) != null) Refresh(0);
            }));
        }

        void PageWidgets()
        {
            H1(Lang.L("Widgets"), "Small widgets that live on your desktop.");
            DesktopPreviewCard();
            MyWidgetsSection();
            Section(Lang.L("Size"));
            Row(Lang.L("Resize any widget"), "Drag its bottom-right corner. Everything inside grows with it.", Button(Lang.L("Reset all sizes"), false, delegate
            {
                S.WidgetZoom.Clear(); S.Save(); app.ApplySettings();
            }));
            Section(Lang.L("Style"));
            string[] looks = { "card", "mac", "glass" }; int sel = -2; foreach (var id in app.AllWidgetIds()) { int i = Array.IndexOf(looks, S.StyleOf(id)); sel = sel == -2 || sel == i ? i : -1; }
            var ws = new Segmented(P, k, new[] { Lang.L("macOS"), Lang.L("Liquid glass"), Lang.L("Glass") }, sel) { Font = fSmall };
            ws.SelectionChanged += delegate { if (ws.SelectedIndex < 0) return; if (ws.SelectedIndex == 1 && !app.ConfirmLiquid()) { Refresh(0); return; } app.SetWidgetStyle(null, looks[ws.SelectedIndex]); };
            Row(Lang.L("Widget style"), sel < 0 ? Lang.L("Mixed — right-click a widget › Style to change just that one") : Lang.L("For all widgets — or right-click one › Style to change just that one"), ws);
            LiquidRows();
            Section(Lang.L("Clock"));
            thumbFor = "clock"; Row(Lang.L("Clock"), "Time, date and a friendly greeting", Toggle(S.ShowClock, v => S.ShowClock = v));
            Row(Lang.L("Show seconds"), "Updates every second (otherwise once a minute)", Toggle(S.ShowSeconds, v => S.ShowSeconds = v));
            if (S.StyleOf("clock") == "glass")      // the macOS card and liquid glass have their own background
            {
                string[] cstyles = { "photo", "mine", "drawn", "off" };
                var cs = new Segmented(P, k, new[] { Lang.L("Photos"), Lang.L("My photos"), Lang.L("Drawn sky"), Lang.L("Off") }, Math.Max(0, Array.IndexOf(cstyles, S.ClockStyle))) { Font = fSmall };
                cs.SelectionChanged += delegate
                {
                    if (cstyles[cs.SelectedIndex] == "mine" && string.IsNullOrEmpty(S.ClockPhotos) && !app.ChooseClockPhotos()) { cs.SelectedIndex = Math.Max(0, Array.IndexOf(cstyles, S.ClockStyle)); return; }
                    S.ClockStyle = cstyles[cs.SelectedIndex]; S.Save(); app.ApplySettings(); Refresh(0);
                };
                Row(Lang.L("Clock background"), S.ClockStyle == "mine" ? "Your own photos — a new one every 30 minutes" : "Changes with the time of day: morning, day, sunset and night", cs);
                Row(Lang.L("My clock photos"), string.IsNullOrEmpty(S.ClockPhotos) ? Lang.L("Pick a folder with your own pictures") : S.ClockPhotos,
                    Button(Lang.L("Choose…"), false, delegate { if (app.ChooseClockPhotos()) Refresh(0); }));
            }
            else Row(Lang.L("Clock background"), "Photos and the drawn sky come with the Glass style", Button(Lang.L("Use Glass for the clock"), false, delegate { app.SetWidgetStyle("clock", "glass"); Refresh(0); }));
            Row(Lang.L("24-hour time"), "Turn off for 12-hour time with AM / PM", Toggle(S.Clock24, v => S.Clock24 = v));
            Section(Lang.L("More widgets"));
            thumbFor = "system"; Row(Lang.L("System monitor"), "CPU, memory, disk and battery", Toggle(S.ShowSystem, v => S.ShowSystem = v));
            Row(Lang.L("System drives"), "Show every internal and USB drive, not just the Windows drive", Toggle(S.AllDrives, v => S.AllDrives = v));
            thumbFor = "calendar"; Row(Lang.L("Calendar"), "Month view — click the arrows to change month", Toggle(S.ShowCalendar, v => S.ShowCalendar = v));
            Row(Lang.L("Online calendar"), S.CalendarFeeds.Count > 0 ? Lang.L("Connected — your events show as dots and the next ones below") : Lang.L("Google, Outlook or iCloud: paste the calendar's private iCal (.ics) link"),
                Button(Lang.L(S.CalendarFeeds.Count > 0 ? "Change…" : "Connect…"), false, delegate { if (app.CalendarW != null) app.CalendarW.ChooseFeed(); Refresh(0); }));
            thumbFor = "notes"; Row(Lang.L("Notes"), "A sticky note — double-click it to write", Toggle(S.ShowNotes, v => S.ShowNotes = v));
            thumbFor = "todo"; Row(Lang.L("To-do list"), "Tick tasks off right on the desktop — double-click to edit the list", Toggle(S.ShowTodo, v => S.ShowTodo = v));
            thumbFor = "day"; Row(Lang.L("Today"), "Rings for how much of the day, week, month and year has passed", Toggle(S.ShowDay, v => S.ShowDay = v));
            thumbFor = "music"; Row(Lang.L("Music"), "The song that's playing — or the last one you listened to", Toggle(S.ShowMusic, v => S.ShowMusic = v));
            thumbFor = "quote"; Row(Lang.L("Quote of the day"), "A new quote every morning — double-click for another", Toggle(S.ShowQuote, v => S.ShowQuote = v));
            thumbFor = "github"; Row(Lang.L("GitHub stats"), "Stars, followers, repos and your last 14 days" + (string.IsNullOrEmpty(S.GitHubUser) ? "" : " — @" + S.GitHubUser), Toggle(S.ShowGitHub, v => S.ShowGitHub = v));
            Row(Lang.L("GitHub username"), "Public data only, no sign-in needed", Button(Lang.L("Change…"), false, delegate { if (app.GitHubW != null) app.GitHubW.ChooseUser(); }));
            thumbFor = "network"; Row(Lang.L("Network meter"), "Live download and upload speed", Toggle(S.ShowNetwork, v => S.ShowNetwork = v));
            thumbFor = "quick"; Row(Lang.L("Quick settings"), "Volume, brightness, Wi-Fi, Bluetooth, dark mode and mute", Toggle(S.ShowQuick, v => S.ShowQuick = v));
            thumbFor = "game"; Row(Lang.L("Game stats"), "Graphics card load, memory and temperature, CPU and PC temperature", Toggle(S.ShowGame, v => S.ShowGame = v));
            thumbFor = "focus"; Row(Lang.L("Focus timer"), "Pomodoro: " + S.FocusMinutes + " min focus, " + S.BreakMinutes + " min break — click the widget to start", Toggle(S.ShowFocus, v => S.ShowFocus = v));

            Section(Lang.L("Countdown"));
            thumbFor = "countdown"; Row(Lang.L("Countdown"), "Days left until a birthday, a trip or the holidays", Toggle(S.ShowCountdown, v => S.ShowCountdown = v));
            Row(string.IsNullOrEmpty(S.CountdownTitle) ? "Event" : S.CountdownTitle, string.IsNullOrEmpty(S.CountdownDate) ? "Not set yet" : S.CountdownDate,
                Button(Lang.L("Change…"), false, delegate { app.CountdownW.Edit(); Refresh(0); }));

            Section(Lang.L("Weather"));
            thumbFor = "weather"; Row(Lang.L("Weather"), "Today and the next days, from Open-Meteo or wttr.in (free, no account)", Toggle(S.ShowWeather, v => S.ShowWeather = v));
            Row(Lang.L("Weather picture"), "A sky that matches the weather (sun, clouds, rain, storm, snow, fog, night) fading into the glass", Toggle(S.WeatherScene, v => S.WeatherScene = v));
            Row(Lang.L("City"), string.IsNullOrEmpty(S.WeatherCity) ? "Not set yet" : (string.IsNullOrEmpty(S.WeatherPlace) ? S.WeatherCity : S.WeatherPlace),
                Button(Lang.L("Change…"), false, delegate { app.WeatherW.ChooseCity(); Refresh(0); }));
            Row(Lang.L("Use °F and mph"), "Turn off for °C and km/h", Toggle(S.WeatherF, v => { S.WeatherF = v; app.WeatherW.UnitsChanged(); }));

            Section(Lang.L("Photo frame"));
            thumbFor = "photos"; Row(Lang.L("Photo frame"), "Shows your pictures one at a time — click the arrow for the next one", Toggle(S.ShowPhotos, v => S.ShowPhotos = v));
            Row(Lang.L("Folder"), app.PhotosW.Folder, Button(Lang.L("Choose…"), false, delegate { app.PhotosW.ChooseFolder(); Refresh(0); }));
            SliderRow(Lang.L("Change photo every"), "{0} minutes", 1, 60, 1, S.PhotoMinutes, v => S.PhotoMinutes = v);

            Section(Lang.L("Layout"));
            Row(Lang.L("Layout for each monitor setup"), "Remembers where everything goes when you dock or undock (" + app.DisplayCount + (app.DisplayCount == 1 ? " monitor" : " monitors") + " now, " + app.SavedLayouts + (app.SavedLayouts == 1 ? " layout" : " layouts") + " saved)", Toggle(S.PerDisplayLayouts, v => S.PerDisplayLayouts = v));
            Row(Lang.L("Group widgets"), "Right-click a widget → Group with, then scroll over it to switch", null);
            Row(Lang.L("Reset widget positions"), "Move all widgets back to the right side of the screen",
                Button(Lang.L("Reset"), false, delegate { app.ResetLayout(false); }));
        }

        void PageOrganizer()
        {
            H1(Lang.L("Organizer"), "Your desktop files, sorted into glass fences automatically.");
            DesktopPreviewCard();
            Section(Lang.L("Desktop fences"));
            Row(Lang.L("Show desktop fences"), "Group desktop items by type", Toggle(S.ShowFences, v => { app.SetFences(v); Refresh(0); }));
            Row(Lang.L("Hide empty fences"), "Only show a fence when it has something in it", Toggle(S.HideEmptyFences, v => S.HideEmptyFences = v));
            Row(Lang.L("Hide Windows desktop icons"), "Recommended: the fences replace the normal icons, so nothing overlaps", Toggle(S.HideDesktopIcons, v => S.HideDesktopIcons = v));
            Row(Lang.L("Stack similar files"), "4 or more files of the same type become one stack — click it to open", Toggle(S.Stacks, v => S.Stacks = v));
            Row(Lang.L("Organize desktop"), "See where every file goes and pick which ones to sort", Button(Lang.L("Preview…"), true, delegate { app.ShowOrganize(); }));

            Section(Lang.L("Your fences"));
            foreach (string id in S.CustomFences.ToArray())
            {
                string fid = id, name;
                if (!S.Titles.TryGetValue(fid, out name)) name = "My fence";
                int count = 0;
                foreach (var kv in S.Pins) if (kv.Value == fid) count++;
                var both = new FlowLayoutPanel { WrapContents = false, AutoSize = true, Margin = Padding.Empty, Padding = Padding.Empty, BackColor = Color.Transparent };
                var rn = Button(Lang.L("Rename"), false, delegate
                {
                    string nn = InputBox.Ask("Rename fence", name, app.Theme);
                    if (nn == null || nn.Trim().Length == 0) return;
                    S.Titles[fid] = nn.Trim(); S.Save(); app.Rebuild(); Refresh(0);
                });
                var del = Button(Lang.L("Delete"), false, delegate { app.DeleteCustomFence(fid); });
                rn.Margin = new Padding(0, 0, (int)(8 * k), 0); del.Margin = Padding.Empty;
                both.Controls.Add(rn); both.Controls.Add(del);
                both.Size = new Size(rn.Width + del.Width + (int)(8 * k), rn.Height);
                both.AutoSize = false;
                Row(name, count == 1 ? "1 item" : count + " items", both);
            }
            Row(Lang.L("New fence"), "Make your own fence, then drag icons into it", Button(Lang.L("New fence…"), true, delegate { app.NewFence(); }));

            Section(Lang.L("Rules"));
            foreach (var rule in S.Rules.ToArray())
            {
                var rr = rule;
                Row(rr[0], "goes to " + app.FenceName(rr[1]), Button(Lang.L("Delete"), false, delegate { S.Rules.Remove(rr); S.Save(); app.Rebuild(); Refresh(0); }));
            }
            Row(Lang.L("Add a rule"), "For example: *.pdf goes to School, Screenshot* goes to Images", Button(Lang.L("Add rule…"), true, delegate { app.AddRule(null); }));

            Section(Lang.L("Smart cleanup"));
            Row(Lang.L("Suggest tidying old files"), "Once a week, if there's a lot to tidy. Nothing moves until you say yes", Toggle(S.SmartCleanup, v => S.SmartCleanup = v));
            Row(Lang.L("Old screenshots"), "Older than 2 weeks → Pictures › Old screenshots", Toggle(S.CleanShots, v => S.CleanShots = v));
            Row(Lang.L("Old installers"), "Setup files in Downloads older than 2 weeks → Downloads › Old installers", Toggle(S.CleanInstallers, v => S.CleanInstallers = v));
            Row(Lang.L("Forgotten desktop files"), "Not opened in 2 months → Desktop › Old desktop files (app shortcuts stay)", Toggle(S.CleanDesktop, v => S.CleanDesktop = v));
            Row(Lang.L("Big old downloads"), "Over 500 MB and a month old → Recycle Bin, only the ones you tick", Toggle(S.CleanBig, v => S.CleanBig = v));
            Row(Lang.L("Look now"), "See what could be tidied. You choose what moves", Button(Lang.L("Review…"), true, delegate { app.ShowCleanup(false); }));
            if (CleanupWatch.CanUndo) Row(Lang.L("Undo last tidy-up"), "Put the files from the last tidy-up back where they were", Button(Lang.L("Undo"), false, delegate { int n = CleanupWatch.Undo(); app.Rebuild(); app.Notify(Lang.L("Undone"), string.Format(Lang.L("{0} files are back where they were."), n), null); Refresh(0); }));

            Section(Lang.L("Find & sort"));
            Row(Lang.L("Quick search"), "Press Ctrl + Alt + F, type a few letters and press Enter to open", Button(Lang.L("Open search"), false, delegate { app.ShowSearch(); }));
            Row(Lang.L("Sort a fence"), "Right-click a fence's title and choose Sort by: name, type, date or size", null);

            Section(Lang.L("Drag & drop"));
            Row(Lang.L("Between fences"), "Drag an icon to another fence to keep it there", null);
            Row(Lang.L("Into a folder"), "Drop an icon on a folder to move it inside (hold Ctrl to copy)", null);
            Row(Lang.L("From / to File Explorer"), "Drag files in from Explorer, or drag icons out to Explorer and other apps", null);
            Row(Lang.L("Recycle Bin"), "Drop an icon on the Recycle Bin to delete it", null);

            Section(Lang.L("Categories"));
            foreach (var c in Organizer.Categories)
            {
                string key = c[0];
                string sub = c[2].Length > 0 ? c[2].Replace(" ", "  ") : (key == "folders" ? "Folders on your desktop" : "Everything that doesn't fit elsewhere");
                Row(c[1], sub, Toggle(S.CategoryOn(key), v => S.Categories[key] = v));
            }

            Section(Lang.L("Folder fences"));
            foreach (string f in S.FolderFences.ToArray())
            {
                string path = f;
                Row(System.IO.Path.GetFileName(path.TrimEnd('\\')) , path, Button(Lang.L("Remove"), false, delegate
                {
                    S.FolderFences.Remove(path); S.Save(); app.Rebuild(); Refresh(0);
                }));
            }
            Row(Lang.L("Add a folder"), "Show any folder (Downloads, a project…) as its own fence", Button(Lang.L("Add folder…"), true, delegate
            {
                using (var fb = new FolderBrowserDialog { Description = "Choose a folder to show as a fence" })
                    if (fb.ShowDialog(this) == DialogResult.OK && !S.FolderFences.Contains(fb.SelectedPath))
                    {
                        S.FolderFences.Add(fb.SelectedPath); S.Save(); app.Rebuild(); Refresh(0);
                    }
            }));

            var caps = GameCaptures.Find();
            caps.RemoveAll(c => S.FolderFences.Contains(c));
            Row(Lang.L("Game screenshots"), caps.Count > 0 ? string.Format(Lang.L("Found {0}: Xbox Game Bar, NVIDIA or Windows screenshot folders"), caps.Count) : Lang.L("Xbox Game Bar, NVIDIA and Windows screenshot folders are already shown, or none were found"),
                Button(Lang.L("Add them"), caps.Count > 0, delegate
                {
                    foreach (var c in caps) if (!S.FolderFences.Contains(c)) S.FolderFences.Add(c);
                    S.Save(); app.Rebuild(); Refresh(0);
                }));

            Section(Lang.L("Layout"));
            Row(Lang.L("Rescan desktop"), "GlassDesk watches for changes, but you can refresh now", Button(Lang.L("Rescan"), false, delegate { app.Rebuild(); }));
            Row(Lang.L("Reset fence layout"), "Put all fences back in a tidy column", Button(Lang.L("Reset"), false, delegate { app.ResetLayout(true); }));
        }

        /// <summary>A row of pictures to choose from (inside its own card).</summary>
        /// <summary>Three made-up app icons for the "Icon colors" pictures.</summary>
        static void SampleIcons(Graphics g, RectangleF r)
        {
            float s = Math.Min(r.Height * 0.5f, r.Width * 0.24f), gap = s * 0.18f, x = r.X + (r.Width - 3 * s - 2 * gap) / 2, y = r.Y + (r.Height - s) / 2;
            Color[][] tiles = { new[] { Color.FromArgb(255, 70, 150, 255), Color.White }, new[] { Color.FromArgb(255, 250, 250, 252), Color.FromArgb(255, 40, 40, 46) }, new[] { Color.FromArgb(255, 255, 150, 40), Color.White } };
            for (int i = 0; i < 3; i++)
            {
                var t = new RectangleF(x + i * (s + gap), y, s, s);
                Gfx.FillRound(g, tiles[i][0], t, s * 0.23f);
                using (var b = new SolidBrush(tiles[i][1]))
                {
                    if (i == 0) g.FillEllipse(b, t.X + s * 0.28f, t.Y + s * 0.28f, s * 0.44f, s * 0.44f);
                    else if (i == 1) { using (var p = new Pen(tiles[i][1], s * 0.08f)) { g.DrawEllipse(p, t.X + s * 0.25f, t.Y + s * 0.22f, s * 0.36f, s * 0.36f); g.DrawLine(p, t.X + s * 0.56f, t.Y + s * 0.53f, t.X + s * 0.76f, t.Y + s * 0.74f); } }
                    else g.FillPolygon(b, new[] { new PointF(t.X + s * 0.5f, t.Y + s * 0.2f), new PointF(t.X + s * 0.78f, t.Y + s * 0.76f), new PointF(t.X + s * 0.22f, t.Y + s * 0.76f) });
                }
            }
        }

        void Pics(string[] ids, string[] names, string current, int perRow, Action<string, Graphics, RectangleF> draw, Action<string> picked)
        {
            var opts = new List<PicChoice.Option>();
            for (int i = 0; i < ids.Length; i++) { string id = ids[i]; opts.Add(new PicChoice.Option { Id = id, Label = Lang.L(names[i]), Draw = (g, r) => draw(id, g, r) }); }
            var pc = new PicChoice(P, k, card.Width - (int)(32 * k), opts, current, perRow);
            pc.Picked += id => picked(id);
            Block(pc);
        }

        /// <summary>Three pictures at the top of the Dock page that show how to use it.</summary>
        void HowTo()
        {
            Section(Lang.L("How to use the dock"));
            var tips = new List<PicChoice.Option>
            {
                new PicChoice.Option { Id = "a", Label = Lang.L("Drag apps or files onto it"), Draw = (g, r) => { Sketch.Wall(g, r); Sketch.Dock(g, r, "bottom", Sketch.Flat(4), null, Color.FromArgb(150, 255, 255, 255), Color.FromArgb(200, 255, 255, 255), 1f); Gfx.FillRound(g, Color.FromArgb(255, 255, 196, 60), new RectangleF(r.X + r.Width * 0.62f, r.Y + r.Height * 0.15f, r.Height * 0.22f, r.Height * 0.22f), 4); Sketch.Arrow(g, new PointF(r.X + r.Width * 0.66f, r.Y + r.Height * 0.4f), new PointF(r.X + r.Width * 0.58f, r.Bottom - r.Height * 0.22f), Color.White); } },
                new PicChoice.Option { Id = "b", Label = Lang.L("Point at an app: see its windows"), Draw = (g, r) => { Sketch.Wall(g, r); Sketch.Dock(g, r, "bottom", new[] { 1f, 1.5f, 1f, 1f }, null, Color.FromArgb(150, 255, 255, 255), Color.FromArgb(200, 255, 255, 255), 1f); var pv = new RectangleF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.1f, r.Width * 0.5f, r.Height * 0.42f); Gfx.FillRound(g, Color.FromArgb(200, 30, 32, 40), pv, 6); Sketch.Window(g, RectangleF.Inflate(pv, -6, -6)); } },
                new PicChoice.Option { Id = "c", Label = Lang.L("Right-click for options"), Draw = (g, r) => { Sketch.Wall(g, r); Sketch.Dock(g, r, "bottom", Sketch.Flat(4), null, Color.FromArgb(150, 255, 255, 255), Color.FromArgb(200, 255, 255, 255), 1f); var mr = new RectangleF(r.X + r.Width * 0.4f, r.Y + r.Height * 0.08f, r.Width * 0.38f, r.Height * 0.55f); Gfx.FillRound(g, Color.FromArgb(240, 250, 250, 252), mr, 5); for (int i = 0; i < 4; i++) using (var b = new SolidBrush(Color.FromArgb(160, 60, 60, 70))) g.FillRectangle(b, mr.X + 7, mr.Y + 8 + i * mr.Height * 0.22f, mr.Width * (i == 1 ? 0.5f : 0.7f), 3); } },
                new PicChoice.Option { Id = "d", Label = Lang.L("Something wrong? Ctrl + Alt + X"), Draw = (g, r) => { using (var lg = new System.Drawing.Drawing2D.LinearGradientBrush(r, Color.FromArgb(255, 40, 44, 60), Color.FromArgb(255, 20, 22, 30), 90f)) g.FillRectangle(lg, r); var f = Gfx.F("Segoe UI", r.Height * 0.16f, FontStyle.Bold); string[] keys = { "Ctrl", "Alt", "X" }; float kw = r.Width * 0.24f, x = r.X + (r.Width - 3 * kw - 2 * 6) / 2; foreach (var key in keys) { var kr = new RectangleF(x, r.Y + r.Height * 0.3f, kw, r.Height * 0.4f); Gfx.FillRound(g, Color.FromArgb(255, 70, 76, 100), kr, 6); using (var b = new SolidBrush(Color.White)) g.DrawString(key, f, b, kr, Gfx.Center); x += kw + 6; } } },
            };
            var pc = new PicChoice(P, k, card.Width - (int)(32 * k), tips, "", 2) { Cursor = Cursors.Default };
            Block(pc);
        }

        void PageDock()
        {
            H1(Lang.L("Dock"), "Your apps, open windows, fences and widgets.");
            var dock = app.Dock != null && !app.Dock.IsDisposed ? app.Dock : null;
            Section(Lang.L("Dock"));
            Row(Lang.L("Show the dock"), "Turn it off any time. Fences in the dock go back to the desktop", Toggle(S.DockOn, v => { S.DockOn = v; S.DockAsked = true; app.ApplyDock(); }));
            HowTo();
            Section(Lang.L("Position on screen"));
            Pics(new[] { "left", "bottom", "right" }, new[] { "Left", "Bottom", "Right" }, S.DockEdge, 3,
                (id, g, r) => { Sketch.Wall(g, r); Sketch.Dock(g, r, id, Sketch.Flat(4), null, Color.FromArgb(150, 255, 255, 255), Color.FromArgb(200, 255, 255, 255), 1f); },
                id => { S.DockEdge = id; S.Save(); app.ApplySettings(); });
            Section(Lang.L("When to show it"));
            Pics(new[] { "always", "smart", "auto" }, new[] { "Always", "Smart: hides for windows", "Hidden until the edge" }, S.DockShow, 3,
                (id, g, r) =>
                {
                    Sketch.Wall(g, r);
                    if (id != "auto") Sketch.Window(g, new RectangleF(r.X + r.Width * 0.12f, r.Y + r.Height * 0.1f, r.Width * 0.76f, id == "smart" ? r.Height * 0.86f : r.Height * 0.52f));
                    if (id == "always") Sketch.Dock(g, r, "bottom", Sketch.Flat(5), null, Color.FromArgb(150, 255, 255, 255), Color.FromArgb(200, 255, 255, 255), 1f);
                    else Sketch.Dock(g, r, "bottom", Sketch.Flat(5), null, Color.FromArgb(150, 255, 255, 255), Color.FromArgb(200, 255, 255, 255), 0.25f);
                    if (id == "auto") Sketch.Arrow(g, new PointF(r.X + r.Width / 2, r.Y + r.Height * 0.35f), new PointF(r.X + r.Width / 2, r.Bottom - 6), Color.White);
                },
                id => { S.DockShow = id; S.Save(); app.ApplySettings(); Refresh(0); });
            if (S.DockShow == "always") Row(Lang.L("Keep its space free"), "Maximized windows stop above the dock instead of going under it", Toggle(S.DockReserve, v => S.DockReserve = v));


            Section(Lang.L("Windows taskbar"));
            Pics(new[] { "autohide", "hide", "keep" }, new[] { "Auto-hide", "Hide", "Keep" }, S.DockTaskbar, 3,
                (id, g, r) =>
                {
                    Sketch.Wall(g, r);
                    var tbr = new RectangleF(r.X, r.Bottom - r.Height * 0.14f, r.Width, r.Height * 0.14f);
                    if (id == "keep") { using (var b = new SolidBrush(Color.FromArgb(230, 30, 32, 40))) g.FillRectangle(b, tbr); Sketch.Dock(g, new RectangleF(r.X, r.Y, r.Width, r.Height - tbr.Height), "bottom", Sketch.Flat(4), null, Color.FromArgb(150, 255, 255, 255), Color.FromArgb(200, 255, 255, 255), 1f); }
                    else { if (id == "autohide") using (var b = new SolidBrush(Color.FromArgb(70, 30, 32, 40))) g.FillRectangle(b, tbr.X, r.Bottom - 3, tbr.Width, 3); Sketch.Dock(g, r, "bottom", Sketch.Flat(4), null, Color.FromArgb(150, 255, 255, 255), Color.FromArgb(200, 255, 255, 255), 1f); }
                },
                id => { S.DockTaskbar = id; S.Save(); app.ApplyTaskbar(); app.ApplySettings(); });
            Row(Lang.L("Ctrl + Alt + X always brings the taskbar back"), "", null);

            Section(Lang.L("Docks"));
            var dk = app.Dock != null && !app.Dock.IsDisposed ? app.Dock : null;
            if (dk != null)
            {
                FlatBtn envBtn = null;
                envBtn = Button(S.DockEnv + "  \u25BE", false, delegate
                {
                    var m = app.NewMenu();
                    foreach (var n in dk.Envs()) { string nn = n; m.Items.Add(new ToolStripMenuItem(n, null, delegate { dk.ShowEnv(nn); Refresh(0); }) { Checked = n == S.DockEnv }); }
                    m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(Lang.L("New dock…"), null, delegate { dk.NewEnv(); Refresh(0); });
                    m.Items.Add(Lang.L("Rename this dock…"), null, delegate { dk.RenameEnv(); Refresh(0); });
                    if (dk.Envs().Count > 1) m.Items.Add(Lang.L("Delete this dock"), null, delegate { dk.DeleteEnv(); Refresh(0); });
                    m.Show(envBtn, new Point(0, envBtn.Height));
                });
                Row(Lang.L("Docks for each moment"), "Work, Study, Games… each with its own apps. Scroll on the dock to switch", envBtn);
                Row(Lang.L("Backup"), "Save your docks to a file, or load them on another PC", Button(Lang.L("Export…"), false, delegate { dk.Export(); }));
                Row(Lang.L("Load a backup"), "", Button(Lang.L("Import…"), false, delegate { dk.Import(); Refresh(0); }));
            }

            Section(Lang.L("Look"));
            var lookIds = new List<string>(); var lookNames = new List<string>();
            foreach (var l in DockWindow.Looks) { lookIds.Add(l[0]); lookNames.Add(l[1]); }
            string lookNow = S.DockLook == "glass" || S.DockLook == "aurora" || S.DockLook == "midnight" ? "frosted" : S.DockLook == "dark" || S.DockLook == "light" || S.DockLook == "frosted" ? S.DockLook : "liquid";
            Pics(lookIds.ToArray(), lookNames.ToArray(), lookNow, 4,
                (id, g, r) =>
                {
                    Sketch.Wall(g, r);
                    Color bar = id == "dark" ? Color.FromArgb(200, 24, 26, 34) : id == "light" ? Color.FromArgb(210, 248, 248, 250) : id == "liquid" ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(120, 255, 255, 255);
                    Sketch.Dock(g, r, "bottom", Sketch.Flat(4), null, bar, Color.FromArgb(160, 255, 255, 255), 1f);
                },
                id => { S.DockLook = id; S.Save(); app.ApplySettings(); Refresh(0); });
            SliderRow(Lang.L("Glass tint"), "{0}%  \u00B7  lower is clearer", 0, 100, 5, S.DockOpacity, v => S.DockOpacity = v);
            SliderRow(Lang.L("Corners"), "{0} px", 0, 40, 2, S.DockRadius, v => S.DockRadius = v);
            SliderRow(Lang.L("Dock size"), "{0} px", 32, 96, 4, S.DockIcon, v => S.DockIcon = v);
            SliderRow(Lang.L("Apps"), "{0}%  \u00B7  " + Lang.L("of the dock size"), 40, 100, 5, S.DockAppSize, v => S.DockAppSize = v);
            SliderRow(Lang.L("Start button"), "{0}%", 40, 100, 5, S.DockStartSize, v => S.DockStartSize = v);
            SliderRow(Lang.L("Widgets"), "{0}%", 40, 100, 5, S.DockWidgetSize, v => S.DockWidgetSize = v);
            Row(Lang.L("Hover effect"), "Magnify: icons grow near the mouse", null);
            Pics(new[] { "magnify", "grow", "bounce", "none" }, new[] { "Magnify", "Grow", "Bounce", "None" }, S.DockEffect, 4,
                (id, g, r) =>
                {
                    Sketch.Wall(g, r);
                    float[] sc = id == "magnify" ? new[] { 1f, 1.3f, 1.7f, 1.3f, 1f } : id == "grow" ? new[] { 1f, 1f, 1.7f, 1f, 1f } : Sketch.Flat(5);
                    float[] up = id == "bounce" ? new[] { 0f, 0f, 0.8f, 0f, 0f } : null;
                    Sketch.Dock(g, r, "bottom", sc, up, Color.FromArgb(150, 255, 255, 255), Color.FromArgb(200, 255, 255, 255), 1f);
                },
                id => { S.DockEffect = id; S.Save(); app.ApplySettings(); });
            SliderRow(Lang.L("Magnification"), "{0}%", 100, 250, 10, S.DockMag, v => S.DockMag = v);
            Row(Lang.L("Mac-style icons"), "Every app icon on the same rounded tile", Toggle(S.DockTiles, v => S.DockTiles = v));
            Row(Lang.L("Dock color"), "The color of the dock's glass. Automatic follows light and dark mode", Button(Lang.L("Pick a color…"), false, delegate
            {
                using (var d = new ColorDialog { Color = S.DockColor.Length > 0 ? IconLook.Parse(S.DockColor) : Color.FromArgb(28, 28, 32), FullOpen = true })
                    if (d.ShowDialog() == DialogResult.OK) { if (app.Dock != null && !app.Dock.IsDisposed) app.Dock.SetDockColor(IconLook.Hex(d.Color)); else { S.DockColor = IconLook.Hex(d.Color); S.Save(); } Refresh(0); }
            }));
            {
                var ids = new List<string> { "" }; var names = new List<string> { "Automatic" };
                foreach (var c in DockWindow.DockColors) { ids.Add(c[0]); names.Add(c[1]); }
                Pics(ids.ToArray(), names.ToArray(), S.DockColor.ToUpperInvariant(), 7,
                    (id, g, r) =>
                    {
                        if (id.Length == 0) { using (var lg = new System.Drawing.Drawing2D.LinearGradientBrush(r, Color.FromArgb(250, 250, 252), Color.FromArgb(28, 28, 32), 45f)) g.FillRectangle(lg, r); }
                        else using (var b = new SolidBrush(IconLook.Parse(id))) g.FillRectangle(b, r);
                    },
                    id => { if (app.Dock != null && !app.Dock.IsDisposed) app.Dock.SetDockColor(id); else { S.DockColor = id; S.Save(); } Refresh(0); });
            }
            Row(Lang.L("Icon colors"), "Like macOS: dark icons, clear glass icons, or every icon in one color", null);
            var styleIds = new List<string>(); var styleNames = new List<string>();
            foreach (var o in IconLook.Styles) { styleIds.Add(o[0]); styleNames.Add(o[1]); }
            Pics(styleIds.ToArray(), styleNames.ToArray(), S.DockIconStyle, 4,
                (id, g, r) =>
                {
                    Sketch.Wall(g, r);
                    using (var bmp = new Bitmap(Math.Max(1, (int)r.Width), Math.Max(1, (int)r.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    {
                        using (var bg = Graphics.FromImage(bmp)) { Gfx.Setup(bg); SampleIcons(bg, new RectangleF(0, 0, r.Width, r.Height)); }
                        IconLook.Apply(bmp, id, IconLook.Parse(S.DockIconTint), true);
                        g.DrawImage(bmp, r.X, r.Y, r.Width, r.Height);
                    }
                },
                id => { if (app.Dock != null && !app.Dock.IsDisposed) app.Dock.SetIconStyle(id, null); else { S.DockIconStyle = id; S.Save(); } Refresh(0); });
            Section(Lang.L("Windows and stacks"));
            Row(Lang.L("Minimize windows into the dock"), "Like macOS: a minimized window waits next to the Recycle Bin as a small live picture. Click it to bring it back", Toggle(S.DockMinimized, v => { S.DockMinimized = v; if (app.Dock != null && !app.Dock.IsDisposed) { app.Dock.Relayout(); app.Dock.Kick(); } }));
            {
                string[] vIds = { "fan", "grid" };
                var vs = new Segmented(P, k, new[] { Lang.L("Fan"), Lang.L("Grid") }, S.DockStackView == "grid" ? 1 : 0) { Font = fSmall };
                vs.SelectionChanged += delegate { S.DockStackView = vIds[vs.SelectedIndex]; S.Save(); };
                Row(Lang.L("Folders and fences open as"), "Fan: the files rise above the dock in an arc, like macOS. Grid: all of them in a glass panel", vs);
            }
            if (S.DockIconStyle == "tinted")
            {
                var tintIds = new List<string>(); var tintNames = new List<string>();
                foreach (var c in IconLook.Tints) { tintIds.Add(c[0]); tintNames.Add(c[1]); }
                string cur = S.DockIconTint.ToUpperInvariant();
                Pics(tintIds.ToArray(), tintNames.ToArray(), tintIds.Contains(cur) ? cur : "", 8,
                    (id, g, r) => { using (var b = new SolidBrush(IconLook.Parse(id))) g.FillRectangle(b, r); },
                    id => { if (app.Dock != null && !app.Dock.IsDisposed) app.Dock.SetIconStyle("tinted", id); else { S.DockIconTint = id; S.Save(); } Refresh(0); });
                Row(Lang.L("Your own color"), S.DockIconTint, Button(Lang.L("Pick a color…"), false, delegate
                {
                    using (var d = new ColorDialog { Color = IconLook.Parse(S.DockIconTint), FullOpen = true })
                        if (d.ShowDialog() == DialogResult.OK) { if (app.Dock != null && !app.Dock.IsDisposed) app.Dock.SetIconStyle("tinted", IconLook.Hex(d.Color)); else { S.DockIconTint = IconLook.Hex(d.Color); S.Save(); } Refresh(0); }
                }));
            }
            Row(Lang.L("Light mode when the PC is busy"), string.Format(Lang.L("When the CPU is at {0}% or more and memory at {1}% or more for a few seconds"), S.DockLiteCpu, S.DockLiteRam), Toggle(S.DockLiteBusy, v => S.DockLiteBusy = v));
            if (S.DockLiteBusy)
            {
                SliderRow(Lang.L("Busy: CPU"), "{0}%", 10, 90, 5, S.DockLiteCpu, v => S.DockLiteCpu = v);
                SliderRow(Lang.L("Busy: memory"), "{0}%", 20, 95, 5, S.DockLiteRam, v => S.DockLiteRam = v);
            }
            Row(Lang.L("Good to know"), "Keys and tricks for the dock, the top bar and Spotlight", Button(Lang.L("Open"), false, delegate { GoodToKnowForm.Show(app); }));
            Row(Lang.L("Light mode for games and full screen"), "When a game or a full screen video is in front: no glass, no blur and no animations, so the game gets the whole PC. The top bar hides in full screen", Toggle(S.DockLiteGames, v => S.DockLiteGames = v));
            if (app.Dock != null && !app.Dock.IsDisposed)
            {
                var dk2 = app.Dock; string curName = "";
                foreach (var p in dk2.Packs()) if (p[0] == S.DockIconPack) curName = p[1];
                FlatBtn packBtn = null;
                packBtn = Button(curName + "  \u25BE", false, delegate
                {
                    var m = app.NewMenu();
                    foreach (var p in dk2.Packs()) { string id = p[0]; m.Items.Add(new ToolStripMenuItem(p[1], null, delegate { dk2.SetPack(id); Refresh(0); }) { Checked = S.DockIconPack == id }); }
                    m.Show(packBtn, new Point(0, packBtn.Height));
                });
                Row(Lang.L("Icon pack in use"), "Each folder in GlassDesk's icons folder is a pack (put your own there too)", packBtn);
            }
            Row(Lang.L("Icon pack"), string.IsNullOrEmpty(S.DockIconFolder) ? Lang.L("A folder of PNG icons named like your apps (chrome.png, spotify.png…)") : S.DockIconFolder, Button(string.IsNullOrEmpty(S.DockIconFolder) ? Lang.L("Choose…") : Lang.L("Change…"), false, delegate
            {
                using (var d = new FolderBrowserDialog { Description = Lang.L("A folder of PNG icons named like your apps") })
                    if (d.ShowDialog() == DialogResult.OK) { S.DockIconFolder = d.SelectedPath; S.Save(); if (app.Dock != null) app.Dock.ReloadIcons(); Refresh(0); }
            }));
            if (!string.IsNullOrEmpty(S.DockIconFolder)) Row(Lang.L("Stop using the icon pack"), "", Button(Lang.L("Remove"), false, delegate { S.DockIconFolder = ""; S.Save(); if (app.Dock != null) app.Dock.ReloadIcons(); Refresh(0); }));

            Section(Lang.L("Apps and windows"));
            Row(Lang.L("Show open apps"), "Apps that are open but not in the dock appear after yours", Toggle(S.DockRunning, v => S.DockRunning = v));
            Row(Lang.L("Live window previews"), "Point at an open app to see its windows; click one to switch, Esc to close", Toggle(S.DockPreviews, v => S.DockPreviews = v));
            Row(Lang.L("Names"), "Show an app's name when you point at it", Toggle(S.DockLabels, v => S.DockLabels = v));
            Row(Lang.L("Dots under open apps"), "One dot per window; a colored bar for the app in front", Toggle(S.DockDots, v => S.DockDots = v));
            Row(Lang.L("Lock the dock"), "Stop icons from being moved or removed by accident", Toggle(S.DockLocked, v => S.DockLocked = v));

            Section(Lang.L("What's in the dock"));
            if (dock == null) Row(Lang.L("Turn the dock on to choose what's in it"), "", null);
            else
            {
                Row(Lang.L("Taskbar apps"), "Put the apps pinned to your Windows taskbar in the dock", Button(Lang.L("Add them"), false, delegate { dock.ImportTaskbarPins(); Refresh(0); }));
                Row(Lang.L("Apps"), "Or drag a program or shortcut from File Explorer onto the dock", Button(Lang.L("Add an app\u2026"), false, delegate { dock.AddAppDialog(); Refresh(0); }));
                Row(Lang.L("Folders"), "Click a folder in the dock to see its newest files", Button(Lang.L("Add a folder\u2026"), false, delegate { dock.AddFolderDialog(); Refresh(0); }));
                int nf = S.DockFences.Count;
                FlatBtn fenceBtn = null;
                fenceBtn = Button(Lang.L("Add a fence\u2026"), false, delegate
                {
                    var m = app.NewMenu();
                    foreach (var f in app.AllFences()) { if (dock.HasFence(f.Id)) continue; var ff = f; m.Items.Add(f.Caption, null, delegate { dock.AddFence(ff.Id, null); Refresh(0); }); }
                    if (m.Items.Count == 0) m.Items.Add(new ToolStripMenuItem(Lang.L("Every fence is in the dock")) { Enabled = false });
                    m.Show(fenceBtn, new Point(0, fenceBtn.Height));
                });
                Row(Lang.L("Fences"), (nf == 0 ? Lang.L("None yet") : nf == 1 ? Lang.L("1 fence in the dock") : string.Format(Lang.L("{0} fences in the dock"), nf)) + "  \u00B7  " + Lang.L("or drag a fence by its title onto the dock"), fenceBtn);
                foreach (var w in DockItem.Widgets)
                {
                    string id = w[0];
                    bool has = dock.Items.Exists(x => x.Kind == DockKind.Widget && x.Path == id);
                    Row(Lang.L(w[1]), Lang.L("Widget in the dock"), Toggle(has, v => { if (v) dock.AddWidget(id, null); else { var it = dock.Items.Find(x => x.Kind == DockKind.Widget && x.Path == id); if (it != null) dock.RemoveItem(it, false); } }));
                }
                Row(Lang.L("Start over"), "Put back the first dock: Start, your apps, two widgets, Downloads and the Recycle Bin", Button(Lang.L("Reset dock"), false, delegate
                {
                    if (MessageBox.Show(Lang.L("Reset the dock to how it started? Fences in the dock go back to the desktop."), "GlassDesk", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) { dock.ResetItems(); Refresh(0); }
                }));
            }

            Section(Lang.L("If something goes wrong"));
            Row(Lang.L("Rescue key: Ctrl + Alt + X"), "Turns the dock off, brings the Windows taskbar back and puts every fence and widget back on the screen", Button(Lang.L("Rescue now"), false, delegate { app.Rescue(); Refresh(0); }));
        }

        void PageSpotlight()
        {
            H1(Lang.L("Spotlight & Launchpad"), "Find anything, see all your apps, and every open window at once.");
            Section(Lang.L("Spotlight"));
            Row(Lang.L("Spotlight search"), string.IsNullOrEmpty(app.SpotlightKey) ? "Find apps, files, settings and more" : string.Format(Lang.L("Press {0} to find apps, files, settings and more"), app.SpotlightKey), Toggle(S.SpotlightOn, v => S.SpotlightOn = v));
            Row(Lang.L("Open Spotlight now"), "", Button(Lang.L("Open"), false, delegate { app.ShowSpotlight(); }));
            Section(Lang.L("Launchpad"));
            Row(Lang.L("Launchpad"), "All your apps on one glass screen. Ctrl + Alt + L, or click Start in the dock (right-click it for the Windows Start menu)", Toggle(S.LaunchpadOn, v => S.LaunchpadOn = v));
            Row(Lang.L("Open Launchpad now"), "", Button(Lang.L("Open"), false, delegate { app.ShowLaunchpad(); }));
            Row(Lang.L("Windows key opens Launchpad"), "Instead of the Start menu. The Start menu is still in the dock: right-click Start", Toggle(S.WinKeyLaunchpad, v => S.WinKeyLaunchpad = v));
            Section(Lang.L("Mission Control and panels"));
            Row(Lang.L("Mission Control"), "Every open window side by side. Ctrl + Alt + ↑, or a hot corner", Button(Lang.L("Open"), false, delegate { app.ShowMissionControl(); }));
            Row(Lang.L("Control Center"), "Wi-Fi, Bluetooth, dark mode, brightness, sound and music. Click the switches icon in the top bar", Button(Lang.L("Open"), false, delegate { app.ShowControlCenter(); }));
            Row(Lang.L("Widget panel"), "Your widgets on a glass panel at the right. Click the clock in the top bar", Button(Lang.L("Open"), false, delegate { app.ShowWidgetPanel(); }));
        }

        void PageDesktop()
        {
            H1(Lang.L("Desktop & Windows"), "Hot corners, screen corners, windows and wallpapers.");
            Section(Lang.L("Hot corners"));
            {
                var hc = HotCorners.Get(S);
                for (int c = 0; c < 4; c++)
                {
                    int corner = c;
                    FlatBtn hb = null;
                    hb = Button(Lang.L(HotCorners.NameOf(hc[c])) + "  \u25BE", false, delegate
                    {
                        var m = app.NewMenu();
                        foreach (var a in HotCorners.Actions)
                        {
                            string id = a[0];
                            m.Items.Add(new ToolStripMenuItem(Lang.L(a[1]), null, delegate { HotCorners.Set(S, corner, id); app.ApplySettings(); Refresh(0); }) { Checked = HotCorners.Get(S)[corner] == id });
                        }
                        m.Show(hb, new Point(0, hb.Height));
                    });
                    Row(Lang.L("Hot corner:") + " " + Lang.L(HotCorners.CornerNames[c]), c == 0 ? "Push the mouse into that corner of the screen. Never in games or full screen" : "", hb);
                }
            }
            Section(Lang.L("Screen and windows"));
            // (3.2) more of the Mac on the desktop
            {
                var sizes = new[] { new object[] { 0, "Off" }, new object[] { 10, "Small" }, new object[] { 16, "Medium" }, new object[] { 24, "Large" } };
                string now = "Off"; foreach (var o in sizes) if ((int)o[0] == S.ScreenCorners) now = (string)o[1];
                FlatBtn cb = null;
                cb = Button(Lang.L(now) + "  \u25BE", false, delegate
                {
                    var m = app.NewMenu();
                    foreach (var o in sizes) { int v = (int)o[0]; m.Items.Add(new ToolStripMenuItem(Lang.L((string)o[1]), null, delegate { S.ScreenCorners = v; S.Save(); app.ApplySettings(); Refresh(0); }) { Checked = S.ScreenCorners == v }); }
                    m.Show(cb, new Point(0, cb.Height));
                });
                Row(Lang.L("Rounded screen corners"), "Round corners on every screen, like a Mac's display. Not in screenshots", cb);
            }
            Row(Lang.L("Win + ` switches windows"), "Goes to the next window of the app in front, like Cmd + ` on a Mac", Toggle(S.CycleKey, v => { S.CycleKey = v; app.ApplySettings(); }));
            Row(Lang.L("Game Mode banner"), "A small \"Game Mode on\" note for a few seconds when a game comes to the front", Toggle(S.GameBanner, v => S.GameBanner = v));
            {
                Func<string, string> nm = p => string.IsNullOrEmpty(p) ? Lang.L("Choose…") : System.IO.Path.GetFileNameWithoutExtension(p);
                Action<bool> pick = dark =>
                {
                    using (var d = new OpenFileDialog { Filter = Lang.L("Pictures") + "|*.jpg;*.jpeg;*.png;*.bmp", Title = Lang.L(dark ? "Dark wallpaper" : "Light wallpaper") })
                        if (d.ShowDialog(this) == DialogResult.OK) { if (dark) S.WallpaperDark = d.FileName; else S.WallpaperLight = d.FileName; S.Save(); DynamicWallpaper.Reset(); app.ApplySettings(); Refresh(0); }
                };
                Row(Lang.L("Light wallpaper"), "With a dark one too, Windows' wallpaper follows light and dark mode by itself", Button(nm(S.WallpaperLight), false, delegate { pick(false); }));
                Row(Lang.L("Dark wallpaper"), "", Button(nm(S.WallpaperDark), false, delegate { pick(true); }));
                if (S.WallpaperLight.Length > 0 || S.WallpaperDark.Length > 0)
                    Row(Lang.L("Stop switching wallpapers"), "", Button(Lang.L("Clear"), false, delegate { S.WallpaperLight = ""; S.WallpaperDark = ""; S.Save(); DynamicWallpaper.Reset(); Refresh(0); }));
            }
            WallpaperChanger();
        }

        void PageMenuBar()
        {
            H1(Lang.L("Menu Bar"), "The glass bar at the top: the app in front, background apps, Wi-Fi, battery, sound and the clock.");
            Section(Lang.L("Top bar"));
            Row(Lang.L("Top bar"), "A glass bar at the top like a Mac: the app in front, your background apps, battery, volume and the clock. Right-click it to change it", Toggle(S.MenuBarOn, v => { S.MenuBarOn = v; app.ApplyDock(); Refresh(0); }));
            if (S.MenuBarOn)
            {
                var barLooks = new List<string>(); var barNames = new List<string>();
                foreach (var o in MenuBar.Looks) { barLooks.Add(o[0]); barNames.Add(o[1]); }
                Pics(barLooks.ToArray(), barNames.ToArray(), S.MenuBarLook, 5,
                    (id, g, r) => { Sketch.Wall(g, r); Sketch.TopBar(g, r, "off", id == "auto" ? (S.DockLook == "light" ? "light" : S.DockLook == "clear" ? "clear" : "dark") : id); },
                    id => { S.MenuBarLook = id; S.Save(); if (app.Bar != null) app.Bar.Refresh(); });
                foreach (var o in MenuBar.Parts)
                {
                    string id = o[0];
                    Row(Lang.L("Show:") + " " + Lang.L(o[1]), id == "tray" ? "The apps by the Windows clock (Discord, Steam, OneDrive…). Click one to open it, right-click to hide it" : "",
                        Toggle(MenuBar.Shows(S, id), v => { MenuBar.TogglePart(S, id, v); if (app.Bar != null) app.Bar.Refresh(); }));
                }
                if (S.MenuBarTrayHidden.Length > 0)
                    Row(Lang.L("Hidden background apps"), S.MenuBarTrayHidden.Replace(",", ", "), Button(Lang.L("Show them again"), false, delegate { S.MenuBarTrayHidden = ""; S.Save(); TrayApps.Forget(); if (app.Bar != null) app.Bar.Refresh(); Refresh(0); }));
                SliderRow(Lang.L("Height"), "{0} px", 22, 40, 2, S.MenuBarHeight, v => { S.MenuBarHeight = v; if (app.Bar != null) app.Bar.Refresh(); });
                Row(Lang.L("Notch"), "The black island in the middle of the menu bar; click it for Task Manager", null);
                Pics(new[] { "notch", "pill", "off" }, new[] { "Notch", "Pill", "Off" }, S.MenuBarIsland, 3,
                    (id, g, r) => { Sketch.Wall(g, r); Sketch.TopBar(g, r, id); },
                    id => { S.MenuBarIsland = id; S.Save(); app.ApplySettings(); Refresh(0); });
                if (S.MenuBarIsland != "off")
                    foreach (var o in new[] { new[] { "cpu", "CPU" }, new[] { "ram", "Memory" }, new[] { "net", "Network speed" }, new[] { "music", "Now playing" } })
                    {
                        string id = o[0];
                        var have = new System.Collections.Generic.List<string>(S.MenuBarIslandShows.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                        Row(Lang.L("In the notch:") + " " + Lang.L(o[1]), "", Toggle(have.Contains(id), v =>
                        {
                            var l = new System.Collections.Generic.List<string>(S.MenuBarIslandShows.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                            l.Remove(id); if (v) l.Add(id);
                            var order = new System.Collections.Generic.List<string> { "cpu", "ram", "net", "music" };
                            l.Sort((a, b) => order.IndexOf(a).CompareTo(order.IndexOf(b)));
                            S.MenuBarIslandShows = string.Join(",", l.ToArray());
                        }));
                    }
            }
            if (S.MenuBarOn)
            {
                Section(Lang.L("Battery"));
                Pics(new[] { "percent", "icon", "inside" }, new[] { "Icon and number", "Icon only", "Number inside" }, S.MenuBarBattery, 3,
                    (id, g, r) => { Sketch.Wall(g, r); var br = new RectangleF(r.X + r.Width * 0.3f, r.Y + r.Height * 0.32f, r.Width * 0.4f, r.Height * 0.36f); Glyph.Battery(g, br, Color.White, 72, false, id == "inside"); if (id == "percent") using (var b = new SolidBrush(Color.White)) g.DrawString("72%", fSmall, b, new PointF(r.X + 4, br.Y)); },
                    id => { S.MenuBarBattery = id; S.Save(); if (app.Bar != null) app.Bar.Refresh(); Refresh(0); });
            }
        }

        void PageGlass()
        {
            H1(Lang.L("Glass"), "One glass look for everything: the dock, the top bar, Control Center, Spotlight, Launchpad and your widgets.");
            Section(Lang.L("Glass look"));
            GlassLookPics();
            Section(Lang.L("Real glass"));
            Row(Lang.L("Real glass"), "Liquid glass bends what's behind the dock, the top bar and every panel; Frosted and Dark glass blur it. Off: a frosted copy of your wallpaper", Toggle(S.RealGlass, v => { S.RealGlass = v; S.DockRealBlur = v; }));
            {
                // (3.3) who makes the glass: DirectX on strong PCs (picked by itself), or the normal way
                string[] gIds = { "auto", "directx", "standard" };
                var gs = new Segmented(P, k, new[] { Lang.L("Automatic"), "DirectX", Lang.L("Standard") }, Math.Max(0, Array.IndexOf(gIds, S.DockGraphics))) { Font = fSmall };
                gs.SelectionChanged += delegate { S.DockGraphics = gIds[gs.SelectedIndex]; if (S.DockGraphics == "directx") S.DockDxCrashed = false; S.Save(); app.ApplySettings(); if (app.Dock != null && !app.Dock.IsDisposed) app.Dock.Relayout(); };
                GpuInfo.Detect();
                string now = app.Dock != null && !app.Dock.IsDisposed ? app.Dock.GlassSource : "";
                string using_ = now == "directx" ? Lang.L("Now: DirectX") : now == "copy" ? Lang.L("Now: standard") : now == "wallpaper" ? Lang.L("Now: wallpaper only") : "";
                Row(Lang.L("Graphics"), GpuInfo.Describe() + (GpuInfo.HighEnd ? "  ·  " + Lang.L("a strong PC: Automatic uses DirectX") : "") + (using_.Length > 0 ? "  ·  " + using_ : ""), gs);
                string[] cIds = { "screen", "wallpaper" };
                var cs = new Segmented(P, k, new[] { Lang.L("Screen"), Lang.L("Wallpaper") }, S.DockCapture == "wallpaper" ? 1 : 0) { Font = fSmall };
                cs.SelectionChanged += delegate { S.DockCapture = cIds[cs.SelectedIndex]; S.Save(); if (app.Dock != null && !app.Dock.IsDisposed) app.Dock.Relayout(); };
                Row(Lang.L("What the liquid glass bends"), "Screen: everything on screen, your windows too (GlassDesk copies the strip of screen around the glass). Wallpaper: no screen copy", cs);
            }
            Section(Lang.L("Details"));
            SliderRow(Lang.L("Transparency"), "{0}%  ·  for the top bar, Control Center, Spotlight, Launchpad and the widget panel", 0, 100, 5, S.GlassAmount, v => S.GlassAmount = v);
            Row(Lang.L("Glass edge"), "A thin bright line around the dock's glass", Toggle(S.DockBorder, v => S.DockBorder = v));
            Row(Lang.L("Shine"), "Light falling on the glass from above", Toggle(S.DockShine, v => S.DockShine = v));
            Section(Lang.L("Desktop widgets"));
            WidgetGlassRows();
        }

        void PagePerformance()
        {
            H1(Lang.L("Performance"), "GlassDesk is built to stay out of the way.");
            Section(Lang.L("Right now"));
            card.Height = 10;
            int cw = card.Width / 3;
            perfRam = BigStat(0, cw, "Memory");
            perfCpu = BigStat(cw, cw, "CPU");
            perfInfo = BigStat(2 * cw, cw, "Panels");
            rowY = (int)(108 * k);
            card.Dividers.Add(rowY);
            Section(Lang.L("Save power"));
            Row(Lang.L("Low power mode"), "Refresh the system monitor every 5 seconds instead of 2", Toggle(S.LowPower, v => S.LowPower = v));
            Row(Lang.L("Pause during full-screen apps"), "No updates at all while you play games or watch videos", Toggle(S.PauseFullscreen, v => S.PauseFullscreen = v));
            Row(Lang.L("Trim memory when idle"), "Give unused memory back to Windows every few minutes", Toggle(S.TrimMemory, v => S.TrimMemory = v));
            Section(Lang.L("How it stays light"));
            Row(Lang.L("No animation loops"), "Panels are redrawn only when something actually changes", null);
            Row(Lang.L("Event-based organizer"), "Windows tells GlassDesk when desktop files change — no polling", null);
            Row(Lang.L("Native code"), "A single small .exe using the built-in .NET Framework — no browser engine", null);
            lastCpu = Process.GetCurrentProcess().TotalProcessorTime; lastAt = DateTime.Now;
            UpdatePerf();
            perfTimer.Start();
        }

        Label BigStat(int x, int w, string caption)
        {
            var v = new Label { Text = "…", Font = fBig, ForeColor = P.Text, BackColor = Color.Transparent, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(x, (int)(18 * k)), Size = new Size(w, (int)(46 * k)) };
            var c = new Label { Text = caption, Font = fSmall, ForeColor = P.Sub, BackColor = Color.Transparent, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(x, (int)(66 * k)), Size = new Size(w, (int)(22 * k)) };
            card.Controls.Add(v); card.Controls.Add(c);
            return v;
        }

        void UpdatePerf()
        {
            if (perfRam == null) return;
            try
            {
                var p = Process.GetCurrentProcess();
                p.Refresh();
                perfRam.Text = (p.WorkingSet64 / 1048576.0).ToString("0") + " MB";
                TimeSpan cpu = p.TotalProcessorTime; DateTime now = DateTime.Now;
                double ms = (now - lastAt).TotalMilliseconds;
                double pct = ms > 0 ? (cpu - lastCpu).TotalMilliseconds / ms / Environment.ProcessorCount * 100 : 0;
                lastCpu = cpu; lastAt = now;
                perfCpu.Text = pct.ToString(pct < 1 ? "0.0" : "0") + "%";
                perfInfo.Text = app.VisibleCount.ToString();
            }
            catch { }
        }

        void PageAbout()
        {
            H1(Lang.L("About"), "GlassDesk — a light, glassy desktop organizer for Windows.");
            Section(Lang.L("Shortcuts & tips"));
            Row(Lang.L("Ctrl + Alt + G"), "Show or hide all panels", null);
            Row(Lang.L("Drag a title bar"), "Move a fence. Drag the bottom-right corner to resize it", null);
            Row(Lang.L("Double-click a fence title"), "Roll the fence up / down", null);
            Row(Lang.L("Right-click"), "Menus for items, fences and widgets", null);
            Row(Lang.L("Ctrl + Alt + F"), "Find anything on your desktop", null);
            Row(Lang.L("Ctrl + Alt + Space"), "Peek: your fences and widgets over your apps (Esc to go back)", null);
            Row(Lang.L("Double-click the desktop"), "Hide everything for a clean wallpaper; double-click again to bring it back", null);

            Section(Lang.L("Updates"));
            Row(Lang.L("Version"), "GlassDesk " + App.Version, Button(Lang.L("Check now"), true, delegate { app.Updates.Check(true); }));
            Row(Lang.L("What's new"), "See what the last updates added", Button(Lang.L("Show"), false, delegate { app.ShowWhatsNew(new Version(2, 0, 0)); }));
            Row(Lang.L("Check automatically"), "Look for a new version once a day and let you know", Toggle(S.AutoUpdate, v => S.AutoUpdate = v));
            Row(Lang.L("Updates come from"), "github.com/" + App.DefaultRepo + " — the official GlassDesk page", Button(Lang.L("Open"), false, delegate { try { System.Diagnostics.Process.Start("https://github.com/" + App.DefaultRepo + "/releases"); } catch { } }));

            Section(Lang.L("Backup & sync"));
            Row(Lang.L("Save my layout"), "Fences, rules, widgets and look in one .glassdesk file", Button(Lang.L("Export…"), true, delegate { Backup.Export(app); }));
            Row(Lang.L("Load a layout"), "From a backup, or to copy your setup to another PC", Button(Lang.L("Import…"), false, delegate { Backup.Import(app); }));
            Row(Lang.L("Daily backups"), "Keeps the last 7 days, just in case", Toggle(S.AutoBackup, v => S.AutoBackup = v));
            Row(Lang.L("Backups folder"), Backup.BackupFolder, Button(Lang.L("Open"), false, delegate
            {
                try { System.IO.Directory.CreateDirectory(Backup.BackupFolder); Process.Start("explorer.exe", "\"" + Backup.BackupFolder + "\""); } catch { }
            }));

            Section(Lang.L("App"));
            Row(Lang.L("Settings file"), Settings.Folder, Button(Lang.L("Open folder"), false, delegate
            {
                try { System.IO.Directory.CreateDirectory(Settings.Folder); Process.Start("explorer.exe", "\"" + Settings.Folder + "\""); } catch { }
            }));
            var exit = Button(Lang.L("Exit"), false, delegate { app.Exit(); });
            exit.Danger = true;
            Row(Lang.L("Exit GlassDesk"), "Closes all panels and the tray icon", exit);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            S.Save();
        }

        /// <summary>Blurred wallpaper behind the window plus the theme's tint: the same glass as the desktop
        /// panels. Drawn in screen coordinates, so the side bar, the page and the scroll bar line up.</summary>
        void PaintBack(Graphics g, Control c)
        {
            if (!glass) { using (var b = new SolidBrush(P.Bg)) g.FillRectangle(b, c.ClientRectangle); return; }
            var T = app.Theme;
            Point o = c.IsHandleCreated ? c.PointToScreen(Point.Empty) : Point.Empty;
            var r = new Rectangle(0, 0, c.Width, c.Height);
            using (var b = new SolidBrush(P.Bg)) g.FillRectangle(b, r);
            try
            {
                Rectangle scr = app.Preview ? new Rectangle(0, 0, 1920, 1080) : Screen.FromControl(c).Bounds;
                Bitmap blur = Backdrop.For(scr, 3);
                if (blur != null)
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                    g.DrawImage(blur, r, new Rectangle(o.X - scr.X, o.Y - scr.Y, c.Width, c.Height), GraphicsUnit.Pixel);
                }
            }
            catch (Exception ex) { Program.Log(ex); }
            int a = Math.Max(T.Dark ? 150 : 140, Math.Min(205, (int)T.TintTop.A));
            Rectangle win = RectangleToScreen(ClientRectangle);
            // one gradient over the whole window, so neighbouring panels match
            using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(new Point(0, win.Top - o.Y - 1), new Point(0, win.Bottom - o.Y + 1), Color.FromArgb(a, T.TintTop), Color.FromArgb(a, T.TintBottom)))
                g.FillRectangle(b, r);
        }

        /// <summary>A panel that lets the form decide how its background is painted.</summary>
        class GlassPanel : Panel
        {
            public Action<Graphics, Control> Paint2;
            public GlassPanel()
            {
                SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            }
            protected override void OnPaintBackground(PaintEventArgs e) { if (Paint2 != null) Paint2(e.Graphics, this); else base.OnPaintBackground(e); }
            protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); DesktopPreview.Scrolled(); Invalidate(true); }

            // smooth scrolling: the wheel sets a target and the page glides there
            int target = -1; System.Windows.Forms.Timer glide;
            protected override void OnMouseWheel(MouseEventArgs e)
            {
                if (!AutoScroll || !VerticalScroll.Visible) { base.OnMouseWheel(e); return; }
                int max = Math.Max(0, VerticalScroll.Maximum - VerticalScroll.LargeChange + 1);
                if (target < 0 || glide == null || !glide.Enabled) target = VerticalScroll.Value;
                target = Math.Max(0, Math.Min(max, target - e.Delta * Math.Max(60, SystemInformation.MouseWheelScrollLines * 22) / 120));
                if (glide == null)
                {
                    glide = new System.Windows.Forms.Timer { Interval = 12 };
                    glide.Tick += delegate
                    {
                        DesktopPreview.Scrolled();
                        int cur = VerticalScroll.Value, d = target - cur;
                        if (Math.Abs(d) <= 1) { Native.ScrollWithoutSmear(this, target); glide.Stop(); return; }
                        Native.ScrollWithoutSmear(this, cur + (int)Math.Round(d * 0.22f + Math.Sign(d)));
                    };
                }
                glide.Start();
            }
            protected override void Dispose(bool disposing) { if (disposing && glide != null) glide.Dispose(); base.Dispose(disposing); }
        }

        /// <summary>A thin rounded glass scroll bar that drives the page's own scrolling.</summary>
        class GlassScrollBar : Control
        {
            readonly ScrollableControl target; readonly Palette P; readonly float k;
            readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer { Interval = 50 };
            int lastValue = -1, lastMax = -1; bool hot, dragging; int dragOffset;
            public GlassScrollBar(ScrollableControl target, Palette p, float k)
            {
                this.target = target; P = p; this.k = k;
                SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
                // keep in step with wheel / keyboard / code scrolling
                watch.Tick += delegate
                {
                    var v = target.VerticalScroll;
                    if (v.Value != lastValue || v.Maximum != lastMax)
                    {
                        if (lastValue >= 0 && v.Value != lastValue) target.Invalidate(true);
                        lastValue = v.Value; lastMax = v.Maximum; Invalidate();
                    }
                };
                watch.Start();
            }
            protected override void Dispose(bool disposing) { if (disposing) { watch.Stop(); watch.Dispose(); } base.Dispose(disposing); }

            bool Needed { get { var v = target.VerticalScroll; return target.VerticalScroll.Visible && v.Maximum > v.LargeChange; } }
            RectangleF Thumb()
            {
                var v = target.VerticalScroll;
                float pad = 6 * k, track = Height - 2 * pad;
                float range = Math.Max(1, v.Maximum - v.LargeChange + 1);
                float h = Math.Max(36 * k, track * v.LargeChange / Math.Max(1f, v.Maximum + 1));
                float y = pad + (track - h) * Math.Min(1f, v.Value / range);
                float w = (hot || dragging ? 6 : 4) * k;
                return new RectangleF(Width - w - 3 * k, y, w, h);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                if (!Needed) return;
                var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var t = Thumb();
                Color ink = P.Dark ? Color.White : Color.Black;
                using (var path = Gfx.Round(t, t.Width / 2))
                using (var b = new SolidBrush(Color.FromArgb(dragging ? 170 : hot ? 130 : 80, ink))) g.FillPath(b, path);
            }
            void ScrollTo(int value)
            {
                var v = target.VerticalScroll;
                value = Math.Max(0, Math.Min(v.Maximum - v.LargeChange + 1, value));
                Native.ScrollWithoutSmear(target, value);
                target.Invalidate(true); Invalidate();
            }
            protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (!Needed || e.Button != MouseButtons.Left) return;
                var t = Thumb();
                if (e.Y >= t.Top && e.Y <= t.Bottom) { dragging = true; dragOffset = (int)(e.Y - t.Top); Capture = true; Invalidate(); }
                else ScrollTo(target.VerticalScroll.Value + (e.Y < t.Top ? -1 : 1) * target.VerticalScroll.LargeChange);
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (!dragging) return;
                var v = target.VerticalScroll; var t = Thumb();
                float pad = 6 * k, track = Height - 2 * pad - t.Height;
                float f = track <= 0 ? 0 : (e.Y - dragOffset - pad) / track;
                ScrollTo((int)(Math.Max(0, Math.Min(1, f)) * (v.Maximum - v.LargeChange + 1)));
            }
            protected override void OnMouseUp(MouseEventArgs e) { if (dragging) { dragging = false; Capture = false; Invalidate(); } }
            protected override void OnMouseWheel(MouseEventArgs e) { if (Needed) ScrollTo(target.VerticalScroll.Value - e.Delta / 120 * (int)(60 * k)); }
        }

        class DoubleBufferedPanel : Panel
        {
            public DoubleBufferedPanel() { DoubleBuffered = true; }
        }

        class LogoBox : Control
        {
            readonly App app;
            public LogoBox(App app, float k) { this.app = app; Size = new Size((int)(32 * k), (int)(32 * k)); DoubleBuffered = true; SetStyle(ControlStyles.SupportsTransparentBackColor, true); }
            protected override void OnPaint(PaintEventArgs e)
            {
                if (BackColor.A == 255) e.Graphics.Clear(BackColor);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                App.DrawLogo(e.Graphics, new RectangleF(0, 0, Width, Height), app.Theme.Accent);
            }
        }
    }
}
