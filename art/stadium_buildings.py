# The stadiums of a player's own team on the city map, and the landmark of a player's own district. Each fills a whole block.
# No letters here: the game puts the name on the gates that gates() builds.
# Usage: real.py stadium_buildings <folder> <part> <parts> [names...]   (TURNS, SMALL, SAMPLES and LAYER as in city.py)
import math, os, random, sys, time
from mathutils import Vector as V
import kit, city
from kit import *
from city import BK, add, base, T
import casino_buildings as cb
from casino_buildings import more, ring, canopy, doors, circle, rim, plaza
C = BK / 2
def oval(rx, ry, k, n, p=2.7):
    """One point of an outline, rounder than a rectangle and squarer than an ellipse."""
    a = 2 * math.pi * k / n; c, s = math.cos(a), math.sin(a); return C + rx * math.copysign(abs(c) ** (2 / p), c), C + ry * math.copysign(abs(s) ** (2 / p), s)
def band(G, mt, a, b, n=72, p=2.7, keep=lambda k: True):
    """A surface between two outlines. Each has half a length, half a width and a height."""
    for k in range(n):
        if not keep(k): continue
        q = [(*oval(r[0], r[1], i, n, p), r[2]) for r, i in ((a, k), (a, k + 1), (b, k + 1), (b, k))]; G.quad(mt, *q)
def colors(m):
    more(m)
    for n, c in dict(turf='#4c9a3f', turfl='#5fb04c', clay='#b5714a', seata='#3d6fb4', seatb='#8fb2dd', seatc='#e6e9ee', wood2='#c98f4e', steelw='#dfe4e9').items(): m[n] = mat(n, c, .85, noise=.06)
    m['flood'] = mat('flood', '#fff6e0', .4, emit=.9); kit.LIGHTS['flood'] = 9.0; kit.GLOW['flood'] = '#eaf1ff'; m['dome'] = mat('dome', '#e9edf0', .35, metal=.35); return m
def gates(G, m, wall, h=3.3, half=5.6, deep=1.7, at=.9):
    """A gate in the middle of each side, with room for the name on top."""
    tops = []
    for turn in range(4):
        def w(x, y):
            for _ in range(turn): x, y = BK - y, x
            return x, y
        def box(mt, x0, y0, z0, x1, y1, z1): (a, b), (c, d) = w(x0, y0), w(x1, y1); G.box(mt, min(a, c), min(b, d), z0, max(a, c), max(b, d), z1, True)
        box(wall, C - half, at, h - .9, C + half, at + deep, h); box(m['neony'], C - half, at - .07, h - .98, C + half, at, h - .9)
        for k in range(5): x = C - half + .25 + k * (2 * half - .5) / 4; box(wall, x - .25, at, .2, x + .25, at + deep, h - .9)
        for k in range(4): x = C - half + .5 + k * (2 * half - .5) / 4; box(m['l1'], x + .1, at + deep - .1, .3, x + 1.9, at + deep, h - 1.2)
        a, b, n = w(C - half, at), w(C + half, at), ((0, -1), (1, 0), (0, 1), (-1, 0))[turn]; tops.append((V((*a, h)), V((*b, h)), V((*n, 0))))
    TOPS[:] = tops
def stands(G, m, R, rows, n=72, p=2.7, keep=lambda k: True):
    """Steps full of people. Rows are half a length, half a width, a height, the rise and the depth of a step, and how many."""
    fans = ['seata', 'seata', 'seatb', 'seatc', 'carpet', 'neony']
    for rx, ry, z, up, run, many in rows:
        for r in range(many):
            a = (rx + r * run, ry + r * run, z + r * up); b = (rx + (r + 1) * run, ry + (r + 1) * run, a[2]); c = (b[0], b[1], a[2] + up)
            for k in range(n):
                if not keep(k): continue
                aisle = k % 9 == 0; G.quad(m['concrete' if aisle else R.choice(fans[:4])], *[(*oval(q[0], q[1], i, n, p), q[2]) for q, i in ((a, k), (a, k + 1), (b, k + 1), (b, k))])
                G.quad(m['concrete'], *[(*oval(q[0], q[1], i, n, p), q[2]) for q, i in ((b, k), (b, k + 1), (c, k + 1), (c, k))])
                if not aisle and R.random() < .7:
                    x, y = oval(a[0] + run * .5, a[1] + run * .5, k + R.random(), n, p); s = .13; G.box(m[R.choice(fans)], x - s, y - s, a[2], x + s, y + s, a[2] + .34)
def towers(G, m, spots, h):
    for x, y in spots:
        G.cyl(m['steelw'], x, y, .2, h, .2, 10, .14); u = V((C - x, C - y, 0)).normalized(); s = V((-u.y, u.x, 0)); c = V((x, y, h + .8))
        for a in (-1, 0, 1): q = c + s * a * .75; G.box(m['flood'], q.x - .34, q.y - .34, q.z - .75, q.x + .34, q.y + .34, q.z + .75, True)
def stadium(G, m, R):
    # A bowl for football and soccer: fins with light behind them, two tiers, and a white roof that leaves the field open.
    colors(m); plaza(G, m); n = 72; G.box(m['turf'], C - 8.6, C - 6.3, .2, C + 8.6, C + 6.3, .5)
    for k in range(6): G.flat(m['turfl'], C - 8.1 + k * 2.7, C - 5.3, C - 6.75 + k * 2.7, C + 5.3, .52)
    for a in ((-8.1, -5.3, 8.1, -5.2), (-8.1, 5.2, 8.1, 5.3), (-8.1, -5.3, -8, 5.3), (8, -5.3, 8.1, 5.3), (-.06, -5.3, .06, 5.3), (-5.5, -5.3, -5.42, 5.3), (5.42, -5.3, 5.5, 5.3)): G.flat(m['white'], C + a[0], C + a[1], C + a[2], C + a[3], .54)
    for s in (-1, 1): G.box(m['neony'], C + s * 8.3 - .05, C - 1, .5, C + s * 8.3 + .05, C - .9, 2.4); G.box(m['neony'], C + s * 8.3 - .05, C + .9, .5, C + s * 8.3 + .05, C + 1, 2.4); G.box(m['neony'], C + s * 8.3 - .05, C - 1, 1.1, C + s * 8.3 + .05, C + 1, 1.2)
    stands(G, m, R, ((8.8, 6.6, .7, .36, .42, 6), (11.5, 9.3, 3.6, .46, .36, 4)), n); band(G, m['l1'], (11.35, 9.15, 2.9), (11.35, 9.15, 3.55), n)
    O, W = 12.75, 10.9; band(G, m['l1'], (O - .25, W - .25, .3), (O - .05, W - .05, 5.4), n)
    for k in range(n):
        x, y = oval(O, W, k, n); u, v = oval(O + .65, W + .65, k, n); G.cyl(m['steelw'], x, y, .2, 5.5, .13, 6); G.quad(m['steelw'], (x, y, 2.2), (u, v, 5.5), (u, v, 5.7), (x, y, 3))
    band(G, m['steelw'], (O + .7, W + .7, 5.45), (O + .7, W + .7, 6.1), n); band(G, m['dome'], (O + .7, W + .7, 6.1), (O - 2.5, W - 2.5, 6.9), n); band(G, m['steelw'], (O - 2.5, W - 2.5, 6.9), (O - 2.5, W - 2.5, 6.6), n); band(G, m['flood'], (O - 2.52, W - 2.52, 6.55), (O - 2.52, W - 2.52, 6.72), n)
    for k in range(0, n, 3): x, y = oval(O + .6, W + .6, k, n); u, v = oval(O - 2.4, W - 2.4, k, n); G.quad(m['steel'], (x - .05, y, 6.2), (x + .05, y, 6.2), (u + .05, v, 7.05), (u - .05, v, 7.05))
    gates(G, m, m['night'])
    for x, y in ((1.7, 1.7), (BK - 1.7, 1.7), (BK - 1.7, BK - 1.7), (1.7, BK - 1.7), (1.8, 4.6), (BK - 1.8, 4.6)): tree(m, R, x, y, .55)
def ballpark(G, m, R):
    # Brick and green steel for baseball: stands around the home plate, and an open outfield with a scoreboard.
    colors(m); plaza(G, m); n = 72; hx, hy = C + 5.4, C - 5.4  # the home plate lies in the corner that is nearest to the viewer
    def fan(mt, r, z, a0=90, a1=180, steps=26):
        p = [(hx + r * math.cos(math.radians(a0 + (a1 - a0) * k / steps)), hy + r * math.sin(math.radians(a0 + (a1 - a0) * k / steps)), z) for k in range(steps + 1)]
        for a, b in zip(p, p[1:]): G.quad(mt, (hx, hy, z), a, b, (hx, hy, z))
    fan(m['clay'], 17.2, .3, 86, 184); fan(m['turf'], 16.2, .34)
    for k in range(5): fan(m['turfl' if k % 2 == 0 else 'turf'], 15.8 - k * 1.9, .36 + k * .01)
    fan(m['clay'], 7.9, .44, 88, 182); G.quad(m['turf'], *[(hx - a, hy + b, .46) for a, b in ((.7, .7), (5.4, .7), (5.4, 5.4), (.7, 5.4))][::-1]); G.cyl(m['clay'], hx - 3.1, hy + 3.1, .44, .6, .55, 16)
    for a, b in ((0, 0), (5.2, .2), (5.2, 5.2), (.2, 5.2)): G.box(m['white'], hx - a - .17, hy + b - .17, .46, hx - a + .17, hy + b + .17, .58)
    G.flat(m['white'], hx - .05, hy, hx + .05, hy + 15.8, .5); G.flat(m['white'], hx - 15.8, hy - .05, hx, hy + .05, .5)
    # the wall around the outfield
    for k in range(26):
        a, b = (math.radians(88 + 94 * i / 26) for i in (k, k + 1)); p, q = (hx + 16.9 * math.cos(a), hy + 16.9 * math.sin(a)), (hx + 16.9 * math.cos(b), hy + 16.9 * math.sin(b)); G.quad(m['hedge'], (*p, .2), (*q, .2), (*q, 1.5), (*p, 1.5)); G.quad(m['hedge'], (*q, .2), (*p, .2), (*p, 1.5), (*q, 1.5))
    # the stands along both lines, low in front so that one can look in
    fans = ['hedge', 'hedge', 'seatb', 'seatc', 'carpet']
    def side(flip, rows, up, run, off, ln):
        for r in range(rows):
            d = off + r * run; z = .5 + r * up; n_ = 30
            for k in range(n_):
                a0, a1 = -ln * k / n_, -ln * (k + 1) / n_; P = lambda a, e, h: (hx + a, hy - e, h) if not flip else (hx + e, hy - a, h)
                q = [P(a1, d + run, z), P(a0, d + run, z), P(a0, d, z), P(a1, d, z)]; G.quad(m['concrete' if k % 6 == 0 else R.choice(fans[:3])], *(q if not flip else q[::-1]))
                v = [P(a1, d, z - up), P(a0, d, z - up), P(a0, d, z), P(a1, d, z)]; G.quad(m['concrete'], *v); G.quad(m['concrete'], *v[::-1])
                if k % 6 and R.random() < .7: x, y, h = P((a0 + a1) / 2, d + run * .5, z); G.box(m[R.choice(fans)], x - .14, y - .14, h, x + .14, y + .14, h + .36)
    side(False, 8, .42, .55, 1.5, 17.5); side(True, 8, .42, .55, 1.5, 17.5)
    # the brick outside of the stands
    b0 = 5.9; H = 4.2
    for x0, y0, x1, y1 in ((hx - 17.5, hy - b0 - .5, hx + b0 + .5, hy - b0), (hx + b0, hy - b0 - .5, hx + b0 + .5, hy + 17.5)): G.box(m['redbrick'], x0, y0, .2, x1, y1, H); G.box(m['trim'], x0 - .08, y0 - .08, H, x1 + .08, y1 + .08, H + .25, True)
    for k in range(13):
        x = hx - 16.6 + k * 1.72; G.box(m['l1'], x, hy - b0 - .56, 1, x + .9, hy - b0 - .5, 3.2); y = hy - 5.4 + k * 1.72; G.box(m['l1'], hx + b0 + .5, y, 1, hx + b0 + .56, y + .9, 3.2)
    for k in range(7): x = hx - 16.5 + k * 3.4; G.cyl(m['steelw'], x, hy - b0 + .2, H, 6.3, .09, 6); y = hy - 4.6 + k * 3.4; G.cyl(m['steelw'], hx + b0 - .2, y, H, 6.3, .09, 6)
    G.box(m['hedge'], hx - 17.5, hy - b0 - .6, 6.3, hx + b0 + .6, hy - b0 + 1.5, 6.6, True); G.box(m['hedge'], hx + b0 - 1.5, hy - b0 + 1.5, 6.3, hx + b0 + .6, hy + 17.5, 6.6, True)
    # the scoreboard behind the outfield
    x, y = hx - 13.2, hy + 13.2
    for a in (-2, 2): G.cyl(m['steel'], x + a * .7, y + a * .7, .2, 6, .16, 8)
    u = V((.707, .707, 0)); o = V((.707, -.707, 0))
    def board(mt, a0, a1, z0, z1, d): p = V((x, y, 0)); q = [p + u * a + o * d + V((0, 0, z)) for a, z in ((a0, z0), (a1, z0), (a1, z1), (a0, z1))]; G.quad(mt, *q); G.quad(mt, *[v - o * .5 for v in q[::-1]])
    board(m['night'], -3.6, 3.6, 4.4, 8.6, 0); board(m['neony'], -3.3, 3.3, 8, 8.3, .05); board(m['neong'], -3.1, -.4, 5, 7.5, .05); board(m['shopl'], .3, 3.1, 5, 7.5, .05)
    towers(G, m, ((1.6, 8), (1.6, 21), (8, BK - 1.6), (21, BK - 1.6)), 11); TOPS.clear()
    gates(G, m, m['redbrick'], at=.5, deep=1.2)
    for a, b in ((2, 2), (2.2, BK - 2.2), (4.6, BK - 2), (2, BK - 5)): tree(m, R, a, b, .6)
def arena(G, m, R):
    # A round hall for basketball and ice hockey, with a ribbon of light under a shallow white dome.
    colors(m); plaza(G, m); n = 60; r = 12.2; circle_ = lambda q, z: (q, q, z)
    band(G, m['shopl'], circle_(r - 1.2, .3), circle_(r - 1.2, 4), n, 2); H = 9.4
    for k in range(n): x, y = oval(r - .9, r - .9, k, n, 2); G.cyl(m['steelw'], x, y, .2, 4, .1, 6)
    band(G, m['night'], circle_(r - 1.2, 3.8), circle_(r, 4.4), n, 2); band(G, m['night'], circle_(r, 4.4), circle_(r + .5, 7), n, 2); band(G, m['neonb'], circle_(r + .52, 7), circle_(r + .56, 7.5), n, 2); band(G, m['steelw'], circle_(r + .5, 7.5), circle_(r + .1, H), n, 2)
    for k in range(0, n, 2): (x, y), (u, v) = oval(r + .02, r + .02, k, n, 2), oval(r + .52, r + .52, k, n, 2); G.quad(m['l2' if k % 4 else 'neonb'], *[(a + d, b, z) for a, b, z, d in ((x, y, 4.6, 0), (x, y, 4.6, .16), (u, v, 6.8, .16), (u, v, 6.8, 0))])
    last = None
    for k in range(9):
        a = k / 8 * math.pi / 2; q = ((r + .1) * math.cos(a), H + 3.6 * math.sin(a))
        if last: band(G, m['dome'], circle_(*last), (max(.05, q[0]), max(.05, q[0]), q[1]), n, 2)
        last = q
    for k in range(0, n, 5):
        for j in range(7):
            (r0, z0), (r1, z1) = (((r + .1) * math.cos(t), H + .06 + 3.6 * math.sin(t)) for t in (j / 8 * math.pi / 2, (j + 1) / 8 * math.pi / 2)); (x, y), (u, v) = oval(r0, r0, k, n, 2), oval(r1, r1, k, n, 2); e = V((-(y - C), x - C, 0)).normalized() * .11; G.quad(m['steel'], (x - e.x, y - e.y, z0), (x + e.x, y + e.y, z0), (u + e.x, v + e.y, z1), (u - e.x, v - e.y, z1))
    G.cyl(m['neonb'], C, C, H + 3.5, H + 3.9, 1.5, 24); gates(G, m, m['night'])
    for x, y in ((2, 2), (BK - 2, 2), (BK - 2, BK - 2), (2, BK - 2), (2, 5.4), (BK - 2, 5.4)): tree(m, R, x, y, .6)
def landmark(G, m, R):
    # The tallest tower in the country. It turns as it climbs, and each part is a little slimmer than the one below.
    colors(m); plaza(G, m); FH = kit.FH; z = .2; bldg(G, m, R, 3, 3.6, BK - 6, BK - 6.6, 2, 'cw', 'night', roof='none', lit=.8); z = 2 * FH + .4; rim(G, m['neony'], 3, 3.6, BK - 3, BK - 3, z); z += .2; q, parts = 9.9, 7
    for k in range(parts):
        turn = math.radians(k * 11); r = q * (1 - .085 * k); pts = []
        for i in range(12):
            a = 2 * math.pi * i / 12; s = 1 / max(abs(math.cos(a)), abs(math.sin(a))) ** .55; pts.append((C + r * s * .86 * math.cos(a + turn), C + .3 + r * s * .86 * math.sin(a + turn)))
        z = ring(G, m, R, pts, z, 7, 'cw', 'night', .5, 'neony')
    G.cyl(m['gold'], C, C + .3, z, z + 2.4, r * .8, 24, r * .55); G.cyl(m['shopl'], C, C + .3, z + 2.4, z + 6, r * .55, 24); G.cyl(m['gold'], C, C + .3, z + 6, z + 8, r * .66, 24, .5); G.cyl(m['steelw'], C, C + .3, z + 8, z + 25, .5, 12, .05); G.cyl(m['neonr'], C, C + .3, z + 25, z + 25.7, .3, 8); print('HIGH', z + 25.7, flush=True)
    canopy(G, m, C - 4, .9, C + 4, 3.7, 4, 'night', 'neony'); doors(G, m, C, 3.6, 6)
    for x, y in ((1.8, 1.8), (6, 1.8), (BK - 6, 1.8), (BK - 1.6, 1.8), (BK - 1.6, 8), (BK - 1.6, 14), (BK - 1.6, 20)): tree(m, R, x, y, .55)
G = dict(stadium_bowl=(9, stadium), stadium_ballpark=(13, ballpark), stadium_arena=(14, arena), landmark=(204, landmark))
for n, (h, f) in G.items(): add(n + '-0', BK, BK, h, f)
if __name__ == '__main__':
    folder = os.path.abspath(sys.argv[1]); part, parts = int(sys.argv[2]), int(sys.argv[3]); os.makedirs(folder, exist_ok=True); names = [n + '-0' for n in G]
    for i, n in enumerate(sys.argv[4:] or names):
        if i % parts != part or os.path.exists('%s/%s.json' % (folder, n)): continue
        if n.startswith('landmark') and os.environ.get('TURNS', '0') != '0': continue
        t = time.time(); w, d, h, f = T[n]; city.shot(folder, n, w, d, h, f, int(os.environ.get('SAMPLES', '48'))); print('DONE', n, round(time.time() - t, 1), flush=True)
