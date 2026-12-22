widget({
  name: "Habits", size: "medium", refresh: 600, category: "Health", author: "GlassDesk",
  about: "Three habits, one tap a day. See the last seven days and how long your streak is."
})

const habits = [["Read", "book", "orange"], ["Move", "flame", "pink"], ["Sleep early", "moon", "indigo"]]
const key = d => format(d, "yyyy-MM-dd")

function draw() {
  const t = now()
  const day = back => new Date(t.getFullYear(), t.getMonth(), t.getDate() - back, 12)
  const example = {}      // only for the picture in the marketplace
  ;[[0, "Read"], [1, "Read"], [2, "Read"], [3, "Read"], [5, "Read"], [1, "Move"], [2, "Move"], [4, "Move"], [6, "Move"], [0, "Sleep early"], [1, "Sleep early"], [3, "Sleep early"]].forEach(([back, name]) => { example[name + key(day(back))] = 1 })
  const done = store.get("done", {}, example)

  for (let i = 6; i >= 0; i--) {
    text(format(day(i), "ddd").split(" ").pop().slice(0, 1).toUpperCase(), 172 + (6 - i) * 24, 14, { size: 10.5, weight: "semibold", align: "center", color: i == 0 ? "text" : "secondary" })
  }
  habits.forEach(([name, picture, color], row) => {
    const y = 34 + row * 43
    circle(33, y + 16, 15, { color: alpha(color, 0.2) })
    icon(picture, 25.5, y + 8.5, 15, { color })
    let streak = 0
    for (let i = done[name + key(day(0))] ? 0 : 1; i < 400 && done[name + key(day(i))]; i++) streak++
    text(name, 56, y + 1, { size: 13, weight: "semibold" })
    text(streak > 0 ? `${streak} day${streak == 1 ? "" : "s"} in a row` : "Start today", 56, y + 18, { size: 10.5, color: "secondary" })
    for (let i = 6; i >= 0; i--) {
      const x = 172 + (6 - i) * 24, id = name + key(day(i)), on = done[id]
      if (on) { circle(x, y + 16, 9, { color }); icon("check", x - 5, y + 11, 10, { color: "white" }) }
      else circle(x, y + 16, 8.4, { color: i == 0 ? alpha(color, 0.12) : "track", stroke: i == 0 ? color : "clear", line: 1.4 })
      if (i < 2) tap(x - 12, y, 24, 34, () => {
        if (done[id]) delete done[id]; else done[id] = 1
        const old = Object.keys(done); if (old.length > 900) delete done[old[0]]
        store.set("done", done)
      })
    }
  })
}
