// GlassDesk 2.3 - what is in the dock: your apps, groups of apps, fences, folders, widgets and the
// Recycle Bin, plus the apps that are open right now. Saved in settings.ini as dock.N lines.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace GlassDesk
{
    internal enum DockKind { Start, App, Group, Running, Fence, Folder, Trash, Widget, Minimized }

    internal class DockItem
    {
        public DockKind Kind;
        public string Path = "";        // app: program or shortcut; folder: the folder; fence: fence id; widget: widget id
        public string Name = "";
        public string CustomIcon = "";  // a picture you chose for it (PNG, ICO, JPG)
        public bool PackIcon;           // its icon came from the icon pack (drawn as it is, no tile)
        public static string IconFolder = "";   // an icon pack: pictures named like the apps
        public List<DockItem> Members;  // a group's apps
        public bool SepAfter;           // (3.2) your own separator line after this item
        public DockItem Owner;          // (3.3) a minimized window: the app it belongs to

        // ---- while GlassDesk runs ----
        public readonly List<IntPtr> Windows = new List<IntPtr>();
        public bool Active;             // one of its windows is in front
        public float Scale = 1f;        // magnification, animated
        public float Appear = 1f;       // 0 → 1 when the item is added
        public float Pre;               // room opening up in front of it while you drag something in
        public int BounceUntil;         // tick count: bounces while the app starts
        public RectangleF Box;          // where it was last drawn (window coordinates, without magnification offset)
        public RectangleF Hit;          // where it can be clicked
        Bitmap icon; bool iconTried; string exeKey;

        /// <summary>What makes two dock items the same app: the program they start, or their name when a
        /// shortcut has no program (File Explorer pinned to the taskbar is like that).</summary>
        public string SameKey
        {
            get
            {
                if (Kind != DockKind.App) return "";
                string n = (Name ?? "").Trim().ToLowerInvariant();
                string k = ExeKey;
                // the same program with different settings (web apps, folder shortcuts) is a different app
                string args = (Path ?? "").EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? DockNative.LinkArgs(Path).Trim().ToLowerInvariant() : "";
                if (args.Length == 0 && (k.EndsWith("\\explorer.exe") || n == "file explorer" || n == "explorer")) return "explorer";
                if (k.Length > 0) return args.Length > 0 ? k + "|" + args : k;
                string ext = System.IO.Path.GetExtension(Path ?? "").ToLowerInvariant();
                if (ext == ".lnk" || ext == ".url" || ext == ".exe") return "name:" + n;
                return "path:" + (Path ?? "").TrimEnd('\\').ToLowerInvariant();
            }
        }

        public bool AppLike { get { return Kind == DockKind.Start || Kind == DockKind.App || Kind == DockKind.Group || Kind == DockKind.Running; } }
        public bool Running { get { return Windows.Count > 0; } }

        /// <summary>The program this item stands for (lower case), used to find its open windows.</summary>
        public string ExeKey
        {
            get
            {
                if (exeKey != null) return exeKey;
                string p = Path ?? "";
                if (Kind == DockKind.Running) exeKey = p.ToLowerInvariant();
                else if (Kind == DockKind.App)
                {
                    string ext = System.IO.Path.GetExtension(p).ToLowerInvariant();
                    if (ext == ".lnk") { string t = DockNative.LinkTarget(p); exeKey = t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? t.ToLowerInvariant() : ""; }
                    else if (ext == ".exe") exeKey = p.ToLowerInvariant();
                    else exeKey = "";
                }
                else exeKey = "";
                return exeKey;
            }
        }

        public Bitmap Icon
        {
            get
            {
                if (iconTried) return icon;
                iconTried = true;
                try
                {
                    if (Kind == DockKind.Trash) { icon = TrashIcon(); return icon; }
                    icon = LoadPicture(CustomIcon);
                    if (icon == null) { icon = FromPack(); PackIcon = icon != null; }
                    if (icon != null) return icon;
                    else if ((Kind == DockKind.App || Kind == DockKind.Running || Kind == DockKind.Folder) && Path.Length > 0 && !Path.Contains("://") && !Path.EndsWith(":"))
                        icon = Native.GetShellIcon(Path);
                }
                catch { }
                return icon;
            }
        }
        static Bitmap LoadPicture(string f)
        {
            try
            {
                if (string.IsNullOrEmpty(f) || !File.Exists(f)) return null;
                if (f.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)) using (var ic = new System.Drawing.Icon(f, 256, 256)) return ic.ToBitmap();
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var img = Image.FromStream(fs))
                {
                    // keep it small: icons are drawn at most ~150 px
                    int s = Math.Min(256, Math.Max(img.Width, img.Height));
                    var b = new Bitmap(s, s, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(b))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        float k = (float)s / Math.Max(img.Width, img.Height);
                        g.DrawImage(img, (s - img.Width * k) / 2, (s - img.Height * k) / 2, img.Width * k, img.Height * k);
                    }
                    return b;
                }
            }
            catch { return null; }
        }
        static string Squash(string s) { var sb = new System.Text.StringBuilder(); foreach (char c in (s ?? "").ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c); return sb.ToString(); }
        /// <summary>Looks in the icon pack for a picture named like this app ("Google Chrome.png", "chrome.png", "spotify.png"...).</summary>
        /// <summary>(3.2.6) The Recycle Bin: full or empty. Your own picture or the icon pack's when it has one (a pack's
        /// "Trash Full" / "Trash Empty" pictures are used; with only one picture, papers peek out when it's full),
        /// otherwise Windows' own icon, big and sharp.</summary>
        Bitmap TrashIcon()
        {
            bool full = Native.RecycleBinFull();
            Bitmap own = LoadPicture(CustomIcon);
            if (own == null && !string.IsNullOrEmpty(IconFolder) && Directory.Exists(IconFolder))
            {
                own = FindInPack(full ? new List<string> { "trashfull", "fulltrash", "recyclebinfull", "fullrecyclebin", "binfull" }
                                      : new List<string> { "trashempty", "emptytrash", "recyclebinempty", "emptyrecyclebin", "binempty" });
                if (own != null) { PackIcon = true; return own; }
                own = FindInPack(new List<string> { "trash", "recyclebin", "bin" });
                PackIcon = own != null;
            }
            if (own != null) { if (full) PapersOn(own); return own; }
            PackIcon = false;
            return Native.GetStockIcon(full ? 32u : 31u);
        }
        /// <summary>A few sheets of paper sticking out of the top: "there's something in the bin".</summary>
        static void PapersOn(Bitmap b)
        {
            try
            {
                using (var g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    float w = b.Width, h = b.Height;
                    var sheets = new[] { new RectangleF(w * 0.30f, h * 0.06f, w * 0.22f, h * 0.26f), new RectangleF(w * 0.46f, h * 0.02f, w * 0.22f, h * 0.28f), new RectangleF(w * 0.38f, h * 0.10f, w * 0.2f, h * 0.22f) };
                    float[] tilt = { -14, 10, -2 };
                    for (int i = 0; i < sheets.Length; i++)
                    {
                        var r = sheets[i]; var st = g.Save();
                        g.TranslateTransform(r.X + r.Width / 2, r.Y + r.Height / 2); g.RotateTransform(tilt[i]); g.TranslateTransform(-(r.X + r.Width / 2), -(r.Y + r.Height / 2));
                        using (var sh = new SolidBrush(Color.FromArgb(60, 0, 0, 0))) g.FillRectangle(sh, r.X + w * 0.01f, r.Y + h * 0.01f, r.Width, r.Height);
                        using (var p = new SolidBrush(Color.FromArgb(250, 252, 252, 255))) g.FillRectangle(p, r);
                        using (var ln = new Pen(Color.FromArgb(150, 150, 165, 190), Math.Max(1f, w / 96f))) for (int k = 1; k <= 3; k++) g.DrawLine(ln, r.X + r.Width * 0.15f, r.Y + r.Height * k / 4.5f, r.Right - r.Width * 0.15f, r.Y + r.Height * k / 4.5f);
                        g.Restore(st);
                    }
                }
            }
            catch { }
        }
        Bitmap FromPack()
        {
            if (string.IsNullOrEmpty(IconFolder) || !Directory.Exists(IconFolder)) return null;
            var want = new List<string>();
            want.Add(Squash(Name));
            if (Path.Length > 0) want.Add(Squash(System.IO.Path.GetFileNameWithoutExtension(Path)));
            // a web app (a browser shortcut that opens one site) is not the browser: only its own name counts
            string exeName = ExeKey.Length > 0 ? System.IO.Path.GetFileNameWithoutExtension(ExeKey).ToLowerInvariant() : "";
            bool webApp = exeName.EndsWith("_proxy") || (Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && DockNative.LinkArgs(Path).IndexOf("--app", StringComparison.OrdinalIgnoreCase) >= 0);
            if (webApp) return FindInPack(want);
            if (ExeKey.Length > 0) want.Add(Squash(System.IO.Path.GetFileNameWithoutExtension(ExeKey)));
            if (Kind == DockKind.Trash) { want.Add("trash"); want.Add("recyclebin"); }
            if (Kind == DockKind.Start) { want.Add("start"); want.Add("launchpad"); want.Add("apps"); }
            if (Kind == DockKind.Folder) want.Add("folder");
            // Windows apps and the Mac-style picture that stands for them in most icon packs
            var extra = new List<string>();
            foreach (string w0 in want)
            {
                string a;
                if (Aliases.TryGetValue(w0, out a)) extra.AddRange(a.Split(','));
                foreach (var kv in Aliases) if (kv.Key.Length >= 6 && w0.Contains(kv.Key)) extra.AddRange(kv.Value.Split(','));
            }
            want.AddRange(extra);
            return FindInPack(want);
        }
        Bitmap FindInPack(List<string> want)
        {
            var idx = PackIndex(IconFolder);
            string f;
            foreach (string w in want) if (w.Length > 1 && idx.TryGetValue(w, out f)) return LoadPicture(f);
            return null;
        }
        /// <summary>Every picture in the pack (its sub-folders too), by squashed name. Pictures nearer the top and in a
        /// "macOS 26 style" folder win over older ones with the same name.</summary>
        static readonly Dictionary<string, Dictionary<string, string>> packIndex = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        public static void ForgetPacks() { packIndex.Clear(); }
        static Dictionary<string, string> PackIndex(string folder)
        {
            Dictionary<string, string> idx;
            if (packIndex.TryGetValue(folder, out idx)) return idx;
            idx = new Dictionary<string, string>();
            try
            {
                // GlassDesk's own icons folder holds one pack per sub-folder: there only the pictures right in it count
                bool root = string.Equals(folder.TrimEnd('\\'), System.IO.Path.Combine(Settings.Folder, "icons"), StringComparison.OrdinalIgnoreCase);
                var files = new List<string>(Directory.GetFiles(folder, "*", root ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories));
                files.Sort((a, b) =>
                {
                    int pa = a.IndexOf("macOS 26 style", StringComparison.OrdinalIgnoreCase) >= 0 ? -1 : a.Split('\\', '/').Length;
                    int pb = b.IndexOf("macOS 26 style", StringComparison.OrdinalIgnoreCase) >= 0 ? -1 : b.Split('\\', '/').Length;
                    return pa.CompareTo(pb);
                });
                foreach (string f in files)
                {
                    string ext = System.IO.Path.GetExtension(f).ToLowerInvariant();
                    if (ext != ".png" && ext != ".ico" && ext != ".jpg" && ext != ".jpeg") continue;
                    string n = Squash(System.IO.Path.GetFileNameWithoutExtension(f));
                    if (!idx.ContainsKey(n)) idx[n] = f;
                }
            }
            catch { }
            packIndex[folder] = idx;
            return idx;
        }
        static readonly string PowerTail = "l";
        static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>
        {
            { "explorer", "finder" }, { "fileexplorer", "finder" }, { "start", "launchpad,apps" },
            { "settings", "systempreferences,systemsettings" }, { "systemsettings", "systemsettings,systempreferences" }, { "controlpanel", "systempreferences" }, { "control", "systempreferences" },
            { "windowsterminal", "terminal" }, { "terminal", "terminal" }, { "wt", "terminal" }, { "cmd", "terminal" }, { "commandprompt", "terminal" }, { string.Concat("power", "shel" + PowerTail), "terminal" },
            { "taskmgr", "activitymonitor" }, { "taskmanager", "activitymonitor" }, { "calc", "calculator" }, { "calculatorapp", "calculator" },
            { "outlook", "mail" }, { "olk", "mail" }, { "hxoutlook", "mail" }, { "thunderbird", "mail" },
            { "microsoftstore", "appstore" }, { "winstore", "appstore" }, { "store", "appstore" },
            { "photos", "photos" }, { "microsoftphotos", "photos" }, { "spotify", "spotify" },
            { "mediaplayer", "music,quicktime" }, { "zunemusic", "music" }, { "itunes", "music" }, { "vlc", "quicktime" }, { "movies", "tv" }, { "zunevideo", "tv" },
            { "notepad", "textedit" }, { "wordpad", "textedit" }, { "snippingtool", "screenshot" }, { "screensketch", "screenshot" }, { "stickynotes", "stickies" },
            { "whatsapp", "messages" }, { "telegram", "messages" }, { "discord", "messages" }, { "teams", "facetime" }, { "zoom", "facetime" }, { "skype", "facetime" },
            { "msedge", "safari" }, { "microsoftedge", "safari" }, { "chrome", "safari" }, { "googlechrome", "safari" }, { "firefox", "safari" }, { "brave", "safari" }, { "opera", "safari" },
            { "copilot", "siri" }, { "cortana", "siri" }, { "calendar", "calendar" }, { "voicerecorder", "voicememos" }, { "soundrecorder", "voicememos" }, { "camera", "photobooth" },
            { "maps", "maps" }, { "news", "news" }, { "people", "contacts" }, { "contacts", "contacts" }, { "fonts", "fontbook" }, { "diskmanagement", "diskutility" },
            { "windowsbackup", "timemachine" }, { "msinfo32", "systeminformation,systeminfo" }, { "systeminformation", "systeminformation,systeminfo" }, { "eventvwr", "console" }, { "eventviewer", "console" }, { "remotedesktop", "screensharing" }, { "mstsc", "screensharing" }, { "phonelink", "iphonemirroring,phone" }, { "yourphone", "iphonemirroring,phone" }, { "xbox", "games,gamecenter" }, { "gamebar", "games,gamecenter" }, { "steam", "games" }, { "clock", "clock" }, { "alarms", "clock" }, { "weather", "weather" }, { "bingweather", "weather" }, { "keepass", "passwords" }, { "bitwarden", "passwords" }, { "1password", "passwords" }, { "whiteboard", "freeform" }, { "journal", "journal" }, { "tips", "tips" }, { "getstarted", "tips" }, { "winrar", "archiveutility" }, { "7zfm", "archiveutility" }, { "7zip", "archiveutility" }, { "printmanagement", "printcenter" }, { "paint", "preview" }, { "mspaint", "preview" }, { "photoshop", "preview" }, { "lightroom", "photos" }, { "clipchamp", "photobooth" }, { "obs64", "photobooth" }, { "obsstudio", "photobooth" }, { "colorpicker", "digitalcolormeter" }, { "voiceaccess", "voiceover" }, { "quickassist", "screensharing" }, { "findmydevice", "findmy" }, { "magnifier", "voiceover" }, { "narrator", "voiceover" },
            { "chess", "chess" }, { "notes", "notes" }, { "onenote", "notes" }, { "todo", "reminders" }, { "reminders", "reminders" }, { "books", "books" }, { "kindle", "books" },
            { "podcasts", "podcasts" }, { "stocks", "stocks" }, { "home", "home" }, { "dictionary", "dictionary" }, { "preview", "preview" }, { "acrobat", "preview" }, { "pdf", "preview" },
            { "downloads", "desktop" }, { "taskview", "missioncontrol" },
        };

        public void ResetIcon() { if (icon != null) icon.Dispose(); icon = null; iconTried = false; }
        public void SetIcon(Bitmap b) { icon = b; iconTried = true; }

        // ---- saving ----
        static string Esc(string s) { return (s ?? "").Replace("|", "%7C").Replace("*", "%2A").Replace("\n", " "); }
        static string Unesc(string s) { return (s ?? "").Replace("%2A", "*").Replace("%7C", "|"); }

        public string Save()
        {
            switch (Kind)
            {
                case DockKind.Group:
                    var parts = new List<string>();
                    foreach (var m in Members) parts.Add(Esc(m.Path) + "*" + Esc(m.Name));
                    return "group|" + Esc(Name) + "|" + string.Join("*", parts.ToArray()) + (SepAfter ? "|sep" : "");
                default:
                    return Kind.ToString().ToLowerInvariant() + "|" + Esc(Path) + "|" + Esc(Name) + (string.IsNullOrEmpty(CustomIcon) && !SepAfter ? "" : "|" + Esc(CustomIcon)) + (SepAfter ? "|sep" : "");
            }
        }

        public static DockItem Parse(string line)
        {
            try
            {
                string[] p = line.Split('|');
                if (p.Length < 2) return null;
                if (p[0] == "group")
                {
                    var g = new DockItem { Kind = DockKind.Group, Name = Unesc(p[1]), Members = new List<DockItem>() };
                    if (p.Length > 2)
                    {
                        string[] m = p[2].Split('*');
                        for (int i = 0; i + 1 < m.Length; i += 2) g.Members.Add(new DockItem { Kind = DockKind.App, Path = Unesc(m[i]), Name = Unesc(m[i + 1]) });
                    }
                    g.SepAfter = p.Length > 3 && p[3] == "sep";
                    return g.Members.Count == 0 ? null : g;
                }
                DockKind k;
                switch (p[0])
                {
                    case "start": k = DockKind.Start; break;
                    case "app": k = DockKind.App; break;
                    case "fence": k = DockKind.Fence; break;
                    case "folder": k = DockKind.Folder; break;
                    case "trash": k = DockKind.Trash; break;
                    case "widget": k = DockKind.Widget; break;
                    default: return null;
                }
                return new DockItem { Kind = k, Path = Unesc(p[1]), Name = p.Length > 2 ? Unesc(p[2]) : "", CustomIcon = p.Length > 3 ? Unesc(p[3]) : "", SepAfter = p.Length > 4 && p[4] == "sep" };
            }
            catch { return null; }
        }

        public static DockItem App(string path)
        {
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            string name = ext == ".lnk" || ext == ".exe" || ext == ".url" ? System.IO.Path.GetFileNameWithoutExtension(path) : System.IO.Path.GetFileName(path.TrimEnd('\\'));
            if (path.ToLowerInvariant().EndsWith("\\explorer.exe")) name = "File Explorer";
            return new DockItem { Kind = DockKind.App, Path = path, Name = name };
        }

        /// <summary>Widgets that fit in the dock, with their names. Wide ones take two spots.</summary>
        public static readonly string[][] Widgets =
        {
            new[] { "clock", "Clock" }, new[] { "date", "Date" }, new[] { "weather", "Weather" }, new[] { "system", "CPU and memory" },
            new[] { "network", "Network speed" }, new[] { "battery", "Battery" }, new[] { "timer", "Focus timer" }, new[] { "media", "Now playing" },
        };
        public bool Wide { get { return Kind == DockKind.Widget && (Path == "system" || Path == "network" || Path == "media"); } }
        public static string WidgetName(string id) { foreach (var w in Widgets) if (w[0] == id) return w[1]; return id; }
        /// <summary>The dock widget that matches a desktop widget you drag onto the dock.</summary>
        public static string WidgetFor(string desktopId)
        {
            switch (desktopId)
            {
                case "clock": return "clock"; case "calendar": case "day": return "date"; case "weather": return "weather";
                case "system": case "game": return "system"; case "network": return "network"; case "focus": return "timer"; case "music": return "media";
                default: return null;
            }
        }

        // ---- the first dock: Start, File Explorer, a browser, the apps on your desktop, two widgets, Downloads and the bin ----
        public static List<DockItem> Defaults(GlassDesk.App app)
        {
            var l = new List<DockItem>();
            l.Add(new DockItem { Kind = DockKind.Start, Name = "Start" });
            if (app.Preview)
            {
                foreach (var n in new[] { "File Explorer", "Browser", "Music", "Mail", "Photos", "Code", "Games", "Chat" })
                    l.Add(new DockItem { Kind = DockKind.App, Path = n + ".lnk", Name = n });
            }
            else
            {
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                l.Add(App(System.IO.Path.Combine(win, "explorer.exe")));
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string browser = FindStartShortcut(new[] { "Google Chrome", "Microsoft Edge", "Firefox", "Brave", "Opera", "Opera GX Browser", "Vivaldi" });
                if (browser != null) { l.Add(App(browser)); seen.Add(System.IO.Path.GetFileNameWithoutExtension(browser)); }
                // the app shortcuts on your desktop are the apps you use
                try
                {
                    int added = 0;
                    foreach (string folder in Organizer.DesktopFolders())
                        foreach (string f in Directory.GetFiles(folder, "*.lnk"))
                        {
                            if (added >= 6) break;
                            string n = System.IO.Path.GetFileNameWithoutExtension(f);
                            if (seen.Contains(n) || n.IndexOf("uninstall", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                            string t = DockNative.LinkTarget(f);
                            if (!t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                            seen.Add(n); l.Add(App(f)); added++;
                        }
                }
                catch { }
            }
            l.Add(new DockItem { Kind = DockKind.Widget, Path = "clock", Name = "Clock" });
            l.Add(new DockItem { Kind = DockKind.Widget, Path = "weather", Name = "Weather" });
            string dl = DownloadsFolder();
            if (dl != null) l.Add(new DockItem { Kind = DockKind.Folder, Path = dl, Name = "Downloads" });
            l.Add(new DockItem { Kind = DockKind.Trash, Name = "Recycle Bin" });
            return l;
        }

        /// <summary>The shortcuts of the apps pinned to the Windows taskbar, in their order.</summary>
        public static List<string> TaskbarPins()
        {
            var l = new List<string>();
            try
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
                if (!Directory.Exists(dir)) return l;
                var files = new List<FileInfo>(new DirectoryInfo(dir).GetFiles("*.lnk"));
                files.Sort((a, b) => a.CreationTime.CompareTo(b.CreationTime));
                foreach (var f in files) l.Add(f.FullName);
            }
            catch { }
            return l;
        }

        public static string DownloadsFolder()
        {
            try
            {
                string d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                return Directory.Exists(d) || GlassDesk.App.Current.Preview ? d : null;
            }
            catch { return null; }
        }

        static string FindStartShortcut(string[] names)
        {
            var roots = new List<string>();
            try { roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)); } catch { }
            try { roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.Programs)); } catch { }
            foreach (string n in names)
                foreach (string r in roots)
                {
                    try
                    {
                        if (string.IsNullOrEmpty(r) || !Directory.Exists(r)) continue;
                        string direct = System.IO.Path.Combine(r, n + ".lnk");
                        if (File.Exists(direct)) return direct;
                        foreach (string f in Directory.GetFiles(r, n + ".lnk", SearchOption.AllDirectories)) return f;
                    }
                    catch { }
                }
            return null;
        }
    }

    /// <summary>Keeps the dock's items in step with the windows that are open.</summary>
    internal static class DockApps
    {
        /// <summary>Gives each item its open windows; open apps that aren't pinned come back as Running items.</summary>
        public static List<DockItem> Update(List<DockItem> pinned, List<DockItem> oldRunning)
        {
            foreach (var it in pinned) { it.Windows.Clear(); it.Active = false; if (it.Members != null) foreach (var m in it.Members) { m.Windows.Clear(); m.Active = false; } }
            var running = new List<DockItem>();
            if (!Native.IsWindows) return running;
            IntPtr fg = DockNative.GetForegroundWindow();
            var byExe = new Dictionary<string, DockItem>();
            foreach (var it in pinned)
            {
                if (it.Kind == DockKind.App && it.ExeKey.Length > 0 && !byExe.ContainsKey(it.ExeKey)) byExe[it.ExeKey] = it;
                if (it.Kind == DockKind.Group) foreach (var m in it.Members) if (m.ExeKey.Length > 0 && !byExe.ContainsKey(m.ExeKey)) byExe[m.ExeKey] = m;
            }
            var oldByKey = new Dictionary<string, DockItem>();
            foreach (var r in oldRunning) oldByKey[r.Path.ToLowerInvariant() + "|" + r.Name] = r;
            foreach (IntPtr h in DockNative.AppWindows())
            {
                string exe = DockNative.ExeOf(h);
                string key = exe.ToLowerInvariant();
                bool frame = key.EndsWith("\\applicationframehost.exe");   // Store apps: one per window title
                DockItem owner;
                if (!frame && key.Length > 0 && byExe.TryGetValue(key, out owner)) { }
                else
                {
                    string name = frame ? DockNative.Title(h) : (exe.Length > 0 ? FriendlyName(exe) : DockNative.Title(h));
                    string rk = (exe.Length > 0 ? key : "?") + "|" + (frame ? name : "");
                    owner = running.Find(x => (x.Path.ToLowerInvariant() + "|" + (x.Path.ToLowerInvariant().EndsWith("\\applicationframehost.exe") ? x.Name : "")) == rk);
                    if (owner == null)
                    {
                        DockItem old;
                        if (!oldByKey.TryGetValue(exe.ToLowerInvariant() + "|" + name, out old)) old = null;
                        owner = old ?? new DockItem { Kind = DockKind.Running, Path = exe, Name = name, Appear = 0f };
                        owner.Windows.Clear(); owner.Active = false;
                        if (frame && old == null) owner.SetIcon(null);
                        running.Add(owner);
                    }
                }
                owner.Windows.Add(h);
                if (h == fg) owner.Active = true;
            }
            return running;
        }

        static readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The name a program calls itself ("Google Chrome" rather than chrome.exe).</summary>
        public static string FriendlyName(string exe)
        {
            string n;
            if (names.TryGetValue(exe, out n)) return n;
            n = System.IO.Path.GetFileNameWithoutExtension(exe);
            try
            {
                var v = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
                if (!string.IsNullOrEmpty(v.FileDescription) && v.FileDescription.Length < 40) n = v.FileDescription.Trim();
                else if (!string.IsNullOrEmpty(v.ProductName) && v.ProductName.Length < 40) n = v.ProductName.Trim();
            }
            catch { }
            if (exe.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase)) n = "File Explorer";
            names[exe] = n;
            return n;
        }
    }
}
