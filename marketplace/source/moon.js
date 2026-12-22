widget({
  name: "Moon", size: "small", refresh: 3600, category: "Weather", author: "GlassDesk",
  about: "Tonight's moon, how much of it is lit, and when the next full moon is."
})

const month = 29.530588853

function age(date) {
  const days = (date.getTime() - new Date("2000-01-06T18:14:00Z").getTime()) / 864e5
  return (days % month + month) % month
}

function draw() {
  background(gradient(["#0b1026", "#2b3264"]))
  for (let i = 0; i < 26; i++) {
    circle((i * 67 + 13) % 170, (i * 41 + 7) % 170, i % 5 == 0 ? 1.1 : 0.6, { color: alpha("white", 0.25 + (i % 4) * 0.13) })
  }

  const a = age(now()), phase = a / month
  const lit = (1 - Math.cos(phase * 2 * Math.PI)) / 2
  const x = 85, y = 62, r = 38

  circle(x, y, r, { color: "#1d2245" })
  // the lit part: half a circle on one side, and a curve that moves across for the rest
  const points = [], side = phase < 0.5 ? 1 : -1
  for (let i = 0; i <= 40; i++) { const t = Math.PI * i / 40; points.push([x + side * Math.sin(t) * r, y - Math.cos(t) * r]) }
  for (let i = 40; i >= 0; i--) { const t = Math.PI * i / 40; points.push([x + side * Math.sin(t) * r * Math.cos(phase * 2 * Math.PI), y - Math.cos(t) * r]) }
  if (lit > 0.01) shape(points, { fill: gradient(["#fffdf2", "#d9d6c3"]), closed: true })
  const spots = [[-12, -10, 7], [9, -14, 4.5], [12, 6, 8], [-8, 14, 5], [2, 1, 3.5], [-20, 4, 3.5]]
  spots.forEach(([dx, dy, s]) => circle(x + dx, y + dy, s, { color: alpha("#8d8a78", 0.16) }))

  const names = ["New moon", "Waxing crescent", "First quarter", "Waxing gibbous", "Full moon", "Waning gibbous", "Last quarter", "Waning crescent"]
  text(names[Math.floor(phase * 8 + 0.5) % 8], x, 112, { size: 13.5, weight: "semibold", color: "white", align: "center" })
  const next = Math.round((month / 2 - a + month) % month)
  text(next == 0 ? "Full moon tonight" : `Full in ${next} ${next == 1 ? "day" : "days"}`, x, 131, { size: 11.5, color: alpha("white", 0.7), align: "center" })
}
