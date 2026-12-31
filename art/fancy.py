# Pictures of the fancy things: boats, cars, aircraft, watches, jewelry and art. Everything is made from scratch and looks like no real product.
# Usage: fancy.py <folder> <thing> ...   (WIDE, HIGH and SAMPLES from the environment)
import os, sys, math, random
os.environ.setdefault('WIDE', '960'); os.environ.setdefault('HIGH', '720'); os.environ.setdefault('SAMPLES', '64')
import bpy
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
import kit
from kit import hexc, reset, MATS, mat, Geo
from moments import wood, sky, lamp, camera_at, bloom, soft, block, turned, SAMPLES
import moments

def paint(name, color, rough=.25, metal=.55, coat=1):
    m = mat(name, color, rough, metal); b = m.node_tree.nodes['Principled BSDF']; b.inputs['Coat Weight'].default_value = coat; b.inputs['Coat Roughness'].default_value = .03; return m

def mesh(name, verts, faces, m, smooth=True):
    e = bpy.data.meshes.new(name); e.from_pydata([tuple(v) for v in verts], [], faces); e.materials.append(m); o = bpy.data.objects.new(name, e); bpy.context.scene.collection.objects.link(o)
    for q in e.polygons: q.use_smooth = smooth
    return o

def ease(xs, ys, x):
    """A smooth way through the points."""
    n = len(xs)
    if x <= xs[0]: return ys[0]
    if x >= xs[-1]: return ys[-1]
    i = max(k for k in range(n) if xs[k] <= x); i = min(i, n - 2)
    def slope(k):
        if k == 0 or k == n - 1: return 0 if n < 3 else (ys[min(k + 1, n - 1)] - ys[max(k - 1, 0)]) / (xs[min(k + 1, n - 1)] - xs[max(k - 1, 0)])
        a, b = (ys[k] - ys[k - 1]) / (xs[k] - xs[k - 1]), (ys[k + 1] - ys[k]) / (xs[k + 1] - xs[k])
        return 0 if a * b <= 0 else 2 * a * b / (a + b)
    h = xs[i + 1] - xs[i]; t = (x - xs[i]) / h; a, b = slope(i), slope(i + 1)
    return ys[i] * (2 * t**3 - 3 * t**2 + 1) + h * a * (t**3 - 2 * t**2 + t) + ys[i + 1] * (3 * t**2 - 2 * t**3) + h * b * (t**3 - t**2)

def loft(name, table, m, n=48, steps=72, around=2.6, under=None):
    """A smooth body along x. The table has rows of x, half width, bottom, top. A higher number makes it boxier."""
    xs = [r[0] for r in table]; cols = [[r[k] for r in table] for k in (1, 2, 3)]; verts, faces = [], []
    for i in range(steps + 1):
        t = i / steps; x = xs[0] + (xs[-1] - xs[0]) * (.5 - .5 * math.cos(math.pi * t)); w, lo, hi = (ease(xs, c, x) for c in cols); mid, tall = (lo + hi) / 2, (hi - lo) / 2
        for k in range(n):
            a = 2 * math.pi * k / n; c, s = math.cos(a), math.sin(a); e = 2 / (under if under and s < 0 else around)
            verts.append((x, w * math.copysign(abs(c) ** e, c), mid + tall * math.copysign(abs(s) ** e, s)))
    for i in range(steps):
        for k in range(n): faces.append((i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k))
    faces.append(tuple(range(n - 1, -1, -1))); faces.append(tuple(range(steps * n, steps * n + n)))
    return mesh(name, verts, faces, m)

def tube(points, r, m, closed=False):
    c = bpy.data.curves.new('tube', 'CURVE'); c.dimensions = '3D'; c.bevel_depth = r; c.bevel_resolution = 4; s = c.splines.new('POLY'); s.points.add(len(points) - 1); s.use_cyclic_u = closed
    for p, q in zip(s.points, points): p.co = (*q, 1)
    c.materials.append(m); o = bpy.data.objects.new('tube', c); bpy.context.scene.collection.objects.link(o); return o

def cylinder(at, r, h, m, axis='Z', edge=0, n=96):
    turn = {'Z': (0, 0, 0), 'Y': (math.pi / 2, 0, 0), 'X': (0, math.pi / 2, 0)}[axis]
    bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=h, location=at, rotation=turn, vertices=n); o = bpy.context.object; o.data.materials.append(m)
    for q in o.data.polygons: q.use_smooth = len(q.vertices) == 4
    return soft(o, edge) if edge else o

def ring(at, r, thick, m, axis='Z', n=96, squash=1):
    turn = {'Z': (0, 0, 0), 'Y': (math.pi / 2, 0, 0), 'X': (0, math.pi / 2, 0)}[axis]
    bpy.ops.mesh.primitive_torus_add(major_radius=r, minor_radius=thick, location=at, rotation=turn, major_segments=n, minor_segments=32); o = bpy.context.object; o.data.materials.append(m); o.scale = (1, 1, squash)
    for q in o.data.polygons: q.use_smooth = True
    return o

def ball(at, r, m):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r, location=at, segments=48, ring_count=24); o = bpy.context.object; o.data.materials.append(m)
    for q in o.data.polygons: q.use_smooth = True
    return o

def cut(o, tool):
    d = o.modifiers.new('cut', 'BOOLEAN'); d.operation = 'DIFFERENCE'; d.object = tool; d.solver = 'EXACT'; tool.hide_render = True; tool.hide_viewport = True

def solid(o):
    """The object as it is after its modifiers."""
    e = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get())); o.modifiers.clear(); o.data = e; return o

def studio(floor='#0d1420', wall='#16233a', rough=.16, half=30):
    """A dark blue studio with a floor that mirrors a little."""
    f = mat('floor', floor, rough, spec=.6); w = mat('wall', wall, .95)
    v, q = [], []
    line = [(-half, 0)] + [(half * .35 + math.sin(a) * half * .3, half * .3 - math.cos(a) * half * .3) for a in (i * math.pi / 32 for i in range(17))] + [(half * .65, half)]
    for y, z in line: v += [(-half * 1.5, y, z), (half * 1.5, y, z)]
    for i in range(len(line) - 1): q.append((2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2))
    o = mesh('studio', v, q, f); o.data.materials.append(w)
    for i, g in enumerate(o.data.polygons): g.material_index = 0 if i == 0 else 1
    sky('#0a1120', '#0a1120', '#0a1120', .5); return o

def finish(path, exposure=0, look='AgX - Medium High Contrast', bounces=8):
    moments.render(path, SAMPLES, exposure=exposure)

THINGS = {}
def thing(f): THINGS[f.__name__] = f; return f

# ---- Cars ------------------------------------------------------------------------------------------------

def wheel(x, y, r, w, side, rim, spokes=10, thin=.03):
    rubber = mat('rubber', '#101113', .7, noise=.05); disc = mat('disc', '#7b7f85', .25, metal=1); red = mat('caliper', '#a31919', .35)
    z = r; o = turned((x, y, z), [(r * .72, -w / 2), (r * .95, -w / 2), (r, -w / 2 + .03), (r, w / 2 - .03), (r * .95, w / 2), (r * .72, w / 2)], rubber); o.rotation_euler = (math.pi / 2, 0, 0)
    o = turned((x, y, z), [(r * .74, -w / 2 + .01), (r * .74, w / 2 - .005), (r * .69, w / 2 - .005), (r * .66, w / 2 - .05), (r * .66, -w / 2 + .01)], rim); o.rotation_euler = (math.pi / 2, 0, 0)
    out = y + side * (w / 2 - .03); cylinder((x, y + side * w * .1, z), r * .55, .03, disc, 'Y'); block((x + r * .38, y + side * w * .16, z + r * .1), (r * .22, .08, r * .5), red, edge=.02)
    cylinder((x, out, z), r * .14, .04, rim, 'Y', .01)
    for i in range(spokes):
        a = 2 * math.pi * i / spokes
        for d in (-.06, .06):
            p = [(x + math.cos(a + d * k) * q * r, out - side * .05 * k, z + math.sin(a + d * k) * q * r) for k, q in ((.4, .12), (1.6, .68))]
            tube(p, thin * r, rim)

def seen(tree, x, z, side):
    hit = tree.ray_cast(V((x, side * 5, z)), V((0, -side, 0)))[0]; return hit

def panel(name, table, span, a0, a1, m, bend=.12, out=.007, around=2.8, n=44, steps=60):
    """A sheet that lies on a smooth body, from one place along it to another and between two angles around it."""
    xs = [r[0] for r in table]; cols = [[r[k] for r in table] for k in (1, 2, 3)]; e = 2 / around; v = []
    for i in range(steps + 1):
        for k in range(n + 1):
            a = a0 + (a1 - a0) * k / n; c, s = math.cos(a), math.sin(a); x0, x1 = span[0] - bend * c * c, span[1] - bend * c * c; x = x0 + (x1 - x0) * i / steps; w, lo, hi = (ease(xs, q, x) for q in cols)
            v.append((x, (w + out) * math.copysign(abs(c) ** e, c), (lo + hi) / 2 + ((hi - lo) / 2 + out) * math.copysign(abs(s) ** e, s)))
    return mesh(name, v, [(i * (n + 1) + k, i * (n + 1) + k + 1, (i + 1) * (n + 1) + k + 1, (i + 1) * (n + 1) + k) for i in range(steps) for k in range(n)], m)

def line_on(tree, pts, side, m, r=.004):
    """A gap between two panels, drawn on the body."""
    way = []
    for (x0, z0), (x1, z1) in zip(pts, pts[1:]):
        for k in range(14):
            t = k / 13; h = seen(tree, x0 + (x1 - x0) * t, z0 + (z1 - z0) * t, side)
            if h: way.append(h + V((0, side * .0005, 0)))
    if len(way) > 1: tube(way, r, m)

def car(body, glass, axles, r, color, rim='#b9bdc3', wide=.94, spokes=10, scoop=None, door=(-.45, .75), belt=.78, light=.62, wing=False, roof=(-1, .1), front=2.2, nose_z=.6, tail_z=.8, old=False):
    p = paint('paint', color); g = mat('glass', '#05080c', .03, spec=1); b = mat('trimblack', '#0b0c0e', .45); rm = mat('rim', rim, .22, metal=1); lamp_m = mat('headlight', '#eaf3ff', .2, emit=14); tail = mat('taillight', '#ff1a12', .3, emit=9)
    o = loft('body', body, p, 72, 110, 3.1, 4.5)
    for x in axles:
        for s in (-1, 1): cut(o, cylinder((x, s * (wide + .2), r + .01), r * 1.12, 1, b, 'Y'))
    o = solid(o); dep = bpy.context.evaluated_depsgraph_get(); tree = BVHTree.FromObject(o, dep)
    loft('inside', [(x, w * .8, lo + .03, hi - .12) for x, w, lo, hi in body], b, 32, 40, 3)
    loft('cabin', glass, g, 64, 80, 2.8); panel('roof', glass, roof, .74, math.pi - .74, p)
    for a in (.58, math.pi - .72): panel('pillar', glass, (roof[1] - .06, glass[-1][0] - .02), a, a + .14, p, 0); panel('pillar', glass, (glass[0][0] + .02, roof[0] + .06), a - .1, a + .24, p, 0)
    for s in (-1, 1):
        for x in axles: wheel(x, s * (wide - .165), r, .25, s, rm, spokes)
        lo, hi = .27, belt; a, z = door
        line_on(tree, [(a, hi), (a - .06, .5), (a + .06, lo), (z - .12, lo), (z + .04, .5), (z, hi)], s, b)
        line_on(tree, [(axles[0] + .5, .2), (axles[1] - .5, .2)], s, b, .02)
        # Lamps lie on the body.
        if old: # Two round lamps, as they were long ago.
            h = tree.ray_cast(V((front + 3, s * wide * .62, light)), V((-1, 0, 0)))[0] - V((.05, 0, 0)); cylinder(h, .085, .12, rm, 'X', .01); q = ball(h + V((.055, 0, 0)), .074, lamp_m); q.scale = (.35, 1, 1)
        else:
          for zz, m, x0, x1, th in ((light, lamp_m, front - .34, front - .09, .013), (light - .035, lamp_m, front - .30, front - .10, .007)): line_on(tree, [(x0, zz + .03), (x1, zz)], s, m, th)
        if scoop:
            x0, x1, z0, z1 = scoop
            for k in range(9): line_on(tree, [(x0 + .02 * k, z0 + (z1 - z0) * k / 8), (x1, z0 + (z1 - z0) * k / 8)], s, b, .016)
        h = seen(tree, glass[-1][0] - .55, belt, s)
        if h: m = loft('mirror', [(-.07, .02, -.02, .02), (0, .09, -.06, .06), (.09, .07, -.05, .05), (.13, .01, -.01, .01)], p, 24, 16); m.location = (h.x, h.y + s * .13, h.z + .12); tube([(h.x, h.y - s * .02, h.z + .02), (h.x, h.y + s * .1, h.z + .1)], .012, b)
    back = body[0][0]; hits = []
    for k in range(41):
        y = -wide * .86 + 2 * wide * .86 * k / 40; h = tree.ray_cast(V((back - 2, y, tail_z)), V((1, 0, 0)))[0]
        if h: hits.append(h - V((.004, 0, 0)))
    if hits: tube(hits, .014, tail)
    ahead = body[-1][0]; hits = []
    for zz, th, span in ((.24, .035, .62), (.31, .03, .5)):
        way = [h + V((.002, 0, 0)) for h in (tree.ray_cast(V((ahead + 2, -span + 2 * span * k / 30, zz)), V((-1, 0, 0)))[0] for k in range(31)) if h]
        if len(way) > 1: tube(way, th, b)
    if wing:
        w = loft('wing', [(-.15, wide * .84, .02, .05), (0, wide * .84, -.02, .045), (.15, wide * .84, -.02, .0)], b, 48, 24, 14); w.location = (back + .3, 0, wing)
        for y in (-wide * .84, wide * .84): block((back + .3, y, wing), (.34, .02, .16), b, edge=.006)
        for y in (-.42, .42): block((back + .34, y, wing - .11), (.16, .025, .24), b, edge=.006)
    return tree

def dusk(low='#f3a878', mid='#7384b8', high='#1c305c', strength=1.15, ground=True, city=True, away=60, view=(-1, 1)):
    """Outside just after sunset, on wet stone with the lights of a city far behind. The view says which way the camera looks."""
    sky(low, mid, high, strength); R = random.Random(5)
    if ground:
        w = mat('wet', '#2a2f39', .22, noise=.25, nscale=.5, bump=.02); mesh('ground', [(-400, -400, 0), (400, -400, 0), (400, 400, 0), (-400, 400, 0)], [(0, 1, 2, 3)], w, False)
    if city:
        before = set(bpy.data.objects); moments.skyline(None, R, 0, 160, 330, 90, 0, True, (22, 84)); d = V((*view, 0)).normalized(); a = math.atan2(d.y, d.x) - math.pi / 2
        for o in set(bpy.data.objects) - before: o.rotation_euler = (0, 0, a); o.location = d * away

def car_room(at=(6.1, -5.8, 1.25), look=(-.05, 0, .62), lens=84, turn=0):
    dusk(away=640, view=(-6.1, 5.8)); lamp('AREA', (2, -7, 5), (0, 0, .4), 700, '#ffe9d2', 6, 3); lamp('AREA', (-3, 2, 5.5), (0, 0, .5), 500, '#cfe0ff', 7, 2); lamp('AREA', (8, -1.5, 2.2), (1.5, 0, .5), 170, '#ffd9b0', .8, 3)
    for o in bpy.data.objects:
        if o.type == 'LIGHT': o.visible_glossy = o.location.x > 0
    camera_at(at, look, lens, focus=(1, -1, .5), stop=1.2); bloom(.25)

@thing
def supercar():
    car_room()
    car([(-2.22, .80, .32, .82), (-2.05, .95, .20, .92), (-1.45, 1.00, .13, .97), (-.7, .95, .12, .86), (.1, .92, .12, .74), (.9, .96, .12, .79), (1.35, .99, .12, .83), (1.8, .94, .13, .68), (2.1, .80, .15, .47), (2.24, .60, .19, .34)],
        [(-1.75, .50, .72, .90), (-1.1, .68, .70, 1.03), (-.45, .71, .66, 1.14), (.15, .70, .62, 1.11), (.75, .66, .60, .90), (1.2, .55, .56, .68)], (-1.38, 1.32), .35, '#b3401a', '#8d939b', .93, 10, (-1.1, -.72, .42, .72), (-.35, .8), .66, .57, 1.06, (-1.2, .1), front=2.12, tail_z=.76)

@thing
def sports():
    car_room()
    car([(-2.05, .70, .34, .84), (-1.9, .86, .22, .92), (-1.4, .93, .17, .94), (-.6, .90, .16, .86), (.3, .88, .16, .83), (1.0, .92, .16, .84), (1.45, .92, .17, .81), (1.9, .80, .18, .64), (2.1, .57, .24, .48)],
        [(-1.55, .55, .80, .92), (-1.0, .68, .78, 1.14), (-.45, .72, .76, 1.25), (.05, .71, .74, 1.24), (.6, .67, .72, 1.02), (.95, .58, .70, .82)], (-1.28, 1.30), .335, '#1d5fae', '#c4c8cd', .88, 5, None, (-.5, .7), .76, .64, roof=(-1.0, .12), front=2.0, tail_z=.78)

@thing
def sedan():
    car_room(at=(6.9, -5.9, 1.5), look=(.16, 0, .72), lens=77)
    car([(-2.62, .74, .42, .98), (-2.45, .90, .28, 1.06), (-1.7, .96, .20, 1.06), (-.6, .95, .19, 1.02), (.6, .95, .19, 1.00), (1.5, .96, .20, 1.0), (2.1, .93, .22, .97), (2.45, .84, .25, .88), (2.58, .70, .32, .76)],
        [(-2.0, .62, .98, 1.10), (-1.35, .74, .96, 1.40), (-.5, .77, .94, 1.52), (.2, .76, .92, 1.50), (.85, .72, .90, 1.24), (1.25, .64, .88, 1.00)], (-1.62, 1.74), .37, '#1d3a5f', '#c9cdd3', .92, 16, None, (-.45, .6), .94, .80, roof=(-1.4, .28), front=2.55, tail_z=.92)

@thing
def classic():
    car_room(at=(5.9, -5.4, 1.35), look=(.05, 0, .62), lens=82)
    car([(-2.0, .40, .52, .74), (-1.85, .66, .36, .88), (-1.3, .86, .24, .98), (-.6, .84, .20, .88), (.1, .80, .19, .84), (.8, .84, .20, .88), (1.35, .88, .22, .90), (1.85, .74, .28, .78), (2.15, .46, .38, .64)],
        [(-1.35, .42, .84, .94), (-.95, .60, .82, 1.12), (-.45, .64, .80, 1.20), (-.05, .62, .78, 1.10), (.25, .54, .76, .90)], (-1.22, 1.32), .345, '#8c1220', '#d8dade', .85, 28, (.42, .74, .46, .62), (-.55, .2), .78, .70, roof=(-.95, -.12), front=2.05, tail_z=.72, old=True)

# ---- Boats -----------------------------------------------------------------------------------------------

def sea(size=260, waves=.5, seed=3, color='#08263a', view=(-1, 1), low='#ffb27a', mid='#7f8fc4', high='#20386c', strength=1.1):
    """Open water just after sunset with a dark coast far behind."""
    sky(low, mid, high, strength); w = mat('sea', color, .06, spec=.7)
    bpy.ops.mesh.primitive_plane_add(size=1, location=(0, 0, 0)); o = bpy.context.object; d = o.modifiers.new('sea', 'OCEAN'); d.geometry_mode = 'GENERATE'; d.repeat_x = d.repeat_y = 7; d.spatial_size = int(size / 5); d.size = 1; d.resolution = d.viewport_resolution = 12; d.wave_scale = waves; d.wind_velocity = 6; d.choppiness = 1; d.random_seed = seed; d.wave_scale_min = .01
    o.data.materials.append(w); dep = bpy.context.evaluated_depsgraph_get(); e = bpy.data.meshes.new_from_object(o.evaluated_get(dep)); o.modifiers.clear(); o.data = e; e.materials.clear(); e.materials.append(w)
    xs = [v.co.x for v in e.vertices]; ys = [v.co.y for v in e.vertices]; o.location = (-(min(xs) + max(xs)) / 2, -(min(ys) + max(ys)) / 2, 0)
    for q in e.polygons: q.use_smooth = True
    far = size * 14; mesh('far', [(-far, -far, -waves * .6), (far, -far, -waves * .6), (far, far, -waves * .6), (-far, far, -waves * .6)], [(0, 1, 2, 3)], mat('farsea', color, .16, noise=.1, nscale=.2, bump=.05), False)
    R = random.Random(seed); hill = mat('hill', '#1b2745', 1, spec=0); lamp_ = mat('hut', '#ffc070', .5, emit=6); d = V((*view, 0)).normalized(); side = V((-d.y, d.x, 0)); v, f = [], []; n = 160; hs = [R.uniform(0, 6.28) for _ in range(6)]
    for i in range(n + 1):
        u = (i / n - .5) * size * 9; h = size * (.10 + .05 * math.sin(i * .07 + hs[0]) + .03 * math.sin(i * .19 + hs[1]) + .012 * math.sin(i * .6 + hs[2]) + .006 * math.sin(i * 1.7 + hs[3])); p = d * size * 6 + side * u; v += [(p.x, p.y, -2), (p.x, p.y, max(h, 1))]
        for _ in range(3 if R.random() < .6 else 0): q = d * size * 5.95 + side * (u + R.uniform(-9, 9) * size / 100); block((q.x, q.y, h * R.uniform(.03, .45)), (size * .011,) * 3, lamp_, edge=0)
    for i in range(n): f.append((2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1))
    mesh('coast', v, f, hill, False)

def hull(L, beam, free, draft, m, bow_up=.45, rake=.14, fine=.45, full=.9, wood_=None, wall=.16, flare=.8, stripe=None):
    """A ship's hull with the stern at zero and the bow at the length. Gives a tree for laying things on it, and the ways along the edge."""
    N, K = 90, 26; verts, faces = [], []; half = beam / 2
    def b(t): return half * (full + (1 - full) * math.sin(min(t / .5, 1) * math.pi / 2)) * (1 if t < fine else max(1 - ((t - fine) / (1 - fine)) ** 2.3, .004))
    def top(t): return free * (1 + bow_up * t ** 2.2)
    def at(t, s):
        p = .28 + (flare - .28) * max(0, (t - .3) / .7) ** 1.3; zt = top(t); z = -draft * (1 - .8 * t ** 6) + (zt + draft * (1 - .8 * t ** 6)) * s; back = rake * L * (1 - s) ** 1.1 * max(0, (t - .45) / .55) ** 2
        return (t * L - back, b(t) * s ** p, z)
    for i in range(N + 1):
        t = 1 - (1 - i / N) ** 1.25; ring_ = [at(t, k / K) for k in range(K + 1)]; verts += [(x, -y, z) for x, y, z in reversed(ring_)] + [(x, y, z) for x, y, z in ring_[1:]]
    W = 2 * K + 1
    for i in range(N):
        for k in range(W - 1): faces.append((i * W + k, i * W + k + 1, (i + 1) * W + k + 1, (i + 1) * W + k))
    faces.append(tuple(range(W))); o = mesh('hull', verts, faces, m)
    if stripe:
        early = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get())
        for s in (-1, 1): patch(early, L * .002, L * .985, -draft * .55, free * .12, s, stripe, out=.006 * L / 14, round_=0, nx=220, nz=8)
    deck = []; edge = [[], []]; low = free * wall
    for i in range(N + 1):
        t = i / N; x, y, z = at(t, 1); y *= .985; deck += [(x, -y, z - low), (x, y, z - low)]; edge[0].append(V((x, -y, z))); edge[1].append(V((x, y, z)))
    mesh('deck', deck, [(2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1) for i in range(N)], wood_ or m, False); r = max(beam * .006, .02)
    for e in edge: tube(e, r, m)
    tube([edge[0][0], edge[1][0]], r, m)
    return BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get()), edge, lambda x: (b(x / L), top(x / L) - low)

def patch(tree, x0, x1, z0, z1, side, m, slant=0, out=.02, nx=24, nz=6, up=0, round_=.18):
    """A window or a stripe that lies on the side of something. Up is how much higher its front end sits."""
    v, f = [], []; ok = {}
    for i in range(nx + 1):
        for k in range(nz + 1):
            a, c = i / nx, k / nz; x = x0 + (x1 - x0) * a + slant * (c - .5); e = min(a, 1 - a) * (x1 - x0) / max(z1 - z0, 1e-6); squeeze = 1 - max(0, 1 - e / round_) ** 2 * .7 if round_ else 1
            z = (z0 + z1) / 2 + (c - .5) * (z1 - z0) * squeeze + up * a; h, nrm, *_ = tree.ray_cast(V((x, side * 60, z)), V((0, -side, 0)))
            if h: ok[i, k] = len(v); v.append(h + (nrm if nrm.y * side > 0 else -nrm) * out)
    for i in range(nx):
        for k in range(nz):
            q = [ok.get(p) for p in ((i, k), (i + 1, k), (i + 1, k + 1), (i, k + 1))]
            if None not in q: f.append(q)
    if f: mesh('patch', v, f, m)

def rail(points, h, m, every=1.6, bars=2, r=.02):
    for k in range(1, bars + 1): tube([p + V((0, 0, h * k / bars)) for p in points], r if k == bars else r * .55, m)
    run = 0; last = points[0]
    for p in points:
        run += (p - last).length; last = p
        if run >= every: run = 0; tube([p, p + V((0, 0, h))], r * .8, m)

def boat_mats():
    return dict(white=paint('gel', '#eef0f2', .18, 0, .6), glass=mat('darkglass', '#070c14', .03, spec=1), teak=wood_planks(), chrome=mat('chrome', '#d5d9de', .12, metal=1), navy=paint('navy', '#14233f', .16, 0), cushion=mat('cushion', '#e9e2d4', .8), dark=mat('dark', '#14171c', .4), warm=mat('warmglass', '#ffb868', .3, emit=2.4), under=mat('under', '#7c1f22', .5), pool=mat('pool', '#4fd6e8', .1, emit=1.6), spot=mat('spotglow', '#ffd9a0', .3, emit=14))

def wood_planks():
    m = mat('teak', '#a8774a', .5); t = m.node_tree; b = t.nodes['Principled BSDF']; c, w, r = (t.nodes.new('ShaderNode' + k) for k in ('TexCoord', 'TexWave', 'ValToRGB')); w.bands_direction = 'Y'; w.inputs['Scale'].default_value = 2.6; e = r.color_ramp.elements; e[0].position = .0; e[0].color = hexc('#3a2616'); e[1].position = .12; e[1].color = hexc('#b08252')
    t.links.new(c.outputs['Object'], w.inputs['Vector']); t.links.new(w.outputs['Fac'], r.inputs['Fac']); t.links.new(r.outputs['Color'], b.inputs['Base Color']); return m

def house(M, x0, x1, wide, z0, z1, front=.35, back=.0, glass=(.30, .78), nose=.55, warm=0, body='white', seed=1, box_=7):
    """One storey of a yacht: walls with a band of glass, leaning at the front."""
    n = x1 - x0; h = z1 - z0; rows = [(x0, wide * .96, z0, z1), (x0 + n * .02, wide, z0, z1), (x1 - front * 2.2, wide * .98, z0, z1), (x1 - front, wide * .88, z0, z1 - h * .02), (x1 - front * .3, wide * .74, z0, z0 + h * .55), (x1, wide * nose, z0, z0 + h * .1)]
    o = loft('house', rows, M[body], 72, 90, box_); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get()); R = random.Random(seed)
    a, c = z0 + h * glass[0], z0 + h * glass[1]
    for s in (-1, 1):
        patch(tree, x0 + n * .05, x1 - front * 1.1, a, c, s, M['glass'], out=.03 * h / 2.4, nx=60, slant=-h * .2)
        if warm:
            x = x0 + n * .07
            while x < x1 - front * 1.6 - warm:
                if R.random() < .55: patch(tree, x, x + warm * .8, a + h * .05, c - h * .04, s, M['warm'], out=.045 * h / 2.4, nx=4, round_=0)
                x += warm
    # The windscreen
    v, f = [], []
    for i in range(41):
        y = (i / 40 - .5) * 2 * wide * .8
        for k in range(9):
            z = a + (c - a) * k / 8; hit, nrm, *_ = tree.ray_cast(V((x1 + 30, y, z)), V((-1, 0, 0))); v.append(hit + V((.04 * h / 2.4, 0, 0)) if hit else V((x1 - front, y, z)))
    for i in range(40):
        for k in range(8): f.append((i * 9 + k, (i + 1) * 9 + k, (i + 1) * 9 + k + 1, i * 9 + k + 1))
    mesh('windscreen', v, f, M['glass']); return tree

def slab(M, x0, x1, wide, z, thick, nose=.5, tail=.9, m='white'):
    return loft('slab', [(x0, wide * tail, z, z + thick), (x0 + (x1 - x0) * .05, wide, z, z + thick), (x0 + (x1 - x0) * .7, wide, z, z + thick), (x0 + (x1 - x0) * .92, wide * (nose + 1) / 2, z, z + thick), (x1, wide * nose, z, z + thick)], M[m], 64, 60, 12)

def look_at_boat(L, high, side=1, lens=62, dist=1.75, eye=.10, up=.0, turn=38):
    a = math.radians(turn); at = V((L * .5 + math.sin(a) * L * dist, -side * math.cos(a) * L * dist, L * eye)); look = V((L * .5, 0, high)); camera_at(at, look, lens); return at

def person(at, m, skin, h=1.75):
    x, y, z = at; turned((x, y, z), [(.0, 0), (.13, .0), (.15, h * .45), (.2, h * .62), (.2, h * .78), (.07, h * .84), (.0, h * .84)], m, 20); bpy.ops.mesh.primitive_uv_sphere_add(radius=.11, location=(x, y, z + h * .93)); bpy.context.object.data.materials.append(skin)

@thing
def dayboat():
    sea(60, .22, 4, view=(-.7, .8)); M = boat_mats(); red = paint('hullpaint', '#12507c', .15, 0); L = 8.2
    tree, edge, at = hull(L, 2.6, .95, .4, red, .32, .16, .42, .94, M['teak'], .30, .75, M['white'])
    for s in (-1, 1): patch(tree, .15, L * .96, .70, .76, s, M['white'], up=.18, round_=0, nx=70)
    # A console with a windscreen, seats, and two engines
    d = .67; block((3.6, 0, d + .45), (.9, 1.0, .95), M['white'], edge=.1); loft('screen', [(-.02, .42, 0, .5), (.12, .44, 0, .46), (.35, .40, 0, .1), (.4, .36, 0, .03)], M['glass'], 40, 20, 5).location = (3.75, 0, d + .9)
    for y in (-.35, .35): block((2.55, y, d + .35), (.55, .55, .7), M['white'], edge=.08); block((2.55, y, d + .75), (.5, .52, .14), M['cushion'], edge=.05); block((2.32, y, d + 1.05), (.12, .52, .5), M['cushion'], edge=.05)
    block((.75, 0, d + .25), (.6, 1.9, .45), M['white'], edge=.08); block((.75, 0, d + .52), (.55, 1.85, .12), M['cushion'], edge=.05); block((6.0, 0, d + .3), (1.6, 1.1, .3), M['cushion'], edge=.12)
    for y in (-.42, .42):
        for x in (2.3, 4.3): tube([V((x, y * 1.6, d + .1)), V((x - .1, y * 1.5, d + 2.05))], .035, M['chrome'])
        o = loft('engine', [(-.55, .12, .5, .95), (-.4, .2, .45, 1.15), (-.1, .22, .45, 1.2), (.12, .16, .5, 1.05)], M['dark'], 40, 24, 4); o.location = (-.25, y, .2); block((-.55, y, .2), (.3, .1, .9), M['dark'], edge=.03)
    block((3.2, 0, d + 2.1), (2.6, 1.75, .07), M['white'], edge=.03); rail(edge[0][50:] + edge[1][:49:-1], .28, M['chrome'], .9, 1, .018)
    lamp('SUN', (0, 0, 4), (2.5, 10, 0), 3.0, '#ffd2ac'); look_at_boat(L, .8, lens=78, eye=.18); bloom(.2)

@thing
def cruiser():
    sea(90, .3, 6, view=(-.7, .8)); M = boat_mats(); L = 14
    tree, edge, at = hull(L, 4.2, 1.55, .7, M['white'], .30, .17, .42, .95, M['teak'], .10, .7, M['navy'])
    for s in (-1, 1): patch(tree, 5.2, 11.2, .92, 1.34, s, M['glass'], up=.22, slant=.5, nx=50); patch(tree, .2, L * .95, .42, .50, s, M['navy'], round_=0, up=.1, nx=80)
    z = 1.42; loft('fore', [(4.5, 1.65, z, z + .55), (7, 1.7, z, z + .62), (9.5, 1.3, z, z + .5), (11.6, .7, z, z + .22), (12.2, .3, z, z + .05)], M['white'], 64, 60, 4)
    loft('cabin', [(2.6, 1.5, z + .3, z + 1.85), (3.6, 1.6, z + .3, z + 1.95), (5.6, 1.55, z + .3, z + 1.75), (7.2, 1.35, z + .3, z + 1.05), (8.2, 1.1, z + .3, z + .6)], M['glass'], 64, 60, 4.5)
    loft('hardtop', [(1.5, 1.45, z + 1.78, z + 1.92), (2.4, 1.62, z + 1.78, z + 2.0), (4.5, 1.6, z + 1.72, z + 1.98), (5.9, 1.4, z + 1.52, z + 1.72)], M['white'], 64, 50, 6)
    for s in (-1, 1): tube([V((1.7, s * 1.35, z + .1)), V((2.6, s * 1.42, z + 1.85))], .07, M['white']); tube([V((8.3, s * 1.05, z + .5)), V((5.8, s * 1.42, z + 1.68))], .05, M['white']); tube([V((4.2, s * 1.62, z + .4)), V((3.6, s * 1.6, z + 1.85))], .05, M['white'])
    block((1.2, 0, z + .3), (.9, 2.9, .5), M['white'], edge=.1); block((1.2, 0, z + .6), (.8, 2.8, .16), M['cushion'], edge=.07); block((10.0, 0, z + .5), (1.7, 1.3, .14), M['cushion'], edge=.06); block((-.5, 0, .45), (1.2, 3.5, .12), M['teak'], edge=.03)
    rail(edge[0][48:] + edge[1][:47:-1], .55, M['chrome'], 1.1, 2, .02); tube([V((2.6, 0, z + 1.95)), V((2.2, 0, z + 3.1))], .03, M['white']); lamp('SUN', (0, 0, 4), (2.5, 10, 0), 3.0, '#ffd2ac'); look_at_boat(L, 1.3, lens=76, eye=.16); bloom(.2)

@thing
def sailing():
    sea(110, .55, 8, view=(-.4, .9)); M = boat_mats(); L = 20; before = set(bpy.data.objects); sail = mat('sail', '#f4efe4', .85); s_ = sail.node_tree.nodes['Principled BSDF']; s_.inputs['Transmission Weight'].default_value = .0; s_.inputs['Subsurface Weight'].default_value = .25
    tree, edge, at = hull(L, 5.0, 1.45, .9, M['navy'], .22, .10, .38, .72, M['teak'], .08, .62, M['white'])
    for s in (-1, 1): patch(tree, .3, L * .97, 1.16, 1.22, s, M['chrome'], round_=0, up=.24, nx=80)
    z = 1.38; loft('coach', [(5.2, 1.3, z, z + .55), (6.2, 1.45, z, z + .62), (10, 1.3, z, z + .5), (13.5, .7, z, z + .2), (14.2, .4, z, z + .05)], M['white'], 64, 60, 4); loft('coachglass', [(6, 1.47, z + .2, z + .43), (8, 1.46, z + .2, z + .43), (10.4, 1.27, z + .18, z + .36), (11.5, 1.1, z + .18, z + .26)], M['glass'], 48, 40, 5)
    mx, mh = 11.6, 24.5; tube([V((mx, 0, z)), V((mx - .5, 0, z + mh))], .11, M['chrome']); tube([V((mx, 0, z + 1.7)), V((3.4, 1.6, z + 1.8))], .12, M['chrome'])
    def cloth(a, b, c, belly, roach=0):
        """A sail between its front foot, its back foot and its head."""
        n, k = 30, 40; v, f = [], []
        for j in range(k + 1):
            t = j / k; p, q = a.lerp(c, t), b.lerp(c, t); q = q + V((-roach * math.sin(math.pi * t), 0, 0))
            for i in range(n + 1): u = i / n; w = p.lerp(q, u); v.append(w + V((0, belly * math.sin(math.pi * u ** .75) * (1 - t) ** .6 * (.35 + .65 * min(1, t * 5)), 0)))
        for j in range(k):
            for i in range(n): f.append((j * (n + 1) + i, j * (n + 1) + i + 1, (j + 1) * (n + 1) + i + 1, (j + 1) * (n + 1) + i))
        mesh('sail', v, f, sail); line = mat('seam', '#cfc8ba', .8)
        for t in (.2, .4, .6, .8): row = v[int(t * k) * (n + 1):int(t * k) * (n + 1) + n + 1]; tube(row, .012, line)
    cloth(V((mx - .1, 0, z + 1.9)), V((3.5, 1.6, z + 2.0)), V((mx - .55, 0, z + mh - .2)), 1.0, 1.1); cloth(V((L * .97, 0, z + .8)), V((9.6, 2.3, z + 1.3)), V((mx - .3, 0, z + mh * .88)), 1.5)
    for p in (V((L * .985, 0, z + .5)), V((.3, 0, z)), V((mx - .3, -2.3, z)), V((mx - .3, 2.3, z))): tube([p, V((mx - .5, 0, z + mh))], .015, M['chrome'])
    rail(edge[0][4:88], .6, M['chrome'], 1.8, 2, .014); rail(edge[1][4:88], .6, M['chrome'], 1.8, 2, .014); ring((2.2, 0, z + .9), .55, .025, M['chrome'], 'X')
    pants = mat('navywear', '#20304c', .8); skin = mat('skin', '#b98562', .6); person((2.0, .7, z - .1), pants, skin); person((4.3, -.9, z - .1), mat('whitewear', '#d9d6cf', .8), skin)
    group = bpy.data.objects.new('boat', None); bpy.context.scene.collection.objects.link(group)
    for o in set(bpy.data.objects) - before - {group}: o.parent = group
    group.rotation_euler = (math.radians(-9), 0, 0); lamp('SUN', (0, 0, 9), (3, 8, -5), 3.2, '#ffc08a'); a = V((L * .5 + 21, -34, 3.2)); camera_at(a, (L * .47, 0, 11.4), 46); bloom(.2)

def yacht(L, beam, free, storeys, hullpaint='white', warm=1.6, extras=()):
    """A motor yacht: a list of storeys, each with where it starts and ends as parts of the length, its width, and how far its roof reaches back."""
    M = boat_mats(); tree, edge, at = hull(L, beam, free, free * .5, M[hullpaint], .30, .10, .5, .93, M['teak'], .12, .8, M['under']); h = 2.7; z = free * .90
    for s in (-1, 1):
        x = L * .14
        while x < L * .78:
            n = warm * 1.5; patch(tree, x, x + n, free * .52, free * .72, s, M['glass'], nx=8, up=free * .02 * x / L, out=.03, round_=.4); x += n * 1.5
        patch(tree, L * .01, L * .965, free * .885, free * .925, s, M['chrome' if hullpaint == 'white' else 'white'], round_=0, up=free * .22, nx=90)
    for k, (a, b, w, tail, lean) in enumerate(storeys):
        half = beam / 2 * w; house(M, L * a, L * b, half, z, z + h, lean, warm=warm, seed=k + 3); slab(M, L * tail, L * b - lean * 1.2, half * 1.07, z + h, .28)
        n = [V((L * tail + .3, -half * .95, z + h + .28)), V((L * a, -half * 1.0, z + h + .28))]; m = [V((p.x, -p.y, p.z)) for p in n]
        back = [n[0].lerp(m[0], i / 8) for i in range(9)]; rail([n[1].lerp(n[0], i / 12) for i in range(13)] + back + [m[0].lerp(m[1], i / 12) for i in range(13)], 1.0, M['chrome'], 1.8, 3, .022)
        for y in (-half * .85, half * .85): tube([V((L * tail + 1.2, y, z)), V((L * tail + 1.2, y, z + h))], .07, M['white'])
        for i in range(3): block((L * (tail + (a - tail) * (i + .6) / 3.2), 0, z + .3), (1.3, half * 1.1, .45), M['cushion'], edge=.12)
        for i in range(5): block((L * tail + (L * a - L * tail) * (i + .5) / 5, 0, z + h - .02), (.12, half * 1.5, .03), M['spot'], edge=0)
        z += h + .28
    top_x = L * (storeys[-1][0] + storeys[-1][1]) / 2; turned((top_x, 0, z), [(.0, 0), (.9, 0), (.55, 1.6), (.35, 2.6), (0, 2.6)], M['white'], 32); block((top_x, 0, z + 2.0), (.5, beam * .4, .18), M['white'], edge=.05)
    for y in (-beam * .16, beam * .16): bpy.ops.mesh.primitive_uv_sphere_add(radius=beam * .055, location=(top_x, y, z + 2.1 + beam * .05), segments=48, ring_count=24); o = bpy.context.object; o.data.materials.append(M['white']); [setattr(q, 'use_smooth', True) for q in o.data.polygons]
    tube([V((top_x, 0, z + 2.5)), V((top_x - .3, 0, z + 6))], .06, M['white']); rail(edge[0][52:] + edge[1][:51:-1], .9, M['chrome'], 1.8, 3, .022)
    block((-L * .02, 0, free * .22), (L * .05, beam * .82, .2), M['teak'], edge=.04); return M, z, at

@thing
def motoryacht():
    sea(160, .35, 9, view=(-.7, .8)); L = 31; M, z, at = yacht(L, 6.8, 2.5, [(.20, .66, .82, .04, 2.6), (.30, .58, .66, .14, 2.4)], warm=1.3)
    lamp('SUN', (0, 0, 4), (2.5, 10, 0), 3.0, '#ffd2ac'); look_at_boat(L, 3.4, lens=82, eye=.16); bloom(.25)

@thing
def superyacht():
    sea(300, .5, 10, view=(-.7, .8)); L = 66; M, z, at = yacht(L, 11.5, 4.0, [(.16, .70, .88, .04, 4), (.22, .62, .80, .08, 3.6), (.30, .55, .66, .16, 3.2)], 'navy', 1.7)
    lamp('SUN', (0, 0, 4), (2.5, 10, 0), 3.0, '#ffd2ac'); look_at_boat(L, 6, lens=84, eye=.15); bloom(.25)

@thing
def megayacht():
    sea(520, .6, 11, view=(-.7, .8)); L = 124; M, z, at = yacht(L, 18.5, 6.2, [(.13, .74, .92, .03, 6), (.18, .68, .86, .06, 5.5), (.24, .62, .78, .11, 5), (.30, .55, .66, .17, 4.4), (.36, .48, .5, .26, 3.6)], 'white', 2.0)
    half, deck = at(L * .86); cylinder((L * .845, 0, deck + 1.6), 7.2, .35, M['dark'], 'Z', .1); ring((L * .845, 0, deck + 1.79), 5.2, .12, M['white'], squash=.2); cylinder((L * .845, 0, deck + .6), 3, 2, M['white'])
    block((L * .075, 0, 6.2 * .9 + .1), (7, 5.6, .3), M['white'], edge=.1); block((L * .075, 0, 6.2 * .9 + .22), (6.2, 4.8, .12), M['pool'], edge=.02)
    lamp('SUN', (0, 0, 4), (2.5, 10, 0), 3.0, '#ffd2ac'); look_at_boat(L, 9, lens=86, eye=.15); bloom(.25)

# ---- Aircraft --------------------------------------------------------------------------------------------

def apron(view, away=900):
    dusk('#ffb585', '#8791c0', '#24407a', 1.2, True, True, away, view); v = V((*view, 0)).normalized(); side = V((-v.y, v.x, 0)); blue = mat('taxi', '#4a7bff', .4, emit=25); white = mat('edge', '#fff0cc', .4, emit=22)
    for i in range(-14, 15): p = v * 70 + side * i * 9; block((p.x, p.y, .15), (.28, .28, .3), blue, edge=0); p = v * 120 + side * i * 14; block((p.x, p.y, .2), (.35, .35, .4), white, edge=0)

def foil(name, root, tip, chord0, chord1, sweep, m, thick=.12, n=40, spans=24, curl=0):
    """A wing from its root to its tip. The sweep is how far back the tip's front edge lies."""
    v, f = [], []; root, tip = V(root), V(tip)
    out = (tip - root).normalized(); up = V((1, 0, 0)).cross(out).normalized(); up = up if up.z > 0 or abs(up.z) < 1e-6 else -up
    for j in range(spans + 1):
        t = j / spans; c = chord0 + (chord1 - chord0) * t; p = root.lerp(tip, t) + V((-sweep * t, 0, 0)) + up * curl * max(0, (t - .85) / .15) ** 2
        for i in range(n):
            a = 2 * math.pi * i / n; x = .5 + .5 * math.cos(a); y = thick * 2.6 * (.2969 * math.sqrt(x) - .126 * x - .3516 * x * x + .2843 * x**3 - .1015 * x**4) * (1 if a < math.pi else -.7); v.append(p + V((-c * x, 0, 0)) + up * y * c)
    for j in range(spans):
        for i in range(n): f.append((j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i))
    f.append(tuple(range(spans * n, spans * n + n))); return mesh(name, v, f, m)

def nacelle(at, L, r, M):
    x, y, z = at; o = turned((x, y, z), [(r * .1, -L * .55), (r * .5, -L * .5), (r * .72, -L * .34), (r * .98, -L * .05), (r, L * .25), (r * .96, L * .42), (r * .86, L * .5), (r * .8, L * .47), (r * .78, L * .3)], M['white']); o.rotation_euler = (0, math.pi / 2, 0)
    o = turned((x, y, z), [(r * .97, L * .40), (r * .945, L * .455), (r * .865, L * .508), (r * .795, L * .47)], M['chrome']); o.rotation_euler = (0, math.pi / 2, 0); cylinder((x + L * .28, y, z), r * .79, .02, M['dark'], 'X')
    for i in range(22): a = 2 * math.pi * i / 22; tube([V((x + L * .3, y + math.cos(a) * r * .2, z + math.sin(a) * r * .2)), V((x + L * .29, y + math.cos(a + .3) * r * .76, z + math.sin(a + .3) * r * .76))], r * .035, M['chrome'])
    o = turned((x, y, z), [(r * .24, L * .29), (r * .16, L * .36), (0, L * .41)], M['dark']); o.rotation_euler = (0, math.pi / 2, 0)

def gear(x, y, r, h, M, two=True):
    tube([V((x, y, r)), V((x, y, h))], r * .22, M['chrome'])
    for s in (-1, 1) if two else (0,): cylinder((x, y + s * r * .5, r), r, r * .55, M['dark'], 'Y', r * .12); cylinder((x, y + s * r * .5, r), r * .5, r * .58, M['chrome'], 'Y')

def jet(L, r, wingspan, windows, engines, stripe, high_tail=True, door=None, window=(.34, .30), wing_at=.47, chord=.24, z=None):
    """A jet with its nose at the length and its tail at zero."""
    M = boat_mats(); z = z or r * 2.05; line = paint('stripe', stripe, .2, .2); shine = mat('cabinlight', '#e8893a', .4, emit=1.1); M['white'].node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = hexc('#d3d6dc')
    nose = [(0, .06, .62, .86), (.06, .22, .42, .95), (.16, .55, .02, 1.0), (.28, .9, -.55, 1.0), (.38, 1, -.92, 1.0), (.5, 1, -1, 1), (.80, 1, -1, 1), (.88, .94, -.96, .92), (.93, .8, -.88, .66), (.97, .52, -.70, .22), (.99, .28, -.52, -.08), (1, .04, -.36, -.28)]
    o = loft('body', [(x * L, w * r, z + a * r, z + b * r) for x, w, a, b in nose], M['white'], 72, 130, 2.05); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get())
    n = windows; x0, x1 = L * .36, L * .82
    for s in (-1, 1):
        for i in range(n): x = x0 + (x1 - x0) * i / (n - 1); a, b = window[0] / 2, window[1] * 1.35; patch(tree, x - a, x + a, z + r * .22, z + r * .22 + b, s, M['glass'], out=.012, nx=10, nz=8, round_=.45); i % 5 != 2 and patch(tree, x - a * .72, x + a * .72, z + r * .22 + b * .14, z + r * .22 + b * .86, s, shine, out=.02, nx=10, nz=8, round_=.45)
        patch(tree, L * .05, L * .965, z - r * .20, z - r * .10, s, line, out=.008, nx=120, nz=2, round_=0, up=-r * .0); patch(tree, L * .10, L * .955, z - r * .30, z - r * .27, s, line, out=.008, nx=120, nz=1, round_=0)
        patch(tree, L * .905, L * .947, z + r * .22, z + r * .56, s, M['glass'], out=.012, nx=12, nz=8, slant=-L * .012, round_=.3)
        half = wingspan / 2; low = z - r * .72; foil('wing', (L * (wing_at + chord * .5), s * r * .6, low), (L * (wing_at + chord * .5), s * half, low + half * .10), L * chord, L * chord * .26, L * .17, M['white'], .12, curl=half * .075)
        if high_tail: foil('tail', (L * .115, s * .05, z + r * 2.75), (L * .115, s * half * .36, z + r * 2.85), L * .085, L * .04, L * .05, M['white'], .09)
        else: foil('tail', (L * .13, s * r * .3, z + r * .45), (L * .13, s * half * .38, z + r * .75), L * .10, L * .04, L * .07, M['white'], .09)
        if door: patch(tree, door - .42, door + .42, z - r * .62, z + r * .72, -1, M['dark'], out=.016, nx=10, nz=12, round_=.12)
        for (ex, ey, ez, el, er, hang) in engines:
            nacelle((L * ex, s * ey, z + ez), el, er, M)
            if hang: block((L * ex - el * .1, s * ey, z + ez + er * 1.25), (el * .6, er * .16, er * .9), M['white'], edge=er * .05)
            else: block((L * ex - el * .05, s * (ey - er) * .9, z + ez), (el * .5, abs(ey - er) * .9, er * .2), M['white'], edge=er * .05)
        gear(L * .44, s * r * 1.25, r * .36, low, M)
    v = [];
    for y in range(-8, 9):
        for k in range(5): hit = tree.ray_cast(V((L * 2, y / 8 * r * .60, z + r * (.26 + .075 * k))), V((-1, 0, 0)))[0]; v.append(hit + V((.015, 0, .012)) if hit else V((L * .9, 0, z)))
    mesh('screen', v, [(i * 5 + k, (i + 1) * 5 + k, (i + 1) * 5 + k + 1, i * 5 + k + 1) for i in range(16) for k in range(4) if i != 8], M['glass'])
    foil('fin', (L * .20, 0, z + r * .7), (L * .20, 0, z + r * (2.85 if high_tail else 3.4)), L * (.19 if high_tail else .17), L * (.10 if high_tail else .07), L * (.08 if high_tail else .12), line, .10); gear(L * .88, 0, r * .28, z - r * .8, M); block((L * .845, -r * 1.02, z + r * .02), (.02, .02, .02), M['dark'], edge=0); return M, z

def stairs(x, side, z, M, wide=.8):
    n = max(4, int(z / .24)); carpet = mat('carpet', '#7a1420', .9)
    for i in range(n): block((x, side * (1.0 + (n - i) * .25), z * (i + .5) / n), (wide, .28, .06), M['white'], edge=.01)
    for dx in (-wide / 2, wide / 2): tube([V((x + dx, side * (1.0 + n * .25), .9)), V((x + dx, side * 1.05, z + .9))], .02, M['chrome'])
    block((x, side * (1.0 + n * .25 + 3), .015), (1.5, 6, .02), carpet, edge=0)

def jet_view(L, high, lens, turn=40, dist=1.7, eye=.07, x=.48):
    a = math.radians(turn); at = V((L * x + math.sin(a) * L * dist, -math.cos(a) * L * dist, L * eye)); camera_at(at, (L * x, 0, high), lens); lamp('SUN', (0, 0, 5), (2.5, 10, 0), 1.6, '#ffd2ac'); lamp('AREA', (L * .5, -L * .5, L * .9), (L * .5, 0, 0), L * L * 12, '#ffe6cf', L * .9, L * .4); bloom(.25)

VIEW = (-math.sin(math.radians(40)), math.cos(math.radians(40)))
@thing
def lightjet():
    apron(VIEW); M, z = jet(12.6, .82, 13.4, 5, [(.26, 1.28, .42, 2.3, .42, False)], '#1f4f8f', door=12.6 * .865); stairs(12.6 * .865, -1, z - .5, M, .6); jet_view(12.6, 1.75, 74)

@thing
def longjet():
    apron(VIEW); M, z = jet(29.5, 1.32, 29.0, 12, [(.25, 2.15, .55, 5.0, .86, False)], '#8a6a2c', window=(.52, .30), door=29.5 * .865); stairs(29.5 * .865, -1, z - .8, M); jet_view(29.5, 3.6, 78)

@thing
def airliner():
    apron(VIEW); M, z = jet(56, 2.85, 58, 34, [(.60, 9.2, -3.1, 6.6, 1.65, True)], '#14233f', high_tail=False, window=(.46, .40), wing_at=.50, chord=.20, z=6.0); jet_view(56, 7.5, 80, eye=.06)

@thing
def helicopter():
    apron(VIEW); M = boat_mats(); body = paint('body', '#1b2c4a', .16, .3); z = 1.75
    o = loft('cabin', [(3.0, .30, z + .45, z + .95), (3.8, .62, z - .1, z + 1.05), (4.8, .98, z - .72, z + 1.05), (6.0, 1.08, z - .82, z + 1.02), (7.4, 1.05, z - .80, z + .90), (8.4, .86, z - .72, z + .48), (9.2, .52, z - .58, z - .02), (9.6, .16, z - .42, z - .22)], body, 72, 110, 2.7); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get())
    loft('boom', [(-2.6, .10, z + .72, z + .92), (0, .17, z + .55, z + .95), (3.4, .36, z + .35, z + 1.0)], body, 48, 40, 2.3)
    loft('top', [(3.0, .25, z + .9, z + 1.15), (4.0, .52, z + .8, z + 1.5), (5.6, .58, z + .8, z + 1.52), (6.9, .40, z + .75, z + 1.2)], body, 48, 60, 3)
    for s in (-1, 1):
        for a, b in ((4.35, 5.35), (5.55, 6.55)): patch(tree, a, b, z - .02, z + .62, s, M['glass'], out=.012, nx=24, nz=12, round_=.28)
        patch(tree, 6.75, 8.35, z - .12, z + .50, s, M['glass'], out=.012, nx=30, nz=12, slant=-.55, round_=.3); patch(tree, 3.6, 9.1, z - .30, z - .22, s, M['chrome'], out=.008, nx=80, nz=2, round_=0)
        tube([V((3.6, s * 1.15, .14)), V((7.6, s * 1.15, .14)), V((8.1, s * 1.15, .22)), V((8.4, s * 1.15, .42))], .05, M['chrome'])
        for x in (4.6, 6.9): tube([V((x, s * 1.15, .14)), V((x, s * .95, .62)), V((x, s * .5, z - .72))], .045, M['chrome'])
        foil('stab', (-.7, s * .1, z + .72), (-.7, s * 1.35, z + .72), .55, .42, .1, body, .12)
    v = []
    for y in range(-14, 15):
        for k in range(13): hit = tree.ray_cast(V((20, y / 14 * .74, z + (-.06 + .058 * k))), V((-1, 0, 0)))[0]; v.append(hit + V((.014, 0, .01)) if hit else V((8, 0, z)))
    mesh('screen', v, [(i * 13 + k, (i + 1) * 13 + k, (i + 1) * 13 + k + 1, i * 13 + k + 1) for i in range(28) for k in range(12) if i not in (13, 14)], M['glass'])
    foil('fin', (-1.7, 0, z + .8), (-2.4, 0, z + 2.2), 1.0, .6, .3, body, .12); foil('fin2', (-2.0, 0, z + .8), (-2.3, 0, z - .1), .7, .4, .2, body, .12); cylinder((-2.75, -.2, z + 1.55), .09, .3, M['chrome'], 'Y')
    for i in range(5): a = 2 * math.pi * i / 5 + .3; tube([V((-2.75, -.33, z + 1.55)), V((-2.75 + math.cos(a) * .95, -.33, z + 1.55 + math.sin(a) * .95))], .045, M['dark'])
    cylinder((5.2, 0, z + 1.7), .11, .6, M['chrome']); cylinder((5.2, 0, z + 1.98), .26, .16, M['dark'], 'Z', .04)
    for i in range(4): a = math.pi / 2 * i + .5; tube_ = [V((5.2 + math.cos(a) * q, math.sin(a) * q, z + 2.0 + .10 * math.sin(q / 5.4 * math.pi) - .05 * q / 5.4)) for q in [k * .54 for k in range(11)]]; ribbon = []; n = V((-math.sin(a), math.cos(a), 0)) * .16
    for i in range(4):
        a = math.pi / 2 * i + .5; n = V((-math.sin(a), math.cos(a), 0)) * .17; r_ = [V((5.2 + math.cos(a) * q, math.sin(a) * q, z + 2.02 + .12 * math.sin(q / 5.6 * math.pi) - .03 * q)) for q in [k * .56 for k in range(11)]]; v = [w for p in r_ for w in (p - n, p + n)]; o = mesh('blade', v, [(2 * k, 2 * k + 1, 2 * k + 3, 2 * k + 2) for k in range(10)], M['dark']); d = o.modifiers.new('t', 'SOLIDIFY'); d.thickness = .05
    cylinder((3.8, 0, .01), 9, .012, mat('pad', '#343a46', .5), 'Z'); jet_view(9.6, 1.95, 62, x=.42, dist=2.2, eye=.12)

# ---- Watches and jewelry (one unit is a centimeter) ----------------------------------------------------------

def table(top='#101c30', rough=.35, kind='stone', warm=1.0):
    """A dark table at night: soft lights above, blurred city lights behind."""
    sky('#6d5a63', '#27365c', '#0b1530', .5); R = random.Random(9)
    m = mat('tabletop', top, rough, noise=.35, nscale=.35, bump=.02) if kind == 'stone' else mat('velvet', top, .95, noise=.12, nscale=9, bump=.12)
    if kind == 'velvet': m.node_tree.nodes['Principled BSDF'].inputs['Sheen Weight'].default_value = .25
    mesh('top', [(-60, -60, 0), (60, -60, 0), (60, 26, 0), (-60, 26, 0)], [(0, 1, 2, 3)], m, False)
    for i in range(130):
        c = R.choice(('#ffb060', '#ffd29a', '#9fc0ff', '#ff8f4a')); g = mat('spark' + c, c, .5, emit=7); x, z = R.uniform(-60, 60), R.uniform(-28, 24); block((x, 95, z), (R.uniform(.5, 1.1),) * 3, g, edge=0)
    lamp('AREA', (-6, 3, 13), (0, 0, 0), 900 * warm, '#fff1df', 9, 5); lamp('AREA', (9, -5, 9), (0, 0, 0), 420, '#cfe0ff', 4, 7); lamp('AREA', (0, 12, 5), (0, 0, 1), 380, '#ffd9b0', 10, 1.5)

def grouped(made, turn=(0, 0, 0), at=(0, 0, 0)):
    g = bpy.data.objects.new('group', None); bpy.context.scene.collection.objects.link(g)
    for o in made:
        if o.parent is None: o.parent = g
    g.rotation_euler = turn; g.location = at; return g

def hand(length, width, z, angle, m, tail=.25):
    a = math.pi / 2 - angle; d, n = V((math.cos(a), math.sin(a), 0)), V((-math.sin(a), math.cos(a), 0)); up = V((0, 0, .035)); base = V((0, 0, z))
    v = [base - d * tail, base + n * width, base + d * length, base - n * width]; mesh('hand', v + [p + up for p in (base - d * tail, base, base + d * length)], [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 5, 6), (3, 0, 4, 5)], m, False)

def watch(metal, dial, marks, strap, bezel=None, subs=(), R=2.0, gems=False, ticks='bar', rays=False):
    before = set(bpy.data.objects); me = mat('metal', metal, .16, metal=1); brushed = mat('brushed', metal, .34, metal=1); face = mat('dial', dial, .28, metal=.55 if rays else 0); mark = mat('marks', marks, .18, metal=1); lume = mat('lume', '#f4f1e2', .5); z = .55
    turned((0, 0, z), [(0, -.45), (R * .92, -.45), (R * 1.02, -.3), (R * 1.04, 0), (R * 1.02, .22), (R * .97, .30)], brushed)
    if bezel: turned((0, 0, z), [(R * 1.03, .22), (R * 1.03, .34), (R * 1.0, .42)], me); turned((0, 0, z), [(R * 1.0, .42), (R * .84, .47)], mat('bezel', bezel, .12)); turned((0, 0, z), [(R * .84, .47), (R * .82, .46), (R * .81, .3)], me)
    else: turned((0, 0, z), [(R * .97, .30), (R * .95, .40), (R * .90, .44), (R * .86, .42), (R * .84, .3)], me)
    top = z + .30; cylinder((0, 0, top - .02), R * .845, .04, face); inner = R * .80
    if bezel:
        for i in range(60): a = math.pi / 30 * i; r0 = R * (.90 if i % 5 else .875); tube([V((math.cos(a) * r0, math.sin(a) * r0, z + .462)), V((math.cos(a) * R * .965, math.sin(a) * R * .965, z + .438))], .012 if i % 5 else .03, lume)
        for i in range(120): a = math.pi / 60 * i; tube([V((math.cos(a) * R * 1.03, math.sin(a) * R * 1.03, z + .24)), V((math.cos(a) * R * 1.03, math.sin(a) * R * 1.03, z + .36))], .022, me)
    for i in range(60):
        a = math.pi / 30 * i; tube([V((math.cos(a) * inner * .96, math.sin(a) * inner * .96, top + .004)), V((math.cos(a) * inner, math.sin(a) * inner, top + .004))], .007, mark)
        if i % 5 == 0:
            w, n = (.10, .30) if i % 15 == 0 else (.065, .26)
            if any((V((math.cos(a), math.sin(a), 0)) * inner * .8 - V((sx, sy, 0))).length < sr * 1.0 for sx, sy, sr in subs): n = .10
            r0 = inner * .92 - n / 2 * R / 2
            if ticks == 'dot' and i % 15: cylinder((math.cos(a) * r0, math.sin(a) * r0, top + .02), .115, .05, mark); cylinder((math.cos(a) * r0, math.sin(a) * r0, top + .04), .09, .03, lume)
            else:
                block((math.cos(a) * r0, math.sin(a) * r0, top + .025), (n * R / 2, w, .05), mark, a, .012)
                if ticks == 'dot': block((math.cos(a) * r0, math.sin(a) * r0, top + .045), (n * R / 2 * .8, w * .62, .03), lume, a, .005)
    for k, (sx, sy, sr) in enumerate(subs):
        cylinder((sx, sy, top + .004), sr, .012, mat('sub', '#0e141f' if dial > '#8' else '#dfe3e8', .35)); ring((sx, sy, top + .01), sr, .014, mark)
        for i in range(12): a = math.pi / 6 * i; tube([V((sx + math.cos(a) * sr * .8, sy + math.sin(a) * sr * .8, top + .014)), V((sx + math.cos(a) * sr * .93, sy + math.sin(a) * sr * .93, top + .014))], .009, lume if dial > '#8' else mark)
        a = 1.1 + k * 2.1; tube([V((sx, sy, top + .03)), V((sx + math.cos(a) * sr * .75, sy + math.sin(a) * sr * .75, top + .03))], .014, mark); cylinder((sx, sy, top + .03), .04, .03, mark)
    hand(inner * .55, .085, top + .06, math.radians(304), mark); hand(inner * .86, .065, top + .11, math.radians(50), mark); tube([V((0, 0, top + .17)) + V((math.sin(q), math.cos(q), 0)) * r for q, r in ((3.9 + math.pi, .5), (3.9, inner * .9))], .011, mat('second', '#d8422f' if bezel else metal, .2, metal=.4)); cylinder((0, 0, top + .1), .075, .2, mark, edge=.02)
    g = mat('crystal', '#ffffff', 0, trans=1); g.node_tree.nodes['Principled BSDF'].inputs['IOR'].default_value = 1.08; turned((0, 0, z), [(R * .83, .40), (R * .82, .50), (R * .7, .54), (0, .56)], g)
    cylinder((R * 1.16, 0, z - .05), .24, .30, me, 'X', .04); [tube([V((R * 1.03, math.cos(a) * .245, z - .05 + math.sin(a) * .245)), V((R * 1.03 + .27, math.cos(a) * .245, z - .05 + math.sin(a) * .245))], .02, me) for a in (math.pi / 12 * i for i in range(24))]
    if subs:
        for a in (.5, -.5): o = cylinder((math.cos(a) * R * 1.12, math.sin(a) * R * 1.12, z - .05), .15, .34, me, 'X', .03); o.rotation_euler = (0, math.pi / 2, a)
    if gems:
        ice = gem_mat('#ffffff'); 
        for i in range(44): a = 2 * math.pi * i / 44; brilliant((math.cos(a) * R * .93, math.sin(a) * R * .93, z + .47), .125, ice, seg=8)
    for sy in (-1, 1):
        for sx in (-1, 1): o = loft('lug', [(0, .16, -.2, .16), (.5, .17, -.26, .12), (.85, .13, -.42, -.12)], me, 32, 20, 4); o.rotation_euler = (0, 0, sy * math.pi / 2); o.location = (sx * R * .60, sy * R * .70, z)
        w0 = R * .50
        if strap == 'links':
            for i in range(17):
                y = R * .98 + i * .44; w = w0 * (1 - .012 * i); drop = z - .12 - min(.38, .05 * i ** 1.3); parts = ((-.71, .56), (0, .8), (.71, .56))
                for k, (c, q) in enumerate(parts): block((c * w, sy * y, drop), (q * w, .40, .26), brushed if k != 1 else me, 0, .05)
        else:
            le = mat('strap', strap, .55, noise=.25, nscale=5, bump=.25); rows = 40; v, f = [], []
            for i in range(rows + 1):
                t = i / rows; y = R * .86 + t * 7.4; w = w0 * (.97 - .16 * t); d = z - .1 - .42 * min(1, t * 2.2) ** 1.2
                for x, h in ((-1, 0), (-.93, .10), (-.6, .15), (0, .17), (.6, .15), (.93, .10), (1, 0)): v.append((x * w, sy * y, d + h * (1.3 - .5 * t)))
            for i in range(rows):
                for k in range(6): f.append((i * 7 + k, i * 7 + k + 1, (i + 1) * 7 + k + 1, (i + 1) * 7 + k))
            o = mesh('strap', v, f, le); e = o.modifiers.new('t', 'SOLIDIFY'); e.thickness = .12; thread = mat('thread', '#d9c9a8', .8)
            for sx in (-1, 1):
                for i in range(1, 34): t = i / 34; y = R * .95 + t * 7.1; w = w0 * (.97 - .16 * t) * .86; d = z - .1 - .42 * min(1, t * 2.2) ** 1.2 + .125 * (1.3 - .5 * t); tube([V((sx * w, sy * y, d)), V((sx * w, sy * (y + .13), d))], .016, thread)
    return set(bpy.data.objects) - before

def watch_view(made, turn=-.42):
    grouped(made, (math.radians(4), 0, turn)); lamp('AREA', (-7, -9, 9), (0, 0, .5), 520, '#ffffff', 6, 4); camera_at((1.2, -11.5, 12.6), (.1, .05, .5), 96, focus=(0, -.4, .9), stop=5.6); bloom(.18, threshold=1.6)

@thing
def divewatch():
    table('#1a2434'); watch_view(watch('#c9ced4', '#0f3d7a', '#e8ebef', 'links', '#0b2347', ticks='dot', rays=True))

@thing
def goldwatch():
    table('#22190f', .3); watch_view(watch('#e2b872', '#f1e9d8', '#c99a4a', '#4a2415', R=1.95))

@thing
def rarewatch():
    table('#141a26'); watch_view(watch('#e6c3a5', '#e9ebee', '#b98a63', '#15171c', '#10141c', ((-.78, 0, .42), (.78, 0, .42), (0, -.80, .42)), gems=False))

def gem_mat(color, dense=0):
    m = mat('gem' + color, '#ffffff', 0, trans=1); b = m.node_tree.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = hexc(color); b.inputs['IOR'].default_value = 2.1 if color == '#ffffff' else 1.8; b.inputs['Specular IOR Level'].default_value = .9; b.inputs['Emission Color'].default_value = hexc('#cfdcf5' if color == '#ffffff' else color); b.inputs['Emission Strength'].default_value = .10 if color == '#ffffff' else .05; return m

def brilliant(at, r, m, seg=8, tall=1.0, wide=1.0, turn=0):
    """A round cut stone with its flat table on top."""
    v = [(math.cos(a) * r * .56, math.sin(a) * r * .56, r * .32) for a in (2 * math.pi * i / seg for i in range(seg))]
    v += [(math.cos(a) * r * .82, math.sin(a) * r * .82, r * .20) for a in (2 * math.pi * (i + .5) / seg for i in range(seg))]
    v += [(math.cos(a) * r, math.sin(a) * r, 0) for a in (math.pi * i / seg for i in range(2 * seg))]
    v += [(math.cos(a) * r * .45, math.sin(a) * r * .45, -r * .50) for a in (2 * math.pi * (i + .5) / seg for i in range(seg))] + [(0, 0, -r * .86)]
    f = [tuple(range(seg))]; n = seg
    for i in range(n):
        j = (i + 1) % n; g = lambda k: 2 * n + k % (2 * n); f += [(i, n + i, j), (i, g(2 * i), n + i), (g(2 * i), g(2 * i + 1), n + i), (n + i, g(2 * i + 1), g(2 * i + 2)), (n + i, g(2 * i + 2), j)]
        lo, tip = 4 * n + i, 5 * n; f += [(g(2 * i), lo, g(2 * i + 1)), (g(2 * i + 1), lo, g(2 * i + 2)), (g(2 * i + 2), lo, 4 * n + j), (lo, tip, 4 * n + j)]
    o = mesh('gem', [(x * wide, y * tall, z) for x, y, z in v], f, m, False); o.location = at; o.rotation_euler = (0, 0, turn)
    import bmesh
    q = bmesh.new(); q.from_mesh(o.data); bmesh.ops.recalc_face_normals(q, faces=q.faces); q.to_mesh(o.data); q.free(); return o

def step_cut(at, w, l, m, turn=0):
    """An emerald cut: long steps with cut corners."""
    def level(k, z, c): a, b = w * k, l * k; e = min(a, b) * c; return [(x, y, z) for x, y in ((a - e, -b), (a, -b + e), (a, b - e), (a - e, b), (-a + e, b), (-a, b - e), (-a, -b + e), (-a + e, -b))]
    rows = [level(.60, w * .42, .3), level(.82, w * .28, .3), level(1, 0, .3), level(.72, -w * .45, .3), level(.35, -w * .8, .3)]; v = [p for r in rows for p in r]; f = [tuple(range(8))] + [tuple(range(39, 31, -1))]
    for k in range(4):
        for i in range(8): f.append((k * 8 + i, (k + 1) * 8 + i, (k + 1) * 8 + (i + 1) % 8, k * 8 + (i + 1) % 8))
    o = mesh('gem', v, f, m, False); o.location = at; o.rotation_euler = (0, 0, turn); import bmesh; q = bmesh.new(); q.from_mesh(o.data); bmesh.ops.recalc_face_normals(q, faces=q.faces); q.to_mesh(o.data); q.free(); return o

@thing
def diamondring():
    table('#16264a', kind='velvet'); before = set(bpy.data.objects); me = mat('platinum', '#dfe2e6', .10, metal=1); ice = gem_mat('#ffffff')
    ring((0, 0, 1.0), .92, .11, me, 'Y', squash=1.0); turned((0, 0, 1.96), [(.06, 0), (.16, .08), (.34, .34), (.38, .40)], me, 48)
    brilliant((0, 0, 2.42), .56, ice, 8)
    for i in range(6): a = math.pi / 3 * i + .26; tube([V((math.cos(a) * .12, math.sin(a) * .12, 2.0)), V((math.cos(a) * .52, math.sin(a) * .52, 2.36)), V((math.cos(a) * .50, math.sin(a) * .50, 2.50))], .035, me)
    for s in (-1, 1):
        for i in range(8): a = math.pi / 2 - s * (.32 + i * .16); o = brilliant((math.cos(a) * 1.06, 0, 1.0 + math.sin(a) * 1.06), .085, ice, 6); o.rotation_euler = (0, math.pi / 2 - a, 0)
    grouped(set(bpy.data.objects) - before, (math.radians(0), 0, math.radians(32)), (0, 0, .06)); camera_at((0, -13, 6.2), (0, 0, 1.38), 118, focus=(0, -.3, 2.3), stop=4); sparkle((0, 0, 2.4), 1.0, 11); lamp('SPOT', (3, -6, 9), (0, 0, 1.6), 1500, '#ffffff', 30); bloom(.4, threshold=1.8)

def necklace(stones, gold, big, sway=3.6, long=5.2, n=34):
    """Stones on a curve that hangs like a necklace lying on velvet."""
    out = []
    for i in range(n + 1): t = i / n * 2 - 1; out.append((sway * math.sin(t * math.pi * .60) * 1.05, -long * (math.cos(t * math.pi * .60) - .31) * .72 + 1.0, t))
    return out

@thing
def emeralds():
    table('#1b2036', kind='velvet'); me = mat('gold', '#e4bd78', .14, metal=1); green = gem_mat('#1fae62'); ice = gem_mat('#ffffff'); way = necklace(0, 0, 0); before = set(bpy.data.objects)
    for i, (x, y, t) in enumerate(way):
        a, b = way[max(i - 1, 0)], way[min(i + 1, len(way) - 1)]; turn = math.atan2(b[1] - a[1], b[0] - a[0]); k = 1 - .55 * abs(t); size = .30 * k + .06
        if i % 2 == 0: step_cut((x, y, .36), size, size * 1.25, green, turn); o = ring((x, y, .30), size * 1.22, .04, me); o.scale = (1, 1.2, 1); o.rotation_euler = (0, 0, turn)
        else: brilliant((x, y, .30), size * .55, ice, 8); ring((x, y, .27), size * .58, .03, me)
    y = min(w[1] for w in way); step_cut((0, y - 1.42, .60), .62, .82, green); 
    for i in range(22): a = 2 * math.pi * i / 22; brilliant((math.cos(a) * .86, y - 1.35 + math.sin(a) * 1.06, .42), .105, ice, 6)
    o = ring((0, y - 1.35, .34), .86, .10, me); o.scale = (1, 1.23, 1); tube([V((0, y - .2, .3)), V((0, y - .36, .36))], .06, me)
    grouped(set(bpy.data.objects) - before, (0, 0, -.10)); camera_at((0, -14, 15), (0, -.95, .2), 84, focus=(0, -3, .5), stop=8); sparkle((0, -2, .4), 2.6, 9); lamp('AREA', (0, -9, 10), (0, 0, 0), 700, '#ffffff', 6); bloom(.35, threshold=1.8)

@thing
def bluediamond():
    table('#8f98ad', kind='velvet', warm=.3); before = set(bpy.data.objects); me = mat('platinum', '#dfe2e6', .10, metal=1); ice = gem_mat('#ffffff'); blue = gem_mat('#2f74e8')
    brilliant((0, 0, .95), 1.05, blue, 10, 1.18)
    for i in range(26): a = 2 * math.pi * i / 26; brilliant((math.cos(a) * 1.24, math.sin(a) * 1.42, .86), .145, ice, 6)
    for z in (.74, .62): o = ring((0, 0, z), 1.24, .07, me); o.scale = (1, 1.145, 1)
    for i in range(8): a = math.pi / 4 * i + .39; tube([V((math.cos(a) * 1.12, math.sin(a) * 1.3, .74)), V((math.cos(a) * .97, math.sin(a) * 1.14, 1.05))], .045, me)
    for s in (-1, 1):
        last = None
        for i in range(30): t = i / 29; x, y = s * (.12 + 3.6 * t ** .8 + .3 * math.sin(t * 5)), 1.75 + 4.6 * t; brilliant((x, y, .20), .115, ice, 6); p = V((x, y, .13)); last and tube([last, p], .035, me); last = p
    brilliant((0, 1.72, .5), .22, ice, 8); ring((0, 1.72, .46), .24, .04, me); grouped(set(bpy.data.objects) - before, (0, 0, .12)); camera_at((0, -11, 12.5), (0, .55, .5), 92, focus=(0, -.4, 1), stop=8)
    sparkle((0, 0, .9), 1.3, 11); lamp('AREA', (0, -8, 9), (0, 0, 0), 260, '#ffffff', 5); bloom(.4, threshold=1.8)

def sparkle(at, wide, n=9):
    """Small bright lights around a stone, only for the stone to reflect."""
    R = random.Random(4)
    for i in range(n): a = 2 * math.pi * i / n; r = wide * R.uniform(3, 5); lamp('AREA', (at[0] + math.cos(a) * r, at[1] + math.sin(a) * r, at[2] + wide * R.uniform(3.5, 7)), at, 60 * wide * wide, R.choice(('#ffffff', '#fff0d8', '#d8e6ff')), wide * .5)

# ---- Art -----------------------------------------------------------------------------------------------------

def canvas(name, pixels):
    from PIL import Image
    p = os.path.join('/tmp', 'fancy-' + name + '.png'); pixels.save(p); return bpy.data.images.load(p)

def strokes(im, n, size, color, angle, seed, long=3.2, over=None):
    """Paint laid on in short strokes. The color and the angle depend on the place."""
    import numpy as np
    from PIL import Image, ImageDraw
    R = random.Random(seed); d = ImageDraw.Draw(im); W, H = im.size
    for _ in range(n):
        x, y = R.uniform(-10, W + 10), R.uniform(-10, H + 10)
        if over and not over(x / W, y / H): continue
        c = color(min(max(x / W, 0), 1), min(max(y / H, 0), 1), R); a = angle(x / W, y / H) + R.gauss(0, .22); w = size * R.uniform(.55, 1.3); l = w * long * R.uniform(.6, 1.3); dx, dy = math.cos(a), math.sin(a)
        for k in range(5):
            o = (k - 2) / 5 * w; e = R.uniform(-9, 9); cc = tuple(int(min(255, max(0, v + e))) for v in c); d.line([(x - dx * l / 2 - dy * o, y - dy * l / 2 + dx * o), (x + dx * l / 2 - dy * o, y + dy * l / 2 + dx * o)], fill=cc, width=max(1, int(w / 4)))
    return im

def mix(a, b, t): t = min(max(t, 0), 1); return tuple(x + (y - x) * t for x, y in zip(a, b))

def paint_river():
    """A river in the morning, in short thick strokes."""
    from PIL import Image
    W, H = 1500, 1080; im = Image.new('RGB', (W, H), (120, 130, 150)); hill = lambda x: .40 - .07 * math.sin(x * 5 + .6) - .03 * math.sin(x * 13)
    def color(x, y, R):
        sky_ = mix((250, 205, 150), (120, 150, 200), (hill(x) - y) / .42); sky_ = mix(sky_, (255, 236, 190), max(0, 1 - math.hypot(x - .66, (y - .20) * .8) / .16)); n = R.random()
        if y < hill(x): return mix(sky_, (255, 235, 225), .5 if n < .15 else 0)
        if y < .50 + .02 * math.sin(x * 9): return mix((70, 90, 110), (120, 110, 130), n) if y < hill(x) + .05 else mix((58, 92, 62), (150, 150, 70), n)
        if abs(x - .55) > .07 + .62 * (y - .48) + .02 * math.sin(y * 30) and y > .47: return mix((60, 100, 50), (190, 160, 60), n) if n < .86 else (200, 90, 80)
        shine = max(0, 1 - abs(x - .64) / .10); return mix(mix((90, 120, 165), (205, 170, 150), n * .8), (255, 225, 160), shine * (n > .35))
    angle = lambda x, y: -.25 if y < .4 else 0 if abs(x - .55) < .07 + .62 * (y - .48) else 1.2
    strokes(im, 9000, 30, color, angle, 1); strokes(im, 16000, 15, color, angle, 2)
    trunk = lambda x, y, R: mix((40, 34, 40), (90, 66, 60), R.random()); leaf = lambda x, y, R: mix((50, 84, 48), (214, 170, 70), R.random() ** 1.4)
    for cx, top in ((.10, .12), (.19, .20), (.90, .17)): strokes(im, 26000, 14, trunk, lambda x, y: 1.5, 3, 3, lambda x, y: abs(x - cx - .01 * math.sin(y * 12)) < .008 and top < y < .74); strokes(im, 30000, 17, leaf, lambda x, y: .8, 4, 2, lambda x, y: ((x - cx) / .075) ** 2 + ((y - top - .14) / .20) ** 2 < 1)
    return im

def paint_fields():
    """Large quiet fields of color with bold bars, scraped at the edges."""
    from PIL import Image
    W, H = 1300, 1300; im = Image.new('RGB', (W, H), (228, 216, 194)); areas = [((.05, .05, .95, .40), (186, 58, 36)), ((.07, .43, .62, .93), (20, 52, 96)), ((.65, .43, .94, .70), (226, 164, 52)), ((.65, .73, .94, .93), (24, 26, 32))]
    for k, ((x0, y0, x1, y1), c) in enumerate(areas): strokes(im, 9000, 46, lambda x, y, R: mix(c, (255, 235, 210), R.random() ** 5 * .45), lambda x, y: 0 if k % 2 == 0 else 1.57, k + 5, 4, lambda x, y: x0 + .015 * math.sin(y * 40) < x < x1 - .012 * math.sin(y * 33) and y0 + .010 * math.sin(x * 45) < y < y1)
    R = random.Random(8)
    for i in range(5): y = .12 + i * .06; strokes(im, 14000, 9, lambda x, y_, R: (244, 226, 196), lambda x, y_: 0, 20 + i, 9, lambda x, y_: abs(y_ - y - .012 * math.sin(x * 7 + i)) < .005 and .12 < x < .5 + .08 * i)
    return im

def paint_storm():
    """Ships in a storm by the light that breaks through, the way it was painted centuries ago."""
    from PIL import Image, ImageFilter
    W, H = 1600, 1120; im = Image.new('RGB', (W, H), (40, 34, 28)); wave = lambda x: .60 + .045 * math.sin(x * 9 + 1) + .02 * math.sin(x * 23)
    def color(x, y, R):
        n = R.random(); light = max(0, 1 - math.hypot((x - .60) * 1.15, y - .30) / .42) ** 1.2
        if y < wave(x): swirl = .5 + .5 * math.sin(x * 11 + 5 * math.sin(y * 8 + x * 4)); return mix(mix((36, 36, 40), (92, 84, 76), swirl * .8 + n * .2), (246, 214, 150), light * (.55 + .45 * n))
        crest = .5 + .5 * math.sin(x * 26 + y * 40 + 3 * math.sin(x * 7)); return mix(mix((16, 30, 32), (44, 74, 72), crest * .8 + n * .2), (232, 214, 170), light * .75 * (n > .5) + (.7 if crest > .93 and n > .4 else 0))
    angle = lambda x, y: .9 * math.sin(x * 11 + 5 * math.sin(y * 8 + x * 4)) if y < wave(x) else .5 * math.cos(x * 9 + 1) - .1
    strokes(im, 12000, 30, color, angle, 1); strokes(im, 26000, 12, color, angle, 2); im = im.filter(ImageFilter.GaussianBlur(1.6))
    dark = lambda x, y, R: mix((22, 15, 11), (70, 46, 28), R.random() ** 2); cream = lambda x, y, R: mix((176, 150, 108), (250, 228, 180), R.random())
    for cx, k in ((.42, 1.0), (.80, .42)):
        base = wave(cx) + .015; tilt = .16
        def inside(x, y): u, v_ = (x - cx) / k, (base - y) / k; return u - v_ * tilt, v_
        def body(x, y): u, v_ = inside(x, y); return -.13 - .10 * v_ < u < .13 + .28 * v_ and -.035 < v_ < .055 + (.03 if u < -.09 else 0)
        strokes(im, int(60000 * k ** .4), 9 * k ** .6, dark, lambda x, y: -tilt, 3, 3, body)
        for m, tall in ((-.085, .24), (.0, .33), (.085, .27)):
            strokes(im, 60000, 4.5, dark, lambda x, y: 1.41, 4, 5, lambda x, y: abs(inside(x, y)[0] - m) < .003 and .03 < inside(x, y)[1] < tall + .05)
            for lo, hi, w in ((.08, tall * .55, .046), (tall * .60, tall * .94, .034)): strokes(im, 46000, 10 * k ** .6, cream, lambda x, y: -.1, 5, 2.4, lambda x, y: lo < inside(x, y)[1] < hi and abs(inside(x, y)[0] - m - .018 * math.sin((inside(x, y)[1] - lo) / (hi - lo) * math.pi)) < w * (1.1 - .3 * (inside(x, y)[1] - lo) / (hi - lo)))
    strokes(im, 5000, 13, lambda x, y, R: mix((200, 200, 180), (250, 244, 224), R.random()), lambda x, y: -.3, 6, 2.6, lambda x, y: wave(x) + .015 < y < wave(x) + .05 and abs(x - .42) < .19)
    return im.filter(ImageFilter.GaussianBlur(.7))

def gallery(wall='#38455e', floor='#4a3423'):
    sky('#26304a', '#26304a', '#26304a', .55); mesh('wall', [(-9, 0, 0), (9, 0, 0), (9, 0, 7), (-9, 0, 7)], [(0, 1, 2, 3)], mat('gallerywall', wall, .9, noise=.05, nscale=3, bump=.04), False); m = wood('parquet', floor, '#6a4a30', .22); mesh('floor', [(-9, -14, 0), (9, -14, 0), (9, 0, 0), (-9, 0, 0)], [(0, 1, 2, 3)], m, False)
    block((0, -.02, .07), (18, .04, .14), mat('skirting', '#e6e2da', .5), edge=.006); lamp('AREA', (0, -6, 5.5), (0, 0, 1), 260, '#cddcff', 6, 3)

def hang(im, name, w, h, z, frame, wide, deep, fancy_=False):
    m = bpy.data.materials.new('canvas'); m.use_nodes = True; t = m.node_tree; tx, bp = t.nodes.new('ShaderNodeTexImage'), t.nodes.new('ShaderNodeBump'); tx.image = canvas(name, im); b = t.nodes['Principled BSDF']; b.inputs['Roughness'].default_value = .5; b.inputs['Coat Weight'].default_value = .15; bp.inputs['Strength'].default_value = .35; bp.inputs['Distance'].default_value = .01
    t.links.new(tx.outputs[0], b.inputs['Base Color']); t.links.new(tx.outputs[0], bp.inputs['Height']); t.links.new(bp.outputs[0], b.inputs['Normal'])
    bpy.ops.mesh.primitive_plane_add(size=1, location=(0, -deep * .62, z), rotation=(math.pi / 2, 0, 0)); o = bpy.context.object; o.scale = (w, h, 1); o.data.materials.append(m)
    # The frame, from its outline
    shape = [(0, .55), (.10, .72), (.22, .66), (.42, 1.0), (.62, .92), (.80, .98), (1, .70), (1, 0)] if fancy_ else [(0, .5), (0, 1), (1, 1), (1, 0)]
    v, f = [], []
    for cx, cz in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
        for a, d in shape: v.append((cx * (w / 2 + a * wide), -d * deep, z + cz * (h / 2 + a * wide)))
    n = len(shape)
    for c in range(4):
        for k in range(n - 1): f.append((c * n + k, c * n + k + 1, (c + 1) % 4 * n + k + 1, (c + 1) % 4 * n + k))
    mesh('frame', v, f, frame, False)
    if fancy_:
        R = random.Random(2)
        for side, long in ((0, w), (1, h)):
            for s in (-1, 1):
                n = int((long + wide) / .075)
                for i in range(n + 1): u = (i / n - .5) * (long + wide * 1.1); q = s * ((h if side == 0 else w) / 2 + wide * .52); bpy.ops.mesh.primitive_uv_sphere_add(radius=.027, location=(u if side == 0 else q, -deep * .98, z + (q if side == 0 else u)), segments=12, ring_count=8); bpy.context.object.data.materials.append(frame)
    lamp('SPOT', (0, -2.6, z + 3.0), (0, 0, z), 420, '#ffe3bd', 46); lamp('AREA', (-2.6, -3.4, z + .6), (0, 0, z), 34, '#fff4e4', 1.2)

@thing
def landscape():
    gallery(); hang(paint_river(), 'river', 1.25, .90, 1.62, mat('gilt', '#c99b4e', .32, metal=1, noise=.18, nscale=14, bump=.1), .15, .09, True); camera_at((-1.15, -4.3, 1.55), (0, 0, 1.58), 82); bloom(.15)

@thing
def abstract():
    gallery('#c9c6bf', '#5a4632'); hang(paint_fields(), 'fields', 1.9, 1.9, 1.85, mat('blackframe', '#15161a', .4), .035, .07); camera_at((1.9, -6.4, 1.5), (0, 0, 1.66), 76); bloom(.15)

@thing
def oldmaster():
    gallery('#4a1c22'); hang(paint_storm(), 'storm', 1.75, 1.22, 1.72, mat('gilt', '#c08f3e', .30, metal=1, noise=.2, nscale=14, bump=.12), .24, .15, True); camera_at((-1.5, -5.4, 1.6), (0, 0, 1.66), 78); bloom(.15); rope = mat('rope', '#6a1a20', .9); br = mat('brasspole', '#d0a558', .2, metal=1)
    for x in (-1.5, 0, 1.5): cylinder((x, -1.3, .02), .15, .04, br, 'Z', .01); cylinder((x, -1.3, .45), .02, .9, br); bpy.ops.mesh.primitive_uv_sphere_add(radius=.04, location=(x, -1.3, .92)); bpy.context.object.data.materials.append(br)
    for x in (-1.5, 0): tube([V((x + 1.5 * t / 20, -1.3, .84 - .22 * math.sin(math.pi * t / 20))) for t in range(21)], .022, rope)

@thing
def sculpture():
    gallery('#3a4150'); bronze = mat('bronze', '#b07a3c', .2, metal=1, noise=.25, nscale=2.2); block((0, -1.6, .5), (.72, .72, 1.0), mat('plinth', '#e4e1da', .6), edge=.008); v, f = [], []; n, k = 300, 28
    for i in range(n):
        a = 2 * math.pi * i / n; r = .30 + .115 * math.cos(1.5 * 2 * a); c = V((r * math.cos(2 * a) * 1.05, r * math.sin(2 * a) * .8, 1.60 + .20 * math.sin(3 * a) + .20 * math.cos(2 * a))); a2 = a + .001; r2 = .30 + .115 * math.cos(1.5 * 2 * a2); q = V((r2 * math.cos(2 * a2) * 1.05, r2 * math.sin(2 * a2) * .8, 1.60 + .20 * math.sin(3 * a2) + .20 * math.cos(2 * a2))); t = (q - c).normalized(); u = t.cross(V((0, 0, 1))).normalized(); w = t.cross(u)
        for j in range(k): b = 2 * math.pi * j / k + a * 1.0; thick = .075 + .025 * math.sin(3 * a + 1); p = c + (u * math.cos(b) * thick * 1.35 + w * math.sin(b) * thick * .7); v.append(p + V((0, -1.6, 0)))
    for i in range(n):
        for j in range(k): f.append((i * k + j, i * k + (j + 1) % k, (i + 1) % n * k + (j + 1) % k, (i + 1) % n * k + j))
    foot = min(v, key=lambda p: p.z); v = [p + V((-foot.x * .75, (-1.6 - foot.y) * .75, 0)) for p in v]; mesh('knot', v, f, bronze); foot = min(v, key=lambda p: p.z); low = foot.z; cylinder((foot.x, foot.y, (1.0 + low) / 2 + .02), .022, low - 1.0 + .06, mat('blackframe', '#15161a', .4)); cylinder((foot.x, foot.y, 1.015), .17, .03, mat('blackframe', '#15161a', .4), 'Z', .006)
    lamp('SPOT', (1.2, -4.0, 4.2), (0, -1.6, 1.6), 520, '#ffe3bd', 34); lamp('AREA', (-2.2, -2.6, 2.4), (0, -1.6, 1.6), 70, '#bcd2ff', .5, 1.8); lamp('AREA', (1.8, -.6, 1.9), (0, -1.6, 1.6), 50, '#ffd2a0', .4, 1.4); camera_at((-1.0, -6.0, 1.72), (0, -1.6, 1.46), 84, focus=(0, -1.8, 1.6), stop=2); bloom(.2)

def path(): return sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else sys.argv[1]

if __name__ == '__main__':
    folder = sys.argv[1]; os.makedirs(folder, exist_ok=True)
    for name in sys.argv[2:] or list(THINGS):
        reset(); MATS.clear(); THINGS[name](); finish(os.path.join(folder, name + '.png')); print('drew', name, flush=True)
