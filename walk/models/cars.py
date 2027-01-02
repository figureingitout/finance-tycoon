"""Draws the cars of art/fancy.py and art/fancy_more.py with few corners and keeps them beside the motorcycles in walk/models/rides, see rides.py.

Usage: python cars.py        Needs Blender's bpy 4.5 on Python 3.11.
"""
import json, math, os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..', '..', 'art'))
import bpy, fancy, fancy_more, moments
from mathutils import Vector as V

# How the driver sits: the seat with its side, the wheel and the feet. Ahead and up.
CARS = dict(
    offroader=('#2f4a3a', (-.10, .40, .95), (.35, 1.2), (.75, .6)), convertible=('#e9e4d8', (-.48, .36, .58), (.14, .96), (.40, .32)), hypercar=('#0f1d38', (-.25, .34, .36), (.25, .7), (.8, .2)),
    racer=('#0f4a8a', (-.60, 0, .60), (-.16, 1.02), (.15, .36)), coachbuilt=('#5b0f1e', (-.75, .32, .62), (-.3, 1), (.1, .4)),
    supercar=('#b3401a', (-.10, .34, .42), (.3, .75), (.9, .2)), sports=('#1d5fae', (-.10, .34, .46), (.3, .8), (.8, .25)), sedan=('#1d3a5f', (.10, .36, .68), (.5, 1), (.95, .35)), classic=('#8c1220', (-.35, .33, .50), (.1, .85), (.6, .3)))
HIDDEN = {'inside', 'studio', 'ground', 'far'}
COLORS = {}

class Nothing:
    """Stands for what only the pictures need."""
    def __getattr__(self, name): return Nothing()
    def __setattr__(self, name, value): pass
    def __getitem__(self, key): return Nothing()
    def __setitem__(self, key, value): pass
    def __call__(self, *a, **k): return Nothing()

def mat(name, color='#888888', rough=.5, metal=0, emit=0, **more):
    kind = 'light' if emit else 'paint' if name in ('paint', 'goldline') and name == 'paint' else 'glass' if name.startswith('glass') else 'metal' if metal >= .7 else 'plain'
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name); COLORS[m.name] = (kind, color); return m

def paint(name, color, *more): return mat(name, color)

keep_loft, keep_cylinder, keep_line = fancy.loft, fancy.cylinder, fancy.line_on

def loft(name, table, m, n=48, steps=72, around=2.6, under=None):
    big = name in ('body', 'cabin', 'fender', 'fender2', 'hood', 'roof')
    return keep_loft(name, table, m, max(8, min(n // (3 if name.startswith('fender') else 2 if big else 3), 36)), max(4, min(steps // (4 if name.startswith('fender') else 3 if big else 5), 34)), around, under)

def panel(name, table, span, a0, a1, m, bend=.12, out=.007, around=2.8, n=44, steps=60):
    return keep_panel(name, table, span, a0, a1, m, bend, max(out, .01), around, 12 if name == 'roof' else 2, 14 if name == 'roof' else 10)

keep_panel = fancy.panel

def tube(points, r, m, closed=False):
    """Three to six flat sides are enough."""
    points = [V(p) for p in points]; most = 14 if r < .03 else 20
    if len(points) > most: points = [points[round(i * (len(points) - 1) / (most - 1))] for i in range(most)]
    n = 3 if r < .012 else 4 if r < .025 else 6; verts, faces = [], []; rows = len(points)
    for i, p in enumerate(points):
        a, b = points[(i - 1) % rows if closed else max(i - 1, 0)], points[(i + 1) % rows if closed else min(i + 1, rows - 1)]; d = (b - a).normalized()
        side = d.cross(V((0, 0, 1)) if abs(d.z) < .9 else V((1, 0, 0))).normalized(); up = side.cross(d)
        verts += [p + (side * math.cos(2 * math.pi * k / n) + up * math.sin(2 * math.pi * k / n)) * r for k in range(n)]
    for i in range(rows if closed else rows - 1):
        j = (i + 1) % rows; faces += [(i * n + k, i * n + (k + 1) % n, j * n + (k + 1) % n, j * n + k) for k in range(n)]
    o = fancy.mesh('tube', verts, faces, m); turn_out(o); return o

def turn_out(o):
    """All faces look away from the inside."""
    import bmesh
    e = bmesh.new(); e.from_mesh(o.data); bmesh.ops.recalc_face_normals(e, faces=e.faces); e.to_mesh(o.data); e.free()

def cylinder(at, r, h, m, axis='Z', edge=0, n=96): return keep_cylinder(at, r, h, m, axis, 0, 26 if r > .2 else 14)

def ring(at, r, thick, m, axis='Z', n=96, squash=1):
    turn = {'Z': (0, 0, 0), 'Y': (math.pi / 2, 0, 0), 'X': (0, math.pi / 2, 0)}[axis]
    bpy.ops.mesh.primitive_torus_add(major_radius=r, minor_radius=thick, location=at, rotation=turn, major_segments=22, minor_segments=5); o = bpy.context.object; o.data.materials.append(m); o.scale = (1, 1, squash); return o

def ball(at, r, m):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r, location=at, segments=14, ring_count=8); o = bpy.context.object; o.data.materials.append(m); return o

def block(at, size, m, turn=0, edge=.02, *more, **also):
    bpy.ops.mesh.primitive_cube_add(size=1, location=at, rotation=(0, 0, turn)); o = bpy.context.object; o.scale = size; o.data.materials.append(m)
    if min(size) > .1 and edge > .03: # The seats are soft, the rest may have sharp edges.
        bpy.context.view_layer.update(); bpy.ops.object.transform_apply(location=False, rotation=False, scale=True); d = o.modifiers.new('e', 'BEVEL'); d.width = min(edge, min(size) * .45); d.segments = 2
    return o

def line_on(tree, pts, side, m, r=.004): keep_line(tree, pts, side, m, max(r, .006))

def wheel(x, y, r, w, side, rim, spokes=10, thin=.03):
    """A tire, a dark bowl and the spokes."""
    rubber, dark = mat('rubber', '#101113'), mat('bowl', '#17181b'); out = y + side * w / 2
    cylinder((x, y, r), r, w, rubber, 'Y'); ring((x, out, r), r * .71, r * .05, rim, 'Y'); cylinder((x, out - side * .004, r), r * .7, .02, dark, 'Y'); cylinder((x, out, r), r * .14, .05, rim, 'Y')
    many = min(spokes, 14)
    for i in range(many):
        a = 2 * math.pi * i / many; d = V((math.cos(a), 0, math.sin(a))); tube([V((x, out + side * .012, r)) + d * r * .1, V((x, out + side * .006, r)) + d * r * .7], max(thin * r, .007), rim)

nothing = lambda *a, **k: Nothing()
LIGHT = dict(mat=mat, paint=paint, loft=loft, panel=panel, tube=tube, cylinder=cylinder, ring=ring, ball=ball, block=block, line_on=line_on, wheel=wheel, car_room=nothing, lamp=nothing, camera_at=nothing, bloom=nothing, sky=nothing)
for module in (fancy, fancy_more):
    for name, what in LIGHT.items(): setattr(module, name, what)

def draw(name):
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)
    for m in list(bpy.data.materials): bpy.data.materials.remove(m)
    COLORS.clear()
    fancy_more.boat_mats = lambda: dict(chrome=mat('chrome', '#d5d9de', metal=1))
    (getattr(fancy_more, name, None) or getattr(fancy, name))()
    if name in ('sedan', 'classic'): # In the pictures one never sees these from the front.
        black, chrome = mat('trimblack', '#0b0c0e'), mat('chrome', '#d5d9de', metal=1)
        x, half, low, high = (2.58, .54, .40, .69) if name == 'sedan' else (2.15, .36, .425, .60)
        keep_loft('grille', [(x - .02, half, low, high), (x + .012, half, low, high)], black, 28, 1, 3.4 if name == 'sedan' else 2.2)
        rim = [V((x + .014, half * math.copysign(abs(math.cos(a)) ** (.6 if name == 'sedan' else .9), math.cos(a)), (low + high) / 2 + (high - low) / 2 * math.copysign(abs(math.sin(a)) ** (.6 if name == 'sedan' else .9), math.sin(a)))) for a in (2 * math.pi * k / 20 for k in range(20))]
        tube(rim, .014, chrome, True)
        for k in range(-5, 6) if name == 'sedan' else range(-2, 3): tube([V((x + .016, k * half / (6 if name == 'sedan' else 3), low + .03)), V((x + .016, k * half / (6 if name == 'sedan' else 3), high - .03))], .007, chrome)
    parts = {}; dep = bpy.context.evaluated_depsgraph_get()
    for o in bpy.data.objects:
        if o.type != 'MESH' or o.hide_render or o.name.split('.')[0] in HIDDEN: continue
        if o.name.startswith('pane'): continue # One looks through it.
        e = o.evaluated_get(dep); d = e.to_mesh()
        for f in d.polygons:
            m = d.materials[min(f.material_index, len(d.materials) - 1)]; kind, color = COLORS[m.name.split('.')[0]]
            part = parts.setdefault((kind, color), dict(kind=kind, color=color, verts=[], faces=[], at={})); face = []
            for i in f.vertices:
                p = tuple(round(c, 4) for c in e.matrix_world @ d.vertices[i].co)
                if p not in part['at']: part['at'][p] = len(part['verts']); part['verts'].append(p)
                if part['at'][p] not in face: face.append(part['at'][p])
            if e.matrix_world.determinant() < 0: face.reverse()
            if len(face) > 2: part['faces'].append(face)
        e.to_mesh_clear()
    for part in parts.values(): del part['at']
    every = [p for part in parts.values() for p in part['verts']]; color, seat, hands, feet = CARS[name]
    size = [[round(min(p[k] for p in every), 3), round(max(p[k] for p in every), 3)] for k in range(3)]
    data = dict(paint=color, wheels=[], side=-seat[1], seat=[seat[0], seat[2]], hands=[hands[0], .16, hands[1]], feet=[feet[0], .11, feet[1]], size=size, parts=list(parts.values()))
    json.dump(data, open(os.path.join(HERE, 'rides', name + '.json'), 'w'), separators=(',', ':'))
    print(name, size, {(p['kind'], p['color']): sum(len(f) - 2 for f in p['faces']) for p in data['parts']}, sum(len(f) - 2 for p in data['parts'] for f in p['faces']), 'triangles')

if __name__ == '__main__':
    for name in CARS: draw(name)
