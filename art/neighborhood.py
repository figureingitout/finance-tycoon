# A few blocks put together from drawn lots, the way the game's map does it, to compare looks before every building is drawn again.
# Usage: neighborhood.py <file> <downtown|homes> <folder with PNGs> [<folder to fall back on>]     neighborhood.py names <plan>
import math, os, sys
from PIL import Image
L, BK, ST, W, PX, EL = 14.6, 29.2, 11, 2.2, 14.6, math.radians(36); N = BK + ST; r = math.sqrt(2) / 2
PLANS = dict(
 downtown=[['skyscraper-0', 'office_tower-2 hotel-0', 'park-0', 'office_tower-1 shop_row-1'],
           ['luxury_tower-0 office_block-1', 'walkup-0 walkup-1 apartments-0 walkup-3', 'grand_hotel-0', 'home_tower-1 office_block-2'],
           ['hotel-1 shop_row-2', 'office_tower-0 shop_row-1', 'apartments-2 shop-0 walkup-2 apartments-1', 'home_tower-0 office_block-0'],
           ['office_block-1 shop_row-0', 'office_small-2 shop-2 shop-1 walkup-0', 'park-1', 'shop-1 townhouse-0 walkup-1 office_small-0']],
 homes=[['house-0 cottage-1 house-2 cottage-2', 'mansion-0', 'villa-0 villa-1', 'house-1 house-0 cottage-0 house-2'],
        ['cottage-0 house-1 cottage-2 house-0', 'park-1', 'house-2 cottage-1 house-1 townhouse-0', 'mansion-1'],
        ['townhouse-1 townhouse-2 shop-0 walkup-1', 'house-0 house-2 cottage-0 cottage-1', 'villa-1 villa-0', 'cottage-2 house-1 house-0 cottage-1'],
        ['house-1 cottage-2 house-2 house-0', 'ranch_house-0 ranch_house-2', 'cottage-1 house-0 house-1 cottage-0', 'house-2 house-1 cottage-0 house-0']])
def names(plan): return sorted({q for row in PLANS[plan] for lots in row for q in lots.split()} | {'%s-%d' % (a, k) for a in ('street', 'front') for k in range(3)})
if sys.argv[1] == 'names': print(' '.join(names(sys.argv[2]))); sys.exit()
path, plan, folders = sys.argv[1], sys.argv[2], sys.argv[3:]; WIDE, HIGH = int(os.environ.get('WIDE', '1500')), int(os.environ.get('HIGH', '1000')); MX, MY = (float(q) for q in os.environ.get('MIDDLE', '%f,%f' % (1.5 * N + BK / 2, 1.5 * N + BK / 2)).split(',')); PX *= float(os.environ.get('ZOOM', '1')); Z = float(os.environ.get('ZOOM', '1')); used = set()
def at(x, y): return (x + y) * r * PX, -(y - x) * r * math.sin(EL) * PX
def pic(n):
    for f in folders:
        p = '%s/%s.png' % (f, n)
        if os.path.exists(p): return Image.open(p).convert('RGBA')
    raise SystemExit('missing ' + n)
out = Image.new('RGBA', (WIDE, HIGH), (17, 28, 50, 255)); cx, cy = at(MX, MY); up = float(os.environ.get('UP', '9')) * PX
import json
PLACE = json.load(open(os.environ['PLACES']))
def put(n, x, y):
    im = pic(n); p = PLACE[n]; w, h = round(p['w'] * Z), round(p['h'] * Z); sx, sy = at(x, y)
    if paste(im if im.size == (w, h) else im.resize((w, h), Image.BICUBIC), round(sx - cx + WIDE / 2 - p['x'] * Z), round(sy - cy + HIGH / 2 + up - p['y'] * Z)): used.add(n)
def paste(im, a, b):
    l, t = max(0, -a), max(0, -b); e, f = min(im.size[0], WIDE - a), min(im.size[1], HIGH - b)
    if e > l and f > t: out.alpha_composite(im.crop((l, t, e, f)), (a + l, b + t)); return True
blocks = [(i, j) for i in range(-1, 6) for j in range(-1, 6)]; blocks.sort(key=lambda b: b[1] + b[0])
for i, j in blocks: put('street-%d' % ((i + j) % 3), j * N, (3 - i) * N)
for i, j in blocks:
    lots = PLANS[plan][i % 4][j % 4].split(); x, y = j * N, (3 - i) * N; todo = []
    for k, n in enumerate(lots):
        c = len(lots); todo.append((n, x + (L * (k % 2) if c == 4 else 0), y + (L * (k // 2) if c == 4 else L * k)))
    for n, a, b in sorted(todo, key=lambda q: q[1] - q[2]): put(n, a, b)
    put('front-%d' % ((i * 2 + j) % 3), x, y)
out.convert('RGB').save(path)
print(' '.join(sorted(used)))
