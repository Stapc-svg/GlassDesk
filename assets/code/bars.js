// Bars that grow, and words next to the mouse.
widget({ name: "Steps this week", size: "medium" })

const days = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"]
const weeks = [[6200, 8100, 4300, 9900, 7600, 11200, 5400], [7400, 5200, 9100, 6700, 8800, 4100, 10300]]
let week = 0

function draw() {
  const steps = weeks[week], most = Math.max(...steps)
  text("Steps", 20, 14, { size: 15, weight: "semibold", color: "green" })
  text(format(animate("all", steps.reduce((a, b) => a + b, 0), 600), "#,##0"), width - 20, 10, { size: 21, weight: "bold", align: "right" })

  steps.forEach((n, i) => {
    const x = 20 + i * 46, h = animate("bar" + i, 82 * n / most, { time: 500 + i * 60, from: 0 })
    const hot = hover(x, 40, 40, 100)
    rect(x + 6, 132 - h, 28, h, { radius: 7, color: hot ? "green" : alpha("green", 0.55) })
    text(days[i], x + 20, 140, { size: 11, align: "center", color: hot ? "text" : "secondary" })
    tip(x, 40, 40, 100, format(n, "#,##0") + " steps")
  })
  tap(0, 0, width, height, () => week = 1 - week)
}
