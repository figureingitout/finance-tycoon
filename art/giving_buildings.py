# The buildings that can carry the player's name: a children's hospital, a school, a college, a library, a museum and an animal shelter.
# Each fills a whole block with its front to the street, like the casinos. No letters here: the game puts the name on the edges that sign() gives.
# Usage: real.py giving_buildings <folder> <part> <parts> [names...]   (TURNS, SMALL, SAMPLES and LAYER as in city.py)
import math, os, random, sys, time
import kit, city, casino_buildings as cb
from kit import *
from city import BK, base, gable, T
from casino_buildings import sign, rim, corners, doors, suit, ring, arc, circle, plaza
from grand import wing, columns, portico, hedge, palm, fountain, hip
def more(m):
    cb.more(m); m['coral'] = mat('coral', '#e2695a', .7, noise=.05); m['sun'] = mat('sun', '#e8b23c', .7, noise=.05); m['mint'] = mat('mint', '#5fae97', .7, noise=.05); m['sky'] = mat('sky', '#5a97c9', .7, noise=.05)
    m['court'] = mat('court', '#9c4b3c', .9, noise=.08, nscale=.5); m['meadow'] = mat('meadow', '#567f3f', .95, noise=.25, nscale=.7); m['ivory'] = mat('ivory', '#ebe6da', .7, noise=.06, nscale=.7); return m
def clock(G, m, c, y, z, r=1.1, face='y'):
    """A white clock face with two hands, lit from inside."""
    N = 24
    for k in range(N):
        a, b = 2 * math.pi * k / N, 2 * math.pi * (k + 1) / N; at = (lambda u, v, o: (c + u, y - o, z + v)) if face == 'y' else (lambda u, v, o: (y + o, c + u, z + v))
        G.quad(m['bronze'], at(0, 0, .06), at(r * 1.16 * math.cos(a), r * 1.16 * math.sin(a), .06), at(r * 1.16 * math.cos(b), r * 1.16 * math.sin(b), .06), at(0, 0, .06)); G.quad(m['l2'], at(0, 0, .1), at(r * math.cos(a), r * math.sin(a), .1), at(r * math.cos(b), r * math.sin(b), .1), at(0, 0, .1))
    at = (lambda u, v, o: (c + u, y - o, z + v)) if face == 'y' else (lambda u, v, o: (y + o, c + u, z + v))
    for u, v, t in ((0, .78, .07), (.5, -.3, .09)):
        ln = math.hypot(u, v); p, q = -v / ln * t, u / ln * t; G.quad(m['char'], at(-p * r, -q * r, .14), at(p * r, q * r, .14), at((u + p) * r, (v + q) * r, .14), at((u - p) * r, (v - q) * r, .14))
def bench(G, m, x, y, ax='x'):
    a, b = (1.7, .5) if ax == 'x' else (.5, 1.7); G.box(m['deck'], x, y, .62, x + a, y + b, .72, True)
    for u, v in ((x + .08, y + .05), (x + a - .2, y + b - .17)): G.box(m['steel'], u, v, .2, u + .12, v + .12, .62)
def lamp(G, m, x, y, h=3.4): G.cyl(m['dark'], x, y, .2, h, .07, 8); G.cyl(m['l1'], x, y, h, h + .45, .22, 10)
def flag(G, m, x, y, h=10): G.cyl(m['steel'], x, y, .2, h, .09, 8, .05); G.cyl(m['gold'], x, y, h, h + .2, .12, 8); [G.quad(m['navy' if k < 1 else 'coral' if k % 2 else 'white'], (x + .1, y, h - 1.9 + k * .58), (x + 2.7, y - .25, h - 2 + k * .58), (x + 2.7, y - .25, h - 1.42 + k * .58), (x + .1, y, h - 1.32 + k * .58)) for k in range(3)]
def van(G, m, x, y, stripe='coral', ax='x', ln=5.6, body='white', h=2.5):
    """An ambulance or a school bus, along x or y."""
    def bx(mt, a0, b0, z0, a1, b1, z1): G.box(m[mt], *((x + a0, y + b0, z0, x + a1, y + b1, z1) if ax == 'x' else (x + b0, y + a0, z0, x + b1, y + a1, z1)), True)
    bx(body, 0, 0, .45, ln, 2, h); bx(body, ln, .1, .45, ln + 1.2, 1.9, 1.5); bx('gd', ln - .02, .15, 1.5, ln + .5, 1.85, h - .25); bx(stripe, .05, -.04, 1, ln - .3, 2.04, 1.28)
    for a in range(int((ln - 1.2) / 1.1)): bx('gd', .5 + a * 1.1, -.03, 1.5, 1.3 + a * 1.1, 2.03, h - .35)
    for a in (.8, ln - .4):
        for b in (-.05, 1.8): bx('black', a, b, .2, a + .8, b + .25, 1)
    if stripe == 'coral': bx('neonb', ln - 1, .3, h, ln - .6, 1.7, h + .22)
def hospital(G, m, R):
    # White walls with bands of color, a heart on the stair tower, a garden for the families and a place for a helicopter on the roof.
    more(m); w = BK; c = w / 2; plaza(G, m, 'walk'); z = 2 * FH + .3
    bldg(G, m, R, 1.4, 9, w - 2.8, w - 10.4, 2, 'big', 'ivory', roof='none', lit=.7); bldg(G, m, R, 8.4, 13.4, w - 11.2, 13.4, 6, 'ribbon', 'white', roof='none', lit=.6, z=z); H = z + 6 * FH + .3
    for f in range(6):
        zz = z + f * FH; mt = m[('coral', 'sun', 'mint', 'sky', 'coral', 'sun')[f]]; G.box(mt, 8.4, 13.24, zz + .1, w - 2.8, 13.4, zz + .7, True); G.box(mt, w - 2.8, 13.4, zz + .1, w - 2.64, 26.8, zz + .7, True)
        if BACK[0]: G.box(mt, 8.4, 26.8, zz + .1, w - 2.8, 26.96, zz + .7, True)
    G.box(m['mint'], 3, 12.4, .2, 8.4, 24, H + 3.2); G.box(m['concrete'], 2.9, 12.3, H + 3.2, 8.5, 24.1, H + 3.5, True); suit(G, m, 'heart', 5.7, 12.3, H - 1.4, 3.5, 'y', 'neonr', 'white')
    for k in range(7): G.box(m['l2'], 4.9, 12.33, 7.6 + k * 2.1, 6.5, 12.4, 8.9 + k * 2.1)
    # the landing place
    x, y = 18.4, 20; G.cyl(m['steel'], x, y, H + .2, H + 1.3, 1.6, 12); G.cyl(m['dark'], x, y, H + 1.3, H + 1.6, 5.1, 36); G.cyl(m['neony'], x, y, H + 1.6, H + 1.63, 4.6, 36); G.cyl(m['mint'], x, y, H + 1.63, H + 1.66, 4.3, 36)
    for a in (-1.5, 1): G.box(m['white'], x + a, y - 1.9, H + 1.66, x + a + .5, y + 1.9, H + 1.7)
    G.box(m['white'], x - 1, y - .25, H + 1.66, x + 1, y + .25, H + 1.7)
    # the way in, with an ambulance
    G.box(m['white'], c - 5, 4.6, 4.1, c + 5, 9, 4.7, True); G.box(m['l1'], c - 4.7, 4.9, 4.04, c + 4.7, 9, 4.1, True); doors(G, m, c, 9, 7, 3.4)
    for x in (c - 4.6, c + 4.4): G.cyl(m['steel'], x, 5, .2, 4.1, .14, 10)
    van(G, m, c - 8.8, 5.6)
    G.box(m['meadow'], 18.6, 1.2, .2, w - 1.2, 7.8, .34); G.cyl(m['stone'], 23.4, 4.4, .3, .7, 1.5, 24); G.cyl(m['marigold'], 23.4, 4.4, .7, .95, 1.25, 20); bench(G, m, 19.6, 2); bench(G, m, 25.6, 5.4, 'y')
    for x, y, s in ((20, 6.4, .6), (27, 2.4, .7), (27.2, 7, .5), (2.6, 3, .7), (2.8, 6.8, .55), (6, 2.4, .6)): tree(m, R, x, y, s)
    for x in (9.4, 17.6): lamp(G, m, x, 2)
    sign(1.4, 9, w - 1.4, w - 1.4, z + .9)
def school(G, m, R):
    # Red brick with a bell tower, a ball court in front and a yellow bus at the door.
    more(m); m['bronze'] = mat('bronze', '#6b5330', .4, metal=.7); w = BK; c = w / 2; plaza(G, m, 'walk')
    H = wing(G, m, R, 2.4, 13.6, w - 4.8, 9, 3, 'big', 'redbrick', 'slated', 3, .2, lit=.6); wing(G, m, R, 1.6, 12, 6.4, 13.4, 3, 'punch', 'redbrick', 'slated', 3.2, .1, lit=.5); wing(G, m, R, w - 8, 12, 6.4, 15, 3, 'punch', 'redbrick', 'slated', 3.2, .1, lit=.5)
    bldg(G, m, R, 8.6, 22.6, 12, 5.4, 2, 'big', 'brown', roof='ac', lit=.4)
    # the tower over the door
    G.box(m['redbrick'], c - 2.3, 12.2, .2, c + 2.3, 16.8, H + 4.6); G.box(m['marble'], c - 2.6, 11.9, H + 4.6, c + 2.6, 17.1, H + 5, True); clock(G, m, c, 12.2, H + 2.6); clock(G, m, 14.5, c + 2.3, H + 2.6, face='x')
    for x in (c - 1.9, c + 1.5):
        for y in (12.6, 16): G.box(m['marble'], x, y, H + 5, x + .4, y + .4, H + 7.4)
    G.cyl(m['bronze'], c, 14.5, H + 5.7, H + 6.9, .8, 16, .35); G.box(m['marble'], c - 2.2, 12.3, H + 7.4, c + 2.2, 16.7, H + 7.7, True); hip(G, m['copper'], c - 2.2, 12.3, c + 2.2, 16.7, H + 7.7, 3, .3)
    G.box(m['marble'], c - 1.9, 11.9, .2, c + 1.9, 12.2, 3.9); doors(G, m, c, 11.9, 2.6, 3.1)
    for k in range(3): G.box(m['stone'], c - 2.6, 10.6 + k * .4, .2, c + 2.6, 12, .36 + k * .16)
    # the court
    G.box(m['court'], 2, 2.6, .2, 12.2, 10, .27)
    for a in ((2.3, 2.9, 11.9, 3), (2.3, 9.6, 11.9, 9.7), (2.3, 2.9, 2.4, 9.7), (11.8, 2.9, 11.9, 9.7), (7.05, 2.9, 7.15, 9.7)): G.box(m['white'], a[0], a[1], .27, a[2], a[3], .29)
    for x, s in ((2.6, 1), (11.6, -1)): G.cyl(m['steel'], x, 6.3, .2, 3.6, .09, 8); G.box(m['white'], x + s * .3 - .05, 5.5, 3, x + s * .3 + .05, 7.1, 4.1); G.cyl(m['orange'], x + s * .75, 6.3, 3.15, 3.22, .32, 12)
    van(G, m, 17.6, 1, 'black', 'x', 7.6, 'yellow', 2.9); flag(G, m, 18.4, 7.4, 11)
    G.box(m['meadow'], 19.6, 4.6, .2, w - 1.6, 10.4, .32)
    for x, y, s in ((21.4, 9, .75), (26.6, 6.2, .8), (24, 6.6, .5), (1.7, 11, .5), (13.6, 2.2, .5)): tree(m, R, x, y, s)
    bench(G, m, 21.6, 5); sign(w - 8, 12, w - 1.6, w - 2.2, H - .5)  # only on the right wing, so that nobody misses the clock. The other sides are set by hand in CityLayers.cs.
def college(G, m, R):
    # Pale stone around a green yard, with steep roofs and a clock tower at the back.
    more(m); m['bronze'] = mat('bronze', '#6b5330', .4, metal=.7); w = BK; c = w / 2; plaza(G, m, 'path')
    H = wing(G, m, R, 2, 18.6, w - 4, 8.4, 3, 'punch', 'lime', 'slated', 4, .1, lit=.5); wing(G, m, R, 1.6, 5, 6.6, 15, 3, 'punch', 'lime', 'slated', 3.6, .05, lit=.5); wing(G, m, R, w - 8.2, 7.6, 6.6, 13, 3, 'punch', 'lime', 'slated', 3.6, .05, lit=.5)
    y = 20.2; t = 3; G.box(m['lime'], c - t, y - t, .2, c + t, y + t, 27); G.box(m['marble'], c - t - .3, y - t - .3, 17, c + t + .3, y + t + .3, 17.4, True); G.box(m['marble'], c - t - .3, y - t - .3, 27, c + t + .3, y + t + .3, 27.5, True)
    for s in (-1.5, 0, 1.5):
        G.box(m['l2'], c + s - .35, y - t - .05, 11.8, c + s + .35, y - t, 16); G.box(m['l2'], c + t, y + s - .35, 11.8, c + t + .05, y + s + .35, 16)
    clock(G, m, c, y - t, 22.4, 1.7); clock(G, m, y, c + t, 22.4, 1.7, 'x')
    for x in (c - t, c + t - .7):
        for v in (y - t, y + t - .7): G.box(m['marble'], x, v, 27.5, x + .7, v + .7, 29.4); hip(G, m['copper'], x, v, x + .7, v + .7, 29.4, 1.2, .1)
    hip(G, m['copper'], c - 2.2, y - 2.2, c + 2.2, y + 2.2, 27.5, 8.4, .2); G.cyl(m['gold'], c, y, 35.6, 37.4, .12, 8, .03)
    G.box(m['marble'], c - 2, y - t - .5, .2, c + 2, y - t, 4.6); doors(G, m, c, y - t - .5, 2.4, 3.6, 'l2')
    # the yard
    for x0, x1 in ((9, c - 1), (c + 1, w - 9)):
        for y0, y1 in ((2, 7.8), (9.8, 15.8)): G.box(m['lawn'], x0, y0, .2, x1, y1, .32)
    G.cyl(m['path'], c, 8.8, .2, .35, 2.5, 28); G.cyl(m['stone'], c, 8.8, .35, 1.7, .7, 12); G.cyl(m['bronze'], c, 8.8, 1.7, 3.4, .34, 10, .2); G.cyl(m['bronze'], c, 8.8, 3.4, 3.8, .24, 10, .2)
    for x, v, s in ((10.4, 3.6, .9), (w - 10.4, 4, .8), (10.6, 13.8, .7), (w - 10.2, 14, .9), (3.4, 2.8, .8), (w - 3.6, 3.4, 1), (w - 6.6, 5, .6)): tree(m, R, x, v, s)
    for x in (c - 1.6, c + 1.6): lamp(G, m, x, 2.6); lamp(G, m, x, 14.4)
    bench(G, m, 11.4, 9.2); bench(G, m, w - 13, 7.9); sign(1.2, 1.2, 28, 28, .3)  # on the ground, so that nobody misses the clock
def library(G, m, R):
    # Marble with a long row of columns over wide steps, and a low green dome.
    more(m); w = BK; c = w / 2; plaza(G, m, 'pave')
    for k in range(7): G.box(m['stone'], 3 + k * .1, 4 + k * .55, .2, w - 3 - k * .1, 12, .4 + k * .24)
    z = 1.85; bldg(G, m, R, 2, 11, w - 4, w - 13, 2, 'big', 'marble', fr='bronze', roof='none', lit=.7, z=z) if 'bronze' in m else None
    H = z + 2 * FH; columns(G, m, 3.4, w - 3.4, 8.6, z, 2 * FH - .2, 10, .5); G.box(m['marble'], 2.4, 7.6, H - .2, w - 2.4, 11.2, H + 1.5, True); G.box(m['marble'], 2, 7.3, H + 1.5, w - 2, 11.4, H + 1.9, True); G.box(m['marble'], 1.9, 11, H + .2, w - 1.9, w - 1.9, H + 1.5, True)
    G.box(m['stone'], 6.6, 13, H + 1.5, w - 6.6, w - 4.6, H + 3.4); G.flat(m['bitumen'], 6.7, 13.1, w - 6.7, w - 4.7, H + 3.42); y = 18.8
    G.cyl(m['marble'], c, y, H + 3.4, H + 6.4, 5.4, 40); cb.columns_round(G, m, c, y, H + 3.5, 2.7, 5.7, 20); G.cyl(m['l1'], c, y, H + 4, H + 5.8, 5.44, 40); G.cyl(m['marble'], c, y, H + 6.4, H + 6.9, 6.1, 40)
    for k in range(7):
        a, b = k / 7 * math.pi / 2, (k + 1) / 7 * math.pi / 2; G.cyl(m['copper'], c, y, H + 6.9 + 3.4 * math.sin(a), H + 6.9 + 3.4 * math.sin(b), 5.5 * math.cos(a), 40, max(.8, 5.5 * math.cos(b)))
    G.cyl(m['l2'], c, y, H + 10.2, H + 11.4, .8, 16); G.cyl(m['copper'], c, y, H + 11.4, H + 12.4, 1, 16, .05)
    for x in (c - 5.6, c, c + 5.6): G.box(m['bronze'], x - 1.1, 10.8, z, x + 1.1, 11, z + 4); G.box(m['l1'], x - .8, 10.74, z + .1, x + .8, 10.8, z + 3.6)
    for x in (c - 8.6, c + 8.6): G.box(m['wine'], x - .8, 10.7, z + 1.5, x + .8, 10.76, z + 6)
    for x in (5.3, w - 5.3):   # a bronze globe on a block at either end of the steps
        G.box(m['stone'], x - 1.3, 2, .2, x + 1.3, 4.6, 1.7); G.box(m['marble'], x - 1.45, 1.85, 1.7, x + 1.45, 4.75, 1.95, True); G.cyl(m['bronze'], x, 3.3, 1.95, 2.5, .5, 14, .2); z0, r = 3.4, .95
        for k in range(8): a, b = -math.pi / 2 + k * math.pi / 8, -math.pi / 2 + (k + 1) * math.pi / 8; G.cyl(m['bronze'], x, 3.3, z0 + r * math.sin(a), z0 + r * math.sin(b), max(.02, r * math.cos(a)), 20, max(.02, r * math.cos(b)))
    for x, v, s in ((1.8, 2, .5), (w - 1.9, 2, .6), (w - 1.3, 7, .4)): tree(m, R, x, v, s)
    for x in (9.4, w - 9.4): lamp(G, m, x, 2.6, 4)
    bench(G, m, c - 3.4, 1.4); bench(G, m, c + 1.8, 1.4); sign(2.4, 7.6, w - 2, w - 2, H + 1.9)
def museum(G, m, R):
    # Three pale boxes that lie across each other over a hall of glass, with a red sculpture at the water.
    more(m); w = BK; c = w / 2; plaza(G, m, 'pave')
    bldg(G, m, R, 4, 11, w - 8, w - 14, 2, 'cw', 'white', roof='none', lit=.9); z = 2 * FH + .3
    def slab(x0, y0, x1, y1, a, b, mt='ivory'):
        G.box(m[mt], x0, y0, a, x1, y1, b, True); G.box(m['l2'], x0 + .6, y0 - .04, a + .5, x1 - .6, y0, a + .8); G.box(m['dark'], x0 + .3, y0 + .3, b, x1 - .3, y1 - .3, b + .05); t = .3
        for p in ((x0, y0, x1, y0 + t), (x0, y1 - t, x1, y1), (x0, y0, x0 + t, y1), (x1 - t, y0, x1, y1)): G.box(m[mt], p[0], p[1], b, p[2], p[3], b + .7)
    slab(1.6, 8.4, 19, 27.4, z, z + 5); slab(10.4, 13.4, w - 1.2, 27.8, z + 5, z + 10.2); slab(4.4, 15.6, 17.4, 26.8, z + 10.2, z + 15)
    G.box(m['gd'], w - 1.24, 16, z + 6.2, w - 1.16, 25, z + 9); G.box(m['l2'], 11.6, 13.34, z + 6.2, 17.6, 13.4, z + 9.2); G.box(m['gd'], 20, 13.34, z + 6.2, w - 2.4, 13.4, z + 9.2); G.box(m['l2'], 6, 15.54, z + 11.4, 11, 15.6, z + 13.8)
    for x in (12.8, 14.2, 15.6): G.box(m['solar'], x, 18, z + 15.1, x + 1, 25, z + 15.7)
    for k in range(8): G.box(m['solar'], 19 + k * 1.05, 16, z + 10.3, 19.6 + k * 1.05, 26, z + 10.8)
    doors(G, m, 9.4, 11, 5, 3.6, 'shopl'); G.box(m['marble'], 15.4, 1.6, .2, w - 1.6, 8, .5); G.flat(m['water'], 15.8, 2, w - 2, 7.6, .52)
    # the sculpture: three red rings that lean against each other
    for k, (x, y, r, tilt) in enumerate(((20.6, 4.8, 2.5, .5), (22.4, 4.4, 1.9, -.4), (24, 5.2, 1.3, .2))):
        N = 28
        for i in range(N):
            a, b = 2 * math.pi * i / N, 2 * math.pi * (i + 1) / N; p = lambda t, q, o: (x + q * math.cos(t) * math.cos(tilt) - o * math.sin(tilt), y + q * math.cos(t) * math.sin(tilt) + o * math.cos(tilt), .5 + r + q * math.sin(t))
            for o in (-.22, .22): G.quad(m['coral'], p(a, r, o), p(b, r, o), p(b, r - .45, o), p(a, r - .45, o))
            G.quad(m['coral'], p(a, r, -.22), p(b, r, -.22), p(b, r, .22), p(a, r, .22)); G.quad(m['coral'], p(a, r - .45, -.22), p(b, r - .45, -.22), p(b, r - .45, .22), p(a, r - .45, .22))
    for x in (3, 6.4, 12.6): G.box(m['hedge'], x - 1, 2, .2, x + 1, 4, .9); tree(m, R, x, 3, .6)
    bench(G, m, 8.4, 2.6); bench(G, m, 9.6, 5); tree(m, R, w - 2.4, 9.6, .6); sign(1.6, 8.4, w - 1.4, w - 1.6, z + 5.05)
def dog(G, m, x, y, ax='x', s=1., mt='brown'):
    def bx(k, a0, b0, z0, a1, b1, z1): G.box(m[k], *((x + a0 * s, y + b0 * s, .3 + z0 * s, x + a1 * s, y + b1 * s, .3 + z1 * s) if ax == 'x' else (x + b0 * s, y + a0 * s, .3 + z0 * s, x + b1 * s, y + a1 * s, .3 + z1 * s)), True)
    bx(mt, 0, 0, .35, 1, .34, .75); bx(mt, .9, .02, .65, 1.32, .32, 1.05); bx(mt, 1.3, .08, .68, 1.5, .26, .85); bx(mt, -.25, .12, .7, .02, .22, 1); bx('char', .95, -.02, .85, 1.08, .36, 1.1)
    for a in (.04, .8):
        for b in (0, .22): bx(mt, a, b, 0, a + .14, b + .12, .4)
def shelter(G, m, R):
    # A long wooden house with green roofs, a yard for every dog and a meadow for whoever is bigger.
    more(m); w = BK; c = w / 2; base(G, m, w, w, 'meadow'); G.box(m['path'], c - 2, .4, .2, c + 2, 12, .28); G.box(m['path'], 1.6, 9.8, .2, w - 1.6, 12.4, .28)
    def barn(x, y, a, d, fl, along, rh, wall='wood'):
        facade(G, m, R, (x, y, 0), (1, 0, 0), (0, -1, 0), a, .2, fl, 'big', wall, 'framew', .7); facade(G, m, R, (x + a, y, 0), (0, 1, 0), (1, 0, 0), d, .2, fl, 'big', wall, 'framew', .7)
        if BACK[0]: kit.backs(G, m, x, y, a, d, .2, fl, 'big', wall, 'framew', .6)
        else: G.box(m[wall], x, y + d - .1, .2, x + a, y + d, .2 + fl * FH)
        gable(G, m, x, y, x + a, y + d, .2 + fl * FH, rh, 'copper', wall, .7, along); return .2 + fl * FH
    barn(1.8, 14.4, w - 3.6, 8.6, 1, 'x', 3.2, 'clap'); H = barn(c - 4.2, 11.8, 8.4, 13, 2, 'y', 3.4)
    G.box(m['ivory'], c - 2, 11.6, .2, c + 2, 11.8, 3.5); doors(G, m, c, 11.6, 2.8, 3.1)
    # a paw over the door
    for u, v, r in ((0, 0, .72), (-.95, .75, .33), (-.35, 1.2, .36), (.35, 1.2, .36), (.95, .75, .33)):
        for k in range(16): a, b = 2 * math.pi * k / 16, 2 * math.pi * (k + 1) / 16; q = lambda t: (c + u + r * math.cos(t), 11.72, H + .2 + v + r * math.sin(t)); G.quad(m['neony'], (c + u, 11.72, H + .2 + v), q(a), q(b), (c + u, 11.72, H + .2 + v))
    G.box(m['sage'], 20.6, 16.6, 5.8, 22, 18, 8.6); G.box(m['dark'], 20.4, 16.4, 8.6, 22.2, 18.2, 8.8, True)
    # the yards
    def rails(x0, y0, x1, y1):
        n = max(1, round(math.hypot(x1 - x0, y1 - y0) / 2)); W = m['framew']
        for k in range(n + 1): x, y = x0 + (x1 - x0) * k / n, y0 + (y1 - y0) * k / n; G.box(W, x - .09, y - .09, .2, x + .09, y + .09, 1.5)
        for z in (.6, 1, 1.38): G.box(W, min(x0, x1) - .04, min(y0, y1) - .04, z, max(x0, x1) + .04, max(y0, y1) + .04, z + .1, True)
    for a in ((1.4, 1.4, 11.4, 1.4), (1.4, 1.4, 1.4, 9.2), (1.4, 9.2, 11.4, 9.2), (11.4, 1.4, 11.4, 9.2), (6.4, 1.4, 6.4, 9.2), (17.8, 1.4, 27.8, 1.4), (27.8, 1.4, 27.8, 9.2), (17.8, 9.2, 27.8, 9.2), (17.8, 1.4, 17.8, 9.2)): rails(*a)
    dog(G, m, 2.6, 3.4); dog(G, m, 4, 6.6, 'y', .8, 'char'); dog(G, m, 7.6, 5, 'x', 1.1, 'tan'); dog(G, m, 9.4, 2.8, 'y', .7, 'white'); dog(G, m, c - 1.2, 4.4, 'y', .9, 'redbrick'); dog(G, m, 20, 4, 'x', 2.1, 'brown'); dog(G, m, 24, 6, 'x', 1.9, 'dark')
    G.box(m['court'], 7.8, 7.2, .2, 9, 8.2, 1); gable(G, m, 7.8, 7.2, 9, 8.2, 1, .5, 'copper', 'court', .12); G.box(m['steel'], 21, 7.8, .2, 24, 8.6, .8); G.flat(m['water'], 21.1, 7.9, 23.9, 8.5, .72)
    for x, y, s in ((2.6, 26.4, 1), (8, 26.8, .8), (w - 3, 26.6, 1.1), (w - 9, 27, .8), (26.4, 2.8, .7), (2.4, 11.2, .5), (w - 2.2, 11, .6)): tree(m, R, x, y, s)
    van(G, m, 18, 10.2, 'mint', 'x', 4.4); bench(G, m, 8.4, 11); sign(c - 4.2, 11.8, c + 4.2, 24.8, 2.9)
G = dict(giving_hospital=(33, hospital), giving_school=(24, school), giving_college=(38, college), giving_library=(22, library), giving_museum=(24, museum), giving_shelter=(14, shelter))
def first(f):
    def draw(G, m, R): more(m); m['bronze'] = mat('bronze', '#6b5330', .4, metal=.7); f(G, m, R)
    return draw
for n, (h, f) in G.items(): city.add(n + '-0', BK, BK, h, first(f))
if __name__ == '__main__':
    folder = os.path.abspath(sys.argv[1]); part, parts = int(sys.argv[2]), int(sys.argv[3]); os.makedirs(folder, exist_ok=True); names = [n + '-0' for n in G]
    for i, n in enumerate(sys.argv[4:] or names):
        if i % parts != part or os.path.exists('%s/%s.json' % (folder, n)): continue
        t = time.time(); w, d, h, f = T[n]; city.shot(folder, n, w, d, h, f, int(os.environ.get('SAMPLES', '48'))); print('DONE', n, round(time.time() - t, 1), flush=True)
