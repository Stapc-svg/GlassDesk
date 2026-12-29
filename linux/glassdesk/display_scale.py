"""Translate KDE logical coordinates to GTK3 XWayland coordinates."""
import json
import shutil
import subprocess
from statistics import median


def rectangles(display):
    result = []
    for i in range(display.get_n_monitors()):
        g = display.get_monitor(i).get_geometry()
        result.append((g.x, g.y, g.width, g.height))
    return sorted(result)


def infer(actual, outputs, turned=False):
    logical = []
    for o in outputs:
        if not o.get("enabled"):
            continue
        factor = o.get("scale", 1)
        if not factor or factor <= 0:
            return None
        # KScreen JSON mixes logical origins with physical pixel sizes.
        width, height = o["size"]["width"], o["size"]["height"]
        if turned and o.get("rotation") in (2, 8):      # left, right
            width, height = height, width
        logical.append((o["pos"]["x"], o["pos"]["y"], round(width / factor), round(height / factor)))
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
    """(ratio, logical rectangles), or None when KScreen can't be read right now or doesn't match."""
    tool = shutil.which('kscreen-doctor')
    if not tool:
        return 1.0, actual          # it never will: don't keep the panels waiting
    try:
        data = subprocess.check_output([tool, '-j'], timeout=1.5,
                                       stderr=subprocess.DEVNULL)
        outputs = json.loads(data)['outputs']
        # some versions give the size of a rotated monitor before turning it, some after
        return infer(actual, outputs) or infer(actual, outputs, True)
    except (OSError, subprocess.SubprocessError, KeyError, TypeError, ValueError):
        return None


def to_screen(settings, coords):
    factor = getattr(settings, 'desktop_factor', 1.0)
    return [round(n * factor) for n in coords] if coords else coords


def to_layout(settings, coords):
    factor = getattr(settings, 'desktop_factor', 1.0)
    return [round(n / factor) for n in coords]
