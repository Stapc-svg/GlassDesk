#!/usr/bin/env python3
"""Puts site.html into worker.src.js and writes worker.js, the file to paste into Cloudflare."""
import json, pathlib
d = pathlib.Path(__file__).parent
s = (d / "worker.src.js").read_text("utf-8")
assert s.count('"@@SITE@@"') == 1
(d / "worker.js").write_text(s.replace('"@@SITE@@"', json.dumps((d / "site.html").read_text("utf-8"), ensure_ascii=False)), "utf-8")
print("worker.js is ready")
