# The casinos: three to play in and four sizes to own. Everything is made from scratch.
# Usage: casinos.py <folder> <casino> ...   (WIDE, HIGH and SAMPLES from the environment)
import os
os.environ.setdefault('WIDE', '1120'); os.environ.setdefault('HIGH', '782')
import dealers
from dealers import *
from PIL import Image, ImageDraw, ImageFont
from fancy_more import palm, stars
fancy.THINGS.clear()
SUITS = '/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf'
RED = [1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36]
WHEEL = [0, 28, 9, 26, 30, 11, 7, 20, 32, 17, 5, 22, 34, 15, 3, 24, 36, 13, 1, 37, 27, 10, 25, 29, 12, 8, 19, 31, 18, 6, 21, 33, 16, 4, 23, 35, 14, 2]

def beads(points, m):
    """Many small balls, given as place and radius, in one piece. One at a time they would take minutes."""
    v, f = [], []; n, k = 12, 6
    for p, r in points:
        b = len(v); v += [(p[0] + r * math.sin(math.pi * j / k) * math.cos(2 * math.pi * i / n), p[1] + r * math.sin(math.pi * j / k) * math.sin(2 * math.pi * i / n), p[2] + r * math.cos(math.pi * j / k)) for j in range(k + 1) for i in range(n)]; f += [(b + j * n + i, b + (j + 1) * n + i, b + (j + 1) * n + (i + 1) % n, b + j * n + (i + 1) % n) for j in range(k) for i in range(n)]
    return mesh('beads', v, f, m)

def brick_(v, f, at, size, a):
    """One more small block for a list of corners and sides."""
    b, c, s = len(v), math.cos(a), math.sin(a); v += [(at[0] + x * c - y * s, at[1] + x * s + y * c, at[2] + z) for x in (-size[0] / 2, size[0] / 2) for y in (-size[1] / 2, size[1] / 2) for z in (-size[2] / 2, size[2] / 2)]; f += [tuple(b + i for i in q) for q in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3))]

def lit(name, im, power=1.5):
    """A picture that shines, such as a screen."""
    m = collect.picture(name, im, .3); t = m.node_tree; b = t.nodes['Principled BSDF']; k = next(q for q in t.nodes if q.type == 'TEX_IMAGE')
    t.links.new(k.outputs['Color'], b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value = power; return m

def flat(name, a, b, c, m): return collect.sheet(name, lambda u, w: tuple(V(a) + (V(b) - V(a)) * u + (V(c) - V(a)) * w), 1, 1, m, False)

def shape(id, at, size, m, turn=0, tilt=90, deep=.01):
    """Something flat with a thickness, from its outline: a card suit."""
    c = bpy.data.curves.new('suit', 'FONT'); c.body = id; c.size = size; c.extrude = deep; c.align_x = 'CENTER'; c.align_y = 'CENTER'; c.font = bpy.data.fonts.load(SUITS); c.materials.append(m)
    o = bpy.data.objects.new('suit', c); o.location = at; o.rotation_euler = (math.radians(tilt), 0, math.radians(turn)); bpy.context.scene.collection.objects.link(o); return o

def card_picture(rank, suit):
    im = Image.new('RGB', (360, 520), '#f6f2e8'); d = ImageDraw.Draw(im); ink = '#b3192b' if suit in '♥♦' else '#15181f'; F, S = ImageFont.truetype(FONT, 104), ImageFont.truetype(SUITS, 100); d.rounded_rectangle((6, 6, 354, 514), 26, outline='#cfc8b8', width=4)
    def corner(q): e = ImageDraw.Draw(q); e.text((66, 78), rank, ink, F, 'mm'); e.text((66, 172), suit, ink, S, 'mm')
    corner(im); im = im.rotate(180); corner(im); d = ImageDraw.Draw(im); d.text((205, 270), suit, ink, ImageFont.truetype(SUITS, 250), 'mm'); return im

def card(at, rank, suit, turn=0, size=.088):
    w, h = size * .69 / 2, size / 2; c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn)); P = lambda x, y, z=0: (at[0] + x * c - y * s, at[1] + x * s + y * c, at[2] + z)
    if rank: m = collect.picture('card' + rank + suit, card_picture(rank, suit), .35, .3)
    else:
        im = Image.new('RGB', (360, 520), '#f6f2e8'); d = ImageDraw.Draw(im); d.rounded_rectangle((22, 22, 338, 498), 18, fill='#1d3f73'); [d.line((x, 22, x + 476, 498), fill='#5d86c0', width=5) or d.line((x + 476, 22, x, 498), fill='#5d86c0', width=5) for x in range(-460, 340, 44)]; d.rectangle((0, 0, 21, 520), fill='#f6f2e8'); d.rectangle((339, 0, 360, 520), fill='#f6f2e8'); m = collect.picture('cardback', im, .35, .3)
    o = block((at[0], at[1], at[2]), (w * 2, h * 2, .0012), mat('cardedge', '#efe9dc', .5), math.radians(turn), 0); flat('card', P(-w, -h, .0011), P(w, -h, .0011), P(-w, h, .0011), m)

CHIPS = dict(red='#a3192c', green='#1c6a45', black='#17191e', blue='#20498a', violet='#5b2f86', gold='#c99a3c', white='#ddd6c6')
def chips(x, y, z, n, color, seed=1, r=.0195, h=.0033):
    R = random.Random(seed); m = mat('chip' + color, CHIPS[color], .4); w = mat('chipwhite', '#f1ead9', .4)
    v, f, vw, fw = [], [], [], []
    for k in range(n):
        dx, dy, a = R.uniform(-1, 1) * r * .04, R.uniform(-1, 1) * r * .04, R.uniform(0, 1); Z = z + h * (k + .5); b = len(v); v += [(x + dx + r * math.cos(math.pi * i / 24), y + dy + r * math.sin(math.pi * i / 24), Z + s * h * .47) for s in (-1, 1) for i in range(48)]; f += [(b + i, b + (i + 1) % 48, b + 48 + (i + 1) % 48, b + 48 + i) for i in range(48)] + [tuple(range(b + 48, b + 96))]
        for i in range(6): q = a + math.pi / 3 * i; brick_(vw, fw, (x + dx + math.cos(q) * r * .93, y + dy + math.sin(q) * r * .93, Z), (r * .17, r * .32, h * .97), q)
    mesh('chips', v, f, m, False); mesh('stripes', vw, fw, w, False)
    ring((x, y, z + h * n), r * .66, r * .02, w, 'Z', 48); shape('♦', (x, y, z + h * n + .0001), r * .9, w, 0, 0, .0001)

def felt_picture(color='#14573f', layout=True):
    """The cloth of a roulette table with its numbers."""
    im = Image.new('RGB', (1800, 760), color); d = ImageDraw.Draw(im); g = '#e9dcb4'; F = ImageFont.truetype(SERIF, 70); x0, y0, w, h = 190, 60, 118, 140
    for k in range(36):
        n = k + 1; c, r = k // 3, 2 - k % 3; a = (x0 + c * w, y0 + r * h, x0 + (c + 1) * w, y0 + (r + 1) * h); d.rectangle(a, outline=g, width=6); m = ((a[0] + a[2]) / 2, (a[1] + a[3]) / 2); d.ellipse((m[0] - 46, m[1] - 54, m[0] + 46, m[1] + 54), fill='#a3192c' if n in RED else '#14161b'); t = Image.new('L', (110, 110)); ImageDraw.Draw(t).text((55, 55), str(n), 255, F, 'mm'); im.paste(Image.new('RGB', (110, 110), '#f6efdc'), (int(m[0] - 55), int(m[1] - 55)), t)
    for k, n in enumerate(('00', '0')): a = (x0 - 120, y0 + k * h * 1.5, x0, y0 + (k + 1) * h * 1.5); d.rectangle(a, outline=g, width=6); d.text(((a[0] + a[2]) / 2, (a[1] + a[3]) / 2), n, '#f6efdc', F, 'mm')
    f = ImageFont.truetype(SERIF, 50)
    for k, n in enumerate(('1st 12', '2nd 12', '3rd 12')): a = (x0 + k * w * 4, y0 + 3 * h, x0 + (k + 1) * w * 4, y0 + 3 * h + 100); d.rectangle(a, outline=g, width=6); d.text(((a[0] + a[2]) / 2, (a[1] + a[3]) / 2), n, '#f6efdc', f, 'mm')
    for k, n in enumerate(('1-18', 'EVEN', '♦', '♦', 'ODD', '19-36')):
        a = (x0 + k * w * 2, y0 + 3 * h + 100, x0 + (k + 1) * w * 2, y0 + 3 * h + 200); d.rectangle(a, outline=g, width=6); m = ((a[0] + a[2]) / 2, (a[1] + a[3]) / 2)
        if n == '♦': d.polygon([(m[0] - 80, m[1]), (m[0], m[1] - 38), (m[0] + 80, m[1]), (m[0], m[1] + 38)], fill='#a3192c' if k == 2 else '#14161b')
        else: d.text(m, n, '#f6efdc', f, 'mm')
    return im

def wheel_(x, y, z, r, M, turn=.4):
    """A roulette wheel in its bowl."""
    dark = wood('wheelwood', '#3a1c0d', '#6d3a1a', .15); turned((x, y, z), [(0, 0), (r, 0), (r * 1.02, r * .10), (r, r * .26), (r * .95, r * .27), (r * .90, r * .22), (r * .74, r * .12), (r * .72, r * .10)], dark); ring((x, y, z + r * .262), r * .975, r * .014, M['gold'])
    n = 38; cs = {'r': mat('pocketred', '#a3192c', .35), 'b': mat('pocketblack', '#111318', .35), 'g': mat('pocketgreen', '#14704a', .35)}
    for i, k in enumerate(WHEEL):
        a0, a1 = turn + 2 * math.pi * i / n, turn + 2 * math.pi * (i + 1) / n; m = cs['g' if k in (0, 37) else 'r' if k in RED else 'b']; P = lambda a, q, h: (x + math.cos(a) * r * q, y + math.sin(a) * r * q, z + r * h); mesh('pocket', [P(a0, .46, .05), P(a1, .46, .05), P(a1, .58, .05), P(a0, .58, .05), P(a0, .73, .11), P(a1, .73, .11)], [(0, 3, 2, 1), (3, 4, 5, 2)], m, False); tube([V(P(a0, .46, .065)), V(P(a0, .59, .065))], r * .005, M['gold'])
        a = (a0 + a1) / 2; c = bpy.data.curves.new('n', 'FONT'); c.body = '00' if k == 37 else str(k); c.size = r * .085; c.align_x = c.align_y = 'CENTER'; c.font = bpy.data.fonts.load(FONT); c.materials.append(mat('numbers', '#f6efdc', .4)); o = bpy.data.objects.new('n', c); o.location = P(a, .655, .091); o.rotation_euler = (math.radians(20) * 0, 0, a - math.pi / 2); bpy.context.scene.collection.objects.link(o)
    ring((x, y, z + r * .06), r * .46, r * .012, M['gold']); ring((x, y, z + r * .055), r * .59, r * .010, M['gold']); turned((x, y, z), [(r * .46, r * .055), (r * .30, r * .12), (r * .10, r * .17), (0, r * .18)], dark); turned((x, y, z), [(0, r * .16), (r * .10, r * .17), (r * .05, r * .24), (r * .04, r * .36), (r * .07, r * .40), (r * .03, r * .46), (0, r * .47)], M['gold']); [(tube([V((x, y, z + r * .30)), V((x + math.cos(a) * r * .22, y + math.sin(a) * r * .22, z + r * .30))], r * .014, M['gold']), ball((x + math.cos(a) * r * .23, y + math.sin(a) * r * .23, z + r * .30), r * .03, M['gold'])) for a in (k * math.pi / 2 + .5 for k in range(4))]
    ball((x + math.cos(-1.35) * r * .53, y + math.sin(-1.35) * r * .53, z + r * .085), r * .032, mat('ivory', '#fbf7ec', .15))

GAMES = (('#c3203a', '#3b0512', 'PLUM FIRE', '7♦7'), ('#1f6fd0', '#071a3d', 'DEEP TIDE', '♠7♥'), ('#d99a1f', '#3f2404', 'GOLD RUSH IN', '♦♦7'), ('#7a35c2', '#1c0736', 'STAR GARDEN', '♥7♣'), ('#1a9a62', '#04291a', 'LUCKY FERN', '♣♣7'))
GAMES = tuple((a, b, {'GOLD RUSH IN': 'BRASS NEST'}.get(n, n), s) for a, b, n, s in GAMES)
def slot(x, y, turn, k, M):
    """A slot machine with a lit screen and its name above. It looks toward -y before it is turned."""
    before = set(bpy.data.objects); bright, deep, name, reels = GAMES[k % len(GAMES)]; body = mat('slotbody', '#16181e', .3, metal=.4); trim = M['gold'] if k % 2 else mat('slotchrome', '#c9ced6', .15, metal=1); glow_ = mat('slotglow%d' % (k % 5), bright, .4, emit=3.0)
    block((0, 0, .36), (.66, .58, .72), body, edge=.03); block((0, -.12, .80), (.68, .62, .10), body, edge=.03); block((0, -.40, .855), (.58, .10, .02), trim, edge=.006); block((0, .06, 1.35), (.66, .42, 1.05), body, edge=.04); [block((s * .335, -.155, 1.35), (.025, .03, 1.02), glow_, edge=.008) for s in (-1, 1)]; [cylinder((q, -.38, .872), .022, .02, mat('button%d' % i, c, .3, emit=2.2), 'Z', 0, 24) for i, (q, c) in enumerate(((-.2, '#ff4d3a'), (-.1, '#ffd24a'), (0, '#ffd24a'), (.2, '#5dff9a')))]
    im = Image.new('RGB', (600, 440), deep); d = ImageDraw.Draw(im); d.rectangle((8, 8, 591, 431), outline=bright, width=10); d.rectangle((24, 340, 575, 416), fill=bright); d.text((300, 378), 'CREDIT 2,480', '#ffffff', ImageFont.truetype(FONT, 46), 'mm')
    for i, c in enumerate(reels): d.rounded_rectangle((30 + 184 * i, 36, 200 + 184 * i, 318), 16, fill='#f7f3e6'); d.text((115 + 184 * i, 177), c, '#c3152c' if c in '7♥♦' else '#15181f', ImageFont.truetype(SUITS if c != '7' else SERIF, 200), 'mm'); [d.text((115 + 184 * i, y_), q, '#b9b29f', ImageFont.truetype(SUITS, 90), 'mm') for y_, q in ((60, '♠'), (296, '♥'))]
    flat('screen', (-.30, -.152, 1.08), (.30, -.152, 1.08), (-.30, -.152, 1.52), lit('slot%d' % (k % 5), im, 1.5))
    im = Image.new('RGB', (600, 250), bright); d = ImageDraw.Draw(im); d.rectangle((12, 12, 587, 237), outline='#ffe7a8', width=8); a, b = name.split(' '); f = ImageFont.truetype(SERIF, 88); d.text((300, 76), a, '#fff6dc', f, 'mm'); d.text((300, 172), b, '#fff6dc', f, 'mm'); flat('name', (-.30, -.152, 1.56), (.30, -.152, 1.56), (-.30, -.152, 1.84), lit('slotname%d' % (k % 5), im, 1.7))
    o = cylinder((0, .06, 1.90), .30, .34, body, 'Y', .02); cylinder((0, -.115, 1.90), .27, .01, glow_, 'Y'); ring((0, -.12, 1.90), .28, .018, trim, 'Y'); shape('7♦♠♥♣'[k % 5], (0, -.125, 2.0), .26, mat('topper', '#fff3cf', .4, emit=2.5))
    cylinder((0, -.95, .56), .20, .10, mat('stool', '#5a1420', .55), 'Z', .035); cylinder((0, -.95, .27), .03, .5, trim); cylinder((0, -.95, .02), .19, .03, trim, 'Z', .01)
    return grouped(set(bpy.data.objects) - before, (0, 0, math.radians(turn)), (x, y, 0))

def carpet(a, b, c, size=2.0):
    """A loud carpet: suns and petals, as in every casino."""
    N = 720; im = Image.new('RGB', (N, N), a); d = ImageDraw.Draw(im)
    for cx, cy in ((N / 2, N / 2), (0, 0), (N, 0), (0, N), (N, N)):
        for k in range(12): q = math.pi * k / 6; x, y = cx + math.cos(q) * 170, cy + math.sin(q) * 170; d.ellipse((x - 42, y - 42, x + 42, y + 42), fill=b)
        d.ellipse((cx - 150, cy - 150, cx + 150, cy + 150), fill=c); d.ellipse((cx - 108, cy - 108, cx + 108, cy + 108), fill=a); d.ellipse((cx - 62, cy - 62, cx + 62, cy + 62), fill=b)
    for cx, cy in ((N / 2, 0), (0, N / 2), (N, N / 2), (N / 2, N)): d.polygon([(cx - 80, cy), (cx, cy - 80), (cx + 80, cy), (cx, cy + 80)], fill=c); d.ellipse((cx - 30, cy - 30, cx + 30, cy + 30), fill=a)
    m = collect.picture('carpet' + a, im, .95); t = m.node_tree; k = next(q for q in t.nodes if q.type == 'TEX_IMAGE'); k.extension = 'REPEAT'; o = mesh('carpet', [(-30, -30, 0), (30, -30, 0), (30, 30, 0), (-30, 30, 0)], [(0, 1, 2, 3)], m, False); l = o.data.uv_layers.new(name='UVMap')
    for i, (u, w) in enumerate(((0, 0), (1, 0), (1, 1), (0, 1))): l.data[i].uv = (u * 60 / size, w * 60 / size)
    return o

def chair_(x, y, turn, m, frame):
    before = set(bpy.data.objects); block((0, 0, .46), (.50, .50, .12), m, edge=.05); block((0, .24, .78), (.50, .10, .56), m, edge=.05); [cylinder((s * .2, t * .2, .2), .018, .42, frame) for s in (-1, 1) for t in (-1, 1)]; return grouped(set(bpy.data.objects) - before, (0, 0, math.radians(turn)), (x, y, 0))

def half_table(x, y, turn, M, cloth='#14573f', cards=(), seats=5, size=1.0):
    """A blackjack table: straight where the dealer stands, round where the guests sit (-y)."""
    before = set(bpy.data.objects); R, z = 1.05, .92; n = 48; edge = [(R * math.cos(math.pi + math.pi * k / n), R * .86 * math.sin(math.pi + math.pi * k / n)) for k in range(n + 1)]; felt = mat('felt' + cloth, cloth, .95, noise=.06, nscale=8); lea = mat('armrest', '#2a1511', .45)
    mesh('felt', [(q[0], q[1], z) for q in edge] + [(q[0], q[1], z - .12) for q in edge], [tuple(range(n + 1)), *[(k, n + 1 + k, n + 2 + k, k + 1) for k in range(n)], (n, 2 * n + 1, n + 1, 0)], felt, False); tube([V((q[0] * 1.045, q[1] * 1.045, z + .012)) for q in edge], .055, lea); tube([V((q[0] * .90, q[1] * .90, z + .001)) for q in edge], .0035, M['gold']); cylinder((0, -.30, .46), .24, .9, M['wood'], 'Z', .02); cylinder((0, -.30, .03), .46, .06, M['wood'], 'Z', .02)
    c = bpy.data.curves.new('arc', 'FONT'); c.body = 'BLACKJACK PAYS 3 TO 2'; c.size = .062; c.align_x = 'CENTER'; c.font = bpy.data.fonts.load(SERIF); c.materials.append(M['gold']); o = bpy.data.objects.new('arc', c); o.location = (0, -.36, z + .002); bpy.context.scene.collection.objects.link(o)
    block((0, -.075, z + .02), (.92, .11, .04), M['dark'], edge=.008); [[cylinder((-.41 + .075 * i, -.105 + .0062 * j, z + .046), .0195, .0052, mat('chip' + q, CHIPS[q], .4), 'Y', 0, 32) for j in range(8)] for i, q in enumerate(('white', 'red', 'red', 'green', 'green', 'black', 'black', 'violet', 'violet', 'gold', 'gold', 'white'))]; block((.72, -.17, z + .06), (.13, .22, .12), M['dark'], .3, .02)
    for k in range(seats):
        a = math.pi + math.pi * (k + 1) / (seats + 1); px, py = math.cos(a), math.sin(a) * .86; ring((px * .78, py * .78, z + .001), .055, .0025, M['gold']); chips(px * .78, py * .78, z, (5, 9, 14, 7, 11)[k % 5], ('red', 'black', 'gold', 'violet', 'green')[k % 5], k)
        q = [('10', '♠'), ('A', '♥'), ('8', '♦'), ('8', '♣'), ('K', '♥'), ('6', '♠'), ('9', '♣'), ('2', '♦'), ('Q', '♦'), ('J', '♣')][2 * k % 10:][:2]; t = math.degrees(a) + 90; [card((px * .60 + .028 * i, py * .60 + .018 * i, z + .002 + .0016 * i), *r, t, .10) for i, r in enumerate(q)]; chair_(px * 1.42, py * 1.42, t + 180, M['seat'], M['gold'])
    card((-.05, -.235, z + .002), 'K', '♠', 0, .10); card((.04, -.235, z + .002), '', '', 0, .10); g = grouped(set(bpy.data.objects) - before, (0, 0, math.radians(turn)), (x, y, 0)); g.scale = (size,) * 3; return g

def magpie(at, s, m):
    """A bird of brass on a ball."""
    before = set(bpy.data.objects); o = loft('bird', [(-1.0, .10, .28, .40), (-.55, .24, .10, .56), (0, .30, .06, .76), (.35, .24, .30, .92), (.55, .20, .56, 1.06), (.74, .15, .70, 1.04), (.86, .06, .80, .94)], m, 48, 48, 2.2); loft('beak', [(.80, .06, .80, .93), (.95, .035, .80, .88), (1.12, .004, .81, .82)], m, 24, 16, 2); loft('tail', [(-2.0, .10, .30, .34), (-1.4, .14, .26, .34), (-.7, .12, .24, .42)], m, 24, 24, 3); [loft('wing', [(-1.15, .02, .34, .40), (-.5, .05, .22, .62), (.1, .06, .26, .74), (.35, .02, .50, .66)], m, 24, 24, 2.4).__setattr__('location', (0, q * .27, 0)) for q in (-1, 1)]; [tube([V((.05, q * .1, .1)), V((.1, q * .1, -.2))], .025, m) for q in (-1, 1)]; ball((.1, 0, -.62), .45, m)
    g = grouped(set(bpy.data.objects) - before, (0, 0, math.radians(200)), at); g.scale = (s,) * 3; return g

def room(W, y0, y1, H, wall_, top):
    block((0, y1, H / 2), (W, .2, H), wall_, edge=0); [block((s * W / 2, (y0 + y1) / 2, H / 2), (.2, y1 - y0, H), wall_, edge=0) for s in (-1, 1)]; block((0, (y0 + y1) / 2, H), (W, y1 - y0, .1), top, edge=0)

@thing
def brass_magpie():
    """Rows of slot machines, a roulette table in front, and a bird of brass over it all."""
    sky('#1a1420', '#1a1420', '#1a1420', .25); M = base(); M['seat'] = mat('seat', '#7a1b2a', .6); brass = mat('brass', '#d9a441', .18, metal=1); wal = mat('wallwine', '#4a1420', .75, noise=.1); carpet('#4a1020', '#d9912f', '#1c3f63', 1.6); room(15, -9, 13, 4.6, wal, mat('ceil', '#2a1a16', .7))
    for y in (-4, 0, 4, 8): block((0, y, 4.48), (15, .10, .06), M['lit'], edge=0); 
    for x in range(-7, 8, 2): [ball((x + .5, y, 4.42), .05, M['lit']) for y in (-6, -2, 2, 6, 10)]
    k = 0
    for i, y in enumerate((3.4, 6.2, 9.0)):
        for s in (-1, 1):
            for j in range(5): slot(s * (2.15 + .80 * j), y, -s * 6, k, M); k += 1
            k += 1
        block((-3.75, y + .45, 1.0), (4.0, .16, 2.0), M['dark'], edge=.02); block((3.75, y + .45, 1.0), (4.0, .16, 2.0), M['dark'], edge=.02)
    words('THE BRASS MAGPIE', (0, 12.85, 3.55), .78, mat('neon', '#ffb347', .4, emit=6), serif=True, deep=.04); magpie((0, 11.4, 2.05), .62, brass); cylinder((0, 11.4, .72), .55, 1.44, M['wood'], 'Z', .04); lamp('SPOT', (0, 8.4, 4.3), (0, 11.4, 2.1), 420, '#ffe0a8', 40)
    # The roulette table
    z = .92; block((.55, -1.6, z - .07), (3.3, 1.5, .14), M['wood'], edge=.05); block((.55, -1.6, .45), (2.6, .8, .8), M['wood'], edge=.05); flat('cloth', (-.62, -2.22, z + .003), (2.10, -2.22, z + .003), (-.62, -1.06, z + .003), collect.picture('roulette', felt_picture(), .95)); [tube([V(p), V(q)], .05, mat('armrest', '#2a1511', .45)) for p, q in (((-1.1, -2.36, z + .02), (2.2, -2.36, z + .02)), ((2.2, -2.36, z + .02), (2.2, -.86, z + .02)))]; block((-1.25, -1.6, z - .066), (.9, 1.49, .14), M['wood'], edge=.05)
    wheel_(-1.18, -1.62, z, .43, M); R = random.Random(4)
    for i, (x, y, n, c) in enumerate(((0.02, -1.95, 9, 'red'), (.38, -1.42, 6, 'blue'), (.73, -1.63, 14, 'black'), (1.10, -1.85, 4, 'green'), (1.28, -1.42, 11, 'gold'), (1.65, -1.63, 7, 'red'), (.55, -2.12, 12, 'violet'), (1.5, -2.12, 5, 'blue'), (1.92, -1.3, 18, 'green'), (1.98, -1.35, 13, 'black'), (1.92, -1.42, 16, 'red'))): chips(x, y, z + .004, n, c, i, .046, .0085)
    for x in (.0, .95, 1.9): cylinder((x, -2.95, .66), .20, .10, M['seat'], 'Z', .035); cylinder((x, -2.95, .33), .03, .62, M['gold']); cylinder((x, -2.95, .02), .2, .03, M['gold'])
    lamp('AREA', (.3, -1.6, 3.6), (.3, -1.6, .9), 420, '#ffe2b8', 2.6, 1.2); lamp('AREA', (0, 5, 4.3), (0, 5, 0), 420, '#ffcf98', 9, 9); lamp('AREA', (-3, -6, 3.6), (0, 0, 1), 160, '#ffd9b0', 3, 2); camera_at((-1.5, -5.5, 2.5), (.15, 1.4, 1.22), 34, focus=(-.6, -1.6, .95), stop=5.6); bloom(.35)

@thing
def marigold_court():
    """A quiet room of marble and gold for higher bets."""
    sky('#251c14', '#251c14', '#251c14', .3); M = base(); M['seat'] = mat('seat', '#c77a1c', .6); M['wood'] = wood('tablewood', '#2f170b', '#6a3a1c', .2); marble = mat('marblef', '#d8ccb6', .08, noise=.10, nscale=.5); mesh('floor', [(-20, -20, 0), (20, -20, 0), (20, 20, 0), (-20, 20, 0)], [(0, 1, 2, 3)], marble, False); cream = mat('cream', '#e8dcc2', .7, noise=.04); room(13, -9, 9, 5.4, cream, mat('ceilcream', '#efe6d2', .8)); drape = mat('drape', '#d58a1e', .85, noise=.1); green = M['green']
    cylinder((0, 1.2, .006), 4.1, .012, mat('rug', '#7c1f22', .95, noise=.1, nscale=3), 'Z'); ring((0, 1.2, .012), 3.8, .035, mat('ruggold', '#c9973c', .9), 'Z', squash=.1)
    for x in (-4.4, -1.55, 1.55, 4.4): # Columns before the wall
        turned((x, 7.6, 0), [(0, 0), (.42, 0), (.42, .18), (.34, .24), (.30, .34), (.26, 4.4), (.32, 4.5), (.44, 4.72), (.44, 4.9), (0, 4.9)], mat('column', '#c9a36a', .15, noise=.25, nscale=1.5)); ring((x, 7.6, .28), .33, .04, M['gold']); ring((x, 7.6, 4.46), .30, .035, M['gold'])
    block((0, 7.6, 5.1), (13, .9, .5), cream, edge=.04); block((0, 7.12, 4.92), (13, .06, .07), M['gold'], edge=0)
    for x in (-3.0, 3.0): # Curtains
        v, f = [], []; n = 60
        for i in range(n + 1): u = i / n; X = x - 1.15 + 2.3 * u; Y = 8.7 + .08 * math.sin(u * 60); v += [(X, Y, 0), (X, Y, 4.9)]
        [f.append((2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1)) for i in range(n)]; mesh('drape', v, f, drape)
    block((0, 8.75, 2.45), (2.3, .1, 4.9), mat('panelgold', '#6e4a1c', .4, noise=.1), edge=0); shape('✿', (0, 8.62, 3.35), 1.9, M['gold'], 0, 90, .03); [words(t, (0, 8.64, z), .36, mat('signsoft', '#ffdf9e', .4, emit=1.6), serif=True, deep=.02) for t, z in (('MARIGOLD', 2.42), ('COURT', 1.98))]
    half_table(0, 1.6, 0, M, '#5b1f24', seats=5, size=1.15); half_table(-4.4, 4.7, 32, M, '#5b1f24', seats=3); half_table(4.4, 4.7, -32, M, '#5b1f24', seats=3)
    # The chandelier
    z = 3.75; cylinder((0, 1.2, 4.6), .02, 1.7, M['gold']); crystal = mat('crystal', '#ffffff', .02, alpha=.35, spec=1)
    for r, h, n in ((1.05, 0, 20), (.70, .32, 14), (.35, .60, 8)):
        ring((0, 1.2, z + h), r, .022, M['gold'])
        for i in range(n): a = 2 * math.pi * i / n; x, y = math.cos(a) * r, 1.2 + math.sin(a) * r; cylinder((x, y, z + h + .07), .014, .12, M['white'], 'Z', 0, 16); ball((x, y, z + h + .17), .032, mat('flame', '#ffd9a0', .4, emit=14)); beads([((x, y, z + h - .07 - .07 * j), .022 - .004 * j) for j in range(3)], crystal)
    for s in (-1, 1): turned((s * 5.3, 1.6, 0), [(0, 0), (.30, 0), (.42, .5), (.36, .8), (0, .8)], M['gold']); [ball((s * 5.3 + .3 * math.cos(a), 1.6 + .3 * math.sin(a), 1.0 + .15 * math.sin(3 * a)), .20, green) for a in range(7)]; R = random.Random(s); beads([((s * 5.3 + R.gauss(0, .24), 1.6 + R.gauss(0, .24), 1.18 + R.uniform(-.05, .16)), .075) for _ in range(34)], mat('marigold', '#f08a12', .7))
    lamp('AREA', (0, 1.0, 3.4), (0, 1, 0), 130, '#ffdba8', 2, 2); lamp('AREA', (0, 5, 5.0), (0, 7, 2), 260, '#ffdcae', 9, 2); lamp('AREA', (-2, -6, 4), (0, 1, 1), 230, '#fff0de', 5, 3); camera_at((.55, -4.9, 2.35), (0, 2.6, 1.72), 32, focus=(0, .8, 1), stop=5.6); bloom(.3)

@thing
def midnight_orchard():
    """One table high above the city, between small trees full of lights."""
    dusk('#3a4a86', '#1a2a5c', '#070d22', .75, away=300, view=(-.1, 1)); [setattr(o.location, 'z', o.location.z - 60) for o in bpy.data.objects if o.type == 'MESH']; M = base(); M['seat'] = mat('seat', '#1c2a56', .45); M['wood'] = wood('tablewood', '#120c0a', '#3a2214', .15); mesh('floor', [(-9, -9, 0), (9, -9, 0), (9, 7, 0), (-9, 7, 0)], [(0, 1, 2, 3)], mat('floordark', '#1a2036', .07, noise=.05), False); stars(500, 5, 1.0, 3)
    block((0, -1, 4.2), (18, 16, .1), mat('ceildark', '#0c101c', .6), edge=0); pane((-8, 6.6), (8, 6.6), 0, 4.2, M['glass'], 6, M['gold'], t=.05); [block((s * 7.4, -1, 2.1), (.1, 16, 4.2), mat('sidewall', '#101a34', .5), edge=0) for s in (-1, 1)]
    cylinder((0, 1.0, .006), 3.0, .012, mat('rugnight', '#26357a', .95, noise=.1, nscale=3), 'Z'); ring((0, 1.0, .010), 2.8, .03, M['gold'], squash=.1); half_table(0, 1.2, 0, M, '#2c3f96', seats=3, size=1.25)
    bark = mat('barkdark', '#3a2a22', .9, noise=.3); leaf = mat('nightleaf', '#2f7a6c', .6, noise=.3, nscale=4); plum = mat('goldplum', '#ffcf7a', .3, emit=5)
    def tree_(x, y, h, seed):
        R = random.Random(seed); turned((x, y, 0), [(0, 0), (.30, 0), (.40, .45), (.36, .5), (0, .5)], M['gold']); tips = []
        def grow(p, d, L, r, n):
            q = p + d * L; tube([p, (p + q) / 2 + V((R.gauss(0, .02), R.gauss(0, .02), 0)), q], r, bark)
            if n == 0: tips.append(q); return
            for _ in range(3): e = (d + V((R.gauss(0, .55), R.gauss(0, .55), R.uniform(-.1, .35)))).normalized(); grow(q, e, L * .72, r * .62, n - 1)
        grow(V((x, y, .45)), V((0, 0, 1)), h * .34, .05, 3); v, f = [], []
        for t in tips:
            for _ in range(34):
                p = t + V((R.gauss(0, .17), R.gauss(0, .17), R.gauss(0, .13))); u = V((R.gauss(0, 1), R.gauss(0, 1), R.gauss(0, .6))).normalized() * .055; w = u.orthogonal().normalized() * .026; k = len(v); v += [p - u, p + w, p + u, p - w]; f.append((k, k + 1, k + 2, k + 3))
            if R.random() < .75: beads([(t + V((0, 0, -.12)), .034)], plum)
        mesh('leaves', v, f, leaf, False)
    for i, (x, y, h) in enumerate(((-3.3, 3.2, 2.9), (3.3, 3.3, 3.0), (-5.2, 1.0, 2.7), (5.3, 1.2, 2.7), (-1.7, 5.4, 2.4), (1.8, 5.5, 2.4))): tree_(x, y, h, i + 2)
    cylinder((0, .75, 3.6), .012, 1.2, M['gold']); turned((0, .75, 2.75), [(.52, 0), (.44, .14), (.12, .26), (0, .28)], M['gold']); cylinder((0, .75, 2.78), .40, .02, mat('lampdisc', '#ffe3b4', .4, emit=9)); lamp('SPOT', (0, .75, 2.7), (0, .7, .9), 900, '#ffe0b0', 125)
    words('THE MIDNIGHT ORCHARD', (0, 6.45, 3.72), .34, mat('signsoft', '#ffdf9e', .4, emit=5), serif=True, deep=.01); lamp('AREA', (0, -6, 3.9), (0, 1, .8), 330, '#b4c4ff', 6, 2); [lamp('AREA', (s * 3.6, 1.6, 4.0), (s * 3.6, 3.2, 1.6), 260, '#ffdcae', 2.4, 2) for s in (-1, 1)]; camera_at((1.5, -4.3, 2.95), (0, 1.9, 1.45), 31, focus=(0, .6, 1), stop=5.6); bloom(.35)

def neighbors(sides, y=5, M=None):
    for s, x, w, h, c in sides:
        q = mat('next%d' % s, c, .85, noise=.12, nscale=.5); block((x, y, h / 2), (w, 10, h), q, edge=.03); [block((x - w / 2 + 1.6 + 2.4 * i, y - 5.02, 1.9 + 3.1 * j), (1.3, .08, 1.7), mat('nextlit', '#ffcf94', .6, emit=.7) if (i * 3 + j * 5) % 4 else M['frame'], edge=0) for i in range(int(w / 2.4)) for j in range(int(h / 3.1))]

@thing
def card_room():
    """A small brick house with a red door, four lit suits and no windows."""
    dusk(away=420, view=(-.5, 1)); M = base(); brick = mat('brick', '#6d3b30', .85, noise=.25, nscale=.5, brick=True); W, D, H = 13, 9, 5.8; red = mat('neonred', '#ff3b46', .4, emit=5); white = mat('neonwhite', '#ffe9c8', .4, emit=4); gold = mat('neongold', '#ffb347', .4, emit=5)
    wall((-W / 2, 0), (W / 2, 0), 0, H, brick, [(5.0, 8.0, .1, 3.0)]); wall((W / 2 + .012, 0), (W / 2 + .012, D), 0, H, brick); wall((W / 2, D), (-W / 2, D), 0, H, brick); block((0, D / 2, H - .4), (W - .5, D - .5, .2), M['dark'], edge=0); [block((s * (W / 2 - .18), .18, H / 2), (.5, .55, H), M['stone'], edge=.03) for s in (-1, 1)]; block((0, 0, H + .12), (W + .5, .7, .28), M['stone'], edge=.03); block((W / 2, D / 2, H + .12), (.7, D + .4, .28), M['stone'], edge=.03)
    for s in (-1, 1): block((s * .74, .12, 1.5), (1.44, .10, 2.8), mat('door', '#7a1420', .3), edge=.02); [block((s * .74, .06, z), (1.05, .03, h), mat('doorline', '#8f1c2a', .3), edge=.01) for z, h in ((.85, 1.0), (2.1, 1.2))]; ring((s * .22, -.02, 1.45), .13, .02, M['gold'], 'Y'); cylinder((s * 2.2, -.34, 2.55), .10, .5, white, 'Z', .02); cylinder((s * 2.2, -.2, 2.25), .05, .35, M['gold'], 'Y'); turned((s * 2.6, -1.0, .14), [(0, 0), (.32, 0), (.4, .7), (0, .7)], M['frame']); [o for k in range(7) for o in [ball((s * 2.6 + .24 * math.cos(k * .9), -1.0 + .24 * math.sin(k * .9), 1.05 + .12 * (k % 2)), .24, M['green'])]]
    block((0, -.95, 3.25), (4.0, 1.9, .16), M['frame'], edge=.03); [ball((-1.85 + .285 * i, -1.86, 3.13), .045, white) for i in range(14)]; block((0, -.9, 3.16), (3.6, 1.6, .02), mat('canopylit', '#ffdcae', .5, emit=2.5), edge=0)
    block((0, -.1, 4.42), (8.6, .14, 1.25), M['frame'], edge=.04); words('CARD ROOM', (0, -.20, 4.42), .95, gold, serif=True, deep=.03)
    for x, z, c, m in ((-4.75, 2.6, '♠', white), (-3.55, 2.6, '♥', red), (3.55, 2.6, '♦', red), (4.75, 2.6, '♣', white)): cylinder((x, -.06, 2.42), .56, .08, M['frame'], 'Y', .01); ring((x, -.12, 2.42), .54, .025, m, 'Y'); shape(c, (x, -.13, 2.55), 1.05, m)
    block((0, -4.2, .07), (60, 8.2, .14), M['pave'], edge=.03); [block((x, -4.2, .145), (.02, 8.2, .01), M['frame'], edge=0) for x in range(-20, 21, 2)]; block((0, -2.4, .15), (2.4, 4.6, .02), mat('carpet', '#7a1622', .95), edge=0)
    for s in (-1, 1): [(cylinder((s * 1.35, y, .62), .035, .95, M['gold']), ball((s * 1.35, y, 1.12), .06, M['gold']), cylinder((s * 1.35, y, .16), .15, .04, M['gold'])) for y in (-1.6, -3.0, -4.4)]; [tube([V((s * 1.35, y - 1.4 * t, 1.02 - .22 * math.sin(math.pi * t))) for t in (i / 12 for i in range(13))], .03, mat('rope', '#8f1c2a', .8)) for y in (-1.6, -3.0)]
    neighbors(((-1, -14.2, 14, 9.6, '#6d6a66'), (1, 17.6, 16, 12.5, '#4c5562')), 5, M); put(motorcycles, 'cruisebike', (6.3, -2.4, .14), -50)
    lamp('AREA', (10.0, 3, 6), (7, 5, 3), 240, '#b9c8ff', 4, 4); lamp('AREA', (4, -12, 5), (0, -1, 1.6), 620, '#ffe2c4', 6, 3); camera_at((5.4, -14.6, 1.9), (.35, 0, 2.95), 38, focus=(0, -1, 2), stop=8); bloom(.35)

def bulbs(points, r, m): beads([(p, r) for p in points], m)

def windows(o, u, n, width, z0, floors, high, M, seed, part=.6, gap=2.6, off=.06):
    """Rows of hotel windows on a flat front, as one mesh for each color."""
    R = random.Random(seed); sets = {}; o, u, n = V(o), V(u), V(n)
    for j in range(floors):
        for i in range(int(width / gap)):
            c = R.choice(('#ffbf73', '#ffd7a0', '#ffe9cc')) if R.random() < part else '#20304a'; v, f = sets.setdefault(c, ([], [])); a = o + u * (i * gap + gap * .14) + n * off + V((0, 0, z0 + j * high + high * .2)); k = len(v); v += [a, a + u * gap * .72, a + u * gap * .72 + V((0, 0, high * .62)), a + V((0, 0, high * .62))]; f.append((k, k + 1, k + 2, k + 3))
    for c, (v, f) in sets.items(): mesh('windows', v, f, mat('hotel' + c, c, .1 if c == '#20304a' else .5, emit=0 if c == '#20304a' else 1.5), False)

@thing
def casino():
    """A casino on a boulevard: a wide lit entrance and a hotel tower."""
    dusk(away=560, view=(-.5, 1)); M = base(); stone = mat('sandstone', '#cbb692', .7, noise=.08, nscale=.5); dark = mat('towerdark', '#2a3040', .3, metal=.3); gold = mat('neongold', '#ffb347', .4, emit=5); red = mat('neonred', '#ff3b52', .4, emit=5); warm = mat('warmfront', '#ffc584', .6, emit=2.0); bulb = mat('bulb', '#ffe6b0', .4, emit=9)
    W = 56; block((0, 12, 5), (W, 24, 10), stone, edge=.1); block((0, 12, 10.3), (W + 1, 25, .6), M['white'], edge=.1); block((0, -.12, 9.1), (W, .2, .16), gold, edge=0); block((W / 2 + .12, 12, 9.1), (.2, 24, .16), gold, edge=0)
    for x in list(range(-26, -11, 4)) + list(range(13, 28, 4)): block((x, -.1, 4.2), (2.7, .16, 6.0), warm, edge=0); [block((x + q, -.25, 4.2), (.10, .16, 6.2), M['gold'], edge=0) for q in (-1.4, 0, 1.4)]; block((x, -.25, 7.3), (3.0, .2, .2), M['gold'], edge=0); turned((x + 2, -.45, 0), [(0, 0), (.5, 0), (.42, .5), (.38, 8.3), (.55, 8.7), (0, 8.7)], stone)
    for y in range(2, 24, 4): block((W / 2 + .1, y, 4.2), (.16, 2.7, 6.0), warm, edge=0)
    # The entrance
    block((0, -3.5, 5.6), (20, 9, 1.0), M['frame'], edge=.1); block((0, -3.5, 5.06), (19.4, 8.4, .06), warm, edge=0); [cylinder((x, y, 2.6), .34, 5.2, M['gold'], 'Z', .02) for x in (-9, -3.4, 3.4, 9) for y in (-7.2,)]; bulbs([(-9.9 + .6 * i, -8.05, z) for i in range(34) for z in (5.2, 6.0)], .10, bulb); bulbs([(10.05, -8 + .6 * i, z) for i in range(14) for z in (5.2, 6.0)], .10, bulb); block((0, -.05, 2.6), (18, .2, 4.8), mat('hall', '#ffd8a4', .6, emit=2.6), edge=0); [block((x, -.2, 2.6), (.12, .2, 4.8), M['gold'], edge=0) for x in range(-9, 10, 2)]
    ys = -6.6; [block((x, ys + .6, 9.4), (.35, .35, 7), M['frame'], edge=0) for x in (-7.5, 7.5)]; block((0, ys, 10.2), (17, .6, 5.2), mat('signback', '#4a0f1e', .4), edge=.15); words('CASINO', (0, ys - .36, 10.2), 3.4, gold, deep=.08); bulbs([(-8.2 + .656 * i, ys - .36, z) for i in range(26) for z in (7.95, 12.45)], .11, bulb); bulbs([(x, ys - .36, 7.95 + .643 * i) for i in range(8) for x in (-8.2, 8.2)], .11, bulb)
    for k, (x, c, m) in enumerate(((-5.1, '♠', bulb), (-1.7, '♥', red), (1.7, '♦', red), (5.1, '♣', bulb))): shape(c, (x, ys - .1, 14.4), 3.1, m, 0, 90, .12)
    # The hotel
    x0, x1, y0, y1, H = -3, 26, 9, 21, 74; block(((x0 + x1) / 2, (y0 + y1) / 2, H / 2), (x1 - x0, y1 - y0, H), dark, edge=.1); windows((x0, y0, 0), (1, 0, 0), (0, -1, 0), x1 - x0, 12, 18, 3.3, M, 3); windows((x1, y0, 0), (0, 1, 0), (1, 0, 0), y1 - y0, 12, 18, 3.3, M, 4); [block((x, y0 - .15, 41), (.35, .3, 62), gold, edge=0) for x in (x0 + .1, x1 - .1)]; block((x1 + .15, y1 - .1, 41), (.3, .35, 62), gold, edge=0); block(((x0 + x1) / 2, (y0 + y1) / 2, H + .6), (x1 - x0 + 1.2, y1 - y0 + 1.2, 1.2), M['white'], edge=.1); block(((x0 + x1) / 2, y0 - .7, H + .3), (x1 - x0 + 1.4, .1, .4), gold, edge=0)
    bark = mat('bark', '#6b5138', .9); leaf = mat('leaf', '#2c6a35', .8, noise=.3, nscale=.4); [palm(x, -11 + (i % 2) * .8, 0, 8.5 + (i * 7 % 3), .5, bark, leaf, i) for i, x in enumerate((-29, -23, -17, -12.5, 13, 18.5, 24, 30))]; [lamp('SPOT', (x, -13, .4), (x, -11, 8), 700, '#ffd9a0', 60) for x in (-23, -12.5, 13, 24)]
    block((0, -6, .05), (90, 14, .1), M['pave'], edge=0); put(fancy, 'supercar', (4.6, -11.4, .1), -30); put(fancy_more, 'convertible', (-3.8, -10.6, .1), -26); put(fancy, 'sedan', (12.5, -15.2, 0), -14)
    lamp('AREA', (14, -46, 16), (0, 0, 6), 14000, '#ffe2c4', 14, 8); lamp('AREA', (60, 0, 40), (20, 14, 40), 16000, '#b9c8ff', 20, 30); camera_at((25, -60, 4.0), (5.4, 4, 29), 27, focus=(0, -6, 6), stop=11); bloom(.35)

@thing
def casino_resort():
    """Three curved towers behind a lake with fountains."""
    sky('#f3a878', '#7384b8', '#1c305c', 1.0); M = base(); L = 340; water = mat('lake', '#0b2f48', .05, noise=.05, spec=.8); w = water.node_tree; mesh('water', [(-900, -700, 0), (900, -700, 0), (900, 60, 0), (-900, 60, 0)], [(0, 1, 2, 3)], mat('wetlake', '#0a2b42', .07, noise=.2, nscale=.35, bump=.05, spec=.8), False)
    before = set(bpy.data.objects); moments.skyline(None, random.Random(5), 0, 260, 620, 150, 0, True, (22, 90)); [setattr(o, 'location', (0, 420, 0)) for o in set(bpy.data.objects) - before]; mesh('land', [(-900, 52, 1.2), (900, 52, 1.2), (900, 900, 1.2), (-900, 900, 1.2)], [(0, 1, 2, 3)], mat('landdark', '#2b2f36', .9), False); block((0, 50, .6), (1800, 6, 1.6), M['stone'], edge=.2)
    glass = mat('bronzeglass', '#4a3524', .12, metal=.7); cream = mat('creamband', '#e8dcc2', .6); gold = mat('neongold', '#ffc069', .4, emit=4)
    def curved(cx, cy, r, a0, a1, H, deep, seed, floors):
        n = 64; R = random.Random(seed); P = lambda a, q: (cx + q * math.cos(a), cy + q * math.sin(a)); v, f = [], []
        for i in range(n + 1): a = a0 + (a1 - a0) * i / n; p, q = P(a, r), P(a, r - deep); top = H; v += [(*p, 1), (*p, top), (*q, top), (*q, 1)]
        for i in range(n): k = 4 * i; f += [(k, k + 4, k + 5, k + 1), (k + 1, k + 5, k + 6, k + 2), (k + 2, k + 6, k + 7, k + 3)]
        f += [(0, 1, 2, 3), (4 * n, 4 * n + 3, 4 * n + 2, 4 * n + 1)]; mesh('tower', v, f, glass, False); high = (H - 20) / floors
        for j in range(floors + 1): pts = [V((*P(a0 + (a1 - a0) * i / n, r + .25), 14 + j * high)) for i in range(n + 1)]; tube(pts, .32, cream)
        sets = {}
        for j in range(floors):
            for i in range(n):
                if R.random() < .34: continue
                c = R.choice(('#ffbf73', '#ffd7a0', '#ffe9cc')); a, b = (a0 + (a1 - a0) * (i + q) / n for q in (.10, .90)); z = 14 + j * high + .9; v, f = sets.setdefault(c, ([], [])); k = len(v); v += [(*P(a, r + .12), z), (*P(b, r + .12), z), (*P(b, r + .12), z + high - 1.8), (*P(a, r + .12), z + high - 1.8)]; f.append((k, k + 1, k + 2, k + 3))
        for c, (v, f) in sets.items(): mesh('windows', v, f, mat('hotel' + c, c, .5, emit=.8), False)
        for h, m in ((H + .8, gold), (12.5, gold)): tube([V((*P(a0 + (a1 - a0) * i / n, r + .4), h)) for i in range(n + 1)], .55, m)
    up = lambda d: math.radians(d); curved(0, 330, 250, up(-112), up(-68), 142, 20, 1, 22); curved(-150, 330, 210, up(-116), up(-78), 104, 18, 2, 16); curved(150, 330, 210, up(-102), up(-64), 104, 18, 3, 16)
    words('GRAND CASINO RESORT', (0, 79, 147), 9.5, mat('signgold', '#ffd48a', .4, emit=5), serif=True, deep=.5)
    # The casino itself in front of the towers, with a dome
    block((0, 72, 7), (170, 26, 12), cream, edge=.3); block((0, 58.8, 6.4), (164, .4, 7.5), mat('warmfront', '#ffc584', .6, emit=2.0), edge=0); [turned((x, 57.2, 1.2), [(0, 0), (1.0, 0), (.8, .8), (.72, 9.6), (1.05, 10.4), (0, 10.4)], cream) for x in range(-80, 81, 8)]; block((0, 57.6, 12.6), (172, 4.6, 2.0), cream, edge=.3); block((0, 55.2, 12.0), (172, .2, .5), gold, edge=0); o = ball((0, 66, 14), 15, mat('domegold', '#c99a4a', .22, metal=1)); o.scale = (1, .8, .85); cylinder((0, 66, 14.2), 15.6, 2.4, cream, 'Z', .2); cylinder((0, 66, 28), .5, 6, M['gold']); ball((0, 66, 31), 1.0, gold)
    bark = mat('bark', '#6b5138', .9); leaf = mat('leaf', '#2c6a35', .8, noise=.3, nscale=.4); [palm(x + (i % 2) * 2, 52.5, 1.2, 9 + i * 5 % 4, 1.0, bark, leaf, i) for i, x in enumerate(range(-150, 151, 12)) if abs(x) > 8]; beads([((x, 48.6, 2.8), .55) for x in range(-170, 171, 10)], mat('shorelamp', '#ffe2ae', .4, emit=10))
    # Fountains: thin jets that lean outward, lit from below
    jet = bpy.data.materials.new('jet'); jet.use_nodes = True; t = jet.node_tree; b = t.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = hexc('#eaf4ff'); b.inputs['Alpha'].default_value = .42; b.inputs['Emission Color'].default_value = hexc('#ffe6c4'); b.inputs['Emission Strength'].default_value = .5; b.inputs['Roughness'].default_value = .4; R = random.Random(9)
    def spout(x, y, h, lx=0, ly=0, r=.5):
        for q in range(9):
            a = 2 * math.pi * q / 9; dx, dy = lx + math.cos(a) * h * .05, ly + math.sin(a) * h * .05; T = 1.12; pts = [V((x + dx * u * 2, y + dy * u * 2, h * (1 - (2 * u / T - 1) ** 2) * R.uniform(.985, 1.0))) for u in (i / 26 for i in range(27))]; tube(pts, r * R.uniform(.35, .6), jet)
        R2 = random.Random(int(x * 7 + y)); beads([((x + lx + R2.gauss(0, h * .05), y + ly + R2.gauss(0, h * .05), h * R2.uniform(.55, 1.02)), r * R2.uniform(.25, .5)) for _ in range(26)], jet)
    for i in range(29): x = -112 + 8 * i; spout(x, 10 + .0012 * x * x, 13 + 9 * math.cos(x / 112 * math.pi), 0, 0, .30)
    for i in range(16): a = 2 * math.pi * i / 16; spout(30 * math.cos(a), -40 + 20 * math.sin(a), 15, -9 * math.cos(a), -6 * math.sin(a), .26)
    spout(0, -40, 40, 0, 0, .5)
    o = lamp('AREA', (120, -260, 120), (0, 60, 50), 900000, '#ffd9b4', 90, 60); o.visible_glossy = False; o = lamp('AREA', (0, 0, 60), (0, 58, 8), 60000, '#ffd9a0', 150, 10); o.visible_glossy = False; camera_at((84, -228, 24), (24, 40, 52), 31, focus=(0, 40, 40), stop=11); bloom(.35)

@thing
def casino_city():
    """A whole city of casinos seen from the air: forty towers around a lagoon, stadiums, a wheel and an airport."""
    sky('#f0a07c', '#6d7db4', '#182a54', .95); M = base(); R = random.Random(12); K = 1.0; ground = mat('cityground', '#4b4a55', .8, noise=.2, nscale=.05); mesh('ground', [(-6000, -3000, 0), (6000, -3000, 0), (6000, 9000, 0), (-6000, 9000, 0)], [(0, 1, 2, 3)], mat('desert', '#6b5546', .95, noise=.2, nscale=.01), False); cylinder((0, 0, .5), 760, 2, ground, 'Z', 0, 160); road = mat('roadglow', '#ffb765', .5, emit=2.4); quiet = mat('roadquiet', '#ff9a4a', .5, emit=1.2)
    for i in range(40): # Hills
        a = -1200 + i * 90; q = 2600 + 300 * math.sin(i); o = ball((a * 2.2, q, -60), 260 + 90 * math.sin(i * 1.7), mat('hills', '#3b3450', 1, spec=0)); o.scale = (1.6, 1, .75)
    cylinder((0, -60, 1.7), 215, .6, mat('lagoon', '#0f6f8f', .05, noise=.1, nscale=.05, spec=.8), 'Z', 0, 128); ring((0, -60, 2), 218, 2.4, M['stone'], squash=.4)
    for r, m in ((262, road), (470, road), (700, quiet)): [ring((0, -60 if r < 300 else 0, 2), r + d, .9, m, n=160, squash=.6) for d in (-6, 6)]
    for k in range(12): a = 2 * math.pi * k / 12 + .13; [tube([V((math.cos(a) * 270 - math.sin(a) * d, math.sin(a) * 270 - 40 + math.cos(a) * d, 2)), V((math.cos(a) * 700 - math.sin(a) * d, math.sin(a) * 700 + math.cos(a) * d, 2))], .9, road if k % 3 == 0 else quiet) for d in (-5, 5)]
    colors = ('#ffbf73', '#ffd7a0', '#ffe9cc', '#9fc4ff'); neon = [mat('cityneon%d' % i, c, .4, emit=5) for i, c in enumerate(('#ff3b6a', '#ffb347', '#39c6ff', '#b06bff', '#4dffa6', '#ffe28a'))]; walls = [mat('citywall%d' % i, c, .3, metal=.4) for i, c in enumerate(('#2a3350', '#3a2a3c', '#4a3a2c', '#20343f', '#5a5048'))]; sets = {}
    def tower_(x, y, w, d, h, turn, kind):
        c, s = math.cos(turn), math.sin(turn); P = lambda u, v, z: (x + u * c - v * s, y + u * s + v * c, z); m = walls[R.randrange(5)]; nn = neon[R.randrange(6)]; parts = [(1, 1, 0, h)] if kind != 1 else [(1, 1, 0, h * .55), (.75, .8, h * .55, h * .82), (.45, .55, h * .82, h)]
        if kind == 2:
            r = w * .5; o = cylinder((x, y, h / 2), r, h, m, 'Z', 0, 48)
            for j in range(int((h - 12) / 6)):
                for i in range(22):
                    if R.random() < .4: continue
                    a, b = 2 * math.pi * (i + .15) / 22, 2 * math.pi * (i + .85) / 22; z = 10 + j * 6; v, f = sets.setdefault(R.choice(colors), ([], [])); k = len(v); v += [(x + math.cos(q) * (r + .3), y + math.sin(q) * (r + .3), zz) for q, zz in ((a, z), (b, z), (b, z + 3.6), (a, z + 3.6))]; f.append((k, k + 1, k + 2, k + 3))
            ring((x, y, h + 1), r, 1.1, nn); ball((x, y, h), r * .7, mat('domegold', '#c99a4a', .22, metal=1)); return
        for (a, b, z0, z1) in parts:
            W, D = w * a, d * b; o = block((x, y, (z0 + z1) / 2), (W, D, z1 - z0), m, turn, 0)
            for (ou, ov, du, dv, L) in ((-W / 2, -D / 2 - .3, 1, 0, W), (W / 2 + .3, -D / 2, 0, 1, D), (-W / 2 - .3, -D / 2, 0, 1, D)):
                for j in range(int((z1 - z0 - 4) / 6)):
                    for i in range(int(L / 5)):
                        if R.random() < .42: continue
                        u0, u1 = i * 5 + .8, i * 5 + 4.2; z = z0 + 5 + j * 6; v, f = sets.setdefault(R.choice(colors), ([], [])); k = len(v); v += [P(ou + du * q, ov + dv * q, zz) for q, zz in ((u0, z), (u1, z), (u1, z + 3.6), (u0, z + 3.6))]; f.append((k, k + 1, k + 2, k + 3))
            e = [V(P(p * W / 2, q * D / 2, z1 + .6)) for p, q in ((-1, -1), (1, -1), (1, 1), (-1, 1))]; tube(e, 1.0, nn, True)
            if kind == 0: [tube([V(P(p * W / 2, -D / 2 - .3, z0)), V(P(p * W / 2, -D / 2 - .3, z1))], .8, nn) for p in (-1, 1)]
        if kind == 1: cylinder((x, y, h + 14), .8, 28, M['white'], 'Z', 0, 12); ball((x, y, h + 28), 2, nn)
    n = 0
    for r, count, tall in ((335, 16, (120, 220)), (545, 28, (110, 280))):
        for i in range(count):
            a = 2 * math.pi * (i + .5) / count + .05
            if r > 500 and math.sin(a) < -.62: continue
            h = R.uniform(*tall) * (1.15 if math.sin(a) > 0 else .7); tower_(math.cos(a) * r, math.sin(a) * r - 25, R.uniform(34, 58), R.uniform(26, 40), h, a + math.pi / 2 + R.uniform(-.2, .2), n % 3); n += 1
            for _ in range(9): b = a + R.uniform(-.14, .14); q = r + R.choice((-1, 1, 1)) * R.uniform(38, 95); h = R.uniform(14, 46); o = block((math.cos(b) * q, math.sin(b) * q, h / 2), (R.uniform(18, 34), R.uniform(18, 34), h), walls[R.randrange(5)], b, 0); block((math.cos(b) * q, math.sin(b) * q, h + .4), (12, 12, .5), neon[R.randrange(6)], b, 0)
    for c, (v, f) in sets.items(): mesh('windows', v, f, mat('city' + c, c, .5, emit=2.0), False)
    # The tallest one stands on an island in the lagoon
    cylinder((0, -60, 3), 62, 5, M['stone'], 'Z', .5); turned((0, -60, 5), [(0, 0), (34, 0), (30, 18), (17, 60), (12, 180), (15, 250), (22, 285), (17, 312), (5, 330), (1.2, 400), (0, 402)], mat('mainglass', '#7a5a34', .12, metal=.85)); [ring((0, -60, 5 + z), r + .6, 1.1, neon[1] if i % 2 else neon[5]) for i, (z, r) in enumerate(((60, 17), (90, 15.4), (120, 14), (150, 13), (180, 12), (215, 13.4), (250, 15), (285, 22), (300, 20)))]; ball((0, -60, 407), 4, neon[0]); [tube([V((math.cos(a) * 62, -60 + math.sin(a) * 62, 6)), V((math.cos(a) * 214, -60 + math.sin(a) * 214, 6))], 3, M['stone']) for a in (.5, 2.6, 4.2)]
    # A big wheel, two stadiums and the airport
    x, y, r = 175, -330, 74; [ring((x, y + d, r + 12), r, 1.6, neon[2], 'Y') for d in (-6, 6)]; ring((x, y, r + 12), r * .55, 1.0, neon[3], 'Y'); [tube([V((x, y, r + 12)), V((x + math.cos(a) * r, y, r + 12 + math.sin(a) * r))], .5, M['white']) for a in (math.pi * k / 12 for k in range(24))]; [ball((x + math.cos(a) * (r + 3), y, r + 12 + math.sin(a) * (r + 3)), 3.6, neon[5]) for a in (math.pi * k / 12 for k in range(24))]; [tube([V((x, y, r + 12)), V((x + s * 34, y + d * 12, 0))], 2.2, M['white']) for s in (-1, 1) for d in (-1, 1)]
    for x, y, s in ((-265, -395, 1.0), (-430, -300, .85)):
        o = turned((x, y, 0), [(0, 1), (34, 1), (37, 3), (62, 26), (70, 28), (72, 22), (74, 0)], mat('stands', '#c9ccd2', .5)); o.scale = (1.25 * s, s, s); o = block((x, y, 2.4 * s), (66 * s, 42 * s, 1), mat('pitch', '#2f8f45', .9, emit=.35), edge=0); o = ring((x, y, 29 * s), 66 * s, 1.6, mat('stadiumlight', '#eaf2ff', .4, emit=8)); o.scale = (1.25, 1, 1)
    before = set(bpy.data.objects); block((0, 0, 1.6), (1500, 60, 1), mat('runway', '#1b1d22', .7), edge=0); [block((-720 + 40 * k, 0, 2.3), (18, 1.6, .3), M['white'], edge=0) for k in range(37)]; [ball((-740 + 30 * k, s * 31, 3), 1.5, neon[2] if k % 2 else road) for k in range(50) for s in (-1, 1)]; block((0, 130, 12), (420, 50, 24), M['white'], edge=2); block((0, 104.5, 11), (410, 1, 14), mat('terminal', '#ffd7a0', .5, emit=1.6), edge=0); grouped(set(bpy.data.objects) - before, (0, 0, math.radians(-14)), (900, 560, 0))
    g = put(fancy_more, 'skypalace', (-330, -560, 330), 24, 1.0)
    lamp('SUN', (-6, -9, 7), (0, 0, 0), 1.6, '#ffc7a0', 4); camera_at((190, -960, 400), (0, 40, 105), 36); bloom(.35)

if __name__ == '__main__':
    folder = sys.argv[1]; os.makedirs(folder, exist_ok=True)
    for name in sys.argv[2:] or list(THINGS): reset(); MATS.clear(); THINGS[name](); finish(os.path.join(folder, name + '.png')); print('drew', name, flush=True)
