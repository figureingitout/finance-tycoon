# Everything that is printed or written in a casino on a walk, in one picture: felts, the wheel, machines, cards, suits and letters.
# Usage: prints.py <city-prints.bytes>     It prints the line with the letters that belongs into WalkPrints.cs.
# What the machines and the felt look like follows art/casinos.py, whose pictures the page of each casino shows.
import math, sys
from PIL import Image, ImageDraw, ImageFont

N = 2048
SERIF, FONT, SUITS = ('/usr/share/fonts/truetype/' + n for n in ('liberation/LiberationSerif-Bold.ttf', 'liberation/LiberationSans-Bold.ttf', 'dejavu/DejaVuSans.ttf'))
RED = [1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36]
WHEEL = [0, 28, 9, 26, 30, 11, 7, 20, 32, 17, 5, 22, 34, 15, 3, 24, 36, 13, 1, 37, 27, 10, 25, 29, 12, 8, 19, 31, 18, 6, 21, 33, 16, 4, 23, 35, 14, 2]
GAMES = (('#c3203a', '#3b0512', 'PLUM FIRE', '7♦7'), ('#1f6fd0', '#071a3d', 'DEEP TIDE', '♠7♥'), ('#d99a1f', '#3f2404', 'BRASS NEST', '♦♦7'), ('#7a35c2', '#1c0736', 'STAR GARDEN', '♥7♣'), ('#1a9a62', '#04291a', 'LUCKY FERN', '♣♣7'))
LINE, PALE, CRIMSON, INK = '#e9dcb4', '#f6efdc', '#a3192c', '#14161b'
all_ = Image.new('RGBA', (N, N), (233, 220, 180, 0))
font = lambda f, s: ImageFont.truetype(f, round(s))

def clear(w, h, color=LINE):
    c = Image.new('RGB', (1, 1), color).getpixel((0, 0)); return Image.new('RGBA', (w, h), (*c, 0))

def put(im, x, y, w, h):
    """Smaller than it was drawn, so that its edges are smooth, and without a dark edge around what is see-through."""
    a = im.getchannel('A'); soft = Image.composite(im.convert('RGB'), Image.new('RGB', im.size, LINE), a.point(lambda v: 255 if v else 0)); soft.putalpha(a)
    all_.paste(soft.resize((w, h), Image.LANCZOS), (x, y))

# The cloth of a roulette table.
im = clear(1800, 760); d = ImageDraw.Draw(im); F = font(SERIF, 70); x0, y0, w, h = 190, 60, 118, 140
def turned(text, at, f, color):
    """Numbers lie across, as on a real table."""
    d.text(at, text, color, f, 'mm')
for k in range(36):
    n = k + 1; c, r = k // 3, 2 - k % 3; a = (x0 + c * w, y0 + r * h, x0 + (c + 1) * w, y0 + (r + 1) * h); m = ((a[0] + a[2]) / 2, (a[1] + a[3]) / 2)
    d.ellipse((m[0] - 46, m[1] - 54, m[0] + 46, m[1] + 54), fill=CRIMSON if n in RED else INK); d.rectangle(a, outline=LINE, width=7); turned(str(n), m, F, PALE)
for k, n in enumerate(('00', '0')): a = (x0 - 120, y0 + k * h * 1.5, x0, y0 + (k + 1) * h * 1.5); d.rectangle(a, outline=LINE, width=7); turned(n, ((a[0] + a[2]) / 2, (a[1] + a[3]) / 2), F, PALE)
f = font(SERIF, 54)
for k, n in enumerate(('1st 12', '2nd 12', '3rd 12')): a = (x0 + k * w * 4, y0 + 3 * h, x0 + (k + 1) * w * 4, y0 + 3 * h + 100); d.rectangle(a, outline=LINE, width=7); turned(n, ((a[0] + a[2]) / 2, (a[1] + a[3]) / 2), f, PALE)
for k, n in enumerate(('1-18', 'EVEN', '', '', 'ODD', '19-36')):
    a = (x0 + k * w * 2, y0 + 3 * h + 100, x0 + (k + 1) * w * 2, y0 + 3 * h + 200); d.rectangle(a, outline=LINE, width=7); m = ((a[0] + a[2]) / 2, (a[1] + a[3]) / 2)
    if n: turned(n, m, f, PALE)
    else: d.polygon([(m[0] - 80, m[1]), (m[0], m[1] - 38), (m[0] + 80, m[1]), (m[0], m[1] + 38)], fill=CRIMSON if k == 2 else INK)
put(im, 0, 0, 1024, 432)

# The wheel from above.
S = 1728; im = clear(S, S, '#4a2512'); d = ImageDraw.Draw(im); R = S / 2; ring = lambda q, c, o=None, t=0: d.ellipse((R - R * q, R - R * q, R + R * q, R + R * q), fill=c, outline=o, width=t)
ring(.995, '#4a2512')
for k in range(90): a = k * 4; d.arc((R * .02, R * .02, S - R * .02, S - R * .02), a, a + 2, '#5f321a', int(R * .2))
ring(.76, '#c99a4a'); ring(.745, '#14161b')
for i, k in enumerate(WHEEL):
    a0 = 360 * i / 38 - 90 - 180 / 38; d.pieslice((R * .26, R * .26, S - R * .26, S - R * .26), a0, a0 + 360 / 38, fill='#14704a' if k in (0, 37) else CRIMSON if k in RED else '#111318')
    t = Image.new('RGBA', (S, S)); q = font(FONT, R * .085); ImageDraw.Draw(t).text((R, R * .335), '00' if k == 37 else str(k), PALE, q, 'mm'); im.alpha_composite(t.rotate(-360 * i / 38, Image.BICUBIC))
d = ImageDraw.Draw(im); ring(.585, None, '#c99a4a', int(R * .018))
for i in range(38): a = math.radians(360 * (i + .5) / 38 - 90); d.line([(R + R * q * math.cos(a), R + R * q * math.sin(a)) for q in (.46, .74)], '#c99a4a', int(R * .009))
ring(.465, '#c99a4a'); ring(.45, '#5a2d15'); ring(.30, '#6d3a1c'); ring(.16, '#c99a4a'); ring(.10, '#e6c27a')
for k in range(4): a = math.radians(k * 90 + 30); d.line([(R, R), (R + R * .27 * math.cos(a), R + R * .27 * math.sin(a))], '#d9b066', int(R * .03)); p = (R + R * .28 * math.cos(a), R + R * .28 * math.sin(a)); d.ellipse((p[0] - R * .035, p[1] - R * .035, p[0] + R * .035, p[1] + R * .035), fill='#e6c27a')
a = math.radians(203); p = (R + R * .53 * math.cos(a), R + R * .53 * math.sin(a)); d.ellipse((p[0] - R * .032, p[1] - R * .032, p[0] + R * .032, p[1] + R * .032), fill='#fbf7ec')
put(im, 1040, 0, 432, 432)

# Suits, alone.
for k, (c, ink) in enumerate((('♠', PALE), ('♥', '#ff4a5a'), ('♦', '#ff4a5a'), ('♣', PALE))): im = clear(600, 600, ink); ImageDraw.Draw(im).text((300, 300), c, ink, font(SUITS, 620), 'mm'); put(im, 1488 + k % 2 * 210, k // 2 * 210, 200, 200)

# The fronts of the machines and what is on top of them.
for k, (bright, deep, name, reels) in enumerate(GAMES):
    im = Image.new('RGBA', (1200, 1380), deep); d = ImageDraw.Draw(im); a, b = name.split(' '); f = font(SERIF, 190)
    d.rectangle((0, 0, 1199, 500), fill=bright); d.rectangle((22, 22, 1177, 478), outline='#ffe7a8', width=14); d.text((600, 150), a, '#fff6dc', f, 'mm'); d.text((600, 345), b, '#fff6dc', f, 'mm')
    d.rectangle((12, 522, 1187, 1368), outline=bright, width=18); d.rectangle((44, 1190, 1155, 1336), fill=bright); d.text((600, 1263), 'CREDIT 2,480', '#ffffff', font(FONT, 92), 'mm')
    for i, c in enumerate(reels):
        x = 60 + 367 * i; d.rounded_rectangle((x, 580, x + 346, 1150), 30, fill='#f7f3e6'); reel = Image.new('RGBA', (346, 570)); q = ImageDraw.Draw(reel); q.text((173, 285), c, '#c3152c' if c in '7♥♦' else '#15181f', font(SUITS if c != '7' else SERIF, 400), 'mm')
        for y, s in ((20, '♠'), (555, '♥')): q.text((173, y), s, '#b9b29f', font(SUITS, 190), 'mm')
        im.alpha_composite(reel, (x, 580))
    put(im, k * 408, 448, 400, 460)
    im = clear(480, 480, bright); d = ImageDraw.Draw(im); d.ellipse((2, 2, 477, 477), fill=bright); d.ellipse((26, 26, 453, 453), outline='#fff3cf', width=12); d.text((240, 190), '7♦♠♥♣'[k], '#fff3cf', font(SERIF if k == 0 else SUITS, 250), 'mm'); put(im, k * 168, 924, 160, 160)

# Chips from above, and a flower.
for k, c in enumerate(('#a3192c', '#1c6a45', '#17191e', '#20498a', '#5b2f86', '#c99a3c')):
    im = clear(288, 288, c); d = ImageDraw.Draw(im); d.ellipse((0, 0, 287, 287), fill=c)
    for i in range(6): d.pieslice((0, 0, 287, 287), i * 60 - 11, i * 60 + 11, fill='#f1ead9')
    d.ellipse((38, 38, 249, 249), fill=c, outline='#f1ead9', width=7); d.polygon([(144, 84), (186, 144), (144, 204), (102, 144)], fill='#f1ead9'); put(im, 856 + k * 104, 924, 96, 96)
im = clear(480, 480, '#fff3cf'); d = ImageDraw.Draw(im)
for k in range(5): a = math.radians(72 * k - 90); x, y = 240 + 128 * math.cos(a), 240 + 128 * math.sin(a); d.ellipse((x - 98, y - 98, x + 98, y + 98), fill='#fff3cf')
d.ellipse((172, 172, 308, 308), fill=(255, 243, 207, 0)); put(im, 1880, 924, 160, 160)

# Cards.
for k, c in enumerate(('10♠', 'A♥', '8♦', '8♣', 'K♥', '6♠', '9♣', '2♦', 'Q♦', 'J♣', 'K♠', '5♥', 'A♣', '7♦', '')):
    im = clear(360, 520, '#f6f2e8'); ImageDraw.Draw(im).rounded_rectangle((0, 0, 359, 519), 30, fill='#f6f2e8', outline='#b9b2a2', width=5)
    if c:
        ink = '#b3192b' if c[-1] in '♥♦' else '#15181f'
        for _ in range(2): d = ImageDraw.Draw(im); d.text((76, 78), c[:-1], ink, font(FONT, 108 if len(c) < 3 else 92), 'mm'); d.text((70, 178), c[-1], ink, font(SUITS, 104), 'mm'); im = im.rotate(180)
        ImageDraw.Draw(im).text((180, 262), c[-1], ink, font(SUITS, 270), 'mm')
    else:
        b = Image.new('RGB', (360, 520), '#1d3f73'); d = ImageDraw.Draw(b); [d.line((x + s * 520 * (s < 0), 0, x + 520 * (s > 0), 520), fill='#5d86c0', width=6) for s in (1, -1) for x in range(-520, 900, 44)]; m = Image.new('L', (360, 520)); ImageDraw.Draw(m).rounded_rectangle((24, 24, 335, 495), 18, fill=255); im.paste(b, (0, 0), m)
    put(im, k * 136, 1100, 128, 184)

# Letters. Each of them has the width it needs.
x, y, letters = 4, 1300, []
for c in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789&'-.,!":
    f = font(SERIF, 384); left, _, right, _ = f.getbbox(c); wide = f.getlength(c); im = clear(round(wide) + 48, 448, '#ffffff'); ImageDraw.Draw(im).text((24, 352), c, '#ffffff', f, 'ls'); w = round(im.width / 4)
    if x + w + 4 > N: x, y = 4, y + 120
    put(im, x, y, w, 112); letters.append(f'{c} {x} {y} {w}'); x += w + 8
assert y + 112 <= 1664, y

# The cloth of a blackjack table: the dealer is above, the guests sit around below.
im = clear(2450, 902); d = ImageDraw.Draw(im); gold = '#e6c98a'; cx = 1225; P = lambda a, q: (cx + 1050 * q * math.cos(a), 903 * q * math.sin(a))
d.line([P(math.pi * k / 90, .88) for k in range(91)], gold, 9)
for k in range(5): p = P(math.pi * (k + 1) / 6, .74); d.ellipse((p[0] - 62, p[1] - 62, p[0] + 62, p[1] + 62), outline=gold, width=9)
text = 'BLACKJACK PAYS 3 TO 2'; f = font(SERIF, 84); total = sum(f.getlength(c) + 10 for c in text); at = -total / 2
for c in text:
    wide = f.getlength(c) + 10; a = (at + wide / 2) / 620; t = Image.new('RGBA', (2450, 902)); ImageDraw.Draw(t).text((cx, 400), c, gold, f, 'mm'); im.alpha_composite(t.rotate(math.degrees(a), Image.BICUBIC, center=(cx, 400 - 620))); at += wide
put(im, 1040, 1670, 1000, 368)

# The cloth of a poker table.
im = clear(2600, 934); d = ImageDraw.Draw(im); d.rounded_rectangle((210, 120, 2390, 814), 347, outline=gold, width=10)
for k in range(5): x = 1300 + (k - 2) * 190; d.rounded_rectangle((x - 80, 370, x + 80, 600), 18, outline=gold, width=8)
d.text((1300, 250), "TEXAS HOLD 'EM", gold, font(SERIF, 96), 'mm'); d.text((1300, 700), '♠  ♥  ♦  ♣', gold, font(SUITS, 84), 'mm'); put(im, 0, 1670, 1024, 368)


all_.save(sys.argv[1], 'PNG', optimize=True); print('|'.join(letters))
