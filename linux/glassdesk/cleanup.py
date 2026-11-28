"""GlassDesk 2.2 for Linux: smart cleanup.

Finds old screenshots, installers downloaded weeks ago, desktop files you haven't opened in two months
and huge old downloads. NOTHING moves on its own: GlassDesk shows the list and files move only after
you press Tidy. Files go to plain folders (Old screenshots, Old installers, Old desktop files), big files
to the Trash, and Undo puts the moved files back.
"""
import datetime, json, os, shutil, time
import cairo
from gi.repository import Gdk, Gio

from . import core
from .forms import GlassForm
from .glass import text, fill_round, rounded

DAY = 86400
INSTALLERS = (".deb", ".rpm", ".appimage", ".flatpakref", ".run", ".snap", ".exe", ".msi", ".pkg.tar.zst")
SHOT_PREFIX = ("screenshot", "screen shot", "capture", "snip")
IMAGE = (".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp")
UNDO_FILE = os.path.join(core.CONFIG_DIR, "cleanup-undo.json")


def folders():
    pics = core.xdg_dir("PICTURES", "Pictures")
    dl = core.xdg_dir("DOWNLOAD", "Downloads")
    return {"pictures": pics, "downloads": dl, "desktop": core.desktop_dir(),
            "shots": os.path.join(pics, "Screenshots"),
            "t_shots": os.path.join(pics, "Old screenshots"), "t_inst": os.path.join(dl, "Old installers"),
            "t_desk": os.path.join(core.desktop_dir(), "Old desktop files")}


class Item:
    def __init__(self, path, rule, target, st):
        self.path, self.rule, self.target = path, rule, target
        self.size, self.when = st.st_size, st.st_mtime
        self.name = os.path.basename(path)


def scan(S):
    """Finds what could be tidied. Reads names and dates only; changes nothing."""
    f = folders()
    now = time.time()
    out, seen = [], set()

    def look(folder, rule_of):
        try:
            names = os.listdir(folder)
        except Exception:
            return
        for n in names:
            p = os.path.join(folder, n)
            if n.startswith(".") or p in seen or not os.path.isfile(p) or os.path.islink(p):
                continue
            try:
                st = os.stat(p)
            except Exception:
                continue
            r = rule_of(n.lower(), st)
            if r:
                seen.add(p)
                out.append(Item(p, r, {"shots": f["t_shots"], "installers": f["t_inst"], "desktop": f["t_desk"]}.get(r), st))

    age = lambda st: (now - st.st_mtime) / DAY
    if S.get("clean_shots", True):
        look(f["shots"], lambda n, st: "shots" if n.endswith(IMAGE) and age(st) > 14 else None)
        shot = lambda n, st: "shots" if n.startswith(SHOT_PREFIX) and n.endswith(IMAGE) and age(st) > 14 else None
        look(f["desktop"], shot)
        look(f["downloads"], shot)
        if not os.path.isdir(f["shots"]):
            look(f["pictures"], shot)
    if S.get("clean_big", True):
        look(f["downloads"], lambda n, st: "big" if st.st_size > 500 * 1048576 and age(st) > 30 else None)
    if S.get("clean_installers", True):
        look(f["downloads"], lambda n, st: "installers" if n.endswith(INSTALLERS) and age(st) > 14 else None)
    if S.get("clean_desktop", True):
        look(f["desktop"], lambda n, st: None if n.endswith(".desktop") else
             "desktop" if (now - max(st.st_mtime, st.st_atime)) / DAY > 60 else None)
    out.sort(key=lambda it: it.when)
    return out


def _free(path):
    if not os.path.exists(path):
        return path
    base, ext = os.path.splitext(path)
    i = 2
    while os.path.exists("%s (%d)%s" % (base, i, ext)):
        i += 1
    return "%s (%d)%s" % (base, i, ext)


def apply(items):
    """Moves (or trashes) the ticked files. Returns (moved, bytes sent to the Trash)."""
    done, trashed, log = 0, 0, []
    for it in items:
        try:
            if not os.path.exists(it.path):
                continue
            if it.target is None:
                Gio.File.new_for_path(it.path).trash(None)
                trashed += it.size
                done += 1
                continue
            os.makedirs(it.target, exist_ok=True)
            to = _free(os.path.join(it.target, it.name))
            shutil.move(it.path, to)
            log.append([it.path, to])
            done += 1
        except Exception as e:
            core.log("cleanup: %s" % e)
    try:
        os.makedirs(core.CONFIG_DIR, exist_ok=True)
        with open(UNDO_FILE, "w") as fh:
            json.dump(log, fh)
    except Exception:
        pass
    return done, trashed


def can_undo():
    try:
        with open(UNDO_FILE) as fh:
            return bool(json.load(fh))
    except Exception:
        return False


def undo():
    """Puts the files from the last tidy-up back where they were."""
    n = 0
    try:
        with open(UNDO_FILE) as fh:
            log = json.load(fh)
    except Exception:
        return 0
    for src, to in log:
        try:
            if os.path.exists(to) and not os.path.exists(src):
                shutil.move(to, src)
                n += 1
            d = os.path.dirname(to)
            if os.path.isdir(d) and not os.listdir(d):
                os.rmdir(d)
        except Exception:
            pass
    try:
        os.remove(UNDO_FILE)
    except Exception:
        pass
    return n


def ago(when):
    d = (time.time() - when) / DAY
    if d >= 60:
        return "%d months old" % (d // 30)
    if d >= 14:
        return "%d weeks old" % (d // 7)
    return "%d days old" % d


def size(b):
    if b >= 1024 ** 3:
        return "%.1f GB" % (b / 1024 ** 3)
    if b >= 1048576:
        return "%d MB" % (b / 1048576)
    return "%d KB" % max(1, b // 1024)


def remind(app):
    """Once a week, when smart cleanup is on and there's a lot to tidy: a notification."""
    S = app.settings
    if not S.get("smart_cleanup"):
        return
    last = S.get("clean_last_ask") or ""
    if last and (datetime.date.today() - datetime.date.fromisoformat(last)).days < 7:
        return
    def done(items, err):
        if items and len(items) >= 5:
            S["clean_last_ask"] = datetime.date.today().isoformat()
            S.save()
            core.notify("GlassDesk can tidy %d old files" % len(items), "Nothing moves until you say yes. Open it from the GlassDesk menu: Tidy up old files…")
    core.in_background(lambda: scan(S), done)


GROUPS = (("shots", "Old screenshots", "Older than 2 weeks · go to Pictures › Old screenshots"),
          ("installers", "Old installers", "Downloaded over 2 weeks ago · go to Downloads › Old installers"),
          ("desktop", "Desktop files you haven't opened in 2 months", "Go to a folder on your desktop: Old desktop files"),
          ("big", "Big old downloads", "Over 500 MB and a month old · go to the Trash (only the ones you tick)"))


class CleanupWindow(GlassForm):
    """Every file, ticked or not, grouped by why it was found."""

    def __init__(self, app, items):
        super().__init__(app, int(760 * app.theme.base_scale), int(640 * app.theme.base_scale), "Tidy up old files")
        self.set_keep_above(True)
        self.groups = []
        for rule, title, where in GROUPS:
            its = [it for it in items if it.rule == rule]
            if its:
                self.groups.append({"rule": rule, "title": title, "where": where, "items": its, "open": len(its) <= 6})
        self.on = {it.path for g in self.groups if g["rule"] != "big" for it in g["items"]}
        self.scroll, self.content_h = 0, 0
        self.done_text = None

    def draggable(self, x, y):
        return y < self.s(104)

    def body(self):
        pad = self.s(26)
        return pad, self.s(104), self.W - 2 * pad, self.H - self.s(70) - self.s(112)

    def check(self, cr, x, y, d, state, square):
        T = self.T
        rounded(cr, x, y, d, d, self.s(5) if square else d / 2)
        if state:
            g = cairo.LinearGradient(x, y, x + d, y + d)
            g.add_color_stop_rgb(0, *T.accent)
            g.add_color_stop_rgb(1, *T.accent2)
            cr.set_source(g)
            cr.fill()
        else:
            cr.set_source_rgba(*((0, 0, 0, 0.16) if T.dark else (1, 1, 1, 0.6)))
            cr.fill_preserve()
            cr.set_source_rgba(*(self.text_c[:3] + (0.45,)))
            cr.set_line_width(self.s(1.4))
            cr.stroke()
        cr.set_source_rgba(1, 1, 1, 1)
        cr.set_line_width(self.s(1.8))
        cr.set_line_cap(cairo.LINE_CAP_ROUND)
        if state == 2:
            cr.move_to(x + d * 0.27, y + d * 0.52); cr.line_to(x + d * 0.44, y + d * 0.68); cr.line_to(x + d * 0.74, y + d * 0.34)
            cr.stroke()
        elif state == 1:
            cr.move_to(x + d * 0.3, y + d / 2); cr.line_to(x + d * 0.7, y + d / 2)
            cr.stroke()

    def paint(self, cr):
        T = self.T
        tc, sc = self.text_c, self.sub_c
        pad = self.s(26)
        text(cr, "Tidy up old files", pad, self.s(22), self.W - 2 * pad, size=self.s(18), bold=True, color=tc)
        text(cr, "Nothing has moved. Untick anything you want to keep, then press Tidy.", pad, self.s(56), self.W - 2 * pad - self.s(60), size=self.s(10), color=sc)
        text(cr, "Files go to folders you can open any time, and Undo puts them back.", pad, self.s(76), self.W - 2 * pad - self.s(60), size=self.s(10), color=sc)
        self.close_x(cr, self.W - self.s(50), self.s(16), self.s(36))
        ft = self.H - self.s(70)
        bh2 = self.s(40)
        y2 = ft + (self.H - ft - bh2) / 2
        if self.done_text:
            text(cr, self.done_text, pad, self.H / 2 - self.s(40), self.W - 2 * pad, size=self.s(14), bold=True, color=tc, align="center")
            text(cr, "Changed your mind? Undo puts every moved file back.", pad, self.H / 2 - self.s(10), self.W - 2 * pad, size=self.s(10.5), color=sc, align="center")
            self.accent_button(cr, self.W - pad - self.s(140), y2, self.s(140), bh2, "Done", self.finish)
            self.plain_button(cr, self.W - pad - self.s(272), y2, self.s(120), bh2, "Undo", self.do_undo)
            return
        bx, by_, bw, bh = self.body()
        cr.save()
        cr.rectangle(bx, by_, bw, bh)
        cr.clip()
        y = by_ - self.scroll
        rowh, gap = self.s(36), self.s(14)
        for g in self.groups:
            ch = self.s(64) + (len(g["items"]) * rowh + self.s(8) if g["open"] else 0)
            cy = y
            y += ch + gap
            if cy + ch < by_ or cy > by_ + bh:
                continue
            self.chip(cr, bx, cy, bw - self.s(10), ch, self.s(14))
            n = sum(1 for it in g["items"] if it.path in self.on)
            tot = sum(it.size for it in g["items"] if it.path in self.on)
            self.check(cr, bx + self.s(16), cy + self.s(16), self.s(20), 2 if n == len(g["items"]) else 1 if n else 0, True)
            if cy >= by_ - 1:
                self.hit(bx, cy, self.s(48), self.s(52), lambda g=g: self.toggle_group(g))
                self.hit(bx + self.s(48), cy, bw - self.s(58), self.s(56), lambda g=g: (g.__setitem__("open", not g["open"]), self.queue_draw()))
            text(cr, g["title"], bx + self.s(48), cy + self.s(10), bw - self.s(260), size=self.s(11), bold=True, color=tc)
            text(cr, g["where"], bx + self.s(48), cy + self.s(32), bw - self.s(80), size=self.s(9), color=sc)
            pw = self.s(150)
            fill_round(cr, bx + bw - self.s(10) - pw - self.s(46), cy + self.s(12), pw, self.s(24), self.s(12), T.accent + (0.25,))
            text(cr, "%d / %d · %s" % (n, len(g["items"]), size(tot)), bx + bw - self.s(10) - pw - self.s(46), cy + self.s(12), pw,
                 size=self.s(8.5), color=tc, align="center", h=self.s(24), valign="middle")
            text(cr, "⌃" if g["open"] else "⌄", bx + bw - self.s(48), cy + self.s(10), self.s(30), size=self.s(12), color=sc, align="center")
            if not g["open"]:
                continue
            for i, it in enumerate(g["items"]):
                ry = cy + self.s(58) + i * rowh
                if ry + rowh < by_ or ry > by_ + bh:
                    continue
                on = it.path in self.on
                if self.hot(bx + self.s(8), ry, bw - self.s(26), rowh):
                    fill_round(cr, bx + self.s(8), ry, bw - self.s(26), rowh, self.s(8), (1, 1, 1, 0.07) if T.dark else (0, 0, 0, 0.05))
                self.check(cr, bx + self.s(18), ry + (rowh - self.s(17)) / 2, self.s(17), 2 if on else 0, False)
                text(cr, it.name, bx + self.s(48), ry, bw - self.s(270), size=self.s(9.8), color=tc if on else sc, h=rowh, valign="middle")
                text(cr, ago(it.when) + "  ·  " + size(it.size), bx + bw - self.s(230), ry, self.s(200), size=self.s(9), color=sc,
                     align="right", h=rowh, valign="middle")
                top, bot = max(ry, by_), min(ry + rowh, by_ + bh)
                if bot > top:
                    self.hit(bx + self.s(8), top, bw - self.s(26), bot - top, lambda it=it: self.toggle(it))
        self.content_h = y + self.scroll - by_
        cr.restore()
        cr.rectangle(pad, ft, self.W - 2 * pad, 1)
        cr.set_source_rgba(*((1, 1, 1, 0.1) if T.dark else (0, 0, 0, 0.07)))
        cr.fill()
        chosen = [it for g in self.groups for it in g["items"] if it.path in self.on]
        text(cr, "%d files ticked  ·  %s" % (len(chosen), size(sum(it.size for it in chosen))), pad, ft, self.W / 2,
             size=self.s(9.5), color=sc, h=self.H - ft, valign="middle")
        gw = self.s(180)
        if chosen:
            self.accent_button(cr, self.W - pad - gw, y2, gw, bh2, "Tidy %d files" % len(chosen), self.tidy)
        self.plain_button(cr, self.W - pad - gw - self.s(122), y2, self.s(110), bh2, "Not now", self.finish)

    def toggle(self, it):
        self.on.symmetric_difference_update({it.path})
        self.queue_draw()

    def toggle_group(self, g):
        paths = {it.path for it in g["items"]}
        if paths <= self.on:
            self.on -= paths
        else:
            self.on |= paths
        self.queue_draw()

    def on_scroll(self, dy):
        bh = self.body()[3]
        self.scroll = max(0, min(max(0, self.content_h - bh), self.scroll + dy * self.s(80)))
        self.queue_draw()

    def tidy(self):
        chosen = [it for g in self.groups for it in g["items"] if it.path in self.on]
        n, trashed = apply(chosen)
        self.done_text = "Tidied %d files." % n + (" %s went to the Trash." % size(trashed) if trashed else "")
        self.app.refresh_fences()
        self.queue_draw()

    def do_undo(self):
        n = undo()
        self.app.refresh_fences()
        core.notify("Undone", "%d files are back where they were." % n)
        self.finish()


def review(app):
    """Opens the review window (from the tray menu or Settings)."""
    def done(items, err):
        if not items:
            core.notify("Nothing to tidy", "Your desktop, Downloads and screenshots look tidy already.")
            return
        CleanupWindow(app, items).show_all()
    core.in_background(lambda: scan(app.settings), done)
