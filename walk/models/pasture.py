"""What stands on ranch land in the walk and is part of the ground on the pictures of the map: fences, gates, the windmill, bales of hay and stones."""
import math

FIELD, LANE, OUT = 80.4, 11.0, 1.1  # As in art/country.py. A fence stands so far out in the lane.
GATE = (16.1, 19.9)                 # Where nothing stands in the fence at the lane, from the left edge of the ranch. The same as in WalkRange.cs.
FENCES = {'fence-%s-%d%s' % (kind, fields, way): (kind, fields, way) for kind in ('rails', 'wire') for fields in (1, 2) for way in 'xyg'}  # Along x, along y, and along x with a gate.

def more(m, mat):
    import ranch
    ranch.mats(m)
    for name, col in (('post', '#8b7c69'), ('post2', '#6f6253')): m[name] = mat(name, col, .9, noise=.25, nscale=2)
    m['wire'] = mat('wire', '#8a8b88', .5, metal=.6); m['trough'] = mat('trough', '#2f4a4a', .1); m['rock'] = mat('rock', '#8d857a', .95, noise=.25, nscale=1.2)

def fence(G, m, R, kind, fields, way):
    long = fields * FIELD - LANE + 2 * OUT; n = round(long / 3); wood = m['post' if kind == 'rails' else 'post2']
    gate = (GATE[0] + OUT, GATE[1] + OUT) if way == 'g' else None
    def box(mt, a, b, half, low, high):
        if way == 'y': G.box(mt, .12 - half, a, low, .12 + half, b, high)
        else: G.box(mt, a, .12 - half, low, b, .12 + half, high)
    def bar(a, b, high, half, tall):  # Long ones between the posts, a little crooked.
        low = high + R.uniform(-.03, .03), high + R.uniform(-.03, .03); p = lambda t, s, z: (.12 + s, t, z) if way == 'y' else (t, .12 + s, z)
        for s in (-half, half): G.quad(wood if tall > .05 else m['wire'], p(a, s, low[0]), p(b, s, low[1]), p(b, s, low[1] + tall), p(a, s, low[0] + tall))
        if tall > .05: G.quad(wood, p(a, -half, low[0] + tall), p(b, -half, low[1] + tall), p(b, half, low[1] + tall), p(a, half, low[0] + tall))
    spots = [long * k / n for k in range(n + 1)]
    if gate: spots = [t for t in spots if not gate[0] - .8 < t < gate[1] + .8] + [gate[0], gate[1]]; spots.sort()
    for t in spots: box(wood, t - .09, t + .09, .09, -.05, 1.35 + R.uniform(-.06, .06))
    for a, b in zip(spots, spots[1:]):
        if gate and a == gate[0]: continue
        for z in ((.42, .79, 1.15) if kind == 'rails' else (.4, .7, 1.0, 1.25)): bar(a, b, z, .035 if kind == 'rails' else .006, .15 if kind == 'rails' else .014)

def gateway(G, m, R):
    """Two tall posts with a beam and a sign, where the drive begins."""
    for x in (.3, 4.1): G.box(m['rail'], x - .17, .13, -.05, x + .17, .47, 4.5)
    G.box(m['rail'], -.35, .17, 4.3, 4.75, .43, 4.66); G.box(m['plank'], 1.0, .24, 3.45, 3.4, .36, 4.05)
    for x in (1.25, 3.15): G.box(m['steel'], x - .02, .28, 4.0, x + .02, .32, 4.32)

def mill(G, m, R):
    import ranch
    ranch.windmill(G, m, 2, 5, 9.5, 0); G.cyl(m['steel'], 5.4, 2, 0, .7, 1.5, 24); G.cyl(m['trough'], 5.4, 2, .6, .72, 1.36, 24)

def bales(G, m, R):
    import ranch
    for x, y in ((4.3, 5), (9.3, 9), (1.3, 12), (12.3, 1), (6.3, 15)): ranch.bale(G, m, x, y, -.03, .8, 1.4)

def rocks(G, m, R):
    for _ in range(4):
        x, y, r = R.uniform(1, 28), R.uniform(1, 28), R.uniform(.2, .5); rings = []
        for z, wide in ((-.1, 1), (.35, .95), (.75, .55)): rings.append([(x + r * wide * R.uniform(.8, 1.2) * math.cos(k * math.pi / 3 + wide), y + r * wide * R.uniform(.8, 1.2) * math.sin(k * math.pi / 3 + wide), r * z * R.uniform(.9, 1.1)) for k in range(6)])
        for a, b in zip(rings, rings[1:]):
            for k in range(6): G.quad(m['rock'], a[k], a[(k + 1) % 6], b[(k + 1) % 6], b[k])
        t = rings[-1]; G.quad(m['rock'], *t[:4]); G.quad(m['rock'], t[3], t[4], t[5], t[0])

def table(mat):
    def made(f): return lambda G, m, R: (more(m, mat), f(G, m, R))
    out = {'gateway-0': (4.4, .6, 4.7, made(gateway)), 'mill-0': (7.2, 7.2, 11.5, made(mill)), 'bales-0': (14.2, 16.6, 1.7, made(bales)), 'rocks-0': (29.2, 29.2, .5, made(rocks)), 'rocks-1': (29.2, 29.2, .5, made(rocks)), 'rocks-2': (29.2, 29.2, .5, made(rocks))}
    for name, (kind, fields, way) in FENCES.items():
        long = fields * FIELD - LANE + 2 * OUT; w, d = (.24, long) if way == 'y' else (long, .24)
        out[name] = (w, d, 1.45, made(lambda G, m, R, kind=kind, fields=fields, way=way: fence(G, m, R, kind, fields, way)))
    return out
