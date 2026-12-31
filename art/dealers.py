# The dealers: where players shop for cars, motorcycles, boats, aircraft and the rest. Everything is made from scratch.
# Usage: dealers.py <folder> <place> ...   (WIDE, HIGH and SAMPLES from the environment)
import fancy, fancy_more, motorcycles, collect
from motorcycles import *
from PIL import Image, ImageDraw
fancy.THINGS.clear()
FONT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../app/Unity/Assets/Resources/Fonts/Inter-SemiBold.ttf'); SERIF = collect.FONTS + 'Serif-Bold.ttf'

QUIET = ('car_room', 'bike_room', 'camera_focus', 'lamp', 'camera_at', 'bloom', 'sea', 'look_at_boat', 'dusk', 'apron', 'jet_view', 'stars', 'sky', 'earth')
def put(module, name, at=(0, 0, 0), turn=0, size=1):
    """One of the drawn things, without its own light and camera, at a place in this picture."""
    g = vars(module)[name].__globals__; old = {k: g[k] for k in QUIET if k in g}; MATS.clear(); before = set(bpy.data.objects)
    for k in old: g[k] = lambda *a, **b: None
    try: vars(module)[name]()
    finally: g.update(old)
    MATS.clear(); o = grouped(set(bpy.data.objects) - before, (0, 0, math.radians(turn)), at); o.scale = (size,) * 3; return o

def words(text, at, size, m, turn=0, serif=False, deep=.04, tilt=90, align='CENTER'):
    c = bpy.data.curves.new('words', 'FONT'); c.body = text; c.size = size; c.extrude = deep if serif else .008; c.align_x = align; c.align_y = 'CENTER'; c.font = bpy.data.fonts.load(SERIF if serif else FONT); c.space_character = 1.08; c.materials.append(m)
    o = bpy.data.objects.new('words', c); o.location = at; o.rotation_euler = (math.radians(tilt), 0, math.radians(turn)); bpy.context.scene.collection.objects.link(o); return o

def wall(a, b, z0, z1, m, holes=(), deep=.3):
    """An upright wall from a to b with openings (from, to, bottom, top), with bricks in their right size."""
    a, b = V((*a, 0)), V((*b, 0)); L = (b - a).length; d = (b - a).normalized(); back = V((-d.y, d.x, 0)) * deep
    us = sorted({0, L, *(h[0] for h in holes), *(h[1] for h in holes)}); zs = sorted({z0, z1, *(h[2] for h in holes), *(h[3] for h in holes)}); v, f, uv = [], [], []
    def quad(ps, ts): k = len(v); v.extend(ps); f.append((k, k + 1, k + 2, k + 3)); uv.extend(ts)
    P = lambda u, z, t=0: a + d * u + back * t + V((0, 0, z))
    for u0, u1 in zip(us, us[1:]):
        for w0, w1 in zip(zs, zs[1:]):
            if any(h[0] <= u0 and u1 <= h[1] and h[2] <= w0 and w1 <= h[3] for h in holes): continue
            quad([P(u0, w0), P(u1, w0), P(u1, w1), P(u0, w1)], [(u0, w0), (u1, w0), (u1, w1), (u0, w1)]); quad([P(u1, w0, 1), P(u0, w0, 1), P(u0, w1, 1), P(u1, w1, 1)], [(u1, w0), (u0, w0), (u0, w1), (u1, w1)])
    for h in holes:
        for (p, q) in (((h[0], h[2]), (h[0], h[3])), ((h[0], h[3]), (h[1], h[3])), ((h[1], h[3]), (h[1], h[2])), ((h[1], h[2]), (h[0], h[2]))): quad([P(*p), P(*q), P(*q, 1), P(*p, 1)], [(0, 0), (1, 0), (1, .3), (0, .3)])
    quad([P(0, z1), P(L, z1), P(L, z1, 1), P(0, z1, 1)], [(0, 0), (L, 0), (L, .3), (0, .3)]); quad([P(0, z0, 1), P(0, z0), P(0, z1), P(0, z1, 1)], [(0, z0), (.3, z0), (.3, z1), (0, z1)]); quad([P(L, z0), P(L, z0, 1), P(L, z1, 1), P(L, z1)], [(0, z0), (.3, z0), (.3, z1), (0, z1)])
    o = mesh('wall', v, f, m, False); l = o.data.uv_layers.new(name='UVMap')
    for k, t in enumerate(uv): l.data[k].uv = t
    return o

def pane(a, b, z0, z1, m, posts=0, frame=None, bars=(), t=.06):
    """A sheet of glass with its posts."""
    a, b = V((*a, 0)), V((*b, 0)); mesh('pane', [a + V((0, 0, z0)), b + V((0, 0, z0)), b + V((0, 0, z1)), a + V((0, 0, z1))], [(0, 1, 2, 3)], m, False)
    if frame:
        turn = math.atan2(b.y - a.y, b.x - a.x)
        for k in range(posts + 1): p = a.lerp(b, k / max(1, posts)); o = block((p.x, p.y, (z0 + z1) / 2), (t, t * 1.6, z1 - z0), frame, edge=0); o.rotation_euler = (0, 0, turn)
        for z in (z0, *bars, z1): p = (a + b) / 2; o = block((p.x, p.y, z), ((b - a).length, t * 1.6, t), frame, edge=0); o.rotation_euler = (0, 0, turn)

def base():
    return dict(glass=mat('window', '#a9c0cf', .02, alpha=.13, spec=1), frame=mat('frame', '#15171b', .4, metal=.4), white=mat('wallwhite', '#e9e6e0', .6), wood=mat('panel', '#7a4e2c', .45, noise=.25, nscale=1.2), stone=mat('stone', '#b9b1a2', .75, noise=.12, nscale=.8, bump=.1), dark=mat('darkwall', '#20242b', .5), lit=mat('litstrip', '#ffdcae', .5, emit=7), sign=mat('signlit', '#fff0d6', .4, emit=2.2), gold=mat('gold', '#d6ad5c', .25, metal=1), floor=mat('shopfloor', '#cfc8bc', .12, noise=.05), green=mat('leafy', '#33502c', .9, noise=.4, nscale=3, bump=.6), pave=mat('pave', '#5b5d63', .55, noise=.12, nscale=.7))

def inside(spots, power=420, color='#ffe2bd', wide=5):
    for q in spots: lamp('AREA', q, (q[0], q[1] + .01, 0), power, color, wide, wide)

def bush(x, y, r, m, seed=1):
    R = random.Random(seed)
    for _ in range(9): ball((x + R.uniform(-r, r) * .7, y + R.uniform(-r, r) * .5, r * R.uniform(.45, .9)), r * R.uniform(.45, .7), m)

@thing
def cardealer():
    """A glass pavilion full of cars."""
    dusk(away=420, view=(-.55, 1)); M = base(); W, D, H = 27, 13, 5.4
    block((0, D / 2, .06), (W + 1.5, D + 1.2, .12), M['floor'], edge=0); block((0, D / 2 - 1.0, H + .35), (W + 3.4, D + 5, .55), M['white'], edge=.06); block((0, D / 2 - 1.0, H + .055), (W + 2.9, D + 4.5, .04), M['wood'], edge=0)
    wall((W / 2, D), (-W / 2, D), .1, H, M['wood']); block((0, D - .5, 3.6), (W * .7, .08, .07), M['lit'], edge=0)
    pane((-W / 2, 0), (W / 2, 0), .12, H, M['glass'], 9, M['frame']); pane((W / 2, 0), (W / 2, D), .12, H, M['glass'], 4, M['frame']); pane((-W / 2, D), (-W / 2, 0), .12, H, M['glass'], 4, M['frame'])
    [block((x, D / 2, H + .02), (.09, D - .8, .05), M['lit'], edge=0) for x in (-10, -6, -2, 2, 6, 10)]; inside([(x, 3, H - .3) for x in (-9, -3, 3, 9)], 900)
    [cylinder((x, -2.6, H / 2), .11, H, M['frame'], 'Z') for x in (-W / 2, W / 2)]
    words('FAIRMANTLE MOTORS', (0, -3.62, H + 1.15), 1.25, M['sign']); block((0, -3.55, H + .60), (17, .1, .06), M['frame'], edge=0)
    for x in (-8.6, 0, 8.8): cylinder((x, 5.2, .16), 2.75, .16, M['white'], 'Z', .03)
    put(fancy, 'sedan', (-8.6, 5.2, .24), -38); put(fancy, 'supercar', (0, 5.2, .24), -52); put(fancy_more, 'convertible', (8.8, 5.2, .24), -40)
    put(fancy_more, 'hypercar', (6.6, -7.0, .0), -24); put(fancy_more, 'offroader', (-5.8, -5.6, .0), -32)
    lamp('AREA', (8, -16, 6), (3, -6, .5), 1100, '#ffe9d2', 7, 3); camera_at((11.5, -30, 2.4), (.5, 0, 3.1), 43, focus=(3, -4, 1), stop=8); bloom(.25)

@thing
def bikedealer():
    """A brick workshop with its doors open and motorcycles on the pavement."""
    dusk(away=420, view=(-.5, 1)); M = base(); brick = mat('brick', '#8a4431', .85, noise=.25, nscale=.5, brick=True); W, D, H = 14, 10, 8.2; neon = mat('neon', '#ff6a3a', .4, emit=3.5); blue = mat('neonblue', '#5fc8ff', .4, emit=7)
    holes = [(1.0, 5.6, .1, 3.7), (6.2, 7.8, .1, 3.0), (8.4, 13.0, .1, 3.7)] + [(1.0 + k * 3.15, 3.55 + k * 3.15, 5.3, 7.2) for k in range(4)]; wall((-W / 2, 0), (W / 2, 0), 0, H, brick, holes); wall((W / 2 + .012, 0), (W / 2 + .012, D), 0, H, brick, [(2 + 2.7 * k, 3.6 + 2.7 * k, 5.3, 7.2) for k in range(3)]); wall((W / 2, D), (-W / 2, D), 0, H, brick)
    [block((s * (W / 2 - .18), .18, H / 2), (.52, .56, H), M['stone'], edge=.03) for s in (-1, 1)]; block((0, 0, H + .12), (W + .5, .7, .28), M['stone'], edge=.03); block((W / 2, D / 2, H + .12), (.7, D + .4, .28), M['stone'], edge=.03); block((0, -.04, 4.55), (W, .16, .95), M['frame'], edge=.02); block((0, D / 2, 4.3), (W - .7, D - .5, .2), M['dark'], edge=0); block((0, D / 2, H - .3), (W - .7, D - .5, .15), M['dark'], edge=0); block((0, D / 2, .05), (W - .6, D - .4, .1), M['pave'], edge=0)
    words('KICKSTAND ROW', (0, -.16, 4.55), .82, neon, deep=.03)
    for k, h in enumerate(holes): x0, x1 = h[0] - W / 2, h[1] - W / 2; pane((x0, .16), (x1, .16), h[2], h[3], M['glass'], 4 if k in (0, 2) else 2, M['frame'], bars=((h[3] - .8,) if k < 3 else ((h[2] + h[3]) / 2,)), t=.05); (k > 2) and block(((x0 + x1) / 2, 1.0, (h[2] + h[3]) / 2), (x1 - x0, .05, h[3] - h[2]), mat('curtainlit', '#e8a765', .8, emit=.7), edge=0)
    for k in range(3): block((W / 2 - 1.0, 2.8 + 2.7 * k, 6.25), (.05, 1.6, 1.9), mat('curtainlit', '#e8a765', .8, emit=.7), edge=0)
    block((0, D - .7, 2.1), (W - 1, .1, 4), M['wood'], edge=0); inside([(-4, 3.5, 4.0), (4, 3.5, 4.0)], 420); [block((x, 3.5, 4.12), (3.4, .12, .05), M['lit'], edge=0) for x in (-4, 4)]
    ring((0, D - .8, 2.3), .8, .035, blue, 'Y'); [ring((s * .42, D - .82, 2.05), .28, .03, neon, 'Y') for s in (-1, 1)]
    block((0, -4.2, .07), (60, 8.2, .14), M['pave'], edge=.03); [block((x, -4.2, .145), (.02, 8.2, .01), M['frame'], edge=0) for x in range(-20, 21, 2)]
    for k, n in enumerate(('scooter', 'cruisebike', 'sportbike', 'oneoff')): put(motorcycles, n, (-5.4 + 3.3 * k, -2.6, .14), -58)
    put(motorcycles, 'recordbike', (-3.6, 3.0, .1), -30); put(motorcycles, 'sidecar', (4.2, 3.0, .1), -35); cylinder((-7.0, -1.9, 1.9), .05, 3.6, M['frame']); block((-7.0, -2.0, 3.4), (.12, 1.1, .7), M['frame'], edge=.03)
    for s, w, h, c in ((-1, 13, 10.5, '#6d6a66'), (1, 16, 6.4, '#4c5562')): x = s * (W / 2 + w / 2 + (0 if s < 0 else 3.2)); q = mat('next%d' % s, c, .85, noise=.12, nscale=.5); block((x, D / 2, h / 2), (w, D, h), q, edge=.03); [block((x - w / 2 + 1.6 + 2.4 * i, -.02, 1.9 + 3.1 * j), (1.3, .08, 1.7), mat('nextlit', '#ffcf94', .6, emit=.7) if (i * 3 + j * 5) % 4 else M['frame'], edge=0) for i in range(int(w / 2.4)) for j in range(int(h / 3.1))]
    lamp('AREA', (10.0, 3, 6), (7, 5, 4), 260, '#b9c8ff', 4, 4); lamp('AREA', (5, -12, 5), (0, -2, .6), 700, '#ffe2c4', 6, 3); camera_at((8.2, -17.5, 2.0), (.1, 0, 3.4), 36, focus=(0, -2.6, .7), stop=8); bloom(.3)

@thing
def boatdealer():
    """A glass pavilion on a pier, with boats for sale on both sides."""
    sea(220, .10, 5, view=(-.6, 1)); M = base(); deck = mat('deckwood', '#8c6a48', .65, noise=.3, nscale=2); pile = mat('pile', '#4a3a2c', .8, noise=.3); roof = mat('roofcopper', '#4f7f78', .5, noise=.15); z = 1.15
    block((0, 5, z - .12), (17, 13, .24), deck, edge=.02); [block((0, -1.45 + .26 * k, z + .003), (17, .012, .008), pile, edge=0) for k in range(50)]; block((0, -14, z - .12), (3.2, 26, .24), deck, edge=.02); [cylinder((x, y, .1), .16, 2.6, pile) for x in (-8, -3, 3, 8) for y in (-1.2, 4, 11)]; [cylinder((s * 1.5, y, .45), .12, 2.1, pile) for s in (-1, 1) for y in range(-26, 0, 5)]
    for y in range(-26, 0, 5): [(cylinder((s * 1.45, y, z + .55), .045, .95, M['frame']), ball((s * 1.45, y, z + 1.08), .10, M['lit'])) for s in (-1, 1)]
    W, D, H = 12, 8, 3.7; pane((-W / 2, 1.6), (W / 2, 1.6), z, z + H, M['glass'], 6, M['white']); pane((W / 2, 1.6), (W / 2, 1.6 + D), z, z + H, M['glass'], 4, M['white']); pane((-W / 2, 1.6 + D), (-W / 2, 1.6), z, z + H, M['glass'], 4, M['white']); wall((W / 2, 1.6 + D), (-W / 2, 1.6 + D), z, z + H, M['wood'])
    v = [V((sx * (W / 2 + 1.3), 1.6 + D / 2 + sy * (D / 2 + 1.3), z + H)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]; t = [V((sx * 3.4, 1.6 + D / 2 + sy * .02, z + H + 2.3)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]; mesh('roof', v + t, [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7), (4, 5, 6, 7)], roof, False); block((0, 1.6 + D / 2, z + H - .02), (W + 2.6, D + 2.6, .16), M['white'], edge=.02)
    words('LONGPIER YACHTS', (0, .22, z + H + .42), .80, M['sign']); inside([(-3, 5.5, z + H - .3), (3, 5.5, z + H - .3)], 300, wide=3); block((0, 5.4, z + .5), (3.2, 1.2, 1.0), M['wood'], edge=.04)
    model = put(fancy, 'sailing', (3.6, 4.4, z + .95), -25, .085); block((3.6, 4.4, z + .42), (2.2, .8, .84), M['white'], edge=.03); model = put(fancy, 'motoryacht', (-3.8, 4.4, z + .95), -20, .07); block((-3.8, 4.4, z + .42), (2.8, .9, .84), M['white'], edge=.03)
    put(fancy, 'dayboat', (5.6, -11.5, 0), -78); put(fancy_more, 'runabout', (-5.6, -14.5, 0), -82); put(fancy, 'cruiser', (10.8, -4.0, 0), -80); put(fancy_more, 'waterbike', (4.0, -20.0, 0), -70); put(fancy_more, 'catamaran', (-25, 10, 0), -58); put(fancy, 'sailing', (24, 19, 0), -60)
    lamp('AREA', (12, -30, 9), (2, -8, 1), 3000, '#ffd9b4', 9, 5); camera_at((9.0, -33, 5.0), (.4, 0, 2.6), 38, focus=(0, -6, 2), stop=8); bloom(.25)

@thing
def aircraftdealer():
    """A hangar with a jet inside and a helicopter in front."""
    dusk(away=700, view=(-.5, 1)); M = base(); metal = mat('hangar', '#9aa3ad', .45, metal=.6, noise=.08); R, D = 17, 30; n = 40; arc = [(R * math.cos(math.pi * k / n), .55 * R * math.sin(math.pi * k / n) ** .85 + (0)) for k in range(n + 1)]
    v = []; [v.extend([(x, 0, z), (x, D, z), (x * 1.02, 0, z * 1.03 + .02), (x * 1.02, D, z * 1.03 + .02)]) for x, z in arc]; f = []
    for k in range(n): a, b = 4 * k, 4 * k + 4; f += [(a, b, b + 1, a + 1), (a + 2, a + 3, b + 3, b + 2), (a, a + 2, b + 2, b)]
    mesh('shell', v, f, metal, False); mesh('back', [(x, D, z) for x, z in arc], [tuple(range(n + 1))], M['white'], False)
    for y in range(3, 30, 5): tube([V((x * .985, y, z * .985)) for x, z in arc], .11, M['white']); tube([V((x * .96, y, z * .96)) for x, z in arc[6:35]], .05, M['lit'] if y in (3, 13, 23) else M['white'])
    tube([V((x * 1.01, -.1, z * 1.01)) for x, z in arc], .24, M['frame']); block((0, D / 2, .03), (2 * R - .4, D, .06), M['floor'], edge=0); inside([(-7, 5, 7.4), (7, 5, 7.4), (-6, 18, 7.4), (6, 18, 7.4)], 1100, '#fff0dc', 7)
    block((0, -.25, 10.35), (17.5, .3, 1.9), M['frame'], edge=.05); words('CLOUDBARN AIRCRAFT', (0, -.48, 10.35), 1.25, M['sign']); [tube([V((s * 8, -.2, 9.6)), V((s * 8, -.2, 8.0))], .08, M['frame']) for s in (-1, 1)]
    put(fancy, 'lightjet', (3.0, 11.0, .06), -128); put(fancy_more, 'seaplane', (-9.5, 14.0, .06), -50); put(fancy, 'helicopter', (14.5, -13, 0), -40); put(fancy_more, 'propplane', (-9.5, -9.5, 0), -38)
    [block((x, -3, .02), (.25, 34, .012), mat('yellowline', '#e0b23a', .6), edge=0) for x in (0,)]; lamp('AREA', (16, -34, 12), (0, -8, 1), 5200, '#ffe0c0', 12, 6); camera_at((14, -46, 3.4), (.8, 0, 4.7), 46, focus=(0, -5, 2), stop=8); bloom(.25)

@thing
def jeweler():
    """A stone shop front with lit windows of watches and jewelry."""
    dusk(away=420, view=(-.5, 1)); M = base(); marble = mat('marble', '#d9d2c4', .45, noise=.08, nscale=.7); awn = mat('awning', '#133a33', .8); velvet = mat('velvet', '#1b2550', .9); W, D, H = 12, 8, 10.4; ch = mat('silvery', '#e4e7ea', .1, metal=1)
    holes = [(.9, 4.1, .8, 3.7), (4.9, 7.1, .1, 3.7), (7.9, 11.1, .8, 3.7)] + [(1.4 + 3.65 * k, 3.3 + 3.65 * k, 5.6, 8.6) for k in range(3)]; wall((-W / 2, 0), (W / 2, 0), 0, H, marble, holes, .45); wall((W / 2 + .012, 0), (W / 2 + .012, D), 0, H, marble, [(1.5, 6.4, .8, 3.7), (1.6, 3.4, 5.6, 8.6), (4.6, 6.4, 5.6, 8.6)], .45); wall((W / 2, D), (-W / 2, D), 0, H, marble)
    for z, q in ((.25, .22), (4.05, .18), (4.95, .18), (H, .42)): block((0, -.02, z), (W + q * 2, q * 2, .22 if z < H else .4), marble, edge=.03); block((W / 2 + .02, D / 2 + .01, z - .004), (q * 2 - .01, D + q * 2 - .03, .22 if z < H else .4), marble, edge=.03)
    [block((s * (W / 2 - .18), .20, H / 2), (.52, .62, H), marble, edge=.03) for s in (-1, 1)]; [block((x, -.12, 2.1), (.42, .24, 3.9), marble, edge=.03) for x in (-5.75, -1.5, 1.5, 5.75)]; words('TALLOWMERE', (0, -.14, 4.5), .66, M['gold'], serif=True, deep=.05); o = words('TALLOWMERE', (W / 2 + .14, D / 2, 4.5), .66, M['gold'], 90, True, .05)
    for k, h in enumerate(holes): x0, x1 = h[0] - W / 2, h[1] - W / 2; pane((x0, .25), (x1, .25), h[2], h[3], M['glass'], 2 if k == 1 or k > 2 else 1, M['gold'] if k < 3 else M['frame'], bars=((3.0,) if k == 1 else (7.6,) if k > 2 else ()), t=.05); (k > 2) and block(((x0 + x1) / 2, .9, 7.1), (x1 - x0, .05, 3), mat('curtainlit', '#eec28a', .8, emit=.9), edge=0)
    pane((W / 2 - .2, 1.5), (W / 2 - .2, 6.4), .8, 3.7, M['glass'], 1, M['gold'], t=.05); [block((W / 2 - 1.0, y, 7.1), (.05, 1.8, 3), mat('curtainlit', '#eec28a', .8, emit=.9), edge=0) for y in (2.5, 5.5)]
    for x0, x1 in ((-5.2, -1.8), (1.8, 5.2)): mesh('awning', [(x0, -.1, 4.0), (x1, -.1, 4.0), (x1, -1.2, 3.35), (x0, -1.2, 3.35), (x1, -1.2, 3.12), (x0, -1.2, 3.12)], [(0, 1, 2, 3), (3, 2, 4, 5)], awn, False)
    block((0, D / 2, .05), (W - .8, D - .8, .1), M['floor'], edge=0); block((0, 4.6, 2), (W - 1, .1, 3.9), M['wood'], edge=0); block((0, D / 2, 4.2), (W - .9, D - .9, .1), M['white'], edge=0); inside([(-3.5, 2.4, 3.9), (0, 2.6, 3.9), (3.5, 2.4, 3.9)], 170, '#ffe6c4', 2)
    for s in (-1, 1):
        block((s * 3.5, 1.0, .75), (3.1, 1.0, .25), velvet, edge=.03)
        for i, x in enumerate((-1.15, -.4, .4, 1.15)):
            X = s * 3.5 + x; h = (.5, .85, .85, .5)[i]; cylinder((X, 1.0, .88 + h / 2), .22, h, velvet, 'Z', .02)
            if i in (0, 3): ring((X, .98, .88 + h + .20), .16, .035, M['gold'] if i else ch, 'Y'); cylinder((X, .98, .88 + h + .20), .13, .03, M['white'], 'Y')
            else: loft_ = turned((X, 1.05, .88 + h), [(0, 0), (.24, 0), (.27, .18), (.13, .36), (.10, .62), (0, .64)], velvet); [ball((X + .235 * math.cos(a), 1.05 + .19 * math.sin(a), .88 + h + .30 + .10 * math.sin(a)), .030, ch if i == 1 else mat('emer', '#0f8f5a', .05, spec=1)) for a in (2 * math.pi * k / 26 for k in range(26))]
        cylinder((s * 1.55, -.55, 3.0), .11, .4, M['gold'], 'Z', .02); ball((s * 1.55, -.55, 2.95), .13, M['lit']); tube([V((s * 1.55, -.1, 3.2)), V((s * 1.55, -.55, 3.25))], .025, M['gold']); block((s * 1.75, -1.1, .35), (.7, .7, .55), M['frame'], edge=.03); o = [ball((s * 1.75, -1.1, .95), .42, M['green'])]
    pane((-.95, .3), (.95, .3), .1, 3.0, M['glass'], 2, M['gold'], t=.07); block((0, -5, .04), (60, 10, .08), M['pave'], edge=0); block((0, -1.0, .09), (2.0, 2.2, .03), mat('carpet', '#7a1622', .95), edge=0)
    for w, x, h, c in ((14, -13.2, 9.0, '#75685c'), (16, 19, 12.5, '#5b6470')): q = mat('next%d' % x, c, .85, noise=.12, nscale=.5); block((x, D / 2, h / 2), (w, D, h), q, edge=.03); [block((x - w / 2 + 1.7 + 2.4 * i, -.02, 1.9 + 3.1 * j), (1.3, .08, 1.8), mat('nextlit', '#ffcf94', .6, emit=.7) if (i * 3 + j * 5) % 4 else M['frame'], edge=0) for i in range(int(w / 2.4)) for j in range(int(h / 3.1))]
    lamp('AREA', (10.4, 2, 6), (6, 4, 4), 260, '#c4ceff', 4, 4); lamp('AREA', (6, -12, 7), (0, 0, 4), 900, '#ffe2c4', 6, 4); camera_at((7.6, -16.5, 1.9), (.4, 0, 4.0), 34, focus=(0, 0, 2), stop=8); bloom(.25)

@thing
def auctionhouse():
    """A house with columns, wide steps and banners for the next sale."""
    dusk(away=420, view=(-.4, 1)); M = base(); lime = mat('lime', '#cdc3ae', .7, noise=.10, nscale=.6, bump=.08); W, D, z = 22, 14, 1.5
    for k in range(6): block((0, -.2 - .42 * (5 - k) + 1.6, .125 + .25 * k), (W * .62 + .0 + .5 * (5 - k), 3.6, .25), lime, edge=.015)
    block((0, D / 2 + 2.2, z / 2), (W, D, z), lime, edge=.02); holes = [(1.3 + 3.95 * k, 3.4 + 3.95 * k, z + 1.0, z + 5.4) if k != 2 else (9.6, 12.4, z, z + 5.2) for k in range(5)]; holes = [(1.0, 3.0, z + 1.1, z + 5.2), (5.5, 7.5, z + 1.1, z + 5.2), (9.4, 12.6, z, z + 5.4), (14.5, 16.5, z + 1.1, z + 5.2), (19, 21, z + 1.1, z + 5.2)]; wall((-W / 2, 2.9), (W / 2, 2.9), z, z + 7.6, lime, holes, .5); wall((W / 2 + .012, 2.9), (W / 2 + .012, D), z, z + 7.6, lime, [(2 + 3.4 * k, 3.8 + 3.4 * k, z + 1.1, z + 5.2) for k in range(3)], .5)
    for k, h in enumerate(holes): x0, x1 = h[0] - W / 2, h[1] - W / 2; pane((x0, 3.2), (x1, 3.2), h[2], h[3], M['glass'], 2 if k != 2 else 4, M['frame'], bars=(z + 3.2,), t=.07); block(((x0 + x1) / 2, 6.5, z + 3), (3.6, .08, 5.5), mat('warmroom', '#d99a58', .8, emit=.9), edge=0)
    for k in range(3): block((W / 2 - 1.2, 5.8 + 3.4 * k, z + 3.1), (.06, 2.2, 4.3), mat('warmroom', '#d99a58', .8, emit=.9), edge=0)
    [block((s * (W / 2 - .2), 3.12, z + 3.8), (.62, .72, 7.6), lime, edge=.03) for s in (-1, 1)]
    wall((W / 2, D), (-W / 2, D), z, z + 7.6, lime); wall((-W / 2, D), (-W / 2, 2.9), z, z + 7.6, lime); block((0, 7.2, z + 3.7), (W - 1.4, .1, 7.2), mat('warmroom', '#d99a58', .8, emit=.9), edge=0)
    def column(x):
        n = 40; v, f = [], []
        for t in range(13):
            u = t / 12; r = .46 - .075 * u ** 1.6
            for i in range(n): a = 2 * math.pi * i / n; q = r * (1 - .055 * (i % 2)); v.append((x + q * math.cos(a), 1.0 + q * math.sin(a), z + .3 + 6.3 * u))
        for t in range(12):
            for i in range(n): f.append((t * n + i, t * n + (i + 1) % n, (t + 1) * n + (i + 1) % n, (t + 1) * n + i))
        mesh('column', v, f, lime); block((x, 1.0, z + .08), (1.15, 1.15, .16), lime, edge=.02); ring((x, 1.0, z + .24), .47, .09, lime); ring((x, 1.0, z + 6.62), .40, .06, lime); cylinder((x, 1.0, z + 6.75), .52, .18, lime, 'Z', .06); block((x, 1.0, z + 6.92), (1.12, 1.12, .17), lime, edge=.02)
    [column(x) for x in (-6.2, -3.75, -1.95 * 0 - 1.95 if 0 else -2.0 + .0, 2.0, 3.75 + .0, 6.2) if abs(x) > 2.5 or abs(x) == 2.0]
    block((0, 1.9, z + 7.5), (14.4, 3.0, 1.0), lime, edge=.03); block((0, 1.8, z + 8.08), (15.0, 3.6, .22), lime, edge=.03); words("PEMBERWICK'S", (0, .36, z + 7.5), .78, M['gold'], serif=True, deep=.06); mesh('gable', [(-7.4, .3, z + 8.18), (7.4, .3, z + 8.18), (0, .3, z + 10.9), (-7.4, 3.4, z + 8.18), (7.4, 3.4, z + 8.18), (0, 3.4, z + 10.9)], [(0, 1, 2), (3, 5, 4), (0, 2, 5, 3), (1, 4, 5, 2)], lime, False); [tube([V((s * 7.5, .2, z + 8.25)), V((0, .2, z + 11.0))], .14, lime) for s in (-1, 1)]; ring((0, .28, z + 9.25), .62, .07, M['gold'], 'Y'); block((-.05, .24, z + 9.35), (.62, .1, .26), M['gold'], edge=.04); o = block((.12, .24, z + 8.98), (.09, .08, .60), M['gold'], edge=.02); o.rotation_euler = (0, math.radians(-35), 0)
    block((0, D / 2 + 2.2, z + 7.9), (W + .8, D + .2, .5), lime, edge=.04); inside([(0, 5, z + 6.5)], 300, wide=2); lamp('AREA', (0, 1.9, z + 6.8), (0, 1.0, 0), 260, '#ffd9a6', 9, 1.2)
    for s in (-1, 1): # Banners
        im = Image.new('RGB', (500, 1300), '#17294a' if s < 0 else '#5b1020'); d = ImageDraw.Draw(im); g = '#e2c27a'
        if s < 0: [d.ellipse((250 - r, 430 - r, 250 + r, 430 + r), outline=g, width=10) for r in (150, 120)]; [d.line((250 + 40 * math.cos(a), 430 + 40 * math.sin(a), 250 + 100 * math.cos(a), 430 + 100 * math.sin(a)), fill=g, width=10) for a in (math.pi * k / 6 for k in range(12))]
        else: d.ellipse((140, 240, 360, 620), fill='#1d6f8a', outline=g, width=12); [d.line((250 + 110 * math.cos(a) * .98, 430 + 185 * math.sin(a), 250 - 110 * math.cos(a) * .98, 430 - 185 * math.sin(a) * .3), fill=g, width=6) for a in (.3, .9, 1.5, 2.1, 2.7)]; d.polygon([(200, 620), (300, 620), (340, 700), (160, 700)], fill=g)
        for y, q, k in ((830, 'EVENING', 78), (930, 'SALE', 110), (1070, 'COINS & CARDS' if s < 0 else 'ART & JEWELS', 52)): collect.middle(d, 250, y, q, k, g, 'Serif-Bold')
        collect.sheet('banner', lambda u, w, s=s: (s * 8.95 - .85 + 1.7 * u, 2.62, z + 1.4 + 4.42 * w), 1, 1, collect.picture('banner%d' % s, im, .8), False); tube([V((s * 8.95 - 1, 2.62, z + 5.85)), V((s * 8.95 + 1, 2.62, z + 5.85))], .04, M['gold'])
        cylinder((s * 8.4, -.6, .5), .5, 1.0, lime, 'Z', .05); ball((s * 8.4, -.6, 1.55), .62, M['green']); cylinder((s * 6.9, -2.2, 1.6), .06, 3.2, M['frame']); ball((s * 6.9, -2.2, 3.35), .24, M['lit'])
    block((0, -6, .03), (70, 14, .06), M['pave'], edge=0); put(fancy_more, 'coachbuilt', (9.0, -6.6, .06), -22); lamp('AREA', (24, 4, 9), (11, 8, 4), 1500, '#c4ceff', 7, 7); lamp('AREA', (8, -20, 8), (0, 0, 4), 2600, '#ffe2c4', 9, 5); camera_at((9.4, -25.5, 2.2), (.5, 0, 5.3), 38, focus=(0, 0, 2), stop=8); bloom(.25)

@thing
def privateoffice():
    """A quiet room high above the city, with models of what only a few can buy."""
    dusk(away=300, view=(-.15, 1)); [setattr(o.location, 'z', o.location.z - 34) for o in bpy.data.objects if o.type == 'MESH']; M = base(); walnut = mat('walnut', '#4a2c18', .25, noise=.3, nscale=2.5); block((0, 2, -.05), (14, 12, .1), mat('carpetdark', '#1d2433', .95), edge=0); block((0, 2, 3.45), (14, 12, .1), M['dark'], edge=0); [block((s * 5.2, 2, 1.7), (.12, 12, 3.6), walnut, edge=0) for s in (-1, 1)]
    pane((-5.2, 5), (5.2, 5), 0, 3.4, M['glass'], 4, M['frame'], t=.07); block((0, 1.2, .72), (5.4, 1.5, .09), walnut, edge=.03); [block((s * 2.1, 1.2, .34), (.5, 1.1, .68), M['frame'], edge=.03) for s in (-1, 1)]
    top = .765; moon = mat('moonball', '#b9b6b0', .9, noise=.45, nscale=3.2, bump=.6); ball((-.05, 1.35, top + .52), .40, moon); turned((-.05, 1.35, top), [(0, 0), (.24, 0), (.24, .03), (.05, .06), (.03, .13), (0, .13)], M['gold']); o = ring((-.05, 1.35, top + .52), .47, .012, M['gold'], 'Y'); g = ball((.13, 1.04, top + .70), .055, mat('domeglow', '#ffd9a0', .3, emit=4))
    b = set(bpy.data.objects); s = .020; put(fancy_more, 'rocket', (1.75, 1.35, top), 0, s)
    block((-1.75, 1.2, top + .03), (1.35, 1.0, .06), M['gold'], edge=.02); block((-1.75, 1.2, top + .055), (1.28, .93, .04), mat('modelsea', '#1c6f8c', .06, noise=.1), edge=.01); [turned((-1.75, 1.2, top + .07), [(0, .07), (.20, .065), (.31, .035), (.40, .0)], mat('sand', '#e2cda0', .9))]; o = turned((-1.75, 1.2, top + .075), [(0, .10), (.16, .09), (.27, .04), (.30, .0)], M['green'])
    block((-1.72, 1.2, top + .19), (.16, .10, .035), M['white'], edge=.004); block((-1.70, 1.2, top + .22), (.10, .07, .03), M['white'], edge=.004)
    cylinder((3.6, 3.4, .55), .30, 1.1, walnut, 'Z', .02); tube([V((3.6, 3.4, 1.1)), V((3.6, 3.4, 1.55))], .012, M['gold']); put(fancy_more, 'station', (3.6, 3.4, 1.80), -40, .012)
    block((.75, .75, top + .008), (.5, .34, .012), mat('folder', '#7a1622', .6), edge=.004); words('THE QUIET FLOOR', (.75, .75, top + .018), .052, M['gold'], serif=True, deep=.001, tilt=0)
    for x in (-1.0, 1.0): loft('chair', [(-.32, .30, .40, .95), (-.20, .34, .36, 1.0), (-.05, .34, .32, .55), (.35, .33, .33, .52)], mat('chairleather', '#6b3a1f', .5, noise=.1), 40, 30, 4).location = (0, 0, 0)
    [grouped([o], (0, 0, math.radians(90)), (x, -.55, 0)) for o, x in zip([o for o in bpy.data.objects if o.name.startswith('chair')], (-1.25, 1.35))]
    [(cylinder((x, -.52, .20), .03, .40, M['frame']), cylinder((x, -.52, .02), .28, .03, M['frame'], 'Z', .01)) for x in (-1.25, 1.35)]; lamp('AREA', (0, -2.5, 3.2), (0, 1.5, .7), 170, '#ffe0b8', 4, 1.5); lamp('AREA', (0, 0, 3.3), (0, 1.2, .7), 110, '#ffe0b8', 3, .6); [lamp('SPOT', (x, .2, 3.3), (x, 1.3, .9), 90, '#ffe6c8', 38) for x in (-1.75, 0, 1.75)]; lamp('SPOT', (3.0, 1.8, 3.3), (3.6, 3.4, 1.6), 60, '#ffe6c8', 35); camera_at((1.15, -3.9, 1.75), (.12, 1.4, 1.22), 34, focus=(0, 1.2, 1.1), stop=3.2); bloom(.25)

if __name__ == '__main__':
    folder = sys.argv[1]; os.makedirs(folder, exist_ok=True)
    for name in sys.argv[2:] or list(THINGS): reset(); MATS.clear(); THINGS[name](); finish(os.path.join(folder, name + '.png')); print('drew', name, flush=True)
