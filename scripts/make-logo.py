"""Build an original record-and-motion logo as SVG, PNG, and Windows ICO."""
from pathlib import Path
import math
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "SpotifyToGo" / "Assets"
DOCS = ROOT / "docs" / "assets"
ASSETS.mkdir(parents=True, exist_ok=True)
DOCS.mkdir(parents=True, exist_ok=True)

MARK = '''<defs>
 <linearGradient id="body" x2="0" y2="1"><stop stop-color="#233447"/><stop offset="1" stop-color="#151F2D"/></linearGradient>
 <linearGradient id="orbit" x2="1" y2="1"><stop stop-color="#56E4B4"/><stop offset="1" stop-color="#C5B5FF"/></linearGradient>
</defs>
<rect x="8" y="8" width="496" height="496" rx="112" fill="url(#body)"/>
<path d="M63 230H101" stroke="#64DEBA" stroke-width="14" stroke-linecap="round"/>
<path d="M53 279H88" stroke="#BDAFF1" stroke-width="12" stroke-linecap="round"/>
<circle cx="280" cy="256" r="154" fill="none" stroke="#354958" stroke-width="17"/>
<circle cx="280" cy="256" r="154" fill="none" stroke="url(#orbit)" stroke-width="17" stroke-linecap="round" stroke-dasharray="833.22 134.39" transform="rotate(215 280 256)"/>
<circle cx="280" cy="256" r="129" fill="#101823"/>
<g fill="none" stroke="#3A4959" stroke-width="2"><circle cx="280" cy="256" r="115"/><circle cx="280" cy="256" r="100"/><circle cx="280" cy="256" r="85"/></g>
<circle cx="280" cy="256" r="49" fill="#D9F7EA"/>
<path d="M268 235L300 256L268 277Z" fill="#1B4039" stroke="#1B4039" stroke-width="4" stroke-linejoin="round"/>
'''
(DOCS / "logo.svg").write_text('<svg xmlns="http://www.w3.org/2000/svg" width="512" height="512" viewBox="0 0 512 512" role="img" aria-label="Spotify to go logo">\n' + MARK + '</svg>\n', encoding="utf-8")
for mode, ink in (("light", "#1D2B3A"), ("dark", "#EFF5F4")):
    wordmark = f'''<svg xmlns="http://www.w3.org/2000/svg" width="920" height="256" viewBox="0 0 920 256" role="img" aria-label="Spotify to go">
<svg width="256" height="256" viewBox="0 0 512 512">{MARK}</svg>
<text x="286" y="152" fill="{ink}" font-family="Segoe UI, system-ui, sans-serif" font-size="76" font-weight="650" letter-spacing="-2">Spotify to go</text>
</svg>
'''
    (DOCS / f"logo-lockup-{mode}.svg").write_text(wordmark, encoding="utf-8")

SCALE = 4
N = 512 * SCALE
canvas = Image.new("RGBA", (N, N))
draw = ImageDraw.Draw(canvas)
mask = Image.new("L", (N, N))
ImageDraw.Draw(mask).rounded_rectangle((8*SCALE, 8*SCALE, 504*SCALE, 504*SCALE), radius=112*SCALE, fill=255)
background = Image.new("RGBA", (N, N))
bg = ImageDraw.Draw(background)
for y in range(N):
    mix = y / (N - 1)
    color = tuple(round(a*(1-mix) + b*mix) for a, b in zip((35, 52, 71), (21, 31, 45)))
    bg.line((0, y, N, y), fill=(*color, 255))
canvas.paste(background, (0, 0), mask)

def box(cx, cy, radius):
    return tuple(round(v*SCALE) for v in (cx-radius, cy-radius, cx+radius, cy+radius))

def line(points, color, width):
    points = [(round(x*SCALE), round(y*SCALE)) for x, y in points]
    draw.line(points, fill=color, width=round(width*SCALE), joint="curve")
    for x, y in (points[0], points[-1]):
        r = width*SCALE/2
        draw.ellipse((round(x-r), round(y-r), round(x+r), round(y+r)), fill=color)

line([(63, 230), (101, 230)], "#64DEBA", 14)
line([(53, 279), (88, 279)], "#BDAFF1", 12)
draw.ellipse(box(280, 256, 154), outline="#354958", width=17*SCALE)
for angle in range(215, 525):
    points = [(280 + 154*math.cos(math.radians(a)), 256 + 154*math.sin(math.radians(a))) for a in (angle, angle+1)]
    t = (angle - 215) / 309
    color = tuple(round(a*(1-t)+b*t) for a, b in zip((86,228,180), (197,181,255)))
    line(points, (*color, 255), 17)
draw.ellipse(box(280, 256, 129), fill="#101823")
for radius in (115, 100, 85):
    draw.ellipse(box(280, 256, radius), outline="#3A4959", width=2*SCALE)
draw.ellipse(box(280, 256, 49), fill="#D9F7EA")
draw.polygon([(268*SCALE, 235*SCALE), (300*SCALE, 256*SCALE), (268*SCALE, 277*SCALE)], fill="#1B4039")
logo = canvas.resize((512, 512), Image.Resampling.LANCZOS)
logo.save(DOCS / "logo.png")
logo.resize((128, 128), Image.Resampling.LANCZOS).save(ASSETS / "Logo.png")
logo.save(ASSETS / "App.ico", sizes=[(16,16), (24,24), (32,32), (48,48), (64,64), (128,128), (256,256)])
print("Created SVG logo, light/dark wordmarks, PNGs, and Windows icon.")
