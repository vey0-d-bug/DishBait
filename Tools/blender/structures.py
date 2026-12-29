"""Docks, the Timberline deck, lodge, stalls, benches, posts, lights, the tackle cabin and its table."""
import numpy as np, math
from lvlib import *

def post(m, x, z, top, bottom, rad=.13, seed=0, mat='DockPost'):
    y = np.linspace(bottom, top, 14); r = np.full(14, rad); r[-1] *= .86; r[-2] *= .985; ph = seed * 1.7; addtube(m, mat, np.stack([x + .012 * np.sin(y * 2 + ph), y, z + .012 * np.cos(y * 1.7 + ph)], 1), r, 20, noise_amp=.07, seed=seed, uround=.8)

def dock(name, L, W, top, depth, seed=0, posts_up=.42):
    """Runs along +z from 0 to L. y = 0 is water."""
    r = np.random.RandomState(seed); m = Mesh(); z = 0.0; i = 0
    while z < L - .02:
        w = r.uniform(.145, .185); over = r.uniform(-.03, .05); addbox(m, 'DockPlank', (W + .1 + over, .042, w - .011), (r.uniform(-.015, .015), top - .021 + r.normal(0, .0025), z + w / 2), R('x', r.normal(0, .5)) @ R('y', r.normal(0, .35)), bevel=.006, grain=0, seed=seed * 999 + i, warp=.004)
        for sx in (-W / 2 + .16, W / 2 - .16):
            for dz in (-.03, .03): addlathe(m, 'Steel', [(0, .003), (.0045, .0025), (.006, 0)], T(sx + r.normal(0, .006), top, z + w / 2 + dz), 10)
        z += w; i += 1
    for sx in (-W / 2 + .12, W / 2 - .12): beam(m, 'DockBeam', (sx, top - .145, 0), (sx, top - .145, L), .09, .2, bevel=.008, seed=seed + 5, warp=.006)
    n = max(2, int(round(L / 3.3)) + 1)
    for k in range(n):
        zz = min(L - .15, max(.18, k * L / (n - 1)))
        for sg in (-1, 1): post(m, sg * (W / 2 + .06), zz, top + posts_up + r.uniform(-.09, .1), -depth, r.uniform(.115, .15), seed * 50 + k * 2 + (sg > 0))
        beam(m, 'DockBeam', (-W / 2 - .1, top - .33, zz), (W / 2 + .1, top - .33, zz), .1, .18, bevel=.008, seed=seed + 90 + k, warp=.004)
        if k % 2 == 1: cleat(m, W / 2 - .14, top, zz + .55)
    m.save('structures/' + name)

def cleat(m, x, y, z):
    addtube(m, 'CastIron', [(x, y + .045, z - .1), (x, y + .05, z - .05), (x, y + .05, z + .05), (x, y + .045, z + .1)], [.007, .012, .012, .007], 12)
    for d in (-.03, .03): addtube(m, 'CastIron', [(x, y - .002, z + d), (x, y + .05, z + d)], [.015, .01], 12)

def railing(m, a, b, top, seed=0, step=1.9):
    a, b = np.array(a, float), np.array(b, float); L = np.linalg.norm(b - a); n = max(1, int(round(L / step))); r = np.random.RandomState(seed)
    for i in range(n + 1): p = a + (b - a) * i / n; addbox(m, 'DeckRail', (.13, 1.1, .13), (p[0], top + .5, p[2]), bevel=.012, grain=1, seed=seed + i, warp=.004); addbox(m, 'DeckRail', (.16, .03, .16), (p[0], top + 1.06, p[2]), bevel=.01, seed=seed + i)
    for i in range(n):
        p, q = a + (b - a) * i / n, a + (b - a) * (i + 1) / n
        for h, w in ((.98, .12), (.68, .10), (.40, .10), (.14, .10)): beam(m, 'DeckRail', (p[0], top + h, p[2]), (q[0], top + h, q[2]), .042 if h < .9 else .15, w if h < .9 else .045, bevel=.007, seed=seed + i * 7 + int(h * 9), warp=.004)

def deck():
    """Timberline deck: x -14..8, z 2..30, plus a finger pier east along z = 33."""
    m = Mesh(); r = np.random.RandomState(4); top = 1.05
    def field(x0, x1, z0, z1, sd):
        x = x0; i = 0
        while x < x1 - .02:
            w = min(r.uniform(.16, .2), x1 - x); z = z0 - r.rand() * 2
            while z < z1:
                L = r.uniform(3.2, 4.8); a, b = max(z, z0), min(z + L, z1); z += L
                if b - a < .1: continue
                addbox(m, 'DeckPlank', (w - .009, .045, b - a - .008), (x + w / 2, top - .0225 + r.normal(0, .0018), (a + b) / 2), R('z', r.normal(0, .3)), bevel=.0055, grain=2, seed=sd + i, warp=.003); i += 1
            x += w
    field(-14, 8, 2, 30, 1000); field(8, 40, 31.6, 34.6, 9000)
    for z in np.arange(2.4, 30, 1.4): beam(m, 'DockBeam', (-14, top - .16, z), (8, top - .16, z), .1, .22, bevel=.008, seed=int(z * 10))
    for x in np.arange(8.5, 40, 1.4): beam(m, 'DockBeam', (x, top - .16, 31.6), (x, top - .16, 34.6), .1, .22, bevel=.008, seed=int(x * 10))
    k = 0
    for x in np.arange(-13.8, 8.2, 3.6):
        for z in np.arange(2.2, 30.4, 4): post(m, x, z, top - .25, -3.4, .15, k); k += 1
    for z in np.arange(3, 31, 4.5): post(m, 8.05, z, top + .75, -5, .17, k); k += 1
    for x in np.arange(9, 41, 4.4):
        for z in (31.55, 34.65): post(m, x, z, top + .62, -6, .16, k); k += 1
    railing(m, (-13.95, 0, 2), (-13.95, 0, 22), top, 11); railing(m, (-13.95, 0, 2.05), (-5.4, 0, 2.05), top, 12); railing(m, (1.2, 0, 29.9), (8, 0, 29.9), top, 13); railing(m, (12, 0, 34.6), (39.8, 0, 34.6), top, 14)
    for z in (6, 12, 18, 24): cleat(m, 7.6, top, z)
    m.save('structures/Deck')

def stone_col(m, x, z, y0, y1, w, d, seed):
    """Fieldstone pier: real rounded stones over a mortar core."""
    r = np.random.RandomState(seed); addbox(m, 'Mortar', (w - .07, y1 - y0, d - .07), (x, (y0 + y1) / 2, z), bevel=.01, seed=seed); y = y0
    while y < y1 - .04:
        h = min(r.uniform(.13, .25), y1 - y)
        for face, (ax, ln, off) in enumerate(((0, w, d / 2), (0, w, -d / 2), (2, d, w / 2), (2, d, -w / 2))):
            s = -ln / 2
            while s < ln / 2 - .03:
                l = min(r.uniform(.15, .38), ln / 2 - s); c = np.array([x, y + h / 2, z]); c[ax] += s + l / 2; c[2 - ax] += off * .93; hs = np.array([.055, h / 2 - .008, .055]); hs[ax] = l / 2 - .007; v, t, uv, n = box(2, 2, 2, bevel=.72, seg=3, seed=r.randint(1 << 20)); q = v * (1 + .09 * fbm(v[:, 0] * 1.4 + s * 9, v[:, 1] * 1.4 + y * 7, v[:, 2] * 1.4 + face, 3, seed))[:, None] * hs; nn = vertex_normals(q, t); m.add('FieldStone', q + c, t, planar_uv(q + c, nn), norm(nn + n * .8)); s += l
        y += h

def log_wall(m, a, b, y0, y1, holes=(), rad=.15, seed=0, mat='CedarLog', notch=.32):
    a, b = np.array(a, float), np.array(b, float); d = b - a; L = np.linalg.norm(d); d /= L; k = 0; y = y0 + rad
    while y < y1:
        cuts = sorted((h0, h1) for h0, h1, v0, v1 in holes if v0 < y < v1); s = -notch
        for h0, h1 in cuts + [(L + notch, L + notch)]:
            if h0 - s > .1: p, q = a + d * s, a + d * h0; n = max(3, int((h0 - s) / .8)); t = np.linspace(0, 1, n)[:, None]; P = p + (q - p) * t; P[:, 1] = y + .01 * noise(np.arange(n) * .7 + k, np.arange(n) * 0.); addtube(m, mat, P, rad * (1 + .03 * noise(np.arange(n) * .5, np.full(n, k * 3.))), 18, noise_amp=.035, seed=seed + k, uround=1.0)
            s = h1
        y += rad * 1.86; k += 1

def window(m, c, w, h, nrm, panes=(2, 3), lit='WindowWarm', depth=.14, frame='DarkCedar'):
    M = look(c, nrm); 
    def bx(mat, sz, p, **k): v, t, u, n = box(*sz, **k); m.add(mat, (v + p) @ M[:3, :3].T + M[:3, 3], t, u, n @ M[:3, :3].T)
    f = .11
    for s in (-1, 1): bx(frame, (f, h + 2 * f, depth + .08), (s * (w / 2 + f / 2), 0, 0), bevel=.008, grain=1, seed=int(c[0] * 10) % 99); bx(frame, (w + 2 * f + .1, f, depth + .1), (0, s * (h / 2 + f / 2), 0), bevel=.008, grain=0, seed=int(c[2] * 10) % 99)
    for i in range(1, panes[0]): bx(frame, (.045, h, .05), (-w / 2 + w * i / panes[0], 0, .01), bevel=.006, grain=1)
    for i in range(1, panes[1]): bx(frame, (w, .035, .045), (0, -h / 2 + h * i / panes[1], .01), bevel=.006, grain=0)
    if lit: v = np.array([[-w / 2, -h / 2, -.03], [w / 2, -h / 2, -.03], [w / 2, h / 2, -.03], [-w / 2, h / 2, -.03]]); t = np.array([[0, 1, 2], [0, 2, 3]]); m.add(lit, v @ M[:3, :3].T + M[:3, 3], t, [[0, 0], [1, 0], [1, 1], [0, 1]], np.tile(M[:3, 2], (4, 1)))
    
def roof(m, ridge_a, ridge_b, half, drop, seed=0, over=.5):
    """Gable roof with real shingle courses. half = horizontal run of a slope."""
    A, B = np.array(ridge_a, float), np.array(ridge_b, float); d = norm(B - A); side = np.cross((0, 1, 0), d); L = np.linalg.norm(B - A) + 2 * over; A = A - d * over; r = np.random.RandomState(seed); run = math.hypot(half, drop); cs = .19
    for sg in (-1, 1):
        dn = (side * sg * half - np.array([0, drop, 0])) / run; nr = norm(np.cross(d, dn)); nr = nr if nr[1] > 0 else -nr; n = int(run / cs); x = np.stack([d, nr, dn], 1); M = np.eye(4); M[:3, :3] = x
        beamc = A + d * L / 2 + dn * run / 2 - nr * .09; v, t, u, nn = box(L - .1, .1, run, bevel=.01, grain=2, seed=seed); m.add('DarkCedar', v @ x.T + beamc, t if np.linalg.det(x) > 0 else t[:, ::-1], u, nn @ x.T)
        for c in range(n):
            s = r.uniform(-.2, 0)
            while s < L:
                w = r.uniform(.13, .27); a, b = max(0, s), min(L, s + w); s += w
                if b - a < .03: continue
                v, t, u, nn = box(b - a - .006, .016, cs * 1.35, bevel=.003, seg=1, grain=2, seed=r.randint(1 << 20)); tilt = R('x', 3.6); v = v @ tilt[:3, :3].T; nn = nn @ tilt[:3, :3].T; o = A + d * (a + b) / 2 + dn * (cs * (c + .55)) + nr * (.018 + r.uniform(0, .005)); m.add('Shingle', v @ x.T + o, t if np.linalg.det(x) > 0 else t[:, ::-1], u, nn @ x.T)
        for e in (0, L): beam(m, 'DarkCedar', A + d * e + nr * -.06, A + d * e + dn * run - nr * .06, .07, .26, up=nr, bevel=.01, seed=seed + int(e))
    addtube(m, 'DarkCedar', [A + [0, .02, 0], A + d * L + [0, .02, 0]], .07, 10)

def lantern(m, p):
    x, y, z = p; addlathe(m, 'CastIron', [(0, .16), (.02, .15), (.09, .1), (.095, .09), (0, .09)], T(x, y, z), 20); addlathe(m, 'CastIron', [(0, -.1), (.06, -.1), (.065, -.085), (0, -.085)], T(x, y, z), 20); addlathe(m, 'LampGlass', [(.052, -.085), (.06, 0), (.052, .09)], T(x, y, z), 20); addlathe(m, 'BulbGlow', [(0, -.05), (.02, -.035), (.026, 0), (.015, .035), (0, .045)], T(x, y, z), 16)
    for a in range(4): q = a * math.pi / 2 + .78; addtube(m, 'CastIron', [(x + .062 * math.cos(q), y - .09, z + .062 * math.sin(q)), (x + .066 * math.cos(q), y + .1, z + .066 * math.sin(q))], .004, 6)

LANTERNS = []
def lodge():
    """Local origin at the front centre, front faces -z. 22 m wide main hall with a cross gable."""
    m = Mesh(); W, D, H = 19, 9.5, 5.7; y0 = 0; x0, x1 = -W / 2, W / 2
    front = [(3.2, 5.2, 1.0, 2.6), (7.6, 10.4, 0, 2.55), (13.2, 15.2, 1.0, 2.6), (3.2, 5.2, 3.7, 5.1), (6.9, 11.1, 3.05, 5.3), (13.9, 15.9, 3.7, 5.1)]
    log_wall(m, (x0, 0, 0), (x1, 0, 0), y0, H, front, seed=1); log_wall(m, (x0, 0, D), (x1, 0, D), y0, H, seed=300)
    sidew = [(1.8, 3.4, 1.0, 2.6), (5.8, 7.4, 1.0, 2.6), (3.6, 5.6, 3.7, 5.0)]
    log_wall(m, (x0, 0, 0), (x0, 0, D), y0 + .14, H, sidew, seed=600); log_wall(m, (x1, 0, 0), (x1, 0, D), y0 + .14, H, sidew, seed=900)
    for h0, h1, v0, v1 in front:
        c = (x0 + (h0 + h1) / 2, (v0 + v1) / 2, -.02)
        window(m, c, h1 - h0 - .22, v1 - v0 - .22, (0, 0, -1), ((3, 3) if h1 - h0 > 3 else (2, 3)))
    for h0, h1, v0, v1 in sidew:
        window(m, (x0 - .02, (v0 + v1) / 2, (h0 + h1) / 2), h1 - h0 - .22, v1 - v0 - .22, (-1, 0, 0)); window(m, (x1 + .02, (v0 + v1) / 2, (h0 + h1) / 2), h1 - h0 - .22, v1 - v0 - .22, (1, 0, 0))
    rp = 3.6
    for sx in (x0, x1):   # gable ends of the main hall
        k = 0; y = H
        while y < H + rp - .2: hw = (D / 2) * (1 - (y - H) / rp); addtube(m, 'CedarLog', [(sx, y + .1, D / 2 - hw), (sx, y + .1, D / 2 + hw)], .145, 14, noise_amp=.03, seed=k, uround=1.0); y += .28; k += 1
    roof(m, (x0, H + rp, D / 2), (x1, H + rp, D / 2), D / 2 + .7, rp * (D / 2 + .7) / (D / 2), 7, .8)
    # Cross gable over the entrance, with a timber truss.
    gx, gw, gd, gh = 0.0, 3.9, 3.4, 5.6; roof(m, (gx, gh + 3.1, -gd), (gx, gh + 3.1, D / 2), gw + .6, 3.1 * (gw + .6) / gw, 8, .5)
    for z in (-gd + .1,):
        for s in (-1, 1): beam(m, 'HewnBeam', (gx + s * (gw + .2), gh - .1, z), (gx, gh + 3.0, z), .24, .28, bevel=.02, seed=3); beam(m, 'HewnBeam', (gx, gh + .4, z), (gx + s * 1.9, gh + 1.45, z), .18, .2, bevel=.02, seed=5)
        beam(m, 'HewnBeam', (gx - gw - .3, gh, z), (gx + gw + .3, gh, z), .24, .3, bevel=.02, seed=4); beam(m, 'HewnBeam', (gx, gh, z), (gx, gh + 2.9, z), .22, .24, up=(1, 0, 0), bevel=.02, seed=6)
    window(m, (gx, gh + .95, -.16), 2.4, 1.1, (0, 0, -1), (3, 1))
    # Balcony on stone piers.
    for s in (-1, 1): stone_col(m, gx + s * gw, -gd + .1, -.2, 3.0, .75, .75, 20 + s); beam(m, 'HewnBeam', (gx + s * gw, 3, -gd + .1), (gx + s * gw, gh, -gd + .1), .3, .3, up=(1, 0, 0), bevel=.025, seed=9)
    for i in range(int(2 * (gw + .3) / .16)): addbox(m, 'DeckPlank', (.15, .05, gd), (gx - gw - .3 + .16 * i + .08, 2.98, -gd / 2), bevel=.006, seed=i + 40)
    beam(m, 'HewnBeam', (gx - gw - .3, 2.82, -gd + .1), (gx + gw + .3, 2.82, -gd + .1), .22, .28, bevel=.02, seed=10); railing(m, (gx - gw, 0, -gd + .12), (gx + gw, 0, -gd + .12), 3.0, 77, 1.6)
    # Porch roofs left and right.
    for a, b, sd in ((x0 - .2, gx - gw - .4, 1), (gx + gw + .4, x1 + 2.6, 2)):
        n = int((b - a) / .22); r = np.random.RandomState(sd)
        for c in range(17):
            for i in range(n + 1): w = (b - a) / (n + 1); addbox(m, 'Shingle', (w - .006, .016, .26), (a + w * (i + .5), 3.18 - .072 * c + r.uniform(0, .005), -.1 - .18 * c), R('x', -19), bevel=.003, seg=1, seed=r.randint(1 << 20))
        addbox(m, 'DarkCedar', (b - a, .07, 3.25), ((a + b) / 2, 2.5, -1.6), R('x', -21.8), bevel=.01, seed=sd); beam(m, 'HewnBeam', (a, 1.84, -2.95), (b, 1.84, -2.95), .2, .22, bevel=.02, seed=sd + 30)
        for x in np.linspace(a + .3, b - .3, 3): beam(m, 'HewnBeam', (x, .5, -2.95), (x, 1.8, -2.95), .2, .2, up=(1, 0, 0), bevel=.02, seed=int(x * 9) % 99); stone_col(m, x, -2.95, -.2, .55, .5, .5, int(x * 11) % 97)
    # Dormers, chimneys, steps, door.
    for dx in (-6.2, 6.6): roof(m, (dx, 8.15, .5), (dx, 8.15, D / 2 - .4), 1.35, 1.0, 30 + int(dx), .3); log_wall(m, (dx - 1.0, 0, .8), (dx + 1.0, 0, .8), 6.0, 7.35, [(.35, 1.65, 6.1, 7.2)], .1, 40, notch=.08); window(m, (dx, 6.65, .78), 1.1, .85, (0, 0, -1), (2, 2)); [addbox(m, 'DarkCedar', (.1, 1.5, 2.6), (dx + s * 1.0, 6.7, 2.0), bevel=.01, seed=8) for s in (-1, 1)]
    stone_col(m, x0 - .55, 3.0, -.3, 10.6, 1.05, 1.5, 50); stone_col(m, 6.9, D / 2 + 1.0, 7.0, 10.7, 1.0, 1.0, 51)
    for x, z in ((x0 - .55, 3.0), (6.9, D / 2 + 1)): addbox(m, 'Mortar', (1.25, .14, 1.5), (x, 10.68, z), bevel=.02); addlathe(m, 'Terracotta', [(.16, 0), (.2, .02), (.17, .4), (.19, .44), (.14, .44), (.13, 0)], T(x, 10.75, z), 24)
    y = gh + .12; k = 0
    while y < gh + 2.9: hw = gw * (1 - (y - gh) / 3.1); addtube(m, 'CedarLog', [(gx - hw, y, .02), (gx + hw, y, .02)], .13, 14, noise_amp=.03, seed=700 + k, uround=1.0); y += .24; k += 1
    # Bait & Tackle shop front with counter and awning.
    sx = -6.0; 
    for i in range(15): t = i / 14; addbox(m, 'AwningCanvas', (4.3, .012, .185), (sx, 2.62 - .62 * t - .1 * t * t, -3.0 - 1.45 * t), R('x', -(23 + 9 * t)), bevel=.004, grain=0, seed=3)
    addbox(m, 'AwningSign', (4.3, .34, .012), (sx, 1.76, -4.5), bevel=.003); [beam(m, 'CastIron', (sx + s * 2.1, 1.92, -4.42), (sx + s * 2.1, 2.2, -2.95), .025, .025) for s in (-1, 1)]
    addbox(m, 'HewnBeam', (4.0, .09, .7), (sx, 1.02, -3.3), bevel=.015, grain=0, seed=70); [addbox(m, 'DarkCedar', (.24, .94, .03), (sx - 1.9 + .25 * i, .5, -3.02), bevel=.006, grain=1, seed=80 + i) for i in range(16)]
    lettering(m, 'SignText', 'TIMBERLINE BAIT & TACKLE', (sx, 1.76, -4.509), 3.7)
    r = np.random.RandomState(12)
    for s in range(4):
        addbox(m, 'HewnBeam', (3.8, .04, .32), (sx, .75 + .45 * s, -.35), bevel=.006, grain=0, seed=s)
        for i in range(22): h = r.uniform(.08, .28); addbox(m, r.choice(['PaintRed', 'PaintTeal', 'PaintCream', 'PaintYellow', 'PaintNavy']), (r.uniform(.06, .15), h, .14), (sx - 1.75 + .165 * i, .77 + .45 * s + h / 2, -.35), bevel=.008, seed=i)
    for p in ((-8.9, 2.2, -.35), (-2.35, 2.2, -.35), (2.35, 2.2, -.35), (8.6, 2.2, -.35), (-1.4, 4.7, -.35), (1.4, 4.7, -.35), (5.6, 1.55, -2.75), (-4.7, 4.6, -.35), (4.7, 4.6, -.35)): lantern(m, p); LANTERNS.append(p); addtube(m, 'CastIron', [(p[0], p[1] + .15, p[2]), (p[0], p[1] + .24, p[2] + .06), (p[0], p[1] + .24, p[2] + .24)], .009, 8)
    m.save('structures/Lodge')

def stalls():
    m = Mesh()   # tackle stall with pegboard: faces -z
    for x in (-1.5, 1.5): beam(m, 'HewnBeam', (x, 0, .5), (x, 2.55, .5), .13, .13, up=(1, 0, 0), bevel=.012, seed=1); beam(m, 'HewnBeam', (x, 0, -.35), (x, 2.3, -.35), .12, .12, up=(1, 0, 0), bevel=.012, seed=2); beam(m, 'HewnBeam', (x, 1.7, .45), (x, 2.42, -.3), .08, .1, bevel=.01, seed=3)
    for i in range(12): addbox(m, 'DarkCedar', (3.5, .022, .16), (0, 2.6 - .024 * i, .75 - .135 * i), R('x', -10), bevel=.004, grain=0, seed=i)
    for i in range(9): addbox(m, 'CedarPlank', (3.0, .15, .022), (0, 1.02 + .155 * i, .5), bevel=.004, grain=0, seed=20 + i)
    addbox(m, 'HewnBeam', (3.2, .07, .85), (0, .94, .1), bevel=.012, grain=0, seed=4); addbox(m, 'CedarPlank', (2.9, .04, .7), (0, .35, .1), bevel=.008, grain=0, seed=5)
    for x in (-1.45, 1.45): [addbox(m, 'HewnBeam', (.1, .9, .1), (x, .46, z), bevel=.01, grain=1, seed=6) for z in (-.25, .42)]
    r = np.random.RandomState(3); cols = ['LureRed', 'LureGreen', 'LureBlue', 'LureGold', 'LureSilver']
    for i in range(34): x, y = r.uniform(-1.3, .5), r.uniform(1.25, 2.2); M = T(x, y, .47) @ R('z', r.normal(0, 8)); addlathe(m, cols[i % 5], [(0, -.035), (.007, -.025), (.010, 0), (.006, .025), (0, .035)], M, 12); addtube(m, 'Steel', [(x, y + .035, .47), (x, y + .055, .485)], .0012, 5)
    for i, x in enumerate((.72, .9, 1.08, 1.26)): addtube(m, 'CarbonRod', [(x, .98, .2), (x + .02, 2.35 + .05 * i, .44)], [.009, .003], 8); addtube(m, 'Cork', [(x, .98, .2), (x + .003, 1.28, .252)], .013, 12)
    for i in range(7): addbox(m, ['PaintRed', 'PaintTeal', 'PaintCream', 'PaintNavy'][i % 4], (.24, .11 + .03 * (i % 3), .2), (-1.25 + .28 * i, 1.04, .22), bevel=.01, seed=i)
    for i in range(5): addbox(m, 'CratePine', (.5, .28, .42), (-1.1 + .55 * i, .52, .1), bevel=.01, grain=0, seed=50 + i)
    tt = np.linspace(0, 2 * math.pi, 28); addtube(m, 'DockBeam', np.stack([-.95 + .2 * np.sin(tt), .55 + .27 * np.cos(tt), -.47 + 0 * tt], 1), .012, 8, caps=False); addtube(m, 'DockBeam', [(-.95, .82, -.47), (-.95, 1.35, -.42)], .014, 8)
    m.save('structures/TackleStall')
    m = Mesh()   # weigh-in and cleaning table with lamp gantry
    addbox(m, 'WetTable', (2.7, .07, 1.0), (0, .92, 0), bevel=.012, grain=0, seed=1); [addbox(m, 'WetTable', (2.7, .12, .035), (0, 1.0, z), bevel=.008, grain=0, seed=2) for z in (.5,)]
    for x in (-1.2, 1.2): [addbox(m, 'HewnBeam', (.11, .9, .11), (x, .45, z), bevel=.012, grain=1, seed=3) for z in (-.4, .4)]
    [addbox(m, 'CedarPlank', (2.5, .03, .18), (0, .28, -.3 + .2 * i), bevel=.006, grain=0, seed=9 + i) for i in range(4)]
    beam(m, 'HewnBeam', (1.5, 0, .55), (1.5, 2.9, .55), .16, .16, up=(1, 0, 0), bevel=.015, seed=4); beam(m, 'HewnBeam', (1.6, 2.75, .55), (-.1, 2.75, .55), .13, .14, bevel=.015, seed=5); beam(m, 'HewnBeam', (1.5, 2.2, .55), (.9, 2.72, .55), .1, .1, bevel=.01, seed=6)
    addtube(m, 'CastIron', [(0, 2.7, .55), (0, 2.52, .5), (0, 2.42, .35), (0, 2.36, .22)], .011, 10); addlathe(m, 'EnamelGreen', [(.03, .12), (.05, .1), (.2, .0), (.205, -.012), (.195, -.004), (.045, .09), (0, .1)], T(0, 2.25, .2), 40); addlathe(m, 'BulbGlow', [(0, -.045), (.03, -.02), (.032, .01), (.015, .05), (0, .06)], T(0, 2.27, .2), 20)
    addbox(m, 'ClearPlastic', (.5, .2, .35), (.8, .4, 0), bevel=.03); addbox(m, 'Steel', (.34, .02, .24), (-.95, .97, -.1), bevel=.008); addbox(m, 'GaugeFace', (.2, .13, .03), (-.95, 1.09, .02), R('x', 18), bevel=.008); m.save('structures/WeighTable')
    m = Mesh()   # bench
    [addbox(m, 'DeckRail', (1.6, .035, .11), (0, .45, -.18 + .125 * i), bevel=.008, grain=0, seed=i) for i in range(4)]; [addbox(m, 'DeckRail', (1.6, .1, .03), (0, .62 + .14 * i, .27 + .03 * i), R('x', 10), bevel=.008, grain=0, seed=10 + i) for i in range(3)]
    for x in (-.7, .7): addbox(m, 'DeckRail', (.07, .45, .07), (x, .22, -.16), bevel=.008, grain=1); beam(m, 'DeckRail', (x, 0, .24), (x, 1.0, .33), .07, .07, up=(1, 0, 0), bevel=.008); addbox(m, 'DeckRail', (.07, .05, .5), (x, .64, .04), bevel=.01)
    m.save('structures/Bench')
    m = Mesh(); addlathe(m, 'BucketWhite', [(0, 0), (.12, 0), (.15, .3), (.16, .3), (.16, .325), (.148, .325), (.118, .012), (0, .012)], None, 40); a = np.linspace(0, math.pi, 16); addtube(m, 'Steel', np.stack([.155 * np.cos(a), .3 - .1 * np.sin(a), -.09 * np.sin(a) - .02], 1), .0022, 6); m.save('structures/Bucket')
    m = Mesh(); r = np.random.RandomState(5)
    for i in range(5):
        for s in (-1, 1): addbox(m, 'CratePine', (.6, .062, .014), (0, .04 + .072 * i, s * .2), bevel=.004, grain=0, seed=i + 9 * s + 20); addbox(m, 'CratePine', (.014, .062, .39), (s * .295, .04 + .072 * i, 0), bevel=.004, grain=2, seed=i + 9 * s + 50)
    [addbox(m, 'CratePine', (.09, .013, .4), (-.24 + .12 * i, .37, 0), bevel=.004, grain=2, seed=i) for i in range(5)]; m.save('structures/Crate')
    m = Mesh(); addbox(m, 'CoolerGreen', (.62, .32, .38), (0, .17, 0), bevel=.035, seg=5); addbox(m, 'CoolerGreen', (.65, .07, .41), (0, .365, 0), bevel=.025, seg=5); [addbox(m, 'BlackRubber', (.07, .09, .02), (x, .3, -.205), bevel=.008) for x in (-.18, .18)]; [addtube(m, 'BlackRubber', [(s * .33, .3, -.09), (s * .36, .26, -.08), (s * .36, .26, .08), (s * .33, .3, .09)], .011, 8) for s in (-1, 1)]; m.save('structures/Cooler')
    m = Mesh(); r = np.random.RandomState(6)   # rubber deck mat
    [addbox(m, 'BlackRubber', (1.9, .012, .012), (0, .006, -.5 + .04 * i), bevel=.003, seg=1) for i in range(26)]; [addbox(m, 'BlackRubber', (.012, .012, 1.0), (-.95 + .04 * i, .006, 0), bevel=.003, seg=1) for i in range(48)]; m.save('structures/Mat')
    m = Mesh(); beam(m, 'HewnBeam', (0, 0, 0), (0, 4.1, 0), .15, .15, up=(1, 0, 0), bevel=.015, seed=8); beam(m, 'HewnBeam', (0, 3.85, 0), (.7, 3.85, 0), .09, .1, bevel=.01, seed=9); beam(m, 'HewnBeam', (0, 3.4, 0), (.42, 3.82, 0), .06, .07, bevel=.008, seed=10); lantern(m, (.6, 3.55, 0)); addtube(m, 'CastIron', [(.6, 3.7, 0), (.6, 3.82, 0)], .008, 6); m.save('structures/LampPost')
    m = Mesh(); addlathe(m, 'BlackRubber', [(0, .0), (.012, 0), (.0155, -.01), (.014, -.045), (.012, -.05), (0, -.05)], None, 16); addlathe(m, 'BulbGlow', [(.0115, -.045), (.017, -.06), (.027, -.085), (.030, -.105), (.025, -.13), (.012, -.145), (0, -.149)], None, 20); m.save('structures/EdisonBulb')
    m = Mesh(); r = np.random.RandomState(8)   # coiled rope
    t = np.linspace(0, 9 * 2 * math.pi, 420); q = .1 + .022 * (t / (2 * math.pi)) % .16 + .06; addtube(m, 'Rope', np.stack([q * np.cos(t), .014 + .012 * (t / t[-1]) * 6 * (np.sin(t * .5) * .1 + .5), q * np.sin(t)], 1), .011, 8, uvscale=.08); m.save('structures/RopeCoil')
    m = Mesh(); t = np.linspace(0, 1, 8); addlathe(m, 'BuoyOrange', [(0, .75), (.05, .75), (.09, .5), (.3, .1), (.36, 0), (.36, -.12), (.2, -.25), (0, -.25)], None, 36); addlathe(m, 'PaintCream', [(.205, .27), (.263, .16)], None, 36); addlathe(m, 'BulbGlow', [(0, .9), (.03, .88), (.035, .75), (0, .75)], None, 16); m.save('structures/Buoy')

def cabin():
    """Interior corner of the tackle cabin. The table top centre sits at (0, .78, 0); the window faces +z to the lake."""
    m = Mesh(); H = 2.9; hz, hx = 1.12, 2.35
    log_wall(m, (-hx, 0, hz), (3.4, 0, hz), -.1, H, [(2.12, 5.35, .98, 2.55)], .13, 5, 'CabinLog', .2); log_wall(m, (-hx, 0, -3.4), (-hx, 0, hz), 0, H, [], .13, 90, 'CabinLog', .2); log_wall(m, (3.4, 0, -3.4), (3.4, 0, hz), 0, H, [], .13, 190, 'CabinLog', .2); log_wall(m, (-hx, 0, -3.4), (3.4, 0, -3.4), -.1, H, [], .13, 290, 'CabinLog', .2)
    for i in range(27): addbox(m, 'TableWood', (.21, .04, 4.8), (-hx + .22 * i, -.02, -1.1), bevel=.005, seed=i + 200); addbox(m, 'DarkCedar', (.21, .04, 4.8), (-hx + .22 * i, H + .02, -1.1), bevel=.005, seed=i + 300)
    for w, cx in ((1.42, .55), (1.42, 2.17)): window(m, (cx, 1.76, hz - .02), w, 1.42, (0, 0, -1), (2, 2), None, .2, 'WindowFrame')
    addbox(m, 'WindowFrame', (3.5, .06, .34), (1.35, .97, hz - .14), bevel=.012, grain=0, seed=2); m.save('structures/Cabin')
    m = Mesh(); r = np.random.RandomState(4); z = -.62; i = 0   # table, worn planks along x
    while z < .62: w = r.uniform(.17, .24); w = min(w, .625 - z); addbox(m, 'TableWood', (2.5, .055, w - .003), (0, .7525 + r.normal(0, .0008), z + w / 2), bevel=.006, seg=3, grain=0, seed=i, warp=.0015); z += w; i += 1
    for x in (-1.1, 1.1): [addbox(m, 'TableWood', (.12, .73, .12), (x, .365, s * .5), bevel=.01, grain=1, seed=9) for s in (-1, 1)]
    for s in (-1, 1): addbox(m, 'TableWood', (2.2, .13, .035), (0, .66, s * .53), bevel=.006, grain=0, seed=12)
    m.save('structures/CabinTable')
    m = Mesh()   # chair back
    for s in (-1, 1): addtube(m, 'TableWood', [(s * .2, 0, .02), (s * .2, .45, 0), (s * .21, .75, .03), (s * .21, 1.04, .09)], [.02, .024, .022, .018], 14); addtube(m, 'TableWood', [(s * .19, 0, -.4), (s * .19, .45, -.38)], .02, 12)
    for y, dz in ((.62, .012), (.78, .035), (.96, .072)): beam(m, 'TableWood', (-.21, y, dz), (.21, y, dz), .02, .09, bevel=.007, seed=int(y * 10))
    addbox(m, 'TableWood', (.46, .03, .44), (0, .46, -.19), bevel=.01, grain=2, seed=3); m.save('structures/Chair')

def lettering(m, mat, text, centre, width, depth=.006):
    """Raised letters in Blender's own font, readable from -z."""
    import bpy
    c = bpy.data.curves.new('t', 'FONT'); c.body = text; c.extrude = depth; c.align_x = 'CENTER'; c.align_y = 'CENTER'; o = bpy.data.objects.new('t', c); bpy.context.scene.collection.objects.link(o); bpy.context.view_layer.update(); me = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh(); me.calc_loop_triangles(); v = np.array([list(q.co) for q in me.vertices]); t = np.array([list(q.vertices) for q in me.loop_triangles]); k = width / (v[:, 0].max() - v[:, 0].min()); v = v * [k, k * 1.1, 1]; tri = v[t]; f = tri.reshape(-1, 3); n = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0]); n = np.repeat(norm(n), 3, 0); M = np.array([1, 1, -1.]); f, n = f * M, n * M
    m.add(mat, f + np.array(centre), np.arange(len(f)).reshape(-1, 3)[:, ::-1], f[:, :2], n); bpy.data.objects.remove(o)

def build():
    dock('DockMain', 18.6, 2.5, .62, 3.2, 1); dock('DockSmall', 20.4, 2.2, .62, 4.0, 2); deck(); lodge(); stalls(); cabin()
