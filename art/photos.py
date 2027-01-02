# Photos from the street for the pages with homes and buildings for sale: every model by day, new and worn, from two sides.
# Usage: photos.py <folder> <part> <parts> [worn] [names...]   (SAMPLES, WIDE and HIGH from the environment)
# STYLES=1 takes the styles of homes.py, each only from the front. MARK=1 draws which parts of a home can be painted, as marks.py does.
import os, random, sys, time
import bpy
from mathutils import Vector as V
OLD = 'worn' in sys.argv
STYLED, MARK = os.environ.get('STYLES'), os.environ.get('MARK')
if OLD and STYLED: os.environ['WORN'] = '1'
import kit, city, grand, ranch, shore
if OLD: import worn
if STYLED or MARK: import homes
if MARK: import marks
if any(x.startswith('giving_') for x in sys.argv): import giving_buildings  # only when asked for, see draw/giving.sh
from kit import *
T, L = city.T, 14.6
SKIP = ('beach-', 'beach_calm-', 'palm-', 'land-', 'site', 'front-', 'street-', 'park-', 'giving_')
HOMES = ['house-%d', 'cottage-%d', 'house-%d']
SIDES = {'beach_cottage': ['beach_cottage-%d'], 'beach_shop': ['beach_shop-%d', 'beach_cottage-%d'], 'cottage': HOMES, 'house': HOMES, 'ranch_house': HOMES, 'villa': ['villa-%d', 'mansion-%d'], 'mansion': ['villa-%d', 'mansion-%d'], 'estate': ['mansion-%d', 'villa-%d'],
         'townhouse': ['townhouse-%d', 'walkup-%d', 'shop-%d'], 'walkup': ['walkup-%d', 'townhouse-%d', 'shop-%d'], 'shop': ['shop-%d', 'townhouse-%d', 'walkup-%d'], 'shop_row': ['walkup-%d', 'shop-%d', 'townhouse-%d'],
         'warehouse': ['warehouse-%d', 'logistics_hall-%d'], 'logistics_hall': ['warehouse-%d', 'factory-%d'], 'factory': ['warehouse-%d', 'logistics_hall-%d'],
         'skyscraper': ['office_block-%d', 'office_tower-%d', 'home_tower-%d'], 'luxury_tower': ['residence-%d', 'gallery-%d', 'home_tower-%d'], 'office_tower': ['office_block-%d', 'home_tower-%d', 'hotel-%d']}
USUAL = ['apartments-%d', 'walkup-%d', 'office_small-%d']
LOW = {'cottage', 'house', 'ranch_house', 'villa', 'mansion', 'estate', 'ranch', 'beach_cottage', 'beach_shop'}
SANDY = {'beach_cottage', 'beach_shop'}  # these look at the sea, not at a street
def name_of(n):
    kind, k = n.rsplit('-', 1); return kind + ('_worn-' if OLD else '-') + k
def city_kinds(): return {n.rsplit('-', 1)[0] for n in T if not STYLED or n.rsplit('-', 1)[0] not in {'%s_%s' % (v[0], k) for k, v in homes.STYLES.items()}}
def scene(name):
    reset(); MATS.clear(); TREES.clear()
    light(sun=4.2, sunc='#ffe2bd', elev=32, az=-28, skys=1.0, sky='#3f78c4', ang=1.2)
    for n in bpy.context.scene.world.node_tree.nodes:
        if n.type == 'VALTORGB':
            e = n.color_ramp.elements; e[0].color = hexc('#6f7f86'); e[1].color = hexc('#dfe8ee'); e[2].color = hexc('#7fb0de')
    m = city.more(P()); city.grand_mats(m)
    def put(n, dx, dy, seed):
        w, d, h, f = T[n]; before = set(bpy.data.objects); G = Geo()
        if MARK:
            # The neighbors keep their colors.
            marks.ON[0] = n == name and dx == dy == 0
            if marks.ON[0]: f = marks.mark_of(n)[3]
        (worn.draw(n, f, w, d) if OLD else f)(G, m, random.Random(seed)); G.build(n + str(dx) + str(dy))
        for paint in 'WRD': MATS.pop(paint, None) # the next house has colors of its own
        for o in set(bpy.data.objects) - before: o.location = o.location + V((dx, dy, 0))
        return w
    kind = name.rsplit('-', 1)[0]; w, d, h, _ = T[name]; put(name, 0, 0, name); R = random.Random(name + 'x'); plain = kind if kind in city_kinds() else kind.split('_')[0]; near = SIDES.get(plain, USUAL); low = plain in LOW; sandy = plain in SANDY
    def one(i):
        k = near[i % len(near)]; return k % R.randrange(sum(1 for q in T if q.rsplit('-', 1)[0] == k[:-3]))
    if kind != 'ranch':
        x = -1.8
        for i in range(3): n = one(i); x -= T[n][0]; put(n, x, 0, i); x -= 1.8
        x = w + (17 if sandy else 9.5)
        for i in range(2): n = one(i + 1); x += put(n, x, 0, 9 + i) + 1.8
        x = -44
        for i in range(6): x += put(one(i), x, d + 9, 20 + i) + 1.8
        if h > 34:
            for row in (1, 2):
                x = -95 - 9 * row
                for i in range(9): x += put(one(i + row), x, d + 9 + 38 * row, 30 * row + i) + 5
    if sandy: return (*by_the_sea(m, put, R, w, d), h, low, True)
    G = Geo(); GR = m['grass']; far = 420
    G.box(GR, -far, -.2 if kind == 'ranch' else -2.4, -.2, far, far, .02); G.box(m['walk'], -far, -4.4, -.2, far, -2.4, .14); G.box(m['curb'], -far, -4.7, -.2, far, -4.4, .15); G.flat(m['asphalt'], -far, -14, far, -4.7, 0)
    G.box(m['curb'], -far, -14.3, -.2, far, -14, .15); G.box(m['walk'], -far, -16.4, -.2, far, -14.3, .14); G.box(GR, -far, -far, -.2, far, -16.4, .02)
    if kind != 'ranch': G.box(m['asphalt'], w + 1.6, -4.7, -.1, w + 8, far, .06); G.box(m['walk'], w, -2.4, -.1, w + 1.6, d + 9, .13)
    for q in range(-60, 60): G.flat(m['paint'], q * 4, -9.4, q * 4 + 2, -9.26, .01)
    for q in (-13, w + 16): car(G, m, q, -5.8, 'x', R.randrange(6))
    G.build('ground')
    for q in range(-4, 8): tree(m, R, q * 9 + 4 + R.uniform(-2, 2), d + 7.6, R.uniform(.8, 1.3) if low else .9)
    for q in range(-3, 6):
        if low and q * 12 < -2: tree(m, R, q * 12, -3.4, .75)
    if h > 34:
        for q in range(46):
            x, y = R.uniform(-60, w + 110), R.uniform(-19 - h * .5, -19)
            if not any(abs(x - w * .5 - u * y) < 9 for u in (-.53, -.95, -1.37)): tree(m, R, x, y, R.uniform(.8, 1.3))
    if low: tree(m, R, -.9, -3.4, .8)
    return w, d, h, low, False
def by_the_sea(m, put, R, w, d):
    far = 420; shore.more(m)
    for k in range(-3, 4): put('beach-%d' % (k % 3 if k else 1), (k - .5) * shore.N + w / 2, -2.2 - shore.DEEP, 'photo%d' % k)
    G = Geo(); G.box(mat('openwater', '#0f5f7c', .55, noise=.2, nscale=.15), -far * 3, -far * 6, -1, far * 3, -2.2 - shore.SAND, -.03)
    for a, b in ((-far, -3.5 * shore.N + w / 2), (3.5 * shore.N + w / 2, far)): G.box(m['sand'], a, -2.2 - shore.DEEP + shore.EDGE, -.2, b, -2.2, .02)
    G.box(m['sand'], -far, -2.2, -.2, far, d + 8.6, .02); G.box(m['grass'], -far, d + 8.6, -.2, far, far, .02); G.build('ground')
    G = Geo()
    for x, y in ((-10.5, -1), (-26, -1.2), (w + 25, -1), (-1, d + 6), (-19, d + 6.5), (w + 21, d + 6)): grand.palm(G, m, R, x, y, R.uniform(6.5, 9), 0)
    G.build('palms'); return w, d
def shoot(path, w, d, h, low, sandy, side):
    c = bpy.data.cameras.new('c'); o = bpy.data.objects.new('c', c); s = bpy.context.scene; s.collection.objects.link(o); s.camera = o
    k = max(w * (.62 if h < 34 else .86), h * 1.12, 12.5) / 14.6; tall = h > 40; c.lens = 30 if k < 1.7 else 38; c.clip_end = 5000; f = c.lens / 30
    up = 1.9 + h * (.10 if h < 30 else .2)
    at = V((w * .5 + 9 * k * f, -17 * k * f, up)) if side == 0 else V((w + 13 * k * f, -9.5 * k * f, up + h * .06))
    aim = V((w * .5 - (.4 if side == 0 else -1), d * .25 if side == 0 else d * .4, h * (.34 if low else .45 if not tall else .48)))
    if sandy and side:  # from behind the house out to the sea
        at, aim = V((w + 9.5, d + 5.5, 9.6 + h * .1)), V((w * .34, -11, .6 + h * .1)); c.lens = f = 27
    o.location = at; o.rotation_euler = (aim - at).to_track_quat('-Z', 'Y').to_euler(); c.dof.use_dof = False
    s.render.resolution_x = int(os.environ.get('WIDE', '1120')); s.render.resolution_y = int(os.environ.get('HIGH', '780'))
    if MARK: return homes.mark(path)
    render(path, int(os.environ.get('SAMPLES', '40')), exposure=.75)
if __name__ == '__main__':
    a = [x for x in sys.argv if x != 'worn']; folder, part, parts = os.path.abspath(a[1]), int(a[2]), int(a[3]); os.makedirs(folder, exist_ok=True)
    names = a[4:] or sorted((n for n in T if not n.startswith(SKIP) and (not (STYLED or MARK) or (n.rsplit('-', 1)[0] in marks.KINDS if not STYLED else n.rsplit('-', 1)[0] not in city_kinds()))), key=lambda n: -T[n][0] * T[n][1] * (T[n][2] + 10))
    for i, n in enumerate(names):
        if i % parts != part or os.path.exists('%s/%s-%s.png' % (folder, name_of(n), 'a' if STYLED else 'b')): continue
        t = time.time(); box = scene(n)
        for side in (0,) if STYLED or os.environ.get('FRONT') else (0, 1): shoot('%s/%s-%s.png' % (folder, name_of(n), 'ab'[side]), *box, side)
        print('DONE', name_of(n), round(time.time() - t, 1), flush=True)
