widget({
  name: "Year in dots", size: "medium", refresh: 1800, category: "Time", author: "GlassDesk",
  about: "One dot for every day of the year. The days that have passed light up, and today glows."
})

function draw() {
  const t = now(), year = t.getFullYear()
  const start = new Date(year, 0, 1)
  const total = Math.round((new Date(year + 1, 0, 1) - start) / 864e5)
  const today = Math.floor((new Date(year, t.getMonth(), t.getDate(), 12) - start) / 864e5)

  text(year, 18, 13, { size: 15, weight: "semibold" })
  const left = total - today - 1
  text(left == 0 ? "Last day of the year" : `${left} ${left == 1 ? "day" : "days"} left`, width - 18, 14, { size: 13, color: "secondary", align: "right" })

  const across = 37, stepX = (width - 40) / (across - 1), stepY = 11.4
  for (let i = 0; i < total; i++) {
    const x = 20 + (i % across) * stepX, y = 47 + Math.floor(i / across) * stepY
    if (i == today) { circle(x, y, 5.4, { color: alpha("orange", 0.3) }); circle(x, y, 3.3, { color: "orange" }) }
    else circle(x, y, 2.6, { color: i < today ? "text" : "track" })
  }
}
