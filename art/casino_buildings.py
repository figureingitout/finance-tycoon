# The casinos on the city map. Each fills a whole block with its front to the street, like the grand hotel. city.py adds them to its list.
# No letters here: the game puts the names on the edges that sign() gives.
# Usage: real.py casino_buildings <folder> <part> <parts> [names...]   (TURNS, SMALL, SAMPLES and LAYER as in city.py)
import math, os, random, sys, time
from mathutils import Vector as V
import kit, city
from kit import *
from city import L, BK, add, base, T
from grand import mats, wing, columns, portico, hedge, pool, palm, fountain, hip
NEON = dict(neonr='#ff3d55', neonb='#4aa8ff', neonv='#a768ff', neong='#35d6a0', neony='#ffc24a')
def more(m):
    mats(m)
    for n, c in NEON.items(): m[n] = mat(n, c, .4, emit=.55); kit.LIGHTS[n] = 5.0; kit.GLOW[n] = c
    m['carpet'] = mat('carpet', '#8e2530', .9, noise=.12); m['velvet'] = mat('velvet', '#5a1f2c', .7, noise=.06); m['night'] = mat('night', '#1b2338', .5, noise=.05); m['gold'] = mat('gold', '#c79a45', .28, metal=.85)
    m['marigold'] = mat('marigold', '#e0882a', .9, noise=.35, nscale=3); return m
def sign(x0, y0, x1, y1, z):
    """The name stands along these edges instead of on the highest roof."""
    TOPS[:] = [(V(a), V(b), V(n)) for a, b, n in (((x0, y0, z), (x1, y0, z), (0, -1, 0)), ((x1, y0, z), (x1, y1, z), (1, 0, 0)), ((x1, y1, z), (x0, y1, z), (0, 1, 0)), ((x0, y1, z), (x0, y0, z), (-1, 0, 0)))]
def rim(G, mt, x0, y0, x1, y1, z, h=.28, o=.14):
    """A tube of light around a roof."""
    for a in ((x0 - o, y0 - o, x1 + o, y0), (x1, y0, x1 + o, y1), (x0 - o, y1, x1 + o, y1 + o), (x0 - o, y0, x0, y1)): G.box(mt, a[0], a[1], z, a[2], a[3], z + h, True)
def corners(G, mt, x0, y0, x1, y1, z0, z1, r=.16):
    for x, y in ((x0, y0), (x1, y0), (x1, y1), (x0, y1)): G.box(mt, x - r, y - r, z0, x + r, y + r, z1)
def bulbs(G, mt, x0, y0, x1, y1, z, step=.9, r=.13):
    """A row of light bulbs around an edge."""
    for a, b, c, d in ((x0, y0, x1, y0), (x1, y0, x1, y1), (x1, y1, x0, y1), (x0, y1, x0, y0)):
        n = max(1, round((abs(c - a) + abs(d - b)) / step))
        for k in range(n): x, y = a + (c - a) * k / n, b + (d - b) * k / n; G.box(mt, x - r, y - r, z - r, x + r, y + r, z + r, True)
def ring(G, m, R, pts, z, fl, st, wall, lit=.5, light=None, rm='bitumen'):
    """Walls around a shape without corners that point inward, and its roof. The points go around to the left, seen from above."""
    H = z + fl * FH; n = len(pts)
    for i in range(n):
        a, b = V((*pts[i], 0)), V((*pts[(i + 1) % n], 0)); u = (b - a).normalized(); out = V((u.y, -u.x, 0)); front = out.x - out.y > .05
        if front or BACK[0]: facade(G, m, R if front else BACK[0], a, u, out, (b - a).length, z, fl, st, wall, 'frame', lit)
        else: G.quad(m[wall], (*pts[i], z), (*pts[(i + 1) % n], z), (*pts[(i + 1) % n], H), (*pts[i], H))
        for mt, lo, hi, far in ((m['concrete'], H, H + .9, .12),) + (((m[light], H + .5, H + .85, .26),) if light else ()):
            p, q = a + out * far, b + out * far; G.quad(mt, (p.x, p.y, lo), (q.x, q.y, lo), (q.x, q.y, hi), (p.x, p.y, hi)); G.quad(mt, (p.x, p.y, hi), (q.x, q.y, hi), (b.x - out.x * .3, b.y - out.y * .3, hi), (a.x - out.x * .3, a.y - out.y * .3, hi))
    c = (sum(p[0] for p in pts) / n, sum(p[1] for p in pts) / n, H + .05)
    for i in range(n): G.quad(m[rm], c, (*pts[i], H + .05), (*pts[(i + 1) % n], H + .05), c)
    return H
def arc(cx, cy, r, a0, a1, thick, n=6):
    """A curved slab: its outer side on a circle, seen from above."""
    p = [(cx + r * math.cos(math.radians(a0 + (a1 - a0) * k / n)), cy + r * math.sin(math.radians(a0 + (a1 - a0) * k / n))) for k in range(n + 1)]; return p + [(p[-1][0], p[-1][1] + thick), (p[0][0], p[0][1] + thick)]
def circle(cx, cy, r, n=14): return [(cx + r * math.cos(2 * math.pi * k / n), cy + r * math.sin(2 * math.pi * k / n)) for k in range(n)]
def doors(G, m, c, y, w, h=3.2, mt='l1'):
    G.box(m[mt], c - w / 2, y - .1, .3, c + w / 2, y, h)
    for k in range(int(w / 1.5) + 1): G.box(m['gold'], c - w / 2 + k * w / int(w / 1.5) - .06, y - .18, .2, c - w / 2 + k * w / int(w / 1.5) + .06, y - .08, h)
def canopy(G, m, x0, y0, x1, y1, z, mt='velvet', light='neony'):
    G.box(m[mt], x0, y0, z, x1, y1, z + 1.1, True); G.box(m['l1'], x0 + .2, y0 + .2, z - .06, x1 - .2, y1, z, True); bulbs(G, m[light], x0, y0, x1, y1, z + .2); bulbs(G, m[light], x0, y0, x1, y1, z + .95)
    for x in (x0 + .4, x1 - .4): G.cyl(m['gold'], x, y0 + .4, .2, z, .16, 10)
def suit(G, m, kind, c, y, z, s=1., face='y', mt='neonr', back='night'):
    """A card suit as a bright sign on a dark plate: a heart, a diamond, a spade or a club."""
    def bx(a0, a1, b0, b1, d0, d1): G.box(m[back], *((c + a0, y - d1, z + b0, c + a1, y - d0, z + b1) if face == 'y' else (y + d0, c + a0, z + b0, y + d1, c + a1, z + b1)), True)
    at = lambda u, v: (c + u * s, y - .2, z + v * s) if face == 'y' else (y + .2, c + u * s, z + v * s)
    def fan(mid, pts):
        for p, q in zip(pts, pts[1:] + pts[:1]): G.quad(m[mt], at(*mid), at(*p), at(*q), at(*mid))
    round_ = lambda u, v, r: [(u + r * math.cos(k * math.pi / 8), v + r * math.sin(k * math.pi / 8)) for k in range(16)]
    lobes = [(.25 + .25 * math.cos(k * math.pi / 8), .16 + .25 * math.sin(k * math.pi / 8)) for k in range(-1, 9)]; heart = [(0, -.5)] + lobes + [(-u, v) for u, v in lobes[::-1]]
    bx(-s * .68, s * .68, -s * .68, s * .68, 0, .12)
    if kind == 'diamond': fan((0, 0), [(0, -.55), (.4, 0), (0, .55), (-.4, 0)])
    if kind == 'heart': fan((0, 0), heart)
    if kind == 'spade': fan((0, .06), [(u, .08 - v) for u, v in heart][::-1]); fan((0, -.4), [(-.17, -.52), (.17, -.52), (.03, -.1), (-.03, -.1)])
    if kind == 'club': [fan(q, round_(*q, .24)) for q in ((0, .27), (-.25, -.08), (.25, -.08))]; fan((0, -.35), [(-.17, -.52), (.17, -.52), (.04, .1), (-.04, .1)])
def plaza(G, m, mt='pave'): base(G, m, BK, BK, mt)
def brass_magpie(G, m, R):
    # A loud old house on the boulevard: a wide gaming floor, a canopy full of bulbs, a tower sign and hotel rooms behind.
    more(m); w = BK; c = w / 2; plaza(G, m); z = 2 * FH + .3
    bldg(G, m, R, 1.2, 6.2, w - 2.4, w - 7.4, 2, 'big', 'velvet', shop='wine', roof='none', lit=.7); rim(G, m['neony'], 1.1, 6.1, w - 1.1, w - 1.1, z + .5)
    bldg(G, m, R, 3.4, 15.4, w - 6.8, 10.4, 8, 'punch', 'velvet', fr='framew', roof='ac', lit=.55, z=z); H = z + 8 * FH + .5; rim(G, m['neonr'], 3, 15, w - 3, 26.2, H); corners(G, m['neony'], 3.2, 15.2, w - 3.2, 26, z, H)
    canopy(G, m, c - 7, 1.6, c + 7, 6.3, 4.1); doors(G, m, c, 6.2, 9); G.box(m['carpet'], c - 2, .5, .2, c + 2, 6.2, .26)
    # the tower sign at the corner, with a golden bird on top
    x, y = w - 4.3, 3.2; G.box(m['night'], x - 1, y - 1, .2, x + 1, y + 1, 21); corners(G, m['neony'], x - 1, y - 1, x + 1, y + 1, 1, 21, .14)
    for k, s in enumerate(('spade', 'heart', 'club', 'diamond')): q = 17.6 - k * 3.4; suit(G, m, s, x, y - 1, q, 1.5, 'y', 'neony' if k % 2 == 0 else 'neonr'); suit(G, m, s, y, x + 1, q, 1.5, 'x', 'neony' if k % 2 == 0 else 'neonr')
    G.cyl(m['gold'], x, y, 21, 21.5, 1.3, 18); G.cyl(m['gold'], x, y, 21.5, 23.2, .55, 14, .8); G.cyl(m['gold'], x, y, 23.2, 24, .8, 14, .3); G.box(m['gold'], x - 2.3, y - .25, 22.5, x - .4, y + .25, 22.8); G.box(m['gold'], x + .2, y - .12, 23.5, x + 1.1, y + .12, 23.75)
    for a, h in ((2.4, 6), (5.4, 6.8), (19.8, 6.4)): palm(G, m, R, a, 3.2, h)
    car(G, m, 8, 1.2, 'x', 4); sign(1.2, 6.2, w - 1.2, w - 1.2, z + .9)
def marigold_court(G, m, R):
    # Quiet and expensive: pale stone, columns, a golden dome and beds of marigolds.
    more(m); w = BK; c = w / 2; plaza(G, m)
    A = wing(G, m, R, 2, 9, w - 4, w - 11, 4, 'punch', 'lime', 'copper', 2.6, .5, lit=.5); wing(G, m, R, 1.6, 7.4, 6.4, 7, 4, 'punch', 'lime', 'copper', 3.4, .15, lit=.5); wing(G, m, R, w - 8, 7.4, 6.4, 7, 4, 'punch', 'lime', 'copper', 3.4, .15, lit=.5)
    portico(G, m, c, 9, 11, 7, n=6, dp=3.2); G.box(m['carpet'], c - 1.4, .5, .22, c + 1.4, 5, .28); y = 18; G.cyl(m['lime'], c, y, A, A + 6, 4.4, 32); columns_round(G, m, c, y, A + 2.6, 3.2, 4.7); G.cyl(m['marble'], c, y, A + 6, A + 6.5, 5.1, 32)
    for k in range(7):
        a, b = k / 7 * math.pi / 2, (k + 1) / 7 * math.pi / 2; G.cyl(m['gold'], c, y, A + 6.5 + 4.6 * math.sin(a), A + 6.5 + 4.6 * math.sin(b), 4.6 * math.cos(a), 32, max(.05, 4.6 * math.cos(b)))
    G.cyl(m['gold'], c, y, A + 11, A + 13.4, .5, 14, .05); G.cyl(m['l1'], c, y, A + 2.9, A + 5.6, 4.46, 32)
    for x0, x1 in ((1.6, 9.2), (w - 9.2, w - 1.6)):
        G.box(m['stone'], x0, 1.4, .2, x1, 5.6, .6); G.box(m['marigold'], x0 + .3, 1.7, .6, x1 - .3, 5.3, 1.05); G.cyl(m['hedge'], (x0 + x1) / 2, 3.5, .6, 3.4, .9, 12, .08)
    for x in (c - 4.6, c + 4.6): G.cyl(m['gold'], x, 2, .2, 3.4, .1, 8); G.cyl(m['l1'], x, 2, 3.4, 4, .32, 12)
    sign(2, 9, w - 2, w - 2, A)
def columns_round(G, m, x, y, z, h, r, n=14):
    for k in range(n): a = 2 * math.pi * k / n; G.cyl(m['marble'], x + r * math.cos(a), y + r * math.sin(a), z, z + h, .24, 10)
def midnight_orchard(G, m, R):
    # A dark tower. The private rooms are at the very top, under a roof garden of small trees.
    more(m); w = BK; c = w / 2; plaza(G, m, 'walk'); bldg(G, m, R, 2, 4, w - 4, w - 6, 2, 'cwb', 'night', roof='none', lit=.8); z = 2 * FH + .3; rim(G, m['neonb'], 2, 4, w - 2, w - 2, z + .2)
    i = 5; s = w - 2 * i; n = 25; bldg(G, m, R, i, i + 1, s, s, n, 'cw', 'night', roof='none', lit=.3, z=z); H = z + n * FH + .25; corners(G, m['neonb'], i, i + 1, i + s, i + 1 + s, z, H + .8, .14)
    # the salon: a bright glass room set back from the edge, with the trees in front of it
    G.box(m['deck'], i + .5, i + 1.5, H, i + s - .5, i + .5 + s, H + .3); G.box(m['shopl'], i + 5, i + 6, H + .3, i + s - 2, i + s - 1, H + 5); G.box(m['night'], i + 4.2, i + 5.2, H + 5, i + s - 1.2, i + s - .2, H + 5.6, True); rim(G, m['neonv'], i + 4.2, i + 5.2, i + s - 1.2, i + s - .2, H + 5.1)
    for k in range(7): a = i + 5 + k * (s - 7) / 6; G.box(m['gold'], a - .08, i + 5.9, H + .3, a + .08, i + 6, H + 5); G.box(m['gold'], i + s - 2, i + 6 + k * (s - 7) / 6 - .08, H + .3, i + s - 1.9, i + 6 + k * (s - 7) / 6 + .08, H + 5)
    for x, y in ((1.8, 3), (6, 2.6), (10.4, 3), (14.6, 2.6), (2.2, 8), (2.4, 13)): tree(m, R, i + x + .4, i + y + .4, .5); R_up(H + .2)
    G.cyl(m['steel'], i + s - 3.4, i + s - 2.4, H + 5.6, H + 15, .28, 10, .05); G.cyl(m['neonb'], i + s - 3.4, i + s - 2.4, H + 15, H + 15.5, .2, 8)
    canopy(G, m, c - 4, 1.2, c + 4, 4.1, 3.9, 'night', 'neonb'); doors(G, m, c, 4, 5); G.box(m['navy'], c - 1.4, .4, .22, c + 1.4, 4, .28)
    for x in (3.4, 7.4, w - 7.4, w - 3.4): tree(m, R, x, 2.1, .5)
    sign(2, 4, w - 2, w - 2, z + .6)
def R_up(z):
    o = bpy.context.scene.collection.objects[-1]; o.location.z = z
def card_room(G, m, R):
    # A brick house with its own parking lot and the four suits on the wall.
    more(m); w = BK; c = w / 2; plaza(G, m, 'asphalt'); bldg(G, m, R, 2, 12, w - 4, w - 14, 2, 'big', 'redbrick', roof='ac', lit=.5); z = 2 * FH + .9
    G.box(m['redbrick'], 1.9, 11.7, .2, w - 1.9, 12, z, True); G.box(m['redbrick'], w - 2, 11.7, .2, w - 1.7, w - 2, 3.6); rim(G, m['neonr'], 1.9, 11.7, w - 1.9, w - 1.9, z)
    for k, s in enumerate(('spade', 'heart', 'diamond', 'club')): suit(G, m, s, c + (-9.4, -5.6, 5.6, 9.4)[k], 11.7, 4.2, 2.3, 'y', 'neony' if s in ('spade', 'club') else 'neonr'); suit(G, m, s, 14.4 + k * 3.6, w - 1.7, 5.2, 1.8, 'x', 'neony' if s in ('spade', 'club') else 'neonr')
    canopy(G, m, c - 3, 9.4, c + 3, 11.8, 3.4, 'night'); G.box(m['wine'], c - 1.3, 11.55, .2, c + 1.3, 11.72, 3); G.box(m['l1'], c - .06, 11.5, .3, c + .06, 11.56, 2.9); G.box(m['carpet'], c - 1.3, 7.4, .22, c + 1.3, 11.6, .27)
    for k in range(9):
        x = 2 + k * 3.1; G.box(m['paint'], x, 1, .22, x + .12, 6, .24)
        if k < 8 and k != 4 and R.random() < .8: car(G, m, x + 1.6, 3.5, 'y', R.randrange(6))
    for x in (2.2, w - 2.2): G.box(m['stone'], x - 1, 8.6, .2, x + 1, 10.6, .7); tree(m, R, x, 9.6, .5)
    sign(1.9, 11.7, w - 1.9, w - 1.9, z + .28)
def casino(G, m, R):
    # A hotel tower over a bright gaming floor, with palms along the drive.
    more(m); w = BK; c = w / 2; plaza(G, m); bldg(G, m, R, 1.4, 7, w - 2.8, w - 8.4, 3, 'big', 'lime', shop='wine', roof='none', lit=.8); z = 3 * FH + .3; rim(G, m['neony'], 1.4, 7, w - 1.4, w - 1.4, z + .5)
    n = 14; bldg(G, m, R, 5, 12, w - 10, 14.6, n, 'ribbon', 'night', roof='ac', lit=.6, z=z); H = z + n * FH; corners(G, m['neony'], 4.9, 11.9, w - 4.9, 26.7, z, H + 1); rim(G, m['neony'], 5, 12, w - 5, 26.6, H + .9)
    canopy(G, m, c - 6.4, 2, c + 6.4, 7.1, 4.6); doors(G, m, c, 7, 8, 3.8); G.box(m['velvet'], c - 5, 5.6, 5.8, c + 5, 6.9, 10); bulbs_front(G, m['neony'], c - 5, c + 5, 5.8, 10, 5.6)
    for k, s in enumerate(('spade', 'heart', 'diamond', 'club')): suit(G, m, s, c - 3.45 + k * 2.3, 5.6, 7.9, 1.25, 'y', 'neony' if s in ('spade', 'club') else 'neonr', 'velvet')
    for x, h in ((2.4, 7), (5.2, 6.2), (w - 5.2, 6.4), (w - 2.4, 7.2)): palm(G, m, R, x, 4, h)
    for y in (4.2,): car(G, m, 4.2, 1.4, 'x', 0); car(G, m, w - 5, 1.4, 'x', 1)
    sign(1.4, 7, w - 1.4, w - 1.4, z + .9)
def bulbs_front(G, mt, x0, x1, z0, z1, y, step=.8, r=.12):
    for a, b, c, d in ((x0, z0, x1, z0), (x1, z0, x1, z1), (x1, z1, x0, z1), (x0, z1, x0, z0)):
        n = round((abs(c - a) + abs(d - b)) / step)
        for k in range(n): x, z = a + (c - a) * k / n, b + (d - b) * k / n; G.box(mt, x - r, y - .2, z - r, x + r, y, z + r, True)
def casino_resort(G, m, R):
    # Three curved towers around a lake with fountains.
    more(m); w = BK; c = w / 2; plaza(G, m); G.box(m['marble'], 2, 1.2, .2, w - 2, 9, .5); G.flat(m['water'], 2.4, 1.6, w - 2.4, 8.6, .52)
    for k in range(9): x = 4.2 + k * (w - 8.4) / 8; h = 2.2 + 3.2 * math.sin(math.pi * k / 8); G.cyl(m['glassrail'], x, 5, .5, .5 + h, .32, 10, .06); G.cyl(m['white'], x, 5, .5, .5 + h * .8, .1, 8, .02); G.cyl(m['l2'], x, 5, .5, .62, .4, 12)
    bldg(G, m, R, 1.2, 11, w - 2.4, w - 12.2, 2, 'big', 'marble', shop='wine', roof='none', lit=.8); z = 2 * FH + .3; rim(G, m['neony'], 1.2, 11, w - 1.2, w - 1.2, z + .5)
    H = ring(G, m, R, arc(c, 32.6, 12.4, 246, 294, 4.4, 6), z, 23, 'ribbon', 'white', .62, 'neony')
    for x, n in ((5.3, 13), (w - 5.3, 16)): ring(G, m, R, arc(x, 25.4, 12, 253, 287, 7.6, 4), z, n, 'ribbon', 'white', .62, 'neony')
    G.box(m['gold'], c - 3, 21.6, H + .1, c + 3, 23.8, H + 2.6); G.box(m['l2'], c - 2.8, 21.55, H + .8, c + 2.8, 21.6, H + 2.2); hip(G, m['gold'], c - 3, 21.6, c + 3, 23.8, H + 2.6, 2, .4)
    canopy(G, m, c - 4.4, 9.1, c + 4.4, 11.1, 4.2); doors(G, m, c, 11, 7)
    for x, h in ((2.4, 6), (5.6, 6.6), (w - 5.6, 6.4), (w - 2.4, 6)): palm(G, m, R, x, 9.9, h)
    sign(1.2, 11, w - 1.2, w - 1.2, z + .9)
def casino_city(G, m, R):
    # A skyline of its own: eight towers in colored light, a needle in the middle and a wheel in front.
    more(m); w = BK; c = w / 2; plaza(G, m, 'walk'); bldg(G, m, R, 1, 7.4, w - 2, w - 8.4, 2, 'cwb', 'night', roof='none', lit=.8); z = 2 * FH + .3; rim(G, m['neonv'], 1, 7.4, w - 1, w - 1, z + .3)
    def box(x, y, s, d, n, st, wall, neon, lit=.5): bldg(G, m, R, x, y, s, d, n, st, wall, roof='none', lit=lit, z=z); H = z + n * FH + .4; corners(G, m[neon], x, y, x + s, y + d, z, H + .7, .15); rim(G, m[neon], x, y, x + s, y + d, H + .5, .4); return H
    def round_(x, y, r, n, neon): H = ring(G, m, R, circle(x, y, r), z, n, 'ribbon', 'night', .6, neon); G.cyl(m['gold'], x, y, H + .1, H + 1.6, r * .8, 20, r * .45); G.cyl(m[neon], x, y, H + 1.6, H + 2, r * .46, 18); G.cyl(m['steel'], x, y, H + 2, H + 7, .18, 8, .03); return H
    box(2, 20.4, 7, 7, 27, 'cw', 'night', 'neonb'); box(w - 9, 20.4, 7, 7, 31, 'cwg', 'night', 'neong'); round_(5, 15.2, 2.9, 17, 'neonr'); round_(w - 4.9, 15, 2.9, 20, 'neonv'); box(2, 8.4, 4.8, 4, 9, 'big', 'velvet', 'neony'); box(w - 6.8, 8.4, 4.8, 4, 11, 'ribbon', 'velvet', 'neonr')
    # the needle
    y = 20; G.cyl(m['white'], c, y, z, 78, 1.5, 24, .8); G.cyl(m['gold'], c, y, 74, 78, 1, 28, 4.4); G.cyl(m['shopl'], c, y, 78, 81, 4.3, 28); G.cyl(m['gold'], c, y, 81, 83.4, 4.7, 28, 1.6); G.cyl(m['neony'], c, y, 77.6, 78.1, 4.55, 28); G.cyl(m['white'], c, y, 83.4, 104, .9, 16, .05); G.cyl(m['neonr'], c, y, 104, 104.6, .25, 8)
    for h in (20, 32, 44, 56, 68): G.cyl(m['neony'], c, y, h, h + .4, 1.7, 24)
    # the wheel, upright and seen from the front
    q, r, cz = 10.4, 6.6, z + 8.2; N = 28
    for k in range(N):
        a, b = 2 * math.pi * k / N, 2 * math.pi * (k + 1) / N; p = lambda t, rr: (c + rr * math.cos(t), cz + rr * math.sin(t)); (x0, z0), (x1, z1), (x2, z2), (x3, z3) = p(a, r), p(b, r), p(b, r - .5), p(a, r - .5); neon = m[('neonb', 'neonv')[k % 2]]
        for yy in (q - .5, q + .5): G.quad(neon, (x0, yy, z0), (x1, yy, z1), (x2, yy, z2), (x3, yy, z3))
        G.quad(neon, (x0, q - .5, z0), (x1, q - .5, z1), (x1, q + .5, z1), (x0, q + .5, z0))
        if k % 2 == 0: x, v = p(a, r + .1); G.box(m['l1' if k % 4 else 'white'], x - .5, q - .6, v - .9, x + .5, q + .6, v - .05, True); e = .07; dx, dz = -math.sin(a) * e, math.cos(a) * e; (ix, iz) = p(a, .5); G.quad(m['steel'], (ix - dx, q, iz - dz), (x - dx, q, v - dz), (x + dx, q, v + dz), (ix + dx, q, iz + dz))
    G.box(m['gold'], c - .7, q - .8, cz - .7, c + .7, q + .8, cz + .7, True)
    for s in (-1, 1):
        for yy in (q - .8, q + .6): G.quad(m['white'], (c + s * 3.4 - .2, yy, z), (c + s * 3.4 + .2, yy, z), (c + .2, yy, cz), (c - .2, yy, cz))
    canopy(G, m, c - 5, 3.2, c + 5, 7.5, 4.2, 'night', 'neonv'); doors(G, m, c, 7.4, 8)
    for x, h in ((2.6, 6.4), (6, 7), (w - 6, 6.6), (w - 2.6, 6.2)): palm(G, m, R, x, 3.6, h)
    sign(1, 7.4, w - 1, w - 1, z + .6)
G = dict(casino_brass_magpie=(36, brass_magpie), casino_marigold_court=(30, marigold_court), casino_midnight_orchard=(108, midnight_orchard), casino_card_room=(12, card_room), casino_casino=(61, casino), casino_casino_resort=(90, casino_resort), casino_casino_city=(112, casino_city))
for n, (h, f) in G.items(): add(n + '-0', BK, BK, h, f)
if __name__ == '__main__':
    folder = os.path.abspath(sys.argv[1]); part, parts = int(sys.argv[2]), int(sys.argv[3]); os.makedirs(folder, exist_ok=True); names = [n + '-0' for n in G]
    for i, n in enumerate(sys.argv[4:] or names):
        if i % parts != part or os.path.exists('%s/%s.json' % (folder, n)): continue
        t = time.time(); w, d, h, f = T[n]; city.shot(folder, n, w, d, h, f, int(os.environ.get('SAMPLES', '48'))); print('DONE', n, round(time.time() - t, 1), flush=True)
