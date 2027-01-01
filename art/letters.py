# Gold letters for the name on a roof, seen like the buildings: along the edge on the viewer's left ("a") and on the right ("b").
# The game puts them next to each other. Usage: letters.py <folder>
import json, math, os, sys; sys.path.insert(0, '.')
from kit import *
ALL = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789&\'-.'
NAMES = {'&': 'and', "'": 'mark', '-': 'dash', '.': 'dot'}
PX = 44  # pixels for the height of a capital letter
FONT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../app/Unity/Assets/Resources/Fonts/Inter-SemiBold.ttf')
CAP = .727  # the height of a capital letter of this font, in its own size
LEG = .28  # the frame under the letters, in heights of a letter

def draw(folder, letter, side):
    reset(); MATS.clear(); light(sun=3.1, skys=.85)
    face = mat('face', '#ffc65a', .35, emit=.75); edge = mat('edge', '#8a5a1c', .4, metal=.6); bar = mat('bar', '#23272c', .5)
    c = bpy.data.curves.new('t', 'FONT'); c.body = letter; c.font = bpy.data.fonts.load(FONT); c.size = 1 / CAP; c.extrude = .09; c.fill_mode = 'BOTH'
    o = bpy.data.objects.new('t', c); bpy.context.scene.collection.objects.link(o); bpy.context.view_layer.update()
    me = bpy.data.meshes.new_from_object(o); bpy.data.objects.remove(o); me.materials.clear(); me.materials.append(face); me.materials.append(edge)
    for p in me.polygons: p.material_index = 0 if p.normal.z > .5 else 1
    xs = [v.co.x for v in me.vertices]; gap = .09; left = -min(xs) + gap; wide = max(xs) - min(xs) + 2 * gap
    from mathutils import Matrix
    turn = Matrix.Rotation(math.radians(90), 4, 'X')
    if side == 'b': turn = Matrix.Rotation(math.radians(90), 4, 'Z') @ turn
    o = bpy.data.objects.new('t', me); o.matrix_world = turn @ Matrix.Translation((left, LEG, 0)); bpy.context.scene.collection.objects.link(o)
    G = Geo()
    def post(a, b, z0, z1): G.box(bar, *((a, -.03, z0, b, .05, z1) if side == 'a' else (-.05, a, z0, .03, b, z1)))
    post(0, wide, LEG - .07, LEG); post(wide / 2 - .03, wide / 2 + .03, 0, LEG); G.build()
    e = math.radians(36); r = math.sqrt(2) / 2; high = 1 + LEG + .25
    x0, x1 = -.15, wide * r + .15
    top = high * math.cos(e) + (wide * r * math.sin(e) if side == 'b' else 0) + .1; low = (-wide * r * math.sin(e) if side == 'a' else 0) - .15
    rx, ry = math.ceil((x1 - x0) * PX), math.ceil((top - low) * PX); a, b = (x0 + x1) / 2, (top + low) / 2; right = V((r, r, 0)); up = V((-r * math.sin(e), r * math.sin(e), math.cos(e)))
    camera(tuple(right * a + up * b), 1, rx, ry, elev=36); bpy.context.scene.camera.data.ortho_scale = max(rx, ry) / PX
    name = side + '-' + NAMES.get(letter, letter.lower()); path = '%s/%s.png' % (folder, name); render(path, 48, film=True, exposure=.35)
    l, t, w, h = finish(path, False, PX)
    return name, [round(wide, 3)] + [round(v / PX, 3) for v in (l + x0 * PX, t - top * PX, w, h)]

if __name__ == '__main__':
    folder = os.path.abspath(sys.argv[1]); os.makedirs(folder, exist_ok=True)
    table = dict(draw(folder, letter, side) for side in 'ab' for letter in (sys.argv[2] if len(sys.argv) > 2 else ALL))
    json.dump(table, open(folder + '/letters.json', 'w'), indent=0)
