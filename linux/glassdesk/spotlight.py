"""GlassDesk 3.3 for Linux: Spotlight (Super + Space, or Ctrl + Shift + Space).

A glass search pill with four round buttons (Apps, Files, Actions, Clipboard). Find apps, files on your desktop,
in your folders and the ones you opened lately, GlassDesk and system actions, do quick math, or search the web.
"""
import os, time, urllib.parse
from xml.etree import ElementTree
import cairo
from gi.repository import Gdk, GLib, Gtk, Pango, PangoCairo

from . import core, winlist, macglass
from .macglass import MacWindow, now, ease, draw_surface
from .glass import rounded, fill_round, text
from .apps import TextInput, draw_field

MODES = [("all", "Everything"), ("apps", "Apps"), ("files", "Files"), ("actions", "Actions"), ("clip", "Clipboard")]


class Result:
    __slots__ = ("kind", "title", "sub", "icon", "run", "score")

    def __init__(self, kind, title, sub, icon, run, score=0):
        self.kind, self.title, self.sub, self.icon, self.run, self.score = kind, title, sub, icon, run, score


def recent_files(limit=200):
    path = os.path.join(GLib.get_user_data_dir(), "recently-used.xbel")
    out = []
    try:
        root = ElementTree.parse(path).getroot()
        for b in root.findall("bookmark"):
            href = b.get("href", "")
            if href.startswith("file://"):
                p = urllib.parse.unquote(href[7:])
                if os.path.exists(p):
                    out.append((b.get("modified", ""), p))
    except Exception:
        pass
    out.sort(reverse=True)
    return [p for _m, p in out[:limit]]


def folder_files(limit=4000):
    """Files in your usual folders (one level down), for searching by name."""
    homes = []
    for d in (GLib.UserDirectory.DIRECTORY_DESKTOP, GLib.UserDirectory.DIRECTORY_DOCUMENTS, GLib.UserDirectory.DIRECTORY_DOWNLOAD,
              GLib.UserDirectory.DIRECTORY_PICTURES, GLib.UserDirectory.DIRECTORY_MUSIC, GLib.UserDirectory.DIRECTORY_VIDEOS):
        p = GLib.get_user_special_dir(d)
        if p and os.path.isdir(p) and os.path.realpath(p) != os.path.realpath(os.path.expanduser("~")):
            homes.append(p)
    out = []
    for h in homes:
        try:
            for n in os.listdir(h):
                if n.startswith("."):
                    continue
                p = os.path.join(h, n)
                out.append(p)
                if os.path.isdir(p) and len(out) < limit:
                    try:
                        for m in os.listdir(p)[:200]:
                            if not m.startswith("."):
                                out.append(os.path.join(p, m))
                    except Exception:
                        pass
                if len(out) >= limit:
                    return out
        except Exception:
            continue
    return out


class Spotlight(MacWindow):
    def __init__(self, app, mac):
        super().__init__(app, "panel", focus=True)
        self.mac = mac
        self.set_type_hint(Gdk.WindowTypeHint.DIALOG)
        self.set_keep_above(True)
        self.q = TextInput()
        self.mode = "all"
        self.results = []
        self.sel = 0
        self.hot = None
        self.hits = []
        self.files = []
        self.t0 = now()
        self.caret = True
        self.closing = False
        self._had_focus = False
        self.connect("key-press-event", self._key)
        self.connect("motion-notify-event", self._motion)
        self.connect("button-press-event", self._press)
        self.connect("leave-notify-event", lambda *a: (setattr(self, "hot", None), self.queue_draw()))
        self.connect("focus-in-event", lambda *a: setattr(self, "_had_focus", True))
        self.connect("focus-out-event", self._focus_out)
        self._blink = GLib.timeout_add(530, lambda: (setattr(self, "caret", not self.caret), self.queue_draw(), True)[2])
        self.connect("destroy", lambda *a: GLib.source_remove(self._blink))
        core.in_background(lambda: list(dict.fromkeys(recent_files() + folder_files())), lambda r, err=None: (setattr(self, "files", r or []), self.search()))

    # ---- size and place
    def pill(self):
        T = self.T
        return T.s(640), T.s(54)

    def open(self):
        T = self.T
        g = macglass.monitor_geometry()
        pw, ph = self.pill()
        btn = T.s(46)
        self.W_ = int(pw + 4 * (btn + T.s(10)) + T.s(24))
        self.x0 = g.x + (g.width - self.W_) // 2
        self.y0 = g.y + int(g.height * 0.2)
        self._resize()
        self.t0 = now()
        self.show_all()
        self.present_with_time(Gtk.get_current_event_time() or 0)
        self.animate()

    def _resize(self):
        T = self.T
        pw, ph = self.pill()
        rows = min(9, len(self.results))
        h = int(ph + T.s(24) + (T.s(16) + rows * T.s(46) if rows else 0) + T.s(10))
        self.place(self.x0, self.y0, self.W_, h)

    def step(self, dt):
        return now() - self.t0 < 0.3

    def _focus_out(self, *a):
        if self._had_focus and now() - self.t0 > 0.6:
            self.close()
        return False

    def close(self):
        if self.closing:
            return
        self.closing = True
        if self.mac.spot is self:
            self.mac.spot = None
        self.hide()
        GLib.idle_add(lambda: (self.destroy(), False)[1])

    # ---- searching
    def actions(self):
        m, app = self.mac, self.app
        acts = [
            ("Applications", "launchpad apps", app.show_apps, "view-app-grid"),
            ("Control Center", "wifi bluetooth sound volume dark", m.toggle_cc, "preferences-system"),
            ("Widgets", "widget panel calendar weather", m.toggle_widget_panel, "x-office-calendar"),
            ("GlassDesk Settings", "preferences options", app.show_settings, "preferences-desktop"),
            ("Show or hide all panels", "hide fences widgets toggle", app.toggle_all, "view-conceal"),
            ("Peek at the desktop", "peek desktop", app.peek, "user-desktop"),
            ("Tidy up the desktop", "cleanup clean", app.show_cleanup, "edit-clear-all"),
            ("Organize my desktop", "organize sort", app.show_organize, "view-sort-ascending"),
            ("Window overview", "mission control expose overview", m.overview, "view-grid"),
            ("Show the desktop", "desktop minimize all", lambda: winlist.show_desktop(True), "user-desktop"),
            ("Take a screenshot", "screenshot capture print", m.screenshot, "camera-photo"),
            ("Dark mode on or off", "dark light theme", m.toggle_dark, "weather-clear-night"),
            ("Empty Trash", "trash bin delete", m.empty_trash, "user-trash-full"),
            ("Restart GlassDesk", "reload restart", m.restart_glassdesk, "view-refresh"),
            ("Lock screen", "lock", lambda: m.power("lock"), "system-lock-screen"),
            ("Sleep", "suspend sleep", lambda: m.power("suspend"), "system-suspend"),
            ("Good to know", "help keys shortcuts tips", app.show_good_to_know, "help-about"),
        ]
        for name, page in (("Wi-Fi settings", "wifi"), ("Bluetooth settings", "bluetooth"), ("Sound settings", "sound"),
                           ("Display settings", "display"), ("Power settings", "power"), ("Wallpaper settings", "background"),
                           ("Network settings", "network"), ("Startup apps", "startup")):
            acts.append((name, "system settings " + page, (lambda p=page: m.system_settings(p)), "preferences-system"))
        return acts

    def search(self):
        q = self.q.text.strip()
        ql = q.lower()
        out = []
        mode = self.mode
        S = self.S
        # math first
        if q and mode in ("all", "actions"):
            from .forms import Calc
            v = Calc.eval(q)
            if v is not None:
                s = ("%.10g" % v)
                out.append(Result("math", "= " + s, "Enter copies it", "accessories-calculator",
                                  lambda s=s: Gtk.Clipboard.get(Gdk.SELECTION_CLIPBOARD).set_text(s, -1), 100))
        if mode in ("all", "apps"):
            for a in winlist.Catalog.apps():
                n = a.name.lower()
                if not ql:
                    if mode != "apps":
                        continue
                    sc = 1
                elif n.startswith(ql):
                    sc = 60
                elif any(w.startswith(ql) for w in n.split()):
                    sc = 45
                elif ql in n:
                    sc = 30
                elif ql in a.exe or ql in (a.comment or "").lower():
                    sc = 12
                else:
                    continue
                out.append(Result("app", a.name, a.category if a.category != "Other" else "Application", a,
                                  (lambda a=a: (a.launch(), self.mac.bounce_app(a.id))), sc))
        if mode in ("all", "files"):
            seen = set()
            pool = [it.path for it in self.app.organizer.all_items()] + self.files
            for p in pool:
                if p in seen:
                    continue
                seen.add(p)
                n = os.path.basename(p).lower()
                if not ql:
                    if mode != "files" or len(out) > 60:
                        continue
                    sc = 1
                elif n.startswith(ql):
                    sc = 40
                elif ql in n:
                    sc = 22
                else:
                    continue
                out.append(Result("file", os.path.basename(p), _short(os.path.dirname(p)), p, (lambda p=p: core.open_path(p)), sc))
        if mode in ("all", "actions"):
            for name, kw, fn, icon in self.actions():
                n = name.lower()
                if not ql:
                    if mode != "actions":
                        continue
                    sc = 1
                elif n.startswith(ql) or any(w.startswith(ql) for w in kw.split()):
                    sc = 35
                elif ql in n or ql in kw:
                    sc = 18
                else:
                    continue
                out.append(Result("action", name, "Action", icon, fn, sc))
        if mode in ("all", "clip"):
            cw = self.app.widgets.get("show_clip")
            for t, _when in (getattr(cw, "items", None) or [])[:40]:
                tl = t.lower()
                if ql and ql not in tl:
                    continue
                if not ql and mode != "clip":
                    continue
                one = " ".join(t.split())[:120]
                out.append(Result("clip", one, "Clipboard · Enter copies it", "edit-paste",
                                  (lambda t=t: Gtk.Clipboard.get(Gdk.SELECTION_CLIPBOARD).set_text(t, -1)), 10 if ql else 1))
        out.sort(key=lambda r: -r.score)
        out = out[:40]
        if q and mode == "all":
            out.append(Result("web", "Search the web for “%s”" % q, "Opens your browser", "web-browser",
                              lambda: core.open_path("https://www.google.com/search?q=" + urllib.parse.quote(q)), 0))
        self.results = out
        self.sel = 0
        if self.get_window() is not None:
            self._resize()
        self.queue_draw()

    # ---- painting
    def paint(self, cr):
        T = self.T
        a = self.get_allocation()
        w = a.width
        k = ease((now() - self.t0) / 0.18)
        look = macglass.look_of(self.S)
        dark = T.dark if look not in ("dark", "light") else look == "dark"
        fg = (1, 1, 1, 0.95) if dark else (0.05, 0.05, 0.07, 0.92)
        sub = (fg[0], fg[1], fg[2], 0.58)
        cr.push_group()
        self.hits = []
        pw, ph = self.pill()
        px, py = T.s(12), T.s(10)
        macglass.shadow(cr, px, py, pw, ph, ph / 2, 0.9, 14)
        self.glass.paint(cr, self.app, px, py, pw, ph, ph / 2, self.pos[0] + px, self.pos[1] + py, light_mode=self.app.light_mode, dark=dark)
        ic = ph * 0.38
        from .topbar import ico_search
        ico_search(cr, px + ph * 0.38, py + (ph - ic) / 2, ic, (fg[0], fg[1], fg[2], 0.7))
        tx = px + ph * 0.38 + ic + T.s(12)
        if self.q.text:
            tw, _ = text(cr, self.q.text, tx, py, pw - (tx - px) - T.s(20), size=T.s(15), color=fg, h=ph, valign="middle")
        else:
            tw = 0
            label = "Spotlight Search" if self.mode == "all" else "Search " + dict(MODES)[self.mode]
            text(cr, label, tx, py, pw - (tx - px) - T.s(20), size=T.s(15), color=(fg[0], fg[1], fg[2], 0.45), h=ph, valign="middle")
        if self.caret:
            cr.rectangle(tx + tw + 1, py + ph * 0.28, T.s(1.6), ph * 0.44)
            cr.set_source_rgba(T.accent[0], T.accent[1], T.accent[2], 1)
            cr.fill()
        # the four round buttons
        bs = T.s(46)
        bx = px + pw + T.s(10)
        for i, (m, label) in enumerate(MODES[1:]):
            cx = bx + i * (bs + T.s(10))
            cy = py + (ph - bs) / 2
            on = self.mode == m
            hot = self.hot == ("mode", m)
            self.glass_btn(cr, cx, cy, bs, on, hot, dark)
            _mode_icon(cr, m, cx + bs * 0.3, cy + bs * 0.3, bs * 0.4, (1, 1, 1, 1) if on else fg)
            self.hits.append(((cx, cy, bs, bs), ("mode", m)))
        # results
        if self.results:
            ry = py + ph + T.s(12)
            rows = min(9, len(self.results))
            rh = rows * T.s(46) + T.s(16)
            macglass.shadow(cr, px, ry, pw, rh, T.s(20), 0.9, 14)
            self.glass.paint(cr, self.app, px, ry, pw, rh, T.s(20), self.pos[0] + px, self.pos[1] + ry, light_mode=self.app.light_mode, dark=dark)
            if look == "liquid":
                fill_round(cr, px, ry, pw, rh, T.s(20), (0.05, 0.06, 0.09, 0.4) if dark else (1, 1, 1, 0.45))
            top = max(0, min(self.sel - 4, len(self.results) - rows))
            for j in range(rows):
                i = top + j
                r = self.results[i]
                y = ry + T.s(8) + j * T.s(46)
                if i == self.sel or self.hot == ("row", i):
                    fill_round(cr, px + T.s(8), y, pw - T.s(16), T.s(44), T.s(12),
                               (T.accent + (0.9,)) if i == self.sel else ((1, 1, 1, 0.12) if dark else (0, 0, 0, 0.06)))
                c = (1, 1, 1, 1) if i == self.sel else fg
                c2 = (1, 1, 1, 0.8) if i == self.sel else sub
                isz = T.s(28)
                if r.kind == "app":
                    s = macglass.app_icon(r.icon, int(isz * 1.4), self.S)
                elif r.kind == "file":
                    s = winlist.file_icon(r.icon, int(isz * 1.4))
                else:
                    s = winlist.themed_icon(r.icon, int(isz * 1.4))
                draw_surface(cr, s, px + T.s(18), y + (T.s(44) - isz) / 2, isz, isz)
                text(cr, r.title, px + T.s(58), y, pw - T.s(280), size=T.s(11), bold=(r.kind == "math"), color=c, h=T.s(44), valign="middle")
                text(cr, r.sub, px + pw - T.s(230), y, T.s(210), size=T.s(9), color=c2, align="right", h=T.s(44), valign="middle")
                self.hits.append(((px + T.s(8), y, pw - T.s(16), T.s(44)), ("row", i)))
        cr.pop_group_to_source()
        cr.paint_with_alpha(k)

    def glass_btn(self, cr, x, y, s, on, hot, dark):
        T = self.T
        macglass.shadow(cr, x, y, s, s, s / 2, 0.7, 8)
        if on:
            cr.arc(x + s / 2, y + s / 2, s / 2, 0, 6.2832)
            cr.set_source_rgba(*(T.accent + (0.95,)))
            cr.fill()
            macglass.Glass._edge(cr, x, y, s, s, s / 2, True, 0.8)
        else:
            self.glass.paint(cr, self.app, x, y, s, s, s / 2, self.pos[0] + x, self.pos[1] + y, light_mode=self.app.light_mode, dark=dark)
            if hot:
                cr.arc(x + s / 2, y + s / 2, s / 2, 0, 6.2832)
                cr.set_source_rgba(1, 1, 1, 0.14)
                cr.fill()

    # ---- the mouse and keys
    def hit(self, x, y):
        for (hx, hy, hw, hh), k in reversed(self.hits):
            if hx <= x < hx + hw and hy <= y < hy + hh:
                return k
        return None

    def _motion(self, _w, e):
        h = self.hit(e.x, e.y)
        if h != self.hot:
            self.hot = h
            self.queue_draw()
        return True

    def _press(self, _w, e):
        h = self.hit(e.x, e.y)
        if h is None:
            return True
        if h[0] == "mode":
            self.mode = "all" if self.mode == h[1] else h[1]
            self.search()
        elif h[0] == "row":
            self.sel = h[1]
            self.run()
        return True

    def run(self):
        if not self.results:
            return
        r = self.results[self.sel]
        self.close()
        try:
            r.run()
        except Exception as e:
            core.log("spotlight run: %s" % e)

    def _key(self, _w, e):
        k = e.keyval
        if k == Gdk.KEY_Escape:
            if self.q.text:
                self.q.text = ""
                self.search()
            else:
                self.close()
            return True
        if k in (Gdk.KEY_Return, Gdk.KEY_KP_Enter):
            self.run()
            return True
        if k == Gdk.KEY_Down and self.results:
            self.sel = min(len(self.results) - 1, self.sel + 1)
            self.queue_draw()
            return True
        if k == Gdk.KEY_Up and self.results:
            self.sel = max(0, self.sel - 1)
            self.queue_draw()
            return True
        if k in (Gdk.KEY_Tab, Gdk.KEY_ISO_Left_Tab):
            names = [m for m, _l in MODES]
            i = names.index(self.mode)
            i = (i + (-1 if k == Gdk.KEY_ISO_Left_Tab else 1)) % len(names)
            self.mode = names[i]
            self.search()
            return True
        if self.q.key(e):
            self.caret = True
            self.search()
            return True
        return False


def _short(p):
    h = os.path.expanduser("~")
    return "~" + p[len(h):] if p.startswith(h) else p


def _mode_icon(cr, m, x, y, s, c):
    from .topbar import _ico_grid
    cr.set_source_rgba(*c)
    if m == "apps":
        _ico_grid(cr, x, y, s, c)
    elif m == "files":
        cr.move_to(x + s * 0.2, y)
        cr.line_to(x + s * 0.62, y)
        cr.line_to(x + s * 0.85, y + s * 0.24)
        cr.line_to(x + s * 0.85, y + s)
        cr.line_to(x + s * 0.2, y + s)
        cr.close_path()
        cr.set_line_width(s * 0.1)
        cr.set_line_join(1)
        cr.stroke()
    elif m == "actions":
        cr.move_to(x + s * 0.6, y)
        cr.line_to(x + s * 0.2, y + s * 0.56)
        cr.line_to(x + s * 0.48, y + s * 0.56)
        cr.line_to(x + s * 0.38, y + s)
        cr.line_to(x + s * 0.82, y + s * 0.42)
        cr.line_to(x + s * 0.52, y + s * 0.42)
        cr.close_path()
        cr.fill()
    elif m == "clip":
        rounded(cr, x + s * 0.15, y + s * 0.1, s * 0.7, s * 0.9, s * 0.1)
        cr.set_line_width(s * 0.1)
        cr.stroke()
        rounded(cr, x + s * 0.32, y, s * 0.36, s * 0.2, s * 0.06)
        cr.fill()
