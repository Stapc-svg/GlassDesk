// Blocks of the Studio that the app draws itself, written as code: only "Turn into code" uses these (see tocode.rs).

// A clock with hands
function clockface(b) {
  const t = now(), d = Math.min(b.w, b.h), x = b.x + b.w / 2, y = b.y + b.h / 2, r = d / 2, c = ink(b.color)
  const hand = (turn, from, to, wide, color) => {
    const a = turn * Math.PI * 2, s = Math.sin(a) * r, o = Math.cos(a) * r
    line(x + s * from, y - o * from, x + s * to, y - o * to, { color, line: Math.max(1, d * wide) })
  }
  circle(x, y, r, { color: alpha("white", dark ? 0.16 : 0.35), stroke: alpha("text", 0.25), line: Math.max(1, d * 0.012) })
  for (let i = 0; i < 12; i++) hand(i / 12, i % 3 ? 0.8 : 0.74, 0.88, i % 3 ? 0.018 : 0.03, alpha(c, i % 3 ? 0.47 : 0.86))
  const minutes = t.getMinutes() + t.getSeconds() / 60
  hand((t.getHours() % 12 + minutes / 60) / 12, -0.12, 0.5, 0.05, c)
  hand(minutes / 60, -0.12, 0.72, 0.035, c)
  if (b.seconds) hand(t.getSeconds() / 60, -0.12, 0.8, 0.016, "accent")
  circle(x, y, d * 0.035, { color: b.seconds ? "accent" : c })
}
// A ring with a number in it
function gauge(b) {
  const v = animate(b.id, amount(b.source), 700), d = Math.min(b.w, b.h), x = b.x + b.w / 2, y = b.y + b.h / 2
  const named = b.text && d > 60, big = d * (named ? 0.22 : 0.26)
  ring(x, y, d / 2, v, { color: ink(b.color), track: alpha("text", 0.17), line: Math.min(b.line, d / 2.2) })
  text(Math.round(v * 100) + "%", x, y - big * (named ? 0.88 : 0.6), { size: big, weight: "bold", align: "center" })
  if (named) text(b.text, x, y + big * 0.2, { size: d * 0.11, color: "secondary", align: "center" })
}
// A bar with a word and a number over it
function meter(b) {
  const v = animate(b.id, amount(b.source), 700), line = Math.min(b.line, b.h), named = b.text && b.h >= line + 12
  if (named) {
    const size = Math.min((b.h - line - 3) * 0.85, 14), y = b.y + (b.h - line - 3 - size * 1.21) / 2
    text(b.text, b.x + size * 0.16, y, { size, width: b.w - 50 })
    text(Math.round(v * 100) + "%", b.x + b.w - size * 0.14, y, { size, color: "secondary", align: "right" })
  }
  bar(b.x, named ? b.y + b.h - line : b.y + (b.h - line) / 2, b.w, v, { height: line, color: ink(b.color), track: alpha("text", 0.17) })
}
// How long it still takes until a day
function countdown(b) {
  const day = new Date(b.until), left = (day - now()) / 1000, days = Math.round((new Date(day).setHours(0, 0, 0, 0) - now().setHours(0, 0, 0, 0)) / 864e5)
  let [n, unit] = left <= 0 ? days ? [-days, "day"] : ["Today", ""] : left >= 86400 ? [days, "day"] : left >= 3600 ? [Math.floor(left / 3600), "hour"] : [Math.ceil(left / 60), "minute"]
  if (unit && n !== 1) unit += "s"
  if (left <= 0 && days) unit += " ago"
  const o = { size: b.size, weight: b.bold ? "bold" : "regular" }, small = Math.max(9, b.size * 0.38), foot = b.text ? Math.min(15, b.h * 0.3) : 0
  const w = textWidth(String(n), o), all = w + b.size * 0.3 + (unit ? textWidth(unit, { size: small }) : 0)
  const x = b.x + (b.align === "center" ? (b.w - all) / 2 : b.align === "right" ? b.w - all : 0) + b.size * 0.16, y = b.y + (b.h - foot) / 2
  text(n, x, y - b.size * 0.6, { ...o, color: ink(b.color), swap: b.id })
  text(unit, x + w + b.size * 0.2, y - small * 0.6 + (b.size - small) * 0.36, { size: small, color: "secondary" })
  if (b.text) text(b.text, b.x + foot * 0.13, b.y + b.h - foot, { size: foot * 0.82, color: "secondary", width: b.w - foot * 0.25, align: b.align })
}
// The weather where you are
function forecast(b) {
  const w = weather(), s = Math.min(b.h, b.size * 1.5); if (!w) return
  let x = b.x; if (b.shows !== "place") { weatherIcon(x, b.y + (b.h - s) / 2, s); x += s + 6 }
  const place = b.shows === "icon" ? "" : "  " + w.city
  text(Math.round(w.temp) + "°" + place, x + b.size * 0.16, b.y, { size: b.size, weight: b.bold ? "bold" : "regular", color: ink(b.color), width: b.x + b.w - x - b.size * 0.3, height: b.h, middle: true })
}
// What's playing. A click pauses it
function playing(b) {
  const m = music(), s = Math.min(b.h, 34), x = b.x + b.w - s, y = b.y + b.h / 2, width = b.w - s - 12
  text(m ? m.title : "Nothing playing", b.x + 2, b.y, { size: b.size, weight: "bold", color: ink(b.color), width, height: b.h * 0.55, middle: true })
  if (m) text(m.artist, b.x + 2, y, { size: b.size * 0.85, color: "secondary", width, height: b.h / 2, middle: true })
  circle(x + s / 2, y, s / 2, { color: alpha("white", dark ? 0.16 : 0.27) })
  icon(m?.playing ? "pause" : "play", x + s * 0.28, y - s * 0.22, s * 0.44, { swap: b.id })
  tap(b.x, b.y, b.w, b.h, () => playPause())
}
