"""
What the state of New Jersey has sunk on Barnegat Light Reef since 1995: tanks, armoured carriers, boats, a barge, a tug, reef balls and concrete, at the places the state gives for them.
Source: the reef chart and list of drops of the New Jersey Department of Environmental Protection. Its positions are good to about 15 m; things given the same place lie side by side here.
Builds the models, and writes Assets/_Project/Scripts/Core/Sunken.g.cs, so that the game's shapes and places can't drift away from them: python sunken.py
"""
import math, os, sys, types
import numpy as np
if __name__ == '__main__': sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); sys.modules.setdefault('openvdb', types.ModuleType('openvdb'))
from lvlib import *

# number on the state's list, kind, metres east and north of the middle of the wrecks
LIST = """
0 vessel 584 745; 26 vessel 442 -482; 27 apc 316 -705; 28 apc 302 -705; 29 apc 242 -502; 30 apc 142 -448; 31 apc 43 -505; 32 apc 45 -690; 33 vessel -399 -602; 40 apc 320 220; 41 tank 93 125; 42 apc
176 366; 43 tank 193 145; 44 tank 48 291; 45 tank 262 330; 46 apc 106 181; 47 apc 179 71; 56 apc 510 -185; 57 apc 424 -93; 58 tank 409 -38; 59 apc 210 -151; 60 apc 312 -317; 61 apc 496 -222; 62 apc
394 -20; 63 apc 364 -1167; 64 apc 435 -1148; 65 apc 391 -1000; 66 apc 304 -872; 67 apc 433 -944; 68 apc 363 -1130; 69 apc -98 604; 70 apc -98 604; 71 apc -98 585; 72 apc -84 604; 73 apc -98 567; 74
apc 374 517; 75 apc 416 573; 76 apc 430 628; 77 apc 472 684; 78 apc 529 685; 79 apc -49 -6; 80 apc -63 12; 81 apc -63 31; 82 apc -35 13; 83 apc -34 -24; 84 apc -4 -135; 85 apc -171 -562; 86 apc -256
-637; 87 apc -242 -600; 88 apc -228 -600; 89 apc -93 -1172; 90 apc -107 -1228; 91 apc -121 -1209; 92 tank -121 -1209; 93 tank -277 -1285; 94 tank -292 -1285; 95 tank -292 -1285; 101 apc -202 -341; 102
apc -345 -342; 103 apc -157 -525; 104 apc -157 -525; 105 apc -101 -414; 106 apc -337 231; 107 apc -151 233; 108 apc -152 344; 109 ball 273 -687; 110 ball -67 382; 111 ball 514 796; 112 ball 2 -746;
113 ball 16 -653; 114 ball -20 31; 115 ball 101 680; 116 ball -165 159; 117 ball -270 -656; 118 ball -171 788; 119 ball -285 750; 120 ball -312 583; 121 ball 413 -389; 122 ball 417 -759; 123 ball 547
352; 124 ball 648 -997; 125 ball -266 -1007; 126 ball -210 -933; 127 ball -37 -1097; 128 ball 77 -1004; 129 ball 201 718; 130 ball 370 -371; 131 ball 285 830; 132 ball 21 -1189; 133 ball 336 -1186;
134 ball 464 -1166; 135 vessel 217 -780; 136 concrete -277 10; 137 concrete 0 753; 138 concrete 573 574; 139 concrete 577 204; 140 concrete 364 109; 141 concrete 579 19; 142 concrete 283 -261; 143
concrete 588 -721; 144 concrete 306 -1112; 145 concrete 493 129; 146 concrete 650 113; 147 concrete 495 -74; 148 concrete 652 -72; 149 concrete 554 -258; 150 concrete 626 -295; 151 vessel 215 -577;
152 vessel 229 -577; 153 vessel 229 -577; 154 vessel 37 -24; 155 vessel -37 253
"""
KINDS = ['Tank', 'LightTank', 'Carrier', 'Workboat', 'Barge', 'Tug', 'ReefBall', 'ConcretePile']; FIRST = 4      # 0 to 3 are the locomotive and the subway cars
# Metres that each kind has settled into the sand, and what sound makes of it (steel 46, concrete 8 MRayl).
SINK = [.45, .40, .35, .60, .40, .70, .12, .25]; SOUND = [46, 46, 46, 46, 46, 46, 8, 8]
CARS = [(3, 13), (-13, 6), (15, 24), (-6, 29), (24, 4), (-24, 26), (9, 42), (-17, -14), (34, 30), (13, -16)]

def places():
    """x, z, yaw, roll, kind of every thing. The state's list doesn't say how they lie, so that is made up, the same way every time."""
    out = []; used = []
    for line in LIST.strip().split(';'):
        n, k, x, z = line.split(); n, x, z = int(n), float(x), float(z); r = np.random.RandomState(1000 + n); kind = {'tank': 0 if n in (58, 92, 93, 94, 95) else 1, 'apc': 2, 'vessel': 3, 'ball': 6, 'concrete': 7}[k]; kind = {154: 4, 0: 5}.get(n, kind)
        if n == 114: x, z = x - 26, z + 17      # its charted place is under one of the subway cars
        size = [4.6, 4.2, 3.4, 9, 9, 14, 0, 4][kind]
        if kind == 6:       # a drop of reef balls is a couple of dozen of them, scattered as they slid off the barge
            for _ in range(22):
                for _ in range(30):
                    a, d = r.uniform(0, 6.283), 13 * r.rand() ** .6; p = (x + d * math.cos(a) * 1.4, z + d * math.sin(a) * .8)
                    if all(math.hypot(p[0] - q[0], p[1] - q[1]) > 1.25 + q[2] for q in used) and all(math.hypot(p[0] - c[0], p[1] - c[1]) > 10 for c in CARS): break
                else: continue
                used.append((*p, .75)); out.append((*p, r.uniform(0, 360), r.uniform(-6, 6), 6))
            continue
        for t in range(400):
            a, d = r.uniform(0, 6.283), t * .12; p = (x + d * math.cos(a), z + d * math.sin(a))
            if all(math.hypot(p[0] - q[0], p[1] - q[1]) > size + q[2] + 1 for q in used) and all(math.hypot(p[0] - c[0], p[1] - c[1]) > size + 9 for c in CARS): break
        used.append((*p, size)); out.append((*p, r.uniform(0, 360), r.uniform(-9, 9) if kind < 3 else r.uniform(-16, 16) if kind in (3, 5) else r.uniform(-3, 3), kind))
    return out

# ---------------------------------------------------------------- shapes, as boxes: centre x y z, size x y z. What sinkers snag on, fish hide behind and the current of the water runs round.
def shell(w, h, l, t=.06, back=True, hatch=1.):
    """A steel box with an open hatch in the roof and, when back is off, an open rear door."""
    s = [(0, t / 2, 0, w, t, l), (-w / 2, h / 2, 0, t, h, l), (w / 2, h / 2, 0, t, h, l), (0, h / 2, l / 2, w, h, t)]
    s += [(0, h / 2, -l / 2, w, h, t)] if back else [(-w * .42, h / 2, -l / 2, w * .16, h, t), (w * .42, h / 2, -l / 2, w * .16, h, t)]
    return s + [(0, h, l * .25 + hatch / 4, w, t, l / 2 - hatch / 2), (0, h, -l * .25 - hatch / 4, w, t, l / 2 - hatch / 2)] + [(q * (w / 4 + hatch / 4), h, 0, w / 2 - hatch / 2, t, hatch) for q in (-1, 1)]
PARTS = [
    [(-1.46, .50, 0, .71, 1.0, 6.5), (1.46, .50, 0, .71, 1.0, 6.5), (0, .98, .1, 2.2, 1.06, 6.6), (0, 1.28, -.2, 3.5, .40, 6.3), (0, 2.02, .25, 2.75, 1.05, 3.6), (0, 2.75, -.1, 1.2, .5, 1.2), (0, 2.05, 3.55, .20, .20, 3.2)],
    [(-1.17, .45, 0, .46, .9, 5.9), (1.17, .45, 0, .46, .9, 5.9), (0, .92, 0, 2.7, .95, 6.1), (0, 1.72, .0, 2.2, .72, 2.9), (0, 1.75, 1.9, .28, .28, 1.4)],
    [(-1.13, .42, 0, .40, .84, 4.4), (1.13, .42, 0, .40, .84, 4.4)] + [(x, y + .42, z, a, b, c) for x, y, z, a, b, c in shell(2.6, 1.40, 4.7, back=False, hatch=1.15)],
    [(0, .12, 0, 2.6, .2, 11.6), (-2.02, 1.25, -.8, .08, 2.1, 10.4), (2.02, 1.25, -.8, .08, 2.1, 10.4), (-1.15, 1.45, 5.3, .08, 1.9, 2.9), (1.15, 1.45, 5.3, .08, 1.9, 2.9), (0, 1.2, -6.0, 4.0, 2.1, .08), (0, 1.78, 3.6, 3.4, .07, 4.4), (-1.35, 1.78, -2.6, 1.2, .07, 6.6), (1.35, 1.78, -2.6, 1.2, .07, 6.6), (-1.25, 2.85, 1.9, .07, 2.1, 2.6), (1.25, 2.85, 1.9, .07, 2.1, 2.6), (0, 3.92, 1.9, 2.8, .08, 2.9), (0, 2.45, 3.2, 2.5, 1.3, .07)],
    shell(7.3, 1.25, 15.2, .08, hatch=2.2) + [(0, .62, -4.6, 7.2, 1.15, .07), (0, .62, 4.6, 7.2, 1.15, .07)],
    [(0, .15, 0, 4.0, .3, 20.0), (-3.0, 1.75, -1.5, .1, 3.2, 17.5), (3.0, 1.75, -1.5, .1, 3.2, 17.5), (-1.7, 2.1, 9.2, .1, 3.6, 4.6), (1.7, 2.1, 9.2, .1, 3.6, 4.6), (0, 1.6, -10.3, 5.8, 3.0, .1), (0, 2.55, 6.6, 5.2, .1, 8.0), (-2.2, 2.55, -4.0, 1.6, .1, 12.6), (2.2, 2.55, -4.0, 1.6, .1, 12.6), (-1.75, 3.9, 0, .1, 2.6, 8.6), (1.75, 3.9, 0, .1, 2.6, 8.6), (0, 5.2, 0, 3.7, .1, 8.9), (-1.35, 6.2, 2.6, .08, 1.9, 2.6), (1.35, 6.2, 2.6, .08, 1.9, 2.6), (0, 7.15, 2.6, 3.0, .1, 3.0), (0, 6.6, -1.6, 1.3, 2.8, 1.3)],
    [(0, .28, 0, 1.18, .56, .50), (0, .28, 0, .50, .56, 1.18), (0, .28, 0, .90, .56, .90), (0, .74, 0, .62, .38, .62)],
    [(-.9, .45, 0, .95, .90, 2.5), (.35, .45, .5, .95, .90, 2.5), (1.6, .45, -.3, .95, .90, 2.5), (-.25, 1.28, .2, .95, .85, 2.5), (.2, .3, -2.4, 2.4, .5, .8)],
]

def write(path):
    f = lambda v: ('%.2f' % v).rstrip('0').rstrip('.') + 'f'; P = places(); L = ['// Made by Tools/blender/sunken.py. Change it there.', 'using UnityEngine;', '', 'namespace Leviathan.Core', '{', '    public static partial class Sunken', '    {', '        /// <summary>Names of the models, from kind 4 on. 0 is the locomotive, 1 to 3 are the subway cars.</summary>',
        '        public static readonly string[] Names = { ' + ', '.join('"%s"' % k for k in KINDS) + ' };', '        static readonly float[] Sinks = { ' + ', '.join(f(v) for v in SINK) + ' }, Sounds = { ' + ', '.join(f(v) for v in SOUND) + ' };', '        /// <summary>Boxes of each kind: middle x, y, z and size x, y, z. Floor at y = 0, long side along z.</summary>', '        static readonly float[][] Boxes =', '        {']
    L += ['            new[] { ' + ', '.join(f(v) for b in p for v in b) + ' },' for p in PARTS] + ['        };', '        /// <summary>x, z, yaw, roll and kind of each thing on the bottom, from the state\'s list of what it sank where.</summary>', '        static readonly float[] Lies =', '        {']
    L += ['            ' + ' '.join('%s, %s, %s, %s, %d,' % (f(x), f(z), '%df' % round(a % 360), '%df' % round(r), k + FIRST) for x, z, a, r, k in P[i:i + 6]) for i in range(0, len(P), 6)] + ['        };', '    }', '}', '']
    open(path, 'w', newline='').write('\n'.join(L)); print(len(P), 'things on the bottom:', {KINDS[k]: sum(p[4] == k for p in P) for k in range(len(KINDS))})

# ---------------------------------------------------------------- models
S_ = 'ReefSteel'
def prism(m, mat, side, w, x=0., bevel=0):
    """A side view (z, y) drawn out to a width, as plates of a hull are."""
    p = np.array(side, float); n = len(p); a = np.concatenate([np.stack([np.full(n, x - w / 2), p[:, 1], p[:, 0]], 1), np.stack([np.full(n, x + w / 2), p[:, 1], p[:, 0]], 1)]); mid = a.mean(0)
    for i in range(n): j = (i + 1) % n; q = a[[i, j, n + j, n + i]]; e = np.linalg.norm(p[j] - p[i]); m.add(mat, q, orient(q, np.array([[0, 1, 2], [0, 2, 3]]), mid), np.array([[0, 0], [0, e], [w, e], [w, 0]]))
    for s in (0, n): q = a[s:s + n]; m.add(mat, q, orient(q, np.array([[0, i, i + 1] for i in range(1, n - 1)]), mid), p)

def track(m, x, w, wheels, r, y, z0, z1, top, lod):
    """Road wheels, sprocket and idler with the track lying over them."""
    k = 24 if lod == 0 else 10; Z = R('z', 90)
    for z in np.linspace(z0, z1, wheels): [addlathe(m, S_, [(0, -.09), (r * .55, -.09), (r * .62, -.04), (r * .9, -.05), (r, -.09), (r, .09), (r * .9, .05), (r * .62, .04), (r * .55, .09), (0, .09)], T(x + o, y + r, z) @ Z, k) for o in ((-w * .24, w * .24) if lod == 0 else (0,))]
    a = np.linspace(-math.pi / 2, math.pi / 2, 9); hr = (top - y) / 2 * .8; hy = top - hr; path = [(zz, y - .04) for zz in np.linspace(z0 - .1, z1 + .1, 14)] + [(z1 + .55 + hr * math.cos(q), hy + hr * math.sin(q)) for q in a] + [(zz, top - .05 * math.sin(6 * zz) ** 2 - .04) for zz in np.linspace(z1 + .3, z0 - .3, 14)] + [(z0 - .55 - hr * math.cos(q), hy - hr * math.sin(q)) for q in a]
    P = np.array(path + path[:1]); L = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(P, axis=0).T))]); step = .155 if lod == 0 else .6; n = int(L[-1] / step)
    for i in range(n):
        s = (i + .5) * L[-1] / n; q = np.array([np.interp(s, L, P[:, c]) for c in (0, 1)]); e = np.array([np.interp((s + .05) % L[-1], L, P[:, c]) for c in (0, 1)]) - q; e = e / max(np.hypot(*e), 1e-6); addbox(m, S_, (w, .055, step * .86), (x, q[1], q[0]), R('x', -math.degrees(math.atan2(e[1], e[0]))), bevel=.012 if lod == 0 else 0, seg=1)
        if lod == 0 and i % 2 == 0: addbox(m, S_, (w * .7, .04, .03), (x, q[1] - e[0] * .04, q[0] + e[1] * .04), R('x', -math.degrees(math.atan2(e[1], e[0]))), bevel=0)

def crust(m, seed, n, spots, lod):
    from reef import growth
    if lod == 0: growth(m, seed, lambda k: spots[k.randint(len(spots))](k), n)
flat = lambda w, l, y, x=0., z=0.: lambda k: (x + k.uniform(-w / 2, w / 2), y, z + k.uniform(-l / 2, l / 2))
def plank(rail, y0, y1):      # anywhere on the outside of a hull
    zz, b, h = rail
    def at(k): i, j = k.randint(1, len(zz) - 1), k.randint(1, zz.shape[1]); return (k.choice([-1, 1]) * (b[i, j] + .01), h[i, j], zz[i, j]) if y0 < h[i, j] < y1 else at(k)
    return at
side = lambda x, l, y0, y1, z=0.: lambda k: (x * k.choice([-1, 1]), k.uniform(y0, y1), z + k.uniform(-l / 2, l / 2))

def turret(m, ring, h, y, z, nose, lod):
    """A cast turret: rings of a rounded egg, blunt in front."""
    a = np.linspace(0, 2 * np.pi, (40 if lod == 0 else 16) + 1); rows = []
    for t, s in ((0, .86), (.18, .98), (.45, 1.), (.72, .90), (.92, .68), (1., .40), (1.01, 0)): rows.append(np.stack([ring * s * np.sin(a) * (1 - .16 * np.maximum(0, np.cos(a)) ** 2), np.full(a.shape, y + h * t), z + ring * s * np.where(np.cos(a) > 0, nose, 1.12) * np.cos(a)], 1))
    v = np.stack(rows).reshape(-1, 3); m.add(S_, v, orient(v, grid_tris(len(a), len(rows)), (0, y + h * .4, z)), np.stack([np.tile(a * ring, len(rows)), np.repeat(np.arange(len(rows)) * .25, len(a))], 1))

def ring(m, x, y, z, r, open_, lod):
    """A hatch: its rim, and the lid standing open or gone."""
    addtube(m, S_, [(x + r * math.cos(q), y, z + r * math.sin(q)) for q in np.linspace(0, 6.283, 21 if lod == 0 else 9)], .035, 6, caps=False)
    if open_: addlathe(m, S_, [(0, 0), (r * .95, 0), (r, .02), (r * .95, .05), (0, .08)], T(x, y + r, z - r) @ R('x', 78), 18 if lod == 0 else 8)
    else: addlathe(m, 'WindowDark', [(0, .012), (r * .96, .012)], T(x, y, z), 18 if lod == 0 else 8)

def tank(lod):
    m = Mesh(); [track(m, s * 1.46, .71, 6, .33, .06, -2.15, 2.1, 1.02, lod) for s in (-1, 1)]
    prism(m, S_, [(3.35, .95), (2.65, 1.48), (-3.1, 1.52), (-3.4, 1.35), (-3.25, .62), (2.35, .45), (3.05, .62)], 2.2); [prism(m, S_, [(3.1, 1.10), (2.6, 1.42), (-3.2, 1.46), (-3.35, 1.15)], .75, s * 1.46) for s in (-1, 1)]
    turret(m, 1.42, 1.02, 1.52, .15, 1.45, lod); addtube(m, S_, [(0, 2.03, 1.7), (0, 2.06, 2.6)], .24, 16); addtube(m, S_, [(0, 2.05, 2.4), (0, 2.10, 4.1), (0, 2.13, 5.25)], [.105, .09, .075], 16); addtube(m, S_, [(0, 2.09, 3.7), (0, 2.10, 4.15)], .14, 16)
    addlathe(m, S_, [(.62, 0), (.60, .34), (.50, .46), (0, .50)], T(.42, 2.48, -.25), 28 if lod == 0 else 10); ring(m, -.55, 2.50, -.15, .30, True, lod); ring(m, 0, 1.51, 2.05, .28, False, lod)
    if lod == 0:
        for z in np.linspace(-2.95, -1.6, 9): addbox(m, S_, (2.0, .05, .06), (0, 1.54, z), bevel=.01)
        for s in (-1, 1): [addbox(m, S_, (.55, .26, .95), (s * 1.48, 1.60, z), bevel=.03, warp=.02, seed=int(z * 7) % 40) for z in (-2.3, -1.1, 1.1)]; addtube(m, S_, [(s * 1.0, 1.35, -3.4), (s * 1.0, 1.35, -3.55), (s * .8, 1.35, -3.55)], .03, 6); addtube(m, S_, [(s * .75, .85, 3.2), (s * .75, .85, 3.42), (s * .95, .85, 3.42)], .035, 6); addtube(m, S_, [(s * .4, 1.6, 2.65), (s * .4, 1.8, 2.75), (s * 1.0, 1.8, 2.75), (s * 1.0, 1.5, 2.65)], .02, 6)
    crust(m, 601, 330, [flat(2.8, 5.6, 1.50), flat(1.6, 2.2, 2.56), side(1.86, 6.2, .3, 1.4), flat(.12, 2.6, 2.18, 0, 3.9)], lod); return m

def light_tank(lod):
    m = Mesh(); [track(m, s * 1.17, .46, 5, .34, .05, -1.95, 1.95, .92, lod) for s in (-1, 1)]
    prism(m, S_, [(3.1, .78), (2.45, 1.32), (-2.9, 1.36), (-3.1, 1.1), (-2.9, .55), (2.1, .45), (2.8, .55)], 2.7 - .92); [prism(m, S_, [(2.75, .98), (2.4, 1.32), (-2.9, 1.36), (-3.05, 1.02)], .5, s * 1.13) for s in (-1, 1)]
    prism(m, S_, [(1.75, 1.42), (1.55, 1.92), (.6, 2.08), (-1.2, 2.08), (-1.45, 1.7), (-1.3, 1.36)], 1.9); [prism(m, S_, [(1.1, 1.42), (.5, 1.98), (-1.0, 1.98), (-1.3, 1.36)], .34, s * 1.07) for s in (-1, 1)]; addtube(m, S_, [(0, 1.74, 1.5), (0, 1.76, 2.0), (0, 1.77, 2.75)], [.24, .15, .14], 18); addlathe(m, 'WindowDark', [(0, 0), (.10, 0)], T(0, 1.77, 2.752) @ R('x', 90), 14)
    addlathe(m, S_, [(.52, 0), (.50, .22), (.42, .30), (.0, .30)], T(.4, 2.06, -.35), 24 if lod == 0 else 10); ring(m, -.45, 2.09, -.3, .28, True, lod); ring(m, 0, 1.36, 1.95, .26, False, lod)
    if lod == 0: [addbox(m, S_, (1.6, .045, .06), (0, 1.385, z), bevel=.01) for z in np.linspace(-2.7, -1.75, 7)]
    crust(m, 602, 250, [flat(2.3, 5.2, 1.37), flat(1.5, 1.8, 2.09), side(1.41, 5.6, .2, 1.3)], lod); return m

def carrier(lod):
    """M113 as they were sunk: engine out, rear ramp down, hatches open."""
    m = Mesh(); w, h0, h1, l = 2.6, .42, 1.86, 4.7; [track(m, s * 1.13, .38, 5, .305, .04, -1.55, 1.5, .84, lod) for s in (-1, 1)]; t = .05
    for s in (-1, 1): prism(m, S_, [(2.35, .85), (2.1, 1.55), (1.75, h1), (-2.35, h1), (-2.35, h0 + .45), (-2.2, h0), (1.9, h0), (2.3, .62)], t, s * (w / 2 - t / 2 - .0))
    addbox(m, S_, (w, t, 4.1), (0, h0, -.15), bevel=.01); addbox(m, S_, (w - .05, t, .78), (0, 1.20, 2.22), R('x', 70), bevel=.01, warp=.01); addbox(m, S_, (w - .05, t, .50), (0, 1.71, 1.92), R('x', 41), bevel=.01); addbox(m, S_, (w - .05, t, .52), (0, .62, 2.12), R('x', -48), bevel=.01)
    addbox(m, S_, (w, t, 1.55), (0, h1, 1.0), bevel=.01, warp=.01); addbox(m, S_, (w, t, 1.05), (0, h1, -1.83), bevel=.01, warp=.01); [addbox(m, S_, (.62, t, 1.6), (s * .99, h1, -.5), bevel=.01) for s in (-1, 1)]; addbox(m, S_, (1.38, .06, 1.5), (0, h1 + .72, -1.32), R('x', 82), bevel=.02)       # the cargo hatch stands open
    [addbox(m, S_, (.24, h1 - h0, t), (s * 1.17, (h0 + h1) / 2, -2.33), bevel=.01) for s in (-1, 1)]; addbox(m, S_, (2.1, .09, 1.5), (0, h0 - .16, -3.0), R('x', -14), bevel=.02, warp=.01); ring(m, .0, h1 + .03, .55, .36, True, lod); ring(m, -.72, h1 + .03, 1.25, .26, False, lod)
    if lod == 0:
        [addbox(m, S_, (.42, .05, 1.9), (s * 1.02, h0 + .48, -1.2), bevel=.015, warp=.015) for s in (-1, 1)]; [addbox(m, S_, (.05, h1 - h0, .06), (s * 1.22, (h0 + h1) / 2, z), bevel=.01) for s in (-1, 1) for z in (-1.4, -.2, 1.0)]; [addtube(m, S_, [(s * .95, 1.45, 2.22), (s * .95, 1.62, 2.34), (s * .6, 1.62, 2.34), (s * .6, 1.45, 2.22)], .02, 6) for s in (-1, 1)]
    crust(m, 603, 230, [flat(2.4, 1.4, h1 + .03, 0, 1.0), flat(2.4, .9, h1 + .03, 0, -1.8), side(1.32, 4.4, .5, 1.8)], lod); return m

def hull(m, L, B, D, sheer, lod, t=.05, stern=.92):
    """A steel round-bilge hull from sections, open on deck: half breadths over the height at each station. Returns where its plates are: z, half breadth and height, by station and up the side."""
    ns, nh = (34, 12) if lod == 0 else (14, 6); u = np.linspace(0, 1, ns); z = -L / 2 + L * u; f = np.where(u < .55, stern + (1 - stern) * np.sin(np.minimum(1, u / .5) * np.pi / 2), np.sqrt(np.maximum(0, 1 - (np.maximum(0, u - .55) / .45) ** 2.3))); k = np.linspace(0, 1, nh); top = D + sheer * np.maximum(0, (u - .45) / .55) ** 2 + .25 * sheer * np.maximum(0, (.3 - u) / .3) ** 2
    full = np.where(u < .62, 1, 1 - .72 * (np.maximum(0, u - .62) / .38) ** 1.2)[:, None]; b = np.maximum(.03, f[:, None] * B / 2 * (k[None] ** (.34 / full + .02))); rise = .55 * D * np.maximum(0, (u - .72) / .28) ** 2.2; y = rise[:, None] + (top - rise)[:, None] * k[None]; zz = z[:, None] + .05 * L * np.maximum(0, (u - .8) / .2)[:, None] ** 2 * k[None]
    for s in (-1, 1):
        for inner in (0, 1):
            x = s * np.maximum(.01, b - inner * t); v = np.stack([x, y + inner * t * (k[None] < .1), zz], -1).reshape(-1, 3); tr = grid_tris(nh, ns); c = np.cross(v[tr[:, 1]] - v[tr[:, 0]], v[tr[:, 2]] - v[tr[:, 0]])[:, 0].sum(); tr = tr if (c > 0) == ((s > 0) != bool(inner)) else tr[:, ::-1]; m.add(S_, v, tr, np.stack([zz, y], -1).reshape(-1, 2))
        addtube(m, S_, np.stack([s * b[:, -1], y[:, -1], zz[:, -1]], 1), .06, 6)
    q = np.stack([b[0], y[0], zz[0]], 1); v = np.concatenate([q, q * [-1, 1, 1]]); tr = np.concatenate([grid_tris(nh, 2), grid_tris(nh, 2)[:, ::-1]]); m.add(S_, v, tr, v[:, :2]); addtube(m, S_, np.stack([0 * y[-1], y[-1], zz[-1] + .02], 1), .075, 8); return zz, b, y

def deck(m, rail, z0, z1, y, holes=()):
    """Deck plates between two stations, cut to the hull's shape, with openings (x half width, z from, z to)."""
    zz, b, h = rail; at = np.array([np.interp(y, h[i], b[i], left=0) for i in range(len(h))]); along = np.array([np.interp(y, h[i], zz[i]) for i in range(len(h))]); st = sorted({z0, z1, *[h[i] for h in holes for i in (1, 2)], *np.linspace(z0, z1, 14)})
    for a, b in zip(st[:-1], st[1:]):
        c = (a + b) / 2; wa, wb = (max(.01, np.interp(q, along, at) - .05) for q in (a, b)); gap = max([h[0] for h in holes if h[1] <= c <= h[2]] + [0])
        for s in ((-1, 1) if gap else (0,)):
            if s and min(wa, wb) <= gap: continue
            p = [(s * gap, a), (s * wa, a), (s * wb, b), (s * gap, b)] if s else [(-wa, a), (wa, a), (wb, b), (-wb, b)]; v = np.array([(x, y + e, z) for e in (.03, -.03) for x, z in p]); tr = np.array([[0, 1, 2], [0, 2, 3]]); up = np.cross(v[1] - v[0], v[2] - v[0])[1] > 0; m.add(S_, v, np.concatenate([tr if up else tr[:, ::-1], (tr[:, ::-1] if up else tr) + 4]), v[:, [0, 2]])

def house(m, w, h, l, y, z, doors, windows, lod, t=.05):
    """A deckhouse of plate with real openings: doors aft and at the sides, windows round the front."""
    def wall(a, b, holes):
        a, b = np.array(a, float), np.array(b, float); L = np.hypot(*(b - a)); d = (b - a) / L; yaw = math.degrees(math.atan2(d[0], d[1])); cuts = sorted({0., L, *[c for o in holes for c in o[:2]]})
        for p, q in zip(cuts[:-1], cuts[1:]):
            at = a + d * (p + q) / 2; hole = next((o for o in holes if o[0] <= (p + q) / 2 <= o[1]), None); spans = [(0, h)] if hole is None else [(0, hole[2]), (hole[3], h)]
            for lo, hi in spans:
                if hi - lo > .02 and q - p > .02: addbox(m, S_, (t, hi - lo, q - p), (at[0], y + (lo + hi) / 2, at[1]), R('y', yaw), bevel=.008, seg=1)
    x = w / 2; f, b = z + l / 2, z - l / 2; n = max(1, int(w / .95)); front = [((i + .5) * w / n - .32, (i + .5) * w / n + .32, h * .48, h * .82) for i in range(n)] if windows else []; k = max(1, int(l / 1.5)); sides = [((i + .5) * l / k - .3, (i + .5) * l / k + .3, h * .48, h * .82) for i in range(k)] if windows else []
    wall((-x, f), (x, f), front); wall((-x, b), (x, b), [(w / 2 - .35, w / 2 + .35, .1, min(h - .15, 1.95))] if doors else []); [wall((s * x, b), (s * x, f), sides) for s in (-1, 1)]; addbox(m, S_, (w + .3, .06, l + .3), (0, y + h, z), bevel=.02, warp=.01)

def workboat(lod):
    m = Mesh(); r = hull(m, 12.6, 4.1, 2.1, .75, lod); deck(m, r, -6.1, 5.6, 1.78, [(.75, -5.6, -.3)]); house(m, 2.5, 2.1, 2.7, 1.80, 1.9, True, True, lod); addtube(m, S_, [(0, 3.9, 1.6), (.1, 5.6, 1.5)], [.06, .035], 8); addtube(m, S_, [(-.75, 1.95, -5.6), (-.75, 1.95, -.3), (.75, 1.95, -.3), (.75, 1.95, -5.6), (-.75, 1.95, -5.6)], .05, 6); addlathe(m, S_, [(.1, 0), (.1, .5), (.32, .55), (.32, .72), (0, .74)], T(0, 1.8, 4.3), 14)
    addbox(m, S_, (1.0, .7, 1.7), (0, .75, -2.2), bevel=.08, warp=.03)      # what is left of the engine
    crust(m, 604, 300, [flat(3.0, 3.6, 1.83, 0, 4.0), flat(2.4, 2.4, 3.95, 0, 1.9), plank(r, .4, 2.6), flat(.9, 5, 1.83, 1.35, -3)], lod); return m

def tug(lod):
    m = Mesh(); r = hull(m, 21.4, 6.2, 3.0, 1.25, lod); deck(m, r, -10.4, 9.6, 2.55, [(1.35, -10, -5.2), (1.6, -4, 4)]); house(m, 3.5, 2.6, 8.6, 2.6, 0, True, True, lod); house(m, 2.7, 1.9, 2.6, 5.25, 2.6, True, True, lod); addlathe(m, S_, [(.62, 0), (.60, 2.6), (.66, 2.65), (.66, 2.8), (.56, 2.8), (.56, .3)], T(0, 5.2, -1.6), 26 if lod == 0 else 10); addtube(m, S_, [(0, 7.1, 1.9), (0, 10.0, 1.6)], [.09, .05], 10)
    [addlathe(m, S_, [(.16, 0), (.14, .55), (.22, .6), (.22, .7), (0, .72)], T(s * .5, 2.6, z), 12) for s in (-1, 1) for z in (-6.2, 7.6)]; addbox(m, S_, (1.6, 1.5, 3.6), (0, 1.1, -.6), bevel=.15, warp=.04)
    if lod == 0: [addlathe(m, 'BlackRubber', [(.20, -.11), (.42, -.12), (.47, 0), (.42, .12), (.20, .11), (.20, -.11)], T(s * 3.12, 2.35, z) @ R('z', 90), 18) for s in (-1, 1) for z in np.linspace(-7, 3.5, 6)]
    crust(m, 605, 620, [flat(4.4, 4.6, 2.6, 0, 6.3), flat(3.4, 8.4, 5.27), plank(r, .6, 4), side(1.80, 8, 2.8, 5.0), flat(2.6, 2.5, 7.2, 0, 2.6)], lod); return m

def barge(lod):
    """Coleman deck barge: 50 by 24 by 4 ft."""
    m = Mesh(); w, h, l = 7.3, 1.22, 15.2; nx, nz = 6, 10; r = np.random.RandomState(9)
    prism(m, S_, [(l / 2, h), (l / 2 - 1.1, 0), (-l / 2 + 1.1, 0), (-l / 2, h), (-l / 2, h - .06), (-l / 2 + 1.15, .06), (l / 2 - 1.15, .06), (l / 2, h - .06)], w)      # bottom and both rakes
    [prism(m, S_, [(l / 2, h), (l / 2 - 1.1, 0), (-l / 2 + 1.1, 0), (-l / 2, h)], .06, s * w / 2) for s in (-1, 1)]
    for i in range(nx):
        for j in range(nz):
            x, z = (i + .5 - nx / 2) * w / nx, (j + .5 - nz / 2) * l / nz
            if (i, j) in ((2, 4), (3, 4), (2, 5), (3, 5), (4, 8), (0, 1)): continue      # plates rusted or cut away
            addbox(m, S_, (w / nx - .01, .06, l / nz - .01), (x, h + r.uniform(-.02, .02), z), bevel=.008, seg=1, warp=.02, seed=i * 11 + j)
    [addbox(m, S_, (.10, .16, l), (x, h - .11, 0), bevel=.01) for x in np.linspace(-w / 2 + .1, w / 2 - .1, nx + 1)]; [addbox(m, S_, (w, h - .1, .05), (0, h / 2, z), bevel=.01) for z in (-4.6, 4.6)]; [addlathe(m, S_, [(.13, 0), (.12, .32), (.19, .36), (.19, .44), (0, .46)], T(x + o, h, z), 12) for x in (-3.1, 3.1) for z in (-6.6, 0, 6.6) for o in (-.2, .2)]
    crust(m, 606, 480, [flat(6.8, 14.6, h + .04), side(w / 2 + .04, 14, .3, 1.1)], lod); return m

def reef_ball(lod):
    """The usual size: a hollow concrete dome 4 ft wide and 3 ft high with holes all round and an open top."""
    n, k = (72, 22) if lod == 0 else (24, 9); a = np.linspace(0, 2 * np.pi, n + 1); e = np.linspace(0, 1, k); A, E = np.meshgrid(a, e); r = np.random.RandomState(5); rad = .60 * np.sqrt(np.maximum(.03, 1 - (E * .93) ** 2.6)); y = E * .90
    holes = [(i * 2 * np.pi / 7 + .2, .26, .155) for i in range(7)] + [(i * 2 * np.pi / 6 + .7, .60, .11) for i in range(6)] + [(i * 2 * np.pi / 9, .06, .07) for i in range(9)]; m = Mesh(); gone = np.zeros(A.shape, bool)
    for ha, hy, hr in holes: gone |= np.hypot(np.arctan2(np.sin(A - ha), np.cos(A - ha)) * rad, y - hy) < hr
    rough = .012 * fbm(np.cos(A) * 6, y * 9, np.sin(A) * 6, 3, 8); out = []
    for inner in (0, 1): q = (rad + rough) if not inner else np.maximum(.02, rad - .085 * (1 - .4 * E)); out.append(np.stack([q * np.cos(A), y - inner * .02, q * np.sin(A)], -1).reshape(-1, 3))
    t = grid_tris(n + 1, k); keep = ~gone.reshape(-1)[t].any(1); t = orient(out[0], t, (0, .3, 0)); V_ = np.concatenate(out); N = len(out[0]); tk = t[keep]; edge = {}
    for tri in tk:
        for i, j in ((0, 1), (1, 2), (2, 0)): p = (int(tri[i]), int(tri[j])); edge.pop((p[1], p[0]), None) if (p[1], p[0]) in edge else edge.__setitem__(p, 1)
    rim = np.array([(i, i + N, j) for i, j in edge] + [(j, i + N, j + N) for i, j in edge]); m.add('ReefConcrete', V_, np.concatenate([tk, tk[:, ::-1] + N, rim]), np.concatenate([np.stack([A * .6, y], -1).reshape(-1, 2)] * 2)); crust(m, 607, 26, [lambda k: (lambda q, h: (.61 * math.sqrt(max(.03, 1 - (h * 1.03) ** 2.6)) * math.cos(q), h * .9, .61 * math.sqrt(max(.03, 1 - (h * 1.03) ** 2.6)) * math.sin(q)))(k.uniform(0, 6.28), k.uniform(.3, .97))], lod); return m

def concrete(lod):
    """Lengths of storm drain and broken slabs in a heap."""
    m = Mesh(); k = 30 if lod == 0 else 12
    for x, y, z, yaw, bad in ((-.9, .45, 0, 4, 0), (.35, .45, .5, -7, .3), (1.6, .45, -.3, 11, 0), (-.25, 1.28, .2, -3, .2)):
        a = np.linspace(0, 2 * np.pi, k + 1); L = 2.5 * (1 - bad); ring_ = [(.36, -L / 2), (.45, -L / 2), (.45, -L / 2 + .12), (.45, L / 2 - .1), (.40, L / 2 - .1), (.40, L / 2), (.36, L / 2), (.36, -L / 2)]; addlathe(m, 'ReefConcrete', ring_, T(x, y, z) @ R('y', yaw) @ R('x', 90), k)
    r = np.random.RandomState(4); [addbox(m, 'ReefConcrete', (r.uniform(.6, 1.3), .16, r.uniform(.7, 1.6)), (r.uniform(-1.6, 1.7), r.uniform(.05, .4), -2.4 + r.uniform(-.5, .5)), R('y', r.uniform(0, 180)) @ R('x', r.uniform(-28, 28)), bevel=.03, warp=.04, seed=i) for i in range(5)]
    crust(m, 608, 130, [flat(.5, 2.2, .92, -.9), flat(.5, 2.2, .92, 1.6), flat(.4, 2, 1.74, -.25), flat(2, .8, .45, 0, -2.4)], lod); return m

def build():
    for name, make in zip(KINDS, (tank, light_tank, carrier, workboat, barge, tug, reef_ball, concrete)): [make(lod).save(f'reef/{name}_LOD{lod}') for lod in (0, 1)]

if __name__ == '__main__': write(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', '_Project', 'Scripts', 'Core', 'Sunken.g.cs'))
