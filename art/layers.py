# Writes src/Screens/CityLayers.cs: where the lights, the snow and the leaves lie on each picture of the city, where letters can stand
# on a roof, and how large the letters are. Usage: layers.py <folder with lights0 ... leaves3> <folder with the letters> <CityLayers.cs>
import glob, json, os, sys
drawn, letters, target = sys.argv[1:4]
number = lambda v: ('%.1f' % v).removesuffix('.0')
places, roofs = [], []
for folder in sorted(os.listdir(drawn)):
    for path in sorted(glob.glob(f'{drawn}/{folder}/*.json')):
        name, o = os.path.basename(path)[:-5], json.load(open(path))
        if o['cut']: places.append(' '.join([folder + '/' + name] + [number(v) for v in o['cut']]))
        if o['roof'] and all(o['roof']): roofs.append(' '.join([folder[-1] + '/' + name] + [number(v) for side in o['roof'] for v in side]))
sizes = [' '.join([k] + ['%g' % v for v in row]) for k, row in sorted(json.load(open(letters + '/letters.json')).items())]
def text(name, about, rows):
    return f'        /// <summary>{about}</summary>\n        internal const string {name} = @"' + '\n'.join(rows) + '";\n'
open(target, 'w').write('''namespace Tycoon.Screens
{
    /// <summary>Written by art/layers.py from what Blender drew. CityCoats reads it.</summary>
    internal static class CityLayers
    {
''' + text('Places', 'A picture, and from the lot\'s nearest left corner: left, top, width and height, in pixels of the usual size.', places) + '\n'
    + text('Roofs', 'A picture from one of its sides, and the front edges of its roof on the left and on the right: x, y, x, y and height, in meters.', roofs) + '\n'
    + text('Letters', 'A letter on the left (a) or the right (b), how far it goes along the edge, and its left, top, width and height, in heights of a letter.', sizes) + '    }\n}\n')
print(len(places), len(roofs), len(sizes))
