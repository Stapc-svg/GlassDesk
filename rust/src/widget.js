// What a widget's code can call. It turns every call into a plain list, which code.rs draws.
// The numbers and rules are the same as in GlassDesk 3.5 and in the website's previews (server/run.html).
(function (native) {
"use strict"
let cmds = [], taps = [], back = null, pts = 0, inTap = false, env = {}, draw = null, meta = {}
const clamp = (v, a, b) => v !== v ? a : Math.max(a, Math.min(b, v)), none = v => v === undefined || v === null
const num = (v, d) => { v = v === undefined ? d : Number(v); return v !== v ? d : clamp(v, -20000, 20000) }
const opt = o => o && typeof o === "object" && !Array.isArray(o) && !(o instanceof Date) ? o : {}
const on = (o, k, d, lo, hi) => { if (none(o[k])) return d; const n = Number(o[k]); return n !== n ? d : clamp(n, lo, hi) }
const os = (o, k, d) => typeof o[k] === "string" ? o[k] : d, half = n => Math.round(n * 2) / 2
const fail = m => { throw new Error(m) }
const col = v => none(v) ? null : typeof v === "string" ? v : typeof v === "object" ? "gradient" in v && Array.isArray(v.gradient) ? { g: v.gradient.slice(0, 12).map(col), a: num(v.angle, 90) } : "color" in v ? { c: col(v.color), o: clamp(Number(v.alpha), 0, 1) } : null : null
const add = (...c) => { if (cmds.length >= 3000) fail("This draws too many things (more than 3000)."); cmds.push(c) }
function tap(x, y, w, h, f) {
  if (typeof f !== "function") fail("A button needs something to do: add () => { … } at the end.")
  if (taps.length >= 500) fail("This has too many buttons (more than 500).")
  taps.push({ x: num(x, 0), y: num(y, 0), w: Math.max(0, num(w, 0)), h: Math.max(0, num(h, 0)), f })
}
const need = w => { if (!env.uses.includes(w)) fail(`Add uses: ["${w}"] to widget({ … }) at the top first.`) }
const clicked = n => { if (!inTap) fail(n + "() only works when someone clicks: put it in a button.") }

const D = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"], M = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"], two = n => String(n).padStart(2, "0")
function date(d, f) {
  return f.replace(/'([^']*)'|"([^"]*)"|\\(.)|d{1,4}|M{1,4}|y{1,4}|h{1,2}|H{1,2}|m{1,2}|s{1,2}|t{1,2}|f{1,3}|%/g, (m, a, b, c) => {
    if (a !== undefined || b !== undefined || c !== undefined) return a ?? b ?? c
    const h = d.getHours(), y = d.getFullYear()
    switch (m) {
      case "%": return ""; case "d": return d.getDate(); case "dd": return two(d.getDate()); case "ddd": return env.names ? env.names[2][d.getDay()] : D[d.getDay()].slice(0, 3); case "dddd": return (env.names ? env.names[0] : D)[d.getDay()]
      case "M": return d.getMonth() + 1; case "MM": return two(d.getMonth() + 1); case "MMM": return env.names ? env.names[3][d.getMonth()] : M[d.getMonth()].slice(0, 3); case "MMMM": return (env.names ? env.names[1] : M)[d.getMonth()]
      case "h": return h % 12 || 12; case "hh": return two(h % 12 || 12); case "H": return h; case "HH": return two(h); case "m": return d.getMinutes(); case "mm": return two(d.getMinutes())
      case "s": return d.getSeconds(); case "ss": return two(d.getSeconds()); case "t": return h < 12 ? "A" : "P"; case "tt": return h < 12 ? "AM" : "PM"
    }
    return m[0] === "y" ? m.length > 2 ? String(y).padStart(m.length, "0") : two(y % 100) : String(d.getMilliseconds()).padStart(3, "0").slice(0, m.length)
  })
}
function digits(v, whole, min, max, group) {
  let [a, b = ""] = Math.abs(v).toFixed(max).split(".")
  while (b.length > min && b.endsWith("0")) b = b.slice(0, -1)
  a = a.padStart(whole, "0"); if (group) a = a.replace(/\B(?=(\d{3})+(?!\d))/g, ",")
  return a + (b ? "." + b : "")
}
function number(n, f) {
  if (!Number.isFinite(n)) return String(n)
  const std = f.match(/^([NFPCDG])(\d*)$/i)
  if (std) {
    const k = std[1].toUpperCase(), p = std[2] === "" ? k === "D" || k === "G" ? 0 : 2 : Math.min(15, +std[2]), s = n < 0 ? "-" : ""
    if (k === "G") return String(n); if (k === "D") return s + String(Math.abs(Math.round(n))).padStart(p, "0")
    return s + (k === "C" ? "$" : "") + digits(k === "P" ? n * 100 : n, 1, p, p, k !== "F") + (k === "P" ? "%" : "")
  }
  const parts = f.split(";"); let pat = parts[0], v = Math.abs(n), sign = ""
  if (n < 0) { if (parts[1]) pat = parts[1]; else sign = "-" } else if (n === 0 && parts[2]) pat = parts[2]
  if (pat.includes("%")) v *= 100
  const m = pat.match(/[#0][#0,]*(\.[#0]*)?/), bare = s => s.replace(/['"\\]/g, ""); if (!m) return sign + bare(pat)
  const [whole, dec = ""] = m[0].split("."), t = digits(v, (whole.match(/0/g) || []).length || 1, (dec.match(/0/g) || []).length, Math.min(15, dec.length), whole.includes(","))
  return (/[1-9]/.test(t) ? sign : "") + bare(pat.slice(0, m.index) + t + pat.slice(m.index + m[0].length))
}

const api = {
  widget() { }, background(v) { back = none(v) ? null : col(v) },
  gradient(l, a) { if (!Array.isArray(l)) fail('gradient() needs a list of colors, like gradient(["#ff7a4a", "#ec3468"]).'); return { gradient: [...l], angle: num(a, 90) } },
  alpha: (color, a) => ({ color, alpha: num(a, 1) }),
  text(s, x, y, o) { s = s === undefined ? "" : String(s).slice(0, 2000); o = opt(o); if (s) add("t", s, num(x, 0), num(y, 0), on(o, "width", -1, 1, 5000), on(o, "height", -1, 1, 5000), half(on(o, "size", 14, 4, 300)), os(o, "weight", "regular"), os(o, "align", "left"), !!o.wrap, col(o.color)) },
  textWidth(s, o) { o = opt(o); return native.width(String(s ?? "").slice(0, 2000), half(on(o, "size", 14, 4, 300)), os(o, "weight", "regular")) },
  rect(x, y, w, h, o) { o = opt(o); w = num(w, 0); h = num(h, 0); if (w > 0 && h > 0) add("r", num(x, 0), num(y, 0), w, h, on(o, "radius", 0, 0, 5000), none(o.color) && !none(o.stroke) ? 0 : col(o.color), none(o.stroke) ? 0 : col(o.stroke), on(o, "line", 1, .2, 200)) },
  circle(x, y, r, o) { o = opt(o); r = num(r, 0); if (r > 0) add("c", num(x, 0), num(y, 0), r, none(o.color) && !none(o.stroke) ? 0 : col(o.color), none(o.stroke) ? 0 : col(o.stroke), on(o, "line", 1, .2, 200)) },
  line(a, b, c, d, o) { o = opt(o); add("l", num(a, 0), num(b, 0), num(c, 0), num(d, 0), col(o.color), on(o, "line", 1, .2, 200), !!o.dash) },
  shape(l, o) {
    if (!Array.isArray(l)) fail("shape() needs a list of points, like [[0, 10], [20, 30]].")
    o = opt(o); const p = []; for (const q of l) { if (!Array.isArray(q) || q.length < 2) fail("Each point in shape() is a pair, like [10, 20]."); p.push(num(q[0], 0), num(q[1], 0)) }
    pts += l.length; if (pts > 20000) fail("This draws too many points."); if (l.length < 2) return
    add("p", p, none(o.fill) ? 0 : col(o.fill), none(o.color) && !none(o.fill) ? 0 : col(o.color), on(o, "line", 2, .2, 200), !!o.smooth, !!o.closed)
  },
  ring(x, y, r, v, o) { o = opt(o); r = num(r, 0); if (r > 0) add("o", num(x, 0), num(y, 0), r, clamp(num(v, 0), 0, 1), Math.min(on(o, "line", 8, .5, 400), r), on(o, "from", 0, -3600, 3600), on(o, "sweep", 360, -360, 360), col(o.color), none(o.track) ? 0 : col(o.track)) },
  bar(x, y, w, v, o) { o = opt(o); w = num(w, 0); if (w > 0) add("b", num(x, 0), num(y, 0), w, clamp(num(v, 0), 0, 1), on(o, "height", 6, .5, 1000), col(o.color), col(o.track)) },
  icon(n, x, y, s, o) { n = String(n); if (!native.icon(n)) fail(`There's no icon called “${n}”.`); add("i", n, num(x, 0), num(y, 0), clamp(num(s, 20), 2, 2000), col(opt(o).color)) },
  weatherIcon(x, y, s, c, day) { const w = env.weather; if (c === undefined && !w) return; add("w", num(x, 0), num(y, 0), clamp(num(s, 24), 2, 1000), c === undefined ? w.code : Math.trunc(clamp(num(c, 0), 0, 99)), day === undefined ? c === undefined ? w.day !== false : true : !!day) },
  tap,
  button(s, x, y, w, h, a, b) {
    s = s === undefined ? "" : String(s).slice(0, 200); x = num(x, 0); y = num(y, 0); w = num(w, 80); h = num(h, 30); const o = opt(typeof a === "function" ? b : a), f = typeof a === "function" ? a : b; if (w <= 0 || h <= 0) return
    tap(x, y, w, h, f); add("B", s, x, y, w, h, os(o, "style", "tinted"), os(o, "icon", ""), half(on(o, "size", 13, 4, 100)), on(o, "radius", 1000, 0, 1000), os(o, "weight", "semibold"), col(o.color), none(o.textColor) ? 0 : col(o.textColor))
  },
  now: () => env.now ? new Date(env.now) : new Date(),
  format(v, f) { f = f === undefined ? null : String(f).slice(0, 60); return v instanceof Date ? date(v, f ?? "M/d/yyyy h:mm tt") : number(Number(v), f ?? "#,0.##") },
  timeIn(c) { const d = api.now(), z = native.zone(String(c), d.getTime()); if (none(z)) fail(`I don't know the time in “${c}”.`); return new Date(d.getTime() + (z + d.getTimezoneOffset()) * 60000) },
  clock24: () => env.clock24, system: () => ({ ...env.system }),
  weather() { need("weather"); return env.weather ? { ...env.weather } : null }, music() { need("music"); return env.music ? { ...env.music } : null },
  playPause() { clicked("playPause"); need("music"); native.act("playPause", "") }, nextSong() { clicked("nextSong"); need("music"); native.act("nextSong", "") },
  open(u) { clicked("open"); native.act("open", String(u).slice(0, 2000)) },
  load(u, s, example) { if (env.sample) return example === undefined ? null : example; const r = native.load(String(u), num(s === undefined ? 300 : s, 300)); if (none(r)) return null; try { return /^\s*[[{]/.test(r) ? JSON.parse(r) : r } catch { return r } },
  loadError: u => env.sample ? null : native.loadError(String(u)) ?? null,
  store: Object.freeze({
    get(k, d, example) { const v = native.get(String(k)); return none(v) ? env.sample && example !== undefined ? example : d : JSON.parse(v) },
    set(k, v) { native.set(String(k), JSON.stringify(v ?? null)) }, remove(k) { native.set(String(k), null) }
  })
}
globalThis.__start = (code, json, more) => {
  env = JSON.parse(json); if (more) { api.app = (k, v) => more(k, v === undefined ? "" : String(v)); api.cfg = () => env.cfg; api.picture = (k, x, y, w, h, o) => add("P", String(k), x, y, w, h, on(opt(o), "radius", 0, 0, 500)) }
  const names = Object.keys(api), dims = [env.width, env.height, env.dark]
  draw = new Function(...names, "width", "height", "dark", "return (function () {\n" + code + "\n;return typeof draw === 'function' ? draw : null }).call({})")(...names.map(n => api[n]), ...dims)
  if (!draw) fail("The widget needs a draw() function.")
}
// reads the widget({ … }) at the top of a code, without drawing
const CATS = ["Time", "Productivity", "System", "Weather", "Finance", "News", "Health", "Fun", "Other"]
globalThis.__meta = code => {
  let o = {}; const keep = ["gradient", "alpha", "now", "format", "clock24", "timeIn", "textWidth"], list = {}; for (const k of Object.keys(api)) list[k] = keep.includes(k) ? api[k] : () => null
  list.widget = v => { o = opt(v) }; list.store = { get: (k, d) => d, set() { }, remove() { } }; list.system = () => ({ cpu: 0, memory: 0, disk: 0, battery: null })
  const names = Object.keys(list); new Function(...names, "width", "height", "dark", "return (function () {\n" + code + "\n}).call({})")(...names.map(n => list[n]), 360, 170, true)
  const m = { w: 360, h: 170, sites: [], uses: [] }, z = o.size, str = (k, n) => typeof o[k] === "string" ? o[k].replace(/[\r\n]/g, " ").slice(0, n) : null
  if (Array.isArray(z) && z.length === 2) { m.w = clamp(Number(z[0]), 100, 800); m.h = clamp(Number(z[1]), 60, 800) } else if (z === "small") m.w = m.h = 170; else if (z === "large") m.w = m.h = 360; else if (!none(z) && z !== "medium") fail('size is "small", "medium", "large" or [width, height].')
  m.refresh = on(o, "refresh", 60, 1, 86400); m.name = str("name", 60); m.about = str("about", 300); m.author = str("author", 40); m.category = str("category", 20); if (m.category && !CATS.includes(m.category)) fail("category is one of: " + CATS.join(", ") + ".")
  for (let q of Array.isArray(o.sites) ? o.sites : []) { q = String(q).trim().toLowerCase().replace(/^https:\/\//, "").replace(/\/+$/, ""); if (!/^[a-z0-9-]+(\.[a-z0-9-]+)+$/.test(q)) fail('sites needs plain names, like "api.example.com".'); if (m.sites.length >= 5) fail("A widget can use up to 5 sites."); if (!m.sites.includes(q)) m.sites.push(q) }
  for (const q of Array.isArray(o.uses) ? o.uses : []) { if (q !== "music" && q !== "weather") fail('uses can have "music" and "weather".'); if (!m.uses.includes(q)) m.uses.push(q) }
  return JSON.stringify(m)
}
// draws once; with x and y, someone clicked there first
globalThis.__run = (json, x, y) => {
  env = JSON.parse(json)
  if (x !== undefined) { let t; for (const q of taps) if (x >= q.x && y >= q.y && x < q.x + q.w && y < q.y + q.h) t = q; if (t) { inTap = true; try { t.f() } finally { inTap = false } } env = JSON.parse(json) }
  cmds = []; const old = taps; taps = []; pts = 0; back = null
  try { draw({ width: env.width, height: env.height, dark: env.dark }) } catch (e) { taps = old; throw e }
  return JSON.stringify({ back, cmds, taps: taps.map(t => [t.x, t.y, t.w, t.h]) })
}
})
