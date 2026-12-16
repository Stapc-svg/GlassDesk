"""GlassDesk 3.3 for Linux: what the dock, the top bar, Control Center, Spotlight and Applications share.

- one glass look for all of them (Liquid glass, Frosted, Dark, Light, Solid), like Settings > Glass on Windows
- the liquid glass rim (liquid.rim) bends your wallpaper; the middle stays clear, so real windows show through
- on KDE Plasma, KWin's own blur goes behind the frosted, dark and light looks (real glass)
- icon packs and icon colors (Default, Dark, Clear, Tinted, Color glass, Mono, Vivid, Pastel)
- MacWindow: a see-through window with smooth, quick animations
"""
import math, os, time
import cairo
from gi.repository import Gdk, GdkPixbuf, GLib, Gtk, Pango, PangoCairo

from . import core, liquid, winlist
from .glass import Backdrop, rounded, fill_round, text, with_alpha

LOOKS = [("liquid", "Liquid glass"), ("frosted", "Frosted"), ("dark", "Dark glass"), ("light", "Light glass"), ("solid", "Solid")]
ICON_STYLES = [("default", "Default"), ("dark", "Dark"), ("clear", "Clear"), ("tinted", "Tinted"), ("colorglass", "Color glass"),
               ("mono", "Mono"), ("vivid", "Vivid"), ("pastel", "Pastel")]


def now():
    return GLib.get_monotonic_time() / 1e6


def ease(t):
    t = max(0.0, min(1.0, t))
    return 1 - (1 - t) ** 3


def spring_to(v, target, dt, speed=18.0):
    """Moves v toward target, quickly and smoothly (the same for any frame rate)."""
    k = 1 - math.exp(-dt * speed)
    v += (target - v) * k
    return target if abs(target - v) < 0.002 else v


# ------------------------------------------------------------------ one glass look for everything
def look_of(S):
    return S.get("mac_look", "liquid") if S.get("mac_look", "liquid") in dict(LOOKS) else "liquid"


def kwin_blur():
    """True on KDE Plasma, where KWin blurs behind windows that ask for it."""
    return winlist.desktop_name() == "kde" and not core.PREVIEW


def round_rects(x, y, w, h, r, step=2):
    """A rounded rectangle as plain rectangles (for KWin's blur region)."""
    out = []
    r = int(min(r, w / 2, h / 2))
    yy = 0
    while yy < r:
        dy = r - yy - step / 2.0
        inset = r - math.sqrt(max(0.0, r * r - dy * dy))
        out.append((x + inset, y + yy, w - 2 * inset, step))
        out.append((x + inset, y + h - yy - step, w - 2 * inset, step))
        yy += step
    out.append((x, y + r, w, h - 2 * r))
    return out


class Glass:
    """Paints one piece of glass. Keeps the liquid rim it made, and makes it again only when it moves or resizes."""

    def __init__(self):
        self._key = None
        self._rim = None

    def paint(self, cr, app, x, y, w, h, r, sx, sy, light_mode=False, dark=None, strength=1.0, monitor=None):
        """x, y: in the window; sx, sy: the same corner on the screen (for the wallpaper behind it)."""
        S, T = app.settings, app.theme
        dark = T.dark if dark is None else dark
        look = look_of(S)
        tint = max(0, min(100, S.get("mac_tint", 16))) / 100.0
        if w < 2 or h < 2:
            return
        if look == "solid" or light_mode:
            fill_round(cr, x, y, w, h, r, (0.12, 0.125, 0.15, 0.97 if look == "solid" else 0.9) if dark else (0.95, 0.955, 0.965, 0.97 if look == "solid" else 0.9))
            self._edge(cr, x, y, w, h, r, dark, 0.5)
            return
        mon = monitor or _monitor_at(sx + w / 2, sy + h / 2)
        if look == "liquid" and liquid.AVAILABLE:
            fill_round(cr, x, y, w, h, r, (0.06, 0.07, 0.1, 0.1 + tint * 0.9) if dark else (1, 1, 1, 0.08 + tint * 0.9))
            rim = self._liquid(app, mon, sx, sy, w, h, r, dark, strength)
            if rim is not None:
                cr.set_source_surface(rim, x, y)
                cr.paint()
            self._edge(cr, x, y, w, h, r, dark, 1.0)
            return
        # frosted / dark / light: a blur behind (KWin's real one, or the blurred wallpaper), then the tint
        if not kwin_blur():
            pb = Backdrop.get(mon.width, mon.height, "acrylic") if mon is not None else None
            if pb is not None:
                cr.save()
                rounded(cr, x, y, w, h, r)
                cr.clip()
                Gdk.cairo_set_source_pixbuf(cr, pb, x - (sx - mon.x), y - (sy - mon.y))
                cr.paint()
                cr.restore()
        if look == "frosted":
            c = (0.11, 0.12, 0.16, 0.34 + tint * 0.6) if dark else (0.98, 0.98, 1.0, 0.36 + tint * 0.6)
        elif look == "dark":
            c = (0.07, 0.075, 0.095, 0.62 + tint * 0.3)
        else:
            c = (0.97, 0.97, 0.98, 0.66 + tint * 0.3)
        fill_round(cr, x, y, w, h, r, c)
        g = cairo.LinearGradient(0, y, 0, y + h)
        g.add_color_stop_rgba(0, 1, 1, 1, 0.10 if dark else 0.22)
        g.add_color_stop_rgba(0.5, 1, 1, 1, 0.0)
        cr.save()
        rounded(cr, x, y, w, h, r)
        cr.set_source(g)
        cr.fill()
        cr.restore()
        self._edge(cr, x, y, w, h, r, dark, 0.8)

    def _liquid(self, app, mon, sx, sy, w, h, r, dark, strength):
        if mon is None:
            return None
        band = min(max(6.0, min(h, w) * 0.32), app.theme.s(26)) * strength
        key = (int(sx), int(sy), int(w), int(h), int(r), dark, Backdrop._path, Backdrop._mtime, round(strength, 2))
        if key == self._key:
            return self._rim
        pb = Backdrop.get(mon.width, mon.height, "transparent")
        img = liquid.wall_array(pb, (mon.width, mon.height, "sharp"))
        if img is None:
            return None
        try:
            self._rim = liquid.rim(img, sx - mon.x, sy - mon.y, w, h, r, app.theme.s(1), band, 1.8, dark)
            self._key = key
        except Exception as e:
            core.log("liquid rim: %s" % e)
            self._rim = None
        return self._rim

    @staticmethod
    def _edge(cr, x, y, w, h, r, dark, k):
        rounded(cr, x + 0.5, y + 0.5, w - 1, h - 1, max(0, r - 0.5))
        g = cairo.LinearGradient(x, y, x + w * 0.6, y + h)
        g.add_color_stop_rgba(0, 1, 1, 1, (0.55 if dark else 0.85) * k)
        g.add_color_stop_rgba(0.45, 1, 1, 1, (0.12 if dark else 0.3) * k)
        g.add_color_stop_rgba(1, 1, 1, 1, (0.28 if dark else 0.5) * k)
        cr.set_source(g)
        cr.set_line_width(1)
        cr.stroke()
        if not dark:
            rounded(cr, x - 0.5, y - 0.5, w + 1, h + 1, r + 0.5)
            cr.set_source_rgba(0, 0, 0, 0.10 * k)
            cr.set_line_width(1)
            cr.stroke()


def _monitor_at(x, y):
    disp = Gdk.Display.get_default()
    if disp is None:
        return None
    mon = disp.get_monitor_at_point(int(x), int(y)) or disp.get_primary_monitor() or disp.get_monitor(0)
    return mon.get_geometry() if mon else None


def monitor_geometry(primary=True):
    disp = Gdk.Display.get_default()
    mon = (disp.get_primary_monitor() if primary else None) or disp.get_monitor(0)
    return mon.get_geometry()


def shadow(cr, x, y, w, h, r, strength=1.0, spread=18):
    for i in range(int(spread), 0, -3):
        rounded(cr, x - i * 0.5, y - i * 0.2, w + i, h + i, r + i * 0.5)
        cr.set_source_rgba(0, 0, 0, 0.035 * strength * (1 - i / (spread + 1)))
        cr.fill()


def pill_label(cr, s, cx, bottom, T, size=10.5, dark=True):
    """A small dark glass name label, centered on cx, its bottom at `bottom`."""
    lay = PangoCairo.create_layout(cr)
    fd = Pango.FontDescription.from_string(T.font)
    fd.set_absolute_size(T.s(size) * Pango.SCALE * 1.333)
    fd.set_weight(Pango.Weight.MEDIUM)
    lay.set_font_description(fd)
    lay.set_text(s, -1)
    tw, th = lay.get_pixel_size()
    tw = min(tw, T.s(320))
    pw, ph = tw + T.s(22), th + T.s(10)
    x, y = cx - pw / 2, bottom - ph
    fill_round(cr, x, y, pw, ph, ph / 2, (0.1, 0.1, 0.12, 0.72) if dark else (0.98, 0.98, 0.99, 0.86))
    rounded(cr, x + 0.5, y + 0.5, pw - 1, ph - 1, ph / 2)
    cr.set_source_rgba(1, 1, 1, 0.22 if dark else 0.6)
    cr.set_line_width(1)
    cr.stroke()
    lay.set_width(int(tw * Pango.SCALE))
    lay.set_ellipsize(Pango.EllipsizeMode.END)
    cr.move_to(x + T.s(11), y + (ph - th) / 2)
    cr.set_source_rgba(*((1, 1, 1, 0.96) if dark else (0.08, 0.08, 0.1, 0.95)))
    PangoCairo.show_layout(cr, lay)
    cr.new_path()
    return x, y, pw, ph


# ------------------------------------------------------------------ icon packs
class Packs:
    """Every folder in ~/.config/glassdesk/icons is an icon pack (with sub-folders). Pictures named like
    your apps are used for them; Mac names work too (Finder, Terminal, Safari, System Settings...)."""
    _index = {}
    _built_for = None

    @staticmethod
    def root():
        return os.path.join(core.CONFIG_DIR, "icons")

    @classmethod
    def names(cls):
        r = cls.root()
        try:
            return sorted(d for d in os.listdir(r) if os.path.isdir(os.path.join(r, d)))
        except Exception:
            return []

    @classmethod
    def index(cls, pack):
        if cls._built_for == pack:
            return cls._index
        idx = {}
        base = os.path.join(cls.root(), pack) if pack else None
        if base and os.path.isdir(base):
            for dp, _dn, files in os.walk(base):
                for f in files:
                    stem, ext = os.path.splitext(f)
                    if ext.lower() in (".png", ".svg", ".jpg", ".jpeg", ".ico", ".webp"):
                        idx.setdefault(stem.lower().replace("_", " ").replace("-", " "), os.path.join(dp, f))
        cls._index, cls._built_for = idx, pack
        return idx

    @classmethod
    def lookup(cls, pack, names, size):
        if not pack:
            return None
        idx = cls.index(pack)
        if not idx:
            return None
        for n in names:
            if not n:
                continue
            p = idx.get(n.lower().replace("_", " ").replace("-", " "))
            if p:
                key = ("pack", p, int(size))
                s = _cache.get(key)
                if s is None:
                    try:
                        pb = GdkPixbuf.Pixbuf.new_from_file_at_scale(p, int(size), int(size), True)
                        s = Gdk.cairo_surface_create_from_pixbuf(pb, 1, None)
                    except Exception:
                        s = None
                    _cache[key] = s
                return s
        return None


def mac_name_of(app):
    if app is None:
        return ""
    for mac, ids in winlist.MAC_NAMES.items():
        for i in ids:
            i = i.lower()
            if app.id.lower() in (i, i + ".desktop") or i in app.keys:
                return mac
    return ""


def app_names(app):
    if app is None:
        return []
    base = app.id[:-8] if app.id.endswith(".desktop") else app.id
    return [base, base.split(".")[-1], app.name, app.exe, app.wmclass, mac_name_of(app)]


# ------------------------------------------------------------------ icon colors
_cache = {}


def _arr(surf):
    import numpy as np
    w, h, st = surf.get_width(), surf.get_height(), surf.get_stride()
    surf.flush()
    a = np.ndarray(shape=(h, st // 4, 4), dtype=np.uint8, buffer=surf.get_data())[:, :w, :].astype(np.float32)
    al = a[..., 3:4] / 255.0
    rgb = np.where(al > 0, a[..., :3] / np.maximum(al, 1e-6), 0) / 255.0   # BGR, straight
    return rgb[..., ::-1], al


def _surf(rgb, al):
    import numpy as np
    h, w = al.shape[:2]
    out = cairo.ImageSurface(cairo.FORMAT_ARGB32, w, h)
    st = out.get_stride()
    d = np.ndarray(shape=(h, st // 4, 4), dtype=np.uint8, buffer=out.get_data())
    rgb = np.clip(rgb, 0, 1) * al
    d[:, :w, 0] = (rgb[..., 2] * 255).astype(np.uint8)
    d[:, :w, 1] = (rgb[..., 1] * 255).astype(np.uint8)
    d[:, :w, 2] = (rgb[..., 0] * 255).astype(np.uint8)
    d[:, :w, 3] = (np.clip(al[..., 0], 0, 1) * 255).astype(np.uint8)
    out.mark_dirty()
    return out


def _to_image(surf):
    if isinstance(surf, cairo.ImageSurface) and surf.get_format() == cairo.FORMAT_ARGB32:
        return surf
    w = h = 0
    try:
        w, h = surf.get_width(), surf.get_height()
    except Exception:
        ext = cairo.Context(surf).clip_extents()
        w, h = int(ext[2] - ext[0]), int(ext[3] - ext[1])
    img = cairo.ImageSurface(cairo.FORMAT_ARGB32, max(1, w), max(1, h))
    cr = cairo.Context(img)
    cr.set_source_surface(surf, 0, 0)
    cr.paint()
    return img


def styled(surf, style, tint=(0.49, 0.61, 1.0)):
    """The icon in one of the icon colors. Needs numpy; without it icons stay as they are."""
    if surf is None or style in ("default", "", None) or not liquid.AVAILABLE:
        return surf
    key = ("style", id(surf), style, tuple(round(c, 3) for c in tint[:3]))
    s = _cache.get(key)
    if s is not None:
        return s
    try:
        import numpy as np
        img = _to_image(surf)
        rgb, al = _arr(img)
        lum = (rgb[..., 0:1] * 0.3 + rgb[..., 1:2] * 0.59 + rgb[..., 2:3] * 0.11)
        if style == "dark":
            out = rgb * 0.58 + 0.02
            sat = lum + (out - lum) * 1.1
            out = sat
        elif style == "clear":
            out = np.ones_like(rgb) * 0.97
            al = al * (0.42 + 0.5 * lum)
        elif style == "tinted":
            t = np.array(tint[:3], dtype=np.float32)
            out = t * (0.25 + lum * 1.05)
        elif style == "colorglass":
            out = rgb * 0.82 + 0.16
            al = al * 0.66
        elif style == "mono":
            out = np.repeat(lum, 3, axis=2)
        elif style == "vivid":
            out = lum + (rgb - lum) * 1.55
            out = (out - 0.5) * 1.08 + 0.5
        elif style == "pastel":
            out = lum + (rgb - lum) * 0.62
            out = out * 0.68 + 0.32
        else:
            out = rgb
        s = _surf(out, al)
    except Exception as e:
        core.log("icon style: %s" % e)
        s = surf
    _cache[key] = (s)
    if len(_cache) > 900:
        _cache.pop(next(iter(_cache)))
    return s


def average_color(surf):
    key = ("avg", id(surf))
    c = _cache.get(key)
    if c is not None:
        return c
    c = (0.5, 0.55, 0.65)
    try:
        small = cairo.ImageSurface(cairo.FORMAT_ARGB32, 8, 8)
        cr = cairo.Context(small)
        img = _to_image(surf)
        cr.scale(8.0 / img.get_width(), 8.0 / img.get_height())
        cr.set_source_surface(img, 0, 0)
        cr.paint()
        small.flush()
        d = small.get_data()
        tr = tg = tb = ta = 0
        for i in range(0, len(d), 4):
            a = d[i + 3]
            if a > 40:
                tb += d[i]; tg += d[i + 1]; tr += d[i + 2]; ta += a
        if ta:
            c = (tr / ta, tg / ta, tb / ta)
    except Exception:
        pass
    _cache[key] = c
    return c


def tile(surf, size):
    """A Mac-style rounded tile in the icon's own color with the icon on it."""
    key = ("tile", id(surf), int(size))
    s = _cache.get(key)
    if s is not None:
        return s
    n = int(size)
    out = cairo.ImageSurface(cairo.FORMAT_ARGB32, n, n)
    cr = cairo.Context(out)
    c = average_color(surf)
    top = core.mix(c, (1, 1, 1), 0.55)
    bot = core.mix(c, (1, 1, 1), 0.2)
    r = n * 0.225
    rounded(cr, 0, 0, n, n, r)
    g = cairo.LinearGradient(0, 0, 0, n)
    g.add_color_stop_rgb(0, *top)
    g.add_color_stop_rgb(1, *bot)
    cr.set_source(g)
    cr.fill()
    img = _to_image(surf)
    k = n * 0.72 / max(img.get_width(), img.get_height())
    cr.save()
    cr.translate(n * 0.14, n * 0.14)
    cr.scale(k, k)
    cr.set_source_surface(img, 0, 0)
    cr.get_source().set_filter(cairo.FILTER_GOOD)
    cr.paint()
    cr.restore()
    rounded(cr, 0.5, 0.5, n - 1, n - 1, r)
    cr.set_source_rgba(1, 1, 1, 0.35)
    cr.set_line_width(1)
    cr.stroke()
    _cache[key] = out
    return out


def app_icon(app, size, S, window=None):
    """An app's icon as the dock shows it: icon pack first, then the icon theme, then the window's own icon;
    then the icon colors and the optional Mac-style tile."""
    size = int(size)
    s = Packs.lookup(S.get("icon_pack", ""), app_names(app), size) if app is not None else None
    if s is None and app is not None:
        s = winlist.icon_surface(app, size)
    if s is None and window is not None:
        s = winlist.windows().window_icon(window, size)
    if s is None:
        s = winlist.themed_icon("application-x-executable", size)
    return dress(s, size, S)


def dress(s, size, S):
    if s is None:
        return None
    if S.get("icon_tiles"):
        s = tile(s, size)
    return styled(s, S.get("icon_style", "default"), core.hex_rgb(S.get("icon_tint", "#7C9CFF")))


def named_icon(names, theme_name, size, S):
    """A dock icon that isn't an app (Trash, a folder, Applications...): icon pack by name, then the icon theme."""
    s = Packs.lookup(S.get("icon_pack", ""), names, size)
    if s is None:
        s = winlist.themed_icon(theme_name, int(size))
    return dress(s, size, S)


def draw_surface(cr, s, x, y, w, h, alpha=1.0):
    if s is None:
        return
    sw, sh = s.get_width(), s.get_height()
    if sw <= 0 or sh <= 0:
        return
    k = min(w / sw, h / sh)
    cr.save()
    cr.translate(x + (w - sw * k) / 2, y + (h - sh * k) / 2)
    cr.scale(k, k)
    cr.set_source_surface(s, 0, 0)
    cr.get_source().set_filter(cairo.FILTER_GOOD)
    if alpha >= 0.999:
        cr.paint()
    else:
        cr.paint_with_alpha(alpha)
    cr.restore()


# ------------------------------------------------------------------ a see-through window
class MacWindow(Gtk.Window):
    """A borderless, see-through window that stays on top and animates in step with the screen."""

    def __init__(self, app, kind="dock", popup=False, focus=False):
        super().__init__(type=Gtk.WindowType.POPUP if popup else Gtk.WindowType.TOPLEVEL)
        self.app = app
        vis = self.get_screen().get_rgba_visual()
        if vis is not None:
            self.set_visual(vis)
        self.set_app_paintable(True)
        self.set_decorated(False)
        self.set_skip_taskbar_hint(True)
        self.set_skip_pager_hint(True)
        if not popup:
            self.set_type_hint({"dock": Gdk.WindowTypeHint.DOCK, "panel": Gdk.WindowTypeHint.DIALOG,
                                "menu": Gdk.WindowTypeHint.POPUP_MENU, "notification": Gdk.WindowTypeHint.NOTIFICATION}.get(kind, Gdk.WindowTypeHint.DOCK))
            self.set_keep_above(True)
            self.stick()
            self.set_accept_focus(focus)
            self.set_focus_on_map(focus)
        self.set_title("GlassDesk")
        self.set_wmclass("glassdesk", "GlassDesk")
        self.add_events(Gdk.EventMask.BUTTON_PRESS_MASK | Gdk.EventMask.BUTTON_RELEASE_MASK | Gdk.EventMask.POINTER_MOTION_MASK |
                        Gdk.EventMask.LEAVE_NOTIFY_MASK | Gdk.EventMask.ENTER_NOTIFY_MASK | Gdk.EventMask.SCROLL_MASK |
                        Gdk.EventMask.SMOOTH_SCROLL_MASK | Gdk.EventMask.KEY_PRESS_MASK)
        self.connect("draw", self._draw)
        self.connect("delete-event", lambda *a: True)
        self._tick = 0
        self._last = 0
        self.glass = Glass()
        self.mouse = (-1, -1)
        self.pos = (0, 0)

    @property
    def S(self):
        return self.app.settings

    @property
    def T(self):
        return self.app.theme

    def s(self, v):
        return v * self.app.theme.base_scale

    def place(self, x, y, w, h):
        self.pos = (int(x), int(y))
        self.set_size_request(int(w), int(h))
        self.resize(int(w), int(h))
        self.move(int(x), int(y))

    def _draw(self, _w, cr):
        cr.set_operator(cairo.OPERATOR_SOURCE)
        cr.set_source_rgba(0, 0, 0, 0)
        cr.paint()
        cr.set_operator(cairo.OPERATOR_OVER)
        try:
            self.paint(cr)
        except Exception as e:
            core.log("%s paint: %r" % (type(self).__name__, e))
        return True

    def paint(self, cr):
        pass

    # ---- animation, in step with the screen's refresh
    def animate(self):
        if not self._tick:
            self._last = now()
            self._tick = self.add_tick_callback(self._on_tick)

    def _on_tick(self, _w, _clock):
        t = now()
        dt = min(0.05, max(0.001, t - self._last))
        self._last = t
        more = False
        try:
            more = self.step(dt)
        except Exception as e:
            core.log("%s step: %r" % (type(self).__name__, e))
        self.queue_draw()
        if not more:
            self._tick = 0
            return False
        return True

    def step(self, dt):
        return False

    def input_rects(self, rects):
        """Only these parts of the window take the mouse; clicks elsewhere go to what's behind."""
        gw = self.get_window()
        if gw is None:
            return
        reg = cairo.Region()
        for r in rects:
            reg.union(cairo.RectangleInt(int(r[0]), int(r[1]), max(1, int(r[2])), max(1, int(r[3]))))
        try:
            gw.input_shape_combine_region(reg, 0, 0)
        except Exception as e:
            core.log("input shape: %s" % e)


class Toast(MacWindow):
    """A small glass note for a moment: the dock's name when you switch docks, "Game Mode on"..."""

    def __init__(self, app):
        super().__init__(app, "notification")
        self.msg = ""
        self.sub = ""
        self.t0 = 0
        self._hide = 0
        self.connect("realize", lambda *a: self.input_rects([]))

    def show_text(self, msg, sub="", where="bottom", secs=1.6):
        T = self.T
        self.msg, self.sub = msg, sub
        g = monitor_geometry()
        w, h = int(T.s(300 if sub else 220)), int(T.s(64 if sub else 46))
        y = g.y + g.height - h - int(T.s(150)) if where == "bottom" else g.y + int(T.s(56))
        self.place(g.x + (g.width - w) // 2, y, w, h)
        self.t0 = now()
        self.show_all()
        self.input_rects([])
        self.animate()
        if self._hide:
            GLib.source_remove(self._hide)
        self._hide = GLib.timeout_add(int(secs * 1000), self._go)

    def _go(self):
        self._hide = 0
        self.hide()
        return False

    def step(self, dt):
        return now() - self.t0 < 0.3

    def paint(self, cr):
        T = self.T
        a = self.get_allocation()
        k = ease((now() - self.t0) / 0.22)
        cr.push_group()
        self.glass.paint(cr, self.app, 0, 0, a.width, a.height, a.height / 2 if not self.sub else T.s(16),
                         self.pos[0], self.pos[1], dark=True)
        if self.sub:
            text(cr, self.msg, 0, T.s(10), a.width, size=T.s(12), bold=True, color=(1, 1, 1, 0.96), align="center")
            text(cr, self.sub, 0, T.s(34), a.width, size=T.s(9.5), color=(1, 1, 1, 0.7), align="center")
        else:
            text(cr, self.msg, 0, 0, a.width, size=T.s(12), bold=True, color=(1, 1, 1, 0.96), align="center", h=a.height, valign="middle")
        cr.pop_group_to_source()
        cr.paint_with_alpha(k)
