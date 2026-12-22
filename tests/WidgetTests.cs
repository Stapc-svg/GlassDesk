// GlassDesk - tests for what a code widget may do on the desktop, and for the marketplace's file check.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;

namespace GlassDesk
{
    internal static class WidgetTests
    {
        static int ok, bad;
        static void Chk(string name, bool good, string info) { if (good) ok++; else bad++; Console.WriteLine((good ? "ok       " : "FAIL     ") + name + (good ? "" : ": " + info)); }
        static WDesign D(string code, bool stranger, string hosts) { var d = new WDesign { Code = code, Name = "Test", Imported = stranger, Id = WDesign.NewId() }; if (hosts.Length > 0) d.Hosts = new List<string>(hosts.Split('|')); return d; }
        static WidgetCode Go(App app, WDesign d) { var w = new WidgetCode(app, d); w.Run(true); using (var b = new Bitmap(360, 170)) using (var g = Graphics.FromImage(b)) w.Paint(g, new RectangleF(0, 0, 360, 170), 1, app.CardTheme, null); return w; }
        static void Says(App app, string name, string code, bool stranger, string hosts, string want) { var w = Go(app, D(code, stranger, hosts)); Chk(name, w.Error != null && w.Error.Contains(want), "said: " + (w.Error ?? "(nothing)")); }

        public static int Run()
        {
            Console.WriteLine("\nwidgets:"); var app = new App(true); app.StartPreview(true);
            // ---- remembering
            var d = D("function draw() { text(store.get('n', 0), 0, 0); tap(0, 0, 50, 50, () => store.set('n', store.get('n', 0) + 1)) }", true, "");
            var w = Go(app, d); w.Click(new PointF(5, 5)); w.Click(new PointF(5, 5)); w.Click(new PointF(200, 5)); w.SaveStore(true); string file = Path.Combine(WDesign.Folder, d.Id + ".data");
            Chk("what a widget keeps is written down", File.Exists(file) && File.ReadAllText(file).Contains("2"), File.Exists(file) ? File.ReadAllText(file) : "no file");
            var again = Go(app, d); again.Click(new PointF(5, 5)); again.SaveStore(true); Chk("and is there after a restart", File.ReadAllText(file).Contains("3"), File.ReadAllText(file));
            File.WriteAllText(file, "{broken"); Chk("a broken file doesn't break the widget", Go(app, d).Error == null, ""); File.Delete(file);
            Says(app, "no room for endless saving", "function draw() { store.set('x', 'y'.repeat(70000)) }", true, "", "60,000");
            // ---- the internet
            Says(app, "a site that isn't listed", "function draw() { load('https://evil.example.com/x') }", true, "api.example.com", "sites");
            Says(app, "the script can't add sites by itself", "widget({ sites: ['evil.example.com'] })\nfunction draw() { load('https://evil.example.com/x') }", true, "", "sites");
            Says(app, "http without the s", "function draw() { load('http://api.example.com/x') }", true, "api.example.com", "https");
            // ---- opening things
            Says(app, "opening pages without a click", "function draw() { open('https://example.com') }", true, "", "click");
            var o = D("function draw() { tap(0, 0, 50, 50, () => open('C:/Windows/System32/calc.exe')) }", true, ""); w = Go(app, o); w.Click(new PointF(5, 5)); Chk("someone else's widget starting a program", w.Error != null && w.Error.Contains("web pages"), "said: " + w.Error);
            foreach (var u in new[] { "file:///C:/x.exe", "ms-settings:", "javascript:alert(1)", "\\\\server\\share\\x.exe", "  C:/x.bat" }) { o = D("function draw() { tap(0, 0, 50, 50, () => open(" + Js.ToJson(u) + ")) }", true, ""); w = Go(app, o); w.Click(new PointF(5, 5)); Chk("opening " + u.Trim(), w.Error != null, "not stopped"); }
            Says(app, "music without asking for it", "function draw() { music() }", true, "", "uses"); Says(app, "weather without asking for it", "function draw() { weather() }", true, "", "uses");
            // ---- drawing
            Says(app, "endless drawing", "function draw() { while (true) rect(0, 0, 5, 5) }", true, "", "too"); Says(app, "a draw() that never ends", "function draw() { while (true) {} }", true, "", "too long");
            foreach (var c in new[] { "text('x', 1e300, -1e300, { size: 1e300 })", "circle(NaN, 0/0, Infinity)", "rect(0, 0, -50, -50, { radius: -5 })", "line(0, 0, 0, 0, { line: -1 })", "shape([])", "shape([[1]])", "ring(0, 0, 0, 5)", "ring(50, 50, 40, 1e9)", "bar(0, 0, 0, 2)", "text(null, 0, 0, null)", "icon('nope', 0, 0, 1e9)", "background({ gradient: [] })", "rect(0,0,9,9,{ color: gradient([1,2]) })", "text('😀'.repeat(500), 0, 0, { width: 1, wrap: true })" })
            { w = Go(app, D("function draw() { " + c + " }", true, "")); Chk("odd numbers: " + c, w.Error == null || w.ErrorLine == 1, w.Error); }
            // ---- a file someone changed by hand
            string path = Path.Combine(Path.GetTempPath(), "t.glasswidget"); File.WriteAllText(path, "GlassWidget=1\nName=Bad\nSize=170,170\nImported=0\nAllowed=C:/x.exe\nSites=127.0.0.1|localhost|a.com/x|good.example.com\nRefresh=-5\nCode=function draw() {}\n");
            var im = MyWidgets.Import(path); Chk("an imported file can't call itself yours", im.Imported && im.Allowed.Count == 0, im.Imported + " " + im.Allowed.Count); Chk("odd sites are dropped", string.Join(",", im.Hosts.ToArray()) == "good.example.com", string.Join(",", im.Hosts.ToArray())); Chk("a sensible refresh", im.Refresh >= 1, im.Refresh + "");
            // ---- the marketplace
            var l = Market.Read(Encoding.UTF8.GetBytes("{\"version\":1,\"widgets\":[{\"id\":\"../../evil\",\"name\":\"x\",\"sha256\":\"" + new string('a', 64) + "\"},{\"id\":\"ok\",\"name\":\"ok\"},5,{\"id\":\"fine\",\"name\":\"Fine\",\"sha256\":\"" + new string('a', 64) + "\",\"category\":\"Nope\",\"w\":99999}]}"));
            Chk("a bad list is cleaned", l.Count == 1 && l[0].Id == "fine" && l[0].Category == "Other" && l[0].W <= 1200, l.Count + "");
            var all = Market.Offline(); Chk("the built-in list", all.Count >= 14, all.Count + ""); foreach (var i in all) Market.Fetch(i); Chk("every built-in widget matches its checksum", all.TrueForAll(i => i.Design != null && i.Design.Imported && i.Design.Allowed.Count == 0), "");
            string cache = Path.Combine(Settings.Folder, "marketplace"); Directory.CreateDirectory(cache); File.WriteAllText(Path.Combine(cache, "fine.glasswidget"), "GlassWidget=1\nName=Changed\nSize=170,170\nCode=function draw() {}\n");
            string said = null; try { Market.Fetch(l[0]); } catch (Exception ex) { said = ex.GetType().Name; } Chk("a file that was swapped isn't used", l[0].Design == null && said != null, "it was used");
            var a1 = all.Find(i => i.Id == "moon").Design; var a2 = a1.Clone(); a2.Hosts.Add("new.example.com"); Chk("an update that wants more asks again", Market.WantsMore(a1, a2) && !Market.WantsMore(a2, a1), "");
            // ---- share codes, and what a new install starts with
            string code = Market.ToCode(SubmitForm.Ready(a1, "Me", "The moon", "Fun")); File.WriteAllBytes(path, Market.FromCode("  `" + code.Substring(0, 40) + "\n" + code.Substring(40) + "` ")); var back = MyWidgets.Import(path); Chk("a share code brings back the same widget", back.Code == a1.Code && back.Author == "Me" && back.Imported && back.Allowed.Count == 0, "different");
            using (var ms = new MemoryStream()) { using (var z = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionMode.Compress, true)) z.Write(new byte[50000000], 0, 50000000); foreach (var c in new[] { "", "hello", "GLASSDESK1.", "GLASSDESK1.!!!!", code.Substring(0, code.Length / 2), "GLASSDESK1." + Convert.ToBase64String(ms.ToArray()) }) { bool no = false; try { Market.FromCode(c); } catch (InvalidDataException) { no = true; } Chk("a bad code: " + (c.Length > 24 ? c.Substring(0, 24) + "… (" + c.Length + ")" : c), no, "it was taken"); } }
            var fresh = new Settings(); Chk("a new install shows only widgets", !fresh.DockOn && !fresh.ShowFences && !fresh.HideDesktopIcons && fresh.ShowClock && fresh.MarketTerms == 0, "");
            fresh.DockOn = fresh.ShowFences = fresh.HideDesktopIcons = true; fresh.MarketTerms = 1; fresh.Save(); fresh = Settings.Load(); Chk("people who update keep their dock and fences", fresh.DockOn && fresh.ShowFences && fresh.HideDesktopIcons && fresh.MarketTerms == 1, "");
            // ---- the community server (only when a local copy is running)
            string srv = Environment.GetEnvironmentVariable("GLASSDESK_TEST_SERVER"); if (!string.IsNullOrEmpty(srv))
            {
                Market.Server = srv + "/v1/"; var mine = SubmitForm.Ready(a1, "Ana \u05d0", "Shows the moon \u2605", "Fun"); int n = Market.Publish(mine); Chk("publish a code widget", n == 201, n + ""); n = Market.Publish(mine); Chk("the same one twice", n == 409, n + ""); var st = MyWidgets.Template("stats"); n = Market.Publish(SubmitForm.Ready(st, "Ana", "Made of blocks", "System")); Chk("publish a Studio widget", n == 201, n + "");
                Chk("nothing shows before it's approved", Market.People().Count == 0, ""); using (var wc = new System.Net.WebClient()) { wc.Headers["X-Password"] = "correct horse battery"; var li = (JsArr)((JsObj)Js.ParseJson(wc.UploadString(srv + "/admin/api", "{\"do\":\"list\",\"state\":\"waiting\"}"))).Get("widgets"); foreach (JsObj jo in li.L) { wc.Headers["X-Password"] = "correct horse battery"; wc.UploadString(srv + "/admin/api", "{\"do\":\"move\",\"state\":\"approved\",\"id\":\"" + jo.Get("id") + "\"}"); } }
                System.Threading.Thread.Sleep(300); var pl = Market.People(); foreach (var i in pl) Market.Fetch(i); Chk("both come back whole", pl.Count == 2 && pl.TrueForAll(i => i.Community && i.Design != null && i.Design.Imported) && pl.Exists(i => i.Author == "Ana \u05d0" && i.Design.Code == a1.Code) && pl.Exists(i => i.Design.Blocks.Count == st.Blocks.Count), pl.Count + ""); Chk("report", Market.Report(pl[0].Id) && !Market.Report("../x"), "");
                Market.Server = "http://127.0.0.1:9/v1/"; Chk("no connection is said calmly", Market.Publish(mine) == 0, "");
            }
            Console.WriteLine("\nwidgets: " + ok + " passed, " + bad + " failed"); return bad;
        }
    }
}
