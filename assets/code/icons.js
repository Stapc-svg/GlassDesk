// Any icon from the web: open its SVG, copy what's in d="…" and paste it here.
widget({ name: "My icons", size: "medium" })

const icons = {
  Home: "M12 3 2 12h3v8h6v-6h2v6h6v-8h3z",
  Send: "M2 21 23 12 2 3v7l15 2-15 2z",
  Lamp: "M9 21h6v-1H9zM12 2a7 7 0 0 0-4 12.7V17a1 1 0 0 0 1 1h6a1 1 0 0 0 1-1v-2.3A7 7 0 0 0 12 2z",
  Look: "M12 5C7 5 2.7 8.1 1 12c1.7 3.9 6 7 11 7s9.3-3.1 11-7c-1.7-3.9-6-7-11-7zm0 11a4 4 0 1 1 0-8 4 4 0 0 1 0 8z"
}
let chosen = "Home"

function draw() {
  Object.entries(icons).forEach(([name, d], i) => {
    const x = 26 + i * 80, hot = hover(x, 30, 68, 84), on = chosen === name
    const size = animate("size" + i, on ? 46 : hot ? 42 : 36, { time: 260, style: "spring" })
    rect(x, 30, 68, 84, { radius: 16, color: alpha("blue", animate("back" + i, on ? 0.25 : hot ? 0.12 : 0.05)) })
    path(d, x + 34 - size / 2, 62 - size / 2, size, { color: animate("ink" + i, on ? "blue" : "secondary") })
    text(name, x + 34, 90, { size: 12, align: "center", color: on ? "blue" : "secondary" })
    tap(x, 30, 68, 84, () => { chosen = name; sound("tick") })
  })
  text("You chose " + chosen, width / 2, 132, { size: 13, align: "center", swap: "chosen" })
}
