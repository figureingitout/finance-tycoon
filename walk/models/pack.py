"""Puts what export.py made into one file for the app, each building packed on its own so that the phone only opens those it needs.

Usage: python pack.py <folder with models.bin and models.json> <city-models.bytes>

All numbers little-endian. Looks: a byte with how many, then 12 floats each: color (linear), light, roughness, metal, spots, size of the
spots, kind (1 brick, 2 shingle, 3 clapboard, 4 slabs, 5 asphalt, 6 grass, 7 boards, 8 leaves, 9 clay tile, 10 limestone, 11 stone, 12 concrete, 13 ribbed metal, 14 flat roof, 15 small pavers, 16 plaster, 17 window, 18 sand), opacity, shop window, worn. Then two bytes with how many models, and for each: its
name (a byte with the length first), where it lies in the file, its packed length and its faces (4 bytes each), width, depth and height
(floats), its trees (a byte, then 6 floats each: x, y, z, width, height, angle) and its cars (a byte, then x and y as floats and a byte
each for the direction and the color), then a byte that is 1 for a home in a style, followed by the colors of its walls, roof and door (linear, 9
floats). Then the packed models: 12 whole numbers of two bytes for each face (4 corners in centimeters), then a byte for the look of each
face, then a byte for what a player can paint: 0 nothing, 1 walls, 2 roof, 3 front door.
"""
import gzip, json, re, struct, sys
import numpy as np

GROUNDS = [(('asphalt', 'asphalt2', 'patch'), 5), (('grass', 'lawn', 'pasture', 'weed'), 6), (('deck', 'plank', 'plankw', 'wood', 'rail', 'barn', 'board', 'log', 'beam', 'paintD_wood', 'post', 'post2'), 7), (('leaf', 'leaf2', 'hedge', 'pine', 'flower'), 8), (('sand',), 18), (('paintW_shingle', 'paintR_slate'), 2), (('paintR_tile',), 9),
           (('lime',), 10), (('stone', 'ashlar', 'gray', 'fieldstone', 'paintW_stone'), 11), (('concrete',), 12), (('metal', 'metalb', 'metalw', 'tin', 'paintR_metal'), 13), (('bitumen',), 14), (('path', 'pave'), 15),
           (('white', 'terra', 'sage', 'bluegray', 'teal', 'marble', 'trim', 'snowy', 'paintW_plain', 'paintR_plain'), 16), (('l1', 'l2', 'l3', 'gd', 'gb', 'shopl', 'paper'), 17)]
folder, target = sys.argv[1:3]
data = json.load(open(folder + '/models.json')); raw = open(folder + '/models.bin', 'rb').read(); ids = data['faces'] * 24; parts = ids + 2 * data['faces']
looks = []
for look in data['looks']:
    plain = look['name'].replace('_worn', '')
    kind = next((number for names, number in GROUNDS if plain in names), 0)
    kind = kind or ((9 if plain == 'tile' else 2 if re.search('shingle|slate', plain) else 1) if look['b'] else 3 if plain.startswith('clap') else 4 if re.search('walk|curb|slab', plain) else 0)
    looks.append([*look['c'], look['e'], look['r'], look['m'], look['n'], look['s'], kind, look['a'], float(plain == 'shopl'), float('_worn' in look['name'] and look['n'] > .3)])

def fewer(looks, used, most=255):
    """A face has one byte for its look, so the ones that are hardest to tell apart become one. Each look gets the number of the one it became."""
    all_ = np.array(looks); eye = np.concatenate([np.sqrt(all_[:, :3]) * 3, all_[:, 3:4], all_[:, 4:6], all_[:, 6:8] * .5], 1); same = all_[:, 8:] * 1000  # Only of the same kind.
    far = ((eye[:, None] - eye[None]) ** 2).sum(2) + ((same[:, None] - same[None]) ** 2).sum(2); np.fill_diagonal(far, np.inf); became = np.arange(len(all_)); left = len(all_); worst = 0
    weigh = np.sqrt(used + 1.)
    while left > most:
        cost = far * np.minimum(weigh[:, None], weigh[None]); a, b = np.unravel_index(np.argmin(cost), cost.shape); a, b = (a, b) if used[a] >= used[b] else (b, a)
        worst = max(worst, float(far[a, b]) ** .5); became[became == b] = a; used[a] += used[b]; weigh[a] = np.sqrt(used[a] + 1.); far[b] = far[:, b] = np.inf; left -= 1
    kept = sorted(set(became)); print(len(all_), 'looks became', len(kept), 'and the largest step was', round(worst, 3))
    return [looks[k] for k in kept], np.array([kept.index(k) for k in became], dtype=np.uint8)
numbers = np.frombuffer(raw[ids:parts], dtype='<u2'); looks, became = fewer(looks, np.bincount(numbers, minlength=len(looks)).astype(float)); numbers = became[numbers].tobytes()
head = [struct.pack('<B', len(looks))] + [struct.pack('<12f', *look) for look in looks]
names = sorted(data['models']); packed = []
for name in names:
    one = data['models'][name]; at, n = one['at'], one['n']
    packed.append(gzip.compress(raw[at * 24:(at + n) * 24] + numbers[at:at + n] + raw[parts + at:parts + at + n], 9, mtime=0))
def table(start):
    out = [struct.pack('<H', len(names))]
    for name, body in zip(names, packed):
        one = data['models'][name]
        out.append(struct.pack('<B', len(name)) + name.encode() + struct.pack('<III3f', start, len(body), one['n'], one['w'], one['d'], one['h']))
        out.append(struct.pack('<B', len(one['trees'])) + b''.join(struct.pack('<6f', *tree) for tree in one['trees']))
        out.append(struct.pack('<B', len(one['cars'])) + b''.join(struct.pack('<ffBB', *car) for car in one['cars']))
        out.append(b'\1' + struct.pack('<9f', *(part for color in one['own'] for part in color)) if one['own'] else b'\0')
        start += len(body)
    return b''.join(out)
head = b''.join(head); size = len(head) + len(table(0))
with open(target, 'wb') as f: f.write(head + table(size) + b''.join(packed))
print(len(names), 'models', sum(map(len, packed)) // 1024, 'KB')
