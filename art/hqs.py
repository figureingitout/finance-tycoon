"""Company buildings by kind of business, in the approved look. Run: python hqs.py <quality> <name...>"""
import sys, os; sys.path.insert(0, '.')
from kit import *
Q = float(sys.argv[1])
def make(name):
    import kit
    reset(); kit.MATS.clear(); m = P(); R = random.Random(3); G = Geo()
    asph = m['asphalt']; roofw = mat('roofw', '#8c9196', .6, noise=.08, nscale=.5); corr = mat('corr', '#7f8d99', .55, noise=.08); corr2 = mat('corr2', '#4d6a86', .55, noise=.08); yellow = mat('yel', '#c99a2e', .6)
    G.box(m['curb'], -1, -1, -1.6, 45, 45, 0, True); G.flat(m['walk'], -.7, -.7, 44.7, 44.7, .03)
    def trees(*pts):
        for x, y in pts: tree(m, R, x, y, R.uniform(.75, 1))
    def lawn(x0, y0, x1, y1): G.box(m['grass'], x0, y0, 0, x1, y1, .25)
    def hall(x, y, w, d, h, wall, doors=0, stripe=None):
        G.box(wall, x, y, 0, x + w, y + d, h); G.box(roofw, x - .2, y - .2, h, x + w + .2, y + d + .2, h + .35)
        for i in range(int(w / .9)): G.box(wall, x + .3 + i * .9, y - .07, .2, x + .42 + i * .9, y, h)
        for i in range(int(d / .9)): G.box(wall, x + w, y + .3 + i * .9, .2, x + w + .07, y + .42 + i * .9, h)
        if stripe: G.box(stripe, x - .1, y - .1, h - 1.3, x + w + .1, y, h - .6); G.box(stripe, x + w, y, h - 1.3, x + w + .1, y + d, h - .6)
        for i in range(int(w / 5)): G.box(m['shopl'], x + 1.2 + i * 5, y - .1, h - 2.6, x + 4.6 + i * 5, y - .02, h - 1.7)
        for i in range(doors):
            a = y + 2 + i * (d - 3) / max(1, doors); G.box(m['frame'], x + w, a - .2, .9, x + w + .12, a + 3.2, 4.6); G.box(m['l2'] if i % 3 == 0 else m['steel'], x + w + .08, a, 1.0, x + w + .16, a + 3, 4.4); G.box(m['black'], x + w, a - .1, .3, x + w + .5, a + 3.1, .95)
        for i in range(int(w / 6)): ax = x + 2 + i * 6; G.box(m['steel'], ax, y + d * .45, h + .35, ax + 2.2, y + d * .45 + 1.7, h + 1.6)
    def truck(x, y, col, along='x'):
        if along == 'x': G.box(m['black'], x, y, .35, x + 8.6, y + 2.3, .7); G.box(m[col], x, y, .7, x + 6.4, y + 2.3, 3.6); G.box(m['white'], x + 6.6, y + .05, .7, x + 8.6, y + 2.25, 2.9); G.box(m['gd'], x + 8.3, y + .2, 1.8, x + 8.62, y + 2.1, 2.7)
        else: G.box(m['black'], x, y, .35, x + 2.3, y + 8.6, .7); G.box(m[col], x, y + 2.2, .7, x + 2.3, y + 8.6, 3.6); G.box(m['white'], x + .05, y, .7, x + 2.25, y + 2, 2.9); G.box(m['gd'], x + .2, y - .02, 1.8, x + 2.1, y + .3, 2.7)
    if name == 'tower':
        lawn(1, 1, 17, 14); lawn(23, 1, 43, 9); lawn(1, 17.5, 9, 24); G.box(m['path'], 17.6, 1, 0, 22.4, 20, .1)
        bldg(G, m, R, 16, 22, 20, 20, 11, 'cw', 'concrete', top=2, roof='ac', lit=.4); bldg(G, m, R, 2, 25, 12.5, 17, 5, 'ribbon', 'white', roof='solar', lit=.5); bldg(G, m, R, 26.5, 10.5, 16, 9.5, 4, 'big', 'terra', roof='deck', lit=.5, shop='char')
        trees((3.5, 4), (8, 9), (13.5, 4.5), (5, 11.5), (14.5, 11), (26, 4.5), (32, 3.5), (38, 5), (41, 3), (4.5, 20.5))
        for i in range(5): G.box(m['trim'], 18.2, 3 + i * 3.4, .1, 18.7, 4.6 + i * 3.4, .6); G.box(m['l1'], 21.4, 3 + i * 3.4, .1, 21.6, 3.2 + i * 3.4, 1)
        top = 16.5; wide = 68
    elif name == 'bank':
        lawn(1, 1, 12, 10); lawn(32, 1, 43, 10)
        bldg(G, m, R, 12, 26, 24, 17, 9, 'cwb', 'dark', top=2, roof='ac', lit=.45); bldg(G, m, R, 1.5, 28, 9.5, 15, 6, 'punch', 'lime', roof='deck', lit=.5)
        for i in range(5): G.box(m['trim'], 13 - i * .5, 10.5 + i * .45, 0, 31 + i * -.0, 15, .22 * (i + 1))
        G.box(m['lime'], 13.5, 15, 1.1, 30.5, 26, 9.4); G.box(m['shopl'], 20.2, 14.9, 1.1, 23.8, 15.02, 6.4)
        for x in (15.6, 26.8): G.box(m['l2'], x, 14.9, 2.6, x + 1.8, 15.02, 6.4)
        for i in range(7): x = 14.4 + i * 2.53; G.cyl(m['trim'], x, 13.6, 1.1, 1.5, .75); G.cyl(m['trim'], x, 13.6, 1.5, 8.4, .55, 20, .47); G.box(m['trim'], x - .7, 12.9, 8.4, x + .7, 14.3, 8.9)
        G.box(m['trim'], 13, 12.5, 8.9, 31, 26.4, 10.4, True); G.box(m['trim'], 12.6, 12.1, 10.4, 31.4, 26.8, 10.8, True)
        for k in range(8): G.box(m['lime'], 13.4 + k * 1.05, 12.6 + 0, 10.8 + k * .36, 30.6 - k * 1.05, 26, 11.16 + k * .36)
        G.box(m['l1'], 30.5, 17, 3, 30.62, 18.6, 6.6); G.box(m['l2'], 30.5, 20, 3, 30.62, 21.6, 6.6); G.box(m['l1'], 30.5, 23, 3, 30.62, 24.6, 6.6)
        trees((3.5, 4), (8.5, 7), (35, 4), (40, 7), (39, 15), (39, 22), (4, 15), (7, 22)); top = 16; wide = 67
    elif name == 'plant':
        G.flat(asph, 0, 0, 44, 44, .05); lawn(1, 1, 14, 6)
        hall(3, 24, 25, 18, 10, corr, 0, corr2); hall(20, 8, 20, 13, 8, corr2, 3); bldg(G, m, R, 3, 9, 13, 11, 4, 'ribbon', 'white', roof='solar', lit=.55)
        for x in (32, 37): G.cyl(m['concrete'], x, 38, 0, 24, 1.5, 28, 1.05); G.cyl(m['terra'], x, 38, 20, 21.4, 1.16, 28, 1.12)
        for x, y in ((31.5, 25.5), (37, 25.5), (31.5, 31), (37, 31)): G.cyl(m['white'], x, y, 0, 7.5, 2.3, 32); G.cyl(m['steel'], x, y, 7.5, 8.2, 2.3, 32, .4)
        G.box(m['steel'], 28, 28, 5, 39, 28.4, 5.4, True); G.box(m['steel'], 28, 33.2, 6, 34, 33.6, 6.4, True); truck(30, 3, 'navy'); trees((3.5, 3.5), (8, 3), (12, 4)); top = 10; wide = 64
    elif name == 'campus':
        lawn(1, 1, 19, 13); lawn(25, 1, 43, 13); G.box(m['path'], 19.6, 1, 0, 24.4, 22, .1)
        bldg(G, m, R, 14, 23, 18, 19, 8, 'ribbon', 'white', top=1, roof='ac', lit=.6); bldg(G, m, R, 1.5, 22, 11, 20, 5, 'cwg', 'white', roof='solar', lit=.5); bldg(G, m, R, 33.5, 16, 9.5, 26, 4, 'ribbon', 'bluegray', roof='solar', lit=.5)
        G.box(m['white'], 18, 17.5, 4, 28, 23, 4.5, True); G.cyl(m['steel'], 18.6, 18, 0, 4, .18); G.cyl(m['steel'], 27.4, 18, 0, 4, .18)
        G.cyl(m['concrete'], 34, 7, .25, .8, 3.2, 40); G.cyl(mat('pool', '#1d4a5e', .08, spec=.9), 34, 7, .8, .84, 2.8, 40)
        trees((3.5, 4), (8, 9), (14, 4.5), (5, 11), (16, 11), (28, 4), (40, 4), (41, 11), (28.5, 11), (11, 6)); top = 13; wide = 63
    elif name == 'store':
        G.flat(asph, 0, 0, 44, 13, .05); lawn(1, 38, 12, 43)
        for i in range(9): G.box(m['paint'], 3 + i * 4.4, 2, .05, 3.15 + i * 4.4, 7, .07)
        for i, c in enumerate(('navy', 'white', 'wine', 'steel', 'char', 'bluegray')):
            x = (3.8, 8.2, 17, 21.4, 30.2, 34.6)[i]; G.box(m['black'], x, 2.3, .25, x + 2, 6.7, .6); G.box(m[c], x, 2.3, .55, x + 2, 6.7, 1.25); G.box(m['gd'], x + .15, 3.3, 1.25, x + 1.85, 5.9, 1.85); G.box(m[c], x + .2, 3.6, 1.85, x + 1.8, 5.6, 1.95)
        bldg(G, m, R, 4, 15, 36, 22, 3, 'big', 'brown', shop='navy', roof='solar', lit=.7); bldg(G, m, R, 13, 23, 18, 14, 6, 'cw', 'white', roof='deck', lit=.5)
        trees((2, 11.5), (13.4, 11.5), (24, 11.5), (35, 11.5), (42, 11.5), (42, 18), (42, 26), (42, 34), (5, 41), (10, 40)); top = 9; wide = 62
    else:
        G.flat(asph, 0, 0, 44, 44, .05); hall(2, 16, 28, 26, 9, corr, 6, yellow); bldg(G, m, R, 3, 4, 14, 9, 3, 'big', 'redbrick', roof='ac', lit=.6)
        for i in range(3): truck(32.5, 17.5 + i * 8.2, ('navy', 'wine', 'green')[i])
        for i in range(4):
            for j in range(3 if i != 2 else 2): G.box(m[('terra', 'navy', 'steel', 'sage')[(i + j) % 4]], 21 + i * 3.1, 2, .05 + j * 2.6, 23.6 + i * 3.1, 8.2, 2.55 + j * 2.6)
        for x in (19.5, 36): G.box(yellow, x, 1, 0, x + .6, 1.6, 13); G.box(yellow, x, 9.4, 0, x + .6, 10, 13)
        G.box(yellow, 19.5, 1, 12.4, 36.6, 1.7, 13.2, True); G.box(yellow, 19.5, 9.3, 12.4, 36.6, 10, 13.2, True); G.box(yellow, 27, .8, 13.2, 29, 10.2, 13.9, True); G.box(m['dark'], 27.4, 4.4, 10.4, 28.6, 6.4, 13.2, True)
        trees((2, 2), (18, 3), (1.6, 13)); top = 9; wide = 63
    G.build(); light(sun=3.1, skys=.95); camera((22, 22, top), wide, int(640 * Q), int(640 * Q), elev=33)
    render(os.path.abspath('hq-' + name + '.png'), int(160 * Q) + 30, film=True, exposure=.95)
for n in sys.argv[2:]: make(n)
