"""Renders the Preflight logo: three wrap-around screens (a triple-monitor cockpit) and a coral
check mark that climbs away like a take-off path. Writes PNGs, the multi-size .ico and the SVG.

usage: python -I scripts/make-logo.py <repo root>
"""
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(sys.argv[1])
ASSETS = ROOT / "src" / "Assets"
DOCS = ROOT / "docs"
ASSETS.mkdir(parents=True, exist_ok=True)
DOCS.mkdir(parents=True, exist_ok=True)

BASE = 512
SS = 4                      # supersampling for smooth edges
S = BASE * SS

BG_TOP = (21, 36, 58)       # #15243A
BG_BOTTOM = (9, 14, 23)     # #090E17
CYAN_TOP = (110, 220, 255)  # #6EDCFF
CYAN_BOTTOM = (24, 140, 214)
SIDE_TOP = (72, 178, 236)
SIDE_BOTTOM = (16, 98, 168)
CORAL_A = (244, 146, 110)   # #F4926E
CORAL_B = (226, 104, 80)    # #E26850  (DL Forge coral family)

CENTER = [(184, 116), (328, 116), (328, 236), (184, 236)]
LEFT = [(80, 142), (174, 116), (174, 236), (80, 212)]
RIGHT = [(338, 116), (432, 142), (432, 212), (338, 236)]
CHECK = [(150, 328), (224, 400), (396, 226)]
CHECK_W = 44


def sc(points):
    return [(x * SS, y * SS) for x, y in points]


def vertical_gradient(size, top, bottom):
    w, h = size
    g = Image.new("RGB", (1, h))
    for y in range(h):
        t = y / max(1, h - 1)
        g.putpixel((0, y), tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3)))
    return g.resize((w, h))


def diagonal_gradient(size, a, b):
    w, h = size
    small = Image.new("RGB", (64, 64))
    for y in range(64):
        for x in range(64):
            t = (x + y) / 126
            small.putpixel((x, y), tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3)))
    return small.resize((w, h), Image.BICUBIC)


def polygon_fill(canvas, pts, top, bottom):
    mask = Image.new("L", canvas.size, 0)
    ImageDraw.Draw(mask).polygon(sc(pts), fill=255)
    canvas.paste(vertical_gradient(canvas.size, top, bottom), (0, 0), mask)


def thick_polyline(draw, pts, width, fill):
    p = sc(pts)
    w = width * SS
    draw.line(p, fill=fill, width=w, joint="curve")
    r = w // 2
    for x, y in (p[0], p[-1]):
        draw.ellipse((x - r, y - r, x + r, y + r), fill=fill)


def render():
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    # background tile
    tile_mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(tile_mask).rounded_rectangle((0, 0, S - 1, S - 1), radius=112 * SS, fill=255)
    img.paste(diagonal_gradient((S, S), BG_TOP, BG_BOTTOM), (0, 0), tile_mask)

    # soft glow behind the screens
    glow = Image.new("L", (S, S), 0)
    ImageDraw.Draw(glow).ellipse(sc([(110, 120), (402, 252)]), fill=120)
    glow = glow.filter(ImageFilter.GaussianBlur(40 * SS))
    img.paste(Image.new("RGB", (S, S), (40, 150, 220)), (0, 0), Image.composite(glow, Image.new("L", (S, S), 0), tile_mask))

    # screens
    rgb = img.convert("RGB")
    polygon_fill(rgb, LEFT, SIDE_TOP, SIDE_BOTTOM)
    polygon_fill(rgb, RIGHT, SIDE_TOP, SIDE_BOTTOM)
    polygon_fill(rgb, CENTER, CYAN_TOP, CYAN_BOTTOM)
    # screen glare
    glare = Image.new("L", (S, S), 0)
    ImageDraw.Draw(glare).polygon(sc([(184, 116), (262, 116), (212, 236), (184, 236)]), fill=38)
    rgb.paste(Image.new("RGB", (S, S), (255, 255, 255)), (0, 0), glare)

    # check mark with a dark cut-out so it reads over the screens at 16 px
    d = ImageDraw.Draw(rgb)
    thick_polyline(d, CHECK, CHECK_W + 26, BG_BOTTOM)
    check_mask = Image.new("L", (S, S), 0)
    thick_polyline(ImageDraw.Draw(check_mask), CHECK, CHECK_W, 255)
    rgb.paste(diagonal_gradient((S, S), CORAL_A, CORAL_B), (0, 0), check_mask)

    out = rgb.convert("RGBA")
    out.putalpha(tile_mask)
    return out.resize((BASE, BASE), Image.LANCZOS)


logo = render()
logo.resize((1024, 1024), Image.LANCZOS).save(DOCS / "logo-1024.png")
logo.resize((256, 256), Image.LANCZOS).save(ASSETS / "logo-256.png")
logo.save(DOCS / "logo-512.png")
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
logo.save(ASSETS / "preflight.ico", sizes=[(s, s) for s in sizes])

svg = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" role="img" aria-label="Preflight">
  <defs>
    <linearGradient id="bg" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#15243A"/><stop offset="1" stop-color="#090E17"/></linearGradient>
    <linearGradient id="c" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#6EDCFF"/><stop offset="1" stop-color="#188CD6"/></linearGradient>
    <linearGradient id="s" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#48B2EC"/><stop offset="1" stop-color="#1062A8"/></linearGradient>
    <linearGradient id="k" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#F4926E"/><stop offset="1" stop-color="#E26850"/></linearGradient>
    <radialGradient id="g" cx="0.5" cy="0.38" r="0.4"><stop offset="0" stop-color="#2896DC" stop-opacity="0.45"/><stop offset="1" stop-color="#2896DC" stop-opacity="0"/></radialGradient>
  </defs>
  <rect width="512" height="512" rx="112" fill="url(#bg)"/>
  <rect width="512" height="512" rx="112" fill="url(#g)"/>
  <polygon points="{' '.join(f'{x},{y}' for x, y in LEFT)}" fill="url(#s)"/>
  <polygon points="{' '.join(f'{x},{y}' for x, y in RIGHT)}" fill="url(#s)"/>
  <polygon points="{' '.join(f'{x},{y}' for x, y in CENTER)}" fill="url(#c)"/>
  <polygon points="184,116 262,116 212,236 184,236" fill="#FFFFFF" fill-opacity="0.15"/>
  <polyline points="{' '.join(f'{x},{y}' for x, y in CHECK)}" fill="none" stroke="#090E17" stroke-width="{CHECK_W + 26}" stroke-linecap="round" stroke-linejoin="round"/>
  <polyline points="{' '.join(f'{x},{y}' for x, y in CHECK)}" fill="none" stroke="url(#k)" stroke-width="{CHECK_W}" stroke-linecap="round" stroke-linejoin="round"/>
</svg>
"""
(DOCS / "logo.svg").write_text(svg, encoding="utf-8")
print("logo written:", ASSETS / "preflight.ico", DOCS / "logo-1024.png", DOCS / "logo.svg")
