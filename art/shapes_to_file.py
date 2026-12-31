# Puts the models that shapes.py found into one small file for the app. Usage: shapes_to_file.py <folder> <city-shapes.bytes>
import glob, json, os, struct, sys
folder, target = sys.argv[1:3]
short = lambda *v: struct.pack('<%dh' % len(v), *[max(-32767, min(32767, round(x * 100))) for x in v])
with open(target, 'wb') as out:
    count = most = 0
    for path in sorted(glob.glob(f'{folder}/*.shape')):
        o = json.load(open(path)); name = os.path.basename(path)[:-6]; tops = o['tops']; assert len(tops) < 256 and len(o['trees']) < 256, name
        out.write(bytes([len(name)]) + name.encode() + bytes([len(tops)]))
        for t in tops:
            out.write(short(*t['at'], *t['z']) + bytes([t['seen'], len(t['walls'])]))
            for side, a, b, fa, fb, seen in t['walls']: out.write(bytes([side, seen]) + short(a, b, fa, fb))
        for line in o['order']: out.write(bytes(line))
        out.write(bytes([len(o['trees'])]))
        for x, y, z, r, seen in o['trees']: out.write(short(x, y, z, r) + bytes([seen]))
        count += 1; most = max(most, sum(1 + len(t['walls']) for t in tops))
print(count, 'models, at most', most, 'pieces,', os.path.getsize(target), 'bytes')
