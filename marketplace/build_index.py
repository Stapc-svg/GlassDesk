#!/usr/bin/env python3
"""Checks every widget in marketplace/widgets and writes marketplace/index.json.

Runs by itself on GitHub (.github/workflows/marketplace.yml). By hand:  python3 marketplace/build_index.py [--check]
Only needs Python. It never runs a widget's code, it only reads the file."""
import hashlib, json, os, re, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
FOLDER = os.path.join(HERE, "widgets")
# widgets that need GlassDesk 3.8 for Windows. They are in a list of their own, so older versions and Linux don't show them.
# One with the same name as a widget in the other folder takes its place in the new version
LIVE = os.path.join(HERE, "live")
FEATURED = ["world-clock", "habits", "pixel-weather", "fish-tank"]
CATEGORIES = ["Time", "Productivity", "System", "Weather", "Finance", "News", "Health", "Fun", "Other"]
MAX_BYTES = 3 * 1024 * 1024


def read(path):
    """The lines before the first [block]: name=value, with \\n and \\\\ escaped."""
    with open(path, "rb") as f:
        raw = f.read()
    keys = {}
    for line in raw.decode("utf-8").split("\n"):
        line = line.rstrip("\r")
        if line == "[block]":
            keys["_blocks"] = True
            break
        name, eq, value = line.partition("=")
        if eq:
            keys[name] = re.sub(r"\\(.)", lambda m: "\n" if m.group(1) == "n" else m.group(1), value)
    return raw, keys


def problems(name, raw, k):
    out = []
    if not re.fullmatch(r"[a-z0-9]+(-[a-z0-9]+)*\.glasswidget", name) or len(name) > 60:
        out.append("the file name should be like my-widget.glasswidget (small letters, numbers and -)")
    if len(raw) > MAX_BYTES:
        out.append("the file is over 3 MB")
    if k.get("GlassWidget") != "1":
        out.append("this isn't a GlassDesk widget file")
    for need in ("Name", "Author", "About"):
        if not k.get(need, "").strip():
            out.append(f"{need} is missing (use “Share in the marketplace” in GlassDesk)")
    if k.get("Category") not in CATEGORIES:
        out.append("Category should be one of: " + ", ".join(CATEGORIES))
    if not k.get("Code") and not k.get("_blocks"):
        out.append("the widget is empty")
    if not re.fullmatch(r"\d{2,4},\d{2,4}", k.get("Size", "")):
        out.append("Size is missing")
    if len(k.get("Code", "")) > 200000:
        out.append("the code is too long")
    for site in filter(None, k.get("Sites", "").split("|")):
        if not re.fullmatch(r"[a-z0-9-]+(\.[a-z0-9-]+)+", site) or re.fullmatch(r"[0-9.]+", site):
            out.append(f"“{site}” isn't a plain site name")
    for bad in ("Imported", "Allowed", "Store", "StoreHash"):
        if bad in k:
            out.append(f"“{bad}” shouldn't be in a shared file")
    return out


def added(path):
    """The day the file first came in, from git."""
    try:
        days = subprocess.run(["git", "log", "--diff-filter=A", "--follow", "--format=%as", "--", path], capture_output=True, text=True, cwd=HERE).stdout.split()
        return days[-1] if days else ""
    except OSError:
        return ""


def folder(where):
    """The widgets in a folder, and how many of them have to be fixed."""
    widgets, bad = [], 0
    for name in sorted(n for n in os.listdir(where) if n.endswith(".glasswidget") or where == FOLDER):
        path = os.path.join(where, name)
        try:
            raw, k = read(path)
            wrong = problems(name, raw, k)
        except (UnicodeDecodeError, OSError) as e:
            wrong = [f"can't be read: {e}"]
        if wrong:
            bad += 1
            print(f"✗ {name}")
            for w in wrong:
                print(f"    {w}")
            continue
        w, h = k["Size"].split(",")
        wid = name[: -len(".glasswidget")]
        entry = {"id": wid, "name": k["Name"], "author": k["Author"], "about": k["About"], "category": k["Category"], "w": int(w), "h": int(h),
                 "bytes": len(raw), "sha256": hashlib.sha256(raw).hexdigest(), "added": added(path)}
        if wid in FEATURED and not (where == FOLDER and os.path.exists(os.path.join(LIVE, name))):
            entry["featured"] = True
        widgets.append(entry)
        extra = [s for s in (k.get("Sites"), k.get("Uses")) if s]
        print(f"✓ {name}  {k['Name']}" + (f"   uses: {', '.join(extra)}" if extra else ""))
    return widgets, bad


def main():
    (widgets, bad), (live, more) = folder(FOLDER), folder(LIVE)
    bad += more
    if bad:
        print(f"\n{bad} widget(s) need fixing.")
        return 1
    if "--check" not in sys.argv:
        with open(os.path.join(HERE, "index.json"), "w", encoding="utf-8", newline="\n") as f:
            json.dump({"version": 1, "widgets": widgets, "live": live}, f, ensure_ascii=False, indent=1)
            f.write("\n")
    print(f"\n{len(widgets)} widgets and {len(live)} live ones, all fine.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
