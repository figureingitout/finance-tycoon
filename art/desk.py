# The desk behind the trading screens, by day and by night. The app draws the monitors itself, in front of the stands.
# Usage: desk.py <out.jpg> <upright|sideways> <day|night> <pixels wide> <samples>
import bpy, sys, random, math
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view
out, wide, day, W, samples = sys.argv[1], sys.argv[2] == 'sideways', sys.argv[3] == 'day', int(sys.argv[4]), int(sys.argv[5])
H = round(W * (.62 if wide else 2.2) / 8) * 8 # The phone's picture format needs a multiple of 8.
bpy.ops.wm.read_factory_settings(use_empty=True)
S = bpy.context.scene
random.seed(4)
def mat(name, color, rough=.5, metal=0, emit=None, power=0, coat=0):
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = (*color, 1); b.inputs['Roughness'].default_value = rough; b.inputs['Metallic'].default_value = metal
    b.inputs['Coat Weight'].default_value = coat
    if emit: b.inputs['Emission Color'].default_value = (*emit, 1); b.inputs['Emission Strength'].default_value = power
    return m
def wood(name, a, c):
    m = mat(name, a, .38, coat=.25); t = m.node_tree; b = t.nodes['Principled BSDF']
    n = t.nodes.new('ShaderNodeTexNoise'); n.inputs['Scale'].default_value = 3; n.inputs['Detail'].default_value = 8
    p = t.nodes.new('ShaderNodeMapping'); p.inputs['Scale'].default_value = (.6, 9, 9); g = t.nodes.new('ShaderNodeTexCoord')
    r = t.nodes.new('ShaderNodeValToRGB'); r.color_ramp.elements[0].color = (*a, 1); r.color_ramp.elements[1].color = (*c, 1); r.color_ramp.elements[0].position = .35; r.color_ramp.elements[1].position = .7
    t.links.new(g.outputs['Object'], p.inputs['Vector']); t.links.new(p.outputs['Vector'], n.inputs['Vector']); t.links.new(n.outputs['Fac'], r.inputs['Fac']); t.links.new(r.outputs['Color'], b.inputs['Base Color'])
    return m
def box(x, y, z, sx, sy, sz, m, bevel=.004, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=(x, y, z), rotation=rot); o = bpy.context.object; o.scale = (sx, sy, sz)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bevel:
        d = o.modifiers.new('b', 'BEVEL'); d.width = bevel; d.segments = 3
    o.data.materials.append(m); return o
def cyl(x, y, z, r, h, m, bevel=.003, r2=None):
    bpy.ops.mesh.primitive_cone_add(vertices=64, radius1=r, radius2=r if r2 is None else r2, depth=h, location=(x, y, z)); o = bpy.context.object
    bpy.ops.object.shade_smooth_by_angle()
    if bevel:
        d = o.modifiers.new('b', 'BEVEL'); d.width = bevel; d.segments = 3; d.limit_method = 'ANGLE'
    o.data.materials.append(m); return o
black = mat('black', (.012, .013, .016), .35, .3); dark = mat('dark', (.03, .034, .045), .45); alu = mat('alu', (.45, .47, .5), .3, 1)
desk = wood('desk', (.10, .045, .02), (.23, .11, .05)); wall = mat('wall', (.035, .055, .10), .8); frame = mat('frame', (.02, .025, .035), .5)
# desk
box(0, .1, -.03, 3.4, 1.15, .05, desk, .008); box(0, -.3, -.6, 3.4, .1, 1.1, mat('front', (.012, .012, .018), .7), 0)
# stands: the app covers their poles with the monitors
if wide:
    for x in (0, -.86, .86): box(x, .47, .2, .06, .03, .44, alu); box(x, .43, .004, .28, .2, .012, alu)
else:
    box(0, .47, .45, .06, .03, .9, alu); box(0, .43, .004, .3, .2, .012, alu)
# keyboard
kx, ky = 0, -.16
box(kx, ky, .008, .44, .15, .014, dark, .006)
key = mat('key', (.05, .056, .075), .5); gold = mat('goldkey', (.9, .52, .1), .4, emit=(1, .55, .12), power=.5); blue = mat('bluekey', (.1, .3, .75), .4, emit=(.15, .4, 1), power=.5)
for r in range(5):
    for c in range(14):
        m = gold if (r, c) in ((2, 13), (3, 13)) else blue if (r, c) in ((2, 12), (3, 12)) else key
        if r == 4 and 4 <= c <= 8:
            if c == 6: box(kx, ky + .056 - r * .028, .02, .148, .023, .01, key, .003)
            continue
        box(kx - .195 + c * .03, ky + .056 - r * .028, .02, .025, .023, .01, m, .003)
bpy.ops.mesh.primitive_uv_sphere_add(segments=48, ring_count=24, radius=1, location=(.31, -.17, .004)); o = bpy.context.object; o.scale = (.031, .055, .026); bpy.ops.object.shade_smooth(); o.data.materials.append(dark)
# mug, notebook, pen, phone
mug = mat('mug', (.72, .74, .78), .3, coat=.6); cof = mat('coffee', (.03, .012, .005), .15)
mx, my = (-.33, -.12) if not wide else (-.42, -.1)
cyl(mx, my, .048, .04, .095, mug, .004); cyl(mx, my, .0945, .035, .004, cof, 0)
bpy.ops.mesh.primitive_torus_add(location=(mx - .045, my, .05), rotation=(1.5708, 0, 0), major_radius=.026, minor_radius=.006); o = bpy.context.object; bpy.ops.object.shade_smooth(); o.data.materials.append(mug)
nb = mat('nb', (.55, .36, .10), .6); paper = mat('paper', (.75, .74, .7), .8)
nx = .33 if not wide else .55
box(nx, .06, .008, .13, .18, .014, paper, .002, (0, 0, -.18)); box(nx, .06, .017, .134, .184, .004, nb, .002, (0, 0, -.18))
cyl(nx + .01, .05, .024, .004, .14, alu, 0).rotation_euler = (1.5708, 0, .5)
# wall and window
box(0, 1.6, -.4, 6, .08, 1.0, wall, 0)
for x in ([-1.0, 1.0] if not wide else [-1.6, 0, 1.6]): box(x, 1.55, 1.6, .05, .08, 3.4, frame, .004)
box(0, 1.5, .12, 6, .28, .05, frame, .006)
# plant
pot = mat('pot', (.5, .22, .1), .7); leaf = mat('leaf', (.03, .13, .05), .5)
px = -.44 if not wide else -1.32
cyl(px, .30, .05, .05, .1, pot, .003, .06)
for i in range(26):
    a = random.uniform(0, 6.28); l = random.uniform(.10, .2); t = random.uniform(.15, .75)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=8, radius=1, location=(px, .30, .1)); o = bpy.context.object
    d = Vector((math.cos(a) * math.sin(t), math.sin(a) * math.sin(t), math.cos(t))); o.location = Vector((px, .30, .1)) + d * l * .55; o.scale = (.012, .003, l * .55); o.rotation_euler = d.to_track_quat('Z', 'Y').to_euler(); bpy.ops.object.shade_smooth(); o.data.materials.append(leaf)
# city
bms = [mat('bld%d' % i, c, .7) for i, c in enumerate([(.30, .33, .38), (.42, .36, .30), (.22, .27, .34), (.50, .47, .43)])] if day else [mat('bld', (.03, .045, .085), .8)]
lit = [mat('w1', (.10, .16, .24), .1), mat('w2', (.16, .22, .30), .1), mat('w3', (.55, .68, .80), .1)] if day else [mat('w1', (0, 0, 0), emit=(1, .62, .28), power=5), mat('w2', (0, 0, 0), emit=(1, .8, .55), power=4), mat('w3', (0, 0, 0), emit=(.45, .65, 1), power=3)]
import bmesh
quads = {0: [], 1: [], 2: []}
for i in range(90):
    y = random.uniform(70, 190); w = random.uniform(4, 9); x = random.uniform(-.55, .55) * y * (1 if wide else .5); h = random.uniform(8, 30) * (y / 90) ** .5
    box(x, y, h / 2 - 11, w, w, h, random.choice(bms), 0)
    for fx in range(int(w / .7)):
        for fz in range(int(h / .9)):
            if random.random() < (.62 if day else .42): quads[random.choice((0, 0, 1, 2))].append((x - w / 2 + .35 + fx * .7, y - w / 2 - .02, fz * .9 + .5 - 11))
for k, qs in quads.items():
    me = bpy.data.meshes.new('q'); v = []; f = []
    for (x, y, z) in qs:
        n = len(v); v += [(x - .2, y, z - .28), (x + .2, y, z - .28), (x + .2, y, z + .28), (x - .2, y, z + .28)]; f.append((n, n + 1, n + 2, n + 3))
    me.from_pydata(v, [], f); o = bpy.data.objects.new('q', me); S.collection.objects.link(o); me.materials.append(lit[k])
# sky
wd = bpy.data.worlds.new('w'); S.world = wd; wd.use_nodes = True; t = wd.node_tree
g = t.nodes.new('ShaderNodeTexCoord'); sp = t.nodes.new('ShaderNodeSeparateXYZ'); r = t.nodes.new('ShaderNodeValToRGB')
e = r.color_ramp.elements
if day: e[0].position = 0; e[0].color = (.42, .58, .80, 1); e[1].position = .4; e[1].color = (.05, .16, .42, 1)
else: e[0].position = 0; e[0].color = (.85, .30, .10, 1); e[1].position = .45; e[1].color = (.012, .03, .10, 1); q = e.new(.12); q.color = (.20, .13, .22, 1); q = e.new(.25); q.color = (.035, .07, .20, 1)
t.links.new(g.outputs['Generated'], sp.inputs[0]); t.links.new(sp.outputs['Z'], r.inputs['Fac']); t.links.new(r.outputs['Color'], t.nodes['Background'].inputs['Color']); t.nodes['Background'].inputs['Strength'].default_value = .55 if day else .8
def area(x, y, z, sx, sy, p, col, look):
    l = bpy.data.lights.new('l', 'AREA'); l.shape = 'RECTANGLE'; l.size = sx; l.size_y = sy; l.energy = p; l.color = col; o = bpy.data.objects.new('l', l); S.collection.objects.link(o); o.location = (x, y, z); o.rotation_euler = (Vector(look) - Vector((x, y, z))).to_track_quat('-Z', 'Y').to_euler()
area(-.9, -.5, 1.5, .4, .4, 14, (1, .72, .42), (0, 0, 0)); area(1.2, -.9, 1.6, 1, 1, 7, (.5, .68, 1), (0, .1, .2)); area(0, .33, .25, .8, .4, 1.2, (.4, .6, 1), (0, -.3, 0))
if day:
    l = bpy.data.lights.new('sun', 'SUN'); l.energy = 2.2; l.color = (1, .93, .82); l.angle = .02; o = bpy.data.objects.new('sun', l); S.collection.objects.link(o); o.rotation_euler = (math.radians(50), 0, math.radians(-28))
cam = bpy.data.cameras.new('c'); co = bpy.data.objects.new('c', cam); S.collection.objects.link(co); S.camera = co
cam.sensor_fit = 'HORIZONTAL'
# It looks straight ahead and the picture is moved instead, so that whatever faces it keeps its right angles.
if wide: co.location = (0, -1.55, .50); cam.lens = 33.6; low = -.344
else: co.location = (0, -2.3, .66); cam.lens = 126.6; low = -1.291
co.rotation_euler = (math.pi / 2, 0, 0); cam.shift_y = low + H / W / 2
cam.dof.use_dof = True; cam.dof.focus_distance = (Vector((0, .3, .35)) - co.location).length; cam.dof.aperture_fstop = 2.2 if wide else 4
S.render.engine = 'CYCLES'; S.cycles.samples = samples; S.cycles.use_denoising = True; S.render.resolution_x = W; S.render.resolution_y = H; S.render.filepath = out + '.png'
S.view_settings.view_transform = 'AgX'; S.view_settings.look = 'AgX - Medium High Contrast'
bpy.context.view_layer.update()
print('MONITOR', [round(world_to_camera_view(S, co, Vector((0, .38, z))).y * H / W, 3) for z in (0, .065, .08)], 'widths above the bottom')
bpy.ops.render.render(write_still=True)
# The money and the time are written over the top, so it is darker there.
import numpy as np, os
im = bpy.data.images.load(out + '.png'); px = np.empty(W * H * 4, np.float32); im.pixels.foreach_get(px); px = px.reshape(H, W, 4)
up = np.arange(H) / W; low, high, dark = (.33, .43, .5) if wide else (1.35, 1.85, .5)
px[..., :3] *= (1 - (1 - dark) * np.clip((up - low) / (high - low), 0, 1))[:, None, None]
im.pixels.foreach_set(px.ravel()); im.update()
S.render.image_settings.file_format = 'JPEG'; S.render.image_settings.quality = 84; im.filepath_raw = out; im.file_format = 'JPEG'; im.save(quality=84); os.remove(out + '.png')
