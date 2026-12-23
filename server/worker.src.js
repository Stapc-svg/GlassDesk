// GlassDesk community server and marketplace website. Edit worker.src.js, site.html and run.html, then run build.py;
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
  async fetch(request, env) {
    try {
      const { pathname: path } = new URL(request.url), get = request.method === "GET", post = request.method === "POST"
      if ((get || request.method === "HEAD") && path === "/") return site()
      if (get && path === "/run") return runner()
      if (!env.DB) return json({ error: "The server isn't finished: add the D1 binding called DB." }, 500)
      if (!ready) ready = setup(env.DB).catch(e => { ready = null; throw e })
      await ready
      if (get && path === "/v1/index.json") return index(env)
      const file = path.match(/^\/v1\/widgets\/([a-z0-9-]{3,50})\.glasswidget$/)
      if (get && file) return widget(env, file[1])
      if (post && path === "/v1/submit") return submit(request, env)
      if (post && path === "/v1/report") return report(request, env)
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

async function setup(db) {
  await db.batch([
    db.prepare("CREATE TABLE IF NOT EXISTS widgets (id TEXT PRIMARY KEY, name TEXT NOT NULL, author TEXT NOT NULL, about TEXT NOT NULL, category TEXT NOT NULL, w INTEGER NOT NULL, h INTEGER NOT NULL, sha TEXT NOT NULL UNIQUE, bytes INTEGER NOT NULL, body TEXT NOT NULL, state TEXT NOT NULL DEFAULT 'waiting', reports INTEGER NOT NULL DEFAULT 0, added TEXT NOT NULL)"),
    db.prepare("CREATE INDEX IF NOT EXISTS by_state ON widgets (state, added)"),
    db.prepare("CREATE TABLE IF NOT EXISTS hits (k TEXT PRIMARY KEY, n INTEGER NOT NULL, day TEXT NOT NULL)"),
    db.prepare("CREATE TABLE IF NOT EXISTS likes (id TEXT PRIMARY KEY, n INTEGER NOT NULL)")
  ])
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

// ---------- likes: one per person per widget per day
const OWN = "@@OWN@@"
async function likes(env) {
  const { results } = await env.DB.prepare("SELECT id, n FROM likes WHERE n > 0 LIMIT 2000").all()
  return json({ likes: Object.fromEntries(results.map(r => [r.id, r.n])) }, 200, { "Cache-Control": "public, max-age=20" })
}
async function like(request, env) {
  let q; try { q = JSON.parse(await read(request, 1000)) } catch { }
  const id = q && q.id; if (typeof id !== "string" || !(OWN.includes(id) || await env.DB.prepare("SELECT 1 FROM widgets WHERE id = ? AND state = 'approved'").bind(id).first())) return json({ error: "Which widget?" }, 400)
  const what = "like:" + id; let n
  if (q.off) { if (await uncount(env, what, request)) n = await env.DB.prepare("UPDATE likes SET n = MAX(0, n - 1) WHERE id = ? RETURNING n").bind(id).first("n") }
  else if (await count(env, what, request) === 1) n = await env.DB.prepare("INSERT INTO likes (id, n) VALUES (?, 1) ON CONFLICT (id) DO UPDATE SET n = n + 1 RETURNING n").bind(id).first("n")
  return json({ likes: n ?? ((await env.DB.prepare("SELECT n FROM likes WHERE id = ?").bind(id).first("n")) || 0) })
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
  if (q.do === "delete") { await env.DB.batch([env.DB.prepare("DELETE FROM widgets WHERE id = ?").bind(String(q.id)), env.DB.prepare("DELETE FROM likes WHERE id = ?").bind(String(q.id))]); return json({ ok: true }) }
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
