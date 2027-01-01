widget({
  name: "Water", size: "small", refresh: 300, category: "Health", author: "GlassDesk",
  about: "Click for every glass you drink and the water rises. It starts again each morning. Set your own goal in the settings.",
  settings: { goal: { name: "Glasses a day", start: 8, min: 1, max: 20, step: 1 }, color: "blue" }
})

let drops = []

function draw() {
  const { goal, color } = settings(), today = format(now(), "yyyy-MM-dd"), saved = store.get("water", {}, { day: today, glasses: 5 }), glasses = saved.day == today ? saved.glasses : 0
  const full = animate("full", Math.min(1, glasses / goal), { time: 900, style: "spring" }), t = live(drops.length ? 60 : 18), level = height - 6 - full * (height - 26), hot = animate("hot", hover(0, 0, width, height) ? 1 : 0, 300)
  // two waves, higher with every glass and a little wilder under your mouse
  const wave = (speed, seed, up) => { const p = [[-12, height + 8]]; for (let x = -12; x <= width + 12; x += 9) p.push([x, level + up + Math.sin(x / 25 + t * speed + seed) * (2.6 + hot * 2.4)]); p.push([width + 12, height + 8]); return p }
  if (full > 0.005) { shape(wave(1.3, 0, -5), { fill: alpha(color, 0.38), closed: true }); shape(wave(-1.8, 2, 0), { fill: gradient([mix(color, "white", 0.25), color]), closed: true }); for (let i = 0; i < 6; i++) { const q = (noise(i, 3) + t * (0.07 + noise(i, 5) * 0.08)) % 1, r = 1.4 + noise(i, 4) * 2.2; circle(18 + noise(i, 2) * 134 + Math.sin(t * 2 + i) * 2, height - q * (height - level), r, { color: alpha("white", 0.35 * (1 - q)) }) } }
  // a new glass falls in
  drops = drops.filter(d => t - d < 0.45); for (const d of drops) { const q = (t - d) / 0.45; icon("drop", width / 2 - 9, -20 + q * q * (level + 14), 18, { color: mix(color, "white", 0.15) }) }

  const ink = (y, soft) => { const under = clamp((y - level) / 14 + 0.5); return soft ? mix("secondary", "#ffffffd0", under) : mix("text", "white", under) }
  icon("drop", 17, 17, 18, { color: mix(color, "white", clamp((26 - level) / 14 + 0.5)) }); text(glasses, 18, 44, { size: 44, weight: "bold", color: ink(70), swap: "n" })
  text(glasses >= goal ? "Goal reached!" : `of ${goal} glasses`, 18, 97, { size: 13, weight: "semibold", color: ink(105, true), swap: "of" })
  tap(0, 0, width, height, () => { store.set("water", { day: today, glasses: glasses + 1 }); drops.push(t); sound("pop"); if (glasses + 1 === goal) after(400, () => confetti(85, level)) })
  if (glasses > 0) button("−", 128, 12, 30, 30, () => store.set("water", { day: today, glasses: glasses - 1 }), { size: 16, color: full > 0.9 ? "white" : color })
}
