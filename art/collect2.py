# More things people collect: cards, a comic, instruments, a book and wonders of nature. Also draws everything in collect.py.
# Usage: collect2.py <folder> <thing> ...   (WIDE, HIGH and SAMPLES from the environment)
from fancy import *
from collect import *
import collect
THINGS = {}
def thing(f): THINGS[f.__name__] = f; return f

def rough_print(im, seed=1, dots=.05):
    """Makes flat color look printed long ago."""
    a = np.asarray(im.convert('RGB'), float); h, w = a.shape[:2]; r = np.random.default_rng(seed); big = np.asarray(Image.fromarray((r.random((h // 40 + 2, w // 40 + 2)) * 255).astype('uint8')).resize((w, h), Image.BICUBIC), float)[..., None] / 255 - .5; y, x = np.mgrid[0:h, 0:w]; dot = (np.sin(x * .9) * np.sin(y * .9))[..., None] * dots
    return Image.fromarray(np.clip(a * (1 + big * .12 + dot + (r.random((h, w, 1)) - .5) * .06) + 4, 0, 255).astype('uint8'))

def slab(im, name, w, h, words, grade):
    """A card sealed in clear plastic, with a label on top. It stands up and leans back a little."""
    before = set(bpy.data.objects); q = (w * .98) / 1400 * 400; W, H = w + .9, h + 1.0 + q; clear = mat('acrylic', '#ffffff', .0, trans=1); clear.node_tree.nodes['Principled BSDF'].inputs['IOR'].default_value = 1.12; block((0, -.10, H / 2), (W, .08, H), clear, 0, .03); edge = mat('slabedge', '#cfd8e6', .12, alpha=.9, spec=.8)
    for x in (-W / 2, W / 2): block((x, 0, H / 2), (.16, .34, H + .16), edge, 0, .05)
    for z in (0, H): block((0, 0, z), (W + .16, .34, .16), edge, 0, .05)
    block((0, .10, H / 2), (W, .04, H), mat('slabback', '#1a2233', .6), 0, 0); sheet('card', lambda u, v: ((u - .5) * w, .02, .35 + v * h), 1, 1, picture(name, im, .55), False)
    tag = Image.new('RGB', (1400, 400), '#e9e4d8'); d = ImageDraw.Draw(tag); d.rectangle((10, 10, 1390, 390), outline='#8a2a22', width=14)
    for i, t in enumerate(words): d.text((60, 110 + i * 88), t, font=font(76 if i == 0 else 56, 'Sans-Bold' if i == 0 else 'Sans-Regular'), fill='#1c2230', anchor='lm')
    d.text((1330, 200), grade, font=font(190, 'Sans-Bold'), fill='#8a2a22', anchor='rm'); q = (w * .98) / 1400 * 400; sheet('tag', lambda u, v: ((u - .5) * w * .98, .02, h + .75 + v * q), 1, 1, picture(name + 'tag', tag, .5), False)
    return grouped(set(bpy.data.objects) - before, (math.radians(-9), 0, math.radians(9)), (0, 0, .1))

def slab_view(H, lens=72, top='#1b2036'):
    lamp('AREA', (-5, -9, 9), (0, 0, H / 2), 1100, '#fff4e4', 3, 6); camera_at((2.6, -19, H * .5 + 3.5), (0, 0, H * .5 + .1), lens, focus=(0, 0, H * .5), stop=.4); bloom(.2, threshold=1.6)

def limb(d, pts, w, c, edge='#1b1a1c'):
    for col, k in ((edge, 10), (c, 0)):
        d.line(pts, fill=col, width=w + k, joint='curve')
        for x, y in pts: r = (w + k) / 2; d.ellipse((x - r, y - r, x + r, y + r), fill=col)

@thing
def oldcard():
    table('#2a1c2c', kind='velvet'); w, h = 1000, 1500; im = Image.new('RGB', (w, h), '#e8dcc0'); d = ImageDraw.Draw(im); d.rectangle((60, 60, 940, 1290), fill='#d98a2c'); ink = '#2b1c18'
    d.polygon([(95, 1290), (150, 1080), (330, 960), (430, 900), (590, 900), (680, 960), (860, 1080), (905, 1290)], fill='#ddd6c6', outline=ink); [d.line([(x, 960 + abs(x - 505) * .42), (x - 10, 1290)], fill='#8b93a8', width=5) for x in range(170, 860, 62)]
    d.polygon([(410, 780), (600, 780), (625, 960), (505, 1060), (385, 960)], fill='#c98d68'); d.polygon([(385, 930), (505, 1070), (470, 1110), (340, 975)], fill='#23345c'); d.polygon([(625, 930), (505, 1070), (540, 1110), (672, 975)], fill='#23345c'); d.line([(505, 1070), (505, 1290)], fill=ink, width=6); [d.ellipse((493, y, 517, y + 24), fill='#efe8d8', outline=ink, width=3) for y in (1130, 1220)]; middle(d, 690, 1190, 'H', 170, '#23345c')
    for x in (322, 690): d.ellipse((x - 32, 560, x + 32, 690), fill='#c98d68', outline=ink, width=5)
    d.polygon([(330, 480), (680, 480), (690, 640), (660, 770), (590, 860), (505, 885), (420, 860), (350, 770), (320, 640)], fill='#e0a67e'); sh = Image.new('L', (w, h), 0); q = ImageDraw.Draw(sh); q.polygon([(600, 480), (690, 480), (695, 640), (660, 780), (590, 865), (505, 890), (560, 800), (610, 690)], fill=120); q.ellipse((370, 660, 460, 760), fill=45); q.rectangle((325, 480, 690, 535), fill=140); im = Image.composite(Image.new('RGB', (w, h), '#a2583c'), im, sh.filter(ImageFilter.GaussianBlur(16))); d = ImageDraw.Draw(im)
    for x in (425, 585): d.polygon([(x - 44, 607), (x, 588), (x + 44, 605), (x, 622)], fill='#f2e8da', outline=ink); d.ellipse((x - 15, 589, x + 15, 621), fill='#33475e'); d.ellipse((x - 6, 598, x + 6, 612), fill='#111'); d.line([(x - 54, 572), (x, 555), (x + 52, 570)], fill='#3b231a', width=15, joint='curve')
    d.line([(515, 590), (528, 680), (500, 698), (478, 690)], fill='#9a5a3e', width=8, joint='curve'); d.polygon([(400, 750), (450, 722), (505, 734), (560, 722), (612, 750), (560, 758), (505, 750), (450, 758)], fill='#3b231a'); d.line([(455, 790), (505, 798), (556, 788)], fill='#8c3f32', width=11, joint='curve')
    d.pieslice((315, 290, 695, 720), 180, 360, fill='#23345c', outline=ink, width=5); d.polygon([(300, 505), (505, 462), (712, 505), (700, 545), (505, 510), (312, 545)], fill='#18243f', outline=ink); [d.arc((505 - k, 292, 505 + k, 716), 180, 360, fill='#3a5080', width=4) for k in (70, 135)]; middle(d, 505, 410, 'H', 105, '#e8dcc0'); middle(d, 500, 1385, 'HALVERING', 92, ink, 'Serif-Regular', 12)
    r = random.Random(2); [d.line([(x, y), (x + r.uniform(-14, 14), y + r.uniform(-14, 14))], fill='#f3ead2', width=3) for x, y in ((r.choice((r.uniform(0, 40), r.uniform(960, 1000))), r.uniform(0, h)) for _ in range(70))]
    slab(rough_print(im, 3), 'halvering', 4.0, 6.0, ('1909', 'DUTCH HALVERING', 'PORTRAIT'), '8'); slab_view(8.0)

@thing
def rookiecard():
    table('#14263a', kind='velvet'); w, h = 1100, 1500; im = Image.new('RGB', (w, h), '#f1ead8'); g = Image.new('RGB', (w, h)); px = np.zeros((h, w, 3)); y = np.linspace(0, 1, h)[:, None, None]; px[:] = np.array([92, 158, 208]) * (1 - y) + np.array([250, 226, 176]) * y; im.paste(Image.fromarray(px.astype('uint8')).crop((55, 55, w - 55, 1240)), (55, 55)); d = ImageDraw.Draw(im); ink = '#1b1a1c'; r = random.Random(7)
    d.polygon([(55, 560), (400, 610), (w - 55, 520), (w - 55, 860), (55, 860)], fill='#6a5a66'); [d.ellipse((x - 7, y_ - 7, x + 7, y_ + 7), fill=r.choice(('#c9a68c', '#e6d2bc', '#8e4a3c', '#4d6a8c', '#d8b45a'))) for x, y_ in ((r.uniform(62, w - 62), r.uniform(625, 850)) for _ in range(1500))]; d.rectangle((55, 850, w - 55, 930), fill='#2f5f46'); d.rectangle((55, 930, w - 55, 1240), fill='#63a04e'); d.polygon([(55, 1240), (180, 1090), (980, 1090), (w - 55, 1160), (w - 55, 1240)], fill='#c08a55')
    wool, skin, red, sock = '#efe9da', '#d99c74', '#b5282b', '#b5282b'
    limb(d, [(640, 830), (750, 960), (720, 1130)], 84, wool); limb(d, [(722, 1050), (716, 1160)], 58, sock); limb(d, [(712, 1190), (770, 1200)], 40, '#1c1a1a'); limb(d, [(520, 830), (430, 970), (400, 1130)], 90, wool); limb(d, [(405, 1050), (392, 1165)], 60, sock); limb(d, [(385, 1195), (330, 1205)], 42, '#1c1a1a')
    limb(d, [(735, 330), (900, 92)], 26, '#c9935a'); limb(d, [(812, 218), (890, 106)], 40, '#d8a568'); d.polygon([(465, 520), (700, 500), (690, 700), (672, 860), (488, 860), (480, 700)], fill=wool, outline=ink, width=6); d.rectangle((486, 822, 676, 856), fill='#20222c'); [d.line([(x, 520), (x + 4, 818)], fill='#c5594f', width=4) for x in range(505, 690, 30)]
    limb(d, [(520, 545), (640, 590), (745, 420)], 66, wool); limb(d, [(706, 480), (742, 400)], 42, skin); limb(d, [(675, 535), (775, 520), (770, 390)], 66, wool); limb(d, [(772, 445), (752, 372)], 42, skin); limb(d, [(738, 372), (765, 345)], 46, skin); middle(d, 575, 735, 'LARKS', 48, red, 'Serif-BoldItalic')
    d.polygon([(550, 460), (625, 460), (632, 525), (540, 525)], fill=skin); d.ellipse((520, 335, 650, 495), fill=skin, outline=ink, width=6); d.pieslice((508, 300, 662, 470), 180, 360, fill=red, outline=ink, width=6); d.polygon([(585, 388), (705, 392), (712, 412), (590, 412)], fill=red, outline=ink); d.ellipse((612, 418, 630, 434), fill=ink); d.line([(604, 465), (638, 460)], fill='#7c2f26', width=8); d.line([(648, 425), (662, 446), (646, 450)], fill=ink, width=5); middle(d, 575, 356, 'L', 62, '#f1ead8')
    d.rectangle((55, 1240, w - 55, 1445), fill='#f6cf3e'); d.rectangle((55, 1240, w - 55, 1256), fill=red); d.text((95, 1330), 'Augie Pellwether', font=font(108, 'Sans-BoldItalic'), fill='#1d2b52', anchor='lm'); d.text((97, 1408), 'OUTFIELD  ROOKIE OF THE YEAR', font=font(46, 'Sans-Bold'), fill=red, anchor='lm'); d.rectangle((55, 55, w - 55, 1445), outline=ink, width=5)
    slab(rough_print(im, 5, .04), 'pellwether', 5.0, 6.82, ('1952', 'AUGIE PELLWETHER', 'ROOKIE CARD'), '9'); slab_view(9.2, 66)

@thing
def comic():
    table('#1a2a24', kind='velvet'); w, h = 1100, 1600; y = np.linspace(0, 1, h)[:, None, None]; im = Image.fromarray((np.array([18, 28, 74]) * (1 - y) + np.array([238, 120, 56]) * y).repeat(w, 1).astype('uint8')); d = ImageDraw.Draw(im); ink = '#0e0e14'; r = random.Random(4); d.ellipse((250, 470, 1010, 1230), fill='#f8dd7a')
    for k in range(3): d.polygon([(120 + k * 420, 1600), (-200 + k * 560, 300), (-20 + k * 560, 300), (170 + k * 420, 1600)], fill='#ffe9a8') if k != 1 else None
    x = -20
    while x < w: b = r.randint(80, 150); t = r.randint(1090, 1330); d.rectangle((x, t, x + b, h), fill='#1d1f3c', outline=ink, width=5); [d.rectangle((q, z, q + 14, z + 20), fill='#f6cf5a') for q in range(x + 16, x + b - 18, 30) for z in range(t + 24, h, 44) if r.random() < .55]; x += b
    copper, dark, blue = '#c86a2e', '#7c3517', '#24509a'
    d.polygon([(560, 700), (300, 610), (60, 690), (150, 760), (40, 860), (190, 880), (130, 1000), (300, 960), (300, 1070), (520, 900)], fill=copper, outline=ink, width=8); d.polygon([(600, 700), (800, 560), (1060, 560), (980, 650), (1090, 730), (940, 780), (1010, 890), (830, 880), (850, 990), (640, 880)], fill=copper, outline=ink, width=8)
    for a, b in (((520, 740), (170, 740)), ((520, 800), (220, 870)), ((530, 850), (320, 950)), ((640, 740), (1000, 640)), ((650, 790), (940, 760)), ((650, 840), (840, 870))): d.line([a, b], fill=dark, width=9)
    limb(d, [(540, 960), (470, 1110), (380, 1230)], 74, blue); limb(d, [(610, 960), (640, 1110), (560, 1220)], 78, blue); limb(d, [(400, 1200), (352, 1275)], 72, dark); limb(d, [(575, 1195), (520, 1275)], 72, dark); d.polygon([(445, 660), (725, 640), (680, 850), (640, 960), (520, 965), (490, 850)], fill=blue, outline=ink, width=8); d.polygon([(500, 925), (660, 915), (650, 965), (515, 972)], fill='#f6cf5a', outline=ink)
    limb(d, [(470, 690), (390, 800), (470, 880)], 70, blue); limb(d, [(455, 865), (480, 890)], 62, dark); limb(d, [(705, 670), (800, 540), (860, 400)], 70, blue); limb(d, [(845, 440), (870, 375)], 66, dark); d.ellipse((520, 720, 650, 850), fill=copper, outline=ink, width=6); d.polygon([(536, 752), (585, 782), (634, 752), (622, 790), (596, 806), (585, 834), (574, 806), (548, 790)], fill='#f8dd7a', outline=ink, width=4)
    d.polygon([(497, 520), (505, 450), (550, 418), (590, 330), (632, 415), (678, 445), (688, 505), (690, 590), (590, 665), (495, 595)], fill=copper, outline=ink, width=8); [d.ellipse((q - 38, 512, q + 38, 580), fill='#fff6cf', outline=ink, width=7) for q in (548, 638)]; d.polygon([(576, 572), (610, 572), (593, 616)], fill='#f6cf5a', outline=ink); d.line([(500, 512), (590, 535), (684, 505)], fill=ink, width=9)
    d.rectangle((0, 0, w, 330), fill='#b5201f'); d.line((0, 330, w, 330), fill=ink, width=10)
    for dx, c in ((9, ink), (0, '#ffe36a')): middle(d, w / 2 + dx, 85 + dx, 'THE', 84, c, 'Sans-Bold', 10); middle(d, w / 2 + dx, 210 + dx, 'COPPER SWIFT', 134, c, 'Sans-BoldItalic', 2)
    d.ellipse((60, 350, 260, 550), fill='#ffe36a', outline=ink, width=8); middle(d, 160, 415, 'No. 1', 62, ink, 'Sans-Bold'); middle(d, 160, 488, '10¢', 78, '#b5201f', 'Sans-Bold'); d.rectangle((0, 1520, w, h), fill='#ffe36a'); d.line((0, 1520, w, 1520), fill=ink, width=8); middle(d, w / 2, 1562, 'FASTER THAN THE NIGHT WIND!', 50, ink, 'Sans-Bold', 2); d.rectangle((0, 0, w - 1, h - 1), outline=ink, width=8)
    slab(rough_print(im, 9, .05), 'comic', 6.4, 9.3, ('THE COPPER SWIFT', 'No. 1   JUNE 1940', 'WHITE PAGES'), '9.2'); slab_view(12.1, 50)

# ---- Instruments (one unit is ten centimeters) ------------------------------------------------------------------

def smooth_ring(pts, n=16):
    """A closed smooth curve through the points."""
    out = []; k = len(pts)
    for i in range(k):
        p = [np.array(pts[(i + j) % k], float) for j in (-1, 0, 1, 2)]
        for q in range(n): t = q / n; out.append(tuple(.5 * (2 * p[1] + (p[2] - p[0]) * t + (2 * p[0] - 5 * p[1] + 4 * p[2] - p[3]) * t * t + (3 * p[1] - p[0] - 3 * p[2] + p[3]) * t ** 3)))
    return out

def shell(name, ring_, z0, z1, top, side, dome=0, edge=.05, steps=14):
    """A body with this outline. Its top bulges by the dome and carries a picture whose edges are the edges of the body."""
    c = np.mean(ring_, 0); n = len(ring_); xs, ys = [p[0] for p in ring_], [p[1] for p in ring_]; x0, x1, y0, y1 = min(xs), max(xs), min(ys), max(ys); v, f = [], []; edge_ = [(1, z0 + edge), (1, z1 - edge)]
    for s, z in [(.97, z0)] + edge_: v += [(c[0] + (x - c[0]) * s, c[1] + (y - c[1]) * s, z) for x, y in ring_]
    for j in range(2): f += [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for i in range(n)]
    f.append(tuple(range(n - 1, -1, -1))); mesh(name + 'side', v, f, side); v, f = [], []
    for k in range(steps + 1):
        s = 1 - k / steps * .97; rise = z1 + dome * (1 - s ** 2.2) if k else z1 - edge
        v += [(c[0] + (x - c[0]) * (s if k else 1), c[1] + (y - c[1]) * (s if k else 1), rise) for x, y in ring_]
    f = [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(steps) for i in range(n)] + [tuple(steps * n + i for i in range(n))]
    o = mesh(name, v, f, top); u = o.data.uv_layers.new(name='UVMap')
    for l in o.data.loops: q = o.data.vertices[l.vertex_index].co; u.data[l.index].uv = ((q.x - x0) / (x1 - x0), (q.y - y0) / (y1 - y0))
    return (x0, x1, y0, y1)

def grain(w, h, a, b, seed=1, lines=70, wave=6, flame=0):
    r = np.random.default_rng(seed); y, x = np.mgrid[0:h, 0:w]; big = np.asarray(Image.fromarray((r.random((6, 40)) * 255).astype('uint8')).resize((w, h), Image.BICUBIC), float) / 255; t = .5 + .5 * np.sin(x / w * lines * 6.28 + big * wave); t = .55 * t + .45 * big
    if flame: t = .4 * t + .6 * (.5 + .5 * np.sin(y / h * flame * 6.28 + big * 5 + np.sin(x / w * 9) * 1.4))
    c, d = (np.array([int(q[i:i + 2], 16) for i in (1, 3, 5)], float) for q in (a, b)); return Image.fromarray((c + (d - c) * t[..., None]).astype('uint8'))

def burst(im, ring_, dark, mid, start=.55):
    """Darker toward the edge, like a sunburst."""
    w, h = im.size; xs, ys = [p[0] for p in ring_], [p[1] for p in ring_]; m = Image.new('L', (w, h), 0); ImageDraw.Draw(m).polygon([((x - min(xs)) / (max(xs) - min(xs)) * w, h - (y - min(ys)) / (max(ys) - min(ys)) * h) for x, y in ring_], fill=255); k = np.zeros((h, w))
    for q in (.03, .07, .12): k += np.asarray(m.filter(ImageFilter.GaussianBlur(w * q)), float) / 255 / 3
    k = np.clip((k - .42) / .5, 0, 1)[..., None]; a = np.asarray(im, float) / 255; d, c = (np.array([int(q[i:i + 2], 16) for i in (1, 3, 5)], float) / 255 for q in (dark, mid)); t1, t2 = np.clip(k / start, 0, 1), np.clip((k - start) / (1 - start), 0, 1); return Image.fromarray((np.clip(a * (d + (c - d) * t1) * (1 - t2) + a * t2 * np.array([1, .9, .66]), 0, 1) * 255).astype('uint8'))

def neck(y0, y1, w0, w1, z, m, board, inlay, frets=20, dots=True, wire=None, scale=None):
    v = []; mesh('neck', [(-w0, y0, z - .22), (w0, y0, z - .22), (w1, y1, z - .16), (-w1, y1, z - .16), (-w0, y0, z), (w0, y0, z), (w1, y1, z), (-w1, y1, z)], [(3, 2, 1, 0), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7), (4, 5, 6, 7)], m, False)
    mesh('board', [(-w0, y0, z), (w0, y0, z), (w1, y1, z), (-w1, y1, z), (-w0, y0, z + .06), (w0, y0, z + .06), (w1, y1, z + .06), (-w1, y1, z + .06)], [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7), (4, 5, 6, 7)], board, False); L = scale or (y1 - y0) * 1.35
    if wire:
        last = y1
        for i in range(1, frets + 1):
            y = y1 - L * (1 - 2 ** (-i / 12))
            if y < y0 + .05: break
            t = (y - y0) / (y1 - y0); w = w0 + (w1 - w0) * t; tube([V((-w, y, z + .065)), V((w, y, z + .065))], .014, wire); mid_ = (y + last) / 2; last = y
            if dots and i in (3, 5, 7, 9, 12, 15, 17, 19): [cylinder((x, mid_, z + .061), .035, .006, inlay) for x in ((-.1, .1) if i == 12 else (0,))]

def strings(a, b, wa, wb, za, zb, n, m, r0=.012, r1=.004):
    for i in range(n): t = i / (n - 1) - .5; tube([V((t * wa, a, za)), V((t * wb, b, zb))], r0 + (r1 - r0) * i / (n - 1), m)

def music_room(high=10, wall='#2a3550'):
    """A dark room with a wooden floor and warm lights far behind."""
    sky('#2b3047', '#1a2238', '#0b1226', .6); m = wood('floor', '#2c170c', '#5b3520', .2); mesh('floor', [(-60, -40, 0), (60, -40, 0), (60, 60, 0), (-60, 60, 0)], [(0, 1, 2, 3)], m, False); R = random.Random(3)
    for i in range(150): c = R.choice(('#ffb060', '#ffd29a', '#9fc0ff', '#ff8f4a')); block((R.uniform(-55, 55), 62, R.uniform(-2, 34)), (R.uniform(.3, .75),) * 3, mat('spark' + c, c, .5, emit=6), edge=0)
    lamp('AREA', (-9, -12, 13), (0, 0, high * .45), 2600, '#ffe9cf', 5, 7); lamp('AREA', (10, -6, 9), (0, 0, high * .45), 1500, '#cfe0ff', 3, 8); lamp('AREA', (3, 8, 12), (0, 0, high * .5), 1800, '#ffc98f', 6, 6)

def stand_up(before, high, lean=9, turn=18, lift=.35, lens=60):
    g = grouped(set(bpy.data.objects) - before, (math.radians(90 - lean), 0, math.radians(turn)), (0, 0, lift)); k = mat('standblack', '#15171c', .35)
    for s in (-1, 1): tube([V((s * 1.3, -1.0, .06)), V((s * .5, .9, 1.0)), V((0, 1.5, 3.2))], .07, k); tube([V((s * .75, -.95, lift + .1)), V((s * .75, .35, lift - .05)), V((s * .5, .9, 1.0))], .06, k)
    camera_at((4.2, -30, high * .5 + 2.5), (0, 0, high * .51), lens * 1.47, focus=(0, -.5, high * .45), stop=.13); bloom(.2); return g

@thing
def electricguitar():
    music_room(); before = set(bpy.data.objects); half = [(0, .05), (1.05, .10), (1.72, .62), (1.80, 1.45), (1.32, 2.25), (1.30, 2.95), (1.62, 3.75), (1.42, 4.28), (1.02, 4.02), (.72, 3.55), (.0, 3.50), (-.60, 3.62), (-.95, 4.35), (-1.45, 4.85), (-1.78, 4.35), (-1.42, 3.30), (-1.36, 2.45), (-1.85, 1.60), (-1.85, .75), (-1.1, .12)]
    out = smooth_ring(half); wood_ = burst(grain(1100, 1500, '#d98a3a', '#f3bd62', 3, 40, 9, 26), out, '#3a0d08', '#b8401a', .5); top = picture('burst', wood_, .15, 1); side = paint('mahogany', '#3a0d0a', .15, 0); shell('body', out, 0, .42, top, side, .06)
    gold = mat('gold', '#e4bd78', .18, metal=1); cream = mat('cream', '#efe2c0', .3); steel = mat('steel', '#d5d9de', .12, metal=1); black = mat('black', '#101114', .25); neck(3.0, 9.0, .30, .23, .56, side, mat('rosewood', '#241310', .7, spec=.2), mat('pearl', '#e8e6dc', .15), 22, True, steel, 6.4)
    for y in (2.75, 1.75): block((0, y, .56), (.82, .42, .14), black, 0, .03); [cylinder((x * .11 - .275, y, .64), .032, .03, steel) for x in range(6)]
    block((0, 1.12, .62), (.92, .18, .16), gold, 0, .04); block((0, .52, .58), (.88, .14, .14), gold, 0, .05); g = [(.30, 3.2), (.78, 3.2), (1.05, 2.2), (.95, 1.1), (.50, 1.35)]; mesh('guard', [(x, y, .56) for x, y in smooth_ring(g, 8)], [tuple(range(40))], cream, False)
    for x, y in ((1.42, 1.35), (1.18, .78), (1.5, .85)): cylinder((x, y, .52), .14, .16, gold, 'Z', .03)
    h = smooth_ring([(-.24, 8.95), (-.30, 9.35), (-.46, 9.9), (-.30, 10.35), (.05, 10.2), (.38, 10.45), (.42, 9.9), (.30, 9.35), (.24, 8.95)], 8); mesh('head', [(x, y, .52) for x, y in h] + [(x, y, .34) for x, y in h], [tuple(range(len(h)))] + [(i, i + len(h), (i + 1) % len(h) + len(h), (i + 1) % len(h)) for i in range(len(h))], black, False)
    for s in (-1, 1):
        for y in (9.4, 9.72, 10.04): cylinder((s * .20, y, .56), .045, .12, gold); block((s * .52, y, .42), (.16, .14, .08), gold, 0, .03)
    block((0, 8.98, .62), (.48, .06, .07), cream, 0, .01); strings(.6, 8.98, .58, .38, .70, .66, 6, steel); stand_up(before, 10.6, lens=62)

@thing
def acousticguitar():
    music_room(); before = set(bpy.data.objects); q = [(0, .02), (1.0, .06), (1.75, .55), (1.88, 1.45), (1.40, 2.45), (1.22, 3.05), (1.38, 3.95), (1.05, 4.62), (.35, 4.82)]; out = smooth_ring(q + [(-x, y) for x, y in q[:0:-1]]); im = burst(grain(1100, 1400, '#d9a45c', '#e8bd78', 5, 90, 3), out, '#8a4a1e', '#e0a860', .35); d = ImageDraw.Draw(im); cx, cy = 550, int(1400 * (1 - 3.12 / 4.84)); k = 1100 / 3.76
    for r, c, w in ((.70, '#2a1810', 7), (.66, '#efe2c0', 5), (.62, '#2a1810', 12), (.56, '#efe2c0', 5)): d.ellipse((cx - r * k, cy - r * k, cx + r * k, cy + r * k), outline=c, width=w)
    d.ellipse((cx - .5 * k, cy - .5 * k, cx + .5 * k, cy + .5 * k), fill='#0c0705'); d.polygon([(cx + .52 * k, cy - .1 * k), (cx + .95 * k, cy + .35 * k), (cx + .85 * k, cy + .95 * k), (cx + .35 * k, cy + .6 * k)], fill='#4a1f12'); side = picture('rosewoodside', grain(600, 600, '#2e140c', '#5a2c18', 7, 30), .2, 1); shell('body', out, 0, .95, picture('spruce', im, .22, 1), side, .02, .03); cream = mat('cream', '#efe2c0', .3)
    tube([V((x, y, .93)) for x, y in out], .035, cream, True); steel = mat('steel', '#d5d9de', .12, metal=1); eb = mat('ebony', '#17100d', .35); neck(3.75, 8.9, .30, .24, 1.06, paint('necktop', '#4a2414', .2, 0), eb, mat('pearl', '#e8e6dc', .15), 20, True, steel, 6.5); block((0, 1.3, 1.02), (1.35, .26, .10), eb, 0, .04); block((0, 1.38, 1.09), (.74, .05, .08), cream, 0, .01); [cylinder((x * .12 - .3, 1.24, 1.09), .035, .05, cream) for x in range(6)]
    head = [(-.26, 8.88), (-.38, 9.15), (-.36, 10.3), (0, 10.42), (.36, 10.3), (.38, 9.15), (.26, 8.88)]; n = len(head); mesh('head', [(x, y, 1.04) for x, y in head] + [(x, y, .86) for x, y in head], [tuple(range(n))] + [(i, i + n, (i + 1) % n + n, (i + 1) % n) for i in range(n)], side, False)
    for s in (-1, 1): block((s * .19, 9.75, 1.03), (.09, .95, .05), eb, 0, .02); [(cylinder((s * .19, y, 1.06), .04, .06, steel), cylinder((s * .52, y, .95), .09, .12, cream, 'X', .02), tube([V((s * .3, y, .95)), V((s * .5, y, .95))], .025, steel)) for y in (9.4, 9.75, 10.1)]
    block((0, 8.9, 1.13), (.50, .06, .07), cream, 0, .01); strings(1.38, 8.9, .60, .40, 1.14, 1.17, 6, mat('bronze', '#d0a060', .2, metal=1)); stand_up(before, 10.6, lens=62)

@thing
def violin():
    table('#3a1018', kind='velvet'); before = set(bpy.data.objects); q = [(0, .0), (.62, .04), (1.0, .45), (1.02, .95), (.80, 1.28), (.90, 1.42), (.60, 1.75), (.56, 2.05), (.76, 2.42), (.68, 2.55), (.83, 2.85), (.78, 3.25), (.42, 3.55), (.10, 3.60)]; out = smooth_ring(q + [(-x, y) for x, y in q[:0:-1]], 10); out = [(x * 1.05, y) for x, y in out]
    im = burst(grain(1000, 1720, '#c8652a', '#dd8238', 4, 60, 3), out, '#5a1c0c', '#d2703a', .45); d = ImageDraw.Draw(im); k = 1000 / (2 * max(p[0] for p in out)); kh = 1720 / 3.6; X = lambda x: 500 + x * k; Y = lambda y: 1720 - y * kh
    for s in (-1, 1):
        p = smooth_line([(s * .30, 2.20), (s * .24, 2.10), (s * .34, 1.92), (s * .46, 1.68), (s * .56, 1.48), (s * .50, 1.36), (s * .42, 1.42)], 14); d.line([(X(x), Y(y)) for x, y in p], fill='#120604', width=24, joint='curve'); [d.ellipse((X(x) - r, Y(y) - r, X(x) + r, Y(y) + r), fill='#120604') for x, y, r in ((s * .31, 2.17, 26), (s * .43, 1.43, 32))]
    side = paint('violinside', '#7a2c12', .15, 0); shell('body', out, 0, .34, picture('violintop', im, .18, 1), side, .16, .03, 24); tube([V((x * .955, 1.8 + (y - 1.8) * .965, .355)) for x, y in out], .012, mat('purfle', '#1c0c06', .5), True); eb = mat('ebony', '#120d0c', .25)
    mesh('board', [(-.215, 2.05, .74), (.215, 2.05, .74), (.13, 4.95, .60), (-.13, 4.95, .60), (-.18, 2.05, .80), (.18, 2.05, .80), (.11, 4.95, .67), (-.11, 4.95, .67)], [(3, 2, 1, 0), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7), (4, 5, 6, 7)], eb, False); mesh('neck', [(-.17, 3.5, .30), (.17, 3.5, .30), (.12, 5.0, .42), (-.12, 5.0, .42), (-.17, 3.5, .66), (.17, 3.5, .66), (.12, 5.0, .60), (-.12, 5.0, .60)], [(3, 2, 1, 0), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7), (4, 5, 6, 7)], side, False)
    mesh('bridge', [(-.22, 1.78, .50), (.22, 1.78, .50), (.24, 1.78, .78), (.1, 1.78, .92), (-.1, 1.78, .92), (-.24, 1.78, .78)], [tuple(range(6))], mat('maple', '#d9b27a', .5), False).modifiers.new('t', 'SOLIDIFY').thickness = .06; loft('tail', [(.18, .10, .62, .70), (.5, .16, .60, .72), (1.25, .21, .66, .80), (1.32, .18, .68, .78)], eb, 32, 20, 3).rotation_euler = (0, 0, 0); t = bpy.data.objects['tail']; t.rotation_euler = (0, 0, math.pi / 2)
    o = cylinder((-.42, .25, .66), .38, .10, eb, 'Z', .04); o.scale = (1.1, .8, 1); block((0, 5.25, .46), (.22, .62, .22), side, 0, .04)
    for i, y in enumerate((5.08, 5.20, 5.32, 5.44)): s = -1 if i % 2 else 1; cylinder((0, y, .50), .032, .62, eb, 'X'); o = cylinder((s * .40, y, .50), .10, .05, eb, 'Z', .02); o.scale = (1.3, .8, 1)
    way = [V((0, 5.62 + .20 * math.cos(a) * r, .44 + .20 * math.sin(a) * r)) for a, r in ((i / 60 * 4.6 * math.pi - .4, 1.15 - i / 60 * .95) for i in range(61))]
    for i, p in enumerate(way[:-1]): w = .10 + .05 * i / 60; tube([p + V((-w, 0, 0)), p + V((w, 0, 0))], .055 - .025 * i / 60, side)
    strings(1.25, 5.02, .24, .15, .76, .68, 1 + 3, mat('steel', '#d5d9de', .12, metal=1), .011, .006); [tube([V(((i / 3 - .5) * .26, 1.78, .925)), V(((i / 3 - .5) * .16, 5.0, .69))], .008, bpy.data.materials['steel']) for i in range(4)]
    tube([V((1.75, .2 + 5.6 * t, .20 + .10 * math.sin(t * math.pi))) for t in [i / 20 for i in range(21)]], .045, side); mesh('hair', [(1.60, .35, .10), (1.68, .35, .10), (1.68, 5.65, .10), (1.60, 5.65, .10)], [(0, 1, 2, 3)], mat('hair', '#ece4d0', .7), False); block((1.70, .38, .14), (.16, .5, .16), eb, 0, .03); block((1.70, 5.68, .14), (.12, .22, .16), side, 0, .03)
    grouped(set(bpy.data.objects) - before, (0, 0, math.radians(-52)), (-2.4, -1.6, .05)); lamp('AREA', (-4, -6, 7), (0, 0, .3), 420, '#fff0dc', 3, 5); camera_at((1.0, -10.5, 9.8), (.05, .1, .2), 92, focus=(0, -.2, .5), stop=8); bloom(.18, threshold=1.6)

# ---- Book, chess, egg, jukebox, nature ------------------------------------------------------------------------------

def old_map(w=1700, h=1200, seed=5):
    """A made-up sea with made-up coasts, as drawn four centuries ago."""
    r = np.random.default_rng(seed); land = np.zeros((h, w))
    for n, k in ((3, 1), (7, .5), (16, .25), (40, .12)): land += k * np.asarray(Image.fromarray((r.random((n, int(n * 1.4))) * 255).astype('uint8')).resize((w, h), Image.BICUBIC), float) / 255
    y, x = np.mgrid[0:h, 0:w]; land -= .45 * (1 - np.hypot((x - w * .5) / w, (y - h * .5) / h) * 1.8) ** 2 * .55; q = land > np.quantile(land, .60); m = Image.fromarray((q * 255).astype('uint8')).filter(ImageFilter.GaussianBlur(2)); im = paper(w, h, '#e6d3a6', 2, .05); a = np.asarray(im, float); near = np.asarray(m.filter(ImageFilter.GaussianBlur(16)), float) / 255; k = np.asarray(m, float)[..., None] / 255; sea = a * np.array([.80, .90, .92]); sea *= 1 - .30 * np.clip(near * 2, 0, 1)[..., None]; ground = a * np.where(((x // 210 + y // 260) % 3 == 0)[..., None], np.array([.98, .84, .62]), np.where(((x // 210 + y // 260) % 3 == 1)[..., None], np.array([.80, .92, .68]), np.array([.99, .92, .66]))); a = sea * (1 - k) + ground * k; e = np.asarray(m.filter(ImageFilter.FIND_EDGES), float)[..., None] / 255; a = a * (1 - np.clip(e * 2.5, 0, 1)) + np.array([62, 36, 20]) * np.clip(e * 2.5, 0, 1); im = Image.fromarray(np.clip(a, 0, 255).astype('uint8')); d = ImageDraw.Draw(im); ink = '#4a2a16'; cx, cy = int(w * .47), int(h * .56)
    for i in range(32): t = 2 * math.pi * i / 32; d.line([(cx, cy), (cx + math.cos(t) * 2200, cy + math.sin(t) * 2200)], fill='#a98a5c', width=1)
    for i in range(16): t = 2 * math.pi * i / 16; L = 120 if i % 4 == 0 else 85 if i % 2 == 0 else 55; d.polygon([(cx + math.cos(t) * L, cy + math.sin(t) * L), (cx + math.cos(t + .2) * 26, cy + math.sin(t + .2) * 26), (cx, cy), (cx + math.cos(t - .2) * 26, cy + math.sin(t - .2) * 26)], fill='#9c2f22' if i % 4 == 0 else '#2f5470', outline=ink)
    R = random.Random(seed)
    for _ in range(420):
        px, py = R.randrange(40, w - 40), R.randrange(40, h - 40)
        if q[py, px] and q[py - 20, px] and q[py, min(px + 30, w - 1)]: (d.polygon([(px, py), (px + 11, py - 20), (px + 22, py)], outline=ink, fill='#b98f5a') if R.random() < .5 else d.ellipse((px, py - 9, px + 9, py), fill='#5d7a45', outline=ink))
    for sx, sy in ((.30, .70), (.62, .30), (.68, .74)): X, Y = sx * w, sy * h; d.polygon([(X - 34, Y), (X + 40, Y), (X + 26, Y + 20), (X - 24, Y + 20)], fill='#7a4a26', outline=ink); [d.polygon([(X + o, Y - 6), (X + o, Y - 46), (X + o + 24, Y - 22)], fill='#f4ead0', outline=ink) for o in (-24, 4)]
    for g, t in ((14, 10), (34, 3)): d.rectangle((g, g, w - g, h - g), outline=ink, width=t)
    d.rectangle((90, 90, 640, 250), fill='#efe0b8', outline=ink, width=6); middle(d, 365, 145, 'THE KNOWN SEAS', 52, ink, wide=3); middle(d, 365, 205, 'drawn in the year 1592', 34, ink, 'Serif-Italic'); return im

@thing
def atlas():
    table('#24140c', .3); im = old_map(); w, h = im.size; leather = mat('leather', '#4a1d12', .45, noise=.2, nscale=1.2, bump=.15); block((0, 0, .16), (11.4, 7.9, .22), leather, 0, .08); m = [picture('mapL', im.crop((0, 0, w // 2, h)), .85), picture('mapR', im.crop((w // 2, 0, w, h)), .85)]; edge = mat('pages', '#d9c69c', .9)
    lift = lambda t: .28 + .95 * math.sin(min(1, t * 1.0) * math.pi) ** .62 * (1 - t * .55) + .12
    for s in (-1, 1):
        sheet('page', (lambda u, v, s=s: ((-5.4 + 5.4 * u) if s < 0 else 5.4 * u, -3.65 + 7.3 * v, lift(1 - u if s < 0 else u))), 60, 2, m[0 if s < 0 else 1])
        for y in (-3.62, 3.62): v = [(s * 5.4 * i / 60, y, lift(i / 60) - .01) for i in range(61)] + [(s * 5.4 * i / 60, y, .27) for i in range(61)]; mesh('edge', v, [(i, i + 1, 62 + i, 61 + i) for i in range(60)], edge); [tube([V((s * 5.4 * i / 30, y * 1.0005, .27 + (lift(i / 30) - .28) * k)) for i in range(31)], .006, mat('pageline', '#8f7a52', .9)) for k in (.2, .4, .6, .8)]
        v = [(s * 5.4, -3.65, .27), (s * 5.4, 3.65, .27), (s * 5.4, 3.65, lift(1)), (s * 5.4, -3.65, lift(1))]; mesh('edge', v, [(0, 1, 2, 3)], edge, False)
        for y in (-3.6, 3.6): block((s * 5.4, y, .18), (.7, .7, .28), mat('brass', '#c9a35c', .25, metal=1), 0, .04)
    br = bpy.data.materials['brass']; o = turned((6.6, -2.6, .02), [(0, 0), (.95, 0), (1.0, .1), (1.0, .42), (.92, .5), (.86, .42), (0, .40)], br); cylinder((6.6, -2.6, .43), .84, .02, mat('face', '#efe6cf', .5)); mesh('needle', [(6.6 - .6, -2.9, .47), (6.6 - .07, -2.5, .47), (6.6 + .6, -2.3, .47), (6.6 + .07, -2.7, .47)], [(0, 1, 2, 3)], mat('needle', '#a3231c', .3), False)
    lamp('AREA', (-4, -6, 9), (0, 0, .5), 700, '#fff0d8', 5); camera_at((1.6, -14.5, 11.5), (.85, -.35, .3), 57, focus=(0, -1, .8), stop=8); bloom(.15)

@thing
def chess():
    table('#15161c', .22); dark, light = mat('blackgold', '#e0b25a', .16, metal=1), mat('silver', '#dfe3e8', .14, metal=1); a, b = mat('lapis', '#142c66', .12, noise=.35, nscale=2.5), mat('marble', '#e8e4da', .15, noise=.08, nscale=2); block((0, 0, .18), (9.6, 9.6, .36), wood('frame', '#2a1510', '#5a3020', .2), 0, .08)
    for i in range(8):
        for k in range(8): block((i - 3.5, k - 3.5, .37), (1, 1, .06), a if (i + k) % 2 == 0 else b, 0, .008)
    foot = [(0, 0), (.36, 0), (.38, .08), (.30, .16), (.32, .22), (.22, .30)]; shapes = {'P': foot + [(.13, .62), (.20, .68), (.12, .72), (.18, .84), (.17, .98), (.08, 1.05), (0, 1.06)], 'R': foot + [(.20, .85), (.28, .92), (.28, 1.15), (.19, 1.15), (.19, 1.05), (0, 1.05)], 'B': foot + [(.13, .92), (.22, .98), (.13, 1.03), (.20, 1.22), (.14, 1.42), (.05, 1.50), (.07, 1.56), (0, 1.60)], 'Q': foot + [(.14, 1.15), (.24, 1.22), (.14, 1.28), (.27, 1.62), (.20, 1.60), (.10, 1.66), (.09, 1.74), (0, 1.78)], 'K': foot + [(.15, 1.25), (.26, 1.32), (.15, 1.38), (.25, 1.72), (.12, 1.80), (0, 1.82)], 'N': foot + [(.2, .4), (0, .42)]}
    horse = smooth_ring([(-.26, .38), (-.24, .75), (-.10, 1.12), (.02, 1.38), (.10, 1.25), (.22, 1.12), (.42, .92), (.38, .78), (.20, .80), (.08, .78), (.20, .58), (.27, .38)], 6)
    def piece(kind, i, k, m, face):
        x, y, z = i - 3.5, k - 3.5, .40; turned((x, y, z), shapes[kind], m, 40)
        if kind == 'N': n = len(horse); o = mesh('horse', [(p, -.14, q) for p, q in horse] + [(p, .14, q) for p, q in horse], [tuple(range(n)), tuple(range(2 * n - 1, n - 1, -1))] + [(j, (j + 1) % n, (j + 1) % n + n, j + n) for j in range(n)], m, False); o.location = (x, y, z); o.rotation_euler = (0, 0, .45 if face > 0 else math.pi + .45); soft(o, .05, 3)
        if kind == 'R': [block((x + math.cos(t) * .24, y + math.sin(t) * .24, z + 1.18), (.12, .10, .12), m, t, .01) for t in (2 * math.pi * j / 6 for j in range(6))]
        if kind == 'K': block((x, y, z + 1.98), (.07, .07, .34), m, 0, .01); block((x, y, z + 2.02), (.22, .07, .07), m, 0, .01)
        if kind == 'Q': [bpy.ops.mesh.primitive_uv_sphere_add(radius=.045, location=(x + math.cos(t) * .25, y + math.sin(t) * .25, z + 1.66)) or bpy.context.object.data.materials.append(m) for t in (2 * math.pi * j / 8 for j in range(8))]
    for i, c in enumerate('RNBQKBNR'): piece(c, i, 0, dark, 1) if i not in (1,) else piece('N', 2, 2, dark, 1); piece(c, i, 7, light, -1)
    for i in range(8): piece('P', i, 3 if i == 4 else 1, dark, 1); piece('P', i, 4 if i == 3 else 6, light, -1)
    lamp('AREA', (-7, -8, 9), (0, 0, .5), 900, '#fff0dc', 4, 6); camera_at((6.2, -15.5, 9.2), (0, -.4, .5), 66, focus=(0, -2.2, 1.2), stop=1.0); bloom(.2, threshold=1.6)

@thing
def jeweledegg():
    table('#101a30', kind='velvet'); gold = mat('gold', '#e4bd78', .14, metal=1); en = paint('enamel', '#0f4f6e', .10, .35); ice, red = gem_mat('#ffffff'), gem_mat('#d02048'); z0 = 1.9; R = 1.75; H = 2.45
    prof = lambda t: (R * math.sin(t) * (1 + .12 * math.cos(t)) , z0 + H - H * math.cos(t) * 1.0); turned((0, 0, 0), [prof(math.pi * i / 60) for i in range(61)], en)
    P = lambda t, a, o=.02: V((math.cos(a) * (prof(t)[0] + o), math.sin(a) * (prof(t)[0] + o), prof(t)[1]))
    for k in range(12):
        for s in (-1, 1): tube([P(.55 + 2.0 * i / 40, 2 * math.pi * k / 12 + s * i / 40 * 1.05) for i in range(41)], .035, gold)
        for t, j in ((1.05, .5), (1.55, 0), (2.05, .5)):
            a = 2 * math.pi * (k + j) / 12; p = P(t, a, .03); n = V((math.cos(a) * math.sin(t), math.sin(a) * math.sin(t), -math.cos(t))); o = brilliant((0, 0, 0), .13, ice if t != 1.55 else red, 8); o.location = p; o.rotation_euler = n.to_track_quat('Z', 'Y').to_euler(); c = ring(p, .14, .025, gold); c.rotation_euler = o.rotation_euler
    for t in (.52, 2.58): r, z = prof(t); ring((0, 0, z), r + .02, .07, gold); [brilliant((math.cos(a) * (r + .08), math.sin(a) * (r + .08), z), .075, ice, 6) for a in (2 * math.pi * i / 26 for i in range(26))]
    top = prof(math.pi)[1]; turned((0, 0, top - .12), [(0, .5), (.12, .48), (.16, .3), (.34, .12), (.5, 0)], gold)
    # A small gold bird on top
    bz = top + .55; o = loft('bird', [(-.55, .02, .10, .14), (-.25, .10, -.02, .16), (.05, .17, -.12, .20), (.28, .13, -.02, .26), (.42, .10, .10, .32), (.52, .03, .18, .23), (.64, .005, .19, .21)], gold, 32, 40, 2.2); o.location = (0, 0, bz); o.rotation_euler = (0, 0, -.5)
    for s in (-1, 1): w = mesh('wing', [(.18, s * .12, .16), (-.05, s * .55, .55), (-.40, s * .80, .62), (-.45, s * .55, .40), (-.55, s * .35, .28), (-.30, s * .12, .10)], [(0, 1, 2, 3, 4, 5)], gold, False); w.modifiers.new('t', 'SOLIDIFY').thickness = .04; w.location = (0, 0, bz); w.rotation_euler = (0, 0, -.5)
    turned((0, 0, 0), [(0, .1), (1.5, .1), (1.6, .2), (1.55, .4), (1.1, .5), (.35, .8), (.28, 1.2), (.55, 1.55), (.95, 1.95), (1.05, 2.25), (.98, 2.28), (.85, 2.0), (0, 1.8)], gold); [brilliant((math.cos(a) * 1.57, math.sin(a) * 1.57, .42), .09, red if i % 4 == 0 else ice, 6) for i, a in enumerate(2 * math.pi * i / 28 for i in range(28))]
    lamp('AREA', (-6, -8, 9), (0, 0, 4), 500, '#fff4e4', 3, 6); sparkle((0, 0, 4), 2, 8); camera_at((1.5, -21, 9.5), (0, 0, 4.0), 79, focus=(0, -1.6, 4.2), stop=.4); bloom(.3, threshold=1.8)

@thing
def jukebox():
    music_room(8, '#2a3550'); wd = wood('walnut', '#3a1a0c', '#7a3f1e', .15); chrome = mat('chrome', '#d5d9de', .10, metal=1); W, D, S = 2.05, 1.5, 4.7
    def arch(r, z0=.35, n=40): return [(-r, z0)] + [(math.cos(a) * r, S + math.sin(a) * r) for a in (math.pi - math.pi * i / n for i in range(n + 1))] + [(r, z0)]
    def plate(r, y0, y1, m, z0=.35): p = arch(r, z0); n = len(p); return mesh('plate', [(x, y0, z) for x, z in p] + [(x, y1, z) for x, z in p], [tuple(range(n)), tuple(range(2 * n - 1, n - 1, -1))] + [(i, i + n, (i + 1) % n + n, (i + 1) % n) for i in range(n)], m, False)
    soft(plate(W * 1.12, -.6, 1.4, wd), .1); plate(W * .62, -.74, -.5, mat('inside', '#2a1408', .3, emit=0), 2.6)
    for r, c, k in ((W * .99, '#ff5a2a', 1.7), (W * .84, '#ffc23a', 1.6), (W * .70, '#46d07a', 1.3)): tube([V((x, -.70, z)) for x, z in arch(r, .7)], .125, mat('neon' + c, c, .3, emit=k))
    for r in (W * 1.07, W * .915, W * .77): tube([V((x, -.68, z)) for x, z in arch(r, .5)], .045, chrome)
    warm = mat('inner', '#ffb45a', .5, emit=1.6); plate(W * .58, -.66, -.62, warm, 4.0)
    for i in range(7): cylinder((-.72 + i * .24, -.86, 4.55), .42, .035, mat('record', '#0c0c10', .2), 'X'); cylinder((-.72 + i * .24, -.86, 4.55), .15, .04, mat('recordtag', '#c8322a', .5), 'X')
    o = cylinder((0, -.95, 5.55), .62, .04, bpy.data.materials['record']); cylinder((0, -.95, 5.58), .2, .03, bpy.data.materials['recordtag']); block((0, -.84, 3.72), (2.3, .3, .5), chrome, 0, .06); im = Image.new('RGB', (1400, 260), '#f3e7c6'); d = ImageDraw.Draw(im); R = random.Random(1); [(d.rectangle((12 + c * 230, 10 + r * 82, 230 + c * 230, 84 + r * 82), outline='#a02a22', width=5), [d.line((30 + c * 230, 30 + r * 82 + q * 26, 30 + c * 230 + R.randint(90, 170), 30 + r * 82 + q * 26), fill='#333', width=7) for q in (0, 1)]) for c in range(6) for r in range(3)]; sheet('titles', lambda u, v: (-1.08 + 2.16 * u, -1.0, 3.52 + .40 * v), 1, 1, picture('titles', im, .4), False)
    for i in range(12): block((-.99 + i * .18, -.98, 3.30), (.13, .22, .12), mat('key', '#efe2c0', .3) if i % 6 else mat('keyred', '#c8322a', .3), 0, .03)
    grille = mat('grille', '#b98a3a', .4, metal=1, emit=0); block((0, -.66, 1.68), (2.35, .1, 2.16), warm, 0, 0)
    for i in range(-6, 7): block((i * .19, -.76, 1.68), (.055, .08, 2.16), chrome, 0, .01)
    for i in range(5): a = math.pi / 2 + (i - 2) * .42; tube([V((0, -.84, .75)), V((math.cos(a) * 1.9, -.84, .75 + math.sin(a) * 1.9))], .05, bpy.data.materials['neon#ff5a2a'] if i % 2 == 0 else chrome)
    middle_ = Image.new('RGB', (1200, 240), '#1a0c08'); d = ImageDraw.Draw(middle_); middle(d, 600, 122, 'Moonglow 48', 170, '#ffd27a', 'Serif-BoldItalic'); m = picture('sign', middle_, .3); b = m.node_tree.nodes['Principled BSDF']; m.node_tree.links.new(m.node_tree.nodes['Image Texture'].outputs[0], b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value = 1.6; sheet('sign', lambda u, v: (-1.1 + 2.2 * u, -.80, 2.80 + .42 * v), 1, 1, m, False); block((0, .4, .18), (4.8, 2.2, .36), wd, 0, .08)
    camera_at((6.5, -24, 5.2), (0, 0, 3.55), 92, focus=(0, -.8, 4), stop=.13); bloom(.25)

@thing
def ammonite():
    table('#1c2230', .4); before = set(bpy.data.objects); turns, N_, K = 3.9, 620, 28; b = .14; v, f, shade = [], [], []; R0 = 2.6
    for i in range(N_ + 1):
        a = i / N_ * turns * 2 * math.pi; r = R0 * math.exp(-b * a); rib = 1 + .055 * max(0, math.sin(a * 13)) ** 1.0 * (1 if i > 6 else 0); w = r * .42 * rib
        for k in range(K): t = 2 * math.pi * k / K; q = r + math.cos(t) * w * .98; v.append((math.cos(a) * q, math.sin(a) * q, math.sin(t) * w * .72))
    for i in range(N_):
        for k in range(K): f.append((i * K + k, i * K + (k + 1) % K, (i + 1) * K + (k + 1) % K, (i + 1) * K + k))
    f.append(tuple(range(K))); m = mat('shell', '#a5562a', .22, noise=.6, nscale=.9, bump=.12); t = m.node_tree; bs = t.nodes['Principled BSDF']; bs.inputs['Coat Weight'].default_value = 1; bs.inputs['Thin Film Thickness'].default_value = 420; bs.inputs['Thin Film IOR'].default_value = 1.6; bs.inputs['Metallic'].default_value = .55; n, c = t.nodes.new('ShaderNodeTexNoise'), t.nodes.new('ShaderNodeValToRGB'); n.inputs['Scale'].default_value = .75; n.inputs['Detail'].default_value = 6; co = t.nodes.new('ShaderNodeTexCoord'); t.links.new(co.outputs['Object'], n.inputs['Vector']); e = c.color_ramp.elements; e[0].position = .32; e[0].color = hexc('#7a1d12'); e[1].position = .70; e[1].color = hexc('#2f8f5a'); [setattr(e.new(p), 'color', hexc(q)) for p, q in ((.43, '#d8641e'), (.52, '#e8b23a'), (.60, '#9fae3a'))]; t.links.new(n.outputs[0], c.inputs[0]); t.links.new(c.outputs[0], bs.inputs['Base Color'])
    mesh('ammonite', v, f, m); g = grouped(set(bpy.data.objects) - before, (math.radians(72), 0, math.radians(14)), (.1, .2, 3.22)); br = mat('brass', '#c9a35c', .22, metal=1); block((0, .3, .35), (3.6, 1.9, .5), mat('plinth', '#121317', .25), 0, .06)
    for x in (-.9, .9): tube([V((x, .6, .55)), V((x * 1.25, .75, 1.5)), V((x * 1.35, .1, 1.62)), V((x * 1.35, -.55, 1.75))], .07, br)
    lamp('AREA', (-6, -8, 8), (0, 0, 3.4), 700, '#fff4e4', 2.5, 5); lamp('AREA', (6, -7, 3), (0, 0, 3.4), 380, '#d8e6ff', 1.5, 5); camera_at((1.5, -19, 6.2), (0, 0, 2.95), 88, focus=(0, -.6, 3.2), stop=.4); bloom(.2, threshold=1.6)

@thing
def marsstone():
    table('#1a1e2a', .3); before = set(bpy.data.objects); bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=7, radius=1.9); o = bpy.context.object; from mathutils import noise
    for q in o.data.vertices:
        p = q.co.copy(); n = noise.fractal(p * .55 + V((3, 1, 7)), 1.0, 2.0, 5); pit = 0
        for s in (1.1, 1.9): c = noise.voronoi(p * s + V((5, 2, 9)))[0][0]; pit -= .20 / s * max(0, .55 - c) / .55
        q.co = p * (1 + .20 * n + pit); q.co.x *= 1.35; q.co.y *= .95
    for q in o.data.polygons: q.use_smooth = True
    crust = mat('crust', '#2a1d1a', .55, noise=.5, nscale=1.6, bump=.35); cut_ = mat('cutface', '#6e2f1e', .5, noise=.45, nscale=3.5, bump=.1); o.data.materials.append(crust); o.data.materials.append(cut_); k = bmesh.new(); k.from_mesh(o.data); no = V((.45, -.85, .30)).normalized(); r = bmesh.ops.bisect_plane(k, geom=k.verts[:] + k.edges[:] + k.faces[:], plane_co=no * 1.05, plane_no=no, clear_outer=True); h = bmesh.ops.holes_fill(k, edges=[e for e in r['geom_cut'] if isinstance(e, bmesh.types.BMEdge)])
    for q in h['faces']: q.material_index = 1; q.smooth = False
    k.to_mesh(o.data); k.free(); g = grouped(set(bpy.data.objects) - before, (0, 0, .15), (0, 0, 3.15)); br = mat('brass', '#c9a35c', .22, metal=1); turned((0, 0, 0), [(0, 0), (1.7, 0), (1.75, .1), (1.7, .35), (1.55, .45), (0, .45)], mat('plinth', '#121317', .2)); cylinder((0, 0, .9), .09, 1.2, br)
    for a in (.4, 2.5, 4.6): tube([V((0, 0, 1.3)), V((math.cos(a) * 1.0, math.sin(a) * .8, 1.45)), V((math.cos(a) * 1.5, math.sin(a) * 1.15, 2.0))], .06, br)
    tag = Image.new('RGB', (900, 260), '#d9b468'); d = ImageDraw.Draw(tag); middle(d, 450, 95, 'A PIECE OF MARS', 84, '#2a1a0c', wide=4); middle(d, 450, 190, 'found in the desert, 11.4 kg', 46, '#2a1a0c', 'Serif-Italic'); block((0, -2.6, .22), (2.7, .5, .44), mat('plinth', '#121317', .2), 0, .03); sheet('tag', lambda u, v: (-1.2 + 2.4 * u, -2.862, .06 + .34 * v if 0 else .04 + .37 * v), 1, 1, picture('marstag', tag, .3, metal=.8), False)
    lamp('AREA', (-5, -9, 8), (0, 0, 3), 900, '#fff4e4', 2, 5); lamp('AREA', (6, -3, 6), (0, 0, 3), 500, '#ffd9b0', 2, 5); camera_at((1.2, -17, 6.0), (0, 0, 2.6), 78, focus=(0, -1.4, 3), stop=.4); bloom(.2, threshold=1.6)

if __name__ == '__main__':
    folder = sys.argv[1]; os.makedirs(folder, exist_ok=True); every = {**collect.THINGS, **THINGS}
    for name in sys.argv[2:] or list(every): reset(); MATS.clear(); every[name](); finish(os.path.join(folder, name + '.png')); print('drew', name, flush=True)
