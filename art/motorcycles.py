# Motorcycles to own. Everything is made from scratch and looks like no real product.
# Usage: motorcycles.py <folder> <thing> ...   (WIDE, HIGH and SAMPLES from the environment)
import fancy
from fancy import *
fancy.THINGS.clear()

def smooth(points, n=10):
    """A soft curve through the points."""
    p = [V(q) for q in points]; p = [p[0] * 2 - p[1]] + p + [p[-1] * 2 - p[-2]]; out = []
    for a, b, c, d in zip(p, p[1:], p[2:], p[3:]):
        for k in range(n): t = k / n; out.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return out + [p[-2]]

def pipe(points, r, m): return tube(smooth(points), r, m)

def stuff():
    return dict(rubber=mat('rubber', '#101113', .7, noise=.05), black=mat('trimblack', '#0b0c0e', .4), chrome=mat('chrome', '#dfe2e6', .08, metal=1), steel=mat('steel', '#8d9299', .28, metal=1), alloy=mat('alloy', '#b9bdc3', .35, metal=1, noise=.05), disc=mat('disc', '#7b7f85', .25, metal=1), red=mat('caliper', '#a31919', .35),
                lamp=mat('headlight', '#fff1d0', .2, emit=9), tail=mat('taillight', '#ff2a1a', .3, emit=5), glass=mat('screen', '#9fb4c4', .02, alpha=.35, spec=1), tan=mat('tan', '#7a4420', .55, noise=.1), leather=mat('leather', '#17120f', .5, noise=.1))

def tyre(M, x, r, t, rim, spokes=0, y=0, brake=1, wide=1.1, bar=.014):
    """One wheel. Without spokes given it has thin wires."""
    ring((x, y, r), r - t, t, M['rubber'], 'Y', squash=wide); q = r - 2 * t + .012; ring((x, y, r), q, .017, rim, 'Y', squash=t * wide / .017 * .55)
    cylinder((x, y, r), .042, .15, rim, 'Y', .006); cylinder((x, y, r), .016, .21, M['chrome'], 'Y', .004)
    if spokes:
        for i in range(spokes):
            a = 2 * math.pi * i / spokes
            for s in (-1, 1): tube([V((x + math.cos(a) * .03, y + s * .035, r + math.sin(a) * .03)), V((x + math.cos(a + s * .16) * q, y + s * .012, r + math.sin(a + s * .16) * q))], bar, rim)
    else:
        for i in range(40):
            a = 2 * math.pi * i / 40; e = a + (.5 if i % 4 < 2 else -.5); s = 1 if i % 2 else -1; tube([V((x + math.cos(a) * .038, y + s * .055, r + math.sin(a) * .038)), V((x + math.cos(e) * q, y, r + math.sin(e) * q))], .0028, rim)
    for s in (-1, 1)[:brake]:
        g = ring((x, y + s * .072, r), q * .56, q * .10, M['disc'], 'Y', squash=.05); [tube([V((x + math.cos(a) * .04, y + s * .068, r + math.sin(a) * .04)), V((x + math.cos(a + .3) * q * .48, y + s * .072, r + math.sin(a + .3) * q * .48))], .006, M['disc']) for a in (2 * math.pi * k / 6 for k in range(6))]; block((x - q * .52, y + s * .075, r + q * .20), (.05, .045, .10), M['red'], edge=.01)

def fender(x, r, a0, a1, wide, m, y=0, drop=.045):
    v, f = [], []; N_, K = 60, 14
    for i in range(N_ + 1):
        a = math.radians(a0 + (a1 - a0) * i / N_); end = min(1, (min(i, N_ - i) / 4) ** .5)
        for k in range(K + 1): u = 2 * k / K - 1; q = r - drop * abs(u) ** 2.6; v.append((x + math.cos(a) * q, y + wide * u * (.55 + .45 * end), r0_(r) + math.sin(a) * q))
    for i in range(N_):
        for k in range(K): j = i * (K + 1) + k; f.append((j, j + 1, j + K + 2, j + K + 1))
    o = mesh('fender', v, f, m); d = o.modifiers.new('thick', 'SOLIDIFY'); d.thickness = .006; return o

AXLE = [.33]
def r0_(r): return AXLE[0]
def fender_on(axle, *a, **k): AXLE[0] = axle; return fender(*a, **k)

def fork(M, x, r, top, m, apart=.095, low=.030, thin=.020, split=.5):
    a, b = V((x, 0, r)), V(top)
    for s in (-1, 1): y = V((0, s * apart, 0)); c = a.lerp(b, split); tube([a + y, c + y], low, m); tube([c + y, b + y], thin, M['chrome']); ball(a + y, low * 1.15, m)
    for t in (.80, .98): q = a.lerp(b, t); block(tuple(q), (.06, apart * 2 + .07, .028), M['black'], edge=.01)
    return b

def headlamp(M, at, r, shell, deep=.13, tilt=0):
    before = set(bpy.data.objects); loft('lampshell', [(-deep, r * .12, -r * .12, r * .12), (-deep * .75, r * .62, -r * .62, r * .62), (-deep * .3, r * .95, -r * .95, r * .95), (0, r, -r, r)], shell, 48, 30, 2); cylinder((.002, 0, 0), r * .9, .012, M['lamp'], 'X'); ring((.006, 0, 0), r * .96, r * .08, M['chrome'], 'X')
    return grouped(set(bpy.data.objects) - before, (0, tilt, 0), at)

def bars(M, way, mirrors=None, grip=.115, r=.013):
    """The handlebar from its middle to one end, and the same again on the other side."""
    for s in (-1, 1):
        p = smooth([(x, y * s, z) for x, y, z in way]); tube(p, r, M['chrome']); e, d = p[-1], (p[-1] - p[-4]).normalized(); tube([e - d * grip, e], .019, M['rubber']); tube([e - d * (grip + .03), e - d * (grip + .01)], .024, M['black']); pipe([e - d * (grip + .02) + V((.03, 0, -.005)), e - d * grip * .5 + V((.075, 0, -.02)), e + V((.06, s * .005, -.02))], .006, M['chrome'])
        if mirrors: x, y, z = mirrors; tube([e - d * (grip + .02), V((x, s * y, z))], .006, M['chrome']); o = cylinder((x, s * y, z), .052, .014, M['black'], 'X', .005); o.scale = (1.35, 1, 1)

def pot(M, at, lean, h=.27, r=.085, fins=9, m=None, side=-1):
    """An engine cylinder with cooling fins."""
    before = set(bpy.data.objects); m = m or M['alloy']; cylinder((0, 0, h * .4), r * .78, h * .8, M['steel'])
    for k in range(fins): cylinder((0, 0, h * .08 + k * h * .72 / fins), r * (1 if k < fins - 2 else 1.06), .009, m, 'Z', .003)
    block((0, 0, h * .86), (r * 1.75, r * 1.75, h * .14), m, edge=.018); block((0, 0, h * .97), (r * 1.35, r * 1.5, h * .10), M['chrome'], edge=.02); [cylinder((q, w, h * 1.03), .008, .02, M['steel'], 'Z', n=6) for q in (-r * .45, r * .45) for w in (-r * .5, r * .5)]
    return grouped(set(bpy.data.objects) - before, (0, lean, 0), at)

def crank(M, x, z, m, long=.40, tall=.22, wide=.22):
    block((x, 0, z), (long, wide, tall), m, edge=.05)
    for q, r in ((-long * .28, tall * .40), (long * .20, tall * .52)): cylinder((x + q, 0, z), r, wide + .07, m, 'Y', .015); cylinder((x + q, 0, z), r * .72, wide + .085, M['chrome'], 'Y', .008); [cylinder((x + q + math.cos(a) * r * .86, 0, z + math.sin(a) * r * .86), .007, wide + .082, M['steel'], 'Y', n=6) for a in (math.pi * k / 4 for k in range(8))]

def silencer(M, a, b, r, m, tip=None):
    a, b = V(a), V(b); d = (b - a).normalized(); tube([a, b], r, m); tube([a - d * .05, a], r * .8, m); tube([b, b + d * .03], r * .86, m); tube([b + d * .024, b + d * .032], r * .62, M['black'])

def bike_room(at=(4.5, -4.5, 1.15), look=(.02, 0, .52), lens=86):
    car_room(at=at, look=look, lens=lens * 1.48); lamp('AREA', (2.5, -5, 3.2), (0, 0, .4), 260, '#ffe9d2', 3, 2); lamp('AREA', (-4, -4, 1.6), (0, 0, .5), 90, '#cfe0ff', 1.2, 2.4); camera_focus()

def camera_focus():
    c = bpy.context.scene.camera
    if c: c.data.dof.aperture_fstop = 2.8

def lean(before, deg=-4): grouped([o for o in set(bpy.data.objects) - before], (math.radians(deg), 0, 0))
def stand(M, x=-.12): tube([V((x, .10, .24)), V((x + .04, .27, .035))], .014, M['steel']); block((x + .045, .28, .03), (.07, .05, .012), M['steel'], edge=.004)

@thing
def scooter():
    """A step-through town scooter on tall wheels, with a leather case on its rack."""
    bike_room(look=(-.03, 0, .56), lens=88); M = stuff(); before = set(bpy.data.objects); cream = paint('cream', '#efe6d2', .16, 0); teal = paint('teal', '#1f7f86', .15, .1); b = M['black']
    r = .285
    for x in (-.66, .64): tyre(M, x, r, .052, M['chrome'], spokes=7, bar=.012)
    loft('rear', [(-.98, .035, .60, .66), (-.86, .10, .52, .72), (-.60, .155, .47, .75), (-.32, .150, .36, .74), (-.16, .10, .32, .62), (-.10, .05, .32, .48)], teal, 64, 70, 2.8); loft('belly', [(-.36, .12, .22, .40), (-.20, .15, .19, .34), (.10, .15, .19, .30), (.30, .12, .21, .34)], b, 48, 40, 4)
    block((-.02, 0, .325), (.50, .34, .035), cream, edge=.015); [block((q, 0, .345), (.018, .27, .008), M['rubber'], edge=.002) for q in (-.16, -.09, -.02, .05, .12)]
    v, f = [], []; way = smooth([(.17, 0, .32), (.30, 0, .36), (.37, 0, .50), (.36, 0, .72), (.32, 0, .93)], 8); K = 24 # The shield before the knees
    for i, p in enumerate(way):
        t = i / (len(way) - 1); w = .165 + .045 * math.sin(math.pi * min(1, t * 1.05)) - .07 * max(0, t - .75) / .25
        for k in range(K + 1): u = 2 * k / K - 1; v.append(p + V((-.085 * u * u, w * u, 0)))
    for i in range(len(way) - 1):
        for k in range(K): j = i * (K + 1) + k; f.append((j, j + 1, j + K + 2, j + K + 1))
    o = mesh('shield', v, f, teal); d = o.modifiers.new('t', 'SOLIDIFY'); d.thickness = .022; d.offset = 0; tube([v[i * (K + 1)] for i in range(len(way))], .012, M['chrome']); tube([v[i * (K + 1) + K] for i in range(len(way))], .012, M['chrome'])
    loft('nose', [(.30, .075, .42, .96), (.38, .085, .46, 1.0), (.45, .06, .52, .98), (.485, .02, .62, .90)], cream, 48, 40, 2.6); headlamp(M, (.505, 0, .82), .075, M['chrome'], .10); [ball((.40, s * .125, .68), .024, mat('amber', '#ff9a2a', .3, emit=1.5)) for s in (-1, 1)]
    fork(M, .64, r, (.40, 0, .74), cream, .085, .028, .02, .7); fender_on(r, .64, r + .045, 20, 165, .072, cream); fender_on(r, -.66, r + .04, 60, 200, .07, b)
    loft('seat', [(-.86, .09, .72, .80), (-.70, .135, .72, .845), (-.42, .135, .72, .83), (-.20, .075, .70, .79)], M['tan'], 56, 50, 3.2); tube([V((-.84, -.13, .755)), V((-.5, -.143, .755)), V((-.22, -.09, .745))], .005, cream)
    bars(M, [(.30, 0, 1.0), (.29, .12, 1.03), (.20, .33, 1.02)], (.30, .30, 1.18), r=.015); loft('neck', [(.22, .05, .95, 1.03), (.32, .075, .93, 1.06), (.40, .05, .95, 1.04)], cream, 40, 24, 2.6)
    for s in (-1, 1): tube([V((-.78, s * .10, .74)), V((-1.10, s * .10, .78))], .009, M['chrome'])
    for x in (-.86, -.94, -1.02, -1.10): tube([V((x, -.10, .755 + (-.86 - x) * .1)), V((x, .10, .755 + (-.86 - x) * .1))], .008, M['chrome'])
    block((-1.0, 0, .885), (.25, .36, .20), M['tan'], edge=.03); [block((-1.0, y, .885), (.258, .025, .208), M['leather'], edge=.004) for y in (-.11, .11)]; [block((-.868, y, .90), (.012, .034, .04), mat('brass', '#c9a35c', .2, metal=1), edge=.004) for y in (-.11, .11)]
    ball((-.985, 0, .63), .035, M['tail']); block((-.58, -.11, r), (.36, .07, .15), M['alloy'], edge=.04); silencer(M, (-.38, -.15, .22), (-.86, -.16, .30), .042, M['chrome']); [tube([V((x, -.157, .50)), V((x + .02, -.157, .60))], .006, b) for x in (-.50, -.54, -.58, -.62)]
    stand(M); lean(before)

@thing
def sportbike():
    """A racing motorcycle for the road."""
    bike_room(look=(-.02, 0, .55), lens=86); M = stuff(); before = set(bpy.data.objects); p = paint('paint', '#c8d21a', .16, .1); dark = paint('dark', '#15181d', .22, .4); b = M['black']; gold = mat('goldfork', '#b98a3a', .25, metal=1); r = .315
    tyre(M, .73, r, .060, dark, spokes=6, brake=2, wide=1.05); tyre(M, -.68, r, .076, dark, spokes=6, wide=1.3)
    fork(M, .73, r, (.45, 0, .90), gold, .10, .027, .024, .55)
    o = loft('fairing', [(-.34, .09, .27, .46), (-.20, .165, .17, .58), (.0, .195, .14, .70), (.20, .205, .17, .82), (.36, .20, .37, .92), (.52, .175, .62, .985), (.70, .11, .70, .93), (.82, .035, .74, .83)], p, 72, 110, 2.7); tree = BVHTree.FromObject(solid(o), bpy.context.evaluated_depsgraph_get())
    loft('belly', [(-.42, .07, .20, .30), (-.25, .15, .125, .30), (.05, .175, .115, .30), (.24, .15, .15, .30)], dark, 56, 50, 3)
    loft('tank', [(-.30, .09, .70, .82), (-.16, .145, .68, .93), (.06, .17, .70, 1.0), (.26, .13, .76, .97), (.36, .06, .80, .90)], p, 64, 60, 2.6)
    loft('tail', [(-1.0, .03, .955, .995), (-.88, .075, .86, .99), (-.66, .115, .78, .93), (-.42, .125, .70, .84), (-.24, .11, .66, .80)], p, 56, 60, 3); loft('seat', [(-.62, .10, .84, .92), (-.50, .125, .80, .885), (-.34, .12, .78, .855), (-.24, .08, .78, .84)], M['leather'], 48, 40, 3.4)
    loft('screen', [(.24, .07, 1.0, 1.10), (.36, .115, .93, 1.115), (.50, .12, .92, 1.05), (.64, .07, .92, .965)], mat('smoke', '#1b222b', .03, spec=1), 48, 40, 2.4)
    for s in (-1, 1):
        line_on(tree, [(.60, .80), (.70, .795), (.775, .79)], s, M['lamp'], .010); line_on(tree, [(.62, .765), (.74, .765)], s, M['lamp'], .005)
        line_on(tree, [(-.18, .50), (.02, .66), (.30, .84)], s, b, .006); line_on(tree, [(-.14, .22), (.08, .40), (.32, .58)], s, b, .006)
        for k in range(5): line_on(tree, [(-.02 + k * .045, .30 + k * .036), (.02 + k * .045, .42 + k * .036)], s, b, .011)
        tube([V((-.68, s * .105, r)), V((-.40, s * .115, .38)), V((-.18, s * .10, .40))], .030, M['alloy']); foil('winglet', (.60, s * .15, .74), (.56, s * .275, .70), .15, .09, .05, dark, .10)
    bars(M, [(.38, .02, .92), (.36, .14, .925), (.27, .30, .90)], r=.014); [(tube([V((.50, s * .15, .97)), V((.47, s * .27, 1.06))], .007, b), block((.465, s * .30, 1.07), (.035, .12, .06), dark, edge=.018)) for s in (-1, 1)]
    fender_on(r, .73, r + .022, 55, 165, .068, p, drop=.05); fender_on(r, -.68, r + .03, 65, 150, .09, dark)
    pipe([(-.16, -.10, .24), (-.34, -.12, .20), (-.46, -.15, .27)], .026, M['steel']); silencer(M, (-.44, -.155, .27), (-.74, -.185, .42), .050, dark); tube([V((-.64, -.19, .375)), V((-.66, -.19, .383))], .053, M['alloy'])
    tube([V((-.68, .11, r + .06)), V((-.20, .11, .42))], .008, M['steel']); tube([V((-.68, .11, r - .06)), V((-.20, .11, .34))], .008, M['steel']); block((-.99, 0, .955), (.02, .09, .022), M['tail'], edge=.006); [tube([V((-.36, s * .10, .40)), V((-.36, s * .24, .40))], .011, M['alloy']) for s in (-1, 1)]
    stand(M, -.15); lean(before)

@thing
def cruisebike():
    """A long, low road cruiser with a big V engine."""
    bike_room(at=(4.7, -4.7, 1.1), look=(-.03, 0, .50), lens=74); M = stuff(); before = set(bpy.data.objects); p = paint('paint', '#4a0f16', .12, .45); ch = M['chrome']; b = M['black']
    tyre(M, 1.0, .345, .058, ch, brake=2); tyre(M, -.80, .335, .092, ch, wide=1.2)
    fork(M, 1.0, .345, (.52, 0, .93), ch, .115, .036, .024, .6); fender_on(.345, 1.0, .372, 25, 170, .080, p, drop=.06); fender_on(.335, -.80, .372, 35, 200, .125, p, drop=.09)
    [tube([V((-.80, s * .14, .345)), V((-.86, s * .135, .62)), V((-.70, s * .13, .70))], .012, ch) for s in (-1, 1)]
    for s in (-1, 1): pipe([(.47, s * .03, .82), (.30, s * .10, .52), (.27, s * .12, .22), (.05, s * .13, .16), (-.35, s * .13, .17), (-.80, s * .125, .335)], .019, b); pipe([(.44, s * .03, .88), (.10, s * .06, .68), (-.30, s * .10, .58), (-.80, s * .125, .335)], .017, b)
    crank(M, -.05, .285, M['alloy'], .52, .24, .24); pot(M, (.045, 0, .37), math.radians(24), .31, .098, 10); pot(M, (-.075, 0, .37), math.radians(-24), .31, .098, 10)
    cylinder((-.01, -.155, .56), .088, .07, ch, 'Y', .02); cylinder((-.01, -.195, .56), .060, .012, p, 'Y', .004); block((-.01, -.09, .56), (.09, .10, .08), M['steel'], edge=.02)
    loft('tank', [(-.20, .06, .70, .78), (-.06, .135, .68, .86), (.18, .175, .69, .925), (.36, .15, .73, .93), (.49, .06, .80, .90)], p, 64, 70, 2.3); block((.15, 0, .925), (.24, .07, .02), ch, edge=.01); cylinder((.19, 0, .938), .045, .02, b, 'Z', .005); cylinder((.10, .0, .935), .022, .025, ch, 'Z', .005)
    stripe = mat('stripe', '#d9b468', .25, metal=.8)
    loft('seat', [(-.62, .10, .66, .735), (-.52, .165, .62, .755), (-.36, .175, .60, .70), (-.18, .10, .62, .72), (-.08, .05, .68, .74)], M['leather'], 56, 50, 2.8); [tube(smooth([(x, -.15, .70), (x, 0, .74 if x < -.45 else .70), (x, .15, .70)]), .004, b) for x in (-.56, -.50, -.44, -.38, -.32)]
    headlamp(M, (.70, 0, .82), .098, ch, .16); [headlamp(M, (.70, s * .20, .745), .050, ch, .09) for s in (-1, 1)]; tube([V((.63, -.20, .745)), V((.63, .20, .745))], .010, ch)
    bars(M, [(.48, 0, .97), (.47, .08, 1.02), (.42, .22, 1.10), (.20, .42, 1.07)], (.36, .43, 1.22), r=.015)
    for k, (x, z) in enumerate(((.13, .60), (-.18, .60))): pipe([(x + (.05 if k == 0 else -.03), -.09, z - .01), (x + (.14 if k == 0 else .02), -.16, z - .10), (x + (.13 if k == 0 else .10), -.18, .32), (x + (-.02 if k == 0 else .02), -.185, .20 + .11 * k), (-.40, -.185, .19 + .105 * k)], .026, ch); silencer(M, (-.42, -.19, .19 + .105 * k), (-1.12, -.195, .20 + .105 * k), .044, ch)
    [(tube([V((.18, s * .12, .20)), V((.20, s * .30, .20))], .012, ch), block((.21, s * .27, .215), (.24, .10, .02), M['rubber'], edge=.008)) for s in (-1, 1)]
    block((-1.165, 0, .53), (.03, .11, .05), M['tail'], edge=.012); loft('bag', [(-1.05, .055, .40, .62), (-1.0, .07, .37, .67), (-.70, .07, .37, .67), (-.64, .05, .42, .62)], M['tan'], 48, 30, 5).location = (0, .21, 0); stand(M, .0); lean(before)

@thing
def sidecar():
    """An old motorcycle from the 1930s with a sidecar for a passenger."""
    bike_room(at=(4.9, -5.3, 1.62), look=(-.02, -.36, .47), lens=74); M = stuff(); p = paint('paint', '#12291f', .13, .1); ch = M['chrome']; b = M['black']; gold = mat('goldline', '#d9b468', .25, metal=.8); cream = paint('cream', '#e9dfc6', .2, 0); r = .34
    for x in (-.74, .72): tyre(M, x, r, .048, ch, brake=0); cylinder((x, 0, r), .085, .10, b, 'Y', .01)
    fender_on(r, .72, r + .03, 15, 180, .068, p, drop=.05); fender_on(r, -.74, r + .035, 10, 200, .072, p, drop=.05)
    fork(M, .72, r, (.50, 0, .88), b, .085, .018, .018, .5); [tube([V((.56, s * .055, .66)), V((.53, s * .055, .84))], .032, ch) for s in (0,)]; ring((.60, 0, .60), .001, .001, ch)
    for s in (-1, 1): pipe([(.49, 0, .80), (.36, s * .05, .40), (.24, s * .10, .19), (-.20, s * .11, .18), (-.74, s * .09, r)], .017, b); tube([V((.48, 0, .84)), V((-.20, s * .02, .70)), V((-.74, s * .09, r))], .016, b)
    crank(M, .0, .29, M['alloy'], .46, .21, .18); pot(M, (.09, 0, .36), math.radians(6), .33, .09, 11); block((-.13, 0, .44), (.14, .14, .16), M['alloy'], edge=.03)
    o = loft('tank', [(-.20, .045, .70, .78), (-.06, .115, .67, .85), (.18, .145, .67, .90), (.36, .115, .71, .89), (.46, .04, .77, .85)], p, 64, 60, 2.3); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get()); [line_on(tree, [(-.12, .755), (.05, .725), (.25, .735), (.40, .79), (.25, .85), (.0, .835), (-.12, .765)], s, gold, .0035) for s in (-1, 1)]; cylinder((.10, 0, .90), .03, .03, ch, 'Z', .006)
    loft('saddle', [(-.56, .05, .74, .80), (-.48, .145, .73, .82), (-.36, .14, .73, .80), (-.20, .05, .73, .79), (-.14, .02, .74, .77)], M['tan'], 56, 40, 2.6); [tube([V((-.46 + .014 * math.cos(k * .9), s * .09 + .022 * math.sin(k * .9), .58 + k * .0032)) for k in range(48)], .004, ch) for s in (-1, 1)]
    headlamp(M, (.68, 0, .82), .092, b, .15); bars(M, [(.47, 0, .95), (.45, .10, .99), (.30, .34, .97), (.18, .40, .95)], r=.013)
    pipe([(.14, -.09, .60), (.27, -.12, .54), (.26, -.13, .28), (.10, -.14, .20), (-.35, -.14, .20)], .022, ch); silencer(M, (-.36, -.14, .20), (-.95, -.14, .23), .036, ch); ball((-1.09, 0, .50), .03, M['tail'])
    y = -.80; o = loft('tub', [(-1.02, .03, .50, .56), (-.85, .15, .36, .70), (-.50, .255, .25, .79), (-.05, .275, .22, .76), (.40, .235, .24, .68), (.78, .13, .32, .58), (1.0, .02, .42, .48)], p, 72, 100, 2.5); inside = cylinder((-.24, 0, .82), .21, .62, M['tan'], 'Z'); inside.scale = (1.35, 1, 1); cut(o, inside); o = solid(o); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get())
    parts = [o]; before = set(bpy.data.objects)
    for s in (-1, 1): line_on(tree, [(-.90, .55), (-.3, .56), (.4, .50), (.93, .455)], s, gold, .006); line_on(tree, [(-.90, .53), (-.3, .535), (.4, .478), (.93, .44)], s, gold, .003)
    ring((-.24, 0, .772), .213, .016, M['tan'], 'Z').scale = (1.35, 1, 1.0); loft('back', [(-.52, .15, .55, .88), (-.44, .185, .50, .92), (-.38, .17, .52, .86)], M['tan'], 48, 20, 3.6); block((-.22, 0, .50), (.30, .36, .10), M['tan'], edge=.04)
    v = [V((.13 - .13 * (math.sin(a)) ** 2, .215 * math.sin(a), .745)) for a in (math.pi * (i / 20 - .5) for i in range(21))]; top = [q + V((-.09, 0, .17 - 1.2 * q.y ** 2)) for q in v]; mesh('pane', v + top, [(i, i + 1, 22 + i, 21 + i) for i in range(20)], M['glass']); tube(top, .007, ch); tube(v, .008, ch); headlamp(M, (.70, 0, .66), .045, ch, .09)
    for o in parts + list(set(bpy.data.objects) - before):
        if o.parent is None: o.location.y += y
    tyre(M, -.10, .30, .044, ch, y=-1.24, brake=0); fender_on(.30, -.10, .335, 5, 175, .062, p, y=-1.24, drop=.045); [tube([V((x, -.10, z)), V((x, -.62, .26))], .016, b) for x, z in ((.25, .22), (-.42, .30))]; tube([V((-.10, -.5, .30)), V((-.10, -1.20, .30))], .018, b); ball((.02, -1.24, .66), .026, mat('amber', '#ff9a2a', .3, emit=1.5))

@thing
def recordbike():
    """A streamlined record breaker from the early 1950s, in polished aluminum."""
    bike_room(at=(4.6, -4.8, 1.05), look=(-.03, 0, .50), lens=72); M = stuff(); before = set(bpy.data.objects); skin = paint('skin', '#c9ced4', .16, .92, .4); blue = paint('blue', '#173f86', .18, 0); white = paint('white2', '#f1eee6', .25, 0); ch = M['chrome']; b = M['black']; r = .33
    tyre(M, .82, r, .045, ch, brake=0); tyre(M, -.76, r, .050, ch, brake=0); [cylinder((x, 0, r), .10, .12, M['alloy'], 'Y', .012) for x in (.82, -.76)]
    o = loft('front', [(-.42, .19, .20, .72), (-.20, .245, .13, .84), (.10, .27, .11, .94), (.45, .265, .12, .97), (.80, .225, .15, .86), (1.08, .14, .24, .68), (1.24, .02, .40, .50)], skin, 80, 130, 2.35); cut(o, cylinder((.82, 0, .14), .30, .30, b, 'Y')); hole = loft('hole', [(-.60, .16, .24, .80), (-.42, .17, .22, .80), (-.20, .20, .20, .80), (.05, .10, .30, .70)], b, 40, 30, 2.6); cut(o, hole); cut(o, cylinder((1.24, 0, .52), .075, .30, b, 'X')); o = solid(o); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get())
    q = loft('rear', [(-1.42, .02, .60, .66), (-1.18, .09, .50, .82), (-.88, .15, .44, .93), (-.62, .17, .46, .86), (-.44, .14, .50, .74)], skin, 72, 80, 2.4); cut(q, cylinder((-.76, 0, r), .36, .20, b, 'Y')); q = solid(q); back = BVHTree.FromObject(q, bpy.context.evaluated_depsgraph_get())
    loft('tank', [(-.46, .08, .68, .80), (-.25, .15, .66, .90), (.05, .16, .70, .97), (.25, .10, .80, .96)], blue, 56, 50, 2.4); loft('seat', [(-.74, .08, .78, .875), (-.62, .12, .74, .84), (-.46, .10, .72, .80)], M['tan'], 48, 30, 3)
    for s in (-1, 1):
        for w, m, h in ((0, blue, .028), (.05, blue, .006)): line_on(tree, [(-.38, .42 + w), (.3, .44 + w), (.8, .46 + w * .8), (1.18, .455 + w * .5)], s, m, h)
        line_on(tree, [(-.28, .24), (.3, .22), (.5, .24)], s, M['steel'], .004); [line_on(tree, [(x, .66), (x - .03, .76)], s, b, .009) for x in (.52, .57, .62, .67, .72)]
        c = seen(tree, .16, .66, s)
        if c: n = (seen(tree, .16, .70, s) - seen(tree, .16, .62, s)); t = math.atan2(n.y, n.z); g = set(bpy.data.objects); cylinder((0, 0, 0), .135, .03, white, 'Y'); [block((x, s * .018, z), z_, blue, edge=0) for x, z, z_ in ((s * .0, .055, (.10, .006, .022)), (s * -.036, -.01, (.024, .006, .13)))]; grouped(set(bpy.data.objects) - g, (-t, 0, 0), tuple(c))
        c = seen(back, -.98, .72, s)
    v = [V((.44 - .30 * math.sin(a) ** 2, .19 * math.sin(a), .93 - .05 * math.sin(a) ** 2)) for a in (math.pi * (i / 20 - .5) for i in range(21))]; top = [q + V((-.20, -q.y * .15, .15 - 2.0 * q.y ** 2)) for q in v]; mesh('pane', v + top, [(i, i + 1, 22 + i, 21 + i) for i in range(20)], M['glass']); tube(top, .005, ch)
    crank(M, -.12, .27, M['alloy'], .34, .18, .20); pot(M, (-.10, 0, .34), math.radians(10), .28, .08, 9); silencer(M, (-.30, -.17, .24), (-1.0, -.20, .27), .038, M['steel']); [tube([V((-.76, s * .10, r)), V((-.34, s * .10, .26))], .018, b) for s in (-1, 1)]; lean(before, -2); block((-.10, .25, .10), (.03, .03, .20), M['steel'], edge=.004)

@thing
def oneoff():
    """The only one of its kind: electric, black, with a copper heart."""
    bike_room(at=(4.6, -4.6, 1.0), look=(-.02, 0, .50), lens=82); M = stuff(); before = set(bpy.data.objects); body = paint('body', '#0a0b0e', .10, .3); copper = mat('copper', '#c06a3a', .2, metal=1); brushed = mat('brushed', '#c9ced4', .3, metal=1); b = M['black']
    for x, r, t in ((.86, .36, .058), (-.80, .36, .088)):
        ring((x, 0, r), r - t, t, M['rubber'], 'Y', squash=1.15)
        for s in (-1, 1): o = turned((x, 0, r), [(0, .055), (.05, .055), (.09, .040), (r - 2 * t - .01, .030), (r - 2 * t + .02, .045)], brushed); o.rotation_euler = (-s * math.pi / 2, 0, 0); [cylinder((x + math.cos(a) * (r - 2 * t) * .72, s * .034, r + math.sin(a) * (r - 2 * t) * .72), .022, .008, b, 'Y') for a in (2 * math.pi * k / 10 for k in range(10))]; cylinder((x, s * .06, r), .045, .02, copper, 'Y', .006); ring((x, s * .034, r), r - 2 * t - .005, .006, copper, 'Y')
    o = loft('spine', [(-1.02, .025, .82, .87), (-.80, .085, .74, .90), (-.45, .12, .64, .82), (-.12, .15, .60, .84), (.18, .175, .60, .93), (.44, .14, .66, .95), (.66, .075, .74, .90), (.78, .015, .80, .85)], body, 80, 120, 2.2); tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get())
    loft('battery', [(-.40, .10, .30, .48), (-.28, .15, .19, .60), (.05, .165, .16, .63), (.30, .14, .22, .62), (.42, .06, .36, .56)], body, 72, 60, 4)
    for x in [-.24 + .045 * k for k in range(12)]: block((x, 0, .40), (.012, .345, .30 - abs(x) * .35), brushed, edge=.005)
    cylinder((-.40, 0, .40), .135, .26, copper, 'Y', .02); [ring((-.40, y, .40), .137, .008, b, 'Y') for y in (-.09, -.05, -.01, .03, .07)]; [cylinder((-.40, s * .135, .40), .10, .02, brushed, 'Y', .008) for s in (-1, 1)]
    for s in (-1, 1): pipe([(-.80, s * .125, .36), (-.66, s * .14, .44), (-.50, s * .13, .44), (-.36, s * .11, .44)], .030, brushed); pipe([(.86, s * .10, .36), (.80, s * .125, .58), (.64, s * .11, .78), (.48, s * .07, .87)], .026, brushed); line_on(tree, [(-.85, .80), (-.45, .72), (.10, .70), (.50, .79), (.70, .83)], s, copper, .006); line_on(tree, [(.60, .85), (.69, .85), (.755, .838)], s, M['lamp'], .008)
    loft('seat', [(-.72, .07, .86, .915), (-.56, .10, .80, .87), (-.34, .11, .76, .82), (-.20, .07, .77, .83)], M['tan'], 48, 40, 3); bars(M, [(.44, .02, .93), (.42, .14, .95), (.32, .33, .93)], r=.014); block((-1.02, 0, .845), (.012, .05, .014), M['tail'], edge=.003); [tube([V((-.42, s * .10, .30)), V((-.44, s * .25, .30))], .011, brushed) for s in (-1, 1)]; stand(M, -.1); lean(before)

if __name__ == '__main__':
    folder = sys.argv[1]; os.makedirs(folder, exist_ok=True)
    for name in sys.argv[2:] or list(THINGS): reset(); MATS.clear(); THINGS[name](); finish(os.path.join(folder, name + '.png')); print('drew', name, flush=True)
