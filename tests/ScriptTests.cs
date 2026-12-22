// GlassDesk - tests for the widget script engine and its limits. Run: sh tests/run.sh
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;

namespace GlassDesk
{
    internal static class ScriptTests
    {
        static int ok, bad;
        static object Run(string code, int steps = 700000, int ms = 1500)
        {
            var it = new Interp(); var got = new List<string>();
            it.Library.Declare("out", new JsFn("out", (i, a) => { got.Add(Js.Str(a.Length > 0 ? a[0] : Undef.V)); return Undef.V; }), true);
            var tree = Parser.Parse(code); it.Budget(steps, ms, delegate { it.Load(tree); return null; });
            return string.Join(" | ", got.ToArray());
        }
        static void Is(string code, string want)
        {
            string got; try { got = (string)Run(code); } catch (ScriptError ex) { got = "ERROR line " + ex.Line + ": " + ex.Message; } catch (Exception ex) { got = "CRASH " + ex; }
            if (got == want) ok++; else { bad++; Console.WriteLine("FAIL  " + code.Replace("\n", "⏎") + "\n      want: " + want + "\n      got:  " + got); }
        }
        /// <summary>Must stop with a ScriptError (never a crash), quickly, and without eating memory.</summary>
        static void Stops(string name, string code, string contains = "")
        {
            var w = Stopwatch.StartNew(); long m0 = GC.GetTotalMemory(true); string got;
            try { got = "ran: " + Run(code); } catch (ScriptError ex) { got = ex.Message + " (line " + ex.Line + ")"; } catch (Exception ex) { got = "CRASH " + ex.GetType().Name + " " + ex.Message; }
            long mb = (GC.GetTotalMemory(false) - m0) >> 20; bool good = !got.StartsWith("ran") && !got.StartsWith("CRASH") && got.Contains(contains) && w.ElapsedMilliseconds < 2500 && mb < 200;
            if (good) ok++; else bad++;
            Console.WriteLine((good ? "stopped  " : "FAIL     ") + name + ": " + (got.Length > 110 ? got.Substring(0, 110) : got) + "  [" + w.ElapsedMilliseconds + " ms, " + mb + " MB]");
        }
        static string Rep(string s, int n) { var b = new System.Text.StringBuilder(); for (int i = 0; i < n; i++) b.Append(s); return b.ToString(); }

        static int Main()
        {
            // ---- the language
            Is("out(1 + 2 * 3)", "7"); Is("out('a' + 1 + 2)", "a12"); Is("out(0.1 + 0.2)", "0.3"); Is("out(7 % 3, 1); out(2 ** 3 ** 2)", "1 | 512"); Is("out(-7 % 3)", "-1"); Is("out(1/0); out(0/0)", "Infinity | NaN");
            Is("let a = 5; a += 3; a++; out(a)", "9"); Is("const {x, y: z = 4, ...q} = {x: 1}", "ERROR line 1: I expected a name before “...”."); Is("const {x, y: z = 4} = {x: 1}; out(x + z)", "5"); Is("let [a, , b = 9, ...r] = [1, 2, undefined, 4, 5]; out(`${a},${b},${r.length}`)", "1,9,2");
            Is("const f = (a, b = 2, ...c) => a + b + c.length; out(f(1)); out(f(1, 1, 1, 1))", "3 | 4"); Is("function fib(n) { return n < 2 ? n : fib(n - 1) + fib(n - 2) } out(fib(15))", "610"); Is("out(add(2, 3)); function add(a, b) { return a + b }", "5");
            Is("let s = ''; for (let i = 0; i < 5; i++) { if (i == 1) continue; if (i == 4) break; s += i } out(s)", "023"); Is("const f = []; for (let i = 0; i < 3; i++) f.push(() => i); out(f.map(g => g()).join())", "0,1,2"); Is("let n = 0; while (true) { if (++n > 9) break } out(n)", "10"); Is("let n = 0; do { n++ } while (n < 3); out(n)", "3");
            Is("for (const [k, v] of Object.entries({a: 1, b: 2})) out(k + v)", "a1 | b2"); Is("for (const k in {q: 1, w: 2}) out(k)", "q | w"); Is("for (const c of 'hi') out(c)", "h | i");
            Is("out([3, 1, 2].sort().join()); out([10, 9, 1].sort((a, b) => a - b).join()); out([1, 2, 3].reverse().join('-'))", "1,2,3 | 1,9,10 | 3-2-1"); Is("out([1,2,3,4].filter(x => x % 2 == 0).map(x => x * x).reduce((a, b) => a + b, 0))", "20"); Is("out([1,2,3].includes(2)); out([1,[2,3]].flat().length); out([5,6].indexOf(6)); out([1,2,3,4].slice(-2).join()); out([1,2,3].at(-1))", "true | 3 | 1 | 3,4 | 3");
            Is("const a = [1,2,3,4,5]; const r = a.splice(1, 2, 'x'); out(a.join()); out(r.join())", "1,x,4,5 | 2,3"); Is("out(Math.max(...[1, 9, 3])); out([...'ab', 1].length)", "9 | 3"); Is("const o = {a: 1, ['b' + 1]: 2, c() { return 3 }, ...{d: 4}}; out(o.b1 + o.c() + o.d); out(JSON.stringify(o))", "9 | {\"a\":1,\"b1\":2,\"d\":4}");
            Is("let o = null; out(o?.a.b.c); out(o ?? 'none'); out({a: {b: 1}}?.a?.b); out(o?.f())", "undefined | none | 1 | undefined"); Is("let a = 0; a ||= 5; a &&= 6; let b; b ??= 7; out(a + b)", "13"); Is("out('5' == 5); out('5' === 5); out(null == undefined); out(null === undefined)", "true | false | true | false");
            Is("out('Hello'.toUpperCase().slice(1, 3)); out('a-b-c'.split('-').length); out('abc'.padStart(5, '0')); out(' x '.trim()); out('aXbX'.replaceAll('X', '.')); out('é'.length)", "EL | 3 | 00abc | x | a.b. | 1"); Is("out((3.14159).toFixed(2)); out(parseInt('42px')); out(parseFloat('1.5em')); out(Number('')); out(isNaN(Number('x')))", "3.14 | 42 | 1.5 | 0 | true");
            Is("const d = new Date(2026, 11, 25, 9, 5); out(d.getMonth() + '/' + d.getDate() + ' ' + d.getHours()); out(new Date(2026, 0, 32).getMonth()); out(Math.round((new Date(2026,11,25) - new Date(2026,11,20)) / 864e5))", "11/25 9 | 1 | 5");
            Is("switch (3) { case 1: out('no'); break; case 3: out('yes'); case 4: out('fall'); break; default: out('no') }", "yes | fall"); Is("switch (9) { case 1: out('no'); default: out('def') }", "def"); Is("try { throw new Error('boom') } catch (e) { out(e.message) } finally { out('f') }", "boom | f"); Is("try { null.x } catch (e) { out('caught') }", "caught"); Is("function f() { try { return 1 } finally { out('fin') } } out(f())", "fin | 1");
            Is("out(typeof 1 + typeof 'a' + typeof nope + typeof null + typeof (() => 1))", "numberstringundefinedobjectfunction"); Is("let a = 1\nlet b = 2\nout(a + b)\n", "3"); Is("function f() {\n return\n 5 }\nout(f())", "undefined"); Is("const c = (() => { let n = 0; return () => ++n })(); c(); out(c())", "2"); Is("out(JSON.parse('{\"a\":[1,{\"b\":\"\\\\u0041\"}]}').a[1].b)", "A"); Is("/* hi */ out(`a${1 + `b${2}`}c`) // bye", "a1b2c"); Is("out(0xff); out(1_000); out(1e3)", "255 | 1000 | 1000"); Is("out((5 & 3) + (5 | 3) + (5 ^ 3)); out(1 << 4); out(~~7.9)", "14 | 16 | 7"); Is("out('b' in {b: 1}); const o = {b: 1}; delete o.b; out('b' in o)", "true | false"); Is("const x = 1; { const x = 2; out(x) } out(x)", "2 | 1");
            // ---- mistakes are explained, with the right line
            Is("let a = 1\nlet b = c + 1", "ERROR line 2: “c” doesn't exist."); Is("const a = 1\n\na = 2", "ERROR line 3: “a” is a const, so it can't change. Use let instead."); Is("function f() {\n  out(1)\n", "ERROR line 1: This { never closes: it needs a }."); Is("out(1", "ERROR line 1: I expected “,” before the end of the script."); Is("let a = null\nout(a.b)", "ERROR line 2: “a” is empty (null), so it has no “b”."); Is("class A {}", "ERROR line 1: “class” isn't supported in widgets."); Is("await load('x')", "ERROR line 1: “await” isn't supported in widgets."); Is("document.write('x')", "ERROR line 1: “document” doesn't exist. Widgets aren't web pages: draw with text(), rect(), circle()…"); Is("let q = 'abc", "ERROR line 1: This text never ends: it needs a closing '."); Is("[1,2].nope()", "ERROR line 1: There's no “nope()” on a list.");
            Console.WriteLine("language: " + ok + " ok, " + bad + " failed\n");

            // ---- attacks: everything must stop by itself
            Stops("endless loop", "while (true) {}", "too long"); Stops("endless for", "for (;;) ;", "too long"); Stops("endless loop inside try", "while (true) { try { while (true) {} } catch (e) {} }", "too long"); Stops("endless recursion", "function f() { return f() } f()", "too many times"); Stops("recursion inside try", "function f() { try { f() } catch (e) { f() } } f()"); Stops("mutual recursion with arguments", "const a = x => b([x, x]), b = x => a({x}); a(1)");
            Stops("text bomb", "let s = 'x'; while (true) s += s", "long"); Stops("text bomb with repeat", "'x'.repeat(1e9)", "long"); Stops("text bomb with padStart", "let s=''; for (let i = 0; i < 1e6; i++) s += 'x'.padStart(200000)", "long"); Stops("replaceAll bomb", "let s = 'a'.repeat(200000); s.replaceAll('a', 'b'.repeat(1000))", "long"); Stops("list bomb", "const a = []; while (true) a.push(a)", "long"); Stops("list bomb with spread", "let a = [1]; while (true) a = [...a, ...a]", "long"); Stops("list bomb with index", "const a = []; a[1e9] = 1; out(a.length); while(true){}"); Stops("new Array(1e9)", "new Array(1e9)", "long"); Stops("Array.from", "Array.from({length: 1e12})", "long"); Stops("list bomb with flat", "let a = [1]; while (true) a = [a, a, a, a].flatMap(x => x)", "long"); Stops("many big lists", "const k = []; while (true) k.push(Array.from({length: 20000}))");
            Stops("nested lists as text", "let a = []; for (let i = 0; i < 5000; i++) a = [a, a]; while (true) String(a)"); Stops("huge lists as text", "const z = Array.from({length: 20000}); const y = Array.from({length: 9}, () => z); const x = [y, y, y]; while (true) String(x) + `${x}`"); Stops("huge lists joined with +", "const z = Array.from({length: 20000}); while (true) z + z"); Stops("circular JSON", "const a = {}; a.a = a; JSON.stringify(a)", "nested"); Stops("sort that lies", "const a = Array.from({length: 20000}, (x, i) => i); while (true) a.sort(() => Math.random() - 0.5)", "long"); Stops("find-grow", "const a = [1]; a.forEach(x => { while (true) a.push(1) })", "long"); Stops("deep JSON", "JSON.parse('['.repeat(100000))", "deep"); Stops("deep brackets", Rep("(", 20000) + "1" + Rep(")", 20000), "deep"); Stops("deep lists in code", Rep("[", 50000), "deep"); Stops("long chain of dots", "let a = {}; a" + Rep(".a", 50000)); Stops("very long sum", "out(1" + Rep("+1", 60000) + ")"); Stops("many nots", Rep("!", 50000) + "1", "deep"); Stops("nested templates", Rep("`${", 5000) + "1" + Rep("}`", 5000)); Stops("nested functions", Rep("(()=>", 5000) + "1" + Rep(")", 5000), "deep"); Stops("deep else-if", Rep("if (0) {} else ", 5000) + "{}", "deep"); Stops("a megabyte of script", Rep("out(1);", 200000), "long"); Stops("deep power", "out(1" + Rep("**1", 20000) + ")", "deep"); Stops("nested ternaries", "out(" + Rep("1?1:", 10000) + "1)", "deep");
            // ---- there is no way out
            foreach (var c in new[] { "(1).constructor('return 1')()", "''.constructor.constructor('x')()", "[].constructor.prototype", "(() => 1).constructor('alert(1)')()", "Object.getPrototypeOf({})", "globalThis.x", "window.location", "require('fs')", "process.exit()", "eval('1')", "new Function('return 1')()", "import('fs')", "System.IO.File.ReadAllText('c:/')", "new ActiveXObject('WScript.Shell')", "this.x", "fetch('file:///c:/')", "Math.floor.Native(1)", "Date.GetType()", "({}).GetType()", "''.GetType()", "out.Native.Target.x", "Math.floor = 1", "__proto__.x = 1" }) Stops("escape " + c, c);
            Is("out(({}).constructor); out((1).constructor); out(''.__proto__); out(({}).__proto__); out(Math.floor.Native); out(Math.floor.Props)", "undefined | undefined | undefined | undefined | undefined | undefined"); Is("const Math2 = Math; try { Math2.floor = () => 666 } catch (e) { out('no') } out(Math.floor(2.7))", "no | 2");
            // ---- a script that slowly collects data is caught
            { var it = new Interp(); it.Budget(700000, 1500, delegate { it.Load(Parser.Parse("const keep = []; function draw() { const a = []; for (let i = 0; i < 9000; i++) a.push({i}); keep.push(a) }")); return null; }); object f; it.Globals.Try("draw", out f); int n = 0; while (!it.TooHeavy && n < 400) { it.Budget(700000, 1500, () => it.Call((JsFn)f, new object[0], 0)); n++; } bool g = it.TooHeavy; if (g) ok++; else bad++; Console.WriteLine((g ? "stopped  " : "FAIL     ") + "slow collector after " + n + " runs"); }
            // ---- web addresses
            Func<string, string, bool> allow = (u, h) => WidgetNet.Allowed(new Uri(u), new List<string>(h.Split('|')));
            Action<string, bool, bool> chk = (n, got, want) => { if (got == want) ok++; else { bad++; Console.WriteLine("FAIL  " + n); } };
            chk("listed", allow("https://api.a.com/x", "api.a.com"), true); chk("http", allow("http://api.a.com/x", "api.a.com"), false); chk("other host", allow("https://evil.com/api.a.com", "api.a.com"), false); chk("suffix trick", allow("https://api.a.com.evil.com/", "api.a.com"), false); chk("user trick", allow("https://api.a.com@evil.com/", "api.a.com"), false); chk("user:pass", allow("https://u:p@api.a.com/", "api.a.com"), false); chk("port", allow("https://api.a.com:8443/", "api.a.com"), false); chk("ip", allow("https://127.0.0.1/", "127.0.0.1"), false); chk("file", allow("file:///c:/x", "x"), false); chk("caps", allow("https://API.A.com/", "api.a.com"), true);
            chk("host ip", WidgetNet.IsHost("127.0.0.1"), false); chk("host localhost", WidgetNet.IsHost("localhost"), false); chk("host slash", WidgetNet.IsHost("a.com/x"), false); chk("host ok", WidgetNet.IsHost("api.coinbase.com"), true); chk("host hex ip", WidgetNet.IsHost("0x7f.1"), false);
            foreach (var ip in new[] { "127.0.0.1", "10.1.2.3", "192.168.1.1", "172.20.0.1", "169.254.169.254", "100.100.1.1", "0.0.0.0", "::1", "fe80::1", "fd00::1", "::ffff:192.168.0.1", "224.0.0.1" }) chk("private " + ip, WidgetNet.Private(IPAddress.Parse(ip)), true);
            foreach (var ip in new[] { "8.8.8.8", "1.1.1.1", "172.32.0.1", "2606:4700::1111" }) chk("public " + ip, WidgetNet.Private(IPAddress.Parse(ip)), false);
            Console.WriteLine("\n" + ok + " passed, " + bad + " failed"); bad += WidgetTests.Run(); return bad == 0 ? 0 : 1;
        }
    }
}
