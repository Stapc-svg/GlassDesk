widget({
  name: "World clock", size: "medium", refresh: 1, category: "Time", author: "GlassDesk",
  about: "Four cities at a glance. Bright faces for daytime, dark ones for the night. Click a clock to change its city."
})

const cities = ["New York", "London", "Paris", "Berlin", "Jerusalem", "Dubai", "Delhi", "Singapore", "Tokyo", "Sydney", "Los Angeles", "São Paulo"]

function face(city, x, y, r) {
  const t = timeIn(city)
  const h = t.getHours(), m = t.getMinutes(), s = t.getSeconds()
  const day = h >= 6 && h < 18
  const ink = day ? "#1c1c1e" : "#ffffff"

  circle(x, y, r, { color: day ? "#ffffff" : "#000000", stroke: alpha("gray", 0.35), line: 1 })
  for (let i = 1; i <= 12; i++) {
    const a = i * Math.PI / 6
    text(i, x + Math.sin(a) * r * 0.78, y - Math.cos(a) * r * 0.78 - 4.6, { size: 7.5, weight: "semibold", align: "center", color: ink })
  }
  const hand = (turn, length, w, color) => {
    const a = turn * Math.PI * 2
    line(x, y, x + Math.sin(a) * r * length, y - Math.cos(a) * r * length, { color, line: w })
  }
  hand((h % 12 + m / 60) / 12, 0.46, 2.6, ink)
  hand((m + s / 60) / 60, 0.7, 2, ink)
  hand(s / 60, 0.78, 0.9, "#ff9500")
  circle(x, y, 1.8, { color: "#ff9500" })

  const here = now()
  const hours = Math.round((t - here) / 36e5)
  const days = new Date(t.getFullYear(), t.getMonth(), t.getDate()) - new Date(here.getFullYear(), here.getMonth(), here.getDate())
  text(city, x, y + r + 9, { size: 11.5, weight: "semibold", align: "center" })
  text(days < 0 ? "Yesterday" : days > 0 ? "Tomorrow" : "Today", x, y + r + 25, { size: 10, color: "secondary", align: "center" })
  text(hours == 0 ? "Same time" : (hours > 0 ? "+" : "−") + Math.abs(hours) + (Math.abs(hours) == 1 ? " hour" : " hours"), x, y + r + 38, { size: 10, color: "secondary", align: "center" })
}

function draw() {
  const mine = store.get("cities", ["Los Angeles", "New York", "London", "Tokyo"])
  mine.forEach((city, i) => {
    const x = 51 + i * 86
    face(city, x, 58, 35)
    tap(x - 40, 14, 80, 145, () => {
      mine[i] = cities[(cities.indexOf(city) + 1) % cities.length]
      store.set("cities", mine)
    })
  })
}
