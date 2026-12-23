//# clock|Clock|320|150|1|
function draw() {
  const t = now(), cx = 78, cy = 75, r = 60, P = Math.PI
  circle(cx, cy, r, { color: "#101012" }); circle(cx, cy, r - .5, { stroke: alpha("white", .1) })
  for (let i = 0; i < 60; i++) if (i % 5) { const a = i * P / 30; circle(cx + Math.sin(a) * (r - 4), cy - Math.cos(a) * (r - 4), .8, { color: alpha("white", .3) }) }
  for (let i = 1; i <= 12; i++) { const a = i * P / 6; text(i, cx + Math.sin(a) * (r - 13), cy - Math.cos(a) * (r - 13) - 7.5, { size: 12, weight: "semibold", align: "center", color: "white" }) }
  const hand = (a, back, len, w, c) => line(cx - Math.sin(a) * back, cy + Math.cos(a) * back, cx + Math.sin(a) * len, cy - Math.cos(a) * len, { line: w, color: c })
  const c = cfg(), sec = c.seconds, s = sec ? t.getSeconds() : 0, m = t.getMinutes() + s / 60, h = t.getHours() % 12 + m / 60
  hand(h * P / 6, 0, 30, 4.6, "white"); hand(m * P / 30, 0, 48, 3.6, "white"); if (sec) hand(s * P / 30, 11, 50, 1.4, "orange"); circle(cx, cy, 3.2, { color: sec ? "orange" : "white" }); circle(cx, cy, 1.2, { color: "#101012" })
  text(format(t, "dddd").toUpperCase(), 160, 34, { size: 11.5, weight: "semibold", color: "orange", width: 150 })
  text(format(t, clock24() ? "HH:mm" : "h:mm"), 159, 45, { size: 42, weight: "light", width: 155 })
  text(format(t, "d MMMM") + (clock24() ? "" : "  " + format(t, "tt")), 160, 100, { size: 13, color: "secondary", width: 150 })
}
//# calendar|Calendar|320|356|60|
let off = 0
function draw() {
  const t = now(), first = new Date(t.getFullYear(), t.getMonth() + off, 1)
  text(format(first, "MMMM yyyy").toUpperCase(), 18, 17, { size: 13, weight: "semibold", color: "red" })
  button("‹", 246, 12, 26, 26, { color: "gray", textColor: "text", size: 16 }, () => { off-- }); button("›", 276, 12, 26, 26, { color: "gray", textColor: "text", size: 16 }, () => { off++ })
  const cw = 284 / 7, start = new Date(first.getFullYear(), first.getMonth(), 1 - first.getDay())
  "SMTWTFS".split("").forEach((d, i) => text(d, 18 + cw * (i + .5), 50, { size: 11, weight: "semibold", align: "center", color: "secondary" }))
  for (let i = 0; i < 42; i++) {
    const d = new Date(start.getFullYear(), start.getMonth(), start.getDate() + i), x = 18 + cw * (i % 7 + .5), y = 74 + Math.floor(i / 7) * 31, today = d.toDateString() === t.toDateString(), mine = d.getMonth() === first.getMonth()
    if (today) circle(x, y + 9, 13.5, { color: "red" })
    text(d.getDate(), x, y, { size: 14, weight: today ? "bold" : "semibold", align: "center", color: today ? "white" : !mine ? alpha("text", .22) : i % 7 % 6 ? "text" : "secondary" })
  }
  line(18, 266, 302, 266, { color: alpha("text", .14) })
  const day = Math.floor((new Date(t.getFullYear(), t.getMonth(), t.getDate()) - new Date(t.getFullYear(), 0, 1)) / 864e5 + 1.5), all = new Date(t.getFullYear(), 1, 29).getMonth() === 1 ? 366 : 365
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
function draw() {
  const w = cfg().forecast
  if (!w) {
    background(gradient(["#1e68ce", "#60acf4"])); weatherIcon(18, 18, 44, 1, true)
    text("Weather", 18, 74, { size: 20, weight: "bold", color: "white" }); text(cfg().weatherError || (cfg().city ? "Loading…" : "Choose your city to see the weather here."), 18, 102, { size: 14, color: alpha("white", .85), width: 284, wrap: true, height: 60 })
    button("Choose a city", 18, 262, 140, 40, { style: "filled", color: "white", textColor: "#1e68ce", size: 14 }, () => app("city")); return
  }
  const c = w.code, snow = c >= 71 && c <= 77 || c === 85 || c === 86, wet = c >= 51 && !snow
  background(gradient(c >= 95 ? ["#262c3e", "#545c76"] : !w.day ? c >= 3 ? ["#1c2236", "#464e68"] : ["#0a1230", "#343e70"] : wet ? ["#3e5474", "#708aa8"] : snow ? ["#688ab2", "#a0bad4"] : c >= 3 ? ["#4e6c96", "#809ec2"] : ["#1e68ce", "#60acf4"]))
  const W = "white", soft = alpha("white", .78), T = (s, x, y, size, weight, color, width, align) => text(s, x, y, { size, weight, color, width, align }), r = Math.round
  T(w.city, 18, 16, 15, "semibold", W, 175); T(r(w.temp) + "°", 17, 31, 46, "light", W, 150); weatherIcon(277, 14, 25, c, w.day)
  T(w.text, 132, 45, 13, "semibold", W, 170, "right"); T(`H ${r(w.high)}°  L ${r(w.low)}°`, 132, 63, 12.5, "regular", W, 170, "right")
  w.hours.slice(0, 5).forEach((h, i) => { const x = 18 + i * 56.8; T(clock24() ? h.h : (h.h % 12 || 12) + (h.h < 12 ? " AM" : " PM"), x, 102, 11, "semibold", soft, 56.8, "center"); weatherIcon(x + 16.4, 119, 24, h.code, h.day); T(r(h.temp) + "°", x, 146, 13, "semibold", W, 56.8, "center") })
  const lo = Math.min(...w.days.map(d => d.low)), hi = Math.max(...w.days.map(d => d.high)), rh = 27, cel = v => w.f ? (v - 32) / 1.8 : v
  w.days.slice(0, 5).forEach((d, i) => {
    const y = 174 + i * rh, m = y + rh / 2; line(18, y, 302, y, { color: alpha("white", .18) })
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
  rect(-20, -40, 360, 78, { color: gradient(["#ffd63c", "#fac014"]) }); icon("note", 18, 11, 16, { color: "#4a3400" }); text("Notes", 41, 10.5, { size: 13.5, weight: "semibold", color: "#4a3400" })
  text(first || "Click to write a note.", 18, 51, { size: 15, weight: "semibold", width: 284 }); text(format(now(), "d MMMM"), 18, 72, { size: 11.5, color: "secondary" })
  if (rest.length) text(rest.join("\n").trim(), 18, 94, { size: 13, color: dark ? "#d6d6dc" : "#3c3c42", width: 284, height: 112, wrap: true })
  tap(0, 0, 320, 220, () => app("edit", "notes"))
}
//# countdown|Countdown|320|132|60|
function draw() {
  const c = cfg().countdown; background(gradient(["#ff7a4a", "#ec3468"])); tap(0, 0, 320, 132, () => app("countdown"))
  if (!c) { icon("calendar", 18, 18, 24, { color: "white" }); text("Click to count down to a birthday, a trip or the holidays", 18, 54, { size: 14, weight: "semibold", color: "white", width: 284, height: 60, wrap: true }); return }
  const p = c.date.split("-").map(Number), d = new Date(p[0], p[1] - 1, p[2]), t = now(), n = Math.round((d - new Date(t.getFullYear(), t.getMonth(), t.getDate())) / 864e5), soft = alpha("white", .84)
  text(c.title, 18, 16, { size: 15, weight: "semibold", color: "white", width: 190 }); text(format(d, "d MMM"), 302, 17, { size: 13, color: soft, align: "right" })
  if (!n) { text("Today", 17, 54, { size: 46, weight: "bold", color: "white" }); return }
  const s = String(Math.abs(n)); text(s, 16, 50, { size: 56, weight: "bold", color: "white" }); text(n > 0 ? n === 1 ? "day" : "days" : n === -1 ? "day ago" : "days ago", 24 + textWidth(s, { size: 56, weight: "bold" }), 84, { size: 17, weight: "semibold", color: soft })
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
  const m = music(), s = "white"; background(gradient(["#983a9c", "#5b2370"]))
  rect(14, 12, 88, 88, { radius: 14, color: gradient(["#7a3ce0", "#ff5a96"], 45) }); for (const r of [12, 20, 28]) circle(58, 56, r, { stroke: alpha("white", .35), line: 1.2 }); icon("music", 47, 45, 22, { color: s })
  if (!m) { text("Nothing playing", 118, 34, { size: 16, weight: "semibold", color: s, width: 190 }); text("Start a song in any app", 118, 57, { size: 13, color: alpha("white", .7), width: 190 }); return }
  text(m.title, 118, 18, { size: 16, weight: "semibold", color: s, width: 190 }); text(m.artist, 118, 39, { size: 13, color: alpha("white", .7), width: 190 })
  const b = (n, x, y, z, f) => { icon(n, x, y, z, { color: s }); tap(x - 9, y - 9, z + 18, z + 18, f) }; b(m.playing ? "pause" : "play", 118, 68, 24, () => playPause()); b("next", 168, 68, 24, () => nextSong())
}
//# day|Today|340|150|30|
function draw() {
  const t = now(), D = new Date(t.getFullYear(), t.getMonth(), t.getDate()), d = (t - D) / 864e5, y = t.getFullYear()
  const l = [["Day", d, "#ff145a"], ["Week", ((t.getDay() + 6) % 7 + d) / 7, dark ? "#a0ff14" : "#6ec800"], ["Month", (t.getDate() - 1 + d) / new Date(y, t.getMonth() + 1, 0).getDate(), "#00d2f0"], ["Year", (t - new Date(y, 0, 1)) / (new Date(y + 1, 0, 1) - new Date(y, 0, 1)), "#b45af0"]]
  l.forEach(([n, v, c], i) => { ring(79, 75, 61 - i * 13, v, { line: 10.5, color: c }); const x = 166 + i % 2 * 80, yy = 28 + Math.floor(i / 2) * 52; text(n, x, yy, { size: 12.5, color: "secondary" }); text(Math.floor(v * 100) + "%", x, yy + 14, { size: 22, weight: "bold", color: c }) })
}
