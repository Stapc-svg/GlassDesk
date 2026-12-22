// GlassDesk 3.5 - the small script language that widgets written in code use.
//
// It reads like JavaScript (let, functions, arrows, arrays, objects, template strings...), but it is our own
// interpreter: a script is walked step by step inside GlassDesk and is never turned into a program. It can only use
// what is handed to it (see WidgetCode.cs). There is no way to reach files, programs, the registry or .NET from it.
// Every run has a budget: steps, time, nesting and memory. A script that goes over is stopped, and GlassDesk carries on.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace GlassDesk
{
    /// <summary>Something went wrong in a script. Line is 1-based (0 = unknown). Fatal ones can't be caught by the script.</summary>
    internal class ScriptError : Exception
    {
        public int Line; public bool Fatal;
        public ScriptError(string msg, int line) : base(msg) { Line = line; }
        public ScriptError(string msg, int line, bool fatal) : base(msg) { Line = line; Fatal = fatal; }
    }
    internal class ScriptThrow : Exception { public object Value; public int Line; public ScriptThrow(object v, int line) : base(Js.Str(v)) { Value = v; Line = line; } }

    /// <summary>JavaScript's "undefined".</summary>
    internal sealed class Undef { public static readonly Undef V = new Undef(); public override string ToString() { return "undefined"; } }

    internal class JsObj
    {
        public readonly Dictionary<string, object> P = new Dictionary<string, object>();
        public readonly List<string> Keys = new List<string>();
        public bool Frozen;
        public object Get(string k) { object v; return P.TryGetValue(k, out v) ? v : Undef.V; }
        public void Set(string k, object v)
        {
            if (Frozen) return;
            if (!P.ContainsKey(k)) { if (Keys.Count >= Js.MaxItems) throw new ScriptError("This object has too many values.", 0, true); Keys.Add(k); }
            P[k] = v;
        }
        public bool Remove(string k) { if (Frozen || !P.Remove(k)) return false; Keys.Remove(k); return true; }
        public JsObj With(string k, object v) { Set(k, v); return this; }
    }
    internal class JsDate : JsObj { public DateTime D; public JsDate(DateTime d) { D = d; } }
    internal class JsArr { public readonly List<object> L; public JsArr() { L = new List<object>(); } public JsArr(List<object> l) { L = l; } }

    internal delegate object NativeFn(Interp it, object[] a);
    internal class JsFn
    {
        public string Name = "";
        public NativeFn Native;
        public FnNode Node; public Env Scope;       // a function written in the script
        public JsObj Props;                         // Math.floor and friends live on objects, Number.isInteger on functions
        public JsFn() { }
        public JsFn(string name, NativeFn n) { Name = name; Native = n; }
    }

    /// <summary>Turning values into text, numbers and yes/no the way JavaScript does.</summary>
    internal static class Js
    {
        public const int MaxItems = 20000, MaxText = 200000;

        public static double Num(object v)
        {
            if (v is double) return (double)v;
            if (v is bool) return (bool)v ? 1 : 0;
            if (v == null) return 0;
            var s = v as string;
            if (s != null)
            {
                s = s.Trim(); if (s.Length == 0) return 0;
                double d; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : double.NaN;
            }
            var dt = v as JsDate; if (dt != null) return Ms(dt.D);
            return double.NaN;
        }
        static readonly DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public static double Ms(DateTime d) { return Math.Floor((d.ToUniversalTime() - epoch).TotalMilliseconds); }
        public static DateTime FromMs(double ms)
        {
            if (double.IsNaN(ms) || Math.Abs(ms) > 6e13) return DateTime.MinValue;
            return epoch.AddMilliseconds(ms).ToLocalTime();
        }
        public static string NumStr(double d)
        {
            if (double.IsNaN(d)) return "NaN";
            if (double.IsPositiveInfinity(d)) return "Infinity";
            if (double.IsNegativeInfinity(d)) return "-Infinity";
            if (d == Math.Floor(d) && Math.Abs(d) < 1e15) return ((long)d).ToString(CultureInfo.InvariantCulture);
            string s = d.ToString("0.###############", CultureInfo.InvariantCulture);
            return s == "0" || s == "-0" ? d.ToString("R", CultureInfo.InvariantCulture) : s;
        }
        public static string Str(object v) { return Str(v, 0); }
        static string Str(object v, int depth)
        {
            if (v == null) return "null";
            var s = v as string; if (s != null) return s;
            if (v is double) return NumStr((double)v);
            if (v is bool) return (bool)v ? "true" : "false";
            var dt = v as JsDate; if (dt != null) return dt.D == DateTime.MinValue ? "Invalid Date" : dt.D.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            var a = v as JsArr;
            if (a != null)
            {
                if (depth > 6) return "";
                var sb = new StringBuilder();
                for (int i = 0; i < a.L.Count && sb.Length < MaxText; i++) { if (i > 0) sb.Append(','); if (a.L[i] != null && !(a.L[i] is Undef)) sb.Append(Str(a.L[i], depth + 1)); }
                return sb.ToString();
            }
            var f = v as JsFn; if (f != null) return "function " + f.Name;
            if (v is JsObj) { object m; return ((JsObj)v).P.TryGetValue("message", out m) && m is string ? (string)m : "[object Object]"; }
            return "undefined";
        }
        public static bool Truthy(object v)
        {
            if (v == null || v is Undef) return false;
            if (v is bool) return (bool)v;
            if (v is double) { double d = (double)v; return d != 0 && !double.IsNaN(d); }
            var s = v as string; return s == null || s.Length > 0;
        }
        public static bool Nullish(object v) { return v == null || v is Undef; }
        public static bool Same(object a, object b)      // ===
        {
            if (a is double && b is double) return (double)a == (double)b;
            var s = a as string; if (s != null) return b is string && string.Equals(s, (string)b, StringComparison.Ordinal);
            if (a is bool && b is bool) return (bool)a == (bool)b;
            return ReferenceEquals(a, b);
        }
        public static bool Loose(object a, object b)     // ==
        {
            if (Nullish(a) || Nullish(b)) return Nullish(a) && Nullish(b);
            if (a is JsObj || a is JsArr || a is JsFn) { if (b is JsObj || b is JsArr || b is JsFn) return ReferenceEquals(a, b); return Loose(Str(a), b); }
            if (b is JsObj || b is JsArr || b is JsFn) return Loose(a, Str(b));
            if (a is string && b is string) return string.Equals((string)a, (string)b, StringComparison.Ordinal);
            return Num(a) == Num(b);
        }
        public static string TypeOf(object v) { return v is string ? "string" : v is double ? "number" : v is bool ? "boolean" : v is Undef ? "undefined" : v is JsFn ? "function" : "object"; }
        public static string Join(string a, string b) { if (a.Length + b.Length > MaxText) throw new ScriptError("This text got too long.", 0, true); return string.Concat(a, b); }

        // ---- JSON, with limits (a page on the internet could send anything) ----
        public static object ParseJson(string s)
        {
            int i = 0, n = 0; object v = Val(s, ref i, 0, ref n); Ws(s, ref i);
            if (i < s.Length) throw new FormatException("Unexpected text after the JSON");
            return v;
        }
        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        static object Val(string s, ref int i, int depth, ref int count)
        {
            if (depth > 60) throw new FormatException("This JSON is nested too deeply");
            if (++count > 200000) throw new FormatException("This JSON is too big");
            Ws(s, ref i); if (i >= s.Length) throw new FormatException("Unexpected end of JSON");
            char c = s[i];
            if (c == '{')
            {
                var o = new JsObj(); i++; Ws(s, ref i); if (i < s.Length && s[i] == '}') { i++; return o; }
                while (true)
                {
                    Ws(s, ref i); string k = JStr(s, ref i); Ws(s, ref i);
                    if (i >= s.Length || s[i] != ':') throw new FormatException("Expected : in JSON"); i++;
                    o.Set(k, Val(s, ref i, depth + 1, ref count)); Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; return o; }
                    throw new FormatException("Expected , or } in JSON");
                }
            }
            if (c == '[')
            {
                var a = new JsArr(); i++; Ws(s, ref i); if (i < s.Length && s[i] == ']') { i++; return a; }
                while (true)
                {
                    if (a.L.Count >= MaxItems) throw new FormatException("This JSON has too many values");
                    a.L.Add(Val(s, ref i, depth + 1, ref count)); Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; return a; }
                    throw new FormatException("Expected , or ] in JSON");
                }
            }
            if (c == '"') return JStr(s, ref i);
            if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            int st = i; while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            double d; if (st == i || !double.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) throw new FormatException("Unexpected text in JSON");
            return d;
        }
        static string JStr(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"') throw new FormatException("Expected text in JSON"); i++;
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') { if (sb.Length > MaxText) throw new FormatException("A text in this JSON is too long"); return sb.ToString(); }
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break; case 't': sb.Append('\t'); break; case 'r': sb.Append('\r'); break; case 'b': sb.Append('\b'); break; case 'f': sb.Append('\f'); break;
                    case 'u':
                        int u; if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out u)) throw new FormatException("Bad \\u in JSON");
                        sb.Append((char)u); i += 4; break;
                    default: sb.Append(e); break;
                }
            }
            throw new FormatException("A text in the JSON never ends");
        }
        public static string ToJson(object v) { var sb = new StringBuilder(); Write(sb, v, 0); return sb.ToString(); }
        static void Write(StringBuilder sb, object v, int depth)
        {
            if (depth > 40) throw new ScriptError("This value is nested too deeply (or contains itself).", 0);
            if (sb.Length > MaxText) throw new ScriptError("This value is too big.", 0);
            if (v is string) { Quote(sb, (string)v); return; }
            if (v is double) { double d = (double)v; sb.Append(double.IsNaN(d) || double.IsInfinity(d) ? "null" : NumStr(d)); return; }
            if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
            var dt = v as JsDate; if (dt != null) { Quote(sb, dt.D.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)); return; }
            var a = v as JsArr;
            if (a != null) { sb.Append('['); for (int i = 0; i < a.L.Count; i++) { if (i > 0) sb.Append(','); Write(sb, a.L[i], depth + 1); } sb.Append(']'); return; }
            var o = v as JsObj;
            if (o != null)
            {
                sb.Append('{'); bool first = true;
                foreach (var k in o.Keys) { var x = o.P[k]; if (x is Undef || x is JsFn) continue; if (!first) sb.Append(','); first = false; Quote(sb, k); sb.Append(':'); Write(sb, x, depth + 1); }
                sb.Append('}'); return;
            }
            sb.Append("null");
        }
        static void Quote(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
                switch (c)
                {
                    case '"': sb.Append("\\\""); break; case '\\': sb.Append("\\\\"); break; case '\n': sb.Append("\\n"); break; case '\r': sb.Append("\\r"); break; case '\t': sb.Append("\\t"); break;
                    default: if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c); break;
                }
            sb.Append('"');
        }
    }

    // ==================================================================== words
    internal enum TK { Num, Str, Tpl, Id, Op, End }
    internal class Tok { public TK K; public string S; public double N; public int Line; public bool Nl; public List<object> Parts; public int At, To; }

    internal static class Lexer
    {
        static readonly string[] Ops = { "...", "===", "!==", "**=", "&&=", "||=", "??=", "=>", "==", "!=", "<=", ">=", "&&", "||", "??", "?.", "++", "--", "+=", "-=", "*=", "/=", "%=", "**", "<<", ">>",
            "{", "}", "(", ")", "[", "]", ";", ",", "<", ">", "+", "-", "*", "/", "%", "!", "?", ":", "=", ".", "&", "|", "^", "~" };

        public static List<Tok> Read(string s, int line, int depth)
        {
            if (depth > 6) throw new ScriptError("The ${…} parts are nested too deeply.", line);
            var l = new List<Tok>(); int i = 0; bool nl = false;
            while (true)
            {
                while (i < s.Length)
                {
                    char w = s[i];
                    if (w == '\n') { line++; nl = true; i++; }
                    else if (char.IsWhiteSpace(w) || w == '\uFEFF') i++;
                    else if (w == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; }
                    else if (w == '/' && i + 1 < s.Length && s[i + 1] == '*')
                    {
                        int st = line; i += 2;
                        while (i + 1 < s.Length && !(s[i] == '*' && s[i + 1] == '/')) { if (s[i] == '\n') { line++; nl = true; } i++; }
                        if (i + 1 >= s.Length) throw new ScriptError("This comment never ends: it needs a */.", st);
                        i += 2;
                    }
                    else break;
                }
                var t = new Tok { Line = line, Nl = nl, At = i }; nl = false;
                if (l.Count > 60000) throw new ScriptError("This script is too long.", line);
                if (i >= s.Length) { t.K = TK.End; t.S = ""; t.To = i; l.Add(t); return l; }
                char c = s[i];
                if (char.IsDigit(c) || c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1]))
                {
                    int st = i;
                    if (c == '0' && i + 1 < s.Length && (s[i + 1] == 'x' || s[i + 1] == 'X'))
                    {
                        i += 2; int h = i; while (i < s.Length && Uri.IsHexDigit(s[i])) i++;
                        long hv; if (!long.TryParse(s.Substring(h, i - h), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hv)) throw new ScriptError("This number can't be read.", line);
                        t.N = hv;
                    }
                    else
                    {
                        while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == '_')) i++;
                        if (i < s.Length && (s[i] == 'e' || s[i] == 'E')) { i++; if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++; while (i < s.Length && char.IsDigit(s[i])) i++; }
                        if (!double.TryParse(s.Substring(st, i - st).Replace("_", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out t.N)) throw new ScriptError("This number can't be read: " + s.Substring(st, i - st), line);
                    }
                    t.K = TK.Num; t.S = s.Substring(st, i - st);
                }
                else if (char.IsLetter(c) || c == '_' || c == '$')
                {
                    int st = i; while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_' || s[i] == '$')) i++;
                    t.K = TK.Id; t.S = s.Substring(st, i - st);
                }
                else if (c == '"' || c == '\'')
                {
                    int st = line; var sb = new StringBuilder(); i++;
                    while (true)
                    {
                        if (i >= s.Length || s[i] == '\n') throw new ScriptError("This text never ends: it needs a closing " + c + ".", st);
                        if (s[i] == c) { i++; break; }
                        if (s[i] == '\\') Escape(s, ref i, sb, line); else sb.Append(s[i++]);
                    }
                    t.K = TK.Str; t.S = sb.ToString();
                }
                else if (c == '`')
                {
                    int st = line; var sb = new StringBuilder(); i++; t.K = TK.Tpl; t.Parts = new List<object>();
                    while (true)
                    {
                        if (i >= s.Length) throw new ScriptError("This text never ends: it needs a closing `.", st);
                        if (s[i] == '`') { i++; break; }
                        if (s[i] == '\n') line++;
                        if (s[i] == '\\') Escape(s, ref i, sb, line);
                        else if (s[i] == '$' && i + 1 < s.Length && s[i + 1] == '{')
                        {
                            t.Parts.Add(sb.ToString()); sb.Length = 0;
                            int from = i + 2, lvl = 1, j = from, l0 = line;
                            while (j < s.Length && lvl > 0)
                            {
                                char d = s[j];
                                if (d == '{') lvl++; else if (d == '}') lvl--;
                                else if (d == '"' || d == '\'') { int q = j + 1; while (q < s.Length && s[q] != d && s[q] != '\n') { if (s[q] == '\\') q++; q++; } j = q; }
                                else if (d == '`') { int q = j + 1, lv = 0; while (q < s.Length && !(s[q] == '`' && lv == 0)) { if (s[q] == '\\') q++; else if (s[q] == '$' && q + 1 < s.Length && s[q + 1] == '{') { lv++; q++; } else if (s[q] == '}' && lv > 0) lv--; if (q < s.Length && s[q] == '\n') line++; q++; } j = q; }
                                else if (d == '\n') line++;
                                j++;
                            }
                            if (lvl > 0) throw new ScriptError("A ${ in this text never closes.", l0);
                            t.Parts.Add(Read(s.Substring(from, j - 1 - from), l0, depth + 1));
                            i = j;
                        }
                        else sb.Append(s[i++]);
                    }
                    t.Parts.Add(sb.ToString()); t.S = "`";
                }
                else
                {
                    t.K = TK.Op;
                    foreach (var op in Ops)
                        if (string.CompareOrdinal(s, i, op, 0, op.Length) == 0)
                        {
                            if (op == "?." && i + 2 < s.Length && char.IsDigit(s[i + 2])) continue;     // a ? .5 : 1
                            t.S = op; break;
                        }
                    if (t.S == null) throw new ScriptError("I don't understand “" + c + "” here.", line);
                    i += t.S.Length;
                }
                t.To = i; l.Add(t);
            }
        }
        static void Escape(string s, ref int i, StringBuilder sb, int line)
        {
            i++; if (i >= s.Length) throw new ScriptError("A \\ at the very end.", line);
            char e = s[i++];
            switch (e)
            {
                case 'n': sb.Append('\n'); break; case 't': sb.Append('\t'); break; case 'r': break; case '0': break; case '\n': break;
                case 'u':
                    string h; int u;
                    if (i < s.Length && s[i] == '{') { int e2 = s.IndexOf('}', i); if (e2 < 0 || e2 - i > 8) throw new ScriptError("A \\u{…} that can't be read.", line); h = s.Substring(i + 1, e2 - i - 1); i = e2 + 1; }
                    else { if (i + 4 > s.Length) throw new ScriptError("A \\u that can't be read.", line); h = s.Substring(i, 4); i += 4; }
                    if (!int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out u) || u > 0x10FFFF) throw new ScriptError("A \\u that can't be read.", line);
                    if (u < 0x10000) sb.Append((char)u); else sb.Append(char.ConvertFromUtf32(u));
                    break;
                default: sb.Append(e); break;
            }
        }
    }

    // ==================================================================== scopes and the tree
    internal class Env
    {
        readonly Env up; Dictionary<string, object> vars; HashSet<string> fixedNames;
        public Env(Env up) { this.up = up; }
        public void Declare(string n, object v, bool isConst)
        {
            if (vars == null) vars = new Dictionary<string, object>();
            vars[n] = v;
            if (isConst) { if (fixedNames == null) fixedNames = new HashSet<string>(); fixedNames.Add(n); } else if (fixedNames != null) fixedNames.Remove(n);
        }
        public bool Try(string n, out object v)
        {
            for (var e = this; e != null; e = e.up) if (e.vars != null && e.vars.TryGetValue(n, out v)) return true;
            v = null; return false;
        }
        public void Assign(string n, object v, int line)
        {
            for (var e = this; e != null; e = e.up)
                if (e.vars != null && e.vars.ContainsKey(n))
                {
                    if (e.fixedNames != null && e.fixedNames.Contains(n)) throw new ScriptError("“" + n + "” is a const, so it can't change. Use let instead.", line);
                    e.vars[n] = v; return;
                }
            throw new ScriptError("“" + n + "” doesn't exist yet. Write let " + n + " = … first.", line);
        }
        public IEnumerable<object> Values { get { return vars == null ? (IEnumerable<object>)new object[0] : vars.Values; } }
        public Env Up { get { return up; } }
    }

    internal enum Flow { Next, Break, Continue, Return }

    internal abstract class Node
    {
        public int Line;
        public abstract object Eval(Interp it, Env e);
        public virtual Flow Exec(Interp it, Env e) { it.Run(this, e); return Flow.Next; }
    }
    internal class Lit : Node { public object V; public override object Eval(Interp it, Env e) { return V; } }
    internal class Tpl : Node
    {
        public List<Node> Parts = new List<Node>();
        public override object Eval(Interp it, Env e) { string s = ""; foreach (var p in Parts) s = Js.Join(s, Js.Str(it.Run(p, e))); it.Spend(s.Length / 16); it.Clocked(); return s; }
    }
    internal class Name : Node
    {
        public string N;
        public override object Eval(Interp it, Env e) { object v; if (e.Try(N, out v)) return v; throw new ScriptError("“" + N + "” doesn't exist." + it.Hint(N), Line); }
    }
    internal class Spread : Node { public Node X; public override object Eval(Interp it, Env e) { throw new ScriptError("“...” can't be used here.", Line); } }
    internal class ArrLit : Node { public List<Node> L; public override object Eval(Interp it, Env e) { var a = new JsArr(it.Args(L, e)); it.Spend(a.L.Count); return a; } }
    internal class ObjLit : Node
    {
        public class Item { public string K; public Node KX, V; public bool Spread; }
        public List<Item> L = new List<Item>();
        public override object Eval(Interp it, Env e)
        {
            var o = new JsObj();
            foreach (var i in L)
            {
                if (i.Spread) { var s = it.Run(i.V, e) as JsObj; if (s != null) foreach (var k in s.Keys) { it.Spend(1); o.Set(k, s.P[k]); } }
                else o.Set(i.K ?? Js.Str(it.Run(i.KX, e)), it.Run(i.V, e));
            }
            it.Spend(L.Count);
            return o;
        }
    }
    internal class FnNode : Node
    {
        public string Name = ""; public List<Pat> Ps = new List<Pat>(); public List<Node> Defs = new List<Node>(); public int Rest = -1;
        public Node Body; public bool IsExpr;
        public override object Eval(Interp it, Env e) { return new JsFn { Name = Name, Node = this, Scope = e }; }
    }
    /// <summary>What a declaration fills in: a name, or {a, b} / [a, b] taken apart.</summary>
    internal class Pat
    {
        public string N; public List<Pat> Arr; public List<string> Keys; public List<Pat> Vals; public List<Node> Defs; public int Rest = -1; public int Line;
        public void Bind(Interp it, Env e, object v, bool isConst)
        {
            if (N != null) { e.Declare(N, v, isConst); return; }
            if (Js.Nullish(v)) throw new ScriptError("There's nothing here to take apart (the value is empty).", Line);
            if (Arr != null)
            {
                var a = v as JsArr; if (a == null) throw new ScriptError("[…] on the left needs a list on the right.", Line);
                for (int i = 0; i < Arr.Count; i++)
                {
                    if (Arr[i] == null) continue;
                    if (i == Rest) { Arr[i].Bind(it, e, new JsArr(i < a.L.Count ? a.L.GetRange(i, a.L.Count - i) : new List<object>()), isConst); it.Spend(a.L.Count); break; }
                    object x = i < a.L.Count ? a.L[i] : Undef.V; if (x is Undef && Defs[i] != null) x = it.Run(Defs[i], e);
                    Arr[i].Bind(it, e, x, isConst);
                }
                return;
            }
            for (int i = 0; i < Keys.Count; i++)
            {
                object x = it.GetProp(v, Keys[i], Line); if (x is Undef && Defs[i] != null) x = it.Run(Defs[i], e);
                Vals[i].Bind(it, e, x, isConst);
            }
        }
    }
    internal class Un : Node
    {
        public string Op; public Node X;
        public override object Eval(Interp it, Env e)
        {
            if (Op == "typeof") { var n = X as Name; object nv; if (n != null && !e.Try(n.N, out nv)) return "undefined"; return Js.TypeOf(it.Run(X, e)); }
            if (Op == "delete") { var m = X as Member; if (m == null) throw new ScriptError("delete needs something like item.name.", Line); var o = it.Run(m.O, e) as JsObj; return o != null && o.Remove(m.Key(it, e)); }
            object v = it.Run(X, e);
            switch (Op) { case "!": return !Js.Truthy(v); case "-": return -Js.Num(v); case "+": return Js.Num(v); case "~": return (double)~Bin.I32(Js.Num(v)); }
            return Undef.V;
        }
    }
    internal class Bin : Node
    {
        public string Op; public Node A, B;
        public override object Eval(Interp it, Env e)
        {
            object a = it.Run(A, e);
            if (Op == "&&") return Js.Truthy(a) ? it.Run(B, e) : a;
            if (Op == "||") return Js.Truthy(a) ? a : it.Run(B, e);
            if (Op == "??") return Js.Nullish(a) ? it.Run(B, e) : a;
            return Do(it, Op, a, it.Run(B, e), Line);
        }
        public static object Do(Interp it, string op, object a, object b, int line)
        {
            if (a is double && b is double)
            {
                double x = (double)a, y = (double)b;
                switch (op)
                {
                    case "+": return x + y; case "-": return x - y; case "*": return x * y; case "/": return x / y; case "%": return x % y; case "**": return Math.Pow(x, y);
                    case "<": return x < y; case ">": return x > y; case "<=": return x <= y; case ">=": return x >= y; case "===": case "==": return x == y; case "!==": case "!=": return x != y;
                }
            }
            switch (op)
            {
                case "+":
                    if (a is string || b is string || a is JsArr || b is JsArr || a is JsObj || b is JsObj) { string s = Js.Join(Js.Str(a), Js.Str(b)); it.Spend(s.Length / 16); if (!(a is double || a is string) || !(b is double || b is string)) it.Clocked(); return s; }
                    return Js.Num(a) + Js.Num(b);
                case "-": return Js.Num(a) - Js.Num(b); case "*": return Js.Num(a) * Js.Num(b); case "/": return Js.Num(a) / Js.Num(b); case "%": return Js.Num(a) % Js.Num(b); case "**": return Math.Pow(Js.Num(a), Js.Num(b));
                case "===": return Js.Same(a, b); case "!==": return !Js.Same(a, b); case "==": return Js.Loose(a, b); case "!=": return !Js.Loose(a, b);
                case "&": return (double)(I32(Js.Num(a)) & I32(Js.Num(b))); case "|": return (double)(I32(Js.Num(a)) | I32(Js.Num(b))); case "^": return (double)(I32(Js.Num(a)) ^ I32(Js.Num(b)));
                case "<<": return (double)(I32(Js.Num(a)) << (I32(Js.Num(b)) & 31)); case ">>": return (double)(I32(Js.Num(a)) >> (I32(Js.Num(b)) & 31));
                case "in": { var o = b as JsObj; if (o != null) return o.P.ContainsKey(Js.Str(a)); var l = b as JsArr; double i = Js.Num(a); return l != null && i >= 0 && i < l.L.Count; }
            }
            if (a is string && b is string)
            {
                int c = string.CompareOrdinal((string)a, (string)b);
                switch (op) { case "<": return c < 0; case ">": return c > 0; case "<=": return c <= 0; case ">=": return c >= 0; }
            }
            { double x = Js.Num(a), y = Js.Num(b); switch (op) { case "<": return x < y; case ">": return x > y; case "<=": return x <= y; case ">=": return x >= y; } }
            throw new ScriptError("“" + op + "” isn't supported.", line);
        }
        public static int I32(double d) { if (double.IsNaN(d) || double.IsInfinity(d)) return 0; return unchecked((int)(long)(Math.Abs(d) < 9e18 ? d : 0)); }
    }
    internal class Cond : Node { public Node C, A, B; public override object Eval(Interp it, Env e) { return Js.Truthy(it.Run(C, e)) ? it.Run(A, e) : it.Run(B, e); } }
    internal class Member : Node
    {
        public Node O, KX; public string K; public bool Opt;
        public string Key(Interp it, Env e) { return K ?? Js.Str(it.Run(KX, e)); }
        public override object Eval(Interp it, Env e)
        {
            object o = it.Run(O, e);
            if (o == Interp.Skip) return o;
            if (Js.Nullish(o))
            {
                if (Opt) return Interp.Skip;
                throw new ScriptError((O is Name ? "“" + ((Name)O).N + "”" : "This") + " is empty (" + Js.Str(o) + "), so it has no " + (K != null ? "“" + K + "”" : "items") + ".", Line);
            }
            if (K == null)
            {
                object k = it.Run(KX, e); var a = o as JsArr;
                if (a != null && k is double) { double d = (double)k; return d >= 0 && d < a.L.Count && d == Math.Floor(d) ? a.L[(int)d] : Undef.V; }
                return it.GetProp(o, Js.Str(k), Line);
            }
            return it.GetProp(o, K, Line);
        }
    }
    internal class Call : Node
    {
        public Node F; public List<Node> A; public bool Opt, IsNew;
        public override object Eval(Interp it, Env e)
        {
            var m = F as Member;
            if (m != null && !IsNew)
            {
                object o = it.Run(m.O, e); if (o == Interp.Skip) return o;
                if (Js.Nullish(o)) { if (m.Opt) return Interp.Skip; throw new ScriptError((m.O is Name ? "“" + ((Name)m.O).N + "”" : "This") + " is empty (" + Js.Str(o) + "), so “" + (m.K ?? "…") + "” can't be used on it.", Line); }
                string k = m.Key(it, e); object r;
                var obj = o as JsObj; object own;
                if (obj == null || !obj.P.TryGetValue(k, out own)) { if (Lib.Method(it, o, k, it.Args(A, e).ToArray(), Line, out r)) { it.Clocked(); return r; } own = it.GetProp(o, k, Line); }
                var mf = own as JsFn;
                if (mf == null) { if (Opt && Js.Nullish(own)) return Interp.Skip; throw new ScriptError("There's no “" + k + "()” on " + Lib.Kind(o) + ".", Line); }
                return it.Call(mf, it.Args(A, e).ToArray(), Line);
            }
            object f = it.Run(F, e); if (f == Interp.Skip) return f;
            if (IsNew)
            {
                var cf = f as JsFn;
                if (cf != null && cf.Name == "Date") return Lib.NewDate(it, it.Args(A, e).ToArray());
                if (cf != null && (cf.Name == "Array" || cf.Name == "Error" || cf.Name == "Object")) return it.Call(cf, it.Args(A, e).ToArray(), Line);
                throw new ScriptError("“new” only works with Date, Array and Error in widgets.", Line);
            }
            var fn = f as JsFn;
            if (fn == null) { if (Opt && Js.Nullish(f)) return Interp.Skip; throw new ScriptError((F is Name ? "“" + ((Name)F).N + "”" : "This") + " isn't a function.", Line); }
            return it.Call(fn, it.Args(A, e).ToArray(), Line);
        }
    }
    internal class Chain : Node { public Node X; public override object Eval(Interp it, Env e) { object v = it.Run(X, e); return v == Interp.Skip ? Undef.V : v; } }
    internal class Assign : Node
    {
        public string Op; public Node T, V;
        public override object Eval(Interp it, Env e)
        {
            var n = T as Name;
            if (n != null)
            {
                object nv;
                if (Op == "=") nv = it.Run(V, e);
                else { object old = n.Eval(it, e); if (Short(old)) return old; nv = Op == "&&=" || Op == "||=" || Op == "??=" ? it.Run(V, e) : Bin.Do(it, Op.Substring(0, Op.Length - 1), old, it.Run(V, e), Line); }
                e.Assign(n.N, nv, Line); return nv;
            }
            var m = (Member)T; object o = it.Run(m.O, e); string k = m.Key(it, e); object v;
            if (Js.Nullish(o)) throw new ScriptError("This is empty (" + Js.Str(o) + "), so “" + k + "” can't be set on it.", Line);
            if (Op == "=") v = it.Run(V, e);
            else { object old = it.GetProp(o, k, Line); if (Short(old)) return old; v = Op == "&&=" || Op == "||=" || Op == "??=" ? it.Run(V, e) : Bin.Do(it, Op.Substring(0, Op.Length - 1), old, it.Run(V, e), Line); }
            it.SetProp(o, k, v, Line); return v;
        }
        bool Short(object old) { return Op == "&&=" && !Js.Truthy(old) || Op == "||=" && Js.Truthy(old) || Op == "??=" && !Js.Nullish(old); }
    }
    internal class Step1 : Node      // x++, --x
    {
        public bool Inc, Pre; public Node T;
        public override object Eval(Interp it, Env e)
        {
            var n = T as Name; double old, nv;
            if (n != null) { old = Js.Num(n.Eval(it, e)); nv = old + (Inc ? 1 : -1); e.Assign(n.N, nv, Line); }
            else { var m = (Member)T; object o = it.Run(m.O, e); string k = m.Key(it, e); if (Js.Nullish(o)) throw new ScriptError("This is empty, so “" + k + "” can't change.", Line); old = Js.Num(it.GetProp(o, k, Line)); nv = old + (Inc ? 1 : -1); it.SetProp(o, k, nv, Line); }
            return Pre ? nv : old;
        }
    }

    // ---- statements ----
    internal class Block : Node
    {
        public List<Node> L = new List<Node>(); public bool Own = true;
        public override object Eval(Interp it, Env e) { return Undef.V; }
        public override Flow Exec(Interp it, Env e)
        {
            var s = Own ? new Env(e) : e;
            foreach (var n in L) { var f = n as FnDecl; if (f != null) s.Declare(f.F.Name, f.F.Eval(it, s), false); }     // functions can be used before they are written
            foreach (var n in L) { var r = it.Do(n, s); if (r != Flow.Next) return r; }
            return Flow.Next;
        }
    }
    internal class FnDecl : Node { public FnNode F; public override object Eval(Interp it, Env e) { return Undef.V; } public override Flow Exec(Interp it, Env e) { return Flow.Next; } }
    internal class Decl : Node
    {
        public bool Const; public List<Pat> P = new List<Pat>(); public List<Node> V = new List<Node>();
        public override object Eval(Interp it, Env e) { return Undef.V; }
        public override Flow Exec(Interp it, Env e)
        {
            for (int i = 0; i < P.Count; i++)
            {
                object v = V[i] == null ? Undef.V : it.Run(V[i], e);
                var f = v as JsFn; if (f != null && f.Name == "" && P[i].N != null) f.Name = P[i].N;
                P[i].Bind(it, e, v, Const);
            }
            return Flow.Next;
        }
    }
    internal class If : Node
    {
        public Node C, A, B; public override object Eval(Interp it, Env e) { return Undef.V; }
        public override Flow Exec(Interp it, Env e) { if (Js.Truthy(it.Run(C, e))) return it.Do(A, e); return B == null ? Flow.Next : it.Do(B, e); }
    }
    internal class Loop : Node
    {
        public Node Init, C, After, Body; public bool TestLast; public override object Eval(Interp it, Env e) { return Undef.V; }
        public override Flow Exec(Interp it, Env e)
        {
            var s = new Env(e); if (Init != null) it.Do(Init, s);
            var d = Init as Decl;
            bool first = TestLast;
            while (first || C == null || Js.Truthy(it.Run(C, s)))
            {
                first = false;
                // each round gets its own copy of the counter, so functions made in the loop remember the right number
                var r = s;
                if (d != null) { r = new Env(e); foreach (var p in d.P) if (p.N != null) { object v; s.Try(p.N, out v); r.Declare(p.N, v, d.Const); } }
                var f = it.Do(Body, r);
                if (f == Flow.Return) return f;
                if (f == Flow.Break) break;
                if (d != null) { var nx = new Env(e); foreach (var p in d.P) if (p.N != null) { object v; r.Try(p.N, out v); nx.Declare(p.N, v, d.Const); } s = nx; }
                if (After != null) it.Run(After, s); else it.Spend(1);
            }
            return Flow.Next;
        }
    }
    internal class ForOf : Node
    {
        public Pat P; public Node X, Body; public bool In, Const; public override object Eval(Interp it, Env e) { return Undef.V; }
        public override Flow Exec(Interp it, Env e)
        {
            object v = it.Run(X, e); var items = new List<object>();
            var a = v as JsArr; var o = v as JsObj; var str = v as string;
            if (In) { if (o != null) foreach (var k in o.Keys) items.Add(k); else if (a != null) for (int i = 0; i < a.L.Count; i++) items.Add(Js.NumStr(i)); }
            else if (a != null) items.AddRange(a.L);
            else if (str != null) foreach (char c in str) items.Add(c.ToString());
            else throw new ScriptError("“for … of” needs a list, and this is " + Lib.Kind(v) + ".", Line);
            it.Spend(items.Count);
            foreach (var x in items)
            {
                var s = new Env(e); P.Bind(it, s, x, Const);
                var f = it.Do(Body, s); if (f == Flow.Return) return f; if (f == Flow.Break) break;
            }
            return Flow.Next;
        }
    }
    internal class Jump : Node { public Flow F; public override object Eval(Interp it, Env e) { return Undef.V; } public override Flow Exec(Interp it, Env e) { return F; } }
    internal class Ret : Node { public Node X; public override object Eval(Interp it, Env e) { return Undef.V; } public override Flow Exec(Interp it, Env e) { it.Returned = X == null ? Undef.V : it.Run(X, e); return Flow.Return; } }
    internal class ThrowN : Node { public Node X; public override object Eval(Interp it, Env e) { return Undef.V; } public override Flow Exec(Interp it, Env e) { throw new ScriptThrow(it.Run(X, e), Line); } }
    internal class TryN : Node
    {
        public Node A, C, F; public string N; public override object Eval(Interp it, Env e) { return Undef.V; }
        public override Flow Exec(Interp it, Env e)
        {
            int depth = it.Depth; Flow r;
            try { r = it.Do(A, e); }
            catch (Exception ex)
            {
                var se = ex as ScriptError; var th = ex as ScriptThrow;
                if (se == null && th == null || se != null && se.Fatal) throw;     // running out of budget always stops the script
                it.Depth = depth;
                if (C == null) { if (F != null) it.Do(F, e); throw; }
                var s = new Env(e); if (N != null) s.Declare(N, th != null ? th.Value : new JsObj().With("message", ex.Message), false);
                r = it.Do(C, s);
            }
            if (F != null) { var saved = it.Returned; var fr = it.Do(F, e); if (fr != Flow.Next) return fr; it.Returned = saved; }
            return r;
        }
    }
    internal class SwitchN : Node
    {
        public Node X; public List<Node> Cases = new List<Node>(); public List<Block> Bodies = new List<Block>(); public override object Eval(Interp it, Env e) { return Undef.V; }
        public override Flow Exec(Interp it, Env e)
        {
            object v = it.Run(X, e); int at = -1; var s = new Env(e);
            for (int i = 0; i < Cases.Count && at < 0; i++) if (Cases[i] != null && Js.Same(v, it.Run(Cases[i], s))) at = i;
            if (at < 0) at = Cases.IndexOf(null);
            for (int i = at; i >= 0 && i < Bodies.Count; i++) { var f = it.Do(Bodies[i], s); if (f == Flow.Break) return Flow.Next; if (f != Flow.Next) return f; }
            return Flow.Next;
        }
    }

    // ==================================================================== reading a script
    internal class Parser
    {
        readonly List<Tok> t; int i; int depth; int fnDepth, loopDepth;
        Parser(List<Tok> toks, int depth) { t = toks; this.depth = depth; }
        static readonly HashSet<string> Reserved = new HashSet<string> { "let", "const", "var", "function", "return", "if", "else", "for", "while", "do", "break", "continue", "new", "typeof", "delete", "in", "switch", "case", "default", "try", "catch", "finally", "throw", "true", "false", "null", "class", "import", "export", "async", "await", "yield", "this", "super", "extends", "with", "void", "instanceof", "debugger" };
        static readonly HashSet<string> NotHere = new HashSet<string> { "class", "import", "export", "async", "await", "yield", "this", "super", "with", "void", "instanceof", "debugger" };

        public static Block Parse(string code)
        {
            if (code.Length > 200000) throw new ScriptError("This script is too long.", 1);
            var p = new Parser(Lexer.Read(code.Replace("\r\n", "\n").Replace('\r', '\n'), 1, 0), 0);
            var b = new Block { Own = false, Line = 1 };
            while (p.Cur.K != TK.End) b.L.Add(p.Stmt());
            return b;
        }
        Tok Cur { get { return t[i]; } }
        Tok Peek(int n) { return t[Math.Min(t.Count - 1, i + n)]; }
        bool Is(string op) { return Cur.K == TK.Op && Cur.S == op; }
        bool IsWord(string w) { return Cur.K == TK.Id && Cur.S == w; }
        bool Eat(string op) { if (Is(op)) { i++; return true; } return false; }
        bool EatWord(string w) { if (IsWord(w)) { i++; return true; } return false; }
        string Shown(Tok k) { return k.K == TK.End ? "the end of the script" : k.K == TK.Str ? "“\"" + k.S + "\"”" : "“" + k.S + "”"; }
        void Need(string op) { if (!Eat(op)) throw new ScriptError("I expected “" + op + "” before " + Shown(Cur) + ".", Cur.Line); }
        void EndStmt() { if (Eat(";")) return; if (Is("}") || Cur.K == TK.End || Cur.Nl) return; throw new ScriptError("I didn't expect " + Shown(Cur) + " here.", Cur.Line); }
        void Deeper() { if (++depth > 90) throw new ScriptError("This is nested too deeply.", Cur.Line); }
        string NameHere() { if (Cur.K != TK.Id) throw new ScriptError("I expected a name before " + Shown(Cur) + ".", Cur.Line); if (Reserved.Contains(Cur.S)) throw new ScriptError("“" + Cur.S + "” is a word the language uses, so it can't be a name.", Cur.Line); return t[i++].S; }

        Node Stmt()
        {
            Deeper(); int line = Cur.Line; Node n;
            try
            {
                if (Is("{")) return BlockHere();
                if (Eat(";")) return new Block { Line = line };
                if (Cur.K == TK.Id)
                    switch (Cur.S)
                    {
                        case "let": case "const": case "var": n = DeclHere(); EndStmt(); return n;
                        case "function": { i++; string nm = NameHere(); var f = FnRest(nm, line); return new FnDecl { F = f, Line = line }; }
                        case "if":
                        {
                            i++; Need("("); var c = Expr(); Need(")"); var a = Stmt(); Node b = null; if (EatWord("else")) b = Stmt();
                            return new If { C = c, A = a, B = b, Line = line };
                        }
                        case "while": { i++; Need("("); var c = Expr(); Need(")"); loopDepth++; var b = Stmt(); loopDepth--; return new Loop { C = c, Body = b, Line = line }; }
                        case "do": { i++; loopDepth++; var b = Stmt(); loopDepth--; if (!EatWord("while")) throw new ScriptError("“do” needs a “while” after it.", Cur.Line); Need("("); var c = Expr(); Need(")"); EndStmt(); return new Loop { C = c, Body = b, TestLast = true, Line = line }; }
                        case "for": return ForHere(line);
                        case "return": { if (fnDepth == 0) throw new ScriptError("“return” only works inside a function.", line); i++; Node x = null; if (!Is(";") && !Is("}") && Cur.K != TK.End && !Cur.Nl) x = Expr(); EndStmt(); return new Ret { X = x, Line = line }; }
                        case "break": case "continue": { bool br = Cur.S == "break"; if (loopDepth == 0) throw new ScriptError("“" + Cur.S + "” only works inside a loop.", line); i++; EndStmt(); return new Jump { F = br ? Flow.Break : Flow.Continue, Line = line }; }
                        case "throw": { i++; var x = Expr(); EndStmt(); return new ThrowN { X = x, Line = line }; }
                        case "try":
                        {
                            i++; var r = new TryN { Line = line, A = BlockHere() };
                            if (EatWord("catch")) { if (Eat("(")) { r.N = NameHere(); Need(")"); } r.C = BlockHere(); }
                            if (EatWord("finally")) r.F = BlockHere();
                            if (r.C == null && r.F == null) throw new ScriptError("“try” needs a “catch” after it.", line);
                            return r;
                        }
                        case "switch":
                        {
                            i++; Need("("); var sw = new SwitchN { X = Expr(), Line = line }; Need(")"); Need("{"); loopDepth++;
                            while (!Eat("}"))
                            {
                                if (EatWord("case")) { sw.Cases.Add(Expr()); Need(":"); } else if (EatWord("default")) { Need(":"); sw.Cases.Add(null); } else throw new ScriptError("I expected “case” before " + Shown(Cur) + ".", Cur.Line);
                                var b = new Block { Own = false, Line = Cur.Line }; while (!IsWord("case") && !IsWord("default") && !Is("}")) { if (Cur.K == TK.End) throw new ScriptError("This “switch” never closes: it needs a }.", line); b.L.Add(Stmt()); }
                                sw.Bodies.Add(b);
                            }
                            loopDepth--; return sw;
                        }
                    }
                if (Cur.K == TK.Id && NotHere.Contains(Cur.S)) throw new ScriptError("“" + Cur.S + "” isn't supported in widgets.", line);
                n = Expr(); EndStmt(); return n;
            }
            finally { depth--; }
        }
        Block BlockHere()
        {
            int line = Cur.Line; Need("{"); var b = new Block { Line = line };
            while (!Eat("}")) { if (Cur.K == TK.End) throw new ScriptError("This { never closes: it needs a }.", line); b.L.Add(Stmt()); }
            return b;
        }
        Decl DeclHere()
        {
            var d = new Decl { Line = Cur.Line, Const = Cur.S == "const" }; i++;
            do
            {
                var p = PatHere(); Node v = null;
                if (Eat("=")) v = AssignX(); else if (d.Const || p.N == null) { if (!IsWord("of") && !IsWord("in")) throw new ScriptError("This needs a value: = …", Cur.Line); }
                d.P.Add(p); d.V.Add(v);
            } while (Eat(","));
            return d;
        }
        Pat PatHere()
        {
            Deeper(); int line = Cur.Line;
            try
            {
                if (Eat("["))
                {
                    var p = new Pat { Arr = new List<Pat>(), Defs = new List<Node>(), Line = line };
                    while (!Eat("]"))
                    {
                        if (Is(",")) { i++; p.Arr.Add(null); p.Defs.Add(null); continue; }
                        if (Eat("...")) p.Rest = p.Arr.Count;
                        p.Arr.Add(PatHere()); p.Defs.Add(Eat("=") ? AssignX() : null);
                        if (!Is("]")) Need(",");
                    }
                    return p;
                }
                if (Eat("{"))
                {
                    var p = new Pat { Keys = new List<string>(), Vals = new List<Pat>(), Defs = new List<Node>(), Line = line };
                    while (!Eat("}"))
                    {
                        string k = Cur.K == TK.Str || Cur.K == TK.Id ? t[i++].S : NameHere(); p.Keys.Add(k);
                        p.Vals.Add(Eat(":") ? PatHere() : new Pat { N = k, Line = line }); p.Defs.Add(Eat("=") ? AssignX() : null);
                        if (!Is("}")) Need(",");
                    }
                    return p;
                }
                return new Pat { N = NameHere(), Line = line };
            }
            finally { depth--; }
        }
        Node ForHere(int line)
        {
            i++; Need("("); Node init = null; bool decl = IsWord("let") || IsWord("const") || IsWord("var");
            if (decl)
            {
                var d = DeclHere();
                if (d.P.Count == 1 && d.V[0] == null && (IsWord("of") || IsWord("in")))
                {
                    bool isIn = Cur.S == "in"; i++; var x = Expr(); Need(")"); loopDepth++; var b = Stmt(); loopDepth--;
                    return new ForOf { P = d.P[0], X = x, Body = b, In = isIn, Const = d.Const, Line = line };
                }
                init = d;
            }
            else if (!Is(";")) init = Expr();
            Need(";"); Node c = Is(";") ? null : Expr(); Need(";"); Node after = Is(")") ? null : Expr(); Need(")");
            loopDepth++; var body = Stmt(); loopDepth--;
            return new Loop { Init = init, C = c, After = after, Body = body, Line = line };
        }
        FnNode FnRest(string name, int line)
        {
            var f = new FnNode { Name = name, Line = line }; Need("("); Params(f, ")");
            int lp = loopDepth; loopDepth = 0; fnDepth++; f.Body = BlockHere(); fnDepth--; loopDepth = lp; return f;
        }
        void Params(FnNode f, string end)
        {
            while (!Eat(end)) { if (Eat("...")) f.Rest = f.Ps.Count; f.Ps.Add(PatHere()); f.Defs.Add(Eat("=") ? AssignX() : null); if (!Is(end)) Need(","); }
        }

        Node Expr() { var x = AssignX(); while (Is(",") && depth > 0) { int line = Cur.Line; i++; var y = AssignX(); x = new Bin { Op = "&&", A = new Bin { Op = "||", A = x, B = new Lit { V = true }, Line = line }, B = y, Line = line }; } return x; }

        bool ArrowAhead()
        {
            if (Cur.K == TK.Id && !Reserved.Contains(Cur.S)) return Peek(1).K == TK.Op && Peek(1).S == "=>";
            if (!Is("(")) return false;
            int lvl = 0;
            for (int j = i; j < t.Count; j++)
            {
                if (t[j].K != TK.Op) continue;
                string s = t[j].S;
                if (s == "(" || s == "[" || s == "{") lvl++;
                else if (s == ")" || s == "]" || s == "}") { if (--lvl == 0) return j + 1 < t.Count && t[j + 1].K == TK.Op && t[j + 1].S == "=>"; }
            }
            return false;
        }
        Node AssignX()
        {
            Deeper(); int line = Cur.Line;
            try
            {
                if (IsWord("async") || IsWord("await")) throw new ScriptError("“" + Cur.S + "” isn't needed here: load(…) gives you the data straight away once it has arrived.", line);
                if (ArrowAhead())
                {
                    var f = new FnNode { Line = line };
                    if (Eat("(")) Params(f, ")"); else { f.Ps.Add(new Pat { N = NameHere(), Line = line }); f.Defs.Add(null); }
                    Need("=>"); int lp = loopDepth; loopDepth = 0; fnDepth++;
                    if (Is("{")) f.Body = BlockHere(); else { f.Body = AssignX(); f.IsExpr = true; }
                    fnDepth--; loopDepth = lp; return f;
                }
                var x = CondX();
                if (Cur.K == TK.Op)
                    switch (Cur.S)
                    {
                        case "=": case "+=": case "-=": case "*=": case "/=": case "%=": case "**=": case "&&=": case "||=": case "??=":
                            if (!(x is Name) && !(x is Member)) throw new ScriptError("Only a name (or something like item.size) can be on the left of “" + Cur.S + "”.", Cur.Line);
                            string op = t[i++].S; return new Assign { Op = op, T = x, V = AssignX(), Line = line };
                    }
                return x;
            }
            finally { depth--; }
        }
        Node CondX()
        {
            var c = BinX(0); if (!Is("?")) return c;
            int line = Cur.Line; i++; var a = AssignX(); Need(":"); return new Cond { C = c, A = a, B = AssignX(), Line = line };
        }
        static readonly string[][] Levels = { new[] { "??" }, new[] { "||" }, new[] { "&&" }, new[] { "|" }, new[] { "^" }, new[] { "&" }, new[] { "===", "!==", "==", "!=" }, new[] { "<", ">", "<=", ">=", "in" }, new[] { "<<", ">>" }, new[] { "+", "-" }, new[] { "*", "/", "%" } };
        Node BinX(int lv)
        {
            if (lv == Levels.Length) return PowX();
            var a = BinX(lv + 1); int chain = 0;
            while ((Cur.K == TK.Op || Cur.K == TK.Id && Cur.S == "in") && Array.IndexOf(Levels[lv], Cur.S) >= 0)
            {
                if (++chain > 400) throw new ScriptError("This line is too long. Split it into a few lines.", Cur.Line);
                int line = Cur.Line; string op = t[i++].S; a = new Bin { Op = op, A = a, B = BinX(lv + 1), Line = line };
            }
            return a;
        }
        Node PowX() { var a = UnX(); if (!Is("**")) return a; int line = Cur.Line; i++; Deeper(); try { return new Bin { Op = "**", A = a, B = PowX(), Line = line }; } finally { depth--; } }
        Node UnX()
        {
            Deeper(); int line = Cur.Line;
            try
            {
                if (Is("!") || Is("-") || Is("+") || Is("~")) { string op = t[i++].S; return new Un { Op = op, X = UnX(), Line = line }; }
                if (IsWord("typeof") || IsWord("delete")) { string op = t[i++].S; return new Un { Op = op, X = UnX(), Line = line }; }
                if (Is("++") || Is("--")) { bool inc = t[i++].S == "++"; var x = UnX(); if (!(x is Name) && !(x is Member)) throw new ScriptError("++ and -- need a name.", line); return new Step1 { Inc = inc, Pre = true, T = x, Line = line }; }
                var p = Postfix();
                if ((Is("++") || Is("--")) && !Cur.Nl) { if (!(p is Name) && !(p is Member)) throw new ScriptError("++ and -- need a name.", line); bool inc = t[i++].S == "++"; return new Step1 { Inc = inc, T = p, Line = line }; }
                return p;
            }
            finally { depth--; }
        }
        Node Postfix()
        {
            int line = Cur.Line; Node x; bool opt = false;
            if (EatWord("new")) { string nm = NameHere(); var c = new Call { F = new Name { N = nm, Line = line }, IsNew = true, Line = line, A = new List<Node>() }; if (Eat("(")) c.A = ArgsX(); x = c; }
            else x = Prim();
            int chain = 0;
            while (true)
            {
                if (++chain > 200) throw new ScriptError("This line is too long. Split it into a few lines.", Cur.Line);
                line = Cur.Line;
                if (Eat(".")) { if (Cur.K != TK.Id) throw new ScriptError("I expected a name after the dot.", Cur.Line); x = new Member { O = x, K = t[i++].S, Line = line }; }
                else if (Eat("?."))
                {
                    opt = true;
                    if (Eat("(")) x = new Call { F = x, A = ArgsX(), Opt = true, Line = line };
                    else if (Eat("[")) { var k = Expr(); Need("]"); x = new Member { O = x, KX = k, Opt = true, Line = line }; }
                    else { if (Cur.K != TK.Id) throw new ScriptError("I expected a name after ?.", Cur.Line); x = new Member { O = x, K = t[i++].S, Opt = true, Line = line }; }
                }
                else if (Is("[") && !(Cur.Nl && false)) { i++; var k = Expr(); Need("]"); x = new Member { O = x, KX = k, Line = line }; }
                else if (Is("(")) { i++; x = new Call { F = x, A = ArgsX(), Line = line }; }
                else break;
            }
            return opt ? new Chain { X = x, Line = x.Line } : x;
        }
        List<Node> ArgsX() { return ListX(")"); }
        List<Node> ListX(string end)
        {
            var l = new List<Node>();
            while (!Eat(end)) { int line = Cur.Line; if (Eat("...")) l.Add(new Spread { X = AssignX(), Line = line }); else l.Add(AssignX()); if (!Is(end)) Need(","); }
            return l;
        }
        Node Prim()
        {
            var k = Cur; int line = k.Line;
            switch (k.K)
            {
                case TK.Num: i++; return new Lit { V = k.N, Line = line };
                case TK.Str: i++; return new Lit { V = k.S, Line = line };
                case TK.Tpl:
                {
                    i++; var tp = new Tpl { Line = line };
                    foreach (var p in k.Parts)
                    {
                        if (p is string) { if (((string)p).Length > 0) tp.Parts.Add(new Lit { V = p, Line = line }); continue; }
                        var sub = new Parser((List<Tok>)p, depth + 1) { fnDepth = fnDepth }; var x = sub.Expr(); if (sub.Cur.K != TK.End) throw new ScriptError("I didn't expect " + sub.Shown(sub.Cur) + " inside ${…}.", sub.Cur.Line); tp.Parts.Add(x);
                    }
                    return tp;
                }
                case TK.Id:
                    if (k.S == "true" || k.S == "false") { i++; return new Lit { V = k.S == "true", Line = line }; }
                    if (k.S == "null") { i++; return new Lit { V = null, Line = line }; }
                    if (k.S == "undefined") { i++; return new Lit { V = Undef.V, Line = line }; }
                    if (k.S == "function") { i++; string nm = Cur.K == TK.Id ? NameHere() : ""; return FnRest(nm, line); }
                    if (NotHere.Contains(k.S)) throw new ScriptError("“" + k.S + "” isn't supported in widgets.", line);
                    return new Name { N = NameHere(), Line = line };
                case TK.Op:
                    if (Eat("(")) { var x = Expr(); Need(")"); return x; }
                    if (Eat("[")) return new ArrLit { L = ListX("]"), Line = line };
                    if (Eat("{"))
                    {
                        var o = new ObjLit { Line = line };
                        while (!Eat("}"))
                        {
                            var it = new ObjLit.Item(); int l2 = Cur.Line;
                            if (Eat("...")) { it.Spread = true; it.V = AssignX(); }
                            else if (Eat("[")) { it.KX = Expr(); Need("]"); Need(":"); it.V = AssignX(); }
                            else if (Cur.K == TK.Id || Cur.K == TK.Str || Cur.K == TK.Num)
                            {
                                bool id = Cur.K == TK.Id; it.K = Cur.K == TK.Num ? Js.NumStr(Cur.N) : Cur.S; i++;
                                if (Eat(":")) it.V = AssignX(); else if (id && Is("(")) it.V = FnRest(it.K, l2); else if (id) it.V = new Name { N = it.K, Line = l2 }; else Need(":");
                            }
                            else throw new ScriptError("I didn't expect " + Shown(Cur) + " in { … }.", Cur.Line);
                            o.L.Add(it); if (!Is("}")) Need(",");
                        }
                        return o;
                    }
                    break;
            }
            throw new ScriptError(k.K == TK.End ? "The script stops in the middle of something. Is a ) or } missing?" : "I didn't expect " + Shown(k) + " here.", line);
        }
    }

    // ==================================================================== running a script
    internal class Interp
    {
        public static readonly object Skip = new object();       // a?.b.c stops here when a is empty
        public readonly Env Globals;
        public object Returned = Undef.V; public int Depth;
        /// <summary>The app's clock (fixed in previews).</summary>
        public Func<DateTime> Clock = delegate { return DateTime.Now; };
        public readonly Random Rnd = new Random();
        int fuel, sinceClock, line; readonly Stopwatch watch = new Stopwatch(); int maxMs; int runs;
        const int MaxDepth = 900;
        public int LastSteps, LastMs;

        public Interp() { var lib = new Env(null); Lib.Install(lib); Library = lib; Globals = new Env(lib); }
        public readonly Env Library;

        /// <summary>Runs something with a budget. Anything the script does wrong comes out as a ScriptError.</summary>
        public object Budget(int steps, int ms, Func<object> what)
        {
            fuel = steps; maxMs = ms; sinceClock = 0; Depth = 0; Returned = Undef.V; watch.Reset(); watch.Start();
            try { return what(); }
            catch (ScriptError ex) { if (ex.Line == 0) ex.Line = line; throw; }
            catch (ScriptThrow ex) { throw new ScriptError(ex.Message, ex.Line); }
            catch (InsufficientExecutionStackException) { throw new ScriptError("A function calls itself too many times.", line, true); }
            catch (FormatException ex) { throw new ScriptError(ex.Message, line); }
            catch (InvalidCastException) { throw new ScriptError("A value here is the wrong kind.", line); }
            catch (ArgumentException) { throw new ScriptError("A value here is out of range.", line); }
            catch (OverflowException) { throw new ScriptError("A number here is too big.", line); }
            finally { watch.Stop(); LastSteps = steps - fuel; LastMs = (int)watch.ElapsedMilliseconds; if (++runs % 30 == 0) Weigh(); }
        }
        public void Load(Block script) { script.Exec(this, Globals); }

        /// <summary>Counts work done: big jobs inside one step (sorting, joining) cost more than one.</summary>
        public void Spend(int n)
        {
            fuel -= n; sinceClock += n;
            if (fuel < 0) throw new ScriptError("This takes too long. Is there a loop that never ends?", line, true);
            if (sinceClock > 2000) { sinceClock = 0; if (watch.ElapsedMilliseconds > maxMs) throw new ScriptError("This takes too long. Is there a loop that never ends?", line, true); }
        }
        /// <summary>After work that isn't counted in steps (turning lists into text, say).</summary>
        public void Clocked() { if (watch.ElapsedMilliseconds > maxMs) throw new ScriptError("This takes too long. Is there a loop that never ends?", line, true); }
        public object Run(Node n, Env e)
        {
            Spend(1);
            if (n is Lit) return ((Lit)n).V;
            if (n.Line > 0) line = n.Line;
            if (++Depth > MaxDepth) throw new ScriptError("A function calls itself too many times.", line, true);
            if ((Depth & 31) == 0) RuntimeHelpers.EnsureSufficientExecutionStack();
            object v = n.Eval(this, e); Depth--; return v;
        }
        public Flow Do(Node n, Env e)
        {
            if (n.Line > 0) line = n.Line;
            Spend(1);
            if (++Depth > MaxDepth) throw new ScriptError("A function calls itself too many times.", line, true);
            var f = n.Exec(this, e); Depth--; return f;
        }
        public List<object> Args(List<Node> l, Env e)
        {
            var r = new List<object>(l.Count);
            foreach (var n in l)
            {
                var s = n as Spread;
                if (s == null) { r.Add(Run(n, e)); continue; }
                object v = Run(s.X, e); var a = v as JsArr; var str = v as string;
                if (a != null) { Spend(a.L.Count); if (r.Count + a.L.Count > Js.MaxItems) throw new ScriptError("This list is too long.", line, true); r.AddRange(a.L); }
                else if (str != null) { Spend(str.Length); if (str.Length > Js.MaxItems) throw new ScriptError("This list is too long.", line, true); foreach (char c in str) r.Add(c.ToString()); }
                else throw new ScriptError("“...” needs a list.", s.Line);
            }
            return r;
        }
        public object Call(JsFn f, object[] a, int at)
        {
            if (f.Native != null) { Spend(3); object r = f.Native(this, a); if (at > 0) line = at; Clocked(); return r; }
            var n = f.Node; var e = new Env(f.Scope);
            for (int i = 0; i < n.Ps.Count; i++)
            {
                object v;
                if (i == n.Rest) { var rest = new List<object>(); for (int j = i; j < a.Length; j++) rest.Add(a[j]); v = new JsArr(rest); }
                else { v = i < a.Length ? a[i] : Undef.V; if (v is Undef && n.Defs[i] != null) v = Run(n.Defs[i], e); }
                n.Ps[i].Bind(this, e, v, false);
            }
            if (n.IsExpr) return Run(n.Body, e);
            Returned = Undef.V; var fl = Do(n.Body, e); var ret = fl == Flow.Return ? Returned : Undef.V; Returned = Undef.V;
            if (at > 0) line = at;
            return ret;
        }
        public object GetProp(object o, string k, int at)
        {
            var obj = o as JsObj;
            if (obj != null) { object v; if (obj.P.TryGetValue(k, out v)) return v; return Undef.V; }
            var a = o as JsArr;
            if (a != null)
            {
                if (k == "length") return (double)a.L.Count;
                int i; return int.TryParse(k, NumberStyles.None, CultureInfo.InvariantCulture, out i) && i < a.L.Count ? a.L[i] : Undef.V;
            }
            var s = o as string;
            if (s != null) { if (k == "length") return (double)s.Length; int i; return int.TryParse(k, NumberStyles.None, CultureInfo.InvariantCulture, out i) && i < s.Length ? (object)s[i].ToString() : Undef.V; }
            var f = o as JsFn; if (f != null) { if (k == "name") return f.Name; return f.Props != null ? f.Props.Get(k) : Undef.V; }
            return Undef.V;
        }
        public void SetProp(object o, string k, object v, int at)
        {
            var obj = o as JsObj; if (obj != null) { if (obj.Frozen) throw new ScriptError("This can't be changed.", at); obj.Set(k, v); return; }
            var a = o as JsArr;
            if (a != null)
            {
                int i;
                if (k == "length") { i = (int)Math.Max(0, Math.Min(Js.MaxItems, Js.Num(v))); if (i < a.L.Count) a.L.RemoveRange(i, a.L.Count - i); return; }
                if (!int.TryParse(k, NumberStyles.None, CultureInfo.InvariantCulture, out i)) throw new ScriptError("A list needs a number between [ and ].", at);
                if (i >= Js.MaxItems) throw new ScriptError("This list is too long.", at, true);
                if (i > a.L.Count) Spend(i - a.L.Count);
                while (a.L.Count <= i) a.L.Add(Undef.V); a.L[i] = v; return;
            }
            throw new ScriptError("“" + k + "” can't be set on " + Lib.Kind(o) + ".", at);
        }
        public string Hint(string n) { switch (n) { case "document": case "window": return " Widgets aren't web pages: draw with text(), rect(), circle()…"; case "fetch": case "XMLHttpRequest": return " Use load(\"https://…\") to get data from the internet."; case "setInterval": case "setTimeout": case "requestAnimationFrame": return " draw() already runs again by itself: see “refresh” in widget({…})."; case "require": case "process": return " Widgets can't use files or programs."; } return ""; }

        /// <summary>Every so often, counts everything the script is holding on to, so it can't slowly fill the memory.</summary>
        void Weigh()
        {
            long n = 0; var seen = new HashSet<object>(RefEq.I); var todo = new Stack<object>();
            foreach (var v in Globals.Values) todo.Push(v);
            while (todo.Count > 0)
            {
                object o = todo.Pop(); if (o == null) continue;
                var s = o as string; if (s != null) { n += 1 + s.Length / 16; goto check; }
                var a = o as JsArr; var b = o as JsObj; var f = o as JsFn; var e = o as Env;
                if (a == null && b == null && f == null && e == null) { n++; goto check; }
                if (!seen.Add(o)) continue;
                if (a != null) foreach (var x in a.L) todo.Push(x);
                else if (b != null) foreach (var x in b.P.Values) todo.Push(x);
                else if (f != null) { if (f.Scope != null) todo.Push(f.Scope); }
                else { foreach (var x in e.Values) todo.Push(x); if (e.Up != null && e.Up != Library) todo.Push(e.Up); }
                n++;
                check:
                if (n > 400000) { TooHeavy = true; return; }
            }
        }
        public bool TooHeavy;
        class RefEq : IEqualityComparer<object> { public static readonly RefEq I = new RefEq(); bool IEqualityComparer<object>.Equals(object a, object b) { return ReferenceEquals(a, b); } int IEqualityComparer<object>.GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); } }
    }

    // ==================================================================== what every script can use: Math, lists, text, dates
    internal static class Lib
    {
        public static string Kind(object v) { return v == null || v is Undef ? "nothing" : v is string ? "a text" : v is double ? "a number" : v is bool ? "true/false" : v is JsArr ? "a list" : v is JsDate ? "a date" : v is JsFn ? "a function" : "an object"; }
        static double N(object[] a, int i, double d) { return i < a.Length && !(a[i] is Undef) ? Js.Num(a[i]) : d; }
        static string S(object[] a, int i) { return i < a.Length ? Js.Str(a[i]) : "undefined"; }
        static object O(object[] a, int i) { return i < a.Length ? a[i] : Undef.V; }
        static JsFn Fn(object[] a, int i, string who) { var f = i < a.Length ? a[i] as JsFn : null; if (f == null) throw new ScriptError(who + "() needs a function, like x => x + 1.", 0); return f; }

        public static void Install(Env g)
        {
            Action<string, object> def = delegate(string n, object v) { g.Declare(n, v, true); };
            var m = new JsObj();
            Action<string, Func<double, double>> m1 = delegate(string n, Func<double, double> f) { m.Set(n, new JsFn(n, delegate(Interp it, object[] a) { return f(N(a, 0, double.NaN)); })); };
            m1("floor", Math.Floor); m1("ceil", Math.Ceiling); m1("abs", Math.Abs); m1("sqrt", Math.Sqrt); m1("sin", Math.Sin); m1("cos", Math.Cos); m1("tan", Math.Tan);
            m1("asin", Math.Asin); m1("acos", Math.Acos); m1("atan", Math.Atan); m1("log", Math.Log); m1("log2", x => Math.Log(x, 2)); m1("log10", Math.Log10); m1("exp", Math.Exp);
            m1("round", x => Math.Floor(x + 0.5)); m1("trunc", Math.Truncate); m1("sign", x => double.IsNaN(x) ? x : Math.Sign(x)); m1("cbrt", x => x < 0 ? -Math.Pow(-x, 1 / 3.0) : Math.Pow(x, 1 / 3.0));
            m.Set("PI", Math.PI); m.Set("E", Math.E);
            m.Set("pow", new JsFn("pow", (it, a) => Math.Pow(N(a, 0, double.NaN), N(a, 1, double.NaN))));
            m.Set("atan2", new JsFn("atan2", (it, a) => Math.Atan2(N(a, 0, double.NaN), N(a, 1, double.NaN))));
            m.Set("hypot", new JsFn("hypot", (it, a) => { double s = 0; foreach (var x in a) s += Js.Num(x) * Js.Num(x); return Math.Sqrt(s); }));
            m.Set("random", new JsFn("random", (it, a) => it.Rnd.NextDouble()));
            m.Set("max", new JsFn("max", (it, a) => { double r = double.NegativeInfinity; foreach (var x in a) { double d = Js.Num(x); if (double.IsNaN(d)) return double.NaN; if (d > r) r = d; } return r; }));
            m.Set("min", new JsFn("min", (it, a) => { double r = double.PositiveInfinity; foreach (var x in a) { double d = Js.Num(x); if (double.IsNaN(d)) return double.NaN; if (d < r) r = d; } return r; }));
            m.Frozen = true; def("Math", m);

            var js = new JsObj();
            js.Set("stringify", new JsFn("stringify", (it, a) => { string s = Js.ToJson(O(a, 0)); it.Spend(s.Length / 8); return s; }));
            js.Set("parse", new JsFn("parse", (it, a) => { string s = S(a, 0); it.Spend(s.Length / 8); try { return Js.ParseJson(s); } catch (FormatException ex) { throw new ScriptError(ex.Message, 0); } }));
            js.Frozen = true; def("JSON", js);

            var ob = new JsFn("Object", (it, a) => new JsObj()) { Props = new JsObj() };
            ob.Props.Set("keys", new JsFn("keys", (it, a) => { var r = new JsArr(); var o = O(a, 0) as JsObj; if (o != null) foreach (var k in o.Keys) r.L.Add(k); it.Spend(r.L.Count); return r; }));
            ob.Props.Set("values", new JsFn("values", (it, a) => { var r = new JsArr(); var o = O(a, 0) as JsObj; if (o != null) foreach (var k in o.Keys) r.L.Add(o.P[k]); it.Spend(r.L.Count); return r; }));
            ob.Props.Set("entries", new JsFn("entries", (it, a) => { var r = new JsArr(); var o = O(a, 0) as JsObj; if (o != null) foreach (var k in o.Keys) r.L.Add(new JsArr(new List<object> { k, o.P[k] })); it.Spend(r.L.Count * 3); return r; }));
            ob.Props.Set("assign", new JsFn("assign", (it, a) => { var t = O(a, 0) as JsObj; for (int i = 1; t != null && i < a.Length; i++) { var o = a[i] as JsObj; if (o != null) foreach (var k in o.Keys.ToArray()) { it.Spend(1); t.Set(k, o.P[k]); } } return t; }));
            ob.Props.Frozen = true; def("Object", ob);

            var ar = new JsFn("Array", (it, a) => { var r = new JsArr(); if (a.Length == 1 && a[0] is double) { int n = Count(it, (double)a[0]); for (int i = 0; i < n; i++) r.L.Add(Undef.V); } else r.L.AddRange(a); return r; }) { Props = new JsObj() };
            ar.Props.Set("isArray", new JsFn("isArray", (it, a) => O(a, 0) is JsArr));
            ar.Props.Set("from", new JsFn("from", (it, a) =>
            {
                var r = new JsArr(); object src = O(a, 0); var f = O(a, 1) as JsFn; var l = src as JsArr; var str = src as string; var o = src as JsObj;
                if (l != null) r.L.AddRange(l.L); else if (str != null) foreach (char c in str) r.L.Add(c.ToString());
                else if (o != null) { int n = Count(it, Js.Num(o.Get("length"))); for (int i = 0; i < n; i++) r.L.Add(Undef.V); }
                it.Spend(r.L.Count); if (f != null) for (int i = 0; i < r.L.Count; i++) r.L[i] = it.Call(f, new object[] { r.L[i], (double)i }, 0);
                return r;
            }));
            ar.Props.Frozen = true; def("Array", ar);

            var num = new JsFn("Number", (it, a) => N(a, 0, 0)) { Props = new JsObj() };
            num.Props.Set("isInteger", new JsFn("isInteger", (it, a) => { object v = O(a, 0); return v is double && Math.Floor((double)v) == (double)v; }));
            num.Props.Set("isNaN", new JsFn("isNaN", (it, a) => { object v = O(a, 0); return v is double && double.IsNaN((double)v); }));
            num.Props.Set("isFinite", new JsFn("isFinite", (it, a) => { object v = O(a, 0); return v is double && !double.IsNaN((double)v) && !double.IsInfinity((double)v); }));
            num.Props.Frozen = true; def("Number", num);
            def("String", new JsFn("String", (it, a) => a.Length == 0 ? "" : Js.Str(a[0]))); def("Boolean", new JsFn("Boolean", (it, a) => Js.Truthy(O(a, 0))));
            def("Error", new JsFn("Error", (it, a) => new JsObj().With("message", a.Length > 0 ? S(a, 0) : "")));
            def("isNaN", new JsFn("isNaN", (it, a) => double.IsNaN(N(a, 0, double.NaN)))); def("isFinite", new JsFn("isFinite", (it, a) => { double d = N(a, 0, double.NaN); return !double.IsNaN(d) && !double.IsInfinity(d); }));
            def("parseFloat", new JsFn("parseFloat", (it, a) => Lead(S(a, 0), true)));
            def("parseInt", new JsFn("parseInt", (it, a) => { double r = N(a, 1, 10); string s = S(a, 0).Trim(); if (r == 16) { long h; if (s.StartsWith("0x")) s = s.Substring(2); return long.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out h) ? (double)h : double.NaN; } return Lead(s, false); }));
            def("encodeURIComponent", new JsFn("encodeURIComponent", (it, a) => { string s = S(a, 0); if (s.Length > 8000) throw new ScriptError("This text is too long for a web address.", 0); return Uri.EscapeDataString(s); }));
            def("NaN", double.NaN); def("Infinity", double.PositiveInfinity);
            var dt = new JsFn("Date", (it, a) => Js.Str(new JsDate(it.Clock()))) { Props = new JsObj() };
            dt.Props.Set("now", new JsFn("now", (it, a) => Js.Ms(it.Clock()))); dt.Props.Frozen = true; def("Date", dt);
        }
        static int Count(Interp it, double d) { if (double.IsNaN(d) || d < 0) return 0; if (d > Js.MaxItems) throw new ScriptError("This list is too long.", 0, true); it.Spend((int)d); return (int)d; }
        static double Lead(string s, bool dot)
        {
            s = s.Trim(); int i = 0; if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++; bool d = false;
            while (i < s.Length && (char.IsDigit(s[i]) || dot && s[i] == '.' && !d)) { if (s[i] == '.') d = true; i++; }
            double r; return double.TryParse(s.Substring(0, i), NumberStyles.Float, CultureInfo.InvariantCulture, out r) ? r : double.NaN;
        }
        public static object NewDate(Interp it, object[] a)
        {
            if (a.Length == 0) return new JsDate(it.Clock());
            if (a.Length == 1)
            {
                var d0 = a[0] as JsDate; if (d0 != null) return new JsDate(d0.D);
                var s = a[0] as string;
                if (s == null) return new JsDate(Js.FromMs(Js.Num(a[0])));
                DateTime d; return new JsDate(DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out d) ? d : DateTime.MinValue);
            }
            return new JsDate(Make(N(a, 0, 2000), N(a, 1, 0), N(a, 2, 1), N(a, 3, 0), N(a, 4, 0), N(a, 5, 0)));
        }
        static DateTime Make(double y, double mo, double d, double h, double mi, double s)
        {
            try { return new DateTime((int)Math.Max(1, Math.Min(9990, y)), 1, 1).AddMonths((int)Math.Max(-20000, Math.Min(20000, mo))).AddDays(d - 1).AddHours(h).AddMinutes(mi).AddSeconds(s); }
            catch (ArgumentException) { return DateTime.MinValue; }
        }

        static int At(double i, int len) { if (double.IsNaN(i)) return 0; if (i < 0) i += len; return (int)Math.Max(0, Math.Min(len, Math.Truncate(i))); }

        /// <summary>Built-in methods: "abc".toUpperCase(), list.map(…), date.getHours()… False when there is no such method.</summary>
        public static bool Method(Interp it, object o, string k, object[] a, int line, out object r)
        {
            r = Undef.V;
            var s = o as string; if (s != null) return Text(it, s, k, a, out r);
            var l = o as JsArr; if (l != null) return ListM(it, l, k, a, out r);
            var d = o as JsDate; if (d != null) return DateM(d, k, a, out r);
            if (o is double)
            {
                double n = (double)o;
                if (k == "toFixed") { r = double.IsNaN(n) || double.IsInfinity(n) ? Js.NumStr(n) : n.ToString("F" + (int)Math.Max(0, Math.Min(15, N(a, 0, 0))), CultureInfo.InvariantCulture); return true; }
                if (k == "toString") { r = N(a, 0, 10) == 16 ? ((long)n).ToString("x") : N(a, 0, 10) == 2 ? Convert.ToString((long)n, 2) : Js.NumStr(n); return true; }
                if (k == "toLocaleString") { r = n.ToString(n == Math.Floor(n) ? "N0" : "#,0.###", CultureInfo.CurrentCulture); return true; }
                return false;
            }
            if (k == "toString") { r = Js.Str(o); return true; }
            var ob = o as JsObj; if (ob != null && k == "hasOwnProperty") { r = ob.P.ContainsKey(S(a, 0)); return true; }
            var f = o as JsFn; if (f != null && k == "call") { var b = new List<object>(a); if (b.Count > 0) b.RemoveAt(0); r = it.Call(f, b.ToArray(), line); return true; }
            return false;
        }

        static bool Text(Interp it, string s, string k, object[] a, out object r)
        {
            it.Spend(s.Length / 32); r = Undef.V;
            switch (k)
            {
                case "toUpperCase": case "toLocaleUpperCase": r = s.ToUpper(CultureInfo.CurrentCulture); return true; case "toLowerCase": case "toLocaleLowerCase": r = s.ToLower(CultureInfo.CurrentCulture); return true;
                case "trim": r = s.Trim(); return true; case "trimStart": r = s.TrimStart(); return true; case "trimEnd": r = s.TrimEnd(); return true; case "toString": r = s; return true;
                case "charAt": { int i = (int)N(a, 0, 0); r = i >= 0 && i < s.Length ? s[i].ToString() : ""; return true; }
                case "charCodeAt": case "codePointAt": { int i = (int)N(a, 0, 0); r = i >= 0 && i < s.Length ? (double)s[i] : double.NaN; return true; }
                case "at": { double i = N(a, 0, 0); if (i < 0) i += s.Length; r = i >= 0 && i < s.Length ? (object)s[(int)i].ToString() : Undef.V; return true; }
                case "slice": { int b = At(N(a, 0, 0), s.Length), e = At(N(a, 1, s.Length), s.Length); r = e > b ? s.Substring(b, e - b) : ""; return true; }
                case "substring": { int b = (int)Math.Max(0, Math.Min(s.Length, N(a, 0, 0))), e = (int)Math.Max(0, Math.Min(s.Length, N(a, 1, s.Length))); if (b > e) { int x = b; b = e; e = x; } r = s.Substring(b, e - b); return true; }
                case "substr": { int b = At(N(a, 0, 0), s.Length); int n = (int)Math.Max(0, Math.Min(s.Length - b, N(a, 1, s.Length))); r = s.Substring(b, n); return true; }
                case "indexOf": r = (double)s.IndexOf(S(a, 0), (int)Math.Max(0, Math.Min(s.Length, N(a, 1, 0))), StringComparison.Ordinal); return true; case "lastIndexOf": r = (double)s.LastIndexOf(S(a, 0), StringComparison.Ordinal); return true;
                case "includes": r = s.IndexOf(S(a, 0), StringComparison.Ordinal) >= 0; return true; case "startsWith": r = s.StartsWith(S(a, 0), StringComparison.Ordinal); return true; case "endsWith": r = s.EndsWith(S(a, 0), StringComparison.Ordinal); return true;
                case "repeat": { double n = Math.Max(0, N(a, 0, 0)); if (n * s.Length > Js.MaxText || n > Js.MaxText) throw new ScriptError("This text got too long.", 0, true); it.Spend((int)(n * s.Length / 16)); r = new StringBuilder().Insert(0, s, (int)n).ToString(); return true; }
                case "padStart": case "padEnd":
                {
                    int n = (int)Math.Max(0, Math.Min(Js.MaxText, N(a, 0, 0))); string p = a.Length > 1 ? S(a, 1) : " "; if (p.Length == 0 || n <= s.Length) { r = s; return true; }
                    var sb = new StringBuilder(); while (sb.Length < n - s.Length) sb.Append(p); sb.Length = n - s.Length; it.Spend(n / 16); r = k == "padStart" ? sb + s : s + sb; return true;
                }
                case "split":
                {
                    var l = new JsArr(); string by = S(a, 0);
                    if (a.Length == 0) l.L.Add(s); else if (by.Length == 0) foreach (char c in s) { l.L.Add(c.ToString()); if (l.L.Count > Js.MaxItems) throw new ScriptError("This list is too long.", 0, true); }
                    else foreach (var x in s.Split(new[] { by }, StringSplitOptions.None)) { l.L.Add(x); if (l.L.Count > Js.MaxItems) throw new ScriptError("This list is too long.", 0, true); }
                    it.Spend(l.L.Count); r = l; return true;
                }
                case "replace": case "replaceAll":
                {
                    string f = S(a, 0); if (f.Length == 0) { r = s; return true; }
                    var fn = O(a, 1) as JsFn; string to = fn != null ? Js.Str(it.Call(fn, new object[] { f }, 0)) : S(a, 1);
                    if (k == "replace") { int i = s.IndexOf(f, StringComparison.Ordinal); r = i < 0 ? s : Js.Join(s.Substring(0, i) + to, s.Substring(i + f.Length)); return true; }
                    if (to.Length > f.Length && (long)(s.Length / f.Length) * to.Length + s.Length > Js.MaxText * 2L) throw new ScriptError("This text got too long.", 0, true);
                    string z = s.Replace(f, to); it.Spend(z.Length / 16); r = z; return true;
                }
                case "concat": { string z = s; foreach (var x in a) z = Js.Join(z, Js.Str(x)); r = z; return true; }
                case "localeCompare": r = (double)string.Compare(s, S(a, 0), StringComparison.CurrentCultureIgnoreCase); return true;
            }
            return false;
        }

        static bool ListM(Interp it, JsArr l, string k, object[] a, out object r)
        {
            r = Undef.V; var L = l.L; int n = L.Count;
            switch (k)
            {
                case "push": it.Spend(a.Length); if (n + a.Length > Js.MaxItems) throw new ScriptError("This list is too long.", 0, true); L.AddRange(a); r = (double)L.Count; return true;
                case "pop": if (n > 0) { r = L[n - 1]; L.RemoveAt(n - 1); } return true;
                case "shift": it.Spend(n / 8); if (n > 0) { r = L[0]; L.RemoveAt(0); } return true;
                case "unshift": it.Spend(n / 8 + a.Length); if (n + a.Length > Js.MaxItems) throw new ScriptError("This list is too long.", 0, true); L.InsertRange(0, a); r = (double)L.Count; return true;
                case "map": { var f = Fn(a, 0, k); var o = new JsArr(); for (int i = 0; i < n && i < L.Count; i++) o.L.Add(it.Call(f, new object[] { L[i], (double)i, l }, 0)); r = o; return true; }
                case "filter": { var f = Fn(a, 0, k); var o = new JsArr(); for (int i = 0; i < n && i < L.Count; i++) { var x = L[i]; if (Js.Truthy(it.Call(f, new object[] { x, (double)i, l }, 0))) o.L.Add(x); } r = o; return true; }
                case "forEach": { var f = Fn(a, 0, k); for (int i = 0; i < n && i < L.Count; i++) it.Call(f, new object[] { L[i], (double)i, l }, 0); return true; }
                case "find": case "findIndex": { var f = Fn(a, 0, k); bool ix = k == "findIndex"; if (ix) r = -1.0; for (int i = 0; i < n && i < L.Count; i++) { var x = L[i]; if (Js.Truthy(it.Call(f, new object[] { x, (double)i, l }, 0))) { r = ix ? (object)(double)i : x; break; } } return true; }
                case "some": { var f = Fn(a, 0, k); r = false; for (int i = 0; i < n && i < L.Count; i++) if (Js.Truthy(it.Call(f, new object[] { L[i], (double)i, l }, 0))) { r = true; break; } return true; }
                case "every": { var f = Fn(a, 0, k); r = true; for (int i = 0; i < n && i < L.Count; i++) if (!Js.Truthy(it.Call(f, new object[] { L[i], (double)i, l }, 0))) { r = false; break; } return true; }
                case "reduce": { var f = Fn(a, 0, k); int i = 0; object acc; if (a.Length > 1) acc = a[1]; else { if (n == 0) throw new ScriptError("reduce() on an empty list needs a start value.", 0); acc = L[0]; i = 1; } for (; i < n && i < L.Count; i++) acc = it.Call(f, new object[] { acc, L[i], (double)i, l }, 0); r = acc; return true; }
                case "flatMap": { var f = Fn(a, 0, k); var o = new JsArr(); for (int i = 0; i < n && i < L.Count; i++) { object x = it.Call(f, new object[] { L[i], (double)i, l }, 0); var y = x as JsArr; if (y != null) { it.Spend(y.L.Count); o.L.AddRange(y.L); } else o.L.Add(x); if (o.L.Count > Js.MaxItems) throw new ScriptError("This list is too long.", 0, true); } r = o; return true; }
                case "flat": { var o = new JsArr(); foreach (var x in L) { var y = x as JsArr; if (y != null) { it.Spend(y.L.Count); o.L.AddRange(y.L); } else o.L.Add(x); if (o.L.Count > Js.MaxItems) throw new ScriptError("This list is too long.", 0, true); } r = o; return true; }
                case "indexOf": it.Spend(n / 4); r = (double)L.FindIndex(x => Js.Same(x, O(a, 0))); return true; case "includes": it.Spend(n / 4); r = L.FindIndex(x => Js.Same(x, O(a, 0))) >= 0; return true;
                case "at": { double i = N(a, 0, 0); if (i < 0) i += n; r = i >= 0 && i < n ? L[(int)i] : Undef.V; return true; }
                case "slice": { int b = At(N(a, 0, 0), n), e = At(N(a, 1, n), n); it.Spend(Math.Max(0, e - b)); r = new JsArr(e > b ? L.GetRange(b, e - b) : new List<object>()); return true; }
                case "splice": { int b = At(N(a, 0, 0), n), c = (int)Math.Max(0, Math.Min(n - b, N(a, 1, n - b))); it.Spend(n / 8 + a.Length); r = new JsArr(L.GetRange(b, c)); L.RemoveRange(b, c); for (int i = 2; i < a.Length; i++) { if (L.Count >= Js.MaxItems) throw new ScriptError("This list is too long.", 0, true); L.Insert(b + i - 2, a[i]); } return true; }
                case "concat": { var o = new JsArr(new List<object>(L)); foreach (var x in a) { var y = x as JsArr; if (y != null) o.L.AddRange(y.L); else o.L.Add(x); if (o.L.Count > Js.MaxItems) throw new ScriptError("This list is too long.", 0, true); } it.Spend(o.L.Count); r = o; return true; }
                case "join": { string sep = a.Length > 0 ? S(a, 0) : ","; var sb = new StringBuilder(); for (int i = 0; i < n; i++) { if (i > 0) sb.Append(sep); if (!Js.Nullish(L[i])) sb.Append(Js.Str(L[i])); if (sb.Length > Js.MaxText) throw new ScriptError("This text got too long.", 0, true); } it.Spend(n + sb.Length / 16); r = sb.ToString(); return true; }
                case "reverse": it.Spend(n); L.Reverse(); r = l; return true;
                case "fill": it.Spend(n); { int b = At(N(a, 1, 0), n), e = At(N(a, 2, n), n); for (int i = b; i < e; i++) L[i] = O(a, 0); } r = l; return true;
                case "keys": { var o = new JsArr(); for (int i = 0; i < n; i++) o.L.Add((double)i); it.Spend(n); r = o; return true; }
                case "sort": { var f = O(a, 0) as JsFn; var c = L.ToArray(); Merge(it, c, f); L.Clear(); L.AddRange(c); r = l; return true; }
            }
            return false;
        }
        /// <summary>Our own merge sort: it stays steady even when the script's compare function makes no sense.</summary>
        static void Merge(Interp it, object[] c, JsFn f)
        {
            var tmp = new object[c.Length];
            for (int w = 1; w < c.Length; w *= 2)
            {
                for (int lo = 0; lo < c.Length; lo += 2 * w)
                {
                    int mid = Math.Min(lo + w, c.Length), hi = Math.Min(lo + 2 * w, c.Length), i = lo, j = mid;
                    for (int q = lo; q < hi; q++)
                    {
                        bool left = j >= hi || i < mid && Cmp(it, c[i], c[j], f) <= 0;
                        tmp[q] = left ? c[i++] : c[j++];
                    }
                }
                Array.Copy(tmp, c, c.Length); it.Spend(c.Length);
            }
        }
        static double Cmp(Interp it, object a, object b, JsFn f) { if (f != null) { double d = Js.Num(it.Call(f, new[] { a, b }, 0)); return double.IsNaN(d) ? 0 : d; } it.Spend(1); return string.CompareOrdinal(Js.Str(a), Js.Str(b)); }

        static bool DateM(JsDate jd, string k, object[] a, out object r)
        {
            var d = jd.D; r = Undef.V;
            switch (k)
            {
                case "getHours": r = (double)d.Hour; return true; case "getMinutes": r = (double)d.Minute; return true; case "getSeconds": r = (double)d.Second; return true; case "getMilliseconds": r = (double)d.Millisecond; return true;
                case "getDate": r = (double)d.Day; return true; case "getDay": r = (double)(int)d.DayOfWeek; return true; case "getMonth": r = (double)(d.Month - 1); return true; case "getFullYear": r = (double)d.Year; return true;
                case "getTime": case "valueOf": r = d == DateTime.MinValue ? double.NaN : Js.Ms(d); return true; case "getTimezoneOffset": r = -TimeZoneInfo.Local.GetUtcOffset(d).TotalMinutes; return true;
                case "getUTCHours": r = (double)d.ToUniversalTime().Hour; return true; case "getUTCMinutes": r = (double)d.ToUniversalTime().Minute; return true; case "getUTCDate": r = (double)d.ToUniversalTime().Day; return true;
                case "setHours": jd.D = Make(d.Year, d.Month - 1, d.Day, N(a, 0, 0), N(a, 1, d.Minute), N(a, 2, d.Second)); r = Js.Ms(jd.D); return true;
                case "setMinutes": jd.D = Make(d.Year, d.Month - 1, d.Day, d.Hour, N(a, 0, 0), N(a, 1, d.Second)); r = Js.Ms(jd.D); return true;
                case "setDate": jd.D = Make(d.Year, d.Month - 1, N(a, 0, 1), d.Hour, d.Minute, d.Second); r = Js.Ms(jd.D); return true;
                case "setMonth": jd.D = Make(d.Year, N(a, 0, 0), N(a, 1, d.Day), d.Hour, d.Minute, d.Second); r = Js.Ms(jd.D); return true;
                case "setFullYear": jd.D = Make(N(a, 0, d.Year), d.Month - 1, d.Day, d.Hour, d.Minute, d.Second); r = Js.Ms(jd.D); return true;
                case "toISOString": r = d.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture); return true;
                case "toLocaleDateString": r = d.ToString("d", CultureInfo.CurrentCulture); return true; case "toLocaleTimeString": r = d.ToString("t", CultureInfo.CurrentCulture); return true; case "toString": r = Js.Str(jd); return true;
            }
            return false;
        }
    }
}
