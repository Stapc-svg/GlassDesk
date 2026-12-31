// Pop the balloons before they fly away.
widget({ name: "Balloons", size: [280, 300], category: "Fun" })

let balloons = [], points = 0, lives = 3, playing = false
const colors = ["red", "orange", "green", "blue", "purple", "pink"]

function start() { balloons = []; points = 0; lives = 3; playing = true }

function draw() {
  background(gradient(["#7cc8ff", "#d9f1ff"]))
  text(points, 20, 14, { size: 30, weight: "bold", color: "white", swap: "points" })
  for (let i = 0; i < 3; i++) icon("heart", width - 34 - i * 24, 20, 18, { color: i < lives ? "red" : alpha("white", 0.5) })

  if (!playing) {
    text(points ? "Game over" : "Balloons", width / 2, 96, { size: 26, weight: "bold", align: "center", color: "white" })
    text("Best: " + store.get("best", 0), width / 2, 132, { size: 14, align: "center", color: "white" })
    button("Play", width / 2 - 55, 168, 110, 40, start, { style: "filled", size: 15 })
    return
  }

  // a new balloon every now and then, faster with more points
  every(Math.max(350, 900 - points * 18), () => {
    balloons.push({ x: random(30, width - 30), y: height + 30, color: random(colors), speed: 1.6 + points * 0.05 })
  })
  // 40 small steps a second, on every PC
  every(25, () => {
    for (const b of balloons) b.y -= b.speed
    if (balloons.some(b => b.y < -30)) {
      balloons = balloons.filter(b => b.y >= -30)
      if (--lives < 1) { playing = false; store.set("best", Math.max(points, store.get("best", 0))) }
    }
  })
  live(60)

  for (const b of balloons) {
    line(b.x, b.y + 20, b.x + Math.sin(b.y / 14) * 4, b.y + 44, { color: "#ffffffb0", line: 1.5 })
    circle(b.x, b.y, 20, { color: b.color })
    circle(b.x - 6, b.y - 7, 4.5, { color: "#ffffff90" })
    tap(b.x - 22, b.y - 22, 44, 44, () => { balloons = balloons.filter(o => o !== b); points++; sound("pop") })
  }
}
