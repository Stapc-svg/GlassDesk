// Plays the widgets people make in the Widget Studio. Every block moves, answers the mouse and is drawn here.
// The blocks from before 3.8 are drawn by the app: piece(number, value, hover, press). The others are functions of their own that only use what
// every widget can use, because "Turn into code" writes them into the code (see studio_code.js).

// ---------- small helpers ----------
const ink = c => !c || c === "auto" ? "text" : c === "sub" ? "secondary" : c // the color of words
const hue = c => !c || c === "auto" || c === "sub" ? "accent" : c // the color of things
const lines = s => (s ?? "").split("\n").map(l => l.trim()).filter(l => l)
const today = () => format(now(), "yyyy-MM-dd")
// how much of something: from 0 to 1
function amount(what) {
  const t = now(), day = (t.getHours() * 60 + t.getMinutes() + t.getSeconds() / 60) / 1440, y = t.getFullYear(), m = t.getMonth()
  if (what === "day") return day; if (what === "week") return ((t.getDay() + 6) % 7 + day) / 7
  if (what === "month") return (t.getDate() - 1 + day) / new Date(y, m + 1, 0).getDate()
  if (what === "year") return ((new Date(y, m, t.getDate()) - new Date(y, 0, 1)) / 864e5 + day) / Math.round((new Date(y + 1, 0, 1) - new Date(y, 0, 1)) / 864e5)
  return system()[what] ?? 0
}
// numbers that change all the time: every digit keeps its place, so nothing jumps around
function steady(s, x, y, o) {
  const w = textWidth("0", o), wide = c => c >= "0" && c <= "9" ? w : textWidth(c, o) + o.size * .04, all = [...s].reduce((a, c) => a + wide(c), 0)
  let at = o.align === "center" ? x - all / 2 : o.align === "right" ? x - all : x; for (const c of s) { const q = wide(c); text(c, at + q / 2, y, { ...o, align: "center" }); at += q } return all
}
// a round button with a picture on it
function knob(name, x, y, r, color, f) {
  const hot = animate("knob" + x + "," + y, hover(x - r, y - r, r * 2, r * 2) ? 1 : 0, 160)
  circle(x, y, r, { color: alpha(color, .16 + hot * .12) }); icon(name, x - r * .5, y - r * .5, r, { color, swap: "knob" + x + "," + y }); tap(x - r, y - r, r * 2, r * 2, f)
}

// ---------- the blocks ----------
// A list to tick off. The plus adds something, the little x takes it away
function checklist(b) {
  const z = b.size, row = Math.round(z * 1.2 + 15), first = lines(b.text), before = store.get(b.id, null)
  const l = before && before.from === b.text ? before : { from: b.text, next: first.length, items: first.map((s, i) => ({ n: i, words: s.replace(/^x /i, ""), done: /^x /i.test(s) })) }
  const keep = () => store.set(b.id, l), style = { size: z, weight: b.bold ? "semibold" : "regular" }, x = z * 1.2 + 14
  scrollArea(b.x, b.y, b.w, b.h, { height: (l.items.length + 1) * row }, () => {
    l.items.forEach((q, i) => {
      const y = animate(b.id + "row" + q.n, i * row), on = animate(b.id + "on" + q.n, q.done ? 1 : 0, 260), mid = y + row / 2, room = b.w - x - 26
      const flip = v => { q.done = v; keep(); if (v && l.items.every(o => o.done)) confetti(b.w / 2, b.h / 2) }
      if (i) line(x, y, b.w, y, { color: alpha("text", .09) }); tap(0, y, b.w, row, () => flip(!q.done)); check(1, mid - z * .6 - 1, q.done, flip, { size: z * 1.2 + 2, color: hue(b.color) })
      text(q.words, x, mid - z * .7, { ...style, color: mix("text", "secondary", on), width: room }); if (on > .02) line(x, mid + 1, x + Math.min(room, textWidth(q.words, style)) * on, mid + 1, { color: "secondary", line: 1.2 })
      if (hover(0, y, b.w, row)) { icon("x", b.w - 18, mid - 5.5, 11, { color: "secondary" }); tap(b.w - 28, y, 28, row, () => { l.items = l.items.filter(o => o !== q); keep() }) }
    })
    const y = animate(b.id + "add", l.items.length * row), hot = animate(b.id + "hot", hover(0, y, b.w, row) ? 1 : 0, 160), c = mix("secondary", hue(b.color), hot)
    icon("plus", 1 + z * .3, y + row / 2 - z * .3, z * .7, { color: c }); text(language("Add"), x, y + row / 2 - z * .7, { ...style, color: c })
    tap(0, y, b.w, row, () => ask(language("What do you want to add?"), "", s => { if (s.trim()) { l.items.push({ n: l.next++, words: s.trim().slice(0, 120), done: false }); keep() } }))
  })
}
// A number you count with. A goal fills a bar, and it can start again every day
function counter(b) {
  const s = store.get(b.id, null), n = !s || b.daily && s.day !== today() ? 0 : s.n, step = b.step || 1, c = hue(b.color), top = b.text ? 19 : 0, foot = b.goal ? 13 : 0, r = clamp(b.h * .21, 11, 19), mid = b.y + top + (b.h - top - foot) / 2
  const put = v => { v = Math.round(v * 1000) / 1000; if (b.goal && v >= b.goal && n < b.goal) { confetti(b.x + b.w / 2, b.y + b.h / 2); sound("win") } store.set(b.id, { n: v, day: today() }) }, style = { size: b.size, weight: "bold" }, words = format(n)
  if (b.text) text(b.text, b.x, b.y, { size: 13, weight: "semibold", color: "secondary", width: b.w })
  text(words, b.x, mid - b.size * .7, { ...style, swap: b.id }); if (b.goal) { const x = textWidth(words, style) + 6, small = { size: Math.max(11, b.size * .42), color: "secondary" }, of = language("of {0}").replace("{0}", format(b.goal)); text(textWidth(of, small) > b.w - r * 4 - 14 - x ? "/ " + format(b.goal) : of, b.x + x, mid - b.size * .08, small) }
  knob("minus", b.x + b.w - r * 3 - 8, mid, r, "secondary", () => put(n - step)); knob("plus", b.x + b.w - r, mid, r, c, () => put(n + step))
  if (b.goal) bar(b.x, b.y + b.h - 7, b.w, animate(b.id + "bar", clamp(n / b.goal), 420), { color: c, height: 7 })
}
// A switch that remembers how you left it
function onoff(b, pc) {
  const own = !pc, is = own ? store.get(b.id, false) : pc.is, h = clamp(b.h * .72, 14, 30), w = h * 1.75, style = { size: b.size, weight: b.bold ? "semibold" : "regular" }; let x = b.x
  if (b.icon) { icon(b.icon, x, b.y + b.h / 2 - b.size * .6, b.size * 1.2, { color: is ? hue(b.color) : "secondary" }); x += b.size * 1.2 + 9 }
  text(b.text, x, b.y + b.h / 2 - b.size * .7, { ...style, width: b.x + b.w - w - 10 - x }); toggle(b.x + b.w - w, b.y + (b.h - h) / 2, !!is, v => own ? store.set(b.id, v) : pc.set(v), { size: h, color: hue(b.color) === "accent" ? "green" : b.color })
}
// A slider that remembers where you left it
function fader(b, pc) {
  const v = pc ? pc.is : store.get(b.id, .5), named = b.text && b.h >= 34, y = named ? b.y + b.h - 15 : b.y + b.h / 2 - 4, x = b.icon ? b.x + 27 : b.x + 9
  if (named) { text(b.text, b.x, b.y, { size: 13, weight: "semibold", width: b.w - 50 }); text(Math.round(v * 100) + "%", b.x + b.w, b.y, { size: 13, align: "right", color: "secondary" }) } if (b.icon) icon(b.icon, b.x, y - 4, 17, { color: "secondary" })
  slider(x, y, b.x + b.w - 9 - x, v, (v, done) => pc ? pc.set(v, done) : store.set(b.id, v), { height: 9, knob: 8.5, color: hue(b.color) })
}
// A timer. Click it to start and to stop. When the time is up, Windows tells you
function timer(b) {
  const whole = Math.max(.1, b.goal || 10) * 60, t = now().getTime() / 1000; let s = store.get(b.id, null); if (!s || s.whole !== whole) s = { whole, left: whole, end: 0 }
  let left = s.end ? s.end - t : s.left; if (s.end) live(whole < 90 ? 20 : 6); if (s.end && left <= 0) { s = { whole, left: whole, end: 0 }; left = whole; store.set(b.id, s); notify(b.text || language("Timer"), language("The time is up")); confetti(b.x + b.w / 2, b.y + b.h / 2) }
  const d = Math.min(b.w, b.h), wide = b.w > b.h * 1.75, cx = wide ? b.x + d / 2 : b.x + b.w / 2, cy = b.y + b.h / 2, c = hue(b.color), n = Math.ceil(left), clock = Math.floor(n / 60) + ":" + String(n % 60).padStart(2, "0"), hot = animate(b.id + "hot", hover(cx - d / 2, cy - d / 2, d, d) ? 1 : 0, 180), go = () => store.set(b.id, s.end ? { whole, left, end: 0 } : { whole, left, end: t + left })
  circle(cx, cy, d / 2 - 1, { color: alpha(c, .1 * hot) }); ring(cx, cy, d / 2, animate(b.id, left / whole, s.end ? 60 : 500), { color: c, line: Math.max(4, d * .075) }); tap(cx - d / 2, cy - d / 2, d, d, go)
  if (wide) { const x = b.x + d + 14, z = Math.min(b.h * .42, 44); icon(s.end ? "pause" : "play", cx - d * .16, cy - d * .16, d * .32, { color: c, swap: b.id }); text(b.text, x, cy - z * .78 - 9, { size: 13, weight: "semibold", color: "secondary", width: b.x + b.w - x }); steady(clock, x, cy - z * .5, { size: z, weight: "light" }); if (left < whole) button(language("Again"), x, cy + z * .56, 62, 22, () => store.set(b.id, { whole, left: whole, end: 0 }), { size: 11.5, color: "secondary" }) }
  else { steady(clock, cx, cy - d * .17, { size: d * .24, weight: "semibold", align: "center" }); icon(s.end ? "pause" : "play", cx - d * .065, cy + d * .16, d * .13, { color: c, swap: b.id }); if (left < whole && !s.end) { icon("refresh", cx - d * .055, cy - d * .32, d * .11, { color: "secondary" }); tap(cx - d * .12, cy - d * .38, d * .24, d * .2, () => store.set(b.id, { whole, left: whole, end: 0 })) } }
}
// A stopwatch
function stopwatch(b) {
  const s = store.get(b.id, { sum: 0, on: 0 }), t = now().getTime(), ms = s.sum + (s.on ? t - s.on : 0), sec = Math.floor(ms / 1000), h = Math.floor(sec / 3600), two = n => String(n).padStart(2, "0"), c = hue(b.color), r = clamp(b.h * .3, 12, 20), cy = b.y + b.h / 2 + (b.text ? 8 : 0); if (s.on) live(20)
  if (b.text) text(b.text, b.x, b.y, { size: 13, weight: "semibold", color: "secondary", width: b.w }); steady((h ? h + ":" + two(Math.floor(sec / 60) % 60) : Math.floor(sec / 60)) + ":" + two(sec % 60) + "." + Math.floor(ms / 100) % 10, b.x, cy - b.size * .7, { size: b.size, weight: "light" })
  if (ms > 0 && !s.on) knob("refresh", b.x + b.w - r * 3 - 9, cy, r, "secondary", () => store.set(b.id, { sum: 0, on: 0 })); knob(s.on ? "pause" : "play", b.x + b.w - r, cy, r, c, () => store.set(b.id, s.on ? { sum: ms, on: 0 } : { sum: s.sum, on: t }))
}
// The time in another city, and how far away it is
function citytime(b) {
  const here = now(), t = timeIn(b.source), h = t.getHours() + t.getMinutes() / 60, day = h >= 6.5 && h < 19.5, far = Math.round((t - here) / 9e5) / 4, z = b.size, mid = b.y + b.h / 2, when = t.getDate() === here.getDate() ? "Today" : t > here ? "Tomorrow" : "Yesterday", name = b.text || b.source
  const time = format(t, clock24() ? "HH:mm" : "h:mm tt"), w = textWidth(time, { size: z, weight: "light" }) + 6, sun = (x, y, r) => { circle(x, y, r, { color: day ? alpha("#ffb340", .22) : alpha("#7a86ff", .25) }); icon(day ? "sun" : "moon", x - r * .58, y - r * .58, r * 1.16, { color: day ? "#ffb340" : "#a9b2ff", swap: b.id }) }
  // not much room: the name over the time
  if (b.w < w + 84) { const q = Math.min(z, z * (b.w - 2) / (w - 6), Math.max(12, b.h - 26)); sun(b.x + 8, b.y + 9, 8); text(name, b.x + 22, b.y, { size: 13, weight: "semibold", color: ink(b.color), width: b.w - 22 }); return text(time, b.x, b.y + 19, { size: q, weight: "light", color: ink(b.color), swap: b.id }) }
  sun(b.x + 13, mid, 13); text(name, b.x + 36, mid - 17, { size: 14, weight: "semibold", color: ink(b.color), width: b.w - 40 - w }); text(language(when) + (far ? ", " + language("{0} h").replace("{0}", (far > 0 ? "+" : "−") + format(Math.abs(far))) : ""), b.x + 36, mid + 1, { size: 11.5, color: "secondary", width: b.w - 40 - w })
  text(time, b.x + b.w, mid - z * .7, { size: z, weight: "light", align: "right", color: ink(b.color), swap: b.id })
}
// The last minute of something, as a line that moves along
const past = {}
function livegraph(b) {
  const t = live(12), c = hue(b.color), l = past[b.id] ??= { v: [...Array(33)].map((_, i) => b.example ? .18 + noise(i * .45, 3) * .6 : 0), t }, v = clamp(amount(b.source)), n = 31, step = b.w / (n - 1); if (t - l.t >= 2) { l.t = t - l.t > 4 ? t : l.t + 2; l.v.push(v); l.v.shift() }
  const top = b.y + (b.text ? 22 : 0), h = b.y + b.h - top, go = (t - l.t) / 2 * step, p = l.v.map((v, i) => [b.x + (i - 1) * step - go, top + h - 2 - v * (h - 5)])
  if (b.text) { text(b.text, b.x, b.y, { size: 13, weight: "semibold", width: b.w - 50 }); text(Math.round((b.example ? l.v[31] : v) * 100) + "%", b.x + b.w, b.y, { size: 13, align: "right", color: "secondary", swap: b.id }) }
  group({ clip: [b.x, top, b.w, h, 6] }, () => { for (let i = 1; i < 4; i++) line(b.x, top + h * i / 4, b.x + b.w, top + h * i / 4, { color: alpha("text", .08) }); shape([...p, [p[32][0], top + h + 4], [p[0][0], top + h + 4]], { fill: gradient([alpha(c, .42), alpha(c, .02)]), closed: true }); shape(p, { color: c, line: 2, smooth: true }) })
  tip(b.x, top, b.w, h, `${b.text || language("Now")}: ${Math.round(v * 100)}%`)
}
// A living landscape. It has the light of now, and you can pull the sun
const suns = {}
function landscape(b) {
  const w = b.seconds ? weather() : null, t = now(), at = suns[b.id], hour = animate(b.id, at ? at.hour : t.getHours() + t.getMinutes() / 60, { time: at?.held ? 220 : 1100 }), q = scene(b.x, b.y, b.w, b.h, { place: b.format, hour, weather: w ? w.code : 1, radius: b.radius, dot: Math.max(1, Math.round(b.w / 200 * 2) / 2) })
  drag(q.x - 26, q.y - 26, 52, 52, (x, y, done) => { const n = suns[b.id] = { hour: clamp(q.hourAt(x, y), 0, 23.6), held: !done }; if (done) after(6000, () => { if (suns[b.id] === n) delete suns[b.id] }) })
}
// Water that rises with a number. When it counts by itself, a click fills it a little
function water(b) {
  const own = b.source === "own", goal = b.goal || 8, s = own ? store.get(b.id, null) : null, n = own ? !s || b.daily && s.day !== today() ? 0 : s.n : 0, v = own ? n / goal : amount(b.source), k = animate(b.id, clamp(v, .02, 1), 1100), t = live(20), c = hue(b.color), r = b.shape === "circle" ? Math.min(b.w, b.h) / 2 : b.radius, [x, w] = b.shape === "circle" ? [b.x + b.w / 2 - r, r * 2] : [b.x, b.w], [y, h] = b.shape === "circle" ? [b.y + b.h / 2 - r, r * 2] : [b.y, b.h]
  const wave = (speed, up, seed, a) => shape([...Array(15)].map((_, i) => [x + w * (i - 1) / 12, y + h * (1 - k) + up + Math.sin(i * .95 + t * speed + seed) * Math.min(4, h * .035)]).concat([[x + w * 1.1, y + h + 20], [x - w * .1, y + h + 20]]), { fill: alpha(c, a), smooth: true, closed: true })
  group({ clip: [x, y, w, h, r] }, () => { rect(x, y, w, h, { color: alpha(c, .13) }); wave(1.5, -2.5, 2, .38); wave(-2.1, 0, 0, .82); for (let i = 0; i < 5; i++) { const q = (noise(i, 7) + t * (.12 + noise(i, 9) * .1)) % 1, a = y + h - q * h * k; if (k > .1) circle(x + w * (.15 + noise(i, 2) * .7) + Math.sin(t * 2 + i) * 2, a, 1.2 + noise(i, 4) * 1.6, { color: alpha("white", .4 * (1 - q)) }) } })
  const z = Math.min(b.size, h * .4), on = k > .55 ? "white" : "text"; text(own ? format(n) : Math.round(v * 100) + "%", x + w / 2, y + h / 2 - z * (b.text ? .95 : .7), { size: z, weight: "bold", align: "center", color: on, swap: b.id }); if (b.text) text(b.text, x + w / 2, y + h / 2 + z * .42, { size: 12, align: "center", color: alpha(on, .8) })
  if (own) tap(x, y, w, h, () => { const v = n >= goal ? 0 : n + 1; store.set(b.id, { n: v, day: today() }); sound("pop"); if (v >= goal) confetti(x + w / 2, y + h / 2) })
}
// Words that change by themselves, or when you click them
const turns = {}
function words(b) {
  const l = lines(b.text), wait = { fast: 10, minute: 60, hour: 3600, day: 86400 }[b.format] ?? 0; if (!l.length) return
  const t = now(), n = (wait ? Math.floor((t.getTime() / 1000 - t.getTimezoneOffset() * 60) / wait) : 0) + (turns[b.id] ?? store.get(b.id, 0)), s = b.daily ? l[Math.floor(noise(n, 5) * l.length)] : l[n % l.length]; if (wait) every(Math.min(wait, 60) * 1000, () => { })
  text(s, b.x, b.y, { size: b.size, weight: b.bold ? "bold" : "regular", color: ink(b.color), align: b.align, width: b.w, height: b.h, wrap: true, middle: true, swap: b.id })
  tap(b.x, b.y, b.w, b.h, () => { let k = (turns[b.id] ?? store.get(b.id, 0)) + 1; if (b.daily) while (l.length > 1 && l[Math.floor(noise(k + n - (turns[b.id] ?? 0), 5) * l.length)] === s && k < 1e6) k++; turns[b.id] = k; if (!wait) store.set(b.id, k) })
}
// Snow, rain, stars and other things that float over the widget
function effect(b) {
  const t = live(24), n = Math.round((b.goal || 30) * Math.min(1.5, b.w * b.h / 40000 + .3)), c = b.color && b.color !== "auto" ? hue(b.color) : null, r = (i, k) => noise(i, k), { x, y, w, h } = b, kind = b.format
  group({ clip: [x, y, w, h, b.radius] }, () => { for (let i = 0; i < n; i++) {
    const v = r(i, 1), a = r(i, 2), z = r(i, 3)
    if (kind === "rain") { const p = (a + t * (1 + v * .7)) % 1, q = x + r(i, 4) * (w + 20) - p * 14; line(q, y + p * (h + 18) - 16, q - 2.6, y + p * (h + 18) - 3, { color: alpha(c ?? "#8fc7ff", .25 + z * .4), line: 1.3 }) }
    else if (kind === "stars") circle(x + v * w, y + a * h, .5 + z * 1.1, { color: alpha(c ?? "white", .15 + .75 * Math.abs(Math.sin(t * (.5 + z) + i))) })
    else if (kind === "bubbles") { const p = (a + t * (.05 + v * .08)) % 1, q = 3 + z * 8; circle(x + r(i, 4) * w + Math.sin(t + i) * 6, y + h + q - p * (h + q * 2), q, { color: alpha(c ?? "#8fd3ff", .12), stroke: alpha(c ?? "#c8ecff", .5), line: 1 }) }
    else if (kind === "fireflies") { const q = x + (r(i + t * .07, 4) * 1.4 - .2) * w, p = y + (r(i + t * .06, 6) * 1.4 - .2) * h, g = Math.max(0, Math.sin(t * (.8 + z) + i * 2)); circle(q, p, 4.5, { color: alpha(c ?? "#ffe36b", .16 * g) }); circle(q, p, 1.5, { color: alpha(c ?? "#fff2a8", .3 + .7 * g) }) }
    else if (kind === "hearts") { const p = (a + t * (.06 + v * .07)) % 1, q = 8 + z * 12; group({ alpha: Math.min(1, (1 - p) * 2) * .85 }, () => icon("heart", x + r(i, 4) * (w - q) + Math.sin(t * 1.3 + i) * 7, y + h - p * (h + q), q, { color: c ?? ["#ff375f", "#ff6482", "#ff9fb2"][i % 3] })) }
    else if (kind === "leaves") { const p = (a + t * (.05 + v * .06)) % 1, q = 9 + z * 8, g = x + r(i, 4) * (w + 30) - 15 + Math.sin(t * .9 + i) * 16; group({ x: g, y: y - q + p * (h + q * 2), rotate: Math.sin(t * 1.1 + i * 2) * 70 }, () => icon("leaf", -q / 2, -q / 2, q, { color: c ?? ["#e8743b", "#e0a030", "#c9502e", "#9aa83a"][i % 4] })) }
    else { const p = (a + t * (.06 + v * .08)) % 1; circle(x + r(i, 4) * w + Math.sin(t * .8 + i) * 8, y - 3 + p * (h + 6), .9 + z * 1.7, { color: alpha(c ?? "white", .35 + z * .55) }) }
  } })
}
// A wheel that decides for you
const spins = {}
function wheel(b) {
  const l = lines(b.text).slice(0, 16), n = l.length; if (n < 2) return; const s = store.get(b.id, { a: 0, i: null }), r = Math.min(b.w, b.h) / 2 - 5, cx = b.x + b.w / 2, cy = b.y + b.h / 2, a = animate(b.id, s.a, 3400), P = ["#ff375f", "#ff9f0a", "#ffd60a", "#30d158", "#40c8e0", "#0a84ff", "#5e5ce6", "#bf5af2"], one = 360 / n, z = clamp(r * .13, 8, 15)
  const slice = (from, to) => { const p = [[cx, cy]]; for (let i = 0; i <= 12; i++) { const k = (from + (to - from) * i / 12 - 90) * Math.PI / 180; p.push([cx + Math.cos(k) * r, cy + Math.sin(k) * r]) } return p }
  l.forEach((w, i) => shape(slice(a + i * one, a + (i + 1) * one + .5), { fill: n % P.length === 1 && i === n - 1 ? P[3] : P[i % P.length], closed: true }))
  l.forEach((w, i) => { let k = a + (i + .5) * one; group({ x: cx, y: cy, rotate: k - 90 }, () => text(w, r * .3, -z * .7, { size: z, weight: "semibold", color: "white", width: r * .62, align: "right" })) })
  circle(cx, cy, r, { stroke: alpha("white", .85), line: 3 }); circle(cx, cy, r * .2, { color: "white" }); const spinning = Math.abs(a - s.a) > .4; icon("refresh", cx - r * .1, cy - r * .1, r * .2, { color: "#3a3a3c" }); shape([[cx - 7, b.y - 1], [cx + 7, b.y - 1], [cx, b.y + 13]], { fill: "white", closed: true })
  tap(cx - r, cy - r, r * 2, r * 2, () => { if (spinning) return; const i = random(0, n - 1), to = -(i + .2 + Math.random() * .6) * one, now = ((s.a % 360) + 360) % 360, a = s.a - now + 360 * 5 + ((to % 360) + 360) % 360; store.set(b.id, { a, i }); spins[b.id] = true; sound("whoosh"); after(3300, () => { spins[b.id] = false; confetti(cx, cy) }) })
  if (s.i != null && !spinning) { const w = l[s.i % n], q = Math.min(r * 1.8, textWidth(w, { size: z * 1.25, weight: "bold" }) + 24), k = animate(b.id + "won", 1, { from: 0, time: 400, style: "spring" }); group({ x: cx, y: cy, scale: Math.max(.01, k) }, () => { rect(-q / 2, -z * 1.3, q, z * 2.6, { radius: z * 1.3, color: "white" }); text(w, -q / 2 + 8, -z * .88, { size: z * 1.25, weight: "bold", color: "black", width: q - 16, align: "center" }) }) } else animate(b.id + "won", 0, 60)
}
// A note you can write on: click it
function sticky(b) {
  const t = store.get(b.id, b.text), c = !b.color || b.color === "auto" ? "#ffe066" : b.color === "sub" ? "#e5e5ea" : b.color, f = 16
  shape([[b.x, b.y], [b.x + b.w, b.y], [b.x + b.w, b.y + b.h - f], [b.x + b.w - f, b.y + b.h], [b.x, b.y + b.h]], { fill: gradient([mix(c, "white", .16), c]), closed: true }); shape([[b.x + b.w, b.y + b.h - f], [b.x + b.w - f, b.y + b.h - f], [b.x + b.w - f, b.y + b.h]], { fill: mix(c, "black", .18), closed: true })
  text(t || language("Click to write"), b.x + 12, b.y + 10, { size: b.size, weight: b.bold ? "semibold" : "regular", color: t ? "#2c2a20" : "#2c2a2080", width: b.w - 24, height: b.h - 24, wrap: true, swap: b.id }); tap(b.x, b.y, b.w, b.h, () => ask(language("Your note"), t, s => store.set(b.id, s), { lines: true }))
}
// The days of this week, to see how often you did something
function week(b) {
  const t = now(), d = (t.getDay() + 6) % 7, key = i => format(new Date(t.getFullYear(), t.getMonth(), t.getDate() - d + i), "yyyy-MM-dd"), l = store.get(b.id, b.example ? [key(0), key(1), key(3)] : []), has = i => l.includes(key(i)), c = hue(b.color), top = b.text ? 22 : 0, one = b.w / 7, r = Math.min(one * .4, (b.h - top - 15) / 2)
  let row = 0; for (let i = has(d) ? d : d - 1; l.includes(key(i)); i--) row++
  if (b.text) { text(b.text, b.x, b.y, { size: 14, weight: "semibold", width: b.w - 70 }); if (row > 1) { icon("flame", b.x + b.w - 34, b.y + 1, 14, { color: "orange" }); text(row, b.x + b.w, b.y, { size: 13.5, weight: "bold", align: "right", color: "orange", swap: b.id }) } }
  for (let i = 0; i < 7; i++) {
    const x = b.x + one * (i + .5), y = b.y + top + r + 1, v = animate(b.id + i, has(i) ? 1 : 0, { time: 340, style: "spring" }), hot = i <= d && hover(x - r, y - r, r * 2, r * 2); circle(x, y, r, { color: alpha("text", i <= d ? hot ? .2 : .11 : .05) }); if (v > .02) circle(x, y, r * Math.min(1.1, v), { color: c }); if (v > .5) icon("check", x - r * .5, y - r * .5, r, { color: "white" }); if (i === d) circle(x, y, r + 1.8, { stroke: c, line: 1.4 })
    text(format(new Date(2026, 0, 5 + i), "ddd").slice(0, 1), x, y + r + 2, { size: 11, align: "center", color: i === d ? "text" : "secondary" }); if (i <= d) tap(x - one / 2, y - r, one, r * 2 + 14, () => { store.set(b.id, (has(i) ? l.filter(k => k !== key(i)) : [...l, key(i)]).slice(-60)); if (!has(i)) sound("tick") })
  }
}
// A box to search the web with
function search(b) {
  const P = { google: "https://www.google.com/search?q=", bing: "https://www.bing.com/search?q=", duck: "https://duckduckgo.com/?q=", youtube: "https://www.youtube.com/results?search_query=", wikipedia: "https://en.wikipedia.org/wiki/Special:Search?search=" }, hot = animate(b.id, hover(b.x, b.y, b.w, b.h) ? 1 : 0, 180), r = b.h / 2, x = b.x + r * 1.05, y = b.y + r, q = r * .3
  rect(b.x, b.y, b.w, b.h, { radius: r, color: alpha("text", .1 + hot * .05), stroke: alpha(hue(b.color), .25 + hot * .55), line: 1.3 }); circle(x, y - 1, q, { stroke: hue(b.color), line: 2 }); line(x + q * .72, y - 1 + q * .72, x + q * 1.5, y - 1 + q * 1.5, { color: hue(b.color), line: 2 })
  text(b.text || language("Search"), x + q * 2 + 6, y - b.size * .7, { size: b.size, color: "secondary", width: b.w - r * 2.6 }); tap(b.x, b.y, b.w, b.h, () => ask(b.text || language("Search"), "", s => { if (s.trim()) open((P[b.format] ?? P.google) + encodeURIComponent(s.trim())) }))
}
// A little animal that walks around, sleeps at night and likes to be clicked
const PETS = {
  cat: { c: ["#f0a04b", "#c9702a", "#ffe2bd"], body: ["..........k...k.", "..........kk.kk.", ".kk......kaakaak", "kaak.....kaaaaak", "kaak.....kaeaeak", ".kak.....kaanaak", ".kakkkkkkkalllak", "..kabaabaaakkkk.", "..kabaabaaaak...", "..kaaaaaaaaak...", "..kaaallllaak..."], legs: [["..kakk...kakak..", "..kk.....kk.kk.."], ["...kakk.kakkak..", "....kk..kk..kk.."]], sleep: ["................", "................", "................", "................", "................", "..........k...k.", ".........kakkkak", "...kkkkkkkaaaaak", "..kabaabakaakaak", ".kaabaabakaanaak", ".kaaaaaaaakllak.", ".kakkkkkkkkkkkk.", "..kaaaaaaak.....", "...kkkkkkk......"] },
  dog: { c: ["#c98d5a", "#7d4f2c", "#f3e0c8"], body: ["................", "..........kkkkk.", ".........kaaaaak", "k.......kbaeaeak", "ak......kbaaaaak", "kak.....kbballnk", ".kakkkkkkbkalllk", "..kaaaaaakaakkk.", "..kabbaaaaaak...", "..kabbbaaaaak...", "..kaaaallllak..."], legs: [["..kakk...kakak..", "..kk.....kk.kk.."], ["...kakk.kakkak..", "....kk..kk..kk.."]], sleep: ["................", "................", "................", "................", "................", "................", "..........kkkkk.", "...kkkkkkkaaaaak", "..kaabbaakbakakk", ".kaaabbbakbaaaak", ".kaaaaaaakbballn", ".kakkkkkkkkkkkk.", "..kaaaaaak......", "...kkkkkk......."] },
  duck: { c: ["#ffd84d", "#f0b429", "#fff0b0"], body: [".......kkkk.....", "......kaaaak....", ".....kaaaeaak...", ".....kaaaaaooo..", ".....kaaaaaoo...", "k....kaaaaak....", "ak..kkaaaak.....", "kakkaaaaaaak....", "kaaaabbbbaak....", ".kaaaabbbaak....", "..kkaaaaakk....."], legs: [["....kkkkk.......", ".....o.oo......."], ["....kkkkk.......", "....oo.o........"]], sleep: ["................", "................", "................", "................", "................", "................", ".......kkkk.....", "......kaaaak....", "k....kaaakkak...", "ak..kkaaaaaooo..", "kakkaaaaaaak....", "kaaaabbbbaak....", ".kaaaabbbaak....", "..kkkkkkkkk....."] },
  ghost: { c: ["#f4f6ff", "#c9d0f0", "#ffffff"], floats: true, body: ["....kkkkkk......", "..kkaaaaaakk....", ".kaaaaaaaaaak...", ".kaaaaaaaaaak...", "kaaaeeaaeeaaak..", "kaaaeeaaeeaaak..", "kaaaaaaaaaaaak..", "kapaaakkaaapak..", "kaaaaakkaaaaak..", "kaaaaaaaaaaabk..", "kaaaaaaaaaabbk.."], legs: [["kaakaaakkaakbk..", ".kk.kkk..kk.k..."], ["kakkaakaaakabk..", ".k..kk.kkk.kk..."]] },
  robot: { c: ["#9fb4c7", "#647b91", "#dfe9f2"], body: [".......r........", ".......k........", "...kkkkkkkkk....", "..kaaaaaaaaak...", "..kawwwawwwak...", "..kaweeaweeak...", "..kaaaaaaaaak...", "..kaakkkkkaak...", "...kkkkkkkkk....", ".kkkaaabaaakkk..", ".k.kaallaaak.k.."], legs: [["...kkaakkaakk...", "....bbk..bbk...."], ["...kaakkkkaak...", "...bbk....bbk..."]] }
}
const alive = {}
function pet(b) {
  const P = PETS[b.format] ?? PETS.cat, t = live(5), q = alive[b.id] ??= { x: .3, to: .3, next: t + 2, left: false, jump: -9, say: "", said: -9 }, h = now().getHours(), night = P.sleep && !b.daily && (h >= 23 || h < 6) && t - q.said > 12, size = Math.max(1, Math.min(b.h / 19, b.w / 18)), wide = b.w - 16 * size
  // where it goes next: sometimes it walks, sometimes it just sits there
  if (!night && t > q.next) { if (Math.abs(q.x - q.to) < .01) { q.to = random() < .65 ? .02 + random() * .96 : q.x; q.next = t + 2 + random() * 5 } else q.next = t + .5 } const dt = Math.min(.2, t - (q.t ?? t)); q.t = t; const step = dt * 26 * size / 3 / Math.max(1, wide), d = q.to - q.x, walks = Math.abs(d) > .004 && !night && wide > 4; if (walks || P.floats || t - q.said < 3) live(18); if (walks) { q.x += Math.sign(d) * Math.min(Math.abs(d), step); q.left = d < 0 }
  const j = clamp((t - q.jump) / .55), up = j < 1 ? Math.sin(j * Math.PI) * 5 * size : P.floats ? (Math.sin(t * 2) + 1) * size : 0, x = b.x + wide * q.x, y = b.y + b.h - 13 * size - (P.floats ? size * 2 : 0) - up, blink = Math.sin(t * .9) > .985, c = b.color && b.color !== "auto" ? hue(b.color) : null
  const colors = { k: "#2b2233", a: c ?? P.c[0], b: c ? mix(c, "black", .3) : P.c[1], l: c ? mix(c, "white", .6) : P.c[2], e: "#221a2a", n: "#e8607a", p: "#ffb3c4", o: "#ff8a2a", w: "#ffffff", r: "#ff453a" }, asleep = night, rows = asleep ? P.sleep : [...P.body, ...P.legs[walks ? Math.floor(t * 6) % 2 : 0]].map(r => blink || j < 1 && !P.floats ? r.replace(/e/g, "k") : r)
  rect(x + 2.5 * size, b.y + b.h - size * .8, 11 * size, size * 1.1, { radius: size, color: alpha("black", up > size ? .12 : .22) }); sprite(rows, x, y - (asleep ? size : 0), { size, colors, flip: q.left && !asleep })
  if (night) for (let i = 0; i < 3; i++) { const p = (t * .35 + i / 3) % 1; text("z", x + 14 * size + p * 9, y + 2 * size - p * 18, { size: 8 + p * 6, weight: "bold", color: alpha("text", (1 - p) * .7) }) }
  const s = t - q.said; if (s < 3) { const o = Math.min(1, s * 5, (3 - s) * 3), w = textWidth(q.say, { size: 12.5, weight: "semibold" }) + 18, bx = clamp(x + 8 * size - w / 2, b.x, Math.max(b.x, b.x + b.w - w)); group({ alpha: o }, () => { rect(bx, Math.max(b.y, y - 27), w, 23, { radius: 11, color: "white" }); text(q.say, bx + w / 2, Math.max(b.y, y - 27) + 3, { size: 12.5, weight: "semibold", color: "black", align: "center" }) }) }
  tap(x, y, 16 * size, 14 * size, () => { const l = lines(b.text); q.jump = q.said = t; q.say = l.length ? random(l) : "♥"; q.next = t + 3; q.to = q.x; sound("pop") })
}

// ---------- everything together ----------
const kicks = {}
// what a click on a block does
const does = {
  open: b => app("go", b.target), music: () => app("playPause"), next: () => app("nextSong"), dark: () => app("sys", "dark:"), mute: () => app("sys", "mute:"), ding: () => sound("ding"), confetti: b => confetti(b.x + b.w / 2, b.y + b.h / 2),
  jump: b => { kicks[b.id] = { t: live(), how: "jump" }; sound("pop") }, spin: b => { kicks[b.id] = { t: live(), how: "spin" }; sound("whoosh") }, pop: b => { kicks[b.id] = { t: live(), how: "pop" }; sound("pop") }
}
// how a block moves: by itself, under the mouse, and after a click
function moving(b, f) {
  let x = 0, y = 0, scale = 1, rotate = 0, alpha = 1; const k = kicks[b.id], sin = Math.sin
  if (b.move) {
    const t = live(30) * ({ slow: .5, fast: 2 }[b.speed] ?? 1) + b.i * .9
    if (b.move === "float") y = sin(t * 1.8) * 4; else if (b.move === "pulse") scale = 1 + sin(t * 2.6) * .055; else if (b.move === "spin") rotate = t * 50 % 360; else if (b.move === "swing") rotate = sin(t * 2.2) * 9; else if (b.move === "blink") alpha = .62 + .38 * sin(t * 2.6)
    else if (b.move === "jump") { const q = t * 1.1 % 1.6; if (q < .5) y = -sin(q * 2 * Math.PI) * Math.min(12, b.h * .3) } else if (b.move === "walk") x = sin(t * .7) * Math.min(26, width * .08); else if (b.move === "wiggle") { const q = t % 2.4; if (q < .7) rotate = sin(q * 27) * 5 * (1 - q / .7) }
  }
  if (b.hover) { const v = animate(b.id + "~", (b.hover === "show" ? hover(0, 0, width, height) : hover(b.x, b.y, b.w, b.h)) ? 1 : 0, { time: 300, style: b.hover === "show" ? "smooth" : "spring" }); if (b.hover === "grow") scale *= 1 + v * .1; else if (b.hover === "lift") y -= v * 6; else if (b.hover === "turn") rotate += v * 8; else if (b.hover === "show") alpha *= v }
  if (k) { const q = (live(60) - k.t) / (k.how === "spin" ? .9 : .5); if (q >= 1) delete kicks[b.id]; else if (k.how === "jump") y -= sin(q * Math.PI) * Math.min(22, b.h * .5); else if (k.how === "spin") rotate += 360 * (1 - (1 - q) ** 3); else scale *= 1 + sin(q * Math.PI) * .22 }
  if (!x && !y && scale === 1 && !rotate && alpha === 1) return f(); const cx = b.x + b.w / 2, cy = b.y + b.h / 2; group({ x: cx + x, y: cy + y, scale: Math.max(.01, scale), rotate, alpha: Math.max(0, Math.min(1, alpha)) }, () => group({ x: -cx, y: -cy }, f))
}
// a switch or a slider for something of the PC. While you pull it, it shows what you do and not what Windows says
const held = {}
function pcs(b) {
  if (!b.source || b.source === "own") return null; const s = cfg().sys ?? {}, k = b.source, t = now().getTime(), h = held[b.id]
  if (b.kind === "switch") return { is: h && t - h.t < 1500 ? h.v : !!s[k], set(v) { held[b.id] = { v, t }; app("sys", k + ":") } }
  return { is: h && (h.on || t - h.t < 1500) ? h.v : s[k] ?? .5, set(v, done) { const n = Math.round(v * 100), old = h?.n; held[b.id] = { v, on: !done, t, n: done || old === undefined || Math.abs(old - n) >= (k === "vol" ? 2 : 6) ? n : old }; if (held[b.id].n !== old || done) app("sys", k + ":" + n) } }
}
const NEW = { list: checklist, counter, switch: b => onoff(b, pcs(b)), slider: b => fader(b, pcs(b)), timer, stopwatch, city: citytime, graph: livegraph, scene: landscape, pet, water, words, effect, wheel, note: sticky, week, search }
function draw() {
  const { blocks, back, sample } = cfg(); if (back) { const l = back.split(","); background(l.length > 1 ? gradient(l, 120) : back) } animate("on", 0)
  for (const b of blocks) {
    if (sample) b.example = true
    moving(b, () => {
      const f = NEW[b.kind]; if (f) return f(b)
      const act = b.click || (b.kind === "music" ? "music" : b.kind === "button" && b.target ? "open" : ""), can = act && does[act] && (act !== "open" || b.target); let hot = 0, down = 0
      if (can) { tap(b.x, b.y, b.w, b.h, () => does[act](b)); hot = animate(b.id + "hot", hover(b.x, b.y, b.w, b.h) ? 1 : 0, 170); down = animate(b.id + "down", pushed(b.x, b.y, b.w, b.h) ? 1 : 0, 120) }
      piece(b.i, b.kind === "ring" || b.kind === "bar" ? animate(b.id + "v", amount(b.source), 700) : null, hot, down)
    })
  }
}
