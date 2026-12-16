"""GlassDesk 3.3 for Linux: the top bar, like a Mac's menu bar, and what opens from it.

Left: the GlassDesk menu (Settings, Restart GlassDesk, sleep, lock...), the app in front in bold and its window.
Right: network speed (off by default), Task Manager, battery, Wi-Fi (the networks around you), sound (scroll to
change it), Control Center, Spotlight and the clock (click it for the widget panel).
Everything is read from the usual Linux places (/proc, /sys, NetworkManager's nmcli, PipeWire/PulseAudio) in the
background, so the bar never waits.
"""
import math, os, re, signal, time
import cairo
from gi.repository import Gdk, GLib, Gtk, Pango, PangoCairo

from . import core, winlist, macglass
from .macglass import MacWindow, now, ease, draw_surface
from .glass import rounded, fill_round, text, popup


# ------------------------------------------------------------------ reading the system
class Stats:
    """CPU, memory, network speed, battery, Wi-Fi and sound, refreshed every 2 seconds in the background."""

    def __init__(self):
        self.cpu = 0.0
        self.mem = 0.0
        self.down = self.up = 0.0
        self.battery = None        # (percent, charging) or None
        self.wifi = None           # (ssid, signal 0..100) or None; False = Wi-Fi off
        self.volume = (None, False)
        self._cpu_prev = None
        self._net_prev = None
        self.listeners = []
        self._busy = False
        self.tick()
        GLib.timeout_add_seconds(2, self.tick)

    def tick(self):
        if self._busy:
            return True
        self._busy = True
        core.in_background(self._read, self._done)
        return True

    def _read(self):
        out = {}
        try:
            with open("/proc/stat") as f:
                p = [int(x) for x in f.readline().split()[1:8]]
            idle, total = p[3] + p[4], sum(p)
            if self._cpu_prev:
                di, dt = idle - self._cpu_prev[0], total - self._cpu_prev[1]
                out["cpu"] = max(0.0, min(1.0, 1 - di / dt)) if dt > 0 else 0.0
            self._cpu_prev = (idle, total)
        except Exception:
            pass
        try:
            mi = {}
            with open("/proc/meminfo") as f:
                for line in f:
                    k, v = line.split(":", 1)
                    mi[k] = int(v.split()[0])
            out["mem"] = 1 - mi.get("MemAvailable", 0) / float(mi.get("MemTotal", 1))
        except Exception:
            pass
        try:
            rx = tx = 0
            with open("/proc/net/dev") as f:
                for line in f.readlines()[2:]:
                    name, rest = line.split(":", 1)
                    if name.strip() == "lo":
                        continue
                    v = rest.split()
                    rx += int(v[0]); tx += int(v[8])
            t = time.time()
            if self._net_prev:
                dt = max(0.1, t - self._net_prev[2])
                out["down"] = max(0, rx - self._net_prev[0]) / dt
                out["up"] = max(0, tx - self._net_prev[1]) / dt
            self._net_prev = (rx, tx, t)
        except Exception:
            pass
        out["battery"] = read_battery()
        out["wifi"] = read_wifi()
        try:
            from .quick import Sound
            out["volume"] = Sound.get()
        except Exception:
            out["volume"] = (None, False)
        return out

    def _done(self, out, err=None):
        self._busy = False
        if isinstance(out, dict):
            for k, v in out.items():
                setattr(self, k, v)
        for cb in list(self.listeners):
            try:
                cb()
            except Exception as e:
                core.log("stats listener: %s" % e)


def read_battery():
    base = "/sys/class/power_supply"
    try:
        for n in sorted(os.listdir(base)):
            p = os.path.join(base, n)
            try:
                with open(os.path.join(p, "type")) as f:
                    if f.read().strip() != "Battery":
                        continue
                with open(os.path.join(p, "capacity")) as f:
                    cap = int(f.read().strip())
                st = ""
                try:
                    with open(os.path.join(p, "status")) as f:
                        st = f.read().strip()
                except Exception:
                    pass
                return cap, st in ("Charging", "Full")
            except Exception:
                continue
    except Exception:
        pass
    return None


def read_wifi():
    """(ssid, signal) of the Wi-Fi in use, False when Wi-Fi is off, None when there's no Wi-Fi."""
    if core.has("nmcli"):
        radio = core.run(["nmcli", "-t", "radio", "wifi"]).strip()
        if radio == "disabled":
            return False
        out = core.run(["nmcli", "-t", "-f", "ACTIVE,SSID,SIGNAL", "dev", "wifi"], timeout=3)
        for line in out.splitlines():
            parts = line.split(":")
            if parts and parts[0] == "yes" and len(parts) >= 3:
                try:
                    return parts[1], int(parts[-1])
                except Exception:
                    return parts[1], 60
        return ("", 0) if radio == "enabled" else None
    try:
        with open("/proc/net/wireless") as f:
            lines = f.readlines()[2:]
        if lines:
            q = float(lines[0].split()[2].rstrip("."))
            return "", int(min(100, q / 70 * 100))
    except Exception:
        pass
    return None


def human_speed(b):
    if b < 1024:
        return "%d B/s" % b
    if b < 1024 * 1024:
        return "%.0f KB/s" % (b / 1024)
    return "%.1f MB/s" % (b / 1048576)


# ------------------------------------------------------------------ little line icons
def ico_battery(cr, x, y, s, c, pct, charging, style, T):
    w, h = s * 1.55, s * 0.78
    cy = y + (s - h) / 2
    rounded(cr, x + 0.5, cy + 0.5, w - 1, h - 1, h * 0.28)
    cr.set_source_rgba(c[0], c[1], c[2], 0.5)
    cr.set_line_width(1.1)
    cr.stroke()
    fill_round(cr, x + w + 0.5, cy + h * 0.32, s * 0.09, h * 0.36, 1, (c[0], c[1], c[2], 0.5))
    fw = max(0.0, (w - 4) * pct / 100.0)
    low = pct <= 20 and not charging
    col = (0.95, 0.3, 0.3, 1) if low else ((0.3, 0.85, 0.45, 1) if charging else c)
    if style != "inside":
        fill_round(cr, x + 2, cy + 2, fw, h - 4, h * 0.18, col)
    else:
        fill_round(cr, x + 2, cy + 2, fw, h - 4, h * 0.18, (col[0], col[1], col[2], 0.45))
        text(cr, "%d" % pct, x, cy, w, size=h * 0.62, bold=True, color=c, align="center", h=h, valign="middle")
    if charging and style != "inside":
        cr.move_to(x + w * 0.55, cy + h * 0.12)
        cr.line_to(x + w * 0.38, cy + h * 0.55)
        cr.line_to(x + w * 0.52, cy + h * 0.55)
        cr.line_to(x + w * 0.45, cy + h * 0.9)
        cr.line_to(x + w * 0.64, cy + h * 0.42)
        cr.line_to(x + w * 0.5, cy + h * 0.42)
        cr.close_path()
        cr.set_source_rgba(1, 1, 1, 0.95)
        cr.fill()
    return w + s * 0.15


def ico_wifi(cr, x, y, s, c, level, off=False):
    cx, cy = x + s / 2, y + s * 0.86
    for i in range(3):
        r = s * (0.25 + i * 0.27)
        on = (not off) and level >= (i + 1) * 0.3
        cr.arc(cx, cy, r, math.radians(225), math.radians(315))
        cr.set_source_rgba(c[0], c[1], c[2], c[3] if on else 0.28)
        cr.set_line_width(s * 0.12)
        cr.set_line_cap(cairo.LINE_CAP_ROUND)
        cr.stroke()
    cr.arc(cx, cy - s * 0.02, s * 0.07, 0, 2 * math.pi)
    cr.set_source_rgba(*c)
    cr.fill()
    if off:
        cr.move_to(x + s * 0.12, y + s * 0.12)
        cr.line_to(x + s * 0.88, y + s * 0.88)
        cr.set_line_width(s * 0.1)
        cr.stroke()


def ico_speaker(cr, x, y, s, c, vol, muted):
    cr.move_to(x + s * 0.08, y + s * 0.36)
    cr.line_to(x + s * 0.28, y + s * 0.36)
    cr.line_to(x + s * 0.5, y + s * 0.16)
    cr.line_to(x + s * 0.5, y + s * 0.84)
    cr.line_to(x + s * 0.28, y + s * 0.64)
    cr.line_to(x + s * 0.08, y + s * 0.64)
    cr.close_path()
    cr.set_source_rgba(*c)
    cr.fill()
    cr.set_line_width(s * 0.09)
    cr.set_line_cap(cairo.LINE_CAP_ROUND)
    if muted or not vol:
        cr.move_to(x + s * 0.62, y + s * 0.36); cr.line_to(x + s * 0.88, y + s * 0.64)
        cr.move_to(x + s * 0.88, y + s * 0.36); cr.line_to(x + s * 0.62, y + s * 0.64)
        cr.stroke()
        return
    for i, r in enumerate((0.18, 0.32)):
        if vol > i * 0.45:
            cr.arc(x + s * 0.5, y + s * 0.5, s * r, -0.9, 0.9)
            cr.stroke()


def ico_switches(cr, x, y, s, c):
    for i, on in enumerate((True, False)):
        yy = y + s * (0.28 + i * 0.44)
        rounded(cr, x + s * 0.06, yy - s * 0.15, s * 0.88, s * 0.3, s * 0.15)
        cr.set_source_rgba(c[0], c[1], c[2], 0.9)
        cr.set_line_width(s * 0.08)
        cr.stroke()
        cx = x + s * (0.7 if on else 0.3)
        cr.arc(cx, yy, s * 0.1, 0, 2 * math.pi)
        cr.fill()


def ico_search(cr, x, y, s, c):
    cr.arc(x + s * 0.42, y + s * 0.42, s * 0.27, 0, 2 * math.pi)
    cr.set_source_rgba(*c)
    cr.set_line_width(s * 0.11)
    cr.stroke()
    cr.move_to(x + s * 0.62, y + s * 0.62)
    cr.line_to(x + s * 0.88, y + s * 0.88)
    cr.set_line_cap(cairo.LINE_CAP_ROUND)
    cr.stroke()


def ico_activity(cr, x, y, s, c):
    pts = [(0.04, 0.55), (0.28, 0.55), (0.4, 0.18), (0.58, 0.85), (0.7, 0.45), (0.96, 0.45)]
    cr.move_to(x + s * pts[0][0], y + s * pts[0][1])
    for px, py in pts[1:]:
        cr.line_to(x + s * px, y + s * py)
    cr.set_source_rgba(*c)
    cr.set_line_width(s * 0.1)
    cr.set_line_join(cairo.LINE_JOIN_ROUND)
    cr.set_line_cap(cairo.LINE_CAP_ROUND)
    cr.stroke()


def logo(cr, x, y, s, c):
    """GlassDesk's mark: a pane of glass with a light edge."""
    rounded(cr, x + s * 0.1, y + s * 0.1, s * 0.8, s * 0.8, s * 0.22)
    g = cairo.LinearGradient(x, y, x + s, y + s)
    g.add_color_stop_rgba(0, c[0], c[1], c[2], 0.95)
    g.add_color_stop_rgba(1, c[0], c[1], c[2], 0.55)
    cr.set_source(g)
    cr.fill()
    cr.move_to(x + s * 0.3, y + s * 0.62)
    cr.line_to(x + s * 0.62, y + s * 0.3)
    cr.set_source_rgba(0, 0, 0, 0.35)
    cr.set_line_width(s * 0.1)
    cr.set_line_cap(cairo.LINE_CAP_ROUND)
    cr.stroke()


# ------------------------------------------------------------------ the bar
class TopBar(MacWindow):
    def __init__(self, app, mac):
        super().__init__(app, "dock")
        self.mac = mac
        self.W = winlist.windows()
        self.stats = mac.stats
        self.hits = []
        self.hot = None
        self.hidden = 0.0
        self.want_hidden = False
        self.geom = None
        self._strut = None
        self._blur = None
        self.connect("motion-notify-event", self._motion)
        self.connect("leave-notify-event", lambda *a: (setattr(self, "hot", None), self.queue_draw()))
        self.connect("button-press-event", self._press)
        self.connect("scroll-event", self._scroll)
        self.connect("realize", lambda *a: GLib.idle_add(self._after_realize))
        self.W.on_change(self._windows)
        self.stats.listeners.append(self.queue_draw)
        GLib.timeout_add_seconds(1, self._clock)

    def height(self):
        return int(self.T.s(30))

    def place_bar(self):
        g = macglass.monitor_geometry()
        self.geom = g
        self.place(g.x, g.y, g.width, self.height() + int(self.T.s(8)))
        self.input_rects([(0, 0, g.width, self.height())])
        self._update_strut()
        self._update_blur()

    def _after_realize(self):
        self.place_bar()
        return False

    def _update_strut(self):
        if self.get_window() is None or self.geom is None:
            return
        size = self.height() if not self.want_hidden else 0
        key = (size, self.geom.x, self.geom.width)
        if key != self._strut:
            self._strut = key
            winlist.set_strut(self, "top", (self.geom.y + size) if size else 0, self.geom.x, self.geom.x + self.geom.width - 1)

    def _update_blur(self):
        look = macglass.look_of(self.S)
        rects = None
        if macglass.kwin_blur() and look in ("frosted", "dark", "light") and not self.app.light_mode and self.geom:
            rects = [(0, 0, self.geom.width, self.height())]
        if repr(rects) != self._blur:
            self._blur = repr(rects)
            winlist.set_kde_blur(self, rects)

    def _windows(self):
        act = self.W.active_win()
        hide = act is not None and act.fullscreen
        if hide != self.want_hidden:
            self.want_hidden = hide
            self.input_rects([] if hide else [(0, 0, self.geom.width if self.geom else 4000, self.height())])
            self._update_strut()
            self.animate()
        self.queue_draw()

    def _clock(self):
        self.queue_draw()
        return True

    def step(self, dt):
        nh = macglass.spring_to(self.hidden, 1.0 if self.want_hidden else 0.0, dt, 16.0)
        moving = nh != self.hidden
        self.hidden = nh
        return moving

    def settings_changed(self):
        self._strut = self._blur = None
        self.glass = macglass.Glass()
        self.place_bar()
        self.queue_draw()

    # ---- painting
    def paint(self, cr):
        T, S = self.T, self.S
        a = self.get_allocation()
        W, H = a.width, self.height()
        cr.translate(0, -self.hidden * (H + 4))
        look = macglass.look_of(S)
        dark = T.dark if look not in ("dark", "light") else look == "dark"
        light_mode = self.app.light_mode
        # glass across the whole top; the liquid rim only along the bottom edge
        if look == "liquid" and not light_mode and macglass.liquid.AVAILABLE:
            tint = max(0, min(100, S.get("mac_tint", 16))) / 100.0
            cr.rectangle(0, 0, W, H)
            cr.set_source_rgba(*((0.06, 0.07, 0.1, 0.16 + tint * 0.9) if dark else (1, 1, 1, 0.16 + tint * 0.9)))
            cr.fill()
            rim = self.glass._liquid(self.app, self.geom, self.pos[0] - H, self.pos[1] - H, W + 2 * H, 2 * H, H * 0.9, dark, 0.55)
            if rim is not None:
                cr.save()
                cr.rectangle(0, 0, W, H)
                cr.clip()
                cr.set_source_surface(rim, -H, -H)
                cr.paint()
                cr.restore()
            cr.rectangle(0, H - 1, W, 1)
            cr.set_source_rgba(1, 1, 1, 0.35 if dark else 0.6)
            cr.fill()
        else:
            cr.save()
            cr.rectangle(0, 0, W, H)
            cr.clip()
            self.glass.paint(cr, self.app, -20, -20, W + 40, H + 20, 0, self.pos[0] - 20, self.pos[1] - 20, light_mode=light_mode, dark=dark, monitor=self.geom)
            cr.restore()
        fg = (1, 1, 1, 0.95) if dark else (0.05, 0.05, 0.07, 0.92)
        sub = (fg[0], fg[1], fg[2], 0.62)
        self.hits = []
        pad = T.s(10)
        ih = T.s(15)
        cy = (H - ih) / 2
        # left: the GlassDesk menu, the app in front and its window
        x = pad
        self._hit_bg(cr, "logo", x - T.s(5), T.s(17) + T.s(10), dark)
        logo(cr, x, cy - T.s(1), T.s(17), fg)
        self.hits.append(((x - T.s(5), 0, T.s(27), H), "logo"))
        x += T.s(30)
        act = self.W.active_win()
        app_name = (act.app.name if (act is not None and act.app is not None) else (act.wmclass if act is not None else "")) or "Desktop"
        tw, _ = self._text_w(cr, app_name, T.s(10.5), True)
        self._hit_bg(cr, "app", x - T.s(6), tw + T.s(12), dark)
        text(cr, app_name, x, 0, tw + 4, size=T.s(10.5), bold=True, color=fg, h=H, valign="middle")
        self.hits.append(((x - T.s(6), 0, tw + T.s(12), H), "app"))
        x += tw + T.s(16)
        if act is not None and act.title and act.title != app_name:
            text(cr, act.title, x, 0, min(T.s(420), W * 0.3), size=T.s(10), color=sub, h=H, valign="middle")
        # right side, from the right
        items = S.get("bar_items", {})
        rx = W - pad
        when = self.app.now()
        clock = when.strftime("%a %-d %b  " if S.get("bar_date", True) else "") + when.strftime("%H:%M:%S" if S.get("bar_seconds") else "%H:%M")
        tw, _ = self._text_w(cr, clock, T.s(10.5), False)
        rx -= tw
        self._hit_bg(cr, "clock", rx - T.s(6), tw + T.s(12), dark)
        text(cr, clock, rx, 0, tw + 4, size=T.s(10.5), color=fg, h=H, valign="middle", weight=Pango.Weight.MEDIUM)
        self.hits.append(((rx - T.s(6), 0, tw + T.s(12), H), "clock"))
        rx -= T.s(14)

        def slot(key, w, draw):
            nonlocal rx
            rx -= w
            self._hit_bg(cr, key, rx - T.s(5), w + T.s(10), dark)
            draw(rx)
            self.hits.append(((rx - T.s(5), 0, w + T.s(10), H), key))
            rx -= T.s(12)

        if items.get("spotlight", True):
            slot("spotlight", ih, lambda x: ico_search(cr, x, cy, ih, fg))
        if items.get("cc", True):
            slot("cc", ih, lambda x: ico_switches(cr, x, cy, ih, fg))
        vol, muted = self.stats.volume
        if items.get("volume", True) and vol is not None:
            slot("volume", ih, lambda x: ico_speaker(cr, x, cy, ih, fg, vol, muted))
        if items.get("wifi", True) and self.stats.wifi is not None:
            wf = self.stats.wifi
            slot("wifi", ih, lambda x: ico_wifi(cr, x, cy, ih, fg, (wf[1] / 100.0) if wf else 0, wf is False))
        bat = self.stats.battery
        if items.get("battery", True) and bat is not None:
            style = S.get("bar_battery", "icon_number")
            bw = ih * 1.7 + (self._text_w(cr, "%d%%" % bat[0], T.s(9.5), False)[0] + T.s(5) if style == "icon_number" else 0)
            def draw_bat(x, bat=bat, style=style):
                if style == "icon_number":
                    tw2 = self._text_w(cr, "%d%%" % bat[0], T.s(9.5), False)[0]
                    text(cr, "%d%%" % bat[0], x, 0, tw2 + 2, size=T.s(9.5), color=fg, h=H, valign="middle")
                    x += tw2 + T.s(5)
                ico_battery(cr, x, cy, ih * (1.2 if style == "inside" else 1.0), fg, bat[0], bat[1], style, T)
            slot("battery", bw, draw_bat)
        if items.get("taskmgr", True):
            slot("taskmgr", ih, lambda x: ico_activity(cr, x, cy, ih, fg))
        if items.get("netspeed", False):
            s1 = "↓ " + human_speed(self.stats.down)
            s2 = "↑ " + human_speed(self.stats.up)
            nw = max(self._text_w(cr, s1, T.s(7.5), False)[0], self._text_w(cr, s2, T.s(7.5), False)[0])
            def draw_net(x):
                text(cr, s2, x, T.s(3), nw + 2, size=T.s(7.5), color=sub)
                text(cr, s1, x, H / 2, nw + 2, size=T.s(7.5), color=fg)
            slot("netspeed", nw, draw_net)

    def _text_w(self, cr, s, size, bold):
        lay = PangoCairo.create_layout(cr)
        fd = Pango.FontDescription.from_string(self.T.font)
        fd.set_absolute_size(size * Pango.SCALE * 1.333)
        if bold:
            fd.set_weight(Pango.Weight.BOLD)
        lay.set_font_description(fd)
        lay.set_text(s, -1)
        return lay.get_pixel_size()

    def _hit_bg(self, cr, key, x, w, dark):
        if self.hot == key or self.mac.open_from_bar == key:
            H = self.height()
            fill_round(cr, x, T_s(self, 3), w, H - T_s(self, 6), T_s(self, 6), (1, 1, 1, 0.2) if dark else (0, 0, 0, 0.1))

    # ---- the mouse
    def hit(self, x, y):
        for (hx, hy, hw, hh), k in self.hits:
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
        k = self.hit(e.x, e.y)
        if e.button == 3:
            if k == "wifi":
                self.mac.system_settings("wifi")
                return True
            if k == "taskmgr":
                self.mac.open_system_monitor()
                return True
            popup(self, self.bar_menu(), e)
            return True
        if e.button != 1 or k is None:
            return True
        x = 0
        for (hx, hy, hw, hh), kk in self.hits:
            if kk == k:
                x = self.pos[0] + hx
                break
        if k == "logo":
            popup(self, self.logo_menu(), e)
        elif k == "app":
            popup(self, self.app_menu(), e)
        elif k == "clock":
            self.mac.toggle_widget_panel()
        elif k == "spotlight":
            self.mac.show_spotlight()
        elif k == "cc":
            self.mac.toggle_cc()
        elif k == "wifi":
            self.mac.toggle_popup("wifi", x)
        elif k == "taskmgr":
            self.mac.toggle_popup("taskmgr", x)
        elif k == "volume":
            self.mac.toggle_cc()
        elif k == "battery":
            self.mac.system_settings("power")
        elif k == "netspeed":
            self.mac.open_system_monitor()
        self.queue_draw()
        return True

    def _scroll(self, _w, e):
        if self.hit(e.x, e.y) != "volume":
            return False
        from .quick import Sound
        vol, _m = self.stats.volume
        if vol is None:
            return True
        d = 0.0
        if e.direction == Gdk.ScrollDirection.UP:
            d = 0.05
        elif e.direction == Gdk.ScrollDirection.DOWN:
            d = -0.05
        elif e.direction == Gdk.ScrollDirection.SMOOTH:
            d = -e.get_scroll_deltas()[2] * 0.05
        v = max(0.0, min(1.0, vol + d))
        self.stats.volume = (v, False)
        core.in_background(lambda: Sound.set(v), lambda *a: None)
        self.queue_draw()
        return True

    # ---- menus
    def logo_menu(self):
        m = self.mac
        return [("About GlassDesk", lambda: self.app.show_settings("about")),
                None,
                ("GlassDesk Settings…", self.app.show_settings),
                ("System Settings…", lambda: m.system_settings("")),
                ("Applications", self.app.show_apps),
                None,
                ("Good to know", self.app.show_good_to_know),
                ("Restart GlassDesk", m.restart_glassdesk),
                None,
                ("Sleep", lambda: m.power("suspend")),
                ("Restart…", lambda: m.power("reboot")),
                ("Shut Down…", lambda: m.power("poweroff")),
                None,
                ("Lock Screen", lambda: m.power("lock")),
                ("Log Out…", lambda: m.power("logout")),
                None,
                ("Quit GlassDesk", self.app.quit_app)]

    def app_menu(self):
        act = self.W.active_win()
        if act is None:
            return [("Show desktop", lambda: winlist.show_desktop(True)), ("Applications", self.app.show_apps)]
        out = [("Minimize", lambda: self.W.minimize(act)),
               ("Close window", lambda: self.W.close(act))]
        if act.app is not None:
            out += [None, ("New window", act.app.launch),
                    ("Quit %s" % act.app.name, lambda: [self.W.close(w) for w in self.W.of_app(act.app.id)])]
        return out

    def bar_menu(self):
        S = self.S
        items = S.setdefault("bar_items", {})

        def tog(k, default=True):
            return (lambda: (items.__setitem__(k, not items.get(k, default)), S.save(), self.queue_draw()))
        show = [("Network speed", tog("netspeed", False), items.get("netspeed", False)),
                ("Task Manager", tog("taskmgr"), items.get("taskmgr", True)),
                ("Battery", tog("battery"), items.get("battery", True)),
                ("Wi-Fi", tog("wifi"), items.get("wifi", True)),
                ("Sound", tog("volume"), items.get("volume", True)),
                ("Control Center", tog("cc"), items.get("cc", True)),
                ("Spotlight", tog("spotlight"), items.get("spotlight", True)),
                None,
                ("Date", lambda: (S.__setitem__("bar_date", not S.get("bar_date", True)), S.save(), self.queue_draw()), S.get("bar_date", True)),
                ("Seconds", lambda: (S.__setitem__("bar_seconds", not S.get("bar_seconds")), S.save(), self.queue_draw()), S.get("bar_seconds", False))]
        bat = [(lbl, (lambda k=k: (S.__setitem__("bar_battery", k), S.save(), self.queue_draw())), S.get("bar_battery", "icon_number") == k)
               for lbl, k in (("Icon and number", "icon_number"), ("Icon only", "icon"), ("Number inside the battery", "inside"))]
        looks = [(lbl, (lambda k=k: self.mac.set_look(k)), macglass.look_of(S) == k) for k, lbl in macglass.LOOKS]
        return [("Show", show), ("Battery", bat), ("Glass", looks), None,
                ("Top bar settings…", lambda: self.app.show_settings("menubar")),
                ("Turn off the top bar", lambda: self.mac.set_on("topbar_on", False))]


def T_s(win, v):
    return win.T.s(v)


# ------------------------------------------------------------------ panels that open from the bar
class BarPanel(MacWindow):
    """A glass panel that drops from the top bar and closes when you click outside it or press Esc."""
    WIDTH = 320

    def __init__(self, app, mac, key):
        super().__init__(app, popup=True)
        self.mac = mac
        self.key = key
        self.t0 = now()
        self.closed = False
        self._grabbed = False
        self.hits = []
        self.hot = None
        self.drag = None
        self.connect("map-event", lambda *a: GLib.timeout_add(30, self._grab))
        self.connect("key-press-event", self._key)
        self.connect("motion-notify-event", self._motion)
        self.connect("button-press-event", self._press)
        self.connect("button-release-event", self._release)
        self.connect("leave-notify-event", lambda *a: (setattr(self, "hot", None), self.queue_draw()))

    def open_at(self, right_x=None, h=200, from_right=True):
        T = self.T
        g = macglass.monitor_geometry()
        w = int(T.s(self.WIDTH))
        top = g.y + int(T.s(30)) + int(T.s(6))
        if right_x is None:
            x = g.x + g.width - w - int(T.s(8))
        else:
            x = int(max(g.x + 8, min(right_x - w / 2, g.x + g.width - w - 8)))
        self.place(x, top, w, int(h))
        self.show_all()
        self.animate()

    def _grab(self):
        if self.closed or self.get_window() is None:
            return False
        try:
            seat = Gdk.Display.get_default().get_default_seat()
            self._grabbed = seat.grab(self.get_window(), Gdk.SeatCapabilities.ALL, True, None, None, None, None) == Gdk.GrabStatus.SUCCESS
        except Exception as e:
            core.log("panel grab: %s" % e)
        return False

    def ungrab(self):
        if self._grabbed:
            try:
                Gdk.Display.get_default().get_default_seat().ungrab()
            except Exception:
                pass
            self._grabbed = False

    def step(self, dt):
        return now() - self.t0 < 0.35

    def _key(self, _w, e):
        if e.keyval == Gdk.KEY_Escape:
            self.close()
            return True
        return False

    def close(self):
        if self.closed:
            return
        self.closed = True
        self.ungrab()
        if self.mac.panel is self:
            self.mac.panel = None
            self.mac.open_from_bar = None
            if self.mac.bar is not None:
                self.mac.bar.queue_draw()
        self.hide()
        GLib.idle_add(lambda: (self.destroy(), False)[1])

    # the panel pops down from the bar with a spring
    def paint(self, cr):
        T = self.T
        a = self.get_allocation()
        t = (now() - self.t0) / 0.28
        k = ease(t)
        sc = 0.94 + 0.06 * (1 - (1 - min(1, t)) ** 3 * math.cos(min(1, t) * 3.0))
        cr.push_group()
        cr.translate(a.width / 2, 0)
        cr.scale(sc, sc)
        cr.translate(-a.width / 2, 0)
        r = T.s(18)
        macglass.shadow(cr, 0, 0, a.width, a.height, r, 0.8, 10)
        self.glass.paint(cr, self.app, 0, 0, a.width, a.height, r, self.pos[0], self.pos[1], light_mode=self.app.light_mode, dark=self.dark)
        if macglass.look_of(self.S) == "liquid" and not self.app.light_mode:
            fill_round(cr, 0, 0, a.width, a.height, r, (0.05, 0.06, 0.09, 0.3) if self.dark else (1, 1, 1, 0.38))
        self.hits = []
        self.body(cr, a.width, a.height)
        cr.pop_group_to_source()
        cr.paint_with_alpha(k)

    @property
    def dark(self):
        look = macglass.look_of(self.S)
        return self.T.dark if look not in ("dark", "light") else look == "dark"

    @property
    def fg(self):
        return (1, 1, 1, 0.95) if self.dark else (0.05, 0.05, 0.07, 0.92)

    @property
    def sub(self):
        f = self.fg
        return (f[0], f[1], f[2], 0.6)

    def body(self, cr, w, h):
        pass

    def hit(self, x, y):
        for (hx, hy, hw, hh), k in reversed(self.hits):
            if hx <= x < hx + hw and hy <= y < hy + hh:
                return k
        return None

    def _motion(self, _w, e):
        if self.drag is not None:
            self.on_drag(self.drag, e.x, e.y)
            return True
        h = self.hit(e.x, e.y)
        if h != self.hot:
            self.hot = h
            self.queue_draw()
        return True

    def _press(self, _w, e):
        a = self.get_allocation()
        if e.x < 0 or e.y < 0 or e.x >= a.width or e.y >= a.height:
            self.close()
            return True
        k = self.hit(e.x, e.y)
        if k is not None and isinstance(k, tuple) and k[0] == "slider":
            self.drag = k
            self.on_drag(k, e.x, e.y)
            return True
        if e.button == 1 and k is not None:
            self.on_click(k, e)
        elif e.button == 3 and k is not None:
            self.on_right(k, e)
        return True

    def _release(self, _w, e):
        if self.drag is not None:
            self.on_drag_end(self.drag)
            self.drag = None
        return True

    def on_click(self, k, e):
        pass

    def on_right(self, k, e):
        pass

    def on_drag(self, k, x, y):
        pass

    def on_drag_end(self, k):
        pass

    # little drawing helpers
    def tile(self, cr, x, y, w, h, key=None, r=None):
        T = self.T
        fill_round(cr, x, y, w, h, r if r is not None else T.s(14),
                   (1, 1, 1, 0.13 if self.hot != key or key is None else 0.2) if self.dark else (1, 1, 1, 0.5 if self.hot != key or key is None else 0.7))
        if key is not None:
            self.hits.append(((x, y, w, h), key))

    def round_button(self, cr, cx, cy, r, on, key, draw_icon):
        T = self.T
        cr.arc(cx, cy, r, 0, 2 * math.pi)
        if on:
            cr.set_source_rgba(*(T.accent + (1,)))
        else:
            cr.set_source_rgba(*((1, 1, 1, 0.2) if self.dark else (0, 0, 0, 0.1)))
        cr.fill()
        draw_icon(cx - r * 0.55, cy - r * 0.55, r * 1.1, (1, 1, 1, 1) if on else self.fg)
        self.hits.append(((cx - r, cy - r, 2 * r, 2 * r), key))

    def slider(self, cr, x, y, w, h, value, key, draw_icon):
        T = self.T
        fill_round(cr, x, y, w, h, h / 2, (1, 1, 1, 0.16) if self.dark else (0, 0, 0, 0.08))
        fw = max(h, w * max(0.0, min(1.0, value)))
        fill_round(cr, x, y, fw, h, h / 2, (1, 1, 1, 0.92))
        draw_icon(x + h * 0.22, y + h * 0.22, h * 0.56, (0.25, 0.26, 0.3, 0.9))
        self.hits.append(((x, y - T.s(4), w, h + T.s(8)), ("slider", key, x, w)))


class ControlCenter(BarPanel):
    WIDTH = 330

    def __init__(self, app, mac):
        super().__init__(app, mac, "cc")
        from .quick import Radios, DarkMode, Brightness
        self.wifi = self.bt = self.darkm = None
        self.bright = None
        self.vol = mac.stats.volume[0]
        self.awake = mac.keep_awake_on()
        self.focus = mac.focus_on()
        core.in_background(lambda: (Radios.wifi(), Radios.bluetooth(), DarkMode.get(), Brightness.get()), self._got)
        self._music_t = GLib.timeout_add(1000, lambda: (self.queue_draw(), True)[1])
        self.connect("destroy", lambda *a: GLib.source_remove(self._music_t))

    def _got(self, r, err=None):
        if r:
            self.wifi, self.bt, self.darkm, self.bright = r
        if self.get_window() is not None and not self.closed:
            self.place(self.pos[0], self.pos[1], self.get_allocation().width, self.needed())
        self.queue_draw()

    def needed(self):
        T = self.T
        return int(T.s(12) * 4 + T.s(128) + T.s(46) + (T.s(56) if self.bright is not None else 0) + T.s(56) + T.s(58))

    def open(self):
        self.open_at(None, self.needed())

    def music(self):
        return self.app.widgets.get("show_music")

    def body(self, cr, w, h):
        T = self.T
        p = T.s(12)
        col = (w - 3 * p) / 2
        fg, sub = self.fg, self.sub
        # connectivity tile
        th = T.s(128)
        self.tile(cr, p, p, col, th)
        rows = [("wifi", "Wi-Fi", self.wifi, lambda x, y, s, c: ico_wifi(cr, x, y, s, c, 1.0, self.wifi is False)),
                ("bt", "Bluetooth", self.bt, lambda x, y, s, c: _ico_bt(cr, x, y, s, c)),
                ("awake", "Keep awake", self.awake, lambda x, y, s, c: _ico_cup(cr, x, y, s, c))]
        for i, (k, label, on, ic) in enumerate(rows):
            cy = p + T.s(24) + i * T.s(40)
            self.round_button(cr, p + T.s(24), cy, T.s(15), bool(on), k, ic)
            text(cr, label, p + T.s(46), cy - T.s(10), col - T.s(50), size=T.s(9.6), bold=True, color=fg)
            state = {None: "Not available", True: "On", False: "Off"}[on if on in (None, True, False) else bool(on)]
            text(cr, state, p + T.s(46), cy + T.s(2), col - T.s(50), size=T.s(8.4), color=sub)
        # dark mode and focus
        x2 = p * 2 + col
        hh = (th - p) / 2
        for i, (k, label, on, ic) in enumerate((("dark", "Dark Mode", self.darkm, lambda x, y, s, c: _ico_moon(cr, x, y, s, c)),
                                                ("focus", "Focus", self.focus, lambda x, y, s, c: _ico_moon(cr, x, y, s, c, True)))):
            y = p + i * (hh + p)
            self.tile(cr, x2, y, col, hh, k)
            self.round_button(cr, x2 + T.s(24), y + hh / 2, T.s(14), bool(on), k, ic)
            text(cr, label, x2 + T.s(44), y, col - T.s(48), size=T.s(9.6), bold=True, color=fg, h=hh, valign="middle")
        y = p + th + p
        # screenshot and applications
        bw = (w - 3 * p) / 2
        for i, (k, label, ic) in enumerate((("shot", "Screenshot", _ico_shot), ("apps", "Applications", _ico_grid))):
            x = p + i * (bw + p)
            self.tile(cr, x, y, bw, T.s(46), k)
            ic(cr, x + T.s(12), y + T.s(13), T.s(20), fg)
            text(cr, label, x + T.s(40), y, bw - T.s(44), size=T.s(9.6), bold=True, color=fg, h=T.s(46), valign="middle")
        y += T.s(46) + p
        # sliders
        if self.bright is not None:
            text(cr, "Display", p + T.s(4), y, w, size=T.s(9.4), bold=True, color=fg)
            self.slider(cr, p, y + T.s(20), w - 2 * p, T.s(26), self.bright / 100.0, "bright", lambda x, yy, s, c: _ico_sun(cr, x, yy, s, c))
            y += T.s(56)
        text(cr, "Sound", p + T.s(4), y, w, size=T.s(9.4), bold=True, color=fg)
        if self.vol is not None:
            self.slider(cr, p, y + T.s(20), w - 2 * p, T.s(26), self.vol, "vol", lambda x, yy, s, c: ico_speaker(cr, x, yy, s, c, self.vol, False))
        else:
            text(cr, "No sound device found", p + T.s(4), y + T.s(22), w, size=T.s(9), color=sub)
        y += T.s(56)
        # music
        mw = self.music()
        self.tile(cr, p, y, w - 2 * p, T.s(58))
        if mw is not None and mw.title:
            cov = getattr(mw, "cover", None)
            if cov is not None:
                cr.save()
                rounded(cr, p + T.s(9), y + T.s(9), T.s(40), T.s(40), T.s(8))
                cr.clip()
                Gdk.cairo_set_source_pixbuf(cr, cov.scale_simple(int(T.s(40)), int(T.s(40)), 2), p + T.s(9), y + T.s(9))
                cr.paint()
                cr.restore()
            else:
                fill_round(cr, p + T.s(9), y + T.s(9), T.s(40), T.s(40), T.s(8), T.accent + (0.8,))
            text(cr, mw.title, p + T.s(58), y + T.s(11), w - T.s(170), size=T.s(9.6), bold=True, color=fg)
            text(cr, mw.artist or "", p + T.s(58), y + T.s(29), w - T.s(170), size=T.s(8.6), color=sub)
            bx = w - p - T.s(96)
            for i, (k, glyph) in enumerate((("prev", "⏮"), ("play", "⏸" if mw.status == "Playing" else "▶"), ("next", "⏭"))):
                cx = bx + i * T.s(30)
                if self.hot == k:
                    fill_round(cr, cx - T.s(2), y + T.s(15), T.s(28), T.s(28), T.s(14), (1, 1, 1, 0.18) if self.dark else (0, 0, 0, 0.08))
                text(cr, glyph, cx - T.s(2), y + T.s(15), T.s(28), size=T.s(12), color=fg, align="center", h=T.s(28), valign="middle")
                self.hits.append(((cx - T.s(2), y + T.s(15), T.s(28), T.s(28)), k))
        else:
            text(cr, "Not playing", p + T.s(14), y, w, size=T.s(9.6), color=sub, h=T.s(58), valign="middle")

    def on_click(self, k, e):
        from .quick import Radios, DarkMode
        mac = self.mac
        if k == "wifi" and self.wifi is not None:
            self.wifi = not self.wifi
            v = self.wifi
            core.in_background(lambda: Radios.set_wifi(v), lambda *a: mac.stats.tick())
        elif k == "bt" and self.bt is not None:
            self.bt = not self.bt
            v = self.bt
            core.in_background(lambda: Radios.set_bluetooth(v), lambda *a: None)
        elif k == "dark":
            self.darkm = not self.darkm
            v = self.darkm
            core.in_background(lambda: DarkMode.set(v), lambda *a: GLib.timeout_add(600, lambda: (self.app.settings_changed(), False)[1]))
        elif k == "awake":
            self.awake = mac.set_keep_awake(not self.awake)
        elif k == "focus":
            self.focus = mac.set_focus(not self.focus)
        elif k == "shot":
            self.close()
            GLib.timeout_add(350, lambda: (mac.screenshot(), False)[1])
            return
        elif k == "apps":
            self.close()
            self.app.show_apps()
            return
        elif k in ("prev", "play", "next"):
            mw = self.music()
            if mw is not None:
                mw.send({"prev": "Previous", "play": "PlayPause", "next": "Next"}[k])
        self.queue_draw()

    def on_right(self, k, e):
        page = {"wifi": "wifi", "bt": "bluetooth", "dark": "background", "bright": "display", "vol": "sound"}.get(k)
        if page:
            self.close()
            self.mac.system_settings(page)

    def on_drag(self, k, x, y):
        _s, which, x0, w = k
        v = max(0.0, min(1.0, (x - x0) / w))
        if which == "vol":
            self.vol = v
        else:
            self.bright = int(max(1, v * 100))
        self.queue_draw()
        self._apply(which)

    def _apply(self, which):
        from .quick import Sound, Brightness
        if getattr(self, "_pending", 0):
            return
        def go():
            self._pending = 0
            if which == "vol" and self.vol is not None:
                v = self.vol
                core.in_background(lambda: Sound.set(v), lambda *a: None)
                self.mac.stats.volume = (v, False)
            elif which == "bright" and self.bright is not None:
                b = self.bright
                core.in_background(lambda: Brightness.set(b), lambda *a: None)
            return False
        self._pending = GLib.timeout_add(80, go)

    def on_drag_end(self, k):
        self._apply(k[1])


def _ico_bt(cr, x, y, s, c):
    cr.move_to(x + s * 0.3, y + s * 0.3)
    cr.line_to(x + s * 0.7, y + s * 0.68)
    cr.line_to(x + s * 0.5, y + s * 0.88)
    cr.line_to(x + s * 0.5, y + s * 0.12)
    cr.line_to(x + s * 0.7, y + s * 0.32)
    cr.line_to(x + s * 0.3, y + s * 0.7)
    cr.set_source_rgba(*c)
    cr.set_line_width(s * 0.09)
    cr.set_line_join(cairo.LINE_JOIN_ROUND)
    cr.stroke()


def _ico_cup(cr, x, y, s, c):
    rounded(cr, x + s * 0.15, y + s * 0.35, s * 0.52, s * 0.45, s * 0.1)
    cr.set_source_rgba(*c)
    cr.set_line_width(s * 0.09)
    cr.stroke()
    cr.arc(x + s * 0.72, y + s * 0.52, s * 0.1, -math.pi / 2, math.pi / 2)
    cr.stroke()
    for i in range(2):
        cr.move_to(x + s * (0.3 + i * 0.2), y + s * 0.12)
        cr.line_to(x + s * (0.3 + i * 0.2), y + s * 0.26)
    cr.stroke()


def _ico_moon(cr, x, y, s, c, focus=False):
    if focus:
        cr.arc(x + s * 0.5, y + s * 0.5, s * 0.36, 0, 2 * math.pi)
        cr.set_source_rgba(*c)
        cr.fill()
        cr.rectangle(x + s * 0.3, y + s * 0.45, s * 0.4, s * 0.1)
        cr.set_source_rgba(0.2, 0.2, 0.25, 0.9)
        cr.fill()
        return
    cr.arc(x + s * 0.5, y + s * 0.5, s * 0.36, 0, 2 * math.pi)
    cr.arc_negative(x + s * 0.68, y + s * 0.36, s * 0.3, 2 * math.pi, 0)
    cr.set_source_rgba(*c)
    cr.fill()


def _ico_sun(cr, x, y, s, c):
    cr.arc(x + s / 2, y + s / 2, s * 0.2, 0, 2 * math.pi)
    cr.set_source_rgba(*c)
    cr.fill()
    cr.set_line_width(s * 0.08)
    for i in range(8):
        a = i * math.pi / 4
        cr.move_to(x + s / 2 + math.cos(a) * s * 0.32, y + s / 2 + math.sin(a) * s * 0.32)
        cr.line_to(x + s / 2 + math.cos(a) * s * 0.46, y + s / 2 + math.sin(a) * s * 0.46)
    cr.stroke()


def _ico_shot(cr, x, y, s, c):
    cr.set_source_rgba(*c)
    cr.set_line_width(s * 0.09)
    for (ax, ay, dx, dy) in ((0.1, 0.1, 1, 1), (0.9, 0.1, -1, 1), (0.1, 0.9, 1, -1), (0.9, 0.9, -1, -1)):
        cr.move_to(x + s * ax, y + s * (ay + 0.22 * dy))
        cr.line_to(x + s * ax, y + s * ay)
        cr.line_to(x + s * (ax + 0.22 * dx), y + s * ay)
    cr.stroke()
    cr.arc(x + s / 2, y + s / 2, s * 0.14, 0, 2 * math.pi)
    cr.fill()


def _ico_grid(cr, x, y, s, c):
    for i in range(9):
        cx = x + s * (0.2 + (i % 3) * 0.3)
        cy = y + s * (0.2 + (i // 3) * 0.3)
        cr.arc(cx, cy, s * 0.09, 0, 2 * math.pi)
    cr.set_source_rgba(*c)
    cr.fill()


class WifiPanel(BarPanel):
    WIDTH = 300

    def __init__(self, app, mac):
        super().__init__(app, mac, "wifi")
        self.nets = None
        self.on = None
        self.busy = ""
        core.in_background(self._scan, self._got)

    @staticmethod
    def _scan():
        from .quick import Radios
        on = Radios.wifi()
        nets = []
        if on and core.has("nmcli"):
            saved = set(x for x in core.run(["nmcli", "-t", "-f", "NAME,TYPE", "con", "show"]).splitlines() if x.endswith("wireless"))
            saved = {x.rsplit(":", 1)[0] for x in saved}
            out = core.run(["nmcli", "-t", "-f", "IN-USE,SSID,SIGNAL,SECURITY", "dev", "wifi", "list", "--rescan", "auto"], timeout=8)
            seen = set()
            for line in out.splitlines():
                parts = re.split(r"(?<!\\):", line)
                if len(parts) < 4 or not parts[1] or parts[1] in seen:
                    continue
                seen.add(parts[1])
                try:
                    sig = int(parts[2])
                except Exception:
                    sig = 0
                nets.append({"ssid": parts[1].replace("\\:", ":"), "signal": sig, "lock": bool(parts[3] and parts[3] != "--"),
                             "active": parts[0] == "*", "saved": parts[1] in saved})
            nets.sort(key=lambda n: (not n["active"], -n["signal"]))
        return on, nets

    def _got(self, r, err=None):
        if r:
            self.on, self.nets = r
            g = self.get_allocation()
            want = int(self.T.s(96 + 40 * min(8, len(self.nets or []))))
            if self.get_window() is not None and abs(g.height - want) > 4:
                self.place(self.pos[0], self.pos[1], g.width, want)
        self.queue_draw()

    def open(self, x):
        self.open_at(x, self.T.s(150))

    def body(self, cr, w, h):
        T = self.T
        p = T.s(12)
        fg, sub = self.fg, self.sub
        text(cr, "Wi-Fi", p + T.s(4), p, w, size=T.s(11), bold=True, color=fg)
        sw_w, sw_h = T.s(38), T.s(22)
        sx = w - p - sw_w
        on = bool(self.on)
        fill_round(cr, sx, p - T.s(1), sw_w, sw_h, sw_h / 2, T.accent + (1,) if on else ((1, 1, 1, 0.25) if self.dark else (0, 0, 0, 0.15)))
        cr.arc(sx + (sw_w - sw_h / 2 if on else sw_h / 2), p - T.s(1) + sw_h / 2, sw_h / 2 - T.s(2), 0, 2 * math.pi)
        cr.set_source_rgba(1, 1, 1, 1)
        cr.fill()
        self.hits.append(((sx, p - T.s(1), sw_w, sw_h), "toggle"))
        y = p + T.s(34)
        if self.nets is None:
            text(cr, "Looking for networks…", p + T.s(4), y, w, size=T.s(9.4), color=sub)
            return
        if self.on is None:
            text(cr, "Wi-Fi isn't available (no NetworkManager).", p + T.s(4), y, w - 2 * p, size=T.s(9.4), color=sub, wrap=True, lines=2)
            return
        if not self.on:
            text(cr, "Wi-Fi is off.", p + T.s(4), y, w, size=T.s(9.4), color=sub)
            return
        for i, n in enumerate(self.nets[:8]):
            ry = y + i * T.s(40)
            key = ("net", i)
            if self.hot == key:
                fill_round(cr, p - T.s(4), ry, w - 2 * p + T.s(8), T.s(38), T.s(10), (1, 1, 1, 0.14) if self.dark else (0, 0, 0, 0.06))
            self.round_button(cr, p + T.s(14), ry + T.s(19), T.s(13), n["active"], key, lambda x, yy, s, c, n=n: ico_wifi(cr, x, yy, s, c, n["signal"] / 100.0))
            label = n["ssid"] + ("  ·  " + self.busy if self.busy == n["ssid"] else "")
            text(cr, n["ssid"], p + T.s(36), ry, w - T.s(120), size=T.s(9.8), bold=n["active"], color=fg, h=T.s(38), valign="middle")
            right = ("Connecting…" if self.busy == n["ssid"] else ("Connected" if n["active"] else ("🔒" if n["lock"] else "")))
            text(cr, right, w - p - T.s(90), ry, T.s(90), size=T.s(8.6), color=sub, align="right", h=T.s(38), valign="middle")
            self.hits.append(((p - T.s(4), ry, w - 2 * p + T.s(8), T.s(38)), key))
        y2 = y + min(8, len(self.nets)) * T.s(40) + T.s(4)
        text(cr, "Wi-Fi Settings…", p + T.s(4), y2, w, size=T.s(9.4), color=sub)
        self.hits.append(((p, y2 - T.s(4), w - 2 * p, T.s(24)), "settings"))

    def on_click(self, k, e):
        from .quick import Radios
        if k == "toggle":
            v = not bool(self.on)
            self.on = v
            self.nets = [] if not v else None
            core.in_background(lambda: Radios.set_wifi(v), lambda *a: GLib.timeout_add(1500, lambda: (core.in_background(self._scan, self._got), False)[1]))
        elif k == "settings":
            self.close()
            self.mac.system_settings("wifi")
        elif isinstance(k, tuple) and k[0] == "net":
            n = self.nets[k[1]]
            if n["active"]:
                return
            if n["lock"] and not n["saved"]:
                # a new network with a password: your desktop asks for it
                self.close()
                self.mac.system_settings("wifi")
                return
            self.busy = n["ssid"]
            ssid = n["ssid"]
            cmd = ["nmcli", "con", "up", "id", ssid] if n["saved"] else ["nmcli", "dev", "wifi", "connect", ssid]
            core.in_background(lambda: core.run(cmd, timeout=25), lambda *a: (setattr(self, "busy", ""), core.in_background(self._scan, self._got), self.mac.stats.tick()))
        self.queue_draw()


class TaskPanel(BarPanel):
    WIDTH = 300

    def __init__(self, app, mac):
        super().__init__(app, mac, "taskmgr")
        self.top = None
        self._t = GLib.timeout_add(2000, self._refresh)
        self.connect("destroy", lambda *a: GLib.source_remove(self._t))
        self._refresh()
        mac.stats.listeners.append(self.queue_draw)
        self.connect("destroy", lambda *a: mac.stats.listeners.remove(self.queue_draw) if self.queue_draw in mac.stats.listeners else None)

    def _refresh(self):
        core.in_background(top_apps, lambda r, err=None: (setattr(self, "top", r), self.queue_draw()))
        return True

    def open(self, x):
        self.open_at(x, self.T.s(118 + 34 * 6 + 70))

    def body(self, cr, w, h):
        T = self.T
        st = self.mac.stats
        p = T.s(14)
        fg, sub = self.fg, self.sub
        y = p
        for label, v in (("CPU", st.cpu), ("Memory", st.mem)):
            text(cr, label, p, y, w, size=T.s(9.6), bold=True, color=fg)
            text(cr, "%d%%" % round(v * 100), p, y, w - 2 * p, size=T.s(9.6), color=sub, align="right")
            fill_round(cr, p, y + T.s(20), w - 2 * p, T.s(6), T.s(3), (1, 1, 1, 0.16) if self.dark else (0, 0, 0, 0.08))
            col = (0.95, 0.35, 0.35) if v > 0.85 else ((1, 0.7, 0.3) if v > 0.6 else T.accent)
            fill_round(cr, p, y + T.s(20), max(T.s(6), (w - 2 * p) * v), T.s(6), T.s(3), col + (1,))
            y += T.s(38)
        text(cr, "USING THE MOST MEMORY", p, y + T.s(4), w, size=T.s(7.8), bold=True, color=sub)
        y += T.s(24)
        for i, (name, mb, pids) in enumerate((self.top or [])[:6]):
            key = ("app", i)
            if self.hot == key:
                fill_round(cr, p - T.s(6), y, w - 2 * p + T.s(12), T.s(32), T.s(8), (1, 1, 1, 0.14) if self.dark else (0, 0, 0, 0.06))
            a = winlist.Catalog.find(name)
            ic = macglass.app_icon(a, 40, self.S) if a is not None else winlist.themed_icon("application-x-executable", 40)
            draw_surface(cr, ic, p, y + T.s(5), T.s(22), T.s(22))
            text(cr, a.name if a is not None else name, p + T.s(30), y, w - T.s(140), size=T.s(9.4), color=fg, h=T.s(32), valign="middle")
            text(cr, "%d MB" % mb if mb < 1024 else "%.1f GB" % (mb / 1024.0), w - p - T.s(80), y, T.s(80), size=T.s(9), color=sub, align="right", h=T.s(32), valign="middle")
            self.hits.append(((p - T.s(6), y, w - 2 * p + T.s(12), T.s(32)), key))
            y += T.s(34)
        y = h - T.s(44)
        bw = (w - 3 * p) / 2
        for i, (k, label) in enumerate((("monitor", "System Monitor"), ("startup", "Startup apps"))):
            x = p + i * (bw + p)
            self.tile(cr, x, y, bw, T.s(30), k, T.s(10))
            text(cr, label, x, y, bw, size=T.s(9), bold=True, color=fg, align="center", h=T.s(30), valign="middle")

    def on_click(self, k, e):
        if k == "monitor":
            self.close()
            self.mac.open_system_monitor()
        elif k == "startup":
            self.close()
            self.mac.system_settings("startup")
        elif isinstance(k, tuple) and k[0] == "app" and self.top:
            name = self.top[k[1]][0]
            a = winlist.Catalog.find(name)
            wins = self.mac.W.of_app(a.id) if a is not None else []
            if wins:
                self.mac.W.activate(wins[-1])
                self.close()


def top_apps():
    """The programs using the most memory, added up by name: [(name, MB, pids)]."""
    uid = os.getuid()
    totals = {}
    try:
        for pid in os.listdir("/proc"):
            if not pid.isdigit():
                continue
            try:
                if os.stat("/proc/" + pid).st_uid != uid:
                    continue
                name, rss = "", 0
                with open("/proc/%s/status" % pid) as f:
                    for line in f:
                        if line.startswith("Name:"):
                            name = line.split(None, 1)[1].strip()
                        elif line.startswith("VmRSS:"):
                            rss = int(line.split()[1])
                            break
                if not rss or not name:
                    continue
                t = totals.setdefault(name, [0, []])
                t[0] += rss
                t[1].append(int(pid))
            except Exception:
                continue
    except Exception:
        return []
    out = [(n, v[0] // 1024, v[1]) for n, v in totals.items() if n not in ("glassdesk", "python3", "python3.12")]
    out.sort(key=lambda x: -x[1])
    return out[:8]


class WidgetPanel(MacWindow):
    """Click the clock: your widgets slide in on a glass panel at the right."""

    def __init__(self, app, mac):
        super().__init__(app, popup=True)
        self.mac = mac
        self.t0 = now()
        self.closed = False
        self._grabbed = False
        self.out = False
        self.scroll = 0
        self.pics = []
        self.connect("map-event", lambda *a: GLib.timeout_add(30, self._grab))
        self.connect("button-press-event", self._press)
        self.connect("key-press-event", lambda w, e: (self.close(), True)[1] if e.keyval == Gdk.KEY_Escape else False)
        self.connect("scroll-event", self._scroll)
        self._t = GLib.timeout_add(1000, self._refresh)
        self.connect("destroy", lambda *a: GLib.source_remove(self._t))

    _grab = BarPanel._grab
    ungrab = BarPanel.ungrab

    def open(self):
        T = self.T
        g = macglass.monitor_geometry()
        w = int(T.s(392))
        top = g.y + int(T.s(36))
        h = g.height - int(T.s(36)) - int(T.s(10))
        self.place(g.x + g.width - w - int(T.s(8)), top, w, h)
        self._refresh()
        self.show_all()
        self.animate()

    def _refresh(self):
        """Live pictures of your widgets, made from the same drawing as on the desktop."""
        T = self.T
        pics = []
        inner = T.s(392) - 2 * T.s(14)
        for key, wd in self.app.widgets.items():
            if not self.S.get(key) and key not in self.mac.widget_keys_in_panel():
                continue
            try:
                surf = render_widget(wd)
            except Exception as e:
                core.log("widget panel: %s" % e)
                surf = None
            if surf is not None:
                pics.append((key, surf))
        self.pics = pics
        self.queue_draw()
        return True

    def step(self, dt):
        if self.out:
            return now() - self.t0 < 0.25
        return now() - self.t0 < 0.4

    def paint(self, cr):
        T = self.T
        a = self.get_allocation()
        t = min(1.0, (now() - self.t0) / (0.22 if self.out else 0.32))
        k = (1 - ease(t)) if self.out else ease(t)
        if self.out and t >= 1:
            GLib.idle_add(self._finish)
        cr.translate((1 - k) * (a.width + T.s(20)), 0)
        r = T.s(20)
        macglass.shadow(cr, 0, 0, a.width, a.height, r, 0.8, 12)
        dark = T.dark if macglass.look_of(self.S) not in ("dark", "light") else macglass.look_of(self.S) == "dark"
        self.glass.paint(cr, self.app, 0, 0, a.width, a.height, r, self.pos[0], self.pos[1], light_mode=self.app.light_mode, dark=dark)
        if macglass.look_of(self.S) == "liquid" and not self.app.light_mode:
            fill_round(cr, 0, 0, a.width, a.height, r, (0.05, 0.06, 0.09, 0.62) if dark else (1, 1, 1, 0.66))
        fg = (1, 1, 1, 0.95) if dark else (0.05, 0.05, 0.07, 0.92)
        p = T.s(14)
        text(cr, self.app.now().strftime("%A"), p + T.s(4), p, a.width, size=T.s(10), bold=True, color=(T.accent[0], T.accent[1], T.accent[2], 1))
        text(cr, self.app.now().strftime("%-d %B"), p + T.s(4), p + T.s(16), a.width, size=T.s(17), bold=True, color=fg)
        bw = T.s(110)
        fill_round(cr, a.width - p - bw, p + T.s(6), bw, T.s(26), T.s(13), (1, 1, 1, 0.18) if dark else (0, 0, 0, 0.08))
        text(cr, "Edit widgets", a.width - p - bw, p + T.s(6), bw, size=T.s(9), bold=True, color=fg, align="center", h=T.s(26), valign="middle")
        self._edit = (a.width - p - bw, p + T.s(6), bw, T.s(26))
        top = p + T.s(54)
        cr.save()
        cr.rectangle(0, top, a.width, a.height - top - T.s(6))
        cr.clip()
        y = top - self.scroll
        col_w = a.width - 2 * p
        for key, surf in self.pics:
            sw, sh = surf.get_width(), surf.get_height()
            sc = min(1.0, col_w / float(sw))
            dw, dh = sw * sc, sh * sc
            cr.save()
            cr.translate(p + (col_w - dw) / 2, y)
            cr.scale(sc, sc)
            cr.set_source_surface(surf, 0, 0)
            cr.get_source().set_filter(cairo.FILTER_GOOD)
            cr.paint()
            cr.restore()
            y += dh + T.s(10)
        self._content_h = y + self.scroll - top
        cr.restore()
        if not self.pics:
            text(cr, "No widgets are turned on.", 0, top + T.s(30), a.width, size=T.s(10), color=(fg[0], fg[1], fg[2], 0.6), align="center")

    def _scroll(self, _w, e):
        dy = 0
        if e.direction == Gdk.ScrollDirection.UP:
            dy = -1
        elif e.direction == Gdk.ScrollDirection.DOWN:
            dy = 1
        elif e.direction == Gdk.ScrollDirection.SMOOTH:
            dy = e.get_scroll_deltas()[2]
        a = self.get_allocation()
        mx = max(0, getattr(self, "_content_h", 0) - (a.height - self.T.s(80)))
        self.scroll = max(0, min(mx, self.scroll + dy * self.T.s(60)))
        self.queue_draw()
        return True

    def _press(self, _w, e):
        a = self.get_allocation()
        if e.x < 0 or e.y < 0 or e.x >= a.width or e.y >= a.height:
            self.close()
            return True
        ex = getattr(self, "_edit", None)
        if ex and ex[0] <= e.x < ex[0] + ex[2] and ex[1] <= e.y < ex[1] + ex[3]:
            self.close()
            self.app.show_settings("widgets")
        return True

    def close(self):
        if self.closed:
            return
        self.closed = True
        self.ungrab()
        if self.mac.wpanel is self:
            self.mac.wpanel = None
            self.mac.open_from_bar = None
            if self.mac.bar is not None:
                self.mac.bar.queue_draw()
        self.out = True
        self.t0 = now()
        self.animate()

    def _finish(self):
        self.hide()
        self.destroy()
        return False


def render_widget(wd):
    """A desktop widget drawn into a picture (its glass, its content), at its own size."""
    pw, ph = wd.panel_size()
    ph = wd.content_height(ph)
    m = wd.m()
    W, H = int(pw + 2 * m), int(ph + 2 * m)
    if W < 10 or H < 10:
        return None
    surf = cairo.ImageSurface(cairo.FORMAT_ARGB32, W, H)
    cr = cairo.Context(surf)
    wd._fake_alloc = (W, H)
    try:
        wd._on_draw(wd, cr)
    finally:
        wd._fake_alloc = None
    return surf
