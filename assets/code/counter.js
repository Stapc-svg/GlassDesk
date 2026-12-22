// store remembers things, even after a restart.
widget({ name: "Counter", size: "small" })

function draw() {
  const count = store.get("count", 0)

  text("Counter", 18, 16, { size: 14, weight: "semibold", color: "blue" })
  text(count, width / 2, 42, { size: 48, weight: "bold", align: "center" })

  button("−", 18, 118, 62, 34, () => store.set("count", count - 1), { size: 18 })
  button("+", 90, 118, 62, 34, () => store.set("count", count + 1), { size: 18, style: "filled" })
}
