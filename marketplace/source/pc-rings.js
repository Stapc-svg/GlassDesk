widget({
  name: "PC rings", size: "small", refresh: 2, category: "System", author: "GlassDesk",
  about: "Processor, memory and disk as three rings inside each other."
})

function draw() {
  const pc = system(), middle = width / 2
  const rings = [["CPU", pc.cpu, "#fa114f"], ["RAM", pc.memory, dark ? "#a6ff00" : "#6cc600"], ["Disk", pc.disk, "#00c8e6"]]
  rings.forEach(([name, value, color], i) => ring(middle, 64, 50 - i * 14, value, { color, line: 12.5 }))
  rings.forEach(([name, value, color], i) => {
    const x = 34 + i * 51
    text(Math.round(value * 100) + "%", x, 121, { size: 14.5, weight: "bold", color, align: "center" })
    text(name, x, 140, { size: 10.5, color: "secondary", align: "center" })
  })
}
