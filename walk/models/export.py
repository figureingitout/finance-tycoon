"""Writes the game's buildings as light 3D models for the walking mode. The same scripts that draw the map's pictures make them.

Usage: python export.py <folder with neighborhood files> <output folder>       (needs pip bpy 4.5.18 on Python 3.11, like art/)

models.bin: for every face 4 corners in centimeters (x, y, z as 16-bit whole numbers), then the looks of all faces, two bytes each, then what a player can
paint of all faces, one byte each: 0 nothing, 1 walls, 2 roof, 3 front door.
models.json: where each model lies in the file, its trees and cars, the colors of walls, roof and door if it is a home in a style, and the list of looks (color,
shine, light, bricks).
"""
import json, math, os, random, subprocess, sys
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__)); ART = os.path.join(HERE, '..', '..', 'art')
sys.path.insert(0, ART)
import pasture

def wanted(folder):
    names = {'street-%d' % k for k in range(3)} | {'front-%d' % k for k in range(3)} | {'park-0', 'park-1'}
    for f in os.listdir(folder):
        if f.endswith('.png') and not f.startswith('edge'): names.add(f[:-4])  # The game's own pictures: everything there is
        if f.endswith('.json'): names |= {lot['picture'] for lot in json.load(open(os.path.join(folder, f)))['lots']}
    kinds = ['villa_' + k for k in ('tuscan', 'spanish', 'island', 'farmhouse', 'japanese', 'beach')] + ['mansion_' + k for k in ('chateau', 'tudor', 'victorian', 'shingle', 'glass', 'lodge')] + ['estate_' + k for k in ('castle', 'palace', 'lake', 'curves')]
    names |= {n.replace('street', 'street_shore') for n in names if n.startswith('street')}  # Where a street ends at the dunes.
    names |= {'casino_' + k + '-0' for k in ('brass_magpie', 'marigold_court', 'midnight_orchard', 'card_room', 'casino', 'casino_resort', 'casino_city')} | {'dealer_' + k for k in DEALERS}
    names |= {'stadium_' + k + '-0' for k in ('bowl', 'ballpark', 'arena')} | {'giving_' + k + '-0' for k in ('hospital', 'school', 'college', 'library', 'museum', 'shelter')}
    names |= set(pasture.table(None))
    return sorted(names | {k + look + '-0' for k in kinds for look in ('', '_tall', '_wide', '_tall_wide', '_worn')})  # The styles of homes.py.

DEALERS = ('cardealer', 'bikedealer', 'jeweler')  # Of dealers_light.py

def grown(name): return any(k in name for k in ('_tall', '_wide', '_pool'))

# What walls and roofs of a style are made of. The names go into the looks, and pack.py knows them.
MADE = dict(W=dict(castle='stone', shingle='shingle'), R=dict(tuscan='tile', spanish='tile', lake='tile', japanese='tile', farmhouse='metal', beach='metal', island='plain', glass='plain', palace='plain', curves='plain'))

def palm(G, m, R, x, y, h=6.5, z=.2):
    # On a picture eleven flat leaves are enough. Next to a person a palm needs fronds that bend and a trunk with rings.
    for _ in range(22): R.random()  # The one of grand.py takes as many, and what comes after it has to stay the same.
    r = random.Random(repr((round(x, 2), round(y, 2), h))); lean, way = r.uniform(.25, .7), r.uniform(0, 6.28); rings = 9
    def trunk(t): return x + lean * t * t * math.cos(way), y + lean * t * t * math.sin(way), z + h * t
    def ring(t, wide): cx, cy, cz = trunk(t); return [(cx + wide * math.cos(k * math.pi / 4), cy + wide * math.sin(k * math.pi / 4), cz) for k in range(8)]
    for i in range(rings):
        thick = .21 - .09 * i / rings + (.09 if i == 0 else 0); low, high = ring(i / rings, thick), ring((i + 1) / rings, .235 - .09 * (i + 1) / rings)  # Every piece is a little wider on top.
        for k in range(8): G.quad(m['bark'], low[k], low[(k + 1) % 8], high[(k + 1) % 8], high[k])
    top = trunk(1)
    for f in range(17):
        old = f % 3 == 0; turn = f * 2.4 + r.uniform(-.15, .15); c, s = math.cos(turn), math.sin(turn); reach = r.uniform(2.1, 2.7) * (.88 if old else 1); up = r.uniform(-.1, .25) if old else r.uniform(.55, 1.25); fall = r.uniform(1.5, 1.9) if old else r.uniform(1.2, 1.7)
        leaf = m['leaf2' if f % 2 else 'leaf']
        def at(t): return top[0] + c * reach * t * (1 - .12 * t), top[1] + s * reach * t * (1 - .12 * t), top[2] + .05 + up * t - fall * t ** 2.3
        steps = 11
        for i in range(steps):
            a, b = at(i / steps), at((i + 1) / steps); G.quad(leaf, *[(q[0] - s * w, q[1] + c * w, q[2]) for q, w in ((a, -.035), (a, .035), (b, .03), (b, -.03))])
            if i == 0: continue
            t = (i + .5) / steps; long = .78 * math.sin(math.pi * min(1, .16 + .8 * t)) ** .7 + .06; tip = at(min(1.12, t + .2))
            for side in (-1, 1):
                sway = r.uniform(.9, 1.1); hang = (.18 + .3 * t) * long * sway
                def out(q, w, d): return q[0] - s * w * side, q[1] + c * w * side, q[2] - d
                end = tuple(a[k] + (tip[k] - a[k]) * .75 for k in range(3))
                G.quad(leaf, a, b, out(tuple((b[k] + end[k]) / 2 for k in range(3)), long * .6, hang * .45), out(tuple((a[k] + end[k]) / 2 for k in range(3)), long * .55, hang * .45))
                G.quad(leaf, out(tuple((a[k] + end[k]) / 2 for k in range(3)), long * .55, hang * .45), out(tuple((b[k] + end[k]) / 2 for k in range(3)), long * .6, hang * .45), out(end, long * sway, hang + .03), out(end, long * sway, hang))

def people_gone(shore):
    # The people on the pictures are made of boxes. In the walk others stroll along the beach, see WalkCrowd.cs.
    def standing(G, m, R, x, y, z=.05, deep=0): R.choice(range(3)); R.choice(shore.COLORS); R.random()
    def lying(G, m, R, x, y, z=.1): R.choice(range(3)); R.choice(shore.COLORS)
    shore.standing = standing; shore.lying = lying

def braces(G, m, shore):
    # Nobody gets through between the posts of the pier, and one can see why.
    for s in (-1.7, 1.7):
        x = shore.N / 2 + s; posts = [shore.SAND - .6 - k * 3.6 for k in range(8)]
        for high in (.75, 1.65): G.box(m['bark'], x - .05, posts[-1], high, x + .05, posts[0], high + .14)
        for near, far in zip(posts[1:], posts):
            for a, b in ((.3, 2.2), (2.2, .3)):
                if far > shore.SAND - 4: a, b = min(a, 1.2), min(b, 1.2)  # Under the stairs.
                for off in (-.03, .03): G.quad(m['bark'], (x + off, near, a), (x + off, far, b), (x + off, far, b + .16), (x + off, near, a + .16))

def dead_end(G, m, city):
    # A curb and posts where the street meets the dunes.
    a, b, y = city.BK + city.W, city.BK + city.ST - city.W, -city.W
    G.box(m['curb'], a, y, 0, b, y + .28, .16)
    for k in range(5): x = a + .55 + k * (b - a - 1.1) / 4; G.cyl(m['concrete'], x, y + .14, .1, .95, .09, 10); G.cyl(m['snowy'], x, y + .14, .72, .84, .094, 10)

def part(names, worn, out):
    import bpy, kit, city, grand, ranch, shore, casino_buildings, dealers_light, stadium_buildings, giving_buildings
    modules = (kit, city, grand, ranch, shore, casino_buildings, dealers_light, stadium_buildings, giving_buildings)
    people_gone(shore)
    if worn: os.environ['WORN'] = '1'  # For homes.py
    for k in DEALERS: city.T['dealer_' + k] = city.T['dealer-' + k]
    dealers_light.PANES = False; dealers_light.bike = lambda *_: None  # The walk puts the cars and motorcycles of the game behind the windows, see WalkTown.cs.
    looks = {}; own = {}; plain = kit.mat
    def noted(name, col, rough=.8, metal=0, emit=0, noise=.0, nscale=.6, bump=0, brick=None, spec=.5, alpha=1, trans=0):
        if name in ('W', 'R', 'D'): own[name] = [round(x, 4) for x in kit.hexc(col)[:3]]
        else: looks[name] = dict(c=[round(x, 4) for x in kit.hexc(col)[:3]], r=rough, m=metal, e=emit, n=noise, s=nscale, b=int(bool(brick)), a=alpha)
        return plain(name, col, rough, metal, emit, noise, nscale, bump, brick, spec, alpha, trans)
    for module in modules: module.mat = noted
    ranch.animal = lambda *a, **q: None  # Those in the pens move, see WalkHerds.cs.
    city.T.update(pasture.table(noted))
    seen = {'trees': [], 'cars': []}
    def tree(m, R, x, y, s=1):
        R.choice(range(4)); up = s * R.uniform(.9, 1.15); turn = R.uniform(0, 6)
        o = bpy.data.objects.new('t', None); o.location = (x, y, .1); bpy.context.scene.collection.objects.link(o)  # The scripts lift some onto a roof.
        seen['trees'].append((o, s, up, turn)); return o
    def car(G, m, x, y, ax, ci): seen['cars'].append([round(x, 2), round(y, 2), 0 if ax == 'x' else 1, ci])
    for module in modules:
        for f in (tree, car):
            if hasattr(module, f.__name__): setattr(module, f.__name__, f)
    import tall
    if worn: import worn as old  # It makes everything older and passes that on to the function above.
    import marks, homes  # Which materials of a home are paint. In place of its marks, a face keeps its material and notes what it is.
    def maple(m, R, x, y, s): tree(m, R, x, y, s); o, *size, turn = seen['trees'].pop(); seen['trees'].append((o, *size, turn + 10))  # A turn over 10 means red leaves.
    homes.maple = maple
    homes.palm = grand.palm = casino_buildings.palm = giving_buildings.palm = palm
    class Paint:
        def __init__(s, name): s.name = name
    kit.Geo.quad = lambda s, m, *a: marks.quad(s, Paint(m.name + '~' + marks.NOW[m.name]) if m.name in marks.NOW else m, *a)
    models = {}
    for name in names:
        source = name.replace('_worn', '').replace('_shore', ''); ours = name.startswith('beach_cottage');  # That one has its own paint too, like a style.
        style = name.split('-')[0].split('_')[1:2]; style = style[0] if style and style[0] in homes.STYLES else ''
        if grown(name):  # With floors on top, a side wing or a pool, the way tall.py draws them
            for k in ('_tall', '_wide', '_pool'): source = source.replace(k, '')
            tall.now[:] = (99, 1 if style else 0) if style or '_tall' not in name else tall.TALL[source.rsplit('-', 1)[0]]
            if style and '_tall' not in name: tall.now[1] = 0
            city.MORE[0] = tall.now[1]
            city.ADDED.clear(); city.ADDED.update(k for k in ('wide', 'pool') if '_' + k in name)
        else: tall.now[:] = (99, 0); city.MORE[0] = 0; city.ADDED.clear()
        w, d, h, f = city.T[source] if style or source.rsplit('-', 1)[0] not in marks.KINDS else marks.mark_of(source)
        if '_tall' in name: h += tall.now[1] * city.FH
        if worn: f = old.draw(source, f, w, d)
        kit.BACK[0] = random.Random(source + ' back'); kit.reset(); kit.MATS.clear(); seen['trees'].clear(); seen['cars'].clear(); own.clear()
        G = kit.Geo(); m = city.more(kit.P())
        f(G, m, random.Random(source))
        if source in ('beach-3', 'beach_calm-3'): braces(G, m, shore)
        if '_shore' in name: shore.more(m); dead_end(G, m, city)
        corners, ids, parts = [], [], []
        for key, (mt, vs, fs, uv) in G.d.items():
            key, _, tag = key.partition('~')
            if key == 'shoreline': continue  # The app paints the sand and the sea, with waves that move.
            if key in ('W', 'R', 'D'):  # A home in a style: its colors belong to the model, so that all styles share a few looks.
                tag = key; key = 'paint' + key + '_' + ('wood' if tag == 'D' else ('metal' if source.endswith('2') else 'tile') if ours and tag == 'R' else MADE[tag].get(style, 'plain' if tag == 'W' else 'slate')); looks[key] = dict(c=[.5, .5, .5], r=.45 if 'metal' in key or tag == 'D' else .8, m=.35 if 'metal' in key else 0, e=0, n=(.34 if worn else .07), s=.7, b=0, a=1)
            corners.append(np.array(vs, dtype=np.float64).reshape(-1, 4, 3)); ids += [key] * len(fs); parts += [' WRD'.index(tag) if tag else 0] * len(fs)
        c = np.round(np.concatenate(corners) * 100).astype(np.int16)
        if '_shore' in name:
            stays = (c[:, :, 1] > -220).any(1); c = c[stays]; c[:, :, 1] = np.maximum(c[:, :, 1], -222); ids = [k for k, one in zip(ids, stays) if one]; parts = [k for k, one in zip(parts, stays) if one]; seen['cars'] = [car for car in seen['cars'] if car[1] > -1]
        models[name] = dict(w=round(w, 2), d=round(d, 2), h=h, faces=c, looks=ids, parts=parts, own=[own.get(k) for k in 'WRD'] if style or ours else None, trees=[[round(v, 2) for v in (*o.location, *more)] for o, *more in seen['trees']], cars=list(seen['cars']))
        print(name, len(ids), flush=True)
    import pickle; pickle.dump((models, looks), open(out, 'wb'))

def main():
    towns, out = sys.argv[1:3]; os.makedirs(out, exist_ok=True); names = wanted(towns)
    jobs = [([n for n in names if '_worn' not in n and not grown(n)], 0), ([n for n in names if '_worn' in n], 1), ([n for n in names if grown(n)], 2)]
    runs = [(subprocess.Popen([sys.executable, os.path.abspath(__file__), '--part', str(int(old == 1)), '%s/part%d' % (out, old), *some]), old) for some, old in jobs if some]
    if any(run.wait() for run, _ in runs): sys.exit('Not every model could be made.')
    import pickle
    index, table, faces, looks, parts, at = {}, [], [], [], [], 0
    for _, old in runs:
        path = '%s/part%d' % (out, old); models, seen = pickle.load(open(path, 'rb')); os.remove(path)
        place = {}
        for name in sorted(seen):
            look = dict(name=name + ('_worn' if old == 1 else ''), **seen[name])
            if look not in table: table.append(look)
            place[name] = table.index(look)
        for name, one in models.items():
            n = len(one['looks']); faces.append(one['faces']); looks.append(np.array([place[k] for k in one['looks']], dtype=np.uint16)); parts.append(np.array(one['parts'], dtype=np.uint8))
            index[name] = dict(at=at, n=n, own=one['own'], w=one['w'], d=one['d'], h=one['h'], trees=one['trees'], cars=one['cars']); at += n
    with open(out + '/models.bin', 'wb') as f: f.write(np.concatenate(faces).astype('<i2').tobytes()); f.write(np.concatenate(looks).astype('<u2').tobytes()); f.write(np.concatenate(parts).tobytes())
    json.dump(dict(faces=at, looks=table, models=index), open(out + '/models.json', 'w'), separators=(',', ':'))
    print(len(index), 'models', at, 'faces', len(table), 'looks', os.path.getsize(out + '/models.bin') // 1024, 'KB')

if __name__ == '__main__':
    if sys.argv[1] == '--part': part(sys.argv[4:], sys.argv[2] == '1', sys.argv[3])
    else: main()
