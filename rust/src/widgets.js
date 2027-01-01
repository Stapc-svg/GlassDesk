//# clock|Clock|320|150|1|
function dial(t, cx, cy, r, sec) {
  const P = Math.PI, u = r / 60; circle(cx, cy, r, { color: "#101012" }); circle(cx, cy, r - .5, { stroke: alpha("white", .1) })
  for (let i = 0; i < 60; i++) if (i % 5) { const a = i * P / 30; circle(cx + Math.sin(a) * (r - 4 * u), cy - Math.cos(a) * (r - 4 * u), .8 * u, { color: alpha("white", .3) }) }
  for (let i = 1; i <= 12; i++) { const a = i * P / 6; text(i, cx + Math.sin(a) * (r - 13 * u), cy - Math.cos(a) * (r - 13 * u) - 7.5 * u, { size: 12 * u, weight: "semibold", align: "center", color: "white" }) }
  const hand = (a, back, len, w, c) => line(cx - Math.sin(a) * back * u, cy + Math.cos(a) * back * u, cx + Math.sin(a) * len * u, cy - Math.cos(a) * len * u, { line: w * u, color: c })
  // counted on and on, so a hand never runs back when it passes 12. The first time they come from an hour ago
  const now0 = Math.floor(t.getTime() / 1000) - t.getTimezoneOffset() * 60, s = sec ? animate("second", now0, { time: 170 }) : 0, m = sec ? animate("minutes", now0 / 60, { time: 170 }) : animate("minute", Math.floor(now0 / 60), { time: 900, from: Math.floor(now0 / 60) - 60 }), h = m / 60
  hand(h % 12 * P / 6, 0, 30, 4.6, "white"); hand(m % 60 * P / 30, 0, 48, 3.6, "white"); if (sec) hand(s % 60 * P / 30, 11, 50, 1.4, "orange"); circle(cx, cy, 3.2 * u, { color: sec ? "orange" : "white" }); circle(cx, cy, 1.2 * u, { color: "#101012" })
}
function draw() {
  const t = now(), c = cfg(), h24 = clock24(), time = format(t, h24 ? "HH:mm" : "h:mm")
  if (width < 200) { dial(t, 85, 78, 61, c.seconds); text(format(t, "ddd d").toUpperCase(), 85, 144, { size: 11.5, weight: "semibold", align: "center", color: "orange" }); return }
  if (height > 300) {
    text(format(t, "dddd").toUpperCase(), 20, 18, { size: 12.5, weight: "semibold", color: "orange", width: 180 }); text(format(t, "d MMMM"), 130, 18, { size: 12.5, color: "secondary", width: 180, align: "right" })
    dial(t, 165, 168, 118, c.seconds); text(time + (h24 ? "" : " " + format(t, "tt")), 165, 298, { size: 38, weight: "light", align: "center", swap: "time" }); return
  }
  if (c.look !== "glass") {
    dial(t, 78, 75, 60, c.seconds); text(format(t, "dddd").toUpperCase(), 160, 34, { size: 11.5, weight: "semibold", color: "orange", width: 150 }); text(time, 159, 45, { size: 42, weight: "light", width: 155, swap: "time" })
    text(format(t, "d MMMM") + (h24 ? "" : "  " + format(t, "tt")), 160, 100, { size: 13, color: "secondary", width: 150 }); return
  }
  // on glass: the time in big letters, over a photo or a drawn sky
  const h = t.getHours(), k = c.scene ? "white" : "text", low = c.scene === "sky" ? "white" : "text", soft = c.scene ? alpha("white", .88) : "secondary", o = { size: 60, weight: "light" }
  text(h < 5 ? "Good night" : h < 12 ? "Good morning" : h < 18 ? "Good afternoon" : "Good evening", 18, 14, { size: 13.5, weight: "semibold", color: soft })
  if (c.scene) text(time, 15.5, 33.5, { ...o, color: alpha("black", .24), swap: "shadow" }); text(time, 16, 32, { ...o, color: k, swap: "time" })
  const more = [c.seconds ? format(t, "ss") : "", h24 ? "" : format(t, "tt")].filter(x => x).join(" "); if (more) text(more, 24 + textWidth(time, o), 67, { size: 21, color: c.scene ? "white" : "accent" })
  const d = new Date(t.getFullYear(), t.getMonth(), t.getDate()); d.setDate(d.getDate() + 3 - (d.getDay() + 6) % 7); const one = new Date(d.getFullYear(), 0, 4), week = 1 + Math.round(((d - one) / 864e5 - 3 + (one.getDay() + 6) % 7) / 7)
  text(format(t, "dddd, d MMMM"), 18, 117, { size: 14.5, weight: "semibold", width: 210, color: low }); text(c.week.replace("{0}", week), 222, 119, { size: 12, width: 80, align: "right", color: c.scene === "sky" ? soft : "secondary" })
}
//# calendar|Calendar|320|356|60|
let off = 0, pick = null, turned = 0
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
  // the months lie next to each other, and the one you want slides in
  const go = n => { off += n; pick = null }, pos = animate("month", off, 460), month = k => new Date(t.getFullYear(), t.getMonth() + k, 1), first = month(off)
  text(format(first, "MMMM yyyy").toUpperCase(), 18, 17, { size: 13, weight: "semibold", color: "red", swap: "title" })
  button("‹", 246, 12, 26, 26, { color: "gray", textColor: "text", size: 16 }, () => go(-1)); button("›", 276, 12, 26, 26, { color: "gray", textColor: "text", size: 16 }, () => go(1))
  scroll(0, 44, 320, 220, by => { turned += by; if (Math.abs(turned) >= 1) { go(Math.sign(turned)); turned = 0 } })
  const cw = 284 / 7; letters(week).forEach((d, i) => text(d, 18 + cw * (i + .5), 50, { size: 11, weight: "semibold", align: "center", color: "secondary" }))
  const near = Math.abs(pos - off) < .002, low = near ? off : Math.floor(pos)
  group({ clip: [6, 66, 308, 198] }, () => { for (const k of near ? [off] : [low, low + 1]) group({ x: (k - pos) * 308 }, () => {
    const m = month(k), start = new Date(m.getFullYear(), m.getMonth(), 1 - (m.getDay() - week + 7) % 7)
    for (let i = 0; i < 42; i++) {
      const d = new Date(start.getFullYear(), start.getMonth(), start.getDate() + i), x = 18 + cw * (i % 7 + .5), y = 74 + Math.floor(i / 7) * 31, on = same(d, t), mine = d.getMonth() === m.getMonth(), chosen = pick && same(d, pick) && k === off
      if (chosen && near) { const [a, b] = animate("ring", [x, y + 9], { time: 280, style: "spring" }); circle(a, b, 15, { stroke: "red", line: 1.6 }) }
      if (hover(x - cw / 2, y - 6, cw, 31) && near && !on) circle(x, y + 9, 13.5, { color: alpha("text", .1) }); if (on) circle(x, y + 9, 13.5, { color: "red" }); const key = format(d, "yyyy-MM-dd"); if (ev.some(e => e.day === key)) circle(x, y + 24, 1.9, { color: on ? "white" : "blue" })
      text(d.getDate(), x, y, { size: 14, weight: on ? "bold" : "semibold", align: "center", color: on ? "white" : !mine ? alpha("text", .22) : d.getDay() % 6 ? "text" : "secondary" })
      if (near) tap(x - cw / 2, y - 6, cw, 31, () => { pick = chosen || on && !pick && !off ? null : d; if (!mine) off += d < m ? -1 : 1 })
    }
  }) })
  line(18, 266, 302, 266, { color: alpha("text", .14) })
  const day = Math.floor((new Date(t.getFullYear(), t.getMonth(), t.getDate()) - new Date(t.getFullYear(), 0, 1)) / 864e5 + 1.5), all = new Date(t.getFullYear(), 1, 29).getMonth() === 1 ? 366 : 365, away = d => Math.round((d - new Date(t.getFullYear(), t.getMonth(), t.getDate())) / 864e5)
  if (off || pick) tap(18, 8, 200, 30, () => { off = 0; pick = null })
  // the day you clicked: how far away it is, and what happens then
  if (pick) {
    const n = away(pick), l = ev.filter(e => e.day === format(pick, "yyyy-MM-dd")); text(format(pick, "dddd, d MMMM"), 18, 278, { size: 14, weight: "semibold", width: 284, swap: "day" }); text(n === 0 ? "Today" : n === 1 ? "Tomorrow" : n === -1 ? "Yesterday" : n > 0 ? "In " + n + " days" : -n + " days ago", 18, 297, { size: 12, color: "red", swap: "away" })
    if (l.length) { rect(18, 317, 3.5, 24, { radius: 1.7, color: "blue" }); text((l[0].time ? l[0].time + "  " : "") + l[0].title + (l.length > 1 ? "  +" + (l.length - 1) : ""), 30, 320, { size: 13, weight: "semibold", width: 270 }) } else text("Nothing planned", 18, 319, { size: 12.5, color: "secondary" }); return
  }
  if (ev.length) { ev.slice(0, 2).forEach((e, i) => { const y = 280 + i * 30, d = new Date(e.day + "T00:00"), n = away(d); rect(18, y, 3.5, 24, { radius: 1.7, color: i ? "purple" : "blue" }); text(e.title, 30, y + 2, { size: 13.5, weight: "semibold", width: 170 }); text((n === 0 ? "Today" : n === 1 ? "Tomorrow" : format(d, "ddd d MMM")) + (e.time ? "  " + e.time : ""), 302, y + 4, { size: 12, color: "secondary", align: "right" }) }); return }
  text(format(t, "dddd, d MMMM"), 18, 282, { size: 14, weight: "semibold" }); text("Day " + day + " of " + all, 18, 303, { size: 12, color: "secondary" }); bar(18, 326, 284, animate("year", day / all, { from: 0, time: 900 }), { height: 5, color: "red" })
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
    const hot = animate("hot" + j, hover(cx - cw / 2, y, cw, 96) ? 1 : 0, { time: 220, style: "spring" }); ring(cx, y + 28, 28 + hot * 2.5, f, { line: 5.5 + hot, color: k }); icon(i, cx - 10.5, y + 17.5, 21)
    text(v, cx - cw / 2, y + 62, { size: 14, weight: "semibold", align: "center", width: cw }); text(n, cx - cw / 2, y + 80, { size: 10.5, align: "center", width: cw, color: "secondary" })
  })
}
//# weather|Weather|320|322|60|
const heat = c => c < 0 ? "#6ec8ff" : c < 10 ? "#64d6e6" : c < 16 ? "#7adca0" : c < 22 ? "#d4dc5a" : c < 28 ? "#ffbe3c" : "#ff703c"
const say = c => c === 0 ? "Clear" : c === 1 ? "Mostly clear" : c === 2 ? "Partly cloudy" : c === 45 || c === 48 ? "Fog" : c >= 95 ? "Thunderstorm" : c === 85 || c === 86 ? "Snow showers" : c >= 80 ? c === 82 ? "Heavy showers" : "Showers" : c >= 71 && c <= 77 ? c === 75 ? "Heavy snow" : "Snow" : c === 65 || c === 67 ? "Heavy rain" : c >= 61 ? "Rain" : c >= 51 ? "Drizzle" : "Cloudy"
// the hour you clicked, and until when it stays
let sel = null, until = 0
const rnd = i => { const s = Math.sin(i * 127.1) * 43758.5; return s - Math.floor(s) }
// the weather comes to life while the mouse is on it: it takes nothing when nobody looks
function life(c, day, x, y, h, W) {
  const a = animate("life", hover(0, 0, width, height) ? 1 : 0, 700); if (a < .01) return
  const t = live(30), wet = c >= 51 && c < 71 || c >= 80 && c < 85 || c >= 95, snow = c >= 71 && c <= 77 || c === 85 || c === 86
  group({ clip: [0, 0, width, h, 22], alpha: a }, () => {
    if (wet) for (let i = 0; i < 34; i++) { const v = .75 + rnd(i) * .5, p = (rnd(i + 50) + t * v * 1.1) % 1, q = (rnd(i + 99) * (width + 30) - p * 16), o = .16 + rnd(i + 7) * .3; line(q, p * (h + 16) - 14, q - 2.6, p * (h + 16) - 2, { color: alpha(W, o), line: 1.3 }) }
    if (c >= 95 && t % 4.3 < .09) rect(0, 0, width, h, { color: alpha("white", .28) })
    if (snow) for (let i = 0; i < 30; i++) { const p = (rnd(i) + t * (.07 + rnd(i + 9) * .07)) % 1; circle(rnd(i + 31) * width + Math.sin(t * .9 + i) * 7, p * (h + 10) - 5, .9 + rnd(i + 3) * 1.3, { color: alpha(W, .3 + rnd(i + 5) * .4) }) }
    if (c === 45 || c === 48) for (let i = 0; i < 5; i++) { const w = 110 + rnd(i) * 120, q = (rnd(i + 4) * (width + w) + t * (6 + i * 3)) % (width + w) - w; rect(q, 14 + i * h / 5, w, 7, { radius: 3.5, color: alpha(W, .1) }) }
    if ((c === 2 || c === 3 || wet) && !snow) for (let i = 0; i < 3; i++) { const z = .55 + rnd(i + 2) * .4, w = 120 * z, q = (rnd(i + 8) * (width + w) + t * (5 + i * 3)) % (width + w) - w; group({ x: q, y: 4 + i * 16, scale: z, alpha: .11 }, () => { for (const [a, b, r] of [[24, 30, 15], [48, 20, 21], [76, 26, 17], [97, 33, 11]]) circle(a, b, r, { color: W }); rect(12, 28, 96, 16, { radius: 8, color: W }) }) }
    if (c <= 1 && day) for (let i = 0; i < 12; i++) { const k = i * Math.PI / 6 + t * .16, r = 19 + (i % 2) * 2, e = r + 5 + 2.5 * Math.sin(t * 1.7 + i); line(x + Math.cos(k) * r, y + Math.sin(k) * r, x + Math.cos(k) * e, y + Math.sin(k) * e, { color: alpha("#ffd25a", .75), line: 2 }) }
    if (c <= 2 && !day) for (let i = 0; i < 26; i++) circle(rnd(i) * width, rnd(i + 40) * h, .6 + rnd(i + 9) * .8, { color: alpha(W, .2 + .5 * Math.abs(Math.sin(t * (.6 + rnd(i + 2)) + i))) })
  })
}
// the next hours: pull them, turn the wheel, or click one
function hours(w, x, y, wide, cw, row, soft, W, pill) {
  scrollArea(x, y, wide, row, { width: w.hours.length * cw, radius: 10 }, () => {
    const p = animate("pill", sel === null ? 0 : sel * cw, { time: 340 }), o = animate("pill on", sel === null ? pill ? 1 : 0 : 1, 240); if (o > .01) rect(p + 2, 0, cw - 4, row, { radius: 12, color: alpha(pill || W, .17 * o) })
    w.hours.forEach((h, i) => {
      const q = i * cw; if (hover(q, 0, cw, row) && sel !== i) rect(q + 2, 0, cw - 4, row, { radius: 12, color: alpha(W, .07) })
      text(clock24() ? pill ? String(h.h).padStart(2, "0") + ":00" : h.h : (h.h % 12 || 12) + (h.h < 12 ? " AM" : " PM"), q, 5, { size: 11, weight: pill ? "regular" : "semibold", color: soft, width: cw, align: "center" }); weatherIcon(q + cw / 2 - 12, 21, 24, h.code, h.day); text(Math.round(h.temp) + "°", q, 47, { size: 13, weight: "semibold", color: W, width: cw, align: "center" })
      tap(q, 0, cw, row, () => { sel = sel === i ? null : i; until = now().getTime() + 60000 })
    })
  })
}
// on glass: the sky fills the top, then how it feels, the sun's way and the next hours
function glass(w, cur) {
  const S = cfg().scene, k = S ? "white" : "text", soft = S ? alpha("white", .88) : "secondary", r = Math.round, big = { size: 52, weight: "light" }, T = r(animate("temp", cur.temp, 700)) + "°"
  life(cur.code, cur.day, 48, 72, 112, k)
  text(w.city, 18, 15, { size: 14.5, weight: "semibold", color: k, width: 180 }); text(`H ${r(w.high)}°  L ${r(w.low)}°`, 182, 16, { size: 12, color: soft, width: 120, align: "right" })
  weatherIcon(18, 42, 60, cur.code, cur.day, { swap: "sky" }); text(T, 88, 39, { ...big, color: k }); const x = 96 + textWidth(T, big); text(sel === null ? w.text : say(cur.code), x, 53, { size: 14, weight: "semibold", color: k, width: 306 - x, swap: "words" }); text(sel === null ? "Feels " + r(w.feels) + "°" : format(new Date(2026, 0, 1, cur.h), clock24() ? "HH:mm" : "h tt"), x, 73, { size: 12, color: soft, swap: "more" })
  ;[["Humidity", r(w.humidity) + "%"], ["Wind", r(w.wind) + (w.f ? " mph" : " km/h")], ["Rain", w.rain === null ? "—" : r(w.rain) + "%"]].forEach(([n, v], i) => { const q = 18 + i * 97.3; rect(q, 116, 89.3, 44, { radius: 12, color: alpha("text", dark ? .09 : .08), stroke: alpha("text", .09) }); text(n, q, 122, { size: 10.5, color: "secondary", width: 89.3, align: "center" }); text(v, q, 137, { size: 13.5, weight: "semibold", width: 89.3, align: "center" }) })
  const m = s => { const p = (s || "").split(":"); return p.length > 1 ? +p[0] * 60 + +p[1] : null }, a = m(w.rise), b = m(w.set), t = now()
  if (a !== null && b > a) {
    // by day the sun goes over the arc, and at night the moon. Another hour lets them go there
    const first = w.hours[0] ? w.hours[0].h : t.getHours() + 1, here = t.getHours() * 60 + t.getMinutes(), goal = sel === null ? here : ((first < t.getHours() ? first + 24 : first) + sel) * 60, n = animate("sun", goal, 1300), q = (n % 1440 + 1440) % 1440, up = q >= a && q <= b, night = 1440 - (b - a), f = up ? (q - a) / (b - a) : ((q - b + 1440) % 1440) / night
    const P = Math.PI, at = v => [160 - Math.cos(v * P) * 82, 224 - Math.sin(v * P) * 46], s = at(f), sun = animate("sun or moon", up ? 1 : 0, 500), ink = mix("#b9c6ff", "#ffc45a", sun)
    text(up ? "Sunrise" : "Sunset", 18, 192, { size: 10.5, color: "secondary", swap: "l" }); text(up ? w.rise : w.set, 18, 206, { size: 12.5, weight: "semibold", swap: "lt" }); text(up ? "Sunset" : "Sunrise", 302, 192, { size: 10.5, color: "secondary", align: "right", swap: "r" }); text(up ? w.set : w.rise, 302, 206, { size: 12.5, weight: "semibold", align: "right", swap: "rt" })
    for (let i = 0; i < 24; i += 2) shape([at(i / 24), at((i + 1) / 24)], { color: alpha("text", .22), line: 1.6 }); if (f > .02) shape([...Array(25)].map((_, i) => at(f * i / 24)), { color: ink, line: 2.4 }); circle(s[0], s[1], 11, { color: alpha(ink, .3) }); circle(s[0], s[1], 5, { color: mix("#e6ebff", "#ffd26e", sun) })
  }
  line(18, 236, 302, 236, { color: alpha("text", .12) }); hours(w, 14, 243, 292, 56.8, 68, "secondary", "text", "accent"); tap(18, 12, 180, 24, () => app("city"))
}
function draw() {
  const w = cfg().forecast
  if (!w) {
    const k = cfg().same ? "text" : "white"; if (!cfg().same) background(gradient(["#1e68ce", "#60acf4"])); weatherIcon(18, 18, 44, 1, true)
    text("Weather", 18, 74, { size: 20, weight: "bold", color: k }); text(cfg().weatherError || (cfg().city ? "Loading…" : "Choose your city to see the weather here."), 18, 102, { size: 14, color: alpha(k, .85), width: 284, wrap: true, height: 60 })
    button("Choose a city", 18, 262, 140, 40, { style: "filled", color: cfg().same ? "blue" : "white", textColor: cfg().same ? "white" : "#1e68ce", size: 14 }, () => app("city")); return
  }
  if (sel !== null && (now().getTime() > until || !w.hours[sel])) sel = null
  const cur = sel === null ? w : w.hours[sel]; if (cfg().look === "glass" && height > 200) return glass(w, cur)
  const c = cur.code, day = cur.day, snow = c >= 71 && c <= 77 || c === 85 || c === 86, wet = c >= 51 && !snow
  if (!cfg().same) background(animate("sky", gradient(c >= 95 ? ["#262c3e", "#545c76"] : !day ? c >= 3 ? ["#1c2236", "#464e68"] : ["#0a1230", "#343e70"] : wet ? ["#3e5474", "#708aa8"] : snow ? ["#688ab2", "#a0bad4"] : c >= 3 ? ["#4e6c96", "#809ec2"] : ["#1e68ce", "#60acf4"]), 900))
  const W = cfg().same ? "text" : "white", soft = cfg().same ? "secondary" : alpha("white", .78), T = (s, x, y, size, weight, color, width, align, swap) => text(s, x, y, { size, weight, color, width, align, swap }), r = Math.round, temp = r(animate("temp", cur.temp, 700)) + "°", words = sel === null ? w.text : say(c), top = `H ${r(w.high)}°  L ${r(w.low)}°`
  if (width < 200) { life(c, day, 31, 105, 170, W); T(w.city, 18, 15, 14, "semibold", W, 136); T(temp, 17, 30, 44, "light", W, 120); weatherIcon(18, 92, 26, c, day, { swap: "sky" }); T(words, 18, 121, 12.5, "semibold", W, 140, "left", "words"); T(top, 18, 138, 12, "regular", W, 140); tap(0, 0, 170, 170, () => app("city")); return }
  life(c, day, width - 30.5, 26.5, 94, W)
  T(w.city, 18, 16, 15, "semibold", W, 175); T(temp, 17, 31, 46, "light", W, 150); weatherIcon(width - 43, 14, 25, c, day, { swap: "sky" })
  T(words, width - 188, 45, 13, "semibold", W, 170, "right", "words"); T(sel === null ? top : format(new Date(2026, 0, 1, cur.h), clock24() ? "HH:mm" : "h tt"), width - 188, 63, 12.5, "regular", W, 170, "right", "more")
  const cols = width > 340 ? 6 : 5; hours(w, 14, 97, width - 28, (width - 28) / cols, 68, soft, W); tap(18, 12, 180, 24, () => app("city")); if (height < 200) return
  const lo = Math.min(...w.days.map(d => d.low)), hi = Math.max(...w.days.map(d => d.high)), rh = 27, cel = v => w.f ? (v - 32) / 1.8 : v
  w.days.slice(0, 5).forEach((d, i) => {
    const y = 174 + i * rh, m = y + rh / 2; line(18, y, 302, y, { color: alpha(W, .18) })
    T(i ? d.name : "Today", 18, m - 8.5, 13, "semibold", W, 64); weatherIcon(88, m - 11, 22, d.code, true); T(r(d.low) + "°", 116, m - 8.5, 13, "regular", soft, 32, "right"); T(r(d.high) + "°", 270, m - 8.5, 13, "semibold", W, 32, "right")
    const a = (d.low - lo) / Math.max(1, hi - lo), b = (d.high - lo) / Math.max(1, hi - lo), [x0, x1] = animate("day" + i, [a, b], { from: [a, a], time: 700 + i * 90 }); rect(160, m - 2.5, 102, 5, { radius: 2.5, color: alpha("black", .24) }); rect(160 + 102 * x0, m - 2.5, Math.max(5, 102 * (x1 - x0)), 5, { radius: 2.5, color: gradient([heat(cel(d.low)), heat(cel(d.high))], 0) })
    if (!i) { const q = 160 + 102 * Math.max(0, Math.min(1, (animate("dot", cur.temp, 700) - lo) / Math.max(1, hi - lo))); circle(q, m, 4.4, { color: "white" }); circle(q, m, 4.4, { stroke: alpha("black", .25), line: .8 }) }
  })
}
//# todo|To-do|320|212|60|
function draw() {
  const l = cfg().todo.split("\n").filter(s => s.trim()).map(s => { const m = s.match(/^\[([ xX])\] ?(.*)$/); return m ? { done: m[1] !== " ", t: m[2] } : { done: false, t: s } })
  const save = () => app("todo", l.map(i => (i.done ? "[x] " : "[ ] ") + i.t).join("\n"))
  const left = l.filter(i => !i.done).length; circle(31, 27, 13, { color: "blue" }); icon("list", 24.2, 20.2, 13.6, { color: "white" }); text("To-do", 52, 17, { size: 15, weight: "semibold", color: "blue" }); text(left, 268, 11, { size: 24, weight: "bold", align: "right", swap: "left" })
  tap(18, 8, 200, 36, () => app("edit", "todo")); button("", 277, 14, 26, 26, { icon: "plus", color: "blue", size: 11 }, () => ask("What do you want to do?", "", w => { if (w.trim()) { l.unshift({ done: false, t: w.trim().replace(/\n/g, " ") }); save() } }))
  if (!l.length) return text("Click + to add your first one.", 18, 58, { size: 14, color: "secondary" })
  scrollArea(0, 48, 320, 152, { height: l.length * 29 + 2 }, () => l.forEach((i, k) => {
    const y = k * 29, key = i.t + "|" + l.slice(0, k).filter(q => q.t === i.t).length, v = animate("done " + key, i.done ? 1 : 0, 380), at = animate("row " + key, y, 320), flip = () => { i.done = !i.done; save(); if (i.done && !l.some(q => !q.done)) confetti(27, 62 + at) }
    if (k) line(48, y, 302, y, { color: alpha("text", .12) }); const hot = animate("over " + key, hover(18, y, 284, 29) ? 1 : 0, 160); if (hot > .01) rect(12, at + 1.5, 296, 26, { radius: 8, color: alpha("text", .06 * hot) })
    text(i.t, 48, at + 6, { size: 14, width: 250, color: mix("text", "secondary", v) }); if (v > .01) line(48, at + 15.5, 48 + Math.min(250, textWidth(i.t, { size: 14 })) * v, at + 15.5, { color: "secondary" })
    tap(18, y, 284, 29, flip); check(18, at + 5.5, i.done, flip, { size: 18, color: "blue", ring: "blue" })
  }))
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
  if (n > 0 && hover(0, 0, 320, 132)) { live(2); const q = Math.max(0, Math.floor((d - t) / 1000)), two = v => String(v).padStart(2, "0"); text(Math.floor(q / 86400) + " days", 302, 88, { size: 13, color: soft, align: "right", swap: "d" }); text(two(Math.floor(q / 3600) % 24) + ":" + two(Math.floor(q / 60) % 60) + ":" + two(q % 60), 302, 104, { size: 14, weight: "semibold", color: W, align: "right" }) }
  const s = String(Math.abs(n)); text(s, 16, 50, { size: 56, weight: "bold", color: cfg().same ? "orange" : W, swap: "n" }); text(n > 0 ? n === 1 ? "day" : "days" : n === -1 ? "day ago" : "days ago", 24 + textWidth(s, { size: 56, weight: "bold" }), 84, { size: 17, weight: "semibold", color: soft })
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
  if (on) { left -= (t - at) / 1000; if (left <= 0) { if (!brk) { done[1]++; store.set("done", done); confetti(247, 75) } app("bell", brk ? "The break is over" : "Time for a break"); brk = !brk; left = total(); on = brk } } at = t
  const k = brk ? "green" : "orange", s = Math.max(0, Math.ceil(left)), flip = () => { on = !on; at = now().getTime() }
  const c0 = animate("color", k, 500), hot = animate("hot", hover(192, 20, 110, 110) ? 1 : 0, 180); if (hot > .01) circle(247, 75, 42, { color: alpha(c0, .14 * hot) }); ring(247, 75, 55, animate("way", 1 - left / total(), on ? { time: 1000, style: "linear" } : 500), { line: 8, color: c0 }); icon(on ? "pause" : "play", 230 + (on ? 0 : 2), 58, 34, { color: c0, swap: "play" }); tap(192, 20, 110, 110, flip)
  text(brk ? "Break" : "Focus", 18, 16, { size: 15, weight: "semibold", color: c0, swap: "what" }); text(Math.floor(s / 60) + ":" + String(s % 60).padStart(2, "0"), 16, 42, { size: 50, weight: "light" })
  text(on || done[1] ? done[1] + (done[1] === 1 ? " session today" : " sessions today") : "Click to start", 18, 117, { size: 12.5, color: "secondary" }); tap(18, 10, 170, 100, flip)
  if (!on && s < total()) button("Reset", 126, 112, 58, 24, { size: 11.5, color: "gray", textColor: "secondary" }, () => { brk = false; left = c.focusMin * 60 })
}
//# music|Music|326|112|1|music
function draw() {
  const m = music(), s = cfg().same ? "text" : "white"; if (!cfg().same) background(gradient(["#983a9c", "#5b2370"]))
  if (cfg().cover) picture("cover", 14, 12, 88, 88, { radius: 14 }); else { rect(14, 12, 88, 88, { radius: 14, color: gradient(["#7a3ce0", "#ff5a96"], 45) }); for (const r of [12, 20, 28]) circle(58, 56, r, { stroke: alpha("white", .35), line: 1.2 }); icon("music", 47, 45, 22, { color: "white" }) }
  if (!m) { text("Nothing playing", 118, 34, { size: 16, weight: "semibold", color: s, width: 190 }); text("Start a song in any app", 118, 57, { size: 13, color: alpha(s, .7), width: 190 }); return }
  text(m.title, 118, 18, { size: 16, weight: "semibold", color: s, width: 190, swap: "title" }); text(m.artist, 118, 39, { size: 13, color: alpha(s, .7), width: 190, swap: "artist" })
  const beat = animate("beat", m.playing ? 1 : 0, 500), q = m.playing ? live(9) : 0; for (let i = 0; i < 4; i++) { const h = 3 + beat * (4 + 12 * Math.abs(Math.sin(q * (2.6 + i * .7) + i * 1.9) * Math.cos(q * 1.3 + i))); rect(284 + i * 6, 88 - h, 3.5, h, { radius: 1.75, color: alpha(s, .35 + .5 * beat) }) }
  const b = (n, x, y, z, f) => { const p = [x - 9, y - 9, z + 18, z + 18], hot = animate("hot" + x, hover(...p) ? 1 : 0, 160); if (hot > .01) circle(x + z / 2, y + z / 2, z / 2 + 8, { color: alpha(s, .14 * hot) }); icon(n, x, y, z, { color: s, swap: "b" + x }); tap(...p, f) }; b(m.playing ? "pause" : "play", 118, 68, 24, () => playPause()); b("next", 168, 68, 24, () => nextSong())
}
//# day|Today|340|150|30|
function draw() {
  const t = now(), D = new Date(t.getFullYear(), t.getMonth(), t.getDate()), d = (t - D) / 864e5, y = t.getFullYear()
  const l = [["Day", d, "#ff145a"], ["Week", ((t.getDay() + 6) % 7 + d) / 7, dark ? "#a0ff14" : "#6ec800"], ["Month", (t.getDate() - 1 + d) / new Date(y, t.getMonth() + 1, 0).getDate(), "#00d2f0"], ["Year", (t - new Date(y, 0, 1)) / (new Date(y + 1, 0, 1) - new Date(y, 0, 1)), "#b45af0"]]
  const rest = store.get("left", false), f = animate("left", rest ? 1 : 0, 600)
  l.forEach(([n, v, c], i) => { const x = 166 + i % 2 * 80, yy = 28 + Math.floor(i / 2) * 52, w = animate("ring" + i, v, { from: 0, time: 800 + i * 150 }), u = w + (1 - 2 * w) * f; ring(79, 75, 61 - i * 13, u, { line: 10.5, color: c }); text(n, x, yy, { size: 12.5, color: "secondary" }); text(Math.floor(u * 100 + 1e-6) + "%", x, yy + 14, { size: 22, weight: "bold", color: c }) })
  text(rest ? "Left" : "Passed", 166, 128, { size: 11.5, color: "secondary", swap: "what" }); tap(0, 0, 340, 150, () => store.set("left", !rest))
}
//# photos|Photos|320|240|2|
function draw() {
  const p = cfg().photo
  if (!p) { icon("photo", 142, 70, 36, { color: "purple" }); text("Your photos", 160, 118, { size: 16, weight: "semibold", align: "center" }); text("Click to choose a folder", 160, 142, { size: 13, color: "secondary", align: "center" }); tap(0, 0, 320, 240, () => app("photofolder")); return }
  background("black"); picture("photo", 0, 0, 320, 240, { radius: 24 }); tap(0, 0, 320, 240, () => app("nextphoto"))
  const hot = animate("hot", hover(0, 0, 320, 240) ? 1 : 0, 220); if (hot > .01) { circle(288, 208, 17, { color: alpha("black", .42 * hot) }); icon("next", 280.5, 200.5, 15, { color: alpha("white", hot) }) }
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
  ;[["Stars", stars, "yellow"], ["Followers", fans, "blue"], ["Repos", many, "green"]].forEach(([t, v, c], i) => { text(n(Math.round(animate("n" + i, v, { from: 0, time: 1100 }))), 18 + i * 98, 44, { size: 26, weight: "bold" }); text(t, 18 + i * 98, 77, { size: 12, color: c, weight: "semibold" }) })
  const D = new Date(now().getFullYear(), now().getMonth(), now().getDate()).getTime(), days = Array(14).fill(0); for (const e of ev || []) { const d = 13 - Math.floor((D + 864e5 - 1 - new Date(e.created_at).getTime()) / 864e5); if (d >= 0 && d < 14) days[d]++ }
  const top = Math.max(4, ...days); days.forEach((v, i) => { const h = animate("bar" + i, 6 + 50 * v / top, { from: 0, time: 450 + i * 45 }); rect(18 + i * 20.5, 164 - h, 15, h, { radius: 4, color: v ? alpha("green", .45 + .55 * v / top) : "track" }) }); text("Last 14 days", 18, 172, { size: 11, color: "secondary" })
}
//# quick|Quick settings|320|206|2|
const held = {}
function draw() {
  const s = cfg().sys || {}, b = [["Wi-Fi", "wifi", s.wifi, "wifi"], ["Bluetooth", "bt", s.bt, "bt"], ["Dark", "moon", s.dark, "dark"], ["Mute", "speaker", s.mute, "mute"]]
  b.forEach(([t, ic, on, k], i) => {
    const x = 47 + i * 75.5, no = on === null || on === undefined, v = animate("on" + i, on ? 1 : 0, 260), hot = animate("hot" + i, !no && hover(x - 30, 14, 60, 80) ? 1 : 0, { time: 200, style: "spring" }); circle(x, 44, 25 + hot * 1.5, { color: mix("track", "blue", v) }); icon(ic, x - 11, 33, 22, { color: no ? "gray" : mix("text", "white", v) }); text(t, x, 76, { size: 12, align: "center", color: no ? "secondary" : "text" }); if (!no) tap(x - 30, 14, 60, 80, () => app("sys", k + ":"))
  })
  const line2 = (y, ic, v, k) => {
    icon(ic, 18, y, 20, { color: v === null || v === undefined ? "gray" : "text" }); if (v === null || v === undefined) { text(k === "vol" ? "No speakers" : "This screen can't change it", 50, y + 2, { size: 12.5, color: "secondary" }); return }
    // while you pull it, the slider is ahead of Windows
    const h = held[k], shown = h && (h.on || now() - h.t < 1500) ? h.v : v; slider(57, y + 3, 192, shown, (q, done) => { const n = Math.round(q * 100), old = held[k]; held[k] = { v: q, on: !done, t: now(), n: old && !done && Math.abs(old.n - n) < (k === "vol" ? 2 : 6) ? old.n : n }; if (done || !old || old.n !== held[k].n) app("sys", k + ":" + n) }, { height: 14, color: "blue", knob: 9.5 }); text(Math.round(shown * 100) + "%", 302, y + 2, { size: 12.5, align: "right", color: "secondary" })
  }
  line2(112, "speaker", s.vol, "vol"); line2(156, "sun", s.bright, "bright")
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
let done = null
function draw() {
  const l = cfg().clips || []; icon("note", 18, 15, 17, { color: "orange" }); text("Clipboard", 42, 14, { size: 14, weight: "semibold", color: "orange" })
  if (!l.length) { text("Copy something, and it shows up here. GlassDesk never saves it.", 18, 50, { size: 13, color: "secondary", width: 284, wrap: true }); return }
  l.slice(0, 5).forEach((t, i) => { const y = 42 + i * 36, hot = animate("hot" + i, hover(14, y, 292, 31) ? 1 : 0, 150), ok = done && done[0] === t && now() - done[1] < 1300; if (ok) live(5); rect(14, y, 292, 31, { radius: 9, color: "track" }); if (hot > .01) rect(14, y, 292, 31, { radius: 9, color: alpha("text", .08 * hot) }); text(t, 26, y + 7, { size: 13, width: 240 }); const v = animate("ok" + i, ok ? 1 : 0, 220); if (v > .01) icon("check", 280, y + 8.5, 14, { color: alpha("green", v) }); tap(14, y, 292, 31, () => { done = [t, now()]; app("copy", i) }) })
}
