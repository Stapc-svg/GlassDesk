"""GlassDesk 2.2 for Linux: the Quick settings and Game stats widgets.

Quick settings uses the normal Linux tools: wpctl or pactl (sound), brightnessctl (screen brightness),
nmcli (Wi-Fi), bluetoothctl or rfkill (Bluetooth) and gsettings (dark mode). Whatever a computer doesn't
have is shown greyed out. All of it runs in the background, so the desktop never waits.

Game stats reads the graphics card from nvidia-smi (NVIDIA) or from /sys (AMD), and temperatures
from /sys/class/hwmon. Read every 2 seconds, only while the widget is on screen.
"""
import glob, math, os, re
from gi.repository import GLib, Pango

from . import core
from .glass import text, fill_round, with_alpha
from .widgets import Widget


# ================================================================ system controls
class Sound:
    @staticmethod
    def get():
        """(volume 0..1, muted) or (None, False) when there's no sound tool."""
        if core.has("wpctl"):
            out = core.run(["wpctl", "get-volume", "@DEFAULT_AUDIO_SINK@"])
            m = re.search(r"([\d.]+)", out)
            if m:
                return min(1.0, float(m.group(1))), "MUTED" in out
        if core.has("pactl"):
            v = core.run(["pactl", "get-sink-volume", "@DEFAULT_SINK@"])
            m = re.search(r"(\d+)%", v)
            if m:
                return min(1.0, int(m.group(1)) / 100.0), "yes" in core.run(["pactl", "get-sink-mute", "@DEFAULT_SINK@"])
        if core.has("amixer"):
            out = core.run(["amixer", "get", "Master"])
            m = re.search(r"\[(\d+)%\].*\[(on|off)\]", out)
            if m:
                return int(m.group(1)) / 100.0, m.group(2) == "off"
        return None, False

    @staticmethod
    def set(v):
        v = max(0.0, min(1.0, v))
        if core.has("wpctl"):
            core.run(["wpctl", "set-volume", "@DEFAULT_AUDIO_SINK@", "%.2f" % v]); core.run(["wpctl", "set-mute", "@DEFAULT_AUDIO_SINK@", "0"])
        elif core.has("pactl"):
            core.run(["pactl", "set-sink-volume", "@DEFAULT_SINK@", "%d%%" % round(v * 100)]); core.run(["pactl", "set-sink-mute", "@DEFAULT_SINK@", "0"])
        elif core.has("amixer"):
            core.run(["amixer", "-q", "set", "Master", "%d%%" % round(v * 100), "unmute"])

    @staticmethod
    def mute(on):
        if core.has("wpctl"):
            core.run(["wpctl", "set-mute", "@DEFAULT_AUDIO_SINK@", "1" if on else "0"])
        elif core.has("pactl"):
            core.run(["pactl", "set-sink-mute", "@DEFAULT_SINK@", "1" if on else "0"])
        elif core.has("amixer"):
            core.run(["amixer", "-q", "set", "Master", "mute" if on else "unmute"])


class Brightness:
    @staticmethod
    def get():
        """0..100, or None when the screen can't be dimmed from here."""
        if core.has("brightnessctl"):
            out = core.run(["brightnessctl", "-m", "-c", "backlight"])
            m = re.search(r",(\d+)%,", out)
            if m:
                return int(m.group(1))
        return None

    @staticmethod
    def set(pct):
        if core.has("brightnessctl"):
            core.run(["brightnessctl", "-q", "-c", "backlight", "set", "%d%%" % max(1, min(100, pct))])


class Radios:
    @staticmethod
    def wifi():
        if not core.has("nmcli"):
            return None
        out = core.run(["nmcli", "radio", "wifi"]).strip()
        return True if out == "enabled" else False if out == "disabled" else None

    @staticmethod
    def set_wifi(on):
        core.run(["nmcli", "radio", "wifi", "on" if on else "off"])

    @staticmethod
    def bluetooth():
        if core.has("bluetoothctl"):
            out = core.run(["bluetoothctl", "show"])
            if "Powered: yes" in out:
                return True
            if "Powered: no" in out:
                return False
        if core.has("rfkill"):
            out = core.run(["rfkill", "list", "bluetooth"])
            if out:
                return "Soft blocked: yes" not in out
        return None

    @staticmethod
    def set_bluetooth(on):
        if core.has("rfkill"):
            core.run(["rfkill", "unblock" if on else "block", "bluetooth"])
        if core.has("bluetoothctl"):
            core.run(["bluetoothctl", "power", "on" if on else "off"])


class DarkMode:
    @staticmethod
    def get():
        if core.has("gsettings"):
            out = core.run(["gsettings", "get", "org.gnome.desktop.interface", "color-scheme"])
            if out:
                return "dark" in out
        return core.system_prefers_dark()

    @staticmethod
    def set(dark):
        if core.has("gsettings"):
            core.run(["gsettings", "set", "org.gnome.desktop.interface", "color-scheme", "prefer-dark" if dark else "default"])
        if core.has("plasma-apply-colorscheme"):     # KDE Plasma
            core.run(["plasma-apply-colorscheme", "BreezeDark" if dark else "BreezeLight"])


def _icon_wifi(cr, x, y, s, c):
    cr.set_source_rgba(*c); cr.set_line_width(s * 0.09); cr.set_line_cap(1)
    bx, by = x + s / 2, y + s * 0.9
    for k in (1, 2, 3):
        r = s * 0.19 * k
        cr.arc(bx, by, r, math.radians(225), math.radians(315)); cr.stroke()
    cr.arc(bx, by - s * 0.02, s * 0.06, 0, 2 * math.pi); cr.fill()


def _icon_bt(cr, x, y, s, c):
    cr.set_source_rgba(*c); cr.set_line_width(s * 0.08); cr.set_line_cap(1); cr.set_line_join(1)
    cx, w = x + s / 2, s * 0.28
    pts = [(cx - w, y + s * 0.28), (cx + w, y + s * 0.7), (cx, y + s), (cx, y), (cx + w, y + s * 0.3), (cx - w, y + s * 0.72)]
    cr.move_to(*pts[0])
    for p in pts[1:]:
        cr.line_to(*p)
    cr.stroke()


def _icon_moon(cr, x, y, s, c, bg):
    cr.set_source_rgba(*c); cr.arc(x + s / 2, y + s / 2, s / 2, 0, 2 * math.pi); cr.fill()
    cr.set_source_rgba(*bg); cr.arc(x + s * 0.78, y + s * 0.3, s * 0.41, 0, 2 * math.pi); cr.fill()


def _icon_speaker(cr, x, y, s, c, muted):
    cr.set_source_rgba(*c)
    cr.move_to(x, y + s * 0.36); cr.line_to(x + s * 0.22, y + s * 0.36); cr.line_to(x + s * 0.5, y + s * 0.1)
    cr.line_to(x + s * 0.5, y + s * 0.9); cr.line_to(x + s * 0.22, y + s * 0.64); cr.line_to(x, y + s * 0.64); cr.close_path(); cr.fill()
    cr.set_line_width(s * 0.08); cr.set_line_cap(1)
    if muted:
        cr.move_to(x + s * 0.66, y + s * 0.34); cr.line_to(x + s * 0.98, y + s * 0.66)
        cr.move_to(x + s * 0.66, y + s * 0.66); cr.line_to(x + s * 0.98, y + s * 0.34); cr.stroke()
    else:
        for r in (0.22, 0.4):
            cr.arc(x + s * 0.5, y + s * 0.5, s * r, math.radians(-50), math.radians(50)); cr.stroke()


def _icon_sun(cr, x, y, s, c):
    cx, cy = x + s / 2, y + s / 2
    cr.set_source_rgba(*c); cr.arc(cx, cy, s * 0.22, 0, 2 * math.pi); cr.fill()
    cr.set_line_width(s * 0.08); cr.set_line_cap(1)
    for k in range(8):
        a = k * math.pi / 4
        cr.move_to(cx + math.cos(a) * s * 0.36, cy + math.sin(a) * s * 0.36)
        cr.line_to(cx + math.cos(a) * s * 0.5, cy + math.sin(a) * s * 0.5); cr.stroke()


class QuickWidget(Widget):
    SETTING = "show_quick"

    def __init__(self, app):
        self.vol, self.muted, self.bright = None, False, -2     # -2: not read yet
        self.wifi = self.bt = None
        self.dark = False
        self.drag = None
        self.tiles, self.bars = [], {}
        self.hot = -1
        self._busy = False
        self._quiet_until = 0
        self._want_bright = None
        super().__init__(app, "quick", 330, 228)
        if not core.PREVIEW:
            GLib.idle_add(lambda: (self.poll(), False)[1])
            self.every(2, self.poll)

    def set_sample(self):
        self.vol, self.muted, self.bright, self.wifi, self.bt, self.dark = 0.62, False, 75, True, False, True

    def rolled_hint(self):
        return "" if self.vol is None else ("Muted" if self.muted else "%d%%" % round(self.vol * 100))

    def poll(self):
        if self._busy or self.drag:
            return
        self._busy = True
        def work():
            v, m = Sound.get()
            return v, m, Brightness.get(), Radios.wifi(), Radios.bluetooth(), DarkMode.get()
        def done(r, err=None):
            self._busy = False
            if not r or self.drag:
                return
            import time
            v, m, b, wf, bt, dk = r
            self.vol, self.muted = v, m
            if self._want_bright is None:
                self.bright = -1 if b is None else b
            if time.time() > self._quiet_until:
                self.wifi, self.bt, self.dark = wf, bt, dk
            self.queue_draw()
        core.in_background(work, done)

    # ---- drawing
    def paint(self, cr):
        T = self.T
        x, y, w, h = self.inner()
        self.title(cr, "Quick settings", x, y, w)
        top = y + T.s(28)
        cw = w / 4
        d = min(T.s(46), cw - T.s(12))
        names = ("Wi-Fi", "Bluetooth", "Dark mode", "Muted" if self.muted else "Sound")
        on = (self.wifi is True, self.bt is True, self.dark, self.vol is not None and not self.muted and self.vol > 0)
        na = (self.wifi is None, self.bt is None, False, self.vol is None)
        self.tiles = []
        for i in range(4):
            cx = x + cw * i + cw / 2
            cy = top + d / 2
            self.tiles.append((cx - d / 2 - 4, top - 4, d + 8, d + 8))
            bg = (T.accent[0], T.accent[1], T.accent[2], 1) if on[i] else ((1, 1, 1, 0.18) if T.dark else (0, 0, 0, 0.12))
            cr.arc(cx, cy, d / 2, 0, 2 * math.pi); cr.set_source_rgba(*bg); cr.fill()
            if self.hot == i:
                cr.arc(cx, cy, d / 2, 0, 2 * math.pi); cr.set_source_rgba(1, 1, 1, 0.12); cr.fill()
            ic = (1, 1, 1, 1) if on[i] else (T.sub if na[i] else T.text)
            s = d * 0.46
            ix, iy = cx - s / 2, cy - s / 2
            if i == 0:
                _icon_wifi(cr, ix, iy, s, ic)
            elif i == 1:
                _icon_bt(cr, ix, iy, s, ic)
            elif i == 2:
                _icon_moon(cr, ix, iy, s, ic, bg)
            else:
                _icon_speaker(cr, ix, iy, s, ic, self.muted)
            text(cr, names[i], cx - cw / 2, top + d + T.s(3), cw, size=T.s(8.5), color=T.sub if na[i] else T.text, align="center")
        sy = top + d + T.s(30)
        self.bars = {}
        self.slider(cr, "vol", x, sy, w, 0 if self.vol is None or self.muted else self.vol,
                    "No sound device found" if self.vol is None else None)
        self.slider(cr, "bright", x, sy + T.s(38), w, max(0, self.bright) / 100.0,
                    "This screen can't be dimmed from here" if self.bright == -1 else "…" if self.bright == -2 else None)

    def slider(self, cr, kind, x, y, w, v, off):
        T = self.T
        rh, isz = T.s(28), T.s(18)
        iy = y + (rh - isz) / 2
        if kind == "vol":
            _icon_speaker(cr, x, iy, isz, T.text, self.muted)
        else:
            _icon_sun(cr, x, iy, isz, T.text)
        bx, bw, bh = x + isz + T.s(12), w - isz - T.s(60), T.s(7)
        by = y + rh / 2 - bh / 2
        if off:
            text(cr, off, bx, y, w - isz - T.s(12), size=T.s(9), color=T.sub, h=rh, valign="middle")
            return
        fill_round(cr, bx, by, bw, bh, bh / 2, (1, 1, 1, 0.16) if T.dark else (0, 0, 0, 0.1))
        fill_round(cr, bx, by, max(bh, bw * v), bh, bh / 2, T.accent + (1,) if len(T.accent) == 3 else T.accent)
        kx, kd = bx + bw * v, T.s(16)
        cr.arc(kx, by + bh / 2 + 1, kd / 2, 0, 2 * math.pi); cr.set_source_rgba(0, 0, 0, 0.25); cr.fill()
        cr.arc(kx, by + bh / 2, kd / 2, 0, 2 * math.pi); cr.set_source_rgba(1, 1, 1, 1); cr.fill()
        text(cr, "%d%%" % round(v * 100), bx + bw + T.s(8), y, T.s(40), size=T.s(9), bold=True, color=T.sub, align="right", h=rh, valign="middle")
        self.bars[kind] = (bx, by - T.s(10), bw, bh + T.s(20))

    # ---- input
    def _in(self, r, x, y):
        return r[0] <= x < r[0] + r[2] and r[1] <= y < r[1] + r[3]

    def is_drag_area(self, x, y):
        return not any(self._in(r, x, y) for r in list(self.tiles) + list(self.bars.values()))

    def _on_press(self, w, e):
        if e.button == 1 and not self.rolled:
            for kind, r in self.bars.items():
                if self._in(r, e.x, e.y):
                    self.drag = kind
                    self.slide(e.x)
                    return True
        return super()._on_press(w, e)

    def _on_motion(self, w, e):
        if self.drag:
            self.slide(e.x)
            return True
        return super()._on_motion(w, e)

    def _on_release(self, w, e):
        if self.drag:
            self.slide(e.x)
            self.drag = None
            return True
        return super()._on_release(w, e)

    def on_motion(self, x, y):
        h = next((i for i, r in enumerate(self.tiles) if self._in(r, x, y)), -1)
        if h != self.hot:
            self.hot = h
            self.queue_draw()

    def on_scroll(self, dy):
        if self.vol is None:
            return
        self.vol = max(0.0, min(1.0, self.vol - dy * 0.02))
        self.muted = False
        v = self.vol
        if not core.PREVIEW:
            core.in_background(lambda: Sound.set(v), lambda r, e: None)
        self.queue_draw()

    def slide(self, x):
        bx, _, bw, _ = self.bars[self.drag]
        v = max(0.0, min(1.0, (x - bx) / max(1, bw)))
        if self.drag == "vol":
            self.vol, self.muted = v, False
            if not core.PREVIEW:
                core.in_background(lambda: Sound.set(v), lambda r, e: None)
        else:
            self.bright = int(round(v * 100))
            self.send_bright(self.bright)
        self.queue_draw()

    def send_bright(self, pct):
        """The screen takes a moment, so only the newest value is sent."""
        if core.PREVIEW:
            return
        first = self._want_bright is None
        self._want_bright = pct
        if not first:
            return
        def work():
            while True:
                want = self._want_bright
                Brightness.set(want)
                if self._want_bright == want:
                    return
        core.in_background(work, lambda r, e: setattr(self, "_want_bright", None))

    def on_click(self, x, y, b, e):
        import time
        for i, r in enumerate(self.tiles):
            if not self._in(r, x, y):
                continue
            if i == 3:
                if self.vol is None:
                    return
                self.muted = not self.muted
                m = self.muted
                if not core.PREVIEW:
                    core.in_background(lambda: Sound.mute(m), lambda r, e: None)
            elif i == 2:
                self.dark = not self.dark
                dk = self.dark
                if not core.PREVIEW:
                    core.in_background(lambda: DarkMode.set(dk), lambda r, e: None)
            elif i == 0:
                if self.wifi is None:
                    return
                self.wifi = not self.wifi
                on = self.wifi
                if not core.PREVIEW:
                    core.in_background(lambda: Radios.set_wifi(on), lambda r, e: None)
            else:
                if self.bt is None:
                    return
                self.bt = not self.bt
                on = self.bt
                if not core.PREVIEW:
                    core.in_background(lambda: Radios.set_bluetooth(on), lambda r, e: None)
            self._quiet_until = time.time() + 4
            self.queue_draw()
            return


# ================================================================ game stats
class Gpu:
    """The graphics card's load, memory, temperature and fan, from whatever this computer offers."""

    def __init__(self):
        self.name, self.amd = "", None
        for card in sorted(glob.glob("/sys/class/drm/card[0-9]/device")):
            if os.path.exists(os.path.join(card, "gpu_busy_percent")):
                self.amd = card
                break
        self.nvidia = core.has("nvidia-smi")
        if self.amd:
            self.name = self._read(os.path.join(self.amd, "product_name")) or "AMD Radeon"
        if not self.name:
            out = core.run(["lspci"]) if core.has("lspci") else ""
            for line in out.splitlines():
                if " VGA " in line or "3D controller" in line:
                    self.name = re.sub(r"\(rev .*\)", "", line.split(": ", 1)[-1]).replace("Corporation ", "").strip()
                    break

    @staticmethod
    def _read(p):
        try:
            with open(p) as f:
                return f.read().strip()
        except Exception:
            return ""

    def sample(self):
        """Returns load %, used bytes, total bytes, GPU °C, fan %, CPU/board °C (None = unknown)."""
        load = used = total = temp = fan = None
        if self.nvidia:
            out = core.run(["nvidia-smi", "--query-gpu=utilization.gpu,memory.used,memory.total,temperature.gpu,fan.speed,name",
                            "--format=csv,noheader,nounits"])
            p = [v.strip() for v in out.split("\n")[0].split(",")] if out else []
            num = lambda v: float(v) if re.match(r"^[\d.]+$", v or "") else None
            if len(p) >= 6:
                load, temp, fan = num(p[0]), num(p[3]), num(p[4])
                used = num(p[1]) * 1048576 if num(p[1]) is not None else None
                total = num(p[2]) * 1048576 if num(p[2]) is not None else None
                self.name = p[5] or self.name
        elif self.amd:
            r = lambda n: self._read(os.path.join(self.amd, n))
            load = float(r("gpu_busy_percent") or 0)
            used = float(r("mem_info_vram_used") or 0) or None
            total = float(r("mem_info_vram_total") or 0) or None
            for hw in glob.glob(os.path.join(self.amd, "hwmon", "hwmon*")):
                t = self._read(os.path.join(hw, "temp1_input"))
                temp = int(t) / 1000.0 if t else temp
                pw, pm = self._read(os.path.join(hw, "pwm1")), self._read(os.path.join(hw, "pwm1_max"))
                if pw and pm and int(pm):
                    fan = 100.0 * int(pw) / int(pm)
        return load, used, total, temp, fan, self.cpu_temp()

    def cpu_temp(self):
        for hw in glob.glob("/sys/class/hwmon/hwmon*"):
            if self._read(os.path.join(hw, "name")) in ("coretemp", "k10temp", "zenpower", "cpu_thermal", "acpitz"):
                t = self._read(os.path.join(hw, "temp1_input"))
                if t:
                    return int(t) / 1000.0
        return None


class GameWidget(Widget):
    SETTING = "show_game"

    def __init__(self, app):
        self.gpu = None
        self.vals = (None, None, None, None, None, None)
        self.hist = [0.0] * 40
        self.cpu = 0.0
        self._last = None
        self._busy = False
        super().__init__(app, "game", 340, 196)
        if not core.PREVIEW:
            self.every(2, self.tick)

    def set_sample(self):
        self.vals = (87, 6.1 * 1024 ** 3, 8 * 1024 ** 3, 68, 54, 47)
        self.cpu = 0.38
        self.gname = "NVIDIA GeForce RTX 4060"
        self.hist = [0.62 + 0.18 * math.sin(i * 0.5) + 0.07 * math.sin(i * 1.9) for i in range(40)]
        self.hist[-1] = 0.87

    def rolled_hint(self):
        l, t = self.vals[0], self.vals[3]
        return "" if l is None else "GPU %d%%" % l + (" · %d°" % t if t is not None else "")

    def tick(self):
        try:
            with open("/proc/stat") as f:
                v = list(map(int, f.readline().split()[1:]))
            idle, total = v[3] + (v[4] if len(v) > 4 else 0), sum(v[:8])
            if self._last and total > self._last[0]:
                self.cpu = max(0.0, min(1.0, 1 - (idle - self._last[1]) / (total - self._last[0])))
            self._last = (total, idle)
        except Exception:
            pass
        if self._busy:
            return
        self._busy = True
        def work():
            if self.gpu is None:
                self.gpu = Gpu()
            return self.gpu.sample()
        def done(r, err=None):
            self._busy = False
            if r:
                self.vals = r
                self.hist = self.hist[1:] + [max(0, r[0] or 0) / 100.0]
                self.queue_draw()
        core.in_background(work, done)

    def paint(self, cr):
        T = self.T
        x, y, w, h = self.inner()
        load, used, total, temp, fan, pct = self.vals
        self.title(cr, "Game stats", x, y, w)
        name = getattr(self, "gname", None) or (self.gpu.name if self.gpu else "") or "Graphics card"
        text(cr, name, x + T.s(110), y, w - T.s(110), size=T.s(9), color=T.sub, align="right")
        gb = lambda b: ("%.1f" % (b / 1024 ** 3)) if b < 10 * 1024 ** 3 else "%d" % (b / 1024 ** 3)
        heat = (1, 0.27, 0.23) if (temp or 0) >= 83 else (1, 0.62, 0.04) if (temp or 0) >= 72 else (0.39, 0.82, 1)
        items = [("GPU", "—" if load is None else "%d%%" % load, (load or 0) / 100.0, (0.46, 0.84, 0.29)),
                 ("GPU memory", "—" if used is None else gb(used) + ("/" + gb(total) if total else ""), (used / total) if used and total else 0, (0.04, 0.52, 1)),
                 ("GPU temp", "—" if temp is None else "%d°" % temp, (temp or 0) / 100.0, heat),
                 ("CPU", "%d%%" % round(self.cpu * 100), self.cpu, (1, 0.62, 0.04))]
        cw = w / 4
        d = min(T.s(58), cw - T.s(12))
        top = y + T.s(30)
        for i, (lab, val, frac, col) in enumerate(items):
            cx, cy = x + cw * i + cw / 2, top + d / 2
            lw = T.s(5.5)
            cr.set_line_width(lw)
            cr.arc(cx, cy, d / 2 - lw / 2, 0, 2 * math.pi); cr.set_source_rgba(col[0], col[1], col[2], 0.2); cr.stroke()
            f = max(0.0, min(1.0, frac))
            if f > 0.005:
                cr.set_line_cap(1)
                cr.arc(cx, cy, d / 2 - lw / 2, -math.pi / 2, -math.pi / 2 + 2 * math.pi * f); cr.set_source_rgba(col[0], col[1], col[2], 1); cr.stroke()
            small = len(val) > 5
            text(cr, val, cx - d / 2, cy - d / 2, d, size=T.s(8 if small else 10), bold=True, color=T.text, align="center", h=d, valign="middle")
            text(cr, lab, cx - cw / 2, top + d + T.s(4), cw, size=T.s(8.5), color=T.sub, align="center")
        # load over the last 80 seconds
        gx, gy, gw, gh = x, top + d + T.s(28), w * 0.55, T.s(28)
        cr.move_to(gx, gy + gh)
        for i, v in enumerate(self.hist):
            cr.line_to(gx + gw * i / (len(self.hist) - 1), gy + gh - (gh - 2) * max(0, min(1, v)))
        cr.line_to(gx + gw, gy + gh); cr.close_path()
        cr.set_source_rgba(0.46, 0.84, 0.29, 0.3); cr.fill()
        for i, v in enumerate(self.hist):
            px, py = gx + gw * i / (len(self.hist) - 1), gy + gh - (gh - 2) * max(0, min(1, v))
            cr.line_to(px, py) if i else cr.move_to(px, py)
        cr.set_source_rgba(0.46, 0.84, 0.29, 1); cr.set_line_width(T.s(1.4)); cr.stroke()
        ix, iw = gx + gw + T.s(12), w - gw - T.s(12)
        text(cr, "Fan  " + ("—" if fan is None else "%d%%" % fan), ix, gy - T.s(4), iw, size=T.s(9), color=T.sub, align="right")
        text(cr, "CPU temp  " + ("—" if pct is None else "%d°C" % pct), ix, gy + T.s(14), iw, size=T.s(9), color=T.sub, align="right")
