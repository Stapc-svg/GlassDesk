// GlassDesk community server and marketplace website. Edit worker.src.js and site.html, then run build.py;
// it makes worker.js, the one file you paste into a Cloudflare Worker.
// It needs two settings on the Worker:
//   DB              a D1 database binding
//   ADMIN_PASSWORD  a secret with at least 12 characters
// Widgets wait until you approve them on /admin. Nothing here ever runs a widget's code.

const MAX_FILE = 300 * 1024, PER_DAY = 5, MAX_WAITING = 300
const CATEGORIES = ["Time", "Productivity", "System", "Weather", "Finance", "News", "Health", "Fun", "Other"]
const STATES = ["waiting", "approved", "rejected"]
let ready = null

export default {
  async fetch(request, env) {
    try {
      const { pathname: path } = new URL(request.url), get = request.method === "GET", post = request.method === "POST"
      if ((get || request.method === "HEAD") && path === "/") return site()
      if (!env.DB) return json({ error: "The server isn't finished: add the D1 binding called DB." }, 500)
      if (!ready) ready = setup(env.DB).catch(e => { ready = null; throw e })
      await ready
      if (get && path === "/v1/index.json") return index(env)
      const file = path.match(/^\/v1\/widgets\/([a-z0-9-]{3,50})\.glasswidget$/)
      if (get && file) return widget(env, file[1])
      if (post && path === "/v1/submit") return submit(request, env)
      if (post && path === "/v1/report") return report(request, env)
      if (get && path === "/admin") return adminPage()
      if (post && path === "/admin/api") return admin(request, env)
      return json({ error: "Not found" }, 404)
    } catch (e) {
      console.error(e)
      return json({ error: "Something went wrong. Try again later." }, 500)
    }
  }
}

async function setup(db) {
  await db.batch([
    db.prepare("CREATE TABLE IF NOT EXISTS widgets (id TEXT PRIMARY KEY, name TEXT NOT NULL, author TEXT NOT NULL, about TEXT NOT NULL, category TEXT NOT NULL, w INTEGER NOT NULL, h INTEGER NOT NULL, sha TEXT NOT NULL UNIQUE, bytes INTEGER NOT NULL, body TEXT NOT NULL, state TEXT NOT NULL DEFAULT 'waiting', reports INTEGER NOT NULL DEFAULT 0, added TEXT NOT NULL)"),
    db.prepare("CREATE INDEX IF NOT EXISTS by_state ON widgets (state, added)"),
    db.prepare("CREATE TABLE IF NOT EXISTS hits (k TEXT PRIMARY KEY, n INTEGER NOT NULL, day TEXT NOT NULL)")
  ])
}

// ---------- the website
const SITE = "<!doctype html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\n<title>GlassDesk Marketplace: free widgets for your Windows desktop</title>\n<meta name=\"description\" content=\"Free widgets for GlassDesk on Windows: clocks, habits, weather, games and more. Download one, or copy its code into GlassDesk.\">\n<meta property=\"og:title\" content=\"GlassDesk Marketplace\">\n<meta property=\"og:description\" content=\"Free widgets for your Windows desktop.\">\n<meta name=\"color-scheme\" content=\"light dark\">\n<link rel=\"icon\" href=\"https://raw.githubusercontent.com/Stapc-svg/GlassDesk/main/assets/logo.png\">\n<style nonce=\"NONCE\">\n@font-face{font-family:GD;src:url(https://cdn.jsdelivr.net/gh/Stapc-svg/GlassDesk@v3.6.1/assets/fonts/Text-Regular.ttf);font-weight:400;font-display:swap}\n@font-face{font-family:GD;src:url(https://cdn.jsdelivr.net/gh/Stapc-svg/GlassDesk@v3.6.1/assets/fonts/Text-Bold.ttf);font-weight:600 700;font-display:swap}\n@font-face{font-family:GDD;src:url(https://cdn.jsdelivr.net/gh/Stapc-svg/GlassDesk@v3.6.1/assets/fonts/Display-Bold.ttf);font-weight:700;font-display:swap}\n:root{--bg:#f4f4f8;--card:#fff;--ink:#14131c;--sub:#63616f;--line:#dfdee8;--blue:#0a62e6;--on:#fff;--red:#c4271b;--tile:linear-gradient(150deg,#c9d4ff,#e6cdf7 60%,#ffd9cf);--sh:0 10px 24px rgba(40,30,90,.22)}\n@media (prefers-color-scheme:dark){:root{--bg:#0e0c17;--card:#1a1824;--ink:#f5f4fa;--sub:#a6a3b5;--line:#302d3f;--blue:#7fb0ff;--on:#0b1430;--red:#ff8a80;--tile:linear-gradient(150deg,#27336f,#4b2a72 60%,#6d3350);--sh:0 12px 28px rgba(0,0,0,.45)}}\n*{box-sizing:border-box}\nbody{margin:0;background:var(--bg);color:var(--ink);font:16px/1.5 GD,\"Segoe UI\",system-ui,sans-serif}\nbutton,input{font:inherit;color:inherit}button{cursor:pointer}a{color:var(--blue)}\n:focus-visible{outline:3px solid var(--blue);outline-offset:2px}\n.in{max-width:1160px;margin:0 auto;padding:0 20px}\nheader{background:#0e0a26;color:#fff;position:relative;overflow:hidden}\nheader:before{content:\"\";position:absolute;inset:-30% -10%;background:radial-gradient(34% 60% at 62% 20%,#5b3df5cc,transparent),radial-gradient(30% 60% at 92% 80%,#d936c8b0,transparent),radial-gradient(28% 50% at 48% 100%,#1c7dffa0,transparent)}\nheader .in{position:relative}\nheader .top{z-index:1;display:flex;align-items:center;gap:12px;padding-top:18px;padding-bottom:0}\n.top img{width:36px;height:36px}.top b{font-size:18px;margin-right:auto}\n.top a{color:#fff;text-decoration:none;padding:10px 4px;white-space:nowrap}.top a:hover{text-decoration:underline}\n.hero{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1.05fr);align-items:center;min-height:400px;gap:24px}\nh1{font:700 clamp(38px,5.4vw,64px)/1.02 GDD,GD,\"Segoe UI\",sans-serif;letter-spacing:-.03em;margin:0 0 16px;text-wrap:balance}\n.hero p{font-size:19px;color:#dcd7f2;margin:0 0 24px;max-width:34ch}\n.wall{height:400px;position:relative;perspective:1300px}\n.wall div{position:absolute;inset:70px -90px -110px 20px;display:grid;grid-template-columns:repeat(4,1fr);gap:14px;align-content:center;transform:rotateX(16deg) rotateY(-22deg) rotateZ(8deg)}\n.wall img{width:100%;display:block;box-shadow:0 20px 34px rgba(4,0,24,.5)}.wall .m{grid-column:span 2}\n.b{display:inline-flex;align-items:center;justify-content:center;min-height:44px;padding:9px 20px;border-radius:999px;border:1px solid var(--line);background:var(--card);text-decoration:none;color:var(--ink);font-weight:600}\n.b:hover{border-color:var(--blue)}.b.main{background:var(--blue);border-color:var(--blue);color:var(--on)}.b.main:hover{filter:brightness(1.1)}\n.hero .b{background:#fff;color:#14131c;border-color:#fff}\n.bar{position:sticky;top:0;z-index:2;background:var(--bg);border-bottom:1px solid var(--line);padding:14px 0}\n.bar .in{display:flex;gap:12px;align-items:center}\n#q{width:210px;min-height:44px;flex:none;border-radius:12px;border:1px solid var(--line);background:var(--card);padding:0 14px}\n#q::placeholder{color:var(--sub);opacity:1}\n#cats{display:flex;gap:2px;overflow-x:auto;padding:3px;scrollbar-width:none}\n#cats button{border:0;background:none;border-radius:999px;padding:0 11px;min-height:40px;white-space:nowrap;color:var(--sub)}\n#cats button:hover{color:var(--ink)}#cats button[aria-pressed=true]{background:var(--ink);color:var(--bg);font-weight:600}\nmain.in{padding-top:32px;padding-bottom:72px;min-height:60vh}\n#grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(min(100%,300px),1fr));gap:24px 20px}\n.w{background:none;border:0;padding:0;text-align:left;display:block;width:100%}\n.tile{height:220px;border-radius:22px;background:var(--tile);display:grid;place-items:center;overflow:hidden;padding:20px;transition:transform .2s}\n.w:hover .tile{transform:translateY(-4px)}\n.tile img,.tile .art{max-width:100%;max-height:100%;box-shadow:var(--sh)}.tile img{display:block}\n.art{display:grid;place-items:center;background:#1c1a27;color:#fff;font:700 64px/1 GDD,GD,sans-serif;border-radius:24px}\n.w h3{font-size:17px;margin:12px 4px 0}.w p{margin:0 4px;color:var(--sub);font-size:14.5px}\n.say{color:var(--sub);padding:40px 0;text-align:center}\ndialog{border:0;padding:0;background:var(--card);color:var(--ink);border-radius:26px;width:min(860px,calc(100vw - 24px));max-height:calc(100dvh - 24px);overflow:auto}\ndialog::backdrop{background:rgba(8,5,20,.6)}\n.d{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1fr)}\n.d .tile{height:auto;min-height:320px;border-radius:0;padding:32px}\n.i{padding:28px;min-width:0;overflow-wrap:anywhere}.i h2{font:700 28px/1.15 GDD,GD,sans-serif;letter-spacing:-.02em;margin:0 44px 2px 0}\n.i h3{font-size:15px;margin:20px 0 6px}.i ul{margin:0;padding-left:20px}.i li{margin:3px 0}\n.s{color:var(--sub);font-size:14.5px}.warn{border:1px solid var(--line);border-radius:14px;padding:12px 14px;margin:20px 0 16px;font-size:14.5px}\n.row{display:flex;gap:10px;flex-wrap:wrap}.x{position:absolute;right:14px;top:14px;width:44px;height:44px;border-radius:50%;border:0;background:var(--bg);font-size:20px}\n.link{background:none;border:0;padding:10px 0;color:var(--red);font-size:14.5px;text-decoration:underline}\n#note{min-height:24px;margin:12px 0 0;font-weight:600}\n.how{background:var(--card);border-top:1px solid var(--line);border-bottom:1px solid var(--line);padding:48px 0}\n.how .in{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,340px),1fr));gap:36px}\n.how h2{font:700 26px/1.2 GDD,GD,sans-serif;letter-spacing:-.02em;margin:0 0 10px}.how ol,.how p{margin:0 0 16px}.how ol{padding-left:22px}.how li{margin:6px 0}\nfooter{padding:28px 0 48px;color:var(--sub);font-size:14.5px}footer .in{display:flex;flex-wrap:wrap;gap:8px 22px;align-items:center}\nfooter button{background:none;border:0;padding:0;color:var(--blue);text-decoration:underline}\n#terms{padding:28px}#terms h2{margin:0 50px 10px 0}\n@media (max-width:820px){.hero{grid-template-columns:1fr;padding-top:36px}.wall{height:250px}.wall div{inset:0 -60px auto 20px;align-content:start}.bar .in{flex-direction:column;align-items:stretch}#q{width:100%}.d{grid-template-columns:1fr}.d .tile{min-height:0;padding:24px 56px}.top a.g{display:none}}\n@media (prefers-reduced-motion:reduce){*{transition:none!important}}\n</style>\n</head>\n<body>\n<header>\n  <div class=\"in top\"><img src=\"https://raw.githubusercontent.com/Stapc-svg/GlassDesk/main/assets/logo.png\" alt=\"\"><b>GlassDesk</b><a class=\"g\" href=\"https://github.com/Stapc-svg/GlassDesk\">GitHub</a><a href=\"https://github.com/Stapc-svg/GlassDesk/releases/latest\">Get GlassDesk</a></div>\n  <div class=\"in hero\"><div><h1>Widgets for your desktop</h1><p>All free. Pick one, add it to GlassDesk, and it's on your Windows desktop.</p><a class=\"b\" href=\"#widgets\">See the widgets</a></div><div class=\"wall\" aria-hidden=\"true\"><div id=\"wall\"></div></div></div>\n</header>\n<div class=\"bar\" id=\"widgets\"><div class=\"in\"><input id=\"q\" type=\"search\" placeholder=\"Search widgets\" aria-label=\"Search widgets\"><div id=\"cats\" role=\"group\" aria-label=\"Categories\"></div></div></div>\n<main class=\"in\"><div id=\"grid\"></div><p class=\"say\" id=\"say\" role=\"status\">Loading widgets…</p></main>\n<section class=\"how\"><div class=\"in\">\n  <div><h2>Add one to your desktop</h2><ol><li>Get <a href=\"https://github.com/Stapc-svg/GlassDesk/releases/latest\">GlassDesk for Windows</a> (3.6 or newer).</li><li>Pick a widget here and press <b>Copy code</b>.</li><li>In GlassDesk, open <b>Settings › Marketplace</b>, choose <b>Add a share code…</b> and paste.</li></ol><p class=\"s\">Downloaded the file instead? Go to Settings › Widgets › Add a widget file.</p></div>\n  <div><h2>Made your own?</h2><p>In GlassDesk, choose <b>Share this widget… › Publish</b>. You don't need an account. Once it's been checked, it shows up here and in the app.</p><p><a href=\"https://github.com/Stapc-svg/GlassDesk/blob/main/docs/WIDGET-CODE.md\">How to write a widget</a></p></div>\n</div></section>\n<footer><div class=\"in\"><span>GlassDesk is free and open source.</span><button id=\"t\" type=\"button\">Terms of service</button><a href=\"https://github.com/Stapc-svg/GlassDesk/issues\">Report a problem</a></div></footer>\n<dialog id=\"dlg\" aria-labelledby=\"dn\"></dialog>\n<dialog id=\"terms\" aria-labelledby=\"th\"><button class=\"x\" type=\"button\" aria-label=\"Close\">✕</button><h2 id=\"th\">Marketplace terms of service</h2><ul>\n<li>Widgets come as they are. There's no promise that they work, or that what they show is right.</li><li>You choose what you add. Look at what a widget can do first, and only add it if you trust it.</li><li>Some widgets get data from other websites. Those websites see your IP address and have their own rules.</li><li>Don't rely on a widget for decisions about money, health or safety.</li><li>Only share what you made or may share. Nothing harmful, hateful or stolen.</li><li>If you publish a widget, its code, its pictures and the name you type become public. It's checked before others see it.</li><li>Widgets can be changed or taken out of the marketplace at any time.</li></ul></dialog>\n<script nonce=\"NONCE\">\nconst RAW = \"https://raw.githubusercontent.com/Stapc-svg/GlassDesk/main/marketplace/\", $ = i => document.getElementById(i)\nconst el = (t, p = {}, ...kids) => { const e = Object.assign(document.createElement(t), p); e.append(...kids.filter(k => k != null)); return e }\nlet all = [], cat = \"All\"\nconst dark = matchMedia(\"(prefers-color-scheme: dark)\")\nconst okId = i => /^[a-z0-9-]{3,50}$/.test(i.id) && /^[0-9a-f]{64}$/.test(i.sha256) && i.w >= 40 && i.h >= 40\n\n// the widget's picture, with the round corners it has on the desktop\nfunction picture(i, tall, forceDark) {\n  const s = Math.min(1, tall / i.h), round = e => { e.style.borderRadius = 24 / i.w * 100 + \"% / \" + 24 / i.h * 100 + \"%\"; return e }\n  const art = () => { const a = el(\"div\", { className: \"art\", ariaHidden: \"true\" }, (i.name.match(/[\\p{L}\\p{N}]/u) || [\"★\"])[0].toUpperCase()); let n = 0; for (const c of i.id) n = (n * 31 + c.charCodeAt(0)) % 360; a.style.cssText = `width:${i.w * s}px;aspect-ratio:${i.w}/${i.h};background:linear-gradient(145deg,hsl(${n} 62% 46%),hsl(${(n + 50) % 360} 62% 30%))`; return round(a) }\n  if (i.community) return art()\n  const m = el(\"img\", { alt: \"\", width: i.w, height: i.h, loading: \"lazy\", src: RAW + \"previews/\" + i.id + (forceDark || dark.matches ? \"-dark.png\" : \"-light.png\") })\n  m.style.cssText = `width:${i.w * s}px;height:auto`; m.onerror = () => { if (m.src.includes(\"/main/\")) m.src = m.src.replace(\"/main/\", \"/dock-2.3/\"); else m.replaceWith(art()) }; return round(m)\n}\n\nfunction cats() {\n  const has = [\"All\", ...(all.some(i => i.community) ? [\"Community\"] : []), ...new Set(all.map(i => i.category).sort())]\n  $(\"cats\").replaceChildren(...has.map(c => { const b = el(\"button\", { type: \"button\", textContent: c, onclick: () => { cat = c; cats(); show() } }); b.setAttribute(\"aria-pressed\", c === cat); return b }))\n}\nfunction show() {\n  const q = $(\"q\").value.trim().toLowerCase()\n  const l = all.filter(i => (cat === \"All\" || (cat === \"Community\" ? i.community : i.category === cat)) && (i.name + \" \" + i.about + \" \" + i.author + \" \" + i.category).toLowerCase().includes(q))\n  $(\"grid\").replaceChildren(...l.map(i => el(\"button\", { type: \"button\", className: \"w\", onclick: () => { location.hash = i.id } }, el(\"div\", { className: \"tile\" }, picture(i, 180)), el(\"h3\", { textContent: i.name }), el(\"p\", { textContent: i.community ? \"Community, by \" + i.author : i.category }))))\n  $(\"say\").hidden = l.length > 0; if (!l.length) $(\"say\").textContent = \"No widgets found. Try another word.\"\n}\n\n// ---------- one widget\nconst hex = b => [...new Uint8Array(b)].map(x => x.toString(16).padStart(2, \"0\")).join(\"\")\nasync function file(i) {\n  if (i.file) return i.file\n  const r = await fetch((i.community ? \"/v1/\" : RAW) + \"widgets/\" + i.id + \".glasswidget\"); if (!r.ok) throw Error(\"This widget can't be loaded right now.\")\n  const b = await r.arrayBuffer(); if (hex(await crypto.subtle.digest(\"SHA-256\", b)) !== i.sha256) throw Error(\"This file isn't the one that was checked, so it wasn't used. Try again in a few minutes.\")\n  return i.file = b\n}\nfunction rights(b) {\n  const lines = new TextDecoder().decode(b).replace(/\\r/g, \"\").split(\"\\n\"), get = k => (lines.find(l => l.startsWith(k + \"=\")) || \"\").slice(k.length + 1), code = get(\"Code\"), says = w => RegExp(\"\\\\b\" + w + \"\\\\b\").test(code.replace(/\\\\[nt]/g, \" \"))\n  const sites = get(\"Sites\").split(\"|\").filter(Boolean), uses = get(\"Uses\").split(\"|\"), out = []\n  out.push(sites.length ? \"Gets data from \" + sites.join(\", \") : \"Can't use the internet\")\n  if (uses.includes(\"music\")) out.push(\"Sees which song is playing, and can pause or skip it\")\n  if (uses.includes(\"weather\")) out.push(\"Sees your weather and the city you picked\")\n  if (says(\"system\")) out.push(\"Sees how busy your PC is\")\n  if (says(\"open\")) out.push(\"Opens web pages when you click, and asks you first\")\n  if (!code) out.push(\"Its buttons can open things. GlassDesk shows what, and asks you first\")\n  else out.push(\"Can't see your files or start programs\"); return out\n}\n// the same share code that GlassDesk makes\nasync function shareCode(b, i) {\n  const z = new Uint8Array(await new Response(new Blob([b]).stream().pipeThrough(new CompressionStream(\"deflate-raw\"))).arrayBuffer()); let s = \"\"; for (const c of z) s += String.fromCharCode(c)\n  return \"GLASSDESK1.\" + i.sha256.slice(0, 8) + btoa(s).replace(/\\+/g, \"-\").replace(/\\//g, \"_\").replace(/=+$/, \"\")\n}\nfunction openWidget(i) {\n  const note = el(\"p\", { id: \"note\", role: \"status\" }), list = el(\"ul\", {}, el(\"li\", { textContent: \"Checking…\" }))\n  const act = f => async () => { note.textContent = \"\"; try { await f(await file(i)) } catch (e) { note.textContent = e.message || \"That didn't work. Try again.\" } }\n  const copy = el(\"button\", { type: \"button\", className: \"b main\", textContent: \"Copy code\", onclick: act(async b => { const c = await shareCode(b, i); if (c.length > 60000) throw Error(\"This widget is too big for a code. Download it instead.\"); await navigator.clipboard.writeText(c); note.textContent = \"Copied. In GlassDesk: Settings › Marketplace › Add a share code…\" }) })\n  const down = el(\"button\", { type: \"button\", className: \"b\", textContent: \"Download\", onclick: act(b => { const a = el(\"a\", { href: URL.createObjectURL(new Blob([b])), download: i.id + \".glasswidget\" }); a.click(); setTimeout(() => URL.revokeObjectURL(a.href), 5000); note.textContent = \"Downloaded. In GlassDesk: Settings › Widgets › Add a widget file\" }) })\n  const report = i.community && el(\"button\", { type: \"button\", className: \"link\", textContent: \"Report this widget\", onclick: async () => { if (!confirm(`Report “${i.name}”? Do this if it's harmful, hateful, stolen or broken.`)) return; let ok = false; try { ok = (await fetch(\"/v1/report\", { method: \"POST\", body: JSON.stringify({ id: i.id }) })).ok } catch {} note.textContent = ok ? \"Thanks. It will be looked at.\" : \"Couldn't send it. Try again later.\" } })\n  $(\"dlg\").replaceChildren(el(\"div\", { className: \"d\" }, el(\"div\", { className: \"tile\" }, picture(i, 330)), el(\"div\", { className: \"i\" },\n    el(\"button\", { type: \"button\", className: \"x\", ariaLabel: \"Close\", textContent: \"✕\", onclick: () => $(\"dlg\").close() }), el(\"h2\", { id: \"dn\", textContent: i.name }), el(\"div\", { className: \"s\", textContent: \"by \" + i.author + \", \" + i.category + \", \" + i.w + \" × \" + i.h }), el(\"p\", { textContent: i.about }),\n    el(\"h3\", { textContent: \"What it can do\" }), list, el(\"div\", { className: \"warn\", textContent: \"Widgets can contain mistakes or show wrong information. Only add this one if you trust who made it.\" }), el(\"div\", { className: \"row\" }, copy, down), note, report || null)))\n  if (!$(\"dlg\").open) $(\"dlg\").showModal(); copy.focus()\n  file(i).then(b => list.replaceChildren(...rights(b).map(t => el(\"li\", { textContent: t }))), e => list.replaceChildren(el(\"li\", { textContent: e.message })))\n}\nconst route = () => { const i = all.find(x => x.id === location.hash.slice(1)); if (i) openWidget(i); else if ($(\"dlg\").open) $(\"dlg\").close() }\n$(\"dlg\").onclose = () => { if (all.some(x => x.id === location.hash.slice(1))) history.replaceState(null, \"\", location.pathname) }\nfor (const d of [$(\"dlg\"), $(\"terms\")]) d.onclick = e => { if (e.target === d && (e.offsetX < 0 || e.offsetY < 0 || e.offsetX > d.offsetWidth || e.offsetY > d.offsetHeight)) d.close() }\n$(\"terms\").querySelector(\".x\").onclick = () => $(\"terms\").close(); $(\"t\").onclick = () => $(\"terms\").showModal()\n$(\"q\").oninput = show; onhashchange = route; dark.onchange = show\n\nconst list = async (u, community) => { const r = await fetch(u); if (!r.ok) throw Error(); return (await r.json()).widgets.filter(okId).map(i => ({ ...i, community })) }\nPromise.allSettled([list(RAW + \"index.json\", false), list(\"/v1/index.json\", true)]).then(([a, b]) => {\n  const own = a.value || []; all = [...own, ...(b.value || []).filter(i => !own.some(o => o.id === i.id))]\n  if (!all.length) { $(\"say\").textContent = \"The widgets can't be loaded right now. Check your connection and try again.\"; return }\n  for (const id of [\"moon\", \"world-clock\", \"pc-rings\", \"habits\", \"tic-tac-toe\", \"water\", \"now-playing\", \"dice\", \"crypto\", \"exchange-rates\"]) { const i = own.find(x => x.id === id); if (i) { const p = picture(i, 999, true); p.style.width = \"100%\"; p.loading = \"eager\"; if (i.w > 200) p.className = \"m\"; $(\"wall\").append(p) } }\n  cats(); show(); route()\n})\n</script>\n</body>\n</html>\n"
function site() {
  const nonce = hex(crypto.getRandomValues(new Uint8Array(16))), gh = "https://raw.githubusercontent.com"
  return new Response(SITE.replaceAll("NONCE", nonce), { headers: { ...base("text/html"), "Cache-Control": "no-cache", "Content-Security-Policy": `default-src 'none'; script-src 'nonce-${nonce}'; style-src 'nonce-${nonce}'; img-src ${gh} data:; font-src https://cdn.jsdelivr.net; connect-src 'self' ${gh}; frame-ancestors 'none'; base-uri 'none'; form-action 'none'` } })
}

// ---------- for the app
async function index(env) {
  const { results } = await env.DB.prepare("SELECT id, name, author, about, category, w, h, sha, bytes, added FROM widgets WHERE state = 'approved' ORDER BY added DESC LIMIT 1000").all()
  return json({ version: 1, widgets: results.map(({ sha, added, ...r }) => ({ ...r, sha256: sha, added: added.slice(0, 10) })) }, 200, { "Cache-Control": "public, max-age=60" })
}

async function widget(env, id) {
  const r = await env.DB.prepare("SELECT body FROM widgets WHERE id = ? AND state = 'approved'").bind(id).first()
  return r ? new Response(r.body, { headers: { ...base("text/plain"), "Cache-Control": "public, max-age=300" } }) : json({ error: "Not found" }, 404)
}

async function submit(request, env) {
  const text = await read(request, MAX_FILE)
  if (text === null) return json({ error: "This widget is too big (300 KB at most)." }, 413)
  const w = check(text)
  if (w.error) return json(w, 400)
  const sha = await hash(w.body)
  if (await env.DB.prepare("SELECT 1 FROM widgets WHERE sha = ?").bind(sha).first()) return json({ error: "This widget was already sent." }, 409)
  if (await count(env, "send", request) > PER_DAY) return json({ error: `You can send ${PER_DAY} widgets a day. Try again tomorrow.` }, 429)
  const waiting = await env.DB.prepare("SELECT COUNT(*) AS n FROM widgets WHERE state = 'waiting'").first("n")
  if (waiting >= MAX_WAITING) return json({ error: "Too many widgets are waiting right now. Try again in a few days." }, 503)
  const slug = w.name.toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-+|-+$/g, "").slice(0, 36) || "widget"
  const id = slug + "-" + hex(crypto.getRandomValues(new Uint8Array(4)))
  await env.DB.prepare("INSERT INTO widgets (id, name, author, about, category, w, h, sha, bytes, body, added) VALUES (?,?,?,?,?,?,?,?,?,?,?)")
    .bind(id, w.name, w.author, w.about, w.category, w.w, w.h, sha, new TextEncoder().encode(w.body).length, w.body, new Date().toISOString()).run()
  return json({ ok: true, id }, 201)
}

async function report(request, env) {
  let id; try { id = JSON.parse(await read(request, 1000)).id } catch { }
  if (typeof id !== "string") return json({ error: "Which widget?" }, 400)
  if (await count(env, "reports", request) > 20) return json({ error: "Try again tomorrow." }, 429)
  if (await count(env, "report:" + id.slice(0, 50), request) === 1) await env.DB.prepare("UPDATE widgets SET reports = reports + 1 WHERE id = ? AND state = 'approved'").bind(id).run()
  return json({ ok: true })
}

/** Reads a .glasswidget file and keeps only what a shared widget may contain. */
function check(text) {
  const bad = error => ({ error })
  const lines = text.replace(/^\uFEFF/, "").replace(/\r/g, "").split("\n").filter(l => l.length)
  if (lines[0] !== "GlassWidget=1" || text.includes("\0")) return bad("This isn't a GlassDesk widget.")
  const kept = lines.filter(l => !/^(Id|Imported|Allowed|Store|StoreHash)=/i.test(l))
  const value = k => (kept.find(l => l.startsWith(k + "=")) || "").slice(k.length + 1).trim()
  const name = value("Name"), author = value("Author"), about = value("About"), category = value("Category"), size = value("Size").match(/^(\d{2,4}),(\d{2,4})$/)
  if (!name || name.length > 60) return bad("The widget needs a name (60 letters at most).")
  if (!author || author.length > 40) return bad("Add your name or nickname (40 letters at most).")
  if (about.length < 5 || about.length > 300) return bad("Say what the widget does (5 to 300 letters).")
  if (!size || size[1] > 1200 || size[2] > 1200) return bad("The widget's size isn't right.")
  if (kept.length < 7) return bad("The widget is empty.")
  return { name, author, about, category: CATEGORIES.includes(category) ? category : "Other", w: +size[1], h: +size[2], body: kept.join("\n") + "\n" }
}

// ---------- for you
async function admin(request, env) {
  const pass = env.ADMIN_PASSWORD || ""
  if (pass.length < 12) return json({ error: "Set ADMIN_PASSWORD (12 characters or more) in the Worker's settings first." }, 503)
  if (await count(env, "login", request, 0) >= 10) return json({ error: "Too many wrong passwords. Try again tomorrow." }, 429)
  if (await hash("p" + (request.headers.get("X-Password") || "")) !== await hash("p" + pass)) { await count(env, "login", request); return json({ error: "Wrong password" }, 401) }
  let q; try { q = JSON.parse(await read(request, 5000)) } catch { return json({ error: "Bad request" }, 400) }
  if (!q || typeof q !== "object") return json({ error: "Bad request" }, 400)
  if (q.do === "list" && STATES.includes(q.state)) {
    const { results } = await env.DB.prepare("SELECT id, name, author, about, category, w, h, bytes, reports, added FROM widgets WHERE state = ? ORDER BY reports DESC, added DESC LIMIT 200").bind(q.state).all()
    return json({ widgets: results })
  }
  if (q.do === "file") return json({ body: await env.DB.prepare("SELECT body FROM widgets WHERE id = ?").bind(String(q.id)).first("body") })
  if (q.do === "move" && STATES.includes(q.state)) { await env.DB.prepare("UPDATE widgets SET state = ?, reports = 0 WHERE id = ?").bind(q.state, String(q.id)).run(); return json({ ok: true }) }
  if (q.do === "delete") { await env.DB.prepare("DELETE FROM widgets WHERE id = ?").bind(String(q.id)).run(); return json({ ok: true }) }
  return json({ error: "Bad request" }, 400)
}

function adminPage() {
  const nonce = hex(crypto.getRandomValues(new Uint8Array(16)))
  const html = `<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>GlassDesk community</title>
<style nonce="${nonce}">:root{color-scheme:light dark;--l:light-dark(#ddd,#38383d);--c:light-dark(#fff,#222226);--s:light-dark(#666,#a0a0a8)}body{font:16px/1.5 "Segoe UI",system-ui,sans-serif;max-width:860px;margin:0 auto;padding:32px 16px;background:light-dark(#f5f5f7,#161618)}h1{font-size:28px;margin:0 0 20px}h2{font-size:19px;margin:0}button,input{font:inherit;border-radius:10px;border:1px solid var(--l);padding:8px 14px;background:var(--c);color:inherit}button{cursor:pointer}button.main,button[aria-pressed=true]{background:#0a6cff;border-color:#0a6cff;color:#fff}.row{display:flex;gap:8px;flex-wrap:wrap;margin-top:12px}article{background:var(--c);border:1px solid var(--l);border-radius:16px;padding:18px;margin-top:16px}p{margin:6px 0;overflow-wrap:anywhere}.s{color:var(--s);font-size:14px}.w{color:light-dark(#b42318,#ff8a80);font-weight:600}pre{max-height:420px;overflow:auto;font:13px/1.5 Consolas,monospace;white-space:pre-wrap;overflow-wrap:anywhere;border-top:1px solid var(--l);padding-top:12px}</style>
<h1>GlassDesk community</h1><form id="in"><label>Admin password <input id="pw" type="password" autocomplete="current-password" required></label> <button class="main">Open</button></form><p id="msg" class="w" role="status"></p><nav id="nav" class="row" hidden></nav><main id="list"></main>
<script nonce="${nonce}">
const $ = i => document.getElementById(i); let pw = "", state = "waiting"
const el = (t, text, c) => { const e = document.createElement(t); if (text != null) e.textContent = text; if (c) e.className = c; return e }
async function api(q) { const r = await fetch("/admin/api", { method: "POST", headers: { "X-Password": pw }, body: JSON.stringify(q) }); const j = await r.json(); if (!r.ok) throw Error(j.error); return j }
const run = f => async () => { $("msg").textContent = ""; try { await f() } catch (e) { $("msg").textContent = e.message } }
const plain = b => { const l = b.split("\\n").find(x => x.startsWith("Code=")); return l ? l.slice(5).replace(/\\\\(.)/g, (m, c) => c === "n" ? "\\n" : c === "t" ? "\\t" : c) : b }
async function show() {
  const { widgets } = await api({ do: "list", state }); $("in").hidden = true; const nav = $("nav"); nav.hidden = false; nav.replaceChildren()
  for (const [s, t] of [["waiting", "Waiting"], ["approved", "Approved"], ["rejected", "Rejected"]]) { const b = el("button", t); b.setAttribute("aria-pressed", s === state); b.onclick = run(() => { state = s; return show() }); nav.append(b) }
  $("list").replaceChildren(...(widgets.length ? widgets.map(card) : [el("p", "Nothing here.", "s")]))
}
function card(w) {
  const a = el("article"), row = el("div", null, "row"), add = (t, f, c) => { const b = el("button", t, c); b.onclick = run(f); row.append(b) }
  a.append(el("h2", w.name), el("p", "by " + w.author + " · " + w.category + " · " + w.w + " × " + w.h + " · " + Math.ceil(w.bytes / 1024) + " KB · " + w.added.slice(0, 10), "s"), el("p", w.about)); if (w.reports) a.append(el("p", "Reported " + w.reports + " times", "w"))
  const file = async () => (await api({ do: "file", id: w.id })).body
  add("See the code", async () => { const old = a.querySelector("pre"); if (old) return old.remove(); const b = await file(), sites = b.split("\\n").find(l => l.startsWith("Sites=")); a.append(el("pre", (sites ? "Gets data from: " + sites.slice(6).replaceAll("|", ", ") + "\\n\\n" : "") + plain(b))) })
  add("Download to try it", async () => { const l = el("a"); l.href = URL.createObjectURL(new Blob([await file()])); l.download = w.id + ".glasswidget"; l.click(); setTimeout(() => URL.revokeObjectURL(l.href), 5000) })
  const move = s => async () => { await api({ do: "move", id: w.id, state: s }); await show() }
  if (state !== "approved") add("Approve", move("approved"), "main"); if (state !== "rejected") add(state === "approved" ? "Take down" : "Reject", move("rejected")); if (state === "rejected") add("Delete forever", async () => { if (confirm("Delete " + w.name + " forever?")) { await api({ do: "delete", id: w.id }); await show() } })
  a.append(row); return a
}
$("in").onsubmit = e => { e.preventDefault(); pw = $("pw").value; run(show)() }
</script></html>`
  return new Response(html, { headers: { ...base("text/html"), "Cache-Control": "no-store", "Content-Security-Policy": `default-src 'none'; style-src 'nonce-${nonce}'; script-src 'nonce-${nonce}'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'` } })
}

// ---------- small helpers
const base = type => ({ "Content-Type": type + "; charset=utf-8", "X-Content-Type-Options": "nosniff", "Referrer-Policy": "no-referrer" })
const json = (o, status = 200, more = {}) => new Response(JSON.stringify(o), { status, headers: { ...base("application/json"), ...more } })
const hex = b => [...b].map(x => x.toString(16).padStart(2, "0")).join("")
const hash = async s => hex(new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(s))))

/** The request's text, or null when it's longer than max bytes. */
async function read(request, max) {
  if (!request.body) return ""
  const parts = []; let n = 0
  for await (const c of request.body) { n += c.length; if (n > max) return null; parts.push(c) }
  const all = new Uint8Array(n); let at = 0; for (const c of parts) { all.set(c, at); at += c.length }
  return new TextDecoder().decode(all)
}

/** Counts something per person per day. Only a scrambled form of the address is kept, and only until the next day. */
async function count(env, what, request, add = 1) {
  const day = new Date().toISOString().slice(0, 10), k = await hash([day, what, request.headers.get("CF-Connecting-IP") || "", env.ADMIN_PASSWORD || ""].join("|"))
  if (!add) return (await env.DB.prepare("SELECT n FROM hits WHERE k = ?").bind(k).first("n")) || 0
  const n = await env.DB.prepare("INSERT INTO hits (k, n, day) VALUES (?, 1, ?) ON CONFLICT (k) DO UPDATE SET n = n + 1 RETURNING n").bind(k, day).first("n")
  if (n === 1) await env.DB.prepare("DELETE FROM hits WHERE day < ?").bind(day).run()
  return n
}
