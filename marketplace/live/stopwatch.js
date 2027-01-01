widget({
  name: "Stopwatch", size: "medium", refresh: 60, category: "Productivity", author: "GlassDesk",
  about: "Start, stop and laps, with a hand that really runs. It keeps counting even if you restart your PC."
})

const two = n => String(n).padStart(2, "0")
const clock = ms => { const s = Math.floor(ms / 1000), h = Math.floor(s / 3600); return (h ? h + ":" + two(Math.floor(s / 60) % 60) : two(Math.floor(s / 60))) + ":" + two(s % 60) }
// every digit keeps its place, so the time doesn't shake
function digits(s, x, y, o) { const w = textWidth("0", o); for (const c of s) { const q = c >= "0" && c <= "9" ? w : textWidth(c, o) + 1; text(c, x + q / 2, y, { ...o, align: "center" }); x += q } return x }

function draw() {
  const s = store.get("watch", { from: 0, before: 0 }, { from: 0, before: 754300 }), running = s.from > 0, at = now().getTime(), ms = s.before + (running ? at - s.from : 0), laps = store.get("laps", [], [312000, 598000]); if (running) live(30)

  icon("clock", 20, 18, 17, { color: "orange" }); text("Stopwatch", 44, 17, { size: 14.5, weight: "semibold", color: "orange" })
  const end = digits(clock(ms), 18, 42, { size: ms >= 36e5 ? 42 : 54, weight: "light" }); digits("." + Math.floor(ms / 100) % 10, end + 1, ms >= 36e5 ? 61 : 72, { size: 21, weight: "light", color: "secondary" })
  button(running ? "Stop" : ms ? "Go on" : "Start", 20, 122, 104, 34, () => { store.set("watch", running ? { from: 0, before: ms } : { from: now().getTime(), before: s.before }); sound("tick") }, { color: running ? "red" : "green", icon: running ? "pause" : "play" })
  if (running) button("Lap", 134, 122, 84, 34, () => { store.set("laps", [...laps, ms].slice(-12)); sound("pop") }, { color: "blue" }); else if (ms > 0) button("Reset", 134, 122, 84, 34, () => { store.remove("watch"); store.remove("laps") }, { color: "gray" })

  // one round is one minute. The dots are your laps
  const x = 294, y = 85, r = 46, turn = ms % 60000 / 60000, a = turn * Math.PI * 2; ring(x, y, r, turn, { color: gradient(["#ffb340", "#ff7a00"]), line: 8 }); circle(x + Math.sin(a) * 42, y - Math.cos(a) * 42, 6 + (running ? Math.sin(live(30) * 6) * 0.8 : 0), { color: "white" })
  laps.forEach((l, i) => { const q = l % 60000 / 60000 * Math.PI * 2, px = x + Math.sin(q) * 56, py = y - Math.cos(q) * 56; circle(px, py, 3, { color: "blue" }); tip(px - 7, py - 7, 14, 14, `Lap ${i + 1}: ${clock(l - (laps[i - 1] ?? 0))}`) })
  const last = laps.length ? laps[laps.length - 1] - (laps[laps.length - 2] ?? 0) : 0; text(laps.length ? "Lap " + laps.length : running ? "Running" : ms ? "Paused" : "Ready", x, laps.length ? 69 : 77, { size: 12.5, weight: "semibold", color: "secondary", align: "center", swap: "state" }); if (laps.length) text(clock(last), x, 86, { size: 13, align: "center", swap: "lap" })
}
