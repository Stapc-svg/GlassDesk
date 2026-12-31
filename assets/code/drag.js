// A small drawing board. Pull the mouse over it to draw.
widget({ name: "Drawing board", size: [320, 240] })

const inks = ["#1d1d1f", "#ff3b30", "#ff9500", "#34c759", "#007aff", "#af52de"]
let lines = store.get("lines", []), ink = inks[4], drawing = null

function draw() {
  background("#fbfaf6")
  for (const l of lines) shape(l.points, { color: l.ink, line: 4, smooth: true })
  if (drawing) shape(drawing.points, { color: drawing.ink, line: 4, smooth: true })
  else if (!lines.length) text("Draw something", width / 2, 90, { size: 16, color: "#00000050", align: "center" })

  // x and y are where the mouse is; done is true when you let go
  drag(0, 0, width, 196, (x, y, done) => {
    drawing ??= { ink, points: [[x, y]] }
    drawing.points.push([Math.round(x), Math.round(y)])
    if (done) { lines.push(drawing); lines = lines.slice(-60); drawing = null; store.set("lines", lines) }
  })

  rect(0, 196, width, 44, { color: "#0000000c" })
  inks.forEach((c, i) => {
    circle(28 + i * 30, 218, animate("ink" + i, c === ink ? 11 : 8, { time: 180, style: "spring" }), { color: c })
    tap(14 + i * 30, 200, 28, 36, () => ink = c)
  })
  button("Clear", width - 74, 204, 60, 28, () => { lines = []; store.set("lines", []) }, { color: "#6e6e73", size: 12 })
}
