# Pictures of things people collect: bourbon, wine, coins, stamps, cards, comics, guitars and more. Everything is made up and looks like no real product.
# Usage: collect.py <folder> <thing> ...   (WIDE, HIGH and SAMPLES from the environment). One unit is a centimeter unless a thing says otherwise.
import os, sys, math, random
from fancy import *
import fancy, bmesh
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageChops

THINGS = {}
def thing(f): THINGS[f.__name__] = f; return f

FONTS = '/usr/share/fonts/truetype/liberation/Liberation'
def font(size, kind='Serif-Bold'): return ImageFont.truetype(FONTS + kind + '.ttf', int(size))

def middle(d, x, y, text, size, fill, kind='Serif-Bold', wide=0):
    """Text around a point. Wide puts more room between the letters."""
    f = font(size, kind)
    if not wide: d.text((x, y), text, font=f, fill=fill, anchor='mm'); return
    ws = [f.getlength(c) + wide for c in text]; a = x - (sum(ws) - wide) / 2
    for c, w in zip(text, ws): d.text((a, y), c, font=f, fill=fill, anchor='lm'); a += w

def picture(name, im, rough=.6, coat=0, metal=0, bump=0):
    m = bpy.data.materials.new(name); m.use_nodes = True; t = m.node_tree; x = t.nodes.new('ShaderNodeTexImage'); x.image = canvas(name, im); b = t.nodes['Principled BSDF']; b.inputs['Roughness'].default_value = rough; b.inputs['Coat Weight'].default_value = coat; b.inputs['Coat Roughness'].default_value = .05; b.inputs['Metallic'].default_value = metal
    t.links.new(x.outputs[0], b.inputs['Base Color'])
    if bump: n = t.nodes.new('ShaderNodeBump'); n.inputs['Strength'].default_value = bump; n.inputs['Distance'].default_value = .02; t.links.new(x.outputs[0], n.inputs['Height']); t.links.new(n.outputs[0], b.inputs['Normal'])
    return m

def sheet(name, fn, nx, ny, m, smooth=True):
    """A surface with a picture on it. The function gives the place for u and v between 0 and 1."""
    v = [fn(i / nx, k / ny) for k in range(ny + 1) for i in range(nx + 1)]; W = nx + 1
    f = [(k * W + i, k * W + i + 1, (k + 1) * W + i + 1, (k + 1) * W + i) for k in range(ny) for i in range(nx)]; o = mesh(name, v, f, m, smooth); u = o.data.uv_layers.new(name='UVMap')
    for l in o.data.loops: i = l.vertex_index; u.data[l.index].uv = (i % W / nx, i // W / ny)
    return o

def paper(w, h, color='#efe6d2', seed=1, spots=.03):
    """Old paper."""
    r = np.random.default_rng(seed); c = np.array([int(color[i:i + 2], 16) for i in (1, 3, 5)], float); big = np.asarray(Image.fromarray((r.random((h // 60 + 2, w // 60 + 2)) * 255).astype('uint8')).resize((w, h), Image.BICUBIC), float) / 255 - .5; fine = r.random((h, w)) - .5
    return Image.fromarray(np.clip(c[None, None] * (1 + big[..., None] * spots * 3 + fine[..., None] * spots), 0, 255).astype('uint8'))

# ---- Bottles -------------------------------------------------------------------------------------------------

def bottle(shape, fill, glass, drink, wall=.28, square=0, at=(0, 0, 0), clear=0):
    """A bottle from its outline, filled up to a height."""
    g = mat('bottle' + glass, glass, .02, trans=1); g.node_tree.nodes['Principled BSDF'].inputs['IOR'].default_value = 1.46
    def boxy(o):
        if square:
            for q in o.data.vertices:
                r = math.hypot(q.co.x, q.co.y)
                if r > 1.7: a = math.atan2(q.co.y, q.co.x); k = 1 / (abs(math.cos(a)) ** square + abs(math.sin(a)) ** square) ** (1 / square); s = min(1, (r - 1.7) / 1.2); f = 1 + (k - 1) * s; q.co.x *= f; q.co.y *= f
        return o
    inner = [(max(r - wall, .02), max(z, .9)) for r, z in shape if z > .4]
    boxy(turned(at, [(0, .55)] + [(shape[0][0] * .8, .1)] + shape + inner[::-1] + [(0, 1.0)], g, 128))
    l = mat('drink' + drink, drink, 0, trans=1); l.node_tree.nodes['Principled BSDF'].inputs['IOR'].default_value = 1.36; body = [(r - .03 if r > .6 else r, z) for r, z in inner if z <= fill]; last = next(((r, z) for r, z in inner if z > fill), body[-1]); r = body[-1][0] + (last[0] - body[-1][0]) * (fill - body[-1][1]) / max(last[1] - body[-1][1], .01)
    boxy(turned(at, [(0, 1.02)] + body + [(r, fill), (0, fill)], l, 128)); return g

def around(im, name, r, z0, z1, span, face=-math.pi / 2, rough=.6, square=0, at=(0, 0, 0), out=.03, metal=0, taper=0):
    """A label around a bottle."""
    def place(u, v):
        a = face + (u - .5) * span; k = 1 / (abs(math.cos(a)) ** square + abs(math.sin(a)) ** square) ** (1 / square) if square else 1; q = (r - taper * v) * k + out; return (at[0] + math.cos(a) * q, at[1] + math.sin(a) * q, at[2] + z0 + (z1 - z0) * v)
    return sheet(name, place, 80, 8, picture(name, im, rough, metal=metal, bump=.15))

def bar(warm=1.0, seed=9, top='#2a160c'):
    """A dark wooden bar with the lights of a city blurred behind it."""
    sky('#6d5a63', '#27365c', '#0b1530', .55); R = random.Random(seed); m = wood('bartop', top, '#5b3218', .16); mesh('top', [(-90, -60, 0), (90, -60, 0), (90, 22, 0), (-90, 22, 0)], [(0, 1, 2, 3)], m, False)
    for i in range(230):
        c = R.choice(('#ffb060', '#ffd29a', '#9fc0ff', '#ff8f4a')); g = mat('spark' + c, c, .5, emit=6); block((R.uniform(-110, 110), 150, R.uniform(-30, 75)), (R.uniform(.8, 1.9),) * 3, g, edge=0)
    lamp('AREA', (-22, -20, 34), (0, 0, 12), 9000 * warm, '#fff1df', 16, 24); lamp('AREA', (26, 6, 26), (0, 0, 13), 9000 * warm, '#ffd9b0', 8, 26); lamp('AREA', (-14, 26, 22), (0, 0, 13), 9000 * warm, '#ffcf98', 26, 26)

def ornate(d, w, h, ink, inset=26):
    for k, t in ((0, 5), (13, 2)): d.rectangle((inset + k, inset + k, w - inset - k, h - inset - k), outline=ink, width=t)
    for x in (inset + 13, w - inset - 13):
        for y in (inset + 13, h - inset - 13): d.ellipse((x - 13, y - 13, x + 13, y + 13), fill=ink)

def glass_of(at, drink='#b5561a', r=3.9, h=8.6, fill=2.6, ice=False):
    g = mat('tumbler', '#ffffff', .01, trans=1); g.node_tree.nodes['Principled BSDF'].inputs['IOR'].default_value = 1.47; turned(at, [(0, .02), (r * .92, .02), (r * .95, .3), (r, h), (r - .22, h), (r - .30, 1.3), (0, 1.1)], g)
    for i in range(22): a = 2 * math.pi * i / 22; tube([V((at[0] + math.cos(a) * r * .955, at[1] + math.sin(a) * r * .955, .4)), V((at[0] + math.cos(a) * r * .975, at[1] + math.sin(a) * r * .975, 4.0))], .13, g)
    l = mat('dram', drink, 0, trans=1); turned(at, [(0, 1.12), (r - .33, 1.32), (r - .31, fill + 1.1), (0, fill + 1.1)], l)

def cork(at, z, r, wood_='#3a2112', h=2.6): turned(at, [(0, z), (r * .7, z), (r * .7, z + .5), (r, z + .6), (r, z + h - .15), (r - .15, z + h), (0, z + h)], wood('stopper' + wood_, wood_, '#6b4022', .3))

def shot(z, lens=70, at=(5, -66, 19), stop=1.6, x=0): camera_at(at, (x, 0, z), lens, focus=(0, -4, z), stop=stop * 9); bloom(.25)

@thing
def smallbatch():
    bar(); bottle([(4.6, .1), (4.95, .6), (5.0, 13.5), (4.7, 15.6), (3.0, 17.4), (1.75, 18.6), (1.6, 22.5), (1.85, 22.7), (1.85, 23.6), (1.5, 23.7)], 17.6, '#fff8ec', '#c4641c', square=5); cork((0, 0, 0), 23.4, 1.9)
    w, h = 1100, 900; im = paper(w, h, '#e9dcc0'); d = ImageDraw.Draw(im); ink = '#3b1f12'; ornate(d, w, h, ink); middle(d, w / 2, 150, 'KENTUCKY STRAIGHT BOURBON', 44, ink, wide=6); middle(d, w / 2, 330, 'Cobblewick', 176, '#7b2415'); d.line((180, 445, w - 180, 445), fill=ink, width=4); middle(d, w / 2, 520, 'SMALL BATCH', 84, ink, wide=14); middle(d, w / 2, 640, 'aged twelve years in oak', 52, ink, 'Serif-Italic'); middle(d, w / 2, 760, 'BATCH 41   BOTTLE 188', 38, ink, 'Serif-Regular', 4)
    around(im, 'cobble', 5.0, 2.4, 11.2, 1.62, square=5); around(Image.new('RGB', (400, 60), '#7b2415'), 'cobbleband', 1.62, 20.2, 21.6, 6.28, out=.04); glass_of((10.5, -2.5, 0)); shot(12.2, 62, (6, -66, 18), x=3)

@thing
def oldtamsin():
    bar(.9, 4); bottle([(4.2, .1), (4.5, .6), (4.3, 8), (3.9, 16), (3.4, 19), (1.9, 22), (1.55, 24), (1.5, 28), (1.8, 28.2), (1.8, 29.2), (1.4, 29.3)], 23, '#fdf6e8', '#8f3a10'); cork((0, 0, 0), 29, 1.8, '#1c1310', 3)
    w, h = 1000, 1200; im = paper(w, h, '#1d2a24', 3, .05); d = ImageDraw.Draw(im); g = '#d8b66a'; ornate(d, w, h, g); middle(d, w / 2, 190, 'Old', 110, g, 'Serif-Italic'); middle(d, w / 2, 330, 'TAMSIN', 180, g, wide=6); d.ellipse((w / 2 - 190, 440, w / 2 + 190, 820), outline=g, width=8); middle(d, w / 2, 630, '23', 250, '#f0dba4'); middle(d, w / 2, 900, 'YEARS IN THE BARREL', 56, g, wide=5); middle(d, w / 2, 1010, 'Straight Bourbon Whiskey', 58, g, 'Serif-Italic')
    around(im, 'tamsin', 4.5, 3.4, 13.4, 1.75, taper=.45); wax = mat('wax', '#6d1512', .22, noise=.1, nscale=.6); turned((0, 0, 0), [(1.62, 25), (1.7, 25.2), (1.66, 28), (1.95, 28.2), (1.95, 29.4), (1.3, 29.5)], wax)
    for i, n in enumerate((1.6, .7, 1.2, .5, 1.9, .9)): a = i * 1.05 - 2.4; loft('drip', [(-n, .06, -.06, .06), (-n * .8, .2, -.12, .12), (.3, .3, -.12, .12)], wax, 20, 14).location = (math.cos(a) * 1.6, math.sin(a) * 1.6, 25.1); bpy.context.scene.collection.objects[-1].rotation_euler = (0, -math.pi / 2, a)
    crate = wood('case', '#3d2415', '#75492a', .4); block((12.5, 4, 6), (8.5, 12, 12), crate, .25, .15); glass_of((-10.5, -3, 0), '#a04a14'); shot(14.6, 56, (-5, -68, 20))

@thing
def pellhollow():
    bar(.75, 6, '#1a1210'); bottle([(4.7, .1), (5.0, .7), (5.0, 12.5), (4.6, 14.5), (2.6, 16.6), (1.7, 17.6), (1.6, 21.4), (1.95, 21.6), (1.95, 22.6), (1.5, 22.7)], 14.0, '#dcebdc', '#7a3410'); cork((0, 0, 0), 22.2, 1.5, '#8a6a44', 1.6)
    w, h = 1100, 950; im = paper(w, h, '#cdb68a', 5, .12); d = ImageDraw.Draw(im); ink = '#33241a'; ornate(d, w, h, ink, 40); middle(d, w / 2, 190, 'PELL HOLLOW', 126, ink, wide=5); middle(d, w / 2, 310, 'OLD STYLE SOUR MASH', 50, ink, wide=8); middle(d, w / 2, 500, '1916', 230, '#5d1d14'); middle(d, w / 2, 680, 'Bourbon Whiskey', 82, ink, 'Serif-Italic'); middle(d, w / 2, 800, 'BOTTLED IN BOND  100 PROOF', 44, ink, wide=3)
    R = random.Random(4); stain = Image.new('L', (w, h), 0); s = ImageDraw.Draw(stain)
    for _ in range(26): x, y, r = R.uniform(0, w), R.choice((R.uniform(0, 160), R.uniform(h - 160, h))), R.uniform(20, 110); s.ellipse((x - r, y - r, x + r, y + r), fill=R.randint(40, 120))
    im = Image.composite(Image.new('RGB', (w, h), '#6d4a2a'), im, stain.filter(ImageFilter.GaussianBlur(18))); around(im, 'pell', 5.0, 2.6, 11.0, 1.7, rough=.85)
    strip = paper(300, 1000, '#7d9a7a', 8, .08); d = ImageDraw.Draw(strip); [d.line((0, y, 300, y + 60), fill='#4c6a4e', width=5) for y in range(-60, 1000, 34)]; m = picture('strip', strip, .8)
    way = [(-1.98, 19.0), (-1.74, 20), (-1.72, 21.4), (-2.05, 21.7), (-2.05, 22.6), (-1.6, 23.95), (0, 23.95), (1.6, 23.95)]
    def place(u, v): k = v * (len(way) - 1); i = min(int(k), len(way) - 2); a, b = way[i], way[i + 1]; return ((u - .5) * 1.3, a[0] + (b[0] - a[0]) * (k - i), a[1] + (b[1] - a[1]) * (k - i))
    sheet('strip', place, 6, 40, m, False); straw = mat('straw', '#c9a45e', .7); block((0, 1, .5), (17, 13, 1.0), wood('tray', '#4a2f1c', '#7e5533', .5), 0, .12); 
    for i in range(420): a, r = R.uniform(0, 6.28), R.uniform(5.4, 8); x, y = math.cos(a) * r, 1 + math.sin(a) * r * .75; b = R.uniform(0, 6.28); n = R.uniform(1.5, 3); z = R.uniform(1, 1.9); tube([V((x - math.cos(b) * n, y - math.sin(b) * n, z)), V((x, y, z + R.uniform(.1, .5))), V((x + math.cos(b) * n, y + math.sin(b) * n, z - .1))], .045, straw)
    shot(12.0, 66, (-6, -64, 21))

@thing
def barrelone():
    bar(.95, 12, '#141012'); gold = mat('gold', '#e4bd78', .16, metal=1); cut_ = [(4.9, .1), (5.4, .5), (5.4, 1.4), (4.9, 1.9), (5.1, 9), (5.6, 13.5), (5.2, 15.6), (2.4, 17.4), (1.8, 18.2), (1.7, 20.4), (2.3, 20.8), (2.3, 21.3), (1.6, 21.4)]; g = bottle(cut_, 14.2, '#ffffff', '#a8440f', wall=.4)
    for k in range(18):
        for s in (-1, 1): tube([V((math.cos(2 * math.pi * k / 18 + s * t * .7) * (4.93 + .25 * t), math.sin(2 * math.pi * k / 18 + s * t * .7) * (4.93 + .25 * t), 2.2 + 5.6 * t)) for t in [i / 14 for i in range(15)]], .09, g)
    turned((0, 0, 0), [(1.78, 18.6), (2.0, 18.7), (2.0, 19.6), (1.78, 19.7)], gold); o = brilliant((0, 0, 23.6), 2.5, gem_mat('#ffffff'), 12); turned((0, 0, 0), [(0, 21.2), (1.5, 21.2), (1.6, 21.6), (.9, 22.0), (1.2, 22.6), (0, 22.6)], gold)
    w, h = 900, 420; im = Image.new('RGB', (w, h), '#d9b468'); d = ImageDraw.Draw(im); ink = '#2a1a0c'; ornate(d, w, h, ink, 18); middle(d, w / 2, 130, 'THORNQUILL', 104, ink, wide=6); middle(d, w / 2, 245, 'Barrel No. 1', 84, ink, 'Serif-BoldItalic'); middle(d, w / 2, 340, 'THE ONLY BOTTLE LEFT', 38, ink, wide=6); around(im, 'thorn', 5.12, 8.6, 12.6, 1.5, rough=.25, metal=.9, taper=-.4)
    box = paint('casebox', '#4a1016', .12, 0); block((0, 2.5, -.4), (20, 17, 3), box, 0, .3); block((0, 11.2, 12), (20, 1.2, 25), box, 0, .3); sheet('silk', lambda u, v: ((u - .5) * 18, 10.5 - .15 * math.sin(u * 40), 1.4 + v * 21), 120, 4, mat('silk', '#c9a978', .45)); sparkle((0, 0, 23.6), 4, 7)
    shot(12.8, 62, (7, -66, 19))

def wine(at, label, name, r=3.75, h=30, glass='#24361c', cap='#5a1420', big=1, dust=0):
    k = big; s = [(r * .93, .1), (r, .6), (r, h * .60), (r * .94, h * .655), (r * .62, h * .72), (r * .40, h * .77), (r * .37, h * .95), (r * .42, h * .955), (r * .42, h * .975), (r * .36, h * .98)]; g = mat('wineglass' + glass + str(dust), glass, .08 + dust, noise=dust, nscale=.8, spec=.7); turned(at, [(0, .3)] + s + [(0, h * .98)], g)
    turned(at, [(r * .40, h * .80), (r * .405, h * .95), (r * .45, h * .955), (r * .45, h * .98), (r * .36, h * .995), (0, h * .995)], mat('capsule' + cap, cap, .35, metal=.5)); return around(label, name, r, h * .16, h * .42, 2.0, at=at, rough=.8)

def wine_label(name, year, place, color='#efe6d0', ink='#2c2220', seed=2, spots=.05):
    w, h = 1150, 1050; im = paper(w, h, color, seed, spots); d = ImageDraw.Draw(im); ornate(d, w, h, ink)
    # A country house, drawn with a fine pen
    x0, y0 = 330, 330
    for i in range(3): bx = x0 + i * 165; d.rectangle((bx, y0 - (70 if i == 1 else 0), bx + 160, y0 + 130), outline=ink, width=4); d.polygon([(bx - 8, y0 - (70 if i == 1 else 0)), (bx + 80, y0 - (185 if i == 1 else 95)), (bx + 168, y0 - (70 if i == 1 else 0))], outline=ink, fill=ink); [d.rectangle((bx + 22 + q * 44, y0 + 30, bx + 44 + q * 44, y0 + 70), fill=ink) for q in range(3)]
    for i in range(14): d.line((170 + i * 60, y0 + 138, 210 + i * 60, y0 + 172), fill=ink, width=3)
    middle(d, w / 2, 590, name, 118, ink, 'Serif-Italic'); middle(d, w / 2, 760, year, 170, '#7a1b22'); middle(d, w / 2, 910, place, 44, ink, wide=8); return im

@thing
def winecase():
    bar(.9, 14, '#2a1a10'); im = wine_label('Château Morvaudray', '1961', 'MIS EN BOUTEILLE AU CHATEAU'); pine = wood('pine', '#8c6238', '#c09058', .55)
    block((0, 5, .6), (30, 14, 1.2), pine, 0, .1); block((0, 12, 9), (30, 1.2, 17), pine, 0, .1); block((0, -1.6, 4), (30, 1.0, 7), pine, 0, .1)
    for x in (-14.6, 14.6): block((x, 5, 9), (1.2, 14, 17), pine, 0, .1)
    for i, x in enumerate((-9.6, 0, 9.6)): wine((x, 4.4, 1.2), im, 'morv%d' % i, r=3.9, h=31)
    sign = Image.new('RGB', (1800, 330), '#a87946'); d = ImageDraw.Draw(sign); middle(d, 900, 120, 'CHÂTEAU MORVAUDRAY', 128, '#3a1c10', wide=10); middle(d, 900, 250, 'GRAND VIN  1961', 74, '#3a1c10', wide=12); sheet('sign', lambda u, v: (-12 + 24 * u, -2.13, 1.4 + 4.9 * v), 1, 1, picture('sign', sign, .6), False); shot(14.5, 50, (9, -72, 24))

@thing
def bigbottle():
    bar(.8, 16, '#161010'); im = wine_label('Clos Merevant', '1945', 'SIX LITERS', '#d9c79c', seed=6, spots=.10); wine((0, 0, 1.6), im, 'merev', r=8.6, h=56, glass='#1c2a18', cap='#8c6a2a', dust=.10); wine((-17.5, 3, 0), im, 'merev2', r=3.8, h=30, glass='#1c2a18', cap='#8c6a2a', dust=.08)
    st = wood('stand', '#3a2114', '#6b4226', .3); turned((0, 0, 0), [(0, 0), (11, 0), (11.2, .4), (11, 1.4), (10.4, 1.7), (0, 1.7)], st); g = mat('flute', '#ffffff', .01, trans=1); red = mat('redwine', '#5a0a18', .0, trans=.9)
    turned((17, -3, 0), [(0, .05), (3.6, .05), (3.6, .2), (.5, .5), (.4, 9.5), (1.6, 10.6), (4.3, 14), (4.6, 17), (3.6, 21.5), (3.45, 21.5), (4.4, 17), (4.1, 14.1), (1.4, 10.9), (0, 10.4)], g); turned((17, -3, 0), [(0, 10.45), (1.4, 10.95), (4.05, 14.1), (4.1, 14.6), (0, 14.6)], red)
    shot(28, 60, (14, -124, 34), stop=3)

# ---- Coins and stamps --------------------------------------------------------------------------------------------

def relief(draw, n=900):
    """Makes heights from flat shapes: the middle of each shape stands highest."""
    out = np.zeros((n, n))
    for im, h in draw:
        a = np.asarray(im, float) / 255; k = np.zeros_like(a)
        for r, w in ((2, .35), (8, .30), (20, .35)): b = np.asarray(im.filter(ImageFilter.GaussianBlur(r)), float) / 255; k += w * np.clip(b * 2 - 1, 0, 1)
        out = np.maximum(out, h * (.25 * np.asarray(im.filter(ImageFilter.GaussianBlur(1.5)), float) / 255 + .75 * k))
    return out

def round_text(n, text, r, size, start, span, inside=False):
    """Letters along the rim. Start is the angle of the middle, in degrees, with 90 at the top."""
    im = Image.new('L', (n, n), 0); f = font(size)
    for i, c in enumerate(text):
        t = (i / (len(text) - 1) - .5) if len(text) > 1 else 0; a = math.radians(start - t * span if not inside else start + t * span); g = Image.new('L', (int(size * 2),) * 2, 0); ImageDraw.Draw(g).text((size, size), c, font=f, fill=255, anchor='mm'); g = g.rotate(math.degrees(a) - 90 if not inside else math.degrees(a) + 90, Image.BICUBIC); p = Image.new('L', (n, n), 0); p.paste(g, (int(n / 2 + math.cos(a) * r - size), int(n / 2 - math.sin(a) * r - size))); im = ImageChops.lighter(im, p)
    return im

def layer_(n, *steps):
    im = Image.new('L', (n, n), 0); d = ImageDraw.Draw(im)
    for kind, pts, *w in steps:
        if kind == 'line': d.line(pts, fill=255, width=w[0], joint='curve')
        elif kind == 'poly': d.polygon(pts, fill=255)
        else: d.ellipse(pts, fill=255)
    return im

def coin(heights, R, thick, m, deep=.05, grid=420):
    """A coin whose face stands out as the heights say."""
    n = heights.shape[0]; rings, seg = grid // 2, grid * 2; v, f = [(0, 0, thick + deep * heights[n // 2, n // 2])], []
    for i in range(1, rings + 1):
        r = i / rings
        for k in range(seg):
            a = 2 * math.pi * k / seg; x, y = math.cos(a) * r, math.sin(a) * r; px, py = min(n - 1, int((x * .5 + .5) * n)), min(n - 1, int((.5 - y * .5) * n)); h = heights[py, px]
            if r > .93: h = max(h, min(1, (r - .93) / .012))
            if r > .988: h = 1 - (r - .988) / .012 * .5
            v.append((x * R, y * R, thick + deep * h))
    for k in range(seg): f.append((0, 1 + k, 1 + (k + 1) % seg))
    for i in range(rings - 1):
        for k in range(seg): a = 1 + i * seg; f.append((a + k, a + seg + k, a + seg + (k + 1) % seg, a + (k + 1) % seg))
    base = 1 + (rings - 1) * seg; low = len(v); v += [(x * (.994 if k % 4 < 2 else 1.0), y * (.994 if k % 4 < 2 else 1.0), 0) for k, (x, y, _) in enumerate(v[base:base + seg])]; f += [(base + k, low + k, low + (k + 1) % seg, base + (k + 1) % seg) for k in range(seg)]; f.append(tuple(low + k for k in range(seg - 1, -1, -1)))
    o = mesh('coin', v, f, m); return o

def coin_metal(color, dark, rough=.24):
    """Metal that is darker in the corners, like an old coin."""
    m = mat('coin' + color, color, rough, metal=1, noise=.10, nscale=1.2); t = m.node_tree; b = t.nodes['Principled BSDF']; g, r, x = t.nodes.new('ShaderNodeNewGeometry'), t.nodes.new('ShaderNodeValToRGB'), t.nodes.new('ShaderNodeMix'); x.data_type = 'RGBA'; r.color_ramp.elements[0].position = .44; r.color_ramp.elements[1].position = .52; t.links.new(g.outputs['Pointiness'], r.inputs[0]); t.links.new(r.outputs[0], x.inputs['Factor']); x.inputs[6].default_value = hexc(dark); x.inputs[7].default_value = hexc(color); t.links.new(x.outputs[2], b.inputs['Base Color']); return m

def coin_scene(front, back, R, m, top='#14203a', tilt=58, lens=100):
    """One coin on a small stand, and another beside it that shows the other side."""
    table(top, kind='velvet', warm=.55); a = coin(front, R, .16, m); a.rotation_euler = (math.radians(tilt), 0, math.radians(-10)); a.location = (-.7, .5, .12 + R * math.sin(math.radians(tilt)) * .985)
    b = coin(back, R, .16, m); b.rotation_euler = (math.radians(3), 0, .35); b.location = (R * 1.15, -R * .85, .1); st = mat('standbrass', '#c9a35c', .22, metal=1)
    for x in (-.8, .8): tube([V((-.7 + x * R * .6, -.35, .06)), V((-.7 + x * R * .6, -.05, .10)), V((-.7 + x * R * .6, 1.5, .10)), V((-.7 + x * R * .6, 1.75, R * 1.25))], .07, st)
    lamp('AREA', (-9, -3, 5), (-.5, .5, 1.8), 420, '#fff3e0', 1.2, 5); lamp('AREA', (5, -8, 8), (0, 0, 1.5), 160, '#ffffff', 4); camera_at((1.2, -15, 7.2), (.35, -.2, R * .72), lens, focus=(-.6, 0, R * .8), stop=8); bloom(.2, threshold=1.6)

N = 900
def P_(pts, s=1, dx=0, dy=0): return [(N / 2 + (x * s + dx) * N / 2, N / 2 - (y * s + dy) * N / 2) for x, y in pts]
def E_(x, y, rx, ry=None): ry = ry or rx; return [N / 2 + (x - rx) * N / 2, N / 2 - (y + ry) * N / 2, N / 2 + (x + rx) * N / 2, N / 2 - (y - ry) * N / 2]
def smooth_line(pts, n=12):
    xs = list(range(len(pts))); return [(ease(xs, [p[0] for p in pts], i / n), ease(xs, [p[1] for p in pts], i / n)) for i in range((len(pts) - 1) * n + 1)]
def fat(pts, widths, n=12):
    """A line that is thick and thin, as an outline."""
    q = smooth_line(pts, n); xs = list(range(len(widths))); L, R_ = [], []
    for i, (x, y) in enumerate(q): a, b = q[max(i - 1, 0)], q[min(i + 1, len(q) - 1)]; dx, dy = b[0] - a[0], b[1] - a[1]; l = math.hypot(dx, dy) or 1; w = ease(xs, widths, i / (len(q) - 1) * (len(widths) - 1)); L.append((x - dy / l * w, y + dx / l * w)); R_.append((x + dy / l * w, y - dx / l * w))
    return L + R_[::-1]
def stars(n, r, size, a0=200, a1=340): return [('poly', P_([(math.cos(math.radians(90 + 36 * j)) * size * (1 if j % 2 == 0 else .42) + math.cos(math.radians(a)) * r, math.sin(math.radians(90 + 36 * j)) * size * (1 if j % 2 == 0 else .42) + math.sin(math.radians(a)) * r) for j in range(10)])) for a in (a0 + (a1 - a0) * i / (n - 1) for i in range(n))]
def wreath(r=.62, half=150):
    out = []
    for s in (-1, 1):
        for i in range(15): a = math.radians(-90 + s * (10 + i * half / 15)); x, y = math.cos(a) * r, math.sin(a) * r; t = a + s * math.pi / 2; [out.append(('poly', P_(fat([(x, y), (x + math.cos(t + q) * .08, y + math.sin(t + q) * .08), (x + math.cos(t + q) * .16, y + math.sin(t + q) * .16)], [.004, .032, .003], 5)))) for q in (-.55, .55)]
    return out

@thing
def silverdollar():
    body = fat([(-.38, -.02), (-.18, .06), (.05, .10), (.17, .20)], [.01, .10, .13, .06]); neck = fat([(.14, .18), (.24, .28), (.13, .42), (.17, .56), (.27, .60)], [.06, .045, .035, .035, .045]); bill = [(.29, .625), (.56, .565), (.29, .565)]; wing = fat([(.08, .14), (-.18, .10), (-.46, -.08)], [.07, .09, .008]); plume = fat([(.24, .63), (.10, .66), (-.02, .62)], [.02, .012, .003])
    legs = [('line', P_([(.02, 0), (.06, -.22), (.0, -.46), (.1, -.47)]), 13), ('line', P_([(-.06, 0), (-.16, -.2), (-.12, -.46), (-.02, -.47)]), 13)]
    reeds = [('line', P_(smooth_line([(x, -.50), (x + .02 * s, -.2), (x + .07 * s, h)], 6)), 7) for x, s, h in ((-.52, -1, .1), (-.47, 1, .2), (-.42, -1, 0), (.42, 1, .15), (.48, -1, .22), (.53, 1, .02))] + [('dot', E_(x, y, .018, .07)) for x, y in ((-.45, .22), (.41, .2), (-.59, .1))]
    ground = [('line', P_([(-.62, -.485), (.62, -.485)]), 9)] + [('line', P_([(-.5 + i * .13, -.55 - .03 * (i % 2)), (-.40 + i * .13, -.55 - .03 * (i % 2))]), 7) for i in range(8)]
    front = relief([(layer_(N, ('poly', P_(body)), ('poly', P_(neck)), ('poly', P_(bill)), ('dot', E_(.255, .60, .05)), ('poly', P_(plume))), .8), (layer_(N, ('poly', P_(wing))), 1.0), (layer_(N, *legs), .5), (layer_(N, *reeds), .4), (layer_(N, *ground), .4), (round_text(N, 'LIBERTY', N * .40, 86, 90, 80), .55), (layer_(N, *stars(9, .80, .055, 215, 325)), .55)])
    one = layer_(N); d = ImageDraw.Draw(one); d.text((N / 2, N * .43), 'ONE', font=font(190), fill=255, anchor='mm'); d.text((N / 2, N * .60), 'DOLLAR', font=font(110), fill=255, anchor='mm')
    back = relief([(one, .7), (layer_(N, *wreath()), .7), (layer_(N, *stars(3, .70, .07, 68, 112)), .6)]); coin_scene(front, back, 1.9, coin_metal('#d6dae0', '#4d5058'))

def comet(x, y, a, size): c, s = math.cos(a), math.sin(a); return [('dot', E_(x, y, .085 * size))] + [('poly', P_(fat([(x, y), (x - c * .28 * size + s * q * .25, y - s * .28 * size - c * q * .25), (x - c * .62 * size + s * q * .75, y - s * .62 * size - c * q * .75)], [.035 * size, .022 * size, .002], 8))) for q in (-.35, -.18, 0, .18, .35)]

@thing
def goldpiece():
    waves = [('line', P_([(-.75 + i * .03, -.42 - .09 * k + .022 * math.sin(i * .75 + k)) for i in range(51) if math.hypot(-.75 + i * .03, .42 + .09 * k) < .78]), 9) for k in range(4)]
    front = relief([(layer_(N, *comet(.30, .26, .75, 1.15)), 1.0), (layer_(N, *comet(-.02, -.02, .75, .8)), .8), (layer_(N, *waves), .45), (round_text(N, 'TWIN COMETS', N * .40, 74, 90, 130), .55), (round_text(N, '1811', N * .40, 74, 270, 28, True), .55)])
    num = layer_(N); d = ImageDraw.Draw(num); d.text((N / 2, N * .43), '20', font=font(280), fill=255, anchor='mm'); d.text((N / 2, N * .63), 'DOLLARS', font=font(84), fill=255, anchor='mm'); back = relief([(num, .8), (layer_(N, *wreath()), .7), (layer_(N, *stars(5, .72, .055, 60, 120)), .6)]); coin_scene(front, back, 1.75, coin_metal('#e9b64e', '#6b4210', .2), '#331318')

@thing
def firstdollar():
    rays = [('poly', P_([(math.cos(a - .035) * .30, -.18 + math.sin(a - .035) * .30), (math.cos(a) * r, -.18 + math.sin(a) * r), (math.cos(a + .035) * .30, -.18 + math.sin(a + .035) * .30)])) for a, r in ((math.radians(8 + i * 164 / 16), .74 if i % 2 == 0 else .55) for i in range(17))]
    sun = Image.new('L', (N, N), 0); d = ImageDraw.Draw(sun); d.pieslice(E_(0, -.18, .24), 180, 360, fill=255); hills = [('poly', P_([(-.80, -.20)] + [(-.80 + i * .04, -.20 + .05 * math.sin(i * .35)) for i in range(41)] + [(.6, -.5), (0, -.6), (-.6, -.5)]))]; rows = [('line', P_([(-.62 + .02 * k, -.30 - .055 * k), (.62 - .02 * k, -.30 - .055 * k)]), 6) for k in range(5)]
    front = relief([(sun, 1.0), (layer_(N, *rays), .65), (layer_(N, *hills), .30), (layer_(N, *rows), .55), (round_text(N, 'FIRST SUNRISE', N * .41, 64, 90, 118), .5), (round_text(N, '1793', N * .40, 84, 270, 34, True), .6)]); rng = np.random.default_rng(3); worn = np.asarray(Image.fromarray((rng.random((60, 60)) * 255).astype('uint8')).resize((N, N), Image.BICUBIC), float) / 255; front = np.clip(front * (.72 + .35 * worn), 0, 1)
    chain = [('dot', E_(math.cos(a) * .62, math.sin(a) * .62, .085)) for a in (2 * math.pi * i / 13 for i in range(13))]; one = layer_(N, *chain); holes = layer_(N, *[('dot', E_(math.cos(a) * .62, math.sin(a) * .62, .055)) for a in (2 * math.pi * i / 13 for i in range(13))]); one = ImageChops.subtract(one, holes); d = ImageDraw.Draw(one); d.text((N / 2, N * .46), 'ONE', font=font(180), fill=255, anchor='mm'); d.text((N / 2, N * .59), 'DOLLAR', font=font(88), fill=255, anchor='mm'); coin_scene(front, relief([(one, .75)]), 2.0, coin_metal('#c3bdb2', '#3a332c', .30), '#0f2a2a')

def stamp(im, name, w, h, holes=13):
    """A stamp with its small round teeth."""
    r = w / holes * .27; m = picture(name, im, .8); v = []; ny = round(h / w * holes)
    def side(a, b, n):
        a, b = V(a), V(b); t = (b - a).normalized(); inn = V((-t.y, t.x, 0)); L = (b - a).length; out = []
        for i in range(n): c = a + t * L * (i + .5) / n; out += [c - t * r + (t * r * (1 - math.cos(q)) + inn * r * math.sin(q)) for q in (math.pi * k / 8 for k in range(9))]
        return [a] + out
    c = [(-w / 2, -h / 2, 0), (w / 2, -h / 2, 0), (w / 2, h / 2, 0), (-w / 2, h / 2, 0)]; v = side(c[0], c[1], holes) + side(c[1], c[2], ny) + side(c[2], c[3], holes) + side(c[3], c[0], ny); o = mesh(name, v, [tuple(range(len(v)))], m, False); u = o.data.uv_layers.new(name='UVMap')
    for l in o.data.loops: q = o.data.vertices[l.vertex_index].co; u.data[l.index].uv = (q.x / w + .5, q.y / h + .5)
    e = o.modifiers.new('t', 'SOLIDIFY'); e.thickness = .012; return o

def engraved(shade, ink, back, seed=1, gap=7):
    """Turns light and dark into fine lines, the way old stamps were printed."""
    g = np.asarray(shade.convert('L'), float) / 255; h, w = g.shape; y, x = np.mgrid[0:h, 0:w]; a = (np.sin((y + 6 * np.sin(x / 60)) * 2 * math.pi / gap) + 1) / 2; b = (np.sin((x + y) * 2 * math.pi / gap) + 1) / 2; dark = 1 - g; on = np.clip((dark * 1.35 - a) * 5 + .3, 0, 1) * (dark > .06); on = np.maximum(on, np.clip((dark * 1.5 - .75 - b * .6) * 6, 0, 1)); on = np.maximum(on, dark > .93); i, p = (np.array([int(c[k:k + 2], 16) for k in (1, 3, 5)], float) for c in (ink, back)); return Image.fromarray((p + (i - p) * on[..., None]).astype('uint8'))

def stamp_frame(shade, words, value):
    w, h = shade.size; d = ImageDraw.Draw(shade); d.rectangle((40, 40, w - 40, h - 40), outline=0, width=16); d.rectangle((66, 66, w - 66, h - 66), outline=0, width=5); d.rectangle((66, 66, w - 66, 180), fill=0); d.rectangle((66, h - 190, w - 66, h - 66), fill=0); middle(d, w / 2, 124, words, 78, 255, wide=8); middle(d, w / 2, h - 128, value, 88, 255, wide=8); return shade

def album(props=True):
    table('#1a1410', .35); page = mat('albumpage', '#17191d', .75, noise=.05, nscale=3); block((0, .6, .06), (13, 10, .12), page, 0, .03); steel = mat('steel', '#cfd4da', .18, metal=1)
    if props:
        for s in (-1, 1): tube([V((4.9 + s * .02, -3.0, .42)), V((5.2 + s * .28, -.6, .42)), V((5.5 + s * .20, 1.8, .42)), V((5.6, 2.6, .42))], .07, steel)
        o = ring((-4.6, 1.8, .7), 1.5, .16, mat('standbrass', '#c9a35c', .22, metal=1)); g = mat('lens', '#ffffff', 0, trans=1); g.node_tree.nodes['Principled BSDF'].inputs['IOR'].default_value = 1.3; turned((-4.6, 1.8, .7), [(0, -.14), (.8, -.10), (1.45, 0), (.8, .10), (0, .14)], g); tube([V((-5.7, 2.9, .7)), V((-7.2, 4.4, .7))], .22, wood('handle', '#2a130a', '#5a2f18'))

def corner(x, y, w, h):
    m = mat('mount', '#ffffff', .02, alpha=.12, spec=1); block((x, y, .15), (w + .35, h + .35, .02), m, 0, 0)

@thing
def lighthousestamp():
    album(); w, h = 1000, 1200; s = Image.new('L', (w, h), 235); a = np.asarray(s, float).copy(); y, x = np.mgrid[0:h, 0:w]; a = 235 - 120 * np.clip(1 - np.hypot(x - 500, y - 330) / 800, 0, 1) ** 0 * np.clip((330 - y) / 500 + .3, 0, .6); s = Image.fromarray(np.clip(a, 0, 255).astype('uint8')); d = ImageDraw.Draw(s)
    for q in (-1, 1): d.polygon([(500, 330), (500 + q * 430, 230), (500 + q * 430, 420)], fill=250)
    d.rectangle((66, 800, w - 66, h - 66), fill=130); [d.line([(70 + i * 20, 830 + k * 45 + 10 * math.sin(i * .6 + k)) for i in range(44)], fill=235, width=7) for k in range(5)]; d.polygon([(250, 850), (330, 760), (430, 720), (590, 715), (700, 770), (770, 850)], fill=45); d.polygon([(425, 740), (450, 400), (550, 400), (575, 740)], fill=245)
    for k in range(3): t0, t1 = .12 + k * .30, .27 + k * .30; d.polygon([(450 - 25 * t0, 400 + 340 * t0), (550 + 25 * t0, 400 + 340 * t0), (550 + 25 * t1, 400 + 340 * t1), (450 - 25 * t1, 400 + 340 * t1)], fill=25)
    d.rectangle((432, 385, 568, 404), fill=10); d.rectangle((462, 300, 538, 385), fill=255, outline=0, width=6); d.polygon([(450, 300), (500, 245), (550, 300)], fill=10); im = engraved(stamp_frame(s, 'POSTAGE', 'ONE PENNY'), '#1d3f7d', '#eee5cf'); o = stamp(im, 'light', 3.6, 4.32); o.location = (0, .2, .19); corner(0, .2, 3.6, 4.32); camera_at((1.0, -10.5, 11.5), (.1, .2, .1), 82, focus=(0, .2, .2), stop=8); bloom(.15)

@thing
def airshipstamp():
    album(); w, h = 1300, 1060; s = Image.new('L', (w, h), 240); y, x = np.mgrid[0:h, 0:w]; a = np.clip(238 - 70 * (np.sin(x / 90 + np.sin(y / 50) * 1.2) * np.sin(y / 38 + 1) > .45), 0, 255); s = Image.fromarray(a.astype('uint8')); red = engraved(stamp_frame(s, 'AIR MAIL', '50 CENTS'), '#a4252c', '#f0e7d3')
    b = Image.new('L', (w, h), 255); d = ImageDraw.Draw(b); body = [(w / 2 + 430 * math.cos(q), 500 + 135 * math.sin(q) * (1 - .18 * math.cos(q))) for q in (2 * math.pi * i / 90 for i in range(90))]; d.polygon(body, fill=150)
    for k in range(-4, 5): d.arc((w / 2 - 430, 500 - 135 * abs(k) / 4.4, w / 2 + 430, 500 + 135 * abs(k) / 4.4), 180 if k > 0 else 0, 360 if k > 0 else 180, fill=40, width=5)
    d.polygon([(300, 500), (180, 380), (210, 500), (180, 620)], fill=30); d.rounded_rectangle((560, 640, 780, 690), 20, fill=20); [d.rectangle((580 + i * 38, 650, 600 + i * 38, 668), fill=250) for i in range(5)]; d.line(body + body[:1], fill=10, width=7); b = b.rotate(180, center=(w / 2, 510)); mask = b.point(lambda q: 0 if q > 250 else 255); im = Image.composite(engraved(b, '#1c3b70', '#f0e7d3'), red, mask); o = stamp(im, 'airship', 5.0, 4.08, 17); o.location = (0, .3, .19); corner(0, .3, 5.0, 4.08); camera_at((-1.0, -10.5, 11.5), (0, .3, .1), 82, focus=(0, .3, .2), stop=8); bloom(.15)

if __name__ == '__main__':
    import collect2
    folder = sys.argv[1]; os.makedirs(folder, exist_ok=True); every = {**THINGS, **collect2.THINGS} if __name__ != '__main__' else {**globals()['THINGS'], **collect2.THINGS}
    for name in sys.argv[2:] or list(every): reset(); MATS.clear(); every[name](); finish(os.path.join(folder, name + '.png')); print('drew', name, flush=True)
