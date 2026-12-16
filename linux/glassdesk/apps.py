"""GlassDesk 3.3 for Linux: "Applications", the new Launchpad, like the Apps view of macOS 26.

A glass window in the middle of the screen: type to search, category chips, a smoothly scrolling grid,
arrow keys and Tab, a right-click menu, and drag an app onto the dock to keep it there.
"""
import math, os, shutil
import cairo
from gi.repository import Gdk, GLib, Gtk, Pango, PangoCairo

from . import core, winlist, macglass
from .macglass import MacWindow, now, ease, draw_surface
from .glass import rounded, fill_round, text, popup

URI_TARGETS = [Gtk.TargetEntry.new("text/uri-list", 0, 0)]


class TextInput:
    """Just enough typing for a search field: letters, Backspace, Ctrl+Backspace, Ctrl+V, Ctrl+U."""

    def __init__(self):
        self.text = ""

    def key(self, e):
        k = e.keyval
        ctrl = e.state & Gdk.ModifierType.CONTROL_MASK
        if k == Gdk.KEY_BackSpace:
            if ctrl:
                self.text = self.text.rstrip()
                self.text = self.text[: self.text.rfind(" ") + 1] if " " in self.text else ""
            else:
                self.text = self.text[:-1]
            return True
        if ctrl and k in (Gdk.KEY_u, Gdk.KEY_U):
            self.text = ""
            return True
        if ctrl and k in (Gdk.KEY_v, Gdk.KEY_V):
            t = Gtk.Clipboard.get(Gdk.SELECTION_CLIPBOARD).wait_for_text() or ""
            self.text += t.replace("\n", " ")[:200]
            return True
        if ctrl or e.state & Gdk.ModifierType.MOD1_MASK:
            return False
        ch = Gdk.keyval_to_unicode(k)
        if ch and ch >= 32 and ch != 127:
            self.text += chr(ch)
            return True
        return False


def draw_field(win, cr, x, y, w, h, value, placeholder, dark, caret, size=None):
    T = win.T
    size = size or T.s(12)
    fill_round(cr, x, y, w, h, h / 2, (1, 1, 1, 0.14) if dark else (0, 0, 0, 0.07))
    rounded(cr, x + 0.5, y + 0.5, w - 1, h - 1, h / 2)
    cr.set_source_rgba(1, 1, 1, 0.22 if dark else 0.5)
    cr.set_line_width(1)
    cr.stroke()
    fg = (1, 1, 1, 0.95) if dark else (0.05, 0.05, 0.07, 0.92)
    ic = h * 0.42
    from .topbar import ico_search
    ico_search(cr, x + h * 0.38, y + (h - ic) / 2, ic, (fg[0], fg[1], fg[2], 0.6))
    tx = x + h * 0.38 + ic + T.s(8)
    if value:
        tw, th = text(cr, value, tx, y, w - (tx - x) - T.s(14), size=size, color=fg, h=h, valign="middle")
    else:
        tw = 0
        text(cr, placeholder, tx, y, w - (tx - x) - T.s(14), size=size, color=(fg[0], fg[1], fg[2], 0.45), h=h, valign="middle")
    if caret:
        cx = tx + tw + 1
        cr.rectangle(cx, y + h * 0.26, max(1.0, T.s(1.5)), h * 0.48)
        cr.set_source_rgba(T.accent[0], T.accent[1], T.accent[2], 1)
        cr.fill()


class AppsWindow(MacWindow):
    COLS = 6

    def __init__(self, app, mac):
        super().__init__(app, "panel", focus=True)
        self.mac = mac
        self.set_type_hint(Gdk.WindowTypeHint.DIALOG)
        self.set_keep_above(True)
        self.query = TextInput()
        self.cat = "All"
        self.sel = 0
        self.scroll = 0.0
        self.scroll_to = 0.0
        self.hot = None
        self.hits = []
        self.shown = []
        self.t0 = now()
        self.caret = True
        self.closing = False
        self._press = None
        self._drag_app = None
        self._had_focus = False
        self.connect("key-press-event", self._key)
        self.connect("motion-notify-event", self._motion)
        self.connect("button-press-event", self._press_ev)
        self.connect("button-release-event", self._release)
        self.connect("scroll-event", self._scroll)
        self.connect("leave-notify-event", lambda *a: (setattr(self, "hot", None), self.queue_draw()))
        self.connect("focus-in-event", lambda *a: setattr(self, "_had_focus", True))
        self.connect("focus-out-event", self._focus_out)
        self.connect("drag-data-get", self._drag_get)
        self.connect("drag-end", lambda *a: self.close())
        self._blink = GLib.timeout_add(530, self._caret_tick)
        self.connect("destroy", lambda *a: GLib.source_remove(self._blink))

    def _caret_tick(self):
        self.caret = not self.caret
        self.queue_draw()
        return True

    def open(self, query=None):
        T = self.T
        g = macglass.monitor_geometry()
        w, h = int(T.s(800)), int(min(T.s(620), g.height * 0.8))
        self.place(g.x + (g.width - w) // 2, g.y + (g.height - h) // 2, w, h)
        if query:
            self.query.text = query
        self.filter()
        self.t0 = now()
        self.show_all()
        self.present_with_time(Gtk.get_current_event_time() or 0)
        self.animate()

    def _focus_out(self, *a):
        m = getattr(self, "_menu", None)
        if m is not None and m.get_visible():
            return False
        if self._had_focus and self._drag_app is None and now() - self.t0 > 0.6:
            self.close()
        return False

    def close(self):
        if self.closing:
            return
        self.closing = True
        if self.mac.apps_win is self:
            self.mac.apps_win = None
        self.hide()
        GLib.idle_add(lambda: (self.destroy(), False)[1])

    # ---- what shows
    def categories(self):
        have = {a.category for a in winlist.Catalog.apps()}
        return ["All"] + [c for c in winlist.CATEGORY_ORDER if c in have]

    def filter(self):
        q = self.query.text.strip().lower()
        apps = winlist.Catalog.apps()
        if self.cat != "All":
            apps = [a for a in apps if a.category == self.cat]
        if q:
            scored = []
            for a in apps:
                n = a.name.lower()
                if n.startswith(q):
                    s = 0
                elif any(wd.startswith(q) for wd in n.split()):
                    s = 1
                elif q in n:
                    s = 2
                elif q in (a.comment or "").lower() or q in a.exe:
                    s = 3
                else:
                    continue
                scored.append((s, n, a))
            scored.sort(key=lambda x: (x[0], x[1]))
            apps = [a for _s, _n, a in scored]
        self.shown = apps
        self.sel = min(self.sel, max(0, len(apps) - 1))
        self.scroll_to = 0
        self.queue_draw()

    # ---- geometry
    def grid_rect(self):
        a = self.get_allocation()
        T = self.T
        top = T.s(118)
        return T.s(22), top, a.width - T.s(44), a.height - top - T.s(14)

    def cell(self):
        gx, gy, gw, gh = self.grid_rect()
        return gw / self.COLS, self.T.s(118)

    def max_scroll(self):
        gx, gy, gw, gh = self.grid_rect()
        cw, ch = self.cell()
        rows = (len(self.shown) + self.COLS - 1) // self.COLS
        return max(0.0, rows * ch - gh + self.T.s(8))

    def step(self, dt):
        more = now() - self.t0 < 0.3
        ns = macglass.spring_to(self.scroll, self.scroll_to, dt, 14.0)
        if ns != self.scroll:
            self.scroll = ns
            more = True
        return more

    # ---- painting
    def paint(self, cr):
        T = self.T
        a = self.get_allocation()
        w, h = a.width, a.height
        k = ease((now() - self.t0) / 0.2)
        sc = 0.96 + 0.04 * k
        cr.push_group()
        cr.translate(w / 2, h / 2)
        cr.scale(sc, sc)
        cr.translate(-w / 2, -h / 2)
        r = T.s(26)
        macglass.shadow(cr, 0, 0, w, h, r, 1.0, 16)
        look = macglass.look_of(self.S)
        dark = T.dark if look not in ("dark", "light") else look == "dark"
        self.glass.paint(cr, self.app, 0, 0, w, h, r, self.pos[0], self.pos[1], light_mode=self.app.light_mode, dark=dark)
        if look == "liquid":
            fill_round(cr, 0, 0, w, h, r, (0.05, 0.06, 0.09, 0.56) if dark else (1, 1, 1, 0.6))
        fg = (1, 1, 1, 0.95) if dark else (0.05, 0.05, 0.07, 0.92)
        sub = (fg[0], fg[1], fg[2], 0.6)
        self.hits = []
        # title and the search field
        text(cr, "Applications", T.s(26), T.s(20), T.s(300), size=T.s(16), bold=True, color=fg)
        fw = T.s(300)
        draw_field(self, cr, w - fw - T.s(22), T.s(16), fw, T.s(34), self.query.text, "Search", dark, self.caret)
        # category chips
        x = T.s(22)
        y = T.s(66)
        for c in self.categories():
            lay = PangoCairo.create_layout(cr)
            fd = Pango.FontDescription.from_string(T.font)
            fd.set_absolute_size(T.s(9.6) * Pango.SCALE * 1.333)
            fd.set_weight(Pango.Weight.BOLD if c == self.cat else Pango.Weight.MEDIUM)
            lay.set_font_description(fd)
            lay.set_text(c, -1)
            tw, th = lay.get_pixel_size()
            cw = tw + T.s(26)
            if x + cw > w - T.s(20):
                break
            on = c == self.cat
            hot = self.hot == ("cat", c)
            fill_round(cr, x, y, cw, T.s(28), T.s(14),
                       (T.accent + (0.95,)) if on else ((1, 1, 1, 0.2 if hot else 0.1) if dark else (0, 0, 0, 0.1 if hot else 0.05)))
            cr.move_to(x + T.s(13), y + (T.s(28) - th) / 2)
            cr.set_source_rgba(*((1, 1, 1, 1) if on else fg))
            PangoCairo.show_layout(cr, lay)
            cr.new_path()
            self.hits.append(((x, y, cw, T.s(28)), ("cat", c)))
            x += cw + T.s(8)
        # the grid
        gx, gy, gw, gh = self.grid_rect()
        cw, ch = self.cell()
        cr.save()
        cr.rectangle(0, gy - T.s(4), w, gh + T.s(8))
        cr.clip()
        ic = T.s(64)
        first = max(0, int(self.scroll // ch) * self.COLS)
        for i in range(first, len(self.shown)):
            row, col = divmod(i, self.COLS)
            cx = gx + col * cw
            cy = gy + row * ch - self.scroll
            if cy > gy + gh:
                break
            a_ = self.shown[i]
            hot = self.hot == ("app", i)
            if i == self.sel or hot:
                fill_round(cr, cx + T.s(6), cy, cw - T.s(12), ch - T.s(8), T.s(16),
                           (1, 1, 1, 0.2 if i == self.sel else 0.12) if dark else (0, 0, 0, 0.09 if i == self.sel else 0.05))
            pressed = self._press is not None and self._press[2] == ("app", i)
            draw_surface(cr, macglass.app_icon(a_, int(ic * 1.25), self.S), cx + (cw - ic) / 2 + (T.s(2) if pressed else 0),
                         cy + T.s(10) + (T.s(2) if pressed else 0), ic - (T.s(4) if pressed else 0), ic - (T.s(4) if pressed else 0))
            text(cr, a_.name, cx + T.s(8), cy + T.s(80), cw - T.s(16), size=T.s(9.2), color=fg, align="center", wrap=True, lines=2)
            self.hits.append(((cx + T.s(6), cy, cw - T.s(12), ch - T.s(8)), ("app", i)))
        cr.restore()
        if not self.shown:
            text(cr, "No apps found" if self.query.text else "No apps here", 0, gy + T.s(80), w, size=T.s(12), color=sub, align="center")
        # a thin scroll bar
        ms = self.max_scroll()
        if ms > 0:
            bh = max(T.s(30), gh * gh / (gh + ms))
            by = gy + (gh - bh) * (self.scroll / ms)
            fill_round(cr, w - T.s(10), by, T.s(4), bh, T.s(2), (fg[0], fg[1], fg[2], 0.25))
        cr.pop_group_to_source()
        cr.paint_with_alpha(k)

    # ---- the mouse and keys
    def hit(self, x, y):
        for (hx, hy, hw, hh), k in reversed(self.hits):
            if hx <= x < hx + hw and hy <= y < hy + hh:
                return k
        return None

    def _motion(self, _w, e):
        h = self.hit(e.x, e.y)
        if self._press is not None and self._press[2] and self._press[2][0] == "app" and self._drag_app is None:
            if math.hypot(e.x - self._press[0], e.y - self._press[1]) > self.T.s(8):
                self._drag_app = self.shown[self._press[2][1]]
                tl = Gtk.TargetList.new(URI_TARGETS)
                self.drag_begin_with_coordinates(tl, Gdk.DragAction.COPY | Gdk.DragAction.LINK, 1, e, int(e.x), int(e.y))
                self.hide()      # out of the way, so the dock can be reached
                return True
        if h != self.hot:
            self.hot = h
            self.queue_draw()
        return True

    def _press_ev(self, _w, e):
        h = self.hit(e.x, e.y)
        if e.button == 3 and h and h[0] == "app":
            self.menu(self.shown[h[1]], e)
            return True
        if e.button == 1:
            self._press = (e.x, e.y, h)
            self.queue_draw()
        return True

    def _release(self, _w, e):
        if e.button != 1 or self._press is None:
            return True
        h0 = self._press[2]
        self._press = None
        if self._drag_app is not None:
            return True
        h = self.hit(e.x, e.y)
        if h is not None and h == h0:
            if h[0] == "cat":
                self.cat = h[1]
                self.sel = 0
                self.filter()
            elif h[0] == "app":
                self.launch(self.shown[h[1]])
        self.queue_draw()
        return True

    def _scroll(self, _w, e):
        dy = 0.0
        if e.direction == Gdk.ScrollDirection.UP:
            dy = -1
        elif e.direction == Gdk.ScrollDirection.DOWN:
            dy = 1
        elif e.direction == Gdk.ScrollDirection.SMOOTH:
            dy = e.get_scroll_deltas()[2]
        self.scroll_to = max(0.0, min(self.max_scroll(), self.scroll_to + dy * self.T.s(90)))
        self.animate()
        return True

    def _key(self, _w, e):
        k = e.keyval
        n = len(self.shown)
        if k == Gdk.KEY_Escape:
            if self.query.text:
                self.query.text = ""
                self.filter()
            else:
                self.close()
            return True
        if k in (Gdk.KEY_Return, Gdk.KEY_KP_Enter):
            if n:
                self.launch(self.shown[self.sel])
            return True
        moves = {Gdk.KEY_Left: -1, Gdk.KEY_Right: 1, Gdk.KEY_Up: -self.COLS, Gdk.KEY_Down: self.COLS}
        if k in moves and n:
            self.sel = max(0, min(n - 1, self.sel + moves[k]))
            self._reveal()
            return True
        if k in (Gdk.KEY_Tab, Gdk.KEY_ISO_Left_Tab):
            cats = self.categories()
            i = cats.index(self.cat) if self.cat in cats else 0
            i = (i + (-1 if (e.state & Gdk.ModifierType.SHIFT_MASK or k == Gdk.KEY_ISO_Left_Tab) else 1)) % len(cats)
            self.cat = cats[i]
            self.sel = 0
            self.filter()
            return True
        if self.query.key(e):
            self.sel = 0
            self.caret = True
            self.filter()
            return True
        return False

    def _reveal(self):
        gx, gy, gw, gh = self.grid_rect()
        cw, ch = self.cell()
        row = self.sel // self.COLS
        top, bot = row * ch, (row + 1) * ch
        if top < self.scroll_to:
            self.scroll_to = top
        elif bot > self.scroll_to + gh:
            self.scroll_to = bot - gh
        self.animate()

    def launch(self, a):
        a.launch()
        self.mac.bounce_app(a.id)
        self.close()

    def menu(self, a, e):
        from . import dock as D
        S = self.S
        items = D.current_items(S) if S.get("dock_on") else []
        kept = any(r.get("k") == "app" and r.get("id") == a.id for r in items)

        def keep():
            if kept:
                for r in list(items):
                    if r.get("k") == "app" and r.get("id") == a.id:
                        items.remove(r)
            else:
                lefts = [i for i, r in enumerate(items) if r.get("k") not in ("folder", "fence")]
                items.insert((lefts[-1] + 1) if lefts else 0, {"k": "app", "id": a.id})
            S.save()
            self.app.mac_settings_changed()

        def to_desktop():
            if a.path:
                dst = os.path.join(core.desktop_dir(), os.path.basename(a.path))
                try:
                    shutil.copy2(a.path, dst)
                    os.chmod(dst, 0o755)
                except Exception as ex:
                    core.log("add to desktop: %s" % ex)
        out = [("Open", lambda: self.launch(a))]
        if S.get("dock_on"):
            out.append(("Keep in Dock", keep, kept))
        out += [("Add to Desktop", to_desktop)]
        if a.comment:
            out += [None, (a.comment[:70], None)]
        popup(self, out, e)

    def _drag_get(self, _w, _ctx, data, _info, _t):
        if self._drag_app is not None and self._drag_app.path:
            data.set_uris([GLib.filename_to_uri(self._drag_app.path, None)])
