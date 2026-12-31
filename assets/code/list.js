// A shopping list: it scrolls, you can tick things and add new ones.
widget({ name: "Shopping", size: [240, 260] })

let items = store.get("items", [{ name: "Milk", done: false }, { name: "Bread", done: true }, { name: "Apples", done: false }])
const keep = () => store.set("items", items)

function draw() {
  const left = items.filter(i => !i.done).length
  text("Shopping", 18, 14, { size: 17, weight: "bold" })
  text(left ? left + " to go" : "All done!", 18, 37, { size: 12, color: "secondary", swap: "left" })
  button("", width - 48, 14, 32, 32, () => ask("What do you need?", "", name => {
    if (name.trim()) { items.push({ name: name.trim(), done: false }); keep() }
  }), { icon: "plus", style: "filled", size: 14 })

  // everything in here can be pulled up and down, or scrolled with the wheel
  scrollArea(0, 62, width, height - 62, { height: items.length * 40 + 8 }, () => {
    items.forEach((item, i) => {
      const y = i * 40
      if (hover(8, y, width - 16, 38)) {
        rect(8, y, width - 16, 38, { color: "track", radius: 9 })
        icon("x", width - 32, y + 13, 12, { color: "secondary" })
      }
      tap(8, y, width - 16, 38, () => { item.done = !item.done; keep(); if (items.every(i => i.done)) confetti() })
      check(18, y + 9, item.done, v => { item.done = v; keep() }, { color: "green" })
      text(item.name, 48, y + 10, { size: 14.5, color: animate("ink" + i, item.done ? "secondary" : "text"), width: width - 90 })
      tap(width - 44, y, 36, 38, () => { items.splice(i, 1); keep() })
    })
  })
}
