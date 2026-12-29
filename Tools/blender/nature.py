"""Conifers, rocks, pebbles, driftwood, reeds, lilies, grass and water weed."""
import numpy as np, math
from lvlib import *

def card(m, mat, base, d, up, L, W, uv0, segs=3, droop=.25, cup=.12, centre=None):
    """Curved needle card. uv0 picks one cell of the 2x2 atlas."""
    d = norm(np.array(d, float)); side = norm(np.cross(up, d)); u2 = np.cross(d, side); t = np.linspace(0, 1, segs + 1); P = np.array(base)[None] + d[None] * (t * L)[:, None] - np.array([0, 1., 0])[None] * (droop * L * t ** 2)[:, None]; w = W * .5
    rows = np.stack([P - side * w - u2 * cup * W, P, P + side * w - u2 * cup * W], 1); v = rows.reshape(-1, 3); uu = np.tile([0.01, .25, .49], segs + 1) + uv0[0]; vv = np.repeat(t * .48 + .01, 3) + uv0[1]; tr = grid_tris(3, segs + 1); n = vertex_normals(v, tr)
    if n.mean(0)[1] < 0: n = -n; tr = tr[:, ::-1]
    if centre is not None: n = norm(n * .25 + norm(v - centre) * 1.0 + np.array([0, .15, 0]))
    m.add(mat, v, tr, np.stack([uu, vv], 1), n)

def conifer(name, seed, H, crown, spread, lod, bare=False):
    r = np.random.RandomState(seed); m = Mesh(); q = {0: (58, 8, 4, 3), 1: (30, 7, 2, 2), 2: (15, 6, 1, 1)}[lod]; k = 14 if lod == 0 else 6; t = np.linspace(0, 1, k); lean = r.normal(0, .012, 2) * H; path = np.stack([lean[0] * t ** 2, t * H - .3, lean[1] * t ** 2], 1); rad = np.maximum(.012, H * .0125 * (1 - t) ** .85) * (1 + .6 * np.exp(-t * 26)); addtube(m, 'Bark', path, rad, {0: 16, 1: 8, 2: 5}[lod], caps=False, noise_amp=.1 if lod == 0 else 0, seed=seed)
    whorls, per, cards, segs = q
    for i in range(whorls):
        f = (i + r.rand() * .6) / whorls; y = H * (crown + (1 - crown) * f ** .92); prof = (1 - f) ** .72 * min(1, .55 + f * 3.2) if not bare else math.sin(math.pi * min(1, .25 + f * .8)) ** .8; L0 = spread * H * prof + .16
        for b in range(per if f < .9 else max(3, per - 3)):
            if r.rand() < .1: continue
            a = (b + r.rand() * .8 + i * .37) / per * 2 * math.pi; L = L0 * r.uniform(.68, 1.18); pitch = lerp(-.32, .55, f) + r.normal(0, .1); d = np.array([math.cos(a) * math.cos(pitch), math.sin(pitch), math.sin(a) * math.cos(pitch)]); base = np.array([lean[0] * (y / H) ** 2, y - .3, lean[1] * (y / H) ** 2]); c = np.array([base[0], y - L * .5, base[2]]); cell = (.5 * r.randint(2), .5 * r.randint(2)); dr = .2 + .1 * r.rand()
            if lod == 0: tt = np.linspace(0, 1, 4); addtube(m, 'Bark', base + d * (tt * L * .85)[:, None] - np.array([0, 1, 0]) * (dr * L * tt ** 2 * .72)[:, None], np.maximum(.004, .016 * L * (1 - tt * .85)), 5, caps=False)
            wide = L * (.52 if lod < 2 else .8); d = norm(d + np.array([0, r.normal(0, .10), 0])); card(m, 'Needles', base + d * .06, d, (0, 1, 0), L * 1.05, wide, cell, segs, dr, .1, c)
            if cards >= 2: card(m, 'Needles', base + d * L * .22, d + np.array([0, -.16, 0]), norm(np.array([0, 1, 0]) + np.cross(d, (0, 1, 0)) * .9), L * .82, wide * .75, (.5 - cell[0], cell[1]), segs, dr, .1, c)
            if cards >= 4:
                for sg in (-1, 1): sd = np.cross((0, 1, 0), d) * sg; card(m, 'Needles', base + d * L * r.uniform(.3, .5) - np.array([0, dr * L * .14, 0]), d * .75 + sd * .8 + np.array([0, -.1, 0]), (0, 1, 0), L * .55, L * .42, (cell[0], .5 - cell[1]), 2, dr, .12, c)
    if bare:
        for i in range(9 if lod == 0 else 3): y = H * r.uniform(.12, crown); a = r.rand() * 6.28; d = np.array([math.cos(a), r.uniform(-.2, .3), math.sin(a)]); L = r.uniform(.3, 1.3); addtube(m, 'Bark', np.array([[0, y - .3, 0], d * L * .6 + [0, y - .3, 0], d * L + [0, y - .42, 0]]), [.02, .012, .004], 5, caps=False)
    m.save(f'nature/{name}_LOD{lod}')

def rock(name, seed, res, cuts=9, stretch=(1, .72, .85), mat='Granite', rough=1.0):
    r = np.random.RandomState(seed); u = np.linspace(-1, 1, res); vs, ts = [], []; b = 0
    for ax in range(3):
        for s in (-1, 1): g, h = np.meshgrid(u, u); p = np.zeros((res * res, 3)); p[:, ax] = s; p[:, (ax + 1) % 3] = np.tan(g.ravel() * math.pi / 4); p[:, (ax + 2) % 3] = np.tan(h.ravel() * math.pi / 4); vs.append(norm(p)); ts.append(grid_tris(res, res, flip=s < 0) + b); b += res * res
    d = np.concatenate(vs); t = np.concatenate(ts); rad = np.full(len(d), 1.0)
    for _ in range(cuts): n = norm(r.normal(size=3)); o = r.uniform(.62, .95); c = d @ n; rad = np.where(c > .05, smin(rad, o / np.maximum(c, .05), .1), rad)
    q = d * 1.4 + r.rand(3) * 40; rad = rad * (1 + rough * (.13 * fbm(*q.T, 4, seed) + .035 * fbm(*(q * 6).T, 4, seed + 5) - .03 * np.abs(noise(*(q * 2.7).T, seed + 9)))); v = d * rad[:, None] * np.array(stretch); t = orient(v, t); key = np.round(d * 20000).astype(np.int64); _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True); inv = inv.ravel(); n = vertex_normals(v[first], inv[t])[inv]
    Mesh().add(mat, v * .5, t, planar_uv(v * .5, n), n).save('nature/' + name)

def driftwood(name, seed, L, rad, arms, mat='Driftwood'):
    r = np.random.RandomState(seed); m = Mesh(); t = np.linspace(0, 1, 40); p = np.stack([(t - .5) * L, .05 * L * fbm(t * 2.2 + seed, t * 0, 0, 3, seed), .09 * L * fbm(t * 1.8 + seed, t * 0 + 9, 0, 3, seed)], 1); rr = rad * (1 - .55 * t) * (1 + .22 * fbm(t * 9, t * 0, 0, 3, seed + 2)); rr[-3:] *= [.8, .5, .2]; rr[:2] *= [.75, .95]; addtube(m, mat, p, rr, 26, noise_amp=.2, seed=seed)
    for i in range(arms):
        k = int(r.uniform(.25, .92) * 39); a = r.uniform(-1, 1); d = norm(np.array([r.uniform(-.2, .9), abs(math.cos(a)) * .7, math.sin(a) * 1.5])); l = L * r.uniform(.07, .24); s = np.linspace(0, 1, 14); q = p[k] + d * (s * l)[:, None] + np.stack([s * 0, .2 * l * s ** 2 * r.uniform(-1, 1), .25 * l * fbm(s * 3 + i, s * 0, 0, 3, seed + i)], 1); addtube(m, mat, q, np.maximum(rr[k] * .06, rr[k] * .42 * (1 - s) ** .55), 12, noise_amp=.24, seed=seed + i)
        if r.rand() < .7: e = norm(d + r.normal(0, .6, 3)); addtube(m, mat, q[7] + e * (s * l * .45)[:, None], np.maximum(.003, rr[k] * .22 * (1 - s)), 8, noise_amp=.15, seed=seed + i + 50)
    m.save('nature/' + name)

def blade(m, mat, base, a, H, W, bend, segs=6, twist=0., fold=.25):
    t = np.linspace(0, 1, segs + 1); d = np.array([math.cos(a), 0, math.sin(a)]); s = np.array([-d[2], 0, d[0]]); P = np.array(base) + d * (bend * H * t ** 2.1)[:, None] + np.array([0, 1, 0]) * (H * (t - .32 * abs(bend) * t ** 3))[:, None]; w = W * .5 * np.minimum(1, (1 - t) * 2.4) ** .75 * (.75 + .25 * np.sin(np.pi * np.minimum(1, t * 1.6))); w[-1] = W * .02; tw = twist * t; sd = s * np.cos(tw)[:, None] + d * np.sin(tw)[:, None]; v = np.stack([P - sd * w[:, None], P - d * (W * fold * .5) * (1 - t)[:, None], P + sd * w[:, None]], 1).reshape(-1, 3); tr = grid_tris(3, segs + 1); n = vertex_normals(v, tr); n = norm(n + np.array([0, .8, 0])); m.add(mat, v, tr, np.stack([np.tile([0., .5, 1.], segs + 1), np.repeat(t, 3)], 1), n)

def build():
    for i, (H, c, s) in enumerate([(19, .10, .17), (15, .06, .2), (23, .14, .15), (8, .03, .24)]):
        for l in range(3): conifer(f'Spruce{i}', 100 + i, H, c, s, l)
    for i in range(2):
        for l in range(3): conifer(f'Pine{i}', 200 + i, 25 + 3 * i, .46, .13, l, True)
    for i in range(6): rock(f'Boulder{i}', 300 + i, 72, 8 + i, (1, .62 + .05 * i, .84))
    for i in range(8): rock(f'Pebble{i}_LOD1', 400 + i, 4, 3, (1, .5 + .03 * (i % 4), .78), 'PebbleStone', .45); rock(f'Pebble{i}_LOD0', 400 + i, 9, 3, (1, .5 + .03 * (i % 4), .78), 'PebbleStone', .45)
    driftwood('Driftwood0', 1, 2.3, .085, 4); driftwood('Driftwood1', 2, 4.6, .15, 6); driftwood('Log0', 3, 7.5, .27, 4, 'DriftwoodMossy'); driftwood('Stick0', 4, 1.1, .02, 3)
    r = np.random.RandomState(9)
    for v in range(3):
        for lod, sg in ((0, 4), (1, 1)):   # the far version keeps every blade, with fewer bends
            q_ = np.random.RandomState(900 + v); m = Mesh()
            for i in range(34): a, q = q_.rand() * 6.28, q_.rand() * .16; blade(m, 'Grass', (math.cos(a) * q, -.02, math.sin(a) * q), a + q_.normal(0, .8), q_.uniform(.14, .42), q_.uniform(.005, .010), q_.uniform(.15, .8), sg)
            m.save(f'nature/Grass{v}_LOD{lod}')
        m = Mesh()
        for i in range(0): a, q = r.rand() * 6.28, r.rand() * .16; blade(m, 'Grass', (math.cos(a) * q, -.02, math.sin(a) * q), a + r.normal(0, .8), r.uniform(.14, .42), r.uniform(.005, .010), r.uniform(.15, .8), 4)
        m = Mesh()
        for i in range(30):
            a, q = r.rand() * 6.28, r.rand() ** .6 * .34; blade(m, 'Reed', (math.cos(a) * q, -.45, math.sin(a) * q), r.rand() * 6.28, r.uniform(1.1, 2.25), r.uniform(.012, .022), r.uniform(.04, .42), 10, r.uniform(-.8, .8))
        for i in range(4):
            a, q = r.rand() * 6.28, r.rand() * .28; b = np.array([math.cos(a) * q, -.4, math.sin(a) * q]); H = r.uniform(1.7, 2.2); ln = r.normal(0, .06, 2); t = np.linspace(0, 1, 8)[:, None]; P = b + np.array([ln[0], 1, ln[1]]) * H * t; addtube(m, 'ReedStem', P, .0035, 6); top = P[-1]; ax = norm(P[-1] - P[-2]); addtube(m, 'Cattail', top + ax * np.linspace(-.27, -.09, 10)[:, None], .0115 * np.array([.3, .8, .97, 1, 1, 1, 1, .97, .8, .3]), 14, uvscale=.05)
        m.save(f'nature/Reeds{v}')
        m = Mesh()
        for i in range(16):
            a, q = r.rand() * 6.28, r.rand() * .13; blade(m, 'WaterWeed', (math.cos(a) * q, -.03, math.sin(a) * q), r.rand() * 6.28, r.uniform(.25, .75), r.uniform(.009, .018), r.uniform(-.1, .7), 9, r.uniform(-2, 2))
        m.save(f'nature/Weed{v}')
        m = Mesh()
        for i in range(11):
            a = i / 11 * 6.28 + r.rand() * .4; L = r.uniform(.38, .7); d = np.array([math.cos(a), 0, math.sin(a)]); sd = np.array([-d[2], 0, d[0]]); t = np.linspace(0, 1, 15); P = d * (L * t)[:, None] * .85 + np.array([0, 1, 0]) * (L * (1.05 * t - .95 * t ** 2.1))[:, None]; addtube(m, 'ReedStem', P, .0025 * (1.1 - t), 4, caps=False)
            for k in range(2, 15):
                w = L * .25 * math.sin(math.pi * min(1, .15 + t[k] * .85)) ** .9 + .008
                for sg in (-1, 1): tip = P[k] + sd * sg * w + d * w * .35 - np.array([0, w * .22, 0]); hw = d * .013; v4 = np.array([P[k] - hw, P[k] + hw, (P[k] + tip) / 2 + hw * 1.1 + [0, .006, 0], tip, (P[k] + tip) / 2 - hw * 1.1 + [0, .006, 0]]); m.add('Fern', v4, [[0, 1, 2], [0, 2, 4], [4, 2, 3]], [[0, 0], [1, 0], [1, .5], [.5, 1], [0, .5]], np.tile(norm(np.array([0, 1., 0]) + sd * sg * .25), (5, 1)))
        m.save(f'nature/Fern{v}')
        # Lily pad: a disc with a notch and a wavy rim, floating a few millimetres high.
        m = Mesh(); nr, na = 14, 72; a = np.linspace(.12, 2 * math.pi - .12, na); q = np.linspace(0, 1, nr); R_ = 1 + .03 * np.sin(a * 5 + v) + .02 * np.sin(a * 11); x, z = np.cos(a)[None] * q[:, None] * R_, np.sin(a)[None] * q[:, None] * R_; y = .012 + .035 * (q[:, None] ** 5) * (.4 + .6 * noise(a * 1.7 + v * 9, a * 0)) + .012 * np.abs(np.sin(a * 6.5))[None] * q[:, None] * (1 - q[:, None]); vv = np.stack([x, y, z], -1).reshape(-1, 3); tr = grid_tris(na, nr); n = vertex_normals(vv, tr)
        if n[:, 1].mean() < 0: n = -n; tr = tr[:, ::-1]
        m.add('LilyPad', vv, tr, np.stack([x, z], -1).reshape(-1, 2) * .5 + .5, n); m.save(f'nature/Lily{v}')
