# The dealers as light buildings for the walk-around city, made like the ones in city.py: f(G, m, R) on a lot of 14.6 or 29.2 meters, the front toward -y.
# Each stands in city.T twice: dealer-<id> with the name of the shop, and dealer-<id>-own with an empty board, for a dealership of the player's.
import math, os
import bpy
import city
from kit import mat, tree, car
L, BK = city.L, city.BK
HERE = os.path.dirname(os.path.abspath(__file__)); INTER = os.path.join(HERE, 'fonts/SignLetters.ttf')

def looks(m):
    for name, args in dict(dglass=('#a9c0cf', .03, 0, 0, dict(alpha=.2, spec=1)), dfloor=('#cfc8bc', .2, 0, 0, {}), dsign=('#fff0d6', .4, 0, 2.2, {}), dneon=('#ff6a3a', .4, 0, 2.5, {}), dgold=('#d6ad5c', .25, 1, 0, {}), dlit=('#ffdcae', .5, 0, 3, {}), dteal=('#1f5a63', .6, 0, 0, dict(noise=.06)), dawn=('#1f3b30', .8, 0, 0, {}), dcream=('#d9d2c2', .7, 0, 0, dict(noise=.05)), dblue=('#1d2f55', .7, 0, 0, {}), dcase=('#2c3a52', .5, 0, 0, {}), dhull=('#e6e8ea', .2, 0, 0, {}), dred=('#a02a24', .3, 0, 0, {})).items(): c, r, me, e, k = args; m[name] = mat(name, c, r, me, e, **k)
    return m

def words(G, mt, text, x, y, z, size, wide=None):
    """A line of letters around x that look toward -y, made of flat pieces."""
    c = bpy.data.curves.new('w', 'FONT'); c.body = text; c.size = size; c.align_x = 'CENTER'; c.align_y = 'CENTER'; c.font = bpy.data.fonts.load(INTER, check_existing=True); c.space_character = 1.08; c.resolution_u = 3; o = bpy.data.objects.new('w', c); bpy.context.scene.collection.objects.link(o); e = o.evaluated_get(bpy.context.evaluated_depsgraph_get()); me = e.to_mesh(); me.calc_loop_triangles()
    xs = [v.co.x for v in me.vertices]; k = min(1, wide / (max(xs) - min(xs))) if wide else 1
    for t in me.loop_triangles: a, b, d = ((x + me.vertices[i].co.x * k, y, z + me.vertices[i].co.y * k) for i in t.vertices); G.quad(mt, a, b, d, d)
    e.to_mesh_clear(); bpy.data.objects.remove(o)

PANES = True  # The walk sets this to False: a bar in place of each pane, so that one sees what stands behind it and still cannot walk through.
def pane(G, m, a, b, c, d):
    if PANES: return G.quad(m['dglass'], a, b, c, d)
    low = a[2] + .95
    for z0, z1 in ((low, low + .05),): G.quad(m['frame'], (*a[:2], z0), (*b[:2], z0), (*b[:2], z1), (*a[:2], z1))

def glass(G, m, x0, x1, y, z0, z1, posts, bar=None):
    pane(G, m, (x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1))
    for k in range(posts + 1): x = x0 + (x1 - x0) * k / posts; G.box(m['frame'], x - .04, y - .06, z0, x + .04, y + .06, z1)
    for z in (z0, z1, *([bar] if bar else [])): G.box(m['frame'], x0, y - .05, z - .04, x1, y + .05, z + .04)
def side_glass(G, m, x, y0, y1, z0, z1, posts):
    pane(G, m, *(((x, y0, z0), (x, y1, z0), (x, y1, z1), (x, y0, z1)) if x > city.L / 2 else ((x, y1, z0), (x, y0, z0), (x, y0, z1), (x, y1, z1))))
    for k in range(posts + 1): y = y0 + (y1 - y0) * k / posts; G.box(m['frame'], x - .06, y - .04, z0, x + .06, y + .04, z1)
def front_wall(G, mt, x0, x1, y0, y1, z0, z1, holes):
    """A wall along x with openings: from, to, bottom, top."""
    us = sorted({x0, x1, *(h[0] for h in holes), *(h[1] for h in holes)})
    for a, b in zip(us, us[1:]):
        z = z0
        for h in sorted((h for h in holes if h[0] <= a and b <= h[1]), key=lambda h: h[2]):
            if h[2] > z: G.box(mt, a, y0, z, b, y1, h[2], True)
            z = h[3]
        if z < z1: G.box(mt, a, y0, z, b, y1, z1, True)
def bike(G, m, x, y, body):
    """A small motorcycle to stand in a window."""
    for a in (-.72, .72):
        for k in range(10):
            p, q = (2 * math.pi * i / 10 for i in (k, k + 1)); f = lambda t, r, s: (x + a + math.cos(t) * r, y + s, .53 + math.sin(t) * r); G.quad(m['black'], f(p, .32, -.06), f(q, .32, -.06), f(q, .32, .06), f(p, .32, .06)); [G.quad(m['black'], *(f(t, r, s) for t, r in ((p, .32), (q, .32), (q, .20), (p, .20))[::(1 if s < 0 else -1)])) for s in (-.06, .06)]
    G.box(m['steel'], x - .25, y - .14, .45, x + .25, y + .14, .82); G.box(body, x - .1, y - .13, .85, x + .42, y + .13, 1.1); G.box(m['black'], x - .7, y - .12, .85, x - .1, y + .12, .97); G.box(m['steel'], x + .5, y - .36, 1.2, x + .56, y + .36, 1.25); G.box(m['steel'], x + .53, y - .05, .5, x + .62, y + .05, 1.25); G.box(m['l1'], x + .62, y - .08, .95, x + .7, y + .08, 1.12)
def plants(G, m, x, y): G.box(m['black'], x - .4, y - .4, .2, x + .4, y + .4, .75); G.cyl(m['leaf'], x, y, .75, 1.5, .5, 10, .42)

def cardealer(own):
    def f(G, m, R):
        looks(m); city.base(G, m, BK, L, 'asphalt'); x0, x1, y0, y1, h = 1.6, BK - 1.6, 5.2, L - .9, 5.0
        G.box(m['dfloor'], x0 - .4, y0 - .4, .2, x1 + .4, y1, .32); G.box(m['wood'], x0, y1 - .3, .3, x1, y1, h); G.box(m['dlit'], x0 + 3, y1 - .4, 3.3, x1 - 3, y1 - .3, 3.4); glass(G, m, x0, x1, y0, .32, h, 9); side_glass(G, m, x0, y0, y1, .32, h, 3); side_glass(G, m, x1, y0, y1, .32, h, 3)
        G.box(m['white'], x0 - 1, y0 - 2.6, h, x1 + 1, y1 + .4, h + .55, True)
        for x in range(5): a = x0 + 2.6 + x * (x1 - x0 - 5.2) / 4; G.box(m['dlit'], a - .05, y0 + .4, h - .06, a + .05, y1 - .6, h - .01, True)
        for x in (x0 + 5, (x0 + x1) / 2, x1 - 5) if PANES else (): G.cyl(m['white'], x, 9.4, .3, .45, 2.6, 24); car(G, m, x, 9.4, 'x', R.randrange(6))
        for x in (x0, x1): G.cyl(m['frame'], x, y0 - 2.2, .2, h, .1, 8)
        for x, a in ((5.2, 'x'), (12.2, 'x'), (22.6, 'x')): car(G, m, x, 2.0, a, R.randrange(6))
        G.box(m['frame'], BK / 2 - 8, y0 - 2.5, h + .55, BK / 2 + 8, y0 - 2.4, h + 1.75) if own else words(G, m['dsign'], 'FAIRMANTLE MOTORS', BK / 2, y0 - 2.5, h + 1.15, 1.25, 16)
        G.box(m['steel'], BK - 9, L - 5, h + .55, BK - 6, L - 2.6, h + 1.7)
    return f

def bikedealer(own):
    def f(G, m, R):
        looks(m); city.base(G, m, L, L); x0, x1, y0, y1, h = .8, L - .8, 3.6, L - .9, 8.2; mid = L / 2; wins = [(x0 + .9 + k * 2.95, x0 + 2.95 + k * 2.95, 5.7, 7.2) for k in range(4)]; low = [(x0 + .6, mid - 1.5, .5, 3.9), (mid - .9, mid + .9, .2, 3.4), (mid + 1.5, x1 - .6, .5, 3.9)]
        front_wall(G, m['redbrick'], x0, x1, y0, y0 + .35, .2, h, wins + low); G.box(m['redbrick'], x0, y0 + .35, .2, x0 + .3, y1, h); G.box(m['redbrick'], x1 - .3, y0 + .35, .2, x1, y1, h); G.box(m['redbrick'], x0 + .3, y1 - .3, .2, x1 - .3, y1, h); G.box(m['dfloor'], x0, y0 + .35, .2, x1, y1, .22); G.box(m['wood'], x0 + .3, y1 - .5, .2, x1 - .3, y1 - .3, 4.2); G.flat(m['dlit'], x0 + 2, y0 + 1, x0 + 2.01, y1, 4.1)
        G.box(m['white'], x0 + .3, y0 + .35, 4.25, x1 - .3, y1 - .3, 4.4, True); G.box(m['dlit'], x0 + 1, y0 + 2.6, 4.12, x1 - 1, y0 + 2.75, 4.24, True); G.box(m['dlit'], x0 + 1, y0 + 6, 4.12, x1 - 1, y0 + 6.15, 4.24, True)
        for a, b, c, d in wins: glass(G, m, a, b, y0 + .2, c, d, 3, (c + d) / 2); G.box(m['l2'], a, y0 + .9, c, b, y0 + 1, d)
        for (a, b, c, d), n in zip(low, (3, 2, 3)): glass(G, m, a, b, y0 + .2, c, d, n)
        G.box(m['lime'], x0 - .15, y0 - .2, h, x1 + .15, y1 + .1, h + .4, True); G.box(m['bitumen'], x0 + .4, y0 + .4, h + .4, x1 - .4, y1 - .4, h + .42); G.box(m['dark'], x0 - .1, y0 - .2, 4.2, x1 + .1, y0, 5.3, True)
        if not own: words(G, m['dneon'], 'KICKSTAND ROW', mid, y0 - .22, 4.75, .8, 9)
        [bike(G, m, x, y, m[c]) for x, y, c in ((3.4, 5.6, 'wine'), (11.2, 5.6, 'dteal'), (4.2, 8.6, 'black'), (10.4, 8.6, 'yellow'))]
        [bike(G, m, x, 1.9, m[c]) for x, c in ((2.8, 'dteal'), (11.6, 'wine'))]; G.box(m['steel'], x1 - 4, y1 - 3.6, h + .4, x1 - 2, y1 - 1.6, h + 1.5)
    return f

def hull(G, m, x, y, long, mt, z=1.0):
    """A motorboat on a stand, its bow toward -y."""
    R0 = [(0, 1.0, .0), (.55, 1.0, .0), (.8, .72, .12), (1, .03, .38)]; w = long * .16; pts = [[(x + s * w * a, y + long / 2 - t * long, z + 1.05 + c * .6), (x + s * w * a * .62, y + long / 2 - t * long * .95, z + .35 + c)] for s in (-1, 1) for t, a, c in R0]
    for j, s in ((0, -1), (4, 1)):
        for k in range(3):
            (a, b), (c, d) = pts[j + k], pts[j + k + 1]; keel, keel2 = (x, b[1], b[2] - .3), (x, d[1], d[2] - .2)
            for q, look in (((b, d, c, a), mt), ((keel, keel2, d, b), m['dhull'])): G.quad(look, *(q if s > 0 else q[::-1]))
    for k in range(3): G.quad(m['dhull'], pts[k][0], pts[k + 1][0], pts[4 + k + 1][0], pts[4 + k][0])
    a, b = pts[0], pts[4]; G.quad(mt, a[1], b[1], b[0], a[0]); top = z + 1.05; G.box(m['white'], x - w * .55, y - long * .08, top, x + w * .55, y + long * .24, top + .5); G.quad(m['gd'], (x - w * .5, y - long * .14, top + .1), (x + w * .5, y - long * .14, top + .1), (x + w * .45, y - long * .05, top + 1.0), (x - w * .45, y - long * .05, top + 1.0)); [G.box(m['steel'], x - w * .6, y + q, .2, x + w * .6, y + q + .15, z + .25) for q in (-long * .2, long * .25)]
def boatdealer(own):
    def f(G, m, R):
        looks(m); city.base(G, m, BK, L); x0, x1, y0, y1, h = 11.6, BK - 1.2, 4.6, L - 1.2, 3.9; G.box(m['deck'], .8, 1.2, .2, BK - .8, L - .6, .36)
        G.box(m['wood'], x0, y1 - .25, .36, x1, y1, h); glass(G, m, x0, x1, y0, .4, h, 7); side_glass(G, m, x0, y0, y1, .4, h, 3); side_glass(G, m, x1, y0, y1, .4, h, 3); G.box(m['dlit'], x0 + 1, y0 + 3, h - .1, x1 - 1, y0 + 3.15, h - .02, True)
        a, b, c, d, z, t = x0 - 1.1, y0 - 1.3, x1 + 1, y1 + .6, h, 2.5; e, g = (a + 5, (b + d) / 2, z + t), (c - 5, (b + d) / 2, z + t); G.box(m['white'], a, b, z, c, d, z + .2, True); z += .2; r = m['dteal']; e, g = (e[0], e[1], e[2] + .2), (g[0], g[1], g[2] + .2); G.quad(r, (a, b, z), (c, b, z), g, e); G.quad(r, (c, d, z), (a, d, z), e, g); G.quad(r, (c, b, z), (c, d, z), g, g); G.quad(r, (a, d, z), (a, b, z), e, e)
        mid = (x0 + x1) / 2; G.box(m['white'], mid - 5.4, b - .05, h - .75, mid + 5.4, b + .05, h + .25, True)
        if not own: words(G, m['dblue'], 'LONGPIER YACHTS', mid, b - .07, h - .25, .72, 9.6)
        hull(G, m, mid - 3.6, 9.2, 5.6, m['dred'], .5); hull(G, m, mid + 3.8, 9.2, 5.2, m['dteal'], .5); hull(G, m, 5.6, 7.4, 9.6, m['navy'], .9)
        for x in (1.3, 10.4, BK - 1.3): G.cyl(m['wood'], x, 1.6, .2, 1.5, .16, 8); G.box(m['l1'], x - .14, 1.46, 1.5, x + .14, 1.74, 1.8)
    return f

def plane(G, m, x, y, z, s, mt):
    """A small propeller plane, its nose toward -y."""
    T = [(-3.4, .12, 0), (-3.0, .42, 0), (-1.6, .62, .05), (.6, .62, .1), (2.6, .3, .25), (4.2, .10, .4)]; n = 10; P = lambda k, i: (x + math.cos(2 * math.pi * i / n) * T[k][1] * s, y + T[k][0] * s, z + (T[k][2] + math.sin(2 * math.pi * i / n) * T[k][1] * 1.1) * s)
    for k in range(5):
        for i in range(n): G.quad(m['gd'] if k == 2 and i in (1, 2, 3) else mt if i in (0, 9, 5, 4) else m['dhull'], P(k, i + 1), P(k, i), P(k + 1, i), P(k + 1, i + 1))
    B = lambda look, a, b, c, d, e, g: G.box(look, x + a * s, y + b * s, z + c * s, x + d * s, y + e * s, z + g * s, True)
    B(m['dhull'], -5.2, -1.3, .62, 5.2, .1, .74); B(mt, -5.2, -1.3, .60, -4.4, .1, .76); B(mt, 4.4, -1.3, .60, 5.2, .1, .76); B(m['dhull'], -1.7, 3.5, .5, 1.7, 4.3, .58); B(mt, -.05, 3.3, .5, .05, 4.3, 1.9); B(m['black'], -1.1, -3.5, -.06, 1.1, -3.42, .06)
    for a, b in ((-1, .2), (1, .2), (0, -2.6)): B(m['steel'], a - .05, b - .05, -1.0, a + .05, b + .05, -.4); B(m['black'], a - .1, b - .24, -1.25, a + .1, b + .24, -.8)
def aircraftdealer(own):
    def f(G, m, R):
        looks(m); city.base(G, m, BK, BK, 'asphalt'); c, y0, y1, a, h, n = BK / 2, 11.5, BK - 1.2, BK / 2 - 1.8, 9.4, 28; P = lambda i, k=0: (c + math.cos(math.pi * i / n) * (a + k), .2 + abs(math.sin(math.pi * i / n)) ** .8 * (h + k))
        for i in range(n):
            (x, z), (u, w), (x_, z_), (u_, w_) = P(i), P(i + 1), P(i, .35), P(i + 1, .35)
            G.quad(m['metalw'], (x_, y0, z_), (x_, y1, z_), (u_, y1, w_), (u_, y0, w_)); G.quad(m['white'], (u, y0, w), (u, y1, w), (x, y1, z), (x, y0, z)); G.quad(m['frame'], (x, y0, z), (x_, y0, z_), (u_, y0, w_), (u, y0, w))
            G.quad(m['white'], (x, y1 - .3, .2), (x, y1 - .3, z), (u, y1 - .3, w), (u, y1 - .3, .2)); G.quad(m['metalw'], (x_, y1, .2), (u_, y1, .2), (u_, y1, w_), (x_, y1, z_))
            if 3 < i < n - 4:
                for q in range(4): y = y0 + 1.5 + q * 4; k = .06; (p, r), (s, t) = P(i, -k), P(i + 1, -k); G.quad(m['dlit'], (s, y, t), (s, y + .12, t), (p, y + .12, r), (p, y, r))
        G.box(m['dfloor'], c - a, y0, .2, c + a, y1 - .3, .23)
        for x in (c - 5, c + 5): G.box(m['frame'], x - .1, y0 + .3, h, x + .1, y0 + .5, h + 1.2)
        G.box(m['frame'], c - 7.4, y0 - .1, h + .75, c + 7.4, y0 + .3, h + 2.35, True)
        if not own: words(G, m['dsign'], 'CLOUDBARN AIRCRAFT', c, y0 - .13, h + 1.55, 1.05, 13.6)
        plane(G, m, c - 4.6, 20.4, 1.75, .95, m['navy']); plane(G, m, c + 6.6, 22.5, 1.55, .72, m['dred']); plane(G, m, c + 5.4, 6.0, 1.7, .9, m['dteal'])
        for q in range(6): G.box(m['yellow'], c - 5.6 + .0, .8 + q * 1.8, .22, c - 5.4, 1.9 + q * 1.8, .235)
        G.box(m['white'], 1.2, 1.4, .2, 1.4, 6, 1.0)
    return f

def jeweler(own):
    def f(G, m, R):
        looks(m); city.base(G, m, L, L); x0, x1, y0, y1, h, mid = .8, L - .8, 3.0, L - .9, 8.8, L / 2; w = m['dcream']; low = [(x0 + .7, mid - 1.9, 1.0, 3.6), (mid - 1.1, mid + 1.1, .25, 3.8), (mid + 1.9, x1 - .7, 1.0, 3.6)]; up = [(q - .85, q + .85, 5.6, 7.9) for q in (x0 + 2.4, mid, x1 - 2.4)]
        front_wall(G, w, x0, x1, y0, y0 + .4, .2, h, low + up); G.box(w, x0, y0 + .4, .2, x0 + .3, y1, h); G.box(w, x1 - .3, y0 + .4, .2, x1, y1, h); G.box(w, x0 + .3, y1 - .3, .2, x1 - .3, y1, h); G.box(w, x0 - .12, y0 - .15, 4.5, x1 + .12, y0, 4.85, True); G.box(w, x0 - .35, y0 - .35, h, x1 + .35, y1 + .2, h + .45, True); G.box(m['bitumen'], x0 + .3, y0 + .3, h + .45, x1 - .3, y1 - .3, h + .47)
        for q in (x0, mid - 1.65, mid + 1.35, x1 - .3): G.box(w, q, y0 - .1, .2, q + .3, y0, 4.5)
        for a, b, c, d in up: glass(G, m, a, b, y0 + .2, c, d, 2, c + 1.5); G.box(m['l2'], a, y0 + .9, c, b, y0 + 1, d); G.box(w, a - .12, y0 - .1, c - .2, b + .12, y0, c - .03, True)
        for k, (a, b, c, d) in enumerate(low):
            if k == 1: glass(G, m, a, b, y0 + .3, c, d, 2); [G.box(m['dgold'], mid + s * .12 - .025, y0 + .18, 1.0, mid + s * .12 + .025, y0 + .24, 2.4) for s in (-1, 1)]; G.box(m['wine'], a + .1, 1.0, .22, b - .1, y0 + .2, .24); continue
            glass(G, m, a, b, y0 + .2, c, d, 1); G.box(m['wood'], a, y0 + 1.5, .2, b, y0 + 1.6, 4.0); G.box(w, a, y0 + .4, .9, b, y0 + 1.5, 1.0); G.box(m['dlit'], a, y0 + 1.42, 3.5, b, y0 + 1.5, 3.6)
            for q in range(4): x = a + .45 + q * (b - a - .9) / 3; t = (.45, .8, .6, .95)[q]; G.box(m['dcase'], x - .16, y0 + .75, 1.0, x + .16, y0 + 1.05, 1.0 + t); G.box(m['dgold'], x - .09, y0 + .7, .86 + t, x + .09, y0 + .75, .98 + t)
            s = m['dawn']; G.quad(s, (a - .2, y0 - 1.1, 3.55), (b + .2, y0 - 1.1, 3.55), (b + .2, y0, 4.3), (a - .2, y0, 4.3)); G.quad(s, (a - .2, y0, 4.28), (b + .2, y0, 4.28), (b + .2, y0 - 1.1, 3.53), (a - .2, y0 - 1.1, 3.53)); G.box(s, a - .2, y0 - 1.12, 3.3, b + .2, y0 - 1.09, 3.55, True)
        G.box(m['dfloor'], x0, y0 + .4, .2, x1, y1, .22); G.box(m['white'], x0 + .3, y0 + .4, 4.1, x1 - .3, y1 - .3, 4.2, True); G.box(m['l2'], x0 + .3, y0 + 4, .2, x1 - .3, y0 + 4.1, 4.1)
        if not own: words(G, m['dgold'], 'TALLOWMERE', mid, y0 - .02, 5.17, .62, 6)
        plants(G, m, mid - 1.8, 2.3); plants(G, m, mid + 1.8, 2.3)
    return f

def auctionhouse(own):
    def f(G, m, R):
        looks(m); city.base(G, m, BK, L); w = m['dcream']; c = BK / 2; x0, x1, y0, y1, h = 1.6, BK - 1.6, 5.4, L - .8, 8.2
        for k in range(6): G.box(w, c - 8.6 - (5 - k) * .1, 1.0 + k * .38, .2 + k * .17, c + 8.6 + (5 - k) * .1, y0 + .2, .37 + k * .17)
        g = 1.22; up = [(c - 1.4, c + 1.4, g, 6.4), (c - 6.2, c - 4.2, g + .9, 5.8), (c + 4.2, c + 6.2, g + .9, 5.8)]; front_wall(G, w, x0, x1, y0, y0 + .4, .2, h, up); G.box(w, x0, y0 + .4, .2, x0 + .3, y1, h); G.box(w, x1 - .3, y0 + .4, .2, x1, y1, h); G.box(w, x0 + .3, y1 - .3, .2, x1 - .3, y1, h); G.box(w, x0 - .3, y0 - .3, h, x1 + .3, y1 + .2, h + .5, True); G.box(m['bitumen'], x0 + .4, y0 + .4, h + .5, x1 - .4, y1 - .4, h + .52)
        for a, b, p, q in up: glass(G, m, a, b, y0 + .2, p, q, 4 if b - a > 2.5 else 2, p + 2.4); G.box(m['l2'], a, y0 + 1.6, p, b, y0 + 1.7, q)
        for x in (-7.2, -4.9, -2.6, 2.6, 4.9, 7.2): G.box(w, c + x - .55, 2.75, g, c + x + .55, 3.85, g + .25); G.cyl(w, c + x, 3.3, g + .25, 7.6, .44, 14, .37); G.box(w, c + x - .55, 2.75, 7.6, c + x + .55, 3.85, 7.9)
        G.box(w, c - 8.3, 2.55, 7.9, c + 8.3, y0 + .4, 9.0, True); z, t, a, b, y, yb = 9.0, 11.5, c - 8.8, c + 8.8, 2.35, y1; G.box(w, a, y, z, b, y0 + .6, z + .25, True); z += .25; G.quad(w, (a + .3, y + .25, z), (b - .3, y + .25, z), (c, y + .25, t), (c, y + .25, t))
        for u, v in (((a, z), (c, t)), ((c, t), (b, z))): G.quad(m['slate'], (u[0], y, u[1] + .2), (v[0], y, v[1] + .2), (v[0], yb, v[1] + .2), (u[0], yb, u[1] + .2)); G.quad(w, (u[0], y, u[1]), (v[0], y, v[1]), (v[0], y, v[1] + .2), (u[0], y, u[1] + .2)); G.quad(w, (u[0], y + .25, u[1]), (v[0], y + .25, v[1]), (v[0], y, v[1]), (u[0], y, u[1]))
        G.quad(w, (b, yb, z), (a, yb, z), (c, yb, t + .2), (c, yb, t + .2))
        for k in range(16): p, q = 2 * math.pi * k / 16, 2 * math.pi * (k + 1) / 16; F = lambda s, r: (c + math.cos(s) * r, y + .22, 10.05 + math.sin(s) * r); G.quad(m['dgold'], F(p, .52), F(q, .52), F(q, .62), F(p, .62))
        if not own: words(G, m['dgold'], "PEMBERWICK'S", c, 2.53, 8.42, .82, 8.5)
        for x, look in ((x0 + 2, 'dblue'), (x1 - 2, 'wine')): G.box(m[look], x - .75, y0 - .12, 2.6, x + .75, y0 - .06, 7.0, True); G.box(m['dgold'], x - .8, y0 - .14, 7.0, x + .8, y0 - .04, 7.08); G.box(m['dgold'], x - .4, y0 - .13, 5.0, x + .4, y0 - .12, 5.8); G.box(m['dsign'], x - .45, y0 - .13, 3.9, x + .45, y0 - .12, 4.0); G.box(m['dsign'], x - .45, y0 - .13, 3.5, x + .45, y0 - .12, 3.6)
        for x in (3.2, BK - 3.2): plants(G, m, x, 3.6); G.cyl(m['frame'], x + (1.4 if x < c else -1.4), 1.6, .2, 3.4, .06, 8); G.cyl(m['l1'], x + (1.4 if x < c else -1.4), 1.6, 3.4, 3.8, .2, 10)
    return f

PLACES = dict(cardealer=(BK, L, 7, cardealer), bikedealer=(L, L, 10, bikedealer), boatdealer=(BK, L, 7, boatdealer), aircraftdealer=(BK, BK, 13, aircraftdealer), jeweler=(L, L, 10, jeweler), auctionhouse=(BK, L, 12, auctionhouse))
for k, (w, d, h, f) in PLACES.items(): city.add('dealer-' + k, w, d, h, f(False)); city.add('dealer-' + k + '-own', w, d, h, f(True))
