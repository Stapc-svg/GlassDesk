widget({
  name: "Crypto prices", size: "medium", refresh: 120, category: "Finance", author: "GlassDesk",
  about: "Bitcoin, Ethereum and Solana in US dollars, and how much they moved in the last 24 hours. From CoinGecko.",
  sites: ["api.coingecko.com"]
})

const coins = [["bitcoin", "Bitcoin", "BTC", "#f7931a"], ["ethereum", "Ethereum", "ETH", "#627eea"], ["solana", "Solana", "SOL", "#14c98b"]]
const url = "https://api.coingecko.com/api/v3/simple/price?ids=bitcoin,ethereum,solana&vs_currencies=usd&include_24hr_change=true"
const example = { bitcoin: { usd: 64250, usd_24h_change: 2.41 }, ethereum: { usd: 3180.5, usd_24h_change: -1.18 }, solana: { usd: 148.32, usd_24h_change: 4.06 } }

function draw() {
  const data = load(url, 120, example)
  coins.forEach(([id, name, short, color], i) => {
    const y = 14 + i * 49, coin = data?.[id]
    circle(37, y + 21, 17, { color })
    text(short[0], 37, y + 10, { size: 17, weight: "bold", color: "white", align: "center" })
    text(name, 66, y + 3, { size: 14.5, weight: "semibold" })
    text(short, 66, y + 23, { size: 11.5, color: "secondary" })
    if (i > 0) line(66, y - 4, width - 18, y - 4, { color: "track" })
    if (!coin) { text(loadError(url) ?? "…", width - 18, y + 11, { size: 12, color: "secondary", align: "right" }); return }
    const change = coin.usd_24h_change ?? 0
    text("$" + format(coin.usd, coin.usd >= 1000 ? "#,0" : "#,0.00"), width - 18, y + 2, { size: 15.5, weight: "semibold", align: "right" })
    text((change >= 0 ? "+" : "−") + Math.abs(change).toFixed(2) + "%", width - 18, y + 23, { size: 12, weight: "semibold", align: "right", color: change >= 0 ? "green" : "red" })
  })
  tap(0, 0, width, height, () => open("https://www.coingecko.com"))
}
