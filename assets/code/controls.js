// A lamp. Switches, sliders and colors are ready to use.
widget({ name: "Lamp", size: [300, 200] })

const colors = ["#ffd60a", "#ff9f0a", "#ff375f", "#bf5af2", "#0a84ff", "#30d158"]

function draw() {
  const on = store.get("on", true), level = store.get("level", 0.7), color = store.get("color", colors[0])

  // the light gets there softly
  const light = animate("light", on ? 0.15 + level * 0.85 : 0, 400)
  const now = animate("color", color, 400)
  background(mix("#17171c", now, light * 0.35))

  // the lamp: its light, its shade and its foot
  for (let i = 3; i > 0; i--) circle(68, 78, 20 + i * 17 * light, { color: alpha(now, 0.12 * light) })
  shape([[48, 48], [88, 48], [104, 90], [32, 90]], { fill: mix("#5a5a62", now, light), closed: true })
  rect(65, 90, 6, 62, { color: "#8e8e93" })
  rect(46, 150, 44, 7, { color: "#8e8e93", radius: 3.5 })

  text("Lamp", 136, 22, { size: 17, weight: "semibold", color: "white" })
  toggle(234, 20, on, v => store.set("on", v), { color: now })

  slider(142, 76, 128, level, v => store.set("level", v), { color: now, height: 10, track: "#ffffff30" })
  text(Math.round(level * 100) + "%", 136, 94, { size: 12, color: "#ffffffa0" })

  colors.forEach((c, i) => {
    const x = 146 + i * 23.5
    const big = animate("dot" + i, c === color ? 9 : hover(x - 10, 134, 20, 20) ? 8 : 6.5, { time: 200, style: "spring" })
    circle(x, 144, big, { color: c })
    tap(x - 11, 132, 22, 24, () => store.set("color", c))
  })
}
