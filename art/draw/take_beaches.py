# Puts what draw/beaches.sh drew into the app, next to the pictures that are there. Everything else stays as it is.
# OURS=casino_ does the same for what draw/casinos.sh drew.
# Usage: take_beaches.py <drawn> [<folder with the shapes of these buildings>]. Without shapes the models for turning stay as they are.
import glob, json, os, shutil, subprocess, sys
here = os.path.dirname(os.path.abspath(__file__)); drawn, shapes = os.path.abspath(sys.argv[1]), len(sys.argv) > 2 and os.path.abspath(sys.argv[2]); root = os.path.abspath(here + '/../..'); art = root + '/app/Unity/Assets/Resources/Art'
OURS = tuple(os.environ.get('OURS', 'beach- beach_calm beach_cottage beach_shop palm-').split()); number = lambda v: ('%.1f' % v).removesuffix('.0')
folders = {}
for path in sorted(glob.glob(drawn + '/*/*')):
    folder, name = path.split(os.sep)[-2:]
    if name.endswith('.json') and folder[:-1] not in ('lights', 'snow') or folder.startswith('leaves') or not name.startswith(OURS): continue
    what = folder[:-1]; to = {'sand': 'city', 'city': 'city'}.get(what, what) + folder[-1] if folder not in ('photo', 'markphoto') else folder; to = 'city' if to == 'city0' else to
    if name.endswith('.json'): folders.setdefault(folder, {})[name[:-5]] = json.load(open(path)); continue
    os.makedirs(art + '/' + to, exist_ok=True); shutil.copy(path, '%s/%s/%s' % (art, to, name))
# Where the lights, the snow and the leaves lie, and where a name can stand on a roof.
target = root + '/src/Screens/CityLayers.cs'; text = open(target).read()
def block(name, rows):
    global text
    start = text.index('const string %s = @"' % name) + len('const string %s = @"' % name); end = text.index('";', start); old = [r for r in text[start:end].split('\n') if not r.split(' ')[0].split('/')[1].startswith(OURS)]
    text = text[:start] + '\n'.join(sorted(old + rows, key=lambda r: r.split(' ')[0])) + text[end:]
block('Places', [' '.join([f + '/' + n] + [number(v) for v in o['cut']]) for f, all in folders.items() for n, o in all.items() if o['cut']])
block('Roofs', [' '.join([f[-1] + '/' + n] + [number(v) for side in o['roof'] for v in side]) for f, names in folders.items() for n, o in names.items() if o['roof'] and o['roof'][0] and o['roof'][1]])
open(target, 'w').write(text)
subprocess.run([sys.executable, here + '/../coats_to_file.py', art, art + '/city-coats.bytes'], check=True)
if not shapes: sys.exit()
# The models: each begins with its name, so ours are taken out and put in again at the end.
old = open(art + '/city-shapes.bytes', 'rb').read(); kept = b''; at = 0
while at < len(old):
    start = at; name = old[at + 1:at + 1 + old[at]].decode(); at += 1 + old[at]; tops = old[at]; at += 1
    for _ in range(tops): walls = old[at + 15]; at += 16 + 10 * walls
    at += 4 * tops; at += 1 + 9 * old[at]
    if not name.startswith(OURS): kept += old[start:at]
subprocess.run([sys.executable, here + '/../shapes_to_file.py', shapes, art + '/city-shapes.bytes'], check=True)
ours = open(art + '/city-shapes.bytes', 'rb').read(); open(art + '/city-shapes.bytes', 'wb').write(kept + ours)
