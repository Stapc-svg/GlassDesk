widget({ name: "Ring clock", size: "small", refresh: 1 })

function draw() {
  const t = now()
  const middle = width / 2

  ring(middle, middle, 68, t.getSeconds() / 60, { color: gradient(["#ff9f0a", "#ff375f"]), line: 8 })
  text(format(t, "HH:mm"), middle, middle - 26, { size: 34, weight: "light", align: "center" })
  text(format(t, "ddd d MMM"), middle, middle + 16, { size: 12, color: "secondary", align: "center" })
}
