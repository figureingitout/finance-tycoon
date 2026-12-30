"""Draws the white strips along the front of a lot, which the app colors. Usage: edges.py <folder>"""
import json, math, sys
from PIL import Image, ImageDraw, ImageFilter
L, PX, AA = 14.6, 14.6, 4
r, d = math.sqrt(2) / 2 * PX, math.sqrt(2) / 2 * math.sin(math.radians(36)) * PX
for name, w, deep in (('edge-1', L, L), ('edge-2', 2 * L, L), ('edge-2_turned', L, 2 * L), ('edge-4', 2 * L, 2 * L)):
    left, top = 30, 30 + (deep) * d
    width, height = round(30 + (w + deep) * r + 30), round(top + w * d + 30)
    P = lambda x, y: ((left + (x + y) * r) * AA, (top + (x - y) * d) * AA)
    def strip(a, b):
        im = Image.new('L', (width * AA, height * AA), 0); g = ImageDraw.Draw(im)
        g.polygon([P(0, -a), P(w + a, -a), P(w + a, deep), P(w - b, deep), P(w - b, b), P(0, b)], fill=255)
        return im.resize((width, height), Image.LANCZOS)
    core, glow = strip(.75, .1), strip(1.1, .3).filter(ImageFilter.GaussianBlur(7))
    alpha = Image.eval(glow, lambda v: v * 6 // 10); alpha.paste(255, mask=core)
    white = Image.new('L', (width, height), 255)
    Image.merge('LA', (white, alpha)).save(f'{sys.argv[1]}/{name}.png', optimize=True)
    json.dump(dict(w=width, h=height, x=round(left, 1), y=round(top, 1)), open(f'{sys.argv[1]}/{name}.json', 'w'))
