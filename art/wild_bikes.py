# Motorcycles for billionaires and trillionaires. Everything is made from scratch and looks like no real product.
# Usage: wild_bikes.py <folder> <thing> ...   (WIDE, HIGH and SAMPLES from the environment)
import fancy, fancy_more, motorcycles
from motorcycles import *
fancy.THINGS.clear()

def tree_of(o): return BVHTree.FromObject(solid(o), bpy.context.evaluated_depsgraph_get())

def gems(tree, way, side, r, m, seat, n=None):
    """A row of round stones along a line on the side of something."""
    p = smooth([(x, 0, z) for x, z in way], 14); long = [0]
    for a, b in zip(p, p[1:]): long.append(long[-1] + (b - a).length)
    n = n or int(long[-1] / (r * 2.25))
    for i in range(n + 1):
        d = long[-1] * i / n; k = min(len(p) - 2, max(j for j in range(len(p) - 1) if long[j] <= d)); q = p[k].lerp(p[k + 1], (d - long[k]) / max(1e-9, long[k + 1] - long[k])); c = seen(tree, q.x, q.z, side)
        if not c: continue
        a, b = seen(tree, q.x + .01, q.z, side), seen(tree, q.x, q.z + .01, side)
        if not a or not b: continue
        w = (a - c).cross(b - c).normalized(); w = w if w.y * side > 0 else -w; o = brilliant(c + w * r * .25, r, m); o.rotation_mode = 'QUATERNION'; o.rotation_quaternion = w.to_track_quat('Z', 'Y'); s = cylinder(c, r * 1.18, r * .5, seat, n=20); s.rotation_mode = 'QUATERNION'; s.rotation_quaternion = w.to_track_quat('Z', 'Y')

@thing
def goldbike():
    """A long cruiser in solid gold, set with diamonds, with one large stone for a headlight."""
    bike_room(at=(4.9, -4.8, 1.15), look=(-.05, 0, .50), lens=74); M = stuff(); before = set(bpy.data.objects)
    gold = paint('gold', '#e0a23a', .14, 1, .6); deep = mat('deepgold', '#b8791f', .26, metal=1, noise=.08); ivory = mat('ivory', '#efe5d0', .42, noise=.05); gem = gem_mat('#ffffff'); gem.node_tree.nodes['Principled BSDF'].inputs['Emission Strength'].default_value = .42; ruby = gem_mat('#d3122e'); M['chrome'] = gold; M['black'] = deep; M['alloy'] = deep; M['steel'] = gold; M['disc'] = deep; M['red'] = gold
    for x, r, t, w in ((1.02, .36, .062, 1.1), (-.86, .345, .095, 1.2)):
        tyre(M, x, r, t, gold, spokes=12, brake=0, wide=w, bar=.010); [ring((x, s * t * w * .84, r), r - t * 1.25, .013, ivory, 'Y', squash=.35) for s in (-1, 1)]
    fork(M, 1.02, .36, (.52, 0, .95), gold, .125, .040, .026, .6)
    for a, x, r, w in ((gold, 1.02, .36, .10), (gold, -.86, .345, .15)): o = fender_on(r, x, r + .030, -8, 172, w, a, drop=.20); ft = tree_of(o); [gems(ft, [(x + math.cos(math.radians(d)) * (r + .012), r + math.sin(math.radians(d)) * (r + .012)) for d in range(12, 165, 12)], s, .013, gem, deep) for s in (-1, 1)]
    for s in (-1, 1): pipe([(.47, s * .03, .82), (.30, s * .10, .52), (.27, s * .12, .22), (.05, s * .13, .16), (-.35, s * .13, .17), (-.86, s * .13, .345)], .020, gold); pipe([(.44, s * .03, .88), (.10, s * .06, .68), (-.30, s * .10, .58), (-.86, s * .13, .345)], .018, gold)
    crank(M, -.05, .285, deep, .54, .25, .25); pot(M, (.05, 0, .37), math.radians(24), .32, .10, 11, gold); pot(M, (-.08, 0, .37), math.radians(-24), .32, .10, 11, gold); cylinder((-.01, -.155, .56), .09, .07, gold, 'Y', .02); o = brilliant((-.01, -.20, .56), .062, ruby, 10); o.rotation_euler = (math.pi / 2, 0, 0)
    tank = loft('tank', [(-.24, .05, .70, .78), (-.08, .145, .67, .87), (.18, .19, .68, .945), (.38, .16, .73, .945), (.52, .05, .81, .90)], gold, 72, 90, 2.2); tree = tree_of(tank)
    for s in (-1, 1): gems(tree, [(-.17, .765), (.0, .745), (.2, .755), (.38, .80), (.45, .85)], s, .021, gem, deep); gems(tree, [(-.16, .80), (.0, .835), (.2, .87), (.38, .885)], s, .013, gem, deep)
    [setattr(brilliant((x, 0, z), r, gem if k % 2 else ruby, 10), 'name', 'top') for k, (x, z, r) in enumerate(((.34, .958, .024), (.25, .962, .032), (.15, .953, .024)))]
    seat = loft('seat', [(-.72, .10, .68, .76), (-.58, .175, .63, .785), (-.38, .185, .61, .72), (-.18, .11, .63, .735), (-.08, .05, .69, .75)], ivory, 56, 60, 2.8); st = tree_of(seat); [line_on(st, [(-.68, .70), (-.4, .655), (-.14, .69)], s, gold, .006) for s in (-1, 1)]
    before2 = set(bpy.data.objects); loft('shell', [(-.17, .02, -.02, .02), (-.12, .07, -.07, .07), (-.05, .105, -.105, .105), (.02, .118, -.118, .118)], gold, 48, 30, 2); o = brilliant((.02, 0, 0), .110, gem, 8); o.rotation_euler = (0, math.pi / 2, 0); ring((.022, 0, 0), .113, .011, gold, 'X'); grouped(set(bpy.data.objects) - before2, (0, 0, 0), (.72, 0, .83)); lamp('POINT', (.66, 0, .83), (0, 0, 0), 5, '#ffe9c4', .03)
    bars(M, [(.48, 0, .99), (.47, .08, 1.04), (.42, .23, 1.13), (.18, .44, 1.09)], (.36, .45, 1.25), r=.016); [tube([V((.55, s * .045, .93)), V((.49, s * .045, 1.02))], .016, gold) for s in (-1, 1)]
    for k in range(2): pipe([(.18 if k == 0 else -.21, -.09, .59), (.27 if k == 0 else -.16, -.16, .50), (.26 if k == 0 else -.08, -.18, .32), (.11 if k == 0 else 0, -.19, .20 + .11 * k), (-.40, -.19, .19 + .105 * k)], .027, gold); silencer(M, (-.42, -.195, .19 + .105 * k), (-1.20, -.20, .20 + .105 * k), .046, gold); [ring((x, -.197, .195 + .105 * k), .047, .005, deep, 'X') for x in (-.55, -.62, -1.02, -1.09)]
    for s in (-1, 1): tube([V((.18, s * .12, .20)), V((.20, s * .30, .20))], .012, gold); block((.21, s * .27, .215), (.24, .10, .02), ivory, edge=.008)
    o = brilliant((-1.255, 0, .52), .036, ruby, 10); o.rotation_euler = (0, -math.pi / 2, 0); stand(M, .0); lean(before); lamp('AREA', (1.5, -3.5, 2.4), (0, 0, .7), 120, '#fff3dc', .35); lamp('AREA', (3.2, -2.0, 1.2), (.3, 0, .8), 60, '#ffffff', .2)

@thing
def flybike():
    """A motorcycle without wheels: four fans carry it over the city."""
    dusk('#ffab78', '#7886be', '#1a2d5c', 1.15, False, False); high = 60; M = stuff(); R = random.Random(9); dark = mat('towers', '#1b2334', .55); warm = [mat('w%d' % i, c, .5, emit=e) for i, (c, e) in enumerate((('#ffc27a', 2.4), ('#ffdca8', 1.8), ('#bcd2ff', 1.5)))]
    mesh('land', [(-900, -400, -high), (900, -400, -high), (900, 1600, -high), (-900, 1600, -high)], [(0, 1, 2, 3)], mat('land', '#141c2b', .8), False)
    cam = V((5.5, -5.8, 1.85)); ahead = (V((0, 0, .1)) - cam); ahead.z = 0; ahead.normalize(); side = V((ahead.y, -ahead.x, 0)); panes = [([], []) for _ in warm]; tv, tf = [], []
    for row in range(26):
        for col in range(-15, 16):
            d = 70 + row * 26 + R.uniform(-5, 5); c = ahead * d + side * (col * 24 + R.uniform(-5, 5)); c = V((c.x, c.y, 0))
            if R.random() < .12 or abs(col * 24) > d * .75 + 40: continue
            w, l = R.uniform(6, 9), R.uniform(6, 9); h = R.uniform(14, 40) + (R.random() < .12) * R.uniform(8, 26) - high; h = min(h, -6 + row * .5) if row < 14 else h; j = len(tv); tv += [(c.x + a * w, c.y + b * l, z) for z in (-high, h) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]; tf += [(j + 4, j + 5, j + 6, j + 7)] + [(j + k, j + (k + 1) % 4, j + 4 + (k + 1) % 4, j + 4 + k) for k in range(4)]
            for face in (0, 1):
                n = 11
                for a in range(n):
                    z = h - 1.8
                    while z > -high + 3 and z > h - 48:
                        if R.random() < .36:
                            v, f = panes[min(2, int(R.random() ** 1.5 * 3))]; u = (a + .5) / n * 2 - 1; q = len(v); s = .040
                            v += [((c.x + (u + b * s) * w, c.y - l - .05, z + g) if face == 0 else (c.x + w + .05, c.y + (u + b * s) * l, z + g)) for b, g in ((-1, -.5), (1, -.5), (1, .5), (-1, .5))]; f.append((q, q + 1, q + 2, q + 3))
                        z -= 2.1
    mesh('towers', tv, tf, dark, False); [mesh('panes', v, f, m, False) for (v, f), m in zip(panes, warm)]
    before = set(bpy.data.objects); body = paint('body', '#b3261e', .13, .15); shell = paint('shell', '#eef0f3', .16, .05); dk = paint('dark', '#14181f', .2, .4); glow = mat('glow', '#7fd8ff', .3, emit=5); al = M['alloy']
    o = loft('spine', [(-1.05, .03, .52, .60), (-.80, .11, .38, .66), (-.40, .16, .26, .66), (.05, .19, .20, .78), (.38, .20, .24, .86), (.70, .15, .34, .78), (.98, .07, .44, .66), (1.12, .015, .50, .58)], body, 80, 120, 2.4); tree = tree_of(o)
    loft('keel', [(-.62, .06, .16, .36), (-.35, .15, .08, .36), (.15, .165, .06, .34), (.50, .08, .16, .36)], dk, 64, 60, 3)
    for s in (-1, 1):
        for x, r in ((.92, .37), (-.88, .40)):
            y, z = s * .62, .34; prof = [(r, -.055), (r + .035, -.045), (r + .05, .0), (r + .035, .05), (r, .06), (r - .012, .0), (r, -.055)]; t = turned((x, y, z), prof, shell); ring((x, y, z - .058), r + .012, .007, glow); ring((x, y, z + .062), r + .012, .005, al)
            for k in range(7): a = 2 * math.pi * k / 7; foil('blade', (x + math.cos(a) * .06, y + math.sin(a) * .06, z + .01), (x + math.cos(a) * (r - .02), y + math.sin(a) * (r - .02), z + .01), .10, .06, .0, dk, .10)
            turned((x, y, z), [(.075, -.05), (.075, .02), (.05, .06), (.0, .075)], al); [tube([V((x + math.cos(a) * .06, y + math.sin(a) * .06, z - .035)), V((x + math.cos(a) * r, y + math.sin(a) * r, z - .035))], .011, al) for a in (math.pi / 4 + math.pi / 2 * k for k in range(4))]
            pipe([(x * .45, s * .12, .42), (x * .72, s * .20, .43), (x * .93, s * (.62 - r) , .37)], .042, dk)
        line_on(tree, [(-.90, .56), (-.35, .48), (.2, .50), (.7, .56), (1.0, .56)], s, shell, .012); line_on(tree, [(.80, .66), (.92, .63), (1.02, .60)], s, M['lamp'], .012); tube([V((-.30, s * .15, .26)), V((-.32, s * .30, .25))], .014, al)
    loft('seat', [(-.72, .09, .66, .74), (-.56, .14, .62, .725), (-.30, .145, .62, .70), (-.08, .08, .66, .76)], M['tan'], 56, 40, 3); bars(M, [(.36, .02, .84), (.33, .14, .90), (.20, .32, .88)], r=.014)
    loft('screen', [(.26, .08, .84, .96), (.40, .14, .80, 1.02), (.58, .13, .76, .93), (.76, .06, .74, .79)], mat('smoke', '#1b222b', .03, spec=1), 48, 40, 2.3); block((-1.05, 0, .56), (.014, .09, .02), M['tail'], edge=.004)
    grouped(set(bpy.data.objects) - before, (math.radians(-7), math.radians(-5), 0)); lamp('SUN', (0, 0, 4), (-2.5, 6, .5), 1.6, '#ffd2ac'); lamp('AREA', (3, -4, 4), (0, 0, .4), 260, '#ffe9d2', 3); lamp('AREA', (-3, -4, 1), (0, 0, .4), 90, '#bcd2ff', 2); camera_at(tuple(cam), (0, 0, .42), 108, focus=(.3, -.4, .5), stop=1.1); bloom(.3)

def flame(at, r, long):
    """A rocket flame toward -x: a white heart in an orange coat, fading out along its way."""
    for k, (c, e, a, w, l) in enumerate((('#ff4400', 1.6, .55, 1.15, 1.0), ('#ff8a10', 2.2, .65, .86, .74), ('#dfe9ff', 7, .85, .56, .42))):
        m = bpy.data.materials.new('flame%d' % k); m.use_nodes = True; t = m.node_tree; t.nodes.clear(); N = lambda q: t.nodes.new('ShaderNode' + q); out, em, clear, mix, tc, sep, ramp = N('OutputMaterial'), N('Emission'), N('BsdfTransparent'), N('MixShader'), N('TexCoord'), N('SeparateXYZ'), N('ValToRGB')
        em.inputs['Color'].default_value = hexc(c); em.inputs['Strength'].default_value = e; q = ramp.color_ramp.elements; q[0].position = .05; q[0].color = (a, a, a, 1); q[1].position = .95; q[1].color = (0, 0, 0, 1); t.links.new(tc.outputs['Generated'], sep.inputs[0]); t.links.new(sep.outputs['Z'], ramp.inputs['Fac']); t.links.new(ramp.outputs['Color'], mix.inputs[0]); t.links.new(clear.outputs[0], mix.inputs[1]); t.links.new(em.outputs[0], mix.inputs[2]); t.links.new(mix.outputs[0], out.inputs['Surface'])
        o = turned(at, [(r * w * (1 + .22 * math.sin(math.pi * min(1, u * 1.8))) * max(0, 1 - u ** 1.7) ** .7 + .0005, long * l * u) for u in (i / 30 for i in range(31))], m, 48); o.rotation_euler = (0, -math.pi / 2, 0)

@thing
def rocketbike():
    """A long bike with three rocket engines at the back."""
    bike_room(at=(5.6, -5.4, 1.25), look=(-.28, 0, .50), lens=66); M = stuff(); before = set(bpy.data.objects); white = paint('white2', '#eceef1', .15, .1); red = paint('red2', '#c4321c', .15, .1); steel = mat('nozzle', '#8f8a86', .28, metal=1, noise=.1); b = M['black']; al = M['alloy']; r = .33
    for x, t, w in ((1.22, .05, 1.1), (-.92, .085, 1.35)): ring((x, 0, r), r - t, t, M['rubber'], 'Y', squash=w); [cylinder((x, s * t * w * .52, r), r - t * 1.6, .02, al, 'Y', .006) for s in (-1, 1)]; [ring((x, s * (t * w * .52 + .012), r), (r - t * 1.6) * q, .004, red, 'Y') for s in (-1, 1) for q in (.55, .92)]; [cylinder((x, s * (t * w * .55 + .01), r), .045, .03, red, 'Y', .008) for s in (-1, 1)]
    o = loft('body', [(-1.10, .20, .30, .78), (-.80, .235, .26, .82), (-.35, .20, .22, .74), (.10, .19, .20, .76), (.50, .19, .24, .86), (.88, .17, .42, .88), (1.22, .135, .56, .87), (1.50, .085, .62, .82), (1.72, .012, .705, .735)], white, 88, 140, 2.3); cut(o, cylinder((-.92, 0, r - .05), .385, .28, b, 'Y')); cut(o, cylinder((1.22, 0, r), .375, .22, b, 'Y')); tree = tree_of(o)
    for s in (-1, 1):
        for w, h in ((0, .030), (.055, .007), (-.05, .007)): line_on(tree, [(-1.05, .60 + w), (-.4, .52 + w), (.2, .55 + w), (.8, .66 + w), (1.25, .72 + w), (1.55, .72 + w * .5)], s, red, h)
        line_on(tree, [(1.30, .79), (1.42, .775), (1.54, .755)], s, M['lamp'], .009); pipe([(1.22, s * .10, r), (1.08, s * .13, .50), (.86, s * .12, .62)], .026, al); tube([V((-.92, s * .14, r)), V((-.35, s * .15, .32))], .030, al); foil('fin', (-.92, s * .20, .62), (-1.28, s * .62, .74), .50, .22, .28, red, .07); tube([V((-.44, s * .15, .34)), V((-.46, s * .29, .34))], .012, al)
    foil('tail', (-.86, 0, .78), (-1.30, 0, 1.36), .52, .24, .30, red, .07)
    for y, z, q in ((-.115, .44, .098), (.115, .44, .098), (0, .655, .115)):
        n = turned((-1.06, y, z), [(q * .55, 0), (q * .62, .06), (q * .92, .20), (q * 1.05, .33), (q * 1.0, .33), (q * .85, .20), (q * .3, .05)], steel, 64); n.rotation_euler = (0, -math.pi / 2, 0); [ring((-1.06 - h, y, z), q * k, .004, b, 'X') for h, k in ((.10, .73), (.20, .93), (.28, 1.02))]; flame((-1.36, y, z), q * .80, .95)
    loft('seat', [(-.62, .06, .76, .86), (-.50, .13, .72, .84), (-.25, .135, .71, .775), (-.02, .07, .73, .79)], M['leather'], 48, 40, 3); bars(M, [(.56, .02, .84), (.54, .13, .85), (.42, .29, .80)], r=.013); loft('screen', [(.40, .07, .84, .95), (.56, .12, .80, .985), (.78, .11, .78, .90), (1.0, .05, .76, .805)], mat('smoke', '#1b222b', .03, spec=1), 48, 40, 2.3)
    [cylinder((-.30 + .17 * k, 0, .30), .055, .42, al, 'Y', .015) for k in range(3)]; lamp('POINT', (-1.75, -.1, .55), (0, 0, 0), 70, '#ff9a4a', .15); lean(before, -1); stand(M, .1); bloom(.5)

@thing
def moonbike():
    """A motorcycle for the Moon, with wheels of woven wire, and the Earth in the sky."""
    sky('#000104', '#000104', '#000104', .25); M = stuff(); fancy_more.stars(900, power=6, away=5000); fancy_more.earth((-1620, 2700, 470), 210, (.3, .2, 2.2)); R = random.Random(8); dust = mat('dust', '#8b8a88', 1, noise=.16, nscale=6, bump=.35, spec=.1); far = mat('far', '#8b8a88', 1, noise=.18, nscale=.05, bump=.5, spec=.1)
    holes = [(R.uniform(-14, 14), R.uniform(-3, 26), R.uniform(.25, 1.6)) for _ in range(70)]; holes = [h for h in holes if (h[0] ** 2 + h[1] ** 2) ** .5 > h[2] * 1.7 + 1.9]
    def height(x, y):
        z = (.05 * math.sin(x * .7 + 1) * math.cos(y * .6) + .012 * math.sin(x * 3.1 + y * 1.7)) * min(1, max(0, (math.hypot(x, y) - 1.5) / 2)) + max(0, y - 13) ** 1.2 * .07 * (1 + .6 * math.sin(x * .25 + .7))
        for a, b, r in holes:
            d = math.hypot(x - a, y - b) / r
            if d < 1.6: z += r * .22 * (d * d - 1) if d < 1 else r * .07 * math.exp(-((d - 1.05) / .2) ** 2)
        return z
    n = 300; v = [((i / n - .5) * (20 + 90 * (k / n) ** 1.4), -9 + 44 * (k / n) ** 1.3) for i in range(n + 1) for k in range(n + 1)]; mesh('moon', [(x, y, height(x, y)) for x, y in v], [(i * (n + 1) + k, (i + 1) * (n + 1) + k, (i + 1) * (n + 1) + k + 1, i * (n + 1) + k + 1) for i in range(n) for k in range(n)], dust)
    hv, hf = [], []; N = 160
    for i in range(N + 1):
        x = (i / N - .5) * 2600; h = 40 + 70 * abs(math.sin(x * .0042 + .8)) + 30 * abs(math.sin(x * .011)) + 6 * math.sin(x * .05); hv += [(x, 700, -20), (x, 860, h), (x, 1100, h * .6)]
    for i in range(N): hf += [(3 * i, 3 * i + 3, 3 * i + 4, 3 * i + 1), (3 * i + 1, 3 * i + 4, 3 * i + 5, 3 * i + 2)]
    mesh('hills', hv, hf, far); mesh('plain', [(-1500, 24, -.6), (1500, 24, -.6), (1500, 760, -.6), (-1500, 760, -.6)], [(0, 1, 2, 3)], far, False); rock = mat('rock', '#6f6e6c', 1, noise=.2)
    for _ in range(170):
        x, y = R.uniform(-9, 9), R.uniform(-3.5, 18); s = R.uniform(.015, .14) * (1 + max(0, y) * .06)
        if math.hypot(x, y) > 1.8: bpy.ops.mesh.primitive_ico_sphere_add(radius=s, subdivisions=2, location=(x, y, height(x, y)), rotation=(R.random() * 3, R.random() * 3, 0)); bpy.context.object.scale = (1, .8, .65); bpy.context.object.data.materials.append(rock)
    before = set(bpy.data.objects); white = paint('white2', '#eceef1', .3, 0, .4); foil_ = mat('foil', '#d99b33', .22, metal=1, noise=.3, nscale=22, bump=.9); al = M['alloy']; wire = mat('wire', '#c9ced4', .3, metal=1); orange = paint('orange', '#d9641e', .3, 0, .4); b = M['black']; r = .40
    for x in (.86, -.86): # Woven wheels
        wide = .13
        for k in range(44):
            for s in (-1, 1):
                a = 2 * math.pi * k / 44; tube([V((x + math.cos(a + s * .22 * (u * 2 - 1)) * (r - .10 + .10 * math.sin(math.pi * u) ** .6), wide * (2 * u - 1), r + math.sin(a + s * .22 * (u * 2 - 1)) * (r - .10 + .10 * math.sin(math.pi * u) ** .6))) for u in (i / 12 for i in range(13))], .0045, wire)
        for k in range(22): a = 2 * math.pi * k / 22; o = block((x + math.cos(a) * (r + .002), 0, r + math.sin(a) * (r + .002)), (.05, .15, .008), orange if k % 11 == 0 else al, 0, .002); o.rotation_euler = (0, math.pi / 2 - a, 0)
        for s in (-1, 1): ring((x, s * wide, r), r - .10, .012, al, 'Y'); [tube([V((x, s * .05, r)), V((x + math.cos(a) * (r - .10), s * wide, r + math.sin(a) * (r - .10)))], .010, al) for a in (2 * math.pi * k / 8 for k in range(8))]
        cylinder((x, 0, r), .10, .17, foil_, 'Y', .02); cylinder((x, 0, r), .05, .22, al, 'Y', .01); fender_on(r, x, r + .055, 25, 160, .15, white, drop=.03)
    for s in (-1, 1):
        tube([V((.86, s * .17, r)), V((.62, s * .15, .86)), V((.50, s * .08, 1.02))], .022, al); pipe([(-.86, s * .17, r), (-.55, s * .16, .44), (-.25, s * .13, .42)], .026, al); pipe([(.55, s * .05, .92), (.34, s * .15, .60), (.30, s * .16, .34), (-.30, s * .16, .34), (-.42, s * .14, .66), (.10, s * .10, .76), (.52, s * .05, .96)], .018, al); tube([V((-.40, s * .14, .64)), V((-.80, s * .12, .84))], .018, al); block((.05, s * .27, .36), (.26, .12, .02), al, edge=.005)
    o = loft('pack', [(-.32, .12, .30, .60), (-.22, .175, .26, .66), (.18, .175, .26, .66), (.29, .12, .30, .62)], foil_, 72, 50, 6); tree = tree_of(o); [line_on(tree, [(x, .30), (x, .62)], s, al, .006) for s in (-1, 1) for x in (-.12, .08)]
    q = loft('tank', [(-.16, .10, .70, .84), (.05, .155, .68, .94), (.32, .15, .74, .98), (.50, .07, .84, .96)], white, 64, 50, 2.8); tq = tree_of(q); [line_on(tq, [(-.10, .76), (.15, .79), (.42, .87)], s, orange, .016) for s in (-1, 1)]
    loft('seat', [(-.66, .13, .78, .87), (-.50, .16, .74, .86), (-.24, .15, .72, .82), (-.10, .08, .74, .84)], mat('greyseat', '#3c4148', .8, noise=.1), 48, 40, 3.4); bars(M, [(.50, .02, 1.03), (.47, .14, 1.07), (.34, .36, 1.05)], r=.015); headlamp(M, (.72, 0, .95), .075, white, .12); [headlamp(M, (.70, s * .14, .84), .042, al, .07) for s in (-1, 1)]
    solar = mat('solar', '#142a6b', .2, metal=.3); o = block((-.86, 0, 1.10), (.52, .62, .022), solar, 0, .004); o.rotation_euler = (0, -.22, 0); [setattr(block((-.86 + dx, dy, 1.112 + dx * .22), (.006 if dx or not dy else .5, .60 if dx or not dy else .006, .006), al), 'rotation_euler', (0, -.22, 0)) for dx, dy in ((-.13, 0), (.001, 0), (.13, 0), (0, .15), (0, -.15))]; [tube([V((-.80, s * .12, .84)), V((-.86, s * .14, 1.08))], .013, al) for s in (-1, 1)]
    tube([V((-1.02, .10, .86)), V((-1.06, .10, 1.55))], .007, al); before2 = set(bpy.data.objects); turned((0, 0, 0), [(.0, 0), (.06, .012), (.11, .045), (.115, .045), (.06, .006), (0, -.008)], white, 48); tube([V((0, 0, 0)), V((0, 0, .08))], .005, al); grouped(set(bpy.data.objects) - before2, (.5, .9, 0), (.38, -.34, 1.30)); tube([V((.38, -.33, 1.05)), V((.38, -.34, 1.30))], .007, al)
    [block((-.42, s * .22, .56), (.34, .12, .24), white, edge=.03) for s in (-1, 1)]; [block((-.42, s * .283, .56), (.05, .012, .18), orange, edge=.003) for s in (-1, 1)]; block((-.68, 0, .82), (.02, .16, .03), M['tail'], edge=.006); lean(before, -3); tube([V((-.1, .14, .34)), V((-.05, .36, .02))], .014, al)
    [setattr(bpy.data.objects[k], 'visible_shadow', False) for k in ('hills',)]; lamp('SUN', (0, 0, 4), (-3.4, 4.0, 0), 5.5, '#fff4e4'); lamp('AREA', (-4, -5, 2.2), (0, 0, .5), 60, '#9db8ff', 3); camera_at((4.4, -5.0, .92), (-.02, 0, .86), 84, focus=(.2, -.3, .6), stop=5.6); bloom(.2)

@thing
def starbike():
    """A white shell on two wheels without hubs, with a small star shining inside it."""
    bike_room(at=(4.8, -5.0, 1.0), look=(-.02, 0, .52), lens=74); M = stuff(); before = set(bpy.data.objects); shell = paint('shell', '#f1f2f4', .10, .05); dk = paint('dark', '#0c0e13', .12, .4); gold = mat('ringgold', '#e2b45c', .16, metal=1); halo = mat('halo', '#ffc56a', .3, emit=7); clear = mat('clear', '#ffffff', 0, trans=1, alpha=.18); r = .42; X = 1.0
    for x in (X, -X): # Wheels without hubs
        ring((x, 0, r), r - .055, .055, M['rubber'], 'Y', squash=1.25)
        for s in (-1, 1): t = turned((x, 0, r), [(r - .125, .0), (r - .120, .055), (r - .085, .060), (r - .080, .0)], dk); t.rotation_euler = (-s * math.pi / 2, 0, 0); ring((x, s * .061, r), r - .100, .006, halo, 'Y')
        ring((x, 0, r), r - .135, .012, gold, 'Y', squash=3)
    o = loft('shell', [(-1.42, .02, .74, .80), (-1.15, .10, .66, .90), (-.75, .16, .44, .86), (-.35, .20, .20, .80), (.0, .215, .14, .86), (.38, .20, .20, .96), (.76, .175, .48, 1.0), (1.12, .135, .70, 1.01), (1.38, .08, .77, .96), (1.56, .012, .85, .88)], shell, 96, 150, 2.3); C = V((.02, 0, .47)); R0 = .235
    for x in (X, -X): cut(o, cylinder((x, 0, r), r + .035, .60, dk, 'Y'))
    cut(o, cylinder(tuple(C), R0 + .012, .80, dk, 'Y')); tree = tree_of(o)
    star = bpy.data.materials.new('star'); star.use_nodes = True; t = star.node_tree; t.nodes.clear(); N = lambda k: t.nodes.new('ShaderNode' + k); out, em, noise, ramp, face, add = N('OutputMaterial'), N('Emission'), N('TexNoise'), N('ValToRGB'), N('LayerWeight'), N('Math'); tc = N('TexCoord'); noise.inputs['Scale'].default_value = 5; noise.inputs['Detail'].default_value = 8; noise.inputs['Distortion'].default_value = 1.2; face.inputs['Blend'].default_value = .5; add.operation = 'MULTIPLY_ADD'; add.inputs[1].default_value = .42; t.links.new(tc.outputs['Normal'], noise.inputs['Vector']); t.links.new(noise.outputs['Fac'], add.inputs[0]); t.links.new(face.outputs['Facing'], add.inputs[2]); t.links.new(add.outputs[0], ramp.inputs['Fac']); e = ramp.color_ramp.elements; e[0].position = .22; e[0].color = hexc('#ffe27a'); e[1].position = .95; e[1].color = hexc('#ff4d00'); q = e.new(.50); q.color = hexc('#ffa514'); t.links.new(ramp.outputs['Color'], em.inputs['Color']); em.inputs['Strength'].default_value = 1.9; t.links.new(em.outputs['Emission'], out.inputs['Surface'])
    liner = turned(tuple(C), [(R0 + .008, -.206), (R0 + .008, .206)], dk); liner.rotation_euler = (math.pi / 2, 0, 0); s0 = ball(tuple(C), .182, star); ball(tuple(C), R0 - .004, clear); s0.visible_shadow = False
    for s in (-1, 1): ring((C.x, s * .205, C.z), R0 + .010, .016, gold, 'Y'); ring((C.x, s * .222, C.z), R0 + .030, .004, halo, 'Y')
    for k, (a, b) in enumerate(((.3, .5), (1.4, -.4), (2.5, .2))): o2 = ring(tuple(C), .208, .0045, gold); o2.rotation_euler = (a, b, 0)
    [tube([C + V((math.cos(a) * 0.182, 0, math.sin(a) * 0.182)), C + V((math.cos(a) * (R0 + .01), 0, math.sin(a) * (R0 + .01)))], .007, gold) for a in (math.pi / 6 + math.pi / 3 * k for k in range(6))]
    for s in (-1, 1): line_on(tree, [(-1.30, .80), (-.80, .74), (-.35, .76), (.3, .80), (.8, .87), (1.2, .90), (1.48, .87)], s, gold, .006); line_on(tree, [(-.28, .26), (0, .185), (.30, .26)], s, halo, .005); line_on(tree, [(1.16, .94), (1.30, .925), (1.42, .90)], s, M['lamp'], .010)
    loft('seat', [(-.82, .07, .84, .915), (-.62, .115, .79, .885), (-.34, .12, .77, .835), (-.10, .06, .80, .86)], dk, 56, 40, 3); bars(M, [(.62, .02, .95), (.58, .15, .965), (.42, .32, .93)], r=.014); block((-1.41, 0, .77), (.02, .06, .016), M['tail'], edge=.004); lamp('POINT', tuple(C), (0, 0, 0), 14, '#ff9a34', .13)
    lean(before, -3); stand(M, -.25); bloom(.45)

if __name__ == '__main__':
    folder = sys.argv[1]; os.makedirs(folder, exist_ok=True)
    for name in sys.argv[2:] or list(THINGS): reset(); MATS.clear(); THINGS[name](); finish(os.path.join(folder, name + '.png')); print('drew', name, flush=True)
