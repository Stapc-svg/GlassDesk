widget({ name: "Processor", size: "medium", refresh: 2 })

const history = []

function draw() {
  history.push(system().cpu)
  if (history.length > 40) history.shift()

  text("Processor", 20, 16, { size: 15, weight: "semibold", color: "green" })
  text(Math.round(history.at(-1) * 100) + "%", width - 20, 12, { size: 24, weight: "bold", align: "right" })

  const step = (width - 40) / 39
  const points = history.map((value, i) => [20 + i * step, 150 - value * 90])
  if (points.length < 2) return
  shape([...points, [points.at(-1)[0], 150], [20, 150]], { fill: gradient([alpha("green", 0.4), alpha("green", 0)]), smooth: false })
  shape(points, { color: "green", line: 2.5, smooth: true })
}
