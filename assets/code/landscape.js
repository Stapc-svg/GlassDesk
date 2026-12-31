// scene() paints a living pixel landscape in the light of any hour.
widget({ name: "My window", size: [340, 220], refresh: 60, settings: { place: ["bay", "mountains", "city"], myOwnHour: false } })

let hour = null

function draw() {
  const { place } = settings()
  const real = now().getHours() + now().getMinutes() / 60

  // it glides to the hour you pulled the sun to, and back to the real one
  const shown = animate("hour", hour ?? real, hour === null ? 1500 : 150)
  const s = scene(0, 0, width, height, { place, hour: shown })

  drag(s.x - 26, s.y - 26, 52, 52, (x, y, done) => {
    hour = s.hourAt(x, y)
    if (done) after(5000, () => hour = null)
  })
  tip(s.x - 26, s.y - 26, 52, 52, "Pull me")

  text(format(now(), "HH:mm"), 20, 14, { size: 34, weight: "light", color: s.colors[3] })
  text(format(now(), "dddd"), 21, 56, { size: 14, color: s.colors[3] })
}
