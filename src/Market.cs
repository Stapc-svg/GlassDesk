// GlassDesk 3.5 - the widget marketplace: find a widget, see exactly what it may do, add it with one click.
//
// The catalog is a folder in GlassDesk's own GitHub repository (marketplace/). index.json lists every widget with the
// SHA-256 of its file; a file that doesn't match is thrown away. New widgets come in as pull requests, so each one is
// looked at before it shows up here. The widgets that came with this version are built in, so it works offline too.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace GlassDesk
{
    internal class StoreItem
    {
        public string Id, Name = "", Author = "", About = "", Category = "Other", Hash = "", Added = ""; public int Bytes, W = 360, H = 170; public bool Featured, Community;
        public WDesign Design; public string Text, Problem; public bool Busy; public WidgetCode Run; public Bitmap Pic; public string PicKey;
        public bool AsksFirst { get { return Design != null && (Design.Hosts.Count > 0 || Design.Uses2.Count > 0 || Opens); } }
        public bool Opens { get { return Design != null && (Design.IsCode ? Market.Says(Design.Code, "open") : MyWidgets.Targets(Design).Count > 0); } }
    }

    internal static class Market
    {
        public const string Site = "https://raw.githubusercontent.com/Stapc-svg/GlassDesk/main/marketplace/", Page = "https://github.com/Stapc-svg/GlassDesk/tree/main/marketplace";
        /// <summary>(3.6) The community server (server/worker.js). Widgets show up there after they were checked.</summary>
        public static string Server = "https://glassdesk-community.glassdeskmarketplace.workers.dev/v1/";
        public const int Terms = 2;      // raise this when the terms change, and everyone is asked again
        const int MaxIndex = 2 * 1024 * 1024, MaxFile = 3 * 1024 * 1024;
        static string Folder { get { return Path.Combine(Settings.Folder, "marketplace"); } }

        public static string Sha(byte[] b) { using (var h = SHA256.Create()) { var sb = new StringBuilder(); foreach (byte x in h.ComputeHash(b)) sb.Append(x.ToString("x2")); return sb.ToString(); } }
        static byte[] BuiltIn(string name) { using (var s = typeof(Market).Assembly.GetManifestResourceStream("GlassDesk.market." + name)) { if (s == null) return null; using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); } } }
        public static bool IsId(string s) { if (string.IsNullOrEmpty(s) || s.Length > 50) return false; foreach (char c in s) if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-')) return false; return true; }

        /// <summary>Reads index.json. Anything odd in it is skipped.</summary>
        public static List<StoreItem> Read(byte[] b)
        {
            var l = new List<StoreItem>(); var o = Js.ParseJson(Encoding.UTF8.GetString(b).TrimStart('\uFEFF')) as JsObj; var ws = o == null ? null : o.Get("widgets") as JsArr; if (ws == null) throw new InvalidDataException("This isn't a marketplace index."); var seen = new HashSet<string>();
            foreach (var x in ws.L)
            {
                var w = x as JsObj; if (w == null) continue; var i = new StoreItem { Id = T(w, "id", 50), Name = T(w, "name", 60), Author = T(w, "author", 40), About = T(w, "about", 300), Category = T(w, "category", 20), Hash = T(w, "sha256", 64).ToLowerInvariant(), Added = T(w, "added", 10), Featured = Js.Truthy(w.Get("featured")) };
                if (!IsId(i.Id) || i.Hash.Length != 64 || i.Name.Length == 0 || !seen.Add(i.Id)) continue; i.Bytes = I(w, "bytes", 0, MaxFile); i.W = I(w, "w", 80, 1200); i.H = I(w, "h", 50, 1200); if (Array.IndexOf(WidgetCode.Categories, i.Category) < 0) i.Category = "Other"; l.Add(i);
            }
            return l;
        }
        static string T(JsObj o, string k, int n) { string s = o.Get(k) as string ?? ""; s = s.Replace("\r", "").Replace("\n", " "); return s.Length > n ? s.Substring(0, n) : s; }
        static int I(JsObj o, string k, int a, int b) { double d = Js.Num(o.Get(k)); return double.IsNaN(d) ? a : (int)Math.Max(a, Math.Min(b, d)); }

        public static List<StoreItem> Offline()
        {
            try { string f = Path.Combine(Folder, "index.json"); var fi = new FileInfo(f); if (fi.Exists && fi.Length < MaxIndex && File.ReadAllText(Path.Combine(Folder, "version.txt")).Trim() == App.Version) return Read(File.ReadAllBytes(f)); } catch { }
            try { var b = BuiltIn("index.json"); if (b != null) return Read(b); } catch (Exception ex) { Program.Log(ex); }
            return new List<StoreItem>();
        }
        /// <summary>The newest list from GitHub (runs in the background). Throws when there is no internet.</summary>
        public static List<StoreItem> Online()
        {
            var b = Get(Site + "index.json", MaxIndex); var l = Read(b);
            try { Directory.CreateDirectory(Folder); File.WriteAllBytes(Path.Combine(Folder, "index.json"), b); File.WriteAllText(Path.Combine(Folder, "version.txt"), App.Version); } catch { }
            return l;
        }
        /// <summary>(3.6) Widgets people published, newest first.</summary>
        public static List<StoreItem> People() { var l = Read(Get(Server + "index.json", MaxIndex)); foreach (var i in l) { i.Community = true; i.Featured = false; } return l; }
        /// <summary>Sends something to the community server. Returns the answer's number (201 = taken, 0 = no connection).</summary>
        static int Post(string what, byte[] b)
        {
            try
            {
                Http.Ready(); var r = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(Server + what); r.Method = "POST"; r.Timeout = r.ReadWriteTimeout = 20000; r.UserAgent = "GlassDesk/" + App.Version; r.AllowAutoRedirect = false; r.ContentType = "text/plain; charset=utf-8"; r.ServicePoint.Expect100Continue = false; r.ContentLength = b.Length; using (var s = r.GetRequestStream()) s.Write(b, 0, b.Length); using (var a = (System.Net.HttpWebResponse)r.GetResponse()) return (int)a.StatusCode;
            }
            catch (System.Net.WebException ex) { var a = ex.Response as System.Net.HttpWebResponse; if (a == null) { Program.Log(ex); return 0; } int n = (int)a.StatusCode; a.Close(); return n; }
        }
        public static int Publish(WDesign d)
        {
            string f = Path.GetTempFileName(); byte[] b; try { MyWidgets.ExportTo(d, f); b = File.ReadAllBytes(f); } finally { try { File.Delete(f); } catch { } } return b.Length > 300 * 1024 ? 413 : Post("submit", b);
        }
        public static bool Report(string id) { return IsId(id) && Post("report", Encoding.UTF8.GetBytes("{\"id\":\"" + id + "\"}")) == 200; }
        static byte[] Get(string url, int max)
        {
            Http.Ready(); var r = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url); r.Timeout = r.ReadWriteTimeout = 15000; r.UserAgent = "GlassDesk/" + App.Version; r.AllowAutoRedirect = false; r.AutomaticDecompression = System.Net.DecompressionMethods.GZip;
            using (var a = (System.Net.HttpWebResponse)r.GetResponse()) { if ((int)a.StatusCode != 200) throw new IOException("The marketplace answered " + (int)a.StatusCode); using (var s = a.GetResponseStream()) using (var ms = new MemoryStream()) { var b = new byte[32768]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { ms.Write(b, 0, n); if (ms.Length > max) throw new IOException("This file is too big"); } return ms.ToArray(); } }
        }
        /// <summary>The widget itself: built in, kept from last time, or downloaded. Only a file with exactly the right SHA-256 is used.</summary>
        public static void Fetch(StoreItem i)
        {
            string file = Path.Combine(Folder, i.Id + ".glasswidget"); byte[] b = BuiltIn(i.Id + ".glasswidget"); if (b == null || Sha(b) != i.Hash) b = null;
            if (b == null) try { if (File.Exists(file) && new FileInfo(file).Length <= MaxFile) { b = File.ReadAllBytes(file); if (Sha(b) != i.Hash) b = null; } } catch { b = null; }
            if (b == null) { b = Get((i.Community ? Server : Site) + "widgets/" + i.Id + ".glasswidget", MaxFile); if (Sha(b) != i.Hash) throw new InvalidDataException(Lang.L("This widget's file isn't the one that was checked, so it wasn't used.")); try { Directory.CreateDirectory(Folder); File.WriteAllBytes(file, b); } catch { } }
            var d = WDesign.Parse(Encoding.UTF8.GetString(b)); d.Imported = true; d.Allowed.Clear(); d.StoreId = i.Id; d.StoreHash = i.Hash; i.Design = d;
        }
        /// <summary>Is this word anywhere in the code, whatever it is used for?</summary>
        public static bool Says(string code, string word) { return System.Text.RegularExpressions.Regex.IsMatch(code, "\\b" + word + "\\b"); }
        /// <summary>What the widget may do, in plain words (icon, text). This is what you agree to when you add it.</summary>
        public static List<string[]> Rights(WDesign d)
        {
            var l = new List<string[]>(); foreach (var h in d.Hosts) l.Add(new[] { "globe", string.Format(Lang.L("Gets data from {0}"), h) }); if (d.Uses2.Contains("music")) l.Add(new[] { "music", Lang.L("Sees which song is playing, and can pause or skip it") }); if (d.Uses2.Contains("weather")) l.Add(new[] { "cloud", Lang.L("Sees your weather and the city you picked") });
            if (d.IsCode ? Says(d.Code, "open") : MyWidgets.Targets(d).Count > 0) l.Add(new[] { "up", Lang.L("Opens pages when you click, and asks you first") }); if (d.IsCode && Says(d.Code, "system")) l.Add(new[] { "chip", Lang.L("Sees how busy your PC is") });
            if (d.Hosts.Count == 0) l.Add(new[] { "check", Lang.L("Can't use the internet") }); l.Add(new[] { "check", Lang.L("Can't see your files or start programs") }); return l;
        }
        // ---- share codes: a whole widget as text you can paste in a chat. Nothing is uploaded anywhere.
        const string CodeHead = "GLASSDESK1."; public const int MaxCode = 60000;
        public static string ToCode(WDesign d)
        {
            string f = Path.GetTempFileName(); try { MyWidgets.ExportTo(d, f); var b = File.ReadAllBytes(f); using (var ms = new MemoryStream()) { using (var z = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionMode.Compress, true)) z.Write(b, 0, b.Length); return CodeHead + Sha(b).Substring(0, 8) + Convert.ToBase64String(ms.ToArray()).Replace('+', '-').Replace('/', '_').TrimEnd('='); } } finally { try { File.Delete(f); } catch { } }
        }
        /// <summary>The widget file inside a share code. Throws InvalidDataException for anything else.</summary>
        public static byte[] FromCode(string s)
        {
            var sb = new StringBuilder(); foreach (char c in s ?? "") if (!char.IsWhiteSpace(c) && c != '`' && c != '\u200b') sb.Append(c); s = sb.ToString(); if (!s.StartsWith(CodeHead, StringComparison.Ordinal) || s.Length > MaxCode * 2) throw new InvalidDataException(Lang.L("This isn't a GlassDesk share code, or a part of it is missing."));
            try
            {
                string sum = s.Substring(CodeHead.Length, 8); s = s.Substring(CodeHead.Length + 8).Replace('-', '+').Replace('_', '/'); s += new string('=', (4 - s.Length % 4) % 4);
                using (var z = new System.IO.Compression.DeflateStream(new MemoryStream(Convert.FromBase64String(s)), System.IO.Compression.CompressionMode.Decompress)) using (var o = new MemoryStream()) { var b = new byte[16384]; int n; while ((n = z.Read(b, 0, b.Length)) > 0) { o.Write(b, 0, n); if (o.Length > MaxFile) throw new InvalidDataException(); } var r = o.ToArray(); if (Sha(r).Substring(0, 8) != sum || !Encoding.UTF8.GetString(r).StartsWith("GlassWidget=", StringComparison.Ordinal)) throw new InvalidDataException(); return r; }
            }
            catch (Exception) { throw new InvalidDataException(Lang.L("This isn't a GlassDesk share code, or a part of it is missing.")); }
        }
        /// <summary>True when an update wants more than the version you have.</summary>
        public static bool WantsMore(WDesign old, WDesign now) { foreach (var h in now.Hosts) if (!old.Hosts.Contains(h)) return true; foreach (var u in now.Uses2) if (!old.Uses2.Contains(u)) return true; return false; }
    }

    internal class MarketForm : PlainForm
    {
        List<StoreItem> all = Market.Offline(); string page = "discover", find = ""; StoreItem open; bool online, loading, failed; float scroll, contentH; RectangleF body; readonly TextBox box; readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 60 }; string toast; int toastAt; bool dirty = true;
        readonly object gate = new object(); int busy;
        float SideW { get { return 210 * k; } }

        public MarketForm(App app) : base(app)
        {
            Text = Lang.L("Widget marketplace"); Center(1120, 760);
            box = new TextBox { BorderStyle = BorderStyle.None, BackColor = T.Dark ? Color.FromArgb(55, 55, 60) : Color.FromArgb(230, 230, 235), ForeColor = Ink, Font = MacType.Is(CT.FontName) && !Native.IsWindows ? Gfx.F("DejaVu Sans", 12.5f * k, FontStyle.Regular) : Gfx.F("Segoe UI", 13.5f * k, FontStyle.Regular) };
            box.TextChanged += delegate { find = box.Text.Trim(); if (find.Length > 0 && page != "all" && page != "mine") page = "all"; open = null; scroll = 0; Invalidate(); }; Controls.Add(box); box.Bounds = new Rectangle((int)(46 * k), (int)(HeadH + 22 * k), (int)(SideW - 66 * k), (int)(20 * k));
            tick.Tick += delegate { if (toast != null && Environment.TickCount - toastAt > 2200) { toast = null; dirty = true; } if (dirty) { dirty = false; Invalidate(); } }; tick.Start(); if (!app.Preview && Agreed) Refresh2();
        }
        protected override void Dispose(bool d) { if (d) { tick.Dispose(); foreach (var i in all) if (i.Pic != null) i.Pic.Dispose(); } base.Dispose(d); }

        bool noPeople;
        bool Agreed { get { return app.Settings.MarketTerms >= Market.Terms; } }
        StoreItem ask;      // the widget you're being warned about
        /// <summary>A card in the middle of a dimmed window. Nothing behind it can be clicked.</summary>
        RectangleF Sheet(Graphics g, float w, float h)
        {
            hits.Clear(); using (var b = new SolidBrush(Color.FromArgb(T.Dark ? 150 : 96, 0, 0, 0))) g.FillRectangle(b, 0, 0, Width, Height); w = Math.Min(w, Width - 40 * k); h = Math.Min(h, Height - 40 * k); var r = new RectangleF((Width - w) / 2, (Height - h) / 2, w, h);
            using (var p = MacCard.Smooth(r, 22 * k)) { using (var b = new SolidBrush(Bg)) g.FillPath(b, p); using (var pen = new Pen(Line)) g.DrawPath(pen, p); } return r;
        }
        void TermsSheet(Graphics g)
        {
            var r = Sheet(g, 660 * k, 650 * k); float x = r.X + 32 * k, w = r.Width - 64 * k, y = r.Y + 28 * k; Say(g, Lang.L("Marketplace terms of service"), 24, "bold", Ink, x, y, w, 0); y += 40 * k; y += Para(g, Lang.L("Please read this before you use the marketplace."), 14, "regular", Sub, x, y, w, 40 * k) + 16 * k;
            string[][] t = { new[] { "star", Lang.L("Widgets come as they are. There's no promise that they work, or that what they show is right.") }, new[] { "check", Lang.L("You choose what you add. Look at what a widget can do first, and only add it if you trust it.") }, new[] { "globe", Lang.L("Some widgets get data from other websites. Those websites see your IP address and have their own rules.") }, new[] { "chart", Lang.L("Don't rely on a widget for decisions about money, health or safety.") }, new[] { "heart", Lang.L("Only share what you made or may share. Nothing harmful, hateful or stolen.") }, new[] { "up", Lang.L("If you publish a widget, its code, its pictures and the name you type become public. It's checked before others see it.") }, new[] { "down", Lang.L("Widgets can be changed or taken out of the marketplace at any time.") } };
            foreach (var l in t) { using (var b = new SolidBrush(Blue)) g.FillEllipse(b, x, y, 28 * k, 28 * k); WRender.Glyph(g, l[0], new RectangleF(x + 7 * k, y + 7 * k, 14 * k, 14 * k), Color.White); y += Math.Max(30 * k, Para(g, l[1], 14, "regular", Ink, x + 42 * k, y + 3 * k, w - 42 * k, 70 * k) + 3 * k) + 18 * k; }
            float by = r.Bottom - 54 * k, bx = Pill(g, Lang.L("Agree and continue"), x + w, by, true, delegate { app.Settings.MarketTerms = Market.Terms; if (!app.Preview) { app.Settings.Save(); Refresh2(); } }); Pill(g, Lang.L("Not now"), bx - 8 * k, by, false, delegate { Close(); });
        }
        void AskSheet(Graphics g, StoreItem i)
        {
            var l = Market.Rights(i.Design); bool update = Mine(i) != null; var r = Sheet(g, 520 * k, (278 + l.Count * 32) * k); float x = r.X + 28 * k, w = r.Width - 56 * k, y = r.Y + 26 * k; Color warn = Sys.Get("orange", T.Dark);
            using (var b = new SolidBrush(warn)) using (var p = MacCard.Smooth(new RectangleF(x, y, 44 * k, 44 * k), 12 * k)) g.FillPath(b, p); using (var pen = new Pen(Color.White, 4 * k) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, x + 22 * k, y + 11 * k, x + 22 * k, y + 24 * k); using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x + 19.4f * k, y + 29.5f * k, 5.2f * k, 5.2f * k);
            Say(g, string.Format(Lang.L(update ? "Update “{0}”?" : "Add “{0}”?"), i.Name), 19, "bold", Ink, x + 58 * k, y + 1 * k, w - 58 * k, 0); Say(g, i.Author.Length > 0 ? string.Format(Lang.L("by {0}"), i.Author) : "", 13, "regular", Sub, x + 58 * k, y + 26 * k, w - 58 * k, 0); y += 62 * k;
            Para(g, Lang.L("Widgets can contain mistakes or show wrong information. Only add this one if you trust who made it."), 14, "regular", Ink, x, y, w, 62 * k); y += 66 * k; Say(g, Lang.L("What it can do"), 13, "semibold", Sub, x, y, w, 0); y += 26 * k;
            foreach (var a in l) { WRender.Glyph(g, a[0], new RectangleF(x + 2 * k, y + 2 * k, 14 * k, 14 * k), a[0] == "check" ? Sys.Get("green", T.Dark) : Blue); Say(g, a[1], 13.5f, "regular", Ink, x + 26 * k, y, w - 26 * k, 0); y += 32 * k; }
            float by = r.Bottom - 54 * k, bx = Pill(g, Lang.L(update ? "Update" : "Add widget"), x + w, by, true, delegate { ask = null; Get(i, true); }); Pill(g, Lang.L("Cancel"), bx - 8 * k, by, false, delegate { ask = null; });
        }

        void Refresh2()
        {
            loading = true; failed = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<StoreItem> l = null, p = null; try { l = Market.Online(); } catch (Exception ex) { Program.Log(new Exception("Marketplace: " + ex.Message, ex)); } try { p = Market.People(); } catch (Exception ex) { Program.Log(new Exception("Community: " + ex.Message, ex)); }
                Later(delegate
                {
                    loading = false; failed = l == null && p == null; online = !failed; noPeople = p == null; var now = l ?? all.FindAll(x => !x.Community); if (p != null) foreach (var i in p) if (!now.Exists(x => x.Id == i.Id)) now.Add(i);
                    foreach (var n in now) { var o = all.Find(x => x.Id == n.Id && x.Hash == n.Hash); if (o != null && o != n) { n.Design = o.Design; n.Run = o.Run; n.Pic = o.Pic; n.PicKey = o.PicKey; } } if (open != null) open = now.Find(x => x.Id == open.Id); ask = null; all = now;
                });
            });
        }
        void Later(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(delegate { a(); dirty = true; })); } catch { } }
        void Toast(string s) { toast = s; toastAt = Environment.TickCount; Invalidate(); }

        /// <summary>Gets the widget's file when its card comes into view.</summary>
        void Want(StoreItem i)
        {
            if (i.Design != null || i.Busy || i.Problem != null) return; if (app.Preview) { try { Market.Fetch(i); } catch (Exception ex) { i.Problem = ex.Message; } return; } if (busy >= 4) return; i.Busy = true; busy++;
            ThreadPool.QueueUserWorkItem(delegate { string p = null; try { Market.Fetch(i); } catch (Exception ex) { p = ex is InvalidDataException ? ex.Message : Lang.L("Can't be loaded right now"); } Later(delegate { busy--; i.Busy = false; i.Problem = p; }); });
        }
        Bitmap Picture(StoreItem i, float s)
        {
            Want(i); if (i.Design == null) return null; string key = s.ToString("0.000") + CT.Dark; if (i.Pic != null && i.PicKey == key) return i.Pic; if (i.Pic != null) i.Pic.Dispose();
            if (i.Design.IsCode && i.Run == null) { i.Run = new WidgetCode(app, i.Design) { Sample = true }; i.Run.Run(CT.Dark); }
            int m = (int)(14 * k); i.Pic = new Bitmap((int)(i.Design.W * s) + 2 * m, (int)(i.Design.H * s) + 2 * m, PixelFormat.Format32bppPArgb); i.PicKey = key;
            using (var g = Graphics.FromImage(i.Pic)) { Gfx.Setup(g); CodePicture.Draw(g, i.Design, i.Run, app, new RectangleF(m, m, i.Design.W * s, i.Design.H * s), s, CT); } return i.Pic;
        }

        // ---- adding and removing ----
        WDesign Mine(StoreItem i) { foreach (var d in app.MyDesigns()) if (d.StoreId == i.Id) return d; return null; }
        void Get(StoreItem i, bool agreed)
        {
            Want(i); if (i.Design == null) return; var have = Mine(i);
            if (have != null && have.StoreHash == i.Hash) { app.SetMineShown(have.Id, !app.IsOnDesktop(have.Id)); Toast(Lang.L(app.IsOnDesktop(have.Id) ? "It's on your desktop" : "Hidden. It's still in your widgets")); return; }
            if (!agreed && (have == null || Market.WantsMore(have, i.Design))) { ask = i; Invalidate(); return; }      // (3.5.1) always a warning first, with what it may do
            var d = i.Design.Clone(); if (have != null) { d.Id = have.Id; foreach (var a in have.Allowed) d.Allowed.Add(a); } else d.Id = WDesign.NewId();
            try { app.PutOnDesktop(d, have == null || app.IsOnDesktop(have.Id)); Toast(Lang.L(have == null ? "It's on your desktop" : "Updated")); } catch (Exception ex) { Program.Log(ex); MessageBox.Show(Lang.L("Couldn't save the widget.") + "\n" + ex.Message, Text); }
        }
        string Word(StoreItem i, out bool main) { var d = Mine(i); main = d == null; if (d == null) return Lang.L("Add"); if (d.StoreHash != i.Hash) { main = true; return Lang.L("Update"); } return Lang.L(app.IsOnDesktop(d.Id) ? "Hide" : "Show"); }

        public void Go(string p, string id) { page = p; open = id == null ? null : all.Find(x => x.Id == id); scroll = 0; Invalidate(); }
        /// <summary>For pictures: adds the widgets of a test server, without waiting.</summary>
        public void WithPeople(string server) { Market.Server = server + "/v1/"; all.AddRange(Market.People()); }
        public string FirstPerson { get { var i = all.Find(x => x.Community); return i == null ? null : i.Id; } }
        public void AskFor(string id) { ask = all.Find(x => x.Id == id); if (ask != null) { Want(ask); if (ask.Design == null) ask = null; } }
        public string TestState { get { return "page=" + page + "\nopen=" + (open == null ? "" : open.Id) + "\ncount=" + all.Count + "\nfind=" + find + "\nmine=" + string.Join(",", app.MyDesigns().ConvertAll(d => d.StoreId + (app.IsOnDesktop(d.Id) ? "+" : "-")).ToArray()) + "\ntoast=" + toast + "\nask=" + (ask == null ? "" : ask.Id) + "\nterms=" + Agreed + "\nonline=" + online + "\n"; } }

        // ---- drawing ----
        static readonly string[] CatIcons = { "clock", "check", "chip", "sun", "chart", "book", "heart", "game", "star" };
        protected override void Body(Graphics g)
        {
            using (var b = new SolidBrush(Side)) g.FillRectangle(b, 0, 0, SideW, Height); using (var pen = new Pen(Line)) g.DrawLine(pen, SideW, 0, SideW, Height);
            Say(g, Lang.L("Marketplace"), 20, "bold", Ink, 20 * k, 20 * k, SideW - 30 * k, 0);
            var sb = new RectangleF(14 * k, HeadH + 14 * k, SideW - 28 * k, 32 * k); Gfx.FillRound(g, box.BackColor, sb, 9 * k); using (var pen = new Pen(Sub, 1.6f * k)) { g.DrawEllipse(pen, sb.X + 10 * k, sb.Y + 9.5f * k, 9 * k, 9 * k); g.DrawLine(pen, sb.X + 18 * k, sb.Y + 17.5f * k, sb.X + 22 * k, sb.Y + 21.5f * k); }
            float y = sb.Bottom + 14 * k; Item(g, ref y, "discover", "star", Lang.L("Discover")); Item(g, ref y, "all", "list", Lang.L("All widgets")); Item(g, ref y, "people", "heart", Lang.L("Community")); Item(g, ref y, "mine", "down", Lang.L("Added")); y += 14 * k; Say(g, Lang.L("Categories"), 11.5f, "semibold", Sub, 20 * k, y, SideW, 0); y += 22 * k;
            for (int i = 0; i < WidgetCode.Categories.Length; i++) { string c = WidgetCode.Categories[i]; if (all.Exists(x => x.Category == c)) Item(g, ref y, "c:" + c, CatIcons[i], Lang.L(c)); }
            float by = Height - 108 * k; Link(g, Lang.L("Add a share code…"), by, delegate { app.AddShared(this); }); by += 24 * k; Link(g, Lang.L("Make your own…"), by, delegate { app.OpenCode(null); }); Link(g, Lang.L("Share a widget…"), by + 24 * k, delegate { ShareMenu(); }); Say(g, loading ? Lang.L("Looking for new widgets…") : failed ? Lang.L("Offline") : online ? string.Format(Lang.L("{0} widgets"), all.Count) : "", 11, "regular", Sub, 20 * k, by + 52 * k, SideW - 30 * k, 0);

            body = new RectangleF(SideW + 1, 0, Width - SideW - 2, Height); var st = g.Save(); g.SetClip(body); int keep = hits.Count;
            if (open != null) Detail(g, open); else List(g);
            float top = scroll > 0 ? 54 * k : 0; if (top > 0) { using (var b = new SolidBrush(Color.FromArgb(246, Bg))) g.FillRectangle(b, body.X, 0, body.Width, top); using (var pen = new Pen(Line)) g.DrawLine(pen, body.X, top, body.Right, top); }
            for (int i = keep; i < hits.Count; i++) hits[i].R = RectangleF.Intersect(hits[i].R, new RectangleF(body.X, top, body.Width, body.Height - top));
            if (open != null) Back(g); if (top > 0) Say(g, open != null ? open.Name : Head(), 14, "semibold", Ink, body.X + 110 * k, 18 * k, body.Width - 220 * k, 1); g.Restore(st);
            if (contentH > body.Height) { float th = Math.Max(40 * k, body.Height * body.Height / contentH); Gfx.FillRound(g, Color.FromArgb(60, T.Dark ? Color.White : Color.Black), new RectangleF(Width - 10 * k, HeadH + (body.Height - HeadH - th - 6 * k) * scroll / Math.Max(1, contentH - body.Height), 5 * k, th), 2.5f * k); }
            if (toast != null) { float tw = WidthOf(g, toast, 13.5f, "semibold") + 40 * k; var tr = new RectangleF(body.X + (body.Width - tw) / 2, Height - 62 * k, tw, 38 * k); Gfx.FillRound(g, T.Dark ? Color.FromArgb(245, 72, 72, 78) : Color.FromArgb(235, 30, 30, 34), tr, 19 * k); Say(g, toast, 13.5f, "semibold", Color.White, tr.X, tr.Y + 9.5f * k, tw, 1); }
            bool over = !Agreed || ask != null; if (box.Visible == over) box.Visible = !over; if (!Agreed) TermsSheet(g); else if (ask != null) AskSheet(g, ask);
        }
        void Item(Graphics g, ref float y, string id, string icon, string text)
        {
            var r = new RectangleF(10 * k, y, SideW - 20 * k, 31 * k); bool on = page == id && open == null; if (on) Gfx.FillRound(g, Blue, r, 8 * k); else if (Hot(r)) Gfx.FillRound(g, Fill, r, 8 * k);
            WRender.Glyph(g, icon, new RectangleF(r.X + 11 * k, r.Y + 8 * k, 15 * k, 15 * k), on ? Color.White : Blue); Say(g, text, 13.5f, on ? "semibold" : "regular", on ? Color.White : Ink, r.X + 36 * k, r.Y + 6.5f * k, r.Width - 40 * k, 0); On(r, delegate { page = id; open = null; scroll = 0; if (find.Length > 0) box.Text = ""; page = id; }); y += 33 * k;
        }
        void Link(Graphics g, string t, float y, Action a) { var r = new RectangleF(20 * k, y, WidthOf(g, t, 12.5f, "semibold"), 20 * k); Say(g, t, 12.5f, "semibold", Hot(r) ? Ink : Blue, r.X, y + 1 * k, SideW - 30 * k, 0); On(r, a); }

        List<StoreItem> Shown()
        {
            if (page == "people") return all.FindAll(x => x.Community); if (page == "mine") return all.FindAll(x => Mine(x) != null); if (page.StartsWith("c:")) return all.FindAll(x => x.Category == page.Substring(2));
            if (find.Length > 0) return all.FindAll(x => (x.Name + " " + x.About + " " + x.Author + " " + x.Category + " " + Lang.L(x.Category)).IndexOf(find, StringComparison.CurrentCultureIgnoreCase) >= 0); return all;
        }
        string Head() { return page == "discover" ? Lang.L("Discover") : page == "people" ? Lang.L("Community") : page == "mine" ? Lang.L("Added") : page.StartsWith("c:") ? Lang.L(page.Substring(2)) : find.Length > 0 ? string.Format(Lang.L("Results for “{0}”"), find) : Lang.L("All widgets"); }
        void Back(Graphics g)
        {
            var back = new RectangleF(body.X + 20 * k, 12 * k, WidthOf(g, Lang.L("Back"), 13.5f, "semibold") + 36 * k, 30 * k); if (Hot(back)) Gfx.FillRound(g, Fill, back, 9 * k); using (var pen = new Pen(Blue, 2 * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawLines(pen, new[] { new PointF(back.X + 16 * k, back.Y + 9 * k), new PointF(back.X + 10 * k, back.Y + 15 * k), new PointF(back.X + 16 * k, back.Y + 21 * k) }); Say(g, Lang.L("Back"), 13.5f, "semibold", Blue, back.X + 24 * k, back.Y + 6 * k, 120 * k, 0); On(back, delegate { open = null; scroll = 0; });
        }
        void List(Graphics g)
        {
            float x = body.X + 28 * k, w = body.Width - 56 * k, y = 20 * k - scroll;
            Say(g, Head(), 26, "bold", Ink, x, y, w - 60 * k, 0); y += 50 * k;
            if (page == "discover") { var f = all.FindAll(i => i.Featured); if (f.Count > 0) { float gap = 20 * k, cw = (w - gap) / 2; for (int i = 0; i < Math.Min(2, f.Count); i++) Hero(g, f[i], new RectangleF(x + i * (cw + gap), y, cw, 268 * k), i); y += 292 * k; } Say(g, Lang.L("More widgets"), 19, "bold", Ink, x, y, w, 0); y += 36 * k; Grid(g, all.FindAll(i => !i.Community && (!f.Contains(i) || f.IndexOf(i) > 1)), x, ref y, w); }
            else { var l = Shown(); if (l.Count == 0) { Say(g, page == "people" ? Lang.L(loading ? "Looking for new widgets…" : noPeople ? "Can't be loaded right now" : "No community widgets yet. Publish the first one!") : page == "mine" ? Lang.L("Widgets you add show up here") : Lang.L("Nothing found"), 15, "semibold", Sub, x, y + 90 * k, w, 1); y += 200 * k; } else Grid(g, l, x, ref y, w); }
            contentH = y + scroll + 16 * k;
        }
        void Backdrop2(Graphics g, RectangleF r, int seed)
        {
            // soft two-color backgrounds, a different pair for each card
            int[][] c = { new[] { 0x5E5CE6, 0xBF5AF2 }, new[] { 0xFF7A4A, 0xEC3468 }, new[] { 0x0A84FF, 0x64D2FF }, new[] { 0x1FA97C, 0x8FD14F }, new[] { 0x3A3F5C, 0x7A86B8 }, new[] { 0xF7A531, 0xF26B5E } }; var q = c[(seed & 0x7fffffff) % c.Length];
            using (var lg = new LinearGradientBrush(RectangleF.Inflate(r, 1, 1), Color.FromArgb(255, Color.FromArgb(q[0])), Color.FromArgb(255, Color.FromArgb(q[1])), 50f)) using (var p = MacCard.Smooth(r, 18 * k)) g.FillPath(lg, p);
        }
        static int Seed(string s) { int h = 7; foreach (char c in s) h = h * 31 + c; return h; }
        void Show3(Graphics g, StoreItem i, RectangleF r, float max)
        {
            float s = Math.Min(max, Math.Min((r.Width - 36 * k) / i.W, (r.Height - 32 * k) / i.H)); var b = Picture(i, s);
            if (b != null) g.DrawImageUnscaled(b, (int)Math.Round(r.X + (r.Width - b.Width) / 2), (int)Math.Round(r.Y + (r.Height - b.Height) / 2)); else Say(g, i.Problem ?? Lang.L("Loading…"), 12, "regular", Color.FromArgb(220, 255, 255, 255), r.X, r.Y + r.Height / 2 - 8 * k, r.Width, 1);
        }
        /// <summary>One line of a longer text: its first sentence if that fits, otherwise as many words as fit.</summary>
        string Fit(Graphics g, string s, float px, float w)
        {
            if (WidthOf(g, s, px, "regular") <= w) return s; int dot = s.IndexOf(". "); if (dot > 0 && WidthOf(g, s.Substring(0, dot + 1), px, "regular") <= w) return s.Substring(0, dot + 1);
            for (int i = s.LastIndexOf(' '); i > 0; i = s.LastIndexOf(' ', i - 1)) { string t = s.Substring(0, i).TrimEnd(',', '.', ' ') + "…"; if (WidthOf(g, t, px, "regular") <= w) return t; } return s;
        }
        void Hero(Graphics g, StoreItem i, RectangleF r, int n)
        {
            var ii = i; Backdrop2(g, r, n == 0 ? 0 : 2); On(r, delegate { open = ii; scroll = 0; }); Show3(g, i, new RectangleF(r.X, r.Y + 8 * k, r.Width, r.Height - 76 * k), k); var foot = new RectangleF(r.X, r.Bottom - 66 * k, r.Width, 66 * k);
            var st = g.Save(); using (var p = MacCard.Smooth(r, 18 * k)) { g.SetClip(foot, CombineMode.Intersect); using (var b = new SolidBrush(Color.FromArgb(56, 0, 0, 0))) g.FillPath(b, p); } g.Restore(st);
            Say(g, i.Name, 16, "semibold", Color.White, r.X + 18 * k, foot.Y + 13 * k, r.Width - 120 * k, 0); Say(g, Fit(g, i.About, 12.5f, r.Width - 124 * k), 12.5f, "regular", Color.FromArgb(215, 255, 255, 255), r.X + 18 * k, foot.Y + 34 * k, r.Width - 120 * k, 0);
            bool m; string t = Word(i, out m); float bw = WidthOf(g, t, 13, "semibold") + 30 * k; var br = new RectangleF(r.Right - bw - 18 * k, foot.Y + 17 * k, bw, 32 * k); Gfx.FillRound(g, Color.FromArgb(Hot(br) ? 255 : 235, 255, 255, 255), br, 16 * k); Say(g, t, 13, "semibold", Color.FromArgb(20, 20, 24), br.X, br.Y + 7 * k, bw, 1); On(br, delegate { Get(ii, false); });
        }
        void Grid(Graphics g, List<StoreItem> l, float x, ref float y, float w)
        {
            float gap = 20 * k; int n = Math.Max(2, (int)((w + gap) / (250 * k))); float cw = (w - gap * (n - 1)) / n, ph = cw * 0.66f, ch = ph + 62 * k;
            for (int i = 0; i < l.Count; i++)
            {
                var it = l[i]; var r = new RectangleF(x + (i % n) * (cw + gap), y + (i / n) * (ch + 10 * k), cw, ch); if (r.Bottom < 0 || r.Y > Height) continue; var pr = new RectangleF(r.X, r.Y, cw, ph);
                Backdrop2(g, pr, Seed(it.Id)); if (Hot(pr)) using (var p = MacCard.Smooth(pr, 18 * k)) using (var b = new SolidBrush(Color.FromArgb(22, 255, 255, 255))) g.FillPath(b, p); Show3(g, it, pr, k * 0.8f); On(new RectangleF(r.X, r.Y, cw, ch), delegate { open = it; scroll = 0; });
                bool m; string t = Word(it, out m); float bw = WidthOf(g, t, 12.5f, "semibold") + 24 * k; var br = new RectangleF(r.Right - bw, pr.Bottom + 12 * k, bw, 28 * k); Gfx.FillRound(g, Hot(br) ? Color.FromArgb(T.Dark ? 60 : 34, T.Dark ? Color.White : Color.Black) : Fill, br, 14 * k); Say(g, t, 12.5f, "semibold", m ? Blue : Sub, br.X, br.Y + 5.5f * k, bw, 1); On(br, delegate { Get(it, false); });
                Say(g, it.Name, 14, "semibold", Ink, r.X + 2 * k, pr.Bottom + 9 * k, cw - bw - 10 * k, 0); Say(g, it.Community ? string.Format(Lang.L("by {0}"), it.Author) : Lang.L(it.Category), 12, "regular", Sub, r.X + 2 * k, pr.Bottom + 29 * k, cw - bw - 10 * k, 0);
            }
            y += ((l.Count + n - 1) / n) * (ch + 10 * k);
        }
        void Detail(Graphics g, StoreItem i)
        {
            Want(i); float x = body.X + 28 * k, w = body.Width - 56 * k, y = 18 * k - scroll;
            y += 44 * k; float ph = Math.Min(330 * k, Math.Max(230 * k, i.H * k + 70 * k)); var pr = new RectangleF(x, y, w, ph); Backdrop2(g, pr, Seed(i.Id)); Show3(g, i, pr, k); y += ph + 22 * k;
            bool m; string t = Word(i, out m); var have = Mine(i); float right = x + w, top = y + 4 * k; if (i.Design != null) right = Pill(g, m && have == null ? Lang.L("Add to desktop") : t, right, top, m, delegate { Get(i, false); }) - 8 * k; if (have != null) { string hid = have.Id; Pill(g, Lang.L("Remove"), right, top, false, delegate { app.DeleteMine(hid); Toast(Lang.L("Removed")); }); }
            Say(g, i.Name, 26, "bold", Ink, x, y, w * 0.6f, 0); Say(g, (i.Author.Length > 0 ? string.Format(Lang.L("by {0}"), i.Author) + "   ·   " : "") + Lang.L(i.Category), 13, "regular", Sub, x, y + 36 * k, w * 0.6f, 0); y += 68 * k; y += Para(g, i.About, 14.5f, "regular", Ink, x, y, Math.Min(w, 620 * k), 200 * k) + 20 * k;
            if (i.Design != null)
            {
                Say(g, Lang.L("What it can do"), 16, "semibold", Ink, x, y, w, 0); y += 30 * k; var l = Market.Rights(i.Design); var br = new RectangleF(x, y, w, l.Count * 40 * k); Gfx.FillRound(g, Side, br, 14 * k);
                for (int n = 0; n < l.Count; n++) { float ry = y + n * 40 * k; bool safe = l[n][0] == "check"; if (n > 0) using (var pen = new Pen(Line)) g.DrawLine(pen, x + 46 * k, ry, br.Right, ry); using (var b = new SolidBrush(safe ? Sys.Get("green", T.Dark) : Blue)) g.FillEllipse(b, x + 14 * k, ry + 9 * k, 22 * k, 22 * k); WRender.Glyph(g, l[n][0], new RectangleF(x + 19.5f * k, ry + 14.5f * k, 11 * k, 11 * k), Color.White); Say(g, l[n][1], 13.5f, "regular", Ink, x + 48 * k, ry + 11 * k, w - 60 * k, 0); } y += br.Height + 18 * k;
                string facts = (i.Bytes / 1024.0).ToString(i.Bytes < 10240 ? "0.0" : "0", CultureInfo.CurrentCulture) + " KB   ·   " + i.W + " × " + i.H + (i.Added.Length > 0 ? "   ·   " + i.Added : ""); float fw = Say(g, facts, 12, "regular", Sub, x, y, w, 0);
                if (i.Community) { string s = Lang.L("Report this widget"); float lw = WidthOf(g, s, 12, "semibold"); var lr = new RectangleF(x + w - lw, y - 3 * k, lw + 4, 22 * k); Say(g, s, 12, "semibold", Hot(lr) ? Ink : Sys.Get("red", T.Dark), lr.X, y, lw + 4, 0); On(lr, delegate { ReportIt(i); }); }
                if (i.Design.IsCode) { string s = Lang.L("See the code"); float lw = WidthOf(g, s, 12, "semibold"); var lr = new RectangleF(x + fw + 20 * k, y - 3 * k, lw, 22 * k); Say(g, s, 12, "semibold", Hot(lr) ? Ink : Blue, lr.X, y, lw + 4, 0); On(lr, delegate { app.OpenCodeCopy(i.Design); }); } y += 30 * k;
            }
            else if (i.Problem != null) { Say(g, i.Problem, 13.5f, "regular", Sys.Get("red", T.Dark), x, y, w, 0); y += 30 * k; }
            contentH = y + scroll + 20 * k;
        }
        void ReportIt(StoreItem i)
        {
            if (app.Preview || MessageBox.Show(string.Format(Lang.L("Report “{0}”? Do this if it's harmful, hateful, stolen or broken."), i.Name), Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            ThreadPool.QueueUserWorkItem(delegate { bool ok = Market.Report(i.Id); Later(delegate { Toast(Lang.L(ok ? "Thanks. It will be looked at." : "Couldn't send it. Try again later.")); }); });
        }
        void ShareMenu()
        {
            var m = app.NewMenu(); int n = 0; foreach (var d in app.MyDesigns()) { if (d.Imported) continue; n++; var dd = d; m.Items.Add(d.Name, null, delegate { app.SubmitWidget(dd, this); }); }
            if (n == 0) m.Items.Add(new ToolStripMenuItem(Lang.L("Make a widget first, then share it here")) { Enabled = false }); m.Items.Add(new ToolStripSeparator()); m.Items.Add(Lang.L("How sharing works…"), null, delegate { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Market.Page) { UseShellExecute = true }); } catch { } }); m.Show(Cursor.Position);
        }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); scroll = Math.Max(0, Math.Min(Math.Max(0, contentH - body.Height), scroll - e.Delta * 0.8f * k)); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Escape) { e.Handled = true; if (ask != null) { ask = null; Invalidate(); } else if (!Agreed) Close(); else if (open != null) { open = null; scroll = 0; Invalidate(); } else if (find.Length > 0) box.Text = ""; else Close(); } }
    }

    /// <summary>Sharing a widget: who made it and what it is, then a code to paste in a chat, or a file. Nothing is uploaded.</summary>
    internal class SubmitForm : PlainForm
    {
        readonly WDesign d; readonly TextBox who, what; string cat; public string FileMade;
        public SubmitForm(App app, WDesign d) : base(app)
        {
            this.d = d.Clone(); Text = Lang.L("Share a widget"); Center(600, 560); cat = d.Category.Length > 0 ? d.Category : "Other"; Func<string, int, bool, TextBox> tb = (v, y, multi) => { var t = new TextBox { Text = v, Multiline = multi, BorderStyle = BorderStyle.None, BackColor = T.Dark ? Color.FromArgb(50, 50, 55) : Color.FromArgb(240, 240, 243), ForeColor = Ink, Font = Gfx.F("Segoe UI", 13.5f * k, FontStyle.Regular), MaxLength = multi ? 300 : 40 }; t.Bounds = new Rectangle((int)(36 * k), (int)(y * k), Width - (int)(72 * k), (int)((multi ? 58 : 20) * k)); Controls.Add(t); return t; };
            who = tb(d.Author.Length > 0 ? d.Author : app.Settings.GitHubUser ?? "", 114, false); what = tb(d.About, 190, true);
        }
        protected override void Body(Graphics g)
        {
            float x = 24 * k, w = Width - 48 * k; Say(g, string.Format(Lang.L("Share “{0}”"), d.Name), 18, "bold", Ink, x, 18 * k, w - 40 * k, 0); Say(g, Lang.L("Your name or nickname"), 12.5f, "semibold", Sub, x, 80 * k, w, 0); Gfx.FillRound(g, who.BackColor, new RectangleF(x, 104 * k, w, 38 * k), 10 * k); Say(g, Lang.L("What it does, in one or two sentences"), 12.5f, "semibold", Sub, x, 156 * k, w, 0); Gfx.FillRound(g, what.BackColor, new RectangleF(x, 180 * k, w, 76 * k), 10 * k); Say(g, Lang.L("Category"), 12.5f, "semibold", Sub, x, 270 * k, w, 0); float cx = x, cy = 294 * k;
            foreach (var c in WidgetCode.Categories) { string cc = c, t = Lang.L(c); float cw = WidthOf(g, t, 12.5f, "semibold") + 24 * k; if (cx + cw > x + w) { cx = x; cy += 34 * k; } var r = new RectangleF(cx, cy, cw, 28 * k); Gfx.FillRound(g, cat == c ? Blue : Hot(r) ? Color.FromArgb(50, Sub) : Fill, r, 14 * k); Say(g, t, 12.5f, "semibold", cat == c ? Color.White : Ink, r.X, r.Y + 5.5f * k, cw, 1); On(r, delegate { cat = cc; }); cx += cw + 7 * k; }
            Para(g, Lang.L("Publish sends this widget to the GlassDesk community, where it's checked before others can see it. Its code, its pictures and the name above become public, and you agree to the marketplace terms. To share it privately, use the code or the file."), 12.5f, "regular", Sub, x, 384 * k, w, 90 * k); if (note != null) Say(g, note, 12.5f, "semibold", bad ? Sys.Get("red", T.Dark) : Blue, x, Height - 80 * k, w, 0); float bx = Pill(g, Lang.L(sending ? "Sending…" : "Publish"), x + w, Height - 52 * k, true, Send); bx = Pill(g, Lang.L("Copy the share code"), bx - 8 * k, Height - 52 * k, false, Copy); Pill(g, Lang.L("Save as a file…"), bx - 8 * k, Height - 52 * k, false, SaveIt);
        }
        string note; bool sending, sent, bad; public string LastCode;
        void Send()
        {
            if (sending || sent || !Filled()) return; if (app.Preview) return; var c = Ready(d, who.Text.Trim(), what.Text.Trim(), cat); sending = true; bad = false; note = null;
            ThreadPool.QueueUserWorkItem(delegate
            {
                int n; try { n = Market.Publish(c); } catch (Exception ex) { Program.Log(ex); n = -1; }
                try { BeginInvoke(new Action(delegate { sending = false; sent = n == 201; bad = !sent; note = Lang.L(Answer(n)); Invalidate(); })); } catch { }
            });
        }
        public static string Answer(int n)
        {
            switch (n)
            {
                case 201: return "Sent. It shows up in the community once it's been checked."; case 409: return "This widget was already sent."; case 413: return "This widget is too big to publish (300 KB at most)."; case 429: return "You've sent a lot of widgets today. Try again tomorrow.";
                case 503: return "Too many widgets are waiting to be checked. Try again in a few days."; case 400: return "This widget can't be published. Check its name and what it does."; default: return "Couldn't send it. Try again later.";
            }
        }
        bool Filled() { if (who.Text.Trim().Length == 0) { who.Focus(); return false; } if (what.Text.Trim().Length < 5) { what.Focus(); return false; } return true; }
        void Copy()
        {
            if (!Filled()) return; try { string c = Market.ToCode(Ready(d, who.Text.Trim(), what.Text.Trim(), cat)); if (c.Length > Market.MaxCode) { note = Lang.L("This widget is too big for a code. Save it as a file instead."); return; } bad = false; LastCode = c; if (!app.Preview) Clipboard.SetText(c); note = Lang.L("Copied. Now paste it in a chat."); }
            catch (Exception ex) { Program.Log(ex); note = Lang.L("Couldn't copy it. Try again."); }
        }
        void SaveIt()
        {
            if (!Filled()) return; using (var dlg = new SaveFileDialog { Filter = Lang.L("GlassDesk widget") + " (*.glasswidget)|*.glasswidget", FileName = Slug(d) + ".glasswidget" })
            { if (dlg.ShowDialog(this) != DialogResult.OK) return; try { MyWidgets.ExportTo(Ready(d, who.Text.Trim(), what.Text.Trim(), cat), dlg.FileName); note = Lang.L("Saved"); } catch (Exception ex) { Program.Log(ex); MessageBox.Show(Lang.L("Couldn't save the file.") + "\n" + ex.Message, Text); } }
        }
        public static WDesign Ready(WDesign d, string who, string what, string cat) { var c = d.Clone(); c.Author = who; c.About = what.Replace("\r", "").Replace("\n", " "); c.Category = cat; return c; }
        static string Slug(WDesign d) { var id = new StringBuilder(); foreach (char ch in d.Name.ToLowerInvariant()) if (ch >= 'a' && ch <= 'z' || ch >= '0' && ch <= '9') id.Append(ch); else if (id.Length > 0 && id[id.Length - 1] != '-') id.Append('-'); string n = id.ToString().Trim('-'); if (n.Length < 3) n = "widget-" + d.Id; return n.Length > 40 ? n.Substring(0, 40).Trim('-') : n; }
    }

    /// <summary>(3.5.1) Where you paste a share code someone sent you.</summary>
    internal class PasteForm : PlainForm
    {
        readonly TextBox t; string note; public byte[] Result;
        public PasteForm(App app) : base(app)
        {
            Text = Lang.L("Add a share code"); Center(520, 330); t = new TextBox { Multiline = true, MaxLength = Market.MaxCode * 2, BorderStyle = BorderStyle.None, BackColor = T.Dark ? Color.FromArgb(50, 50, 55) : Color.FromArgb(240, 240, 243), ForeColor = Ink, Font = Gfx.F("Consolas", 13 * k, FontStyle.Regular) }; t.Bounds = new Rectangle((int)(36 * k), (int)(108 * k), Width - (int)(72 * k), (int)(120 * k)); Controls.Add(t); t.TextChanged += delegate { note = null; Invalidate(); };
        }
        protected override void Body(Graphics g)
        {
            float x = 24 * k, w = Width - 48 * k; Say(g, Lang.L("Add a share code"), 18, "bold", Ink, x, 18 * k, w - 40 * k, 0); Say(g, Lang.L("Paste the code someone sent you"), 12.5f, "semibold", Sub, x, 70 * k, w, 0); Gfx.FillRound(g, t.BackColor, new RectangleF(x, 98 * k, w, 140 * k), 10 * k);
            if (note != null) Say(g, note, 12.5f, "semibold", Sys.Get("red", T.Dark), x, 248 * k, w, 0); float bx = Pill(g, Lang.L("Continue"), x + w, Height - 52 * k, true, delegate { try { Result = Market.FromCode(t.Text); DialogResult = DialogResult.OK; Close(); } catch (InvalidDataException ex) { note = ex.Message; } }); Pill(g, Lang.L("Cancel"), bx - 8 * k, Height - 52 * k, false, Close);
        }
    }
}
