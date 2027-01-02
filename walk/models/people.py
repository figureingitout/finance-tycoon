"""Makes the people of the walk from formulas: bodies, faces, hair and clothes, each a smooth shape that is then turned into triangles.

Usage: python people.py <city-people.bytes>        Needs numpy, scikit-image and fast-simplification.

Everybody stands with the arms a little away from the body, looks towards z, and has the ground at y = 0. Every corner hangs on one or two joints
(see WalkJoint in WalkCrowd.cs), so knees, elbows and shoulders bend without a seam. See WalkPeople.cs for how the file is read.
"""
import struct
import sys

import fast_simplification
import numpy as np
from skimage import measure

SKIN, HAIR, COAT, TROUSERS, SHOES, SHIRT, ACCENT = range(7)
TRUNK, HEAD, HIPS = 0, 9, 10
A = 0.6  # How far the arms are away from the body.


# ---- Shapes: how far a place is from a surface, below zero inside -----------------------------------------------------------------------------------

def v(*p):
    return np.array(p, np.float32)


def length(p):
    return np.sqrt((p * p).sum(-1))


def ball(p, at, size):
    """An egg with three half sizes."""
    size = np.broadcast_to(np.asarray(size, np.float32), (3,))
    q = (p - v(*at))
    k0, k1 = length(q / size), length(q / (size * size))
    return k0 * (k0 - 1) / np.maximum(k1, 1e-6)


def bone(p, a, b, ra, rb, flat=(1, 1, 1)):
    """A rod with round ends of two sizes, squeezed along the axes."""
    flat = v(*flat)
    p, a, b = p / flat, v(*a) / flat, v(*b) / flat
    ab = b - a
    t = np.clip(((p - a) @ ab) / (ab @ ab), 0, 1)
    return (length(p - a - t[..., None] * ab) - (ra + (rb - ra) * t)) * flat.min()


def join(a, b, k):
    h = np.maximum(k - np.abs(a - b), 0) / k
    return np.minimum(a, b) - h * h * h * k / 6


def cut(a, b, k):
    """The part of a that is also in b."""
    return -join(-a, -b, k)


def near(value, middle, wide):
    return np.exp(-((value - middle) / wide) ** 2)


def soft(value, low, high):
    t = np.clip((value - low) / (high - low), 0, 1)
    return t * t * (3 - 2 * t)


def tower(p, rows, power=2.3):
    """Something with an oval cross section: rows of height, half width, half depth and how far forward."""
    rows = np.array(sorted(rows), np.float32)
    y = p[..., 1]

    def at(i):  # A smooth line through the rows.
        x, f = rows[:, 0], rows[:, i]
        n = np.clip(np.searchsorted(x, y) - 1, 0, len(x) - 2)
        t = np.clip((y - x[n]) / (x[n + 1] - x[n]), 0, 1)
        slope = np.gradient(f, x)
        w = x[n + 1] - x[n]
        return (2 * t**3 - 3 * t**2 + 1) * f[n] + (t**3 - 2 * t**2 + t) * w * slope[n] + (3 * t**2 - 2 * t**3) * f[n + 1] + (t**3 - t**2) * w * slope[n + 1]

    wide, deep, ahead = at(1), at(2), at(3)
    x, z = np.abs(p[..., 0]) / wide, np.abs(p[..., 2] - ahead) / deep
    r = (x**power + z**power) ** (1 / power)
    grow = np.sqrt((x / wide) ** 2 + (z / deep) ** 2) / np.maximum(r, 1e-4)  # So that it is about as far as it says.
    return (r - 1) / np.maximum(grow, 1 / np.maximum(wide, deep))


# ---- One person ---------------------------------------------------------------------------------------------------------------------------------------

class Body:
    def __init__(self, shoulders, hips, chest, waist, seat, arm, leg, is_woman):
        self.shoulders, self.hips, self.chest, self.waist, self.seat, self.arm, self.leg, self.is_woman = shoulders, hips, chest, waist, seat, arm, leg, is_woman
        self.shoulder = [v(s * shoulders, 1.435, -.012) for s in (-1, 1)]
        self.way = [v(s * np.sin(A), -np.cos(A), 0) for s in (-1, 1)]
        self.elbow = [self.shoulder[i] + .283 * self.way[i] for i in (0, 1)]
        self.wrist = [self.elbow[i] + .25 * self.way[i] for i in (0, 1)]
        self.thigh = [v(s * hips, .92, 0) for s in (-1, 1)]
        self.knee = [v(s * (hips + .003), .5, .006) for s in (-1, 1)]
        self.foot = [v(s * (hips + .005), .085, -.018) for s in (-1, 1)]
        self.has_ears = True
        self.parts = []  # Name, formula, color, size of a step, triangles near and far, box, how it hangs, and a tint.

    def joints(self):
        all_ = [None] * 13
        all_[TRUNK], all_[HEAD], all_[HIPS] = v(0, 1.06, 0), v(0, 1.535, -.005), v(0, .95, 0)
        for i in (0, 1):
            all_[1 + 4 * i], all_[2 + 4 * i], all_[3 + 4 * i], all_[4 + 4 * i], all_[11 + i] = self.thigh[i], self.knee[i], self.shoulder[i], self.elbow[i], self.foot[i]
        return all_

    def add(self, name, formula, color, step, near_, far, box, hang, tint=None):
        self.parts.append((name, formula, color, step, near_, far, box, hang, tint))

    # ---- Where it hangs

    def hang_trunk(self, p):
        return self.pair(p, HIPS, TRUNK, soft(p[:, 1], .98, 1.18))

    @staticmethod
    def pair(p, a, b, share):
        """The first joint holds what the share of the second leaves."""
        n = len(p)
        return np.broadcast_to(np.asarray(a), (n,)).copy(), np.broadcast_to(np.asarray(b), (n,)).copy(), 1 - share

    def hang_head(self, p):
        return self.pair(p, TRUNK, HEAD, soft(p[:, 1], 1.49, 1.57))

    def hang_top(self, p):
        """Clothes over the trunk and the arms, and maybe over the thighs."""
        side = (p[:, 0] > 0).astype(int)
        along = np.where(side == 1, (p - self.shoulder[1]) @ self.way[1], (p - self.shoulder[0]) @ self.way[0])
        out = np.abs(p[:, 0]) - self.shoulders
        # Across the shoulder: the cloth over the joint goes half with the arm.
        arm = soft(along + out * .55, -.035, .125) * soft(out, -.06, .02) * (p[:, 1] > .7)
        # Low between the arm and the body only the body counts.
        line = np.abs(p[:, 0]) - (self.shoulders + (1.435 - p[:, 1]) * np.tan(A))
        arm = arm * soft(line, -.125, -.035)
        fore = soft(along, .283 - .05, .283 + .05)
        upper = 3 + 4 * side
        a, b, w = self.hang_trunk(p)
        low = p[:, 1] < .93
        if low.any():  # A long coat swings with the legs, less in the middle.
            thigh = 1 + 4 * side
            sway = soft(.965 - p[:, 1], 0, .22) * .94 * soft(np.abs(p[:, 0]), -.01, .055)
            a[low], b[low], w[low] = HIPS, thigh[low], 1 - sway[low]
        some = arm > .003
        a[some], b[some], w[some] = TRUNK, upper[some], 1 - arm[some]
        far = some & (fore > .003) & (line > -.085)
        a[far], b[far], w[far] = upper[far], upper[far] + 1, 1 - fore[far]
        return a, b, w

    def hang_leg(self, p):
        side = (p[:, 0] > 0).astype(int)
        thigh = 1 + 4 * side
        a, b, w = self.pair(p, HIPS, thigh, soft(.965 - p[:, 1] + .35 * (np.abs(p[:, 0]) - self.hips) * (p[:, 1] > .8), -.02, .13))
        knee = soft(.5 - p[:, 1], -.055, .055)
        some = knee > .003
        a[some], b[some], w[some] = thigh[some], thigh[some] + 1, 1 - knee[some]
        ankle = soft(.1 - p[:, 1], -.02, .05) * .75
        some = ankle > .003
        a[some], b[some], w[some] = thigh[some] + 1, 11 + side[some], 1 - ankle[some]
        return a, b, w

    def hang_shoe(self, p):
        side = (p[:, 0] > 0).astype(int)
        return self.pair(p, 2 + 4 * side, 11 + side, soft(.16 - p[:, 1], 0, .07))

    def hang_hand(self, p):
        side = (p[:, 0] > 0).astype(int)
        return self.pair(p, 4 + 4 * side, 4 + 4 * side, 0 * p[:, 0])

    # ---- Head

    def head(self, p):
        q = p.copy()
        q[..., 0] = np.abs(q[..., 0])
        w = self.is_woman
        f = ball(q, (0, 1.703, -.010), (.0735, .088, .092))
        f = join(f, ball(q, (0, 1.652, .020), (.054 if w else .057, .088, .072)), .03)
        f = join(f, bone(q, (.031 if w else .038, 1.614, .014), (0, 1.580 if w else 1.577, .060 if w else .062), .021, .017 if w else .022), .04)
        f = join(f, bone(q, (0, 1.692, .074), (.036, 1.690, .064), .010 if w else .013, .010 if w else .012), .018)
        f = join(f, ball(q, (.036, 1.650, .054), (.021, .018, .019)), .025)
        f = join(f, ball(q, (0, 1.6175, .062), (.030, .019, .0225)), .014)
        f = cut(f, -ball(q, (.031, 1.6765, .098), (.018, .0100, .018)), .016)
        f = join(f, bone(q, (0, 1.684, .083), (0, 1.6475, .0965 if w else .100), .0058, .0078 if w else .0094), .012)
        f = join(f, ball(q, (.0095, 1.6440, .0895), (.0070, .0060, .0090)), .006)
        f = join(f, bone(q, (0, 1.6225, .0850), (.0245, 1.6180, .0755), .0056, .0030), .006)
        f = join(f, bone(q, (0, 1.6125, .0840), (.0205, 1.6158, .0760), .0066, .0032), .006)
        f = cut(f, -bone(q, (0, 1.6176, .0925), (.027, 1.6170, .0790), .0026, .0016), .002)
        # Lids around the eyes.
        eye = ball(q, (.031, 1.6745, .0755), .0142)
        open_ = np.abs(q[..., 1] - 1.6738) - .0043 * np.clip(1 - ((q[..., 0] - .031) / .0145) ** 2, 0, 1)
        f = join(f, cut(eye, -np.maximum(open_, .076 - q[..., 2]), .0015), .004)
        if not self.has_ears:
            return join(f, bone(p, (0, 1.42, -.018), (0, 1.60, -.008), .046, .044), .025)
        ear = cut(ball(q, (.079, 1.664, -.010), (.009, .030, .0185)), -ball(q, (.089, 1.667, -.006), (.008, .020, .011)), .004)
        f = join(f, ear, .006)
        f = join(f, bone(p, (0, 1.42, -.018), (0, 1.60, -.008), .046 if w else .054, .044 if w else .051), .025)
        return f

    def add_head(self):
        def tint(p):
            q = p.copy()
            q[:, 0] = np.abs(q[:, 0])
            lips = np.minimum(bone(q, (0, 1.6225, .0850), (.0245, 1.6180, .0755), .0056, .0030), bone(q, (0, 1.6125, .0840), (.0205, 1.6158, .0760), .0066, .0032))
            blush = .22 * near(length(q - v(.043, 1.643, .062)), 0, .022) + .2 * near(length(q - v(0, 1.647, .100)), 0, .016) + .15 * soft(q[:, 0], .078, .086)
            return np.clip(blush + (.95 if self.is_woman else .6) * soft(-lips, -.0014, .0006), 0, 1)

        self.add("head", self.head, SKIN, .0026, 6200, 500, ((-.1, 1.43, -.12), (.1, 1.81, .125)), self.hang_head, tint)

        def white(p):
            q = p.copy()
            q[..., 0] = np.abs(q[..., 0])
            return ball(q, (.031, 1.6745, .0755), .0128)

        def iris(p):
            q = p.copy()
            q[..., 0] = np.abs(q[..., 0])
            return np.maximum(ball(q, (.031, 1.6745, .0755), .0133), length(q[..., :2] - v(.0305, 1.6745)) - .0058)

        box = ((-.05, 1.655, .055), (.05, 1.695, .095))
        everywhere = lambda p: np.ones(len(p))  # The shader knows eyes by this.
        self.add("eyes", white, SHIRT, .0015, 500, 60, box, self.hang_head, everywhere)
        self.add("iris", iris, SHOES, .0009, 260, 40, ((-.04, 1.665, .08), (.04, 1.684, .092)), self.hang_head, everywhere)

        def brows(p):
            q = p.copy()
            q[..., 0] = np.abs(q[..., 0])
            thick = .0022 if self.is_woman else .0030
            return join(bone(q, (.012, 1.6950, .0835), (.033, 1.6990, .0795), thick, thick), bone(q, (.033, 1.6990, .0795), (.053, 1.6935, .0650), thick, .0016), .004)

        self.add("brows", brows, HAIR, .0016, 420, 50, ((-.06, 1.68, .055), (.06, 1.71, .095)), self.hang_head)

    def hair(self, kind):
        """short, long, bun, crop or old."""
        def shell(p, thick):
            return join(ball(p, (0, 1.703, -.010), (.0735 + thick, .088 + thick, .092 + thick)), ball(p, (0, 1.662, -.022), (.066 + thick * .6, .07, .068 + thick * .6)), .02)

        def line(p, forward):
            """How low the hair comes, from the neck over the ear to the forehead."""
            z = [-.1, -.055, -.028, -.012, .006, .022, .040, .062, .1]
            y = [1.592, 1.600, 1.640, 1.692, 1.668, 1.684, 1.728, 1.750 - forward, 1.752 - forward]
            return np.interp(p[..., 2], z, y) - p[..., 1]

        def thin(p, forward=0.0):
            """Hair gets thinner toward its edge."""
            return .010 * (1 - soft(-line(p, forward), 0, .034))

        def strands(p, many, deep):
            turn = np.arctan2(p[..., 0], p[..., 2] + .01)
            wave = np.sin(turn * many + 3 * np.sin(p[..., 1] * 55) + 1.5 * np.sin(p[..., 1] * 23 + turn * 5)) + .6 * np.sin(turn * many * 2.3 + p[..., 1] * 90)
            return wave * deep

        def short(p):
            f = shell(p, .013) - .012 * soft(p[..., 1], 1.72, 1.79)
            f = join(f, bone(p, (-.045, 1.772, .058), (.038, 1.782, .062), .020, .024, (1, .8, 1)), .025)
            part = p[..., 0] + .034  # The parting.
            f = f + .006 * near(part, 0, .005) * soft(p[..., 1], 1.75, 1.78) * soft(p[..., 2], -.04, .02)
            comb = np.sin((p[..., 2] * 1.0 + p[..., 0] * .5) * 210 + 2.2 * np.sin(p[..., 0] * 70)) * .0011 * soft(p[..., 1], 1.72, 1.76)
            return cut(f + strands(p, 34, .0007) + comb + thin(p), line(p, 0), .004)

        def crop(p):
            f = shell(p, .017)
            curls = .0032 * np.sin(p[..., 0] * 230 + 1.3 * np.sin(p[..., 1] * 190)) * np.sin(p[..., 1] * 210 + np.sin(p[..., 2] * 170)) * np.sin(p[..., 2] * 220 + np.sin(p[..., 0] * 160))
            return cut(f + curls + thin(p) * 1.1, line(p, 0), .004)

        def old(p):
            top = soft(p[..., 1], 1.715, 1.765)
            f = shell(p, .012) + .005 * top
            back = line(p, -.022)
            return cut(f + strands(p, 30, .0009) + thin(p, -.022) * .7, back, .004)

        def long_(p):
            f = shell(p, .015) - .006 * soft(p[..., 1], 1.73, 1.79)
            face = np.maximum(np.abs(p[..., 0]) - .066 - .02 * soft(p[..., 1], 1.60, 1.5), .020 - p[..., 2])  # Open in front.
            high = p[..., 1] - (1.768 - 9.0 * (p[..., 0] + .012) ** 2)
            f = cut(f, -np.maximum(face, high), .008)
            q = p.copy()
            q[..., 0] = np.abs(q[..., 0])
            fall = tower(p, [(1.36, .085, .022, -.088), (1.42, .104, .036, -.082), (1.50, .102, .046, -.066), (1.58, .090, .060, -.048), (1.66, .086, .070, -.034), (1.74, .076, .070, -.022)], 2.2)
            fall = cut(cut(fall, 1.385 + .012 * np.sin(p[..., 0] * 60) - p[..., 1], .012), p[..., 1] - 1.735, .03)
            f = join(f, fall, .02)
            f = join(f, bone(q, (.066, 1.735, .030), (.080, 1.62, .018), .016, .021, (1, 1, 1.3)), .022)
            f = join(f, bone(q, (.080, 1.62, .018), (.094, 1.455, .020), .021, .012, (.8, 1, 1.6)), .02)
            turn = np.arctan2(p[..., 0], p[..., 2] + .05)
            f = f + .0016 * np.sin(turn * 26 + 1.8 * np.sin(p[..., 1] * 24)) + .0008 * np.sin(turn * 61 + 2 * np.sin(p[..., 1] * 31))
            return f + .005 * near(p[..., 0] + .012, 0, .004) * soft(p[..., 1], 1.755, 1.785)

        def bun(p):
            f = shell(p, .010)
            f = cut(f + strands(p, 30, .0007) + thin(p) * .7, line(p, 0), .004)
            knot = ball(p, (0, 1.752, -.118), (.040, .036, .034)) + .0022 * np.sin(np.arctan2(p[..., 0], p[..., 1] - 1.752) * 5 + p[..., 2] * 160)
            return join(f, knot, .012)

        box = ((-.13, 1.36, -.16), (.13, 1.84, .13)) if kind == "long" else ((-.115, 1.56, -.17), (.115, 1.84, .125))
        self.add("hair", dict(short=short, long=long_, bun=bun, crop=crop, old=old)[kind], HAIR, .0032, 5200, 500, box, self.hang_top_hair)

    def hang_top_hair(self, p):
        return self.pair(p, TRUNK, HEAD, soft(p[:, 1], 1.36, 1.56))

    # ---- Hands

    def add_hands(self):
        size = .9 if self.is_woman else 1

        def hands(p):
            best = None
            for i, s in enumerate((-1, 1)):
                d, inward = self.way[i], v(-s * np.cos(A), -np.sin(A), 0)
                q = p - self.wrist[i]
                u = np.stack([q @ d, q[..., 2], q @ inward], -1) / size
                f = bone(u, (-.035, -.002, 0), (.015, 0, 0), .024, .025, (1, 1, .74))
                f = join(f, ball(u, (.052, .000, .001), (.050, .041, .0165)), .02)
                f = join(f, ball(u, (.032, .024, .009), (.030, .017, .015)), .012)
                for n in range(4):
                    z, long_ = .0285 - .0188 * n, (.92, 1.0, .95, .76)[n]
                    a, b, c, e = (.084, z, .001), (.084 + .040 * long_, z * 1.03, .010), (.084 + .064 * long_, z * 1.02, .026), (.084 + .074 * long_, z, .042)
                    finger = join(bone(u, a, b, .0098, .0090), join(bone(u, b, c, .0088, .0080), bone(u, c, e, .0080, .0066), .003), .003)
                    f = join(f, finger, .005)
                thumb = join(bone(u, (.018, .030, .010), (.050, .050, .018), .0130, .0108), bone(u, (.050, .050, .018), (.080, .050, .025), .0104, .0080), .004)
                f = join(f, thumb, .010) * size
                best = f if best is None else np.minimum(best, f)
            return best

        x = float(self.wrist[1][0])
        self.add("hands", hands, SKIN, .0030, 2600, 160, ((-x - .17, .72, -.07), (x + .17, 1.04, .09)), self.hang_hand)

    # ---- Clothes

    def torso(self, p, more=0.0):
        c, w, s = self.chest, self.waist, self.seat
        rows = [(.60, s + .010, .118 + more * 0, 0), (.80, s + .010, .122, -.002), (.90, s + .006, .121, -.006), (1.00, (s + w) / 2 + .004, .110, -.002), (1.10, w, .102, .004), (1.20, (w + c) / 2 + .006, .110, .008), (1.31, c, .120, .006), (1.40, c + .004, .104, -.006), (1.47, c - .02, .080, -.014)]
        return tower(p, [(y, a + more, b + more, z) for y, a, b, z in rows])

    def top(self, p, low, flare=0.0, more=0.0, sleeve=.235, loose=1.0, folds=1.0):
        """A jacket, a coat or a sweater: the trunk, the shoulders and the sleeves."""
        s = self.shoulders
        body = self.torso(p, more)
        body = body - flare * soft(p[..., 1], 1.02, low)
        if self.is_woman:
            q = p.copy()
            q[..., 0] = np.abs(q[..., 0])
            body = join(body, ball(q, (.062, 1.292, .078), (.060, .058, .054)) - more, .045)
        body = cut(body, p[..., 1] - 1.462, .05)
        q = p.copy()
        q[..., 0] = np.abs(q[..., 0])
        body = join(body, bone(q, (.03, 1.478, -.022), (s - .012, 1.442, -.014), .042 + more, .046 * self.arm + more * .5, (1, 1, 1)), .055)
        for i, side in enumerate((-1, 1)):
            a, b, c = self.shoulder[i], self.elbow[i], self.wrist[i]
            r = self.arm * loose
            limb = join(bone(p, a, b, .060 * r, .047 * r, (1, 1, 1.05)), bone(p, b, b + (c - b) * 1.2, .047 * r, .034 * r, (1, 1, 1.05)), .02)
            along = (p - a) @ self.way[i]
            across = (p[..., 0] - a[0]) * np.cos(A) + (p[..., 1] - a[1]) * np.sin(A) * side
            turn = np.arctan2(p[..., 2] - a[2], across * side)
            wave = np.sin(along * 95 + turn * 1.6 + 1.7 * np.sin(turn * 2 + 1)) * near(along, .285, .065) * (.6 + .4 * np.sin(turn))
            wave += .8 * np.sin(along * 70 - turn * 2 + 1) * near(along, .10, .07) + .8 * np.sin(along * 120 + turn * 1.3) * near(along, .283 + sleeve - .05, .045)
            limb = limb + .0030 * folds * wave
            limb = cut(limb, along - (.283 + sleeve), .004)
            body = join(body, limb, .030)
        # Pulled from the button to the sides, and hanging from the shoulders.
        y, x = p[..., 1], p[..., 0]
        front = soft(p[..., 2], -.02, .06)
        pull = np.sin((y - 1.08) * 90 + np.abs(x) * 38) * near(y, 1.09, .075) * soft(np.abs(x), .02, .09)
        back = np.sin(np.abs(x) * 60 + y * 22) * near(y, 1.33, .10) * soft(np.abs(x), .06, .13)
        hang = np.sin(np.arctan2(x, p[..., 2]) * 7 + 1.2 * np.sin(y * 11)) * soft(.93 - y, 0, .25)
        body = body + folds * (.0022 * pull * front + .0022 * back + .0060 * hang)
        return cut(body, low + .006 * np.sin(np.arctan2(x, p[..., 2]) * 3) - y, .006)

    def opening(self, p, bottom, wide):
        """Below zero in the V in front, where the shirt shows."""
        half = (p[..., 1] - bottom) * wide
        return np.maximum(np.maximum(np.abs(p[..., 0]) - np.minimum(half, .062), bottom - p[..., 1]), .01 - p[..., 2])

    def add_jacket(self, low, bottom, wide=.235, flare=0.0, more=.006, buttons=(1.10, 1.01), color=COAT, folds=1.0, belt=None, long_=False):
        def jacket(p):
            f = self.top(p, low, flare, more, folds=folds)
            hole = self.opening(p, bottom, wide)
            x, y = np.abs(p[..., 0]), p[..., 1]
            front = soft(p[..., 2], .0, .03)
            # Lapels that get broader up to a notch, and a collar that goes round the neck.
            edge = (x - np.minimum((y - bottom) * wide, .062)) * front
            broad = np.interp(y, [bottom, bottom + .06, 1.335, 1.345, 1.352, 1.362, 1.47], [.004, .030, .068, .066, .026, .046, .040])
            lapel = soft(edge, -.002, .003) * (1 - soft(edge, broad - .006, broad)) * soft(y, bottom, bottom + .02) * front
            f = f - .0062 * lapel
            f = f + .0022 * near(edge, broad + .001, .0035) * front * soft(y, bottom + .01, bottom + .04)
            ring = np.sqrt(p[..., 0] ** 2 + (p[..., 2] + .014) ** 2)
            collar = np.maximum(np.abs(ring - .071 - (1.50 - y) * .35) - .0065, np.abs(y - 1.476 + p[..., 2] * .28) - .042)
            f = join(f, np.maximum(collar, p[..., 2] - .035), .008)
            closes = p[..., 0] - .012
            f = f + .0035 * near(closes, 0, .0035) * front * soft(bottom + .005 - y, 0, .01)  # One side lies over the other.
            f = f + .0030 * near(p[..., 0], 0, .003) * soft(-p[..., 2], .02, .04) * soft(low + (.35 if long_ else .22) - y, 0, .02)
            pocket = np.maximum(np.abs(x - .105) - .058, np.abs(y - (low + .20 if not long_ else .93) + (x - .1) * .10) - .021)
            f = f - .0036 * (1 - soft(pocket, -.003, .001)) * front
            breast = np.maximum(np.abs(p[..., 0] + .088) - .040, np.abs(y - 1.275 - (p[..., 0] + .088) * .12) - .009)
            f = f - .0028 * (1 - soft(breast, -.003, .001)) * front
            f = cut(f, -np.maximum(hole, -(f + .024)), .003)
            neck = np.maximum(np.sqrt(p[..., 0] ** 2 + (p[..., 2] + .016) ** 2) - .062, 1.40 - y)
            return cut(f, -neck, .004)

        reach = float(self.wrist[1][0]) + .06
        self.add("top", jacket, color, .0046 if not long_ else .0052, 13000, 900, ((-reach, low - .02, -.2), (reach, 1.54, .22)), self.hang_top)
        if buttons:
            def studs(p):
                f = None
                for y in buttons:
                    front = self.front(y, more, flare, low)
                    one = ball(p, (.0, y, front + .002), (.0085, .0085, .004))
                    f = one if f is None else np.minimum(f, one)
                return f
            self.add("buttons", studs, SHOES, .0022, 200, 0, ((-.02, min(buttons) - .02, .06), (.02, max(buttons) + .02, .24)), self.hang_top)
        if belt:
            def strap(p):
                f = np.maximum(np.abs(self.top(p, low, flare, more + .003, folds=0) + .003) - .0052, np.abs(p[..., 1] - belt) - .021)
                f = np.maximum(f, np.abs(p[..., 0]) - .19)
                front = self.front(belt, more, flare, low)
                buckle = np.maximum(np.maximum(np.abs(p[..., 0]) - .026, np.abs(p[..., 1] - belt) - .026), np.abs(p[..., 2] - front - .008) - .005)
                return np.minimum(f, buckle)
            self.add("belt", strap, ACCENT, .0045, 900, 120, ((-.2, belt - .04, -.16), (.2, belt + .04, .19)), self.hang_top)

    def front(self, y, more, flare, low):
        z = np.linspace(.05, .22, 300, dtype=np.float32)
        p = np.stack([0 * z, 0 * z + y, z], -1)
        f = self.top(p, low, flare, more, folds=0)
        return float(z[np.argmin(np.abs(f))])

    def add_shirt(self, tie):
        def shirt(p):
            f = cut(self.torso(p, -.010), p[..., 1] - 1.475, .02)
            f = join(f, bone(p, (-.09, 1.445, -.018), (.09, 1.445, -.018), .036, .036), .04)
            f = f + .0016 * near(p[..., 0] - .012, 0, .0025)
            y = p[..., 1] + p[..., 2] * .30
            ring = np.sqrt(p[..., 0] ** 2 + (p[..., 2] + .012) ** 2 * 1.05)
            band = np.maximum(np.abs(ring - .0635 - (1.525 - y) * .12) - .0036, np.abs(y - 1.500) - .024)
            wing = np.maximum(np.abs(ring - .0690 - (1.525 - y) * .42) - .0034, np.maximum(y - 1.523, 1.492 - .030 * soft(p[..., 2], .02, .05) * soft(np.abs(p[..., 0]), .010, .035) - y))
            gap = np.maximum(np.abs(p[..., 0]) - (1.518 - y) * .42 - .002, .03 - p[..., 2])
            return join(f, cut(np.minimum(band, wing), -gap, .003), .003)

        self.add("shirt", shirt, SHIRT, .0040, 2600, 160, ((-.15, 1.10, -.10), (.15, 1.55, .16)), self.hang_top)
        # The ends of the sleeves.
        def cuffs(p):
            f = None
            for i in (0, 1):
                along = (p - self.wrist[i]) @ self.way[i]
                one = np.maximum(bone(p, self.elbow[i], self.wrist[i] + .05 * self.way[i], .040 * self.arm, .0315 * self.arm), np.abs(along + .012) - .016)
                f = one if f is None else np.minimum(f, one)
            return f
        x = float(self.wrist[1][0])
        self.add("cuffs", cuffs, SHIRT, .0035, 500, 0, ((-x - .06, .93, -.06), (x + .06, 1.06, .05)), self.hang_hand)
        if tie:
            def tied(p):
                x, y = np.abs(p[..., 0]), p[..., 1]
                half = np.interp(y, [1.06, 1.12, 1.42, 1.455, 1.462, 1.490, 1.50], [.040, .038, .021, .015, .016, .021, .018])
                out = np.interp(y, [1.06, 1.44, 1.462, 1.485, 1.50], [.006, .007, .012, .013, .008])
                f = self.torso(p, -.010)
                f = np.where(y > 1.42, np.minimum(f, bone(p, (0, 1.42, .072), (0, 1.505, .048), .012, .010)), f)
                return np.maximum(np.maximum(f - out, -f - .02), np.maximum(x - half, np.maximum(y - 1.500 , .05 - p[..., 2])))
            self.add("tie", tied, ACCENT, .0032, 700, 60, ((-.05, 1.08, .03), (.05, 1.52, .16)), self.hang_top)

    def add_trousers(self, wide=1.0, hem=.055, crease=True, under=1.09):
        """Under a long coat they begin lower, so that no leg comes through it."""
        def trousers(p):
            s = self.seat
            f = tower(p, [(.80, s, .100, -.008), (.90, s, .112, -.010), (.98, s - .006, .106, -.004), (1.06, s - .014, .098, 0), (1.12, s - .02, .095, .002)])
            f = cut(cut(f, .855 - p[..., 1], .05), p[..., 1] - 1.09, .01)
            for i, side in enumerate((-1, 1)):
                a, k, e = self.thigh[i], self.knee[i], self.foot[i]
                r = self.leg * wide
                limb = join(bone(p, a + v(0, -.03, -.004), k, .089 * self.leg, .061 * r, (1, 1, 1.10)), bone(p, k, e + v(0, -.06, .012), .060 * r, .050 * r, (1, 1, 1.12)), .04)
                limb = join(limb, ball(p, (e[0], .345, -.030), (.047 * r, .11, .047 * r)), .04)  # The calf.
                y, z = p[..., 1], p[..., 2]
                turn = np.arctan2(p[..., 0] - a[0], z)
                wave = np.sin(y * 85 + 1.4 * np.sin(turn * 2)) * near(y, .50, .055) * (.7 - .5 * np.cos(turn)) + 1.3 * np.sin(y * 115 + turn * 1.2) * near(y, .115, .05) + .8 * np.sin(y * 60 + np.abs(turn) * 3) * near(y, .80, .06) * soft(np.cos(turn), -.2, .6)
                limb = limb + .0030 * wave
                if crease:
                    limb = limb - .0035 * near(p[..., 0] - a[0], 0, .006) * soft(np.abs(z), .02, .04) * soft(.9 - y, 0, .1)
                f = join(f, limb, .022)
            f = cut(f, p[..., 1] - under, .002)
            return cut(f, hem + .012 * soft(p[..., 2], -.02, .06) - p[..., 1], .004)

        x = self.hips + .13
        self.add("trousers", trousers, TROUSERS, .0055, 4600, 500, ((-x - .02, hem - .02, -.15), (x + .02, 1.12, .16)), self.hang_leg)

    def add_shoes(self, sole=None, boot=0.0, size=1.0):
        def upper(p):
            f = None
            for i, side in enumerate((-1, 1)):
                e = self.foot[i]
                q = p - v(e[0], 0, e[2])
                q = np.stack([q[..., 0] - side * .10 * np.maximum(q[..., 2], 0), q[..., 1], q[..., 2]], -1) / size
                one = bone(q, (0, .042, -.030), (0, .040, .070), .036, .040, (1, 1, 1.05))
                one = join(one, ball(q, (side * .002, .028, .128), (.043, .032, .062)), .03)
                one = join(one, bone(q, (0, .055, .010), (0, .095 + boot, -.008), .037, .036 + boot * .06, (1, 1, 1.15)), .03)
                one = one + .0016 * near(q[..., 2], .102, .004) * soft(q[..., 1], .02, .05)
                laces = near((q[..., 2] - .035) % .013, .0065, .003) * (np.abs(q[..., 0]) < .018) * soft(q[..., 2], .030, .034) * soft(.092 - q[..., 2], 0, .004) * soft(q[..., 1], .055, .065)
                one = one - .0022 * laces
                one = cut(one, .012 - q[..., 1], .003) * size
                f = one if f is None else np.minimum(f, one)
            return f

        def under(p):
            f = None
            for i, side in enumerate((-1, 1)):
                e = self.foot[i]
                q = p - v(e[0], 0, e[2])
                q = np.stack([q[..., 0] - side * .10 * np.maximum(q[..., 2], 0), q[..., 1], q[..., 2]], -1) / size
                flat = np.stack([q[..., 0], 0 * q[..., 1], q[..., 2]], -1)
                one = join(bone(flat, (0, 0, -.032), (0, 0, .065), .037, .041), ball(flat, (side * .002, 0, .128), (.0455, .05, .064)), .03)
                arch = np.where((q[..., 2] > .0) & (q[..., 2] < .045) & (sole is None), .010, 0.0)
                one = np.maximum(np.maximum(one, q[..., 1] - (.017 if sole is None else .024)), arch - q[..., 1]) * size
                f = one if f is None else np.minimum(f, one)
            return f

        x = self.hips + .11
        self.add("shoes", upper, SHOES, .0036, 2400, 220, ((-x, -.01, -.09), (x, .17 + boot, .20)), self.hang_shoe)
        self.add("soles", under, SHOES if sole is None else sole, .0036, 900, 100, ((-x, -.01, -.09), (x, .04, .20)), self.hang_shoe)

    # ---- To triangles

    def build(self):
        everything = [part[1] for part in self.parts]
        boxes = [part[6] for part in self.parts]

        def world(p):
            f = np.full(len(p), 1.0, np.float32)
            for formula, (low, high) in zip(everything, boxes):
                close = ((p > v(*low) - .09) & (p < v(*high) + .09)).all(-1)
                if close.any():
                    f[close] = np.minimum(f[close], formula(p[close]))
            return f

        levels = []
        meshes = []
        for name, formula, color, step, near_, far, (low, high), hang, tint in self.parts:
            axes = [np.arange(low[k], high[k] + step, step, dtype=np.float32) for k in range(3)]
            field = np.empty([len(a) for a in axes], np.float32)
            y, z = np.meshgrid(axes[1], axes[2], indexing="ij")
            for n, x in enumerate(axes[0]):
                field[n] = formula(np.stack([np.full_like(y, x), y, z], -1))
            field = np.pad(field, 1, constant_values=.05)
            corners, faces, _, _ = measure.marching_cubes(field, 0, spacing=(step,) * 3)
            meshes.append((corners.astype(np.float32) + v(*low) - step, faces.astype(np.int64)))
        for level in (0, 1):
            all_ = []
            for (name, formula, color, step, near_, far, box, hang, tint), (corners, faces) in zip(self.parts, meshes):
                goal = (near_, far)[level]
                if goal == 0:
                    continue
                if len(faces) > goal:
                    corners_, faces_ = fast_simplification.simplify(corners, faces.astype(np.int32), target_count=goal, agg=4)
                else:
                    corners_, faces_ = corners, faces
                corners_ = corners_.astype(np.float32)
                e = step * .6
                normal = np.stack([formula(corners_ + e * v(*w)) - formula(corners_ - e * v(*w)) for w in ((1, 0, 0), (0, 1, 0), (0, 0, 1))], -1)
                normal /= np.maximum(length(normal), 1e-6)[:, None]
                # Outward faces go round the way Unity wants them.
                a, b, c = (corners_[faces_[:, k]] for k in range(3))
                turned = np.einsum("ij,ij->i", np.cross(b - a, c - a), normal[faces_[:, 0]] + normal[faces_[:, 1]] + normal[faces_[:, 2]]) < 0
                faces_ = np.where(turned[:, None], faces_[:, [0, 2, 1]], faces_)
                dark = np.zeros(len(corners_))
                for far_, share in ((.008, .34), (.022, .34), (.055, .36)):
                    dark += share * np.clip((far_ - world(corners_ + normal * far_)) / far_, 0, 1)
                light = np.clip(1 - 1.05 * dark, .12, 1)
                j, k, w = hang(corners_)
                all_.append((corners_, normal, np.full(len(corners_), color), j, k, w, light, tint(corners_) if tint else np.zeros(len(corners_)), faces_))
                if level == 0:
                    print("  %-9s %6d triangles" % (name, len(faces_)))
            start, faces = 0, []
            for one in all_:
                faces.append(one[-1] + start)
                start += len(one[0])
            levels.append([np.concatenate([one[n] for one in all_]) for n in range(8)] + [np.concatenate(faces)])
            print("  level", level, start, "corners", sum(len(f) for f in faces), "triangles")
        return levels


def suit():
    b = Body(.176, .090, .168, .146, .162, 1.0, 1.0, False)
    b.add_head(); b.hair("short"); b.add_hands(); b.add_shirt(True)
    b.add_jacket(.795, 1.115, flare=.008)
    b.add_trousers(); b.add_shoes()
    return b


def lady():
    b = Body(.150, .084, .140, .116, .150, .82, .86, True)
    b.has_ears = False; b.add_head(); b.hair("long"); b.add_hands(); b.add_shirt(False)
    b.add_jacket(.50, 1.20, wide=.26, flare=.045, more=.008, buttons=None, belt=1.075, long_=True)
    b.add_trousers(.88, .07, False, .60); b.add_shoes(boot=.05, size=.90)
    return b


def student():
    b = Body(.172, .089, .166, .150, .158, 1.10, .96, False)
    b.add_head(); b.hair("crop"); b.add_hands()

    def shirt(p):
        f = cut(b.torso(p, -.008), p[..., 1] - 1.47, .02)
        ring = np.sqrt(p[..., 0] ** 2 + (p[..., 2] + .012) ** 2)
        return join(join(f, bone(p, (-.09, 1.445, -.018), (.09, 1.445, -.018), .038, .038), .04), np.maximum(np.abs(ring - .067) - .006, np.abs(p[..., 1] - 1.492 + p[..., 2] * .35) - .013), .008)
    b.add("shirt", shirt, SHIRT, .0045, 1500, 120, ((-.15, 1.20, -.12), (.15, 1.54, .16)), b.hang_top)

    def jacket(p):
        f = b.top(p, .905, 0, .012, sleeve=.240, loose=1.10, folds=1.5)
        x, y, front = p[..., 0], p[..., 1], soft(p[..., 2], .0, .03)
        f = f + .012 * soft(y, .955, .945) * (1 - soft(y, .915, .905)) * .5 - .0006 * np.sin(np.arctan2(x, p[..., 2]) * 90) * (y < .945)  # Knitted at the bottom.
        f = f - .004 * near(x, 0, .009) * front + .004 * near(x, 0, .0025) * front
        hood = np.maximum(ball(p, (0, 1.468, -.085), (.105, .062, .062)), -ball(p, (0, 1.505, -.060), (.070, .050, .050)))
        f = join(f, hood, .02)
        ring = np.sqrt(x ** 2 + (p[..., 2] + .014) ** 2)
        f = join(f, np.maximum(np.abs(ring - .080 - (1.50 - y) * .3) - .009, np.abs(y - 1.492 + p[..., 2] * .30) - .030), .012)
        pocket = np.maximum(np.abs(np.abs(x) - .115 - (y - 1.03) * .25) - .005, np.abs(y - 1.03) - .065)
        f = f + .004 * (1 - soft(pocket, -.003, .002)) * front
        f = cut(f, -np.maximum(b.opening(p, 1.33, .42), -(f + .028)), .004)
        return cut(f, -np.maximum(ring - .070, 1.40 - y), .004)
    reach = float(b.wrist[1][0]) + .07
    b.add("top", jacket, COAT, .0055, 9500, 900, ((-reach, .88, -.2), (reach, 1.56, .22)), b.hang_top)

    def bag(p):
        q = p - v(0, 1.235, -.195)
        box = np.abs(q) - v(.118, .175, .052)
        f = length(np.maximum(box, 0)) + np.minimum(box.max(-1), 0) - .032
        pocket = np.abs(p - v(0, 1.145, -.272)) - v(.085, .070, .014)
        f = join(f, length(np.maximum(pocket, 0)) + np.minimum(pocket.max(-1), 0) - .016, .012)
        f = f + .0028 * near(p[..., 1] - 1.34 + 1.2 * p[..., 0] ** 2, 0, .004) * soft(-p[..., 2], .2, .22)
        body = b.top(p, .905, 0, .012, folds=0)
        x = np.abs(p[..., 0])
        strap = np.maximum(np.abs(body - .004) - .0065, np.abs(x - .098 - .028 * soft(1.36 - p[..., 1], 0, .25)) - .023)
        strap = np.maximum(strap, 1.10 - p[..., 1])
        return join(f, strap, .006)
    b.add("bag", bag, ACCENT, .0055, 3000, 320, ((-.18, 1.0, -.32), (.18, 1.52, .17)), b.hang_trunk)
    b.add_trousers(1.03, .05, False); b.add_shoes(sole=SHIRT, size=1.04)
    return b


def casual():
    b = Body(.150, .085, .140, .118, .152, .80, .88, True)
    b.add_head(); b.hair("bun"); b.add_hands()

    def sweater(p):
        f = b.top(p, .875, .004, .010, sleeve=.243, loose=1.06, folds=1.3)
        x, y = p[..., 0], p[..., 1]
        turn = np.arctan2(x, p[..., 2])
        f = f - .0006 * np.sin(turn * 80) * (y < .925) + .004 * (y < .925)
        ring = np.sqrt(x ** 2 + (p[..., 2] + .012) ** 2)
        f = cut(f, -np.maximum(ring - .060, 1.40 - y), .004)
        return join(f, np.maximum(np.abs(ring - .0625) - .0075, np.abs(y - 1.478 + p[..., 2] * .32) - .040) - .0010 * np.sin(turn * 44), .010)
    reach = float(b.wrist[1][0]) + .06
    b.add("top", sweater, COAT, .0052, 8000, 800, ((-reach, .85, -.2), (reach, 1.55, .22)), b.hang_top)

    def purse(p):
        """On a long strap from the left shoulder to the right hip."""
        q = p - v(.178, .90, .035)
        box = np.abs(q) - v(.028, .070, .100)
        f = length(np.maximum(box, 0)) + np.minimum(box.max(-1), 0) - .016
        f = f + .003 * near(q[..., 1] - .012, 0, .004)
        body = b.top(p, .875, .004, .010, folds=0)
        lies = p[..., 1] - 1.20 + (p[..., 0] - .015) * 1.75
        strap = np.maximum(np.maximum(np.abs(body - .003) - .0045, np.abs(lies) / 2.0 - .0095), .93 - p[..., 1])
        return np.minimum(f, np.maximum(strap, np.abs(p[..., 0]) - .165))
    b.add("purse", purse, ACCENT, .0045, 2400, 240, ((-.2, .78, -.18), (.24, 1.52, .20)), b.hang_trunk)
    b.add_trousers(.93, .06, False); b.add_shoes(sole=SHIRT, size=.90)
    return b


def elder():
    b = Body(.174, .090, .170, .160, .166, 1.02, 1.0, False)
    b.add_head(); b.hair("old"); b.add_hands(); b.add_shirt(False)
    b.add_jacket(.56, 1.16, wide=.25, flare=.026, more=.012, buttons=(1.13, 1.02, .91), long_=True)

    def scarf(p):
        x, y, z = p[..., 0], p[..., 1], p[..., 2]
        ring = np.sqrt(x ** 2 + (z + .012) ** 2)
        wave = .0035 * np.sin(np.arctan2(x, z) * 9 + y * 160)
        f = np.sqrt((ring - .080) ** 2 + ((y - 1.494 + z * .42) * .52) ** 2) - .0165 + wave
        body = b.top(p, .56, .026, .012, folds=0)
        ends = np.maximum(np.maximum(np.abs(body - .002) - .008, np.abs(np.abs(x) - .040 + (1.42 - y) * .02) - .030), np.maximum(1.17 - y, np.maximum(y - 1.47, -z)))
        return join(f, ends + .002 * np.sin(x * 260), .012)
    b.add("scarf", scarf, ACCENT, .0042, 2600, 260, ((-.13, 1.15, -.13), (.13, 1.56, .18)), b.hang_trunk)
    b.add_trousers(under=.66); b.add_shoes()
    return b


def main(path):
    kinds = [suit, lady, student, casual, elder]
    if len(sys.argv) > 2:  # Only some of them, to look at.
        kinds = [kind for kind in kinds if kind.__name__ in sys.argv[2:]]
    out = bytearray(struct.pack("<4sBB", b"WLK1", len(kinds), 2))
    for kind in kinds:
        print(kind.__name__)
        body = kind()
        for joint in body.joints():
            out += struct.pack("<3f", *joint)
        for places, normals, color, a, b, share, light, tint, faces in body.build():
            n = len(places)
            assert n < 65536
            out += struct.pack("<II", n, faces.size)
            corner = np.zeros(n, dtype=[("p", "<i2", 3), ("n", "i1", 3), ("c", "u1"), ("a", "u1"), ("b", "u1"), ("w", "u1"), ("l", "u1"), ("t", "u1"), ("x", "u1")])
            corner["p"], corner["n"] = np.round(places * 10000), np.round(normals * 127)
            corner["c"], corner["a"], corner["b"] = color, a, b
            corner["w"], corner["l"], corner["t"] = np.round(share * 255), np.round(light * 255), np.round(tint * 255)
            out += corner.tobytes() + faces.astype("<u2").tobytes()
    with open(path, "wb") as file:
        file.write(out)
    print(len(out), "bytes")


if __name__ == "__main__":
    main(sys.argv[1])
