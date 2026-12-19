"""Builds animated GIFs for the GlassDesk README from existing screenshots.
Needs Pillow and ffmpeg.

Usage: python3 docs/tools/make_readme_gifs.py docs/screenshots docs/screenshots [tour widgets wipe linux android]

The 3.0 video teaser (docs/media/promo-3.0-teaser.gif) is cut straight from the
promo video with ffmpeg: nine 3-second clips, 10 fps, 720 px wide, one shared palette.
"""
import math, os, shutil, subprocess, sys, tempfile
from PIL import Image, ImageDraw, ImageFilter, ImageFont

SRC, OUT = sys.argv[1], sys.argv[2]
W, H, FPS = 960, 540, 12
BOLD = "/usr/share/fonts/opentype/inter/Inter-Bold.otf"
SEMI = "/usr/share/fonts/opentype/inter/Inter-SemiBold.otf"


def font(path, size):
    try:
        return ImageFont.truetype(path, size)
    except OSError:
        return ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", size)


def ease(t):
    return 0.5 - 0.5 * math.cos(math.pi * max(0.0, min(1.0, t)))


def load(name):
    return Image.open(os.path.join(SRC, name)).convert("RGB")


def cover(im, w, h):
    s = max(w / im.width, h / im.height)
    im = im.resize((math.ceil(im.width * s), math.ceil(im.height * s)), Image.LANCZOS)
    x, y = (im.width - w) // 2, (im.height - h) // 2
    return im.crop((x, y, x + w, y + h))


def fit(im, w, h):
    s = min(w / im.width, h / im.height)
    return im.resize((max(1, int(im.width * s)), max(1, int(im.height * s))), Image.LANCZOS)


def rounded_mask(size, r):
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, size[0] - 1, size[1] - 1), r, fill=255)
    return m


def pill(canvas, text, cx, y, size=20, alpha=150):
    f = font(SEMI, size)
    tw = canvas_text_w(f, text)
    pw, ph = tw + 40, size + 22
    x0 = int(cx - pw / 2)
    layer = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    d.rounded_rectangle((x0, y, x0 + pw, y + ph), ph // 2, fill=(14, 18, 40, alpha),
                        outline=(255, 255, 255, 70), width=1)
    d.text((x0 + 20, y + 10), text, font=f, fill=(255, 255, 255, 255))
    canvas.alpha_composite(layer)


def canvas_text_w(f, text):
    b = f.getbbox(text)
    return b[2] - b[0]


def write_gif(frames, name, colors=192, fps=FPS):
    tmp = tempfile.mkdtemp()
    for i, fr in enumerate(frames):
        fr.convert("RGB").save(os.path.join(tmp, f"{i:04d}.png"))
    out = os.path.join(OUT, name)
    flt = (f"fps={fps},split[a][b];[a]palettegen=max_colors={colors}:stats_mode=diff[p];"
           "[b][p]paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle")
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-framerate", str(fps), "-i",
                    os.path.join(tmp, "%04d.png"), "-filter_complex", flt, "-loop", "0", out],
                   check=True)
    shutil.rmtree(tmp)
    print(name, os.path.getsize(out) // 1024, "KB,", len(frames), "frames")


# ---------------------------------------------------------------- slideshow
def slide_card(im, caption, zoom):
    bg = cover(im, W, H).filter(ImageFilter.GaussianBlur(28))
    bg = Image.blend(bg, Image.new("RGB", (W, H), (10, 14, 31)), 0.45).convert("RGBA")
    box_w, box_h = int(860 * zoom), int(420 * zoom)
    fg = fit(im, box_w, box_h)
    x, y = (W - fg.width) // 2, (H - 60 - fg.height) // 2 + 6
    shadow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle((x + 4, y + 10, x + fg.width + 4, y + fg.height + 14),
                                            16, fill=(0, 0, 0, 150))
    bg.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(14)))
    bg.paste(fg, (x, y), rounded_mask(fg.size, 14))
    ImageDraw.Draw(bg).rounded_rectangle((x, y, x + fg.width - 1, y + fg.height - 1), 14,
                                         outline=(255, 255, 255, 60), width=1)
    pill(bg, caption, W / 2, H - 52)
    return bg


def slideshow(items, name, hold=2.2, fade=0.5):
    frames = []
    nh, nf = int(hold * FPS), int(fade * FPS)
    imgs = [(load(f), c) for f, c in items]
    for i, (im, cap) in enumerate(imgs):
        nim, ncap = imgs[(i + 1) % len(imgs)]
        hold_img = slide_card(im, cap, 1.0)
        for k in range(nh):
            frames.append(hold_img)
        a = hold_img
        b = slide_card(nim, ncap, 1.0)
        for k in range(1, nf + 1):
            frames.append(Image.blend(a, b, ease(k / (nf + 1))))
    write_gif(frames, name)


# ---------------------------------------------------------------- wipe
def wipe(dark, light, name, w=W, h=H):
    D, L = cover(load(dark), w, h).convert("RGBA"), cover(load(light), w, h).convert("RGBA")
    f = font(BOLD, 22)
    frames = []
    seq = [(0.0, 1.0, 14), (None, None, 10), (1.0, 0.0, 14), (None, None, 10)]
    pos = 0.0
    for a, b, n in seq:
        for k in range(n if a is None else int(n * 1.0)):
            if a is not None:
                pos = a + (b - a) * ease(k / (n - 1))
            fr = D.copy()
            cut = int(w * (1 - pos))  # light grows from the right
            if cut < w:
                fr.paste(L.crop((cut, 0, w, h)), (cut, 0))
            layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
            d = ImageDraw.Draw(layer)
            if 0 < cut < w:
                for g, al in ((10, 40), (5, 90), (1, 255)):
                    d.rectangle((cut - g, 0, cut + g, h), fill=(255, 255, 255, al if g > 1 else 230))
                cy = h // 2
                d.ellipse((cut - 22, cy - 22, cut + 22, cy + 22), fill=(255, 255, 255, 235))
                d.text((cut, cy), "◐", font=font("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", 26),
                       fill=(20, 24, 50, 255), anchor="mm")
            fr.alpha_composite(layer)
            if pos < 0.5:
                pill(fr, "Dark mode", w / 2, 18, 18)
            else:
                pill(fr, "Light mode", w / 2, 18, 18)
            frames.append(fr)
    # hold a moment on each side before wiping back
    out = [frames[0]] * 14 + frames[:24] + [frames[23]] * 14 + frames[24:]
    write_gif(out, name)


# ---------------------------------------------------------------- android carousel
def android(names, name):
    ph_h = 430
    phones = []
    for n in names:
        im = load(n)
        im = im.resize((int(im.width * ph_h / im.height), ph_h), Image.LANCZOS)
        fr = Image.new("RGBA", (im.width + 16, ph_h + 16), (0, 0, 0, 0))
        ImageDraw.Draw(fr).rounded_rectangle((0, 0, fr.width - 1, fr.height - 1), 34, fill=(18, 18, 24, 255),
                                             outline=(255, 255, 255, 80), width=2)
        fr.paste(im, (8, 8), rounded_mask(im.size, 28))
        phones.append(fr)
    pw = phones[0].width
    gap = 40
    step = pw + gap
    bg = Image.new("RGBA", (W, H))
    top, bot = (16, 22, 48), (52, 28, 82)
    d = ImageDraw.Draw(bg)
    for y in range(H):
        t = y / H
        d.line((0, y, W, y), fill=tuple(int(top[i] + (bot[i] - top[i]) * t) for i in range(3)) + (255,))
    glow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(glow).ellipse((W / 2 - 260, 60, W / 2 + 260, 480), fill=(124, 156, 255, 90))
    bg.alpha_composite(glow.filter(ImageFilter.GaussianBlur(80)))
    n = len(phones)
    hold, move = int(1.4 * FPS), int(0.6 * FPS)
    frames = []
    for i in range(n):
        for k in range(hold + move):
            off = i + (ease((k - hold) / move) if k >= hold else 0)
            fr = bg.copy()
            for j in range(-3, n + 3):
                cx = W / 2 + (j - off) * step
                dist = min(1.0, abs(j - off))
                s = 1.0 - 0.14 * dist
                ph = phones[j % n]
                p = ph.resize((int(ph.width * s), int(ph.height * s)), Image.LANCZOS)
                if dist > 0:
                    dim = Image.new("RGBA", p.size, (10, 12, 30, int(110 * dist)))
                    p = p.copy()
                    p.alpha_composite(Image.composite(dim, Image.new("RGBA", p.size, (0, 0, 0, 0)), p.split()[3]))
                x, y = int(cx - p.width / 2), int(H / 2 - p.height / 2)
                if x > W or x + p.width < 0:
                    continue
                fr.alpha_composite(p, (x, y)) if x >= 0 and x + p.width <= W else paste_clip(fr, p, x, y)
            frames.append(fr)
    write_gif(frames, name, colors=160)


def paste_clip(dst, src, x, y):
    layer = Image.new("RGBA", dst.size, (0, 0, 0, 0))
    layer.paste(src, (x, y), src)
    dst.alpha_composite(layer)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    which = sys.argv[3:] or ["tour", "wipe", "linux", "android", "widgets"]
    if "tour" in which:
        slideshow([
            ("hero-3.2.jpg", "Real glass everywhere"),
            ("spotlight-3.0.jpg", "Spotlight  ·  Win + Space"),
            ("settings-glass-3.2.jpg", "One glass look for everything"),
            ("settings-search-3.2.jpg", "Settings with search, like macOS"),
            ("dock-widget-popup-3.0.jpg", "Widgets that pop up from the dock"),
            ("icon-styles-3.0.jpg", "8 icon styles"),
        ], "tour-3.2.gif")
    if "widgets" in which:
        slideshow([
            ("weather-1.9.jpg", "Weather with a live sky"),
            ("clock-1.9.jpg", "A clock with your own photos"),
            ("music-1.9.jpg", "The real album cover, on vinyl"),
            ("clipboard-1.9.jpg", "Clipboard history"),
            ("sizes-2.2.jpg", "Small, Medium and Large"),
            ("widgets-2.2.jpg", "Quick settings and Game stats"),
        ], "widgets-tour.gif", hold=1.9)
    if "wipe" in which:
        wipe("desktop-dark.png", "desktop-light.png", "dark-light.gif")
    if "linux" in which:
        wipe("linux-desktop-dark.png", "linux-desktop-light.png", "linux-dark-light.gif")
    if "android" in which:
        android(["android-glassdesk.jpg", "android-fences.jpg", "android-productive.jpg", "android-clean.jpg"],
                "android-carousel.gif")
