"""Puts what export.py made into one file for the app, each building packed on its own so that the phone only opens those it needs.

Usage: python pack.py <folder with models.bin and models.json> <city-models.bytes>

All numbers little-endian. Looks: a byte with how many, then 12 floats each: color (linear), light, roughness, metal, spots, size of the
spots, kind (1 brick, 2 shingle, 3 clapboard, 4 slabs, 5 asphalt, 6 grass, 7 boards, 8 leaves, 9 clay tile, 10 limestone, 11 stone, 12 concrete, 13 ribbed metal, 14 flat roof, 15 small pavers, 16 plaster, 17 window), opacity, shop window, worn. Then two bytes with how many models, and for each: its
name (a byte with the length first), where it lies in the file, its packed length and its faces (4 bytes each), width, depth and height
(floats), its trees (a byte, then 6 floats each: x, y, z, width, height, angle) and its cars (a byte, then x and y as floats and a byte
each for the direction and the color). Then the packed models: 12 whole numbers of two bytes for each face (4 corners in centimeters),
then a byte for the look of each face.
"""
import gzip, json, re, struct, sys

GROUNDS = [(('asphalt', 'asphalt2', 'patch'), 5), (('grass', 'lawn', 'pasture', 'weed'), 6), (('deck', 'plank', 'wood', 'rail', 'barn', 'board'), 7), (('leaf', 'leaf2', 'hedge'), 8),
           (('lime',), 10), (('stone', 'ashlar', 'gray', 'fieldstone'), 11), (('concrete',), 12), (('metal', 'metalb', 'metalw', 'tin'), 13), (('bitumen',), 14), (('path', 'pave'), 15),
           (('white', 'terra', 'sage', 'bluegray', 'teal', 'marble', 'trim'), 16), (('l1', 'l2', 'l3', 'gd', 'gb', 'shopl'), 17)]
folder, target = sys.argv[1:3]
data = json.load(open(folder + '/models.json')); raw = open(folder + '/models.bin', 'rb').read(); ids = data['faces'] * 24
head = [struct.pack('<B', len(data['looks']))]
for look in data['looks']:
    plain = look['name'].replace('_worn', '')
    kind = (9 if plain == 'tile' else 2 if re.search('shingle|slate', plain) else 1) if look['b'] else 3 if plain.startswith('clap') else 4 if re.search('walk|curb|slab', plain) else 0
    kind = kind or next((number for names, number in GROUNDS if plain in names), 0)
    head.append(struct.pack('<12f', *look['c'], look['e'], look['r'], look['m'], look['n'], look['s'], kind, look['a'], plain == 'shopl', '_worn' in look['name'] and look['n'] > .3))
names = sorted(data['models']); packed = []
for name in names:
    one = data['models'][name]; at, n = one['at'], one['n']
    packed.append(gzip.compress(raw[at * 24:(at + n) * 24] + raw[ids + at:ids + at + n], 9, mtime=0))
def table(start):
    out = [struct.pack('<H', len(names))]
    for name, body in zip(names, packed):
        one = data['models'][name]
        out.append(struct.pack('<B', len(name)) + name.encode() + struct.pack('<III3f', start, len(body), one['n'], one['w'], one['d'], one['h']))
        out.append(struct.pack('<B', len(one['trees'])) + b''.join(struct.pack('<6f', *tree) for tree in one['trees']))
        out.append(struct.pack('<B', len(one['cars'])) + b''.join(struct.pack('<ffBB', *car) for car in one['cars']))
        start += len(body)
    return b''.join(out)
head = b''.join(head); size = len(head) + len(table(0))
with open(target, 'wb') as f: f.write(head + table(size) + b''.join(packed))
print(len(names), 'models', sum(map(len, packed)) // 1024, 'KB')
