# Pictures of the giant projects: a stadium of your own and a new city district. The island, the rocket and the rest use the pieces of fancy_more.py.
# Usage: giants.py <folder> <picture> ...   (WIDE, HIGH and SAMPLES from the environment)
import fancy, fancy_more
from fancy import *
from fancy_more import palm, SUN
fancy.THINGS.clear()

def oval(rx, ry, k, n=160, p=2.7):
    """One point of a stadium's outline, rounder than a rectangle and squarer than an ellipse."""
    a = 2 * math.pi * k / n; c, s = math.cos(a), math.sin(a); return rx * math.copysign(abs(c) ** (2 / p), c), ry * math.copysign(abs(s) ** (2 / p), s)

def band(rings, m, n=160, smooth=True, keep=lambda k: True):
    """A surface between outlines. Each ring is half length, half width and height."""
    v = [(*oval(rx, ry, k, n), z) for rx, ry, z in rings for k in range(n)]
    return mesh('band', v, [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for i in range(len(rings) - 1) for k in range(n) if keep(k)], m, smooth)

BALLS = {}
def ball(at, r, m):
    """Many small balls, which share one shape."""
    if m.name not in BALLS or BALLS[m.name][0] is not m:
        bpy.ops.mesh.primitive_ico_sphere_add(radius=1, subdivisions=3, location=(0, 0, -500)); e = bpy.context.object.data; e.materials.append(m); BALLS[m.name] = (m, e)
        for q in e.polygons: q.use_smooth = True
    o = bpy.data.objects.new('ball', BALLS[m.name][1]); o.location = at; o.scale = (r, r, r); bpy.context.scene.collection.objects.link(o); return o

def crane(x, y, z, h, arm, turn, m, light):
    for dx, dy in ((-1, -1), (1, -1), (1, 1), (-1, 1)): tube([V((x + dx, y + dy, z)), V((x + dx, y + dy, z + h))], .22, m)
    for k in range(int(h / 4)): tube([V((x - 1, y - 1, z + k * 4)), V((x + 1, y - 1, z + k * 4 + 4))], .14, m)
    d = V((math.cos(turn), math.sin(turn), 0)); top = V((x, y, z + h)); tube([top - d * arm * .3, top + d * arm], .55, m); tube([top + V((0, 0, 7)), top + d * arm * .8], .12, m); tube([top + V((0, 0, 7)), top - d * arm * .28], .12, m); tube([top, top + V((0, 0, 7))], .3, m)
    block(tuple(top - d * arm * .27 - V((0, 0, 1.4))), (4, 2.4, 3), m, turn, .1); tube([top + d * arm * .6, top + d * arm * .6 - V((0, 0, h * .4))], .08, m); ball(tuple(top + V((0, 0, 7.4))), .7, light)

@thing
def stadium():
    """Somebody's own stadium on a game night."""
    dusk('#ffab78', '#7d7fbc', '#162651', 1.0, True, False); R = random.Random(4); moments.skyline(None, random.Random(6), 330, 900, 700, 130, 0, True, (40, 190))
    concrete = mat('concrete', '#8d949f', .8, noise=.12, nscale=.1); skin = mat('skin', '#dfe4ea', .28, metal=.25); dark = mat('dark', '#151a24', .6); white = mat('line', '#f4f7f4', .8); steel = mat('steel', '#c9d0d8', .3, metal=.7); warm = mat('warmglass', '#ffc27a', .3, emit=3.2); blue = mat('blueband', '#3c8dff', .3, emit=7); lamp_ = mat('flood', '#f4f8ff', .3, emit=45)
    # the field, mown in stripes
    for k in range(12): block((-55 + 10 * k, 0, .2), (10, 74, .3), mat('grass%d' % (k % 2), ('#2f8a3a', '#3fa048')[k % 2], .95, noise=.1, nscale=.5), edge=0)
    for x, y, a, b in ((0, 33, 106, .5), (0, -33, 106, .5), (-53, 0, .5, 66), (53, 0, .5, 66), (0, 0, .5, 66)): block((x, y, .42), (a, b, .06), white, edge=0)
    ring((0, 0, .42), 9, .25, white, squash=.2); band([(72, 47, .1), (66, 42, .1)], mat('track', '#23406f', .8)); band([(72, 47, .1), (72, 47, 3)], blue)
    # two tiers full of people
    for r0, z0, rows, rise, run in ((73, 3, 24, .72, 1.0), (97, 27, 26, .98, .92)):
        for k in range(rows): a = k * run; z = z0 + k * rise; band([(r0 + a, r0 - 25 + a, z), (r0 + a + run, r0 - 25 + a + run, z), (r0 + a + run, r0 - 25 + a + run, z + rise)], concrete, smooth=False)
    fans = [mat('fan%d' % k, c, .8) for k, c in enumerate(('#2f6fd6', '#1c4da8', '#e9edf3', '#f0b43c', '#26304a', '#c9a58a'))]; G = Geo()
    for r0, z0, rows, rise, run in ((73, 3, 24, .72, 1.0), (97, 27, 26, .98, .92)):
        for k in range(rows):
            a = r0 + (k + .45) * run; n = int(4.6 * a)
            for i in range(n):
                if i % 41 < 2 or R.random() < .06: continue
                x, y = oval(a, a - 25, i, n); z = z0 + k * rise; w = .42; h = R.uniform(.9, 1.35); m = fans[min(5, int(R.random() ** 1.5 * 6))]; G.box(m, x - w / 2, y - w / 2, z, x + w / 2, y + w / 2, z + h, True)
    G.build('fans')
    band([(97, 72, 20.5), (97, 72, 26.8)], warm); [band([(97.1, 72.1, z), (97.1, 72.1, z + .5)], dark) for z in (20.3, 23.4, 26.6)]; band([(96.9, 71.9, 27), (96.9, 71.9, 28.2)], blue)
    # the outside: fins with light behind them, and a roof that floats over the seats
    band([(122, 97, 0), (124, 99, 20), (128, 103, 52)], mat('inner', '#ffbf80', .5, emit=1.5))
    for k in range(200):
        x, y = oval(125, 100, k, 200); u, w_ = oval(132, 107, k, 200); tube([V((x, y, 0)), V((x * 1.02, y * 1.02, 22)), V((u, w_, 54))], .75, skin)
    band([(134, 109, 53), (136, 111, 56), (134, 109, 58.5), (109, 84, 62), (108, 83, 60.5), (134, 109, 53)], skin); band([(108.2, 83.2, 60.4), (110.5, 85.5, 60.2)], lamp_); band([(136.1, 111.1, 55.6), (136.1, 111.1, 56.6)], blue)
    for k in range(0, 40): x, y = oval(134, 109, k, 40); u, w_ = oval(109, 84, k, 40); tube([V((x, y, 59)), V(((x + u) / 2, (y + w_) / 2, 66)), V((u, w_, 62.5))], .5, steel)
    # the way in, trees and cars
    tarmac = mat('tarmac', '#343b47', .5, noise=.15, nscale=.1); band([(240, 215, .06), (124, 99, .06)], mat('plaza', '#6c7480', .6, noise=.15, nscale=.05)); leaf = mat('leaf', '#2e5f38', .9, noise=.3, nscale=.4); glowm = mat('streetlight', '#ffd9a0', .3, emit=40)
    for k in range(110):
        x, y = oval(160 + 9 * (k % 3), 137 + 9 * (k % 3), k, 110); ball((x, y, 4.6), R.uniform(2.3, 3.6), leaf)
        if k % 4 == 0: u, w_ = oval(148, 124, k, 110); tube([V((u, w_, 0)), V((u, w_, 7))], .14, dark); ball((u, w_, 7.2), .5, glowm)
    G = Geo(); P = [mat('person%d' % k, c, .8) for k, c in enumerate(('#2f6fd6', '#e9edf3', '#1c2740', '#f0b43c'))]
    for _ in range(1500): a = R.uniform(0, 6.283); q = R.uniform(128, 205); x, y = q * math.cos(a), (q - 24) * math.sin(a); G.box(R.choice(P), x - .3, y - .3, .1, x + .3, y + .3, 1.8, True)
    G.build('people')
    for x, y in ((-52, -32), (52, -32), (-52, 32), (52, 32)): lamp('SPOT', (x * 1.7, y * 2, 60), (x * .3, y * .3, 0), 420000, '#f2f6ff', 75)
    lamp(*SUN); camera_at((165, -292, 262), (2, 2, 12), 50); bloom(.35)

@thing
def district():
    """A new part of a city at the water, half of it still going up."""
    sea(900, .2, 5, view=(0, 1), color='#0c2c46', low='#ffb27e', mid='#8284bd', high='#1b2f63'); R = random.Random(12); M = boat_mats(); leaf = mat('leaf', '#2f6b39', .85, noise=.3, nscale=.4); lawn = mat('lawn', '#47803f', .95, noise=.3, nscale=.05); stone = mat('stone', '#b9b4a8', .8, noise=.15, nscale=.1); road = mat('road', '#2b303a', .6, noise=.1); glowm = mat('streetlight', '#ffd9a0', .3, emit=32); earthm = mat('dig', '#8a6d4c', .95, noise=.3, nscale=.06)
    block((0, 330, 1.2), (900, 640, 5), road, edge=.4); block((0, 15, 3.9), (900, 14, .8), stone, edge=.1); block((-60, 52, 3.95), (420, 58, .8), lawn, edge=.2)
    wins = [mat('win%d' % k, c, .4, emit=p) for k, (c, p) in enumerate((('#ffb768', 1.5), ('#ffcf98', 1.1), ('#b9cdf5', .8)))]; off = mat('winoff', '#3c5677', .12, spec=.8)
    walls = [mat('wall%d' % k, c, .45, noise=.06) for k, c in enumerate(('#8d887f', '#66707e', '#46586b', '#83604b', '#9aa1a8', '#39465a'))]; G = Geo()
    def tower(x, y, a, b, h, wall, z=3.7, step=3.7, lit=.5, wide=2.6):
        G.box(wall, x, y, z, x + a, y + b, z + h)
        for f in range(int(h / step)):
            q = z + .9 + f * step
            for k in range(int((a - .8) / wide)): G.quad(R.choice(wins) if R.random() < lit else off, *[(x + .7 + k * wide + dx, y - .07, q + dz) for dx, dz in ((0, 0), (wide * .74, 0), (wide * .74, 2.3), (0, 2.3))])
            for k in range(int((b - .8) / wide)):
                for side, sg in ((x + a + .07, 1), (x - .07, -1)): p = [(side, y + .7 + k * wide + dy, q + dz) for dy, dz in ((0, 0), (wide * .74, 0), (wide * .74, 2.3), (0, 2.3))]; G.quad(R.choice(wins) if R.random() < lit else off, *(p if sg > 0 else p[::-1]))
    for j in range(8):
        for i in range(-9, 10):
            x, y = i * 46 - 16 + (6 if j % 2 else 0), 94 + j * 54; new = x > 118 and j < 6
            if new: continue
            tall = R.uniform(28, 70) + 120 * math.exp(-((x + 40) / 90) ** 2 - ((j - 3) / 2.2) ** 2) * R.uniform(.6, 1.15); w = R.choice(walls); a, b = R.uniform(25, 33), R.uniform(25, 34)
            if (i, j) == (-1, 2): continue
            tower(x, y, a, b, tall * .35, R.choice(walls), lit=.34); tower(x + 3, y + 3, a - 6, b - 6, tall, w, lit=R.uniform(.12, .32))
            if R.random() < .5: G.box(lawn if R.random() < .5 else road, x + 6, y + 6, 3.7 + tall, x + a - 6, y + b - 6, 3.7 + tall + 2.5)
    G.build('towers')
    # the landmark: a glass tower that gets slimmer, with a crown of light
    cx, cy = -46, 220; glass = mat('landmark', '#3f6f9e', .06, metal=.55, spec=1); H = 262; n = 48; v, f = [], []
    for k in range(61): t = k / 60; r = 19 * (1 - .62 * t ** 1.6); tw = t * 1.3; v += [(cx + r * math.copysign(abs(math.cos(2 * math.pi * i / n)) ** .62, math.cos(2 * math.pi * i / n)) * math.cos(tw) - r * math.copysign(abs(math.sin(2 * math.pi * i / n)) ** .62, math.sin(2 * math.pi * i / n)) * math.sin(tw), cy + r * math.copysign(abs(math.cos(2 * math.pi * i / n)) ** .62, math.cos(2 * math.pi * i / n)) * math.sin(tw) + r * math.copysign(abs(math.sin(2 * math.pi * i / n)) ** .62, math.sin(2 * math.pi * i / n)) * math.cos(tw), 3.7 + H * t) for i in range(n)]
    for k in range(60):
        for i in range(n): f.append((k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i))
    o = mesh('landmark', v, f, glass); o.data.materials.append(wins[0]); o.data.materials.append(wins[1])
    for q in o.data.polygons: q.material_index = (1 if R.random() < .7 else 2) if R.random() < .16 else 0; q.use_smooth = False
    cylinder((cx, cy, 3.7 + H + 2), 7.5, 5, mat('crownlight', '#ffe2b0', .3, emit=14)); tube([V((cx, cy, H)), V((cx, cy, H + 46))], .8, M['chrome'])
    # the part that is still going up
    block((232, 250, 3.9), (236, 330, .6), earthm, edge=.1); con = mat('bare', '#a4a5a3', .85, noise=.1); orange = mat('craneorange', '#e8842a', .45); redl = mat('beacon', '#ff4a30', .4, emit=40); net = mat('work', '#ffcf8c', .4, emit=5)
    B = Geo()
    for i, j, fl in ((0, 0, 9), (1, 0, 4), (2, 0, 13), (3, 0, 2), (0, 1, 21), (1, 1, 14), (2, 1, 6), (0, 2, 30), (1, 2, 24), (2, 2, 17), (3, 1, 9), (3, 2, 20)):
        x, y = 148 + i * 54, 130 + j * 84
        for k in range(fl + 1): B.box(con, x - 15, y - 15, 4.1 + k * 4, x + 15, y + 15, 4.6 + k * 4, True)
        for dx in (-14, -5, 5, 14):
            for dy in (-14, 0, 14): B.box(con, x + dx - .45, y + dy - .45, 4.2, x + dx + .45, y + dy + .45, 8.2 + fl * 4)
        block((x, y, 4.2 + fl * 2 + 3), (8, 8, fl * 4 + 8), con, edge=0); [ball((x + R.uniform(-13, 13), y - 14.5, 6.6 + 4 * R.randrange(fl + 1)), .55, net) for _ in range(int(fl * 1.6) + 2)]
        if (i + j) % 2 == 0 or fl > 18: crane(x + 19, y + 2, 4, fl * 4 + 42, 46, R.uniform(0, 6.28), orange, redl)
    B.build('bare')
    # the park at the water, its paths, trees and lights, and boats
    block((-60, 46, 4.45), (400, 3.4, .1), stone, edge=0); [block((x, 52, 4.46), (3, 54, .1), stone, edge=0) for x in (-210, -130, -50, 30, 110)]; turned((-50, 52, 4.2), [(11, 0), (11, .9), (9.6, .9), (9.6, .5), (0, .5)], stone); cylinder((-50, 52, 4.8), 9.6, .1, M['pool'])
    for _ in range(210):
        x, y = R.uniform(-262, 144), R.uniform(27, 78)
        if abs(y - 46) < 4 or (x + 50) ** 2 + (y - 52) ** 2 < 260: continue
        r = R.uniform(2.2, 4.4); ball((x, y, 5 + r), r, leaf); tube([V((x, y, 4)), V((x, y, 6 + r))], .3, M['dark'])
    for x in range(-440, 445, 16): tube([V((x, 10.5, 4)), V((x, 10.5, 9))], .12, M['dark']); ball((x, 10.5, 9.2), .5, glowm)
    for x in range(-440, 445, 22): [ball((x, y, 10), .5, glowm) for y in range(86, 500, 54)]
    for x, k in ((-150, .8), (-20, .55), (70, .7)):
        before = set(bpy.data.objects); yacht(40, 8, 2.6, [(.16, .70, .88, .04, 2.8), (.22, .62, .80, .08, 2.4)], 'white', 2.4); g = grouped(set(bpy.data.objects) - before, (0, 0, R.choice((0, math.pi))), (x, -34 - 30 * k, 0)); g.scale = (k,) * 3
    lamp(*SUN); camera_at((190, -450, 215), (40, 150, 100), 50); bloom(.35)

if __name__ == '__main__':
    folder = sys.argv[1]; os.makedirs(folder, exist_ok=True)
    for name in sys.argv[2:] or list(THINGS):
        reset(); MATS.clear(); THINGS[name](); finish(os.path.join(folder, name + '.png')); print('drew', name, flush=True)
