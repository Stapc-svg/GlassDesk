widget({
  name: "Exchange rates", size: "medium", refresh: 3600, category: "Finance", author: "GlassDesk",
  about: "What one dollar, euro, pound or shekel is worth today. Click a coin to switch. Rates by Exchange Rate API, once a day.",
  sites: ["open.er-api.com"]
})

const money = { USD: ["$", "US dollar"], EUR: ["€", "Euro"], GBP: ["£", "British pound"], ILS: ["₪", "Shekel"] }
const example = { rates: { USD: 1, EUR: 0.936, GBP: 0.782, ILS: 3.71, JPY: 161.6 } }

function draw() {
  const base = store.get("base", "USD"), url = "https://open.er-api.com/v6/latest/" + base
  const data = load(url, 21600, example)

  Object.keys(money).forEach((code, i) => {
    const x = 18 + i * 42, on = code == base
    button(money[code][0], x, 16, 34, 34, () => store.set("base", code), { size: 16, weight: "bold", style: on ? "filled" : "tinted", color: "green" })
  })
  text(money[base][1], width - 18, 24, { size: 14, weight: "semibold", align: "right" })

  if (!data?.rates) { text(loadError(url) ?? "Loading…", 18, 90, { color: "secondary" }); return }
  const others = Object.keys(money).filter(c => c != base)
  others.forEach((code, i) => {
    const x = 18 + i * 112
    text(data.rates[code]?.toFixed(3) ?? "–", x, 72, { size: 25, weight: "bold" })
    text(code, x, 104, { size: 13, color: "secondary" })
  })
  text("Rates by Exchange Rate API", 18, 142, { size: 10.5, color: "secondary" })
  tap(14, 136, 170, 22, () => open("https://www.exchangerate-api.com"))
}
