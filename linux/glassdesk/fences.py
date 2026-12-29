"""Fences: glass boxes that sort the files on your desktop."""
import math, os, shutil, time, urllib.parse, uuid
import cairo
from gi.repository import Gtk, Gdk, GdkPixbuf, Gio, GLib

from . import core
from . import display_scale
from .glass import GlassWindow, text, fill_round, rounded, with_alpha, popup

URI_TARGETS = [Gtk.TargetEntry.new("text/uri-list", 0, 0)]


class Item:
    __slots__ = ("path", "name", "is_dir", "mtime", "size", "ext", "_icon", "_icon_size")

    def __init__(self, path):
        self.path = path
        try:
            st = os.stat(path)
        except FileNotFoundError:
            st = os.lstat(path)  # a broken shortcut: still show it so it can be deleted
        self.is_dir = os.path.isdir(path)
        self.mtime, self.size = st.st_mtime, (0 if self.is_dir else st.st_size)
        self.ext = "" if self.is_dir else os.path.splitext(path)[1].lower()
        self.name = os.path.basename(path)
        if path.endswith(".desktop"):
            try:
                info = Gio.DesktopAppInfo.new_from_filename(path)
                if info:
                    self.name = info.get_display_name() or self.name
            except Exception:
                pass
        self._icon, self._icon_size = None, 0

    def icon(self, size):
        if self._icon is not None and self._icon_size == size:
            return self._icon
        pb = None
        try:
            if self.ext in (".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg", ".ico", ".tif", ".tiff", ".avif") and self.size < 25_000_000:
                f = Gio.File.new_for_path(self.path)
                info = f.query_info("thumbnail::path", Gio.FileQueryInfoFlags.NONE, None)
                src = info.get_attribute_byte_string("thumbnail::path") or self.path
                pb = GdkPixbuf.Pixbuf.new_from_file_at_scale(src, size, size, True)
        except Exception:
            pb = None
        if pb is None:
            gicon = None
            try:
                if self.path.endswith(".desktop"):
                    info = Gio.DesktopAppInfo.new_from_filename(self.path)
                    gicon = info.get_icon() if info else None
                if gicon is None:
                    info = Gio.File.new_for_path(self.path).query_info("standard::icon", Gio.FileQueryInfoFlags.NONE, None)
                    gicon = info.get_icon()
                theme = Gtk.IconTheme.get_default()
                ii = theme.lookup_by_gicon(gicon, size, Gtk.IconLookupFlags.FORCE_SIZE) if gicon else None
                pb = ii.load_icon() if ii else None
            except Exception:
                pb = None
            if pb is None:
                try:
                    pb = Gtk.IconTheme.get_default().load_icon("folder" if self.is_dir else "text-x-generic", size, Gtk.IconLookupFlags.FORCE_SIZE)
                except Exception:
                    pb = None
        self._icon, self._icon_size = pb, size
        return pb


class StackTile:
    """Several files of the same type shown as one tile. Click it to open or close the stack."""
    is_stack = True

    def __init__(self, ext, members, open_):
        self.ext, self.members, self.open = ext, members, open_
        self.name = "%d %s files" % (len(members), ext.lstrip(".").upper())
        self.path = None
        self.is_dir = False


class Organizer:
    """Reads the desktop folder and decides which fence each item goes in."""

    def __init__(self, app):
        self.app = app
        self.items = {}            # path -> Item
        self.monitors = []
        self._refresh_id = 0

    @property
    def S(self):
        return self.app.settings

    def fence_ids(self):
        ids = [k for k, _n, _e in core.CATEGORIES if self.S["categories"].get(k, True)]
        ids += [c["id"] for c in self.S["custom_fences"]]
        ids += [f["id"] for f in self.S["folder_fences"]]
        return [i for i in ids if i not in self.S["hidden_fences"]]

    def fence_name(self, fid):
        opt = self.S["fence_opts"].get(fid, {})
        if opt.get("name"):
            return opt["name"]
        for c in self.S["custom_fences"]:
            if c["id"] == fid:
                return c["name"]
        for f in self.S["folder_fences"]:
            if f["id"] == fid:
                return f.get("name") or os.path.basename(f["path"].rstrip("/")) or f["path"]
        return core.CAT_NAME.get(fid, fid)

    def folder_of(self, fid):
        for f in self.S["folder_fences"]:
            if f["id"] == fid:
                return f["path"]
        return None

    def watch(self):
        for m in self.monitors:
            m.cancel()
        self.monitors = []
        dirs = [core.desktop_dir()] + [f["path"] for f in self.S["folder_fences"] if os.path.isdir(f["path"])]
        for d in dirs:
            try:
                mon = Gio.File.new_for_path(d).monitor_directory(Gio.FileMonitorFlags.WATCH_MOVES, None)
                mon.connect("changed", lambda *a: self.refresh_soon())
                self.monitors.append(mon)
            except Exception as e:
                core.log("watch %s: %s" % (d, e))

    def refresh_soon(self):
        if not self._refresh_id:
            self._refresh_id = GLib.timeout_add(350, self._refresh)

    def _refresh(self):
        self._refresh_id = 0
        self.app.refresh_fences()
        return False

    def _list(self, folder):
        out = []
        try:
            for n in os.listdir(folder):
                if n.startswith(".") or n.endswith("~"):
                    continue
                p = os.path.join(folder, n)
                try:
                    old = self.items.get(p)
                    st = os.stat(p) if os.path.exists(p) else os.lstat(p)
                    if old is not None and old.mtime == st.st_mtime:
                        out.append(old)
                    else:
                        it = Item(p)
                        self.items[p] = it
                        out.append(it)
                except OSError:
                    pass
        except OSError:
            pass
        return out

    def assign(self):
        ids = set(self.fence_ids())
        groups = {i: [] for i in ids}
        for it in self._list(core.desktop_dir()):
            fid = self.S["pins"].get(it.name)
            if fid not in ids:
                fid = core.rule_target(it.name, self.S["rules"])
            if fid not in ids:
                fid = core.category_of(it.path)
                if fid not in ids:
                    fid = "other" if "other" in ids else None
            if fid:
                groups[fid].append(it)
        for f in self.S["folder_fences"]:
            if f["id"] in ids:
                groups[f["id"]] = self._list(f["path"])
        return groups

    def all_items(self):
        return [it for g in self.assign().values() for it in g]


class Fence(GlassWindow):
    TITLE = 38

    def __init__(self, app, fid):
        self.fid = fid
        self.items = []
        self.tiles = []
        self.open_stacks = set()
        self.scroll = 0
        self.sb_grab = None     # while dragging the scrollbar: where on the thumb it was grabbed
        self.sb_hover = False
        self.hover_title = False
        self.drop_hot = False
        self.peeking = False
        super().__init__(app, "fence:" + fid, 340, 230, resizable=True)
        self._drag_item = None
        self.drag_dest_set(Gtk.DestDefaults.ALL, URI_TARGETS, Gdk.DragAction.COPY | Gdk.DragAction.MOVE | Gdk.DragAction.LINK)
        self.connect("drag-data-received", self._on_drop)
        self.connect("drag-motion", self._on_drag_motion)
        self.connect("drag-leave", lambda *a: self._set_hot(False))
        self.connect("drag-data-get", self._on_drag_get)
        self.connect("drag-end", lambda *a: setattr(self, "_drag_item", None))

    # ---- options
    @property
    def opt(self):
        return self.S["fence_opts"].setdefault(self.fid, {})

    @property
    def collapsed(self):
        if self.opt.get("peek"):
            return not self.peeking
        return bool(self.opt.get("collapsed"))

    def collapsed_height_override(self):
        return self.collapsed

    def panel_size(self):
        if core.PREVIEW:   # screenshots: GLASSDESK_PREVIEW_FENCES=apps:small,...
            for part in (os.environ.get("GLASSDESK_PREVIEW_FENCES") or "").split(","):
                if part.split(":")[0] == self.fid and ":" in part:
                    return self.shape_size(part.split(":")[1])
        w, h = super().panel_size()
        saved = self.S["positions"].get(self.key)
        if not (saved and len(saved) == 4):
            # no size chosen yet: fit the items (between 1 and 4 rows)
            cw, ch = self.cell()
            cols = max(1, int((w - self.T.s(20)) // cw))
            rows = max(1, min(4, math.ceil(len(self.items) / cols)))
            h = int(self.T.s(self.TITLE + 18) + rows * ch)
        if self.collapsed:
            return w, int(self.T.s(self.TITLE + 8))
        return w, h

    # ---- Small (2 x 2 icons), Medium (4 x 2) and Large (4 x 4), the same shapes as the widgets
    def shape_size(self, kind):
        cw, ch = self.cell()
        cols, rows = (2 if kind == "small" else 4), (4 if kind == "large" else 2)
        # Compute presets before rounding each grid cell to device pixels.
        if getattr(self.S, "desktop_factor", 1.0) != 1.0:
            scale = self.T.scale / self.S.desktop_factor
            ip = {"small": 32, "medium": 44, "large": 60}.get(self.opt.get("icon", "medium"), 44)
            return tuple(display_scale.to_screen(self.S, [
                round((cols * max(84, ip + 36) + 24) * scale),
                round((self.TITLE + 18 + rows * (ip + 44)) * scale)]))
        return int(cols * cw + 2 * self.T.s(10) + self.T.s(4)), int(self.T.s(self.TITLE + 18) + rows * ch)

    def shape_now(self):
        pw, ph = self.panel_size()
        for k in ("small", "medium", "large"):
            w, h = self.shape_size(k)
            if abs(pw - w) <= self.T.s(6) and (self.collapsed or abs(ph - h) <= self.T.s(6)):
                return k
        return None

    def set_shape(self, kind):
        self.opt["collapsed"] = False
        w, h = self.shape_size(kind)
        x, y = self.panel_origin()
        a = self.app.workarea()
        if x + w > a.x + a.width:
            x = max(a.x, a.x + a.width - w)
        if y + h > a.y + a.height:
            y = max(a.y, a.y + a.height - h)
        self.S["positions"][self.key] = display_scale.to_layout(self.S, [x, y, w, h])
        self.S.save()
        self.apply_size()
        self.place(x, y)
        self.queue_draw()

    def icon_px(self):
        return int(self.T.s({"small": 32, "medium": 44, "large": 60}.get(self.opt.get("icon", "medium"), 44)))

    def cell(self):
        ip = self.icon_px()
        return int(max(self.T.s(84), ip + self.T.s(36))), int(ip + self.T.s(44))

    def set_items(self, items):
        key = self.opt.get("sort", "name")
        if key == "type":
            items.sort(key=lambda i: (not i.is_dir, i.ext, i.name.lower()))
        elif key == "date":
            items.sort(key=lambda i: -i.mtime)
        elif key == "size":
            items.sort(key=lambda i: -i.size)
        else:
            items.sort(key=lambda i: (not i.is_dir, i.name.lower()))
        n_old = len(self.items)
        self.items = items
        self.build_tiles()
        saved = self.S["positions"].get(self.key)
        if n_old != len(items) and not (saved and len(saved) == 4):
            self.apply_size()
        self.queue_draw()

    def build_tiles(self):
        """What the fence shows: its items, with 4+ files of one type folded into a stack."""
        if not self.S.get("stacks", True) or self.app.organizer.folder_of(self.fid):
            self.tiles = list(self.items)
            return
        by = {}
        for it in self.items:
            if not it.is_dir and it.ext and it.ext not in (".desktop", ".lnk", ".url"):
                by.setdefault(it.ext, []).append(it)
        tiles, done = [], set()
        for it in self.items:
            grp = by.get(it.ext) if not it.is_dir else None
            if grp and len(grp) >= 4:
                if it.ext in done:
                    continue
                done.add(it.ext)
                st = StackTile(it.ext, grp, it.ext in self.open_stacks)
                tiles.append(st)
                if st.open:
                    tiles.extend(grp)
            else:
                tiles.append(it)
        self.tiles = tiles

    def toggle_stack(self, st):
        if st.ext in self.open_stacks:
            self.open_stacks.discard(st.ext)
        else:
            self.open_stacks.add(st.ext)
        self.build_tiles()
        self.scroll = min(self.scroll, self.max_scroll())
        self.queue_draw()

    def anim_top(self):
        return self.title_rect()[1] + self.title_rect()[3]

    def in_open_stack(self, it):
        return any(getattr(t, "is_stack", False) and t.open and it in t.members for t in self.tiles)

    # ---- layout
    def title_rect(self):
        x, y, w, h = self.panel_rect()
        return x, y, w, self.T.s(self.TITLE)

    def grid_rect(self):
        x, y, w, h = self.panel_rect()
        p = self.T.s(10)
        t = self.T.s(self.TITLE)
        return x + p, y + t + self.T.s(4), w - 2 * p, h - t - self.T.s(12)

    def cols(self):
        gx, gy, gw, gh = self.grid_rect()
        cw, ch = self.cell()
        return max(1, int(gw // cw))

    def item_at(self, x, y):
        if self.collapsed:
            return None
        gx, gy, gw, gh = self.grid_rect()
        if not (gx <= x < gx + gw and gy <= y < gy + gh):
            return None
        cw, ch = self.cell()
        cols = self.cols()
        pad = (gw - cols * cw) / 2
        c = int((x - gx - pad) // cw)
        r = int((y - gy + self.scroll) // ch)
        if c < 0 or c >= cols:
            return None
        i = r * cols + c
        return i if 0 <= i < len(self.tiles) else None

    # ---- the scrollbar: a real one you can grab. It sits just inside the resize edge
    # (it used to be drawn on top of that edge, so grabbing it resized the fence instead)
    def sb_track(self):
        px, py, pw, ph = self.panel_rect()
        gx, gy, gw, gh = self.grid_rect()
        e, w = self.app.theme.s(7), self.T.s(16)
        top = gy + self.T.s(2)
        return px + pw - e - w, top, w, max(self.T.s(30), py + ph - self.app.theme.s(20) - self.T.s(4) - top)

    def sb_thumb(self):
        tx, ty, tw, th = self.sb_track()
        gh = self.grid_rect()[3]
        ms = max(1, self.max_scroll())
        h = min(th, max(self.T.s(28), th * gh / (gh + self.max_scroll())))
        return tx, ty + (th - h) * self.scroll / ms, tw, h

    def in_sb(self, x, y):
        if self.collapsed or self.max_scroll() <= 0:
            return False
        tx, ty, tw, th = self.sb_track()
        return tx <= x < tx + tw and ty <= y < ty + th

    def scroll_to_thumb(self, top):
        tx, ty, tw, th = self.sb_track()
        h = self.sb_thumb()[3]
        old = self.scroll
        self.scroll = int(round(max(0, min(1, (top - ty) / max(1, th - h))) * self.max_scroll()))
        if self.scroll != old:
            self.queue_draw()

    def _on_press(self, w, e):
        if e.button == 1 and self.in_sb(e.x, e.y):
            tx, ty, tw, th = self.sb_thumb()
            if ty <= e.y < ty + th:
                self.sb_grab = e.y - ty
            else:
                self.sb_grab = th / 2
                self.scroll_to_thumb(e.y - self.sb_grab)
            self.queue_draw()
            return True
        return super()._on_press(w, e)

    def _on_motion(self, w, e):
        if self.sb_grab is not None:
            self.scroll_to_thumb(e.y - self.sb_grab)
            return True
        return super()._on_motion(w, e)

    def _on_release(self, w, e):
        if self.sb_grab is not None:
            self.sb_grab = None
            self.sb_hover = self.in_sb(e.x, e.y)
            self.queue_draw()
            return True
        return super()._on_release(w, e)

    def max_scroll(self):
        gx, gy, gw, gh = self.grid_rect()
        cw, ch = self.cell()
        rows = math.ceil(len(self.tiles) / self.cols())
        return max(0, rows * ch - gh)

    # ---- paint
    def paint(self, cr):
        T = self.T
        x, y, w, h = self.panel_rect()
        color = self.opt.get("color")
        if color:
            c = core.hex_rgb(color)
            cr.set_source_rgba(c[0], c[1], c[2], 0.16)
            cr.paint()
        tx, ty, tw, th = self.title_rect()
        if self.hover_title:
            cr.rectangle(tx, ty, tw, th)
            cr.set_source_rgba(*T.hover)
            cr.fill()
        dot = core.hex_rgb(color) if color else T.accent
        cr.arc(tx + T.s(16), ty + th / 2, T.s(3.5), 0, 2 * math.pi)
        cr.set_source_rgba(dot[0], dot[1], dot[2], 1)
        cr.fill()
        name = self.app.organizer.fence_name(self.fid)
        if self.app.organizer.folder_of(self.fid):
            name = "📁 " + name
        if not self.draw_tabs(cr, tx + T.s(24), ty, tw - T.s(80), th):
            text(cr, name, tx + T.s(28), ty, tw - T.s(80), size=T.s(10.2), bold=True, color=T.text, h=th, valign="middle")
        text(cr, str(len(self.items)), tx, ty, tw - T.s(30), size=T.s(9), color=T.sub, align="right", h=th, valign="middle")
        # chevron
        cx, cy = tx + tw - T.s(16), ty + th / 2
        cr.set_source_rgba(*T.sub)
        cr.set_line_width(T.s(1.6))
        d = T.s(4)
        if self.collapsed:
            cr.move_to(cx - d, cy - d / 2); cr.line_to(cx, cy + d / 2); cr.line_to(cx + d, cy - d / 2)
        else:
            cr.move_to(cx - d, cy + d / 2); cr.line_to(cx, cy - d / 2); cr.line_to(cx + d, cy + d / 2)
        cr.stroke()
        if self.collapsed:
            return
        cr.rectangle(tx + T.s(12), ty + th - 1, tw - T.s(24), 1)
        cr.set_source_rgba(T.text[0], T.text[1], T.text[2], 0.1)
        cr.fill()
        gx, gy, gw, gh = self.grid_rect()
        cr.save()
        cr.rectangle(gx - 2, gy, gw + 4, gh)
        cr.clip()
        if not self.items:
            hint = "Drop files here" if self.fid not in core.CAT_NAME else "Nothing here yet"
            text(cr, hint, gx, gy, gw, size=T.s(9.5), color=T.sub, align="center", h=gh, valign="middle")
        cw, ch = self.cell()
        cols = self.cols()
        pad = (gw - cols * cw) / 2
        ip = self.icon_px()
        for i, it in enumerate(self.tiles):
            r, c = divmod(i, cols)
            cx0 = gx + pad + c * cw
            cy0 = gy + r * ch - self.scroll
            if cy0 + ch < gy or cy0 > gy + gh:
                continue
            if i == self.hover:
                fill_round(cr, cx0 + 2, cy0 + 2, cw - 4, ch - 4, T.s(10), T.hover)
            if getattr(it, "is_stack", False):
                self.draw_stack(cr, it, cx0, cy0, cw, ip)
                text(cr, it.name, cx0 + T.s(4), cy0 + T.s(8) + ip, cw - T.s(8), size=T.s(8.4), color=T.text,
                     align="center", wrap=True, lines=2)
                continue
            if self.in_open_stack(it):
                fill_round(cr, cx0 + 2, cy0 + 2, cw - 4, ch - 4, T.s(10), with_alpha(T.accent, 0.12))
            pb = it.icon(ip)
            if pb is not None:
                Gdk.cairo_set_source_pixbuf(cr, pb, cx0 + (cw - pb.get_width()) / 2, cy0 + T.s(6) + (ip - pb.get_height()) / 2)
                cr.paint()
            text(cr, it.name, cx0 + T.s(4), cy0 + T.s(8) + ip, cw - T.s(8), size=T.s(8.4), color=T.text,
                 align="center", wrap=True, lines=2, shadow=T.style == "transparent")
        cr.restore()
        if self.max_scroll() > 0 and not self.collapsed:
            # thin when idle, wider with a track behind it when the mouse is on it, like macOS
            tx, ty, tw, th = self.sb_track()
            _, by, _, bh = self.sb_thumb()
            big = self.sb_hover or self.sb_grab is not None
            bw = T.s(8) if big else T.s(4)
            bx = tx + tw - T.s(3) - bw
            if big:
                fill_round(cr, bx - 1, ty, bw + 2, th, (bw + 2) / 2, with_alpha(T.text[:3], 0.1))
            fill_round(cr, bx, by, bw, bh, bw / 2, with_alpha(T.text[:3], 0.66 if self.sb_grab is not None else 0.55 if big else 0.35))
        if self.drop_hot:
            rounded(cr, x + 2, y + 2, w - 4, h - 4, T.s(T.radius) - 2)
            cr.set_source_rgba(T.accent[0], T.accent[1], T.accent[2], 0.9)
            cr.set_line_width(2.5)
            cr.stroke()
        if not self.S["lock_positions"]:
            cr.set_source_rgba(T.text[0], T.text[1], T.text[2], 0.25)
            for k in range(3):
                for j in range(k + 1):
                    cr.arc(x + w - T.s(6) - k * T.s(4), y + h - T.s(6) - j * T.s(4), 1, 0, 2 * math.pi)
                    cr.fill()

    def draw_stack(self, cr, st, cx0, cy0, cw, ip):
        """Three of the files fanned out like a pile, with a count badge."""
        T = self.T
        n = min(3, len(st.members))
        sz = ip * 0.8
        for k in range(n - 1, -1, -1):
            pb = st.members[k].icon(int(sz))
            if pb is None:
                continue
            off = (k - 1) * ip * 0.14
            px = cx0 + (cw - sz) / 2 + off
            py = cy0 + T.s(6) + (ip - sz) / 2 - off * 0.4
            cr.save()
            cr.translate(px + sz / 2, py + sz / 2)
            cr.rotate((k - 1) * 0.16)
            Gdk.cairo_set_source_pixbuf(cr, pb, -pb.get_width() / 2, -pb.get_height() / 2)
            cr.paint()
            cr.restore()
        label = "–" if st.open else str(len(st.members))
        bh = T.s(17)
        bw = max(bh, T.s(9) * len(label) + T.s(8))
        bx, by = cx0 + (cw + ip) / 2 - bw + T.s(6), cy0 + T.s(2)
        fill_round(cr, bx, by, bw, bh, bh / 2, with_alpha(T.accent, 1))
        text(cr, label, bx, by, bw, size=T.s(8), bold=True, color=(1, 1, 1, 1), align="center", h=bh, valign="middle")

    # ---- input
    def is_drag_area(self, x, y):
        tx, ty, tw, th = self.title_rect()
        return ty <= y < ty + th

    def on_motion(self, x, y):
        sb = self.in_sb(x, y)
        if sb != self.sb_hover:
            self.sb_hover = sb
            self.queue_draw()
        tx, ty, tw, th = self.title_rect()
        ht = ty <= y < ty + th
        hv = None if sb else self.item_at(x, y)
        if ht != self.hover_title or hv != self.hover:
            self.hover_title, self.hover = ht, hv
            self.queue_draw()

    def on_leave(self):
        self.hover_title = False
        if self.sb_hover and self.sb_grab is None:
            self.sb_hover = False
            self.queue_draw()
        if self.opt.get("peek") and self.peeking:
            self.peeking = False
            self.apply_size()

    def on_enter(self):
        if self.opt.get("peek") and not self.peeking:
            self.peeking = True
            self.apply_size()

    def on_scroll(self, dy):
        old = self.scroll
        self.scroll = max(0, min(self.max_scroll(), self.scroll + dy * self.T.s(40)))
        if self.scroll != old:
            self.queue_draw()

    def on_click(self, x, y, button, event):
        if self.is_drag_area(x, y):
            return
        i = self.item_at(x, y)
        if i is not None and getattr(self.tiles[i], "is_stack", False):
            self.toggle_stack(self.tiles[i])
        elif i is not None and self.S["single_click"]:
            (self.app.end_peek(), core.open_path(self.tiles[i].path))

    def on_double_click(self, x, y):
        if self.in_sb(x, y):
            return
        if self.is_drag_area(x, y):
            if not self.opt.get("peek"):
                self.opt["collapsed"] = not self.opt.get("collapsed")
                self.S.save()
                self.apply_size()
            return
        i = self.item_at(x, y)
        if i is not None and not getattr(self.tiles[i], "is_stack", False):
            (self.app.end_peek(), core.open_path(self.tiles[i].path))

    def on_drag_start(self, x, y, event):
        i = self.item_at(x, y)
        if i is None or getattr(self.tiles[i], "is_stack", False):
            return
        self._drag_item = self.tiles[i]
        tl = Gtk.TargetList.new(URI_TARGETS)
        ctx = self.drag_begin_with_coordinates(tl, Gdk.DragAction.MOVE | Gdk.DragAction.COPY | Gdk.DragAction.LINK, 1, event, -1, -1)
        pb = self._drag_item.icon(self.icon_px())
        if pb is not None and ctx is not None:
            Gtk.drag_set_icon_pixbuf(ctx, pb, pb.get_width() // 2, pb.get_height() // 2)

    def _on_drag_get(self, _w, ctx, data, info, t):
        if self._drag_item is not None:
            data.set_uris([Gio.File.new_for_path(self._drag_item.path).get_uri()])

    def _set_hot(self, v):
        if self.drop_hot != v:
            self.drop_hot = v
            self.queue_draw()

    def _on_drag_motion(self, _w, ctx, x, y, t):
        self._set_hot(True)
        i = self.item_at(x, y)
        if i != self.hover:
            self.hover = i
            self.queue_draw()
        return False

    def _on_drop(self, _w, ctx, x, y, data, info, t):
        self._set_hot(False)
        paths = []
        for u in data.get_uris() or []:
            p = Gio.File.new_for_uri(u).get_path()
            if p:
                paths.append(p)
        if not paths:
            return
        copy = ctx.get_selected_action() == Gdk.DragAction.COPY or not (ctx.get_actions() & Gdk.DragAction.MOVE)
        i = self.item_at(x, y)
        target = self.tiles[i] if i is not None and not getattr(self.tiles[i], "is_stack", False) else None
        if target is not None and target.is_dir and target.path not in paths:
            self.app.move_files(paths, target.path, copy)
            return
        folder = self.app.organizer.folder_of(self.fid)
        desk = core.desktop_dir()
        if folder:
            self.app.move_files([p for p in paths if os.path.dirname(p) != folder], folder, copy)
            return
        outside = [p for p in paths if os.path.dirname(os.path.abspath(p)) != os.path.abspath(desk)]
        if outside:
            self.app.move_files(outside, desk, copy)
        for p in paths:
            self.app.pin(os.path.basename(p), self.fid)
        self.app.refresh_fences()

    def item_menu(self, it):
        others = [(self.app.organizer.fence_name(f), (lambda f=f: (self.app.pin(it.name, f), self.app.refresh_fences())))
                  for f in self.app.organizer.fence_ids() if f != self.fid and not self.app.organizer.folder_of(f)]
        items = [("Open", lambda: core.open_path(it.path)),
                 ("Show in file manager", lambda: core.show_in_folder(it.path)),
                 ("Copy path", lambda: Gtk.Clipboard.get(Gdk.SELECTION_CLIPBOARD).set_text(it.path, -1)),
                 None]
        if not self.app.organizer.folder_of(self.fid):
            items.append(("Move to fence", others or [("(no other fences)", None)]))
            if it.name in self.S["pins"]:
                items.append(("Back to " + core.CAT_NAME.get(core.category_of(it.path), "its fence"),
                              lambda: (self.S["pins"].pop(it.name, None), self.S.save(), self.app.refresh_fences())))
        items += [("Rename…", lambda: self.app.rename_file(it.path)),
                  ("Move to Trash", lambda: self.app.trash_file(it.path))]
        return items

    def menu_items(self):
        x, y = self.get_pointer()
        i = self.item_at(x, y)
        if i is not None and getattr(self.tiles[i], "is_stack", False):
            st = self.tiles[i]
            return [("Close stack" if st.open else "Open stack", lambda: self.toggle_stack(st)),
                    ("Turn off stacks", lambda: (self.S.__setitem__("stacks", False), self.app.settings_changed()))]
        if i is not None:
            return self.item_menu(self.tiles[i])
        opt = self.opt
        def setopt(k, v):
            opt[k] = v
            self.S.save()
            self.app.refresh_fences()
            self.apply_size()
        colors = [("Default", None), ("Blue", "#4F8DFF"), ("Purple", "#A78BFA"), ("Pink", "#F472B6"), ("Red", "#F87171"),
                  ("Orange", "#FB923C"), ("Yellow", "#FACC15"), ("Green", "#4ADE80"), ("Teal", "#2DD4BF")]
        items = [("Small", lambda: self.set_shape("small"), self.shape_now() == "small"),
                 ("Medium", lambda: self.set_shape("medium"), self.shape_now() == "medium"),
                 ("Large", lambda: self.set_shape("large"), self.shape_now() == "large"),
                 None,
                 ("Rename…", self.rename),
                 ("Sort by", [(lbl, (lambda k=k: setopt("sort", k)), opt.get("sort", "name") == k)
                              for lbl, k in (("Name", "name"), ("Type", "type"), ("Date modified", "date"), ("Size", "size"))]),
                 ("Color", [(lbl, (lambda c=c: setopt("color", c)), opt.get("color") == c) for lbl, c in colors]),
                 ("Icon size", [(lbl, (lambda k=k: setopt("icon", k)), opt.get("icon", "medium") == k)
                                for lbl, k in (("Small", "small"), ("Medium", "medium"), ("Large", "large"))]),
                 ("Roll up until I point at it", lambda: setopt("peek", not opt.get("peek")), opt.get("peek", False)),
                 None]
        if not self.app.organizer.folder_of(self.fid):
            items.append(("Add a rule to this fence…", lambda: self.app.add_rule_dialog(self.fid)))
        items += self.app.stack_menu(self)
        items += [("New fence…", self.app.new_fence_dialog),
                  ("New folder fence…", self.app.new_folder_fence_dialog),
                  None,
                  ("Put in the dock", lambda: self.app.put_fence_in_dock(self.fid)),
                  ("Hide this fence", lambda: self.app.hide_fence(self.fid))]
        if self.fid not in core.CAT_NAME:
            items.append(("Delete this fence", lambda: self.app.delete_fence(self.fid)))
        items += [None, ("GlassDesk settings", self.app.show_settings)]
        return items

    def rename(self):
        name = self.app.ask_text("Rename fence", "Fence name", self.app.organizer.fence_name(self.fid))
        if name:
            self.opt["name"] = name.strip()
            self.S.save()
            self.queue_draw()
