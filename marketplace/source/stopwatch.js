widget({
  name: "Stopwatch", size: "medium", refresh: 1, category: "Productivity", author: "GlassDesk",
  about: "Start, stop, reset. It keeps counting even if you restart your PC."
})

function draw() {
  const s = store.get("watch", { from: 0, before: 0 }, { from: 0, before: 754000 }), running = s.from > 0
  const total = Math.floor((s.before + (running ? Date.now() - s.from : 0)) / 1000)
  const two = n => String(n).padStart(2, "0")
  const h = Math.floor(total / 3600), m = Math.floor(total / 60) % 60

  icon("clock", 20, 18, 17, { color: "orange" })
  text("Stopwatch", 44, 17, { size: 14.5, weight: "semibold", color: "orange" })
  text(h > 0 ? `${h}:${two(m)}:${two(total % 60)}` : `${two(m)}:${two(total % 60)}`, 18, 42, { size: 56, weight: "light" })

  button(running ? "Stop" : "Start", 20, 122, 104, 34, () => store.set("watch", running ? { from: 0, before: Date.now() - s.from + s.before } : { from: Date.now(), before: s.before }), { color: running ? "red" : "green", icon: running ? "pause" : "play" })
  if (total > 0 && !running) button("Reset", 134, 122, 90, 34, () => store.remove("watch"), { color: "gray" })
  ring(294, 85, 46, (total % 60) / 60, { color: "orange", line: 8 })
  text(running ? "Running" : total > 0 ? "Paused" : "Ready", 294, 77, { size: 12.5, weight: "semibold", color: "secondary", align: "center" })
}
