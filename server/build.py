#!/usr/bin/env python3
"""Puts site.html, run.html and admin.html into worker.src.js and writes worker.js, the file to paste into Cloudflare.
Run it again after adding a widget to marketplace/, so people can like the new one, and after changing the language of the widgets (rust/src/widget.js, studio.js)."""
import base64, json, pathlib, re
d = pathlib.Path(__file__).parent; src = d.parent / "rust/src"
read = lambda f: f.read_text("utf-8"); b64 = lambda f: base64.b64encode(f.read_bytes()).decode()
s = read(d / "worker.src.js"); index = json.loads(read(d.parent / "marketplace/index.json"))
version = re.search(r'^version = "(\d+\.\d+)', read(d.parent / "rust/Cargo.toml"), re.M).group(1)
# the previews run the app's own code: the language of the widgets, the player of the Studio, and the pixel landscape (bay/build.sh makes bay.wasm)
run = read(d / "run.html")
for mark, value in (("@@LANG@@", read(src / "widget.js").strip()), ('"@@STUDIO@@"', json.dumps(read(src / "studio.js"), ensure_ascii=False)), ("@@NEEDS@@", version), ("@@ICONS@@", b64(d / "icons.png")), ("@@BAY@@", b64(d / "bay.wasm"))):
    assert run.count(mark) == 1, mark
    run = run.replace(mark, value)
assert run.count("</script") == 2 and "NONCE" not in read(src / "widget.js") + read(src / "studio.js")
own = [w["id"] for w in index["widgets"] + [w for w in index["live"] if all(w["id"] != o["id"] for o in index["widgets"])]]
for name, value in (("SITE", read(d / "site.html")), ("RUN", run), ("ADMIN", read(d / "admin.html")), ("OWN", own)):
    mark = '"@@' + name + '@@"'
    assert s.count(mark) == 1
    s = s.replace(mark, json.dumps(value, ensure_ascii=False))
(d / "worker.js").write_text(s, "utf-8")
print(f"worker.js is ready ({len(s) // 1024} KB)")
