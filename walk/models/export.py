"""Writes the game's buildings as light 3D models for the walking mode. The same scripts that draw the map's pictures make them.

Usage: python export.py <folder with neighborhood files> <output folder>       (needs pip bpy 4.5.18 on Python 3.11, like art/)

models.bin: for every face 4 corners in centimeters (x, y, z as 16-bit whole numbers), then the looks of all faces, one byte each.
models.json: where each model lies in the file, its trees and cars, and the list of looks (color, shine, light, bricks).
"""
import json, os, random, subprocess, sys
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__)); ART = os.path.join(HERE, '..', '..', 'art')
sys.path.insert(0, ART)

def wanted(folder):
    names = {'street-%d' % k for k in range(3)} | {'front-%d' % k for k in range(3)} | {'park-0', 'park-1'}
    for f in os.listdir(folder):
        if f.endswith('.png') and not f.startswith('edge'): names.add(f[:-4])  # The game's own pictures: everything there is
        if f.endswith('.json'): names |= {lot['picture'] for lot in json.load(open(os.path.join(folder, f)))['lots']}
    return sorted(names)

def grown(name): return any(k in name for k in ('_tall', '_wide', '_pool'))

def part(names, worn, out):
    import bpy, kit, city, grand, ranch
    looks = {}; plain = kit.mat
    def noted(name, col, rough=.8, metal=0, emit=0, noise=.0, nscale=.6, bump=0, brick=None, spec=.5, alpha=1, trans=0):
        looks[name] = dict(c=[round(x, 4) for x in kit.hexc(col)[:3]], r=rough, m=metal, e=emit, n=noise, s=nscale, b=int(bool(brick)), a=alpha)
        return plain(name, col, rough, metal, emit, noise, nscale, bump, brick, spec, alpha, trans)
    for module in (kit, city, grand, ranch): module.mat = noted
    if any(map(grown, names)): import tall
    if worn: import worn as old  # It makes everything older and passes that on to the function above.
    seen = {'trees': [], 'cars': []}
    def tree(m, R, x, y, s=1):
        R.choice(range(4)); up = s * R.uniform(.9, 1.15); turn = R.uniform(0, 6)
        o = bpy.data.objects.new('t', None); o.location = (x, y, .1); bpy.context.scene.collection.objects.link(o)  # The scripts lift some onto a roof.
        seen['trees'].append((o, s, up, turn)); return o
    def car(G, m, x, y, ax, ci): seen['cars'].append([round(x, 2), round(y, 2), 0 if ax == 'x' else 1, ci])
    for module in (kit, city, grand, ranch):
        for f in (tree, car):
            if hasattr(module, f.__name__): setattr(module, f.__name__, f)
    models = {}
    for name in names:
        source = name.replace('_worn', '')
        if grown(name):  # With floors on top, a side wing or a pool, the way tall.py draws them
            for k in ('_tall', '_wide', '_pool'): source = source.replace(k, '')
            tall.now[:] = tall.TALL[source.rsplit('-', 1)[0]] if '_tall' in name else (99, 0); city.MORE[0] = tall.now[1]
            city.ADDED.clear(); city.ADDED.update(k for k in ('wide', 'pool') if '_' + k in name)
        w, d, h, f = city.T[source]
        if '_tall' in name: h += tall.now[1] * city.FH
        if worn: f = old.draw(source, f, w, d)
        kit.BACK[0] = random.Random(source + ' back'); kit.reset(); kit.MATS.clear(); seen['trees'].clear(); seen['cars'].clear()
        G = kit.Geo(); m = city.more(kit.P())
        f(G, m, random.Random(source))
        corners, ids, order = [], [], sorted(looks)
        for key, (mt, vs, fs, uv) in G.d.items(): corners.append(np.array(vs, dtype=np.float64).reshape(-1, 4, 3)); ids += [key] * len(fs)
        c = np.round(np.concatenate(corners) * 100).astype(np.int16)
        models[name] = dict(w=round(w, 2), d=round(d, 2), h=h, faces=c, looks=ids, trees=[[round(v, 2) for v in (*o.location, *more)] for o, *more in seen['trees']], cars=list(seen['cars']))
        print(name, len(ids), flush=True)
    import pickle; pickle.dump((models, looks), open(out, 'wb'))

def main():
    towns, out = sys.argv[1:3]; os.makedirs(out, exist_ok=True); names = wanted(towns)
    jobs = [([n for n in names if '_worn' not in n and not grown(n)], 0), ([n for n in names if '_worn' in n], 1), ([n for n in names if grown(n)], 2)]
    runs = [(subprocess.Popen([sys.executable, os.path.abspath(__file__), '--part', str(int(old == 1)), '%s/part%d' % (out, old), *some]), old) for some, old in jobs if some]
    if any(run.wait() for run, _ in runs): sys.exit('Not every model could be made.')
    import pickle
    index, table, faces, looks, at = {}, [], [], [], 0
    for _, old in runs:
        path = '%s/part%d' % (out, old); models, seen = pickle.load(open(path, 'rb')); os.remove(path)
        place = {}
        for name in sorted(seen):
            look = dict(name=name + ('_worn' if old == 1 else ''), **seen[name])
            if look not in table: table.append(look)
            place[name] = table.index(look)
        for name, one in models.items():
            n = len(one['looks']); faces.append(one['faces']); looks.append(np.array([place[k] for k in one['looks']], dtype=np.uint8))
            index[name] = dict(at=at, n=n, w=one['w'], d=one['d'], h=one['h'], trees=one['trees'], cars=one['cars']); at += n
    assert len(table) < 256
    with open(out + '/models.bin', 'wb') as f: f.write(np.concatenate(faces).astype('<i2').tobytes()); f.write(np.concatenate(looks).tobytes())
    json.dump(dict(faces=at, looks=table, models=index), open(out + '/models.json', 'w'), separators=(',', ':'))
    print(len(index), 'models', at, 'faces', len(table), 'looks', os.path.getsize(out + '/models.bin') // 1024, 'KB')

if __name__ == '__main__':
    if sys.argv[1] == '--part': part(sys.argv[4:], sys.argv[2] == '1', sys.argv[3])
    else: main()
