# Finds a simple model behind every picture of the city, so that the map can turn smoothly: roofs and lawns as rectangles that may slope, the
# walls between them, and trees. The game lays the pictures over it. Nothing is drawn here, so this takes minutes, not a day.
# Usage: shapes.py <folder> <part> <parts> [names...]   (CHANGED=1: for these names also with more floors, wings, pools and dirt. STYLES=1 for the styles of homes.py, and once more with WORN=1)
import sys, os, json, math, runpy, random, collections
import numpy as np
import bpy, city
from mathutils import Vector as V
STEP = .4      # meters between two looks from above
NEAR = .5      # a roof may be this uneven, in meters
LOW = .45      # whatever is lower lies on the ground
WALL = .4      # a wall that is not higher is left out
def look_down(x0, y0, x1, y1, wide=0):
    s = bpy.context.scene; deps = bpy.context.evaluated_depsgraph_get(); nx, ny = round((x1 - x0) / STEP), round((y1 - y0) / STEP)
    high = np.zeros((ny, nx)); tilt = np.zeros((ny, nx, 2)); down = V((0, 0, -1))
    for j in range(ny):
        for i in range(nx):
            hit, at, n, *_ = s.ray_cast(deps, V((x0 + (i + .5) * (x1 - x0) / nx, y0 + (j + .5) * (y1 - y0) / ny, 300)), down)
            if not hit: continue
            high[j, i] = at.z; n = n if n.z > 0 else -n
            if n.z > .45: tilt[j, i] = -n.x / n.z, -n.y / n.z
    # Poles, rails, balconies and chimneys are too thin for a model. They stay part of the pictures. What is left is where a square this wide fits.
    def least(a, k, by): p = np.pad(a, ((k, k), (k, k)), mode='edge'); return by(np.stack([p[k + b:ny + k + b, k + c:nx + k + c] for b in range(k) for c in range(k)]) if by is np.min else np.stack([p[k - b:ny + k - b, k - c:nx + k - c] for b in range(k) for c in range(k)]), axis=0)
    k = wide or (4 if high.max() > 15 else 3); flat = least(least(high, k, np.min), k, np.max)
    thin = high - flat > NEAR; tilt[thin] = 0; high = np.where(thin, flat, high); low = high < LOW; high[low] = .2; tilt[low] = 0
    return high, tilt, (x1 - x0) / nx, (y1 - y0) / ny
def rectangles(high, tilt, sx, sy, R):
    """Cuts the ground into rectangles, the largest first. Each is a plane: its height at the picture of cell (0, 0) and how it climbs."""
    ny, nx = high.shape; I, J = np.meshgrid(np.arange(nx) + .5, np.arange(ny) + .5); free = np.ones((ny, nx), bool); found = []
    def grow(j, i):
        best = None
        for t in {(0., 0.), tuple(np.round(tilt[j, i], 3))}:
            rest = high - t[0] * sx * (I - i - .5) - t[1] * sy * (J - j - .5) - high[j, i]; fits = free & (np.abs(rest) < NEAR)
            x0, y0, x1, y1 = i, j, i + 1, j + 1; go = [True] * 4
            while any(go):
                for k in range(4):
                    if not go[k]: continue
                    if k == 0: ok = x1 < nx and fits[y0:y1, x1].all(); x1 += ok
                    elif k == 1: ok = y1 < ny and fits[y1, x0:x1].all(); y1 += ok
                    elif k == 2: ok = x0 > 0 and fits[y0:y1, x0 - 1].all(); x0 -= ok
                    else: ok = y0 > 0 and fits[y0 - 1, x0:x1].all(); y0 -= ok
                    go[k] = bool(ok)
            area = (x1 - x0) * (y1 - y0) * (1 if min(x1 - x0, y1 - y0) > 1 else .3)
            if best is None or area > best[0]: m = float(np.median(rest[y0:y1, x0:x1])); best = area, x0, y0, x1, y1, high[j, i] + m - t[0] * sx * (i + .5) - t[1] * sy * (j + .5), t[0], t[1]
        return best
    while free.any():
        cells = np.argwhere(free); best = max((grow(*cells[k]) for k in R.sample(range(len(cells)), min(24, len(cells)))), key=lambda b: b[0]); found.append(best[1:]); free[best[2]:best[4], best[1]:best[3]] = False
    return found
def simple(high, tilt, sx, sy, R):
    for turn in range(4):
        found = rectangles(high, tilt, sx, sy, R); small = [r for r in found if min(r[2] - r[0], r[3] - r[1]) <= 2 and (r[2] - r[0]) * (r[3] - r[1]) < 14]
        if not small or turn == 3: return found
        # Slivers take the height of the largest neighbor.
        size = np.zeros(high.shape); who = np.full(high.shape, -1)
        for n, r in enumerate(found): size[r[1]:r[3], r[0]:r[2]] = 0 if r in small else (r[2] - r[0]) * (r[3] - r[1]); who[r[1]:r[3], r[0]:r[2]] = n
        for r in small:
            a, b, c, d = max(0, r[0] - 1), max(0, r[1] - 1), min(high.shape[1], r[2] + 1), min(high.shape[0], r[3] + 1); part = size[b:d, a:c]
            if part.max() <= 0: continue
            at = np.unravel_index(part.argmax(), part.shape); q = found[who[b + at[0], a + at[1]]]
            for j in range(r[1], r[3]):
                for i in range(r[0], r[2]): high[j, i] = q[4] + q[5] * sx * (i + .5) + q[6] * sy * (j + .5); tilt[j, i] = q[5], q[6]
def walls(found, shape, sx, sy):
    """For each rectangle the walls below its edges: side (0 right, 1 back, 2 left, 3 front), from, to, and the height of their foot at both ends."""
    ny, nx = shape; who = np.full(shape, -1); made = []
    for n, r in enumerate(found): who[r[1]:r[3], r[0]:r[2]] = n
    z = lambda r, i, j: r[4] + r[5] * sx * i + r[6] * sy * j
    for n, r in enumerate(found):
        mine = []
        for side in range(4):
            along = range(r[1], r[3]) if side % 2 == 0 else range(r[0], r[2]); edge = (r[2], r[3], r[0], r[1])[side]; runs = []
            for k in along:
                j, i = (k, edge if side == 0 else edge - 1) if side % 2 == 0 else (edge if side == 1 else edge - 1, k); other = who[j, i] if 0 <= j < ny and 0 <= i < nx else -1
                if runs and runs[-1][0] == other: runs[-1][2] = k + 1
                else: runs.append([other, k, k + 1])
            out = []
            for other, a, b in runs:
                ends = [(edge, a), (edge, b)] if side % 2 == 0 else [(a, edge), (b, edge)]; top = [z(r, *e) for e in ends]; foot = [z(found[other], *e) if other >= 0 else 0. for e in ends]
                foot = [min(t, f) for t, f in zip(top, foot)]
                if max(t - f for t, f in zip(top, foot)) < WALL: continue
                if out and out[-1][2] == a and abs(out[-1][4] - foot[0]) < .3 and abs((out[-1][4] - out[-1][3]) / (a - out[-1][1]) - (foot[1] - foot[0]) / (b - a)) < .05: out[-1][2] = b; out[-1][4] = foot[1]
                else: out.append([side, a, b, foot[0], foot[1]])
            mine += out
        made.append(mine)
    return made
E_ = math.radians(city.EL); TO = [V((c * math.cos(E_), s * math.cos(E_), math.sin(E_))) for c, s in ((math.sqrt(.5), -math.sqrt(.5)), (-math.sqrt(.5), -math.sqrt(.5)), (-math.sqrt(.5), math.sqrt(.5)), (math.sqrt(.5), math.sqrt(.5)))]
def seen(points, normal, far=1.7):
    """From which of the four sides most of these points can be seen, as bits."""
    s = bpy.context.scene; deps = bpy.context.evaluated_depsgraph_get(); bits = 0
    for k, to in enumerate(TO):
        if normal is not None and normal.dot(to) < .05: continue
        if sum(not s.ray_cast(deps, p + to * far, to)[0] for p in points) >= .7 * len(points): bits |= 1 << k
    return bits
def order(found):
    """Back to front for each of the four sides. Rectangles that do not overlap always have such an order."""
    n = len(found); result = []
    for k in range(4):
        # To the viewer: right and front, left and front, left and back, right and back.
        px, py = (1, -1, -1, 1)[k], (-1, -1, 1, 1)[k]; after = [[] for _ in range(n)]; count = [0] * n
        def before(p, q): # whether p can hide a part of what lies behind it at q: then q comes first
            nearer = lambda a0, a1, b0, b1, sign: (a0 >= b1) if sign > 0 else (a1 <= b0)
            x, y = nearer(p[0], p[2], q[0], q[2], px), nearer(p[1], p[3], q[1], q[3], py); fx, fy = nearer(q[0], q[2], p[0], p[2], px), nearer(q[1], q[3], p[1], p[3], py)
            return (x or y) and not (fx or fy)
        for a in range(n):
            for b in range(n):
                if a != b and before(found[a], found[b]): after[b].append(a); count[a] += 1
        ready = collections.deque(sorted(a for a in range(n) if count[a] == 0)); line = []
        while ready:
            a = ready.popleft(); line.append(a)
            for b in after[a]:
                count[b] -= 1
                if count[b] == 0: ready.append(b)
        assert len(line) == n, 'no order'
        result.append(line)
    return result
def model(folder, n, w, d, h, f, samples):
    R = random.Random(n); city.BACK[0] = random.Random(n + ' back'); city.reset(); city.MATS.clear(); city.TREES.clear(); m = city.more(city.P()); G = city.Geo(); f(G, m, R); G.build(); bpy.context.view_layer.update()
    flat = n.startswith(('street', 'front')); x0, y0, x1, y1 = (-city.W, -city.ST + city.W, city.BK + city.ST - city.W, city.BK + city.W) if flat else (0, 0, w, d)
    trees = [o for o in bpy.context.scene.objects if o.type == 'MESH' and o.data.name.startswith('tree')]
    for o in trees: o.hide_viewport = True
    bpy.context.view_layer.update()
    if n.startswith(('front', 'palm')): tops, sides, lines = [], [], [[]] * 4
    else:
        high, tilt, sx, sy = look_down(x0, y0, x1, y1, 8 if n.startswith('beach_shop') else 0)  # without the umbrellas on its roof and its terrace
        if n.startswith(('beach-', 'beach_calm-')): high[:] = .05; tilt[:] = 0  # people, umbrellas and the pier turn flat with the sand
        found = simple(high, tilt, sx, sy, random.Random(1)); sides = walls(found, high.shape, sx, sy); lines = order(found); tops = []
        for r, own in zip(found, sides):
            z = lambda i, j: r[4] + r[5] * sx * i + r[6] * sy * j; at = lambda i, j, up=0: V((x0 + i * sx, y0 + j * sy, z(i, j) + up)); part = (.12, .5, .88)
            top = [at(r[0] + (r[2] - r[0]) * a, r[1] + (r[3] - r[1]) * b) for a in part for b in part]; made = []
            for side, a, b, fa, fb in own:
                edge = (r[2], r[3], r[0], r[1])[side]; out = (V((1, 0, 0)), V((0, 1, 0)), V((-1, 0, 0)), V((0, -1, 0)))[side]; points = []
                for p in part:
                    k = a + (b - a) * p; i, j = (edge, k) if side % 2 == 0 else (k, edge); foot = fa + (fb - fa) * p; peak = z(i, j)
                    points += [V((x0 + i * sx, y0 + j * sy, foot + (peak - foot) * q)) + out * .1 for q in part]
                made.append([side, round(a * (sy if side % 2 == 0 else sx) + (y0 if side % 2 == 0 else x0), 2), round(b * (sy if side % 2 == 0 else sx) + (y0 if side % 2 == 0 else x0), 2), round(fa, 2), round(fb, 2), seen(points, out)])
            tops.append(dict(at=[round(x0 + r[0] * sx, 2), round(y0 + r[1] * sy, 2), round(x0 + r[2] * sx, 2), round(y0 + r[3] * sy, 2)], z=[round(z(i, j), 2) for i, j in ((r[0], r[1]), (r[2], r[1]), (r[0], r[3]))], seen=seen(top, None), walls=made))
    out = []
    for o in trees:
        s = o.scale[0]; up = o.scale[2]; c = V((o.location.x, o.location.y, o.location.z + 4.5 * up)); out.append([round(c.x, 2), round(c.y, 2), round(c.z, 2), round(2.75 * s, 2), seen([c, c + V((0, 0, s)), c - V((0, 0, s))], None, 3.2 * s)])
    if n.startswith('palm'): out.append([1.5, 1.5, 7.0 + int(n[-1]), 2.6, 15])
    if n.startswith(('beach-', 'beach_calm-')): tops[0]['seen'] = 15
    json.dump(dict(tops=tops, order=lines, trees=out), open('%s/%s.shape' % (folder, n), 'w')); json.dump({}, open('%s/%s.json' % (folder, n), 'w')); open('%s/%s.png' % (folder, n), 'w').close()
    print('MODEL', n, len(tops), sum(len(t['walls']) for t in tops), len(out), flush=True)
city.shot = model
replace = os.replace
def move(old, new):
    # The scripts for changed buildings give a picture its own name afterwards. Its model goes with it.
    if old.endswith('.png'): replace(old[:-4] + '.shape', new[:-4] + '.shape')
    replace(old, new)
os.replace = move
if __name__ == '__main__':
    folder, part, parts, only = os.path.abspath(sys.argv[1]), sys.argv[2], sys.argv[3], sys.argv[4:]; os.makedirs(folder, exist_ok=True); import grand, ranch, shore, casino_buildings, stadium_buildings, giving_buildings
    for i, n in enumerate(sorted(city.T) if not os.environ.get('STYLES') else ()):
        if (n in only) if only else (i % int(parts) == int(part)): w, d, h, f = city.T[n]; model(folder, n, w, d, h, f, 1)
    # The same scripts that draw the changed buildings.
    for script in ('tall', 'worn') if only and os.environ.get('CHANGED') else () if only else ('homes',) if os.environ.get('STYLES') else ('tall', 'worn'): sys.argv = [script + '.py', folder, part, parts] + [n for n in only if n.startswith(('beach_cottage', 'beach_shop'))]; runpy.run_path(script + '.py', run_name='__main__')
