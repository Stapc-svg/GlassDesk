"""GlassDesk 3.3 for Linux: what opens from the dock.

FanPopup: a folder or fence fans its files up in an arc above it, newest at the bottom, each with its name
on a dark pill (or a grid on glass). Click to open, drag a file out, drop files on it to put them in.
PreviewPopup: live pictures of an open app's windows. Click one to go to it, x to close it.
"""
import math, os
import cairo
from gi.repository import Gdk, GLib, Gtk, Pango, PangoCairo

from . import core, winlist, macglass
from .macglass import MacWindow, now, ease, draw_surface
from .glass import rounded, fill_round, text
from .dock import URI_TARGETS, uris_to_paths


def _ellipsize(cr, s, size, maxw, T, bold=False):
    lay = PangoCairo.create_layout(cr)
    fd = Pango.FontDescription.from_string(T.font)
    fd.set_absolute_size(size * Pango.SCALE * 1.333)
    if bold:
        fd.set_weight(Pango.Weight.BOLD)
    lay.set_font_description(fd)
    lay.set_text(s, -1)
    lay.set_width(int(maxw * Pango.SCALE))
    lay.set_ellipsize(Pango.EllipsizeMode.MIDDLE)
    return lay


class _Grabby(MacWindow):
    """A popup that closes when you click outside it or press Esc."""

    def __init__(self, dock):
        super().__init__(dock.app, popup=True)
        self.dock = dock
        self.closed = False
        self._grabbed = False
        self.connect("map-event", lambda *a: GLib.timeout_add(30, self._grab))
        self.connect("key-press-event", self._key)

    def _grab(self):
        if self.closed or self.get_window() is None:
            return False
        try:
            seat = Gdk.Display.get_default().get_default_seat()
            st = seat.grab(self.get_window(), Gdk.SeatCapabilities.ALL, True, None, None, None, None)
            self._grabbed = st == Gdk.GrabStatus.SUCCESS
        except Exception as e:
            core.log("popup grab: %s" % e)
        return False

    def ungrab(self):
        if self._grabbed:
            try:
                Gdk.Display.get_default().get_default_seat().ungrab()
            except Exception:
                pass
            self._grabbed = False

    def _key(self, _w, e):
        if e.keyval == Gdk.KEY_Escape:
            self.close()
            return True
        return False

    def outside(self, e):
        a = self.get_allocation()
        return e.x < 0 or e.y < 0 or e.x >= a.width or e.y >= a.height

    def close(self):
        if self.closed:
            return
        self.closed = True
        self.ungrab()
        self.hide()
        GLib.idle_add(lambda: (self.destroy(), False)[1])


class FanPopup(_Grabby):
    def __init__(self, dock, item, grid=False):
        super().__init__(dock)
        self.item = item
        self.files = dock.files_of(item)
        self.grid = grid or dock.side != "bottom"
        self.t0 = now()
        self.hot = None
        self.press = None
        self.hits = []
        self.scroll = 0
        self._drag_path = None
        self.connect("motion-notify-event", self._motion)
        self.connect("button-press-event", self._press)
        self.connect("button-release-event", self._release)
        self.connect("scroll-event", self._scroll)
        self.connect("leave-notify-event", lambda *a: (setattr(self, "hot", None), self.queue_draw()))
        self.connect("drag-data-get", self._drag_get)
        self.connect("drag-end", lambda *a: self.close())
        self.drag_dest_set(Gtk.DestDefaults.ALL, URI_TARGETS, Gdk.DragAction.COPY | Gdk.DragAction.MOVE)
        self.connect("drag-data-received", self._dropped)

    # ---- geometry
    def open(self):
        T = self.T
        ax, ay, bar_top = self.dock.anchor_of(self.item)
        g = macglass.monitor_geometry()
        if not self.grid:
            self.pitch = T.s(58)
            room = (bar_top if bar_top is not None else ay) - g.y - T.s(90)
            self.n = max(0, min(len(self.files), int(room // self.pitch), 14))
            self.more = len(self.files) - self.n
            curve = 0.0157 * (self.n ** 2) * self.pitch
            self.left_room = T.s(320)
            w = int(self.left_room + T.s(48) + curve + T.s(150))
            h = int(max(1, self.n) * self.pitch + T.s(70))
            x = int(ax - self.left_room - T.s(24))
            y = int((bar_top if bar_top is not None else ay) - T.s(8) - h)
            x = max(g.x, min(x, g.x + g.width - w))
            self.ax = ax - x
            self.place(x, y, w, h)
        else:
            self.cols = 4
            cell = T.s(96)
            rows = max(1, min(4, (len(self.files) + self.cols - 1) // self.cols))
            w, h = int(self.cols * cell + T.s(36)), int(rows * T.s(100) + T.s(78))
            side = self.dock.side
            if side == "bottom":
                x, y = int(ax - w / 2), int(bar_top - T.s(10) - h)
            elif side == "left":
                x, y = int(self.dock.pos[0] + self.dock.edge_gap() + self.dock.thick() + T.s(12)), int(ay - h / 2)
            else:
                x, y = int(self.dock.pos[0] + self.dock.depth() - self.dock.edge_gap() - self.dock.thick() - T.s(12) - w), int(ay - h / 2)
            x = max(g.x + 4, min(x, g.x + g.width - w - 4))
            y = max(g.y + 4, min(y, g.y + g.height - h - 4))
            self.ax = ax - x
            self.place(x, y, w, h)
        self.show_all()
        self.animate()

    def step(self, dt):
        return now() - self.t0 < 0.6

    # ---- painting
    def paint(self, cr):
        self.hits = []
        if self.grid:
            self._paint_grid(cr)
        else:
            self._paint_fan(cr)

    def _paint_fan(self, cr):
        T = self.T
        a = self.get_allocation()
        base = a.height - T.s(6)
        icon = T.s(46)
        t = now() - self.t0
        for j in range(self.n):
            p = self.files[j]
            k = ease((t - j * 0.016) / 0.2)
            if k <= 0:
                continue
            dx = 0.0157 * j * j * self.pitch
            cy = base - (j + 0.5) * self.pitch * k - (1 - k) * T.s(10)
            cx = self.ax + dx
            hot = self.hot == j
            if hot:
                fill_round(cr, cx - icon / 2 - T.s(6), cy - icon / 2 - T.s(6), icon + T.s(12), icon + T.s(12), T.s(12), (1, 1, 1, 0.22))
            draw_surface(cr, winlist.file_icon(p, int(icon * 1.4)), cx - icon / 2, cy - icon / 2, icon, icon, k)
            name = os.path.basename(p)
            lay = _ellipsize(cr, name, T.s(10.5), T.s(250), T)
            tw, th = lay.get_pixel_size()
            pw, ph = tw + T.s(22), th + T.s(10)
            px, py = cx - icon / 2 - T.s(10) - pw, cy - ph / 2
            fill_round(cr, px, py, pw, ph, ph / 2, (0.08, 0.08, 0.1, (0.86 if hot else 0.74) * k))
            cr.move_to(px + T.s(11), py + (ph - th) / 2)
            cr.set_source_rgba(1, 1, 1, 0.96 * k)
            PangoCairo.show_layout(cr, lay)
            cr.new_path()
            self.hits.append(((min(px, cx - icon / 2), cy - self.pitch / 2, (cx + icon / 2) - min(px, cx - icon / 2), self.pitch), j))
        # the button on top
        k = ease((t - self.n * 0.016) / 0.2)
        if k > 0:
            if self.item.kind == "fence":
                label = "Back to the desktop"
            elif self.more > 0:
                label = "%d more in Files…" % self.more
            else:
                label = "Open in Files"
            dx = 0.0157 * self.n * self.n * self.pitch
            cy = base - max(1, self.n) * self.pitch - T.s(22)
            lay = _ellipsize(cr, label + "  ›", T.s(10.5), T.s(260), T, bold=True)
            tw, th = lay.get_pixel_size()
            pw, ph = tw + T.s(26), th + T.s(12)
            px = self.ax + dx - pw / 2
            hot = self.hot == "top"
            fill_round(cr, px, cy - ph / 2, pw, ph, ph / 2, (0.08, 0.08, 0.1, (0.9 if hot else 0.78) * k))
            rounded(cr, px + 0.5, cy - ph / 2 + 0.5, pw - 1, ph - 1, ph / 2)
            cr.set_source_rgba(1, 1, 1, 0.25 * k)
            cr.set_line_width(1)
            cr.stroke()
            cr.move_to(px + T.s(13), cy - th / 2)
            cr.set_source_rgba(1, 1, 1, k)
            PangoCairo.show_layout(cr, lay)
            cr.new_path()
            self.hits.append(((px, cy - ph / 2, pw, ph), "top"))
        if not self.files:
            pw, ph = T.s(90), T.s(28)
            fill_round(cr, self.ax - pw / 2, base - self.pitch / 2 - ph / 2, pw, ph, ph / 2, (0.08, 0.08, 0.1, 0.74))
            text(cr, "Empty", self.ax - pw / 2, base - self.pitch / 2 - ph / 2, pw, size=T.s(10.5), color=(1, 1, 1, 0.9), align="center", h=ph, valign="middle")

    def _paint_grid(self, cr):
        T = self.T
        a = self.get_allocation()
        w, h = a.width, a.height
        k = ease((now() - self.t0) / 0.18)
        cr.push_group()
        r = T.s(18)
        macglass.shadow(cr, 0, 0, w, h, r, 0.8, 12)
        self.glass.paint(cr, self.app, 0, 0, w, h, r, self.pos[0], self.pos[1])
        dark = T.dark or macglass.look_of(self.S) == "dark"
        tc = (1, 1, 1, 0.96) if dark else (0.08, 0.08, 0.1, 0.95)
        sc = (1, 1, 1, 0.65) if dark else (0.1, 0.1, 0.14, 0.6)
        name = self.dock.item_name(self.item)
        text(cr, name, T.s(18), T.s(14), w - T.s(200), size=T.s(13), bold=True, color=tc)
        label = "Back to the desktop" if self.item.kind == "fence" else "Open in Files"
        bw = T.s(150)
        bx, by, bh = w - bw - T.s(14), T.s(12), T.s(26)
        fill_round(cr, bx, by, bw, bh, bh / 2, (1, 1, 1, 0.22 if self.hot == "top" else 0.14) if dark else (0, 0, 0, 0.1 if self.hot == "top" else 0.06))
        text(cr, label, bx, by, bw, size=T.s(9.5), bold=True, color=tc, align="center", h=bh, valign="middle")
        self.hits.append(((bx, by, bw, bh), "top"))
        cell_w, cell_h = (w - T.s(36)) / self.cols, T.s(100)
        top = T.s(54)
        cr.save()
        cr.rectangle(0, top, w, h - top - T.s(6))
        cr.clip()
        for j, p in enumerate(self.files):
            row, col = divmod(j, self.cols)
            x = T.s(18) + col * cell_w
            y = top + row * cell_h - self.scroll
            if y > h or y + cell_h < top:
                continue
            if self.hot == j:
                fill_round(cr, x + T.s(4), y, cell_w - T.s(8), cell_h - T.s(6), T.s(12), (1, 1, 1, 0.16) if dark else (0, 0, 0, 0.07))
            ic = T.s(48)
            draw_surface(cr, winlist.file_icon(p, int(ic * 1.4)), x + (cell_w - ic) / 2, y + T.s(8), ic, ic)
            text(cr, os.path.basename(p), x + T.s(6), y + T.s(62), cell_w - T.s(12), size=T.s(8.8), color=tc, align="center", wrap=True, lines=2)
            self.hits.append(((x, y, cell_w, cell_h), j))
        cr.restore()
        if not self.files:
            text(cr, "This is empty", 0, top + T.s(24), w, size=T.s(11), color=sc, align="center")
        cr.pop_group_to_source()
        cr.paint_with_alpha(k)

    # ---- the mouse
    def hit(self, x, y):
        for (hx, hy, hw, hh), what in reversed(self.hits):
            if hx <= x < hx + hw and hy <= y < hy + hh:
                return what
        return None

    def _motion(self, _w, e):
        h = self.hit(e.x, e.y)
        if self.press is not None and isinstance(self.press[2], int) and self._drag_path is None:
            if math.hypot(e.x - self.press[0], e.y - self.press[1]) > self.T.s(8):
                self._drag_path = self.files[self.press[2]]
                self.ungrab()
                tl = Gtk.TargetList.new(URI_TARGETS)
                self.drag_begin_with_coordinates(tl, Gdk.DragAction.COPY | Gdk.DragAction.MOVE, 1, e, int(e.x), int(e.y))
                return True
        if h != self.hot:
            self.hot = h
            self.queue_draw()
        return True

    def _press(self, _w, e):
        if self.outside(e):
            self.close()
            return True
        if e.button == 1:
            self.press = (e.x, e.y, self.hit(e.x, e.y))
        elif e.button == 3:
            h = self.hit(e.x, e.y)
            if isinstance(h, int):
                p = self.files[h]
                self.ungrab()
                from .glass import popup
                popup(self, [("Open", lambda: (core.open_path(p), self.close())),
                             ("Show in Files", lambda: (core.show_in_folder(p), self.close())),
                             ("Move to Trash", lambda: (self.app.trash_file(p), self.close()))], e)
        return True

    def _release(self, _w, e):
        if e.button != 1 or self.press is None:
            return True
        what = self.press[2]
        self.press = None
        if self._drag_path is not None:
            return True
        if what is not None and what == self.hit(e.x, e.y):
            if what == "top":
                if self.item.kind == "fence":
                    self.dock.fence_to_desktop(self.item.fid)
                else:
                    core.open_path(self.item.path)
            else:
                core.open_path(self.files[what])
            self.close()
        return True

    def _scroll(self, _w, e):
        if not self.grid:
            return True
        rows = (len(self.files) + self.cols - 1) // self.cols
        a = self.get_allocation()
        mx = max(0, rows * self.T.s(100) - (a.height - self.T.s(60)))
        dy = 0
        if e.direction == Gdk.ScrollDirection.UP:
            dy = -1
        elif e.direction == Gdk.ScrollDirection.DOWN:
            dy = 1
        elif e.direction == Gdk.ScrollDirection.SMOOTH:
            dy = e.get_scroll_deltas()[2]
        self.scroll = max(0, min(mx, self.scroll + dy * self.T.s(50)))
        self.queue_draw()
        return True

    def _drag_get(self, _w, _ctx, data, _info, _t):
        if self._drag_path:
            data.set_uris([GLib.filename_to_uri(self._drag_path, None)])

    def _dropped(self, _w, ctx, x, y, data, info, t):
        paths = uris_to_paths(data)
        if paths:
            self.dock.drop_on(self.item, paths)
        GLib.timeout_add(200, lambda: (self.close(), False)[1])

    def close(self):
        if self.dock.fan is self:
            self.dock.fan = None
            self.dock.update_hiding()
            self.dock.queue_draw()
        super().close()


class PreviewPopup(MacWindow):
    """Pictures of an app's open windows above its dock icon."""

    def __init__(self, dock, item):
        super().__init__(dock.app, popup=True)
        self.dock = dock
        self.item = item
        self.wins = list(item.wins)
        self.hot = None
        self.hot_x = False
        self.hits = []
        self.t0 = now()
        self._close = 0
        self.closed = False
        self.inside = False
        self.connect("motion-notify-event", self._motion)
        self.connect("button-release-event", self._release)
        self.connect("enter-notify-event", lambda *a: (setattr(self, "inside", True), self.keep()))
        self.connect("leave-notify-event", self._leave)

    def open(self):
        T = self.T
        W = self.dock.W
        for w in self.wins:
            W.grab_thumb(w)
        self.card_w, self.thumb_h = T.s(210), T.s(128)
        n = len(self.wins)
        cols = min(n, 5)
        rows = (n + cols - 1) // cols
        w = int(cols * self.card_w + (cols + 1) * T.s(10))
        h = int(rows * (self.thumb_h + T.s(38)) + T.s(12))
        ax, ay, bar_top = self.dock.anchor_of(self.item)
        g = macglass.monitor_geometry()
        side = self.dock.side
        if side == "bottom":
            x, y = int(ax - w / 2), int(bar_top - T.s(10) - h)
        elif side == "left":
            x, y = int(self.dock.pos[0] + self.dock.edge_gap() + self.dock.thick() + T.s(12)), int(ay - h / 2)
        else:
            x, y = int(self.dock.pos[0] + self.dock.depth() - self.dock.edge_gap() - self.dock.thick() - T.s(12) - w), int(ay - h / 2)
        x = max(g.x + 4, min(x, g.x + g.width - w - 4))
        y = max(g.y + 4, min(y, g.y + g.height - h - 4))
        self.cols = cols
        self.place(x, y, w, h)
        self.show_all()
        self.animate()

    def step(self, dt):
        return now() - self.t0 < 0.25

    def paint(self, cr):
        T = self.T
        a = self.get_allocation()
        w, h = a.width, a.height
        k = ease((now() - self.t0) / 0.16)
        cr.push_group()
        r = T.s(16)
        macglass.shadow(cr, 0, 0, w, h, r, 0.8, 12)
        self.glass.paint(cr, self.app, 0, 0, w, h, r, self.pos[0], self.pos[1])
        dark = T.dark or macglass.look_of(self.S) == "dark"
        tc = (1, 1, 1, 0.95) if dark else (0.08, 0.08, 0.1, 0.95)
        self.hits = []
        for i, win in enumerate(self.wins):
            row, col = divmod(i, self.cols)
            x = T.s(10) + col * (self.card_w + T.s(10))
            y = T.s(8) + row * (self.thumb_h + T.s(38))
            hot = self.hot == i
            if hot:
                fill_round(cr, x - T.s(4), y - T.s(2), self.card_w + T.s(8), self.thumb_h + T.s(36), T.s(12), (1, 1, 1, 0.16) if dark else (0, 0, 0, 0.07))
            # title with the app icon
            ic = T.s(16)
            draw_surface(cr, macglass.app_icon(win.app, int(ic * 2), self.S, window=win), x + T.s(2), y + T.s(4), ic, ic)
            text(cr, win.title or self.dock.item_name(self.item), x + ic + T.s(8), y + T.s(4), self.card_w - ic - T.s(34),
                 size=T.s(9.2), bold=True, color=tc)
            # the picture
            th = win.thumb
            ty = y + T.s(26)
            if th is not None:
                tw, thh = th.get_width(), th.get_height()
                s = min(self.card_w / tw, (self.thumb_h - T.s(4)) / thh)
                dw, dh = tw * s, thh * s
                ox, oy = x + (self.card_w - dw) / 2, ty + (self.thumb_h - T.s(4) - dh) / 2
                cr.save()
                rounded(cr, ox, oy, dw, dh, T.s(6))
                cr.clip()
                cr.translate(ox, oy)
                cr.scale(s, s)
                cr.set_source_surface(th, 0, 0)
                cr.get_source().set_filter(cairo.FILTER_GOOD)
                cr.paint_with_alpha(0.6 if win.hidden else 1.0)
                cr.restore()
            else:
                fill_round(cr, x + T.s(20), ty + T.s(8), self.card_w - T.s(40), self.thumb_h - T.s(24), T.s(8), (1, 1, 1, 0.08) if dark else (0, 0, 0, 0.05))
                draw_surface(cr, macglass.app_icon(win.app, 96, self.S, window=win), x + self.card_w / 2 - T.s(24), ty + self.thumb_h / 2 - T.s(30), T.s(48), T.s(48))
            if win.hidden:
                text(cr, "Minimized", x, ty + self.thumb_h - T.s(26), self.card_w, size=T.s(8.5), color=(1, 1, 1, 0.8) if dark else (0, 0, 0, 0.6), align="center")
            self.hits.append(((x - T.s(4), y - T.s(2), self.card_w + T.s(8), self.thumb_h + T.s(36)), i))
            if hot:
                cx, cy, cs = x + self.card_w - T.s(20), y + T.s(2), T.s(20)
                fill_round(cr, cx, cy, cs, cs, cs / 2, (0.95, 0.3, 0.3, 0.95) if self.hot_x else ((1, 1, 1, 0.3) if dark else (0, 0, 0, 0.18)))
                cr.set_source_rgba(1, 1, 1, 0.95)
                cr.set_line_width(T.s(1.6))
                d = cs * 0.24
                cr.move_to(cx + cs / 2 - d, cy + cs / 2 - d); cr.line_to(cx + cs / 2 + d, cy + cs / 2 + d)
                cr.move_to(cx + cs / 2 + d, cy + cs / 2 - d); cr.line_to(cx + cs / 2 - d, cy + cs / 2 + d)
                cr.stroke()
                self._x_rect = (cx, cy, cs, cs)
        cr.pop_group_to_source()
        cr.paint_with_alpha(k)

    def _hit(self, x, y):
        for (hx, hy, hw, hh), i in self.hits:
            if hx <= x < hx + hw and hy <= y < hy + hh:
                return i
        return None

    def _motion(self, _w, e):
        i = self._hit(e.x, e.y)
        xr = getattr(self, "_x_rect", None)
        on_x = i is not None and i == self.hot and xr is not None and xr[0] <= e.x < xr[0] + xr[2] and xr[1] <= e.y < xr[1] + xr[3]
        if i != self.hot or on_x != self.hot_x:
            self.hot, self.hot_x = i, on_x
            self.queue_draw()
        self.keep()
        return True

    def _release(self, _w, e):
        i = self._hit(e.x, e.y)
        if e.button != 1 or i is None:
            return True
        w = self.wins[i]
        if self.hot_x:
            self.dock.W.close(w)
            self.wins.remove(w)
            if not self.wins:
                self.close()
            else:
                self.hot = None
                self.queue_draw()
            return True
        self.dock.W.activate(w)
        self.close()
        return True

    def _leave(self, _w, e):
        if e.detail == Gdk.NotifyType.INFERIOR:
            return False
        self.inside = False
        self.hot = None
        self.close_soon()
        return False

    def keep(self):
        if self._close:
            GLib.source_remove(self._close)
            self._close = 0

    def close_soon(self):
        if self._close or self.closed:
            return
        self._close = GLib.timeout_add(320, self._maybe_close)

    def _maybe_close(self):
        self._close = 0
        if self.inside or self.dock.hover is self.item:
            return False
        self.close()
        return False

    def close(self):
        if self.closed:
            return
        self.closed = True
        self.keep()
        if self.dock.preview is self:
            self.dock.preview = None
            self.dock.queue_draw()
            self.dock.update_hiding()
        self.hide()
        GLib.idle_add(lambda: (self.destroy(), False)[1])
