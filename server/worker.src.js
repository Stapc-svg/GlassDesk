// GlassDesk community server and marketplace website. Edit worker.src.js, site.html, run.html and admin.html, then run build.py;
// it makes worker.js, the one file you paste into a Cloudflare Worker.
// It needs two settings on the Worker:
//   DB              a D1 database binding
//   ADMIN_PASSWORD  a secret with at least 12 characters
// Widgets wait until you approve them on /admin. The server never runs a widget's code; the website's previews do,
// in the visitor's browser, on the sealed-off page /run (see run.html).

const MAX_FILE = 300 * 1024, PER_DAY = 5, MAX_WAITING = 300
const CATEGORIES = ["Time", "Productivity", "System", "Weather", "Finance", "News", "Health", "Fun", "Other"]
const STATES = ["waiting", "approved", "rejected"]
let ready = null

export default {
  async fetch(request, env, ctx) {
    try {
      const { pathname: path } = new URL(request.url), get = request.method === "GET", post = request.method === "POST"
      if ((get || request.method === "HEAD") && path === "/") { if (get && env.DB) ctx.waitUntil(visit(request, env).catch(console.error)); return site() }
      if (get && path === "/run") return runner()
      if (!env.DB) return json({ error: "The server isn't finished: add the D1 binding called DB." }, 500)
      await prepare(env)
      if (get && path === "/v1/index.json") { ctx.waitUntil(appUser(request, env).catch(console.error)); return index(env, request) }
      const file = path.match(/^\/v1\/widgets\/([a-z0-9-]{3,50})\.glasswidget$/)
      if (get && file) return widget(env, file[1])
      if (post && path === "/v1/submit") return submit(request, env)
      if (post && path === "/v1/report") return report(request, env)
      if (post && path === "/v1/got") return got(request, env)
      if (get && path === "/v1/likes") return likes(env)
      if (post && path === "/v1/like") return like(request, env)
      if (get && path === "/admin") return adminPage()
      if (post && path === "/admin/api") return admin(request, env)
      return json({ error: "Not found" }, 404)
    } catch (e) {
      console.error(e)
      return json({ error: "Something went wrong. Try again later." }, 500)
    }
  }
}

const prepare = env => ready ||= setup(env.DB).catch(e => { ready = null; throw e })
async function setup(db) {
  await db.batch([
    db.prepare("CREATE TABLE IF NOT EXISTS widgets (id TEXT PRIMARY KEY, name TEXT NOT NULL, author TEXT NOT NULL, about TEXT NOT NULL, category TEXT NOT NULL, w INTEGER NOT NULL, h INTEGER NOT NULL, sha TEXT NOT NULL UNIQUE, bytes INTEGER NOT NULL, body TEXT NOT NULL, state TEXT NOT NULL DEFAULT 'waiting', reports INTEGER NOT NULL DEFAULT 0, added TEXT NOT NULL)"),
    db.prepare("CREATE INDEX IF NOT EXISTS by_state ON widgets (state, added)"),
    db.prepare("CREATE TABLE IF NOT EXISTS hits (k TEXT PRIMARY KEY, n INTEGER NOT NULL, day TEXT NOT NULL)"),
    db.prepare("CREATE TABLE IF NOT EXISTS likes (id TEXT PRIMARY KEY, n INTEGER NOT NULL)"),
    db.prepare("CREATE TABLE IF NOT EXISTS stats (day TEXT NOT NULL, what TEXT NOT NULL, id TEXT NOT NULL DEFAULT '', n INTEGER NOT NULL, PRIMARY KEY (day, what, id))"),
    db.prepare("CREATE TABLE IF NOT EXISTS app (day TEXT PRIMARY KEY, first INTEGER NOT NULL, total INTEGER NOT NULL, at INTEGER NOT NULL)")
  ])
  // 2026-12-23: the V. The only published widget of our own at that time gets it right away.
  if (!(await db.prepare("SELECT 1 FROM pragma_table_info('widgets') WHERE name = 'verified'").first())) {
    try { await db.prepare("ALTER TABLE widgets ADD COLUMN verified INTEGER NOT NULL DEFAULT 0").run() } catch (e) { if (!/duplicate/i.test(String(e))) throw e }
    await db.prepare("UPDATE widgets SET verified = 1 WHERE sha = '765e647f77befdc90ee0c451084025c40449a1d2d8ebb55c9fdb4dd0d0e8ee02'").run()
  }
}

// ---------- the website
const SITE = "@@SITE@@"
function site() {
  const nonce = hex(crypto.getRandomValues(new Uint8Array(16))), gh = "https://raw.githubusercontent.com"
  return new Response(SITE.replaceAll("NONCE", nonce), { headers: { ...base("text/html"), "Cache-Control": "no-cache", "Content-Security-Policy": `default-src 'none'; script-src 'nonce-${nonce}'; style-src 'nonce-${nonce}'; img-src ${gh} data:; font-src https://cdn.jsdelivr.net; connect-src 'self' ${gh} https://cdn.jsdelivr.net; frame-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'` } })
}

/** The page that runs widgets for the previews. "sandbox" gives it an empty place of its own: no cookies, no access to the website, and no internet. */
const RUN = "@@RUN@@"
function runner() {
  const nonce = hex(crypto.getRandomValues(new Uint8Array(16)))
  return new Response(RUN.replaceAll("NONCE", nonce), { headers: { ...base("text/html"), "Cache-Control": "no-cache", "Content-Security-Policy": `sandbox allow-scripts; default-src 'none'; script-src 'nonce-${nonce}' 'unsafe-eval'; worker-src blob:; frame-ancestors 'self'; base-uri 'none'; form-action 'none'` } })
}

// ---------- numbers for /admin. Only sums per day are kept, nothing about who it was (see count)
const today = () => new Date().toISOString().slice(0, 10), APP = /^GlassDesk\/(\d+(?:\.\d+){1,3})/
const add = (env, what, id = "") => env.DB.prepare("INSERT INTO stats (day, what, id, n) VALUES (?, ?, ?, 1) ON CONFLICT (day, what, id) DO UPDATE SET n = n + 1").bind(today(), what, id).run()
async function visit(request, env) {
  if (/bot|crawl|spider|preview|monitor|curl|python/i.test(request.headers.get("User-Agent") || "bot")) return
  await prepare(env); await add(env, "visit"); if (await count(env, "visit", request) === 1) await add(env, "visitor"); await downloads(env)
}
/** The app says its version when it opens the marketplace. */
async function appUser(request, env) {
  const v = (request.headers.get("User-Agent") || "").match(APP); if (v && await count(env, "app", request) === 1) { await add(env, "app"); await add(env, "version", v[1].slice(0, 12)) }
}
const known = async (env, id) => typeof id === "string" && (OWN.includes(id) || !!await env.DB.prepare("SELECT 1 FROM widgets WHERE id = ? AND state = 'approved'").bind(id).first())
/** Someone took a widget from the website: copied its code or downloaded it. Counts once per person per widget per day. */
async function got(request, env) {
  let id; try { id = JSON.parse(await read(request, 1000)).id } catch { }
  if (!await known(env, id)) return json({ error: "Which widget?" }, 400)
  if (await count(env, "got:" + id, request) === 1) await add(env, "got", id); return json({ ok: true })
}
/** How often GlassDesk itself was downloaded from GitHub. GitHub only gives totals, so one is kept per day and "today" is the difference. */
let asked = 0
async function downloads(env, soon) {
  const now = Date.now(); if (now - asked < (soon ? 60e3 : 1800e3)) return; asked = now
  try {
    if (!soon && now - ((await env.DB.prepare("SELECT MAX(at) AS at FROM app").first("at")) || 0) < 1800e3) return
    const r = await fetch("https://api.github.com/repos/Stapc-svg/GlassDesk/releases?per_page=100", { headers: { "User-Agent": "glassdesk-community", Accept: "application/vnd.github+json" } }); if (!r.ok) return
    let n = 0; for (const v of await r.json()) for (const a of v.assets) if (/\.(msi|exe|deb|appimage|tar\.gz|apk)$/i.test(a.name)) n += a.download_count
    if (n) await env.DB.prepare("INSERT INTO app (day, first, total, at) VALUES (?1, ?2, ?2, ?3) ON CONFLICT (day) DO UPDATE SET total = MAX(total, ?2), at = ?3").bind(today(), n, now).run()
  } catch (e) { console.error(e) }
}
async function stats(env) {
  await downloads(env, true); const from = new Date(Date.now() - 29 * 864e5).toISOString().slice(0, 10), all = async (q, ...b) => (await env.DB.prepare(q).bind(...b).all()).results
  const [days, app, top, versions, states, likes] = await Promise.all([
    all("SELECT day, what, SUM(n) AS n FROM stats WHERE day >= ? AND what <> 'version' GROUP BY day, what", from), all("SELECT day, first, total, at FROM app ORDER BY day DESC LIMIT 31"),
    all("SELECT s.id, COALESCE(w.name, s.id) AS name, SUM(s.n) AS total, SUM(CASE WHEN s.day = ? THEN s.n ELSE 0 END) AS today FROM stats s LEFT JOIN widgets w ON w.id = s.id WHERE s.what = 'got' GROUP BY s.id ORDER BY total DESC LIMIT 10", today()),
    all("SELECT id, SUM(n) AS n FROM stats WHERE what = 'version' AND day >= ? GROUP BY id ORDER BY n DESC LIMIT 8", new Date(Date.now() - 6 * 864e5).toISOString().slice(0, 10)),
    all("SELECT state, COUNT(*) AS n FROM widgets GROUP BY state"), all("SELECT id, n FROM likes WHERE n > 0 ORDER BY n DESC LIMIT 10")])
  return { today: today(), days, app, top, versions, states, likes }
}

// ---------- likes: one per person per widget per day
const OWN = "@@OWN@@"
async function likes(env) {
  const { results } = await env.DB.prepare("SELECT id, n FROM likes WHERE n > 0 LIMIT 2000").all()
  return json({ likes: Object.fromEntries(results.map(r => [r.id, r.n])) }, 200, { "Cache-Control": "public, max-age=20" })
}
async function like(request, env) {
  let q; try { q = JSON.parse(await read(request, 1000)) } catch { }
  const id = q && q.id; if (!await known(env, id)) return json({ error: "Which widget?" }, 400)
  const what = "like:" + id; let n
  if (q.off) { if (await uncount(env, what, request)) n = await env.DB.prepare("UPDATE likes SET n = MAX(0, n - 1) WHERE id = ? RETURNING n").bind(id).first("n") }
  else if (await count(env, what, request) === 1) { await add(env, "like", id); n = await env.DB.prepare("INSERT INTO likes (id, n) VALUES (?, 1) ON CONFLICT (id) DO UPDATE SET n = n + 1 RETURNING n").bind(id).first("n") }
  return json({ likes: n ?? ((await env.DB.prepare("SELECT n FROM likes WHERE id = ?").bind(id).first("n")) || 0) })
}

// ---------- for the app
/** Widgets that move say "Needs=3.8" in their file. The website and new apps get all of them, older apps only what they can show. */
async function index(env, request) {
  const v = (request.headers.get("User-Agent") || "").match(APP)?.[1].split(".").map(Number), old = v && (v[0] < 3 || v[0] === 3 && v[1] < 8)
  const { results } = await env.DB.prepare("SELECT id, name, author, about, category, w, h, sha, bytes, added, verified, instr(body, char(10) || 'Needs=') > 0 AS live FROM widgets WHERE state = 'approved' ORDER BY added DESC LIMIT 1000").all()
  return json({ version: 1, widgets: results.filter(r => !old || !r.live).map(({ sha, added, verified, live, ...r }) => ({ ...r, sha256: sha, added: added.slice(0, 10), ...(verified ? { verified: true } : {}), ...(live ? { live: true } : {}) })) }, 200, { "Cache-Control": "public, max-age=60" })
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
  await add(env, "sent"); return json({ ok: true, id }, 201)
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
  const blocks = lines.indexOf("[block]"), kept = lines.filter((l, k) => blocks >= 0 && k > blocks || !/^(Id|Imported|Allowed|Store|StoreHash)=/i.test(l))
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
    const { results } = await env.DB.prepare("SELECT id, name, author, about, category, w, h, bytes, reports, added, verified, (SELECT n FROM likes WHERE likes.id = widgets.id) AS likes, (SELECT SUM(n) FROM stats WHERE what = 'got' AND stats.id = widgets.id) AS got FROM widgets WHERE state = ? ORDER BY reports DESC, added DESC LIMIT 200").bind(q.state).all()
    return json({ widgets: results })
  }
  if (q.do === "stats") return json(await stats(env))
  if (q.do === "verify") { await env.DB.prepare("UPDATE widgets SET verified = ? WHERE id = ?").bind(q.on ? 1 : 0, String(q.id)).run(); return json({ ok: true }) }
  if (q.do === "file") return json({ body: await env.DB.prepare("SELECT body FROM widgets WHERE id = ?").bind(String(q.id)).first("body") })
  if (q.do === "move" && STATES.includes(q.state)) { await env.DB.prepare("UPDATE widgets SET state = ?, reports = 0 WHERE id = ?").bind(q.state, String(q.id)).run(); return json({ ok: true }) }
  if (q.do === "delete") { await env.DB.batch([env.DB.prepare("DELETE FROM widgets WHERE id = ?").bind(String(q.id)), env.DB.prepare("DELETE FROM likes WHERE id = ?").bind(String(q.id))]); return json({ ok: true }) }
  return json({ error: "Bad request" }, 400)
}

const ADMIN = "@@ADMIN@@"
function adminPage() {
  const nonce = hex(crypto.getRandomValues(new Uint8Array(16)))
  return new Response(ADMIN.replaceAll("NONCE", nonce), { headers: { ...base("text/html"), "Cache-Control": "no-store", "Content-Security-Policy": `default-src 'none'; style-src 'nonce-${nonce}'; script-src 'nonce-${nonce}'; connect-src 'self' https://cdn.jsdelivr.net; frame-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'` } })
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

async function key(env, what, request) { const day = new Date().toISOString().slice(0, 10); return [day, await hash([day, what, request.headers.get("CF-Connecting-IP") || "", env.ADMIN_PASSWORD || ""].join("|"))] }
/** Takes back what this person counted today. False when there was nothing. */
async function uncount(env, what, request) { return !!await env.DB.prepare("DELETE FROM hits WHERE k = ? RETURNING k").bind((await key(env, what, request))[1]).first("k") }
/** Counts something per person per day. Only a scrambled form of the address is kept, and only until the next day. */
async function count(env, what, request, add = 1) {
  const [day, k] = await key(env, what, request)
  if (!add) return (await env.DB.prepare("SELECT n FROM hits WHERE k = ?").bind(k).first("n")) || 0
  const n = await env.DB.prepare("INSERT INTO hits (k, n, day) VALUES (?, 1, ?) ON CONFLICT (k) DO UPDATE SET n = n + 1 RETURNING n").bind(k, day).first("n")
  if (n === 1) await env.DB.prepare("DELETE FROM hits WHERE day < ?").bind(day).run()
  return n
}
