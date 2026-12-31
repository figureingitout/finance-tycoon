# More pictures of fancy things, up to what a trillionaire would buy. Everything is made from scratch and looks like no real product.
# Usage: fancy_more.py <folder> <thing> ...   (WIDE, HIGH and SAMPLES from the environment)
import fancy
from fancy import *
fancy.THINGS.clear()

SUN = ('SUN', (0, 0, 4), (2.5, 10, 0), 3.0, '#ffd2ac')

def palm(x, y, z, h, lean, bark, leaf, seed=1):
    R = random.Random(seed); way = [V((x + lean * (k / 8) ** 2, y, z + h * k / 8)) for k in range(9)]; tube(way, h * .022, bark); top = way[-1]
    for i in range(13):
        a = 2 * math.pi * i / 13 + R.uniform(-.15, .15); L = h * R.uniform(.38, .48); up = R.uniform(.25, .6); d = V((math.cos(a), math.sin(a), 0)); n = V((-math.sin(a), math.cos(a), 0)); v, f = [], []
        for k in range(9): t = k / 8; p = top + d * L * t + V((0, 0, L * (up * t - 1.25 * t * t))); w = L * .13 * math.sin(math.pi * min(1, t + .12)) ** .7 + .001; v += [p - n * w - V((0, 0, w * .5)), p, p + n * w - V((0, 0, w * .5))]
        for k in range(8): f += [(3 * k, 3 * k + 1, 3 * k + 4, 3 * k + 3), (3 * k + 1, 3 * k + 2, 3 * k + 5, 3 * k + 4)]
        mesh('leaf', v, f, leaf)

def stars(n=900, seed=2, size=1.0, power=5, away=1500):
    R = random.Random(seed); m = mat('star', '#ffffff', .5, emit=power); v, f = [], []
    for _ in range(n):
        d = V((R.gauss(0, 1), R.gauss(0, 1), R.gauss(0, 1))).normalized(); s = away * .0011 * size * R.uniform(.3, 1) ** 2; u = d.orthogonal().normalized(); w = d.cross(u); p = d * away; k = len(v); v += [p + u * s, p + w * s, p - u * s, p - w * s]; f.append((k, k + 1, k + 2, k + 3))
    mesh('stars', v, f, m, False)

def earth(at, r, turn=(0, 0, 0)):
    """The planet: oceans, land and clouds, with a thin blue edge of air."""
    m = bpy.data.materials.new('earth'); m.use_nodes = True; t = m.node_tree; b = t.nodes['Principled BSDF']; b.inputs['Roughness'].default_value = .55; N = lambda k: t.nodes.new('ShaderNode' + k)
    c = N('TexCoord'); land, cloud = N('TexNoise'), N('TexNoise'); land.inputs['Scale'].default_value = 1.6; land.inputs['Detail'].default_value = 12; land.inputs['Roughness'].default_value = .55; cloud.inputs['Scale'].default_value = 3.4; cloud.inputs['Detail'].default_value = 14; cloud.inputs['Roughness'].default_value = .62; cloud.inputs['Distortion'].default_value = 1.1
    for q in (land, cloud): t.links.new(c.outputs['Normal'], q.inputs['Vector'])
    ramp = N('ValToRGB'); e = ramp.color_ramp.elements; e[0].position = .50; e[0].color = hexc('#0a2c66'); e[1].position = .53; e[1].color = hexc('#4a6b34'); q = e.new(.66); q.color = hexc('#a08a55'); t.links.new(land.outputs['Fac'], ramp.inputs['Fac'])
    white = N('ValToRGB'); e = white.color_ramp.elements; e[0].position = .50; e[1].position = .68; t.links.new(cloud.outputs['Fac'], white.inputs['Fac']); mix_ = N('MixRGB'); mix_.inputs['Color2'].default_value = (.93, .95, .98, 1); t.links.new(white.outputs['Color'], mix_.inputs['Fac']); t.links.new(ramp.outputs['Color'], mix_.inputs['Color1']); t.links.new(mix_.outputs['Color'], b.inputs['Base Color'])
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r, location=at, rotation=turn, segments=192, ring_count=96); o = bpy.context.object; o.data.materials.append(m); [setattr(q, 'use_smooth', True) for q in o.data.polygons]
    a = bpy.data.materials.new('air'); a.use_nodes = True; t = a.node_tree; t.nodes.clear(); N = lambda k: t.nodes.new('ShaderNode' + k); out, add, em, tr, lw, pw = N('OutputMaterial'), N('MixShader'), N('Emission'), N('BsdfTransparent'), N('LayerWeight'), N('Math')
    em.inputs['Color'].default_value = hexc('#6db4ff'); em.inputs['Strength'].default_value = 1.1; lw.inputs['Blend'].default_value = .5; pw.operation = 'PINGPONG'; pw.operation = 'POWER'; pw.inputs[1].default_value = 5; t.links.new(lw.outputs['Facing'], pw.inputs[0]); t.links.new(pw.outputs[0], add.inputs['Fac']); t.links.new(tr.outputs[0], add.inputs[1]); t.links.new(em.outputs[0], add.inputs[2]); t.links.new(add.outputs[0], out.inputs['Surface'])
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r * 1.008, location=at, segments=192, ring_count=96); o = bpy.context.object; o.data.materials.append(a); [setattr(q, 'use_smooth', True) for q in o.data.polygons]

def cloth(a, b, c, belly, sail, d=None, seams=(.2, .4, .6, .8)):
    """A sail between its lower corners and its head, or its two upper corners."""
    n, k = 26, 34; v, f = [], []; d = d or c
    for j in range(k + 1):
        t = j / k; p, q = a.lerp(c, t), b.lerp(d, t)
        for i in range(n + 1): u = i / n; v.append(p.lerp(q, u) + V((0, belly * math.sin(math.pi * u ** .8) * (.45 + .55 * math.sin(math.pi * min(1, t + .15))), 0)))
    for j in range(k):
        for i in range(n): f.append((j * (n + 1) + i, j * (n + 1) + i + 1, (j + 1) * (n + 1) + i + 1, (j + 1) * (n + 1) + i))
    mesh('sail', v, f, sail); line = mat('seam', '#cfc8ba', .8)
    for t in seams: tube(v[int(t * k) * (n + 1):int(t * k) * (n + 1) + n + 1], .012 * max(1, (b - a).length / 10), line)

def sailcloth():
    m = mat('sail', '#f4efe4', .85); m.node_tree.nodes['Principled BSDF'].inputs['Subsurface Weight'].default_value = .25; return m

# ---- Boats -----------------------------------------------------------------------------------------------

@thing
def waterbike():
    sea(24, .10, 4, view=(-.7, .8)); M = boat_mats(); red = paint('hullpaint', '#c2341d', .14, 0); L = 3.4; before = set(bpy.data.objects)
    tree, edge, at = hull(L, 1.15, .26, .16, red, .80, .16, .40, .92, M['dark'], .10, .75, M['white'])
    loft('deck', [(.10, .44, .16, .42), (.7, .47, .16, .60), (1.5, .45, .17, .72), (2.1, .42, .20, .90), (2.6, .33, .24, .80), (3.05, .17, .30, .60), (3.28, .04, .38, .50)], M['white'], 56, 60, 3.2)
    loft('nose', [(1.75, .24, .74, .98), (2.1, .33, .70, 1.10), (2.5, .27, .66, 1.00), (2.98, .10, .50, .66)], red, 48, 40, 2.6); loft('seat', [(.35, .18, .6, .84), (.6, .22, .6, .93), (1.2, .21, .66, .96), (1.75, .17, .72, 1.00)], M['dark'], 48, 40, 3.5); block((.95, 0, .945), (.9, .06, .02), red, edge=.008)
    tube([V((2.1, 0, 1.05)), V((1.92, 0, 1.22))], .045, M['dark']); tube([V((1.78, -.36, 1.24)), V((1.92, -.12, 1.24)), V((1.92, .12, 1.24)), V((1.78, .36, 1.24))], .018, M['chrome']); [cylinder((1.76, s * .33, 1.24), .026, .14, M['dark'], 'Y') for s in (-1, 1)]
    loft('screen', [(2.0, .16, 1.04, 1.24), (2.12, .18, 1.02, 1.24), (2.35, .14, .98, 1.08)], M['glass'], 32, 16, 3); block((-.02, 0, .30), (.35, .8, .05), M['dark'], edge=.02)
    for s in (-1, 1): tube([V((2.3, s * .30, 1.02)), V((2.2, s * .44, 1.08))], .015, M['dark']); block((2.18, s * .47, 1.09), (.05, .12, .08), M['white'], edge=.02); patch(tree, .3, 2.9, .12, .17, s, M['white'], up=.12, round_=0, nx=50, out=.006)
    grouped(set(bpy.data.objects) - before, (0, math.radians(-3), 0), (0, 0, -.04)); lamp(*SUN); look_at_boat(L, .52, lens=86, eye=.34); bloom(.2)

@thing
def runabout():
    sea(60, .16, 5, view=(-.7, .8)); M = boat_mats(); L = 9.2; dark = wood('mahogany', '#5a1f0e', '#8f3a1a', .12); light = wood('mahogany2', '#7a3014', '#a9532a', .12); leather = mat('leather', '#8e1f1f', .45, noise=.08, nscale=6)
    for m in (dark, light): m.node_tree.nodes['Principled BSDF'].inputs['Coat Weight'].default_value = 1
    tree, edge, at = hull(L, 2.2, .92, .35, dark, .22, .10, .38, .86, light, .02, .6, M['white']); line = mat('caulk', '#e9d9b4', .6)
    def deck(x0, x1, y1=None, n=26):
        v, f = [], []
        for i in range(n + 1):
            x = x0 + (x1 - x0) * i / n; b, z = at(x); b = max(.01, b * .985)
            for k in range(13): u = k / 12 * 2 - 1; v.append((x, b * u, z + .09 * (1 - u * u) + .02))
        for i in range(n):
            for k in range(12): f.append((i * 13 + k, (i + 1) * 13 + k, (i + 1) * 13 + k + 1, i * 13 + k + 1))
        mesh('deck', v, f, light)
        for k in range(1, 12): tube([V(v[i * 13 + k]) + V((0, 0, .002)) for i in range(n + 1)], .006, line)
    deck(.05, 1.5); deck(2.9, 3.35); deck(4.75, L * .985)
    for x0, x1 in ((1.5, 2.9), (3.35, 4.75)): # Two cockpits with leather benches
        b, z = at((x0 + x1) / 2); block(((x0 + x1) / 2, 0, z - .30), (x1 - x0, b * 1.86, .04), M['teak'], edge=0); block((x0 + .38, 0, z - .12), (.55, b * 1.65, .22), leather, edge=.06); block((x0 + .10, 0, z + .10), (.14, b * 1.65, .50), leather, edge=.05)
        for i in range(-5, 6): tube([V((x0 + .175, i * b * .15, z - .05)), V((x0 + .175, i * b * .15, z + .32))], .006, dark)
        for s in (-1, 1): tube([V((x, s * at(x)[0] * .97, at(x)[1] + .04)) for x in (x0 + (x1 - x0) * i / 12 for i in range(13))], .028, dark)
    b, z = at(4.75); v = [(4.85, -b * .8, z + .08), (4.85, b * .8, z + .08), (4.60, b * .74, z + .50), (4.60, -b * .74, z + .50)]; mesh('pane', v, [(0, 1, 2, 3)], M['glass'], False); tube([V(p) for p in v], .016, M['chrome'], True); tube([V((4.85, 0, z + .09)), V((4.6, 0, z + .5))], .012, M['chrome'])
    o = ring((4.35, .42, z + .20), .19, .016, M['dark'], 'X'); [tube([V((4.35, .42, z + .20)), V((4.35, .42 + math.cos(a) * .19, z + .20 + math.sin(a) * .19))], .01, M['chrome']) for a in (.5, 2.6, 4.7)]
    tube([V((L * .985, 0, at(L * .95)[1] + .1)), V((L * .97, 0, .35))], .022, M['chrome']); cylinder((L * .90, 0, at(L * .9)[1] + .17), .05, .10, M['chrome'], 'Z', .02); o = ball((6.3, 0, at(6.3)[1] + .22), .10, M['chrome']); o.scale = (1.5, 1, 1); [tube([V((x, 0, at(x)[1] + .1)), V((x, 0, at(x)[1] + h))], .014, M['chrome']) for x, h in ((L * .955, .45), (.25, .8))]
    for s in (-1, 1): patch(tree, .02, L * .96, .30, .345, s, M['white'], round_=0, up=.10, nx=80, out=.006); tube(edge[(s + 1) // 2], .022, M['chrome'])
    flag = mat('flag', '#1f3f86', .8); mesh('flag', [(.24, 0, 1.35), (-.35, .06, 1.33), (-.35, -.04, 1.68), (.24, 0, 1.70)], [(0, 1, 2, 3)], flag, False)
    lamp(*SUN); look_at_boat(L, .55, lens=84, eye=.46); bloom(.2)

@thing
def catamaran():
    sea(130, .35, 7, view=(-.45, .9)); M = boat_mats(); L = 24; w = 4.4; sail = sailcloth(); before = set(bpy.data.objects); trees = []
    for s in (-1, 1): a = set(bpy.data.objects); tree, edge, at = hull(L, 2.3, 2.2, .8, M['white'], .12, .05, .42, .8, M['teak'], .04, .45, M['navy']); trees.append(tree); [setattr(o, 'location', V((0, s * w, 0))) for o in set(bpy.data.objects) - a if o.name.split('.')[0] in ('hull', 'deck', 'tube', 'patch')]
    z = 1.6; block((9.0, 0, z + .3), (14.5, w * 2, .7), M['white'], edge=.25); block((2.8, 0, z + .68), (3.4, w * 1.8, .06), M['teak'], edge=.01); net = mat('net', '#d5d2c8', .9)
    for i in range(24): tube([V((16.2, -w + .9 + i * (2 * w - 1.8) / 23, z + .55)), V((20.6, -w + .9 + i * (2 * w - 1.8) / 23, z + .55))], .012, net); i < 14 and tube([V((16.2 + i * .33, -w + .9, z + .55)), V((16.2 + i * .33, w - .9, z + .55))], .012, net)
    tube([V((20.8, -w, z + .6)), V((20.8, w, z + .6))], .14, M['white']); house(M, 4.6, 14.6, w * .92, z + .6, z + 2.9, 2.6, warm=1.4, glass=(.32, .84)); slab(M, 1.2, 12.6, w * .96, z + 2.9, .22)
    block((6.2, 0, z + 3.35), (2.6, w * 1.0, .5), M['white'], edge=.15); block((6.2, 0, z + 3.65), (2.4, w * .9, .14), M['cushion'], edge=.06); [tube([V((1.7, s * w * .85, z + .6)), V((1.7, s * w * .85, z + 2.9))], .07, M['white']) for s in (-1, 1)]
    for s in (-1, 1): h = z + .15; mesh('win', [(5 + (12 * i / 20), s * (w + 1.17 - .03 * abs(i - 9) * .3), h + (.45 if k else 0)) for i in range(21) for k in range(2)], [(2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1) for i in range(20)], M['glass'])
    mx, mh = 12.4, 29; tube([V((mx, 0, z + 2.9)), V((mx - .8, 0, z + mh))], .16, M['chrome']); tube([V((mx, 0, z + 4.2)), V((3.2, 1.2, z + 4.3))], .16, M['chrome'])
    cloth(V((mx - .1, 0, z + 4.4)), V((3.3, 1.2, z + 4.5)), V((mx - .75, 0, z + mh - .3)), 1.3, sail, V((mx - 2.6, .3, z + mh - .6))); cloth(V((20.8, 0, z + 1.2)), V((10.6, 2.2, z + 3.6)), V((mx - .5, 0, z + mh * .86)), 1.7, sail)
    for p in (V((20.8, 0, z + .7)), V((9.8, -w - .8, z + .8)), V((9.8, w + .8, z + .8))): tube([p, V((mx - .75, 0, z + mh))], .02, M['chrome'])
    grouped([o for o in set(bpy.data.objects) - before], (math.radians(-2.5), 0, 0)); lamp('SUN', (0, 0, 9), (3, 8, -5), 3.2, '#ffc08a'); camera_at((L * .5 + 25, -41, 4.4), (L * .46, 0, 13.6), 46); bloom(.2)

@thing
def threemaster():
    sea(360, .6, 8, view=(-.4, .9)); M = boat_mats(); L = 88; sail = sailcloth(); before = set(bpy.data.objects)
    tree, edge, at = hull(L, 13, 4.6, 2.6, M['navy'], .30, .16, .42, .78, M['teak'], .10, .7, M['under']); z = 4.3
    for s in (-1, 1): patch(tree, .3, L * .97, 3.9, 4.2, s, M['white'], round_=0, up=1.0, nx=110, out=.04); [patch(tree, x, x + 1.3, 2.5, 3.2, s, M['glass'], nx=6, nz=6, out=.04, round_=.45) for x in range(16, 66, 3)]
    house(M, 14, 34, 4.4, z, z + 2.5, 2.5, warm=1.7); slab(M, 10, 32, 4.6, z + 2.5, .24); house(M, 18, 28, 3.2, z + 2.74, z + 4.9, 2.2, warm=1.7, seed=3); house(M, 46, 58, 3.5, z, z + 2.0, 2.0, warm=1.7, seed=5)
    for k, (mx, h) in enumerate(((23, 45), (42, 50), (62, 46))):
        tube([V((mx, 0, z)), V((mx - .6, 0, z + h))], .42, M['white'])
        for j in range(5): # Five sails on each mast, between curved yards
            z0, z1 = z + 8.0 + (h - 9) * j / 5, z + 8.0 + (h - 9) * (j + 1) / 5 - .35; w0, w1 = 9.6 - .95 * j, 9.6 - .95 * (j + 1); d = V((.82, .57, 0)); c = V((mx - .3, 0, 0)); up = lambda q: V((0, 0, q))
            cloth(c + d * w0 + up(z0), c - d * w0 + up(z0), c + d * w1 + up(z1), -1.9, sail, c - d * w1 + up(z1), (.5,)); tube([c + d * (w0 * (1 - 2 * i / 12)) + up(z0) + V((0, -1.2 * math.sin(math.pi * i / 12), 0)) for i in range(13)], .13, M['white'])
    jib = lambda x0, x1, zt: cloth(V((x0, 0, z + 3)), V((x1, 1.6, z + 5)), V((62.3, 0, zt)), 1.4, sail)
    jib(L + 5, 68, z + 40); tube([V((L * .93, 0, z + 1.6)), V((L + 7, 0, z + 3.2))], .28, M['white']); [tube([V((L + 6.6, 0, z + 3.1)), V((61.4, 0, z + 45))], .04, M['chrome'])]
    rail(edge[0][4:], 1.0, M['chrome'], 2.4, 3, .03); rail(edge[1][4:], 1.0, M['chrome'], 2.4, 3, .03); block((-1.5, 0, 1.2), (4.5, 10, .3), M['teak'], edge=.05)
    grouped(set(bpy.data.objects) - before, (math.radians(-4), 0, 0)); lamp('SUN', (0, 0, 9), (3, 8, -5), 3.2, '#ffc08a'); camera_at((L * .5 + 78, -128, 11), (L * .5, 0, 23), 50); bloom(.2)

def chopper(at, turn, M, k=1.0):
    """A small helicopter that stands on a deck."""
    before = set(bpy.data.objects); b = M['navy']; loft('cab', [(-1.6, .4, .9, 2.0), (-.4, .95, .5, 2.2), (1.2, 1.0, .45, 2.15), (2.4, .7, .5, 1.5), (3.0, .2, .7, 1.0)], b, 40, 40, 2.6); loft('win', [(.6, 1.02, 1.2, 2.0), (1.4, .98, 1.15, 1.98), (2.3, .74, 1.1, 1.55)], M['glass'], 40, 24, 3); loft('boom', [(-7, .12, 1.7, 1.95), (-1.2, .36, 1.3, 2.05)], b, 24, 16); foil('fin', (-6.4, 0, 1.8), (-7.1, 0, 3.2), 1.0, .6, .3, b); cylinder((.3, 0, 2.5), .12, .7, M['chrome'])
    for i in range(4): a = math.pi / 2 * i + .4; tube([V((.3, 0, 2.85)), V((.3 + math.cos(a) * 5.4, math.sin(a) * 5.4, 2.75))], .10, M['dark'])
    for s in (-1, 1): tube([V((-1.6, s * 1.1, .08)), V((2.4, s * 1.1, .08))], .07, M['chrome']); [tube([V((x, s * 1.1, .1)), V((x, s * .6, .7))], .06, M['chrome']) for x in (-.8, 1.5)]
    g = grouped(set(bpy.data.objects) - before, (0, 0, turn), at); g.scale = (k, k, k)

@thing
def explorer():
    sea(480, .7, 11, view=(-.7, .8)); M = boat_mats(); L = 108; M['steel'] = paint('steel', '#46525f', .30, .1); orange = paint('orange', '#d9641e', .3, 0)
    tree, edge, at = hull(L, 19, 7.4, 3.6, M['steel'], .55, .07, .56, .95, M['teak'], .14, .8, M['under']); z = 6.5; h = 2.9
    for s in (-1, 1): patch(tree, .3, L * .97, 6.3, 6.55, s, M['white'], round_=0, up=3.2, nx=110, out=.05); [patch(tree, x, x + 1.9, 3.8, 5.0, s, M['glass'], nx=6, out=.05, round_=.3, up=.05) for x in range(12, 88, 5)]
    for k, (a, b, w) in enumerate(((36, 90, .92), (42, 88, .84), (50, 86, .74), (58, 82, .58))): house(M, a, b, 9.5 * w, z, z + h, 1.2, warm=2.2, seed=k + 2, nose=.86, glass=(.34, .80)); slab(M, a - 5, b - .6, 9.5 * w * 1.03, z + h, .3, nose=.9); z += h + .3
    x = 68; turned((x, 0, z), [(0, 0), (1.6, 0), (1.0, 3), (.5, 7), (0, 7)], M['steel'], 32); block((x, 0, z + 3.6), (.8, 8, .3), M['white'], edge=.05); [ball((x, y, z + 4.8), 1.15, M['white']) for y in (-3, 3)]; tube([V((x, 0, z + 7)), V((x, 0, z + 12))], .08, M['white'])
    d = at(18)[1]; block((11, 0, d + .35), (22, 17.4, .5), M['dark'], edge=.1); ring((11, 0, d + .64), 6.2, .14, M['white'], squash=.2); [block((11, y, d + .62), (4.6, .5, .04), M['white'], edge=0) for y in (-1.5, 1.5)]; block((11, 0, d + .62), (.5, 3, .04), M['white'], edge=0); chopper((11, 0, d + .62), .5, M, 1.25)
    tube([V((28, -6, d)), V((28, -6, d + 7))], .55, orange); tube([V((28, -6, d + 6.8)), V((17, -7.4, d + 12))], .34, orange); tube([V((17, -7.4, d + 12)), V((17, -7.4, d + 6))], .05, M['dark'])
    block((33, -7.0, d + 1.2), (7, 2.6, 1.6), orange, edge=.5); block((33, -7.0, d + 2.2), (3, 2.0, .9), M['glass'], edge=.3); rail(edge[0][56:] + edge[1][:55:-1], 1.1, M['white'], 2.4, 3, .03)
    lamp(*SUN); look_at_boat(L, 9.5, lens=76, eye=.15); bloom(.25)

@thing
def submarine():
    """A small submarine with a clear dome, under water between corals."""
    sky('#0a4f78', '#0f7ba6', '#6fd3e8', 1.0); M = boat_mats(); yellow = paint('yellow', '#e9b21c', .2, 0); sand = mat('sand', '#c9b98f', .95, noise=.25, nscale=.8, bump=.3); R = random.Random(6); v = []
    for i in range(81):
        for k in range(81): x, y = (i / 80 - .5) * 70, (k / 80 - .35) * 90; v.append((x, y, -2.6 + .35 * math.sin(x * .5 + y * .2) + .25 * math.sin(y * .7) + .05 * max(0, y - 6) + .02 * max(0, abs(x) - 6) ** 1.6))
    mesh('floor', v, [(i * 81 + k, (i + 1) * 81 + k, (i + 1) * 81 + k + 1, i * 81 + k + 1) for i in range(80) for k in range(80)], sand); before = set(bpy.data.objects)
    glass = mat('dome', '#ffffff', 0, trans=1); glass.node_tree.nodes['Principled BSDF'].inputs['IOR'].default_value = 1.06; bpy.ops.mesh.primitive_uv_sphere_add(radius=1.25, location=(.6, 0, .35), segments=96, ring_count=48); o = bpy.context.object; o.data.materials.append(glass); [setattr(q, 'use_smooth', True) for q in o.data.polygons]
    ring((.6, 0, .35), 1.27, .09, M['chrome'], 'X').location = (.05, 0, .35); loft('back', [(-2.2, .35, -.1, .7), (-1.6, .95, -.45, 1.15), (-.6, 1.2, -.75, 1.45), (0, 1.14, -.75, 1.45)], yellow, 64, 50, 2.4)
    for s in (-1, 1):
        loft('float', [(-2.4, .10, -.95, -.6), (-1.9, .36, -1.25, -.35), (0, .44, -1.32, -.28), (1.6, .38, -1.25, -.38), (2.2, .10, -.95, -.65)], yellow, 48, 60, 2.2).location = (0, s * 1.28, 0); [tube([V((x, s * 1.2, -.5)), V((x, s * .85, .1))], .09, M['chrome']) for x in (-1.2, .2)]
        nz = turned((-1.7, s * 1.45, .55), [(.30, -.28), (.36, -.2), (.36, .2), (.30, .28)], M['dark'], 48); nz.rotation_euler = (0, math.pi / 2, 0); [tube([V((-1.7, s * 1.45, .55)), V((-1.7, s * 1.45 + math.cos(a) * .3, .55 + math.sin(a) * .3))], .035, M['chrome']) for a in (.3, 2.4, 4.5)]; block((-1.4, s * 1.1, .55), (.3, .5, .1), yellow, edge=.03)
        cylinder((1.55, s * 1.28, -.18), .16, .22, M['dark'], 'X', .03); cylinder((1.67, s * 1.28, -.18), .13, .02, mat('beam', '#fff3d2', .3, emit=26), 'X'); lamp('SPOT', (1.8, s * 1.28, -.18), (9, s * 1.9, -2.2), 900, '#fff0cc', 40)
    for y in (-.45, .45): block((.35, y, -.35), (.5, .5, .14), M['cushion'], edge=.05); block((.10, y, .05), (.14, .5, .8), M['cushion'], edge=.05); person((.40, y, -.42), mat('coat%d' % (y > 0), '#1e3e6e' if y > 0 else '#a23b2c', .8), mat('skin', '#c49270', .6), 1.25)
    block((1.15, 0, -.32), (.3, 1.0, .3), M['dark'], edge=.06); block((1.0, 0, -.16), (.03, .8, .16), mat('screens', '#5fd0ff', .3, emit=2), edge=0); cylinder((-.9, 0, 1.55), .42, .3, yellow, 'Z', .05); grouped(set(bpy.data.objects) - before, (0, math.radians(-3), 0), (0, 0, .5))
    for i in range(46):
        c = mat('coral%d' % (i % 5), ('#d9566b', '#e38b3f', '#8d4fae', '#d8c04a', '#4a9f8c')[i % 5], .8, noise=.1); x, y = R.uniform(-15, 15), R.uniform(-1, 20)
        if abs(x) < 3.6 and y < 3 or (y < 1.5 and x > 0): continue
        z = -2.6 + .05 * max(0, y - 6)
        if i % 3: [tube([V((x, y, z)), V((x + math.cos(a) * .25, y + math.sin(a) * .25, z + .5)), V((x + math.cos(a) * .55, y + math.sin(a) * .55, z + R.uniform(.9, 1.7)))], .07, c) for a in (2 * math.pi * q / 7 for q in range(7))]
        else: o = ball((x, y, z + .2), R.uniform(.4, .9), c); o.scale = (1, 1, .7)
    fish = mat('fish', '#f2b23c', .4)
    for i in range(34): x, y, z = R.uniform(-7, 5), R.uniform(3.5, 9), R.uniform(.6, 4.2); o = loft('fish', [(-.26, .01, -.12, .12), (-.16, .012, -.02, .02), (-.05, .05, -.10, .10), (.12, .05, -.09, .09), (.22, .01, -.02, .02)], fish, 14, 12, 2); o.location = (x, y, z); o.rotation_euler = (0, R.uniform(-.2, .2), R.uniform(-.4, .4)); o.scale = (1.3,) * 3
    bubble = mat('bubble', '#dff6ff', .1, alpha=.45); [ball((-2.4 - R.uniform(0, 1.2), R.uniform(-1.2, 1.2), R.uniform(.8, 4.5)), R.uniform(.02, .08), bubble) for _ in range(40)]
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 10, 8)); o = bpy.context.object; o.scale = (120, 110, 40); w = bpy.data.materials.new('water'); w.use_nodes = True; t = w.node_tree; t.nodes.clear(); p, e = t.nodes.new('ShaderNodeVolumePrincipled'), t.nodes.new('ShaderNodeOutputMaterial'); p.inputs['Color'].default_value = hexc('#3aa6c8'); p.inputs['Density'].default_value = .035; p.inputs['Absorption Color'].default_value = hexc('#1f7fa8'); t.links.new(p.outputs[0], e.inputs['Volume']); o.data.materials.append(w)
    lamp('SUN', (0, 0, 9), (1.5, 2.5, 0), 5.0, '#c9f3ff'); lamp('AREA', (3, -7, 5), (0, 0, .5), 900, '#d8f6ff', 5); camera_at((6.2, -8.6, 1.9), (-.05, 0, .55), 62); bloom(.3)

@thing
def palaceship():
    sea(900, .8, 11, view=(-.7, .8)); L = 236; floors = [(.10 + .018 * k, .80 - .022 * k, .95 - .055 * k, .02 + .022 * k, 7 - .3 * k) for k in range(9)]; M, z, at = yacht(L, 33, 11, floors, 'white', 2.6)
    half, deck = at(L * .88); [(cylinder((L * x, 0, deck + 2.2), 9.5, .5, M['dark'], 'Z', .1), ring((L * x, 0, deck + 2.5), 7, .2, M['white'], squash=.2), cylinder((L * x, 0, deck + 1), 5, 2.4, M['white'])) for x in (.87,)]; chopper((L * .87, 0, deck + 2.5), .6, M, 1.6)
    green = mat('green', '#2f6b34', .9, noise=.3, nscale=.6); bark = mat('bark', '#6b5138', .9); d = 11 * .9
    block((L * .055, 0, d + .2), (L * .075, 24, .5), M['white'], edge=.15); block((L * .055, 0, d + .42), (L * .065, 19, .2), M['pool'], edge=.02)
    for k in range(1, 7): # Gardens on the terraces
        zz = d + (2.7 + .28) * k; x = L * (.02 + .022 * (k - 1)); [palm(x + 5 + 4 * i, s * (33 / 2 * (.95 - .055 * k) * .78), zz, 4.2, .4 * s, bark, green, k * 7 + i) for i in range(2) for s in (-1, 1)]; [block((x + 6, s * 33 / 2 * (.95 - .055 * k) * .92, zz + .5), (11, .9, .8), green, edge=.3) for s in (-1, 1)]
    x = L * .47; dome = mat('domeglass', '#8fd6e8', .05, emit=.5); o = ball((x + 14, 0, z - .5), 8, dome); o.scale = (1.5, 1, .7); [tube([V((x + 14 + 12.1 * math.cos(a) * math.cos(b), 8.1 * math.sin(a) * math.cos(b), z - .5 + 5.7 * math.sin(b))) for b in (math.pi / 2 * i / 10 for i in range(11))], .10, M['white']) for a in (2 * math.pi * j / 16 for j in range(16))]
    lamp(*SUN); look_at_boat(L, 19, lens=88, eye=.14); bloom(.25)

# ---- Cars ------------------------------------------------------------------------------------------------

@thing
def offroader():
    car_room(at=(6.6, -6.0, 1.75), look=(.05, 0, .92), lens=80); p = paint('paint', '#2f4a3a', .24, .35); b = mat('trimblack', '#0b0c0e', .45); g = mat('glass', '#05080c', .03, spec=1); rm = mat('rim', '#1c1e22', .3, metal=1); lm = mat('headlight', '#eaf3ff', .2, emit=14); tail = mat('taillight', '#ff1a12', .3, emit=9); ch = mat('chrome', '#d5d9de', .12, metal=1)
    o = loft('body', [(-2.35, .88, .55, 1.18), (-2.28, .94, .50, 1.22), (-1.0, .96, .48, 1.23), (.7, .96, .48, 1.23), (1.0, .95, .48, 1.21), (2.10, .93, .50, 1.14), (2.22, .88, .56, 1.08)], p, 88, 90, 9)
    for x in (-1.42, 1.45):
        for s in (-1, 1): cut(o, cylinder((x, s * 1.1, .43), .52, 1, b, 'Y'))
    o = solid(o); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get()); loft('inside', [(-2.2, .7, .45, 1), (2.1, .7, .45, 1)], b, 32, 10, 8)
    loft('cabin', [(-2.26, .80, 1.15, 1.88), (-2.18, .86, 1.15, 1.95), (0, .86, 1.15, 1.97), (.52, .84, 1.15, 1.93), (.72, .83, 1.15, 1.72), (.98, .82, 1.15, 1.20)], g, 80, 90, 8); loft('roof', [(-2.28, .82, 1.88, 1.95), (-2.1, .88, 1.89, 2.0), (.1, .88, 1.89, 2.02), (.50, .85, 1.88, 1.96)], p, 80, 60, 7)
    for s in (-1, 1):
        for x in (-2.18, -1.28, -.32, .62):
            top = V((x if x < .6 else .50, s * .872, 1.93)); low = V((x if x < .6 else .95, s * .872, 1.18)); d = (low - top); q = block((top + low) / 2, (.11 if x > -2 else .16, .03, d.length), p, 0, .01); q.rotation_euler = (0, math.atan2(-d.x, -d.z), 0)
        for x in (-1.42, 1.45):
            wheel(x, s * .80, .42, .30, s, rm, 6, .05); arc = [V((x + math.cos(a) * .55, s * .975, .43 + math.sin(a) * .55)) for a in (math.pi * i / 24 for i in range(-1, 26))]; tube(arc, .05, b)
        for x in (-1.0, -.30, .72): line_on(tree, [(x, 1.18), (x, .6)], s, b, .006)
        for x in (-.95, -.02): h = seen(tree, x + .10, 1.08, s); block(h + V((0, s * .02, 0)), (.18, .03, .035), ch, edge=.01)
        block((0, s * .98, .47), (1.75, .16, .06), b, edge=.02); block((.72, s * 1.04, 1.32), (.10, .18, .22), p, edge=.04); block((.78, s * .92, 1.26), (.05, .14, .04), b, edge=.01)
        cylinder((2.20, s * .66, .92), .135, .10, ch, 'X', .02); q = ball((2.245, s * .66, .92), .11, lm); q.scale = (.35, 1, 1); block((-2.36, s * .78, .95), (.05, .12, .26), tail, edge=.01); tube([V((-1.95, s * .74, 2.06)), V((.2, s * .74, 2.08))], .025, b); [block((x, s * .74, 2.03), (.06, .05, .08), b, edge=.01) for x in (-1.8, -.8, .1)]
    block((2.235, 0, .90), (.04, 1.04, .30), b, edge=.02); [block((2.265, 0, z), (.02, 1.0, .022), ch, edge=.005) for z in (.80, .87, .94, 1.01)]; block((2.30, 0, .56), (.16, 1.72, .20), b, edge=.05); block((-2.40, 0, .56), (.16, 1.72, .20), b, edge=.05); o = cylinder((-2.48, 0, 1.12), .42, .24, b, 'X', .06); block((1.45, 0, 1.235), (1.1, .7, .03), p, edge=.012)

@thing
def convertible():
    car_room(at=(6.0, -5.5, 1.75), look=(-.02, 0, .62), lens=80); body = [(-2.12, .72, .36, .80), (-1.96, .87, .24, .87), (-1.4, .93, .18, .91), (-.6, .91, .17, .86), (.3, .90, .17, .85), (1.0, .93, .17, .86), (1.5, .93, .18, .82), (1.95, .80, .20, .66), (2.18, .56, .25, .50)]
    p = paint('paint', '#e9e4d8', .2, .15); b = mat('trimblack', '#0b0c0e', .45); rm = mat('rim', '#c9ccd1', .2, metal=1); lm = mat('headlight', '#eaf3ff', .2, emit=14); tail = mat('taillight', '#ff1a12', .3, emit=9); tan = mat('tan', '#9a5a2c', .5, noise=.06, nscale=8); g = mat('glass2', '#9fb4c4', .02, alpha=.35, spec=1); ch = mat('chrome', '#d5d9de', .12, metal=1)
    o = loft('body', body, p, 72, 110, 3.1, 4.5)
    for x in (-1.32, 1.36):
        for s in (-1, 1): cut(o, cylinder((x, s * 1.08, .35), .38, 1, b, 'Y'))
    cut(o, block((-.30, 0, .92), (1.75, 1.36, 1.0), tan, 0, .14)); o = solid(o); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get())
    for s in (-1, 1):
        for x in (-1.32, 1.36): wheel(x, s * .72, .34, .25, s, rm, 14)
        line_on(tree, [(-.62, .82), (-.66, .5), (-.55, .27), (.62, .27), (.80, .5), (.74, .82)], s, b); line_on(tree, [(-.9, .2), (.9, .2)], s, b, .02); line_on(tree, [(-1.9, .62), (1.7, .62)], s, ch, .008)
        for zz, x0, x1, th in ((.63, 1.74, 2.0, .014), (.59, 1.78, 2.0, .008)): line_on(tree, [(x0, zz + .03), (x1, zz)], s, lm, th)
        block((-.35, s * .36, .47), (.55, .54, .20), tan, edge=.07); q = block((-.66, s * .36, .78), (.18, .52, .62), tan, edge=.07); q.rotation_euler = (0, -.18, 0); block((-.74, s * .36, 1.10), (.12, .26, .16), tan, edge=.05); [tube([V((-.555 - .05 * k, s * .36 + y, .56 + .1 * k)) for k in range(5)], .006, b) for y in (-.12, 0, .12)]
        q = loft('mirror', [(-.07, .02, -.02, .02), (0, .09, -.06, .06), (.09, .07, -.05, .05), (.13, .01, -.01, .01)], p, 24, 16); q.location = (.62, s * 1.0, .96)
    block((-1.02, 0, .72), (.5, 1.30, .30), tan, edge=.10); block((.44, 0, .78), (.22, 1.30, .22), b, edge=.07); block((-.35, 0, .52), (.8, .16, .22), b, edge=.04); o = ring((.20, .36, .90), .17, .018, b, 'X'); o.rotation_euler = (0, math.pi / 2 - .35, 0)
    v = [(.86, -.62, .84), (.86, .62, .84), (.42, .56, 1.22), (.42, -.56, 1.22)]; v = [V(q) for q in v]; mid = lambda a, c, t, out: a.lerp(c, t) + V((out * (1 - (2 * t - 1) ** 2), 0, 0)); low = [mid(v[0], v[1], t / 12, .16) for t in range(13)]; hi = [mid(v[3], v[2], t / 12, .14) for t in range(13)]; mesh('pane', low + hi, [(i, i + 1, 14 + i, 13 + i) for i in range(12)], g); tube(low + hi[::-1], .020, ch, True)
    h = [tree.ray_cast(V((-5, -.78 + 1.56 * k / 40, .74)), V((1, 0, 0)))[0] for k in range(41)]; tube([q for q in h if q], .014, tail)
    for zz, th, w in ((.28, .035, .62), (.35, .03, .5)): tube([q for q in (tree.ray_cast(V((5, -w + 2 * w * k / 30, zz)), V((-1, 0, 0)))[0] for k in range(31)) if q], th, b)

@thing
def hypercar():
    car_room(at=(6.0, -5.6, 1.05), look=(.12, 0, .55), lens=74); M = boat_mats()
    car([(-2.35, .82, .30, .72), (-2.15, .98, .16, .84), (-1.45, 1.02, .09, .90), (-.8, .90, .08, .74), (-.1, .84, .08, .62), (.6, .90, .08, .66), (1.35, 1.01, .08, .76), (1.85, .96, .08, .58), (2.25, .82, .09, .36), (2.45, .62, .11, .22)],
        [(-1.95, .28, .66, .86), (-1.2, .50, .62, .98), (-.45, .60, .56, 1.05), (.2, .60, .52, 1.02), (.85, .52, .48, .80), (1.35, .38, .44, .56)], (-1.45, 1.40), .36, '#0f1d38', '#c8a45a', .95, 12, (-1.15, -.70, .36, .64), (-.35, .72), .55, .48, .98, (-1.0, .05), front=2.2, tail_z=.70)
    gold = paint('goldline', '#c8a45a', .2, .8); foil('fin', (-1.05, 0, .92), (-1.75, 0, 1.28), 1.15, .35, .3, mat('trimblack', '#0b0c0e', .45), .05); block((2.32, 0, .085), (.55, 1.70, .03), gold, edge=.008); [block((-.1, s * .97, .10), (1.9, .10, .035), gold, edge=.01) for s in (-1, 1)]; [cylinder((-2.36, y, .56), .075, .16, M['chrome'], 'X', .015) for y in (-.14, .14)]

@thing
def racer():
    """An open racing car with one seat, from the days without wings."""
    car_room(at=(5.2, -5.2, 1.35), look=(.0, 0, .50), lens=82); p = paint('paint', '#0f4a8a', .16, .2); white = paint('white2', '#efece2', .2, 0); b = mat('trimblack', '#0b0c0e', .45); ch = mat('chrome', '#d5d9de', .12, metal=1); wire = mat('rim', '#cfd2d6', .2, metal=1); rubber = mat('rubber', '#101113', .7, noise=.05); leather = mat('tan', '#6a3a1e', .6)
    body = [(-1.95, .05, .56, .66), (-1.75, .20, .42, .84), (-1.2, .38, .26, 1.02), (-.55, .43, .20, .92), (.2, .42, .18, .82), (1.0, .37, .19, .76), (1.6, .29, .22, .66), (1.92, .17, .28, .56), (1.98, .10, .32, .52)]
    o = loft('body', body, p, 72, 110, 2.35); cut(o, cylinder((-.42, 0, 1.0), .33, .7, leather, 'Z')); cut(o, cylinder((1.99, 0, .43), .11, .22, b, 'X')); o = solid(o); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get()); ring((1.965, 0, .43), .115, .014, ch, 'X')
    for x, r, w in ((-1.22, .40, .20), (1.22, .36, .16)):
        tube([V((x, -.66, r)), V((x, .66, r))], .035, ch); tube([V((x - .12, -.60, r + .1)), V((x - .12, .60, r + .1))], .018, ch)
        for s in (-1, 1):
            y = s * .76; cylinder((x, y, r), r, w, rubber, 'Y', .05); ring((x, y + s * (w / 2 - .01), r), r * .74, .018, wire, 'Y'); cylinder((x, y + s * (w / 2 - .02), r), r * .72, .02, b, 'Y'); cylinder((x, y + s * (w / 2 + .03), r), .05, .10, ch, 'Y', .01); [tube([V((x, y + s * (w / 2 + .05), r + z)), V((x, y + s * (w / 2 + .05), r - z))], .016, ch) for z in (.09,)]
            for i in range(36): a = 2 * math.pi * i / 36; q = a + (.35 if i % 2 else -.35); tube([V((x + math.cos(a) * .05, y + s * (w / 2 + .04), r + math.sin(a) * .05)), V((x + math.cos(q) * r * .73, y + s * (w / 2 - .005), r + math.sin(q) * r * .73))], .005, wire)
            [tube([V((x + d, s * .30, r + .06)), V((x, s * .64, r))], .02, ch) for d in (-.28, .28)]
    tube([V((.95, -.44, .60)), V((.55, -.52, .55)), V((-.2, -.54, .50)), V((-1.95, -.50, .52))], .055, ch); [tube([V((x, -.36, .66)), V((x - .1, -.46, .62)), V((x - .28, -.51, .56))], .034, ch) for x in (.95, .75, .55, .35)]
    for s in (-1, 1):
        [line_on(tree, [(x, .56), (x - .06, .68)], s, b, .009) for x in (q * .07 + .15 for q in range(16))]; line_on(tree, [(-1.6, .50), (1.75, .44)], s, white, .014)
        c = seen(tree, -.98, .68, s); q = cylinder(c - V((0, s * .012, 0)), .20, .05, white, 'Y'); n = block(c + V((0, s * .018, 0)), (.05, .02, .25), b, edge=0)
    v = [V((-.12 + .10 * math.cos(a), .30 * math.sin(a), .84)) for a in (math.pi * (i / 16 - .5) for i in range(17))]; top = [q + V((-.10, 0, .20)) for q in v]; mesh('pane', v + top, [(i, i + 1, 18 + i, 17 + i) for i in range(16)], mat('glass2', '#9fb4c4', .02, alpha=.4, spec=1)); tube(top, .008, ch)
    o = ring((-.30, 0, .95), .17, .014, leather, 'X'); o.rotation_euler = (0, math.pi / 2 - .3, 0); q = block((-.70, 0, .88), (.10, .46, .40), leather, edge=.05); ring((-.42, 0, .925), .335, .022, leather); [tube([V((x, -.40 + .02 * k, .70)), V((x, .40, .70))], .001, b) for k, x in enumerate((.1,))]; [block((x, 0, tree.ray_cast(V((x, 0, 3)), V((0, 0, -1)))[0].z), (.02, .62, .015), leather, edge=.004) for x in (.15, 1.25)]

@thing
def coachbuilt():
    """A long coupe from the 1930s, with flowing fenders made by hand."""
    car_room(at=(6.7, -6.0, 1.45), look=(.1, 0, .68), lens=78); p = paint('paint', '#5b0f1e', .13, .25); two = paint('two', '#e8dfc8', .16, .1); b = mat('trimblack', '#0b0c0e', .45); ch = mat('chrome', '#dfe2e6', .08, metal=1); g = mat('glass', '#05080c', .03, spec=1); lm = mat('headlight', '#fff1d0', .2, emit=9); rm = mat('rim', '#d8dade', .15, metal=1)
    body = [(-2.65, .06, .42, .54), (-2.3, .34, .34, .78), (-1.6, .62, .30, 1.02), (-.8, .70, .28, 1.04), (.0, .64, .28, 1.02), (.9, .48, .30, 1.03), (1.7, .34, .32, 1.02), (2.22, .24, .34, .96), (2.32, .17, .38, .88)]; o = loft('body', body, two, 72, 110, 2.7); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get())
    loft('hood', [(x, w * .74, hi - .05, hi + .012) for x, w, lo, hi in body[2:8]], p, 48, 70, 2.2); loft('cabin', [(-2.05, .20, .84, .94), (-1.6, .46, .95, 1.22), (-.95, .60, .98, 1.45), (-.40, .60, .98, 1.47), (-.05, .57, .98, 1.32), (.20, .52, .98, 1.06)], g, 64, 80, 2.8); cab = [(-2.1, .22, .84, .96), (-1.6, .48, .95, 1.24), (-.95, .62, .98, 1.47), (-.40, .62, .98, 1.49), (-.05, .59, .98, 1.34), (.20, .54, .98, 1.08)]; panel('roof', cab, (-2.0, -.20), .85, math.pi - .85, p, .05, .004); [panel('post', cab, (x0, x1), a0, a1, p, 0, .006) for x0, x1 in ((-2.0, -1.25), (-.66, -.58)) for a0, a1 in ((.02, .95), (math.pi - .95, math.pi - .02))]
    for s in (-1, 1): # Fenders: high over the front wheel, falling to the door and rising again
        f = loft('fender', [(-.15, .05, .24, .34), (.35, .13, .25, .52), (.95, .20, .30, .86), (1.42, .23, .36, 1.00), (1.95, .21, .34, .90), (2.32, .12, .34, .66), (2.42, .03, .42, .54)], p, 56, 80, 2.2); f.location = (0, s * .70, 0); cut(f, cylinder((1.55, s * .84, .37), .42, .42, b, 'Y')); solid(f)
        r = loft('fender2', [(-2.62, .03, .36, .46), (-2.35, .15, .28, .66), (-1.75, .23, .24, .90), (-1.25, .22, .24, .86), (-.65, .13, .24, .56), (-.15, .05, .24, .34)], p, 56, 80, 2.2); r.location = (0, s * .70, 0); wheel(1.55, s * .76, .37, .18, s, rm, 40, .010); block((-.1, s * .74, .27), (1.4, .26, .05), b, edge=.02); tube([V((x, s * (.93 + .0 * x), .30)) for x in (-2.3, -1.0, -.2)], .012, ch)
        t = BVHTree.FromObject(r, bpy.context.evaluated_depsgraph_get()); cylinder((-1.62, s * .945, .40), .16, .02, ch, 'Y', .008); tube([V((-.5 + .2 * k, s * (.72 - .045 * k + .02), .96 + .015 * k)) for k in range(12)], .010, ch)
        q = loft('lampbowl', [(-.30, .01, -.01, .01), (-.12, .11, -.11, .11), (.06, .15, -.15, .15), (.10, .15, -.15, .15)], ch, 40, 30, 2); q.location = (2.02, s * .42, .84); d = ball((2.115, s * .42, .84), .135, lm); d.scale = (.3, 1, 1); line_on(tree, [(-.98, .98), (-1.02, .5), (-.9, .36), (.0, .36), (.05, .98)], s, b, .005); [line_on(tree, [(x, .62), (x - .05, .86)], s, ch, .008) for x in (.45 + .09 * k for k in range(9))]
    ring((2.27, 0, .66), .20, .028, ch, 'X').scale = (1.55, .95, 1); [tube([V((2.31 - .03 * abs(y) * 10, y, .40)), V((2.31 - .03 * abs(y) * 10, y, .92))], .006, ch) for y in (k * .03 for k in range(-5, 6))]; tube([V((2.44, -.78, .36)), V((2.54, -.3, .34)), V((2.54, .3, .34)), V((2.44, .78, .36))], .028, ch); o = loft('mascot', [(-.12, .005, .02, .09), (0, .02, 0, .06), (.12, .004, .0, .02)], ch, 16, 16, 2); o.location = (2.20, 0, .985)

# ---- Aircraft --------------------------------------------------------------------------------------------

def propeller(x, y, z, r, M, blades=3, turn=.5, tip='#f2c335'):
    t = mat('tip', tip, .4); loft('spinner', [(0, r * .15, -r * .15, r * .15), (r * .14, r * .12, -r * .12, r * .12), (r * .30, .004, -.004, .004)], M['chrome'], 32, 24, 2).location = (x, y, z)
    for i in range(blades):
        a = 2 * math.pi * i / blades + turn; d = V((0, math.cos(a), math.sin(a))); n = V((0, -math.sin(a), math.cos(a))); v = []
        for k in range(9): q = k / 8; w = r * .085 * math.sin(math.pi * min(1, q * .85 + .15)) ** .6; tw = .9 - .6 * q; e = n * math.cos(tw) + V((1, 0, 0)) * math.sin(tw); v += [V((x + r * .06, y, z)) + d * r * q - e * w, V((x + r * .06, y, z)) + d * r * q + e * w]
        o = mesh('blade', v, [(2 * k, 2 * k + 1, 2 * k + 3, 2 * k + 2) for k in range(8)], M['dark']); m = o.modifiers.new('t', 'SOLIDIFY'); m.thickness = r * .02; o.data.materials.append(t); o.data.polygons[-1].material_index = 1

def small_plane(M, L, r, z, line, high=False, span=11.5):
    body = [(0, .06, z + .10, z + .28), (L * .12, r * .32, z - r * .15, z + r * .52), (L * .35, r * .82, z - r * .78, z + r * .92), (L * .52, r, z - r, z + r), (L * .70, r * .98, z - r, z + r * .84), (L * .82, r * .86, z - r * .92, z + r * .48), (L * .94, r * .66, z - r * .74, z + r * .28), (L, r * .36, z - r * .42, z + r * .10)]
    o = loft('body', body, M['white'], 72, 110, 2.6); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get()); wz = z + r * .92 if high else z - r * .72
    for s in (-1, 1):
        foil('wing', (L * .70, s * r * (.1 if high else .5), wz), (L * .70, s * span / 2, wz + span * (.012 if high else .045)), L * .19, L * .11, L * .03, M['white'], .13); foil('tail', (L * .13, s * .05, z + r * .35), (L * .13, s * span * .17, z + r * .38), L * .11, L * .07, L * .04, M['white'], .10)
        patch(tree, L * .03, L * .97, z - r * .30, z - r * .10, s, line, out=.008, nx=120, nz=3, round_=0); patch(tree, L * .06, L * .96, z - r * .44, z - r * .38, s, line, out=.008, nx=120, nz=1, round_=0)
    foil('fin', (L * .17, 0, z + r * .25), (L * .10, 0, z + r * 2.1), L * .18, L * .09, L * .05, line, .10); return tree

@thing
def propplane():
    apron(VIEW); M = boat_mats(); M['white'].node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = hexc('#d3d6dc'); L, r, z = 8.6, .64, 1.45; tree = small_plane(M, L, r, z, paint('stripe', '#a3271f', .2, .2))
    for s in (-1, 1):
        for a, b in ((3.15, 3.95), (4.10, 4.95), (5.10, 5.75)): patch(tree, a, b, z + .16, z + .52, s, M['glass'], out=.010, nx=20, nz=10, round_=.3, slant=-.14 if b > 5.5 else 0)
        line_on(tree, [(4.02, z + .55), (4.02, z - .45), (5.02, z - .45), (5.02, z + .55)], s, M['dark'], .005); gear(4.6, s * 1.35, .22, z - .5, M, False)
    v = []
    for y in range(-8, 9):
        for k in range(6): h = tree.ray_cast(V((20, y / 8 * r * .74, z + r * (.40 + .075 * k))), V((-1, 0, 0)))[0]; v.append(h + V((.012, 0, .01)) if h else V((5, 0, z)))
    mesh('screen', v, [(i * 6 + k, (i + 1) * 6 + k, (i + 1) * 6 + k + 1, i * 6 + k + 1) for i in range(16) for k in range(5) if i not in (8,)], M['glass']); gear(7.4, 0, .18, z - .4, M, False); propeller(L - .02, 0, z - .11, 1.05, M, 3); [cylinder((L - .04, s * .30, z - .16), .09, .05, M['dark'], 'X') for s in (-1, 1)]; jet_view(L, 1.45, 66, x=.5, dist=1.95, eye=.13)

@thing
def seaplane():
    sea(110, .14, 4, view=(-.64, .77)); M = boat_mats(); M['white'].node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = hexc('#e2e4e8'); line = paint('stripe', '#e0a21c', .2, .1); L, r, z = 13.5, .95, 3.0; tree = small_plane(M, L, r, z, line, True, 17.5)
    for s in (-1, 1):
        [patch(tree, 4.2 + i * .85, 4.2 + i * .85 + .52, z + .08, z + .56, s, M['glass'], out=.012, nx=10, nz=8, round_=.35) for i in range(6)]; patch(tree, 9.65, 10.55, z + .05, z + .60, s, M['glass'], out=.012, nx=16, nz=8, round_=.25, slant=-.25)
        loft('float', [(2.6, .10, .62, .86), (3.4, .36, .10, .90), (6.2, .44, -.30, .92), (9.2, .44, -.32, .94), (11.2, .34, -.10, .92), (12.2, .08, .50, .80)], M['white'], 48, 80, 3, 1.7).location = (0, s * 1.75, 0); loft('keel', [(3.4, .37, .40, .52), (9, .455, .40, .52), (11.4, .33, .42, .54)], line, 40, 40, 3).location = (0, s * 1.75, 0)
        for x0, x1 in ((6.0, 6.4), (9.3, 9.0)): tube([V((x0, s * 1.75, .85)), V((x1, s * .75, z - .55))], .06, M['white'])
        tube([V((6.0, s * 1.75, .9)), V((9.0, s * .75, z - .55))], .03, M['chrome']); tube([V((8.4, s * .8, z - .5)), V((8.6, s * 4.6, z + .98))], .075, M['white']); block((8.8, 0, .85), (.12, 3.2, .1), M['white'], edge=.03)
    v = []
    for y in range(-8, 9):
        for k in range(6): h = tree.ray_cast(V((30, y / 8 * r * .78, z + r * (.42 + .07 * k))), V((-1, 0, 0)))[0]; v.append(h + V((.014, 0, .01)) if h else V((8, 0, z)))
    mesh('screen', v, [(i * 6 + k, (i + 1) * 6 + k, (i + 1) * 6 + k + 1, i * 6 + k + 1) for i in range(16) for k in range(5) if i != 8], M['glass']); propeller(L, 0, z - .16, 1.35, M, 4, .3); [tube([V((L - 1.5, s * .62, z - .35)), V((L - 1.9, s * .82, z - .45)), V((L - 2.4, s * .86, z - .50))], .10, M['dark']) for s in (-1, 1)]
    lamp(*SUN); a = math.radians(40); camera_at((L * .5 + math.sin(a) * L * 1.95, -math.cos(a) * L * 1.95, 3.2), (L * .52, 0, 2.6), 66); bloom(.22)

@thing
def bighelicopter():
    apron(VIEW); M = boat_mats(); body = paint('body', '#e4e6ea', .16, .1); low = paint('body2', '#6e1b26', .16, .3); z = 2.2; rows = [(3.2, .50, z + .35, z + 1.25), (4.4, .98, z - .5, z + 1.35), (5.6, 1.22, z - .95, z + 1.36), (9.0, 1.24, z - .98, z + 1.36), (10.8, 1.22, z - .96, z + 1.28), (12.0, 1.02, z - .88, z + .72), (12.9, .62, z - .72, z + .08), (13.4, .18, z - .52, z - .24)]
    o = loft('cabin', rows, body, 80, 130, 3.0); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get()); panel('belly', rows, (3.6, 13.2), -math.pi + .28, -.28, low, 0, .008, 3.0, 60, 90); loft('boom', [(-3.4, .16, z + 1.05, z + 1.38), (0, .27, z + .72, z + 1.38), (4.2, .60, z + .35, z + 1.4)], body, 48, 40, 2.4)
    loft('top', [(3.6, .35, z + 1.2, z + 1.5), (5.0, .80, z + 1.1, z + 2.05), (7.4, .86, z + 1.1, z + 2.1), (9.2, .74, z + 1.1, z + 1.95), (10.2, .40, z + 1.05, z + 1.5)], body, 56, 70, 3.2)
    for s in (-1, 1):
        cylinder((9.35, s * .42, z + 1.62), .24, .3, M['dark'], 'X', .02); cylinder((4.55, s * .72, z + 1.55), .20, .7, M['dark'], 'X', .02); [patch(tree, 5.2 + i * .98, 5.2 + i * .98 + .72, z + .10, z + .80, s, M['glass'], out=.014, nx=16, nz=10, round_=.3) for i in range(5)]; patch(tree, 10.35, 12.05, z - .08, z + .74, s, M['glass'], out=.014, nx=30, nz=12, slant=-.7, round_=.25)
        block((6.4, s * 1.25, z - .85), (2.0, .55, .45), low, edge=.18); gear(6.3, s * 1.45, .34, z - .8, M, False); foil('stab', (-1.0, s * .1, z + 1.0), (-1.0, s * 1.9, z + 1.0), .8, .55, .15, body, .12); line_on(tree, [(8.05, z + .9), (8.05, z - .7), (9.15, z - .7), (9.15, z + .9)], s, M['dark'], .007)
    v = []
    for y in range(-14, 15):
        for k in range(13): h = tree.ray_cast(V((30, y / 14 * .90, z + (.06 + .068 * k))), V((-1, 0, 0)))[0]; v.append(h + V((.016, 0, .01)) if h else V((11, 0, z)))
    mesh('screen', v, [(i * 13 + k, (i + 1) * 13 + k, (i + 1) * 13 + k + 1, i * 13 + k + 1) for i in range(28) for k in range(12) if i not in (13, 14)], M['glass']); gear(11.6, 0, .26, z - .7, M)
    foil('fin', (-2.0, 0, z + 1.2), (-3.4, 0, z + 3.3), 1.6, .9, .5, low, .12); cylinder((-3.75, -.28, z + 2.75), .12, .4, M['chrome'], 'Y'); [tube([V((-3.75, -.48, z + 2.75)), V((-3.75 + math.cos(a) * 1.35, -.48, z + 2.75 + math.sin(a) * 1.35))], .065, M['dark']) for a in (2 * math.pi * i / 5 + .3 for i in range(5))]
    cylinder((7.2, 0, z + 2.35), .16, .8, M['chrome']); cylinder((7.2, 0, z + 2.72), .38, .22, M['dark'], 'Z', .05)
    for i in range(5):
        a = 2 * math.pi / 5 * i + .42; n = V((-math.sin(a), math.cos(a), 0)) * .24; r_ = [V((7.2 + math.cos(a) * q, math.sin(a) * q, z + 2.76 + .16 * math.sin(q / 8 * math.pi) - .03 * q)) for q in [k * .78 for k in range(11)]]; v = [w for p in r_ for w in (p - n, p + n)]; o = mesh('blade', v, [(2 * k, 2 * k + 1, 2 * k + 3, 2 * k + 2) for k in range(10)], M['dark']); d = o.modifiers.new('t', 'SOLIDIFY'); d.thickness = .07
    cylinder((5.6, 0, .01), 13, .012, mat('pad', '#343a46', .5), 'Z'); jet_view(13.4, 2.65, 62, x=.42, dist=2.2, eye=.12)

@thing
def supersonic():
    apron(VIEW); M = boat_mats(); M['white'].node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = hexc('#dfe2e7'); L, r, z = 52, 1.45, 5.0; line = paint('stripe', '#b8862b', .2, .5)
    o = loft('body', [(0, .10, z + .5, z + .75), (5, .75, z - .2, z + 1.15), (14, 1.35, z - 1.2, z + 1.4), (24, r, z - r, z + r), (36, r * .98, z - r, z + r), (42, r * .84, z - r * .96, z + r * .74), (47, r * .50, z - r * .82, z + r * .10), (50.5, r * .16, z - r * .72, z - r * .42), (52, .02, z - r * .62, z - r * .58)], M['white'], 72, 160, 2.1); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get())
    for s in (-1, 1): # A wing that starts as a thin edge and widens to a triangle
        way = [(39, .6), (33, 2.0), (27, 3.9), (21, 7.2), (15, 11.0), (11.2, 12.4)]; back = 7.4; v, f = [], []
        for x, y in way: v += [(x, s * y, z - .85), (max(back, x - .02) if y < .7 else back + (y / 12.4) * 2.2, s * y, z - .85)]
        n = 14; v = []; 
        for i in range(41):
            q = i / 40; y = .6 + 11.8 * q; x = ease([w[1] for w in way], [w[0] for w in way], y); tail_x = back + q * 2.2
            for k in range(n + 1): t = k / n; v += [(x + (tail_x - x) * t, s * y, z - .85 + .30 * (1 - q * .85) * math.sin(math.pi * t ** .7) + .18 * q)]
            for k in range(n + 1): t = 1 - k / n; v += [(x + (tail_x - x) * t, s * y, z - .85 - .22 * (1 - q * .85) * math.sin(math.pi * t ** .7) + .18 * q)]
        w = 2 * n + 2; mesh('delta', v, [(i * w + k, i * w + (k + 1) % w, (i + 1) * w + (k + 1) % w, (i + 1) * w + k) for i in range(40) for k in range(w)] + [tuple(range(40 * w, 41 * w))], M['white'])
        for y in (3.4, 5.4): block((14.5, s * y, z - 1.75), (11.5, 1.65, 1.35), M['white'], edge=.35); block((20.28, s * y, z - 1.75), (.06, 1.35, 1.05), M['dark'], edge=.1); q = turned((8.3, s * y, z - 1.75), [(.52, -.7), (.62, .6), (.62, .9)], M['chrome'], 48); q.rotation_euler = (0, math.pi / 2, 0); cylinder((8.0, s * y, z - 1.75), .5, .1, M['dark'], 'X')
        [patch(tree, 18 + i * 1.05, 18 + i * 1.05 + .42, z + .28, z + .72, s, M['glass'], out=.014, nx=8, nz=6, round_=.45) for i in range(22)]; patch(tree, 3, 50, z - .34, z - .16, s, line, out=.012, nx=160, nz=2, round_=0); gear(17.5, s * 3.0, .55, z - .9, M); patch(tree, 43.6, 45.7, z + .28, z + .74, s, M['glass'], out=.014, nx=16, nz=8, slant=-.5, round_=.25)
    v = []
    for y in range(-8, 9):
        for k in range(5): h = tree.ray_cast(V((90, y / 8 * r * .52, z + r * (.22 + .075 * k))), V((-1, 0, 0)))[0]; v.append(h + V((.03, 0, .02)) if h else V((40, 0, z)))
    mesh('screen', v, [(i * 5 + k, (i + 1) * 5 + k, (i + 1) * 5 + k + 1, i * 5 + k + 1) for i in range(16) for k in range(4)], M['glass']); foil('fin', (13, 0, z + .8), (6.4, 0, z + 7.2), 11, 3.4, 0, line, .05); gear(40, 0, .45, z - 1.1, M); jet_view(L, 4.5, 72, eye=.13)

@thing
def skypalace():
    apron(VIEW); M, z = jet(74, 3.7, 80, 42, [(.63, 11.5, -4.0, 7.6, 1.85, True), (.52, 21.5, -3.0, 7.2, 1.7, True)], '#5a1020', high_tail=False, window=(.50, .34), wing_at=.50, chord=.21, z=7.6)
    o = loft('upper', [(20, .3, z + 1.5, z + 3.5), (27, 2.4, z + 1.2, z + 5.0), (33, 3.15, z + 1.0, z + 5.7), (58, 3.15, z + 1.0, z + 5.7), (63, 2.9, z + 1.0, z + 5.1), (66.5, 2.2, z + 1.0, z + 3.9), (69.5, 1.0, z + .8, z + 2.2)], M['white'], 72, 110, 2.2); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get()); shine = mat('cabinlight', '#e8893a', .4, emit=1.1); gold = paint('gold2', '#c79a45', .2, .8)
    for s in (-1, 1):
        for i in range(30): x = 32 + i * 1.08; patch(tree, x - .30, x + .30, z + 3.7, z + 4.5, s, M['glass'], out=.02, nx=8, nz=8, round_=.45); i % 4 != 1 and patch(tree, x - .2, x + .2, z + 3.8, z + 4.4, s, shine, out=.03, nx=8, nz=8, round_=.45)
        patch(tree, 26, 66, z + 3.0, z + 3.16, s, gold, out=.02, nx=120, nz=1, round_=0)
    jet_view(74, 9.5, 68, eye=.06)

# ---- For trillionaires -----------------------------------------------------------------------------------

@thing
def rocket():
    dusk('#ffa66e', '#7a78b4', '#152550', 1.0, True, False); M = boat_mats(); steel = mat('shipwhite', '#e6e9ee', .30, noise=.04, nscale=.25); blue = paint('shipblue', '#1c3f86', .25, .1); ground = mat('pad', '#3a4150', .7, noise=.2); R = random.Random(3); H = 58; r = 4.5
    turned((0, 0, 6), [(r * .80, 0), (r * .94, H * .10), (r, H * .30), (r * .98, H * .50), (r * .84, H * .70), (r * .60, H * .84), (r * .44, H * .90)], steel); turned((0, 0, 6), [(r * .445, H * .90), (r * .26, H * .96), (r * .10, H * 1.01), (.25, H * 1.03), (.12, H * 1.10), (0, H * 1.10)], blue); [turned((0, 0, 6), [(r * k0 * 1.004, z0), (r * k1 * 1.004, z1)], blue) for k0, z0, k1, z1 in ((.995, H * .34, .997, H * .37), (.995, H * .385, .99, H * .395))]; None
    for a in (-1.45, -1.45 + math.pi * 2 / 3, -1.45 + math.pi * 4 / 3): # Three swept fins
        d = V((math.cos(a), math.sin(a), 0)); n = V((-math.sin(a), math.cos(a), 0)) * .22
        for lo, hi, out in ((2, 20, 5.6),): v = [d * r * .80 + V((0, 0, 6 + lo)), d * (r + out) + V((0, 0, 6 - 4)), d * (r + out) + V((0, 0, 6 + 5)), d * r * .92 + V((0, 0, 6 + hi))]; mesh('fin', [p - n for p in v] + [p + n for p in v], [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], blue, False)
    for i in range(12): a = -1.35 + i * .20; c = V((math.cos(a) * r * .905, math.sin(a) * r * .905, 6 + H * .635)); o = cylinder(c, .42, .12, M['warm'], 'X'); o.rotation_euler = (0, math.pi / 2, a); o = ring(c, .46, .07, M['chrome'], 'X'); o.rotation_euler = (0, math.pi / 2, a)
    for i in range(6): a = math.pi / 3 * i; q = turned((math.cos(a) * 2.6, math.sin(a) * 2.6, 6), [(1.35, -2.4), (.95, -1.0), (.5, 0)], M['dark'], 40)
    turned((0, 0, 0), [(7.6, 0), (7.4, 3.2), (5.6, 3.4), (5.6, 0)], ground, 64); [block((math.cos(a) * 5.6, math.sin(a) * 5.6, 4.8), (.8, .8, 3.2), M['dark'], a, .05) for a in (math.pi / 4 * i for i in range(8))]
    x = -13; beam = mat('beam', '#9b2f22', .5, metal=.3)
    for dx in (-2.4, 2.4):
        for dy in (-2.4, 2.4): tube([V((x + dx, dy, 0)), V((x + dx, dy, 72))], .28, beam)
    for k in range(18):
        z0 = k * 4
        for (ax, ay), (bx, by) in (((-2.4, -2.4), (2.4, -2.4)), ((2.4, -2.4), (2.4, 2.4)), ((-2.4, 2.4), (-2.4, -2.4))): tube([V((x + ax, ay, z0)), V((x + bx, by, z0 + 4))], .12, beam); tube([V((x + ax, ay, z0 + 4)), V((x + bx, by, z0 + 4))], .14, beam)
    for zz in (6 + H * .60, 6 + H * .30): block((x + 5.6, 0, zz), (6.6, 1.8, .4), M['white'], edge=.05); block((x + 5.6, 0, zz + 2.4), (6.6, 1.8, .2), M['white'], edge=.05); block((x + 5.6, -.9, zz + 1.2), (6.4, .06, 1.8), M['warm'], edge=0)
    lamp_ = mat('beacon', '#ff4a30', .4, emit=30); ball((x, 0, 73), .5, lamp_); [ball((40 * math.cos(a), 40 * math.sin(a), .4), .35, mat('padlight', '#ffe2b0', .4, emit=30)) for a in (2 * math.pi * i / 28 for i in range(28))]
    for a in (-.9, -1.9, -.1): lamp('SPOT', (math.cos(a) * 46, math.sin(a) * 46, 2), (0, 0, 40), 260000, '#fff0d8', 40)
    steam = mat('steam', '#e9eef5', 1, alpha=.13); [ball((R.uniform(-9, 9), R.uniform(-9, 3), R.uniform(.4, 3.4)), R.uniform(1.2, 3.2), steam) for _ in range(40)]; car_ = M['navy']; block((22, -20, .7), (4.4, 1.9, .8), car_, .5, .25); block((21.8, -20, 1.3), (2.3, 1.7, .6), M['glass'], .5, .2)
    camera_at((66, -112, 7), (-4, 0, 35.5), 54); bloom(.35)

@thing
def island():
    """An island made by people, with a house, gardens, a harbor and an airfield for helicopters."""
    sea(700, .25, 6, view=(-.6, .8), color='#0a3a50'); M = boat_mats(); R = random.Random(8); sand = mat('sand', '#e6d3a4', .95, noise=.12, nscale=.08); grass = mat('grass', '#3f7a38', .95, noise=.35, nscale=.07); leaf = mat('leaf', '#2c6a35', .8, noise=.3, nscale=.4); bark = mat('bark', '#6b5138', .9); shallow = mat('shallow', '#1fa3a8', .12, noise=.2, nscale=.03)
    def land(rx, ry, z0, z1, m, wob, seed, flat=.8):
        q = random.Random(seed); ph = [q.uniform(0, 6.28) for _ in range(4)]; v = [(0, 0, z1)]; n = 160; f = []; rings = [(flat, z1), (.93, (z0 + z1) / 2 + .2 * (z1 - z0)), (1, z0)]
        for t, z in rings:
            for i in range(n): a = 2 * math.pi * i / n; e = 1 + wob * (math.sin(2 * a + ph[0]) + .6 * math.sin(3 * a + ph[1]) + .4 * math.sin(5 * a + ph[2])); v.append((rx * t * e * math.cos(a), ry * t * e * math.sin(a), z))
        f += [(0, 1 + i, 1 + (i + 1) % n) for i in range(n)]
        for k in range(2): f += [(1 + k * n + i, 1 + (k + 1) * n + i, 1 + (k + 1) * n + (i + 1) % n, 1 + k * n + (i + 1) % n) for i in range(n)]
        return mesh('land', v, f, m)
    land(205, 150, -.3, .35, shallow, .07, 1, .97); land(160, 108, -.6, 3.2, sand, .07, 1, .88); land(138, 88, 2.6, 6.5, grass, .06, 1, .9); land(66, 40, 6, 15, grass, .05, 4, .72)
    z = 15; 
    for k, (w, d, h, x) in enumerate(((62, 26, 5, 0), (46, 20, 5, -4), (24, 14, 5, -8))): # The house, in three terraces
        block((x, 0, z + h / 2), (w, d, h * .96), M['white'], edge=.2); block((x, -d / 2 - .06, z + h * .5), (w * .92, .2, h * .62), M['warm'], edge=0); [block((x - w * .46 + w * .92 * i / 12, -d / 2 - .2, z + h * .5), (.45, .3, h * .64), M['white'], edge=0) for i in range(13)]; block((x + 1, -1.2, z + h), (w + 5, d + 5, .7), M['white'], edge=.15); block((x + w / 2 + .06, 0, z + h * .5), (.2, d * .7, h * .6), M['warm'], edge=0); z += h + .4
    block((12, -26, 15.2), (40, 12, .8), M['white'], edge=.2); block((12, -26, 15.62), (37, 9.5, .2), M['pool'], edge=0); [block((-40 + 2.2 * i, -34 - .9 * i, 14 - 1.1 * i), (3, 9, .7), M['white'], edge=.1) for i in range(8)]
    cylinder((92, 18, 7.2), 14, 1.2, M['dark'], 'Z', .2); ring((92, 18, 7.85), 10, .35, M['white'], squash=.2); chopper((92, 18, 7.9), 2.6, M, 1.9); [block((92, 18 + y, 7.84), (7, .8, .06), M['white'], edge=0) for y in (-2.4, 2.4)]; block((92, 18, 7.84), (.8, 5, .06), M['white'], edge=0)
    for i in range(150):
        a = R.uniform(0, 6.283); q = R.uniform(.50, .98) ; x, y = 128 * q * math.cos(a), 80 * q * math.sin(a)
        if (abs(x) < 52 and y < -14 and y > -46) or (x - 92) ** 2 + (y - 18) ** 2 < 420 or (abs(x) < 50 and abs(y) < 30): continue
        h = R.uniform(9, 15); palm(x, y, 5.6 if q < .85 else 3.2, h, R.uniform(-3, 3), bark, leaf, i)
    for i in range(90): a = R.uniform(0, 6.283); q = R.uniform(.45, .92); x, y = 122 * q * math.cos(a), 76 * q * math.sin(a); (abs(x) < 52 and y < -12) or (x - 92) ** 2 + (y - 18) ** 2 < 330 or ball((x, y, 7), R.uniform(2.2, 4.6), leaf)
    block((-60, -142, 2.2), (5, 88, .8), M['teak'], edge=.1); [cylinder((-60 + s * 2.2, -104 - 8 * i, .8), .4, 3.6, M['dark']) for i in range(10) for s in (-1, 1)]; [ball((-60 + s * 2.3, -104 - 8 * i, 4.2), .45, M['spot']) for i in range(10) for s in (-1, 1)]
    for x, k, yy in ((-82, .62, -168), (-40, .40, -150)): # Yachts at the jetty
        before = set(bpy.data.objects); yacht(66, 11.5, 4.0, [(.16, .70, .88, .04, 4), (.22, .62, .80, .08, 3.6), (.30, .55, .66, .16, 3.2)], 'white', 2.4); g = grouped(set(bpy.data.objects) - before, (0, 0, math.pi / 2), (x, yy, 0)); g.scale = (k * 1.25,) * 3
    [block((150 * math.cos(a) * .97, 104 * math.sin(a) * .95, 3.4), (3.4, 2.2, .7), M['cushion'], a, .2) for a in (-1.0, -.9, -.8, -1.75, -1.85)]
    lamp(*SUN); lamp('AREA', (0, -160, 140), (0, 0, 10), 900000, '#ffe0c0', 160); camera_at((215, -420, 122), (0, -22, 6), 58); bloom(.3)

@thing
def station():
    """A home that circles the Earth, with a wheel that turns to make weight."""
    sky('#000104', '#000104', '#000104', .4); M = boat_mats(); stars(1300, power=6); earth((-260, 620, -560), 560, (.5, .4, 1.2)); white = mat('hullw', '#dfe3e8', .4, noise=.05, nscale=2); gold = mat('foil', '#d8a13a', .28, metal=1, noise=.25, nscale=4, bump=.3); panel_ = mat('solar', '#142a6b', .22, metal=.3); before = set(bpy.data.objects); R = random.Random(2)
    for q, th in ((22, 2.3),): # The wheel
        n = 144; ring((0, 0, 0), q, th, white, 'X', 160); [block((s * 1.75, math.cos(a) * q, math.sin(a) * q), (.7, 1.0, .75), M['warm'] if R.random() < .72 else M['glass'], 0, 0).__setattr__('rotation_euler', (a, 0, 0)) for a in (2 * math.pi * i / 72 for i in range(72)) for s in (-1, 1)]; [ring((s * 1.35, 0, 0), q + 1.9, .10, gold, 'X', 160) for s in (-1, 1)]; ring((0, 0, 0), q - 2.28, .14, M['chrome'], 'X', 160)
    for i in range(6): a = math.pi / 3 * i; d = V((0, math.cos(a), math.sin(a))); tube([d * 3, d * 20], .85, white); [ring(d * k, .9, .10, gold, 'X').__setattr__('rotation_euler', (a - math.pi / 2, 0, 0)) for k in (6, 10, 14, 18)]
    loft('hub', [(-16, 1.6, -1.6, 1.6), (-15, 3.0, -3.0, 3.0), (-4, 3.2, -3.2, 3.2), (-3, 4.0, -4, 4), (3, 4.0, -4, 4), (4, 3.2, -3.2, 3.2), (15, 3.0, -3.0, 3.0), (17, 2.2, -2.2, 2.2)], white, 72, 120, 2); [ring((x, 0, 0), 3.12, .12, gold, 'X') for x in (-14, -11, -8, -5.5, 5.5, 8, 11, 14)]; o = ball((18, 0, 0), 2.9, mat('domeglass', '#8fd6ff', .05, emit=.9)); [ring((18, 0, 0), 2.93, .07, M['white'], 'Y').__setattr__('rotation_euler', (a, 0, 0)) for a in (0, .8, 1.57, 2.36)]
    for x in (-13, 9.5):
        for s in (-1, 1):
            tube([V((x, 0, s * 3)), V((x, 0, s * 40))], .28, M['chrome'])
            for t in (-1, 1): block((x + t * 4.4, 0, s * 34 if x < 0 else s * 33), (7.6, .14, 15), panel_, 0, 0); [block((x + t * 4.4, -.1, (s * 34 if x < 0 else s * 33) - 7.5 + 1.5 * k), (7.6, .06, .07), M['chrome'], 0, 0) for k in range(11)]; [block((x + t * 4.4 - 3.8 + 1.9 * k, -.1, s * 34 if x < 0 else s * 33), (.07, .06, 15), M['chrome'], 0, 0) for k in range(5)]
    for i in range(9): a = 2 * math.pi * i / 9; ball((-15.4, math.cos(a) * 3.6, math.sin(a) * 3.6), 1.05, gold)
    ship = set(bpy.data.objects); loft('shuttle', [(-5, .9, -.6, 1.0), (-3, 1.3, -.9, 1.3), (2, 1.3, -.9, 1.25), (4.2, .8, -.8, .6), (5.4, .1, -.5, -.2)], white, 48, 50, 2.6); loft('win', [(2.2, .9, .5, 1.27), (3.0, .85, .4, 1.1), (3.7, .6, .2, .72)], M['glass'], 32, 20, 3); [foil('w', (0, s * .8, -.5), (0, s * 4.4, -.4), 5, 1.4, 3.2, M['dark'], .08) for s in (-1, 1)]; grouped(set(bpy.data.objects) - ship, (.25, -.12, math.pi + .5), (33, -9, -9))
    grouped([o for o in set(bpy.data.objects) - before], (math.radians(12), math.radians(-14), math.radians(-8))); lamp('SUN', (0, 0, 0), (-3.2, 2.6, -1.3), 6.5, '#fff3e0'); lamp('AREA', (-60, 40, -90), (0, 0, 0), 90000, '#6fa8ff', 90); [setattr(o, 'visible_shadow', o.dimensions.length < 14) for o in bpy.data.objects if o.type == 'MESH']; camera_at((74, -104, 26), (0, 0, 1), 48); bloom(.35)

@thing
def moonhouse():
    """A house on the Moon, with the Earth above it."""
    sky('#000104', '#000104', '#000104', .25); M = boat_mats(); stars(900, power=6, away=5000); earth((-900, 3000, 830), 330, (.3, .2, 2.2)); R = random.Random(12); dust = mat('dust', '#8b8a88', 1, noise=.18, nscale=.35, bump=.55, spec=.1); holes = [(R.uniform(-90, 90), R.uniform(-30, 260), R.uniform(3, 15)) for _ in range(60)]; holes = [h for h in holes if (h[0] ** 2 + (h[1] - 8) ** 2) ** .5 > h[2] + 34]
    def height(x, y):
        z = .5 * math.sin(x * .06 + 1) * math.cos(y * .05) + .18 * math.sin(x * .31 + y * .17) + max(0, y - 130) * .10 * (1 + .55 * math.sin(x * .021 + .7) + .3 * math.sin(x * .06)); k = min(1, max(0, ((x * x + (y - 8) ** 2) ** .5 - 26) / 14)); z *= k
        for a, b, r in holes:
            d = ((x - a) ** 2 + (y - b) ** 2) ** .5 / r
            if d < 1.6: z += r * .20 * (d * d - 1) if d < 1 else r * .07 * math.exp(-((d - 1.05) / .2) ** 2)
        return z
    n, m_ = 260, 260; v = []
    for i in range(n + 1):
        for k in range(m_ + 1): x = (i / n - .5) * 330; y = -75 + 400 * (k / m_) ** 1.35; v.append((x, y, height(x, y)))
    mesh('moon', v, [(i * (m_ + 1) + k, (i + 1) * (m_ + 1) + k, (i + 1) * (m_ + 1) + k + 1, i * (m_ + 1) + k + 1) for i in range(n) for k in range(m_)], dust); rock = mat('rock', '#6f6e6c', 1, noise=.2)
    for _ in range(110): x, y = R.uniform(-80, 80), R.uniform(-40, 120); (x * x + (y - 8) ** 2) ** .5 > 27 and bpy.ops.mesh.primitive_ico_sphere_add(radius=R.uniform(.2, 1.3), subdivisions=2, location=(x, y, height(x, y)), rotation=(R.random() * 3, R.random() * 3, 0)) and bpy.context.object.data.materials.append(rock)
    clear = mat('clear', '#e9f4ff', 0, trans=1, alpha=.22); green = mat('green', '#2f7a3a', .9, noise=.3, nscale=.6); bark = mat('bark', '#6b5138', .9); frame = mat('frame', '#e7eaee', .35)
    def dome(x, y, r, garden):
        turned((x, y, 0), [(r * 1.08, 0), (r * 1.08, 1.2), (r * 1.0, 1.5), (r * .97, 1.5)], M['white']); o = turned((x, y, 1.4), [(r * math.cos(a), r * .86 * math.sin(a)) for a in (math.pi / 2 * i / 24 for i in range(25))], clear)
        for i in range(12): a = 2 * math.pi * i / 12; tube([V((x + r * math.cos(b) * math.cos(a), y + r * math.cos(b) * math.sin(a), 1.4 + r * .86 * math.sin(b))) for b in (math.pi / 2 * j / 14 for j in range(15))], .10, frame)
        for t in (.30, .62, .95): ring((x, y, 1.4 + r * .86 * math.sin(t)), r * math.cos(t), .09, frame)
        cylinder((x, y, 1.45), r * .97, .2, green if garden else M['teak'])
        if garden: [palm(x + math.cos(a) * r * .5, y + math.sin(a) * r * .5, 1.5, r * .52, 0, bark, green, i) for i, a in enumerate((.4, 1.7, 3.0, 4.2, 5.4))]; cylinder((x, y, 1.58), r * .30, .1, M['pool'])
        else: turned((x, y, 1.5), [(r * .55, 0), (r * .55, r * .30)], M['warm'], 48); cylinder((x, y, 1.6 + r * .30), r * .66, .35, M['white'], 'Z', .05); turned((x, y, 1.75 + r * .30), [(r * .34, 0), (r * .34, r * .22)], M['warm'], 48); cylinder((x, y, 1.9 + r * .52), r * .44, .3, M['white'], 'Z', .05)
        lamp('POINT', (x, y, r * .8), (0, 0, 0), r * r * 34, '#ffc98a')
    dome(0, 10, 15, False); dome(-24, 16, 9.5, True); dome(22, 21, 8.5, True)
    for a, b in (((-15.5, 13), (-10, 12)), ((13, 15), (15, 17))): tube([V((*a, 2)), V((*b, 2))], 1.7, M['white']); tube([V((*a, 2)), V((*b, 2))], 1.2, M['white'])
    for i in range(6): x = -46 + i * 5.2; q = block((x, 42, 4.2), (4.6, .15, 6.4), mat('solar', '#142a6b', .22, metal=.3), 0, 0); q.rotation_euler = (.5, 0, 0); tube([V((x, 42, 0)), V((x, 42, 4))], .12, M['chrome'])
    rover = set(bpy.data.objects); block((0, 0, 1.25), (4.4, 2.0, .35), M['white'], edge=.12); loft('cab', [(-.6, .8, 1.4, 2.6), (.6, .9, 1.4, 2.75), (1.7, .8, 1.4, 2.2), (2.1, .6, 1.4, 1.6)], M['glass'], 40, 30, 3.5); block((-1.4, 0, 1.8), (1.3, 1.7, .8), mat('foil', '#d8a13a', .28, metal=1, noise=.25, nscale=4, bump=.3), edge=.1); [cylinder((x, s * 1.25, .62), .62, .45, M['dark'], 'Y', .08) or cylinder((x, s * 1.25, .62), .3, .48, M['chrome'], 'Y') for x in (-1.6, 0, 1.6) for s in (-1, 1)]; [ball((2.2, s * .7, 1.35), .13, mat('beam', '#fff3d2', .3, emit=26)) for s in (-1, 1)]; grouped(set(bpy.data.objects) - rover, (0, 0, -.55), (13, -21, height(13, -21)))
    suit = mat('suit', '#e9ebee', .7); [(person((x, y, height(x, y)), suit, suit, 1.9), ball((x + .05, y - .10, height(x, y) + 1.74), .20, mat('visor', '#c8862a', .08, metal=1))) for x, y in ((6, -20), (4.2, -18.5))]
    lamp('SUN', (0, 0, 0), (2.6, 1.6, -1.15), 4.2, '#fff6e8'); camera_at((17, -66, 8.5), (-2, 10, 9.2), 47); bloom(.35)

# ---- Treasures -------------------------------------------------------------------------------------------

@thing
def moonwatch():
    table('#1a1424', kind='velvet'); R = 2.05; made = watch('#e4e7eb', '#0d1c44', '#e9d9a8', '#14213f', R=R, gems=True, subs=((0, -.78, .50),)); before = set(bpy.data.objects); top = .85; gold = mat('moongold', '#f0cf86', .15, metal=1); night = mat('nightblue', '#0a1a4c', .2)
    cylinder((0, .72, top + .012), .46, .012, night); ring((0, .72, top + .02), .47, .022, gold); ball((-.10, .74, top + .01), .20, gold).scale = (1, 1, .2); S = random.Random(4); star = mat('dialstar', '#f6e6b4', .2, metal=1, emit=.4)
    for _ in range(46): a, q = S.uniform(0, 6.283), S.uniform(.25, .74) * R; x, y = math.cos(a) * q, math.sin(a) * q; (abs(x) < .56 and abs(y) > .2) or cylinder((x, y, top + .01), S.uniform(.010, .026), .012, star)
    pass
    watch_view(made | (set(bpy.data.objects) - before))

@thing
def crown():
    table('#4a0f1c', kind='velvet', warm=1.1); gold = mat('gold', '#e8bd6a', .16, metal=1, noise=.06, nscale=3, bump=.05); ice, red, blue, green = (gem_mat(c) for c in ('#ffffff', '#d81e3c', '#2f6df0', '#1fae62')); velvet = mat('cap', '#6d0f24', .95, noise=.15, nscale=6); velvet.node_tree.nodes['Principled BSDF'].inputs['Sheen Weight'].default_value = .5; fur = mat('fur', '#f1ece2', .95, noise=.12, nscale=14, bump=.8); before = set(bpy.data.objects); r = 2.5; pearl = mat('pearl', '#f4efe6', .18); pearl.node_tree.nodes['Principled BSDF'].inputs['Coat Weight'].default_value = 1
    ring((0, 0, .32), r * 1.02, .34, fur); turned((0, 0, .55), [(r, 0), (r * 1.01, .06), (r * 1.01, .84), (r, .9), (r * .96, .9), (r * .96, 0)], gold); [ring((0, 0, z), r * 1.02, .07, gold) for z in (.62, 1.40)]; turned((0, 0, 1.0), [(r * .95, 0), (r * 1.02, .7), (r * .98, 1.5), (r * .72, 2.2), (r * .35, 2.45), (0, 2.42)], velvet)
    def facing(o, a, tip=math.pi / 2): o.rotation_euler = (0, tip, a); return o
    for i in range(16):
        a = 2 * math.pi * i / 16; p = V((math.cos(a) * r * 1.03, math.sin(a) * r * 1.03, 1.01)); m = (red, ice, blue, ice, green, ice, blue, ice)[i % 8]
        if i % 2 == 0: facing(step_cut(p, .24, .30, m), a); q = ring(p, .33, .04, gold, 'X'); q.rotation_euler = (0, math.pi / 2, a)
        else: facing(brilliant(p, .20, m, 8), a); [ball((math.cos(a) * r * 1.03, math.sin(a) * r * 1.03, 1.01 + d), .07, pearl) for d in (-.30, .30)]
    for i in range(8):
        a = math.pi / 4 * i; d = V((math.cos(a), math.sin(a), 0)); n = V((-math.sin(a), math.cos(a), 0)); base = d * r * 1.0 + V((0, 0, 1.45)); big = i % 2 == 0; h = 1.25 if big else .75
        pts = [(-.10, 0), (-.16, .30), (-.46, .42), (-.50, .66), (-.26, .74), (-.16, .92), (0, 1.12), (.16, .92), (.26, .74), (.50, .66), (.46, .42), (.16, .30), (.10, 0)]; k = h / 1.12; v = [base + n * x * k * 1.1 + V((0, 0, y * k)) + d * (.10 * y) for x, y in pts]; o = mesh('leaf', v + [p - d * .10 for p in v], [tuple(range(13)), tuple(range(25, 12, -1))] + [(j, (j + 1) % 13, 13 + (j + 1) % 13, 13 + j) for j in range(13)], gold, False); soft(o, .025, 3); c = base + V((0, 0, .56 * k)) + d * .09; facing(brilliant(c, .15 if big else .10, red if big else blue, 8), a); ball(v[6] + V((0, 0, .06)) - d * .05, .09, pearl)
        if big: # Arches with pearls and stones
            way = [d * (r * 1.02 * math.cos(t) ** .75) + V((0, 0, 2.3 + 1.95 * math.sin(t) ** 1.1)) for t in (math.pi / 2 * j / 24 for j in range(25))]; tube(way, .10, gold); [ball(way[j] + (way[j] - V((0, 0, 2.2))).normalized() * .12, .075, pearl) for j in range(3, 24, 2)]; [ball(way[j] + (way[j] - V((0, 0, 2.2))).normalized() * .11, .055, ice) for j in range(4, 23, 2)]
    ball((0, 0, 4.62), .36, gold); ring((0, 0, 4.62), .365, .045, ice); facing(brilliant((0, 0, 5.22), .30, red, 8, 1.2), -math.pi / 2, math.radians(80)); ring((0, 0, 5.22), .34, .05, gold, 'Y')
    grouped(set(bpy.data.objects) - before, (0, 0, .28)); camera_at((0, -19, 9.6), (0, 0, 2.45), 88, focus=(0, -2.4, 1.6), stop=6); sparkle((0, 0, 3), 3.4, 11); lamp('AREA', (-5, -11, 7), (0, 0, 2), 900, '#fff2df', 4); bloom(.4, threshold=1.8)

@thing
def dinosaur():
    """The skeleton of a hunter of long ago, in a hall of its own."""
    gallery('#2f3a4c', '#5a4632'); bone = mat('bone', '#a98a62', .55, noise=.28, nscale=3.5, bump=.25); dark = mat('blackframe', '#15161a', .4); R = random.Random(3); base = V((0, -5.2, .35)); before = set(bpy.data.objects)
    block((0, -5.2, .17), (9.6, 2.6, .34), mat('plinth', '#262b36', .5), edge=.03); sand = mat('sand', '#a08a63', .95, noise=.2, nscale=3, bump=.3); block((0, -5.2, .35), (9.3, 2.3, .06), sand, edge=.02)
    xs = [-4.6, -3.6, -2.4, -1.2, -.2, .8, 1.6, 2.2, 2.65]; zs = [2.75, 2.55, 2.45, 2.45, 2.50, 2.62, 2.95, 3.42, 3.62]
    def spine(t): x = xs[0] + (xs[-1] - xs[0]) * t; return V((x, -5.2 + .22 * math.sin(max(0, -x - .5) * .55), ease(xs, zs, x)))
    n = 58
    for i in range(n): # Every bone of the back, with its spike
        t = i / (n - 1); p, q = spine(t), spine(min(1, t + .01)); size = .035 + .10 * math.sin(math.pi * min(1, t * 1.02) ** 1.5) ** .8; d = (q - p).normalized() if t < 1 else V((1, 0, .4)); o = ball(p, size, bone); o.scale = (.62, 1, 1); tube([p, p + V((-.05, 0, size + .06 + .20 * math.sin(math.pi * t) ** 1.5))], size * .26, bone); t < .52 and t > .04 and tube([p, p + V((-.06, 0, -(size + .16 * math.sin(math.pi * t * 1.6))))], size * .22, bone)
        if .1 < t < .6: [tube([p, p + V((-.02, s * (size + .10), 0))], size * .22, bone) for s in (-1, 1)]
    for i in range(13): # Ribs
        t = .555 + i * .0245; p = spine(t); w = .50 * math.sin(math.pi * (i + 2.2) / 15.5) + .10; h = 1.05 * math.sin(math.pi * (i + 3) / 17) + .10
        for s in (-1, 1): tube([p + V((-.10 * k / 9 * 1.6, s * w * math.sin(math.pi * .88 * (k / 9) ** .8), -h * (1 - math.cos(math.pi * .5 * k / 9)) - .02)) for k in range(10)], .026, bone)
    hip = spine(.555); [tube([hip + V((dx, s * .22, .12)), hip + V((dx * .4, s * .24, -.18)), hip + V((dx * .7 - .05, s * .10, -.62))], .075, bone) for s in (-1, 1) for dx in (-.34, .34)]; o = ball(hip + V((0, 0, .08)), .20, bone); o.scale = (2.1, 1.25, .9)
    def leg(s, ahead):
        k0 = hip + V((0, s * .30, -.10)); knee = k0 + V((.52 + ahead * .28, s * .06, -.88)); ankle = knee + V((-.58 + ahead * .22, 0, -.74)); foot = V((ankle.x + .26, ankle.y, .44))
        for a, b, r in ((k0, knee, .085), (knee, ankle, .062), (knee + V((-.02, s * .08, 0)), ankle, .03), (ankle, foot, .055)): tube([a, a.lerp(b, .5) + V((.02, 0, 0)), b], r, bone); ball(a, r * 1.55, bone); ball(b, r * 1.45, bone)
        for y in (-.17, 0, .17): tube([foot, foot + V((.22, y * .8, .02)), foot + V((.42, y * 1.3, -.02))], .038, bone); tube([foot + V((.42, y * 1.3, -.02)), foot + V((.54, y * 1.45, -.05))], .022, dark)
    leg(-1, 1); leg(1, -1); shoulder = spine(.86) + V((-.05, 0, -.62)); [(tube([spine(.83) + V((0, s * .34, -.20)), shoulder + V((.10, s * .30, 0))], .045, bone), tube([shoulder + V((.10, s * .30, 0)), shoulder + V((.02, s * .34, -.26)), shoulder + V((.22, s * .33, -.36))], .028, bone), [tube([shoulder + V((.22, s * .33, -.36)), shoulder + V((.33, s * .33 + y, -.43))], .013, bone) for y in (-.03, .03)]) for s in (-1, 1)]
    head = set(bpy.data.objects); o = loft('skull', [(-.12, .17, -.08, .26), (.05, .27, -.16, .34), (.34, .25, -.15, .36), (.70, .17, -.13, .27), (1.02, .13, -.10, .20), (1.16, .05, -.06, .10)], bone, 56, 60, 2.4); [cut(o, tool) for tool in (cylinder((.24, 0, .15), .095, 1, dark, 'Y'), cylinder((.55, 0, .10), .085, 1, dark, 'Y'), cylinder((.02, 0, .10), .085, 1, dark, 'Y'), cylinder((1.0, 0, .11), .035, 1, dark, 'Y'))]; solid(o); inner = loft('inner', [(-.05, .08, -.05, .2), (.5, .12, -.08, .2), (1.0, .06, -.05, .1)], mat('deep', '#2a2018', .9), 24, 20, 2.4)
    jaw = loft('jaw', [(-.10, .05, -.08, .05), (.15, .06, -.10, .05), (.70, .05, -.07, .03), (1.02, .03, -.03, .03)], bone, 24, 40, 3); jaw.hide_render = True; tooth = mat('tooth', '#e9dcc0', .3)
    for s in (-1, 1):
        q = loft('jaw', [(-.14, .035, -.11, .05), (.10, .045, -.14, .06), (.70, .04, -.10, .02), (1.04, .03, -.05, .02)], bone, 24, 40, 3); q.location = (0, s * .13, -.30); q.rotation_euler = (0, math.radians(17), -s * .06); tube([V((-.05, s * .20, -.05)), V((-.08, s * .16, -.34))], .035, bone)
        for i in range(12): x = .30 + i * .070; w = ease([.05, .34, .70, 1.02, 1.16], [.27, .25, .17, .13, .05], x) * .86; b = ease([.05, .34, .70, 1.02, 1.16], [-.16, -.15, -.13, -.10, -.06], x); bpy.ops.mesh.primitive_cone_add(radius1=.024, radius2=.002, depth=.13 + .05 * (i % 3 == 0), location=(x, s * w, b - .05), rotation=(math.pi, 0, 0)); bpy.context.object.data.materials.append(tooth); bpy.ops.mesh.primitive_cone_add(radius1=.020, radius2=.002, depth=.10, location=(x - .06, s * w * .80, -.30 - .30 * x + .10)); bpy.context.object.data.materials.append(tooth)
    g = grouped(set(bpy.data.objects) - head, (0, math.radians(4), -.10), spine(1) + V((.02, 0, -.06))); g.scale = (1.08,) * 3
    [tube([V((x, -5.2, .35)), V((x, -5.2, ease(xs, zs, x) - .10))], .022, dark) for x in (-3.1, -.2, 1.55)]; brass = mat('brasspole', '#d0a558', .2, metal=1); rope = mat('rope', '#6a1a20', .9)
    for x in (-5.6, -2.8, 0, 2.8, 5.6): cylinder((x, -7.6, .02), .14, .04, brass, 'Z', .01); cylinder((x, -7.6, .45), .02, .9, brass); ball((x, -7.6, .92), .04, brass); x < 5 and tube([V((x + 2.8 * t / 20, -7.6, .84 - .26 * math.sin(math.pi * t / 20))) for t in range(21)], .022, rope)
    for x in (-3.4, 0, 3.0): lamp('SPOT', (x + .8, -9.2, 6.2), (x, -5.2, 2.0), 900, '#ffdfb4', 44)
    lamp('AREA', (0, -11, 5), (0, -5.2, 2), 260, '#cfdcff', 7, 3); lamp('SPOT', (0, -3.0, 6.5), (.5, -5.2, 2), 400, '#a8c4ff', 60); camera_at((3.8, -16.4, 2.0), (-.55, -5.2, 2.02), 60); bloom(.2)

if __name__ == '__main__':
    folder = sys.argv[1]; os.makedirs(folder, exist_ok=True)
    for name in sys.argv[2:] or list(THINGS): reset(); MATS.clear(); THINGS[name](); finish(os.path.join(folder, name + '.png')); print('drew', name, flush=True)
