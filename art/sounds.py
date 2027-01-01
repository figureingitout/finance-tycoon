"""Makes every sound of the game from nothing but arithmetic, so no recording belongs to anybody else.
Usage: sounds.py <folder> [names]. Writes .wav files, and with ffmpeg the .ogg files the app carries."""
import os, shutil, subprocess, sys, wave
import numpy as np
R = 44100
rng = np.random.default_rng(7)

def t(s): return np.arange(int(s * R)) / R
def put(out, x, at, gain=1.0):
    i = int(at * R); n = min(len(x), len(out) - i); m = n // 6
    x = x[:n].copy(); x[n - m:] *= np.linspace(1, 0, m) ** 2
    if n > 0: out[i:i + n] += x[:n] * gain
def band(x, lo, hi, soft=0.25):
    """Keeps what lies between two pitches, with soft edges."""
    f = np.fft.rfftfreq(len(x), 1 / R); f[0] = 1e-3; o = np.log2(f)
    g = 1 / (1 + np.exp(-(o - np.log2(lo)) / soft)) / (1 + np.exp((o - np.log2(hi)) / soft))
    return np.fft.irfft(np.fft.rfft(x) * g, len(x))
def room(x, long=1.2, wet=0.18, tail=None):
    """A small hall: noise that dies away, a different one for each ear."""
    n = int(R * (tail or long)); k = np.arange(n) / R; ears = []
    dry = np.concatenate([x, np.zeros(n)])
    for _ in range(2):
        h = band(rng.standard_normal(n), 180, 5200) * np.exp(-k * 6.9 / long); h[: int(.008 * R)] = 0; h /= np.sqrt((h ** 2).sum())
        m = 1 << int(np.ceil(np.log2(len(dry) + n)))
        ears.append(dry + wet * np.fft.irfft(np.fft.rfft(dry, m) * np.fft.rfft(h, m), m)[: len(dry)])
    return np.stack(ears, 1)
def fade(x, a=.002, b=.03):
    x = x.copy(); i, j = int(a * R), int(b * R)
    w = np.ones(len(x)); w[:i] = np.linspace(0, 1, i); w[-j:] *= np.linspace(1, 0, j) ** 2
    return x * (w[:, None] if x.ndim == 2 else w)
def save(name, x, peak=0.7):
    x = x / np.abs(x).max() * peak
    if x.ndim == 1: x = np.stack([x, x], 1)
    with wave.open(name + '.wav', 'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(R); w.writeframes((x * 32767).astype('<i2').tobytes())
    print(name, round(len(x) / R, 2), 's')

def bell(f, long, bright=1.0):
    """One stroke on a cast bell. The parts of a bell's tone are not whole multiples, and high ones die first."""
    parts = [(.5, .35, 1.3), (1, 1, 1), (1.19, .55, .8), (1.5, .3, .65), (2, .75, .6), (2.52, .33, .4), (3.01, .28, .3), (4.1, .2, .2), (5.4, .12, .13)]
    k = t(long * 1.6); y = np.zeros_like(k)
    for m, a, d in parts:
        a *= bright if m > 1.6 else 1
        y += a * np.exp(-k * 5 / (long * d)) * (np.sin(2 * np.pi * f * m * k) + .6 * np.sin(2 * np.pi * f * m * 1.0018 * k + 1))
    n = int(.012 * R); y[:n] += band(rng.standard_normal(n * 4), 1500, 7000)[:n] * np.linspace(1, 0, n) * .8 * bright
    return y

def opening_fast():
    """The electric bell above a trading floor: quick strokes, then it rings out."""
    y = np.zeros(int(4.2 * R)); one = bell(740, 1.5, .8)
    for i in range(17): put(y, one, .02 + i * .105 + rng.uniform(-.004, .004), .55 + .2 * min(i, 3) / 3 + rng.uniform(-.05, .05))
    return fade(room(y, 1.4, .3), b=.8)
def opening_calm():
    """Three calm strokes on a larger bell."""
    y = np.zeros(int(5 * R)); one = bell(523.25, 2.6, .55)
    for i in range(3): put(y, one, .02 + i * .62, [.85, .9, 1][i])
    return fade(room(y, 1.8, .3), b=1.2)
def closing():
    y = np.zeros(int(4.6 * R)); one = bell(392, 3, .45)
    put(y, one, .02, 1); put(y, one, .95, .8)
    return fade(room(y, 1.8, .3), b=1.2)
def order():
    """A key goes down and comes up again, with a trace of a tone."""
    y = np.zeros(int(.34 * R)); n = band(rng.standard_normal(int(.05 * R)), 900, 4200) * np.exp(-t(.05) * 190)
    put(y, n / np.abs(n).max(), .004, .5); put(y, n[::1] / np.abs(n).max(), .062, .24)
    k = t(.28); put(y, (np.sin(2 * np.pi * 880 * k) + .5 * np.sin(2 * np.pi * 1318.5 * k)) * np.exp(-k * 22) * np.minimum(1, k / .004), .06, .3)
    return fade(room(y, .4, .1), b=.1)
def soft(f, long, up=.006, hard=.35):
    """A felt-hammer tone, between a piano and a vibraphone."""
    k = t(long); y = np.zeros_like(k)
    for m in range(1, 9):
        b = m * np.sqrt(1 + .0004 * m * m)
        y += hard ** (m - 1) / (1 + .15 * m) * np.exp(-k * (2.2 + 1.5 * m) / long * 1.6) * np.sin(2 * np.pi * f * b * k)
    return y * np.minimum(1, k / up)
def alert():
    y = np.zeros(int(1.5 * R)); put(y, soft(659.26, 1.2), .01, .8); put(y, soft(987.77, 1.3), .15, .7)
    return fade(room(y, .9, .22), b=.4)
def string(f, long, up, down):
    k = t(long); y = np.zeros_like(k)
    for d in (-.0032, -.0011, .0014, .0035):
        p = rng.uniform(0, 6.28); w = 1 + d + .0012 * np.sin(2 * np.pi * rng.uniform(4.2, 5.4) * k + p)
        ph = 2 * np.pi * f * np.cumsum(w) / R + p
        for m in range(1, 14): y += np.sin(m * ph) / m ** 1.75
    e = np.minimum(1, k / up) ** 1.5 * np.minimum(1, (long - k) / down).clip(0) ** 1.5
    return y * e
N = dict(D2=73.42, A2=110, D3=146.83, Fs3=185, G2=98, G3=196, A3=220, B3=246.94, Cs4=277.18, D4=293.66, E4=329.63, Fs4=369.99, G4=392, A4=440, B4=493.88, D5=587.33, E5=659.26, Fs5=739.99, A5=880, D6=1174.66)
def moment_piano():
    """Four calm chords that rise and come home."""
    y = np.zeros(int(7.5 * R))
    for at, notes in ((0, 'G2 D3 B3 D4'), (.75, 'A2 E4 Cs4 A4'), (1.5, 'D2 D3 A3 Fs4 D5')):
        for i, n in enumerate(notes.split()): put(y, soft(N[n], 5.2, hard=.3), at + i * .028 + .01, .5 if i else .7)
    for i, n in enumerate('A4 D5 Fs5 A5 D6'.split()): put(y, soft(N[n], 3.6, hard=.22), 2.1 + i * .17, .3 - .03 * i)
    return fade(room(y, 2.4, .4), b=2)
def moment_strings():
    """The same chords, carried by strings that swell, with a few bell-like notes on top."""
    y = np.zeros(int(8 * R))
    for at, long, notes in ((0, 1.35, 'G2 D3 B3 G4'), (.95, 1.35, 'A2 E4 Cs4 A4'), (1.9, 5, 'D2 A2 D3 A3 Fs4 D5')):
        for n in notes.split(): put(y, string(N[n], long, .45, .5 if long < 2 else 2.6), at, .2 if N[n] > 160 else .3)
    y = band(y, 40, 3800)
    for i, n in enumerate('D5 Fs5 A5 D6'.split()): put(y, soft(N[n], 3, hard=.2), 2.35 + i * .2, .22 * np.abs(y).max())
    return fade(room(y, 2.4, .4), b=2)
def deed():
    """A stamp comes down on paper, then two warm notes."""
    y = np.zeros(int(2.6 * R)); k = t(.22)
    thud = np.sin(2 * np.pi * (95 * k - 90 * k * k)) * np.exp(-k * 26); put(y, thud, .02, .9)
    p = band(rng.standard_normal(len(k)), 500, 3000) * np.exp(-k * 55); put(y, p / np.abs(p).max(), .02, .35)
    put(y, soft(N['D4'], 2), .2, .5); put(y, soft(N['A4'], 2), .33, .45); put(y, soft(N['Fs5'], 1.9), .46, .25)
    return fade(room(y, 1.2, .25), b=.6)
def city(seconds=24, night=False):
    """Far traffic that swells and fades, a few cars nearer by, a horn far off. The end runs into the beginning."""
    n = int(seconds * R); k = np.arange(n) / R; ears = []
    shared = [(rng.uniform(0, seconds), rng.uniform(1.6, 3), rng.uniform(.4, 1), rng.uniform(-1, 1)) for _ in range(4 if night else 10)]
    base = rng.standard_normal(n)
    for ear in (-1, 1):
        x = band(.75 * base + .66 * rng.standard_normal(n), 45, 320, .5) * 3
        x += band(rng.standard_normal(n), 300, 1400, .5) * (.3 if night else .6)
        x *= 1 + .22 * np.sin(2 * np.pi * k * 2 / seconds + ear * .4) + .14 * np.sin(2 * np.pi * k * 5 / seconds + 1)
        x /= x.std()
        for at, wide, loud, side in shared:
            d = (k - at + seconds / 2) % seconds - seconds / 2
            c = band(rng.standard_normal(n), 160, 900, .4); x += c / c.std() * np.exp(-(d / wide) ** 2) * loud * (1 + .5 * side * ear) * .7
        ears.append(x)
    y = np.stack(ears, 1) * .16
    if night:
        for ch in range(2): # crickets in the parks
            c = np.sin(2 * np.pi * 4100 * k) * (np.sin(2 * np.pi * 26 * k) > .2) * np.clip(np.sin(2 * np.pi * k * round(seconds * .8) / seconds), 0, 1) ** 2
            y[:, ch] += c * .006 * (1 if ch else .6)
    for at, f, long in ((seconds * .31, 349, .28), (seconds * .335, 349, .5), (seconds * .78, 415, .4))[: 1 if night else 3]:
        q = t(long); h = sum(np.sin(2 * np.pi * f * a * m * q) / m ** 1.4 for a in (1, 1.26) for m in range(1, 8)) * np.minimum(1, q / .03) * np.minimum(1, (long - q) / .06)
        h = room(band(h, 200, 1300), 1.6, .9); i = np.arange(len(h)); i = (i + int(at * R)) % n; y[i, 0] += h[:, 0] * .011; y[i, 1] += h[:, 1] * .007
    return y
def card():
    """A stiff card slides over cloth and lies down with a small tap."""
    y = np.zeros(int(.3 * R)); k = t(.16)
    s = band(rng.standard_normal(len(k)), 1800, 7500, .4) * np.sin(np.pi * k / .16) ** 1.5; put(y, s / np.abs(s).max(), .01, .5)
    k = t(.06); p = band(rng.standard_normal(len(k)), 500, 3200) * np.exp(-k * 120); put(y, p / np.abs(p).max(), .15, .7)
    return fade(room(y, .35, .12), b=.1)
def knock(f, long=.07):
    """Something small and hard on wood or metal."""
    k = t(long); y = sum(a * np.sin(2 * np.pi * f * m * k + m) * np.exp(-k * d) for m, a, d in ((1, 1, 60), (2.7, .5, 95), (5.2, .3, 150)))
    n = band(rng.standard_normal(len(k)), f, min(9000, f * 6)) * np.exp(-k * 260); return y + n / np.abs(n).max() * .8
# These follow the movement on the screen: CasinoShow.cs has the same times.
WHEEL, FALLS, LIES, STOPS = 5.2, 3.2, 4.2, (1.1, 1.7, 2.4)
def wheel():
    """The ball runs around a wooden rim, slower and slower, falls, jumps between the numbers and lies still."""
    n = int(WHEEL * R); k = np.arange(n) / R; y = np.zeros(n)
    turn = 9 * (1 - (1 - np.minimum(1, k / LIES)) ** 2) # rounds of the ball so far, as in the drawing
    speed = np.gradient(turn, 1 / R)
    roll = band(rng.standard_normal(n), 350, 2600, .4); roll /= roll.std()
    loud = np.minimum(1, k / .15) * np.clip((FALLS + .1 - k) / .25, 0, 1) * (.35 + .65 * speed / speed.max())
    y += roll * loud * (.7 + .3 * np.cos(2 * np.pi * turn)) * .16
    for i in np.flatnonzero(np.diff(np.floor(turn * 8))): # joints in the rim
        if k[i] < FALLS: put(y, knock(1500), k[i], .05 + .05 * speed[i] / speed.max())
    for part in (.2, .6, 1): put(y, knock(1900 + 250 * part, .1), FALLS + part * (LIES - FALLS), .75 - .35 * part)
    for i in range(9): put(y, knock(rng.uniform(1700, 2500)), FALLS + .08 + i * .1 + rng.uniform(-.03, .03), rng.uniform(.12, .3) * (1 - i / 12))
    return fade(room(y, .8, .22), b=.5)
def reels():
    """Three drums turn behind glass, with a tick for each symbol. One after the other falls silent."""
    long = STOPS[-1] + .1; y = np.zeros(int(long * R)); k = t(long)
    for reel, stop in enumerate(STOPS):
        x = band(rng.standard_normal(len(k)), 120, 900, .5); y += x / x.std() * .05 * np.minimum(1, k / .08) * np.clip((stop - k) / .3, 0, 1)
        speed = (12 + reel * 7) / (stop - .175); at = 0
        while at < stop - .3: put(y, knock(900 + 130 * reel, .04), at, .16); at += 1 / speed
    lever = knock(260, .16); put(y, lever, .0, .7)
    return fade(room(y, .4, .12), b=.2)
def reel_stop():
    y = np.zeros(int(.35 * R)); k = t(.2)
    put(y, np.sin(2 * np.pi * (150 * k - 130 * k * k)) * np.exp(-k * 34), .004, .8); put(y, knock(700, .1), .004, .5)
    return fade(room(y, .4, .12), b=.12)
def winnings():
    """A stack of chips is pushed over, and three warm notes rise."""
    y = np.zeros(int(2 * R)); at = .02
    for i in range(13): put(y, knock(rng.uniform(2300, 3300), .06), at, rng.uniform(.16, .34)); at += rng.uniform(.028, .06)
    for i, n in enumerate(('A4', 'D5', 'Fs5')): put(y, soft(N[n], 1.5, hard=.25), .1 + i * .11, .42)
    return fade(room(y, .9, .22), b=.5)
# Two bells and two pieces of music were made to choose from. opening_calm and moment_strings were not picked.
ALL = dict(opening=opening_fast, opening_calm=opening_calm, closing=closing, order=order, alert=alert, deed=deed, moment=moment_piano, moment_strings=moment_strings, city_day=city, city_night=lambda: city(night=True),
           card=card, wheel=wheel, reels=reels, reel_stop=reel_stop, winnings=winnings)
LOUD = dict(order=.35, city_day=.35, city_night=.3, alert=.5, deed=.6, card=.3, wheel=.45, reels=.35, reel_stop=.4, winnings=.5)
if __name__ == '__main__':
    os.makedirs(sys.argv[1], exist_ok=True); os.chdir(sys.argv[1])
    for name, make in ALL.items():
        if len(sys.argv) > 2 and name not in sys.argv[2:]: continue
        save(name, make(), LOUD.get(name, .7))
        if shutil.which('ffmpeg'): subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', name + '.wav', '-c:a', 'libvorbis', '-q:a', '8', '-map_metadata', '-1', name + '.ogg'], check=True)
