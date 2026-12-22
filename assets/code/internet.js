// load() gets data from a site. Name the site in “sites” first.
// It gives you null until the data is there, then draw() runs again by itself.
widget({ name: "Euro today", size: "medium", refresh: 3600, sites: ["open.er-api.com"] })

function draw() {
  const url = "https://open.er-api.com/v6/latest/EUR"
  const data = load(url, 3600, { rates: { USD: 1.08, GBP: 0.86, JPY: 169.3 } })

  text("1 euro is", 22, 18, { size: 15, weight: "semibold", color: "green" })
  if (!data) {
    text(loadError(url) ?? "Loading…", 22, 60, { color: "secondary" })
    return
  }
  ["USD", "GBP", "JPY"].forEach((money, i) => {
    const x = 22 + i * 110
    text(data.rates[money].toFixed(money == "JPY" ? 1 : 3), x, 62, { size: 26, weight: "bold" })
    text(money, x, 98, { size: 13, color: "secondary" })
  })
}
