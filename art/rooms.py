"""Every home the player can live in, in the approved look. Run: python rooms.py <quality> <name...>"""
import sys, os; sys.path.insert(0, '.')
from kit import *
Q = float(sys.argv[1]); NAMES = sys.argv[2:]

def make(name):
    import kit
    reset(); kit.MATS.clear(); m = P(); R = random.Random(2); G = Geo()
    walls = dict(couch=('#6b6259', '#574f48'), room=('#655f5c', '#524d4b'), studio=('#5b6468', '#4a5256'), one_bedroom=('#5c626b', '#4a4f57'),
                 two_bedroom=('#66706b', '#525b57'), townhouse=('#6e6a62', '#575349'))[name]
    plas = mat('plas', walls[0], .9, noise=.05, nscale=1); plas2 = mat('plas2', walls[1], .9, noise=.05)
    flo = mat('flo', {'couch': '#75604d', 'room': '#6f5b49', 'studio': '#6a5647', 'townhouse': '#5b4636'}.get(name, '#6a5647'), .45, noise=.22, nscale=.9)
    base = mat('base', '#24262a', .7); duv = mat('duv', '#33557a', .95, noise=.06, nscale=3); lin = mat('lin', '#c9ccd1', .95, noise=.04, nscale=3)
    oak = mat('oak', '#8a6a4a', .5, noise=.18, nscale=3); walnut = mat('walnut', '#5a3f2c', .45, noise=.18, nscale=3); leather = mat('leather', '#3a4048', .55)
    tanl = mat('tanl', '#8b5c3a', .5, noise=.08, nscale=2); wool = mat('wool', '#6f6a62', .95, noise=.1, nscale=6); card = mat('card', '#a07f56', .9, noise=.08)
    rug = mat('rug', '#59616c', 1, noise=.18, nscale=9, bump=.4); rug2 = mat('rug2', '#2d4a6b', 1, noise=.12, nscale=9); rug3 = mat('rug3', '#7a4a3c', 1, noise=.15, nscale=9)
    scr = mat('scr', '#0b1622', .15, emit=.6); up = mat('up', '#5aa9f7', .5, emit=5); dn = mat('dn', '#f08a45', .5, emit=4); shade = mat('shade', '#e8dcc4', .8, emit=.7)
    marble = mat('marble', '#cfcdc8', .25, noise=.05); fire = mat('fire', '#ff9a45', .5, emit=6); green = mat('duvg', '#4c5f52', .95, noise=.06, nscale=3)

    def rb(mt, x0, y0, z0, x1, y1, z1, b=.05, seg=4):
        me = bpy.data.meshes.new('r'); vs = [(x, y, z) for z in (z0, z1) for x, y in ((x0, y0), (x1, y0), (x1, y1), (x0, y1))]
        me.from_pydata(vs, [], [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]); me.materials.append(mt)
        o = bpy.data.objects.new('r', me); bpy.context.scene.collection.objects.link(o)
        M = o.modifiers.new('b', 'BEVEL'); M.width = b; M.segments = seg
        for p in me.polygons: p.use_smooth = True
        o.modifiers.new('w', 'WEIGHTED_NORMAL'); return o
    lamps = []
    H = 2.9
    W, D, win = dict(couch=(4.5, 4.7, (1.5, 3.2, .9, 2.2)), room=(3.5, 3.9, (1.2, 2.4, 1.0, 2.15)), studio=(4.8, 5.0, (1.0, 3.2, .8, 2.3)),
                     one_bedroom=(5.8, 5.8, (.9, 4.7, .65, 2.5)), two_bedroom=(6.7, 6.5, (.8, 5.4, .45, 2.55)), townhouse=(7.6, 7.2, (.8, 6.0, .25, 2.75)))[name]

    # ---- the shell: floor, two walls, a window and the city outside
    G.box(base, -.18, 0, -.3, W, D + .18, 0, True)
    n = round(D / .2)
    for i in range(n):
        y = i * D / n; cuts = [0]; x = .6 + (i % 3) * .6
        while x < W - .3: cuts.append(x); x += 1.9
        cuts.append(W)
        for a0, a1 in zip(cuts, cuts[1:]): G.box(flo, a0 + .003, y + .004, 0, a1 - .003, y + D / n - .004, .02)
    a, b, c, d = win
    for y0, y1, z0, z1 in ((0, a, 0, H), (b, D + .18, 0, H), (a, b, 0, c), (a, b, d, H)): G.box(plas2, -.18, y0, z0, 0, y1, z1, True)
    G.box(plas, -.18, D, 0, W, D + .18, H, True); G.box(base, -.19, -.01, H, .01, D + .19, H + .03); G.box(base, -.19, D - .01, H, W + .01, D + .19, H + .03)
    G.box(m['trim'] if name in ('couch', 'room', 'townhouse') else base, 0, D - .02, .02, W, D, .12); G.box(m['trim'] if name in ('couch', 'room', 'townhouse') else base, 0, 0, .02, .02, D, .12)
    fr = m['framew'] if name in ('couch', 'room') else m['black']; parts = max(2, round((b - a) / 1.2))
    for i in range(parts + 1):
        y = min(b - .05, a + (b - a) * i / parts); G.box(fr, -.13, y, c, -.06, y + .05, d)
    for z in (c, d - .05) + ((((c + d) / 2),) if name in ('couch', 'room') else ()): G.box(fr, -.13, a, z, -.06, b, z + .05)
    G.box(oak, -.05, a - .05, c - .04, .12, b + .05, c)
    G.box(mat('dusk1', '#3f5f86', 1, emit=.55), -.24, a - .05, c - .05, -.23, b + .05, d + .05)
    low = .35 if name in ('couch', 'room') else 1
    y = a; i = 0
    while y < b - .05:
        h = R.uniform(.45, 1.6) * low * (d - c) / 1.85; bw = min(R.uniform(.16, .34), b - y)
        G.box(mat('bk%d' % (i % 4), ['#141c28', '#1a2534', '#202f42', '#17212e'][i % 4], 1), -.228 + .004 * (i % 3), y, c - .05, -.215 + .004 * (i % 3), y + bw, c + h)
        for k in range(9):
            if R.random() < .55 and bw > .1:
                yy = y + .03 + R.random() * (bw - .07); zz = c + .02 + R.random() * max(.02, h - .08); G.box(m['l1'], -.215 + .004 * (i % 3), yy, zz, -.212 + .004 * (i % 3), yy + .022, zz + .035)
        y += .215; i += 1

    # ---- furniture
    def floor_lamp(x, y):
        G.cyl(m['black'], x, y, .02, .05, .16); G.cyl(m['black'], x, y, .05, 1.55, .014); G.cyl(shade, x, y, 1.5, 1.82, .22, 28, .16); lamps.append((x, y, 1.95, 26)); lamps.append((x, y, 1.4, 16))
    def table_lamp(x, y, z):
        G.cyl(m['black'], x, y, z, z + .02, .08); G.cyl(m['black'], x, y, z + .02, z + .33, .01); G.cyl(shade, x, y, z + .31, z + .51, .13, 24, .09); lamps.append((x, y, z + .25, 7))
    def pendant(x, y, z=2.2, r=.2, e=16):
        G.cyl(m['black'], x, y, z + .2, H, .008); G.cyl(shade, x, y, z, z + .22, r, 28, r * .55); lamps.append((x, y, z - .1, e))
    def bed(x0, w, length, cover, head, frame=oak, pillows=2):
        x1 = x0 + w; y1 = D - .08; y0 = y1 - length
        rb(frame, x0 - .05, y0 - .05, .12, x1 + .05, y1, .32, .02); rb(head, x0 - .05, y1 - .08, .12, x1 + .05, y1 + .03, 1.05, .04); rb(lin, x0, y0, .3, x1, y1 - .08, .55, .08, 6)
        rb(cover, x0 - .06, y0 - .06, .36, x1 + .06, y1 - .72, .64, .09, 6); rb(lin, x0 - .055, y1 - .95, .6, x1 + .055, y1 - .68, .665, .03, 5)
        pw = (w - .15 * pillows) / pillows
        for k in range(pillows): x = x0 + .08 + k * (pw + .14); rb(lin, x, y1 - .6, .55, x + pw, y1 - .14, .76, .09, 8)
    def sofa(x0, y0, y1, mt, cushion, depth=.9):
        rb(mt, x0, y0, .14, x0 + depth, y1, .4, .05); rb(mt, x0, y0, .14, x0 + .25, y1, .82, .06, 6); rb(mt, x0, y0 - .15, .14, x0 + depth, y0 + .05, .6, .05); rb(mt, x0, y1 - .05, .14, x0 + depth, y1 + .15, .6, .05)
        k = max(2, round((y1 - y0) / 1.0)); s = (y1 - y0 - .1) / k
        for j in range(k): rb(mt, x0 + .25, y0 + .06 + j * s, .38, x0 + depth - .03, y0 + .04 + (j + 1) * s, .53, .06, 6)
        if cushion: rb(cushion, x0 + .27, y0 + .15, .53, x0 + .43, y0 + .6, .9, .07, 6)
    def table(x0, y0, x1, y1, h=.39, mt=oak):
        rb(mt, x0, y0, h - .05, x1, y1, h, .015)
        for x in (x0 + .05, x1 - .1):
            for y in (y0 + .05, y1 - .1): G.box(m['black'], x, y, .03, x + .04, y + .04, h - .05)
    def rug_(x0, y0, x1, y1, one, two): rb(one, x0, y0, .02, x1, y1, .04, .008); rb(two, x0 + .12, y0 + .12, .03, x1 - .12, y1 - .12, .043, .004); rb(one, x0 + .2, y0 + .2, .032, x1 - .2, y1 - .2, .046, .004)
    def desk(x0, w, mt=oak, deep=.8):
        rb(mt, x0, D - .05 - deep, .72, x0 + w, D - .05, .77, .01)
        for x in (x0 + .06, x0 + w - .12):
            for y in (D - deep, D - .14): G.box(m['black'], x, y, .02, x + .05, y + .05, .72)
    def line(x0, w, z, tall, col, pts, y):
        P2 = [(x0 + .05 + (w - .1) * i / (len(pts) - 1), z + p * tall) for i, p in enumerate(pts)]
        for (x1, z1), (x2, z2) in zip(P2, P2[1:]): G.quad(col, (x1, y, z1), (x2, y, z2), (x2, y, z2 + .018), (x1, y, z1 + .018))
    def monitor(x0, w, col, pts):
        y = D - .32; rb(m['black'], x0, y, .98, x0 + w, y + .04, 1.42, .012); G.quad(scr, (x0 + .02, y - .003, 1.0), (x0 + w - .02, y - .003, 1.0), (x0 + w - .02, y - .003, 1.4), (x0 + .02, y - .003, 1.4))
        G.box(m['black'], x0 + w / 2 - .03, y + .02, .77, x0 + w / 2 + .03, y + .05, 1.0); G.box(m['black'], x0 + w / 2 - .13, y - .06, .77, x0 + w / 2 + .13, y + .1, .785); line(x0, w, 1.04, .3, col, pts, y - .006)
    def laptop(x0, y0, z):
        rb(m['steel'], x0, y0 - .24, z, x0 + .36, y0, z + .015, .004); rb(m['black'], x0, y0 - .005, z + .01, x0 + .36, y0 + .01, z + .25, .005)
        G.quad(scr, (x0 + .012, y0 - .008, z + .025), (x0 + .348, y0 - .008, z + .025), (x0 + .348, y0 - .008, z + .24), (x0 + .012, y0 - .008, z + .24)); line(x0, .36, z + .06, .14, up, [.1, .3, .25, .5, .45, .8], y0 - .012)
    def office_chair(x, y):
        rb(leather, x - .275, y - .27, .46, x + .275, y + .26, .55, .04); rb(leather, x - .275, y - .36, .62, x + .275, y - .28, 1.12, .035); G.cyl(m['steel'], x, y, .08, .46, .03)
        for k in range(5):
            q = k * 2 * math.pi / 5; px, py = x + .3 * math.cos(q), y + .3 * math.sin(q)
            G.quad(m['black'], (x - .03 * math.sin(q), y + .03 * math.cos(q), .1), (px - .02 * math.sin(q), py + .02 * math.cos(q), .07), (px + .02 * math.sin(q), py - .02 * math.cos(q), .07), (x + .03 * math.sin(q), y - .03 * math.cos(q), .1)); G.cyl(m['black'], px, py, .02, .07, .03)
    def chair(x, y, back, mt=oak):   # back: 'y+' or 'y-' or 'x-'
        rb(mt, x - .21, y - .21, .43, x + .21, y + .21, .47, .015)
        for i in (-1, 1):
            for j in (-1, 1): G.box(mt, x + i * .18 - .018, y + j * .18 - .018, .02, x + i * .18 + .018, y + j * .18 + .018, .43)
        if back == 'y-': rb(mt, x - .21, y - .22, .47, x + .21, y - .18, .92, .015)
        elif back == 'y+': rb(mt, x - .21, y + .18, .47, x + .21, y + .22, .92, .015)
        else: rb(mt, x - .22, y - .21, .47, x - .18, y + .21, .92, .015)
    def picture(x0, x1, z0, z1, *blocks):
        rb(m['black'], x0, D - .04, z0, x1, D - .003, z1, .008); G.box(lin, x0 + .04, D - .045, z0 + .04, x1 - .04, D - .041, z1 - .04); w, h = x1 - x0, z1 - z0
        for k, (mt, a0, b0, a1, b1) in enumerate(blocks): G.box(mt, x0 + a0 * w, D - .048 - .002 * k, z0 + b0 * h, x0 + a1 * w, D - .0455 - .002 * k, z0 + b1 * h)
    def plant(x, y, s=1):
        G.cyl(m['concrete'], x, y, .02, .42 * s, .17 * s, 24, .21 * s)
        for k in range(46):
            q = R.uniform(0, 6.28); r = R.uniform(.18, .5) * s; h = R.uniform(.7, 1.35) * s; dx, dy = math.cos(q), math.sin(q); w = .055 * s
            p1 = (x + dx * r * .45, y + dy * r * .45, h * .85); p2 = (x + dx * r, y + dy * r, h * .95); nn = (-dy * w, dx * w)
            G.quad(m['leaf'] if k % 2 else m['leaf2'], (x, y, .4 * s), (p1[0] + nn[0], p1[1] + nn[1], p1[2]), p2, (p1[0] - nn[0], p1[1] - nn[1], p1[2]))
    def books(x0, y0, z, count):
        x = x0
        for i in range(count):
            t = R.uniform(.03, .05); G.box(m[R.choice(('navy', 'wine', 'trim', 'green', 'char', 'terra'))], x, y0, z, x + t, y0 + .17, z + R.uniform(.19, .27)); x += t + .003
        return x
    def shelf(x0, w, tall, mt=oak):
        G.box(mt, x0, D - .3, .02, x0 + .03, D, tall); G.box(mt, x0 + w - .03, D - .3, .02, x0 + w, D, tall); rows = round(tall / .38)
        for r in range(rows + 1):
            z = .05 + r * (tall - .08) / rows; G.box(mt, x0, D - .3, z, x0 + w, D, z + .025, True)
            if r < rows: books(x0 + .05, D - .25, z + .025, R.randint(4, int((w - .12) / .05)))
    def box_(x, y, s, z=.02): rb(card, x, y, z, x + s, y + s * .8, z + s * .7, .006); G.box(m['trim'], x + s * .45, y - .002, z + .01, x + s * .55, y + s * .8 + .002, z + s * .7 + .008)

    if name == 'couch':
        rug_(1.2, 1.0, 3.3, 3.1, rug3, wool); sofa(.35, 1.0, 3.1, wool, None)
        rb(duv, .55, 1.15, .5, 1.3, 2.4, .62, .05, 6); rb(lin, .62, 2.55, .53, 1.12, 3.0, .7, .08, 8)
        table(1.95, 1.45, 2.55, 2.6, .39, walnut); laptop(2.1, 1.95, .39); G.cyl(m['white'], 2.4, 2.35, .39, .48, .04)
        rb(m['navy'], 1.75, .3, .02, 2.45, .62, .34, .1, 6); rb(m['char'], 1.8, .42, .33, 2.4, .5, .37, .01)   # the bag with everything you own
        shelf(1.0, 1.1, 1.75, walnut); rb(m['black'], 2.5, D - .5, .02, 3.8, D - .08, .5, .01); rb(m['black'], 2.62, D - .2, .55, 3.68, D - .15, 1.15, .012); G.quad(scr, (2.65, D - .204, .58), (3.65, D - .204, .58), (3.65, D - .204, 1.12), (2.65, D - .204, 1.12))
        floor_lamp(.45, D - .45); plant(4.0, D - .8, .8)
    elif name == 'room':
        bed(2.3, .98, 1.95, green, walnut, walnut, 1); desk(.55, 1.15, oak, .6); laptop(.9, D - .3, .77); table_lamp(1.55, D - .22, .77); chair(1.12, D - .95, 'y-')
        rb(rug2, .9, 1.0, .02, 2.1, 2.3, .036, .006); box_(.25, .35, .5); box_(.3, .4, .38, .37); box_(.85, .3, .42)
        G.box(m['black'], .1, D - .5, 0, .13, D - .47, .01); picture(1.0, 1.55, 1.5, 2.1, (m['navy'], .2, .25, .8, .75)); pendant(1.6, 1.7, 2.15, .17, 22)
        rb(walnut, 1.86, D - .45, .02, 2.18, D - .08, .5, .012); G.cyl(m['white'], 2.02, D - .28, .5, .6, .035)
    elif name == 'studio':
        bed(3.05, 1.4, 2.05, duv, oak, oak, 2); desk(1.35, 1.35, oak, .65); laptop(1.65, D - .3, .77); table_lamp(2.52, D - .22, .77); office_chair(1.95, D - 1.15)
        rug_(1.1, .9, 2.9, 2.7, rug, rug2); sofa(.3, 1.05, 2.55, leather, duv, .8); table(1.55, 1.35, 2.1, 2.3)
        G.cyl(m['white'], 1.8, 1.6, .39, .48, .04); picture(3.2, 4.3, 1.35, 2.05, (rug2, .15, .2, .85, .8), (m['terra'], .5, .2, .8, .55)); floor_lamp(.42, D - .42); plant(.5, .5, .85)
        rb(oak, .75, D - .35, .02, 1.25, D - .02, .9, .01); books(.8, D - .25, .9, 7)
    elif name == 'one_bedroom':
        rb(oak, 1.0, D - .85, .72, 3.3, D - .05, .77, .01)
        for x in (1.06, 3.18):
            for y in (D - .8, D - .14): G.box(m['black'], x, y, .02, x + .05, y + .05, .72)
        rb(leather, 2.55, D - .75, .12, 3.1, D - .15, .7, .02); monitor(1.2, .78, up, [.1, .3, .22, .45, .4, .62, .55, .85]); monitor(2.03, .78, dn, [.8, .62, .7, .5, .55, .3, .38, .15])
        rb(m['steel'], 1.55, D - .68, .775, 2.05, D - .52, .79, .005); books(1.06, D - .25, .77, 4); table_lamp(3.12, D - .3, .77); office_chair(2.075, D - 1.38); lamps.append((2.0, D - .75, 1.25, 5, (.45, .7, 1), .2))
        picture(3.75, 5.15, 1.25, 2.15, (rug2, .18, .22, .82, .78), (m['terra'], .43, .22, .71, .55)); bed(3.65, 1.8, 2.27, duv, leather); rb(rug2, 3.57, D - 2.3, .62, 5.53, D - 1.8, .665, .02)
        rug_(1.0, .75, 3.5, 3.15, rug, rug2); sofa(.35, 1.0, 3.05, leather, duv); table(1.95, 1.4, 2.65, 2.7); rb(m['steel'], 2.1, 1.75, .395, 2.4, 2.1, .41, .005); G.box(m['wine'], 2.12, 2.3, .39, 2.4, 2.5, .42)
        floor_lamp(.45, D - .45); plant(.55, .5)
    elif name == 'two_bedroom':
        shelf(.75, 1.5, 2.1, walnut); desk(2.55, 1.9, walnut); monitor(2.75, .7, up, [.1, .3, .22, .45, .4, .62, .55, .85]); monitor(3.5, .7, dn, [.8, .62, .7, .5, .55, .3, .38, .15]); office_chair(3.5, D - 1.35); table_lamp(4.32, D - .25, .77)
        lamps.append((3.4, D - .75, 1.25, 5, (.45, .7, 1), .2)); picture(4.9, 6.3, 1.2, 2.1, (m['sage'], .1, .15, .55, .85), (rug2, .5, .3, .9, .7))
        rug_(1.0, .7, 3.9, 3.7, rug, rug2); sofa(.35, 1.0, 3.4, wool, duv); rb(m['terra'], .62, 2.7, .53, .8, 3.15, .9, .07, 6); table(2.0, 1.5, 2.8, 3.0, .39, walnut); G.box(m['navy'], 2.2, 2.4, .39, 2.5, 2.62, .43); G.cyl(m['white'], 2.55, 1.8, .39, .48, .04)
        table(4.55, 1.9, 5.65, 3.7, .75, walnut)
        for y in (2.3, 3.2): chair(4.3, y, 'x-', oak)
        chair(5.1, 4.0, 'y+', oak); chair(5.1, 1.6, 'y-', oak); G.cyl(m['white'], 5.1, 2.8, .75, .8, .16, 24, .2); pendant(5.1, 2.8, 1.75, .28, 20)
        rb(walnut, 4.95, D - .5, .02, 6.35, D - .06, .75, .015); G.cyl(m['terra'], 5.2, D - .28, .75, 1.0, .06, 20, .04); books(5.6, D - .3, .75, 8); floor_lamp(.42, D - .42); plant(.6, .5, 1.1)
    else:
        brick = m['redbrick']; rb(marble, 2.6, D - .4, .02, 4.6, D - .02, 1.25, .015); G.box(m['black'], 3.05, D - .41, .1, 4.15, D - .4, .85); rb(marble, 2.45, D - .48, 1.25, 4.75, D - .02, 1.34, .012)
        for k in range(9): x = 3.2 + k * .1; G.cyl(fire, x, D - .43, .14, .3 + R.random() * .3, .045, 10, .008)
        G.box(m['black'], 3.0, D - .5, .08, 4.2, D - .42, .14); lamps.append((3.6, D - .7, .4, 16, (1, .5, .2), .2)); picture(3.0, 4.2, 1.5, 2.45, (rug2, .08, .12, .92, .88), (m['l3'], .55, .55, .8, .8), (m['navy'], .08, .12, .92, .4))
        shelf(.85, 1.4, 2.3, walnut); desk(5.05, 2.1, walnut); monitor(5.25, .8, up, [.1, .3, .22, .45, .4, .62, .55, .85]); monitor(6.1, .8, up, [.3, .2, .42, .5, .47, .7, .66, .9]); office_chair(6.1, D - 1.4); table_lamp(7.0, D - .25, .77)
        rug_(1.1, .9, 4.6, 5.0, rug, rug2); sofa(.4, 1.2, 4.2, tanl, duv, .95); rb(tanl, 2.6, .95, .14, 4.2, 1.85, .42, .06, 6); rb(tanl, 2.6, .85, .14, 4.2, 1.1, .8, .06, 6); table(2.2, 2.4, 3.3, 3.9, .39, walnut); G.box(m['wine'], 2.5, 3.2, .39, 2.85, 3.45, .43); G.cyl(m['white'], 2.9, 2.8, .39, .5, .06)
        rb(m['white'], 5.5, 1.3, .02, 6.5, 3.9, .88, .012); rb(marble, 5.4, 1.2, .88, 6.6, 4.0, .94, .012)
        for y in (1.9, 2.6, 3.3): G.cyl(walnut, 5.1, y, .62, .67, .17); G.cyl(m['black'], 5.1, y, .02, .62, .025); G.cyl(m['black'], 5.1, y, .02, .04, .16)
        for y in (1.9, 3.3): pendant(6.0, y, 1.75, .17, 14)
        G.cyl(m['terra'], 6.05, 2.4, .94, 1.0, .14, 24, .2); floor_lamp(.45, D - .5); plant(.65, .5, 1.25); plant(7.1, 4.7, 1.0)
    G.build()
    light(sun=.8, sunc='#b9d2f5', elev=42, az=-30, sky='#5d7694', skys=.42, ang=25)
    def pt(x, y, z, e, c=(1, .68, .38), r=.08):
        l = bpy.data.lights.new('p', 'POINT'); l.energy = e; l.color = c; l.shadow_soft_size = r; o = bpy.data.objects.new('p', l); o.location = (x, y, z); bpy.context.scene.collection.objects.link(o)
    for item in lamps: pt(*item)
    s = max(W, D); camera((W / 2 - .05, D / 2 + .05, 1.21), {'townhouse': 11.4, 'two_bedroom': 10.1}.get(name, 8.9), int(1080 * Q), int(890 * Q), elev=33)
    render(os.path.abspath('home-' + name + '.png'), int(200 * Q) + 40, film=True, exposure={"couch": 1.45, "room": 1.5}.get(name, 1.25))
for n in NAMES: make(n)
