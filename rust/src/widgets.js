//# clock|Clock|320|150|1|
function dial(t, cx, cy, r, sec) {
  const P = Math.PI, u = r / 60; circle(cx, cy, r, { color: "#101012" }); circle(cx, cy, r - .5, { stroke: alpha("white", .1) })
  for (let i = 0; i < 60; i++) if (i % 5) { const a = i * P / 30; circle(cx + Math.sin(a) * (r - 4 * u), cy - Math.cos(a) * (r - 4 * u), .8 * u, { color: alpha("white", .3) }) }
  for (let i = 1; i <= 12; i++) { const a = i * P / 6; text(i, cx + Math.sin(a) * (r - 13 * u), cy - Math.cos(a) * (r - 13 * u) - 7.5 * u, { size: 12 * u, weight: "semibold", align: "center", color: "white" }) }
  const hand = (a, back, len, w, c) => line(cx - Math.sin(a) * back * u, cy + Math.cos(a) * back * u, cx + Math.sin(a) * len * u, cy - Math.cos(a) * len * u, { line: w * u, color: c })
  const s = sec ? t.getSeconds() : 0, m = t.getMinutes() + s / 60, h = t.getHours() % 12 + m / 60
  hand(h * P / 6, 0, 30, 4.6, "white"); hand(m * P / 30, 0, 48, 3.6, "white"); if (sec) hand(s * P / 30, 11, 50, 1.4, "orange"); circle(cx, cy, 3.2 * u, { color: sec ? "orange" : "white" }); circle(cx, cy, 1.2 * u, { color: "#101012" })
}
function draw() {
  const t = now(), c = cfg(), h24 = clock24(), time = format(t, h24 ? "HH:mm" : "h:mm")
  if (width < 200) { dial(t, 85, 78, 61, c.seconds); text(format(t, "ddd d").toUpperCase(), 85, 144, { size: 11.5, weight: "semibold", align: "center", color: "orange" }); return }
  if (height > 300) {
    text(format(t, "dddd").toUpperCase(), 20, 18, { size: 12.5, weight: "semibold", color: "orange", width: 180 }); text(format(t, "d MMMM"), 130, 18, { size: 12.5, color: "secondary", width: 180, align: "right" })
    dial(t, 165, 168, 118, c.seconds); text(time + (h24 ? "" : " " + format(t, "tt")), 165, 298, { size: 38, weight: "light", align: "center" }); return
  }
  if (c.look !== "glass") {
    dial(t, 78, 75, 60, c.seconds); text(format(t, "dddd").toUpperCase(), 160, 34, { size: 11.5, weight: "semibold", color: "orange", width: 150 }); text(time, 159, 45, { size: 42, weight: "light", width: 155 })
    text(format(t, "d MMMM") + (h24 ? "" : "  " + format(t, "tt")), 160, 100, { size: 13, color: "secondary", width: 150 }); return
  }
  // on glass: the time in big letters, over a photo or a drawn sky
  const h = t.getHours(), k = c.scene ? "white" : "text", low = c.scene === "sky" ? "white" : "text", soft = c.scene ? alpha("white", .88) : "secondary", o = { size: 60, weight: "light" }
  text(h < 5 ? "Good night" : h < 12 ? "Good morning" : h < 18 ? "Good afternoon" : "Good evening", 18, 14, { size: 13.5, weight: "semibold", color: soft })
  if (c.scene) text(time, 15.5, 33.5, { ...o, color: alpha("black", .24) }); text(time, 16, 32, { ...o, color: k })
  const more = [c.seconds ? format(t, "ss") : "", h24 ? "" : format(t, "tt")].filter(x => x).join(" "); if (more) text(more, 24 + textWidth(time, o), 67, { size: 21, color: c.scene ? "white" : "accent" })
  const d = new Date(t.getFullYear(), t.getMonth(), t.getDate()); d.setDate(d.getDate() + 3 - (d.getDay() + 6) % 7); const one = new Date(d.getFullYear(), 0, 4), week = 1 + Math.round(((d - one) / 864e5 - 3 + (one.getDay() + 6) % 7) / 7)
  text(format(t, "dddd, d MMMM"), 18, 117, { size: 14.5, weight: "semibold", width: 210, color: low }); text(c.week.replace("{0}", week), 222, 119, { size: 12, width: 80, align: "right", color: c.scene === "sky" ? soft : "secondary" })
}
//# calendar|Calendar|320|356|60|
let off = 0
const same = (a, b) => a.toDateString() === b.toDateString(), when = (e, t) => { const d = new Date(e.day + "T00:00"), n = Math.round((d - new Date(t.getFullYear(), t.getMonth(), t.getDate())) / 864e5); return (n === 0 ? "Today" : n === 1 ? "Tomorrow" : format(d, "ddd d MMM")) + (e.time ? " " + e.time : "") }
const letters = first => [0, 1, 2, 3, 4, 5, 6].map(i => (cfg().letters || "SMTWTFS".split(""))[(i + first) % 7])
function today(t, w, ev) {
  text(format(t, "dddd").toUpperCase(), 18, 16, { size: 12, weight: "semibold", color: "red", width: w }); text(t.getDate(), 16, 28, { size: 46, weight: "light" })
  if (!ev.length) return text(format(t, "MMMM yyyy"), 18, 92, { size: 13, color: "secondary", width: w })
  ev.slice(0, 2).forEach((e, i) => { const y = 88 + i * 36; rect(18, y + 1, 3, 29, { radius: 1.5, color: i ? "purple" : "blue" }); text(e.title, 28, y, { size: 12.5, weight: "semibold", width: w - 10 }); text(when(e, t), 28, y + 16, { size: 11, color: "secondary", width: w - 10 }) })
}
function draw() {
  const ev = cfg().events || [], t = now(), week = cfg().first || 0
  if (width < 200) return today(t, 134, ev)
  if (height < 200) {
    today(t, 136, ev); const x0 = 176, cw = 166 / 7, m = new Date(t.getFullYear(), t.getMonth(), 1), s = (m.getDay() - week + 7) % 7
    text(format(m, "MMMM").toUpperCase(), x0 + 4, 16, { size: 11, weight: "semibold", color: "red", width: 160 }); letters(week).forEach((d, i) => text(d, x0 + cw * (i + .5), 34, { size: 9, weight: "semibold", align: "center", color: "secondary" }))
    for (let i = 1; i <= new Date(t.getFullYear(), t.getMonth() + 1, 0).getDate(); i++) { const q = i - 1 + s, x = x0 + cw * (q % 7 + .5), y = 48 + Math.floor(q / 7) * 18, on = i === t.getDate(); if (on) circle(x, y + 7, 9, { color: "red" }); text(i, x, y, { size: 11, weight: on ? "bold" : "regular", align: "center", color: on ? "white" : "text" }) }
    return
  }
  const first = new Date(t.getFullYear(), t.getMonth() + off, 1)
  text(format(first, "MMMM yyyy").toUpperCase(), 18, 17, { size: 13, weight: "semibold", color: "red" })
  button("‹", 246, 12, 26, 26, { color: "gray", textColor: "text", size: 16 }, () => { off-- }); button("›", 276, 12, 26, 26, { color: "gray", textColor: "text", size: 16 }, () => { off++ })
  const cw = 284 / 7, start = new Date(first.getFullYear(), first.getMonth(), 1 - (first.getDay() - week + 7) % 7)
  letters(week).forEach((d, i) => text(d, 18 + cw * (i + .5), 50, { size: 11, weight: "semibold", align: "center", color: "secondary" }))
  for (let i = 0; i < 42; i++) {
    const d = new Date(start.getFullYear(), start.getMonth(), start.getDate() + i), x = 18 + cw * (i % 7 + .5), y = 74 + Math.floor(i / 7) * 31, on = same(d, t), mine = d.getMonth() === first.getMonth()
    if (on) circle(x, y + 9, 13.5, { color: "red" }); const key = format(d, "yyyy-MM-dd"); if (ev.some(e => e.day === key)) circle(x, y + 24, 1.9, { color: on ? "white" : "blue" })
    text(d.getDate(), x, y, { size: 14, weight: on ? "bold" : "semibold", align: "center", color: on ? "white" : !mine ? alpha("text", .22) : d.getDay() % 6 ? "text" : "secondary" })
  }
  line(18, 266, 302, 266, { color: alpha("text", .14) })
  const day = Math.floor((new Date(t.getFullYear(), t.getMonth(), t.getDate()) - new Date(t.getFullYear(), 0, 1)) / 864e5 + 1.5), all = new Date(t.getFullYear(), 1, 29).getMonth() === 1 ? 366 : 365
  if (ev.length) { ev.slice(0, 2).forEach((e, i) => { const y = 280 + i * 30, d = new Date(e.day + "T00:00"), n = Math.round((d - new Date(t.getFullYear(), t.getMonth(), t.getDate())) / 864e5); rect(18, y, 3.5, 24, { radius: 1.7, color: i ? "purple" : "blue" }); text(e.title, 30, y + 2, { size: 13.5, weight: "semibold", width: 170 }); text((n === 0 ? "Today" : n === 1 ? "Tomorrow" : format(d, "ddd d MMM")) + (e.time ? "  " + e.time : ""), 302, y + 4, { size: 12, color: "secondary", align: "right" }) }); if (off) tap(18, 12, 200, 26, () => { off = 0 }); return }
  text(format(t, "dddd, d MMMM"), 18, 282, { size: 14, weight: "semibold" }); text("Day " + day + " of " + all, 18, 303, { size: 12, color: "secondary" }); bar(18, 326, 284, day / all, { height: 5, color: "red" })
  if (off) tap(18, 12, 200, 26, () => { off = 0 })
}
//# system|System|320|254|2|
function draw() {
  const s = system(), c = cfg(), hot = (v, k) => v > .9 ? "red" : k, gb = b => { const g = b / 2 ** 30; return g >= 1000 ? format(g / 1024, "0.0") + " TB" : format(g, g < 10 ? "0.0" : "0") + " GB" }, pc = v => Math.round(v * 100) + "%"
  const l = [["chip", pc(s.cpu), "CPU", s.cpu, hot(s.cpu, "green")], ["memory", pc(s.memory), "Memory", s.memory, hot(s.memory, "blue")]]
  for (const d of c.drives.slice(0, 5)) { const u = d.total > 0 ? 1 - d.free / d.total : 0; l.push(["disk", gb(d.free), d.name + " free", u, hot(u, "orange")]) }
  if (s.battery !== null && s.battery !== undefined) l.push([s.charging ? "bolt" : "battery", pc(s.battery), "Battery", s.battery, s.battery <= .2 && !s.charging ? "red" : "green"])
  const rows = Math.ceil(l.length / 4), y0 = (height - rows * 104 + 8) / 2, cw = 73
  l.slice(0, 8).forEach(([i, v, n, f, k], j) => {
    const row = Math.floor(j / 4), many = Math.min(4, l.length - row * 4), cx = 160 - many * cw / 2 + (j % 4 + .5) * cw, y = y0 + row * 104
    ring(cx, y + 28, 28, f, { line: 5.5, color: k }); icon(i, cx - 10.5, y + 17.5, 21)
    text(v, cx - cw / 2, y + 62, { size: 14, weight: "semibold", align: "center", width: cw }); text(n, cx - cw / 2, y + 80, { size: 10.5, align: "center", width: cw, color: "secondary" })
  })
}
//# weather|Weather|320|322|60|
const heat = c => c < 0 ? "#6ec8ff" : c < 10 ? "#64d6e6" : c < 16 ? "#7adca0" : c < 22 ? "#d4dc5a" : c < 28 ? "#ffbe3c" : "#ff703c"
// on glass: the sky fills the top, then how it feels, the sun's way and the next hours
function glass(w) {
  const S = cfg().scene, k = S ? "white" : "text", soft = S ? alpha("white", .88) : "secondary", r = Math.round, big = { size: 52, weight: "light" }, T = r(w.temp) + "°"
  text(w.city, 18, 15, { size: 14.5, weight: "semibold", color: k, width: 180 }); text(`H ${r(w.high)}°  L ${r(w.low)}°`, 182, 16, { size: 12, color: soft, width: 120, align: "right" })
  weatherIcon(18, 42, 60, w.code, w.day); text(T, 88, 39, { ...big, color: k }); const x = 96 + textWidth(T, big); text(w.text, x, 53, { size: 14, weight: "semibold", color: k, width: 306 - x }); text("Feels", x, 73, { size: 12, color: soft }); text(r(w.feels) + "°", x + 5 + textWidth("Feels", { size: 12 }), 73, { size: 12, color: soft })
  ;[["Humidity", r(w.humidity) + "%"], ["Wind", r(w.wind) + (w.f ? " mph" : " km/h")], ["Rain", w.rain === null ? "—" : r(w.rain) + "%"]].forEach(([n, v], i) => { const q = 18 + i * 97.3; rect(q, 116, 89.3, 44, { radius: 12, color: alpha("text", dark ? .09 : .08), stroke: alpha("text", .09) }); text(n, q, 122, { size: 10.5, color: "secondary", width: 89.3, align: "center" }); text(v, q, 137, { size: 13.5, weight: "semibold", width: 89.3, align: "center" }) })
  const m = s => { const p = (s || "").split(":"); return p.length > 1 ? +p[0] * 60 + +p[1] : null }, a = m(w.rise), b = m(w.set), t = now(), n = t.getHours() * 60 + t.getMinutes()
  if (a !== null && b > a) {
    const f = Math.max(0, Math.min(1, (n - a) / (b - a))), P = Math.PI, at = v => [160 - Math.cos(v * P) * 82, 224 - Math.sin(v * P) * 46], arc = (v, o) => shape([...Array(25)].map((_, i) => at(v * i / 24)), o), up = n > a && n < b, s = at(f)
    text("Sunrise", 18, 192, { size: 10.5, color: "secondary" }); text(w.rise, 18, 206, { size: 12.5, weight: "semibold" }); text("Sunset", 302, 192, { size: 10.5, color: "secondary", align: "right" }); text(w.set, 302, 206, { size: 12.5, weight: "semibold", align: "right" })
    for (let i = 0; i < 24; i += 2) shape([at(i / 24), at((i + 1) / 24)], { color: alpha("text", .22), line: 1.6 }); if (f > .02) arc(f, { color: "#ffc45a", line: 2.4 }); circle(s[0], s[1], 11, { color: alpha("#ffc85a", up ? .3 : .12) }); circle(s[0], s[1], 5, { color: up ? "#ffd26e" : alpha("text", .4) })
  }
  line(18, 236, 302, 236, { color: alpha("text", .12) })
  w.hours.slice(0, 5).forEach((h, i) => { const q = 18 + i * 56.8; if (!i) rect(q + 2, 243, 52.8, 68, { radius: 12, color: alpha("accent", .2) }); text(clock24() ? String(h.h).padStart(2, "0") + ":00" : (h.h % 12 || 12) + (h.h < 12 ? " AM" : " PM"), q, 248, { size: 11, color: "secondary", width: 56.8, align: "center" }); weatherIcon(q + 16.4, 264, 24, h.code, h.day); text(r(h.temp) + "°", q, 291, { size: 13, weight: "semibold", width: 56.8, align: "center" }) })
  tap(18, 12, 180, 24, () => app("city"))
}
function draw() {
  const w = cfg().forecast
  if (!w) {
    const k = cfg().same ? "text" : "white"; if (!cfg().same) background(gradient(["#1e68ce", "#60acf4"])); weatherIcon(18, 18, 44, 1, true)
    text("Weather", 18, 74, { size: 20, weight: "bold", color: k }); text(cfg().weatherError || (cfg().city ? "Loading…" : "Choose your city to see the weather here."), 18, 102, { size: 14, color: alpha(k, .85), width: 284, wrap: true, height: 60 })
    button("Choose a city", 18, 262, 140, 40, { style: "filled", color: cfg().same ? "blue" : "white", textColor: cfg().same ? "white" : "#1e68ce", size: 14 }, () => app("city")); return
  }
  if (cfg().look === "glass" && height > 200) return glass(w)
  const c = w.code, snow = c >= 71 && c <= 77 || c === 85 || c === 86, wet = c >= 51 && !snow
  if (!cfg().same) background(gradient(c >= 95 ? ["#262c3e", "#545c76"] : !w.day ? c >= 3 ? ["#1c2236", "#464e68"] : ["#0a1230", "#343e70"] : wet ? ["#3e5474", "#708aa8"] : snow ? ["#688ab2", "#a0bad4"] : c >= 3 ? ["#4e6c96", "#809ec2"] : ["#1e68ce", "#60acf4"]))
  const W = cfg().same ? "text" : "white", soft = cfg().same ? "secondary" : alpha("white", .78), T = (s, x, y, size, weight, color, width, align) => text(s, x, y, { size, weight, color, width, align }), r = Math.round
  if (width < 200) { T(w.city, 18, 15, 14, "semibold", W, 136); T(r(w.temp) + "°", 17, 30, 44, "light", W, 120); weatherIcon(18, 92, 26, c, w.day); T(w.text, 18, 121, 12.5, "semibold", W, 140); T(`H ${r(w.high)}°  L ${r(w.low)}°`, 18, 138, 12, "regular", W, 140); tap(0, 0, 170, 170, () => app("city")); return }
  T(w.city, 18, 16, 15, "semibold", W, 175); T(r(w.temp) + "°", 17, 31, 46, "light", W, 150); weatherIcon(width - 43, 14, 25, c, w.day)
  T(w.text, width - 188, 45, 13, "semibold", W, 170, "right"); T(`H ${r(w.high)}°  L ${r(w.low)}°`, width - 188, 63, 12.5, "regular", W, 170, "right")
  const cols = width > 340 ? 6 : 5, hw = (width - 36) / cols; w.hours.slice(0, cols).forEach((h, i) => { const x = 18 + i * hw; T(clock24() ? h.h : (h.h % 12 || 12) + (h.h < 12 ? " AM" : " PM"), x, 102, 11, "semibold", soft, hw, "center"); weatherIcon(x + hw / 2 - 12, 119, 24, h.code, h.day); T(r(h.temp) + "°", x, 146, 13, "semibold", W, hw, "center") })
  if (height < 200) { tap(18, 12, 180, 24, () => app("city")); return }
  const lo = Math.min(...w.days.map(d => d.low)), hi = Math.max(...w.days.map(d => d.high)), rh = 27, cel = v => w.f ? (v - 32) / 1.8 : v
  w.days.slice(0, 5).forEach((d, i) => {
    const y = 174 + i * rh, m = y + rh / 2; line(18, y, 302, y, { color: alpha(W, .18) })
    T(i ? d.name : "Today", 18, m - 8.5, 13, "semibold", W, 64); weatherIcon(88, m - 11, 22, d.code, true); T(r(d.low) + "°", 116, m - 8.5, 13, "regular", soft, 32, "right"); T(r(d.high) + "°", 270, m - 8.5, 13, "semibold", W, 32, "right")
    const a = (d.low - lo) / Math.max(1, hi - lo), b = (d.high - lo) / Math.max(1, hi - lo); rect(160, m - 2.5, 102, 5, { radius: 2.5, color: alpha("black", .24) }); rect(160 + 102 * a, m - 2.5, Math.max(5, 102 * (b - a)), 5, { radius: 2.5, color: gradient([heat(cel(d.low)), heat(cel(d.high))], 0) })
  })
  tap(18, 12, 180, 24, () => app("city"))
}
//# todo|To-do|320|212|60|
function draw() {
  const l = cfg().todo.split("\n").filter(s => s.trim()).map(s => { const m = s.match(/^\[([ xX])\] ?(.*)$/); return m ? { done: m[1] !== " ", t: m[2] } : { done: false, t: s } })
  const save = () => app("todo", l.map(i => (i.done ? "[x] " : "[ ] ") + i.t).join("\n"))
  circle(31, 27, 13, { color: "blue" }); icon("list", 24.2, 20.2, 13.6, { color: "white" }); text("To-do", 52, 17, { size: 15, weight: "semibold", color: "blue" }); text(l.filter(i => !i.done).length, 302, 11, { size: 24, weight: "bold", align: "right" })
  tap(18, 8, 284, 36, () => app("edit", "todo"))
  l.slice(0, 5).forEach((i, k) => {
    const y = 48 + k * 29
    if (k) line(48, y, 302, y, { color: alpha("text", .12) })
    if (i.done) { circle(27, y + 14.5, 9, { color: "blue" }); icon("check", 21.5, y + 9, 11, { color: "white" }) } else circle(27, y + 14.5, 8.5, { stroke: "blue", line: 1.4 })
    text(i.t, 48, y + 6, { size: 14, width: 254, color: i.done ? "secondary" : "text" }); if (i.done) line(48, y + 15.5, Math.min(302, 48 + textWidth(i.t, { size: 14 })), y + 15.5, { color: "secondary" })
    tap(18, y, 284, 29, () => { i.done = !i.done; save() })
  })
  if (!l.length) text("Click To-do to add your first one.", 18, 58, { size: 14, color: "secondary" })
}
//# notes|Notes|320|220|60|
function draw() {
  const [first, ...rest] = cfg().notes.trim().split("\n")
  const same = cfg().same, k = same ? "yellow" : "#4a3400"; if (!same) rect(-20, -40, 360, 78, { color: gradient(["#ffd63c", "#fac014"]) }); else line(18, 38, 302, 38, { color: alpha("text", .12) })
  icon("note", 18, 11, 16, { color: k }); text("Notes", 41, 10.5, { size: 13.5, weight: "semibold", color: k })
  text(first || "Click to write a note.", 18, 51, { size: 15, weight: "semibold", width: 284 }); text(format(now(), "d MMMM"), 18, 72, { size: 11.5, color: "secondary" })
  if (rest.length) text(rest.join("\n").trim(), 18, 94, { size: 13, color: dark ? "#d6d6dc" : "#3c3c42", width: 284, height: 112, wrap: true })
  tap(0, 0, 320, 220, () => app("edit", "notes"))
}
//# countdown|Countdown|320|132|60|
function draw() {
  const c = cfg().countdown, W = cfg().same ? "text" : "white"; if (!cfg().same) background(gradient(["#ff7a4a", "#ec3468"])); tap(0, 0, 320, 132, () => app("countdown"))
  if (!c) { icon("calendar", 18, 18, 24, { color: W }); text("Click to count down to a birthday, a trip or the holidays", 18, 54, { size: 14, weight: "semibold", color: W, width: 284, height: 60, wrap: true }); return }
  const p = c.date.split("-").map(Number), d = new Date(p[0], p[1] - 1, p[2]), t = now(), n = Math.round((d - new Date(t.getFullYear(), t.getMonth(), t.getDate())) / 864e5), soft = alpha(W, .84)
  text(c.title, 18, 16, { size: 15, weight: "semibold", color: W, width: 190 }); text(format(d, "d MMM"), 302, 17, { size: 13, color: soft, align: "right" })
  if (!n) { text("Today", 17, 54, { size: 46, weight: "bold", color: W }); return }
  const s = String(Math.abs(n)); text(s, 16, 50, { size: 56, weight: "bold", color: cfg().same ? "orange" : W }); text(n > 0 ? n === 1 ? "day" : "days" : n === -1 ? "day ago" : "days ago", 24 + textWidth(s, { size: 56, weight: "bold" }), 84, { size: 17, weight: "semibold", color: soft })
}
//# quote|Quote|320|150|3600|
const Q = [["The secret of getting ahead is getting started.", "Mark Twain"], ["Well begun is half done.", "Aristotle"], ["It always seems impossible until it's done.", "Nelson Mandela"], ["Simplicity is the ultimate sophistication.", "Leonardo da Vinci"], ["Do what you can, with what you have, where you are.", "Theodore Roosevelt"], ["Quality is not an act, it is a habit.", "Aristotle"], ["The best way out is always through.", "Robert Frost"], ["Little by little, one travels far.", "J. R. R. Tolkien"], ["Happiness depends upon ourselves.", "Aristotle"], ["Energy and persistence conquer all things.", "Benjamin Franklin"], ["Everything you can imagine is real.", "Pablo Picasso"], ["Life is really simple, but we insist on making it complicated.", "Confucius"], ["Act as if what you do makes a difference. It does.", "William James"], ["In the middle of difficulty lies opportunity.", "Albert Einstein"], ["The journey of a thousand miles begins with one step.", "Lao Tzu"], ["Be yourself; everyone else is already taken.", "Oscar Wilde"], ["What we think, we become.", "Buddha"], ["Tell me and I forget. Teach me and I remember. Involve me and I learn.", "Benjamin Franklin"], ["You miss 100% of the shots you don't take.", "Wayne Gretzky"], ["Creativity is intelligence having fun.", "Albert Einstein"], ["Dream big and dare to fail.", "Norman Vaughan"], ["Order is the shape upon which beauty depends.", "Pearl S. Buck"], ["Done is better than perfect.", "Sheryl Sandberg"], ["Small deeds done are better than great deeds planned.", "Peter Marshall"]]
function draw() {
  const t = now(), day = Math.floor((t - new Date(t.getFullYear(), 0, 1)) / 864e5) + 1, q = Q[(day + t.getFullYear() * 7 + store.get("extra", 0)) % Q.length]
  for (let i = 0; i < 2; i++) { const x = 18 + i * 12; circle(x + 4.75, 28.75, 4.75, { color: "purple" }); shape([[x + 1.5, 28], [x + 2, 23], [x + 5.5, 19]], { color: "purple", line: 3, smooth: true }) }
  text(q[0], 18, 45, { size: 16.5, weight: "semibold", width: 284, height: 66, wrap: true }); text(q[1], 18, 117, { size: 12.5, color: "secondary", width: 284 })
  tap(0, 0, 320, 150, () => store.set("extra", store.get("extra", 0) + 1))
}
//# network|Network|320|168|1|
function draw() {
  const n = cfg().net
  const half = (x, ic, label, v, h, c) => {
    const s = v >= 1048576 ? [format(v / 1048576, v < 10485760 ? "0.0" : "0"), "MB/s"] : [format(v / 1024, "0"), "KB/s"], top = Math.max(32768, ...h)
    circle(x + 11, 27, 11, { color: c }); icon(ic, x + 5.3, 21.3, 11.4, { color: "white" }); text(label, x + 29, 19, { size: 12.5, weight: "semibold", color: c })
    text(s[0], x - 1, 44, { size: 30, weight: "bold" }); text(s[1], x + 5 + textWidth(s[0], { size: 30, weight: "bold" }), 62, { size: 13, weight: "semibold", color: "secondary" })
    const p = h.map((q, i) => { const a = h[Math.max(0, i - 1)], b = h[Math.min(h.length - 1, i + 1)]; return [x + 132 * i / (h.length - 1), 149 - 53 * Math.min(1, (a + 2 * q + b) / 4 / top)] })
    shape([...p, [x + 132, 151], [x, 151]], { fill: gradient([alpha(c, .43), alpha(c, 0)]), closed: true }); shape(p, { color: c, line: 1.8, smooth: true })
  }
  half(18, "down", "Download", n.down, n.hd, "blue"); half(170, "up", "Upload", n.up, n.hu, "green")
}
//# focus|Focus timer|320|150|1|
let left = 25 * 60, on = false, brk = false, at = 0
function draw() {
  const c = cfg(), total = () => (brk ? c.breakMin : c.focusMin) * 60, t = now().getTime(), today = format(now(), "yyyy-MM-dd")
  let done = store.get("done", [today, 0]); if (done[0] !== today) done = [today, 0]
  if (!at) { at = t; left = total() }
  if (on) { left -= (t - at) / 1000; if (left <= 0) { if (!brk) { done[1]++; store.set("done", done) } app("bell", brk ? "The break is over" : "Time for a break"); brk = !brk; left = total(); on = brk } } at = t
  const k = brk ? "green" : "orange", s = Math.max(0, Math.ceil(left)), flip = () => { on = !on; at = now().getTime() }
  ring(247, 75, 55, 1 - s / total(), { line: 8, color: k }); icon(on ? "pause" : "play", 230 + (on ? 0 : 2), 58, 34, { color: k }); tap(192, 20, 110, 110, flip)
  text(brk ? "Break" : "Focus", 18, 16, { size: 15, weight: "semibold", color: k }); text(Math.floor(s / 60) + ":" + String(s % 60).padStart(2, "0"), 16, 42, { size: 50, weight: "light" })
  text(on || done[1] ? done[1] + (done[1] === 1 ? " session today" : " sessions today") : "Click to start", 18, 117, { size: 12.5, color: "secondary" }); tap(18, 10, 170, 100, flip)
  if (!on && s < total()) button("Reset", 126, 112, 58, 24, { size: 11.5, color: "gray", textColor: "secondary" }, () => { brk = false; left = c.focusMin * 60 })
}
//# music|Music|326|112|1|music
function draw() {
  const m = music(), s = cfg().same ? "text" : "white"; if (!cfg().same) background(gradient(["#983a9c", "#5b2370"]))
  if (cfg().cover) picture("cover", 14, 12, 88, 88, { radius: 14 }); else { rect(14, 12, 88, 88, { radius: 14, color: gradient(["#7a3ce0", "#ff5a96"], 45) }); for (const r of [12, 20, 28]) circle(58, 56, r, { stroke: alpha("white", .35), line: 1.2 }); icon("music", 47, 45, 22, { color: "white" }) }
  if (!m) { text("Nothing playing", 118, 34, { size: 16, weight: "semibold", color: s, width: 190 }); text("Start a song in any app", 118, 57, { size: 13, color: alpha(s, .7), width: 190 }); return }
  text(m.title, 118, 18, { size: 16, weight: "semibold", color: s, width: 190 }); text(m.artist, 118, 39, { size: 13, color: alpha(s, .7), width: 190 })
  const b = (n, x, y, z, f) => { icon(n, x, y, z, { color: s }); tap(x - 9, y - 9, z + 18, z + 18, f) }; b(m.playing ? "pause" : "play", 118, 68, 24, () => playPause()); b("next", 168, 68, 24, () => nextSong())
}
//# day|Today|340|150|30|
function draw() {
  const t = now(), D = new Date(t.getFullYear(), t.getMonth(), t.getDate()), d = (t - D) / 864e5, y = t.getFullYear()
  const l = [["Day", d, "#ff145a"], ["Week", ((t.getDay() + 6) % 7 + d) / 7, dark ? "#a0ff14" : "#6ec800"], ["Month", (t.getDate() - 1 + d) / new Date(y, t.getMonth() + 1, 0).getDate(), "#00d2f0"], ["Year", (t - new Date(y, 0, 1)) / (new Date(y + 1, 0, 1) - new Date(y, 0, 1)), "#b45af0"]]
  l.forEach(([n, v, c], i) => { ring(79, 75, 61 - i * 13, v, { line: 10.5, color: c }); const x = 166 + i % 2 * 80, yy = 28 + Math.floor(i / 2) * 52; text(n, x, yy, { size: 12.5, color: "secondary" }); text(Math.floor(v * 100) + "%", x, yy + 14, { size: 22, weight: "bold", color: c }) })
}
//# photos|Photos|320|240|2|
function draw() {
  const p = cfg().photo
  if (!p) { icon("photo", 142, 70, 36, { color: "purple" }); text("Your photos", 160, 118, { size: 16, weight: "semibold", align: "center" }); text("Click to choose a folder", 160, 142, { size: 13, color: "secondary", align: "center" }); tap(0, 0, 320, 240, () => app("photofolder")); return }
  background("black"); picture("photo", 0, 0, 320, 240, { radius: 24 }); tap(0, 0, 320, 240, () => app("nextphoto"))
}
//# github|GitHub|320|196|900||api.github.com
function draw() {
  const u = cfg().github, k = "https://api.github.com/users/" + encodeURIComponent(u), W = 284
  if (!u) { icon("star", 142, 54, 36, { color: "yellow" }); text("GitHub", 160, 102, { size: 16, weight: "semibold", align: "center" }); text("Click to type your username", 160, 126, { size: 13, color: "secondary", align: "center" }); tap(0, 0, 320, 196, () => app("github")); return }
  const me = load(k, 900, { followers: 24, public_repos: 12, name: u }), repos = load(k + "/repos?per_page=100&sort=pushed", 900, [{ stargazers_count: 318 }]), ev = load(k + "/events/public?per_page=100", 900, [])
  text(u, 18, 15, { size: 15, weight: "semibold", width: 200 }); text("GitHub", 302, 16, { size: 12.5, color: "secondary", align: "right" }); tap(18, 8, 200, 28, () => app("github"))
  // the numbers of the last time stay when GitHub doesn't answer: it only allows 60 questions an hour
  const old = store.get("last", null), was = old && old.u === u ? old : null
  if (!me && !was) { text(loadError(k) ? "GitHub wants a break. It tries again in 15 minutes." : "Loading…", 18, 60, { size: 13, color: "secondary", width: W, wrap: true }); return }
  const n = v => v >= 1000 ? format(v / 1000, "0.0") + "k" : String(v), stars = repos ? repos.reduce((a, r) => a + (r.fork ? 0 : r.stargazers_count || 0), 0) : was ? was.s : 0, fans = me ? me.followers : was.f, many = me ? me.public_repos : was.r
  if (me && repos && (!was || was.s !== stars || was.f !== fans || was.r !== many)) store.set("last", { u, s: stars, f: fans, r: many })
  ;[["Stars", stars, "yellow"], ["Followers", fans, "blue"], ["Repos", many, "green"]].forEach(([t, v, c], i) => { text(n(v), 18 + i * 98, 44, { size: 26, weight: "bold" }); text(t, 18 + i * 98, 77, { size: 12, color: c, weight: "semibold" }) })
  const D = new Date(now().getFullYear(), now().getMonth(), now().getDate()).getTime(), days = Array(14).fill(0); for (const e of ev || []) { const d = 13 - Math.floor((D + 864e5 - 1 - new Date(e.created_at).getTime()) / 864e5); if (d >= 0 && d < 14) days[d]++ }
  const top = Math.max(4, ...days); days.forEach((v, i) => { const h = 6 + 50 * v / top; rect(18 + i * 20.5, 164 - h, 15, h, { radius: 4, color: v ? alpha("green", .45 + .55 * v / top) : "track" }) }); text("Last 14 days", 18, 172, { size: 11, color: "secondary" })
}
//# quick|Quick settings|320|206|2|
function draw() {
  const s = cfg().sys || {}, b = [["Wi-Fi", "wifi", s.wifi, "wifi"], ["Bluetooth", "bt", s.bt, "bt"], ["Dark", "moon", s.dark, "dark"], ["Mute", "speaker", s.mute, "mute"]]
  b.forEach(([t, ic, on, k], i) => { const x = 47 + i * 75.5, no = on === null || on === undefined; circle(x, 44, 25, { color: on ? "blue" : "track" }); icon(ic, x - 11, 33, 22, { color: on ? "white" : no ? "gray" : "text" }); text(t, x, 76, { size: 12, align: "center", color: no ? "secondary" : "text" }); if (!no) tap(x - 30, 14, 60, 80, () => app("sys", k + ":")) })
  const bar2 = (y, ic, v, k) => {
    icon(ic, 18, y, 20, { color: v === null || v === undefined ? "gray" : "text" }); if (v === null || v === undefined) { text(k === "vol" ? "No speakers" : "This screen can't change it", 50, y + 2, { size: 12.5, color: "secondary" }); return }
    bar(50, y + 3, 206, v, { height: 14, color: "blue" }); circle(57 + 192 * v, y + 10, 9.5, { color: "white" }); text(Math.round(v * 100) + "%", 302, y + 2, { size: 12.5, align: "right", color: "secondary" })
    for (let i = 0; i <= 20; i++) tap(50 + 206 * (i - .5) / 20, y - 8, 206 / 20, 36, () => app("sys", k + ":" + i * 5))
  }
  bar2(112, "speaker", s.vol, "vol"); bar2(156, "sun", s.bright, "bright")
}
//# game|Game stats|320|196|2|system
const load80 = []
function draw() {
  const g = cfg().gpu || {}, s = system(), hot = v => v > .9 ? "red" : null; load80.push(g.load || 0); while (load80.length < 40) load80.unshift(0); if (load80.length > 40) load80.shift()
  text("Game stats", 18, 14, { size: 14, weight: "semibold" }); text(g.name || "", 302, 16, { size: 11.5, color: "secondary", align: "right", width: 0 })
  const l = [["GPU", g.load, g.load === undefined ? "–" : Math.round(g.load * 100) + "%", "green"], ["Graphics memory", g.total ? g.used / g.total : 0, g.total ? format(g.used / 2 ** 30, "0.0") + " GB" : "–", "blue"], ["CPU", s.cpu, Math.round(s.cpu * 100) + "%", "orange"], [g.temp ? "GPU heat" : "Memory", g.temp ? g.temp / 100 : s.memory, g.temp ? Math.round(g.temp) + "°" : Math.round(s.memory * 100) + "%", g.temp ? "red" : "purple"]]
  l.forEach(([t, v, w, c], i) => { const x = 50 + i * 73.5; ring(x, 74, 27, v || 0, { line: 6, color: hot(v) || c }); text(w, x, 66, { size: 12.5, weight: "bold", align: "center" }); text(t.split(" ")[0] === "Graphics" ? "VRAM" : t, x, 107, { size: 11.5, color: "secondary", align: "center" }) })
  const p = load80.map((v, i) => [18 + 284 * i / 39, 180 - 44 * v]); shape([...p, [302, 182], [18, 182]], { fill: gradient([alpha("green", .4), alpha("green", 0)]), closed: true }); shape(p, { color: "green", line: 1.8, smooth: true })
}
//# clip|Clipboard|320|230|2|
function draw() {
  const l = cfg().clips || []; icon("note", 18, 15, 17, { color: "orange" }); text("Clipboard", 42, 14, { size: 14, weight: "semibold", color: "orange" })
  if (!l.length) { text("Copy something, and it shows up here. GlassDesk never saves it.", 18, 50, { size: 13, color: "secondary", width: 284, wrap: true }); return }
  l.slice(0, 5).forEach((t, i) => { const y = 42 + i * 36; rect(14, y, 292, 31, { radius: 9, color: "track" }); text(t, 26, y + 7, { size: 13, width: 268 }); tap(14, y, 292, 31, () => app("copy", i)) })
}
