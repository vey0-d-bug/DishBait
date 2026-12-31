"""Heightfields, terrain meshes, splat maps and scatter lists for the four waters."""
import glob, numpy as np, struct, os, math
from concurrent.futures import ThreadPoolExecutor
from lvlib import *
import barnegat, coast, lvlib, seabed

# Shorelines as polygons (x, z). Inside is water.
LAKES = {
 'alpine': [(9,-14),(3,-3),(-2,4.5),(-8,10),(-13,18),(-18,30),(-28,42),(-30,60),(-45,95),(-38,150),(-70,230),(-60,330),(-110,450),(-60,560),(40,640),(120,600),(150,470),(210,360),(180,230),(230,120),(170,30),(120,-60),(60,-90),(25,-60)],
 'marina': [(-30,-60),(-22,0),(-18,20),(-4,29),(10,34),(22,52),(60,90),(50,160),(120,260),(200,300),(330,220),(360,60),(280,-80),(120,-140),(0,-120)],
 'fjord':  [(-70,-600),(-60,-100),(-75,60),(-140,200),(-120,420),(-260,700),(-180,1000),(100,1400),(420,1200),(380,800),(520,500),(430,200),(560,-100),(480,-600),(200,-900),(0,-900)],
}
RIVER = [(-2,-140),(3,-90),(-3,-45),(0,-10),(2,20),(-2,50),(6,85),(-4,130)]

def sdf_poly(x, z, poly):
    """Signed distance, positive inside."""
    P = np.array(poly, F); d = np.full(np.broadcast(x, z).shape, 1e9, F); s = np.ones(d.shape, F)
    for i in range(len(P)):
        a, b = P[i], P[i - 1]; e = b - a; wx, wz = x - a[0], z - a[1]; t = np.clip((wx * e[0] + wz * e[1]) / (e @ e), 0, 1); d = np.minimum(d, (wx - e[0] * t) ** 2 + (wz - e[1] * t) ** 2)
        c1, c2, c3 = z >= a[1], z < b[1], e[0] * wz > e[1] * wx; s = np.where((c1 & c2 & c3) | (~c1 & ~c2 & ~c3), -s, s)
    return -s * np.sqrt(d)

def sdf_river(x, z, halfwidth):
    P = np.array(RIVER, F); d = np.full(np.broadcast(x, z).shape, 1e9, F)
    for a, b in zip(P[:-1], P[1:]): e = b - a; t = np.clip(((x - a[0]) * e[0] + (z - a[1]) * e[1]) / (e @ e), 0, 1); d = np.minimum(d, np.hypot(x - a[0] - e[0] * t, z - a[1] - e[1] * t))
    return halfwidth - d

def shore(name, x, z):
    if name == 'jersey': return np.clip(-40 * barnegat.flat(x, z), -400, 400)      # no line to measure from: just wet or dry, and by how much
    if name == 'river': return sdf_river(x, z, 8.5) + 1.6 * fbm(x / 9, z / 9, 0, 3, 41)
    d = sdf_poly(x, z, LAKES[name]); r = np.hypot(x, z); amp = np.interp(r, [0, 40, 200], [0.7, 2.2, 9]); f = np.interp(r, [0, 40, 200], [7, 14, 45]); return d + amp * fbm(x / 14, z / 14, 0, 4, 7) + np.interp(r, [60, 250], [0, 7]) * fbm(x / 45, z / 45, 0, 3, 9)

def erode(h, cell, steps, rain=0.012, seed=1):
    """Grid hydraulic erosion (virtual pipes) followed by talus creep."""
    n = h.shape[0]; h = h.astype(np.float64).copy(); w = np.zeros_like(h); s = np.zeros_like(h); fl = np.zeros((4,) + h.shape); dt = 0.02 * cell; rs = np.random.RandomState(seed); hard = 0.5 + 0.5 * (fbm(*np.meshgrid(np.arange(n) / 37., np.arange(n) / 37.), 0, 3, seed) + 1) / 2
    def sh(a, k):
        if k == 0: r = np.roll(a, -1, 1); r[:, -1] = a[:, -1]
        elif k == 1: r = np.roll(a, 1, 1); r[:, 0] = a[:, 0]
        elif k == 2: r = np.roll(a, -1, 0); r[-1] = a[-1]
        else: r = np.roll(a, 1, 0); r[0] = a[0]
        return r
    for it in range(steps):
        w += rain * dt * (0.6 + 0.8 * (it % 7 == 0)); H = h + w
        for k in range(4): fl[k] = np.maximum(0, fl[k] * 0.985 + dt * 9.81 * cell * (H - sh(H, k)))
        out = fl.sum(0) * dt; K = np.minimum(1, w * cell * cell / np.maximum(out, 1e-9)); fl *= K; inflow = sh(fl[1], 0) + sh(fl[0], 1) + sh(fl[3], 2) + sh(fl[2], 3); w = np.maximum(0, w + dt * (inflow - fl.sum(0)) / (cell * cell))
        vx = (sh(fl[0], 1) - fl[1] + fl[0] - sh(fl[1], 0)) / 2; vz = (sh(fl[2], 3) - fl[3] + fl[2] - sh(fl[3], 2)) / 2; vel = np.sqrt(vx * vx + vz * vz) / (cell * np.maximum(w, 0.02)); gx, gz = np.gradient(h, cell); slope = np.sqrt(gx * gx + gz * gz); slope = slope / np.sqrt(1 + slope * slope)
        cap = 0.9 * np.maximum(slope, 0.03) * np.minimum(vel, 12) * np.minimum(w, 1.2); d = np.where(cap > s, 0.35 * hard * (cap - s), 0.25 * (cap - s)) * min(1, dt); h -= d; s += d
        L = np.minimum(dt / cell, .4); s = s * (1 - L) + L * (sh(s, 0) * (vx < 0) + sh(s, 1) * (vx >= 0) + sh(s, 2) * (vz < 0) + sh(s, 3) * (vz >= 0)) / 2; w *= 0.97
        if it % 4 == 0:
            for k in range(4): df = h - sh(h, k); mv = np.maximum(0, df - cell * 1.35) * 0.18; h -= mv; h += {0: np.roll(mv, 1, 1), 1: np.roll(mv, -1, 1), 2: np.roll(mv, 1, 0), 3: np.roll(mv, -1, 0)}[k] * 0.9
    return h.astype(F)

def bilinear(a, size, x, z):
    n = a.shape[0]; u = np.clip((x / size + .5) * (n - 1), 0, n - 1.001); v = np.clip((z / size + .5) * (n - 1), 0, n - 1.001); i, j = u.astype(int), v.astype(int); fu, fv = u - i, v - j
    def c(p0, p1, p2, p3, t): return p1 + .5 * t * (p2 - p0 + t * (2 * p0 - 5 * p1 + 4 * p2 - p3 + t * (3 * (p1 - p2) + p3 - p0)))
    ix = [np.clip(i + k, 0, n - 1) for k in (-1, 0, 1, 2)]; jx = [np.clip(j + k, 0, n - 1) for k in (-1, 0, 1, 2)]; return c(*[c(*[a[jj, ii] for ii in ix], fu) for jj in jx], fv).astype(F)

OUTER, ON = 9000.0, 1501
_macro = {}
def macro(name):
    """Large landforms on a 6 m grid, eroded. Distances come from the shoreline."""
    if name in _macro: return _macro[name]
    a = np.linspace(-OUTER / 2, OUTER / 2, ON, dtype=F); x, z = np.meshgrid(a, a); d = shore(name, x, z); land = np.maximum(0, -d); r = np.hypot(x, z)
    wx, wz = x + 220 * fbm(x / 900, z / 900, 0, 3, 3), z + 220 * fbm(x / 900 + 40, z / 900, 0, 3, 4)
    if name == 'alpine':
        # Forested foothills round the lake, a granite wall to the east, and high peaks well behind them.
        R = ridged(wx / 1700, wz / 1700, 7, 11); hill = fbm(wx / 420, wz / 420, 0, 5, 12) * .5 + .5; h = 2 + land * .10 + smooth(25, 700, land) * (35 + 190 * hill) + smooth(900, 2600, land) * (120 + 820 * R)
        def peak(px, pz, H, rad, sx=1.0, p=1.15): q = np.hypot((wx - px) / sx, wz - pz) / rad; return H * np.exp(-q ** p * 1.35) * (.42 + .85 * R + .10 * hill)
        for q in ((-430, 2050, 1500, 720, 1.1), (-1250, 1750, 1050, 640, 1.2), (640, 3500, 1500, 820, 1.2), (1500, 3300, 1250, 800, 1.0), (-2100, 2900, 1200, 900, 1.0)): h = np.maximum(h, h * .35 + peak(*q))
        wall = smooth(30, 210, land) * smooth(120, 330, x - .22 * z) * smooth(-150, 160, z) * smooth(1050, 560, z); h = h + wall * (70 + 190 * ridged(wx / 260, wz / 260, 5, 13))
        h *= 1 - .86 * np.exp(-((x - 40 - (z - 600) * .06) / 330) ** 2) * smooth(560, 900, z) * (1 - .85 * smooth(1500, 2300, z))
        h *= smooth(-900, 100, z) * .7 + .3
    elif name == 'marina':
        R = fbm(wx / 700, wz / 700, 0, 6, 21) * .5 + .5; h = 1.6 + land * 0.05 + smooth(25, 700, land) * (40 + 210 * R) + smooth(600, 2400, land) * 260 * ridged(wx / 1800, wz / 1800, 5, 22)
    elif name == 'fjord':
        R = ridged(wx / 800, wz / 800, 7, 31); h = land * 1.6; plateau = 190 + 330 * R + 160 * fbm(wx / 500, wz / 500, 0, 4, 32); h = plateau * (1 - np.exp(-land / 85)) + smooth(300, 1500, land) * 450 * R
        # Side valleys cut the wall into separate headlands.
        h *= 0.28 + 0.72 * smooth(-.18, .22, noise(z / 330 + 3.3, x / 1500, 0, 33))
    else:
        R = fbm(wx / 500, wz / 500, 0, 6, 51) * .5 + .5; h = .5 + land * 0.05 + smooth(8, 400, land) * (30 + 160 * R) + smooth(400, 2000, land) * 420 * ridged(wx / 1400, wz / 1400, 5, 52)
    h = np.where(d > 0, 0, h); h2 = erode(h, OUTER / (ON - 1), {'alpine': 90, 'fjord': 50}.get(name, 60)); m = smooth(0, 60, land) * .6; _macro[name] = (h2 * m + h * (1 - m)).astype(F); return _macro[name]

def crag(M, name, x, z):
    """Ribs, ledges and gullies that grow with the slope, so that steep faces read as broken granite."""
    e = 14.; m = macro(name); sl = np.hypot(bilinear(m, OUTER, x + e, z) - M, bilinear(m, OUTER, x, z + e) - M) / e; k = smooth(.38, 1.0, sl); wx, wz = x + 22 * noise(x / 70, z / 70, 0, 78), z + 22 * noise(x / 70 + 9, z / 70, 0, 79)
    r = 70 * (ridged(wx / 210, wz / 210, 6, 74) - .55) + 26 * (ridged(wx / 66, wz / 66, 5, 75) - .5) + 11 * (ridged(wx / 23, wz / 23, 4, 76) - .5); st = 17.; b = M + r * k; t = b / st; f = np.floor(t); led = (f + smooth(.30, .92, t - f)) * st; return r * k + (led - b) * .55 * k + 10 * (ridged(x / 55, z / 55, 5, 77) - .5) * smooth(60, 300, M) * (1 - k)

def height(name, x, z, fine=False):
    """Final height at any point. Water level is 0. fine: with the ripples of the Jersey sand, for meshes that are close enough to show them."""
    if name == 'jersey': return seabed.surface(seabed.ground(x, z, fine)) if min(np.abs(x).min(), np.abs(z).min()) < seabed.WIDE else barnegat.flat(x, z)      # the real ground, with finer shapes round the reef
    d = shore(name, x, z); land = np.maximum(0, -d); w = np.maximum(0, d); r = np.hypot(x, z); far = np.interp(r, [100, 800], [0, 1])
    M = bilinear(macro(name), OUTER, x, z); rough = {'alpine': 1.0, 'fjord': 1.5, 'marina': .4, 'river': .35}[name]
    if name == 'fjord':
        near = land * 2.2 + 3 * fbm(x / 9, z / 9, 0, 5, 61); H = lerp(near, M, smooth(4, 45, land)); cl = ridged(x / 38 + z / 90, z / 38, 5, 62) - .5; H = H + smooth(3, 40, land) * (34 * cl + 13 * (ridged(x / 19, z / 23, 4, 63) - .5) + 40 * (ridged(x / 120 + z / 260, z / 95, 6, 76) - .5) * smooth(20, 90, land))
        D = 26 * smooth(0, 14, w) + 60 * smooth(10, 90, w) + 100 * smooth(60, 260, w) + 14 * fbm(x / 70, z / 70, 0, 4, 64) * smooth(10, 80, w)
    else:
        slope = {'alpine': .13, 'marina': .16, 'river': .16}[name]; bank = land * slope + 0.55 * smooth(1.5, 7, land) + .5 * np.maximum(0, fbm(x / 6, z / 6, 0, 4, 65)) * smooth(2, 12, land); H = lerp(bank, M, smooth(18, 120, land)) + rough * smooth(40, 200, land) * (9 * (ridged(x / 60, z / 60, 5, 66) - .5) + 2.5 * fbm(x / 12, z / 12, 0, 4, 67) + (crag(M, name, x, z) if name == 'alpine' else 0))
        if name == 'alpine': D = 0.115 * w + .9 * smooth(6, 16, w) + 8.5 * smooth(13, 40, w) + 24 * smooth(35, 130, w) + 16 * smooth(90, 200, w) + 3 * fbm(x / 34, z / 34, 0, 4, 68) * smooth(12, 40, w)
        elif name == 'marina': D = .3 * w + 3.5 * smooth(4, 20, w) + 9 * smooth(20, 70, w) + 12 * smooth(60, 150, w) + 2 * fbm(x / 30, z / 30, 0, 4, 69) * smooth(8, 30, w)
        else: D = 1.75 * smooth(0, 6.5, w) + .5 * fbm(x / 6, z / 6, 0, 3, 70) * smooth(1, 5, w) + .9 * np.exp(-((z - 24) / 9) ** 2) * smooth(3, 7, w)
    out = np.where(d > 0, -np.maximum(D, 0.02 * w), H); return (out + (0.05 * fbm(x / 1.7, z / 1.7, 0, 3, 71) + 0.02 * fbm(x / .5, z / .5, 0, 2, 72)) * (1 - far) * smooth(0, 1.2, np.abs(d))).astype(F)

def write_field(name):
    size, n = (2400.0, 1601) if name in ('fjord', 'jersey') else (1400.0, 1401); a = np.linspace(-size / 2, size / 2, n, dtype=F); x, z = np.meshgrid(a, a); h = np.concatenate([height(name, x[i:i + 200], z[i:i + 200]) for i in range(0, n, 200)])
    p = os.path.join(lvlib.OUT, 'world'); os.makedirs(p, exist_ok=True)
    with open(os.path.join(p, name + '.lvh'), 'wb') as f: f.write(struct.pack('<Iif', 0x3148564C, n, size)); f.write(h.astype('<f4').tobytes())
    print(f'  {name}.lvh {h.min():.1f}..{h.max():.1f} m')

def splat(name, x, z, h, ny):
    """Layer weights: ground, rock, gravel, snow or deep silt."""
    d = shore(name, x, z); land = np.maximum(0, -d); n1 = fbm(x / 23, z / 23, 0, 5, 81); n2 = fbm(x / 3.1, z / 3.1, 0, 4, 82); st = 1 - ny
    rock = smooth(.16, .34, st + .07 * n1 + .05 * n2); 
    if name == 'fjord': rock = np.maximum(rock, 1 - smooth(4, 25, land + 8 * n1)); rock = np.maximum(rock, smooth(.1, .24, st + .1 * n1))
    grav = 1 - smooth(2.2, 5.5, land + 2.2 * n1 + 1.2 * n2) if name != 'fjord' else (h < 1).astype(F)
    if name == 'alpine': grav = np.maximum(grav, .8 * smooth(.25, .5, n1) * (land < 40))
    snow = smooth(520, 760, h + 170 * n1 + 60 * n2) * smooth(.60, .34, st) if name == 'alpine' else np.zeros_like(h); silt = smooth(-9, -20, h); w = np.stack([np.ones_like(h), rock, grav, np.zeros_like(h)], -1)
    w[..., 0] *= (1 - rock) * (1 - grav); w[..., 1] *= 1 - grav * (h < 2); w[..., 2] = grav * np.where(h < 2, 1, 1 - rock); w[..., :3] *= (1 - np.maximum(snow, silt))[..., None]; w[..., 3] = np.maximum(snow, silt); return w / np.maximum(w.sum(-1, keepdims=True), 1e-5)

def chunk(name, tag, size, n, hole, splat_n, centre=(0, 0), parts=1):
    """One square terrain ring as meshes plus a splat texture. hole = half size of the square left out."""
    cx, cz = centre; a = np.linspace(-size / 2, size / 2, n, dtype=F); x, z = np.meshgrid(a + cx, a + cz); e = size / (n - 1); h = np.concatenate([height(name, x[i:i + 160], z[i:i + 160]) for i in range(0, n, 160)])
    if hole: h = np.where((np.abs(x) < hole - e * .5) & (np.abs(z) < hole - e * .5), h - e * .6, h)
    gz, gx = np.gradient(h, e); N = norm(np.stack([-gx, np.ones_like(h), -gz], -1)); uv = np.stack([x - cx, z - cz], -1) / size + .5; q = (n - 1) // parts
    for pj in range(parts):
        for pi in range(parts):
            sl = (slice(pj * q, (pj + 1) * q + 1), slice(pi * q, (pi + 1) * q + 1)); X, Z, H = x[sl], z[sl], h[sl]; k = X.shape[0]; t = grid_tris(k, k); c = np.stack([X, H, Z], -1).reshape(-1, 3)
            if hole: m = c[t].mean(1); ins = np.maximum(np.abs(m[:, 0]), np.abs(m[:, 2])) < hole - e * 1.5; t = t[~ins]
            f = np.cross(c[t[:, 1]] - c[t[:, 0]], c[t[:, 2]] - c[t[:, 0]])[:, 1].sum(); t = t if f > 0 else t[:, ::-1]
            if len(t) == 0: continue
            used = np.unique(t); remap = np.zeros(len(c), np.int32); remap[used] = np.arange(len(used)); Mesh().add(f'Terrain_{name}_{tag}', c[used], remap[t], uv[sl].reshape(-1, 2)[used], N[sl].reshape(-1, 3)[used]).save(f'terrain/{name}_{tag}_{pj}{pi}')
    paint(name, tag, size, splat_n, centre)

def paint(name, tag, size, splat_n, centre=(0, 0)):
    """The splat texture of one ring: how much of each ground lies where."""
    cx, cz = centre; p = os.path.join(lvlib.OUT, 'splat'); os.makedirs(p, exist_ok=True); p = os.path.join(p, f'{name}_{tag}_{splat_n}.rgba'); s = np.linspace(-size / 2, size / 2, splat_n, dtype=F); rows = []
    [os.remove(f) for f in glob.glob(os.path.join(lvlib.OUT, 'splat', f'{name}_{tag}_*.rgba')) if f != p]      # the same ring in another size
    if name == 'jersey':   # fine sand, coarse sand, shell, silt
        seabed.over(lambda x, z: (seabed.weights(seabed.ground(x, z, tag == 'near')) * 255 + .5).astype(np.uint8), s + cx, s + cz, 64).tofile(p); return
    for i in range(0, splat_n, 128):
        sx, sz = np.meshgrid(s + cx, s[i:i + 128] + cz); hh = height(name, sx, sz); ee = max(size / splat_n, .35); ny = 1 / np.sqrt(1 + ((height(name, sx + ee, sz) - hh) / ee) ** 2 + ((height(name, sx, sz + ee) - hh) / ee) ** 2); rows.append((splat(name, sx, sz, hh, ny) * 255 + .5).astype(np.uint8))
    np.concatenate(rows).tofile(p)

# ---------------------------------------------------------------- the sand of the Jersey reef
TILE, FULL = 12.5, (-37.5, 50., -37.5, 50.)   # side of a tile in metres; the part with the wrecks (x from and to, z from and to) gets a point every 5 cm, the rest every 10
def drawn(x, z):
    """Height of the sand as the tiles show it: with its ripples, which run out towards the smoother ring outside so that the two meet."""
    half = seabed.NEAR / 2; far = 1600 / 1024; h = height('jersey', x, z, True); rim = half - np.maximum(np.abs(x), np.abs(z))     # far: distance between the points of the ring outside
    if rim.min() < 4: u, v = (x + 800) / far, (z + 800) / far; iu, iv = np.floor(u), np.floor(v); fu, fv = u - iu, v - iv; g = lambda p, q: height('jersey', (iu + p) * far - 800, (iv + q) * far - 800); h = lerp((g(0, 0) * (1 - fu) + g(1, 0) * fu) * (1 - fv) + (g(0, 1) * (1 - fu) + g(1, 1) * fu) * fv, h, smooth(0, 4, rim))
    return h

def write_sand():
    """The same sand for everything that touches it: sinkers, fish and crabs. A point every 10 cm, in the format of the depth map, found by Bathymetry.Load beside it."""
    n = 2001; a = np.linspace(-seabed.NEAR / 2, seabed.NEAR / 2, n, dtype=F); h = seabed.over(drawn, a, a, 64); p = os.path.join(lvlib.OUT, 'world'); os.makedirs(p, exist_ok=True)
    with open(os.path.join(p, 'jersey_sand.lvh'), 'wb') as f: f.write(struct.pack('<Iif', 0x3148564C, n, seabed.NEAR)); f.write(h.astype('<f4').tobytes())
    print(f'  jersey_sand.lvh {h.min():.2f}..{h.max():.2f} m')

def sand_tiles():
    """
    The square of sea floor round the wrecks, 200 m across, as tiles with their own distance versions. Every ripple from half a metre up is in the mesh, so it casts its shadow, hides what lies
    behind it and shows in ray tracing. The edge of a tile hangs down a little all round, which closes the cracks between two tiles of different detail.
    """
    half = seabed.NEAR / 2; k = int(round(seabed.NEAR / TILE))
    if not SAND_TILES: [os.remove(f) for f in glob.glob(os.path.join(lvlib.OUT, 'meshes', 'terrain', 'jersey_near_*.lvm'))]      # the big pieces this square was made of before
    def tile(ij):
        i, j = ij; x0, z0 = -half + i * TILE, -half + j * TILE; mid = (x0 + TILE / 2, z0 + TILE / 2); close = FULL[0] < mid[0] < FULL[1] and FULL[2] < mid[1] < FULL[3]; n = 240 if close else 120; e = TILE / n
        a = np.arange(-1, n + 2, dtype=F) * e; x, z = np.meshgrid(a + x0, a + z0); h = drawn(x, z)
        out = []; level = 0
        for step in ((1, 2, 4, 8) if close else (1, 2, 4)):
            if step == 1: H, X, Z = h[1:-1, 1:-1], x[1:-1, 1:-1], z[1:-1, 1:-1]; gx, gz = (h[1:-1, 2:] - h[1:-1, :-2]) / (2 * e), (h[2:, 1:-1] - h[:-2, 1:-1]) / (2 * e)
            else:                # a point of a coarser version stands for the ground round it
                w = step // 2; q = np.pad(h, w - 1 if w > 1 else 0, 'edge') if w > 1 else h; c = np.cumsum(np.cumsum(np.pad(q, ((1, 0), (1, 0))), 0, dtype=np.float64), 1); m = 2 * w + 1; mean = ((c[m:, m:] - c[:-m, m:] - c[m:, :-m] + c[:-m, :-m]) / (m * m)).astype(F); H = mean[::step, ::step]; X, Z = x[1:-1:step, 1:-1:step], z[1:-1:step, 1:-1:step]; gz, gx = np.gradient(H, e * step)
            nn = H.shape[0]; N = norm(np.stack([-gx, np.ones_like(H), -gz], -1)).reshape(-1, 3); V = np.stack([X, H, Z], -1).reshape(-1, 3); t = grid_tris(nn, nn); f = np.cross(V[t[:, 1]] - V[t[:, 0]], V[t[:, 2]] - V[t[:, 0]])[:, 1].sum(); t = t if f > 0 else t[:, ::-1]
            idx = np.arange(nn * nn).reshape(nn, nn); ring = np.concatenate([idx[0, :-1], idx[:-1, -1], idx[-1, :0:-1], idx[:0:-1, 0]]); low = V[ring] - (0, .10 + .02 * step, 0); a0 = ring; a1 = np.roll(ring, -1); b0 = len(V) + np.arange(len(ring)); b1 = np.roll(b0, -1); skirt = np.concatenate([np.stack([a0, a1, b0], 1), np.stack([a1, b1, b0], 1)]); mm = V.mean(0); W = np.concatenate([V, low]).astype(F); cc = np.cross(W[skirt[:, 1]] - W[skirt[:, 0]], W[skirt[:, 2]] - W[skirt[:, 0]]); skirt = skirt if ((W[skirt].mean(1) - mm) * cc)[:, ::2].sum() > 0 else skirt[:, ::-1]
            N = np.concatenate([N, N[ring]]).astype(F); uv = np.stack([W[:, 0], W[:, 2]], -1) / seabed.NEAR + .5; out.append((f'terrain/jersey_near_{j:02d}{i:02d}_LOD{level}', W, np.concatenate([t, skirt]), uv.astype(F), N)); level += 1
        return out
    height('jersey', np.zeros((1, 1), F), np.zeros((1, 1), F), True); tris = 0
    with ThreadPoolExecutor(max(1, min(8, os.cpu_count() or 1))) as pool:
        for made in pool.map(tile, SAND_TILES or [(i, j) for j in range(k) for i in range(k)]):
            for name, v, t, uv, nn in made: tris += len(t); Mesh().add('Terrain_jersey_near', v, t, uv, nn).save(name, quiet=True)
    print(f'  sand tiles: {k * k}, {tris / 1e6:.1f} million triangles in all versions')
SAND_TILES = None   # a list of (column, row) makes only those

# ---------------------------------------------------------------- the real coast and sea floor round the reef
COAST_TILE = 400.
def write_coast():
    """The whole 10 km for everything that touches it, found by Bathymetry.Load beside jersey.lvh. Format LVH2: like the others, with the middle of the square."""
    h = barnegat.grids()[0]; p = os.path.join(lvlib.OUT, 'world'); os.makedirs(p, exist_ok=True)
    with open(os.path.join(p, 'jersey_coast.lvh'), 'wb') as f: f.write(struct.pack('<Iifff', 0x3248564C, barnegat.N, barnegat.SIZE, *barnegat.CENTRE)); f.write(h.astype('<f4').tobytes())
    print(f'  jersey_coast.lvh {h.min():.1f}..{h.max():.1f} m')

def skirted(x, z, h, drop, uv):
    """A sheet of ground whose rim hangs down, which closes the cracks to a neighbour of different detail."""
    nz, nx = h.shape; gz, gx = np.gradient(h, z[1, 0] - z[0, 0], x[0, 1] - x[0, 0]); N = norm(np.stack([-gx, np.ones_like(h), -gz], -1)).reshape(-1, 3); V = np.stack([x, h, z], -1).reshape(-1, 3); t = grid_tris(nx, nz); t = t if np.cross(V[t[:, 1]] - V[t[:, 0]], V[t[:, 2]] - V[t[:, 0]])[:, 1].sum() > 0 else t[:, ::-1]
    idx = np.arange(nx * nz).reshape(nz, nx); rim = np.concatenate([idx[0, :-1], idx[:-1, -1], idx[-1, :0:-1], idx[:0:-1, 0]]); b0 = len(V) + np.arange(len(rim)); a1, b1 = np.roll(rim, -1), np.roll(b0, -1); s = np.concatenate([np.stack([rim, a1, b0], 1), np.stack([a1, b1, b0], 1)]); W = np.concatenate([V, V[rim] - (0, drop, 0)]).astype(F); c = np.cross(W[s[:, 1]] - W[s[:, 0]], W[s[:, 2]] - W[s[:, 0]]); s = s if ((W[s].mean(1) - V.mean(0)) * c)[:, ::2].sum() > 0 else s[:, ::-1]
    return W, np.concatenate([t, s]), uv(W[:, 0], W[:, 2]).astype(F), np.concatenate([N, N[rim]]).astype(F)

def coast_tiles():
    """Tiles of 400 m. Where the ground is so even that wider steps give the same shape to 4 cm, the mesh has fewer points. A tile that lies deep under water all over is called deep: it stops being drawn sooner."""
    H = barnegat.grids()[0]; q = int(COAST_TILE / barnegat.CELL); k = (barnegat.N - 1) // q; xs, zs = barnegat.WEST + barnegat.CELL * np.arange(barnegat.N, dtype=F), barnegat.SOUTH + barnegat.CELL * np.arange(barnegat.N, dtype=F); tris = n = 0; uv = lambda x, z: np.stack([(x - barnegat.WEST) / barnegat.SIZE, (z - barnegat.SOUTH) / barnegat.SIZE], -1)
    [os.remove(f) for f in glob.glob(os.path.join(lvlib.OUT, 'meshes', 'terrain', 'jersey_far_*.lvm')) + glob.glob(os.path.join(lvlib.OUT, 'meshes', 'terrain', 'jersey_coast_*.lvm')) + glob.glob(os.path.join(lvlib.OUT, 'meshes', 'terrain', 'jersey_deep_*.lvm'))]
    def between(h, s): c = h[::s, ::s]; i = np.arange(q + 1) / s; a = np.minimum(i.astype(int), len(c) - 2); f = (i - a)[None]; u = c[:, a] * (1 - f) + c[:, a + 1] * f; return u[a] * (1 - f.T) + u[a + 1] * f.T
    for j in range(k):
        for i in range(k):
            x0, z0 = barnegat.WEST + i * COAST_TILE, barnegat.SOUTH + j * COAST_TILE
            if -800 <= x0 < 800 and -800 <= z0 < 800: continue      # the finer ring round the reef
            sl = (slice(j * q, (j + 1) * q + 1), slice(i * q, (i + 1) * q + 1)); h = H[sl]; x, z = np.meshgrid(xs[sl[1]], zs[sl[0]]); top = h.max(); first = next((s for s in (5, 2) if np.abs(between(h, s) - h).max() < .04), 1); n += 1
            for l, s in enumerate([first] + [s for s in (4, 10, 25) if s > first][:2]): v, t, u, nn = skirted(x[::s, ::s], z[::s, ::s], h[::s, ::s], .15 + .12 * s, uv); tris += len(t); Mesh().add('Terrain_jersey_coast', v, t, u, nn).save(f'terrain/jersey_{"deep" if top < -6 else "coast"}_{j:02d}{i:02d}_LOD{l}', quiet=True)
    print(f'  coast tiles: {n}, {tris / 1e6:.1f} million triangles in all versions')
    # The land beyond the square, seen as a low line on the horizon. Only what rises out of the water.
    h = barnegat.grids()[1].copy(); x, z = np.meshgrid(barnegat.FAR_WEST + barnegat.FAR_CELL * np.arange(barnegat.FAR_NX, dtype=F), barnegat.FAR_SOUTH + barnegat.FAR_CELL * np.arange(barnegat.FAR_NZ, dtype=F)); inside = (x > barnegat.WEST) & (x < barnegat.WEST + barnegat.SIZE) & (z > barnegat.SOUTH) & (z < barnegat.SOUTH + barnegat.SIZE); h[inside] -= 1.5
    side = barnegat.FAR_CELL * (barnegat.FAR_NZ - 1); v, t, u, nn = skirted(x, z, h, 1., lambda x, z: np.stack([(x - barnegat.FAR_WEST) / side, (z - barnegat.FAR_SOUTH) / side], -1)); c = v[t]; deep = barnegat.WEST + 120, barnegat.WEST + barnegat.SIZE - 120, barnegat.SOUTH + 120, barnegat.SOUTH + barnegat.SIZE - 120
    m = c.mean(1); t = t[(c[..., 1].max(1) > -1.5) & ~((m[:, 0] > deep[0]) & (m[:, 0] < deep[1]) & (m[:, 2] > deep[2]) & (m[:, 2] < deep[3]))]; used = np.unique(t); re = np.zeros(len(v), np.int32); re[used] = np.arange(len(used)); Mesh().add('Terrain_jersey_far', v[used], re[t], u[used], nn[used]).save('terrain/jersey_far_00')

def paint_coast():
    """What covers the land: sand, green, yards of gravel, mud. One picture for the square, one for the land beyond."""
    p = os.path.join(lvlib.OUT, 'splat'); os.makedirs(p, exist_ok=True); side = barnegat.FAR_CELL * (barnegat.FAR_NZ - 1)
    for tag, n, x0, z0, size in (('coast', 4096, barnegat.WEST, barnegat.SOUTH, barnegat.SIZE), ('far', 2048, barnegat.FAR_WEST, barnegat.FAR_SOUTH, side)):
        [os.remove(f) for f in glob.glob(os.path.join(p, f'jersey_{tag}_*.rgba'))]; a = (np.arange(n, dtype=F) + .5) / n * size
        def get(x, z):
            if tag == 'coast': return coast.cover(x, z, barnegat.flat(x, z))
            g = barnegat.grids()[1]; u, v = np.clip((x - x0) / barnegat.FAR_CELL, 0, barnegat.FAR_NX - 1).round().astype(int), np.clip((z - z0) / barnegat.FAR_CELL, 0, barnegat.FAR_NZ - 1).round().astype(int); w = coast.cover(x, z, g[v, u]); w[..., 1] += w[..., 2]; w[..., 2] = 0; return w
        seabed.over(lambda x, z: (get(x, z) * 255 + .5).astype(np.uint8), a + x0, a + z0, 128).tofile(os.path.join(p, f'jersey_{tag}_{n}.rgba'))

def scatter(name, seed=5):
    """Instance lists: kind, x, y, z, yaw, scale. Trees stand on soil, away from docks and buildings."""
    r = np.random.RandomState(seed); L = []
    def slope(x, z): e = 1.0; h = height(name, x, z); return h, np.hypot(height(name, x + e, z) - h, height(name, x, z + e) - h)
    def put(kind, x, z, h, s, ok): 
        for i in np.nonzero(ok)[0]: L.append((kind, x[i], h[i], z[i], r.rand() * 360, s[i]))
    def ring(n, r0, r1, p=.5): a = r.rand(n) * 2 * np.pi; q = r0 + (r1 - r0) * r.rand(n) ** p; return (np.cos(a) * q).astype(F), (np.sin(a) * q).astype(F)
    clear = {'alpine': lambda x, z: ((x > -7) & (x < 12) & (z < 5) & (z > -14)) | (np.hypot(x + 9, z - 9) < 5) | (np.hypot(x + 27, z - 43) < 4), 'marina': lambda x, z: (x > -36) & (x < 16) & (z > -12) & (z < 66), 'river': lambda x, z: np.abs(x) < 11, 'fjord': lambda x, z: x * 0 > 1, 'jersey': lambda x, z: x * 0 > 1}[name]
    if name == 'jersey': clear = None
    if name not in ('fjord', 'jersey'):
        for n, r0, r1, kinds in ((1700, 8, 150, 'near'), (26000, 90, 900, 'mid'), (60000, 600, 2800, 'far')):
            x, z = ring(n, r0, r1, .6); d = shore(name, x, z); h, s = slope(x, z); dens = fbm(x / 60, z / 60, 0, 3, 91); line = 430 + 110 * dens if name == 'alpine' else 900
            ok = (-d > (3.5 if name != 'marina' else 6)) & (s < .95) & (h < line) & ~clear(x, z) & (dens > -.32) & (h > .5); sc = np.clip(r.normal(1, .22, n), .45, 1.6)
            if kinds == 'near':
                keep = np.ones(n, bool); P = np.stack([x, z], 1)
                for i in range(n):
                    if ok[i] and i and ((np.hypot(P[:i, 0] - x[i], P[:i, 1] - z[i]) < 2.6 * sc[i]) & ok[:i] & keep[:i]).any(): keep[i] = False
                ok &= keep
            put('tree', x, z, h, sc, ok)
        x, z = ring(5200, 3, 85, .75); d = shore(name, x, z); h, s = slope(x, z); put('fern', x, z, h, np.clip(r.normal(1, .3, len(x)), .4, 1.8), (-d > 4) & (s < .8) & ~clear(x, z) & (r.rand(len(x)) < .28))
        x, z = ring(60000, 2, 60, .8); d = shore(name, x, z); h, s = slope(x, z); g = fbm(x / 5, z / 5, 0, 3, 92); put('grass', x, z, h, np.clip(r.normal(1, .3, len(x)), .4, 1.9), (-d > (2.4 if name != 'river' else 1.4)) & (s < .75) & (g > -.1) & ~(clear(x, z) if name == 'marina' else x * 0 > 1))
    x, z = ring(9000 if name not in ('fjord', 'jersey') else 10, 1.5, 70, .85); d = shore(name, x, z); h, s = slope(x, z); put('rock', x, z, h, np.clip(r.lognormal(-1.15, .55, len(x)), .08, 1.5), (d > -7) & (d < 11) & (r.rand(len(x)) < (.075 if name != 'river' else .12)) & ~(np.abs(x) < 2.0) )
    x, z = ring(90000 if name in ('alpine', 'river') else 10 if name == 'jersey' else 8000, 1.0, 26, .8); d = shore(name, x, z); h, s = slope(x, z); put('pebble', x, z, h, np.clip(r.lognormal(-.1, .45, len(x)), .3, 3.2), (d > -4.5) & (d < 13) & (name != 'fjord'))
    if name in ('alpine', 'river', 'marina'):
        x, z = ring(16000, 3, 60, .8); d = shore(name, x, z); h, s = slope(x, z); g = fbm(x / 6, z / 6, 0, 3, 93); put('weed', x, z, h, np.clip(r.normal(1, .3, len(x)), .4, 1.7), (h < -.7) & (h > -7) & (g > .12) & (r.rand(len(x)) < .6))
    p = os.path.join(lvlib.OUT, 'scatter'); os.makedirs(p, exist_ok=True)
    with open(os.path.join(p, name + '.txt'), 'w') as f: f.write('\n'.join('%s %.3f %.3f %.3f %.1f %.3f' % t for t in L))
    c = {}; [c.__setitem__(t[0], c.get(t[0], 0) + 1) for t in L]; print('  scatter', name, c)

def build():
    for name in os.environ.get('LVN_SECTORS', 'alpine marina fjord river jersey').split():
        write_field(name)
        if name == 'jersey': write_sand(); write_coast(); sand_tiles(); paint(name, 'near', seabed.NEAR, 8192); coast_tiles(); paint_coast(); chunk(name, 'mid', 1600, 1025, 99.5, 4096, parts=2); scatter(name); continue
        chunk(name, 'near', 160, 1025, 0, 4096, parts=2)
        chunk(name, 'mid', 1600, 1025, 79.5, 4096, parts=2); chunk(name, 'far', 9000, 1201, 796, 4096, parts=2); scatter(name)
