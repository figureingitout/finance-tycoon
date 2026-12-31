# Pictures for the big moments, each twice: before, with hardly a light on, and after. The app shows the second one from below upwards.
# Usage: moments.py <folder> <tower|million|public> <dim|lit>   (WIDE, HIGH and SAMPLES from the environment)
import os, sys, random, math
import bpy
from mathutils import Vector as V
import kit, city, grand
from kit import *
WIDE, HIGH, SAMPLES = (int(os.environ.get(k, d)) for k, d in (('WIDE', '936'), ('HIGH', '2032'), ('SAMPLES', '96')))

def sky(low, mid, high, strength):
    """A clear evening from the horizon up."""
    w = bpy.data.worlds.new('w'); bpy.context.scene.world = w; w.use_nodes = True; t = w.node_tree; b = t.nodes['Background']; b.inputs['Strength'].default_value = strength
    c, s, r = (t.nodes.new('ShaderNode' + n) for n in ('TexCoord', 'SeparateXYZ', 'ValToRGB')); t.links.new(c.outputs['Generated'], s.inputs[0]); t.links.new(s.outputs[2], r.inputs[0]); t.links.new(r.outputs[0], b.inputs[0])
    e = r.color_ramp.elements; e[0].position = 0; e[0].color = hexc(low); e[1].position = .75; e[1].color = hexc(high); x = e.new(.22); x.color = hexc(mid)

def lamp(kind, at, look, power, color, size=1, size_y=None):
    l = bpy.data.lights.new('l', kind); l.energy = power; l.color = hexc(color)[:3]
    if kind == 'AREA': l.shape = 'RECTANGLE'; l.size = size; l.size_y = size_y or size
    if kind == 'SPOT': l.spot_size = math.radians(size); l.spot_blend = .6
    o = bpy.data.objects.new('l', l); bpy.context.scene.collection.objects.link(o); o.location = at; o.rotation_euler = (V(look) - V(at)).to_track_quat('-Z', 'Y').to_euler(); return o

def camera_at(at, look, lens, shift=0, focus=None, stop=2.8):
    c = bpy.data.cameras.new('c'); o = bpy.data.objects.new('c', c); s = bpy.context.scene; s.collection.objects.link(o); s.camera = o; c.sensor_fit = 'VERTICAL'; c.sensor_height = 36; c.lens = lens; c.shift_y = shift; c.clip_end = 6000
    o.location = at; o.rotation_euler = (V(look) - V(at)).to_track_quat('-Z', 'Y').to_euler()
    if focus: c.dof.use_dof = True; c.dof.focus_distance = (V(focus) - V(at)).length; c.dof.aperture_fstop = stop
    s.render.resolution_x, s.render.resolution_y = WIDE, HIGH; return o

def glow(m, power, color=None, rooms=False):
    """Makes a material shine. With rooms, every spot behind the glass is a bit brighter or darker, like lamps and furniture."""
    t = m.node_tree; b = t.nodes['Principled BSDF']; b.inputs['Emission Strength'].default_value = power
    if color: b.inputs['Emission Color'].default_value = hexc(color)
    if rooms:
        c, n, r = (t.nodes.new('ShaderNode' + k) for k in ('TexCoord', 'TexNoise', 'MapRange')); n.inputs['Scale'].default_value = .35; n.inputs['Detail'].default_value = 0; t.links.new(c.outputs['Object'], n.inputs['Vector'])
        r.inputs['From Min'].default_value = .35; r.inputs['From Max'].default_value = .65; r.inputs['To Min'].default_value = power * .7; r.inputs['To Max'].default_value = power * 1.2
        t.links.new(n.outputs['Fac'], r.inputs['Value']); t.links.new(r.outputs['Result'], b.inputs['Emission Strength'])

def bloom(strength=.35, size=.45, threshold=1.0):
    """A soft shine around whatever is bright."""
    s = bpy.context.scene; s.use_nodes = True; t = s.node_tree; t.nodes.clear()
    a, g, c = t.nodes.new('CompositorNodeRLayers'), t.nodes.new('CompositorNodeGlare'), t.nodes.new('CompositorNodeComposite'); g.glare_type = 'BLOOM'; g.quality = 'HIGH'
    g.inputs['Threshold'].default_value = threshold; g.inputs['Strength'].default_value = strength; g.inputs['Size'].default_value = size
    t.links.new(a.outputs['Image'], g.inputs['Image']); t.links.new(g.outputs['Image'], c.inputs['Image'])

def tower(lit):
    """A skyscraper seen from the street after sunset. Its windows light up from the ground to the top."""
    reset(); MATS.clear(); TREES.clear(); sky('#c9785a' if lit else '#a7695c', '#3b4a78', '#0c1734', .55 if lit else .5)
    m = city.more(P()); city.grand_mats(m)
    for k, p, c in (('l1', 2.4, '#ffa34a'), ('l2', 1.5, '#ffb15c'), ('l3', .85, '#f09a48'), ('shopl', 2.2, '#ffb566')): glow(m[k], p if lit else p * .6, c, k != 'l1')
    plain = kit.facade; mine = [False]
    def facade(G, m, R, o, u, n, ln, z0, fl, st, wall, fr, lit_=.28, skip0=False): plain(G, m, R, o, u, n, ln, z0, fl, st, wall, fr, (1.9 if lit else .1) if mine[0] else .6, skip0)
    kit.facade = grand.facade = city.facade = facade
    T = city.T; kit.BACK[0] = random.Random(1)
    def put(n, dx, dy, seed, me=False):
        mine[0] = me; w, d, h, f = T[n]; before = set(bpy.data.objects); G = Geo(); f(G, m, random.Random(seed)); G.build(n + str(dx) + str(dy))
        for o in set(bpy.data.objects) - before: o.location = o.location + V((dx, dy, 0))
        return w
    n = 'skyscraper-0'; w, d, h, _ = T[n]; put(n, 0, 0, n, True)
    x = -2.5
    for q in ('hotel-0', 'office_block-1', 'office_tower-1'): x -= T[q][0]; put(q, x, 1, q); x -= 2.5
    x = w + 12
    for q in ('office_block-0', 'home_tower-1', 'office_tower-0'): x += put(q, x, 1, q) + 2.5
    x = -75
    for i, q in enumerate(('office_tower-2', 'home_tower-0', 'office_tower-0', 'home_tower-2', 'office_tower-1', 'home_tower-1', 'office_tower-2')): x += put(q, x, d + 26 + 9 * (i % 2), 40 + i) + 4
    G = Geo(); wet = mat('wet', '#101319', .13, noise=.2, nscale=.4, bump=.035); stone = mat('stone', '#4a4d52', .35, noise=.12, nscale=.6)
    G.flat(wet, -400, -200, 400, -5, 0); G.box(stone, -400, -5, -.2, 400, 200, .15)
    for q in range(-30, 30): G.flat(m['paint'], q * 5, -15.6, q * 5 + 2.4, -15.45, .01)
    for q in (-22, -8, w + 7, w + 24): G.cyl(m['black'], q, -6, .1, 6, .07, 10); G.cyl(m['shopl'], q, -6, 6, 6.35, .22, 16)
    for q, y, c in ((-15, -8.5, 0), (4, -8.5, 2), (w + 14, -22, 4)): car(G, m, q, y, 'x', c)
    G.build('ground'); R = random.Random(3)
    for q in (-15, -1.5, w + 2, w + 16, w + 30): tree(m, R, q, -4, .85)
    if lit:
        for q in (-3, w + 3): lamp('SPOT', (q, -9, .4), (w / 2, 2, h * .7), 90000, '#ffc27a', 40)
    camera_at((w / 2 - 24, -84, 2.2), (w / 2 - 1.5, 6, 32), 21.5); bloom()
    render(path(), SAMPLES, exposure=.9)

def skyline(m, R, near, far, wide, n, floor, lit, tall=(30, 120), keep=lambda x, y: True):
    """Many simple towers with windows, for the view from high up. Whether a window is lit is the same in both pictures or only in the second."""
    G = Geo(); wins = [mat('win%d' % k, c, .5, emit=1) for k, c in enumerate(('#ffab55', '#ffc98c', '#bcd2ff', '#ff8f3a'))]
    for w, p in zip(wins, (2.6, 2.0, 1.3, 2.2)): glow(w, p if lit else p * .7)
    walls = [mat('hull%d' % k, c, .35, spec=.7) for k, c in enumerate(('#1b2333', '#232b3a', '#2a2a33', '#18263a'))]
    for i in range(n):
        y = R.uniform(near, far); x = R.uniform(-wide, wide) * (y / far) ** .7; a, b = R.uniform(16, 34), R.uniform(16, 34); h = R.uniform(*tall) * R.uniform(.5, 1.25); wall = R.choice(walls); mood = R.uniform(.25, .7)
        if not keep(x, y): continue
        G.box(wall, x, y, floor, x + a, y + b, floor + h)
        if R.random() < .4: G.box(wall, x + a * .2, y + b * .2, floor + h, x + a * .8, y + b * .8, floor + h * 1.15); 
        side = x + a if x + a < 0 else x
        for z in range(int(h / 3.6)):
            for k in range(int(a / 2.4)):
                r, r2, c = R.random(), R.random(), R.choice(wins)
                if r < mood * (1 if lit else .3): G.quad(c, *[(x + .5 + k * 2.4 + dx, y - .06, floor + 1 + z * 3.6 + dz) for dx, dz in ((0, 0), (1.5, 0), (1.5, 1.9), (0, 1.9))])
            for k in range(int(b / 2.4)):
                r, c = R.random(), R.choice(wins)
                if r < mood * (1 if lit else .3): G.quad(c, *[(side + (.06 if side < 0 else -.06), y + .5 + k * 2.4 + dy, floor + 1 + z * 3.6 + dz) for dy, dz in ((0, 0), (1.5, 0), (1.5, 1.9), (0, 1.9))])
    G.build('skyline')

def soft(o, width=.01, parts=4):
    d = o.modifiers.new('b', 'BEVEL'); d.width = width; d.segments = parts; d.limit_method = 'ANGLE'; return o

def block(at, size, m, turn=0, edge=.01):
    bpy.ops.mesh.primitive_cube_add(size=1, location=at, rotation=(0, 0, turn)); o = bpy.context.object; o.scale = size; bpy.ops.object.transform_apply(location=False, rotation=False, scale=True); o.data.materials.append(m)
    return soft(o, edge) if edge else o

def turned(at, shape, m, n=96):
    """Something round, from its outline: pairs of radius and height."""
    v, f = [], []
    for r, z in shape: v += [(r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n), z) for i in range(n)]
    for k in range(len(shape) - 1): f += [(k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i) for i in range(n)]
    e = bpy.data.meshes.new('t'); e.from_pydata(v, [], f); e.materials.append(m); o = bpy.data.objects.new('t', e); bpy.context.scene.collection.objects.link(o); o.location = at
    for q in e.polygons: q.use_smooth = True
    return o

def wood(name, a, b, rough=.28):
    m = mat(name, a, rough); t = m.node_tree; k = t.nodes['Principled BSDF']; k.inputs['Coat Weight'].default_value = .4
    c, g, n, r = (t.nodes.new('ShaderNode' + x) for x in ('TexCoord', 'Mapping', 'TexNoise', 'ValToRGB')); g.inputs['Scale'].default_value = (1.2, 14, 14); n.inputs['Scale'].default_value = 2.4; n.inputs['Detail'].default_value = 9
    e = r.color_ramp.elements; e[0].position = .35; e[0].color = hexc(a); e[1].position = .68; e[1].color = hexc(b)
    t.links.new(c.outputs['Object'], g.inputs['Vector']); t.links.new(g.outputs['Vector'], n.inputs['Vector']); t.links.new(n.outputs['Fac'], r.inputs['Fac']); t.links.new(r.outputs['Color'], k.inputs['Base Color']); return m

def million(lit):
    """A desk high above the city, with the first dollar in a frame. The lamp and the city light up."""
    reset(); MATS.clear(); R = random.Random(11); sky('#e08a55' if lit else '#b87460', '#4a4a7c', '#101b3e', .7)
    skyline(None, R, 130, 900, 420, 150, -150, lit, (50, 150))
    top = wood('top', '#2a130a', '#5a2f18'); brass = mat('brass', '#c9a35c', .22, metal=1); leather = mat('leather', '#10202f', .45); paper = mat('paper', '#efe7d4', .8); black = mat('black', '#101216', .35); frame = mat('frame', '#12161d', .4)
    block((0, -.55, -.04), (4, 3, .08), top, 0, .012); block((0, -.42, .003), (.92, .96, .006), leather, 0, .003)
    # the window, with thin bars and a sill
    for x in (-1.35, 0.95): block((x, 1.35, 1.4), (.05, .1, 4), frame, 0, .004)
    block((0, 1.35, -.08), (6, .3, .1), frame, 0, .004)
    # the first dollar in its frame
    a = -.16; tilt = math.radians(-14)
    def framed(o): o.rotation_euler = (tilt, 0, a); return o
    fx, fy = -.10, .52
    note = bpy.data.images.new('n', 640, 280); draw_note(note); nm = bpy.data.materials.new('note'); nm.use_nodes = True; tx = nm.node_tree.nodes.new('ShaderNodeTexImage'); tx.image = note; b = nm.node_tree.nodes['Principled BSDF']; b.inputs['Roughness'].default_value = .7; nm.node_tree.links.new(tx.outputs[0], b.inputs['Base Color'])
    group = bpy.data.objects.new('frame', None); bpy.context.scene.collection.objects.link(group)
    def part(o): o.parent = group; return o
    part(block((0, 0, .17), (.50, .022, .34), brass, 0, .006)); part(block((0, -.0125, .17), (.46, .004, .30), mat('mount', '#f3ecdc', .9), 0, .001))
    bpy.ops.mesh.primitive_plane_add(size=1, location=(0, -.0155, .17), rotation=(math.pi / 2, 0, 0)); o = bpy.context.object; o.scale = (.34, .149, 1); o.data.materials.append(nm); part(o)
    group.location = (fx, fy, 0); group.rotation_euler = (tilt, 0, a)
    # the lamp
    lx, ly = .33, .62; shade = mat('shade', '#ead2a0', .8); glow(shade, 3.2 if lit else .02, '#ffbd73')
    turned((lx, ly, 0), ((0, 0), (.085, 0), (.09, .008), (.085, .018), (.02, .026), (.011, .04), (.011, .36), (.02, .37), (.011, .38), (.011, .45)), brass)
    turned((lx, ly, 0), ((.15, .40), (.105, .60)), shade); turned((lx, ly, 0), ((.151, .398), (.152, .404)), brass)
    if lit: lamp('POINT', (lx, ly, .46), (0, 0, 0), 9, '#ffb368').data.shadow_soft_size = .06
    # a cup of coffee, a pen and a closed notebook
    cup = mat('cup', '#e9e6df', .2); cx, cy = .23, .16
    turned((cx, cy, 0), ((0, .004), (.045, .004), (.075, .012), (.078, .015), (.045, .009), (0, .008)), cup); turned((cx, cy, .008), ((0, 0), (.022, 0), (.03, .012), (.04, .05), (.042, .058), (.039, .058), (.036, .045), (.0, .044)), cup); turned((cx, cy, .008), ((0, .049), (.0385, .049)), mat('coffee', '#1c0d06', .1))
    bpy.ops.mesh.primitive_torus_add(location=(cx + .046, cy, .04), rotation=(math.pi / 2, 0, 0), major_radius=.015, minor_radius=.0035); o = bpy.context.object; o.data.materials.append(cup); bpy.ops.object.shade_smooth()
    block((-.22, .20, .017), (.15, .20, .022), mat('book', '#16324f', .5), .2, .004); block((-.22, .20, .017), (.146, .204, .016), paper, .2, .001)
    o = turned((0, 0, 0), ((0, 0), (.0012, 0), (.0045, .02), (.0055, .03), (.0055, .075), (.0062, .076), (.0062, .08), (.0055, .081), (.005, .135), (0, .137)), black, 32); o.rotation_euler = (math.pi / 2, 0, 1.0); o.location = (-.27, .17, .035)
    o = turned((0, 0, 0), ((.0064, .074), (.0066, .076), (.0066, .081), (.0064, .083)), brass, 32); o.rotation_euler = (math.pi / 2, 0, 1.0); o.location = (-.27, .17, .035)
    lamp('AREA', (-1.6, -1.2, 1.5), (0, .2, 0), 9 if lit else 5, '#8fb0ff', 1.2); lamp('AREA', (.2, -1.8, 1.3), (0, .3, .1), 5 if lit else 1.5, '#ffc995', .8)
    camera_at((.02, -2.35, .72), (.02, .5, .22), 50, 0, (0, .45, .15), 4); bloom(.3)
    render(path(), SAMPLES, exposure=.6)

def draw_note(image):
    """A made-up banknote: borders, a round picture with a building, and a big one in each corner."""
    import numpy as np
    W, H = image.size; y, x = np.mgrid[0:H, 0:W]; p = np.ones((H, W, 4), np.float32); base = np.array((.62, .68, .55)); ink = np.array((.10, .20, .14)); a = np.zeros((H, W), np.float32)
    def box(x0, y0, x1, y1, v=1): a[int(y0):int(y1), int(x0):int(x1)] = v
    box(14, 14, W - 14, H - 14); box(20, 20, W - 20, H - 20, 0); box(26, 26, W - 26, H - 26, .55); box(34, 34, W - 34, H - 34, .12)
    wave = (np.sin(x / 7 + np.sin(y / 11) * 2) * np.sin(y / 5) > .55) & (x > 34) & (x < W - 34) & (y > 34) & (y < H - 34); a[wave] = .24
    e = ((x - W / 2) / 88) ** 2 + ((y - H / 2) / 104) ** 2; a[e < 1] = .95; a[e < .90] = .22
    for k in range(5): box(W / 2 - 46 + k * 21, H / 2 - 46, W / 2 - 36 + k * 21, H / 2 + 20, .85) # columns
    box(W / 2 - 58, H / 2 - 58, W / 2 + 58, H / 2 - 46, .85); box(W / 2 - 56, H / 2 + 20, W / 2 + 56, H / 2 + 28, .85)
    for k in range(26): box(W / 2 - 56 + k * 2.15, H / 2 + 28 + k, W / 2 + 56 - k * 2.15, H / 2 + 29 + k, .85)
    for cx in (84, W - 84):
        for cy in (76, H - 76):
            q = ((x - cx) / 40) ** 2 + ((y - cy) / 32) ** 2; a[q < 1] = .8; a[q < .8] = .05; box(cx - 5, cy - 19, cx + 5, cy + 19, .95); box(cx - 13, cy - 22, cx + 13, cy - 16, .95); box(cx - 12, cy + 9, cx - 4, cy + 14, .95)
    for k in range(3): box(150, H / 2 - 30 + k * 26, W / 2 - 104, H / 2 - 22 + k * 26, .6); box(W / 2 + 104, H / 2 - 30 + k * 26, W - 150, H / 2 - 22 + k * 26, .6)
    p[..., :3] = base * (1 - a[..., None]) + ink * a[..., None]; image.pixels.foreach_set(p.ravel()); image.update()

def public(lit):
    """The balcony above the trading floor, with the bell. The boards and the floor light up. The app writes the company's name on the big board."""
    reset(); MATS.clear(); R = random.Random(5); w = bpy.data.worlds.new('w'); bpy.context.scene.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs['Color'].default_value = hexc('#1a2438'); w.node_tree.nodes['Background'].inputs['Strength'].default_value = .25 if lit else .3
    brass = mat('brass', '#d0a355', .16, metal=1); dark = mat('hall', '#1a2030', .6); stone = mat('marble', '#77705f', .35, noise=.18, nscale=.8); floor = mat('floor', '#15181f', .12, spec=.8); screen = mat('screen', '#0a1220', .2); rail = wood('rail', '#2a130a', '#5a2f18'); steel = mat('steel', '#22262e', .4, metal=.6)
    blue, green, red, gold = (mat(k, c, .4, emit=1) for k, c in (('blue', '#3f86ff'), ('green', '#38d087'), ('red', '#ff5a5a'), ('gold', '#ffb347')))
    for q, p in ((blue, 3), (green, 3), (red, 2.6), (gold, 3)): glow(q, p if lit else .3)
    G = Geo(); G.flat(floor, -9, 0, 9, 40, -6); G.box(stone, -9, 38, -6, 9, 39, 16); G.box(stone, -10, 0, -6, -9, 40, 16); G.box(stone, 9, 0, -6, 10, 40, 16); G.box(dark, -10, 0, 16, 10, 40, 17)
    for k in range(5): G.box(gold, -6, 6 + k * 7, 15.9, 6, 6.25 + k * 7, 15.98)
    for k in range(6):
        for x in (-9, 8.4): G.box(stone, x, 4 + k * 6.4, -6, x + .6, 5.4 + k * 6.4, 16)
    for x in (-8.4, -6.4, 5.7, 7.7): G.box(stone, x, 37.4, -6, x + .7, 38, 16)
    # the big board and two rows of small ones
    G.box(steel, -5.3, 36.4, 1.4, 5.3, 37.2, 9.6); G.box(screen, -5, 36.3, 1.7, 5, 36.4, 9.3)
    for x in (-5.05, 5.0): G.box(gold, x, 36.28, 1.65, x + .05, 36.3, 9.35)
    for z in (1.65, 9.3): G.box(gold, -5.05, 36.28, z, 5.05, 36.3, z + .05)
    for side in (-1, 1):
        for k in range(5):
            y = 8 + k * 6; x = side * 8.3; G.box(steel, x - .1, y, 1, x + .1, y + 4.6, 4.2); X = x - side * .12; v, col = 1.6 + R.random(), green
            for q in range(22):
                v = min(3.8, max(1.3, v + R.uniform(-.25, .29 if col is green else .16))); G.box(col, min(X, X - side * .02), y + .25 + q * .19, 1.25, max(X, X - side * .02), y + .36 + q * .19, v)
    # posts where the traders work
    for px in (-4.6, 4.6):
        for py in (11, 19, 27, 34):
            G.cyl(steel, px, py, -6, -4.8, 2.1, 28); G.cyl(rail, px, py, -4.8, -4.65, 2.25, 28); G.cyl(steel, px, py, -4.65, -1.4, .35, 16)
            for a in range(10):
                t = 2 * math.pi * a / 10; c, s = math.cos(t), math.sin(t); r = 1.55; W2 = .42; m = R.choice((blue, blue, green, gold))
                G.quad(steel, *[(px + c * r * .97 - s * u, py + s * r * .97 + c * u, z) for u, z in ((-W2, -3.4), (W2, -3.4), (W2, -2.5), (-W2, -2.5))])
                for line in range(4): L = R.uniform(.1, .7); z = -3.28 + line * .19; G.quad(m, *[(px + c * r - s * u, py + s * r + c * u, z + dz) for u, dz in ((-W2 + .06, 0), (-W2 + .06 + L, 0), (-W2 + .06 + L, .07), (-W2 + .06, .07))])
            G.cyl(steel, px, py, -1.4, -1.15, 1.3, 28); G.cyl(blue, px, py, -1.5, -1.4, 1.34, 28)
    G.build('hall')
    for x in (-5, 5):
        for y in (9, 18, 27): lamp('AREA', (x, y, 15.6), (x, y, 0), 1500 if lit else 260, '#ffdcae', 2.4)
    lamp('AREA', (0, 30, 14), (0, 38, 5), 1500 if lit else 300, '#ffcf96', 6, 1)
    # the balcony: a wooden rail, brass posts and the bell
    block((0, 1.5, -.02), (6, .26, .07), rail, 0, .02); block((0, 1.5, -1.05), (6, .06, .05), brass, 0, .01)
    for k in range(-14, 15): o = turned((k * .19, 1.5, -1.05), ((.012, 0), (.012, 1.0)), brass, 16)
    bx = 0; bz = .02
    for s in (-1, 1): block((bx + s * .26, 1.5, bz + .30), (.035, .05, .6), brass, 0, .008)
    block((bx, 1.5, bz + .61), (.60, .06, .045), brass, 0, .01); block((bx, 1.5, bz + .015), (.62, .16, .03), rail, 0, .008)
    turned((bx, 1.5, bz + .20), ((.205, 0), (.212, .006), (.20, .03), (.165, .09), (.14, .17), (.125, .25), (.10, .30), (.05, .33), (.018, .34), (.018, .39)), brass); turned((bx, 1.5, bz + .20), ((.20, .002), (.15, .09), (.12, .24), (0, .30)), mat('inside', '#5a4320', .4, metal=.8))
    bpy.ops.mesh.primitive_uv_sphere_add(radius=.034, location=(bx, 1.5, bz + .185)); o = bpy.context.object; o.data.materials.append(brass); bpy.ops.object.shade_smooth()
    lamp('SPOT', (-.8, -.2, 2.2), (0, 1.5, .3), 160 if lit else 60, '#ffd9a6', 40); lamp('AREA', (1.6, .4, 1.2), (0, 1.5, .3), 12 if lit else 3, '#7fa8ff', .6)
    camera_at((0, -1.35, .78), (0, 12, -.2), 28, 0, (0, 2.6, .4), 4); bloom(.3)
    render(path(), SAMPLES, exposure=.5)

def path(): return os.path.join(os.path.abspath(sys.argv[1]), sys.argv[2] + '-' + sys.argv[3] + '.png')
if __name__ == '__main__':
    os.makedirs(sys.argv[1], exist_ok=True); globals()[sys.argv[2]](sys.argv[3] == 'lit'); print('DONE', path())
