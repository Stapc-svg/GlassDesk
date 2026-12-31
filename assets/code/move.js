// Three ways to move things.
widget({ name: "Things that move", size: "medium" })

let far = false

function draw() {
  // 1. animate(): goes to a new place smoothly. Click the widget and watch.
  const x = animate("ball", far ? 310 : 50, { time: 600, style: "spring" })
  const color = animate("color", far ? "pink" : "blue")
  circle(x, 50, 18, { color })
  tap(0, 0, width, 90, () => far = !far)

  // 2. live(): 30 pictures a second. It gives you the seconds that passed.
  const t = live(30)
  const wave = []
  for (let i = 0; i <= 24; i++) wave.push([20 + i * 13.3, 115 + Math.sin(i * 0.5 + t * 3) * 10])
  shape(wave, { color: "teal", line: 4, smooth: true })

  // 3. group(): turns, moves or fades everything in it.
  group({ x: 180, y: 50, rotate: t * 40, alpha: 0.5 + 0.5 * Math.abs(Math.sin(t)) }, () => {
    icon("star", -13, -13, 26, { color: "yellow" })
  })

  text(far ? "Click it again" : "Click it", 20, 144, { size: 12, color: "secondary", swap: "hint" })
}
