# The beach in front of a neighborhood by the sea, and the two buildings that stand only there: a beach cottage and a beach shop.
# A piece of beach is as wide as a block with its street and twice as deep: a boardwalk over the dunes, sand, surf and open water. The pieces
# fit together side by side in any order, so everything that repeats does so after that width. The water runs out into nothing at its far end.
# Usage: real.py shore <folder> <part> <parts> [names...]   (TURNS, SMALL, SAMPLES and LAYER as in city.py)
import json, math, os, random, sys, time
import bpy
from mathutils import Vector as V
import kit, city
if os.environ.get('WORN'): import worn
from kit import *
from city import L, BK, ST, N, W, T, add, base, gable, fence
import grand
DEEP = 2 * N                    # from the sidewalk to where the water ends
WALK = DEEP - (ST - W) + .6     # the boardwalk begins here; the dunes lie behind it
SAND = WALK - 4.2               # from here down it is sand
EDGE = SAND - 27                # about where the water begins
real = lambda: sys.modules.get('real') or sys.modules['__main__'].__dict__.get('real')
SEA = '''
float cell(point p) { return noise("cell", p); }
float fbm(point p) { float s = 0, a = .5; point q = p; for (int i = 0; i < 5; i++) { s += a * noise("perlin", q); q = q * 2.07 + 3.1; a *= .5; } return s * .5 + .5; }
shader sea(point Pos = 0, float Wide = 40.2, float Edge = 30, float Sand = 57, float Own = 0, float Poor = 0,
           output color Col = 0, output float Rough = .9, output float Height = 0, output float Seen = 1, output float Wet = 0)
{
    // Around a circle, so that the right edge goes on where the left one began.
    float turn = Pos[0] / Wide * M_2PI, y = Pos[1]; float r = Wide / M_2PI; point p = point(cos(turn) * r, sin(turn) * r, y);
    float mine = sin(Pos[0] / Wide * M_PI); mine *= mine; // what only this piece has stays away from its edges
    float big = fbm(p * .16), mid = fbm(p * .55 + 7), fine = fbm(p * 3.1 + 3), dust = noise("perlin", p * 24) * .5 + .5;
    float line = Edge + 1.5 * sin(turn + .6) + .8 * sin(2 * turn + 2) + 3.2 * (big - .5) + mine * 2.4 * (noise("perlin", point(Pos[0] * .09, Own * 7.3, 2)));
    float out = line - y; // meters into the water
    float far = smoothstep(0, 13, y + 5 * (fbm(p * .3 + 50) - .5));
    Seen = far; Wet = 0;
    color dry = color(.66, .50, .31) * (.84 + .22 * mid) * (.88 + .24 * dust) * (.92 + .16 * fine);
    if (out < 0) {
        float step_ = smoothstep(.57, .66, fbm(p * 1.35 + 20)) * (1 - smoothstep(-9, -4, out)); // where many people walked
        float wet = smoothstep(-5.2 - 2 * (mid - .5), -1.2, out); color c = dry * (1 - .16 * step_);
        float weed = smoothstep(.60, .66, fbm(point(p[0] * 2.2, p[1] * 2.2, 3))) * exp(-pow((out + 6.3 + 1.6 * (mid - .5)) / .28, 2)); c = mix(c, color(.16, .12, .06), .7 * weed); // what the last tide left
        Col = mix(c, c * color(.46, .44, .46), wet); Rough = mix(.95, .22, wet * smoothstep(-3.2, -.4, out)); Height = (fine * .05 + step_ * .06 * dust + dust * .006) * (1 - wet); Wet = wet * .5;
    } else {
        float depth = 1 - exp(-out / 15); color shallow = color(.27, .55, .50), deep = color(.018, .135, .215); color c = mix(shallow, deep, smoothstep(0, 1, depth * 1.08)); c = mix(c, color(.36, .44, .35), .55 * exp(-out / 2.6));
        c *= .80 + .42 * big; c = mix(c, color(.03, .20, .21), .45 * smoothstep(.54, .64, fbm(p * .24 + 31)) * smoothstep(5, 14, out)); // weeds and rocks below
        float bend = out + 2.6 * (fbm(p * .22 + 12) - .5) * 2; float foam = 0;
        for (int i = 0; i < 3; i++) { // three waves that roll in, the nearest one the whitest
            float at = (i == 0) ? 1.0 : (i == 1) ? 7.4 : 15.0; float gap = smoothstep(.36, .56, fbm(point(p[0] * .30, p[1] * .30, i * 9 + 2))) + (i == 0 ? .8 : 0); float d = bend - at; float strong = (i == 0) ? 1.0 : (i == 1) ? .95 : .6;
            float crest = smoothstep(-.10, .14, d) * (1 - smoothstep(.35, 1.1 + .7 * mid, d)); float tail = smoothstep(.1, .5, d) * (1 - smoothstep(1.6, 4.6, d)) * smoothstep(.50, .63, fbm(p * 2.1 + i * 5));
            foam = max(foam, strong * min(1, gap) * max(crest, .75 * tail)); Height += .35 * exp(-pow((d + .4) / .9, 2)) * min(1, gap);
        }
        foam = max(foam, .55 * smoothstep(.62, .70, fbm(p * 1.9 + 70)) * exp(-out / 9)); foam *= .72 + .4 * fbm(p * 5);
        foam = max(foam, (1 - smoothstep(.05, .30, out)) * .9);
        float glint = smoothstep(.69, .74, fbm(point(p[0] * 1.4, p[1] * 1.4, p[2] * 3.2) + 90)) * smoothstep(6, 20, out); c += .10 * glint;
        Col = mix(c, color(.86, .90, .90), clamp(foam, 0, 1)); Rough = mix(.11, .8, clamp(foam, 0, 1)); Wet = 1 - clamp(foam, 0, 1);
        Height += .10 * fbm(point(p[0] * .9, p[1] * .9, p[2] * 1.9) + 4) + .03 * fbm(p * 3.4) + foam * .05;
    }
    if (Poor > .5) Col = mix(Col, Col * color(.78, .74, .62), .6);
}'''
OWN = [0]
def sea(m):
    """The sand and the water in one: where one ends the other begins."""
    k = mat('shoreline', '#c8ad7c', .9); nt = k.node_tree; L_ = nt.links.new; b = nt.nodes['Principled BSDF']; out = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'); put = nt.nodes.new
    if 'osl' not in globals(): return k                         # plain.py-like tries and shapes.py do not need it
    n = osl(nt, 'sea', SEA, Wide=N, Edge=EDGE, Sand=SAND, Own=float(OWN[0]), Poor=0.0); L_(put('ShaderNodeTexCoord').outputs['Object'], n.inputs['Pos'])
    L_(n.outputs['Col'], b.inputs['Base Color']); L_(n.outputs['Rough'], b.inputs['Roughness']); p = put('ShaderNodeBump'); p.inputs['Distance'].default_value = 1; p.inputs['Strength'].default_value = .55; L_(n.outputs['Height'], p.inputs['Height']); L_(p.outputs[0], b.inputs['Normal'])
    clear = put('ShaderNodeBsdfTransparent'); mix = put('ShaderNodeMixShader'); L_(n.outputs['Seen'], mix.inputs[0]); L_(clear.outputs[0], mix.inputs[1]); L_(b.outputs[0], mix.inputs[2]); L_(mix.outputs[0], out.inputs[0]); k['real'] = 1
    return k
def more(m):
    grand.mats(m); m['sand'] = mat('sand', '#d3bd92', .95, noise=.10, nscale=.9); m['plankw'] = mat('plankw', '#a98a66', .8, noise=.2, nscale=1.5); m['deck'] = mat('deck', '#94683f', .7, noise=.15, nscale=1.5)
    for k, c in dict(um_red='#c8402f', um_blue='#2f6fa8', um_yellow='#e2b23c', um_teal='#2f9c95', um_white='#efeae0', skin1='#d9a27c', skin2='#8a5a3c', skin3='#e8bd98', snowy='#ece9e1', grassy='#8a9a58', reed='#b3a86a', buoy='#d8532e').items(): m[k] = mat(k, c, .8, noise=.05)
# ---- What lies on the sand ----
COLORS = ('um_red', 'um_blue', 'um_yellow', 'um_teal', 'um_white')
def umbrella(G, m, R, x, y, r=1.35):
    a, b = R.choice([('um_red', 'um_white'), ('um_blue', 'um_white'), ('um_yellow', 'um_white'), ('um_teal', 'um_white'), ('um_red', 'um_yellow'), ('um_blue', 'um_teal')]); z, n = 2.1, 16; lean = R.uniform(-.25, .25), R.uniform(-.25, .25); top = (x + lean[0], y + lean[1], z + .62); G.cyl(m['snowy'], x, y, .05, z + .5, .035, 6)
    for k in range(n):
        p, q = 2 * math.pi * k / n, 2 * math.pi * (k + 1) / n; c = lambda t, s=1, d=0: (x + lean[0] * .8 + math.cos(t) * r * s, y + lean[1] * .8 + math.sin(t) * r * s, z + d); mt = m[a if k // 2 % 2 else b]; G.quad(mt, c(p, .55, .42), c(q, .55, .42), top, top); G.quad(mt, c(p), c(q), c(q, .55, .42), c(p, .55, .42)); G.quad(mt, c(p, 1, -.16), c(q, 1, -.16), c(q), c(p))
def towel(G, m, R, x, y, busy=True):
    w = .55; mt = m[R.choice(COLORS)]; G.box(mt, x - w, y - 1, .04, x + w, y + 1, .10)
    for k in (-.5, .45): G.box(m['um_white'], x - w, y + k, .05, x + w, y + k + .1, .105)
    if busy: lying(G, m, R, x, y)
def lying(G, m, R, x, y, z=.1):
    s = m[R.choice(('skin1', 'skin2', 'skin3'))]; c = m[R.choice(COLORS)]; G.box(s, x - .2, y - .25, z, x + .2, y + .5, z + .2); G.box(c, x - .21, y - .28, z, x + .21, y - .02, z + .22); G.cyl(s, x, y + .68, z, z + .24, .13, 8)
    for a in (-.19, .05): G.box(s, x + a, y - 1, z, x + a + .14, y - .26, z + .14)
DRESSED = [False]
def standing(G, m, R, x, y, z=.05, deep=0):
    s = m[R.choice(('skin1', 'skin2', 'skin3'))]; c = m[R.choice(COLORS)]; z -= deep
    for a in (-.16, .03): G.box(m['navy'] if DRESSED[0] else s, x + a, y - .08, z, x + a + .13, y + .08, z + .8)
    G.box(c, x - .19, y - .11, z + .72, x + .19, y + .11, z + .98); G.box(s if R.random() < .5 and not DRESSED[0] else c, x - .2, y - .11, z + .98, x + .2, y + .11, z + 1.42); G.cyl(s, x, y, z + 1.46, z + 1.74, .12, 8); G.cyl(m['bark'], x, y, z + 1.66, z + 1.78, .125, 8)
    for a in (-.3, .2): G.box(c if DRESSED[0] else s, x + a, y - .06, z + .8, x + a + .1, y + .06, z + 1.38)
def board(G, m, R, x, y, flat=True):
    mt = m[R.choice(COLORS)]; n = 10
    f = lambda t, s: (x + s * .27 * math.sin(math.pi * min(1, t * .93 + .05)) ** .55, y + (t - .5) * 2.4, .16) if flat else (x + s * .27 * math.sin(math.pi * min(1, t * .93 + .05)) ** .55, y, .05 + t * 2.3)
    for k in range(n): a, b = k / n, (k + 1) / n; G.quad(mt, f(a, -1), f(a, 1), f(b, 1), f(b, -1)); G.quad(m['um_white'], *[tuple(q + d for q, d in zip(f(t, s * .18), (0, 0, .01) if flat else (0, -.012, 0))) for t, s in ((a, -1), (a, 1), (b, 1), (b, -1))])
def tuft(G, m, R, x, y, h=.9):
    for _ in range(26):
        a = R.uniform(0, 6.28); d, k, u = R.uniform(.02, .22), R.uniform(.5, 1) * h, R.uniform(.15, .5); p = V((x + math.cos(a) * d, y + math.sin(a) * d, .1)); q = p + V((math.cos(a) * u, math.sin(a) * u, k)); s = V((-math.sin(a), math.cos(a), 0)) * .035; G.quad(m['grassy' if R.random() < .6 else 'reed'], tuple(p - s), tuple(p + s), tuple(q + s * .2), tuple(q - s * .2))
def tower(G, m, R, x, y):
    """Where the lifeguard sits."""
    for a in (-1, 1):
        for b in (-1, 1): G.box(m['snowy'], x + a * 1.1 - .09, y + b * 1.1 - .09, .05, x + a * 1.1 + .09, y + b * 1.1 + .09, 2.3)
    G.box(m['plankw'], x - 1.9, y - 1.9, 2.2, x + 1.9, y + 1.9, 2.36); G.box(m['um_teal'], x - 1.15, y - .9, 2.36, x + 1.15, y + 1.2, 4.3); G.box(m['gd'], x - .85, y - .95, 3.1, x + .85, y - .9, 4.0); G.box(m['gd'], x + 1.15, y - .55, 3.1, x + 1.2, y + .75, 4.0); G.box(m['gd'], x - 1.2, y - .55, 3.1, x - 1.15, y + .75, 4.0)
    G.box(m['um_red'], x - 1.6, y - 1.7, 4.3, x + 1.6, y + 1.5, 4.5); G.box(m['um_white'], x - 1.62, y - 1.72, 4.28, x + 1.62, y + 1.52, 4.34)
    for a, b, c, d in ((-1.9, -1.9, 1.9, -1.84), (1.84, -1.9, 1.9, 1.9), (-1.9, -1.9, -1.84, 1.9)): G.box(m['snowy'], x + a, y + b, 3.1, x + c, y + d, 3.2); G.box(m['snowy'], x + a, y + b, 2.7, x + c, y + d, 2.76)
    for k in range(5): G.box(m['snowy'], x - 1.9 + k * .95 - .03, y - 1.9, 2.3, x - 1.9 + k * .95 + .03, y - 1.84, 3.1); G.box(m['snowy'], x + 1.84, y - 1.9 + k * .95 - .03, 2.3, x + 1.9, y - 1.9 + k * .95 + .03, 3.1)
    n = 9
    for k in range(n): G.box(m['plankw'], x - .6, y + 1.9 + k * .42, 2.2 - (k + 1) * .23, x + .6, y + 2.34 + k * .42, 2.34 - (k + 1) * .23 + .02)
    G.cyl(m['snowy'], x + 1.5, y + 1.4, 4.5, 6.6, .04, 6); G.quad(m['um_red'], (x + 1.5, y + 1.4, 6.0), (x + 1.5, y + 2.3, 5.95), (x + 1.5, y + 2.3, 6.5), (x + 1.5, y + 1.4, 6.55)); G.quad(m['um_red'], (x + 1.5, y + 2.3, 5.95), (x + 1.5, y + 1.4, 6.0), (x + 1.5, y + 1.4, 6.55), (x + 1.5, y + 2.3, 6.5))
def volley(G, m, R, x, y):
    for a in (-4.6, 4.6): G.cyl(m['snowy'], x + a, y, .05, 2.5, .06, 8)
    for k in range(5): G.box(m['um_white'], x - 4.6, y - .012, 1.5 + k * .22, x + 4.6, y + .012, 1.53 + k * .22)
    for k in range(38): G.box(m['um_white'], x - 4.6 + k * .245, y - .01, 1.5, x - 4.58 + k * .245, y + .01, 2.42)
    G.box(m['um_yellow'], x - 4.6, y - .02, 2.38, x + 4.6, y + .02, 2.46)
    for a in ((-5, -6, 5, -5.93), (-5, 5.93, 5, 6), (-5, -6, -4.93, 6), (4.93, -6, 5, 6)): G.box(m['um_blue'], x + a[0], y + a[1], .05, x + a[2], y + a[3], .075)
    for a, b in ((-2.4, -2.6), (2, -3.8), (-1.6, 2.4), (2.6, 3.6)): standing(G, m, R, x + a, y + b)
    G.cyl(m['um_white'], x + .8, y + .9, 3.2, 3.45, .13, 8)
def walkway(G, m, R, k):
    """Dunes with grass, and the boardwalk in front of them with lamps and benches. A path comes through to the street."""
    G.box(m['sand'], 0, SAND, .0, N, DEEP, .14)
    G.box(m['plankw'], 0, SAND, .1, N, WALK, .42)
    for q in range(int(N / .67)): G.box(m['bark'], q * .67, SAND + .05, .41, q * .67 + .035, WALK - .05, .428)
    G.box(m['deck'], 0, SAND - .08, .1, N, SAND + .06, .47); G.box(m['deck'], 0, WALK - .06, .1, N, WALK + .08, .47)
    for a in (N / 2, ): G.box(m['plankw'], a - 1.2, WALK, .1, a + 1.2, DEEP, .36); G.box(m['plankw'], a - 1.2, SAND - 3.4, .05, a + 1.2, SAND, .2)
    for q in (N * .25, N * .75):
        G.cyl(m['frame'], q, WALK - .3, .4, 4.6, .06, 8); G.box(m['l1'], q - .2, WALK - .5, 4.6, q + .2, WALK - .1, 4.95); G.box(m['frame'], q - .26, WALK - .56, 4.95, q + .26, WALK - .04, 5.02)
        b = q + 2.6; G.box(m['deck'], b - .9, WALK - .95, .78, b + .9, WALK - .5, .86); G.box(m['deck'], b - .9, WALK - .5, .86, b + .9, WALK - .43, 1.3); [G.box(m['frame'], b + s, WALK - .9, .42, b + s + .08, WALK - .5, .78) for s in (-.8, .72)]
    for _ in range(46):
        x, y = R.uniform(.5, N - .5), R.uniform(WALK + .6, DEEP - .5)
        if abs(x - N / 2) > 1.7: tuft(G, m, R, x, y, R.uniform(.7, 1.15))
    for _ in range(9 if k != 1 else 5): x = R.uniform(1, N - 1); standing(G, m, R, x, R.uniform(SAND + .5, WALK - 1.2), .42)
def people(G, m, R, umbrellas, towels, walkers, free=lambda x, y: True):
    got = []
    def spot(a, b, gap):
        for _ in range(200):
            x, y = R.uniform(1.8, N - 1.8), R.uniform(a, b)
            if free(x, y) and abs(x - N / 2) > 1.9 and all((x - p) ** 2 + (y - q) ** 2 > gap * gap for p, q in got): got.append((x, y)); return x, y
    for _ in range(umbrellas):
        p = spot(EDGE + 8.5, SAND - 2.2, 4.2)
        if p: umbrella(G, m, R, p[0], p[1] + .5); towel(G, m, R, p[0] - .9, p[1], R.random() < .75); towel(G, m, R, p[0] + .7, p[1] - .1, R.random() < .6)
    for _ in range(towels):
        p = spot(EDGE + 7.5, SAND - 1.5, 2.8)
        if p: towel(G, m, R, *p, R.random() < .8)
    for _ in range(walkers): standing(G, m, R, R.uniform(1, N - 1), R.uniform(EDGE + 3.5, EDGE + 6.5))
    for _ in range(walkers): standing(G, m, R, R.uniform(1, N - 1), R.uniform(EDGE - 7, EDGE - 3), deep=R.uniform(.7, 1.1))
def pier(G, m, R):
    """A wooden pier far out into the water, with a small house at its end."""
    x, a, e = N / 2, 14.5, 1.9; z = 2.5
    for k in range(int((SAND - a) / 3.6) + 1):
        y = SAND - .6 - k * 3.6
        if y < a: break
        for s in (-e + .2, e - .2): G.cyl(m['bark'], x + s, y, .0, z, .17, 8)
        G.box(m['bark'], x - e, y - .12, z - .35, x + e, y + .12, z - .1)
    G.box(m['plankw'], x - e, a, z - .1, x + e, SAND - 4, z + .08)
    for k in range(int((SAND - 4 - a) / .7)): G.box(m['bark'], x - e, a + k * .7, z + .075, x + e, a + k * .7 + .04, z + .088)
    for k in range(9): G.box(m['plankw'], x - e, SAND - 4 + k * .48, .2, x + e, SAND - 3.5 + k * .48, z - (k + 1) * .24 + .08)
    # the wide end
    c = 5.6; G.box(m['plankw'], x - c, a - 2 * c + 3, z - .1, x + c, a + 3, z + .1)
    for p in (-c + .5, 0, c - .5):
        for q in (a - 2 * c + 3.5, a - c + 3, a + 2.5): G.cyl(m['bark'], x + p, q, 0, z, .2, 8)
    def rail(x0, y0, x1, y1):
        n = max(1, round(max(abs(x1 - x0), abs(y1 - y0)) / 1.5))
        for k in range(n + 1): u, v = x0 + (x1 - x0) * k / n, y0 + (y1 - y0) * k / n; G.box(m['snowy'], u - .05, v - .05, z, u + .05, v + .05, z + 1.05)
        for h in (.5, 1.0): G.box(m['snowy'], min(x0, x1) - .035, min(y0, y1) - .035, z + h, max(x0, x1) + .035, max(y0, y1) + .035, z + h + .07)
    lo, hi = a - 2 * c + 3, a + 3; rail(x - c, lo, x + c, lo); rail(x - c, lo, x - c, hi); rail(x + c, lo, x + c, hi); rail(x - c, hi, x - e, hi); rail(x + e, hi, x + c, hi); rail(x - e, hi, x - e, SAND - 4); rail(x + e, hi, x + e, SAND - 4)
    for s in (-1, 1):
        for k in range(4): q = hi + 2 + k * 8; G.cyl(m['frame'], x + s * (e - .1), q, z, z + 3, .05, 6); G.box(m['l1'], x + s * (e - .1) - .15, q - .15, z + 3, x + s * (e - .1) + .15, q + .15, z + 3.3)
    hx0, hy0, hx1, hy1 = x - 3.2, lo + 1.8, x + 3.2, lo + 7.2; G.box(m['snowy'], hx0, hy0, z + .1, hx1, hy1, z + 3)
    for a0, mt in ((hx0 + .5, 'shopl'), (hx0 + 2.5, 'shopl'), (hx0 + 4.5, 'gd')):
        for y0 in (hy0 - .04, hy1 - .01): G.box(m[mt], a0, y0, z + .9, a0 + 1.4, y0 + .05, z + 2.4)
    for x0 in (hx0 - .04, hx1 - .01): G.box(m['shopl'], x0, hy0 + .7, z + .9, x0 + .05, hy0 + 2.2, z + 2.4); G.box(m['navy'], x0, hy1 - 1.9, z + .1, x0 + .05, hy1 - .7, z + 2.4)
    grand.hip(G, m['um_teal'], hx0, hy0, hx1, hy1, z + 3, 1.7, .6, 0, m['snowy']); G.cyl(m['snowy'], x, (hy0 + hy1) / 2, z + 4.6, z + 6.6, .05, 6)
    for _ in range(7): standing(G, m, R, x + R.uniform(-1.3, 1.3), R.uniform(hi, SAND - 6), z + .08)
    for p, q in ((-4.4, lo + 1), (4.3, lo + 4), (1, lo + .8)): standing(G, m, R, x + p, q, z + .1)
def snowy(G, m):
    """For the layer of snow: the same coast in two parts, because no snow lies on the water."""
    G.flat(mat('water', '#2a5a70', .1), 0, 0, N, SAND, .01); n = 40; low = lambda q: EDGE + 6.5 + 1.1 * math.sin(2 * math.pi * q / n + 1) + .5 * math.sin(6 * math.pi * q / n)
    for q in range(n): G.quad(m['sand'], (q * N / n, low(q), .03), ((q + 1) * N / n, low(q + 1), .03), ((q + 1) * N / n, SAND, .03), (q * N / n, SAND, .03))
def beach(G, m, R, k, calm=False):
    """Calm is the beach of a cold season: nobody swims, and the umbrellas are put away."""
    OWN[0] = k; DRESSED[0] = calm; more(m); m['shoreline'] = sea(m); snowy(G, m) if os.environ.get('LAYER') else G.flat(m['shoreline'], 0, 0, N, SAND, .03); walkway(G, m, R, 1 if calm else k)
    if calm:
        if k == 1: tower(G, m, R, 9.5, EDGE + 9.5)
        if k == 2: rowboat(G, m, R, 33, EDGE + 9)
        if k == 3: pier(G, m, R)
        for _ in range(2): standing(G, m, R, R.uniform(4, N - 4), R.uniform(EDGE + 8, SAND - 4))
        return
    if k == 0: people(G, m, R, 9, 5, 4); [board(G, m, R, 5.2 + q * .8, SAND - 1, False) for q in range(4)]
    if k == 1: tower(G, m, R, 9.5, EDGE + 9.5); volley(G, m, R, N - 9.2, SAND - 9); people(G, m, R, 4, 4, 5, lambda x, y: not (x < 14.5 and y < EDGE + 18) and not (x > N - 15.5 and y > SAND - 17))
    if k == 2: people(G, m, R, 3, 6, 3); [board(G, m, R, x, y) for x, y in ((7, EDGE + 9), (8.1, EDGE + 9.4), (29, EDGE + 11))]; rowboat(G, m, R, 33, EDGE + 7)
    if k == 3: pier(G, m, R); people(G, m, R, 5, 4, 4, lambda x, y: abs(x - N / 2) > 3.8)
def rowboat(G, m, R, x, y):
    n = 12; f = lambda t, s, h: (x + s * (.35 + .65 * h) * .8 * math.sin(math.pi * (t * .86 + .07)) ** .6, y + (t - .5) * 4.2, .1 + h * .75 + .25 * (2 * t - 1) ** 2 * h)
    for k in range(n):
        a, b = k / n, (k + 1) / n
        for s in (-1, 1): G.quad(m['um_blue' if s else 'snowy'], f(a, s, 0), f(b, s, 0), f(b, s, 1), f(a, s, 1)); G.quad(m['snowy'], f(a, s, .8), f(b, s, .8), f(b, s * 1.06, 1), f(a, s * 1.06, 1))
        G.quad(m['plankw'], f(a, -1, .2), f(a, 1, .2), f(b, 1, .2), f(b, -1, .2))
    for t in (.3, .6): G.box(m['plankw'], x - .62, y + (t - .5) * 4.2 - .14, .55, x + .62, y + (t - .5) * 4.2 + .14, .62)
for k in range(4): add('beach-%d' % k, N, DEEP, 9 if k == 3 else 7, lambda G, m, R, k=k: beach(G, m, R, k)); add('beach_calm-%d' % k, N, DEEP, 9 if k == 3 else 7, lambda G, m, R, k=k: beach(G, m, R, k, True))
# ---- Buildings of the first row ----
# What a player can paint is W, R and D, as in homes.py.
LOOKS = [('#e9e4d6', '#5f7f92', '#2f7f7a', 'x'), ('#e7b9a0', '#a5553c', '#2f5f8f', 'y'), ('#a8cfc9', '#8d9499', '#c9573f', 'x')]
def cottage(G, m, R, k):
    """A small wooden house on posts, with a deep porch toward the sea."""
    more(m); w, r, d, along = LOOKS[k]; import homes; homes.paints(m, w, r, d, roof_kind='metal' if k == 2 else 'tile', wn=.05); homes.extra(m); homes.neat(G); base(G, m, L, L, 'sand'); z = 1.5; x, y, bw, bd = 2, 6.4 if 'pool' in ADDED else 5, 9.4, 7.6; wide, tall_ = 'wide' in ADDED, MORE[0]
    for a in (x + .1, x + bw / 2 - .15, x + bw - .4):
        for b in (y - 2.5, y + .2, y + bd / 2, y + bd - .5): G.box(m['wood'], a, b, .1, a + .3, b + .3, z)
    G.box(m['deck'], x - .3, y - 2.8, z, x + bw + .3, y + bd + .2, z + .22, True)
    homes.house(G, m, R, x, y, bw, bd, 1 + tall_, along, 2.5, st='punch', fr='framew', band=None, lit=.5, z=z + .22, o=.5); H = z + .22 + FH
    G.quad(m['R'], (x - .5, y - 2.9, H - .75), (x + bw + .5, y - 2.9, H - .75), (x + bw + .5, y + .05, H - .05), (x - .5, y + .05, H - .05)); G.quad(m['snowy'], (x - .5, y + .05, H - .2), (x + bw + .5, y + .05, H - .2), (x + bw + .5, y - 2.9, H - .9), (x - .5, y - 2.9, H - .9)); G.box(m['snowy'], x - .5, y - 2.95, H - .92, x + bw + .5, y - 2.85, H - .72)
    for q in range(4): a = x + q * (bw - .16) / 3; G.box(m['snowy'], a, y - 2.7, z + .22, a + .16, y - 2.54, H - .85)
    def rail(x0, y0, x1, y1):
        n = max(1, int(max(x1 - x0, y1 - y0) / .32))
        for q in range(n + 1): u, v = x0 + (x1 - x0) * q / n, y0 + (y1 - y0) * q / n; G.box(m['snowy'], u - .025, v - .025, z + .22, u + .025, v + .025, z + 1.1)
        G.box(m['snowy'], x0 - .05, y0 - .05, z + 1.1, x1 + .05, y1 + .05, z + 1.18)
    c = x + bw / 2; rail(x, y - 2.62, c - 1, y - 2.62); rail(c + 1, y - 2.62, x + bw, y - 2.62); rail(x + bw, y - 2.62, x + bw, y); rail(x, y - 2.62, x, y)
    for q in range(6): G.box(m['deck'], c - .9, y - 2.8 - (q + 1) * .32, .1, c + .9, y - 2.8 - q * .32, z + .2 - (q + 1) * .26)
    homes.door(G, m, c, y, z + .22, 1.2, 2.5, frame='snowy', lamps=True); homes.shutters(G, m, x, y, bw, z + .22, 1) if k != 2 else None
    for q in (-2.9, 2.5): G.box(m['um_white'], c + q, y - 1.5, z + .22, c + q + .7, y - .8, z + .75); G.box(m['um_white'], c + q, y - .85, z + .75, c + q + .7, y - .72, z + 1.3)
    if wide: homes.house(G, m, R, x + bw, y + 1.2, L - 1 - x - bw, bd - 2.2, 1, 'x', 1.3, st='punch', fr='framew', band=None, lit=.5, z=z + .22, o=.3); G.box(m['deck'], x + bw, y + .9, z, L - .8, y + bd - .8, z + .22, True); [G.box(m['wood'], L - 1.4, b, .1, L - 1.1, b + .3, z) for b in (y + 1.3, y + bd - 1.4)]
    if 'pool' in ADDED: grand.pool(G, m, 8.9, 1.2, 13.4, 2.9, wood=True)
    G.box(m['plankw'], c - .6, .3, .1, c + .6, 1.3, .24)
    for a, b in ((1, 1.2), (1.9, .8), (3.2, 1.5), (12.9, 3.6), (13.4, 7), (.9, 5), (1, 9.2), (13.5, 11.6)) + (() if 'pool' in ADDED else ((10.4, .9), (12.2, 1.4))): tuft(G, m, R, a, b, R.uniform(.7, 1.1))
    for q in range(3): board(G, m, R, x + .5 + q * .62, y - 2.95, False) if q < 2 + k % 2 else None
def shop(G, m, R, k):
    """Food, ice cream or boards to rent, with tables in front."""
    more(m); wall, roof, cloth, sign = (('snowy', 'um_teal', ('um_red', 'um_white'), 'um_yellow'), ('um_yellow', 'plankw', ('um_blue', 'um_white'), 'um_red'))[k]; base(G, m, L, L, 'sand'); G.box(m['plankw'], .8, .9, .1, L - .8, L - .8, .42)
    for q in range(int((L - 1.6) / .7)): G.box(m['bark'], .8 + q * .7, .9, .41, .83 + q * .7, L - .8, .428)
    x0, y0, x1, y1, z, h = 2, 6.2, L - 2, L - 1.6, .42, (2 + MORE[0]) * FH - .4; G.box(m[wall], x0, y0, z, x1, y1, z + h)
    for s, a0, a1 in (('y', x0, x1), ('x', y0, y1)):
        for lo in (0, 1):
            n = 3 if s == 'y' else 2; wd = (a1 - a0) / n
            for q in range(n):
                u, v = a0 + q * wd + .35, a0 + (q + 1) * wd - .35; e = (y0 if not lo else y1) if s == 'y' else (x1 if not lo else x0); o = (-1 if not lo else 1) if s == 'y' else (1 if not lo else -1)
                for zz, hh, mt in [(z + .9, 1.9, 'shopl')] + [(z + FH * f + .9, 1.5, R.choice(('l2', 'gd', 'l3'))) for f in range(1, 2 + MORE[0])]:
                    p, r2 = sorted((e, e + o * .05)); G.box(m[mt], *((u, p) if s == 'y' else (p, u)), zz, *((v, r2) if s == 'y' else (r2, v)), zz + hh); p, r2 = sorted((e, e + o * .09))
                    for t in (u, (u + v) / 2 - .04, v - .08): G.box(m['framew'], *((t, p) if s == 'y' else (p, t)), zz, *((t + .08, r2) if s == 'y' else (r2, t + .08)), zz + hh)
                    G.box(m['framew'], *((u - .06, p) if s == 'y' else (p, u - .06)), zz - .1, *((v + .06, r2) if s == 'y' else (r2, v + .06)), zz)
                # a striped awning over each window downstairs
                st = 7
                for t in range(st):
                    c0, c1 = u - .25 + (v - u + .5) * t / st, u - .25 + (v - u + .5) * (t + 1) / st; up, dn = z + 3.05, z + 2.5; f = lambda c, out, zz: (c, e + o * out, zz) if s == 'y' else (e + o * out, c, zz); mt = m[cloth[t % 2]]; G.quad(mt, f(c0, 1.5, dn), f(c1, 1.5, dn), f(c1, .05, up), f(c0, .05, up)); G.quad(mt, f(c1, 1.5, dn), f(c0, 1.5, dn), f(c0, 1.5, dn - .25), f(c1, 1.5, dn - .25)); G.quad(mt, f(c0, 1.5, dn - .25), f(c1, 1.5, dn - .25), f(c1, 1.5, dn), f(c0, 1.5, dn))
    H = z + h; G.box(m['snowy'], x0 - .3, y0 - .3, H, x1 + .3, y1 + .3, H + .25); G.box(m['plankw'], x0, y0, H + .25, x1, y1, H + .33)
    for a in ((x0 - .2, y0 - .2, x1 + .2, y0 - .12), (x1 + .12, y0 - .2, x1 + .2, y1 + .2), (x0 - .2, y1 + .12, x1 + .2, y1 + .2), (x0 - .2, y0 - .2, x0 - .12, y1 + .2)): G.box(m['snowy'], a[0], a[1], H + .8, a[2], a[3], H + .9); [G.box(m['snowy'], a[0] + (a[2] - a[0] - .07) * q / 9, a[1] + (a[3] - a[1] - .07) * q / 9, H + .25, a[0] + (a[2] - a[0] - .07) * q / 9 + .07, a[1] + (a[3] - a[1] - .07) * q / 9 + .07, H + .85) for q in range(10)]
    umbrella_at = lambda a, b, zz: (G.cyl(m['snowy'], a, b, zz, zz + 2.4, .04, 6), G.cyl(m[cloth[0]], a, b, zz + 2.0, zz + 2.6, 1.35, 8, .05))
    for a, b in ((x0 + 2.2, y0 + 1.9), (x1 - 2.2, y0 + 1.9), (x1 - 2.2, y1 - 1.9)): umbrella_at(a, b, H + .33); G.cyl(m['snowy'], a, b, H + .95, H + 1.03, .55, 12)
    for a, b in ((3, 3), (7.3, 2.6), (11.4, 3.1)):
        umbrella_at(a, b, .42); G.cyl(m['snowy'], a, b, 1.1, 1.18, .6, 14)
        for t in range(3): u = 2.1 * t + a; G.box(m['um_teal' if k == 0 else 'um_red'], a + math.cos(u) * .95 - .2, b + math.sin(u) * .95 - .2, .42, a + math.cos(u) * .95 + .2, b + math.sin(u) * .95 + .2, .88)
    # an ice cream on the roof, or a large board
    a, b = x0 + 2.2, y1 - 1.7
    if k == 0:
        G.cyl(m['reed'], a, b, H + .33, H + 2.3, .1, 14, .62)
        for zz, r, mt in ((2.5, .78, 'um_white'), (3.2, .62, 'um_red'), (3.75, .42, 'um_white')): [G.cyl(m[mt], a, b, H + zz - r * .6 + r * 1.2 * q / 6, H + zz - r * .6 + r * 1.2 * (q + 1) / 6, r * math.sqrt(max(.05, 1 - (2 * q / 6 - 1) ** 2)), 16, r * math.sqrt(max(.05, 1 - (2 * (q + 1) / 6 - 1) ** 2))) for q in range(6)]
    else:
        for s in range(14):
            f = lambda t, u: (a + u * .55 * math.sin(math.pi * min(1, t * .93 + .05)) ** .55, b, H + .33 + t * 4.2)
            G.quad(m['um_teal'], f(s / 14, -1), f(s / 14, 1), f((s + 1) / 14, 1), f((s + 1) / 14, -1)); [G.quad(m['um_white'], *[(p[0], p[1] + o, p[2]) for p in (f(s / 14, -.2), f(s / 14, .2), f((s + 1) / 14, .2), f((s + 1) / 14, -.2))]) for o in (-.02, .02)]
    for q in range(4): board(G, m, R, x1 - .4 - q * .6, y0 - .35, False) if k else None
    for a, b in ((.5, 4), (.45, 9), (.5, 13.4), (L - .4, 5), (L - .45, 11)): tuft(G, m, R, a, b, .8)
for k in range(3): add('beach_cottage-%d' % k, L, L, 10, lambda G, m, R, k=k: cottage(G, m, R, k))
for k in range(2): add('beach_shop-%d' % k, L, L, 12, lambda G, m, R, k=k: shop(G, m, R, k))
# ---- One palm, for the boardwalk of warm places. It looks the same from every side. ----
for k in range(2): add('palm-%d' % k, 3, 3, 9, lambda G, m, R, k=k: (more(m), (globals().get('palm') or grand.palm)(G, m, R, 1.5, 1.5, 7.2 + k, .1)))
NAMES = ['beach-%d' % k for k in range(4)] + ['beach_calm-%d' % k for k in range(4)] + [ 'beach_cottage-0', 'beach_cottage-1', 'beach_cottage-2', 'beach_shop-0', 'beach_shop-1', 'palm-0', 'palm-1']
if __name__ == '__main__':
    folder = os.path.abspath(sys.argv[1]); part, parts = int(sys.argv[2]), int(sys.argv[3]); os.makedirs(folder, exist_ok=True)
    for i, n in enumerate(sys.argv[4:] or NAMES):
        if i % parts != part or os.path.exists('%s/%s.json' % (folder, n)): continue
        if n.startswith('palm') and os.environ.get('TURNS', '0') != '0': continue
        t = time.time(); w, d, h, f = T[n]; city.shot(folder, n, w, d, h, f, int(os.environ.get('SAMPLES', '48'))); print('DONE', n, round(time.time() - t, 1), flush=True)
