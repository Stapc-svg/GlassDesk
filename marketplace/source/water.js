widget({
  name: "Water", size: "small", refresh: 300, category: "Health", author: "GlassDesk",
  about: "Click for every glass you drink. It starts again each morning."
})

const goal = 8

function draw() {
  const today = format(now(), "yyyy-MM-dd")
  const saved = store.get("water", {}, { day: today, glasses: 5 }), glasses = saved.day == today ? saved.glasses : 0
  const full = Math.min(1, glasses / goal)

  // the water: two waves, higher with every glass
  const level = height - 8 - full * (height - 30)
  const wave = (shift, up) => { const p = [[-5, height + 5]]; for (let x = -5; x <= width + 5; x += 7) p.push([x, level + up + Math.sin(x / 24 + shift) * 4]); p.push([width + 5, height + 5]); return p }
  if (glasses > 0) {
    shape(wave(0, -5), { fill: alpha("cyan", 0.4), closed: true })
    shape(wave(2.2, 0), { fill: gradient(["#3fb4ff", "#0a6cff"]), closed: true })
  }
  const ink = full > 0.82 ? "white" : "text", soft = full > 0.82 ? alpha("white", 0.8) : "secondary"
  icon("drop", 17, 17, 18, { color: full > 0.9 ? "white" : "blue" })
  text(glasses, 18, 44, { size: 44, weight: "bold", color: full > 0.75 ? "white" : ink })
  text(glasses >= goal ? "Goal reached!" : `of ${goal} glasses`, 18, 97, { size: 13, weight: "semibold", color: full > 0.45 ? alpha("white", 0.85) : soft })

  tap(0, 0, width, height, () => store.set("water", { day: today, glasses: glasses + 1 }))
  if (glasses > 0) button("−", 128, 12, 30, 30, () => store.set("water", { day: today, glasses: glasses - 1 }), { size: 16, color: full > 0.9 ? "white" : "blue" })
}
