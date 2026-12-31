# More styles of the three luxury homes: villa, mansion and grand estate. Same lots and sizes as the first looks in grand.py.
# Everything that a player can paint uses the names in PAINT: walls, roof, front door. Measures are in meters.
# Every style also comes with an extra floor (tall), a side wing (wide), and after years without care (worn).
# Usage: homes.py <folder> <part> <parts> [names...]   (TURNS, SMALL, SAMPLES and LAYER as in city.py)
# MARK=1 draws which parts can be painted, WORN=1 the homes without care, and PAINT='#rrggbb,#rrggbb,#rrggbb' other colors.
import math, os, random
import bpy
import kit
if os.environ.get('WORN'):
    import worn # changes what the materials look like, so it comes before everything else
    worn.WALLS |= {'W', 'ashlar', 'gray', 'snowy', 'log'}; worn.ROOFS |= {'R'}; worn.CLOTH |= {'D', 'gold'}; worn.GREEN |= {'pine'}
from kit import *
from city import L, BK, add, base, gable, T
from grand import mats, hip, dormer, columns, portico, hedge, pool, loungers, palm, fountain, wall, around, wing, gate
import grand
STYLES = {}
def style(kind, id, name, h):
    def keep(f): STYLES[id] = (kind, name, h, lambda G, m, R: f(neat(G), m, R)); return f
    return keep
def neat(G):
    """Two faces in one plane come out black. So every box and round thing is a hair larger than the one before. Bricks and tiles get their true size."""
    box, cyl, quad, n = G.box, G.cyl, G.quad, [0]
    def more(): n[0] += 1; return (n[0] * 37 % 101) * .00009
    def own_box(mt, x0, y0, z0, x1, y1, z1, bottom=False): e = more(); box(mt, x0 - e, y0 - e, z0, x1 + e, y1 + e, z1 + e, bottom)
    def own_cyl(mt, x, y, z0, z1, r, n=20, r2=None): e = more(); cyl(mt, x, y, z0, z1 + e, r + e, n, r2)
    def own_quad(mt, a, b, c, d, uv=None):
        if uv is None and mt.name in 'WR': ln, up = math.dist(a, b), max(math.dist(b, c), math.dist(a, d)); uv = [(0, 0), (ln, 0), (ln, up), (0, up)]
        quad(mt, a, b, c, d, uv)
    G.box, G.cyl, G.quad = own_box, own_cyl, own_quad; return G
TRY = {} # other colors, to check that painted pictures are right
def paints(m, w, r, d, wall_kind='plain', roof_kind='tile', wn=.07):
    """The three things a player can paint: walls, roof and front door."""
    w, r, d = TRY.get('W') or w, TRY.get('R') or r, TRY.get('D') or d
    m['W'] = mat('W', w, .8, noise=wn, nscale=.8, brick=1 if wall_kind == 'brick' else None)
    m['R'] = mat('R', r, .8, noise=.14, brick=1 if roof_kind == 'tile' else None) if roof_kind != 'metal' else mat('R', r, .45, metal=.35, noise=.05)
    m['D'] = mat('D', d, .5)
def extra(m):
    mats(m)
    m['beam'] = mat('beam', '#3a2a20', .8, noise=.15, nscale=2); m['ashlar'] = mat('ashlar', '#a89a80', .9, brick=1, noise=.18); m['gray'] = mat('gray', '#8b8d8c', .9, brick=1, noise=.2)
    m['sand'] = mat('sand', '#d3bd92', .95, noise=.10, nscale=.9); m['snowy'] = mat('snowy', '#ece9e1', .7, noise=.04); m['paper'] = mat('paper', '#ffdfae', .6, emit=.9)
    m['rock'] = mat('rock', '#77746c', .95, noise=.35, nscale=1.1); m['rake'] = mat('rake', '#c9c3b2', .95, noise=.08, nscale=3); m['gold'] = mat('gold', '#d2a44a', .3, metal=.9)
    m['red'] = mat('red', '#a8402c', .7, noise=.35, nscale=1.2); m['red2'] = mat('red2', '#c46a34', .7, noise=.35, nscale=1.2); m['pine'] = mat('pine', '#2b4a33', .9, noise=.35, nscale=1.6); m['flower'] = mat('flower', '#b5476a', .8, noise=.4, nscale=3); m['log'] = mat('log', '#8a5a34', .8, noise=.22, nscale=1.4)
# ---- Parts ----
def walls(G, m, R, x, y, w, d, fl, st='punch', z=.2, fr='framew', lit=.42, wl='W', band='marble'):
    """Four walls with windows, without a roof."""
    facade(G, m, R, (x, y, 0), (1, 0, 0), (0, -1, 0), w, z, fl, st, wl, fr, lit); facade(G, m, R, (x + w, y, 0), (0, 1, 0), (1, 0, 0), d, z, fl, st, wl, fr, lit)
    if kit.BACK[0]: kit.backs(G, m, x, y, w, d, z, fl, st, wl, fr, lit)
    else: G.quad(m[wl], (x + w, y + d, z), (x, y + d, z), (x, y + d, z + fl * FH), (x + w, y + d, z + fl * FH)); G.quad(m[wl], (x, y + d, z), (x, y, z), (x, y, z + fl * FH), (x, y + d, z + fl * FH))
    H = z + fl * FH; G.flat(m['bitumen'], x, y, x + w, y + d, H)
    if band: G.box(m[band], x - .15, y - .15, H - .3, x + w + .15, y + d + .15, H, True)
    return H
def house(G, m, R, x, y, w, d, fl, roof='hip', rh=3, flat=0, o=.6, **k):
    H = walls(G, m, R, x, y, w, d, fl, **k)
    if roof == 'hip': hip(G, m['R'], x, y, x + w, y + d, H + .02, rh, o, flat, m[k.get('band') or 'marble'])
    elif roof: gable(G, m, x, y, x + w, y + d, H, rh, 'R', k.get('wl', 'W'), over=o, along=roof)
    return H
def arcade(G, mt, o, u, n, ln, z, h, nb, dp=.35, pier=.22):
    """A wall of open arches. o is the corner, u runs along it, n points out."""
    o, u, n = V(o), V(u), V(n); o = o + u * .012; ln -= .024; w = ln / nb; r = w / 2 - pier; spring = h - r - .45
    def p(a, b, c=0): return tuple(o + u * a + n * c + V((0, 0, z + b)))
    def slab(a0, a1, b0, b1):
        for q in ([p(a0, b0), p(a1, b0), p(a1, b1), p(a0, b1)], [p(a1, b0, -dp), p(a0, b0, -dp), p(a0, b1, -dp), p(a1, b1, -dp)], [p(a0, b0, -dp), p(a0, b0), p(a0, b1), p(a0, b1, -dp)], [p(a1, b0), p(a1, b0, -dp), p(a1, b1, -dp), p(a1, b1)]): G.quad(mt, *q)
    for i in range(nb):
        a = i * w; slab(a, a + pier, 0, h); slab(a + w - pier, a + w, 0, h); c = a + w / 2; s = 10
        for j in range(s):
            t0, t1 = math.pi * j / s, math.pi * (j + 1) / s; x0, x1 = c - math.cos(t0) * r, c - math.cos(t1) * r; b0, b1 = spring + math.sin(t0) * r, spring + math.sin(t1) * r
            G.quad(mt, p(x0, b0), p(x1, b1), p(x1, h), p(x0, h)); G.quad(mt, p(x1, b1, -dp), p(x0, b0, -dp), p(x0, h, -dp), p(x1, h, -dp)); G.quad(mt, p(x0, b0, -dp), p(x1, b1, -dp), p(x1, b1), p(x0, b0))
    G.quad(mt, p(0, h), p(ln, h), p(ln, h, -dp), p(0, h, -dp))
def dome(G, mt, x, y, z, r, tall=1, n=28, s=8):
    f = lambda a, b: (x + math.cos(a) * r * math.cos(b), y + math.cos(a) * r * math.sin(b), z + math.sin(a) * r * tall)
    for i in range(s):
        for j in range(n): a0, a1, b0, b1 = i / s * math.pi / 2, (i + 1) / s * math.pi / 2, 2 * math.pi * j / n, 2 * math.pi * (j + 1) / n; G.quad(mt, f(a0, b0), f(a0, b1), f(a1, b1), f(a1, b0))
def tower(G, m, x, y, r, z, h, roof=5, wl='W', rows=(1.2, 4.5, 7.8), n=8, fr='framew', o=.35, turn=0):
    """A round tower with windows all around and a pointed roof."""
    G.cyl(m[wl], x, y, z, z + h, r, 36); G.cyl(m['marble'], x, y, z + h - .3, z + h, r + .15, 36)
    for b in rows:
        if b + 1.8 > h: continue
        for k in range(n):
            a = 2 * math.pi * (k + turn) / n; c, s = math.cos(a), math.sin(a); f = lambda t, q, out: (x + c * (r + out) - s * t, y + s * (r + out) + c * t, z + q)
            G.quad(m[fr], f(-.52, b - .12, .02), f(.52, b - .12, .02), f(.52, b + 1.72, .02), f(-.52, b + 1.72, .02)); G.quad(m['l1' if (k * 7 + int(b)) % 3 == 0 else 'gd'], f(-.4, b, .04), f(.4, b, .04), f(.4, b + 1.6, .04), f(-.4, b + 1.6, .04))
    if roof: G.cyl(m['R'], x, y, z + h, z + h + roof, r + o, 36, .03); G.cyl(m['gold'], x, y, z + h + roof - .2, z + h + roof + .9, .06, 8, .02)
def teeth(G, mt, x0, y0, x1, y1, z, t=.4, h=.7):
    """The top of a castle wall."""
    for a in ((x0, y0, x1, y0 + t), (x0, y1 - t, x1, y1), (x0, y0, x0 + t, y1), (x1 - t, y0, x1, y1)):
        G.box(mt, a[0], a[1], z, a[2], a[3], z + .5); along = a[2] - a[0] > a[3] - a[1]; ln = (a[2] - a[0]) if along else (a[3] - a[1]); n = max(2, round(ln / 1.3)); s = ln / n
        for k in range(n):
            q = k * s + s * .2
            if along: G.box(mt, a[0] + q, a[1], z + .5, a[0] + q + s * .6, a[3], z + .5 + h)
            else: G.box(mt, a[0], a[1] + q, z + .5, a[2], a[1] + q + s * .6, z + .5 + h)
def door(G, m, x, y, z=.2, w=1.8, h=2.8, frame='marble', lamps=True):
    """The front door, on a wall that faces the front."""
    G.box(m[frame], x - w / 2 - .3, y - .16, z, x + w / 2 + .3, y, z + h + .35); G.box(m['D'], x - w / 2, y - .24, z, x + w / 2, y - .1, z + h); G.box(m['gold'], x - .1, y - .3, z + h * .42, x + .1, y - .22, z + h * .5)
    if lamps:
        for a in (x - w / 2 - .85, x + w / 2 + .6): G.box(m['l1'], a, y - .25, z + 1.8, a + .25, y, z + 2.35)
def shutters(G, m, x, y, w, z, fl, mt='D', bay=2.5):
    """Next to the windows of a wall that faces the front."""
    n = max(1, round(w / bay)); s = w / n
    for f in range(fl):
        for k in range(n):
            c = x + (k + .5) * s
            for a in (c - 1.08, c + .62): G.box(m[mt], a, y - .1, z + f * FH + .92, a + .46, y, z + f * FH + 2.9)
def shutters_side(G, m, x, y, d, z, fl, mt='D', bay=2.5):
    n = max(1, round(d / bay)); s = d / n
    for f in range(fl):
        for k in range(n):
            c = y + (k + .5) * s
            for a in (c - 1.08, c + .62): G.box(m[mt], x, a, z + f * FH + .92, x + .1, a + .46, z + f * FH + 2.9)
def pointed(G, m, x, y, h=5, r=.55, mt='hedge'): G.cyl(m['bark'], x, y, .1, .6, .12, 6); G.cyl(m[mt], x, y, .5, h * .45, r * .75, 12, r); G.cyl(m[mt], x, y, h * .45, h, r, 12, .04)
def pine(G, m, x, y, h=7):
    G.cyl(m['bark'], x, y, .1, h * .3, .2, 7)
    for k in range(5): G.cyl(m['pine'], x, y, h * (.16 + k * .16), h * (.42 + k * .16) if k < 4 else h, h * (.25 - k * .042), 13, .05)
def chimney(G, m, x, y, z0, z1, mt='redbrick', w=1.0, d=.8):
    G.box(m[mt], x, y, z0, x + w, y + d, z1); G.box(m['marble'], x - .1, y - .1, z1, x + w + .1, y + d + .1, z1 + .15); G.cyl(m['terra'], x + w / 2, y + d / 2, z1 + .15, z1 + .6, .2, 10)
def porch(G, m, x0, x1, y, dp=2.4, z=.55, h=2.9, n=5, roof='R', post='marble', rail=True, gap=None):
    """A covered porch along the front."""
    G.box(m['deck'], x0, y - dp, .2, x1, y, z)
    for k in range(n):
        a = x0 + .12 + (x1 - x0 - .4) * k / (n - 1); G.box(m[post], a, y - dp + .1, z, a + .18, y - dp + .28, z + h)
    G.box(m[post], x0 - .1, y - dp - .05, z + h, x1 + .1, y, z + h + .25, True); G.quad(m[roof], (x0 - .3, y - dp - .3, z + h + .22), (x1 + .3, y - dp - .3, z + h + .22), (x1 + .3, y, z + h + 1.05), (x0 - .3, y, z + h + 1.05)); G.quad(m[post], (x1 + .1, y - dp, z + h + .2), (x1 + .1, y, z + h + .2), (x1 + .1, y, z + h + 1.0), (x1 + .1, y, z + h + 1.0)); G.quad(m[post], (x0 - .1, y - dp, z + h + .2), (x0 - .1, y, z + h + .2), (x0 - .1, y, z + h + 1.0), (x0 - .1, y, z + h + 1.0))
    if rail:
        for a, b in ((x0, x1),) if gap is None else ((x0, gap - 1), (gap + 1, x1)):
            G.box(m[post], a, y - dp + .12, z + .85, b, y - dp + .22, z + .95)
            for q in range(int((b - a) / .4)): G.box(m[post], a + q * .4, y - dp + .15, z, a + q * .4 + .06, y - dp + .2, z + .85)
    if gap is not None:
        for q in range(3): G.box(m['stone'], gap - 1, y - dp - .3 * (3 - q), .1, gap + 1, y - dp, .2 + .11 * (q + 1))
def timber(G, m, o, u, n, ln, z, fl, bay=2.5):
    """Dark beams on a light wall, as in an old English house."""
    o, u, n = V(o), V(u), V(n); nb = max(1, round(ln / bay)); w = ln / nb
    def bar(a0, b0, a1, b1, t=.17):
        d = V((a1 - a0, b1 - b0)); d = d / d.length * t / 2; e = V((-d[1], d[0])); c = [(a0 + e[0], b0 + e[1]), (a0 - e[0], b0 - e[1]), (a1 - e[0], b1 - e[1]), (a1 + e[0], b1 + e[1])]; f = lambda q, k: tuple(o + u * q[0] + n * k + V((0, 0, z + q[1]))); G.quad(m['beam'], *[f(q, .07) for q in c])
        for i in range(4): j = (i + 1) % 4; G.quad(m['beam'], f(c[i], 0), f(c[j], 0), f(c[j], .07), f(c[i], .07))
    for f in range(fl):
        b = f * FH; bar(0, b + .1, ln, b + .1, .24); bar(0, b + FH - .1, ln, b + FH - .1, .24); bar(0, b + .85, ln, b + .85, .13)
        for k in range(nb):
            a = k * w
            for q in (a + .09 if k == 0 else a, a + w / 2 - .72, a + w / 2 + .72): bar(q, b, q, b + FH)
            bar(a + .1, b + .9, a + w / 2 - .75, b + FH - .2, .13); bar(a + w - .1, b + .9, a + w / 2 + .75, b + FH - .2, .13); bar(a + w / 2 - .4, b + .15, a + w / 2 - .4, b + .85, .12); bar(a + w / 2 + .4, b + .15, a + w / 2 + .4, b + .85, .12)
        bar(ln - .09, b, ln - .09, b + FH)
def timber_gable(G, m, x0, x1, y, z, h):
    c = (x0 + x1) / 2
    for k in range(-3, 4):
        a = c + k * (x1 - x0) / 8; t = h * (1 - abs(a - c) / ((x1 - x0) / 2)); G.box(m['beam'], a - .08, y - .07, z, a + .08, y, z + t)
    G.box(m['beam'], x0 + .3, y - .08, z, x1 - .3, y, z + .22); q = (x1 - x0) * .27; G.box(m['beam'], c - q, y - .08, z + h * .42, c + q, y, z + h * .42 + .17)
def path(G, m, x0, y0, x1, y1, mt='pave'): G.box(m[mt], x0, y0, .1, x1, y1, .26)
def flowers(G, m, x0, y0, x1, y1, R):
    G.box(m['hedge'], x0, y0, .2, x1, y1, .45)
    for k in range(int((x1 - x0) * (y1 - y0) * 5)): a, b = R.uniform(x0, x1), R.uniform(y0, y1); G.cyl(m['flower'], a, b, .42, .62, .13, 6, .05)
def garage(G, m, R, x, y, w, d, n=2, roof='hip', rh=1.8):
    """Its doors look to the front."""
    G.box(m['W'], x, y, .2, x + w, y + d, 3.3); s = w / n
    for k in range(n): G.box(m['marble'], x + k * s + .2, y - .06, .2, x + (k + 1) * s - .2, y, 2.9); G.box(m['snowy'], x + k * s + .35, y - .1, .2, x + (k + 1) * s - .35, y - .04, 2.7); [G.box(m['frame'], x + k * s + .4, y - .13, .8 + q * .6, x + (k + 1) * s - .4, y - .1, .84 + q * .6) for q in range(3)]
    if roof == 'hip': hip(G, m['R'], x, y, x + w, y + d, 3.3, rh, .5, 0, m['marble'])
    elif roof: gable(G, m, x, y, x + w, y + d, 3.3, rh, 'R', 'W', over=.45, along=roof)
def maple(m, R, x, y, s):
    tree(m, R, x, y, s); o = bpy.context.scene.collection.objects[-1]; o.data = o.data.copy(); o.data.materials[0] = m['red']; o.data.materials[1] = m['red2']
def court(G, m, x, y, r, inner=None): G.cyl(m['pave'], x, y, .1, .27, r, 40)
# ---- Villas: half a block, 29.2 by 14.6 ----
@style('villa', 'tuscan', 'Tuscan villa', 14)
def tuscan(G, m, R):
    extra(m); paints(m, '#d8ab6b', '#a4583c', '#4a5b3c', wn=.12); base(G, m, BK, L, 'lawn')
    house(G, m, R, 4, 7.2, 13, 6, 2 + MORE[0], rh=1.9, o=.8, band='stone'); shutters(G, m, 4, 7.2, 13, .2, 2 + MORE[0]); shutters_side(G, m, 17, 7.2, 0, .2, 0)
    # the square tower with an open room on top
    H = walls(G, m, R, 16.4, 8, 4.8, 4.8, 3 + MORE[0], band='stone'); shutters(G, m, 16.4, 8, 4.8, .2, 3 + MORE[0]); shutters_side(G, m, 21.2, 8, 4.8, .2, 3 + MORE[0])
    for a in (((16.4, 8, 0), (1, 0, 0), (0, -1, 0)), ((21.2, 8, 0), (0, 1, 0), (1, 0, 0)), ((21.2, 12.8, 0), (-1, 0, 0), (0, 1, 0)), ((16.4, 12.8, 0), (0, -1, 0), (-1, 0, 0))): arcade(G, m['W'], *a, 4.8, H, 2.5, 2)
    G.box(m['l3'], 17.4, 9, H, 20.2, 11.8, H + .08); hip(G, m['R'], 16.4, 8, 21.2, 12.8, H + 2.5, 1.5, .7, 0, m['stone'])
    # the covered terrace in front
    arcade(G, m['W'], (5, 5.2, 0), (1, 0, 0), (0, -1, 0), 9, .2, 2.9, 4); arcade(G, m['W'], (14, 5.2, 0), (0, 1, 0), (1, 0, 0), 2, .2, 2.9, 1); G.box(m['stone'], 5, 5.2, .2, 14, 7.2, .3); G.quad(m['R'], (4.6, 4.8, 3.05), (14.4, 4.8, 3.05), (14.4, 7.2, 3.75), (4.6, 7.2, 3.75)); G.quad(m['W'], (14, 5.2, 3.1), (14, 7.2, 3.1), (14, 7.2, 3.7), (14, 7.2, 3.7)); door(G, m, 9.5, 7.2, frame='stone')
    path(G, m, 8.9, .3, 10.1, 5.2, 'stone'); pool(G, m, 17, 2.2, 25, 4.8); loungers(G, m, 26.6, 2.2, 2, 'y')
    if 'wide' in ADDED: house(G, m, R, 21.2, 7.8, 6.2, 5.2, 1, rh=1.5, o=.6, band='stone', lit=.8); shutters(G, m, 21.2, 7.8, 6.2, .2, 1)
    else: G.box(m['stone'], 22.4, 7.2, .1, 28, 12.6, .28)
    for x in () if 'wide' in ADDED else (22.8, 25.2, 27.5): [G.box(m['wood'], x, y, .2, x + .2, y + .2, 2.7) for y in (7.6, 12)]
    for k in range(0 if 'wide' in ADDED else 8): G.box(m['wood'], 22.5, 7.5 + k * .66, 2.7, 28, 7.62 + k * .66, 2.85)
    if 'wide' not in ADDED: G.box(m['wood'], 23.8, 9.4, .9, 26.8, 10.6, 1.0); G.box(m['wood'], 25.1, 9.8, .2, 25.5, 10.2, .9)
    for x, h in ((1.6, 5.6), (3, 5), (15.6, 5.2)): pointed(G, m, x, 5.6 if x < 9 else 3.4, h)
    for y in (8.6, 10.6, 12.8): pointed(G, m, 1.8, y, 6.2)
    flowers(G, m, 1.4, 1.2, 8.2, 2, R); flowers(G, m, 10.8, 1.2, 14.8, 2, R); tree(m, R, 4, 3.4, .5)
@style('villa', 'spanish', 'Spanish villa', 12)
def spanish(G, m, R):
    extra(m); paints(m, '#ece4d3', '#a94a30', '#6d4327'); base(G, m, BK, L, 'lawn'); G.box(m['terra'], 8.4, 1.4, .1, 21, 8, .27)
    house(G, m, R, 2.9, 8, 23.7, 5.5, 1 + MORE[0], rh=1.8, o=.6, band='W'); house(G, m, R, 2.6, 3, 5.8, 10, 2 + MORE[0], rh=2, o=.6, band='W'); house(G, m, R, 21, 4.4, 5.8, 8.4, 1 + MORE[0], rh=2, o=.6, band='W')
    # the arcade around the court
    arcade(G, m['W'], (8.4, 6.2, 0), (1, 0, 0), (0, -1, 0), 12.6, .2, 2.9, 6); G.quad(m['R'], (8.4, 5.8, 3.05), (21, 5.8, 3.05), (21, 8, 3.8), (8.4, 8, 3.8)); door(G, m, 14.7, 8, frame='W')
    # bell wall over the entrance
    u = MORE[0] * FH
    arcade(G, m['W'], (13, 7.6, 0), (1, 0, 0), (0, -1, 0), 3.4, 3.6 + u, 2.4, 1, dp=.6, pier=.8); G.cyl(m['brass'], 14.7, 7.9, 4.5 + u, 5.2 + u, .4, 14, .16)
    for k in range(5): G.box(m['W'], 13 + k * .34, 7.6, 6 + u + k * .22, 16.4 - k * .34, 8.2, 6.22 + u + k * .22)
    # wooden balcony
    G.box(m['wood'], 3.4, 1.9, 3.3, 7.6, 3, 3.48, True); G.box(m['wood'], 3.3, 1.8, 6.1, 7.7, 3, 6.2)
    for k in range(4): G.box(m['wood'], 3.4 + k * 1.34, 1.9, 3.4, 3.55 + k * 1.34, 2.05, 6.1)
    for k in range(14): G.box(m['wood'], 3.4 + k * .3, 1.92, 3.5, 3.46 + k * .3, 1.98, 4.4)
    G.box(m['wood'], 3.4, 1.88, 4.4, 7.6, 2.02, 4.5); G.quad(m['R'], (3.1, 1.5, 6.2), (7.9, 1.5, 6.2), (7.9, 3, 6.75), (3.1, 3, 6.75))
    fountain(G, m, 14.7, 3.8, 1.5); chimney(G, m, 23.4, 10, 3.5 + u, 6.6 + u, 'W')
    for x, y, h in ((10, 2.4, 5.6), (19.4, 2.2, 6.4), (27.8, 2, 5.4), (1.5, 1.6, 4.8)): palm(G, m, R, x, y, h)
    if 'wide' in ADDED: house(G, m, R, 21.5, 1.3, 4.8, 3.6, 1, rh=1.2, o=.5, band='W', lit=.8)
    else: flowers(G, m, 21.4, 1.6, 26.4, 2.6, R); tree(m, R, 24, 3.4, .35)
    wall(G, m, 21, .6, 28.6, .9, .8); wall(G, m, .6, .6, 8.4, .9, .8); hedge(G, m, 28, 3, 28.6, 14, 1.2)
@style('villa', 'island', 'Greek island villa', 12)
def island(G, m, R):
    extra(m); paints(m, '#f0eee8', '#2d6aa8', '#23609f', roof_kind='plain', wn=.03); base(G, m, BK, L, 'pave')
    def cube(x, y, w, d, z, h, win=()):
        G.box(m['W'], x, y, z, x + w, y + d, z + h); t = .28
        for a in ((x, y, x + w, y + t), (x, y + d - t, x + w, y + d), (x, y, x + t, y + d), (x + w - t, y, x + w, y + d)): G.box(m['W'], *a[:2], z + h, *a[2:], z + h + .45)
        G.flat(m['snowy'], x + t, y + t, x + w - t, y + d - t, z + h + .02)
        for side, a, b, ww, hh in win:
            for s2 in ((side, 'back' if side == 'f' else 'left') if kit.BACK[0] else (side,)):
                if s2 in ('f', 'back'):
                    q = y if s2 == 'f' else y + d; e = -1 if s2 == 'f' else 1; lo, hi = sorted((q, q + e * .06)); G.box(m['D'], x + a - .12, lo, z + b - .12, x + a + ww + .12, hi, z + b + hh + .12); lo, hi = sorted((q, q + e * .1)); G.box(m['l2' if R.random() < .5 else 'gb'], x + a, lo, z + b, x + a + ww, hi, z + b + hh)
                else:
                    q = x + w if s2 == 'r' or s2 == side else x; e = 1 if q > x else -1; lo, hi = sorted((q, q + e * .06)); G.box(m['D'], lo, y + a - .12, z + b - .12, hi, y + a + ww + .12, z + b + hh + .12); lo, hi = sorted((q, q + e * .1)); G.box(m['l2' if R.random() < .5 else 'gb'], lo, y + a, z + b, hi, y + a + ww, z + b + hh)
    cube(2, 6.4, 9.6, 7.2, .2, 3.4, [('f', 1, .9, 1, 1.4), ('f', 7.4, .9, 1, 1.4)]); cube(11.6, 7.4, 8, 6.2, .2, 3.4, [('f', 5.4, .3, 2, 2.4)]); cube(19.6, 5.6, 7.4, 8, .2, 3.1, [('f', 1, .3, 2.2, 2.4), ('f', 4.6, .9, 1.2, 1.4), ('r', 1.6, .9, 1, 1.4), ('r', 4.8, .9, 1, 1.4)])
    cube(3.2, 8, 6.4, 5.2, 3.6, 3.1, [('f', 1, .8, 1, 1.4), ('f', 4, .8, 1, 1.4), ('r', 2, .3, 1.2, 2.1)]); cube(12.4, 9, 6, 4.4, 3.6, 3, [('f', 1, .3, 1.8, 2.2), ('f', 4, .9, 1, 1.3), ('r', 1.6, .9, 1, 1.3)])
    u = 3 * MORE[0]
    if u: cube(3.2, 8, 6.4, 5.2, 6.7, 3, [('f', 1, .8, 1, 1.4), ('f', 4, .8, 1, 1.4), ('r', 2, .8, 1.2, 1.4)]); cube(13.2, 9.4, 4.4, 3.8, 6.6, 2.8, [('f', 1.4, .3, 1.6, 2.1), ('r', 1.4, .9, 1, 1.2)])
    for x, y, z, r in ((6.4, 10.6, 6.7 + u, 2.2), (23.3, 10.2, 3.3, 2.5)): G.cyl(m['W'], x, y, z, z + 1, r + .12, 36); dome(G, m['R'], x, y, z + 1, r, .92); G.cyl(m['snowy'], x, y, z + 1 + r * .9, z + 1.5 + r * .9, .22, 10, .05)
    door(G, m, 6.4, 6.4, w=1.6, h=2.5, frame='W', lamps=False)
    # white steps up to the terrace
    for k in range(9): G.box(m['W'], 11.7 + k * .46, 5.9, .2, 12.16 + k * .46, 7.4, .2 + (k + 1) * .38)
    pool(G, m, 9.4, 1.7, 22, 4.2); cube(23.2, 1.3, 4.4, 4.3, .2, 3, [('f', 1.2, .3, 2, 2.4), ('r', 1.4, .9, 1.4, 1.4)]) if 'wide' in ADDED else loungers(G, m, 23.4, 1.6, 3, 'y'); loungers(G, m, 20.4, 6.4, 2, 'x', 3.4)
    for p in ((1.4, 4.6), (18.6, 6.7)) + (() if 'wide' in ADDED else ((27.9, 5),)): G.cyl(m['terra'], *p, .2, .8, .3, 12, .42); G.cyl(m['flower'], *p, .8, 1.6, .55, 10, .25)
    G.box(m['flower'], 10.7, 6.2, 2.2, 11.55, 6.4, 3.7); G.box(m['flower'], 8.8, 6.15, 2.9, 11, 6.4, 3.75); tree(m, R, 2.6, 2.8, .42); tree(m, R, 27.4, 3.6 + 9.4, .5); wall_low = [(.5, .5, 28.7, .85), (28.35, .85, 28.7, 14.1)]
    for a in wall_low: G.box(m['W'], *a[:2], .2, *a[2:], 1)
@style('villa', 'farmhouse', 'Modern farmhouse', 12)
def farmhouse(G, m, R):
    extra(m); paints(m, '#e9e7e0', '#2b2f35', '#b1552f', roof_kind='metal', wn=.03); base(G, m, BK, L, 'lawn')
    def battens(x, y, w, d, z, h):
        for k in range(int(w / .62)): G.box(m['W'], x + k * .62, y - .045, z, x + k * .62 + .07, y, z + h)
        for k in range(int(d / .62)): G.box(m['W'], x + w, y + k * .62, z, x + w + .045, y + k * .62 + .07, z + h)
    k = dict(fr='frame', st='big', band=None, lit=.5)
    H = house(G, m, R, 9, 6.6, 9.6, 7, 2 + MORE[0], 'x', 3.3, **k); battens(9, 6.6, 9.6, 7, H - .4, .4)
    H = house(G, m, R, 3.4, 5.2, 6.4, 8.3, 2 + MORE[0], 'y', 3.6, **k); G.box(m['frame'], 5.5, 5.12, H + .2, 7.7, 5.2, H + 1.9); G.box(m['l2'], 5.6, 5.08, H + .3, 7.6, 5.14, H + 1.8); G.box(m['frame'], 6.55, 5.05, H + .3, 6.65, 5.1, H + 1.8)
    house(G, m, R, 18.6, 7.4, 7.6, 6.2, 1 + ('wide' in ADDED), 'x', 2.6, **k); battens(18.6, 7.4, 7.6, 6.2, 3, .5); 
    porch(G, m, 9.9, 18.5, 6.6, 2.3, n=5, gap=13.8, post='snowy'); door(G, m, 13.8, 6.6, .55, frame='snowy')
    u = MORE[0] * FH; a, b, c = 8.6 + u, 9.4 + u, 9.3 + u
    for x in (14.6, 11.2): G.box(m['snowy'], x, 6.9, 7.4 + u, x + 1.6, 8.6, a); G.box(m['l2'], x + .25, 6.86, 7.6 + u, x + 1.35, 6.9, 8.4 + u); G.quad(m['R'], (x - .15, 6.7, a), (x + .8, 6.7, b), (x + .8, 9.2, b), (x - .15, 9.2, a)); G.quad(m['R'], (x + .8, 6.7, b), (x + 1.75, 6.7, a), (x + 1.75, 9.2, a), (x + .8, 9.2, b)); G.quad(m['snowy'], (x, 6.89, a), (x + 1.6, 6.89, a), (x + .8, 6.89, c), (x + .8, 6.89, c))
    for q in (19.2, 22.6): G.box(m['frame'], q, 7.3, .2, q + 2.9, 7.4, 2.9); G.box(m['wood'], q + .12, 7.22, .2, q + 2.78, 7.32, 2.75); G.box(m['l3'], q + .3, 7.18, 2, q + 2.6, 7.24, 2.5)
    G.box(m['ashlar'], 17.6, 10, 7, 18.8, 11, 11 + u); G.box(m['path'], 19, .4, .1, 25.8, 7.3, .26); car(G, m, 21, 3.6, 'y', 5); path(G, m, 13, .4, 14.6, 4.2, 'stone')
    hedge(G, m, .8, .8, 12.4, 1.3, .8); hedge(G, m, 15.2, .8, 18.6, 1.3, .8); flowers(G, m, 3.4, 4, 9.4, 4.8, R)
    for p in ((2.2, 3, .6), (27.4, 4, .8), (27.7, 9.4, .8), (1.6, 11, .7), (10.8, 2.8, .4)): tree(m, R, *p)
@style('villa', 'japanese', 'Japanese garden villa', 11)
def japanese(G, m, R):
    extra(m); paints(m, '#e2d8c2', '#3c4650', '#6d3f28'); base(G, m, BK, L, 'lawn')
    def room(x, y, w, d, z, h, o=1.3, rh=1.7):
        G.box(m['beam'], x - .7, y - .9, z - .1, x + w + .7, y + d + .3, z + .25); G.box(m['W'], x, y, z + .25, x + w, y + d, z + h); n = round(w / 1.6); s = w / n
        for f, count, size in (('f', n, s), ('r', round(d / 1.6), d / round(d / 1.6))) + ((('b', n, s), ('l', round(d / 1.6), d / round(d / 1.6))) if kit.BACK[0] else ()):
            for k in range(count):
                lamp = 'paper' if (k * 5 + int(x)) % 4 != 1 else 'W'; a = k * size
                def bx(mt, a0, a1, b0, b1, e):
                    if f == 'f': G.box(mt, x + a0, y - e, b0, x + a1, y, b1)
                    elif f == 'b': G.box(mt, x + a0, y + d, b0, x + a1, y + d + e, b1)
                    elif f == 'r': G.box(mt, x + w, y + a0, b0, x + w + e, y + a1, b1)
                    else: G.box(mt, x - e, y + a0, b0, x, y + a1, b1)
                bx(m[lamp], a + .1, a + size - .1, z + .3, z + 2.4, .05); bx(m['beam'], a - .06, a + .08, z + .25, z + h, .12)
                if lamp == 'paper': [bx(m['beam'], a + .1 + q * (size - .2) / 3, a + .14 + q * (size - .2) / 3, z + .3, z + 2.4, .08) for q in (1, 2)]; [bx(m['beam'], a + .1, a + size - .1, z + .3 + q * .5, z + .34 + q * .5, .08) for q in range(1, 4)]
                bx(m['beam'], a, a + size, z + 2.4, z + 2.52, .12)
        T = z + h; hip(G, m['R'], x, y, x + w, y + d, T, rh * .55, o, .5, m['beam']); return T
    T = room(3, 7.6, 14, 5.6, .5, 3.2); gable(G, m, 6.4, 8.6, 13.6, 12.2, T + .85, 1.5, 'R', 'W', over=.6)
    room(17.6, 8.8, 8, 4.4, .5, 3); T = room(5.4, 8.4, 8.4, 4.2, 4.3, 2.8, 1.2)
    if MORE[0]: T = room(6.6, 9.1, 6, 3, 7.8, 2.6, 1.1)
    gable(G, m, 7, 9, 12.2, 12, T + .8, 1.4, 'R', 'W', over=.6); door(G, m, 15.4, 7.6, .75, 1.9, 2.3, frame='beam', lamps=False); side = 'wide' in ADDED
    if side: room(2.6, 2.6, 5, 5, .5, 2.8, .9)
    # pond, bridge, stone garden
    for x, y, r in ((21.6, 4.4, 2.6), (24.4, 5.2, 2.1), (19.2, 3.8, 1.9)): G.cyl(m['rock'], x, y, .1, .3, r + .35, 24); G.cyl(m['pool'], x, y, .1, .33, r, 28)
    for k in range(7): t = k / 6; G.box(m['red'], 21.2, 1.6 + k * .78, .35 + math.sin(t * math.pi) * .8, 22.4, 2.4 + k * .78, .5 + math.sin(t * math.pi) * .8)
    g = 9 if side else 1.4; G.box(m['rake'], g, 1.4, .1, 11.8, 5.2, .26)
    for k in range(9): G.box(m['paint'], g + .2, 1.7 + k * .4, .26, 11.6, 1.76 + k * .4, .275)
    for x, y, r in ((10.2, 3.6, .7) if side else (3.6, 3.6, .7), (10.8, 2.6, .4) if side else (4.6, 3, .45), (11, 4.4, .4) if side else (8.8, 2.8, .8), (17.6, 5.6, .5), (26.6, 3.6, .6), (23.4, 7.1, .45)): G.cyl(m['rock'], x, y, .1, r * 1.3, r, 7, r * .55)
    for k in range(5): G.cyl(m['stone'], 15.3 + (k % 2) * .3, 1.2 + k * 1.15, .1, .3, .45, 9)
    for x, y in ((13.2, 5.2), (18, 7)): G.box(m['rock'], x, y, .1, x + .3, y + .3, 1.1); G.box(m['l1'], x - .08, y - .08, 1.1, x + .38, y + .38, 1.5); G.cyl(m['rock'], x + .15, y + .15, 1.5, 1.95, .5, 4, .05)
    maple(m, R, 26.8, 8, .72); maple(m, R, 12.8, 2.6, .5); side or tree(m, R, 1.8, 7, .55); pine(G, m, 27.6, 12.8, 6); pine(G, m, 1.6, 12.6, 6)
    for k in range(18): G.box(m['wood'], .6 + k * .6, .6, .2, 1.16 + k * .6, .68, 1.6)
@style('villa', 'beach', 'Beach house', 12)
def beach(G, m, R):
    extra(m); paints(m, '#8fb0bd', '#a9b0b4', '#d8a13c', roof_kind='metal', wn=.05); base(G, m, BK, L, 'sand'); z = 2.4
    for x in (4.4, 8, 11.6, 15.2, 18.8, 22.4): [G.box(m['wood'], x, y, .1, x + .35, y + .35, z) for y in (4.4, 8.8, 12.8)]
    G.box(m['deck'], 3.6, 3.8, z, 24, 13.8, z + .3, True)
    def boards(x, y, w, d, z0, h):
        for k in range(int(h / .3)): G.box(m['W'], x - .03, y - .03, z0 + k * .3, x + w + .03, y + d, z0 + k * .3 + .05)
    k = dict(st='big', fr='framew', band=None, lit=.5, z=z + .3)
    house(G, m, R, 5, 6.8, 11, 6.4, 2 + MORE[0], 'x', 2.6, **k); house(G, m, R, 7.4, 5.8, 5.4, 7, 2 + MORE[0], 'y', 2.8, **k); house(G, m, R, 16, 7.2, 6.6, 6, 1 + ('wide' in ADDED), 'x', 2.4, **k)
    H = z + .3 + (2 + MORE[0]) * FH; G.box(m['framew'], 9.1, 5.7, H + .2, 11.1, 5.8, H + 1.5); G.box(m['l2'], 9.2, 5.66, H + .3, 11, 5.72, H + 1.4)
    def rail(x0, y0, x1, y1, zz):
        n = int(max(x1 - x0, y1 - y0) / .5)
        for q in range(n + 1): a, b = x0 + (x1 - x0) * q / n, y0 + (y1 - y0) * q / n; G.box(m['snowy'], a - .04, b - .04, zz, a + .04, b + .04, zz + 1)
        G.box(m['snowy'], x0 - .06, y0 - .06, zz + 1, x1 + .06, y1 + .06, zz + 1.1)
    rail(3.7, 3.9, 14.6, 3.9, z + .3); rail(17, 3.9, 23.9, 3.9, z + .3); rail(23.9, 3.9, 23.9, 13.7, z + .3)
    if kit.BACK[0]: rail(3.7, 3.9, 3.7, 13.7, z + .3); rail(3.7, 13.7, 23.9, 13.7, z + .3)
    for q in range(9): G.box(m['deck'], 14.7, 1.3 + q * .3, .1, 16.9, 1.65 + q * .3, .2 + (q + 1) * .28)
    door(G, m, 14.7, 6.8, z + .3, 1.5, 2.6, frame='snowy', lamps=False); loungers(G, m, 18.2, 4.4, 3, 'x', z + .3); G.cyl(m['wood'], 22.4, 5.2, z + .3, z + 2.7, .05, 6); G.cyl(m['navy'], 22.4, 5.2, z + 2.5, z + 3.2, 1.3, 12, .05)
    pool(G, m, 25.6, 3.2, 28, 10.4, wood=True); chimney(G, m, 19.6, 11, 6, 9.6 + FH * ('wide' in ADDED), 'ashlar')
    for x, y, h in ((2.2, 2.4, 6), (1.8, 9, 6.8), (20.4, 1.8, 5.4), (27.6, 12.8, 6.6), (24.8, 1.6, 4.8)): palm(G, m, R, x, y, h)
    for k in range(40): a, b = R.uniform(.8, 28.4), R.uniform(.8, 2.2); G.cyl(m['leaf2'], a, b, .15, R.uniform(.5, .9), .2, 5, .02)
    G.box(m['snowy'], 5, 1.4, .3, 7.2, 1.9, .5); G.box(m['terra'], 9.2, 1.5, .25, 11.6, 2.1, .42)
# ---- Mansions: a whole block, 29.2 by 29.2 ----
def garden(G, m, R, c=BK / 2, gap=4): base(G, m, BK, BK, 'lawn'); around(G, m, BK, BK, c, gap)
@style('mansion', 'chateau', 'French château', 21)
def chateau(G, m, R):
    extra(m); paints(m, '#dccfae', '#46566a', '#23405f', wn=.06); garden(G, m, R); c = BK / 2
    H = house(G, m, R, 7, 15.6, BK - 14, 9, 2 + MORE[0], rh=4.6, flat=.55, o=.35); shutters(G, m, 7, 15.6, 3.8, .2, 0)
    # the middle part stands out and up
    J = house(G, m, R, c - 3, 14.2, 6, 10, 3 + MORE[0], rh=4.2, flat=.45, o=.35)
    for x in (9, 20.2): [dormer(G, m, x + q, 15.9, H + .4, 'y', 'R') for q in (-.6, 1.6) if abs(x + q - c) > 3.6]
    for y in (18, 21.4): dormer(G, m, BK - 7.3, y, H + .4, 'x', 'R')
    dormer(G, m, c, 14.6, J + .4, 'y', 'R')
    for x, y in ((6.6, 15.4), (BK - 6.6, 15.4), (6.6, 24.6), (BK - 6.6, 24.6)): tower(G, m, x, y, 2.3, .2, 8.6 + MORE[0] * FH, 6.4)
    G.box(m['stone'], c - 3.4, 11.6, .1, c + 3.4, 14.2, .5); G.box(m['stone'], c - 2.8, 12.2, .5, c + 2.8, 14.2, .8); door(G, m, c, 14.2, .8, 2, 3)
    for x in (c - 1.7, c + 1.5): G.box(m['marble'], x, 13.7, .8, x + .3, 14.2, 4.2)
    G.box(m['marble'], c - 2, 13.4, 4.2, c + 2, 14.2, 4.5, True); G.box(m['frame'], c - 1.9, 13.42, 4.5, c + 1.9, 13.48, 5.4)
    chimney(G, m, 11, 20, H + 2, H + 6.6, 'W'); chimney(G, m, 18, 20, H + 2, H + 6.6, 'W')
    path(G, m, c - 2, .3, c + 2, 5); court(G, m, c, 8, 4.4); fountain(G, m, c, 8, 1.7)
    # the formal garden: low hedges in patterns
    if 'wide' in ADDED: house(G, m, R, 22, 17.8, 5.6, 4.4, 1, rh=2.4, flat=.4, o=.35, lit=.8)
    pool(G, m, 3.6, 4, 8.4, 9.4); loungers(G, m, 3.8, 10.8, 3, 'x')
    for x0 in (c + 5.6,):
        for a in ((0, 0, 6, .45), (0, 6.6, 6, 7.05), (0, 0, .45, 7), (5.55, 0, 6, 7), (2.75, .4, 3.2, 6.6), (.4, 3.3, 5.6, 3.75)): hedge(G, m, x0 + a[0], 3.6 + a[1], x0 + a[2], 3.6 + a[3], .55)
        for a in (1.6, 4.4): [G.cyl(m['hedge'], x0 + a, 3.6 + b, .2, 1.9, .55, 10, .05) for b in (1.9, 5.2)]
    for p in ((2.2, 13, .8), (2.4, 19, .9), (2.4, 27, 1), (27, 13.4, .8),  (26.8, 27, 1), (c, 27.4, .9)): tree(m, R, *p)
    if 'wide' not in ADDED: tree(m, R, 27, 20, .9)
    car(G, m, c + 1, 3, 'y', 0)
@style('mansion', 'tudor', 'Tudor manor', 18)
def tudor(G, m, R):
    extra(m); paints(m, '#e3d7bd', '#5a4a42', '#3c5a3e', wn=.08); garden(G, m, R, 12.4); m2 = dict(wl='redbrick', band=None)
    def part(x, y, w, d, up, along, rh, front=True):
        H = walls(G, m, R, x, y, w, d, 1, fr='frame', **m2); j = .35; G.box(m['beam'], x - j, y - j, H - .1, x + w + j, y + d + j, H + .18, True); z = H + .18
        J = walls(G, m, R, x - j, y - j, w + 2 * j, d + 2 * j, up, z=z, fr='frame', band=None); timber(G, m, (x - j, y - j, 0), (1, 0, 0), (0, -1, 0), w + 2 * j, z, up); timber(G, m, (x + w + j, y - j, 0), (0, 1, 0), (1, 0, 0), d + 2 * j, z, up)
        if kit.BACK[0]: timber(G, m, (x + w + j, y + d + j, 0), (-1, 0, 0), (0, 1, 0), w + 2 * j, z, up); timber(G, m, (x - j, y + d + j, 0), (0, -1, 0), (-1, 0, 0), d + 2 * j, z, up)
        gable(G, m, x - j, y - j, x + w + j, y + d + j, J, rh, 'R', 'W', over=.5, along=along)
        if along == 'y': timber_gable(G, m, x - j, x + w + j, y - j, J, rh)
        else:
            c = y + d / 2; [G.box(m['beam'], x + w + j, c + k * .95 - .08, J, x + w + j + .07, c + k * .95 + .08, J + rh * max(0, 1 - abs(k * .95) / (d / 2 + j))) for k in range(-3, 4)]
        return J
    J = part(5.4, 16.6, 17.6, 8, 1 + MORE[0], 'x', 4.8); part(4, 14, 6, 8, 1 + MORE[0], 'y', 4.6); part(18.4, 13.4, 6, 9, 1 + MORE[0], 'y', 4.8); part(12, 15, 4.6, 6, 1 + MORE[0], 'y', 3.6)
    door(G, m, 14.3, 15, .2, 1.8, 2.7, frame='ashlar'); G.box(m['ashlar'], 13, 13.2, .1, 15.6, 15, .4)
    for x, y in ((9.8, 21), (17.4, 21), (21.6, 24.6)): chimney(G, m, x, y, J - 1, J + 7, w=1.3, d=1.0); G.box(m['redbrick'], x - .15, y - .15, J + 6.2, x + 1.45, y + 1.15, J + 6.6)
    path(G, m, 10.6, .3, 14.2, 5.6, 'gravel'); G.cyl(m['gravel'], 13.4, 8.6, .1, .27, 4.4, 36); G.cyl(m['hedge'], 13.4, 8.6, .2, .9, 1.7, 24); flowers(G, m, 12.8, 8, 14, 9.2, R); path(G, m, 14.2, 12, 14.8, 13.4, 'gravel')
    garage(G, m, R, 23.6, 21.6, 4, 5.2, 1, 'y', 2.4)
    if 'wide' in ADDED: house(G, m, R, 24.4, 14.6, 3.6, 6.4, 1, 'y', 2.6, band=None, fr='frame', lit=.8); timber(G, m, (24.4, 14.6, 0), (1, 0, 0), (0, -1, 0), 3.6, .2, 1); timber(G, m, (28, 14.6, 0), (0, 1, 0), (1, 0, 0), 6.4, .2, 1); timber_gable(G, m, 24.4, 28, 14.6, .2 + FH, 2.6)
    pool(G, m, 3.2, 4.2, 8.4, 8.8); loungers(G, m, 3.6, 10, 3, 'x')
    for x0 in (19,):
        for k in range(4): hedge(G, m, x0 + k * 1.7, 4, x0 + k * 1.7 + .5, 9.4, .7); flowers(G, m, x0 + k * 1.7 + .55, 4.3, x0 + k * 1.7 + 1.15, 9.1, R) if k < 3 else None
    for p in ((2.4, 12, .9), (2.4, 20.6, 1), (3, 27, 1.1), (14, 27.4, .9), (27, 12.4, .85),  (26.6, 5, .8)): tree(m, R, *p)
    if 'wide' not in ADDED: tree(m, R, 27.2, 18, .7)
    car(G, m, 16.4, 8, 'y', 4)
@style('mansion', 'victorian', 'Victorian mansion', 20)
def victorian(G, m, R):
    extra(m); paints(m, '#6f8fa6', '#5b4a52', '#7a2f35', wn=.05); base(G, m, BK, BK, 'lawn'); fz = 1.0
    G.box(m['ashlar'], 6.8, 13, .1, 22.2, 24.6, fz)
    k = dict(z=fz, band='snowy', fr='framew'); H = house(G, m, R, 7, 15, 14.4, 9.4, 2 + MORE[0], 'x', 5, **k); house(G, m, R, 7.6, 13.2, 5.8, 10, 2 + MORE[0], 'y', 5, **k); house(G, m, R, 13.6, 16, 9.4, 6.4, 2 + MORE[0], 'x', 4.4, **k)
    # fancy boards under the front gable, and a round window
    for q in range(9): t = q / 8; G.box(m['snowy'], 7.5 + t * 5.9, 12.65, H - .4 + (1 - abs(t - .5) * 2) * 4.6, 7.62 + t * 5.9, 12.75, H + (1 - abs(t - .5) * 2) * 4.7)
    G.box(m['snowy'], 9.6, 13.1, H + 1, 11.4, 13.2, H + 2.7); G.box(m['l1'], 9.8, 13.05, H + 1.2, 11.2, 13.12, H + 2.5)
    # the corner tower
    tower(G, m, 20.8, 15.4, 2.7, fz, 10.2 + MORE[0] * FH, 6.6, rows=(1, 4.3, 7.5, 10.8), n=10, turn=.5); G.cyl(m['snowy'], 20.8, 15.4, fz + 3.2, fz + 3.45, 2.85, 36); [G.cyl(m['snowy'], 20.8, 15.4, fz + 6.6 + q * FH, fz + 6.85 + q * FH, 2.85, 36) for q in range(1 + MORE[0])]
    # the porch goes around the front and the tower
    porch(G, m, 13.4, 24.4, 13, 2.6, fz, 2.7, 8, post='snowy', gap=15.6); G.box(m['deck'], 21.4, 13, .2, 24.4, 20, fz); G.quad(m['R'], (24.7, 10.4, fz + 2.9), (24.7, 20.2, fz + 2.9), (22, 20.2, fz + 3.8), (22, 13, fz + 3.8)); G.box(m['snowy'], 21.4, 13, fz + 2.7, 24.5, 20.1, fz + 2.92, True)
    for y in (13.4, 15.6, 17.8, 19.8): G.box(m['snowy'], 24.1, y, fz, 24.28, y + .18, fz + 2.7)
    for q in range(17): G.box(m['snowy'], 24.18, 10.6 + q * .56, fz, 24.24, 10.66 + q * .56, fz + .85)
    G.box(m['snowy'], 24.15, 10.5, fz + .85, 24.27, 20, fz + .95); door(G, m, 15.6, 16, fz, 1.7, 2.7, frame='snowy')
    for x in range(12): G.cyl(m['frame'], 9.4 + x * 1.0, 19.7, H + 5.1, H + 5.7, .05, 5, .01)
    chimney(G, m, 8.4, 20.6, H + 1, H + 7.4); chimney(G, m, 17, 21, H + 1, H + 7)
    path(G, m, 14.8, .3, 16.4, 9.6, 'redbrick'); garage(G, m, R, 23.4, 22.6, 4.8, 5.4, 1, 'y', 2.6); path(G, m, 24, .3, 27.4, 9, 'path')
    for x in range(36): a = .7 + x * .78; [G.box(m['snowy'], a, .55, .2, a + .1, .62, 1.3)] if abs(a - 15.6) > 1.2 and not 24 < a < 27.3 else None
    for a in ((.6, 14.4), (16.8, 23.9), (27.4, 28.6)): G.box(m['snowy'], a[0], .56, .95, a[1], .62, 1.05); G.box(m['snowy'], a[0], .56, .4, a[1], .62, .5)
    G.box(m['snowy'], 28.54, .6, .95, 28.6, 28.6, 1.05); [G.box(m['snowy'], 28.54, .7 + x * .78, .2, 28.6, .8 + x * .78, 1.3) for x in range(36)]
    G.cyl(m['snowy'], 5.6, 6.4, .1, .6, 2.3, 8)
    for q in range(8): a = math.pi * (q + .5) / 4; G.cyl(m['snowy'], 5.6 + 2 * math.cos(a), 6.4 + 2 * math.sin(a), .6, 3, .09, 6)
    G.cyl(m['R'], 5.6, 6.4, 3, 4.8, 2.7, 8, .05)
    flowers(G, m, 9.2, 10.6, 13, 12, R); flowers(G, m, 11, 2, 14, 3, R); pool(G, m, 17.8, 2.6, 22.4, 7.6); car(G, m, 25.7, 6, 'y', 4)
    for p in ((3, 21, 1.1),  (6, 27, 1.1), (16, 27.2, 1), (10.6, 6.6, .7),  (2.8, 2.8, .6)): tree(m, R, *p)
    if 'wide' in ADDED: G.box(m['ashlar'], 1.4, 11.4, .1, 7.4, 17.4, fz); house(G, m, R, 1.6, 11.6, 6, 5.6, 1, 'y', 2.8, lit=.8, z=fz, band='snowy')
    else: tree(m, R, 3, 13, 1)
@style('mansion', 'shingle', 'Seaside shingle mansion', 17)
def shingled(G, m, R):
    extra(m); paints(m, '#a08c70', '#6a665f', '#274a6d', 'brick', wn=.16); base(G, m, BK, BK, 'lawn')
    def gambrel(x, y, w, d, fl):
        # a barn-like roof with two slopes, the gable to the front
        H = walls(G, m, R, x, y, w, d, fl, band='snowy'); c = x + w / 2; o = .45; p = [(x - o, H - .2), (x + w * .2, H + 3), (c, H + 4.6), (x + w * .8, H + 3), (x + w + o, H - .2)]
        for i in range(4): a, b = p[i], p[i + 1]; ln = math.dist(a, b); G.quad(m['R'], (b[0], y - o, b[1]), (a[0], y - o, a[1]), (a[0], y + d + o, a[1]), (b[0], y + d + o, b[1]), [(0, ln), (0, 0), (d, 0), (d, ln)])
        for yy, e in ((y, -o),) + (((y + d, o),) if kit.BACK[0] else ()):
            G.quad(m['W'], (x, yy, H), (x + w, yy, H), (x + w * .8, yy, H + 3), (x + w * .2, yy, H + 3), [(0, 0), (w, 0), (w * .8, 3), (w * .2, 3)]); G.quad(m['W'], (x + w * .2, yy, H + 3), (x + w * .8, yy, H + 3), (c, yy, H + 4.5), (c, yy, H + 4.5), [(0, 3), (w * .6, 3), (w * .3, 4.5), (w * .3, 4.5)])
            for i in range(4): a, b = p[i], p[i + 1]; G.quad(m['snowy'], (a[0], yy + e, a[1] - .32), (b[0], yy + e, b[1] - .32), (b[0], yy + e, b[1]), (a[0], yy + e, a[1]))
        for q in (-1.5, .1): G.box(m['snowy'], c + q, y - .08, H + .6, c + q + 1.4, y, H + 2.6); G.box(m['l1' if q < 0 else 'gb'], c + q + .13, y - .12, H + .73, c + q + 1.27, y - .06, H + 2.47)
        return H
    H = house(G, m, R, 6, 16.4, 17.6, 8, 1 + MORE[0], 'x', 5, band='snowy', o=.6); gambrel(4.2, 14, 6.6, 10.6, 1 + MORE[0]); gambrel(18.6, 14, 6.6, 10.6, 1 + MORE[0])
    for x in (12.2, 14.7, 17.2): dormer(G, m, x, 17, H + .6, 'y', 'R')
    porch(G, m, 10.9, 18.5, 16.4, 2.8, n=6, gap=14.7, post='snowy'); door(G, m, 14.7, 16.4, .55, frame='snowy'); chimney(G, m, 11.4, 20.4, H + 2, H + 7, 'ashlar', 1.4, 1.1); chimney(G, m, 16.8, 20.4, H + 2, H + 7, 'ashlar', 1.4, 1.1)
    tower(G, m, 25.6, 24.4, 2, .2, 6.4 + MORE[0] * FH, 3.6, rows=(1.2, 4.2, 7.5))
    G.cyl(m['path'], 14.7, 9.2, .1, .27, 4.2, 40); G.cyl(m['lawn'], 14.7, 9.2, .1, .3, 2, 30); tree(m, R, 14.7, 9.2, .5); path(G, m, 13, .3, 16.4, 5.4, 'path'); path(G, m, 14, 13, 15.4, 13.6, 'path')
    pool(G, m, 20.6, 4, 26.6, 8.4); house(G, m, R, 19.6, 10.2, 5.4, 4, 1, rh=1.3, o=.5, band='snowy', lit=.8) if 'wide' in ADDED else loungers(G, m, 20.8, 10.2, 4, 'x'); G.box(m['green'], 2.4, 3.6, .1, 9.6, 11.6, .24)
    for a in ((2.9, 4.2, 9.1, 4.3), (2.9, 10.9, 9.1, 11), (2.9, 4.2, 3, 11), (9, 4.2, 9.1, 11), (5.95, 4.2, 6.05, 11)): G.box(m['paint'], a[0], a[1], .2, a[2], a[3], .26)
    G.box(m['white'], 2.6, 7.55, .3, 9.4, 7.61, 1.2)
    for a in ((.7, .7, 12.4, 1.8), (17, .7, 28.4, 1.8), (27.4, 1.8, 28.4, 28.4)): hedge(G, m, *a, 1.6)
    for k in range(9): G.cyl(m['clapb'], 11.4 + k * .8, 13, .2, .8, .42, 9, .2) if abs(11.4 + k * .8 - 14.7) > 1.2 else None
    for p in ((2.4, 14, .9), (2.4, 21, 1), (4, 27, 1.1), (14.6, 27.2, 1), (24, 27.6, .8), (19, 3.2, .5)): tree(m, R, *p)
    car(G, m, 17.6, 8.6, 'y', 5)
@style('mansion', 'glass', 'Glass mansion', 14)
def glass(G, m, R):
    extra(m); paints(m, '#e4e2dc', '#4b4f54', '#8a5a34', roof_kind='plain', wn=.04); base(G, m, BK, BK, 'lawn')
    def floor(x, y, w, d, z, st='cwd', o=1.6):
        # a floor of glass between two thin slabs
        G.box(m['W'], x - o, y - o, z, x + w + o, y + d + o, z + .4, True); n = lambda ln: max(2, round(ln / 2.2))
        for a0, a1, side in ((x, x + w, 'f'), (y, y + d, 'r')) + (((x, x + w, 'b'), (y, y + d, 'l')) if kit.BACK[0] else ()):
            c = n(a1 - a0); s = (a1 - a0) / c
            for k in range(c):
                r = R.random(); g = m['l1' if r < .22 else 'l2' if r < .5 else 'l3' if r < .62 else 'gb']; p, q = a0 + k * s, a0 + (k + 1) * s; e = .08
                box = {'f': lambda a, b, t: (a, y - t, b, y + .02), 'b': lambda a, b, t: (a, y + d - .02, b, y + d + t), 'r': lambda a, b, t: (x + w - .02, a, x + w + t, b), 'l': lambda a, b, t: (x - t, a, x + .02, b)}[side]
                b = box(p, q, 0); G.box(g, b[0], b[1], z + .4, b[2], b[3], z + 3.5); b = box(p - .04, p + .05, e); G.box(m['frame'], b[0], b[1], z + .4, b[2], b[3], z + 3.5)
        G.box(m['dark'], x + .1, y + .1, z + .4, x + w - .1, y + d - .1, z + 3.5); return z + 3.5
    z = floor(6, 14.6, 17.4, 10, .2); G.box(m['wood'], 9.6, 14.45, .6, 13, 14.6, 3.7); door(G, m, 11.3, 14.45, .6, 2, 2.9, frame='wood', lamps=False)
    z = floor(9.4, 12.2, 16.6, 9.6, z, o=1.2); G.box(m['wood'], 9.3, 12, z - 3.1, 13, 12.2, z)
    z2 = floor(12, 14.4, 9, 7, z, o=1.4)
    if MORE[0]: z2 = floor(12.6, 14.8, 7.8, 6.2, z2, o=1.8)
    G.box(m['W'], 10.4, 12.8, z2, 22.6, 23, z2 + .45, True); G.box(m['R'], 10.8, 13.2, z2 + .45, 22.2, 22.6, z2 + .52)
    for a in ((8.3, 11.1, 10.4, 11.16), (22.6, 11.1, 27.1, 11.16), (27.04, 11.1, 27.1, 22.9)): G.box(m['glassrail'], a[0], a[1], z + .4, a[2], a[3], z + 1.4)
    loungers(G, m, 23.2, 13, 3, 'y', z + .4); G.box(m['deck'], 22.8, 12, z + .4, 26.6, 22, z + .44)
    for x in (24.6,): [G.box(m['W'], x, y, .2, x + .4, y + .4, 3.8) for y in (11.4, 15.5, 20.6)]
    # the long pool with a bridge, a fire pit and a three-car garage
    pool(G, m, 4.4, 5.4, 22.4, 9); G.box(m['W'], 10.5, 3.6, .3, 12.3, 13, .55); side = 'wide' in ADDED
    if side: q = floor(23.8, 4.4, 3, 6, .2, o=.5); G.box(m['W'], 23.2, 3.8, q, 27.4, 11, q + .4, True); G.box(m['R'], 23.5, 4.1, q + .4, 27.1, 10.7, q + .46)
    else: G.cyl(m['stone'], 25.6, 6.6, .1, .32, 2.3, 32); G.cyl(m['rock'], 25.6, 6.6, .3, .7, .75, 18); G.cyl(m['l1'], 25.6, 6.6, .7, 1.1, .5, 9, .1); G.box(m['white'], 24, 8.2, .3, 27.2, 8.9, .8)
    loungers(G, m, 13.6, 10.2, 5, 'x'); G.box(m['W'], 1.6, 17, .1, 6, 26.4, 3.4); G.box(m['W'], 1.2, 16.4, 3.4, 6.4, 26.8, 3.8, True); G.box(m['l3'], 1.9, 16.94, .3, 5.7, 17, 2.9); path(G, m, 1.6, .4, 3.6, 17, 'concrete'); path(G, m, 10.5, .4, 12.3, 3.6, 'concrete'); car(G, m, 2.6, 11.6, 'y', 0); car(G, m, 2.6, 5.4, 'y', 2)
    for a in ((4.4, .7, 10.2, 1.5), (12.6, .7, 28.4, 1.5), (27.7, 1.5, 28.4, 28.4)): hedge(G, m, *a, 1.4)
    for x in (13.4, 16, 18.6, 21.2): pointed(G, m, x, 3, 4.2, .5)
    for p in ((8, 3.2, .5), (26, 26.4, 1), (15, 27, .9), (8, 27, 1)): tree(m, R, *p)
    if not side: tree(m, R, 24.6, 3.4, .6)
@style('mansion', 'lodge', 'Mountain lodge', 17)
def lodge(G, m, R):
    extra(m); paints(m, '#8a5a34', '#3f4a42', '#7c2e26', wn=.2); base(G, m, BK, BK, 'grass')
    def logs(x, y, w, d, z, h):
        for k in range(int(h / .42)):
            G.box(m['W'], x - .1, y - .1, z + k * .42, x + w + .1, y + .02, z + k * .42 + .3); G.box(m['W'], x + w - .02, y - .1, z + k * .42, x + w + .1, y + d + .1, z + k * .42 + .3)
        for q in ((x, y), (x + w, y), (x + w, y + d)): G.cyl(m['beam'], *q, z, z + h, .3, 10)
    def part(x, y, w, d, fl, along, rh, o=1.1):
        G.box(m['rock'], x - .3, y - .3, .1, x + w + .3, y + d + .3, 1.0); H = walls(G, m, R, x, y, w, d, fl, z=1, st='big', wl='W', fr='frame', band=None, lit=.6)
        for f in range(fl + 1):
            zz = 1 + f * FH
            for k in range(2 if 0 < f < fl else 1): b = zz - .35 if f else zz; G.box(m['W'], x - .12, y - .12, b, x + w + .12, y + d + .12, b + .35)
            if f < fl: [G.box(m['W'], x - .06, y - .06, zz + q * .3, x + w + .06, y, zz + q * .3 + .2) for q in range(2)]; [G.box(m['W'], x + w, y, zz + q * .3, x + w + .06, y + d, zz + q * .3 + .2) for q in range(2)]
        for q in ((x, y), (x + w, y), (x + w, y + d), (x, y + d)): G.cyl(m['beam'], *q, 1, H, .3, 10)
        gable(G, m, x, y, x + w, y + d, H, rh, 'R', 'W', over=o, along=along); return H
    part(3.4, 17, 21.6, 8, 2 + MORE[0], 'x', 4.2)
    # the great hall with a wall of glass
    x, y, w = 9.6, 12.6, 8.8; H = 1 + (2 + MORE[0]) * FH; part(x, y, w, 11, 2 + MORE[0], 'y', 5.8, 1.4); c = x + w / 2
    G.box(m['frame'], x + .7, y - .14, 1.3, x + w - .7, y - .02, H); n = 5; s = (w - 1.6) / n; rows = 3 + MORE[0]; up = (H - 1.45) / rows
    for k in range(n):
        for q in range(rows): G.box(m['l1' if (k + q) % 3 == 0 else 'l2'], x + .8 + k * s + .08, y - .18, 1.4 + q * up, x + .8 + (k + 1) * s - .08, y - .12, 1.25 + (q + 1) * up)
    for k in range(6): a, b = x + .9 + k * (w - 1.8) / 6, x + .9 + (k + 1) * (w - 1.8) / 6; f = lambda t: H + .15 + 5 * (1 - abs(t - c) / (w / 2)); G.quad(m['l2' if k % 2 else 'l1'], (a + .08, y - .1, H + .12), (b - .08, y - .1, H + .12), (b - .08, y - .1, f(b - .08)), (a + .08, y - .1, f(a + .08)))
    for q in (x + .1, x + w - .1): G.cyl(m['beam'], q, y - 1.3, 1, H + .2, .28, 10)
    G.box(m['beam'], x - .4, y - 1.5, H, x + w + .4, y - 1.15, H + .4); G.box(m['deck'], 3.4, 10, .1, 25, 17, .98, True); door(G, m, 21, 17, 1, 1.8, 2.8, frame='beam')
    for q in range(22): G.box(m['beam'], 3.5 + q, 10.05, 1, 3.6 + q, 10.15, 1.9) if abs(3.5 + q - 21) > 1.4 else None
    for a in ((3.4, 19.4), (22.4, 25)): G.box(m['beam'], a[0], 10.02, 1.9, a[1], 10.18, 2.05)
    G.box(m['beam'], 24.84, 10, 1.9, 25, 17, 2.05); [G.box(m['beam'], 24.87, 10 + q, 1, 24.97, 10.1 + q, 1.9) for q in range(7)]
    for q in range(4): G.box(m['stone'], 19.8, 8.8 + q * .3, .1, 22.2, 10, .25 * (q + 1))
    chimney(G, m, 6, 20.4, 7, 14.4 + MORE[0] * FH, 'gray', 1.8, 1.5); chimney(G, m, 21.4, 20.6, 7, 13.4 + MORE[0] * FH, 'gray', 1.5, 1.3)
    if 'wide' in ADDED: part(3.4, 11.8, 5, 5.4, 1, 'y', 2.8, .6)
    path(G, m, 20, .3, 22, 9, 'gravel'); G.cyl(m['gravel'], 21, 4.4, .1, .24, 3.4, 30); car(G, m, 22, 4.4, 'y', 3)
    for x, y, r in ((6, 4.6, 3), (9.4, 5.4, 2.6), (12.2, 4.6, 2)): G.cyl(m['rock'], x, y, .05, .26, r + .5, 22); G.cyl(m['pool'], x, y, .05, .3, r, 28)
    for x, y, r in ((2.6, 6.8, .9), (13.8, 6.6, .8), (8, 8.4, .7), (14.6, 3.2, .6), (26.4, 9.4, .9)): G.cyl(m['rock'], x, y, .1, r * 1.4, r, 7, r * .5)
    for x, y, h in ((1.9, 2.6, 7), (2, 12, 9), (1.9, 26.8, 10), (7, 27.4, 9), (13, 27.6, 10), (20, 27.4, 9), (27, 26.8, 11), (27.4, 20, 8.6), (27.3, 13.6, 8), (27, 4.6, 7), (16.8, 2.4, 6), (24.8, 27.8, 8)): pine(G, m, x, y, h)
# ---- Grand estates: a whole block, the largest homes ----
@style('estate', 'castle', 'Castle', 24)
def castle(G, m, R):
    extra(m); paints(m, '#a59a86', '#4d5866', '#5c3a22', 'brick', wn=.18); base(G, m, BK, BK, 'lawn'); w = BK
    # water around it
    G.box(m['pool'], 1.2, 1.2, .1, w - 1.2, w - 1.2, .26); G.box(m['rock'], 3, 3, .1, w - 3, w - 3, .5); G.box(m['lawn'], 3.4, 3.4, .1, w - 3.4, w - 3.4, .62); G.box(m['pave'], 12.4, 4, .1, 16.8, 15, .66)
    # outer wall
    a, b, h = 4.2, w - 4.2, 4.8
    for q in ((a, a, 12, a + .9), (17.2, a, b, a + .9), (a, b - .9, b, b), (a, a, a + .9, b), (b - .9, a, b, b)): G.box(m['W'], *q[:2], .3, *q[2:], h); teeth(G, m['W'], *q, h, .25, .6)
    for x, y in ((a, a), (b, a), (a, b), (b, b)):
        tower(G, m, x, y, 1.9, .3, 7.4, 4.4, rows=(2.4, 5), n=6, fr='W', turn=.5)
    # gatehouse and bridge
    H = 7.4; G.box(m['W'], 11.8, 3.4, .3, 13.4, 6.4, H); G.box(m['W'], 15.8, 3.4, .3, 17.4, 6.4, H); G.box(m['W'], 13.4, 3.4, 4, 15.8, 6.4, H); teeth(G, m['W'], 11.6, 3.2, 17.6, 6.6, H, .35, .7); G.box(m['W'], 11.6, 3.2, H - .3, 17.6, 6.6, H, True); G.box(m['D'], 13.4, 4.2, .6, 15.8, 4.4, 4); G.box(m['wood'], 13.2, .3, .3, 16, 3.6, .7)
    for q in (13.5, 14.3, 15.1, 15.6): G.box(m['black'], q, 4.1, .7, q + .08, 4.2, 4)
    for q in (12.4, 16.4): G.box(m['l1'], q, 3.3, 3, q + .3, 3.4, 3.8); G.box(m['wine'], q - .1, 3.32, 4.6, q + .5, 3.38, 6.8)
    # the keep
    J = walls(G, m, R, 9, 15.6, 12, 8.4, 3 + MORE[0], z=.6, fr='frame', band=None); G.box(m['W'], 8.8, 15.4, J - .2, 21.2, 24.2, J, True); teeth(G, m['W'], 8.8, 15.4, 21.2, 24.2, J, .35, .7); hip(G, m['R'], 10.4, 17, 19.6, 22.6, J + .1, 3.4, .2)
    u = MORE[0] * FH; tower(G, m, 9, 15.6, 2, .6, 14 + u, 6, rows=(2, 6, 10, 13.6), n=6, fr='W', turn=.5); tower(G, m, 21, 15.6, 2, .6, 12 + u, 5.4, rows=(2, 6, 9.6, 12.8), n=6, fr='W', turn=.5); tower(G, m, 21, 24, 2, .6, 12 + u, 5.4, rows=(2, 6, 9.6, 12.8), n=6, fr='W', turn=.5); tower(G, m, 9, 24, 2, .6, 16.4 + u, 6, rows=(2, 6, 10, 13.6, 17), n=6, fr='W', turn=.5)
    door(G, m, 15, 15.6, .6, 2.2, 3.2, frame='marble'); fountain(G, m, 14.6, 10.4, 1.6, .6)
    house(G, m, R, 5.4, 8.4, 3.6, 6, 1, 'y', 2.2, z=.6, band=None, fr='frame'); tree(m, R, 10.8, 8, .4)
    if 'wide' in ADDED: house(G, m, R, 19.6, 6, 4.3, 7.2, 2, 'y', 2.4, z=.6, band=None, fr='frame', lit=.8)
    else: flowers(G, m, 18.6, 7, 22.6, 9, R); flowers(G, m, 18.6, 10.4, 22.6, 12.4, R); tree(m, R, 23, 13.4, .55); tree(m, R, 18, 7.4, .35)
    G.cyl(m['frame'], 9, 24, 20 + u, 25.4 + u, .05, 6); G.box(m['wine'], 9.05, 23.97, 24 + u, 11, 24.03, 25.2 + u)
@style('estate', 'palace', 'Palace', 21)
def palace(G, m, R):
    extra(m); paints(m, '#e5c983', '#5f9b88', '#7a5a2a', roof_kind='plain', wn=.05); garden(G, m, R); c = BK / 2
    H = house(G, m, R, 3.4, 17, BK - 6.8, 7.6, 2 + MORE[0], rh=2.4, flat=.3, o=.3); house(G, m, R, 2.6, 12.6, 6.4, 13, 2 + MORE[0], rh=2.8, flat=.3, o=.35); house(G, m, R, BK - 9, 12.6, 6.4, 13, 2 + MORE[0], rh=2.8, flat=.3, o=.35)
    J = house(G, m, R, c - 4.4, 15.6, 8.8, 9.6, 3 + MORE[0], rh=1.4, flat=.6, o=.35)
    # white pilasters on every front
    for x0, x1, y, hh in ((2.6, 9, 12.6, H), (BK - 9, BK - 2.6, 12.6, H), (9, c - 4.4, 17, H), (c + 4.4, BK - 9, 17, H)):
        n = max(2, round((x1 - x0) / 2.5)); [G.box(m['snowy'], x0 + (x1 - x0) * k / n - .16, y - .16, .2, x0 + (x1 - x0) * k / n + .16, y, hh - .3) for k in range(n + 1)]
    for k in range(6): G.box(m['snowy'], BK - 2.6, 12.6 + k * 2.6 - .16, .2, BK - 2.44, 12.6 + k * 2.6 + .16, H - .3)
    # the dome
    G.cyl(m['W'], c, 20.4, J + 1, J + 3.8, 3, 40)
    for k in range(12): a = 2 * math.pi * k / 12; G.cyl(m['snowy'], c + 3.1 * math.cos(a), 20.4 + 3.1 * math.sin(a), J + 1, J + 3.8, .2, 8); b = a + math.pi / 12; e = V((-math.sin(b), math.cos(b), 0)) * .45; o = V((c + 3.03 * math.cos(b), 20.4 + 3.03 * math.sin(b), J + 1.5)); G.quad(m['l1'], tuple(o - e), tuple(o + e), tuple(o + e + V((0, 0, 1.7))), tuple(o - e + V((0, 0, 1.7))))
    G.cyl(m['snowy'], c, 20.4, J + 3.8, J + 4.15, 3.4, 40); dome(G, m['R'], c, 20.4, J + 4.15, 3, 1.05); G.cyl(m['snowy'], c, 20.4, J + 7.1, J + 8.2, .6, 12); dome(G, m['gold'], c, 20.4, J + 8.2, .66); G.cyl(m['gold'], c, 20.4, J + 8.8, J + 10.2, .07, 8, .02)
    # the entrance with columns, statues on the roof
    for k in range(4): G.box(m['stone'], c - 4.4, 11.8 + k * .3, .1, c + 4.4, 15.6, .2 + .16 * (k + 1))
    columns(G, m, c - 3.6, c + 3.6, 13.8, .84, 6, 6, .3); G.box(m['marble'], c - 4.1, 13.2, 6.84, c + 4.1, 15.6, 7.5, True); G.quad(m['marble'], (c - 4.3, 13.1, 7.5), (c + 4.3, 13.1, 7.5), (c, 13.1, 9.1), (c, 13.1, 9.1)); G.quad(m['R'], (c + 4.3, 13, 7.5), (c + 4.3, 15.7, 7.5), (c, 15.7, 9.15), (c, 13, 9.15)); G.quad(m['R'], (c - 4.3, 15.7, 7.5), (c - 4.3, 13, 7.5), (c, 13, 9.15), (c, 15.7, 9.15)); door(G, m, c, 15.6, .84, 2.2, 3.4)
    for x in (3, 5.8, 8.6, BK - 3, BK - 5.8, BK - 8.6): G.box(m['marble'], x - .22, 12.3, H, x + .22, 12.7, H + .4); G.cyl(m['marble'], x, 12.5, H + .4, H + 1.7, .2, 8, .1)
    # patterns of hedge and flowers on both sides of a long pool
    path(G, m, c - 5.4, .3, c + 5.4, 12); G.box(m['marble'], c - 1.7, 3, .2, c + 1.7, 9.6, .5); G.flat(m['pool'], c - 1.4, 3.3, c + 1.4, 9.3, .53); G.cyl(m['marble'], c, 6.3, .5, 1.5, .25, 12); G.cyl(m['marble'], c, 6.3, 1.5, 1.7, .3, 16, .8)
    if 'wide' in ADDED:
        # a hall of windows in front of the right wing
        H = house(G, m, R, 20.8, 5, 6, 7.8, 1, rh=1.7, flat=.3, o=.35, st='big', lit=.8)
        for k in range(5): G.box(m['snowy'], 20.8 + k * 1.5 - .16, 4.84, .2, 20.8 + k * 1.5 + .16, 5, H - .3); G.box(m['snowy'], 26.8, 5 + k * 1.9 - .16, .2, 26.96, 5 + k * 1.9 + .16, H - .3)
    for s in (0,) if 'wide' in ADDED else (0, 1):
        x0 = 2 if s == 0 else c + 5.8; w = 6.8
        for a in ((0, 0, w, .4), (0, 7.6, w, 8), (0, 0, .4, 8), (w - .4, 0, w, 8)): hedge(G, m, x0 + a[0], 2.6 + a[1], x0 + a[2], 2.6 + a[3], .6)
        G.cyl(m['hedge'], x0 + w / 2, 6.6, .2, .75, 1.9, 28); G.cyl(m['lawn'], x0 + w / 2, 6.6, .2, .78, 1.5, 28); G.cyl(m['hedge'], x0 + w / 2, 6.6, .7, 3.2, .7, 12, .05)
        for a in (1.4, w - 1.4): [flowers(G, m, x0 + a - .7, 2.6 + b - .7, x0 + a + .7, 2.6 + b + .7, R) for b in (1.5, 6.5)]
    for y in (2.4, 5, 7.6, 10.2): [pointed(G, m, x, y, 2.6, .5) for x in (c - 4.4, c + 4.4)]
    for p in ((3, 27.6, .9), (10, 27.4, 1), (19, 27.4, 1), (26.4, 27.6, .9)): tree(m, R, *p)
@style('estate', 'lake', 'Lake palazzo', 19)
def lake(G, m, R):
    extra(m); paints(m, '#dc9d7c', '#a55d42', '#3e6b4f', wn=.09); base(G, m, BK, BK, 'lawn'); g = 1.4; w = BK
    # the lake in front, with a landing for boats
    G.box(m['water'], .35, .35, .05, w - .35, 5.4, .3); G.box(m['stone'], .35, 5.4, .05, w - .35, 5.9, g + .1); G.box(m['lawn'], .35, 5.9, .05, w - .35, w - .35, g); G.box(m['stone'], w - .7, 5.4, .05, w - .35, w - .35, g + .05)
    for k in range(24): a = .6 + k * 1.2; G.cyl(m['marble'], a, 5.65, g + .1, g + .75, .13, 8, .09) if abs(a - 14.6) > 1.8 else None
    for a in ((.4, 12.8), (16.4, w - .4)): G.box(m['marble'], a[0], 5.5, g + .75, a[1], 5.8, g + .9)
    for k in range(6): G.box(m['stone'], 12.9, 3.6 + k * .4, .1, 16.3, 5.9, .25 + k * .21)
    z = g; H = house(G, m, R, 6, 16.4, 17.2, 8.6, 3 + MORE[0], rh=2.6, z=z, o=.8); shutters(G, m, 6, 16.4, 17.2, z, 3 + MORE[0]); shutters_side(G, m, 23.2, 16.4, 8.6, z, 3 + MORE[0])
    # open rooms on both sides, and one on top with the best view
    for x0 in (1.6, 23.2):
        for q in (((x0, 17.6, 0), (1, 0, 0), (0, -1, 0), 4.4, 2), ((x0 + 4.4, 17.6, 0), (0, 1, 0), (1, 0, 0), 6, 3)) + ((((x0, 23.6, 0), (0, -1, 0), (-1, 0, 0), 6, 3), ((x0 + 4.4, 23.6, 0), (-1, 0, 0), (0, 1, 0), 4.4, 2)) if kit.BACK[0] else ()): arcade(G, m['W'], *q[:4], z, 3.3, q[4])
        G.box(m['l3'], x0 + .5, 18.2, z, x0 + 3.9, 23, z + .05); G.box(m['stone'], x0 - .1, 17.5, z + 3.3, x0 + 4.5, 23.7, z + 3.55, True)
        if x0 > 2 and 'wide' in ADDED: house(G, m, R, x0, 17.6, 4.4, 6, 1, rh=1.5, z=z + 3.55, o=.6, lit=.8); shutters(G, m, x0, 17.6, 4.4, z + 3.55, 1); continue
        for k in range(8): G.cyl(m['marble'], x0 + .2 + k * .57, 17.7, z + 3.55, z + 4.2, .09, 7);
        G.box(m['marble'], x0, 17.6, z + 4.2, x0 + 4.4, 17.8, z + 4.32); G.box(m['marble'], x0 + 4.2, 17.6, z + 4.2, x0 + 4.4, 23.6, z + 4.32); [G.cyl(m['marble'], x0 + 4.3, 17.9 + k * .57, z + 3.55, z + 4.2, .09, 7) for k in range(10)]
    B = H + 1.4; G.box(m['W'], 12.2, 18.4, H + .6, 17, 23.2, B + .6)
    for a in (((12.2, 18.4, 0), (1, 0, 0), (0, -1, 0)), ((17, 18.4, 0), (0, 1, 0), (1, 0, 0)), ((17, 23.2, 0), (-1, 0, 0), (0, 1, 0)), ((12.2, 23.2, 0), (0, -1, 0), (-1, 0, 0))): arcade(G, m['W'], *a, 4.8, B + .6, 2.7, 3)
    G.box(m['l3'], 13, 19.2, B + .6, 16.2, 22.4, B + .7); hip(G, m['R'], 12.2, 18.4, 17, 23.2, B + 3.3, 1.5, .7, 0, m['stone'])
    door(G, m, 14.6, 16.4, z, 2, 3, frame='stone'); G.box(m['stone'], 12.6, 14, z, 16.6, 16.4, z + .15); G.box(m['stone'], 12.4, 15, z + 3.5, 16.8, 16.4, z + 3.7, True); [G.cyl(m['marble'], x, 15.3, z + .1, z + 3.5, .2, 12) for x in (12.8, 16.4)]; [G.cyl(m['marble'], 12.6 + k * .5, 15.1, z + 3.7, z + 4.4, .08, 7) for k in range(9)]; G.box(m['marble'], 12.4, 15, z + 4.4, 16.8, 15.2, z + 4.5)
    G.box(m['pave'], 13.2, 5.9, .1, 16, 14, g + .06); fountain(G, m, 14.6, 10, 1.7, g)
    for s in (0, 1):
        x0 = 2.4 if s == 0 else 17.8
        for k in range(3): hedge(G, m, x0 + k * 3, 8, x0 + k * 3 + 2.4, 8.4, .6, g); hedge(G, m, x0 + k * 3, 12.4, x0 + k * 3 + 2.4, 12.8, .6, g); hedge(G, m, x0 + k * 3, 8, x0 + k * 3 + .4, 12.8, .6, g); hedge(G, m, x0 + k * 3 + 2, 8, x0 + k * 3 + 2.4, 12.8, .6, g); G.cyl(m['terra'], x0 + k * 3 + 1.2, 10.4, g, g + .6, .35, 12, .5); G.cyl(m['leaf2'], x0 + k * 3 + 1.2, 10.4, g + .6, g + 1.8, .75, 10, .4)
    for x in (1.6, 11.6, 17.6, 27.6): pointed(G, m, x, 14.6, g + 6.4, .6)
    for p in ((3, 27, .9), (9, 27.4, 1), (20, 27.4, 1), (26.6, 27, .9)): tree(m, R, *p); bpy.context.scene.collection.objects[-1].location.z = g
    # a wooden motorboat
    def boat(x, y, ln):
        G.quad(m['wood'], (x, y - .8, .7), (x + ln * .7, y - .8, .75), (x + ln * .7, y - .6, .15), (x, y - .6, .15)); G.quad(m['wood'], (x + ln * .7, y - .8, .75), (x + ln, y, .95), (x + ln, y, .2), (x + ln * .7, y - .6, .15)); G.quad(m['wood'], (x, y + .8, .7), (x, y - .8, .7), (x, y - .6, .15), (x, y + .6, .15)); G.quad(m['wood'], (x + ln, y, .95), (x + ln * .7, y + .8, .75), (x + ln * .7, y + .6, .15), (x + ln, y, .2)); G.quad(m['deck'], (x + ln * .55, y - .8, .73), (x + ln * .7, y - .8, .75), (x + ln, y, .95), (x + ln * .55, y + .8, .73)); G.quad(m['deck'], (x + ln * .7, y - .8, .75), (x + ln, y, .95), (x + ln * .7, y + .8, .75), (x + ln * .55, y + .8, .73)); G.quad(m['marble'], (x, y - .8, .6), (x + ln * .55, y - .8, .6), (x + ln * .55, y + .8, .6), (x, y + .8, .6)); G.box(m['wine'], x + .4, y - .6, .6, x + 1.1, y + .6, 1.0); G.box(m['wine'], x + 1.9, y - .6, .6, x + 2.4, y + .6, 1.0); G.box(m['glassrail'], x + ln * .55, y - .7, .7, x + ln * .56, y + .7, 1.2)
    boat(17.6, 4, 5.6); boat(6, 2.4, 5)
    for x in (12.6, 16.6, 20, 24): G.cyl(m['wood'], x, 4.9, .1, 1.7, .1, 8); G.cyl(m['wine'], x, 4.9, 1.2, 1.5, .11, 8)
@style('estate', 'curves', 'Modern hilltop estate', 16)
def curves(G, m, R):
    extra(m); paints(m, '#eeece6', '#8d9296', '#80512e', roof_kind='plain', wn=.03); base(G, m, BK, BK, 'lawn'); w = BK
    def drum(x, y, r, z, h=3.4, o=1.1, wood=(), n=40):
        """A round floor of glass between two white rings."""
        G.cyl(m['W'], x, y, z, z + .45, r + o, 60)
        for k in range(n):
            a0, a1 = 2 * math.pi * k / n, 2 * math.pi * (k + 1) / n; p = lambda a, q, b: (x + math.cos(a) * q, y + math.sin(a) * q, b); t = R.random(); g = 'wood' if k in wood else 'l1' if t < .2 else 'l2' if t < .5 else 'l3' if t < .62 else 'gb'
            G.quad(m[g], p(a0, r, z + .45), p(a1, r, z + .45), p(a1, r, z + h), p(a0, r, z + h)); e = .012; G.quad(m['frame'], p(a0 - e, r + .06, z + .45), p(a0 + e, r + .06, z + .45), p(a0 + e, r + .06, z + h), p(a0 - e, r + .06, z + h))
        G.cyl(m['W'], x, y, z + h, z + h + .5, r + o, 60); G.cyl(m['R'], x, y, z + h + .5, z + h + .56, r + o - .3, 60); return z + h + .5
    # three round houses, joined by a long one
    G.cyl(m['stone'], 9.4, 18.6, .1, .9, 8.2, 60); G.cyl(m['stone'], 21, 20.4, .1, .9, 6.4, 60); G.box(m['stone'], 9, 14.4, .1, 21, 22, .9)
    H = walls(G, m, R, 9.4, 16.6, 11.6, 7, 1, st='big', z=.9, fr='frame', band=None, lit=.6); G.box(m['W'], 8, 15.4, H, 22, 24.2, H + .5, True); G.box(m['R'], 8.4, 15.8, H + .5, 21.6, 23.8, H + .55)
    z = drum(9.4, 18.6, 5.8, .9); z = drum(9.4, 18.6, 4.9, z, o=1.2); z = drum(9.4, 18.6, 4.1, z, o=1.1, n=34) if MORE[0] else z; z = drum(9.4, 18.6, 3.2, z, h=3, o=.9, n=28); z = drum(21, 20.4, 4.4, .9); z = drum(21, 20.4, 3.4, z, h=3.1, o=1, n=30); z = drum(21, 20.4, 2.6, z, h=3, o=.9, n=24) if MORE[0] else z
    if 'wide' in ADDED: G.cyl(m['stone'], 25.3, 13.4, .1, .9, 2.8, 40); drum(25.3, 13.4, 2.1, .9, o=.5, n=18)
    door(G, m, 15.4, 16.6, .9, 2, 2.8, frame='W', lamps=False); [G.box(m['stone'], 13.6, 11.6 + k * .5, .1, 17.2, 14.6, .25 + k * .17) for k in range(4)]
    # a pool with round ends, a landing pad and a vineyard
    for q, r in (('pave', 4), ('marble', 2.9), ('pool', 2.6)):
        t = {'pave': .28, 'marble': .34, 'pool': .38}[q]; G.cyl(m[q], 5.6, 6, .1, t, r, 44); G.cyl(m[q], 12.4, 6, .1, t, r, 44); G.box(m[q], 5.6, 6 - r, .1, 12.4, 6 + r, t)
    G.cyl(m['concrete'], 23, 6.8, .1, .5, 4.4, 48); G.cyl(m['paint'], 23, 6.8, .4, .52, 3.6, 48); G.cyl(m['bitumen'], 23, 6.8, .4, .54, 3.35, 48)
    for a in ((21.9, 5.3, 22.3, 8.3), (23.7, 5.3, 24.1, 8.3), (22.3, 6.6, 23.7, 7)): G.box(m['paint'], *a[:2], .5, *a[2:], .57)
    for k in range(16): a = 2 * math.pi * k / 16; G.box(m['l1'], 23 + 4.1 * math.cos(a) - .1, 6.8 + 4.1 * math.sin(a) - .1, .5, 23 + 4.1 * math.cos(a) + .1, 6.8 + 4.1 * math.sin(a) + .1, .64)
    path(G, m, 14.6, .4, 16.2, 11.6, 'pave')
    for k in range(4): hedge(G, m, 1.2, 25.6 + k * .85 - .4, 13, 25.6 + k * .85, .9)
    for a in ((.7, .7, 14.2, 1.3), (16.6, .7, 28.4, 1.3), (27.9, 1.3, 28.5, 28.4)): hedge(G, m, *a, .9)
    for x, y, h in ((2, 11.6, 6), (18, 11.4, 6.6), (18, 3, 5.6), (1.9, 3, 5)): palm(G, m, R, x, y, h)
    if 'wide' not in ADDED: palm(G, m, R, 26.6, 14, 7); tree(m, R, 26.8, 11.8, .4)
    for p in ((16, 27, .9), (21.6, 28, .7), (27, 26.6, .9), (1.8, 23.6, .6)): tree(m, R, *p)
SIZE = dict(villa=(BK, L), mansion=(BK, BK), estate=(BK, BK))
for id, (kind, name, h, f) in STYLES.items(): add('%s_%s-0' % (kind, id), *SIZE[kind], h, f)
def mark(path, *_, **__):
    """In place of a picture: which parts are walls (red), roof (green) and front door (blue)."""
    s = bpy.context.scene; s.world.node_tree.nodes['Background'].inputs['Strength'].default_value = 0
    for o in s.objects:
        if o.is_shadow_catcher or o.name.startswith('gglassrail'): o.hide_render = True
    for m in bpy.data.materials:
        if not m.use_nodes: continue
        nt = m.node_tree; nt.nodes.clear(); e = nt.nodes.new('ShaderNodeEmission'); e.inputs['Color'].default_value = (m.name == 'W', m.name == 'R', m.name == 'D', 1); nt.links.new(e.outputs[0], nt.nodes.new('ShaderNodeOutputMaterial').inputs[0])
    s.render.engine = 'CYCLES'; c = s.cycles; c.device = 'CPU'; c.samples = 24; c.use_adaptive_sampling = c.use_denoising = False; c.max_bounces = 0
    s.view_settings.view_transform = 'Raw'; s.render.film_transparent = True; s.render.image_settings.file_format = 'PNG'; s.render.image_settings.color_mode = 'RGBA'; s.render.filepath = path; bpy.ops.render.render(write_still=True)
def looks():
    """Every picture that a style needs: the plain one, and every mix of an extra floor and a side wing. All villas, mansions and estates have a pool, a pond or a fountain from the start."""
    return ['_worn'] if os.environ.get('WORN') else ['_tall' * tall + '_wide' * wide for wide in (0, 1) for tall in (0, 1)]
if __name__ == '__main__':
    import json, sys, time
    import city
    if os.environ.get('MARK'): city.render, city.fade = mark, lambda *a: None
    for part_name, color in zip('WRD', os.environ.get('PAINT', '').split(',')): TRY[part_name] = color
    folder = os.path.abspath(sys.argv[1]); part, parts = int(sys.argv[2]), int(sys.argv[3]); own = '%s/part%d' % (folder, part); os.makedirs(own, exist_ok=True)
    names = sys.argv[4:] or ['%s_%s%s-0' % (STYLES[s][0], s, look) for s in STYLES for look in looks()]
    for i, n in enumerate(names):
        if i % parts != part or os.path.exists('%s/%s.json' % (folder, n)): continue
        kind, id, *look = n[:-2].split('_'); base_name = '%s_%s-0' % (kind, id); MORE[0] = int('tall' in look); ADDED.clear(); ADDED.update({'wide'} & set(look))
        t = time.time(); w, d, h, f = T[base_name]
        if 'worn' in look: f = worn.draw(base_name, f, w, d)
        city.shot(own, base_name, w, d, h + MORE[0] * FH, f, int(os.environ.get('SAMPLES', '48')))
        for e in ('png', 'json'):
            # Without trees there are no leaves to draw.
            if os.path.exists('%s/%s.%s' % (own, base_name, e)): os.replace('%s/%s.%s' % (own, base_name, e), '%s/%s.%s' % (folder, n, e))
        print('DONE', n, round(time.time() - t, 1), flush=True)
