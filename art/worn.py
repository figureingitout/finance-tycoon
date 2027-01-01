# The same buildings after years without care: faded and stained walls, patched roofs, dark or boarded windows, dry gardens.
# The shape, the size of the picture and the lot's corner stay the same, so the game can swap one picture for the other.
# Usage: worn.py <folder> <part> <parts> [names...]
import colorsys, json, os, random, sys, time
import kit, city, grand, ranch, shore
plain = kit.mat
ROOFS = {'shingle', 'tile', 'slate', 'slated', 'metal', 'metalb', 'metalw', 'bitumen', 'gravel', 'tin', 'rust', 'copper'}
WALLS = {'redbrick', 'brown', 'tan', 'buff', 'lime', 'concrete', 'dark', 'bluegray', 'teal', 'terra', 'sage', 'white', 'trim', 'clap', 'clapb', 'clapy', 'marble', 'stone', 'framew', 'barn', 'plank', 'fieldstone', 'rail', 'steel'}
GREEN = {'grass', 'lawn', 'pasture', 'hedge'}
CLOTH = {'navy', 'green', 'wine', 'char'}
def blend(col, to, part):
    a, b = [[int(c[i:i + 2], 16) for i in (1, 3, 5)] for c in (col, to)]
    return '#%02x%02x%02x' % tuple(round(x + (y - x) * part) for x, y in zip(a, b))
def gray(col, part):
    r, g, b = [int(col[i:i + 2], 16) / 255 for i in (1, 3, 5)]
    h, l, s = colorsys.rgb_to_hls(r, g, b)
    return '#%02x%02x%02x' % tuple(round(255 * x) for x in colorsys.hls_to_rgb(h, l, s * (1 - part)))
def worn_mat(name, col, *a, **k):
    """The same material, but old."""
    if name in kit.MATS: return kit.MATS[name]
    if name in WALLS: col = blend(gray(col, .35), '#6e675a', .30); k['noise'] = .34; k['nscale'] = .55
    elif name in ROOFS: col = blend(gray(col, .3), '#5e564b', .30); k['noise'] = .42; k['nscale'] = .5; k['metal'] = k.get('metal', 0) * .4
    elif name in GREEN: col = blend(col, '#86774a', .55); k['noise'] = .45; k['nscale'] = .7
    elif name in ('leaf', 'leaf2'): col = blend(col, '#6d6a35', .4)
    elif name in CLOTH: col = blend(gray(col, .4), '#7d776c', .35); k['noise'] = .2
    elif name in ('walk', 'pave', 'path', 'curb'): col = blend(col, '#5f5a50', .35); k['noise'] = .3; k['nscale'] = .9
    elif name == 'asphalt': col = blend(col, '#5a5750', .3); k['noise'] = .4; k['nscale'] = .6
    elif name in ('pool', 'water'): col = blend(col, '#4a5a34', .6)
    elif name in ('cw', 'cwg', 'cwb', 'cwd'): col = blend(gray(col, .5), '#5c6468', .4); a = (.22,) + a[1:]
    elif name in ('l1', 'l2', 'shopl') and 'emit' in k: k['emit'] *= .45
    m = plain(name, col, *a, **k)
    if name in WALLS or name in ROOFS: streaks(m, name in ROOFS)
    return m
def streaks(m, roof):
    """Dark dirt that has run down a wall, or lies in patches on a roof."""
    nt = m.node_tree; b = nt.nodes['Principled BSDF']; old = b.inputs['Base Color']
    co = nt.nodes.new('ShaderNodeTexCoord'); mp = nt.nodes.new('ShaderNodeMapping'); mp.inputs['Scale'].default_value = (.35, .35, .35) if roof else (1.5, 1.5, .16)
    n = nt.nodes.new('ShaderNodeTexNoise'); n.inputs['Scale'].default_value = 1; n.inputs['Detail'].default_value = 6
    mr = nt.nodes.new('ShaderNodeMapRange'); mr.inputs['From Min'].default_value = .5; mr.inputs['From Max'].default_value = .72; mr.inputs['To Min'].default_value = 0; mr.inputs['To Max'].default_value = .62
    mx = nt.nodes.new('ShaderNodeMixRGB'); mx.inputs['Color2'].default_value = kit.hexc('#2c2720')
    nt.links.new(co.outputs['Object'], mp.inputs['Vector']); nt.links.new(mp.outputs['Vector'], n.inputs['Vector']); nt.links.new(n.outputs['Fac'], mr.inputs['Value']); nt.links.new(mr.outputs['Result'], mx.inputs['Fac'])
    if old.links: nt.links.new(old.links[0].from_socket, mx.inputs['Color1'])
    else: mx.inputs['Color1'].default_value = old.default_value
    nt.links.new(mx.outputs['Color'], old)
kit.mat = city.mat = grand.mat = ranch.mat = worn_mat
kit.WORN[0] = True
make = city.more
def more(m):
    make(m); m['board'] = plain('board', '#8a6f4c', .9, noise=.2, nscale=2); m['dusty'] = plain('dusty', '#4d5557', .5, noise=.15); m['tarp'] = plain('tarp', '#2f5f8f', .6, noise=.12, nscale=1.5); m['patch'] = plain('patch', '#37332f', .95, noise=.2); m['asphalt2'] = plain('asphalt2', '#4a4a4a', .95, noise=.3, nscale=.8); m['slab'] = plain('slab', '#9a968c', .9, noise=.2); m['weed'] = plain('weed', '#75733a', .95, noise=.3, nscale=2)
    return m
city.more = more
# Nobody sits on these roofs any more, and there are no solar panels.
bldg = city.bldg
def worn_bldg(G, m, R, x, y, w, d, fl, st, wall, fr='frame', shop=None, roof='ac', top=0, rm='bitumen', lit=.28, z=0, door=False):
    bldg(G, m, R, x, y, w, d, fl, st, wall, fr, shop, {'deck': 'tank', 'solar': 'ac'}.get(roof, roof), top, rm, lit, z, door)
    if roof != 'none' and not top:
        t = z + fl * kit.FH + (.55 if st == 'punch' else .3); r = random.Random(G.seed)
        for k in range(4): a, b = x + r.uniform(.8, w - 4), y + r.uniform(.8, d - 3); G.flat(m['patch'], a, b, a + r.uniform(1.4, 3), b + r.uniform(1, 2.2), t + .02 + k * .012)
city.bldg = grand.bldg = worn_bldg
gable = city.gable
def worn_gable(G, m, x0, y0, x1, y1, z, h, roof, wall, over=.5, along='x'):
    gable(G, m, x0, y0, x1, y1, z, h, roof, wall, over=over, along=along)
    if (x1 - x0) * (y1 - y0) < 45: return
    # new shingles where the rain came in, and a sheet over the worst place
    r = random.Random(G.seed + 5)
    for k in range(4):
        mt = m['tarp'] if k == 0 and G.seed % 3 == 0 else m['patch']; s, t, a, b = r.uniform(.12, .75), r.uniform(.1, .55), r.uniform(.10, .2), r.uniform(.14, .3)
        if along == 'x':
            c = (y0 + y1) / 2; f = lambda u, v: (x0 + (x1 - x0) * u, y0 + (c - y0) * v, z + h * v + .21 + k * .012)
        else:
            c = (x0 + x1) / 2; f = lambda u, v: (x1 + (c - x1) * v, y0 + (y1 - y0) * u, z + h * v + .21 + k * .012)
        G.quad(mt, f(s, t), f(s + a, t), f(s + a, t + b), f(s, t + b))
        if kit.BACK[0]: o = lambda u, v: f(1 - u, 2 - v)[:2] + (f(1 - u, v)[2],); G.quad(mt, o(s, t), o(s + a, t), o(s + a, t + b), o(s, t + b))
city.gable = ranch.gable = worn_gable
def weeds(G, m, w, d):
    r = random.Random(G.seed + 9)
    for k in range(int(w * d / 9)):
        x, y = (r.uniform(.5, w - .5), r.uniform(.4, 1.3)) if k % 2 else (r.uniform(w - 1.3, w - .5), r.uniform(.5, d - .5))
        if kit.BACK[0] and k % 4 > 1: x, y = w - x, d - y
        for _ in range(4): a, b, h = x + r.uniform(-.25, .25), y + r.uniform(-.25, .25), r.uniform(.25, .7); G.cyl(m['weed'], a, b, .15, .2 + h, .16, 5, .02)
def broken(G, m, w):
    # patched and cracked roads, and slabs of the sidewalk that were replaced
    # No two patches at the same height, or the renderer turns them black.
    r = random.Random(G.seed)
    for k in range(26):
        a, b, z = r.uniform(.5, w - 5), r.uniform(.6, 2.8), .011 + k * .0006
        if k % 2: x, y = a, r.uniform(-city.ST + city.W + .4, -city.W - .6 - b); G.flat(m['patch' if k % 4 == 1 else 'asphalt2'], x, y, x + r.uniform(1, 4.5), y + b, z)
        else: x, y = r.uniform(w + city.W + .6, w + city.ST - city.W - .4 - b), a; G.flat(m['patch' if k % 4 == 0 else 'asphalt2'], x, y, x + b, y + r.uniform(1, 4.5), z)
    for k in range(10):
        a = r.uniform(0, w - 2)
        if k % 2: G.box(m['slab'], a, -city.W + .25, .1, a + 1.6, -.1, .19 + k * .001)
        else: G.box(m['slab'], w + .1, a, .1, w + city.W - .25, a + 1.6, .19 + k * .001)
def draw(n, f, w, d):
    def g(G, m, R):
        G.seed = sum(map(ord, n)); f(G, m, R); broken(G, m, w) if n.startswith('street') else weeds(G, m, w, d)
    return g
def name_of(n): kind, k = n.rsplit('-', 1); return kind + '_worn-' + k
if __name__ == '__main__':
    folder = os.path.abspath(sys.argv[1]); part, parts = int(sys.argv[2]), int(sys.argv[3])
    skip = ('land-', 'site', 'front-', 'beach-', 'beach_calm-', 'palm-') + (('street-',) if os.environ.get('TURNS', '0') != '0' else ())
    names = sys.argv[4:] or sorted((n for n in city.T if not n.startswith(skip)), key=lambda n: -city.T[n][0] * city.T[n][1] * (city.T[n][2] + 10))
    for i, n in enumerate(names):
        if i % parts != part or os.path.exists('%s/%s.json' % (folder, name_of(n))): continue
        t = time.time(); w, d, h, f = city.T[n]; own = '%s/part%d' % (folder, part); os.makedirs(own, exist_ok=True)
        city.shot(own, n, w, d, h, draw(n, f, w, d), int(os.environ.get('SAMPLES', '48')))
        for e in ('png', 'json'):
            if os.path.exists('%s/%s.%s' % (own, n, e)): os.replace('%s/%s.%s' % (own, n, e), '%s/%s.%s' % (folder, name_of(n), e))
        print('DONE', name_of(n), round(time.time() - t, 1), flush=True)
