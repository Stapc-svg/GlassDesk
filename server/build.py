#!/usr/bin/env python3
"""Puts site.html, run.html and admin.html into worker.src.js and writes worker.js, the file to paste into Cloudflare.
Run it again after adding a widget to marketplace/, so people can like the new one."""
import base64, json, pathlib
d = pathlib.Path(__file__).parent
s = (d / "worker.src.js").read_text("utf-8")
run = (d / "run.html").read_text("utf-8").replace("@@ICONS@@", base64.b64encode((d / "icons.png").read_bytes()).decode())
own = [w["id"] for w in json.loads((d.parent / "marketplace/index.json").read_text("utf-8"))["widgets"]]
for name, value in (("SITE", (d / "site.html").read_text("utf-8")), ("RUN", run), ("ADMIN", (d / "admin.html").read_text("utf-8")), ("OWN", own)):
    mark = '"@@' + name + '@@"'
    assert s.count(mark) == 1
    s = s.replace(mark, json.dumps(value, ensure_ascii=False))
(d / "worker.js").write_text(s, "utf-8")
print("worker.js is ready")
