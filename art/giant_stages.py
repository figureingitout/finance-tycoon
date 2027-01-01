# The giant projects, one picture for every stage: "island-0" while the first step is being built, "island-4" when all of it stands.
# Usage: giant_stages.py <folder> <picture> ...   (WIDE, HIGH and SAMPLES from the environment). Then: cwebp/jpeg into Resources/Art/photo as giant-<picture>.jpg
import giants
from giants import *
from fancy_more import stars, earth, chopper
fancy.THINGS.clear(); STAGES = {}
def stages(name, *numbers):
    def keep(f):
        for k in numbers: STAGES['%s-%d' % (name, k)] = lambda k=k: f(k)
        return f
    return keep

def land(rx, ry, z0, z1, m, wob, seed, flat=.8, n=200, at=(0, 0)):
    """A flat hill with a soft outline."""
    q = random.Random(seed); ph = [q.uniform(0, 6.28) for _ in range(4)]; v, f = [(at[0], at[1], z1)], []
    for t, z in ((flat, z1), (.93, (z0 + z1) / 2 + .2 * (z1 - z0)), (1, z0)):
        for i in range(n): a = 2 * math.pi * i / n; e = 1 + wob * (math.sin(2 * a + ph[0]) + .6 * math.sin(3 * a + ph[1]) + .4 * math.sin(5 * a + ph[2])); v.append((at[0] + rx * t * e * math.cos(a), at[1] + ry * t * e * math.sin(a), z))
    f += [(0, 1 + i, 1 + (i + 1) % n) for i in range(n)]
    for k in range(2): f += [(1 + k * n + i, 1 + (k + 1) * n + i, 1 + (k + 1) * n + (i + 1) % n, 1 + k * n + (i + 1) % n) for i in range(n)]
    return mesh('land', v, f, m)

WINS = lambda: [mat('win%d' % k, c, .4, emit=p) for k, (c, p) in enumerate((('#ffb768', 1.5), ('#ffcf98', 1.1), ('#b9cdf5', .8)))]
def tower(G, R, x, y, a, b, h, wall, z, lit=.4, step=3.7, wide=2.6):
    """A house with rows of windows, with its front left corner at x and y."""
    off = mat('winoff', '#3c5677', .12, spec=.8); wins = WINS(); G.box(wall, x, y, z, x + a, y + b, z + h)
    for f in range(int(h / step)):
        q = z + .9 + f * step
        for k in range(int((a - .8) / wide)): G.quad(R.choice(wins) if R.random() < lit else off, *[(x + .7 + k * wide + dx, y - .07, q + dz) for dx, dz in ((0, 0), (wide * .74, 0), (wide * .74, 2.3), (0, 2.3))])
        for k in range(int((b - .8) / wide)):
            for side, sg in ((x + a + .07, 1), (x - .07, -1)): p = [(side, y + .7 + k * wide + dy, q + dz) for dy, dz in ((0, 0), (wide * .74, 0), (wide * .74, 2.3), (0, 2.3))]; G.quad(R.choice(wins) if R.random() < lit else off, *(p if sg > 0 else p[::-1]))

# ---- The island ------------------------------------------------------------------------------------------

def workship(x, y, turn, M, k=1.0, spray=None):
    """A ship that carries sand, and the arc of sand that it throws."""
    before = set(bpy.data.objects); red = mat('shipred', '#9c3327', .5); yellow = mat('shipyellow', '#d99a2b', .5)
    loft('hull', [(-38, 7, 0, 5), (-20, 8, -1, 5), (20, 8, -1, 5), (34, 5, -1, 6), (42, .6, 0, 7)], red, 40, 50, 4); block((2, 0, 5.2), (46, 10, 1), mat('hold', '#c9b07c', .95), edge=.1); block((-28, 0, 9), (10, 12, 8), M['white'], edge=.3); block((-28, 0, 14.2), (8, 11, 2.6), M['glass'], edge=.2); block((-28, 0, 16), (9.5, 13, .7), M['white'], edge=.1); tube([V((-32, 0, 16)), V((-32, 0, 24))], .5, yellow); [tube([V((x, -5, 5)), V((x, -5, 13)), V((x, 5, 13)), V((x, 5, 5))], .35, yellow) for x in (-12, 4, 18)]; tube([V((-20, 0, 7)), V((34, 0, 8.5)), V((40, 0, 11))], .7, yellow)
    ball((-32, 0, 24.4), .7, M['spot']); [ball((x, s * 6.4, 7.4), .4, M['spot']) for x in range(-14, 34, 8) for s in (-1, 1)]
    g = grouped(set(bpy.data.objects) - before, (0, 0, turn), (x, y, 0)); g.scale = (k,) * 3
    if not spray: return
    R = random.Random(int(x)); sandy = mat('spray', '#d9bf8b', 1, alpha=.55); d = V((math.cos(turn), math.sin(turn), 0)); start = V((x, y, 11 * k)) + d * 41 * k
    for i in range(420): t = R.random() ** .8; s = .6 + 3.4 * t; p = start + d * spray * t + V((R.gauss(0, s), R.gauss(0, s), 34 * k * 4 * t * (1 - t) * .55 + R.gauss(0, s) - 10 * k * t)); p.z > 0 and ball(p, R.uniform(.5, 1.5) * (1 + .5 * t), sandy)

def fading(m, rx, ry, start=.74):
    """Water over sand gets deeper to the outside until it is the open sea."""
    n = m.node_tree.nodes; k = m.node_tree.links; g = n.new('ShaderNodeNewGeometry'); v = n.new('ShaderNodeVectorMath'); v.operation = 'DIVIDE'; v.inputs[1].default_value = (rx, ry, 1e6); k.new(g.outputs['Position'], v.inputs[0]); l = n.new('ShaderNodeVectorMath'); l.operation = 'LENGTH'; k.new(v.outputs[0], l.inputs[0])
    r = n.new('ShaderNodeMapRange'); r.interpolation_type = 'SMOOTHSTEP'; r.inputs[1].default_value = start; r.inputs[2].default_value = 1; r.inputs[3].default_value = 1; r.inputs[4].default_value = 0; k.new(l.outputs['Value'], r.inputs[0]); k.new(r.outputs[0], n['Principled BSDF'].inputs['Alpha'])

@stages('island', 0, 1, 2, 3, 4)
def island(stage):
    sea(2000, .3, 6, view=(-.5, .86), color='#0a3a50'); M = boat_mats(); R = random.Random(8); sand = mat('sand', '#e6d3a4', .95, noise=.12, nscale=.06); wet = mat('wetsand', '#b99f6c', .7, noise=.2, nscale=.05); grass = mat('grass', '#3f7a38', .95, noise=.35, nscale=.04); fair = mat('fair', '#5b9c48', .95, noise=.1, nscale=.05); leaf = mat('leaf', '#2c6a35', .8, noise=.3, nscale=.3); bark = mat('bark', '#6b5138', .9); shallow = mat('shallow', '#1fa3a8', .12, noise=.2, nscale=.02); rock = mat('rock', '#6c6a66', .95, noise=.3, nscale=.3); road = mat('road', '#59606c', .7); deep = mat('runway', '#3b424e', .7); lamp_ = mat('streetlight', '#ffd9a0', .3, emit=30)
    SX, SY = 330, 215
    fading(shallow, SX * 1.46, SY * 1.56, .62); land(SX * 1.5, SY * 1.6, -.3, .3, shallow, .04, 1, .97)
    if stage == 0:
        land(150, 90, -.4, 3.5, sand, .10, 3, .7, at=(-95, 25)); land(215, 130, -.5, 1.1, wet, .10, 3, .9, at=(-80, 20)); land(60, 34, -.4, 1.6, sand, .12, 5, .7, at=(190, -40)); land(95, 56, -.5, .8, wet, .12, 5, .9, at=(190, -40))
        workship(-30, -235, 1.75, M, 1.25, 120); workship(330, 65, 2.72, M, 1.25, 110); workship(120, -330, .3, M, 1.1)
        for x, y, t in ((-120, 30, .3), (-60, 52, 1.2), (-150, 8, 2.0), (-88, 5, .9)): block((x, y, 6), (11, 5, 3.2), mat('digger', '#e0a22c', .5), t, .3); block((x - 2, y, 9), (4, 4, 3.4), M['glass'], t, .2); tube([V((x + 4, y, 8)), V((x + 11, y + 2, 14)), V((x + 16, y + 3, 7))], .7, mat('digger', '#e0a22c', .5))
    else:
        land(SX, SY, -.6, 5, sand, .06, 1, .90)
        if stage >= 2: land(SX * .86, SY * .82, 4.6, 7, grass, .05, 1, .93)
        for i in range(520): # A ring of rocks keeps the sea out
            a = R.uniform(.2, 3.3) if i < 400 else R.uniform(-.55, .2); e = 1 + .06 * (math.sin(2 * a + .84 * 1) * 0); q = 1.12; x, y = SX * q * math.cos(a), SY * q * math.sin(a) * 1.02; ball((x + R.gauss(0, 3), y + R.gauss(0, 3), R.uniform(0, 2.4)), R.uniform(2, 4.4), rock)
    G = Geo()
    if stage == 1:
        workship(-390, -190, .55, M, 1.2, 70)
        for i in range(46): a = R.uniform(0, 6.28); q = R.random() ** .5 * .78; land(R.uniform(12, 34), R.uniform(8, 20), 4.7, 5.5 + .03 * i, grass, .2, i, .8, 40, (SX * q * math.cos(a), SY * q * math.sin(a)))
        for i in range(60): a = R.uniform(0, 6.28); q = R.random() ** .5 * .8; palm(SX * q * math.cos(a), SY * q * math.sin(a), 5, R.uniform(8, 13), R.uniform(-3, 3), bark, leaf, i)
        block((-20, -20, 6.5), (26, 12, 4), M['white'], .2, .3); block((20, 2, 6.3), (16, 9, 3.4), M['warm'], .2, .3); [block((60 + 26 * k, 30 - 12 * k, 7), (11, 5, 3.6), mat('digger', '#e0a22c', .5), k, .3) for k in range(3)]
    if stage >= 2:
        # the harbor: two arms of rock, piers and boats
        for k in range(150): a = -2.72 + .9 * k / 149; x, y = -150 + 175 * math.cos(a), -110 + 190 * math.sin(a); ball((x + R.gauss(0, 2), y + R.gauss(0, 2), 1.6), R.uniform(3, 5), rock); ball((x + 5, y + 4, 1), R.uniform(3, 5), rock)
        for k in range(4): x = -215 + 44 * k; block((x, -232, 2.4), (4.5, 92, .9), M['teak'], edge=.1); [ball((x, -192 - 14 * i, 4.4), .7, M['spot']) for i in range(7)]
        for k, (x, y, s) in enumerate(((-226, -222, .62), (-204, -240, .5), (-182, -214, .8), (-160, -236, .55), (-138, -218, .62), (-116, -236, .7), (-94, -216, .5), (-71, -232, .9))): before = set(bpy.data.objects); yacht(66, 11.5, 4.0, [(.16, .70, .88, .04, 4), (.22, .62, .80, .08, 3.6)], 'white', 2.4); g = grouped(set(bpy.data.objects) - before, (0, 0, math.pi / 2), (x + 5, y, 0)); g.scale = (s,) * 3
        before = set(bpy.data.objects); yacht(150, 22, 9, [(.10, .80, .92, .03, 6), (.14, .74, .86, .05, 6), (.18, .68, .80, .08, 6), (.24, .6, .7, .1, 5)], 'white', 2.4); g = grouped(set(bpy.data.objects) - before, (0, 0, .05), (-90, -335, 0)) # a ferry
        # the airport at the back
        block((70, 112, 7.25), (330, 24, .6), deep, -.03, 0); [block((-80 + 24 * i, 116.5 - .72 * i, 7.6), (11, 1.1, .1), M['white'], -.03, 0) for i in range(13)]; [ball((-92 + 20.5 * i, 112 - .6 * i + s * 14 + 4, 8), .7, lamp_) for i in range(17) for s in (-1, 1)]
        block((120, 78, 11), (70, 16, 8), M['white'], -.03, .4); block((120, 69.6, 11), (66, .4, 5), M['warm'], -.03, 0); cylinder((172, 76, 18), 3, 24, M['white']); cylinder((172, 76, 31), 5.4, 4, M['glass']); cylinder((172, 76, 33.6), 6, .8, M['white'])
        for x, y, t in ((20, 112, 3.1), (70, 90, 1.2), (175, 96, 1.9)): body = before = set(bpy.data.objects); loft('jetbody', [(-14, .5, 2.6, 3.8), (-9, 1.5, 1.2, 4), (8, 1.5, 1, 4), (13, .9, 1.2, 3), (15, .1, 1.8, 2.2)], M['white'], 24, 30, 2.2); mesh('wing', [(-3, -15, 1.6), (0, -15, 1.6), (4, 0, 1.6), (0, 15, 1.6), (-3, 15, 1.6), (-3, 0, 1.6)], [(0, 1, 2, 3, 4, 5)], M['white'], False); block((-12.5, 0, 6), (3, .3, 5), M['navy'], edge=0); g = grouped(set(bpy.data.objects) - before, (0, 0, t), (x, y, 7.4)); g.scale = (1.25,) * 3
        # one road around
        for i in range(200):
            a = 2 * math.pi * i / 200; x, y = SX * .72 * math.cos(a), SY * .66 * math.sin(a)
            if y < 92: b = 2 * math.pi * (i + 1) / 200; u, w = SX * .72 * math.cos(b), SY * .66 * math.sin(b); G.quad(road, *[(p, q, 7.2) for p, q in ((x * .985, y * .97), (x * 1.015, y * 1.03), (u * 1.015, w * 1.03), (u * .985, w * .97))]); i % 5 == 0 and ball((x * 1.03, y * 1.05, 10), .8, lamp_)
    hotels = []
    if stage >= 3:
        # hotels along the beach in front, each a curved row of balconies, and villas over the water
        for k, (x, y, fl, t) in enumerate(((20, -128, 11, .05), (108, -122, 15, .25), (186, -92, 9, .55), (236, -42, 12, .95), (-246, -6, 9, -1.1), (-236, 52, 12, -1.6))):
            hotels.append((x, y)); before = set(bpy.data.objects)
            for f in range(fl):
                n = 18; r = 46; z = f * 3.8
                pts = [(r * math.sin(b), r * (math.cos(b) - 1)) for b in ((i / n - .5) * 1.25 for i in range(n + 1))]
                mesh('floor', [(px, -(-py), z + 3.3) for px, py in pts] + [(px * .72, py * .72 + 13, z + 3.3) for px, py in pts] + [(px, py, z + 3.9) for px, py in pts] + [(px * .72, py * .72 + 13, z + 3.9) for px, py in pts], [(i, i + 1, n + 2 + i, n + 1 + i) for i in range(n)] + [(2 * (n + 1) + i, 3 * (n + 1) + i, 3 * (n + 1) + i + 1, 2 * (n + 1) + i + 1) for i in range(n)] + [(i, 2 * (n + 1) + i, 2 * (n + 1) + i + 1, i + 1) for i in range(n)], M['white'], False)
                for i in range(n): a, b = pts[i], pts[i + 1]; w = [(a[0] * .97, a[1] + 1.4, z + .2), (b[0] * .97, b[1] + 1.4, z + .2), (b[0] * .97, b[1] + 1.4, z + 3.3), (a[0] * .97, a[1] + 1.4, z + 3.3)]; mesh('room', w, [(0, 1, 2, 3)], R.choice(WINS()) if R.random() < .42 else M['glass'], False)
                mesh('back', [(pts[0][0] * .72, pts[0][1] * .72 + 13, z), (pts[-1][0] * .72, pts[-1][1] * .72 + 13, z), (pts[-1][0] * .72, pts[-1][1] * .72 + 13, z + 3.9), (pts[0][0] * .72, pts[0][1] * .72 + 13, z + 3.9), (pts[0][0], pts[0][1], z), (pts[-1][0], pts[-1][1], z), (pts[-1][0], pts[-1][1], z + 3.9), (pts[0][0], pts[0][1], z + 3.9)], [(0, 1, 2, 3), (4, 0, 3, 7), (5, 1, 2, 6)], M['white'], False)
                for i in range(1, n - 1): a, b = pts[i], pts[i + 1]; u = [(a[0] * .72, a[1] * .72 + 13.1, z + .7), (b[0] * .72 - .5, b[1] * .72 + 13.1, z + .7), (b[0] * .72 - .5, b[1] * .72 + 13.1, z + 3), (a[0] * .72, a[1] * .72 + 13.1, z + 3)]; mesh('backroom', [(px, 13.1 + pts[0][1] * .72 * 1.0, pz) for px, _, pz in u], [(3, 2, 1, 0)], R.choice(WINS()) if R.random() < .3 else M['glass'], False)
            g = grouped(set(bpy.data.objects) - before, (0, 0, t), (x, y, 7)); d = V((math.sin(t), -math.cos(t), 0)); cylinder(V((x, y, 7.3)) + d * 17, 9, .4, M['pool']); cylinder(V((x, y, 7.2)) + d * 17, 11, .3, M['white'])
        for arm, (x, y, t) in enumerate(((176, -196, -1.48), (232, -170, -1.25))):
            d = V((math.cos(t), math.sin(t), 0)); n = V((-d.y, d.x, 0)); a, b = V((x, y, 2)), V((x, y, 2)) + d * 120; block((a + b) / 2, (122, 2.6, .5), M['teak'], t, 0)
            for i in range(8):
                for s in (-1, 1): p = a + d * (14 + 15 * i) + n * s * 9.5; block(p, (9, 9, .7), M['teak'], t, 0); block(p + V((0, 0, 2.3)), (6.6, 6.6, 3.4), M['warm'], t, .1); turned(p + V((0, 0, 4)), [(6.2, 0), (.2, 4.4)], mat('thatch', '#7b6040', .95, noise=.3), 4)
        # a golf course on the left
        for k in range(7): a = k * .9; x, y = -150 + 52 * math.cos(a) * 1.2, 20 + 52 * math.sin(a); land(26, 13, 6.8, 7.5, fair, .2, k, .85, 60, (x, y)); cylinder((x + 9, y + 2, 7.6), 4, .1, mat('hole', '#7fbf62', .9)); land(5, 3.5, 7, 7.6, sand, .2, k, .8, 30, (x - 9, y - 3)); tube([V((x + 9, y + 2, 7.6)), V((x + 9, y + 2, 13))], .15, M['white'])
    if stage >= 4:
        walls = [mat('wall%d' % k, c, .5, noise=.06) for k, c in enumerate(('#e8e2d5', '#d8c5a6', '#cfd6dc', '#c98f6a', '#f1efe9', '#9fb1bf'))]
        for i in range(-3, 9):
            for j in range(-3, 4):
                x, y = 42 + i * 27, -12 + j * 25
                if (x / (SX * .66)) ** 2 + (y / (SY * .56)) ** 2 > 1 or (i, j) in ((1, 0), (2, 0), (1, 1), (2, 1)): continue
                h = R.uniform(12, 26) + 74 * math.exp(-((x - 120) / 70) ** 2 - ((y - 10) / 36) ** 2) * R.uniform(.55, 1.2); tower(G, R, x, y, 19, 17, h, R.choice(walls), 7, .45); G.box(mat('roofgreen', '#4c8a47', .9), x + 2, y + 2, 7 + h, x + 17, y + 15, 8 + h) if R.random() < .5 else G.box(walls[2], x + 5, y + 5, 7 + h, x + 12, y + 11, 10 + h)
        for i in range(-3, 10): G.box(road, 42 + i * 27 - 6, -88, 7, 42 + i * 27 - 1.5, 84, 7.3)
        for j in range(-3, 5): G.box(road, -44, -12 + j * 25 - 6, 7, 282, -12 + j * 25 - 2, 7.32); [ball((-40 + 27 * i, -12 + j * 25 - 4, 11), .7, lamp_) for i in range(12)]
        cylinder((95, 14, 7.5), 9, .6, M['white']); cylinder((95, 14, 7.9), 8, .4, M['pool']); [ball((80 + R.uniform(0, 34), -8 + R.uniform(0, 44), 10), R.uniform(2, 3.6), leaf) for _ in range(26)]
    G.build('streets') if stage >= 2 else None
    if stage >= 2:
        for i in range(330):
            a = R.uniform(0, 6.283); q = R.uniform(.25, .97) ** .6; x, y = SX * .82 * q * math.cos(a), SY * .78 * q * math.sin(a)
            if y > 60 and -110 < x < 250 or any((x - u) ** 2 + (y - w) ** 2 < 2100 for u, w in hotels) or stage == 4 and -46 < x < 285 and -92 < y < 88 or stage >= 3 and (x + 150) ** 2 + (y - 20) ** 2 < 3600: continue
            if i % 3: palm(x, y, 7, R.uniform(10, 17), R.uniform(-3, 3), bark, leaf, i)
            else: ball((x, y, 8.5), R.uniform(3, 6), leaf)
    lamp(*SUN); lamp('AREA', (0, -260, 240), (0, 0, 10), 2600000, '#ffe0c0', 260).visible_glossy = False; camera_at((250, -760, 300), (-4, -62, 6), 55); bloom(.3)

# ---- The space company -----------------------------------------------------------------------------------

def ship(H, r, M, upto=1.0, fins=True):
    """The company's own rocket: a white tube with a dark nose and small fins. Up to a part of its height while it is being built."""
    steel = mat('hullwhite', '#e9ebee', .28, noise=.04, nscale=.2); black = mat('tiles', '#20242c', .5); line = mat('accent', '#e0762f', .4)
    shape = [(r * .92, 0), (r, H * .015), (r, H * .62), (r, H * .80), (r * .93, H * .87), (r * .74, H * .93), (r * .42, H * .98), (r * .1, H)]
    cut_ = [(a, z) for a, z in shape if z <= H * upto]; cut_ += [(r, H * upto), (r * .9, H * upto)] if upto < 1 else []
    turned((0, 0, 0), cut_, steel); [turned((0, 0, 0), [(r * 1.006, H * a), (r * 1.006, H * b)], m) for a, b, m in ((.10, .115, line), (.55, .575, black), (.58, .587, line)) if b < upto]
    if upto >= 1: turned((0, 0, 0), [(r * 1.004, H * .80), (r * .935, H * .87), (r * .745, H * .93), (r * .425, H * .981), (r * .1, H * 1.002), (0, H * 1.003)], black); [block((r * .80 * math.cos(a), r * .80 * math.sin(a), H * .835), (r * .5, r * .28, H * .012), M['warm'], a, .05) for a in (-1.9, -1.5, -1.1, -.7)]
    for a in (math.pi / 4 + math.pi / 2 * k - .3 for k in range(4)):
        d = V((math.cos(a), math.sin(a), 0)); n = V((-d.y, d.x, 0)) * .18
        if fins: v = [d * r * .9 + V((0, 0, H * .01)), d * r * 1.9 + V((0, 0, -H * .01)), d * r * 1.9 + V((0, 0, H * .05)), d * r * .9 + V((0, 0, H * .16))]; mesh('fin', [p - n for p in v] + [p + n for p in v], [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], black, False)
    for k in range(9): a = k * math.pi / 4; q = 0 if k == 8 else r * .6; turned((q * math.cos(a), q * math.sin(a), 0), [(r * .20, -2.4), (r * .15, -1), (r * .07, .2)], M['dark'], 32)

def gantry(x, y, h, beam, half=3.2, step=5):
    for dx in (-half, half):
        for dy in (-half, half): tube([V((x + dx, y + dy, 0)), V((x + dx, y + dy, h))], .34, beam)
    for k in range(int(h / step)):
        z = k * step
        for (ax, ay), (bx, by) in (((-half, -half), (half, -half)), ((half, -half), (half, half)), ((-half, half), (-half, -half))): tube([V((x + ax, y + ay, z)), V((x + bx, y + by, z + step))], .15, beam); tube([V((x + ax, y + ay, z + step)), V((x + bx, y + by, z + step))], .17, beam)

def panel_(size, at, turn, M, cells=6):
    """A solar panel with its cells."""
    cell = mat('cells', '#16306f', .2, metal=.4, spec=.9); edge_ = mat('celledge', '#c9d0da', .3, metal=.6); before = set(bpy.data.objects); w, h = size; block((0, 0, 0), (w, h, .06), edge_, edge=0)
    for i in range(cells): block((-w / 2 + w * (i + .5) / cells, 0, .05), (w / cells * .92, h * .94, .04), cell, edge=0)
    return grouped(set(bpy.data.objects) - before, turn, at)

@stages('space', 0)
def space_yard(_):
    """The first rocket, half built."""
    dusk('#ffa66e', '#7a78b4', '#152550', 1.0, True, False); M = boat_mats(); R = random.Random(3); ground = mat('pad', '#3a4150', .7, noise=.2); beam = mat('beam', '#c9ced6', .4, metal=.6); orange = mat('craneorange', '#e8842a', .45); red = mat('beacon', '#ff4a30', .4, emit=40); warm = M['warm']
    before = set(bpy.data.objects); ship(70, 5, M, .55); grouped(set(bpy.data.objects) - before, (0, 0, 0), (0, 0, 8)); turned((0, 0, 0), [(9, 0), (8.6, 4.4), (6, 4.6), (6, 0)], ground, 64); [block((6 * math.cos(a), 6 * math.sin(a), 6), (.9, .9, 4), M['dark'], a, 0) for a in (math.pi / 4 * i for i in range(8))]
    for z in range(8, 50, 7): # scaffolding with lamps around it
        ring((0, 0, z), 7.4, .22, beam, squash=1); ring((0, 0, z + 1.3), 7.4, .1, beam); [ball((7.4 * math.cos(a), 7.4 * math.sin(a), z + 2), .28, M['spot']) for a in (k * math.pi / 5 for k in range(10))]
    for k in range(10): a = k * math.pi / 5; tube([V((7.4 * math.cos(a), 7.4 * math.sin(a), 0)), V((7.4 * math.cos(a), 7.4 * math.sin(a), 50))], .18, beam)
    crane(-24, 6, 0, 92, 52, -.24, orange, red)
    before = set(bpy.data.objects); ship(70, 5, M, 1, False); top = set(bpy.data.objects) - before
    for o in list(top): # the upper half hangs from the crane
        me = o.data
        if not hasattr(me, 'vertices'): continue
        z = [(o.matrix_world @ v.co).z for v in me.vertices]
        if max(z) < 44: top.discard(o); bpy.data.objects.remove(o)
        else:
            for v in me.vertices:
                p = o.matrix_world @ v.co
                if p.z < 42: p.z = 42; v.co = o.matrix_world.inverted() @ p
    grouped(top, (0, 0, 0), (0, 0, 21)); tube([V((0, 0, 92)), V((0, 0, 99))], .16, M['dark'])
    # the hall where the next ones are built
    for k, x in enumerate((46, 84)): block((x, 62, 17), (34, 50, 34), mat('hall', '#8d97a6', .5), edge=.4); block((x, 36.8, 14), (22, .4, 27), warm, edge=0); [block((x - 11 + 5.5 * i, 36.5, 14), (.4, .4, 27), M['dark'], edge=0) for i in range(5)]; block((x, 62, 34.6), (35, 51, .8), M['white'], edge=.1)
    before = set(bpy.data.objects); ship(40, 4.4, M, 1); g = grouped(set(bpy.data.objects) - before, (0, math.pi / 2, -.9), (30, 8, 5.4)); [block((34 + 7 * k, 0 - 9 * k, 1.4), (3, 9, 2.8), M['dark'], -.9, 0) for k in range(4)]
    for x, y, t in ((-18, -22, .4), (18, -30, 2.2), (-40, -8, 1.0)): block((x, y, 1.8), (7, 2.8, 2.6), M['white'], t, .3); block((x + 3.4 * math.cos(t), y + 3.4 * math.sin(t), 1.5), (1.8, 2.6, 2.2), M['glass'], t, .2)
    skin = mat('helmet', '#f0b43c', .5); vest = mat('vest', '#e8842a', .6); [person((R.uniform(-26, 26), R.uniform(-34, -12), 0), vest, skin, 1.8) for _ in range(14)]
    for a in (-.7, -1.9, -2.6): lamp('SPOT', (math.cos(a) * 50, math.sin(a) * 50, 3), (0, 0, 42), 260000, '#fff0d8', 46)
    lamp(*SUN); camera_at((58, -124, 11), (9, 0, 46), 42); bloom(.35)

def billows(far=84, high=40):
    """The steam a rocket leaves on the ground: real fog, thickest low and at its rolling edge, which the fire lights from inside."""
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, high / 2)); o = bpy.context.object; o.scale = (far * 2.5, far * 2.2, high); m = bpy.data.materials.new('billows'); m.use_nodes = True; n = m.node_tree.nodes; k = m.node_tree.links; n.clear()
    def calc(op, a, b_=None, c=None):
        x = n.new('ShaderNodeMath'); x.operation = op
        for i, v in enumerate((a, b_, c)):
            if v is None: continue
            if isinstance(v, (int, float)): x.inputs[i].default_value = v
            else: k.new(v, x.inputs[i])
        return x.outputs[0]
    at = n.new('ShaderNodeNewGeometry').outputs['Position']; s = n.new('ShaderNodeSeparateXYZ'); k.new(at, s.inputs[0]); x, y, z = s.outputs
    def lumps(scale, kind='ShaderNodeTexNoise'):
        q = n.new(kind); q.inputs['Scale'].default_value = scale; k.new(at, q.inputs['Vector'])
        if kind == 'ShaderNodeTexNoise': q.inputs['Detail'].default_value = 5; q.inputs['Roughness'].default_value = .55; return q.outputs[0]
        q.feature = 'SMOOTH_F1'; return q.outputs['Distance']
    away = calc('SQRT', calc('ADD', calc('POWER', x, 2), calc('MULTIPLY', calc('POWER', y, 2), 1.5))); part = calc('DIVIDE', away, far)
    top = calc('ADD', 4, calc('MULTIPLY', 17, calc('POWER', part, 1.2))); big = calc('SUBTRACT', .55, lumps(.085, 'ShaderNodeTexVoronoi')); small = calc('SUBTRACT', lumps(.22), .5)
    edge = calc('MULTIPLY', calc('SUBTRACT', 1, part), 46); shape = calc('ADD', calc('MINIMUM', calc('SUBTRACT', top, z), edge), calc('ADD', calc('MULTIPLY', big, 20), calc('MULTIPLY', small, 15)))
    thick = calc('MULTIPLY', calc('MINIMUM', calc('MAXIMUM', calc('DIVIDE', shape, 2.5), 0), 1), .55)
    v = n.new('ShaderNodeVolumePrincipled'); v.inputs['Color'].default_value = (.93, .9, .88, 1); v.inputs['Anisotropy'].default_value = .2; k.new(thick, v.inputs['Density']); out = n.new('ShaderNodeOutputMaterial'); k.new(v.outputs[0], out.inputs['Volume']); o.data.materials.append(m)
    c = bpy.context.scene.cycles; c.volume_bounces = 4; c.volume_step_rate = 1; c.volume_max_steps = 256; return o

@stages('space', 1)
def space_start(_):
    """It flies."""
    dusk('#ffa066', '#6d6cae', '#0f1c40', .8, True, False); M = boat_mats(); R = random.Random(5); beam = mat('beam', '#c9ced6', .4, metal=.6); stars(260, power=3)
    before = set(bpy.data.objects); ship(70, 5, M); grouped(set(bpy.data.objects) - before, (0, .03, 0), (0, 0, 62))
    core = mat('flame', '#fff3d6', .5, emit=60); mid_ = mat('flame2', '#ffb04d', .5, emit=16, alpha=.55); out = mat('flame3', '#ff7a2a', .5, emit=5, alpha=.25)
    turned((0, 0, 60), [(3.4, 0), (3.9, -8), (2.6, -22), (.2, -40)], core); turned((0, 0, 60), [(4.6, .5), (6.2, -12), (5, -32), (.3, -56)], mid_); turned((0, 0, 60), [(5, 1), (8.5, -16), (8, -40), (1, -60)], out)
    billows()
    gantry(-26, 4, 84, beam); ball((-26, 4, 86), .6, mat('beacon', '#ff4a30', .4, emit=40)); [block((-20, 4, z), (9, 2.4, .7), beam, .2, 0) for z in (34, 56, 74)]
    turned((36, 30, 0), [(6, 0), (6, 16), (4, 21), (0, 22)], M['white'], 48); turned((52, 34, 0), [(5, 0), (5, 14), (0, 18)], M['white'], 48)
    lamp('POINT', (0, 0, 44), (0, 0, 0), 2600000, '#ffb469'); lamp('POINT', (0, -14, 20), (0, 0, 0), 500000, '#ff9a4a'); lamp('SPOT', (70, -90, 4), (0, 0, 95), 420000, '#dfe9ff', 34); lamp(*SUN)
    camera_at((74, -190, 8), (2, 0, 66), 42); bloom(.45)

def satellite(at, turn, M, k=1.0):
    before = set(bpy.data.objects); foil_ = mat('foil', '#d8a13a', .28, metal=1, noise=.25, nscale=4, bump=.3); block((0, 0, 0), (3.2, 1.7, .5), M['white'], edge=.05); block((0, 0, -.34), (3, 1.5, .2), foil_, edge=.03); [cylinder((-1 + .66 * i, s * .4, .32), .22, .14, M['chrome']) for i in range(4) for s in (-1, 1)]; tube([V((0, .8, 0)), V((0, 2, 0))], .06, M['chrome']); panel_((2.6, 9), (0, 6.6, 0), (0, .35, 0), M, 3); ball((1.7, 0, .1), .07, mat('navlight', '#8fc4ff', .3, emit=40))
    g = grouped(set(bpy.data.objects) - before, turn, at); g.scale = (k,) * 3; return g

@stages('space', 2)
def space_net(_):
    """Internet from space: a row of satellites over the Earth at night's edge."""
    sky('#000104', '#000104', '#000104', .25); M = boat_mats(); stars(900, power=5, away=5000); earth((-260, 1500, -1330), 1500, (.9, .35, 1.1))
    for i in range(26): t = i / 25; satellite((-8 + 3.6 * i + 120 * t * t, 10 * i + 340 * t * t, .9 * i - 30 * t * t), (.25, .1, -.55 + .03 * i), M, 1.0)
    satellite((5.5, -7, -.4), (.42, .16, -.75), M, 1.1)
    lamp('SUN', (0, 0, 0), (1.5, .9, -1.0), 5, '#fff4e4'); lamp('AREA', (0, 30, -40), (4, 0, 0), 26000, '#5f9dff', 40); camera_at((-2, -28, 9), (9, 14, 1.2), 40); bloom(.3)

@stages('space', 3)
def space_hotel(_):
    """A hotel that turns, high above the sea."""
    sky('#000104', '#000104', '#000104', .25); M = boat_mats(); stars(900, power=5, away=5000); earth((420, 1700, -820), 1120, (.3, .5, 2.4)); R = random.Random(4); warm = [mat('roomlight%d' % k, c, .3, emit=p) for k, (c, p) in enumerate((('#ffb45e', 2.4), ('#ffcf92', 1.8), ('#ff9f4a', 1.6)))]; before = set(bpy.data.objects); gray = mat('struct', '#b9c0ca', .4, metal=.4)
    r, w = 46, 5.2; n = 168 # the ring where guests live
    for k in range(n):
        a0, a1 = 2 * math.pi * k / n, 2 * math.pi * (k + .96) / n; P = lambda a, q, z: (q * math.cos(a), q * math.sin(a), z)
        for q0, q1, z0, z1, m in ((r + w, r + w, -5, 5, M['white']), (r - w, r - w, -5, 5, gray)): mesh('wall', [P(a0, q0, z0), P(a1, q0, z0), P(a1, q1, z1), P(a0, q1, z1)], [(0, 1, 2, 3)], m, False)
        for z in (-5, 5): mesh('side', [P(a0, r - w, z), P(a1, r - w, z), P(a1, r + w, z), P(a0, r + w, z)], [(0, 1, 2, 3)], M['white'], False)
        if k % 14 > 1: [mesh('window', [P(a0 + .008, q, z * 1.012), P(a1 - .008, q, z * 1.012), P(a1 - .008, q + 2.3, z * 1.012), P(a0 + .008, q + 2.3, z * 1.012)], [(0, 1, 2, 3)], R.choice(warm) if R.random() < .6 else M['glass'], False) for z in (-5, 5) for q in (r - 3.9, r - .9, r + 2.1)]; [mesh('window', [P(a0 + .008, (r + w) * 1.003, z), P(a1 - .008, (r + w) * 1.003, z), P(a1 - .008, (r + w) * 1.003, z + 2.6), P(a0 + .008, (r + w) * 1.003, z + 2.6)], [(0, 1, 2, 3)], R.choice(warm) if R.random() < .6 else M['glass'], False) for z in (-3.6, 1)]
    for k in range(6): a = math.pi / 3 * k; tube([V((6 * math.cos(a), 6 * math.sin(a), 0)), V(((r - w) * math.cos(a), (r - w) * math.sin(a), 0))], 1.7, M['white']); [ring((q * math.cos(a), q * math.sin(a), 0), 1.9, .2, gray, 'X').__setattr__('rotation_euler', (0, math.pi / 2, a)) for q in (14, 22, 30)]
    turned((0, 0, 0), [(0, -26), (4, -26), (5, -24), (5, -12), (7.5, -9), (7.5, 9), (5, 12), (5, 20), (3.4, 22), (0, 22)], M['white']); turned((0, 0, 0), [(7.56, -4), (7.56, 4)], warm[0]); [turned((0, 0, 0), [(5.05, z), (5.05, z + 1)], M['navy']) for z in (-22, -15, 14, 18)]
    clear = mat('clear', '#e9f4ff', 0, trans=1, alpha=.25); turned((0, 0, 22), [(6.4 * math.cos(a), 6.4 * math.sin(a)) for a in (math.pi / 2 * i / 20 for i in range(21))], clear); cylinder((0, 0, 22.2), 6.2, .3, mat('green', '#2f7a3a', .9)); [palm(3 * math.cos(a), 3 * math.sin(a), 22.3, 3.4, 0, mat('bark', '#6b5138', .9), mat('green', '#2f7a3a', .9), i) for i, a in enumerate((.3, 2.4, 4.4))]; lamp('POINT', (0, 0, 27), (0, 0, 0), 1500, '#ffd9a8')
    for s in (-1, 1): [panel_((26, 8), (s * 24, y, -34), (.5, 0, 0), M, 9) for y in (-6, 6)]; tube([V((0, 0, -26)), V((0, 0, -34)), V((s * 38, 0, -34))], .4, gray)
    g = grouped(set(bpy.data.objects) - before, (1.12, .30, .2), (0, 0, 0))
    before = set(bpy.data.objects); ship(20, 2.4, M); grouped(set(bpy.data.objects) - before, (1.35, 0, -.6), (-44, -38, -16)); lamp('POINT', (-50, -48, -18), (0, 0, 0), 3000, '#ffd9a8')
    lamp('SUN', (0, 0, 0), (1.3, 1.2, -1.0), 4.6, '#fff4e4'); lamp('AREA', (40, 60, -110), (0, 0, 0), 420000, '#5f9dff', 120); camera_at((-14, -178, 30), (4, 0, -3), 46); bloom(.35)

@stages('space', 4)
def space_moon(_):
    """A town on the Moon."""
    sky('#000104', '#000104', '#000104', .25); M = boat_mats(); stars(900, power=6, away=5000); earth((-560, 3000, 900), 300, (.3, .2, 2.2)); R = random.Random(12); dust = mat('dust', '#8b8a88', 1, noise=.18, nscale=.35, bump=.55, spec=.1)
    homes = [(0, 30, 30, 0), (-58, 52, 20, 1), (52, 62, 22, 1), (-34, 6, 12, 2), (34, 4, 11, 2), (-88, 22, 13, 2), (84, 32, 13, 2), (-22, 104, 24, 1), (30, 118, 18, 2), (-76, 106, 17, 2), (88, 102, 18, 2), (-116, 74, 15, 2), (124, 74, 14, 2), (-62, -14, 8, 2), (62, -12, 8, 2), (0, 160, 20, 1), (-120, 140, 14, 2), (130, 146, 15, 2), (-50, 158, 13, 2), (64, 160, 14, 2)]
    holes = [(R.uniform(-230, 230), R.uniform(-60, 420), R.uniform(4, 20)) for _ in range(90)]; holes = [h for h in holes if math.hypot(h[0] - 72, h[1] + 46) > h[2] * 1.5 + 20 and all(math.hypot(h[0] - x, h[1] - y) > h[2] * 1.5 + r + 4 for x, y, r, _ in homes)]
    def height(x, y):
        z = .5 * math.sin(x * .04 + 1) * math.cos(y * .035) + max(0, y - 230) * .13 * (1 + .55 * math.sin(x * .013 + .7) + .3 * math.sin(x * .04)); z *= 1 if y > 230 else .6
        for a, b, r in holes:
            d = math.hypot(x - a, y - b) / r
            if d < 1.6: z += r * .18 * (d * d - 1) if d < 1 else r * .07 * math.exp(-((d - 1.05) / .2) ** 2)
        return z
    n, m_ = 300, 260; v = []
    for i in range(n + 1):
        for k in range(m_ + 1): x = (i / n - .5) * 760; y = -110 + 720 * (k / m_) ** 1.35; v.append((x, y, height(x, y)))
    mesh('moon', v, [(i * (m_ + 1) + k, (i + 1) * (m_ + 1) + k, (i + 1) * (m_ + 1) + k + 1, i * (m_ + 1) + k + 1) for i in range(n) for k in range(m_)], dust)
    clear = mat('clear', '#e9f4ff', 0, trans=1, alpha=.16); green = mat('green', '#2f7a3a', .9, noise=.3, nscale=.6); bark = mat('bark', '#6b5138', .9); frame = mat('frame', '#e7eaee', .35); walls = [mat('wall%d' % k, c, .5) for k, c in enumerate(('#e8e2d5', '#cfd6dc', '#f1efe9'))]; lamp_ = mat('streetlight', '#ffd9a0', .3, emit=30)
    for num, (x, y, r, kind) in enumerate(homes):
        turned((x, y, 0), [(r * 1.07, -2), (r * 1.07, 1.3), (r, 1.7), (r * .97, 1.7)], M['white']); turned((x, y, 1.6), [(r * math.cos(a), r * .8 * math.sin(a)) for a in (math.pi / 2 * i / 24 for i in range(25))], clear)
        for i in range(14): a = 2 * math.pi * i / 14; tube([V((x + r * math.cos(b) * math.cos(a), y + r * math.cos(b) * math.sin(a), 1.6 + r * .8 * math.sin(b))) for b in (math.pi / 2 * j / 14 for j in range(15))], .006 * r + .06, frame)
        for t in (.34, .7, 1.05): ring((x, y, 1.6 + r * .8 * math.sin(t)), r * math.cos(t), .006 * r + .05, frame)
        cylinder((x, y, 1.6), r * .97, .3, green if kind == 1 else mat('plaza', '#8a8f98', .7)); G = Geo(); S = random.Random(num)
        if kind != 1:
            s = 4.4 if kind == 2 else 7; c = int(r * .8 / s)
            for i in range(-c, c + 1):
                for j in range(-c, c + 1):
                    d = math.hypot(i * s, j * s)
                    if d + s * .6 > r * .86 or kind == 0 and d < 4: continue
                    top = ((r * .97) ** 2 - (d + s * .6) ** 2) ** .5 * .8; h = min(top * .88, S.uniform(.45, .95) * (r * (.72 if kind == 0 else .55))); h > 2.6 and tower(G, S, x + i * s - s * .36, y + j * s - s * .36, s * .72, s * .72, h, S.choice(walls), 1.7, .75, 2.6, 1.6)
            if kind == 0: tower(G, S, x - 2.6, y - 2.6, 5.2, 5.2, 20, walls[2], 1.7, .9, 2.6, 1.5); cylinder((x, y, 22.4), 3.4, 1, M['warm'])
            G.build('homes')
        else: [palm(x + math.cos(a) * r * q, y + math.sin(a) * r * q, 1.7, r * S.uniform(.3, .46), 0, bark, green, i) for i, (a, q) in enumerate((S.uniform(0, 6.28), S.uniform(.45, .8)) for _ in range(13))]; cylinder((x, y, 1.8), r * .34, .15, M['pool']); [ball((x + math.cos(a) * r * .6, y + math.sin(a) * r * .6, 2.6), r * .07, green) for a in (S.uniform(0, 6.28) for _ in range(12))]
        lamp('POINT', (x, y, r * .7), (0, 0, 0), r * r * 30, '#ffc98a')
    for a, b in ((0, 1), (0, 2), (0, 3), (0, 4), (1, 5), (2, 6), (0, 7), (7, 8), (1, 9), (2, 10), (5, 11), (6, 12), (3, 13), (4, 14), (7, 15), (9, 16), (10, 17), (15, 18), (15, 19)):
        p, q = V((*homes[a][:2], 2)), V((*homes[b][:2], 2)); d = (q - p).normalized(); p += d * homes[a][2] * .98; q -= d * homes[b][2] * .98; tube([p, q], 2, M['white']); L = (q - p).length; [block(p + d * (2 + 3 * i) + V((0, 0, .7)), (1.6, 4.06, .8), M['warm'], math.atan2(d.y, d.x), 0) for i in range(int((L - 2) / 3))]
    # the place where ships land
    cylinder((72, -46, .3), 17, 1, mat('pad', '#565d69', .7)); ring((72, -46, .9), 14, .4, lamp_, squash=.3); before = set(bpy.data.objects); ship(46, 4.4, M); grouped(set(bpy.data.objects) - before, (0, 0, .5), (72, -46, 4.4)); [tube([V((72 + 4 * math.cos(a), -46 + 4 * math.sin(a), 6)), V((72 + 7.6 * math.cos(a), -46 + 7.6 * math.sin(a), .8))], .4, M['dark']) for a in (.6, 2.2, 3.7, 5.3)]; lamp('SPOT', (40, -96, 3), (72, -46, 24), 60000, '#fff0d8', 50)
    for i in range(9):
        for j in range(3): q = block((-196 + i * 8.5, 20 + 15 * j, 4.2), (7.6, .2, 7), mat('solar', '#142a6b', .22, metal=.3), 0, 0); q.rotation_euler = (.5, 0, 0)
    for x, y, t in ((-24, -38, .3), (18, -30, 2.7), (26, -66, .2)):
        rover = set(bpy.data.objects); block((0, 0, 1.25), (4.4, 2.0, .35), M['white'], edge=.12); loft('cab', [(-.6, .8, 1.4, 2.6), (.6, .9, 1.4, 2.75), (1.7, .8, 1.4, 2.2), (2.1, .6, 1.4, 1.6)], M['glass'], 40, 30, 3.5); [cylinder((u, s * 1.25, .62), .62, .45, M['dark'], 'Y', .08) for u in (-1.6, 0, 1.6) for s in (-1, 1)]; [ball((2.2, s * .7, 1.35), .16, lamp_) for s in (-1, 1)]; g = grouped(set(bpy.data.objects) - rover, (0, 0, t), (x, y, height(x, y))); g.scale = (1.6,) * 3
    lamp('SUN', (0, 0, 0), (2.6, 1.6, -1.15), 3.6, '#fff6e8'); camera_at((34, -152, 46), (2, 44, 17), 40); bloom(.35)

# ---- The team --------------------------------------------------------------------------------------------

def farther():
    """The ground goes on to the horizon, under the houses of the city too."""
    mesh('farther', [(-6000, -6000, -.1), (6000, -6000, -.1), (6000, 6000, -.1), (-6000, 6000, -.1)], [(0, 1, 2, 3)], mat('farther', '#2a2f39', .3, noise=.25, nscale=.5), False)

@stages('team', 1)
def team_site(_):
    """The stadium while it goes up."""
    dusk('#ffab78', '#7d7fbc', '#162651', 1.0, True, False); farther(); R = random.Random(4); moments.skyline(None, random.Random(6), 330, 900, 700, 130, 0, True, (40, 190)); concrete = mat('concrete', '#a3a8b0', .85, noise=.15, nscale=.1); earthm = mat('dig', '#8a6d4c', .95, noise=.3, nscale=.05); steel = mat('steel', '#c9d0d8', .3, metal=.7); orange = mat('craneorange', '#e8842a', .45); redl = mat('beacon', '#ff4a30', .4, emit=40); work = mat('work', '#ffcf8c', .4, emit=12); yellow = mat('digger', '#e0a22c', .5); M = boat_mats()
    band([(250, 225, .05), (1, 1, .05)], earthm); block((0, 0, .2), (112, 76, .3), mat('sandbed', '#a98c63', .95, noise=.2, nscale=.1), edge=0)
    part = lambda a, b: (lambda k: a <= k < b); N = 160
    for k in range(24): a = k; z = 3 + k * .72; band([(73 + a, 48 + a, z), (74 + a, 49 + a, z), (74 + a, 49 + a, z + .72)], concrete, smooth=False, keep=part(0, 160) if k < 15 else part(15, 138))
    for k in range(26): a = k * .92; z = 27 + k * .98; band([(97 + a, 72 + a, z), (97.92 + a, 72.92 + a, z), (97.92 + a, 72.92 + a, z + .98)], concrete, smooth=False, keep=part(30, 84 - k // 3 * 2))
    for k in range(80): # the bare frame outside
        x, y = oval(124, 99, k, 80); h = 56 if 15 <= k < 42 else 30 if k < 60 or k > 74 else 14; tube([V((x, y, 0)), V((x * 1.03, y * 1.03, h))], .8, concrete)
        for z in (10, 20, 29, 38, 47):
            if z < h: u, w = oval(124, 99, k + 1, 80); tube([V((x * 1.01, y * 1.01, z)), V((u * 1.01, w * 1.01, z))], .55, concrete)
        if 17 <= k < 36: u, w = oval(108, 83, k, 80); tube([V((x * 1.03, y * 1.03, 56)), V(((x + u) / 2, (y + w) / 2, 66)), V((u, w, 62))], .6, steel); tube([V((x * 1.03, y * 1.03, 56)), V((u, w, 62))], .4, steel)
        if k % 2 == 0: ball((x * 1.03, y * 1.03, min(h, 30) * R.random() + 3), .8, work)
    for x, y, h, arm, t in ((-150, 40, 96, 78, .1), (150, -10, 104, 84, 2.7), (20, 122, 110, 80, -1.2), (-66, -126, 82, 66, 1.3)): crane(x, y, 0, h, arm, t, orange, redl)
    for x, y, t in ((-30, 12, .4), (22, -18, 2.4), (36, 20, 1.2), (-140, -96, .8), (96, -150, 2.9), (170, -96, .3)): block((x, y, 3), (11, 5, 4), yellow, t, .3); block((x - 2, y, 6.4), (4, 4, 3.4), M['glass'], t, .2); tube([V((x + 4, y, 5)), V((x + 11, y + 2, 11)), V((x + 16, y + 3, 4))], .7, yellow)
    for i in range(26): x, y = R.choice((-1, 1)) * R.uniform(140, 200), R.uniform(-150, 60); block((x, y, 1.6), (R.uniform(5, 12), 3, 3), R.choice((concrete, steel, M['white'], orange)), R.uniform(0, 3), .1)
    for x, y in ((-52, -32), (52, -32), (-52, 32), (52, 32)): lamp('SPOT', (x * 2.4, y * 2.8, 70), (x * .3, y * .3, 0), 420000, '#ffe2b8', 80)
    lamp(*SUN); camera_at((165, -292, 262), (2, 2, 12), 50); bloom(.35)

@stages('team', 2)
def team_done(_): giants.stadium(); farther()

# ---- The district ----------------------------------------------------------------------------------------

@stages('district', 0, 1, 2, 3, 4)
def district(stage):
    """A new part of a city at the water, from bare ground to the tallest tower in the country."""
    sea(900, .2, 5, view=(0, 1), color='#0c2c46', low='#ffb27e', mid='#8284bd', high='#1b2f63'); R = random.Random(12); M = boat_mats(); leaf = mat('leaf', '#2f6b39', .85, noise=.3, nscale=.4); lawn = mat('lawn', '#47803f', .95, noise=.3, nscale=.05); wild = mat('wild', '#87924f', .95, noise=.35, nscale=.04); stone = mat('stone', '#b9b4a8', .8, noise=.15, nscale=.1); road = mat('road', '#2b303a', .6, noise=.1); glowm = mat('streetlight', '#ffd9a0', .3, emit=32); earthm = mat('dig', '#8a6d4c', .95, noise=.3, nscale=.06); con = mat('bare', '#a4a5a3', .85, noise=.1); orange = mat('craneorange', '#e8842a', .45); redl = mat('beacon', '#ff4a30', .4, emit=40); net = mat('work', '#ffcf8c', .4, emit=5); yellow = mat('digger', '#e0a22c', .5)
    walls = [mat('wall%d' % k, c, .45, noise=.06) for k, c in enumerate(('#8d887f', '#66707e', '#46586b', '#83604b', '#9aa1a8', '#39465a'))]; G = Geo(); wins = WINS(); cx, cy = -46, 220
    block((0, 330, 1.2), (900, 640, 5), wild if stage == 0 else road, edge=.4)
    def digger(x, y, t, z=3.8): block((x, y, z + 2.4), (11, 5, 3.4), yellow, t, .3); block((x - 2 * math.cos(t), y - 2 * math.sin(t), z + 5.4), (4, 4, 3.4), M['glass'], t, .2); d = V((math.cos(t), math.sin(t), 0)); p = V((x, y, z)); tube([p + d * 4 + V((0, 0, 4)), p + d * 11 + V((0, 0, 11)), p + d * 16 + V((0, 0, 3))], .7, yellow)
    def bare(x, y, a, b, fl, z=3.9, cranes=True):
        for k in range(fl + 1): G.box(con, x, y, z + k * 4, x + a, y + b, z + .5 + k * 4, True)
        for dx in (1, a * .33, a * .67, a - 1):
            for dy in (1, b / 2, b - 1): G.box(con, x + dx - .45, y + dy - .45, z, x + dx + .45, y + dy + .45, z + 4 + fl * 4)
        G.box(con, x + a * .36, y + b * .36, z, x + a * .64, y + b * .64, z + fl * 4 + 8); [ball((x + R.uniform(1, a - 1), y + .5, z + 2.4 + 4 * R.randrange(fl + 1)), .55, net) for _ in range(int(fl * 1.6) + 2)]
        if cranes: crane(x + a + 5, y + b / 2, 4, fl * 4 + 42, 46, R.uniform(0, 6.28), orange, redl)
    for j in range(8):
        for i in range(-9, 10):
            x, y = i * 46 - 16 + (6 if j % 2 else 0), 94 + j * 54; Q = random.Random(i * 31 + j * 7); mark = (i, j) == (-1, 2)
            late = Q.random() > .34; tall = Q.uniform(28, 70) + 120 * math.exp(-((x + 40) / 90) ** 2 - ((j - 3) / 2.2) ** 2) * Q.uniform(.6, 1.15); a, b = Q.uniform(25, 33), Q.uniform(25, 34); w = Q.choice(walls); low = Q.choice(walls); lit = Q.uniform(.12, .32); roof = Q.random()
            if stage == 0:
                if Q.random() < .13 and j > 2: G.box(walls[3], x, y, 3.7, x + 15, y + 11, 10.5); block((x + 7.5, y + 5.5, 11), (17, 13, 1), walls[2], 0, .3) # old farms and sheds
                elif Q.random() < .5: [ball((x + Q.uniform(0, 36), y + Q.uniform(0, 44), 6), Q.uniform(2.4, 5), leaf) for _ in range(5)]
                continue
            if stage == 1 or stage == 2 and late and Q.random() < .55:
                G.box(earthm if Q.random() < .4 else lawn, x - 2, y - 2, 3.7, x + 34, y + 38, 4.1, True)
                if stage == 1 and Q.random() < .10: digger(x + 14, y + 14, Q.uniform(0, 6), 4)
                continue
            if mark:
                if stage == 3: bare(x - 8, y - 6, 42, 42, 17)
                elif stage == 2: G.box(earthm, x - 6, y - 4, 3.7, x + 36, y + 40, 4.1, True); digger(x + 12, y + 12, 1)
                continue
            if stage == 2 and late: G.box(earthm, x - 2, y - 2, 3.7, x + 34, y + 38, 4.1, True); bare(x + 1, y + 1, a - 2, b - 2, max(2, int(tall * Q.uniform(.2, .8) / 4)), cranes=Q.random() < .42); continue
            tower(G, Q, x, y, a, b, tall * .35, low, 3.7, .34); tower(G, Q, x + 3, y + 3, a - 6, b - 6, tall, w, 3.7, lit)
            if roof < .5: G.box(lawn if roof < .25 else road, x + 6, y + 6, 3.7 + tall, x + a - 6, y + b - 6, 3.7 + tall + 2.5)
    G.build('towers')
    if stage == 4:
        glass = mat('landmark', '#3f6f9e', .06, metal=.55, spec=1); H = 262; n = 48; v, f = [], []; C = lambda t: math.copysign(abs(t) ** .62, t)
        for k in range(61): t = k / 60; r = 19 * (1 - .62 * t ** 1.6); tw = t * 1.3; v += [(cx + r * C(math.cos(2 * math.pi * i / n)) * math.cos(tw) - r * C(math.sin(2 * math.pi * i / n)) * math.sin(tw), cy + r * C(math.cos(2 * math.pi * i / n)) * math.sin(tw) + r * C(math.sin(2 * math.pi * i / n)) * math.cos(tw), 3.7 + H * t) for i in range(n)]
        for k in range(60): f += [(k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i) for i in range(n)]
        o = mesh('landmark', v, f, glass); o.data.materials.append(wins[0]); o.data.materials.append(wins[1])
        for q in o.data.polygons: q.material_index = (1 if R.random() < .7 else 2) if R.random() < .16 else 0; q.use_smooth = False
        cylinder((cx, cy, 3.7 + H + 2), 7.5, 5, mat('crownlight', '#ffe2b0', .3, emit=14)); tube([V((cx, cy, H)), V((cx, cy, H + 46))], .8, M['chrome'])
    if stage == 0:
        block((0, 15, 3.9), (900, 9, .5), earthm, edge=.1); block((-40, 150, 3.9), (420, 150, .5), earthm, edge=.1); block((-30, 250, 3.95), (16, 420, .5), road, edge=0); block((-30, 96, 3.97), (760, 14, .5), road, edge=0)
        for x, y, t in ((-180, 130, .4), (-90, 176, 2.2), (30, 120, 1.0), (96, 186, 2.8), (-210, 200, 1.7), (-120, 60, .2), (66, 60, 2.6)): digger(x, y, t)
        for k in range(7): x, y = R.uniform(-210, 130), R.uniform(110, 210); land(R.uniform(9, 17), R.uniform(7, 12), 4, R.uniform(8, 14), earthm, .15, k, .3, 50, (x, y))
        for x in range(-240, 160, 40): tube([V((x, 88, 4)), V((x, 88, 12))], .2, M['dark']); ball((x, 88, 12.4), .7, glowm)
        for k in range(4): block((-10 + 17 * k, 72, 6.4), (13, 6, 4.6), M['white'], 0, .2); block((-10 + 17 * k, 68.9, 6.6), (9, .2, 2), M['warm'], 0, 0)
        for _ in range(90): x, y = R.uniform(-420, 420), R.uniform(24, 84); abs(x + 20) < 200 or ball((x, y, 6), R.uniform(2.4, 5), leaf)
    else:
        block((0, 15, 3.9), (900, 14, .8), stone, edge=.1); block((-60, 52, 3.95), (700, 58, .8), lawn, edge=.2); block((-60, 46, 4.45), (680, 3.4, .1), stone, edge=0); [block((x, 52, 4.46), (3, 54, .1), stone, edge=0) for x in (-290, -210, -130, -50, 30, 110, 190)]; turned((-50, 52, 4.2), [(11, 0), (11, .9), (9.6, .9), (9.6, .5), (0, .5)], stone); cylinder((-50, 52, 4.8), 9.6, .1, M['pool'])
        for _ in range(300 if stage > 1 else 170):
            x, y = R.uniform(-390, 280), R.uniform(27, 78)
            if abs(y - 46) < 4 or (x + 50) ** 2 + (y - 52) ** 2 < 260: continue
            r = R.uniform(2.2, 4.4) * (1 if stage > 1 else .7); ball((x, y, 5 + r), r, leaf); tube([V((x, y, 4)), V((x, y, 6 + r))], .3, M['dark'])
        for x in range(-440, 445, 16): tube([V((x, 10.5, 4)), V((x, 10.5, 9))], .12, M['dark']); ball((x, 10.5, 9.2), .5, glowm)
        for x in range(-440, 445, 22): [ball((x, y, 10), .5, glowm) for y in range(86, 500, 54)]
        for x, k in ((-150, .8), (-20, .55), (70, .7))[:1 if stage == 1 else 3]: before = set(bpy.data.objects); yacht(40, 8, 2.6, [(.16, .70, .88, .04, 2.8), (.22, .62, .80, .08, 2.4)], 'white', 2.4); g = grouped(set(bpy.data.objects) - before, (0, 0, R.choice((0, math.pi))), (x, -34 - 30 * k, 0)); g.scale = (k,) * 3
    lamp(*SUN); camera_at((190, -450, 215), (40, 150, 100), 50); bloom(.35)

if __name__ == '__main__':
    folder = sys.argv[1]; os.makedirs(folder, exist_ok=True)
    for name in sys.argv[2:] or list(STAGES): reset(); MATS.clear(); BALLS.clear(); STAGES[name](); finish(os.path.join(folder, name + '.png')); print('drew', name, flush=True)
