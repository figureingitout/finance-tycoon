# The richer look: the same buildings, lots and material names, with real surfaces, rooms behind the windows, full trees, rounder cars and grass.
# Usage: real.py <script> <arguments of that script>, such as real.py photos out 0 1 house-0
# It changes kit.py from outside, so without it every script draws as before.
# LIGHT=gold draws the street photos in the late afternoon.
import math, os, random, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
import numpy as np
from mathutils import Vector as V, Matrix
import kit
from kit import hexc

GOLD = os.environ.get('LIGHT') == 'gold'
STREET = [False]; ROOM = [False]; SCRIPT = ['']  # a photo from the street, with a sky, grass one can see and air in the distance

# ---- Surfaces ---------------------------------------------------------------------------------------------------------
HEAD = '''
float cell(point p) { return noise("cell", p); }
float fbm(point p) { float s = 0, a = .5; point q = p; for (int i = 0; i < 5; i++) { s += a * noise("perlin", q); q = q * 2.07 + 3.1; a *= .5; } return s * .5 + .5; }
color vary(color c, float hue, float light) { vector h = transformc("rgb", "hsv", c); return transformc("hsv", "rgb", color(mod(h[0] + hue + 1, 1), h[1], h[2] * light)); }
'''
WALL = HEAD + '''
// Uv is in meters along the wall. Pos is in meters in the world.
shader wall(string kind = "brick", color Base = .5, float Rough = .8, float Wide = .23, float High = .085, float Inside = 0, float Old = 0, point Uv = 0, point Pos = 0, vector Dir = 0,
            output color Col = 0, output float Roughness = .8, output float Height = 0)
{
    float big = fbm(Pos * .35), mid = fbm(Pos * 1.7 + 9), fine = fbm(Pos * 14);
    float streak = fbm(point((Pos[0] + Pos[1]) * 3.1, Pos[2] * .22, 4)); // rain runs down
    color c = Base; Height = 0; Roughness = Rough;
    float side = abs(Dir[2]) < .5 ? 1 : 0;
    if (kind == "brick") {
        float r = floor(Uv[1] / High); float x = Uv[0] / Wide + .5 * mod(r, 2); float k = floor(x);
        float fx = (x - k) * Wide, fy = (Uv[1] / High - r) * High; float d = min(min(fx, Wide - fx), min(fy, High - fy)) + (fine - .5) * .004;
        float a = cell(point(k, r, 1)), b = cell(point(k, r, 7)); float in = smoothstep(.004, .0085, d);
        color one = vary(Base, (a - .5) * .022, .74 + .5 * b); if (a > .93) one *= .6;
        c = mix(mix(Base, color(.42, .39, .35), .72) * .82, one * (.86 + .28 * fine), in); Height = in * .006 + fine * .0016;
    } else if (kind == "roof") {
        float r = floor(Uv[1] / High); float x = Uv[0] / Wide + cell(point(r, 3, 3)); float k = floor(x); float fy = Uv[1] / High - r, fx = x - k;
        float a = cell(point(k, r, 2)), b = cell(point(k, r, 8)); float gap = smoothstep(0, .05, min(fx, 1 - fx));
        c = vary(Base, (a - .5) * .03, .68 + .62 * b) * (.8 + .4 * fine) * (.55 + .45 * smoothstep(0, .14, fy)) * (.7 + .3 * gap);
        Height = (1 - fy) * .016 + a * .005 + gap * .004; streak = .5;
    } else if (kind == "tile") {
        float r = floor(Uv[1] / High); float x = Uv[0] / Wide; float k = floor(x); float fy = Uv[1] / High - r, fx = x - k; float hump = sin(fx * M_PI);
        float a = cell(point(k, r, 2)), b = cell(point(k, r, 8));
        c = vary(Base, (a - .5) * .03, .72 + .55 * b) * (.5 + .5 * smoothstep(0, .25, fy)) * (.45 + .55 * hump); Height = hump * .045 + (1 - fy) * .02; streak = .5;
    } else if (kind == "siding") {
        float z = Pos[2] / High; float r = floor(z), f = z - r; float a = cell(point(r, floor((Pos[0] + Pos[1]) / 3.6 + r * .37), 5));
        c = Base * (.93 + .12 * a) * (.62 + .38 * smoothstep(0, .13, f)); Height = (1 - f) * .018; if (side < .5) { Height = 0; c = Base; }
        Height += .0008 * fbm(point((Pos[0] + Pos[1]) * 2, (Pos[0] - Pos[1]) * 2, Pos[2] * 60));
    } else if (kind == "stone") {
        float r = floor(Uv[1] / High); float w = Wide * (.75 + .5 * cell(point(r, 1, 1))); float x = Uv[0] / w + cell(point(r, 5, 2)); float k = floor(x);
        float fx = (x - k) * w, fy = (Uv[1] / High - r) * High; float d = min(min(fx, w - fx), min(fy, High - fy)); float in = smoothstep(.004, .014, d);
        float a = cell(point(k, r, 1)); c = vary(Base, (a - .5) * .008, .9 + .18 * a) * (.93 + .14 * fine) * (.74 + .26 * in); Height = in * .006 + fine * .0012;
    } else if (kind == "rubble") {
        float d[2]; point at; voronoi_none(d, at);
    } else if (kind == "panel") {
        float fx = mod(Uv[0], Wide), fy = mod(Uv[1], High); float d = min(min(fx, Wide - fx), min(fy, High - fy)); float in = smoothstep(.006, .016, d);
        float a = cell(point(floor(Uv[0] / Wide), floor(Uv[1] / High), 3)); c = Base * (.9 + .16 * a) * (.92 + .16 * fine) * (.66 + .34 * in); Height = in * .008 + fine * .0008;
    } else if (kind == "plaster") { c = Base * (.95 + .1 * fine); Height = fine * .003 + mid * .004; }
    else if (kind == "metal") { float f = mod(side > .5 ? Pos[0] + Pos[1] : Pos[0], .3) / .3; float rib = smoothstep(.0, .12, f) * (1 - smoothstep(.38, .5, f)); c = Base * (.86 + .14 * rib); Height = rib * .03; streak = mix(streak, .5, .3); }
    // Weather: rain streaks, a darker foot, and large soft patches.
    if (side > .5 && Inside < .5) { c *= 1 - .30 * smoothstep(.52, .78, streak); c *= .74 + .26 * smoothstep(.1, 1.3, Pos[2] + (mid - .5) * .9); }
    if (Old > .5) { // years without care: stains, moss from below, paint that comes off
        float stain = smoothstep(.50, .74, fbm(point((Pos[0] + Pos[1]) * 1.1, Pos[2] * .35, 11))); float bare = smoothstep(.60, .66, fbm(Pos * 2.1 + 30));
        c = mix(c, color(.045, .038, .028), .50 * stain); if (side > .5) c = mix(c, color(.07, .075, .03), .55 * smoothstep(1.6, .1, Pos[2] + mid)); c = mix(c, mix(color(.24, .20, .15), c, .4), .55 * bare); Height += bare * -.003; }
    c *= .86 + .28 * big; Col = c; Roughness = clamp(Roughness + (mid - .5) * .15, .05, 1);
}
'''.replace('''    } else if (kind == "rubble") {
        float d[2]; point at; voronoi_none(d, at);
''', '')
GROUND = HEAD + '''
shader ground(string kind = "grass", color Base = .5, point Pos = 0, float Pick = 0, output color Col = 0, output float Roughness = .9, output float Height = 0)
{
    float big = fbm(Pos * .22), mid = fbm(Pos * 1.3 + 5), fine = fbm(Pos * 9), dust = noise("perlin", Pos * 60) * .5 + .5; color c = Base;
    if (kind == "grass") { c = vary(Base, (big - .5) * -.10 + (mid - .5) * -.05, .62 + .5 * fine + .35 * mid) ; c *= .75 + .5 * dust; Height = fine * .012 + dust * .006; Roughness = .95; }
    else if (kind == "asphalt") {
        // Where wheels run it is polished; elsewhere old, patched, and cracked.
        c = Base * (.75 + .55 * big) * (.86 + .28 * dust); float n = noise("perlin", Pos * .5 + 20); float e = abs(noise("perlin", point(Pos[0] * .7 + n, Pos[1] * .7 - n, 2)));
        float crack = (1 - smoothstep(.002, .011, e)) * smoothstep(.5, .62, mid); float patch = cell(point(floor(Pos[0] / 5.3), floor(Pos[1] / 3.1), 4)) > .86 ? .74 : 1;
        c *= patch * (1 - .55 * crack); Height = dust * .004 - crack * .01; Roughness = .78 + .2 * fine - .15 * smoothstep(.5, .7, big);
    } else if (kind == "slabs") {
        float s = 1.5; float fx = mod(Pos[0], s), fy = mod(Pos[1], s); float d = min(min(fx, s - fx), min(fy, s - fy)); float in = smoothstep(.008, .022, d); float a = cell(point(floor(Pos[0] / s), floor(Pos[1] / s), 6));
        float spot = smoothstep(.66, .72, fbm(Pos * 3.3 + 40)); c = Base * (.84 + .22 * a) * (.86 + .26 * fine) * (.52 + .48 * in) * (1 - .14 * spot) * (.88 + .24 * big); Height = in * .01 + dust * .002; Roughness = .85;
    } else if (kind == "pavers") {
        float r = floor(Pos[1] / .12); float x = Pos[0] / .24 + .5 * mod(r, 2); float k = floor(x); float fx = (x - k) * .24, fy = Pos[1] - r * .12; float in = smoothstep(.003, .012, min(min(fx, .24 - fx), min(fy, .12 - fy))); float a = cell(point(k, r, 2));
        c = vary(Base, (a - .5) * .02, .8 + .4 * a) * (.6 + .4 * in) * (.9 + .2 * fine); Height = in * .006;
    } else if (kind == "roofing") {
        float s = 1.05; float f = mod(Pos[0], s); float in = smoothstep(.0, .03, min(f, s - f)); float wet = smoothstep(.56, .66, fbm(Pos * .8 + 60)); c = Base * (.8 + .4 * big) * (.88 + .24 * dust) * (.8 + .2 * in) * (1 - .22 * wet); Height = in * .006 + dust * .003; Roughness = .9 - .3 * wet;
    } else if (kind == "planks") { float s = .14; float r = floor(Pos[1] / s), f = Pos[1] / s - r; float a = cell(point(r, 1, 1)); float grain = fbm(point(Pos[0] * 1.4, Pos[1] * 30, a * 9)); c = Base * (.72 + .5 * a) * (.7 + .6 * grain) * (.45 + .55 * smoothstep(0, .07, min(f, 1 - f))); Height = grain * .002; Roughness = .65; }
    else if (kind == "wood" || kind == "boards") { // grain with rings; boards differ from each other
        float a = kind == "boards" ? Pick : .5; point q = point(Pos[0] * .9 + a * 40, Pos[1] * 9 + a * 17, Pos[2] * 9); if (kind == "wood") q = point(Pos[0] * 2, Pos[1] * 2, Pos[2] * 2) * 1.6 + 3;
        float bend = fbm(q * .6); float ring = .5 + .5 * sin((q[1] + q[2] + bend * 5) * 7); float pore = fbm(point(Pos[0] * 6, Pos[1] * 130, Pos[2] * 130)); c = vary(Base, (a - .5) * .02, .78 + .44 * a) * (.80 + .28 * ring * bend) * (.84 + .32 * pore); Height = pore * .0006; Roughness = .34 + .25 * pore; }
    else if (kind == "cloth") { float wa = sin(Pos[0] * 900) * sin((Pos[1] + Pos[2]) * 900); float soft = fbm(Pos * 5); c = Base * (.82 + .3 * soft) * (.9 + .2 * fbm(Pos * 90)); Height = fbm(Pos * 7) * .012 + wa * .0004 + fbm(Pos * 120) * .0012; Roughness = .95; }
    else if (kind == "hide") { float g = fbm(Pos * 55), wear = fbm(Pos * 4); c = Base * (.75 + .45 * wear) * (.93 + .14 * g); Height = g * .0012 + fbm(Pos * 9) * .009; Roughness = .42 + .25 * wear; }
    else if (kind == "woven") { // a border, and rows of diamonds in two more tones
        float s = .52; point q = Pos / s; float u = mod(q[0], 1) - .5, v = mod(q[1], 1) - .5, d = (abs(u) + abs(v)); d = floor(d * 14) / 14; float pile = fbm(Pos * 90); c = Base;
        if (d > .36 && d < .46) c = mix(Base, color(.62, .56, .46), .55); else if (d < .16) c = mix(Base, color(.50, .20, .12), .5); else if (d > .8) c = Base * .5;
        c *= (.7 + .5 * pile) * (.84 + .32 * fbm(Pos * 2.3)) * (.94 + .06 * sin(Pos[1] * 320)); Height = pile * .008; Roughness = 1; }
    else if (kind == "carpet") { float pile = fbm(Pos * 150); c = Base * (.72 + .5 * pile) * (.85 + .3 * fbm(Pos * 3)); Height = pile * .009; Roughness = 1; }
    else if (kind == "veined") { float n = fbm(Pos * 1.6); float v = 1 - smoothstep(0, .05, abs(noise("perlin", Pos * 2.2 + n * 2.4))); c = Base * (.95 + .1 * n) * (1 - .38 * v * n); Roughness = .14; }
    else { c = Base * (.7 + .6 * fine); Height = fine * .03; }
    Col = c;
}
'''
# A room behind every window: walls, floor, ceiling, a lamp, furniture, curtains or blinds. All of it is worked out while drawing, there are no real rooms.
WINDOW = HEAD + '''
shader window(float Lit = 0, float Shop = 0, float Office = 0, float Above = 0, float Pick = 0, point Unit = 0, point Size = 1, vector View = 0, normal Nor = 0,
              output color Room = 0, output float Cloth = 0, output color ClothColor = .8, output color Shine = 0)
{
    float w = Size[0], h = Size[1]; float a = cell(point(Pick * 917, 1, 1)), b = cell(point(Pick * 917, 2, 1)), c = cell(point(Pick * 917, 3, 1)), e = cell(point(Pick * 917, 4, 1));
    vector up = vector(0, 0, 1); vector right = normalize(cross(up, vector(Nor))); vector dir = -View; float dx = dot(dir, right), dy = dir[2], dz = max(.02, -dot(dir, vector(Nor)));
    float x = Unit[0] * w, y = Unit[1] * h;
    float left = -.4 - a * 1.4, rightw = w + .4 + b * 1.6, floor_ = Shop > .5 ? -.5 : -.85, top = h + .35, deep = Shop > .5 ? 3.2 + a * 2 : Office > .5 ? 6 : 3.2 + b * 1.5;
    float tx = dx > 0 ? (rightw - x) / max(dx, 1e-4) : (left - x) / min(dx, -1e-4), ty = dy > 0 ? (top - y) / max(dy, 1e-4) : (floor_ - y) / min(dy, -1e-4), tz = deep / dz; float t = min(tx, min(ty, tz));
    float px = x + dx * t, py = y + dy * t, pz = dz * t; float lamp = Lit; color paint = mix(color(.62, .52, .40), color(.52, .54, .55), c); if (e > .8) paint = color(.34, .42, .46);
    color s; float up1 = (py - floor_) / (top - floor_);
    if (t == tz) {
        s = paint * (.55 + .45 * up1); float ac = (px - left) / (rightw - left);
        if (Shop > .5) { // shelves with things for sale
            float row = floor(up1 * 6), k = floor(px / .32); float q = cell(point(k, row, Pick * 91)); float fy = up1 * 6 - row, fx = px / .32 - k;
            s = color(.30, .22, .15); if (fy < .1) s = color(.62, .5, .36); else if (q > .18 && fy < .35 + .5 * q && fx > .1 && fx < .9 && row < 5) s = transformc("hsv", "rgb", color(cell(point(k, row, 3)), (.15 + .35 * q), .2 + .45 * q));
        } else { if (abs(ac - .3 - .4 * a) < .13 && abs(up1 - .62) < .13) s = mix(color(.13, .19, .26), color(.6, .45, .3), step(.5, b)); // a picture
            if (up1 < .36 && abs(ac - .55 - .2 * b) < .3) s = mix(color(.16, .12, .09), color(.22, .26, .32), c); }
    } else if (t == ty) { if (dy > 0) { s = color(.72, .7, .66); float gx = mod(px, 2.4) - 1.2, gz = mod(pz, 2.4) - 1.2; if (Office > .5 || Shop > .5) { if (abs(gx) < .6 && abs(gz) < .16) s = color(3, 2.8, 2.4); } else if ((px - w / 2) * (px - w / 2) + (pz - 1.6) * (pz - 1.6) < .06) s = color(6, 4.6, 3); }
        else { s = color(.24, .17, .11); if (Office > .5) s = color(.22, .24, .27); } }
    else { s = paint * .78; }
    if (Shop > .5) for (int i = 0; i < 2; i++) { // a stand in the window
        float z0 = .55 + .8 * i; float tt = z0 / dz; float ax = x + dx * tt, ay = y + dy * tt; float k = floor(ax / .9); float q = cell(point(k, i, Pick * 33)); if (tt < t && ay < .25 + .75 * q && abs(ax / .9 - k - .5) < .32) s = transformc("hsv", "rgb", color(q * 7 - floor(q * 7), .28, .42)) * (.5 + .5 * smoothstep(-.4, .7, ay));
    }
    else { float tt = (.9 + a) / dz; float ax = x + dx * tt, ay = y + dy * tt; if (tt < t && ay < (Office > .5 ? .05 : -.1) + .35 * b && mod(ax + a, 1.8) < 1.15) s *= .35; }
    if (Above > .5) s = mix(s, color(.82, .74, .62), .55); // from above one mostly looks at the floor in the lamp's light
    float fall = exp(-pz * .16); color warm = mix(color(1, .60, .27), color(1, .76, .48), b); if (Office > .5) warm = color(1, .84, .62); color day = color(.55, .68, .85);
    Room = s * (warm * lamp * (.55 + .45 * fall) + day * .085 * exp(-pz * .55));
    // Curtains and blinds hang right behind the glass and get real daylight.
    float par = .12 / dz; float cx = (x + dx * par) / w, cy = (y + dy * par) / h; Cloth = 0; ClothColor = mix(color(.80, .76, .68), color(.66, .69, .72), c); if (e > .86) ClothColor = color(.42, .3, .26); if (e < .08) ClothColor = color(.25, .32, .4);
    if (Shop < .5) {
        if (Office > .5) { float down = b < .74 ? 0 : (a < .7 ? .45 : 1) * c; if (cy > 1 - down) { Cloth = .92; ClothColor = color(.42, .44, .45) * (.9 + .2 * step(.5, mod(cy * h * 14, 1))); } }
        else if (a < .40) { float wd = .16 + .24 * b; if (a < .08) wd = .52; float f = min(cx, 1 - cx); if (f < wd) { Cloth = 1; ClothColor *= .72 + .28 * sin(cx * w * 74 + 5 * noise("perlin", cx * w * 9 + b * 50) + 2 * sin(cy * 2 + b * 6)); } }
        else if (a < .74) { float down = .12 + .6 * b * b; if (cy > 1 - down) { Cloth = 1; ClothColor *= .82 + .18 * smoothstep(.1, .3, mod(cy * h * 16, 1)); } }
        if (Cloth > 0) Room = ClothColor * warm * lamp * .62;
    }
    Shine = color(1);
}
'''
CLOUDS = HEAD + '''
shader heaven(vector Dir = 0, vector Sun = 0, float Gold = 0, output color Col = 0)
{
    vector d = normalize(Dir); float z = d[2]; float s = max(0, dot(d, normalize(Sun)));
    color low = mix(color(.56, .70, .86), color(1.05, .56, .26), Gold), mid = mix(color(.17, .36, .72), color(.50, .42, .48), Gold), high = mix(color(.05, .15, .46), color(.10, .17, .40), Gold);
    float hi = clamp(z, 0, 1); color c = mix(low, mid, smoothstep(0, .28, hi)); c = mix(c, high, smoothstep(.18, .9, hi));
    c += mix(color(1, .93, .8), color(1.4, .72, .3), Gold) * (.22 * pow(s, 6) + .5 * pow(s, 60));
    if (z > .005) { // clouds lie flat, high up
        point p = point(d[0] / (z + .10), d[1] / (z + .10), 0) * .85 + 7; float n = 0, m = 0, a = .5; point q = p, r = p + vector(Sun[0], Sun[1], 0) * .10;
        for (int i = 0; i < 9; i++) { n += a * noise("perlin", q); m += a * noise("perlin", r); q *= 2.03; r *= 2.03; a *= .56; }
        float thick = smoothstep(.10, .40, n) ; float bright = clamp(.72 + (n - m) * 1.5, .35, 1.1); color lit = mix(color(1.02, 1.0, .97), color(1.25, .78, .50), Gold), dark = mix(color(.52, .58, .67), color(.42, .36, .44), Gold);
        c = mix(c, mix(dark, lit, bright), thick * .88 * smoothstep(.0, .12, z)); }
    if (z < 0) c = mix(low, color(.16, .18, .17), smoothstep(0, -.06, z)) ;
    Col = c;
}
'''
LEAF = HEAD + 'shader leaf(color Base = .3, float Pick = 0, float Tree = 0, output color Col = 0) { Col = vary(Base, (Pick - .5) * .05 + (Tree - .5) * .05, (.55 + .8 * Pick) * (.85 + .3 * Tree)); }'
FAR = HEAD + '''
shader far(color Base = .1, point Pos = 0, output color Col = 0)
{   // houses across the river at dusk: rows of windows, some of them lit, and a paler foot where the air is thick
    float w = .050, h = .064; float k = floor(Pos[1] / w), r = floor(Pos[2] / h), a = cell(point(k, r, 1)), b = cell(point(k, r, 2)), floor_ = cell(point(7, r, floor(Pos[1] / .3))); float fx = Pos[1] / w - k, fy = Pos[2] / h - r;
    float on = smoothstep(.16, .26, fx) * smoothstep(.16, .26, 1 - fx) * smoothstep(.2, .3, fy) * smoothstep(.2, .3, 1 - fy);
    color wall = Base * 1.5 + color(.020, .024, .036) * exp(-Pos[2] * .6); color glass = wall * 1.3 + color(.002, .006, .014);
    if (a > .87 - .25 * step(.88, floor_)) glass = mix(color(1.0, .56, .24), color(.95, .78, .55), b) * (.35 + .5 * b); Col = mix(wall, glass, on);
}'''
MADE = {}
SOCKETS = dict(color='Color', point='Vector', vector='Vector', normal='Vector', float='Float', int='Int', string='String')
def osl(nt, name, code, **k):
    """A node that runs one of the little programs above. Blender's own way needs a part (oslquery) that its Python package leaves out."""
    if name not in MADE:
        import _cycles, hashlib, tempfile
        folder = tempfile.mkdtemp(); path = os.path.join(folder, name)
        with open(path + '.osl', 'w') as f: f.write(code)
        if not _cycles.osl_compile(path + '.osl', path + '.oso'): raise SystemExit('The program ' + name + ' has a mistake')
        made = open(path + '.oso').read(); MADE[name] = (made, hashlib.md5(made.encode()).hexdigest(), [q.split()[:3] for q in made.splitlines() if q.startswith(('param', 'oparam'))])
    made, mark, ways = MADE[name]; n = nt.nodes.new('ShaderNodeScript'); n.mode = 'INTERNAL'; n.bytecode = made; n.bytecode_hash = mark
    for way, kind, key in ways: (n.inputs if way == 'param' else n.outputs).new('NodeSocket' + SOCKETS[kind], key)
    for key, v in k.items(): n.inputs[key].default_value = v
    for key, v in (('Wide', .23), ('High', .085)):
        if key in n.inputs and key not in k: n.inputs[key].default_value = v
    return n
KINDS = {}
def surf(kind, *names, **k):
    for n in names: KINDS[n] = (kind, k)
surf('brick', 'redbrick', 'brown', 'tan', 'buff', Wide=.23, High=.085)
surf('siding', 'clap', 'clapb', 'clapy', High=.16)
surf('roof', 'shingle', 'slate', 'slated', 'R', Wide=.26, High=.17); surf('tile', 'tile', Wide=.26, High=.36)
surf('stone', 'lime', Wide=.85, High=.42); surf('stone', 'stone', 'ashlar', 'gray', 'fieldstone', 'rock', Wide=.5, High=.26); surf('panel', 'concrete', 'roofw', Wide=1.8, High=1.1); surf('siding', 'barn', 'plank', High=.2)
surf('plaster', 'white', 'terra', 'sage', 'bluegray', 'teal', 'marble', 'trim', 'snowy', 'plinth', 'cream'); surf('metal', 'metal', 'metalb', 'metalw', 'tin', 'rust', 'copper', 'corr', 'corr2')
GROUNDS = dict(grass='grass', lawn='grass', asphalt='asphalt', walk='slabs', curb='slabs', path='pavers', pave='pavers', bitumen='roofing', gravel='gravel', dirt='gravel', deck='planks', hedge='gravel', pine='gravel', pasture='grass', yard='gravel', sand='gravel', wood='wood', beam='wood', log='wood', teak='wood', rail='wood', flo='boards', oak='wood', walnut='wood', leather='hide', tanl='hide', duv='cloth', lin='cloth', duvg='cloth', wool='cloth', drape='cloth', rug='woven', rug2='carpet', rug3='carpet')
MARBLE = [False]
PANES = dict(l1=(1.0, 0, 0), l2=(.62, 0, 0), l3=(.32, 0, 0), gd=(0, 0, 0), gb=(0, 0, 0), shopl=(1.0, 1, 0), cw=(0, 0, 1), cwg=(0, 0, 1), cwb=(0, 0, 1), cwd=(0, 0, 1))
TINT = dict(cw='#7fb2da', cwg='#74bcb2', cwb='#c49c6c', cwd='#6f9fd0')
LAMP = lambda: (1.5 if GOLD else .85) if STREET[0] else 2.9

def color_of(m): return tuple(m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value) if not m.get('col') else tuple(m['col'])
def dress(m):
    """Gives a material its real surface. The name stays, so layers, paint marks and the walk still find it."""
    if m.get('real') or not m.use_nodes or 'Principled BSDF' not in m.node_tree.nodes: return
    m['real'] = 1; nt = m.node_tree; L = nt.links.new; b = nt.nodes['Principled BSDF']; out = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'); add = nt.nodes.new; base = color_of(m); name = m.name.split('.')[0]
    co = lambda: add('ShaderNodeTexCoord').outputs['Object']
    def uvs(layer): n = add('ShaderNodeUVMap'); n.uv_map = layer; return n.outputs[0]
    def bumped(height, strength=1.0):
        p = add('ShaderNodeBump'); p.inputs['Strength'].default_value = strength; p.inputs['Distance'].default_value = 1; L(height, p.inputs['Height']); return p.outputs[0]
    if name in KINDS or name in ('W', 'R'):
        if name == 'W': kind, k = ('brick', dict(Wide=.23, High=.085)) if m.get('brick') else ('plaster', {})
        elif name == 'R': kind, k = ('metal', {}) if m.get('metal') else ('tile', dict(Wide=.26, High=.36)) if base[0] > 1.9 * base[2] and base[0] > .15 else ('roof', dict(Wide=.26, High=.17))
        else: kind, k = KINDS[name]
        n = osl(nt, 'wall', WALL, kind=kind, Base=base[:3] + (1,), Rough=b.inputs['Roughness'].default_value, Inside=float(ROOM[0]), Old=float(kit.WORN[0]), **k); g = add('ShaderNodeNewGeometry')
        L(uvs('UVMap'), n.inputs['Uv']); L(co(), n.inputs['Pos']); L(g.outputs['Normal'], n.inputs['Dir'])
        L(n.outputs['Col'], b.inputs['Base Color']); L(n.outputs['Roughness'], b.inputs['Roughness']); L(bumped(n.outputs['Height']), b.inputs['Normal'])
    elif name in GROUNDS:
        n = osl(nt, 'ground', GROUND, kind=GROUNDS[name], Base=tuple(q * (lawn if name in ('grass', 'lawn') else 1) for q, lawn in zip(base[:3], (1.3, 1.15, 1.0) if kit.WORN[0] else (1.75, 1.38, 1.0) if not STREET[0] else (1, 1, 1))) + (1,)); L(co(), n.inputs['Pos']); L(add('ShaderNodeNewGeometry').outputs['Random Per Island'], n.inputs['Pick']); L(n.outputs['Col'], b.inputs['Base Color']); L(n.outputs['Roughness'], b.inputs['Roughness']); L(bumped(n.outputs['Height']), b.inputs['Normal'])
    elif name in PANES:
        lit, shop, office = PANES[name]; n = osl(nt, 'window', WINDOW, Lit=lit * LAMP(), Shop=shop, Office=office, Above=0.0 if STREET[0] else 1.0); g = add('ShaderNodeNewGeometry')
        L(g.outputs['Random Per Island'], n.inputs['Pick']); L(uvs('unit'), n.inputs['Unit']); L(uvs('size'), n.inputs['Size']); L(g.outputs['Incoming'], n.inputs['View']); L(g.outputs['True Normal'], n.inputs['Nor'])
        room = add('ShaderNodeEmission'); L(n.outputs['Room'], room.inputs[0]); cloth = add('ShaderNodeBsdfDiffuse'); L(n.outputs['ClothColor'], cloth.inputs[0])
        both = add('ShaderNodeAddShader'); L(room.outputs[0], both.inputs[0]); L(cloth.outputs[0], both.inputs[1]); inside = add('ShaderNodeMixShader'); L(n.outputs['Cloth'], inside.inputs[0]); L(room.outputs[0], inside.inputs[1]); L(both.outputs[0], inside.inputs[2])
        if office: # tinted glass also shows its own color in the sun
            tint = add('ShaderNodeBsdfDiffuse'); tint.inputs[0].default_value = tuple(min(1, q * .75) for q in hexc(TINT.get(name, '#7fb2da'))[:3]) + (1,); more = add('ShaderNodeAddShader'); L(inside.outputs[0], more.inputs[0]); L(tint.outputs[0], more.inputs[1]); inside = more
        gl = add('ShaderNodeBsdfGlossy'); gl.inputs['Roughness'].default_value = .015; gl.inputs['Color'].default_value = hexc(TINT.get(name, '#f2f6fa'))
        nz = add('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value = .9; L(co(), nz.inputs['Vector']); L(bumped(nz.outputs['Fac'], .0025 if office else .012), gl.inputs['Normal'])
        f = add('ShaderNodeFresnel'); f.inputs['IOR'].default_value = 1.52; r = add('ShaderNodeMapRange'); L(f.outputs[0], r.inputs['Value']); r.inputs['From Min'].default_value = .04; r.inputs['To Min'].default_value = .80 if office else .10; r.inputs['To Max'].default_value = 1
        s = add('ShaderNodeMixShader'); L(r.outputs[0], s.inputs[0]); L(inside.outputs[0], s.inputs[1]); L(gl.outputs[0], s.inputs[2]); L(s.outputs[0], out.inputs[0])
    elif name in ('leaf', 'leaf2'):
        n = osl(nt, 'leaf', LEAF, Base=hexc(('#66703a' if name == 'leaf' else '#7d8142') if kit.WORN[0] else ('#5d7a36' if name == 'leaf' else '#7b9447') if STREET[0] else ('#46803c' if name == 'leaf' else '#62994c'))); g = add('ShaderNodeNewGeometry'); o = add('ShaderNodeObjectInfo'); L(g.outputs['Random Per Island'], n.inputs['Pick']); L(o.outputs['Random'], n.inputs['Tree'])
        d = add('ShaderNodeBsdfDiffuse'); t = add('ShaderNodeBsdfTranslucent'); s = add('ShaderNodeMixShader'); s.inputs[0].default_value = .38; y = add('ShaderNodeHueSaturation'); y.inputs['Value'].default_value = 1.7; y.inputs['Hue'].default_value = .485
        L(n.outputs['Col'], d.inputs[0]); L(n.outputs['Col'], y.inputs['Color']); L(y.outputs[0], t.inputs[0]); L(d.outputs[0], s.inputs[1]); L(t.outputs[0], s.inputs[2]); L(s.outputs[0], out.inputs[0])
    elif name == 'flame':
        n = osl(nt, 'flame', FLAME); L(co(), n.inputs['Pos']); e = add('ShaderNodeEmission'); L(n.outputs['Col'], e.inputs[0]); t = add('ShaderNodeBsdfTransparent'); s = add('ShaderNodeMixShader'); L(n.outputs['Seen'], s.inputs[0]); L(t.outputs[0], s.inputs[1]); L(e.outputs[0], s.inputs[2]); L(s.outputs[0], out.inputs[0])
    elif name[:2] == 'bk' and name[2:].isdigit():
        n = osl(nt, 'far', FAR, Base=base[:3] + (1,)); L(co(), n.inputs['Pos']); e = add('ShaderNodeEmission'); L(n.outputs['Col'], e.inputs[0]); L(e.outputs[0], out.inputs[0])
    if STREET[0]: # air: what is far away is paler
        old = out.inputs[0].links[0].from_socket; air = add('ShaderNodeEmission'); air.inputs[0].default_value = (1.0, .66, .42, 1) if GOLD else (.60, .71, .82, 1); p = add('ShaderNodeLightPath'); e = add('ShaderNodeMath'); e.operation = 'MULTIPLY'; e.inputs[1].default_value = -1 / 3200 / max(1, bpy.context.scene.camera.location.length / 30) ** .75  # a tower is seen from far away, but on just as clear a day
        L(p.outputs['Ray Length'], e.inputs[0]); x = add('ShaderNodeMath'); x.operation = 'EXPONENT'; L(e.outputs[0], x.inputs[0]); v = add('ShaderNodeMath'); v.operation = 'SUBTRACT'; v.inputs[0].default_value = 1; L(x.outputs[0], v.inputs[1]); c = add('ShaderNodeMath'); c.operation = 'MULTIPLY'; L(v.outputs[0], c.inputs[0]); L(p.outputs['Is Camera Ray'], c.inputs[1])
        s = add('ShaderNodeMixShader'); L(c.outputs[0], s.inputs[0]); L(old, s.inputs[1]); L(air.outputs[0], s.inputs[2]); L(s.outputs[0], out.inputs[0])

# ---- Shapes -----------------------------------------------------------------------------------------------------------
old_mat = kit.mat
def mat(name, col, *a, **k):
    m = old_mat(name, col, *a, **k); m['col'] = hexc(col); m['brick'] = int(bool(k.get('brick'))); m['metal'] = int(k.get('metal', 0) > .2); return m
def build(s, name='g'):
    """As before, but every surface also knows its own corners and how large it is."""
    if ROOM[0] or SCRIPT[0] == 'rooms': furnish(s)
    for k, (m, vs, fs, uv) in s.d.items():
        me = bpy.data.meshes.new(name + k); me.from_pydata(vs, [], fs); l = me.uv_layers.new(name='UVMap'); l.data.foreach_set('uv', [c for u in uv for c in u])
        n = len(fs); p = np.array(vs, dtype=np.float32).reshape(n, 4, 3); w = np.linalg.norm(p[:, 1] - p[:, 0], axis=1); h = np.linalg.norm(p[:, 2] - p[:, 1], axis=1)
        me.uv_layers.new(name='unit').data.foreach_set('uv', np.tile(np.array([0, 0, 1, 0, 1, 1, 0, 1], dtype=np.float32), n)); me.uv_layers.new(name='size').data.foreach_set('uv', np.repeat(np.stack([w, h], 1), 4, axis=0).ravel())
        me.materials.append(m); me.update(); o = bpy.data.objects.new(name + k, me); bpy.context.scene.collection.objects.link(o)
FLAME = HEAD + '''
shader flame(point Pos = 0, output color Col = 0, output float Seen = 0)
{   // tongues of fire over the logs: hot below, thin and red above
    float x = Pos[0], z = Pos[2] - .14; float bend = noise("perlin", point(x * 3, z * 3, 2)) * .10 * z * 3; float n = noise("perlin", point((x + bend) * 7.5, z * 2.2, 5)) + .5 * noise("perlin", point((x + bend) * 17, z * 5, 9));
    float tall = .30 + .30 * n - .55 * pow(abs(x - 3.6) / .55, 2) * .3; float t = clamp(1 - z / max(tall, .02), 0, 1); Seen = smoothstep(0, .35, t);
    Col = mix(color(2.2, .32, .03), mix(color(5, 1.5, .2), color(7, 4.2, 1.6), smoothstep(.45, .95, t)), smoothstep(.1, .5, t));
}'''
def cloth_wave(m, y0, y1, z0, z1, x=.075):
    n = 90; vs, fs = [], []
    for i in range(n + 1):
        y = y0 + (y1 - y0) * i / n; q = i / n * 2 * math.pi * max(3, round((y1 - y0) / .13))
        for z, k in ((z0, 1.15), (z1, .8)): vs.append((x + .035 * k * math.sin(q) + .008 * math.sin(q * .37), y, z))
    for i in range(n): fs.append((2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1))
    me = bpy.data.meshes.new('curtain'); me.from_pydata(vs, [], fs); me.materials.append(m)
    for p in me.polygons: p.use_smooth = True
    bpy.context.scene.collection.objects.link(bpy.data.objects.new('curtain', me))
def furnish(s):
    """Curtains beside large windows, and a real fire."""
    if 'dusk1' in s.d:
        v = s.d['dusk1'][1]; a, b, c, d = min(p[1] for p in v) + .05, max(p[1] for p in v) - .05, min(p[2] for p in v) + .05, max(p[2] for p in v) - .05
        if b - a > 2.1:
            m = kit.mat('drape', '#b9b2a4', .95)
            for y0, y1 in ((max(.04, a - .22), a + .30), (b - .30, b + .22)): cloth_wave(m, y0, y1, .04, min(2.84, d + .12))
            s.box(kit.mat('black', '#15171a', .5), .05, max(.02, a - .3), min(2.84, d + .12), .09, b + .3, min(2.84, d + .12) + .025)
    if 'fire' in s.d:
        v = s.d.pop('fire')[1]; x0, x1, y = min(p[0] for p in v) - .06, max(p[0] for p in v) + .06, min(p[1] for p in v); f = kit.mat('flame', '#ff9a45', .5)
        s.quad(f, (x0, y, .14), (x1, y, .14), (x1, y, .8), (x0, y, .8)); s.quad(f, (x0 + .1, y - .05, .14), (x1 - .1, y - .05, .14), (x1 - .1, y - .05, .8), (x0 + .1, y - .05, .8))
        for k in range(4): me = kit.mat('log', '#2c1d14', .9); s.box(me, x0 + .12 + k * .07, y - .03 + .02 * k, .13 + .05 * (k % 2), x1 - .25 + k * .05, y + .02 + .02 * k, .19 + .05 * (k % 2))
kit.Geo.build = build; kit.mat = mat

def tree_mesh(m, seed, leaves=36000):
    """A trunk that forks into branches, and small leaves around the twigs. As tall and wide as the old ones."""
    R = random.Random(seed); Q = np.random.default_rng(seed); vs, fs, mi, tips = [], [], [], []
    def limb(a, b, r0, r1, n=7):
        d = (b - a).normalized(); s = d.orthogonal().normalized(); t = d.cross(s); i = len(vs)
        for p, r in ((a, r0), (b, r1)):
            for k in range(n): q = 2 * math.pi * k / n; vs.append(tuple(p + s * math.cos(q) * r + t * math.sin(q) * r))
        for k in range(n): fs.append((i + k, i + (k + 1) % n, i + n + (k + 1) % n, i + n + k)); mi.append(2)
    def grow(p, d, ln, r, depth):
        for _ in range(2):
            q = p + d * ln / 2; limb(p, q, r, r * .86); r *= .86; p = q; d = (d + V((R.gauss(0, .10), R.gauss(0, .10), R.gauss(.03, .07)))).normalized()
            if depth >= 3: tips.append(tuple(p))
        if depth == 5: return
        for k in range(3 if depth < 3 else 2):
            a = 2 * math.pi * (k + R.random()) / 3; s = d.orthogonal().normalized(); t = d.cross(s); lean = R.uniform(.45, .95); grow(p, (d + (s * math.cos(a) + t * math.sin(a)) * lean).normalized(), ln * R.uniform(.62, .82), r * .62, depth + 1)
    grow(V((0, 0, 0)), V((R.gauss(0, .03), R.gauss(0, .03), 1)).normalized(), 2.0, .17, 0)
    T = np.array(tips); lo, hi = T.min(0), T.max(0); mid = (lo + hi) / 2; k = np.array([2.35 / max(.1, (hi[0] - lo[0]) / 2), 2.35 / max(.1, (hi[1] - lo[1]) / 2)]); top = 5.9 / hi[2]
    fit = lambda p: (p - np.array([0, 0, 0])) * np.array([k.min(), k.min(), top]); vs = [tuple(x) for x in fit(np.array(vs))]; T = fit(T)
    c = T[Q.integers(0, len(T), leaves)] + Q.normal(0, .34, (leaves, 3)); c[:, 2] -= Q.random(leaves) ** 2 * 1.1 * (c[:, 2] > 3); c[:, 2] = np.maximum(c[:, 2], 1.7 + Q.random(leaves) * .8); n = Q.normal(0, 1, (leaves, 3)); n[:, 2] = np.abs(n[:, 2]) + .4; n /= np.linalg.norm(n, axis=1)[:, None]
    a = np.cross(n, Q.normal(0, 1, (leaves, 3))); a /= np.linalg.norm(a, axis=1)[:, None]; b = np.cross(n, a); s = Q.uniform(.075, .125, (leaves, 1)); P = np.stack([c - a * s, c + b * s * .58, c + a * s, c - b * s * .58], 1).reshape(-1, 3); i = len(vs)
    vs += [tuple(x) for x in P]; fs += [(i + 4 * j, i + 4 * j + 1, i + 4 * j + 2, i + 4 * j + 3) for j in range(leaves)]; mi += [0 if x < .6 else 1 for x in Q.random(leaves)]
    me = bpy.data.meshes.new('tree'); me.from_pydata(vs, [], fs)
    for q in ('leaf', 'leaf2', 'bark'): me.materials.append(m[q])
    me.polygons.foreach_set('material_index', mi); return me
kit.tree_mesh = tree_mesh
BUSH = {}
def bush(m, R, x, y, r=.5, h=.8, z=.2):
    if 'bush' not in BUSH or BUSH['bush'] not in list(bpy.data.meshes):
        Q = np.random.default_rng(5); n = 7000; d = Q.normal(0, 1, (n, 3)); d /= np.linalg.norm(d, axis=1)[:, None]; bump = 1 + .16 * np.sin(d[:, 0] * 7) * np.sin(d[:, 1] * 6 + 1) + .1 * np.sin(d[:, 2] * 9); c = d * (bump * (.8 + .22 * Q.random(n)))[:, None]; c[:, 2] = c[:, 2] * .5 + .5
        a = Q.normal(0, 1, (n, 3)); a /= np.linalg.norm(a, axis=1)[:, None]; b = np.cross(a, d); s = .085; P = np.stack([c - a * s, c + b * s * .6, c + a * s, c - b * s * .6], 1).reshape(-1, 3)
        me = bpy.data.meshes.new('bush'); me.from_pydata([tuple(p) for p in P], [], [(4 * j, 4 * j + 1, 4 * j + 2, 4 * j + 3) for j in range(n)]); me.materials.append(m['leaf']); me.materials.append(m['leaf2']); me.polygons.foreach_set('material_index', [int(q < .35) for q in Q.random(n)]); BUSH['bush'] = me
    o = bpy.data.objects.new('bush', BUSH['bush']); o.location = (x, y, z); o.scale = (r, r, h); o.rotation_euler = (0, 0, R.uniform(0, 6)); bpy.context.scene.collection.objects.link(o)

old_bldg = kit.bldg
def bldg(G, m, R, x, y, w, d, fl, st, wall, fr='frame', shop=None, roof='ac', top=0, rm='bitumen', lit=.28, z=0, door=False):
    """As before, with what stands on real roofs: vents, pipes, a hatch, cables and a dish."""
    old_bldg(G, m, R, x, y, w, d, fl, st, wall, fr, shop, roof, top, rm, lit, z, door)
    if top or w < 5 or d < 5 or roof == 'none': return
    Q = random.Random(round(x * 13 + y * 7 + w * 5 + fl)); r = z + fl * kit.FH + (1.27 if st == 'punch' else 1.0) - .7; x1, y1 = x + w, y + d
    for k in range(int(w / 2.4)):
        a, b = x + 1 + k * 2.4 + Q.uniform(-.3, .3), y + .8
        if Q.random() < .6: G.cyl(m['steel'], a, b, r, r + Q.uniform(.4, .8), .11, 10); G.cyl(m['steel'], a, b, r + .75, r + .85, .19, 10, .05)
        elif Q.random() < .5: G.box(m['steel'], a - .35, b - .3, r, a + .35, b + .3, r + .42); G.box(m['black'], a - .28, b - .31, r + .1, a + .28, b - .29, r + .34)
    G.box(m['steel'], x1 - .75, y + .9, r + .08, x1 - .63, y1 - 1.2, r + .2); G.box(m['dark'], x1 - 1.02, y + 1.6, r + .08, x1 - .94, y1 - 2, r + .16)
    a, b = x1 - 2.2, y1 - 1.9; G.box(m['mulld'], a - .55, b - .55, r, a + .55, b + .55, r + .3); G.box(m['gb'], a - .45, b - .45, r + .3, a + .45, b + .45, r + .36)
    if Q.random() < .6: a, b = x + 4.6, y1 - 1.3; G.cyl(m['frame'], a, b, r, r + 2.6, .035, 6); [G.box(m['frame'], a - .4 + q * .06, b - .02, r + 1.7 + q * .3, a + .4 - q * .06, b + .02, r + 1.74 + q * .3) for q in range(3)]
kit.bldg = bldg

def palm(G, m, R, x, y, h=6.5, z=.2):
    """A trunk with rings and long leaves made of many narrow ones."""
    bend = R.uniform(-.4, .4); n = 14
    for k in range(n): a, b = k / n, (k + 1) / n; G.cyl(m['bark'], x + bend * a * a, y, z + h * a, z + h * b + .03, .21 - .07 * a, 12, .17 - .06 * a)
    X, top = x + bend, z + h
    for k in range(20):
        a = 2 * math.pi * k / 20 + R.uniform(-.15, .15); ln, rise = R.uniform(1.9, 2.7), R.uniform(-.1, 1.1); c, s_ = math.cos(a), math.sin(a); mt = m['leaf2' if k % 3 else 'leaf']
        at = lambda t: V((X + c * ln * t * (1 - .12 * t), y + s_ * ln * t * (1 - .12 * t), top + rise * t - 1.9 * t * t))
        for j in range(26):
            t = .08 + .92 * j / 26; p, q = at(t), at(min(1, t + .03)); d = (q - p).normalized(); side = V((-s_, c, 0)); w = .5 * math.sin(math.pi * min(1, t * .8 + .15)) + .06
            for u in (-1, 1): e = p + side * u * w + d * w * .7 - V((0, 0, w * .42)); v = d * .035; G.quad(mt, tuple(p - v), tuple(p + v), tuple(e + v * .3), tuple(e - v * .3))

CARS = {}
def car(G, m, x, y, ax, ci):
    """The sedan of the fancy things, seen from farther away."""
    import fancy
    key = ci; made = CARS.get(key)
    if not made or made[0].name not in bpy.data.objects or bpy.data.objects.get(made[0].name) is not made[0]:
        old = set(bpy.data.objects); keep = dict(kit.MATS)
        for n in ('paint',): kit.MATS.pop(n, None)
        loft = fancy.loft; fancy.loft = lambda name, table, mt, n=48, steps=72, around=2.6, under=None: loft(name, table, mt, max(16, n // 2), max(12, steps // 2), around, under)
        cx = [(-2.0, .62, .98, 1.10), (-1.35, .74, .96, 1.40), (-.5, .77, .94, 1.52), (.2, .76, .92, 1.50), (.85, .72, .90, 1.24), (1.25, .64, .88, 1.00)]
        fancy.car([(-2.62, .74, .42, .98), (-2.45, .90, .28, 1.06), (-1.7, .96, .20, 1.06), (-.6, .95, .19, 1.02), (.6, .95, .19, 1.00), (1.5, .96, .20, 1.0), (2.1, .93, .22, .97), (2.45, .84, .25, .88), (2.58, .70, .32, .76)], cx, (-1.62, 1.74), .37, kit.CP[ci], '#c9cdd3', .92, 8, None, (-.45, .6), .94, .80, roof=(-1.4, .28), front=2.5, tail_z=.86); fancy.loft = loft
        for n, e in (('headlight', .5), ('taillight', .12)): kit.MATS[n].node_tree.nodes['Principled BSDF'].inputs['Emission Strength'].default_value = e
        p = kit.MATS.pop('paint'); p.name = 'car%d' % ci; bpy.context.view_layer.update(); deps = bpy.context.evaluated_depsgraph_get(); made = []
        new = [o for o in bpy.data.objects if o not in old]
        import bmesh
        whole = bmesh.new(); mats = []
        for o in new:
            if o.hide_render: continue
            e = bpy.data.meshes.new_from_object(o.evaluated_get(deps)); e.transform(o.matrix_world); e.validate(); idx = [mats.index(q) if q in mats else (mats.append(q) or len(mats) - 1) for q in e.materials]; at = len(whole.faces); whole.from_mesh(e); whole.faces.ensure_lookup_table()
            for f in whole.faces[at:]: f.material_index = idx[f.material_index] if idx else 0
        if os.environ.get('LAYER') == 'lights': # the lamps are thin lines, too thin to see them shine from so far up
            for n, px, h in (('headlight', 2.52, .17), ('taillight', -2.56, .10)):
                for u in (-1, 1):
                    at = len(whole.faces); bmesh.ops.create_cube(whole, size=1, matrix=Matrix.Translation((px, u * .58, .74)) @ Matrix.Diagonal((.2, .34, h, 1))); whole.faces.ensure_lookup_table()
                    for f in whole.faces[at:]: f.material_index = next(i for i, q in enumerate(mats) if q.name.startswith(n))
        me = bpy.data.meshes.new('car'); whole.to_mesh(me); whole.free()
        for q in mats: me.materials.append(q)
        for o in new: bpy.data.objects.remove(o)
        made = [bpy.data.objects.new('car', me)]; CARS[key] = made; first = made[0]
    else: first = bpy.data.objects.new('car', made[0].data)
    first.location = (x, y, .02 if G is not None and not STREET[0] else .02); first.scale = (.88, .94, .97); first.rotation_euler = (0, 0, 0 if ax == 'x' else math.pi / 2); bpy.context.scene.collection.objects.link(first)
kit.car = car
kit.LIGHTS.update(headlight=4.0, taillight=1.6); kit.BARE += ('glass', 'trimblack', 'headlight', 'taillight')  # the cars at night, and no snow on their windows

# ---- Grass, light and drawing -------------------------------------------------------------------------------------------
def slopes():
    """A lot's lawn runs down to the street instead of ending in a step."""
    for o in bpy.data.objects:
        if o.type != 'MESH' or not o.data.materials or o.data.materials[0].name not in ('grass', 'lawn') or o.name.startswith('ground'): continue
        v = o.data.vertices
        for i in range(0, len(v) - 19, 20):
            c = [v[i + k].co for k in range(20)]; lo, hi = min(q.z for q in c), max(q.z for q in c)
            if abs(lo - .02) > .001 or hi > .4: continue
            xs, ys = [q.x for q in c], [q.y for q in c]; x0, x1, y0, y1 = min(xs), max(xs), min(ys), max(ys)
            if x1 - x0 < 8 or y1 - y0 < 8: continue
            for q in c:
                if q.z < lo + .01: q.x += .9 if q.x > (x0 + x1) / 2 else -.9; q.y += .9 if q.y > (y0 + y1) / 2 else -.9
        o.data.update()
def lawns(cam, near=46):
    """Real blades wherever a street photo looks at grass from close by."""
    s = bpy.context.scene; hide = [o for o in s.objects if o.name.startswith(('t', 'bush'))]
    for o in hide: o.hide_viewport = True
    bpy.context.view_layer.update(); deps = bpy.context.evaluated_depsgraph_get(); Q = np.random.default_rng(3); size = .5; meshes = []
    blade = bpy.data.materials.new('blade'); blade.use_nodes = True; nt = blade.node_tree; L = nt.links.new; n = osl(nt, 'leaf', LEAF, Base=hexc('#76904c')); g = nt.nodes.new('ShaderNodeNewGeometry'); oi = nt.nodes.new('ShaderNodeObjectInfo'); L(g.outputs['Random Per Island'], n.inputs['Pick']); L(oi.outputs['Random'], n.inputs['Tree'])
    d = nt.nodes.new('ShaderNodeBsdfDiffuse'); t = nt.nodes.new('ShaderNodeBsdfTranslucent'); x = nt.nodes.new('ShaderNodeMixShader'); x.inputs[0].default_value = .4; L(n.outputs['Col'], d.inputs[0]); L(n.outputs['Col'], t.inputs[0]); L(d.outputs[0], x.inputs[1]); L(t.outputs[0], x.inputs[2]); L(x.outputs[0], nt.nodes['Material Output'].inputs[0])
    for k in range(5):
        c = 1300; p = Q.uniform(-.06, size + .06, (c, 2)) - size / 2; a = Q.uniform(0, 2 * math.pi, c); h = Q.uniform(.035, .085, c); w = .0045; dx, dy = np.cos(a) * w, np.sin(a) * w; lean = Q.normal(0, .022, (c, 2)); z = np.zeros(c)
        P = np.stack([np.stack([p[:, 0] - dx, p[:, 1] - dy, z], 1), np.stack([p[:, 0] + dx, p[:, 1] + dy, z], 1), np.stack([p[:, 0] + lean[:, 0], p[:, 1] + lean[:, 1], h], 1)], 1).reshape(-1, 3)
        me = bpy.data.meshes.new('blades'); me.from_pydata([tuple(q) for q in P], [], [(3 * j, 3 * j + 1, 3 * j + 2) for j in range(c)]); me.materials.append(blade); meshes.append(me)
    at = cam.matrix_world.translation; from bpy_extras.object_utils import world_to_camera_view as see; made = 0; r = int(near / size)
    col = bpy.data.collections.new('blades'); s.collection.children.link(col); spots = []
    for i in range(-r, r):
        for j in range(-r, r):
            x, y = at.x + i * size, at.y + j * size; dist = math.hypot(x - at.x, y - at.y)
            if dist > near: continue
            v = see(s, cam, V((x, y, 0)));
            if v.z < 0 or not (-.06 < v.x < 1.06 and -.15 < v.y < 1.1): continue
            ok, hit, no, _, ob, _ = s.ray_cast(deps, V((x, y, .62)), V((0, 0, -1)))
            if not ok or not ob.data.materials or ob.data.materials[0].name.split('.')[0] not in ('grass', 'lawn'): continue
            if any((lambda q: not q[0] or abs(q[1].z - hit.z) > .12)(s.ray_cast(deps, V((x + a, y + b, .62)), V((0, 0, -1)))) for a in (-.25, .25) for b in (-.25, .25)): continue
            spots.append((x, y, hit.z, no.copy()))
    for x, y, z, no in spots: o = bpy.data.objects.new('blades', meshes[Q.integers(5)]); o.location = (x, y, z); o.rotation_euler = (no.to_track_quat('Z', 'Y') if no.z < .999 else V((0, 0, 1)).to_track_quat('Z', 'Y')).to_euler(); col.objects.link(o); made += 1
    for o in hide: o.hide_viewport = False
    print('GRASS', made, flush=True)

old_reset = kit.reset
def reset(): old_reset(); kit.TREES.clear(); CARS.clear(); BUSH.clear()
kit.reset = reset
old_box = kit.Geo.box
def box(s, mt, x0, y0, z0, x1, y1, z1, bottom=False):
    """Two faces in one plane come out black or speckled. So every box is up to half a centimeter larger than the one before."""
    s.count = getattr(s, 'count', 0) + 1; e = (s.count * 37 % 101) * .00005; old_box(s, mt, x0 - e, y0 - e, z0, x1 + e, y1 + e, z1 + e, bottom)
kit.Geo.box = box
old_light, old_render = kit.light, kit.render
SUN = [V((1, 0, .5))]
def light(sun=2.6, sunc='#ffd2a1', elev=30, az=18, sky='#6f93bd', skys=.55, ang=3):
    what = SCRIPT[0]; STREET[0], ROOM[0] = what.startswith('photos'), what.startswith('rooms')
    CARS.clear(); BUSH.clear()
    if STREET[0]: sun, sunc, elev, az, ang = (4.6, '#ffb070', 11, -62, .8) if GOLD else (5.6, '#fff0dc', 40, -52, .6)
    old_light(sun, sunc, elev, az, sky, skys, ang); e, a = math.radians(elev), math.radians(az); SUN[0] = V((math.cos(e) * math.cos(a), math.cos(e) * math.sin(a), math.sin(e)))
def heaven():
    nt = bpy.context.scene.world.node_tree; bg = nt.nodes['Background']; n = osl(nt, 'heaven', CLOUDS, Sun=tuple(SUN[0]), Gold=1.0 if GOLD else 0.0); c = nt.nodes.new('ShaderNodeTexCoord'); nt.links.new(c.outputs['Generated'], n.inputs['Dir']); nt.links.new(n.outputs['Col'], bg.inputs[0]); bg.inputs[1].default_value = .72 if GOLD else .8
def far_trees(m):
    R = random.Random(8); s = bpy.context.scene
    for _ in range(420):
        a = R.uniform(.15, 2.99); d = R.uniform(150, 330); x, y = math.cos(a) * d, math.sin(a) * d
        kit.tree(m, R, x, y, R.uniform(1.6, 2.6))
def render(path, samples=96, film=False, exposure=0, look='AgX - Medium High Contrast'):
    if os.environ.get('LAYER') or os.environ.get('MARK') or SCRIPT[0] == 'marks': return old_render(path, samples, film, exposure, look)
    s = bpy.context.scene; first = not s.get('real')
    if first:
        s['real'] = 1; s.render.engine = 'CYCLES'; s.cycles.shading_system = True
        for m in list(bpy.data.materials): dress(m)
        if STREET[0]: slopes(); heaven(); far_trees({k: kit.MATS[k] for k in ('leaf', 'leaf2', 'bark')})
    if STREET[0]: 
        for o in [o for o in bpy.data.objects if o.name.startswith('blades')]: bpy.data.objects.remove(o)
        lawns(s.camera); exposure = .55 if GOLD else .42
    old_render(path, samples, film, exposure, 'AgX - High Contrast' if STREET[0] else look)
kit.light, kit.render = light, render

def homes_too():
    """What stands around a real house: shrubs along the walls, gutters and pipes."""
    import city
    old = city.home
    def home(G, m, R, w, d, fl, wall, roof, garage=True, along='x', bw=8.8, bd=8.2):
        old(G, m, R, w, d, fl, wall, roof, garage, along, bw, bd); x, y = 1.6, d - bd - 1.6; Q = random.Random(w * 7 + fl); H = .2 + fl * kit.FH; c = x + bw / 2
        for k in range(7):
            a = x + .5 + k * (bw - 1) / 6
            if abs(a - c) > 2: bush(m, Q, a, y - .55, Q.uniform(.42, .6), Q.uniform(.6, .95))
        if not garage and 'wide' not in kit.ADDED:
            for k in range(6): bush(m, Q, x + bw + .55, y + .6 + k * 1.25, Q.uniform(.4, .55), Q.uniform(.55, .9))
        if along == 'x': G.box(m['trim'], x - .5, y - .64, H - .36, x + bw + .5, y - .5, H - .22)
        G.box(m['trim'], x + bw - .16, y - .1, .3, x + bw - .06, y, H - .1)
    city.home = home
if __name__ == '__main__':
    script = SCRIPT[0] = sys.argv[1]; sys.argv = sys.argv[1:]; here = os.path.dirname(os.path.abspath(__file__)); os.chdir(here); homes_too(); import grand; grand.palm = palm; import city, ranch
    path = os.path.join(here, script + '.py'); code = open(path).read()
    if script == 'grand': code = code.replace('def palm(', 'def old_palm(')  # it would otherwise bring its own back
    sys.modules['__main__'].__dict__.update(palm=palm); exec(compile(code, path, 'exec'), dict(__name__='__main__', __file__=path, palm=palm, osl=osl))
