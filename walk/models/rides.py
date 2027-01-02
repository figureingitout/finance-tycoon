"""Packs the player's motorcycles and the cars of cars.py, drawn by art/fancy_more.py and kept as light shapes in walk/models/rides, into one file for the walk.

Usage: python rides.py <city-rides.bytes>        Needs numpy.

x is ahead and y to the left in those files; in the game z is ahead, x to the right and y up. See WalkBikes.cs for the reader.
"""
import json, os, struct, sys
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
NAMES = ['scooter', 'cruisebike', 'sportbike', 'sidecar', 'recordbike', 'oneoff', 'goldbike', 'flybike', 'rocketbike', 'moonbike', 'starbike',
         'offroader', 'convertible', 'hypercar', 'racer', 'coachbuilt', 'supercar', 'sports', 'sedan', 'classic']  # In the order of WalkRideKind, but the first four cars come last.
WHAT = dict(plain=0, paint=1, glass=2, light=3, metal=6)  # See WalkShape.
SHARP = np.cos(np.radians(38))

def one(name):
    data = json.load(open(os.path.join(HERE, 'rides', name + '.json')))
    middle = [(low + high) / 2 for low, high in data['size'][:2]]  # Its middle is where it turns, so that it fits into a lane.
    corners, looks = [], []
    for part in data['parts']:
        v = np.array(part['verts'], float); color = int(part['color'][1:], 16)
        for f in part['faces']:
            for k in range(1, len(f) - 1): corners.append(v[[f[0], f[k], f[k + 1]]]); looks.append((color, WHAT[part['kind']]))
    t = np.array(corners); t = np.stack([-(t[..., 1] - middle[1]), t[..., 2], t[..., 0] - middle[0]], -1)
    flat = np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]); size = np.linalg.norm(flat, axis=1); keep = size > 1e-10
    t, flat, looks = t[keep], flat[keep], [look for look, k in zip(looks, keep) if k]
    way = flat / np.linalg.norm(flat, axis=1)[:, None]
    near = {}
    for i, tri in enumerate(np.round(t * 2000).astype(int)):
        for c in tri: near.setdefault(tuple(c), []).append(i)
    table, places, order = {}, [], []
    for i, tri in enumerate(t):
        for c in tri:
            around = [j for j in near[tuple(np.round(c * 2000).astype(int))] if looks[j] == looks[i]]
            n = sum(flat[j] for j in around if way[j] @ way[i] > SHARP); n = n / np.linalg.norm(n)
            key = (*np.round(c * 10000).astype(int), *np.round(n * 127).astype(int), *looks[i])
            if key not in table: table[key] = len(places); places.append(key)
            order.append(table[key])
    out = struct.pack('<ii', len(places), len(order))
    for x, y, z, a, b, c, color, what in places: out += struct.pack('<hhhbbbBBBB', x, y, z, a, b, c, color >> 16, color >> 8 & 255, color & 255, what)
    size = data['size']; seat, hands, feet = ([v[0] - middle[0], *v[1:]] for v in (data['seat'], data['hands'], data['feet']))
    side = data.get('side', middle[1]) # How far to the right the driver sits.
    f = lambda *v: ', '.join('%.3ff' % x for x in v)
    print('            new WalkBike(%s), // %s: %d corners, %d triangles' % (f((size[0][1] - size[0][0]) / 2, (size[1][1] - size[1][0]) / 2, size[2][1], side, seat[0], seat[1], *hands, *feet), name, len(places), len(order) // 3))
    return out + np.array(order, '<u2').tobytes()

if __name__ == '__main__':
    data = struct.pack('<IB', 0x324b4c57, len(NAMES)) + b''.join(map(one, NAMES))
    open(sys.argv[1], 'wb').write(data); print(len(data) // 1024, 'KB')
