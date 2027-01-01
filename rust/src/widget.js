// What a widget's code can call. It turns every call into a plain list, which code.rs draws.
// The numbers and rules are the same as in GlassDesk 3.5. The website's previews (server/run.html) use this file too.
(function (native) {
"use strict"
let cmds = [], taps = [], back = null, pts = 0, inTap = false, env = {}, draw = null, meta = {}
// movement: the time in milliseconds, what is on its way somewhere, and how many pictures a second the code wants
let T = 0, still = true, moving = false, fps = 0, own = false, ways = new Map(), used = new Set(), swaps = new Map(), bursts = []
// the mouse: where it is, the places that care about it, and what is being dragged
let told = 0, hint = "", clocks = 0, beats = new Map(), later = [], wake = null, /* settings: what they are, from widget({ … }) */ wishes = []
let ptr = null, looks = 0, areas = [], drags = [], wheels = [], held = -1, order = 0, buttons = 0, M = null, /* what a clip lets through */ cut = null, answer = null, logs = []
const clamp = (v, a, b) => v !== v ? a : Math.max(a, Math.min(b, v)), none = v => v === undefined || v === null
const num = (v, d) => { v = v === undefined ? d : Number(v); return v !== v ? d : Math.round(clamp(v, -20000, 20000) * 1e4) / 1e4 }
const opt = o => o && typeof o === "object" && !Array.isArray(o) && !(o instanceof Date) ? o : {}
const on = (o, k, d, lo, hi) => { if (none(o[k])) return d; const n = Number(o[k]); return n !== n ? d : clamp(n, lo, hi) }
const os = (o, k, d) => typeof o[k] === "string" ? o[k] : d, half = n => Math.round(n * 2) / 2
const fail = m => { throw new Error(m) }
const col = v => none(v) ? null : typeof v === "string" ? v : typeof v === "object" ? "gradient" in v && Array.isArray(v.gradient) ? { g: v.gradient.slice(0, 12).map(col), a: num(v.angle, 90) } : "color" in v ? { c: col(v.color), o: clamp(Number(v.alpha), 0, 1) } : null : null
const add = (...c) => { if (cmds.length >= 3000) fail("This draws too many things (more than 3000)."); cmds.push(c) }
// a place in the widget. In a group() that was moved, turned or made bigger, it moves along
function place(x, y, w, h) {
  x = num(x, 0); y = num(y, 0); w = Math.max(0, num(w, 0)); h = Math.max(0, num(h, 0)); if (!M) return { x, y, w, h }
  const X = [], Y = []; for (const [a, b] of [[x, y], [x + w, y], [x, y + h], [x + w, y + h]]) { X.push(M[0] * a + M[2] * b + M[4]); Y.push(M[1] * a + M[3] * b + M[5]) }
  let x0 = Math.min(...X), y0 = Math.min(...Y), x1 = Math.max(...X), y1 = Math.max(...Y); if (cut) { x0 = Math.max(x0, cut[0]); y0 = Math.max(y0, cut[1]); x1 = Math.min(x1, cut[2]); y1 = Math.min(y1, cut[3]) }
  return { x: num(x0), y: num(y0), w: num(Math.max(0, x1 - x0)), h: num(Math.max(0, y1 - y0)) }
}
// a point of the widget, seen from inside the group
const inward = (x, y, m = M) => { if (!m) return [x, y]; const d = m[0] * m[3] - m[1] * m[2] || 1e-6, u = x - m[4], v = y - m[5]; return [(m[3] * u - m[2] * v) / d, (m[0] * v - m[1] * u) / d] }
const within = (p, x, y) => x >= p.x && y >= p.y && x < p.x + p.w && y < p.y + p.h, top = (l, x, y) => { let t = -1; l.forEach((q, i) => { if (within(q, x, y) && (t < 0 || q.z > l[t].z)) t = i }); return t }
const many = (l, n, w) => { if (l.length >= n) fail(`This has too many ${w} (more than ${n}).`) }, does = (f, n) => { if (typeof f !== "function") fail(`${n} needs something to do: add () => { … } at the end.`) }
function tap(x, y, w, h, f) {
  does(f, "A button"); many(taps, 500, "buttons")
  taps.push({ ...place(x, y, w, h), f, z: ++order })
}
const need = w => { if (!env.uses.includes(w)) fail(`Add uses: ["${w}"] to widget({ … }) at the top first.`) }
const clicked = n => { if (!inTap) fail(n + "() only works when someone clicks: put it in a button.") }

// ---------- movement ----------
const hex2 = v => Math.round(clamp(v, 0, 255)).toString(16).padStart(2, "0"), rgba = v => v && typeof v === "object" ? "color" in v ? (([r, g, b, a]) => [r, g, b, a * clamp(Number(v.alpha), 0, 1)])(rgba(v.color)) : "gradient" in v && v.gradient.length ? rgba(v.gradient[0]) : [255, 255, 255, 1] : native.color(none(v) ? "text" : String(v)), css = c => "#" + hex2(c[0]) + hex2(c[1]) + hex2(c[2]) + (c[3] < .999 ? hex2(c[3] * 255) : "")
const mix = (a, b, t) => { t = clamp(Number(t), 0, 1); if (typeof a === "number" && typeof b === "number") return a + (b - a) * t; const p = rgba(a), q = rgba(b); return css(p.map((v, i) => v + (q[i] - v) * t)) }
// a number, a color, a gradient, or a list of numbers or points: as one flat list, and back again
function flat(v) {
  if (typeof v === "number") return ["n", [v === v ? v : 0]]; if (typeof v === "string") return ["c", rgba(v)]
  if (Array.isArray(v)) { const l = []; for (const q of v) if (Array.isArray(q)) for (const x of q) l.push(num(x, 0)); else l.push(num(q, 0)); if (l.length > 4000) fail("animate() can move up to 4000 numbers at once."); return ["l" + v.length, l] }
  if (v && typeof v === "object") { if (Array.isArray(v.gradient)) return ["g" + v.gradient.length, v.gradient.flatMap(rgba)]; if ("color" in v) return ["c", rgba(v)] }
  if (typeof v === "boolean") return ["n", [+v]]; fail("animate() can move a number, a color, or a list of numbers.")
}
function shaped(l, k, to) {
  if (k === "n") return l[0]; if (k === "c") return css(l); if (k[0] === "g") return { gradient: to.gradient.map((_, i) => css(l.slice(i * 4, i * 4 + 4))), angle: to.angle }
  let i = 0; return to.map(q => Array.isArray(q) ? q.map(() => l[i++]) : l[i++])
}
const fall = t => t < 1 / 2.75 ? 7.5625 * t * t : t < 2 / 2.75 ? 7.5625 * (t -= 1.5 / 2.75) * t + .75 : t < 2.5 / 2.75 ? 7.5625 * (t -= 2.25 / 2.75) * t + .9375 : 7.5625 * (t -= 2.625 / 2.75) * t + .984375
// where something is now, and how fast it goes. Written so a new goal in the middle of the way never makes a jump
function where(a, out, speed) {
  const t = T - a.t0, ms = a.ms, n = a.to.length; if (t >= ms * (a.style === "smooth" ? 1.4 : a.style === "spring" ? 1.3 : 1)) { for (let i = 0; i < n; i++) { out[i] = a.to[i]; if (speed) speed[i] = 0 } return true }
  if (a.style === "smooth") { const w = 6.4 / ms, e = Math.exp(-w * t); for (let i = 0; i < n; i++) { const A = a.from[i] - a.to[i], B = a.v[i] + w * A; out[i] = a.to[i] + (A + B * t) * e; if (speed) speed[i] = (B - w * (A + B * t)) * e } }
  else if (a.style === "spring") { const z = .5, w = 9 / ms, d = w * Math.sqrt(1 - z * z), e = Math.exp(-z * w * t), c = Math.cos(d * t), s = Math.sin(d * t); for (let i = 0; i < n; i++) { const A = a.from[i] - a.to[i], B = (a.v[i] + z * w * A) / d; out[i] = a.to[i] + (A * c + B * s) * e; if (speed) speed[i] = e * ((B * d - z * w * A) * c - (A * d + z * w * B) * s) } }
  else { const k = a.style === "bounce" ? fall(t / ms) : t / ms; for (let i = 0; i < n; i++) { out[i] = a.from[i] + (a.to[i] - a.from[i]) * k; if (speed) speed[i] = 0 } }
  return false
}
function glide(name, goal, o, mine) {
  if (mine) own = true; const q = typeof o === "number" ? { time: o } : opt(o), ms = on(q, "time", 350, 20, 20000), style = ["spring", "linear", "bounce"].includes(q.style) ? q.style : "smooth"; if (still) return goal
  const [k, to] = flat(goal); let a = ways.get(name); used.add(name)
  if (!a || a.k !== k) { if (ways.size >= 3000) { for (const n of ways.keys()) if (!used.has(n)) ways.delete(n); if (ways.size >= 3000) fail("This animates too many things (more than 3000).") } const from = q.from === undefined ? to : flat(q.from)[1]; a = { k, to, from: from.length === to.length ? from : to, v: to.map(() => 0), t0: T, ms: from === to ? 0 : ms, style }; ways.set(name, a) }
  else if (to.some((v, i) => v !== a.to[i])) { const at = [], v = []; where(a, at, v); Object.assign(a, { to, from: at, v, t0: T, ms, style }) }
  const l = []; if (where(a, l)) return goal; moving = true; return shaped(l, k, goal)
}
const over = (x, y, w, h) => { const p = place(x, y, w, h); looks = Math.max(looks, 1); if (areas.length < 1000) areas.push(p); return !!ptr && within(p, ptr.x, ptr.y) }
function drag(x, y, w, h, f) { does(f, "drag()"); many(drags, 200, "places to drag"); drags.push({ ...place(x, y, w, h), f, m: M, z: ++order }) }
// is the mouse button down on this place?
const pressed = p => !!ptr && ptr.down && held < 0 && within(p, ptr.x, ptr.y) && within(p, ptr.x0, ptr.y0)

const D = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"], MO = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"], two = n => String(n).padStart(2, "0")
function date(d, f) {
  return f.replace(/'([^']*)'|"([^"]*)"|\\(.)|d{1,4}|M{1,4}|y{1,4}|h{1,2}|H{1,2}|m{1,2}|s{1,2}|t{1,2}|f{1,3}|%/g, (m, a, b, c) => {
    if (a !== undefined || b !== undefined || c !== undefined) return a ?? b ?? c
    const h = d.getHours(), y = d.getFullYear()
    switch (m) {
      case "%": return ""; case "d": return d.getDate(); case "dd": return two(d.getDate()); case "ddd": return env.names ? env.names[2][d.getDay()] : D[d.getDay()].slice(0, 3); case "dddd": return (env.names ? env.names[0] : D)[d.getDay()]
      case "M": return d.getMonth() + 1; case "MM": return two(d.getMonth() + 1); case "MMM": return env.names ? env.names[3][d.getMonth()] : MO[d.getMonth()].slice(0, 3); case "MMMM": return (env.names ? env.names[1] : MO)[d.getMonth()]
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

// what people can change in the widget's settings, without touching its code: settings: { fish: 5, color: "blue", night: false, food: ["Pizza", "Sushi"] }
const KEPT = "\u2699", isColor = v => typeof v === "string" && /^#([0-9a-f]{3,4}|[0-9a-f]{6}|[0-9a-f]{8})$/i.test(v), TONES = ["red", "orange", "yellow", "green", "mint", "teal", "cyan", "blue", "accent", "indigo", "purple", "pink", "brown", "gray", "white", "black", "text", "secondary"]
function options(o) {
  if (none(o)) return []; if (typeof o !== "object" || Array.isArray(o)) fail('settings is a list of names and first values, like settings: { fish: 5, color: "blue" }.')
  return Object.entries(o).slice(0, 30).map(([key, v]) => {
    const q = Array.isArray(v) ? { options: v } : v && typeof v === "object" ? v : { start: v }, list = Array.isArray(q.options) ? q.options.slice(0, 60).map(x => String(x).slice(0, 80)) : null; let start = q.start; if (list) start = none(start) ? list[0] : String(start)
    if (!list && !["string", "number", "boolean"].includes(typeof start)) fail(`The setting “${key}” needs a first value: a number, words, true or false, or a list to choose from.`)
    const name = String(q.name ?? key.replace(/([a-z])([A-Z])/g, "$1 $2").replace(/_/g, " ").toLowerCase()).slice(0, 40), s = { key: key.slice(0, 60), name: name[0].toUpperCase() + name.slice(1), kind: list ? "pick" : typeof start === "boolean" ? "switch" : typeof start === "number" ? "number" : isColor(start) || TONES.includes(start) && /colou?r/i.test(key) || q.kind === "color" ? "color" : "text", start }
    if (list) s.options = list; if (s.kind === "number") { s.min = num(q.min, Math.min(0, start)); s.max = num(q.max, Math.max(start * 4, 10)); s.step = Math.abs(num(q.step, Number.isInteger(start) && Number.isInteger(s.min) ? 1 : (s.max - s.min) / 100)) || 1 } if (q.lines) s.lines = true; if (typeof q.about === "string") s.about = q.about.slice(0, 160); return s
  })
}
// is what was kept still something this setting can be?
const fits = (s, v) => s.kind === "pick" ? s.options.includes(v) : s.kind === "number" ? typeof v === "number" && v === v : s.kind === "switch" ? typeof v === "boolean" : typeof v === "string"
// a number between 0 and 1 for every place, always the same one
const speck = (x, y) => { let h = Math.imul(x + 101, 0x27d4eb2d) ^ Math.imul(y + 57, 0x165667b1); h = Math.imul(h ^ h >>> 15, 0x2c1b3c6d); h = Math.imul(h ^ h >>> 12, 0x297a2d39); return ((h ^ h >>> 15) >>> 0) / 4294967296 }

const api = {
  widget(o) { wishes = options(opt(o).settings) }, background(v) { back = none(v) ? null : col(v) },
  gradient(l, a) { if (!Array.isArray(l)) fail('gradient() needs a list of colors, like gradient(["#ff7a4a", "#ec3468"]).'); return { gradient: [...l], angle: num(a, 90) } },
  alpha: (color, a) => ({ color, alpha: num(a, 1) }),
  text(s, x, y, o) {
    s = s === undefined ? "" : String(s).slice(0, 2000); o = opt(o); x = num(x, 0); y = num(y, 0); const w = on(o, "width", -1, 1, 5000), h = on(o, "height", -1, 1, 5000), z = half(on(o, "size", 14, 4, 300)), put = (s, dy, a) => { if (s) add("t", s, x, num(y + dy), w, h, z, os(o, "weight", "regular"), os(o, "align", "left"), !!o.wrap, a < 1 ? { c: col(o.color), o: num(a) } : col(o.color), !!o.middle) }
    if (none(o.swap) || o.swap === false || still) return put(s, 0, 1)
    // other words than before: the old ones go up and the new ones come from below
    own = true; const n = o.swap === true ? "\0w" + buttons++ : ".." + o.swap, q = swaps.get(n); if (!q) { swaps.set(n, { s, old: "", t: -1e9 }); return put(s, 0, 1) } if (q.s !== s) { q.old = q.s; q.s = s; q.t = T }
    const t = clamp((T - q.t) / 320, 0, 1), k = t * t * (3 - 2 * t), d = Math.min(9, z * .45); if (t >= 1) return put(s, 0, 1); moving = true; put(q.old, -d * k, 1 - k); put(s, d * (1 - k), k)
  },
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
  icon(n, x, y, s, o) {
    n = String(n); if (!native.icon(n)) fail(`There's no icon called “${n}”.`); o = opt(o); x = num(x, 0); y = num(y, 0); s = clamp(num(s, 20), 2, 2000); const put = (n, k, a) => add("i", n, num(x + s * (1 - k) / 2), num(y + s * (1 - k) / 2), num(s * k), a < 1 ? { c: col(o.color), o: num(a) } : col(o.color))
    if (none(o.swap) || o.swap === false || still) return put(n, 1, 1); own = true; const id = o.swap === true ? "\0i" + buttons++ : ".i" + o.swap, q = swaps.get(id); if (!q) { swaps.set(id, { s: n, old: "", t: -1e9 }); return put(n, 1, 1) } if (q.s !== n) { q.old = q.s; q.s = n; q.t = T }
    const t = clamp((T - q.t) / 240, 0, 1), k = t * t * (3 - 2 * t); if (t >= 1) return put(n, 1, 1); moving = true; put(q.old, 1 - k * .4, 1 - k); put(n, .6 + k * .4, k)
  },
  weatherIcon(x, y, s, c, day, o) {
    const w = env.weather; if (c === undefined && !w) return; x = num(x, 0); y = num(y, 0); s = clamp(num(s, 24), 2, 1000); const put = (c, d, k, a) => add("w", num(x + s * (1 - k) / 2), num(y + s * (1 - k) / 2), num(s * k), c, d, num(a)); c = c === undefined ? w.code : Math.trunc(clamp(num(c, 0), 0, 99)); day = day === undefined ? c === undefined ? w.day !== false : true : !!day
    const n = opt(o).swap, now = kindOf(c) + day; if (none(n) || n === false || still) return put(c, day, 1, 1); own = true; const id = ".q" + n, q = swaps.get(id); if (!q) { swaps.set(id, { s: now, c, day, old: null, t: -1e9 }); return put(c, day, 1, 1) } if (q.s !== now) { q.old = [q.c, q.day]; q.t = T } q.s = now; q.c = c; q.day = day
    const t = clamp((T - q.t) / 380, 0, 1), k = t * t * (3 - 2 * t); if (t >= 1 || !q.old) return put(c, day, 1, 1); moving = true; put(...q.old, 1 - k * .35, 1 - k); put(c, day, .65 + k * .35, k)
  },
  tap,
  button(s, x, y, w, h, a, b) {
    s = s === undefined ? "" : String(s).slice(0, 200); x = num(x, 0); y = num(y, 0); w = num(w, 80); h = num(h, 30); const o = opt(typeof a === "function" ? b : a), f = typeof a === "function" ? a : b; if (w <= 0 || h <= 0) return
    tap(x, y, w, h, f); const n = "\0b" + buttons++, hot = over(x, y, w, h), down = pressed(taps[taps.length - 1])
    add("B", s, x, y, w, h, os(o, "style", "tinted"), os(o, "icon", ""), half(on(o, "size", 13, 4, 100)), on(o, "radius", 1000, 0, 1000), os(o, "weight", "semibold"), col(o.color), none(o.textColor) ? 0 : col(o.textColor), num(glide(n + "h", +hot, 160), 0), num(glide(n + "p", +down, down ? 90 : 300), 0))
  },
  now: () => env.now ? new Date(env.now + T - told) : new Date(),
  format(v, f) { f = f === undefined ? null : String(f).slice(0, 60); return v instanceof Date ? date(v, f ?? "M/d/yyyy h:mm tt") : number(Number(v), f ?? "#,0.##") },
  timeIn(c) { const d = api.now(), z = native.zone(String(c), d.getTime()); if (none(z)) fail(`I don't know the time in “${c}”.`); return new Date(d.getTime() + (z + d.getTimezoneOffset()) * 60000) },
  clock24: () => env.clock24, system: () => ({ ...env.system }),
  // the language of GlassDesk ("en", "he"…). With { en: "Water", he: "מים" } it picks the right words, and it knows a few of its own, like "Today"
  language(l) { const c = env.lang ?? "en"; if (none(l)) return c; if (typeof l !== "object") return env.words?.[l] ?? String(l); return String(l[c] ?? l.en ?? Object.values(l)[0] ?? "") },
  weather() { need("weather"); return env.weather ? { ...env.weather } : null }, music() { need("music"); return env.music ? { ...env.music } : null },
  playPause() { clicked("playPause"); need("music"); native.act("playPause", "") }, nextSong() { clicked("nextSong"); need("music"); native.act("nextSong", "") },
  open(u) { clicked("open"); native.act("open", String(u).slice(0, 2000)) },
  load(u, s, example) { if (env.sample) return example === undefined ? null : example; const r = native.load(String(u), num(s === undefined ? 300 : s, 300)); if (none(r)) return null; try { return /^\s*[[{]/.test(r) ? JSON.parse(r) : r } catch { return r } },
  loadError: u => env.sample ? null : native.loadError(String(u)) ?? null,
  // ---------- things that move
  animate(name, to, o) { if (to === undefined) fail('animate() needs a name and where to go, like animate("x", 120).'); return glide("." + String(name).slice(0, 100), to, o, true) },
  live(n) { fps = Math.max(fps, clamp(num(n, 30), 1, 60)); own = true; return still ? 3 : T / 1000 },
  every(ms, f) {
    does(f, "every()"); const n = clocks++; ms = clamp(num(ms, 1000), 10, 864e5); if (still) return; own = true; let at = beats.get(n); if (at === undefined) at = T
    for (let i = 0; T - at >= ms; i++) { at += ms; if (i > 9) { at = T; break } f() } beats.set(n, at); wake = Math.min(wake ?? 1e12, Math.max(1, at + ms - T))
  },
  after(ms, f) { does(f, "after()"); if (later.length >= 100) fail("Too many things are waiting in after() (more than 100)."); if (!still) later.push({ at: T + clamp(num(ms, 1000), 0, 864e5), f }) },
  mix, group(o, f) {
    if (typeof o === "function") [o, f] = [{}, o]; does(f, "group()"); o = opt(o); const x = num(o.x, 0), y = num(o.y, 0), z = on(o, "scale", 1, .001, 100), r = num(o.rotate, 0), a = on(o, "alpha", 1, 0, 1), px = none(o.pixel) ? 0 : on(o, "pixel", 0, .5, 100), c = Array.isArray(o.clip) ? o.clip.slice(0, 5).map(v => num(v, 0)) : 0
    const q = r * Math.PI / 180, co = Math.cos(q) * z, si = Math.sin(q) * z, m = M, n = m || [1, 0, 0, 1, 0, 0]; if ((depth += 1) > 12) fail("Too many groups inside each other (more than 12).")
    M = [n[0] * co + n[2] * si, n[1] * co + n[3] * si, n[2] * co - n[0] * si, n[3] * co - n[1] * si, n[0] * x + n[2] * y + n[4], n[1] * x + n[3] * y + n[5]]; const was = cut; if (c && c.length > 3) { cut = null; const p = place(c[0], c[1], c[2], c[3]), q = [p.x, p.y, p.x + p.w, p.y + p.h]; cut = was ? [Math.max(q[0], was[0]), Math.max(q[1], was[1]), Math.min(q[2], was[2]), Math.min(q[3], was[3])] : q } const at = cmds.length; add("(", 0, x, y, z, r, a, c, px); try { f() } finally { M = m; cut = was; depth-- } cmds[at][1] = cmds.length - at - 1; add(")")
  },
  confetti(x, y) { if (!still && bursts.length < 8) { const p = place(x === undefined ? env.width / 2 : x, y === undefined ? env.height / 2 : y, 0, 0); bursts.push({ x: p.x, y: p.y, t: T, n: bursts.length + Math.floor(T) }); moving = true } },
  // ---------- the mouse
  hover: (x, y, w, h) => over(x, y, w, h), tip(x, y, w, h, words) { if (over(x, y, w, h) && !none(words)) { hint = String(words).slice(0, 200); looks = 2 } }, mouse() { looks = 2; if (!ptr) return null; const [x, y] = inward(ptr.x, ptr.y); return { x, y, down: ptr.down } }, drag,
  scroll(x, y, w, h, f) { does(f, "scroll()"); many(wheels, 100, "places to scroll"); wheels.push({ ...place(x, y, w, h), f, z: ++order }) },
  // ---------- ready to use
  toggle(x, y, is, f, o) {
    does(f, "toggle()"); o = opt(o); x = num(x, 0); y = num(y, 0); const n = "\0t" + buttons++, h = on(o, "size", 24, 8, 200), w = h * 1.75, v = glide(n, is ? 1 : 0, 280), hot = glide(n + "h", +over(x, y, w, h), 160); tap(x - 4, y - 4, w + 8, h + 8, () => f(!is)); const down = glide(n + "p", +pressed(taps[taps.length - 1]), 140), r = h / 2 - h * .09
    api.rect(x, y, w, h, { radius: h / 2, color: mix("track", o.color ?? "green", v) }); if (hot > .01) api.rect(x, y, w, h, { radius: h / 2, color: api.alpha("white", .1 * hot) }); const k = r * (1 + .28 * down), cx = x + h / 2 + (w - h) * v - (v - .5) * 2 * (k - r); api.rect(cx - k, y + h / 2 - r, k * 2, r * 2, { radius: r, color: "white" })
  },
  check(x, y, is, f, o) {
    does(f, "check()"); o = opt(o); x = num(x, 0); y = num(y, 0); const n = "\0c" + buttons++, s = on(o, "size", 20, 6, 300), v = glide(n, is ? 1 : 0, { time: 320, style: is ? "spring" : "smooth" }), hot = glide(n + "h", +over(x, y, s, s), 160); tap(x - 5, y - 5, s + 10, s + 10, () => f(!is)); const k = o.color ?? "blue", m = s / 2, r = m - s * .04, sq = !!o.square
    const box = (r, p) => sq ? api.rect(x + m - r, y + m - r, r * 2, r * 2, { radius: r * .5, ...p }) : api.circle(x + m, y + m, r, p)
    if (hot > .01) box(r, { color: api.alpha(k, .16 * hot) }); box(r - s * .03, { stroke: api.mix(o.ring ?? "gray", k, v), line: s * .07 }); if (v > .02) box(r * Math.min(1.12, v), { color: k })
    const p = [[.29, .52], [.44, .67], [.72, .36]].map(q => [x + q[0] * s, y + q[1] * s]), t = clamp(v * 1.5 - .5, 0, 1); if (t > .02) { const a = t < .36 ? [p[0], [p[0][0] + (p[1][0] - p[0][0]) * t / .36, p[0][1] + (p[1][1] - p[0][1]) * t / .36]] : [p[0], p[1], [p[1][0] + (p[2][0] - p[1][0]) * (t - .36) / .64, p[1][1] + (p[2][1] - p[1][1]) * (t - .36) / .64]]; api.shape(a, { color: "white", line: s * .095 }) }
  },
  slider(x, y, w, v, f, o) {
    does(f, "slider()"); o = opt(o); x = num(x, 0); y = num(y, 0); w = Math.max(20, num(w, 160)); const n = "\0s" + buttons++, lo = num(o.min, 0), hi = num(o.max, 1), step = num(o.step, 0), h = on(o, "height", 6, 1, 100), r = Math.max(h / 2 + 1.5, on(o, "knob", 9, 2, 100)), at = clamp((num(v, lo) - lo) / (hi - lo || 1), 0, 1), mine = held >= 0 && held === drags.length
    const hot = glide(n + "h", +(over(x - r, y - r, w + r * 2, h + r * 2) || mine), 160), k = mine ? (ways.delete(n), at) : glide(n, at, 220), go = (mx, my, done) => { let q = lo + clamp((mx - x) / w, 0, 1) * (hi - lo); if (step > 0) q = Math.round(q / step) * step; f(Number(q.toFixed(6)), done) }; if (mine) glide(n, at, 220)
    drag(x - r - 4, y + h / 2 - r - 6, w + r * 2 + 8, r * 2 + 12, go); api.rect(x, y, w, h, { radius: h / 2, color: o.track ?? "track" }); if (k > .001) api.rect(x, y, Math.max(h, w * k), h, { radius: h / 2, color: o.color ?? "accent" }); const c = x + w * k; api.circle(c, y + h / 2 + 1, r + hot * 1.4, { color: api.alpha("black", .16) }); api.circle(c, y + h / 2, r + hot * 1.2, { color: "white" })
  },
  scrollArea(x, y, w, h, o, f) {
    if (typeof o === "function") [o, f] = [{}, o]; does(f, "scrollArea()"); o = opt(o); x = num(x, 0); y = num(y, 0); w = num(w, 100); h = num(h, 100); const n = "\0v" + buttons++, most = [Math.max(0, num(o.width, w) - w), Math.max(0, num(o.height, h) - h)]; let q = ways.get(n + "s"); if (!q) ways.set(n + "s", q = { x: 0, y: 0, way: [] }); used.add(n + "s")
    q.x = clamp(q.x, 0, most[0]); q.y = clamp(q.y, 0, most[1]); const flat = most[0] > most[1]
    if (most[0] || most[1]) {
      // it follows the mouse, and goes on a little when you let go
      drag(x, y, w, h, (a, b, done) => { if (!q.on) { q.on = [a, b, q.x, q.y]; q.way = [] } q.way.push([T, a, b]); while (q.way.length > 1 && T - q.way[0][0] > 90) q.way.shift(); q.x = q.on[2] - (a - q.on[0]); q.y = q.on[3] - (b - q.on[1]); if (done) { const [t, c, d] = q.way[0], dt = Math.max(30, T - t); q.x -= (a - c) / dt * 170; q.y -= (b - d) / dt * 170; q.on = null } q.x = clamp(q.x, 0, most[0]); q.y = clamp(q.y, 0, most[1]) })
      api.scroll(x, y, w, h, by => { if (flat) q.x = clamp(q.x + by * 84, 0, most[0]); else q.y = clamp(q.y + by * 84, 0, most[1]) })
    }
    const at = glide(n, [q.x, q.y], q.on ? 45 : 420); api.group({ clip: [x, y, w, h, on(o, "radius", 0, 0, 500)] }, () => api.group({ x: x - at[0], y: y - at[1] }, () => f(at[0], at[1])))
    const bar = glide(n + "b", over(x, y, w, h) || q.on ? 1 : 0, 250); if (o.bar !== false && bar > .02) { if (most[1]) { const t = Math.max(18, h * h / (h + most[1])); api.rect(x + w - 4, y + (h - t) * at[1] / most[1], 3, t, { radius: 1.5, color: api.alpha("text", .3 * bar) }) } if (most[0]) { const t = Math.max(18, w * w / (w + most[0])); api.rect(x + (w - t) * at[0] / most[0], y + h - 3, t, 3, { radius: 1.5, color: api.alpha("text", .3 * bar) }) } }
    return { x: at[0], y: at[1], to(a, b) { if (!none(a)) q.x = clamp(num(a), 0, most[0]); if (!none(b)) q.y = clamp(num(b), 0, most[1]) } }
  },
  chart(l, x, y, w, h, o) {
    if (!Array.isArray(l)) fail("chart() needs a list of numbers, like [3, 5, 2]."); l = l.slice(-1000).map(v => num(v, 0)); if (l.length < 2 && !opt(o).bars || !l.length) return; o = opt(o); x = num(x, 0); y = num(y, 0); w = num(w, 100); h = num(h, 40)
    const lo = none(o.min) ? o.bars ? Math.min(0, ...l) : Math.min(...l) : num(o.min), hi = Math.max(none(o.max) ? Math.max(...l) : num(o.max), lo + 1e-6), k = o.color ?? "accent", at = v => y + h - (clamp(v, lo, hi) - lo) / (hi - lo) * h
    if (o.bars) { const s = w / l.length, g = Math.min(s * .3, on(o, "gap", s * .3, 0, 100)); l.forEach((v, i) => { const t = at(v), q = Math.max(1, y + h - t); api.rect(x + i * s + g / 2, y + h - q, s - g, q, { radius: Math.min((s - g) / 2, on(o, "radius", 3, 0, 100)), color: k }) }); return }
    const p = l.map((v, i) => [x + w * i / (l.length - 1), at(v)]); if (o.fill !== false) api.shape([...p, [x + w, y + h], [x, y + h]], { fill: none(o.fill) || o.fill === true ? api.gradient([api.alpha(k, .4), api.alpha(k, 0)]) : o.fill, closed: true }); api.shape(p, { color: k, line: on(o, "line", 2, .2, 50), smooth: o.smooth !== false })
  },
  path(d, x, y, size, o) { o = opt(o); d = String(d); if (d.length > 20000) fail("path() can have up to 20,000 letters."); add("v", d, num(x, 0), num(y, 0), clamp(num(size, 24), 1, 4000) / on(o, "box", 24, .1, 10000), col(o.color), none(o.line) ? 0 : on(o, "line", 2, .1, 200)) },
  sprite(rows, x, y, o) {
    o = opt(o); if (typeof rows === "string") { rows = rows.split("\n"); while (rows.length && !rows[0].trim()) rows.shift(); while (rows.length && !rows[rows.length - 1].trim()) rows.pop() } if (!Array.isArray(rows)) fail('sprite() needs rows of letters, like ["..#..", ".###."].')
    rows = rows.slice(0, 256).map(r => String(r).slice(0, 256)); const k = opt(o.colors), l = []; for (const c of new Set(rows.join(""))) { if (c === "." || c === " ") continue; const v = c in k ? k[c] : Object.keys(k).length ? null : o.color ?? "text"; if (!none(v)) l.push([c, col(v)]) } if (l.length > 64) fail("sprite() can have up to 64 colors."); if (l.length) add("s", num(x, 0), num(y, 0), on(o, "size", 3, .2, 200), rows.join("\n"), l, !!o.flip)
  },
  image(u, x, y, w, h, o) { o = opt(o); u = String(u); w = num(w, 0); h = num(h, 0); const ok = env.sample ? false : native.image(u, on(o, "seconds", 3600, 30, 86400)); if (w > 0 && h > 0) { if (ok) add("I", u, num(x, 0), num(y, 0), w, h, on(o, "radius", 0, 0, 5000), o.fit === "all", on(o, "alpha", 1, 0, 1)); else if (env.sample || o.empty !== false) { api.rect(x, y, w, h, { radius: o.radius, color: "track" }); const s = Math.min(w, h) * .36; if (s > 6) api.icon("photo", num(x, 0) + (w - s) / 2, num(y, 0) + (h - s) / 2, s, { color: "secondary" }) } } return ok },
  scene(x, y, w, h, o) {
    o = opt(o); x = num(x, 0); y = num(y, 0); w = num(w, 100); h = num(h, 100); const { s, up, down } = sky(o), sun = s[25] > .5, at = (a, b) => [x + a / 216 * w, y + b / 204 * h]
    add("S", x, y, w, h, on(o, "radius", 0, 0, 500), os(o, "place", "bay"), still ? 20 : T / 1000 + 20, on(o, "dot", 1.5, .5, 20), s); if (!still && fps < 10) fps = 10; own = true
    // the hour at which the sun (or the moon) is nearest to a place: so you can pull it
    const hourAt = (a, b) => { let best = 0, near = 1e9; for (let i = sun ? -3 : 0; i <= (sun ? 83 : 80); i++) { const n = i / 80, p = at(lerp(94, 182, n), sun ? sunny(n) : moony(n)), d = (p[0] - a) ** 2 + (p[1] - b) ** 2; if (d < near) { near = d; best = n } } return sun ? up + best * (down - up) : (down + .5 + best * (23 - down + up)) % 24 }
    const [a, b] = at(s[23], s[24]); return { sun, x: a, y: b, colors: [0, 3, 6, 9].map(i => css([s[i], s[i + 1], s[i + 2], 1])), light: s[15], hourAt }
  },
  // ---------- asking and telling
  ask(q, start, f, o) { clicked("ask"); if (typeof start === "function") [start, f] = ["", start]; does(f, "ask()"); answer = f; native.act("ask", JSON.stringify([String(q).slice(0, 200), String(start ?? "").slice(0, 5000), !!opt(o).lines])) },
  choose(list, now, f) { clicked("choose"); if (typeof now === "function") [now, f] = [undefined, now]; does(f, "choose()"); if (!Array.isArray(list) || !list.length) fail('choose() needs a list, like ["Small", "Big"].'); list = list.slice(0, 60).map(v => String(v).slice(0, 80)); answer = v => { if (list.includes(v)) f(v, list.indexOf(v)) }; native.act("choose", JSON.stringify([list, none(now) ? "" : String(now)])) },
  notify(title, words) { need("notify"); if (!still) native.act("notify", JSON.stringify([String(title ?? "").slice(0, 60), String(words ?? "").slice(0, 200)])) },
  sound(n, ms) { clicked("sound"); native.act("sound", typeof n === "number" ? "note:" + clamp(n, 60, 6000) + ":" + clamp(num(ms, 300), 30, 2000) : String(n ?? "pop").slice(0, 20) + ":0:" + clamp(num(ms, 300), 30, 2000)) },
  // ---------- numbers
  random(a, b) { if (Array.isArray(a)) return a[Math.floor(Math.random() * a.length)]; if (none(a)) return Math.random(); if (none(b)) [a, b] = [1, a]; a = Math.ceil(num(a)); b = Math.floor(num(b)); return a + Math.floor(Math.random() * Math.max(1, b - a + 1)) },
  noise(x, y) { x = Number(x) || 0; y = Number(y) || 0; const a = Math.floor(x), b = Math.floor(y), s = t => t * t * (3 - 2 * t), u = s(x - a), v = s(y - b); return lerp(lerp(speck(a, b), speck(a + 1, b), u), lerp(speck(a, b + 1), speck(a + 1, b + 1), u), v) },
  clamp: (v, a, b) => clamp(Number(v), none(a) ? 0 : Number(a), none(b) ? 1 : Number(b)),
  settings() { const k = native.get(KEPT); let l = {}; if (!none(k)) try { l = opt(JSON.parse(k)) } catch { } const o = {}; for (const s of wishes) { const v = l[s.key]; o[s.key] = fits(s, v) ? s.kind === "number" ? clamp(v, s.min, s.max) : v : s.start } return o },
  print(...l) { if (logs.length < 30) logs.push(l.map(v => { try { return typeof v === "string" ? v : v === undefined ? "undefined" : JSON.stringify(v) } catch { return String(v) } }).join("  ").slice(0, 300)) },
  store: Object.freeze({
    get(k, d, example) { const v = native.get(String(k)); return none(v) ? env.sample && example !== undefined ? example : d : JSON.parse(v) },
    set(k, v) { native.set(mine(k), JSON.stringify(v ?? null)) }, remove(k) { native.set(mine(k), null) }
  })
}
const mine = k => (k = String(k)) === KEPT ? fail("This name is for the widget's settings.") : k
let depth = 0
// ---------- the picture of scene(): how light it is, the colors, the clouds and where the sun is, for any moment of the day ----------
const hexes = s => s.split(" ").flatMap(c => [1, 3, 5].map(i => parseInt(c.substr(i, 2), 16))), lerp = (a, b, t) => a + (b - a) * t, blend = (a, b, t) => a.map((v, i) => v + (b[i] - v) * t), rise = (a, b, x) => { const t = clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t) }
const PAL = { night: hexes("#0b1428 #1b3767 #6791b4 #fde6ae #14284a"), dawn: hexes("#2b2350 #8d4684 #f0917f #ffe8c0 #efc3ae"), noon: hexes("#0f3d49 #1c7f9c #86cfc1 #fff6dd #e6e3c4"), dusk: hexes("#2c1624 #a5382f #f2923c #ffe095 #f0b873"), cloudy: hexes("#1c3145 #42697f #9bbac0 #f5eedb #ccd3cb"), rain: hexes("#12212b #315560 #84a39c #ece6c9 #90a79c"), storm: hexes("#17142b #40406b #8f8fb4 #f3ecd2 #8d8ca6"), fog: hexes("#333c50 #637386 #bfc3bd #fbf2de #d6d4c8"), snow: hexes("#24324e #5f7ea6 #bfd3e2 #ffffff #dae3ea") }
// how high the sun and the moon are on their way, from 0 (coming up) to 1 (going down). The water is at 122
const sunny = n => 122 - 62 * Math.sin(Math.PI * clamp(n, 0, 1)) + 400 * Math.max(0, -n, n - 1), moony = n => 135 - 78 * Math.sin(Math.PI * clamp(n, 0, 1))
const LOOK = { clear: [.16, 0, 0], partly: [.44, 0, 0], cloudy: [.8, .55, 0], fog: [.3, .2, 1], rain: [.95, .8, .25], storm: [1, 1, .1], snow: [.9, .5, .35] }
function moment(h, up, down, kind) {
  const [cover, gloom, fog] = LOOK[kind], light = rise(up - 1, up + .8, h) * (1 - rise(down - .6, down + 1, h)), dawn = rise(up - 1.1, up - .1, h) * (1 - rise(up + .8, up + 2.4, h)), dusk = rise(down - 2, down - .5, h) * (1 - rise(down + .1, down + 1, h))
  let p = blend(blend(blend(PAL.night, PAL.noon, light), PAL.dawn, dawn), PAL.dusk, dusk); if (PAL[kind]) p = blend(p, PAL[kind], (kind === "fog" ? .75 : .92) * lerp(.45, 1, light))
  // by day the sun comes out of the water, goes over the sky and back into it. Then it's the moon's turn
  const day = h > up - .5 && h < down + .5, n = day ? (h - up) / (down - up) : ((h - down - .5 + 24) % 24) / (23 - down + up), y = day ? sunny(n) : moony(n)
  return [...p, light, Math.max(dawn, dusk) * (1 - gloom), cover, gloom, fog, kind === "rain" ? .8 : kind === "storm" ? 1.2 : 0, kind === "snow" ? 1 : 0, kind === "storm" ? 1 : 0, lerp(94, 182, clamp(n, -.05, 1.05)), y, day ? 1 : 0]
}
const kindOf = c => typeof c === "string" ? c in LOOK ? c : "clear" : (c = Number(c), c <= 1 || c !== c ? "clear" : c === 2 ? "partly" : c === 3 ? "cloudy" : c <= 48 ? "fog" : c >= 95 ? "storm" : c >= 71 && c <= 77 || c === 85 || c === 86 ? "snow" : "rain")
function sky(o) {
  const n = "\0y" + buttons++, t = api.now(), up = num(o.sunrise, 6.4), down = Math.max(up + 1, num(o.sunset, 19.8)), h = clamp(none(o.hour) ? t.getHours() + t.getMinutes() / 60 : num(o.hour, 12), 0, 24)
  // the sky and the weather melt into the new ones; the sun follows the hour, so whoever gives the hour decides how fast it goes
  const s = moment(h, up, down, kindOf(o.weather)), soft = glide(n, s.slice(0, 23), 700); return { s: [...soft, ...s.slice(23)].map(v => num(v, 0)), up, down }
}
globalThis.__start = (code, json, more) => {
  env = JSON.parse(json); still = !!env.still; T = told = env.t ?? 0; if (more) { api.app = (k, v) => more(k, v === undefined ? "" : String(v)); api.cfg = () => env.cfg; api.picture = (k, x, y, w, h, o) => add("P", String(k), x, y, w, h, on(opt(o), "radius", 0, 0, 500)); api.piece = (i, v, hot, down) => { own = true; add("K", i, none(v) ? null : num(v), num(hot, 0), num(down, 0)) }; api.pushed = (x, y, w, h) => pressed(place(x, y, w, h)) }
  const names = Object.keys(api), dims = [env.width, env.height, env.dark]
  draw = new Function(...names, "width", "height", "dark", ...(native.hide || []), "return (function () {\n" + code + "\n;return typeof draw === 'function' ? draw : null }).call({})")(...names.map(n => api[n]), ...dims)
  if (!draw) fail("The widget needs a draw() function.")
}
// reads the widget({ … }) at the top of a code, without drawing
const CATS = ["Time", "Productivity", "System", "Weather", "Finance", "News", "Health", "Fun", "Other"]
globalThis.__meta = code => {
  let o = {}; const keep = ["gradient", "alpha", "now", "format", "clock24", "language", "timeIn", "textWidth", "mix", "random", "noise", "clamp"], list = {}; for (const k of Object.keys(api)) list[k] = keep.includes(k) ? api[k] : () => null
  list.widget = v => { o = opt(v) }; list.settings = () => { const l = {}; for (const s of options(o.settings)) l[s.key] = s.start; return l }; list.store = { get: (k, d) => d, set() { }, remove() { } }; list.system = () => ({ cpu: 0, memory: 0, disk: 0, battery: null })
  const names = Object.keys(list); new Function(...names, "width", "height", "dark", "return (function () {\n" + code + "\n}).call({})")(...names.map(n => list[n]), 360, 170, true)
  const m = { w: 360, h: 170, sites: [], uses: [] }, z = o.size, str = (k, n) => typeof o[k] === "string" ? o[k].replace(/[\r\n]/g, " ").slice(0, n) : null
  if (Array.isArray(z) && z.length === 2) { m.w = clamp(Number(z[0]), 100, 800); m.h = clamp(Number(z[1]), 60, 800) } else if (z === "small") m.w = m.h = 170; else if (z === "large") m.w = m.h = 360; else if (!none(z) && z !== "medium") fail('size is "small", "medium", "large" or [width, height].')
  m.refresh = on(o, "refresh", 60, 1, 86400); m.name = str("name", 60); m.about = str("about", 300); m.author = str("author", 40); m.category = str("category", 20); if (m.category && !CATS.includes(m.category)) fail("category is one of: " + CATS.join(", ") + ".")
  for (let q of Array.isArray(o.sites) ? o.sites : []) { q = String(q).trim().toLowerCase().replace(/^https:\/\//, "").replace(/\/+$/, ""); if (!/^[a-z0-9-]+(\.[a-z0-9-]+)+$/.test(q)) fail('sites needs plain names, like "api.example.com".'); if (m.sites.length >= 5) fail("A widget can use up to 5 sites."); if (!m.sites.includes(q)) m.sites.push(q) }
  for (const q of Array.isArray(o.uses) ? o.uses : []) { if (q !== "music" && q !== "weather" && q !== "notify") fail('uses can have "music", "weather" and "notify".'); if (!m.uses.includes(q)) m.uses.push(q) }
  if (!none(o.look) && o.look !== "dark" && o.look !== "light") fail('look is "dark" or "light". Leave it out, and the widget goes with Windows.'); m.look = o.look ?? null; m.settings = options(o.settings); return JSON.stringify(m)
}
// Draws once. `json`: what the widget can know now (empty: the same as last time). `t`: the time in milliseconds. Then the mouse: where it is, where it was
// pressed, and whether it's down. Then what happened first: 1 a click, 2 to 4 the start, the way and the end of a drag, 5 the wheel, 6 an answer to ask().
globalThis.__run = (json, t, mx, my, px, py, down, what, x, y, more) => {
  if (json) { env = JSON.parse(json); still = !!env.still; told = t } T = t; ptr = mx < -9000 ? null : { x: mx, y: my, x0: px, y0: py, down }
  if (what) {
    let q = null, a = []
    if (what === 1) q = taps[top(taps, x, y)]; else if (what === 5) { q = wheels[top(wheels, x, y)]; a = [more] } else if (what === 6) { q = answer && { f: answer }; answer = null; a = [more] }
    else { if (what === 2) held = top(drags, x, y); q = drags[held]; if (q) a = [...inward(x, y, q.m).map(v => num(v)), what === 4] }
    if (q) { inTap = true; try { q.f(...a) } finally { inTap = false } } if (what === 4) held = -1; if (json) env = JSON.parse(json)
  }
  if (later.length) { const l = later.filter(q => q.at <= T); if (l.length) { later = later.filter(q => q.at > T); for (const q of l) q.f() } }
  const was = [taps, drags, wheels]; hint = ""; clocks = 0; wake = null; cmds = []; taps = []; drags = []; wheels = []; areas = []; logs = []; pts = order = buttons = looks = fps = depth = 0; back = M = cut = null; moving = own = false; used.clear()
  try { draw({ width: env.width, height: env.height, dark: env.dark }) } catch (e) { [taps, drags, wheels] = was; throw e }
  if (bursts.length) party(); if (hint && ptr) bubble(); for (const q of later) wake = Math.min(wake ?? 1e12, Math.max(1, q.at - T)); const box = q => [q.x, q.y, q.w, q.h, q.z]
  return JSON.stringify({ back, cmds, taps: taps.map(box), drags: drags.map(box), wheels: wheels.map(box), areas: looks ? areas.map(box) : [], looks, own, next: moving ? 0 : fps ? Math.min(1000 / fps, wake ?? 1e12) : wake, logs })
}
// tip(): a few words next to the mouse
function bubble() {
  const l = hint.split("\n"), w = Math.min(env.width - 8, Math.max(...l.map(s => native.width(s, 12, "regular"))) + 20), h = l.length * 15.5 + 10, x = clamp(ptr.x - w / 2, 4, Math.max(4, env.width - w - 4)), y = ptr.y - h - 8 > 2 ? ptr.y - h - 8 : Math.min(env.height - h - 2, ptr.y + 20)
  add("r", num(x), num(y), num(w), num(h), 8, env.dark ? "#3c3c41f4" : "#fffffff6", { c: "text", o: .14 }, 1); l.forEach((s, i) => add("t", s, num(x + 10), num(y + 5 + i * 15.5), num(w - 20), -1, 12, "regular", "left", false, "text"))
}
// little pieces of paper that fly up and fall down
function party() {
  bursts = bursts.filter(b => T - b.t < 1900); const K = ["red", "orange", "yellow", "green", "cyan", "blue", "purple", "pink"]
  for (const b of bursts) { let r = b.n * 7919 % 2147483647 + 1; const rnd = () => (r = r * 16807 % 2147483647) / 2147483647, t = (T - b.t) / 1000; for (let i = 0; i < 34; i++) { const a = -Math.PI / 2 + (rnd() - .5) * 2.4, v = 120 + rnd() * 170, d = 1 - Math.exp(-t * 1.9), x = b.x + Math.cos(a) * v * d, y = b.y + Math.sin(a) * v * d + 150 * t * t, q = rnd() * 6 + t * (4 + rnd() * 9), z = 3 + rnd() * 3, o = clamp((1.9 - t) * 2, 0, 1); if (cmds.length < 2990) add("l", num(x - Math.cos(q) * z), num(y - Math.sin(q) * z), num(x + Math.cos(q) * z), num(y + Math.sin(q) * z), { c: K[i % 8], o: num(o) }, 3.4, false) } }
  if (bursts.length) moving = true
}
})
