"""Makes the animals of ranch country for the walk, from the same shapes as their pictures on the map (art/country.py).

Usage: python animals.py <city-animals.bytes>        Needs pip bpy 4.5.18 on Python 3.11, like art/.

Each animal is one body that stands with its head up. Every corner also knows where it goes when the head is down at the grass, and which leg it
belongs to, so that the graphics chip can make it walk and graze. In those files x is ahead and y to the left; in the game z is ahead, x to the right and
y up. See WalkHerds.cs for the reader.
"""
import math, os, struct, sys
import numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'art'))
import bpy, country
from mathutils import Vector as V, kdtree

NAMES = ['cow_brown', 'cow_black', 'horse_bay', 'horse_cream', 'sheep', 'goat', 'bison']  # In the order of WalkHerds.Looks.
NEAR, FAR = 2600, 420  # Triangles

def mix(a, b, t): return tuple(p + (q - p) * t for p, q in zip(a, b))

def line(K, low):
    """The middle of the neck from the shoulders to the nose, as country.py bends it."""
    return country.smooth([((q[0], 0, q[1]), q[2], q[3]) for q in (mix(a, b, low) for a, b in zip(K['neck'], K['down']))])

def frames(rings):
    c = np.array([r[0] for r in rings]); d = np.gradient(c, axis=0); d /= np.linalg.norm(d, axis=1)[:, None]
    return c, d, np.stack([-d[:, 2], 0 * d[:, 0], d[:, 0]], 1)

def bent(K, at, stand):
    """Where each place of an animal that stands goes when it eats."""
    (c, d, u), (c2, d2, u2) = frames(line(K, stand)), frames(line(K, 1)); n = len(c)
    moved = np.zeros((len(at), 3))
    body = country.smooth([((x, 0, z), w, h) for x, z, w, h in K['body']]); bc = np.array([b[0] for b in body]); bw = np.array([max(b[2], .05) for b in body]); nw = np.array([max(r[2], .04) for r in line(K, stand)])
    for i, p in enumerate(at):
        q = np.array([p[0], 0, p[2]]); far = np.linalg.norm(c - q, axis=1) / nw; k = int(far.argmin())
        if k < 2 or far[k] > 2.6: continue
        # A soft choice among the rings nearby, so that the skin bends and does not fold.
        w = np.exp(-((np.linalg.norm(c - q, axis=1)) / (.07 * K['span'] / 3.5)) ** 2 / 2 + 1e-9); w /= w.sum() if w.sum() > 1e-6 else 1
        off = q - c; goes = (w[:, None] * (c2 + d2 * (off * d).sum(1)[:, None] + u2 * (off * u).sum(1)[:, None])).sum(0) if w.sum() > .5 else c2[k] + d2[k] * (off[k] @ d[k]) + u2[k] * (off[k] @ u[k])
        t = k / (n - 1); share = np.clip((t - .03) / .3, 0, 1); share = share * share * (3 - 2 * share)
        if np.linalg.norm(bc - q, axis=1).min() / .3 < .5 and t < .2: share *= .6
        moved[i] = (goes - q) * share
    return moved

def shape(look):
    """The places, normals and colors of a finished animal from country.py, standing with its legs straight."""
    K = country.KINDS[country.LOOKS[look]]; stand = .08
    country.scene(0); country.pose = lambda step: ([(0, 0)] * 4, stand, 0); root = country.animal(look, 6); bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get(); places, faces, colors = [], [], []; start = 0
    for o in root.children:
        if o.type != 'MESH': continue
        me = o.evaluated_get(graph).to_mesh(); me.calc_loop_triangles(); at = np.empty(len(me.vertices) * 3); me.vertices.foreach_get('co', at); at = at.reshape(-1, 3)
        coat = me.color_attributes.get('coat')
        if coat: col = np.empty(len(at) * 4); coat.data.foreach_get('color', col); col = col.reshape(-1, 4)[:, :3]
        else:
            m = o.data.materials[0].node_tree.nodes; mixes = [q for q in m if q.type == 'HUE_SAT']; col = np.tile(np.array(mixes[0].inputs['Color'].default_value[:3]), (len(at), 1))
        tri = np.empty(len(me.loop_triangles) * 3, int); me.loop_triangles.foreach_get('vertices', tri); places.append(at); colors.append(col); faces.append(tri.reshape(-1, 3) + start); start += len(at)
    return K, stand, np.concatenate(places), np.concatenate(faces), np.concatenate(colors)

def lighter(places, faces, most):
    me = bpy.data.meshes.new('all'); me.from_pydata(places.tolist(), [], faces.tolist()); o = bpy.data.objects.new('all', me); bpy.context.scene.collection.objects.link(o)
    m = o.modifiers.new('d', 'DECIMATE'); m.ratio = min(1, most / len(faces)); m.use_collapse_triangulate = True
    graph = bpy.context.evaluated_depsgraph_get(); graph.update(); new = o.evaluated_get(graph).to_mesh(); new.calc_loop_triangles()
    at = np.empty(len(new.vertices) * 3); new.vertices.foreach_get('co', at); nr = np.empty(len(new.vertices) * 3); new.vertices.foreach_get('normal', nr); tri = np.empty(len(new.loop_triangles) * 3, int); new.loop_triangles.foreach_get('vertices', tri)
    at, nr, tri = at.reshape(-1, 3), nr.reshape(-1, 3), tri.reshape(-1, 3); bpy.data.objects.remove(o); return at, nr, tri

def one(look):
    K, stand, places, faces, colors = shape(look); tree = kdtree.KDTree(len(places)); [tree.insert(p, i) for i, p in enumerate(places)]; tree.balance(); out = b''
    for most in (NEAR, FAR):
        at, normals, tri = lighter(places, faces, most); near = np.array([tree.find(p)[1] for p in at]); col = colors[near]; down = bent(K, at, stand)
        # Where a mane got so thin that its two sides are one, they cancel each other out. There it looks away from the middle of the animal.
        none = (normals ** 2).sum(1) < .25; away = at - at.mean(0); away[:, 0] = 0; normals = np.where(none[:, None], away / np.linalg.norm(away, axis=1, keepdims=True).clip(1e-6), normals)
        belly = min(z - h for x, z, w, h in K['body'][2:-2]); parts = np.zeros(len(at), int)
        for k in range(4):
            x, y, joints = K['fore' if k < 2 else 'hind']; s = 1 if k % 2 == 0 else -1; top = joints[0][1]
            hit = (np.abs(at[:, 0] - x) < .22 * K['span'] / 3.5 + .06) & (at[:, 1] * s > 0) & (at[:, 2] < top * .86); parts[hit & (np.abs(down).sum(1) < .02)] = k + 1
        used = np.unique(tri); number = np.zeros(len(at), int); number[used] = np.arange(len(used)); tri = number[tri]
        print(look, len(used), 'corners', len(tri), 'triangles', flush=True); out += struct.pack('<ii', len(used), len(tri) * 3)
        for i in used:
            x, y, z = at[i]; a, b, c = normals[i]; r = [int(round(255 * min(1, max(0, v)) ** (1 / 2.2))) for v in col[i]]
            out += struct.pack('<hhhbbbBBBBhh', *[int(round(v * 10000)) for v in (-y, z, x)], *[int(round(v * 127)) for v in (-b, c, a)], *r, int(parts[i]), int(round(down[i][2] * 10000)), int(round(down[i][0] * 10000)))
        out += tri.astype('<u2').tobytes()
    fore, hind = K['fore'], K['hind']  # Where the legs turn: how far ahead and how high, the front ones first, then the knees, which are also given.
    return struct.pack('<8f', fore[0] + fore[2][0][0], fore[2][0][1], fore[0] + fore[2][2][0], fore[2][2][1], hind[0] + hind[2][0][0], hind[2][0][1], hind[0] + hind[2][2][0], hind[2][2][1]) + out

if __name__ == '__main__':
    data = struct.pack('<IB', 0x314e4157, len(NAMES)) + b''.join(map(one, NAMES))
    open(sys.argv[1], 'wb').write(data); print(len(data) // 1024, 'KB')
