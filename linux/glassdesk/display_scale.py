"""Translate KDE logical coordinates to GTK3 XWayland coordinates."""
import json
import subprocess
from statistics import median


def rectangles(display):
    result = []
    for i in range(display.get_n_monitors()):
        g = display.get_monitor(i).get_geometry()
        result.append((g.x, g.y, g.width, g.height))
    return sorted(result)


def infer(actual, outputs):
    logical = []
    for o in outputs:
        if not o.get("enabled"):
            continue
        factor = o.get("scale", 1)
        if not factor or factor <= 0:
            return None
        # KScreen JSON mixes logical origins with physical pixel sizes.
        logical.append((o["pos"]["x"], o["pos"]["y"],
                        round(o["size"]["width"] / factor),
                        round(o["size"]["height"] / factor)))
    logical.sort()
    if not logical or len(actual) != len(logical):
        return None
    # KWin uses a shared XWayland coordinate system across all displays.
    # Check the whole desktop so a stale output list cannot set the scale.
    ratios = [a[j] / b[j] for a, b in zip(sorted(actual), logical) for j in (2, 3) if b[j]]
    if not ratios:
        return None
    scale = round(median(ratios), 3)
    if not 0.25 <= scale <= 5:
        return None
    if any(abs(x - y * scale) > 3 for a,b in zip(sorted(actual), logical) for x,y in zip(a,b)):
        return None
    return scale, logical


def read(actual):
    try:
        data = subprocess.check_output(['/usr/bin/kscreen-doctor', '-j'], timeout=1.5,
                                       stderr=subprocess.DEVNULL)
        return infer(actual, json.loads(data)['outputs'])
    except (OSError, subprocess.SubprocessError, KeyError, TypeError, ValueError):
        return None


def to_screen(settings, coords):
    factor = getattr(settings, 'desktop_factor', 1.0)
    return [round(n * factor) for n in coords] if coords else coords


def to_layout(settings, coords):
    factor = getattr(settings, 'desktop_factor', 1.0)
    return [round(n / factor) for n in coords]
