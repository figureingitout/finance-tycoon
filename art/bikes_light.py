# Light versions of the motorcycles, for the walk-around city: the same shapes as in the pictures, with far fewer corners.
# Usage: bikes_light.py <folder> [bike ...]   Writes <bike>.json for each. Meters, +x is ahead, +y is left, the wheels stand on z = 0, and x = 0 is halfway between them.
import json, math, os, sys
import bpy, bmesh
from mathutils import Vector as V
import moments, kit, fancy

MOST, D = 6000, [1.0]; LOOKS, WHEELS, COUNT, PART = {}, [], [0], {}
def pick(n, least, most): return max(least, min(most, int(round(n * D[0]))))
real = {k: getattr(fancy, k) for k in 'mat loft tube cylinder ring ball turned block foil brilliant'.split()}

def mat(name, col, rough=.8, metal=0, emit=0, **k):
    LOOKS[name] = (name[3:] if name.startswith('gem#') else col, 'light' if emit else 'glass' if k.get('alpha', 1) < 1 or name in ('smoke', 'clear') else 'metal' if metal > .6 else 'plain'); return real['mat'](name, col, rough, metal)
def loft(name, table, m, n=48, steps=72, around=2.6, under=None): return real['loft'](name, table, m, pick(n * .26, 8, 26), pick(steps * .19, 4, 26), around, under)
def fewer(p, off):
    """The points of a line that matter."""
    if len(p) < 3: return p
    a, b = p[0], p[-1]; w = b - a; far, k = 0, 0
    for i, q in enumerate(p[1:-1], 1):
        d = (q - a - w * max(0, min(1, (q - a).dot(w) / max(1e-12, w.dot(w))))).length
        if d > far: far, k = d, i
    return [a, b] if far < off else fewer(p[:k + 1], off)[:-1] + fewer(p[k:], off)
def tube(points, r, m, closed=False):
    p = [V(q) for q in points]; COUNT[0] += 1
    if r < .0035: # The thinnest wires: every fourth, a little thicker.
        if COUNT[0] % 4: return empty()
        r = .0045
    elif r < .0046 and len(p) == 13:
        if COUNT[0] // 2 % 5 > 1: return empty()
        o = real['tube']([p[0], p[3], p[6], p[9], p[12]], .007, m); o.data.bevel_resolution = 0; return o
    p = fewer(p, max(.0035, r * .25) / D[0]); o = real['tube'](p, r, m, closed); o.data.bevel_resolution = 0 if r < .016 else 1 if r < .03 else 2; o.data.use_fill_caps = True; return o
def empty(): o = bpy.data.objects.new('none', None); bpy.context.scene.collection.objects.link(o); return o
def cylinder(at, r, h, m, axis='Z', edge=0, n=96):
    if n in (6, 20) and r < .027 or r < .009: return empty()
    return real['cylinder'](at, r, h, m, axis, 0, 10 if h < .012 and r < .12 else pick(34 * math.sqrt(r / .2), 7, 40))
def ring(at, r, thick, m, axis='Z', n=96, squash=1):
    if r < .01: return empty()
    if m.name.startswith('rubber') and thick > .03: WHEELS.append((at[0], at[1], r + thick))
    turn = {'Z': (0, 0, 0), 'Y': (math.pi / 2, 0, 0), 'X': (0, math.pi / 2, 0)}[axis]
    bpy.ops.mesh.primitive_torus_add(major_radius=r, minor_radius=thick, location=at, rotation=turn, major_segments=pick(44 * math.sqrt(r / .3), 8, 40), minor_segments=pick(10, 7, 12) if thick > .03 else 4 if thick > .014 else 3); o = bpy.context.object; o.data.materials.append(m); o.scale = (1, 1, squash)
    for q in o.data.polygons: q.use_smooth = True
    return o
def ball(at, r, m):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r, location=at, segments=pick(12 if r < .1 else 20, 6, 24), ring_count=pick(6 if r < .1 else 12, 4, 14)); o = bpy.context.object; o.data.materials.append(m)
    for q in o.data.polygons: q.use_smooth = True
    return o
def turned(at, shape, m, n=96):
    if len(shape) > 12: shape = shape[::5] + ([shape[-1]] if (len(shape) - 1) % 5 else [])
    return real['turned'](at, shape, m, pick(28 * math.sqrt(max(r for r, z in shape) / .3), 8, 32))
def block(at, size, m, turn=0, edge=.01):
    o = real['block'](at, size, m, turn, 0)
    if edge > .02: moments.soft(o, edge, 1)
    return o
def foil(name, root, tip, chord0, chord1, sweep, m, thick=.12, n=40, spans=24, curl=0): return real['foil'](name, root, tip, chord0, chord1, sweep, m, thick, 8, 1 if not curl else 4, curl)
def brilliant(at, r, m, seg=8, **k):
    o = fancy.mesh('gem', [(math.cos(a) * r, math.sin(a) * r, 0) for a in (math.pi * 2 * i / 5 for i in range(5))] + [(0, 0, r * .5)] if r < .05 else [(math.cos(a) * q, math.sin(a) * q, z) for q, z in ((r, 0), (r * .56, r * .32)) for a in (math.pi / 4 * i for i in range(8))],
        [(i, (i + 1) % 5, 5) for i in range(5)] if r < .05 else [tuple(range(8, 16))] + [(i, (i + 1) % 8, 8 + (i + 1) % 8, 8 + i) for i in range(8)], m, False); o.location = at; return o

light = dict(mat=mat, loft=loft, tube=tube, cylinder=cylinder, ring=ring, ball=ball, turned=turned, block=block, foil=foil, brilliant=brilliant, dusk=lambda *a: None, sky=lambda *a: None, lamp=lambda *a: None, camera_at=lambda *a, **k: None, bloom=lambda *a: None)
for k, f in light.items(): setattr(fancy, k, f)
import fancy_more
fancy_more.stars = fancy_more.earth = lambda *a, **k: None
fancy.THINGS.clear()
import motorcycles as old
def fender(x, r, a0, a1, wide, m, y=0, drop=.045):
    v, f = [], []; N, K = pick(12, 7, 18), 4
    for i in range(N + 1):
        a = math.radians(a0 + (a1 - a0) * i / N); end = .6 if i in (0, N) else 1
        for k in range(K + 1): u = 2 * k / K - 1; q = r - drop * abs(u) ** 2.6; v.append((x + math.cos(a) * q, y + wide * u * (.55 + .45 * end), old.r0_(r) + math.sin(a) * q))
    for i in range(N):
        for k in range(K): j = i * (K + 1) + k; f.append((j, j + 1, j + K + 2, j + K + 1))
    o = fancy.mesh('fender', v, f, m); d = o.modifiers.new('thick', 'SOLIDIFY'); d.thickness = .006; return o
old.fender = fender; old.bike_room = lambda *a, **k: None; old.lean = lambda *a, **k: None; old.stand = lambda *a, **k: None; old.lamp = light['lamp']
bikes = dict(fancy.THINGS)
import wild_bikes as new
for k in ('fender', 'bike_room', 'lean', 'stand'): setattr(new, k, getattr(old, k))
together = fancy.grouped
new.grouped = lambda made, turn=(0, 0, 0), at=None: together(made, (0, 0, 0) if at is None else turn, at or (0, 0, 0))
bikes.update(fancy.THINGS)

# The part in the owner's color, and where the rider sits, holds on and stands: x, y (to each side), z.
RIDES = {
    'scooter': ('teal', (-.40, .82), (.22, .30, 1.02), (.08, .11, .345)), 'cruisebike': ('paint', (-.42, .72), (.24, .38, 1.08), (.20, .27, .23)), 'sportbike': ('paint', (-.42, .87), (.29, .27, .905), (-.36, .20, .41)),
    'sidecar': ('paint', (-.36, .81), (.21, .39, .96), (.02, .17, .20)), 'recordbike': ('blue', (-.58, .85), (.30, .20, .86), (-.45, .16, .30)), 'oneoff': ('body', (-.45, .84), (.33, .31, .93), (-.44, .21, .31)),
    'goldbike': (None, (-.42, .73), (.22, .41, 1.10), (.21, .27, .23)), 'flybike': ('body', (-.40, .71), (.21, .30, .88), (-.32, .26, .26)), 'rocketbike': ('red2', (-.30, .79), (.43, .27, .80), (-.46, .25, .35)),
    'moonbike': ('orange', (-.38, .85), (.36, .33, 1.055), (.05, .27, .38)), 'starbike': ('gold', (-.45, .86), (.44, .30, .935), (-.36, .20, .32))}
SKIP = ('moon', 'hills', 'plain', 'land', 'towers', 'panes', 'Icosphere')

def parts(name, detail):
    D[0] = detail; WHEELS.clear(); LOOKS.clear(); COUNT[0] = 0; PART.clear(); fancy.reset(); fancy.MATS.clear(); bikes[name](); bpy.context.view_layer.update(); dg = bpy.context.evaluated_depsgraph_get(); out = {}
    xs = [x for x, y, r in WHEELS if abs(y) < .01] or [-.9, .9]; mid = (min(xs) + max(xs)) / 2; count = 0
    for o in list(bpy.data.objects):
        if o.type not in ('MESH', 'CURVE') or o.hide_render or o.name.split('.')[0] in SKIP: continue
        e = o.evaluated_get(dg); me = e.to_mesh()
        if not me.polygons or not me.materials or not me.materials[0]: e.to_mesh_clear(); continue
        m = me.materials[0].name; b = bmesh.new(); start = sum(len(p['faces']) for p in out.values()); b.from_mesh(me); e.to_mesh_clear(); b.transform(o.matrix_world); bmesh.ops.remove_doubles(b, verts=b.verts, dist=.0004)
        if o.matrix_world.determinant() < 0: bmesh.ops.reverse_faces(b, faces=b.faces)
        if o.type == 'CURVE': bmesh.ops.recalc_face_normals(b, faces=b.faces)
        if o.name.split('.')[0] in ('shield', 'pane'):
            t = bpy.data.meshes.new('t'); b.to_mesh(t); b.free(); q = bpy.data.objects.new('t', t); bpy.context.scene.collection.objects.link(q); z = q.modifiers.new('d', 'DECIMATE'); z.ratio = min(1, 150 / (2 * len(t.polygons))); b = bmesh.new(); b.from_object(q, bpy.context.evaluated_depsgraph_get()); bpy.data.objects.remove(q)
        bmesh.ops.split_edges(b, edges=[g for g in b.edges if len(g.link_faces) == 2 and g.calc_face_angle(0) > math.radians(48)]); bmesh.ops.triangulate(b, faces=b.faces); b.verts.index_update()
        if m.split('.')[0] == 'flame1': color, kind = '#ff9a34', 'light'
        elif m.startswith('flame'): b.free(); continue
        elif m == 'star': color, kind = '#ffb63a', 'light'
        else: color, kind = LOOKS[m]
        if m == RIDES[name][0]: kind = 'paint'
        p = out.setdefault((color, kind), dict(color=color, kind=kind, verts=[], faces=[])); j = len(p['verts'])
        p['verts'] += [[round(v.co.x - mid, 4), round(v.co.y, 4), round(v.co.z, 4)] for v in b.verts]; p['faces'] += [[j + v.index for v in f.verts] for f in b.faces if f.calc_area() > 1e-8]; b.free(); PART[(o.name.split('.')[0], m)] = PART.get((o.name.split('.')[0], m), 0) + sum(len(p['faces']) for p in out.values()) - start
    count = sum(len(p['faces']) for p in out.values()); return list(out.values()), mid, count

if __name__ == '__main__':
    folder = sys.argv[1]; os.makedirs(folder, exist_ok=True)
    for name in sys.argv[2:] or list(RIDES):
        d = 1.0
        for _ in range(16):
            made, mid, n = parts(name, d)
            if n <= MOST: break
            d *= min(.97, max(.80, (MOST / n) ** .6))
        paint, seat, hand, foot = RIDES[name]; at = lambda p: [round(p[0] - mid, 3), *p[1:]]
        low = min(v[2] for p in made for v in p['verts']); xs = [v[0] for p in made for v in p['verts']]; ys = [v[1] for p in made for v in p['verts']]; zs = [v[2] for p in made for v in p['verts']]
        json.dump(dict(paint=next((p['color'] for p in made if p['kind'] == 'paint'), None), wheels=[[round(x - mid, 3), y, round(r, 3)] for x, y, r in WHEELS], seat=at(seat), hands=at(hand), feet=at(foot), size=[[round(min(q), 3), round(max(q), 3)] for q in (xs, ys, zs)], parts=made), open(os.path.join(folder, name + '.json'), 'w'), separators=(',', ':'))
        print(name, n, 'triangles, detail', round(d, 2), 'low', round(low, 3), 'long', round(max(xs) - min(xs), 2), 'parts', len(made), flush=True)
