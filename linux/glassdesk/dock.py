"""GlassDesk 3.3 for Linux: the dock, like the macOS 26 dock (and GlassDesk 3.3 for Windows).

- clear liquid glass (or Frosted, Dark, Light, Solid: Settings > Glass), quick springy magnification,
  the launch bounce, one dot under open apps, a glass name label, a soft plate under the icon you point at
- your apps, then the apps that are open; folders, fences, minimized windows and the Trash on the right
- point at an open app for live pictures of its windows; click to switch, the app in front minimizes
- folders and fences fan out (or open as a grid); drag files out, drop files in
- docks for each moment (scroll on the dock to switch), backup to a .glassdock file
- hides for full screen windows, or when a window needs the space, or until you push the mouse to the edge
"""
import json, math, os, shutil, time, urllib.parse
import cairo
from gi.repository import Gdk, GdkPixbuf, Gio, GLib, Gtk, Pango, PangoCairo

from . import core, winlist, macglass
from .macglass import MacWindow, now, ease, spring_to, draw_surface, pill_label
from .glass import rounded, fill_round, text, with_alpha, popup

URI_TARGETS = [Gtk.TargetEntry.new("text/uri-list", 0, 0)]


def downloads_dir():
    d = GLib.get_user_special_dir(GLib.UserDirectory.DIRECTORY_DOWNLOAD)
    if not d or os.path.realpath(d) == os.path.realpath(os.path.expanduser("~")):
        d = os.path.expanduser("~/Downloads")
    return d


def trash_dir():
    return os.path.join(GLib.get_user_data_dir(), "Trash")


def trash_count():
    try:
        return len(os.listdir(os.path.join(trash_dir(), "files")))
    except Exception:
        return 0


def empty_trash():
    if core.has("gio"):
        core.run(["gio", "trash", "--empty"], timeout=20)
        if trash_count() == 0:
            return
    for sub in ("files", "info", "expunged"):
        d = os.path.join(trash_dir(), sub)
        try:
            for n in os.listdir(d):
                p = os.path.join(d, n)
                if os.path.isdir(p) and not os.path.islink(p):
                    shutil.rmtree(p, ignore_errors=True)
                else:
                    os.remove(p)
        except Exception:
            pass


def newest_files(folder, n=60):
    try:
        names = [x for x in os.listdir(folder) if not x.startswith(".")]
    except Exception:
        return []
    out = []
    for x in names:
        p = os.path.join(folder, x)
        try:
            out.append((os.path.getmtime(p), p))
        except Exception:
            pass
    out.sort(reverse=True)
    return [p for _t, p in out[:n]]


def uris_to_paths(data):
    paths = []
    for u in data.get_uris() or []:
        if u.startswith("file://"):
            paths.append(urllib.parse.unquote(u[7:]))
    return paths


# ------------------------------------------------------------------ the docks you keep
def default_items():
    items = []
    ids = winlist.default_dock_apps()
    if ids:
        items.append({"k": "app", "id": ids[0]})
    items.append({"k": "launchpad"})
    for i in ids[1:]:
        items.append({"k": "app", "id": i})
    items.append({"k": "folder", "path": downloads_dir()})
    return items


def docks(S):
    d = S.get("docks")
    if not isinstance(d, dict) or not d:
        d = S["docks"] = {"Dock": default_items()}
        S["dock_names"] = ["Dock"]
        S["dock_current"] = "Dock"
    names = [n for n in S.get("dock_names", []) if n in d] + [n for n in d if n not in S.get("dock_names", [])]
    S["dock_names"] = names
    if S.get("dock_current") not in d:
        S["dock_current"] = names[0]
    return d


def current_items(S):
    return docks(S)[S["dock_current"]]


def fence_ids_in_docks(S):
    out = set()
    for items in (S.get("docks") or {}).values():
        for it in items:
            if it.get("k") == "fence":
                out.add(it.get("id"))
    return out


# ------------------------------------------------------------------ one thing in the dock
class Item:
    def __init__(self, kind, key, **kw):
        self.kind, self.key = kind, key
        self.app = kw.get("app")
        self.path = kw.get("path", "")
        self.fid = kw.get("fid", "")
        self.win = kw.get("win")
        self.wins = kw.get("wins", [])
        self.ref = kw.get("ref")           # the dict in the saved dock (pinned things)
        self.label = kw.get("label", "")
        self.scale = 1.0
        self.appear = 0.0
        self.bounce_t0 = 0.0
        self.running = False
        self.u = 0.0                        # where it is drawn now, along the dock
        self.len = 0.0

    @property
    def pinned(self):
        return self.ref is not None

    @property
    def is_icon(self):
        return self.kind != "sep"


class Dock(MacWindow):
    def __init__(self, app):
        super().__init__(app, "dock")
        self.items = []
        self._by_key = {}
        self.hover = None
        self.pressed = None
        self.press_at = None
        self.dragging = None        # an item being moved inside the dock
        self.drag_out = False
        self.mouse_u = None
        self.inside = False
        self.hidden = 0.0           # 0 shown .. 1 slid away
        self.want_hidden = False
        self.drop_target = None     # (item or None, gap index) while files are dragged over
        self.preview = None
        self.fan = None
        self._hover_timer = 0
        self._leave_timer = 0
        self._name_toast = None
        self.geom = None
        self.rest = None
        self._blur_key = None
        self._strut_key = None
        self._thumb_timer = 0
        self.connect("motion-notify-event", self._motion)
        self.connect("leave-notify-event", self._leave)
        self.connect("enter-notify-event", self._enter)
        self.connect("button-press-event", self._press)
        self.connect("button-release-event", self._release)
        self.connect("scroll-event", self._scroll)
        self.connect("realize", lambda *a: GLib.idle_add(self._after_realize))
        self.drag_dest_set(0, URI_TARGETS, Gdk.DragAction.COPY | Gdk.DragAction.MOVE | Gdk.DragAction.LINK)
        self.connect("drag-motion", self._drag_motion)
        self.connect("drag-leave", self._drag_leave)
        self.connect("drag-drop", self._drag_drop)
        self.connect("drag-data-received", self._drag_received)
        self.W = winlist.windows()
        self.W.on_change(self.on_windows)
        self._trash_n = trash_count()
        GLib.timeout_add_seconds(2, self._slow)
        self.rebuild()

    # ------------------------------------------------------------ sizes
    @property
    def side(self):
        return self.S.get("dock_pos", "bottom")

    @property
    def vertical(self):
        return self.side in ("left", "right")

    def icon(self):
        return self.T.s(max(32, min(96, self.S.get("dock_size", 50))))

    def pad(self):
        return self.T.s(8) + self.icon() * 0.06

    def gap(self):
        return self.T.s(5) + self.icon() * 0.05

    def thick(self):
        return self.icon() + 2 * self.pad()

    def edge_gap(self):
        return self.T.s(6)

    def magnify(self):
        if self.light or self.S.get("dock_effect", "magnify") != "magnify":
            return 1.0
        return max(1.0, min(2.2, float(self.S.get("dock_magnify", 1.6))))

    @property
    def light(self):
        return bool(getattr(self.app, "light_mode", False))

    def depth(self):
        """How far the window reaches from the screen edge: the bar, room to magnify and the label."""
        return int(self.edge_gap() + self.thick() + self.icon() * (max(self.magnify(), 1.25) - 1) + self.T.s(52))

    # ------------------------------------------------------------ what is in the dock
    def rebuild(self):
        S = self.S
        saved = current_items(S)
        old = self._by_key
        items = []
        left, right = [], []
        pinned_apps = set()
        for ref in saved:
            k = ref.get("k")
            if k == "app":
                a = winlist.Catalog.by_id(ref.get("id", ""))
                if a is None:
                    continue
                pinned_apps.add(a.id)
                left.append(Item("app", "app:" + a.id, app=a, ref=ref))
            elif k == "launchpad":
                left.append(Item("launchpad", "launchpad", ref=ref, label="Applications"))
            elif k == "sep":
                left.append(Item("sep", "sep:%d" % len(left), ref=ref))
            elif k == "folder":
                p = ref.get("path", "")
                right.append(Item("folder", "folder:" + p, path=p, ref=ref, label=os.path.basename(p.rstrip("/")) or p))
            elif k == "fence":
                fid = ref.get("id", "")
                if fid in self.app.organizer.fence_ids():
                    right.append(Item("fence", "fence:" + fid, fid=fid, ref=ref, label=self.app.organizer.fence_name(fid)))
        # open apps that aren't kept in the dock
        if S.get("dock_running", True):
            seen = set()
            for xid, w in self.W._ordered():
                if w.app is not None and w.app.id not in pinned_apps and w.app.id not in seen:
                    seen.add(w.app.id)
                    left.append(Item("app", "app:" + w.app.id, app=w.app))
            for cls, wins in self.W.unmatched().items():
                left.append(Item("win", "win:" + cls, win=wins[0], wins=wins, label=wins[0].title or cls))
        items = left
        mins = []
        if S.get("dock_minimize", True):
            for w in self.W.minimized():
                mins.append(Item("min", "min:%d" % w.xid, win=w, app=w.app, label=w.title))
        items = items + [Item("sep", "sep:right")] + right + mins
        items.append(Item("trash", "trash", label="Trash"))
        for it in items:
            o = old.get(it.key)
            if o is not None:
                it.scale, it.appear, it.bounce_t0, it.u, it.len = o.scale, o.appear, o.bounce_t0, o.u, o.len
            elif not self.items:
                it.appear = 1.0
            if it.kind == "app":
                it.wins = self.W.of_app(it.app.id)
                it.running = bool(it.wins) or it.app.id in self.W.running_ids
            elif it.kind == "win":
                it.running = True
        self.items = items
        self._by_key = {it.key: it for it in items}
        self.layout_rest()
        self.animate()

    def on_windows(self):
        active = self.W.active_win()
        if active is not None and self.S.get("dock_minimize", True):
            if self._thumb_timer:
                GLib.source_remove(self._thumb_timer)
            self._thumb_timer = GLib.timeout_add(700, self._thumb_active)
        self.rebuild()
        self.update_hiding()

    def _thumb_active(self):
        self._thumb_timer = 0
        if not self.light:
            self.W.grab_thumb(self.W.active_win())
        return False

    def _slow(self):
        n = trash_count()
        if n != self._trash_n:
            self._trash_n = n
            self.queue_draw()
        if self.S.get("dock_minimize", True) and not self.light and self.get_visible():
            self.W.grab_thumb(self.W.active_win())
        self.update_hiding()
        return True

    def save(self):
        self.S.save()
        self.rebuild()

    # ------------------------------------------------------------ placement
    def place_dock(self):
        g = macglass.monitor_geometry()
        self.geom = g
        D = self.depth()
        if self.side == "bottom":
            self.place(g.x, g.y + g.height - D, g.width, D)
        elif self.side == "left":
            self.place(g.x, g.y, D, g.height)
        else:
            self.place(g.x + g.width - D, g.y, D, g.height)
        self.layout_rest()
        self.update_strut()

    def axis_len(self):
        if self.geom is None:
            return 1000
        return self.geom.height if self.vertical else self.geom.width

    def slot(self, it):
        return self.T.s(14) if it.kind == "sep" else self.icon()

    def layout_rest(self):
        """Where everything sits when nothing is magnified: (start, length) of the bar along the dock."""
        n = 0.0
        for it in self.items:
            n += self.slot(it) + self.gap()
        n -= self.gap()
        L = n + 2 * self.pad()
        start = (self.axis_len() - L) / 2
        self.rest = (start, L)
        self._update_input()
        self._update_blur()

    def to_win(self, u, v, lu, lv):
        """(u along the dock, v from the screen edge) -> a rectangle in the window."""
        D = self.depth()
        if self.side == "bottom":
            return u, D - v - lv, lu, lv
        if self.side == "left":
            return v, u, lv, lu
        return D - v - lv, u, lv, lu

    def bar_v(self):
        return self.edge_gap() - self.hidden * (self.thick() + self.edge_gap() + 6)

    # ------------------------------------------------------------ magnification and layout each frame
    def frame_layout(self):
        icon, gap = self.icon(), self.gap()
        M = self.magnify()
        R = icon * 2.7
        # rest centers
        u = self.rest[0] + self.pad()
        centers = []
        for it in self.items:
            ln = self.slot(it) * max(0.0, min(1.0, it.appear))
            centers.append(u + ln / 2)
            u += ln + gap
        lens = []
        for it, c in zip(self.items, centers):
            target = 1.0
            if self.mouse_u is not None and it.is_icon and M > 1.0 and self.dragging is None and self.drop_target is None:
                d = abs(self.mouse_u - c)
                if d < R:
                    target = 1 + (M - 1) * (math.cos(math.pi * d / R) + 1) / 2
            it._target = target
            lens.append(self.slot(it) * max(0.0, min(1.0, it.appear)) * (it.scale if it.is_icon else 1.0))
        # keep the point under the mouse where it is
        shift = 0.0
        if self.mouse_u is not None:
            u = self.rest[0] + self.pad()
            for it, ln in zip(self.items, lens):
                rest_ln = self.slot(it) * max(0.0, min(1.0, it.appear))
                if self.mouse_u < u + rest_ln:
                    t = max(0.0, min(1.0, (self.mouse_u - u) / rest_ln)) if rest_ln > 0 else 0
                    shift += t * (ln - rest_ln)
                    break
                shift += ln - rest_ln
                u += rest_ln + gap
        u = self.rest[0] + self.pad() - shift
        for it, ln in zip(self.items, lens):
            it.u, it.len = u, ln
            u += ln + gap
        start = self.items[0].u - self.pad() if self.items else self.rest[0]
        end = (self.items[-1].u + self.items[-1].len + self.pad()) if self.items else self.rest[0] + self.rest[1]
        return start, end - start

    def step(self, dt):
        more = False
        for it in self.items:
            tgt = getattr(it, "_target", 1.0)
            ns = spring_to(it.scale, tgt, dt, 30.0)
            if ns != it.scale:
                it.scale = ns
                more = True
            if it.appear < 1.0:
                it.appear = min(1.0, it.appear + dt / 0.16)
                more = True
            if it.bounce_t0 and now() - it.bounce_t0 < 1.4:
                more = True
        want = 1.0 if self.want_hidden else 0.0
        nh = spring_to(self.hidden, want, dt, 16.0)
        if nh != self.hidden:
            self.hidden = nh
            more = True
            if abs(nh - want) < 0.003:
                self._update_input()
        if self.dragging is not None:
            more = True
        return more

    # ------------------------------------------------------------ painting
    def paint(self, cr):
        if not self.items or self.rest is None:
            return
        T, S = self.T, self.S
        start, L = self.frame_layout()
        thick = self.thick()
        v0 = self.bar_v()
        icon = self.icon()
        r = min(thick / 2, T.s(max(12, min(30, S.get("dock_radius", 26)))) * thick / T.s(70))
        bx, by, bw, bh = self.to_win(start, v0, L, thick)
        sx, sy = self.pos[0] + bx, self.pos[1] + by
        # the glass, with a soft shadow under it
        macglass.shadow(cr, bx, by + (T.s(2) if not self.vertical else 0), bw, bh, r, 0.9 if T.dark else 0.6, 16)
        self._paint_bar(cr, bx, by, bw, bh, r, start, L)
        # separators, icons, dots
        mouse_item = self.hover
        for it in self.items:
            if it.kind == "sep":
                if it.appear > 0.05:
                    sl = icon * 0.62
                    x, y, w, h = self.to_win(it.u + it.len / 2 - 0.5, v0 + (thick - sl) / 2, 1, sl)
                    cr.rectangle(x, y, w, h)
                    cr.set_source_rgba(*((1, 1, 1, 0.32) if T.dark else (0, 0, 0, 0.22)))
                    cr.fill()
                continue
            if it is self.dragging:
                continue
            self._paint_item(cr, it, v0, thick, it is mouse_item)
        # the drop hint (files dragged over the dock)
        if self.drop_target is not None:
            tgt, gap_i = self.drop_target
            if tgt is None and gap_i is not None:
                u = self._gap_u(gap_i)
                x, y, w, h = self.to_win(u - T.s(1.5), v0 + T.s(8), T.s(3), thick - T.s(16))
                fill_round(cr, x, y, w, h, T.s(1.5), T.accent + (0.95,))
        # an item being moved
        if self.dragging is not None and self.mouse_u is not None:
            it = self.dragging
            mv = self._mouse_v if self._mouse_v is not None else v0 + self.pad()
            s = icon * 1.08
            x, y, w, h = self.to_win(self.mouse_u - s / 2, max(v0 + self.pad(), mv - s / 2), s, s)
            self._draw_icon(cr, it, x, y, s, alpha=0.5 if self.drag_out else 0.92)
            if self.drag_out and it.pinned:
                pill_label(cr, "Remove", x + w / 2, y - T.s(6), T)
        # the name label above the icon you point at
        if mouse_item is not None and mouse_item.is_icon and self.dragging is None and S.get("dock_labels", True) \
                and self.preview is None and self.fan is None:
            name = self.item_name(mouse_item)
            if name:
                vi = v0 + self.pad() + self._bounce(mouse_item)
                s = icon * mouse_item.scale
                if self.side == "bottom":
                    x, y, w, h = self.to_win(mouse_item.u, vi, mouse_item.len, s)
                    pill_label(cr, name, x + w / 2, y - T.s(10), T, dark=T.dark)
                else:
                    x, y, w, h = self.to_win(mouse_item.u, vi, mouse_item.len, s)
                    self._side_label(cr, name, x, y, w, h)

    def _paint_bar(self, cr, bx, by, bw, bh, r, start, L):
        T = self.T
        look = macglass.look_of(self.S)
        rs, rl = self.rest
        if look == "liquid" and not self.light and macglass.liquid.AVAILABLE:
            # the rim is made once for where the bar rests; while icons magnify its ends move out
            rx, ry, rw, rh = self.to_win(rs, self.edge_gap(), rl, self.thick())
            rim = self.glass._liquid(self.app, self.geom, self.pos[0] + rx, self.pos[1] + ry, rw, rh, r, T.dark, 1.0)
            tint = max(0, min(100, self.S.get("mac_tint", 16))) / 100.0
            fill_round(cr, bx, by, bw, bh, r, (0.06, 0.07, 0.1, 0.1 + tint * 0.9) if T.dark else (1, 1, 1, 0.08 + tint * 0.9))
            if rim is not None:
                self._three_slice(cr, rim, (rx, ry, rw, rh), (bx, by, bw, bh), r)
            macglass.Glass._edge(cr, bx, by, bw, bh, r, T.dark, 1.0)
        else:
            self.glass.paint(cr, self.app, bx, by, bw, bh, r, self.pos[0] + bx, self.pos[1] + by, light_mode=self.light,
                             monitor=self.geom)

    def _three_slice(self, cr, rim, rest, now_r, r):
        rx, ry, rw, rh = rest
        bx, by, bw, bh = now_r
        cap = min(r + self.T.s(16), (rw if not self.vertical else rh) / 2 - 1)
        cr.save()
        if not self.vertical:
            # left end, right end, and the middle stretched between them
            for (src0, dst0, ln) in ((0, bx, cap), (rw - cap, bx + bw - cap, cap)):
                cr.save()
                cr.rectangle(dst0, by, ln, bh)
                cr.clip()
                cr.set_source_surface(rim, dst0 - src0, by)
                cr.paint()
                cr.restore()
            mid_src = rw - 2 * cap
            mid_dst = bw - 2 * cap
            if mid_src > 1 and mid_dst > 1:
                cr.save()
                cr.rectangle(bx + cap, by, mid_dst, bh)
                cr.clip()
                cr.translate(bx + cap, by)
                cr.scale(mid_dst / mid_src, 1)
                cr.set_source_surface(rim, -cap, 0)
                cr.paint()
                cr.restore()
        else:
            for (src0, dst0, ln) in ((0, by, cap), (rh - cap, by + bh - cap, cap)):
                cr.save()
                cr.rectangle(bx, dst0, bw, ln)
                cr.clip()
                cr.set_source_surface(rim, bx, dst0 - src0)
                cr.paint()
                cr.restore()
            mid_src = rh - 2 * cap
            mid_dst = bh - 2 * cap
            if mid_src > 1 and mid_dst > 1:
                cr.save()
                cr.rectangle(bx, by + cap, bw, mid_dst)
                cr.clip()
                cr.translate(bx, by + cap)
                cr.scale(1, mid_dst / mid_src)
                cr.set_source_surface(rim, 0, -cap)
                cr.paint()
                cr.restore()
        cr.restore()

    def _bounce(self, it):
        if not it.bounce_t0:
            return 0.0
        t = now() - it.bounce_t0
        if t > 1.3:
            it.bounce_t0 = 0.0
            return 0.0
        return abs(math.sin(math.pi * t / 0.43)) * self.icon() * 0.5 * (1 - t / 1.3)

    def _paint_item(self, cr, it, v0, thick, hot):
        T = self.T
        icon = self.icon()
        s = icon * it.scale
        a = max(0.0, min(1.0, it.appear))
        vi = v0 + self.pad() + self._bounce(it)
        x, y, w, h = self.to_win(it.u + (it.len - s * a) / 2, vi, s * a, s * a)
        if hot and self.dragging is None:
            px, py, pw, ph = self.to_win(it.u - T.s(3), v0 + T.s(3), it.len + T.s(6), thick - T.s(6))
            fill_round(cr, px, py, pw, ph, T.s(12), (1, 1, 1, 0.1) if T.dark else (1, 1, 1, 0.3))
        if self.drop_target is not None and self.drop_target[0] is it:
            fill_round(cr, x - T.s(4), y - T.s(4), w + T.s(8), h + T.s(8), T.s(14), T.accent + (0.35,))
        self._draw_icon(cr, it, x, y, w, alpha=a, pressed=(it is self.pressed and self.dragging is None))
        # one small dot under open apps
        if it.running and it.kind in ("app", "win"):
            d = T.s(4)
            dv = v0 + max(T.s(2), self.pad() * 0.32) - d / 2
            dx, dy, dw, dh = self.to_win(it.u + it.len / 2 - d / 2, dv, d, d)
            cr.arc(dx + d / 2, dy + d / 2, d / 2, 0, 2 * math.pi)
            cr.set_source_rgba(*((1, 1, 1, 0.9) if T.dark else (0.1, 0.1, 0.12, 0.8)))
            cr.fill()

    def _draw_icon(self, cr, it, x, y, s, alpha=1.0, pressed=False):
        if s < 2:
            return
        px = max(16, int(self.icon() * self.magnify() + 0.5))
        if it.kind == "min":
            self._draw_min(cr, it, x, y, s, alpha)
        elif it.kind == "fence":
            self._draw_fence(cr, it, x, y, s, alpha)
        elif it.kind == "launchpad":
            surf = macglass.Packs.lookup(self.S.get("icon_pack", ""), ["launchpad", "applications", "apps"], px)
            if surf is not None:
                draw_surface(cr, macglass.dress(surf, px, self.S), x, y, s, s, alpha)
            else:
                self._draw_apps_icon(cr, x, y, s, alpha)
        else:
            draw_surface(cr, self.icon_of(it, px), x, y, s, s, alpha)
        if pressed:
            cr.save()
            cr.rectangle(x, y, s, s)
            cr.clip()
            surf = self.icon_of(it, px) if it.kind not in ("min", "fence", "launchpad") else None
            if surf is not None:
                k = min(s / surf.get_width(), s / surf.get_height())
                cr.translate(x + (s - surf.get_width() * k) / 2, y + (s - surf.get_height() * k) / 2)
                cr.scale(k, k)
                cr.set_source_rgba(0, 0, 0, 0.38)
                cr.mask_surface(surf, 0, 0)
            else:
                fill_round(cr, x, y, s, s, s * 0.22, (0, 0, 0, 0.3))
            cr.restore()

    def icon_of(self, it, px):
        S = self.S
        if it.kind == "app":
            return macglass.app_icon(it.app, px, S)
        if it.kind == "win":
            return macglass.app_icon(None, px, S, window=it.win)
        if it.kind == "trash":
            full = self._trash_n > 0
            return macglass.named_icon(["trash full" if full else "trash empty", "trash", "user trash"],
                                       "user-trash-full" if full else "user-trash", px, S)
        if it.kind == "folder":
            base = os.path.basename(it.path.rstrip("/")).lower()
            tn = {"downloads": "folder-download", "documents": "folder-documents", "pictures": "folder-pictures",
                  "music": "folder-music", "videos": "folder-videos", "desktop": "user-desktop"}.get(base, "folder")
            if os.path.realpath(it.path) == os.path.realpath(downloads_dir()):
                tn = "folder-download"
            return macglass.named_icon([base, "folder"], tn, px, S)
        return None

    def _draw_apps_icon(self, cr, x, y, s, alpha):
        """The Applications icon: a glass tile with a 3 x 3 grid of colored dots."""
        cr.save()
        cr.push_group()
        r = s * 0.225
        rounded(cr, x + s * 0.06, y + s * 0.06, s * 0.88, s * 0.88, r)
        g = cairo.LinearGradient(0, y, 0, y + s)
        g.add_color_stop_rgb(0, 0.36, 0.38, 0.47)
        g.add_color_stop_rgb(1, 0.16, 0.17, 0.22)
        cr.set_source(g)
        cr.fill()
        cols = [(1.0, 0.42, 0.42), (1.0, 0.72, 0.3), (1.0, 0.88, 0.35), (0.45, 0.86, 0.48), (0.35, 0.78, 0.95),
                (0.42, 0.55, 1.0), (0.7, 0.5, 1.0), (1.0, 0.5, 0.8), (0.85, 0.87, 0.92)]
        cell = s * 0.88 / 3.6
        for i, c in enumerate(cols):
            cx = x + s * 0.5 + (i % 3 - 1) * cell * 1.12
            cy = y + s * 0.5 + (i // 3 - 1) * cell * 1.12
            rounded(cr, cx - cell * 0.38, cy - cell * 0.38, cell * 0.76, cell * 0.76, cell * 0.2)
            cr.set_source_rgb(*c)
            cr.fill()
        rounded(cr, x + s * 0.06 + 0.5, y + s * 0.06 + 0.5, s * 0.88 - 1, s * 0.88 - 1, r)
        cr.set_source_rgba(1, 1, 1, 0.3)
        cr.set_line_width(1)
        cr.stroke()
        cr.pop_group_to_source()
        cr.paint_with_alpha(alpha)
        cr.restore()

    def _draw_min(self, cr, it, x, y, s, alpha):
        """A minimized window: its last picture, with the app's icon on the corner."""
        T = self.T
        th = it.win.thumb if it.win is not None else None
        cr.save()
        cr.push_group()
        if th is not None:
            tw, thh = th.get_width(), th.get_height()
            k = min(s * 0.94 / tw, s * 0.8 / thh)
            w, h = tw * k, thh * k
            ox, oy = x + (s - w) / 2, y + (s - h) / 2
            macglass.shadow(cr, ox, oy, w, h, T.s(4), 0.8, 8)
            cr.save()
            rounded(cr, ox, oy, w, h, T.s(4))
            cr.clip()
            cr.translate(ox, oy)
            cr.scale(k, k)
            cr.set_source_surface(th, 0, 0)
            cr.get_source().set_filter(cairo.FILTER_GOOD)
            cr.paint()
            cr.restore()
        else:
            fill_round(cr, x + s * 0.08, y + s * 0.16, s * 0.84, s * 0.68, T.s(5), (0.85, 0.87, 0.92, 0.9))
            fill_round(cr, x + s * 0.08, y + s * 0.16, s * 0.84, s * 0.12, T.s(5), (0.55, 0.58, 0.66, 0.95))
        badge = macglass.app_icon(it.app, int(self.icon() * 0.6), self.S, window=it.win)
        if badge is not None:
            b = s * 0.42
            draw_surface(cr, badge, x + s - b * 0.92, y + s - b * 0.95, b, b)
        cr.pop_group_to_source()
        cr.paint_with_alpha(alpha)
        cr.restore()

    def _draw_fence(self, cr, it, x, y, s, alpha):
        """A fence in the dock: a glass tile with its first four files."""
        T = self.T
        cr.save()
        cr.push_group()
        r = s * 0.24
        fill_round(cr, x + s * 0.04, y + s * 0.04, s * 0.92, s * 0.92, r, (1, 1, 1, 0.22) if T.dark else (1, 1, 1, 0.5))
        rounded(cr, x + s * 0.04 + 0.5, y + s * 0.04 + 0.5, s * 0.92 - 1, s * 0.92 - 1, r)
        cr.set_source_rgba(1, 1, 1, 0.45)
        cr.set_line_width(1)
        cr.stroke()
        files = self.files_of(it)[:4]
        cell = s * 0.36
        for i, p in enumerate(files):
            cx = x + s * 0.5 + (i % 2 - 0.5) * cell * 1.12 - cell / 2
            cy = y + s * 0.5 + (i // 2 - 0.5) * cell * 1.12 - cell / 2
            draw_surface(cr, winlist.file_icon(p, int(cell * 1.6)), cx, cy, cell, cell)
        cr.pop_group_to_source()
        cr.paint_with_alpha(alpha)
        cr.restore()

    def _side_label(self, cr, name, x, y, w, h):
        T = self.T
        lay = PangoCairo.create_layout(cr)
        fd = Pango.FontDescription.from_string(T.font)
        fd.set_absolute_size(T.s(10.5) * Pango.SCALE * 1.333)
        lay.set_font_description(fd)
        lay.set_text(name, -1)
        tw, th = lay.get_pixel_size()
        pw, ph = tw + T.s(22), th + T.s(10)
        px = x + w + T.s(10) if self.side == "left" else x - pw - T.s(10)
        py = y + (h - ph) / 2
        fill_round(cr, px, py, pw, ph, ph / 2, (0.1, 0.1, 0.12, 0.72) if T.dark else (0.98, 0.98, 0.99, 0.86))
        cr.move_to(px + T.s(11), py + (ph - th) / 2)
        cr.set_source_rgba(*((1, 1, 1, 0.96) if T.dark else (0.08, 0.08, 0.1, 0.95)))
        PangoCairo.show_layout(cr, lay)
        cr.new_path()

    def item_name(self, it):
        if it.kind == "app":
            return it.app.name
        if it.kind == "trash":
            return "Trash"
        if it.kind == "fence":
            return self.app.organizer.fence_name(it.fid)
        if it.kind == "min":
            return it.win.title if it.win else it.label
        return it.label

    def files_of(self, it):
        if it.kind == "folder":
            return newest_files(it.path)
        if it.kind == "fence":
            f = self.app.fences.get(it.fid)
            items = list(f.items) if f is not None else []
            items.sort(key=lambda x: -_mtime(x.path))
            return [x.path for x in items]
        return []

    # ------------------------------------------------------------ the mouse
    def _uv(self, ex, ey):
        D = self.depth()
        if self.side == "bottom":
            return ex, D - ey
        if self.side == "left":
            return ey, ex
        return ey, D - ex

    _mouse_v = None

    def item_at(self, u, v):
        if self.rest is None:
            return None
        v0 = self.bar_v()
        top = v0 + self.thick() + self.icon() * (self.magnify() - 1) + self.T.s(4)
        if v < v0 - self.T.s(4) or v > top:
            return None
        for it in self.items:
            if it.u - self.gap() / 2 <= u < it.u + it.len + self.gap() / 2:
                return it
        return None

    def _motion(self, _w, e):
        u, v = self._uv(e.x, e.y)
        self._mouse_v = v
        if self.pressed is not None and self.press_at is not None and self.dragging is None:
            can = self.pressed.pinned or self.pressed.kind == "app"
            if can and math.hypot(e.x - self.press_at[0], e.y - self.press_at[1]) > self.T.s(9):
                self.dragging = self.pressed
                self.close_popups()
        if self.dragging is not None:
            self.mouse_u = u
            self.drag_out = v > self.bar_v() + self.thick() + self.T.s(56)
            self.animate()
            return True
        on_bar = self.bar_v() - self.T.s(4) <= v <= self.bar_v() + self.thick() + self.icon() * (self.magnify() - 1)
        self.mouse_u = u if (self.inside and on_bar) or (self.mouse_u is not None and v < self.depth() - self.T.s(46)) else None
        it = self.item_at(u, v)
        if it is not self.hover:
            self.hover = it
            self._schedule_preview()
        self.inside = True
        self._update_input()
        self.animate()
        return True

    def _enter(self, *_a):
        self.inside = True
        if self._leave_timer:
            GLib.source_remove(self._leave_timer)
            self._leave_timer = 0
        if self.want_hidden:
            self.want_hidden = False
            self._update_input()
            self.animate()
        return False

    def _leave(self, _w, e):
        if e.detail == Gdk.NotifyType.INFERIOR:
            return False
        if self.dragging is not None:
            return False
        self.inside = False
        self.mouse_u = None
        self.hover = None
        self._schedule_preview()
        self._update_input()
        self.animate()
        if self._leave_timer:
            GLib.source_remove(self._leave_timer)
        self._leave_timer = GLib.timeout_add(650, self._after_leave)
        return False

    def _after_leave(self):
        self._leave_timer = 0
        self.update_hiding()
        return False

    def _press(self, _w, e):
        u, v = self._uv(e.x, e.y)
        it = self.item_at(u, v)
        if e.button == 3:
            self.close_popups()
            popup(self, self.menu_for(it), e)
            return True
        if e.button == 2 and it is not None and it.kind == "app":
            it.app.launch()
            it.bounce_t0 = now()
            self.animate()
            return True
        if e.button != 1:
            return False
        self.pressed = it
        self.press_at = (e.x, e.y)
        self.queue_draw()
        return True

    def _release(self, _w, e):
        if e.button != 1:
            return False
        it, self.pressed = self.pressed, None
        if self.dragging is not None:
            self._finish_drag()
            return True
        self.press_at = None
        u, v = self._uv(e.x, e.y)
        if it is not None and it is self.item_at(u, v):
            self.click(it)
        self.queue_draw()
        return True

    def _scroll(self, _w, e):
        names = self.S.get("dock_names", [])
        if len(names) < 2:
            return False
        d = 0
        if e.direction == Gdk.ScrollDirection.UP:
            d = -1
        elif e.direction == Gdk.ScrollDirection.DOWN:
            d = 1
        elif e.direction == Gdk.ScrollDirection.SMOOTH:
            _ok, dx, dy = e.get_scroll_deltas()
            self._sacc = getattr(self, "_sacc", 0) + dy
            if abs(self._sacc) >= 1:
                d = 1 if self._sacc > 0 else -1
                self._sacc = 0
        if d:
            i = names.index(self.S["dock_current"]) if self.S["dock_current"] in names else 0
            self.switch_dock(names[(i + d) % len(names)])
        return True

    def switch_dock(self, name):
        self.S["dock_current"] = name
        self.S.save()
        self.rebuild()
        self.app.dock_fences_changed()
        if self._name_toast is None:
            self._name_toast = macglass.Toast(self.app)
        self._name_toast.show_text(name, "Dock %d of %d" % (self.S["dock_names"].index(name) + 1, len(self.S["dock_names"])))

    # ------------------------------------------------------------ clicking
    def click(self, it):
        self.close_popups()
        k = it.kind
        if k == "app":
            wins = it.wins
            if not wins:
                it.app.launch()
                it.bounce_t0 = now()
                self.animate()
                return
            act = self.W.active_win()
            if act is not None and act in wins:
                if len(wins) == 1 or all(w.hidden for w in wins if w is not act):
                    self.W.minimize(act)
                    return
                i = wins.index(act)
                self.W.activate(wins[(i - 1) % len(wins)])
                return
            vis = [w for w in wins if not w.hidden] or wins
            self.W.activate(vis[-1])
        elif k == "win":
            act = self.W.active_win()
            if act is not None and act in it.wins:
                self.W.minimize(act)
            else:
                self.W.activate(it.wins[-1])
        elif k == "min":
            self.W.activate(it.win)
        elif k == "launchpad":
            self.app.show_apps()
        elif k == "trash":
            core.run(["gio", "open", "trash:///"]) if core.has("gio") else core.open_path(os.path.join(trash_dir(), "files"))
        elif k in ("folder", "fence"):
            self.open_stack(it)

    def open_stack(self, it):
        from .dockfan import FanPopup
        if self.fan is not None:
            same = self.fan.item is it
            self.fan.close()
            if same:
                return
        self.fan = FanPopup(self, it, grid=self.S.get("dock_stack_view", "fan") == "grid")
        self.fan.open()

    def anchor_of(self, it):
        """The middle of an item's resting icon, on the screen, and the bar's top edge."""
        s = self.icon()
        x, y, w, h = self.to_win(it.u + it.len / 2 - s / 2, self.bar_v() + self.pad(), s, s)
        top = self.to_win(0, self.bar_v() + self.thick(), 1, 1)
        return self.pos[0] + x + w / 2, self.pos[1] + y + h / 2, (self.pos[1] + top[1]) if self.side == "bottom" else None

    # ------------------------------------------------------------ previews of open windows
    def _schedule_preview(self):
        if self._hover_timer:
            GLib.source_remove(self._hover_timer)
            self._hover_timer = 0
        it = self.hover
        if self.preview is not None and (it is None or self.preview.item is not it):
            self.preview.close_soon()
        if it is not None and it.kind in ("app", "win") and it.wins and self.pressed is None and not self.light \
                and self.S.get("dock_previews", True) and self.fan is None:
            if self.preview is not None and self.preview.item is it:
                self.preview.keep()
                return
            self._hover_timer = GLib.timeout_add(480, self._open_preview, it)

    def _open_preview(self, it):
        self._hover_timer = 0
        if self.hover is not it or self.dragging is not None:
            return False
        from .dockfan import PreviewPopup
        if self.preview is not None:
            self.preview.close()
        self.preview = PreviewPopup(self, it)
        self.preview.open()
        self.queue_draw()
        return False

    def close_popups(self):
        if self.preview is not None:
            self.preview.close()
        if self.fan is not None:
            self.fan.close()

    # ------------------------------------------------------------ moving things in the dock
    def _finish_drag(self):
        it, self.dragging = self.dragging, None
        out, self.drag_out = self.drag_out, False
        self.press_at = None
        items = current_items(self.S)
        if out:
            if it.pinned:
                items.remove(it.ref)
                self.save()
            self.animate()
            return
        if it.kind in ("app", "launchpad", "sep", "folder", "fence"):
            # where it was dropped: before the first pinned thing whose middle is past the mouse
            if it.pinned:
                items.remove(it.ref)
                ref = it.ref
            elif it.kind == "app":
                ref = {"k": "app", "id": it.app.id}
            else:
                self.rebuild()
                return
            right_kinds = ("folder", "fence")
            idx = len(items)
            for other in self.items:
                if other is it or not other.pinned or other.ref not in items:
                    continue
                if (other.kind in right_kinds) != (ref["k"] in right_kinds):
                    continue
                if self.mouse_u is not None and other.u + other.len / 2 > self.mouse_u:
                    idx = items.index(other.ref)
                    break
            if idx == len(items) and ref["k"] not in right_kinds:
                # after the last kept app, before the folders
                lefts = [i for i, r in enumerate(items) if r.get("k") not in right_kinds]
                idx = (lefts[-1] + 1) if lefts else 0
            items.insert(idx, ref)
            self.save()

    # ------------------------------------------------------------ files dragged onto the dock
    def _gap_u(self, i):
        if not self.items:
            return 0
        if i >= len(self.items):
            last = self.items[-1]
            return last.u + last.len + self.gap() / 2
        return self.items[i].u - self.gap() / 2

    def _drag_motion(self, _w, ctx, x, y, t):
        u, v = self._uv(x, y)
        self.inside = True
        self.mouse_u = None
        it = self.item_at(u, v)
        target = None
        if it is not None and it.kind in ("app", "folder", "fence", "trash"):
            c = it.u + it.len / 2
            if abs(u - c) < it.len * 0.32 or it.kind != "app":
                target = (it, None)
        if target is None:
            gi = len(self.items)
            for i, o in enumerate(self.items):
                if u < o.u + o.len / 2:
                    gi = i
                    break
            target = (None, gi)
        self.drop_target = target
        self.want_hidden = False
        self._update_input()
        self.animate()
        Gdk.drag_status(ctx, Gdk.DragAction.MOVE if (target[0] is not None and target[0].kind in ("folder", "trash", "fence")) else Gdk.DragAction.COPY, t)
        return True

    def _drag_leave(self, *_a):
        self.drop_target = None
        self.inside = False
        self.animate()

    def _drag_drop(self, w, ctx, x, y, t):
        tgts = ctx.list_targets()
        if not tgts:
            return False
        self.drag_get_data(ctx, tgts[0], t)
        return True

    def _drag_received(self, _w, ctx, x, y, data, info, t):
        paths = uris_to_paths(data)
        target = self.drop_target
        self.drop_target = None
        self.inside = False
        ok = bool(paths)
        try:
            if paths and target is not None:
                it, gi = target
                if it is not None:
                    self.drop_on(it, paths)
                else:
                    self.pin_paths(paths, gi)
        except Exception as e:
            core.log("dock drop: %s" % e)
            ok = False
        Gtk.drag_finish(ctx, ok, False, t)
        self.animate()

    def drop_on(self, it, paths):
        if it.kind == "app":
            it.app.launch(paths)
            it.bounce_t0 = now()
        elif it.kind == "folder":
            self.app.move_files(paths, it.path)
        elif it.kind == "fence":
            self.app.files_into_fence(paths, it.fid)
        elif it.kind == "trash":
            for p in paths:
                try:
                    Gio.File.new_for_path(p).trash(None)
                except Exception as e:
                    core.log("trash: %s" % e)
            self._trash_n = trash_count()
        self.queue_draw()

    def pin_paths(self, paths, gap_index):
        """Programs (.desktop files) and folders dropped between icons stay in the dock."""
        items = current_items(self.S)
        # the saved index for the gap
        idx = len(items)
        if gap_index is not None and gap_index < len(self.items):
            for o in self.items[gap_index:]:
                if o.pinned and o.ref in items:
                    idx = items.index(o.ref)
                    break
        added = 0
        for p in paths:
            ref = None
            if p.endswith(".desktop"):
                try:
                    info = Gio.DesktopAppInfo.new_from_filename(p)
                    aid = info.get_id() if info else None
                    if not aid or winlist.Catalog.by_id(aid) is None:
                        aid = p
                    ref = {"k": "app", "id": aid}
                except Exception:
                    ref = None
            elif os.path.isdir(p):
                ref = {"k": "folder", "path": p}
            if ref is None:
                continue
            if any(r == ref for r in items):
                continue
            if ref["k"] == "folder":
                items.append(ref)
            else:
                items.insert(min(idx + added, len(items)), ref)
                added += 1
        if added or paths:
            self.save()

    # ------------------------------------------------------------ menus
    def menu_for(self, it):
        S = self.S
        items = current_items(S)
        out = []
        if it is not None and it.kind in ("app", "win"):
            for w in (it.wins or [])[-8:]:
                out.append(((w.title or it.label or "Window")[:60], lambda w=w: self.W.activate(w)))
            if out:
                out.append(None)
            if it.kind == "app":
                out.append(("New window" if it.running else "Open", lambda: (it.app.launch(), setattr(it, "bounce_t0", now()), self.animate())))
                if it.pinned:
                    out.append(("Keep in Dock", lambda: (items.remove(it.ref), self.save()), True))
                else:
                    out.append(("Keep in Dock", lambda: (items.insert(self._pinned_app_count(), {"k": "app", "id": it.app.id}), self.save()), False))
                out.append(("Add separator after this", lambda: self.add_separator_after(it)))
                if it.app.path:
                    out.append(("Show in Applications", lambda: self.app.show_apps(it.app.name)))
            if it.wins:
                out += [None, ("Quit" if len(it.wins) < 2 else "Quit (%d windows)" % len(it.wins),
                               lambda: [self.W.close(w) for w in list(it.wins)])]
        elif it is not None and it.kind == "min":
            out = [("Show window", lambda: self.W.activate(it.win)), ("Close window", lambda: self.W.close(it.win))]
        elif it is not None and it.kind == "folder":
            recent = newest_files(it.path, 8)
            for p in recent:
                out.append((os.path.basename(p)[:48], lambda p=p: core.open_path(p)))
            if recent:
                out.append(None)
            out += [("Open in Files", lambda: core.open_path(it.path)),
                    ("Show as", [("Fan", lambda: self._set("dock_stack_view", "fan"), S.get("dock_stack_view", "fan") == "fan"),
                                 ("Grid", lambda: self._set("dock_stack_view", "grid"), S.get("dock_stack_view") == "grid")]),
                    None, ("Remove from Dock", lambda: (items.remove(it.ref), self.save()))]
        elif it is not None and it.kind == "fence":
            out = [("Open", lambda: self.open_stack(it)),
                   ("Back to the desktop", lambda: self.fence_to_desktop(it.fid))]
        elif it is not None and it.kind == "trash":
            out = [("Open Trash", lambda: self.click(it)),
                   ("Empty Trash", self.ask_empty_trash) if self._trash_n else ("Empty Trash", None)]
        elif it is not None and it.kind == "launchpad":
            out = [("Open Applications", self.app.show_apps),
                   ("Remove from Dock", lambda: (items.remove(it.ref), self.save()))]
        elif it is not None and it.kind == "sep" and it.pinned:
            out = [("Remove separator", lambda: (items.remove(it.ref), self.save()))]
        if out:
            out.append(None)
        out += self.dock_menu()
        return out

    def _pinned_app_count(self):
        items = current_items(self.S)
        lefts = [i for i, r in enumerate(items) if r.get("k") not in ("folder", "fence")]
        return (lefts[-1] + 1) if lefts else 0

    def _set(self, k, v):
        self.S[k] = v
        self.S.save()
        self.app.mac_settings_changed()

    def add_separator_after(self, it):
        items = current_items(self.S)
        if it.pinned:
            items.insert(items.index(it.ref) + 1, {"k": "sep"})
        else:
            items.insert(self._pinned_app_count(), {"k": "app", "id": it.app.id})
            items.insert(self._pinned_app_count(), {"k": "sep"})
        self.save()

    def fence_to_desktop(self, fid):
        for items in docks(self.S).values():
            for r in list(items):
                if r.get("k") == "fence" and r.get("id") == fid:
                    items.remove(r)
        self.S.save()
        if self.fan is not None:
            self.fan.close()
        self.rebuild()
        self.app.dock_fences_changed()

    def ask_empty_trash(self):
        n = trash_count()
        if self.app.confirm("Empty Trash?", "%d item%s in the Trash will be deleted for good. This can't be undone." % (n, "" if n == 1 else "s")):
            empty_trash()
            self._trash_n = trash_count()
            self.queue_draw()

    def dock_menu(self):
        S = self.S
        names = S.get("dock_names", [])
        docks_menu = [(n, (lambda n=n: self.switch_dock(n)), n == S["dock_current"]) for n in names]
        docks_menu += [None, ("New dock…", self.new_dock), ("Rename this dock…", self.rename_dock)]
        if len(names) > 1:
            docks_menu.append(("Delete this dock…", self.delete_dock))
        docks_menu += [None, ("Export docks…", self.export_docks), ("Import docks…", self.import_docks)]
        styles = [(lbl, (lambda k=k: self._set("icon_style", k)), S.get("icon_style", "default") == k) for k, lbl in macglass.ICON_STYLES]
        packs = [("None", lambda: self._set("icon_pack", ""), not S.get("icon_pack"))]
        packs += [(n, (lambda n=n: self._set("icon_pack", n)), S.get("icon_pack") == n) for n in macglass.Packs.names()]
        packs += [None, ("Open the icons folder", self.open_icons_folder)]
        return [("Docks", docks_menu),
                ("Position on screen", [(lbl, (lambda k=k: self._set("dock_pos", k)), self.side == k)
                                        for lbl, k in (("Bottom", "bottom"), ("Left", "left"), ("Right", "right"))]),
                ("Show the dock", [(lbl, (lambda k=k: self._set("dock_hide", k)), S.get("dock_hide", "always") == k)
                                   for lbl, k in (("Always", "always"), ("Smart (hide when a window needs the room)", "smart"),
                                                  ("Hide until I point at the edge", "auto"))]),
                ("Magnification", lambda: self._set("dock_effect", "none" if S.get("dock_effect", "magnify") == "magnify" else "magnify"),
                 S.get("dock_effect", "magnify") == "magnify"),
                ("Icon colors", styles),
                ("Icon pack", packs),
                None,
                ("Dock settings…", lambda: self.app.show_settings("dock")),
                ("Good to know", self.app.show_good_to_know)]

    def open_icons_folder(self):
        d = macglass.Packs.root()
        os.makedirs(d, exist_ok=True)
        core.open_path(d)

    def new_dock(self):
        name = self.app.ask_text("New dock", "A name for the new dock (Work, Games…)", "")
        if not name:
            return
        name = name.strip()[:30]
        d = docks(self.S)
        if name in d:
            return self.switch_dock(name)
        d[name] = [{"k": "launchpad"}, {"k": "folder", "path": downloads_dir()}]
        self.S["dock_names"].append(name)
        self.switch_dock(name)

    def rename_dock(self):
        old = self.S["dock_current"]
        name = self.app.ask_text("Rename dock", "New name", old)
        if not name or name.strip() == old:
            return
        name = name.strip()[:30]
        d = docks(self.S)
        if name in d:
            return
        d[name] = d.pop(old)
        self.S["dock_names"] = [name if n == old else n for n in self.S["dock_names"]]
        self.S["dock_current"] = name
        self.S.save()
        self.rebuild()

    def delete_dock(self):
        name = self.S["dock_current"]
        if not self.app.confirm("Delete the dock “%s”?" % name, "Its apps, folders and fences leave this dock (fences go back to the desktop)."):
            return
        d = docks(self.S)
        d.pop(name, None)
        self.S["dock_names"] = [n for n in self.S["dock_names"] if n != name]
        self.S["dock_current"] = self.S["dock_names"][0]
        self.S.save()
        self.rebuild()
        self.app.dock_fences_changed()

    def export_docks(self):
        path = self.app.choose_file("Export docks", save=True, name="My docks.glassdock")
        if not path:
            return
        if not path.endswith(".glassdock"):
            path += ".glassdock"
        try:
            with open(path, "w") as f:
                json.dump({"glassdock": 1, "names": self.S["dock_names"], "docks": docks(self.S)}, f, indent=1)
            core.notify("Docks exported", os.path.basename(path))
        except Exception as e:
            self.app.message("Couldn't export", str(e))

    def import_docks(self):
        path = self.app.choose_file("Import docks")
        if not path:
            return
        try:
            with open(path) as f:
                data = json.load(f)
            d = docks(self.S)
            for name in data.get("names") or list(data.get("docks", {})):
                items = data["docks"].get(name)
                if not isinstance(items, list):
                    continue
                n, i = name, 2
                while n in d:
                    n = "%s %d" % (name, i)
                    i += 1
                d[n] = items
                self.S["dock_names"].append(n)
            self.S.save()
            self.rebuild()
            core.notify("Docks imported", "Scroll on the dock to switch between them.")
        except Exception as e:
            self.app.message("Couldn't import", str(e))

    # ------------------------------------------------------------ hiding, room for windows, the blur behind
    def update_hiding(self):
        mode = self.S.get("dock_hide", "always")
        act = self.W.active_win()
        full = act is not None and act.fullscreen
        hide = False
        if full:
            hide = True
        elif self.inside or self.fan is not None or self.preview is not None or self.drop_target is not None:
            hide = False
        elif mode == "auto":
            hide = True
        elif mode == "smart" and act is not None and not act.hidden:
            hide = self._overlaps(act)
        if hide != self.want_hidden:
            self.want_hidden = hide
            self._update_input()
            self.animate()

    def _overlaps(self, w):
        if winlist.GdkX11 is None or self.rest is None:
            return False
        try:
            gw = winlist.GdkX11.X11Window.foreign_new_for_display(Gdk.Display.get_default(), w.xid)
            r = gw.get_frame_extents()
        except Exception:
            return False
        x, y, bw, bh = self.to_win(self.rest[0], self.edge_gap(), self.rest[1], self.thick())
        X, Y = self.pos[0] + x, self.pos[1] + y
        return not (r.x + r.width <= X or r.x >= X + bw or r.y + r.height <= Y or r.y >= Y + bh)

    def _update_input(self):
        if self.rest is None or self.get_window() is None:
            return
        T = self.T
        if self.want_hidden and self.hidden > 0.5:
            # only a thin strip at the screen edge, to bring it back
            if self.S.get("dock_hide") in ("auto", "smart"):
                self.input_rects([self.to_win(self.rest[0] - T.s(40), 0, self.rest[1] + T.s(80), 2)])
            else:
                self.input_rects([])
            return
        extra = self.icon() * (self.magnify() - 1) if (self.inside or self.drop_target is not None) else 0
        if self.dragging is not None:
            extra = self.depth()
        self.input_rects([self.to_win(self.rest[0] - extra, 0, self.rest[1] + 2 * extra,
                                      self.edge_gap() + self.thick() + extra)])

    def _update_blur(self):
        if self.rest is None or self.get_window() is None:
            return
        look = macglass.look_of(self.S)
        rects = None
        if macglass.kwin_blur() and look in ("frosted", "dark", "light") and not self.light:
            x, y, w, h = self.to_win(self.rest[0], self.edge_gap(), self.rest[1], self.thick())
            r = min(h, w) / 2.6
            rects = macglass.round_rects(x, y, w, h, r)
        key = repr(rects)
        if key != self._blur_key:
            self._blur_key = key
            winlist.set_kde_blur(self, rects)

    def update_strut(self):
        if self.get_window() is None or self.geom is None:
            return
        reserve = self.S.get("dock_hide", "always") == "always" and self.S.get("dock_reserve", True)
        size = int(self.edge_gap() + self.thick() + self.T.s(4)) if reserve else 0
        g = self.geom
        key = (reserve, size, self.side, g.x, g.y, g.width, g.height)
        if key == self._strut_key:
            return
        self._strut_key = key
        if self.side == "bottom":
            scr_h = self.get_screen().get_height()
            winlist.set_strut(self, "bottom", (scr_h - (g.y + g.height)) + size if size else 0, g.x, g.x + g.width - 1)
        elif self.side == "left":
            winlist.set_strut(self, "left", g.x + size if size else 0, g.y, g.y + g.height - 1)
        else:
            scr_w = self.get_screen().get_width()
            winlist.set_strut(self, "right", (scr_w - (g.x + g.width)) + size if size else 0, g.y, g.y + g.height - 1)

    def _after_realize(self):
        self.place_dock()
        self._update_input()
        self._update_blur()
        self.update_strut()
        return False

    def settings_changed(self):
        self._strut_key = None
        self._blur_key = None
        self.glass = macglass.Glass()
        self.place_dock()
        self.rebuild()
        self.queue_draw()

    def shutdown(self):
        self.close_popups()
        winlist.set_strut(self, "bottom", 0, 0, 0)


def _mtime(p):
    try:
        return os.path.getmtime(p)
    except Exception:
        return 0
