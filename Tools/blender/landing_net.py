"""The long-handled landing net: aluminium hoop, cast yoke, two-part handle, foam grips and a knotted nylon bag on bones.

  blender -b --factory-startup --python Tools/blender/landing_net.py -- GeneratedRaw/items/LandingNet [textures] [model]

Writes LandingNet.fbx (NetFrame and NetBag, _LOD0 to _LOD2, on one skeleton) and BaseColor, Normal and Mask maps for each material, dry and wet.
Also runs with the bpy module instead of Blender. Everything is made from numbers here; nothing is bought or downloaded.

Net space is Unity's: the hoop's middle at zero, the bag towards -y, the handle towards -z. The bag's rest shape is that of Scripts/Landing/BagCloth.cs."""
import sys, os, math, numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
try: import PIL
except ImportError: import minipil   # Blender comes without Pillow
from lvlib import noise, fbm, smooth, lerp, norm, tube, lathe, box, look, sd_box, sd_cone, smin, smax, vertex_normals

TAU = 2 * math.pi; HOOP, TUBE = .32, .008
COLS, ROWS = 12, 7; DOWN = np.array([0, .12, .25, .38, .50, .62, .75]); WIDE = np.array([.320, .2918, .2613, .2308, .2027, .1745, .020])   # BagCloth.Down and Wide
MESHES, BAR, TWINE = 56, .0235, .00095                           # meshes round the hoop, knot to knot, radius of the twine
PXM, SIZE = 8192, 4096                                             # texels per metre on metal and grips; every map is this large
Y2Z = np.array([[1, 0, 0, 0], [0, 0, 1, 0], [0, 1, 0, 0], [0, 0, 0, 1.]])   # a lathe about z

# ---------------------------------------------------------------- where each part lies in its maps: x, y in texels, texels round it, metres along it for each strip
INNER_R, OUTER_R = .0140, .0165
ATLAS = {
    'NetHandle': {'outer': (0, 0, 850, .5, 3), 'inner': (2580, 0, 720, .5, 2)},
    'NetFrame': {'hoop': (0, 0, 440, .5, 5), 'bolt': (2240, 0, 400, .05, 1), 'yoke': (2240, 440, None, None, None)},
    'NetGrip': {'rear': (0, 0, 1100, .5, 1), 'front': (1130, 0, 1080, .3, 1), 'collar': (2240, 0, 1160, .1, 1), 'butt': (2240, 900, 1160, .1, 1)},
}
YOKE_PX, YOKE_CELL = 12000, (1300, 880)                          # texels per metre on the yoke, and the room for each of its six sides

def fold(part, uv, mat):
    """Lays (share round, metres along) into the strips of a map. Rows must be split at the strip ends."""
    x, y, w, length, n = ATLAS[mat][part]; k = np.clip(np.floor((uv[:, 1] + uv[:, 2]) / length + 1e-6), 0, n - 1); return np.stack([(x + k * (w + 10) + 2 + uv[:, 0] * (w - 4)) / SIZE, (y + (uv[:, 1] - k * length) * PXM) / SIZE], 1)

# ---------------------------------------------------------------- geometry
class Part:
    """Triangles by material, with four bone weights at every vertex. Bone 0 is Root, the others are Bag_r_c for rows 1 to 6."""
    def __init__(self): self.p = {}
    def add(self, mat, v, t, uv, n=None, w=None, b=None):
        v = np.asarray(v, float); n = vertex_normals(v, t) if n is None else n
        if w is None: w = np.tile([1., 0, 0, 0], (len(v), 1)); b = np.zeros((len(v), 4), int)
        self.p.setdefault(mat, []).append((v, np.asarray(t), np.asarray(uv, float), np.asarray(n, float), w, b))
    def joined(self):
        out = [[], [], [], [], [], [], []]; base = 0
        for i, mat in enumerate(sorted(self.p)):
            for v, t, uv, n, w, b in self.p[mat]:
                for l, a in zip(out, (v, t + base, uv, n, w, b, np.full(len(t), i))): l.append(a)
                base += len(v)
        return sorted(self.p), [np.concatenate(l) for l in out]

def round_part(m, mat, part, path, r, sides, start=0.0, steps=1, caps=False):
    """A tube whose skin is cut where its map strip ends. start is where along the part it begins."""
    path = np.asarray(path, float); s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]) + start; length = ATLAS[mat][part][3]; edges = [e for e in np.arange(1, 9) * length if s[0] + 1e-6 < e < s[-1] - 1e-6]
    q = np.unique(np.round(np.concatenate([s, edges]), 7)); path = np.stack([np.interp(q, s, path[:, i]) for i in range(3)], 1); r = np.interp(q, s, np.broadcast_to(r, s.shape)); v, t, uv, n = tube(path, r, sides, caps=False, uround=1.0)
    row = sides + 1; k = np.zeros(len(q), int)
    for i in range(len(q) - 1):
        mid = np.floor((q[i] + q[i + 1]) / 2 / length); tri = t[(t.min(1) >= i * row) & (t.max(1) < (i + 2) * row)] - i * row; vs = v[i * row:(i + 2) * row]; u = uv[i * row:(i + 2) * row, 0]; along = np.repeat(q[i:i + 2], row); m.add(mat, vs, tri, fold(part, np.stack([u, along, mid * length + length * .5 - along], 1), mat), n[i * row:(i + 2) * row])

def turned(m, mat, part, profile, at, sides, start=0.0, M=None):
    """A lathed piece along z. profile is (radius, z)."""
    v, t, uv, n = lathe(profile, sides, uvscale=1.0); u = np.tile(np.linspace(0, 1, sides + 1), len(v) // (sides + 1)); along = uv[:, 1] + start; R = (Y2Z if M is None else M)[:3, :3]; v = v @ R.T + np.array(at, float); n = n @ R.T
    if np.linalg.det(R) < 0: t = t[:, ::-1]
    m.add(mat, v, t, fold(part, np.stack([u, np.minimum(along, ATLAS[mat][part][3] * .98), 0 * u], 1), mat), n)

def yoke_field(p):
    x, y, z = p; d = sd_box(p, (0, 0, -.338), (.036, .0150, .021), .008); a = np.sqrt(x * x + z * z); ang = np.arctan2(x, -z); ring = np.sqrt((a - HOOP) ** 2 + y * y) - np.interp(np.abs(ang), [0, .12, .17, .20], [.0148, .0140, .0118, .0112]); ring = smax(ring, np.abs(ang) * HOOP - .062, .003)
    d = smin(d, ring, .010); d = smin(d, sd_cone(p, (0, 0, -.345), (0, 0, -.425), .0225, .0190), .014); d = smax(d, -(z + .428), .003)
    for s in (-1, 1): d = smin(d, sd_cone(p, (s * .030, 0, -.350), (s * .014, 0, -.398), .0085, .0060), .012)   # two webs
    d = smax(d, -(np.sqrt(np.maximum(np.abs(x) - .009, 0) ** 2 + (z + .336) ** 2) - .0068 + 1000 * np.maximum(0, .0112 - np.abs(y))), .0016)   # a shallow recess on both faces
    for s in (-1, 1): d = smax(d, -(np.sqrt((x - s * .031) ** 2 + (z + .336) ** 2) - .0072 + 1000 * np.maximum(0, .0128 - np.abs(y))), .001)
    d = smin(d, np.maximum(np.sqrt((a - .0205 * 0 - np.sqrt(x * x + z * z)) ** 2) * 0 + np.sqrt(x * x + y * y) - .0212, np.abs(z + .420) - .0042), .002); hole = np.maximum(np.sqrt(x * x + y * y) - INNER_R - .0002, z + .372); return smax(d, -hole, .001)

def isosurface(f, lo, hi, h):
    """Surface nets: one vertex in each cell that the surface crosses. No library needed."""
    lo = np.array(lo, float); n = np.ceil((np.array(hi) - lo) / h).astype(int) + 1; ax = [lo[i] + np.arange(n[i]) * h for i in range(3)]; d = f((ax[0][:, None, None], ax[1][None, :, None], ax[2][None, None, :])); d = np.broadcast_to(d, n); neg = d < 0
    c = [(i, j, k) for i in (0, 1) for j in (0, 1) for k in (0, 1)]; sl = lambda o: tuple(slice(o[i], n[i] - 1 + o[i]) for i in range(3)); cnt = sum(neg[sl(o)].astype(int) for o in c); cell = (cnt > 0) & (cnt < 8); idx = -np.ones(cell.shape, int); idx[cell] = np.arange(cell.sum()); ijk = np.argwhere(cell); acc = np.zeros((len(ijk), 3)); num = np.zeros(len(ijk))
    for a in c:
        for b in c:
            if sum(b) - sum(a) != 1 or any(q < p for p, q in zip(a, b)): continue
            da, db = d[tuple((ijk + a).T)], d[tuple((ijk + b).T)]; x = (da < 0) != (db < 0); t = np.where(x, da / np.where(x, da - db, 1), 0)[:, None]; acc += np.where(x[:, None], np.array(a) + (np.array(b) - np.array(a)) * t, 0); num += x
    v = lo + (ijk + acc / num[:, None]) * h; tris = []
    for a in range(3):
        b, e = (a + 1) % 3, (a + 2) % 3; s0 = [slice(1, n[i] - 1) for i in range(3)]; s0[a] = slice(0, n[a] - 1); s1 = list(s0); s1[a] = slice(1, n[a]); A, B = neg[tuple(s0)], neg[tuple(s1)]; at = np.argwhere(A != B); off = np.ones(3, int); off[a] = 0; at = at + off; inside = neg[tuple(at.T)]
        g = lambda i, j: idx[tuple((at - np.eye(3, dtype=int)[b] * i - np.eye(3, dtype=int)[e] * j).T)]; q = np.stack([g(1, 1), g(0, 1), g(0, 0), g(1, 0)], 1); q[~inside] = q[~inside][:, ::-1]; tris += [q[:, [0, 1, 2]], q[:, [0, 2, 3]]]
    return v, np.concatenate(tris)

def yoke(m, h):
    v, t = isosurface(yoke_field, (-.075, -.03, -.435), (.075, .03, -.30), h); e = h * .5; n = norm(np.stack([yoke_field((v + np.eye(3)[k] * e).T) - yoke_field((v - np.eye(3)[k] * e).T) for k in range(3)], 1)); fn = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]])
    if np.einsum('ij,ij->i', fn, n[t[:, 0]]).sum() < 0: t = t[:, ::-1]
    f = norm(np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]])) + .35 * n[t].mean(1); k = np.abs(f).argmax(1); side = k * 2 + (f[np.arange(len(f)), k] > 0)
    for s in range(6):
        tt = t[side == s]
        if len(tt) == 0: continue
        used, inv = np.unique(tt, return_inverse=True); vv = v[used]; m.add('NetFrame', vv, inv.reshape(-1, 3), yoke_uv(vv, s), n[used])
def yoke_uv(v, s):
    x0, y0 = ATLAS['NetFrame']['yoke'][:2]; a, b = [(2, 1), (0, 2), (0, 1)][s // 2]; lo = {0: -.076, 1: -.031, 2: -.436}; cx, cy = x0 + (s % 1) * 0, 0; col, row = 0, s; return np.stack([(x0 + 4 + (v[:, a] - lo[a]) * YOKE_PX * .8) / SIZE, (y0 + 4 + row * 600 + (v[:, b] - lo[b]) * YOKE_PX * (.8 if b != 2 else .8 * 580 / (.136 * YOKE_PX * .8))) / SIZE], 1)

def frame(lod):
    m = Part(); q = (1, .5, .25)[lod]; sd = lambda n: max(6, int(n * q)); a = np.linspace(0, TAU, int(241 * q) | 1) + math.pi; hoop = np.stack([HOOP * np.sin(a), 0 * a, HOOP * np.cos(a)], 1); round_part(m, 'NetFrame', 'hoop', hoop, TUBE, sd(24)); z = lambda *k: [(0, 0, -i) for i in k]
    round_part(m, 'NetHandle', 'inner', z(.372, 1.24), INNER_R, sd(40)); round_part(m, 'NetHandle', 'outer', z(1.21, 2.29), OUTER_R, sd(40))
    foam = lambda a, b, r: [(OUTER_R, -a), (r - .002, -a - .0004), (r - .0004, -a - .003), (r, -a - .012), (r + .0006, -(a + b) / 2), (r, -b + .012), (r - .0004, -b + .003), (r - .002, -b + .0004), (OUTER_R, -b)]
    turned(m, 'NetGrip', 'front', foam(1.38, 1.62, .0208), (0, 0, 0), sd(48)); turned(m, 'NetGrip', 'rear', foam(1.88, 2.29, .0214), (0, 0, 0), sd(48))
    turned(m, 'NetGrip', 'collar', [(INNER_R, -1.165), (.0172, -1.166), (.0186, -1.170), (.0190, -1.176), (.0222, -1.182), (.0226, -1.186), (.0226, -1.226), (.0218, -1.231), (.0196, -1.236), (.0194, -1.246), (OUTER_R, -1.248)], (0, 0, 0), sd(64))
    turned(m, 'NetGrip', 'butt', [(.0210, -2.286), (.0226, -2.288), (.0230, -2.292), (.0230, -2.304), (.0222, -2.311), (.0200, -2.316), (.0140, -2.319), (0, -2.320)], (0, 0, 0), sd(64)); yoke(m, (.0011, .0024, .0055)[lod])
    if lod < 2:
        for k in range(int(28)):   # ribs that the hand turns the lock with
            b = k * TAU / 28; v, t, uv, n = box(.0022, .0016, .036, bevel=.0006, seg=1); c, s = math.cos(b), math.sin(b); R = np.array([[-s, c, 0], [c, s, 0], [0, 0, 1.]]).T; v = v @ R.T + np.array([c, s, 0]) * .0228 + np.array([0, 0, -1.206]); n = n @ R.T; t = t[:, ::-1] if np.linalg.det(R) < 0 else t; m.add('NetGrip', v, t, fold('collar', np.stack([np.full(len(v), (k + .5) / 28) + v[:, 0] * 0, .04 + (v[:, 2] + 1.206) * .8, 0 * v[:, 0]], 1), 'NetGrip'), n)
        for s in (-1, 1):   # a bolt with washer and nut through each end of the hoop
            at = (s * .031, 0, -.336); up = np.eye(4); hexa = 6
            for sg in (1, -1):
                D = np.array([[1, 0, 0, 0], [0, sg, 0, 0], [0, 0, 1, 0], [0, 0, 0, 1.]]); turned(m, 'NetFrame', 'bolt', [(0, .0127), (.0066, .0127), (.0067, .0129), (.0067, .0136), (.0064, .0138), (0, .0138)], at, sd(36), M=D); turned(m, 'NetFrame', 'bolt', [(0, .0137), (.0047, .0137), (.0050, .0141), (.0050, .0170), (.0046, .0176), (0, .0176)], at, hexa, .012, M=D)
                if sg < 0: turned(m, 'NetFrame', 'bolt', [(0, .0175), (.0029, .0175), (.0029, .0204), (.0024, .0209), (0, .0209)], at, sd(20), .024, M=D)
        turned(m, 'NetFrame', 'bolt', [(0, -.0232), (.0020, -.0231), (.0026, -.0222), (.0026, .0222), (.0020, .0231), (0, .0232)], (0, 0, -.410), sd(16), .024, M=np.array([[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 1, 0], [0, 0, 0, 1.]]))
        # lanyard through the butt
        t = np.linspace(0, 1, int(60 * q)); P = np.stack([.038 * np.sin(TAU * t) * np.sin(math.pi * t) ** .6, -.10 * np.sin(math.pi * t) ** 1.0 - .004, -2.306 - .012 * np.sin(math.pi * t) * np.cos(9 * t)], 1); cord(m, P, .0019, 8 if lod == 0 else 5, 14)
    return m

def profile():
    """Points down the bag from the hoop to its end: (metres along the mesh, radius, depth, row of bones)."""
    r = np.linspace(0, 6, 601); from_ = np.arange(7); d = np.interp(r, from_, DOWN); w = np.interp(r, from_, WIDE); k = r > 5; t = (r[k] - 5); w[k] = WIDE[6] + (WIDE[5] - WIDE[6]) * np.cos(t * math.pi / 2) ** .8 * (1 - .12 * t) / 1.0; w[k] = np.maximum(w[k], WIDE[6]); d[k] = DOWN[5] + (DOWN[6] - DOWN[5]) * np.sin(t * math.pi / 2); s = np.concatenate([[0], np.cumsum(np.hypot(np.diff(d), np.diff(w)))]); return s, w, d, r
PS, PW, PD, PR = profile()
def bag_point(s, ang, out=0.0):
    w, d = np.interp(s, PS, PW) + out, np.interp(s, PS, PD); return np.stack([w * np.sin(ang), -d, w * np.cos(ang)], -1)
def bag_weights(s, ang):
    r = np.clip(np.interp(s, PS, PR), 0, 6); c = np.mod(ang / TAU * COLS, COLS); r0 = np.minimum(np.floor(r), 5).astype(int); c0 = np.floor(c).astype(int) % COLS; fr, fc = r - r0, c - np.floor(c); c1 = (c0 + 1) % COLS; bone = lambda r, c: np.where(r == 0, 0, 1 + (r - 1) * COLS + c)
    return np.stack([(1 - fr) * (1 - fc), (1 - fr) * fc, fr * (1 - fc), fr * fc], -1), np.stack([bone(r0, c0), bone(r0, c1), bone(r0 + 1, c0), bone(r0 + 1, c1)], -1)

LANES = 16; REPEAT = .2   # the twine map: 16 kinds of twine side by side, repeating every 20 cm
def tubes(P, r, sides, lane, start, up):
    """Many tubes at once. P is (count, points, 3), r is (count, points)."""
    n, k = P.shape[:2]; T = norm(np.gradient(P, axis=1)); X = norm(up - T * np.sum(up * T, -1, keepdims=True)); Y = np.cross(T, X); a = np.linspace(0, TAU, sides + 1); N = X[:, :, None] * np.cos(a)[:, None] + Y[:, :, None] * np.sin(a)[:, None]; v = P[:, :, None] + N * r[:, :, None, None]
    L = np.concatenate([np.zeros((n, 1)), np.cumsum(np.linalg.norm(np.diff(P, axis=1), axis=2), 1)], 1) + start[:, None]; uv = np.stack([np.broadcast_to((lane[:, None, None] + .02 + .96 * a / TAU) / LANES, v.shape[:3]), np.broadcast_to(L[:, :, None] / REPEAT, v.shape[:3])], -1)
    i, j = np.meshgrid(np.arange(sides), np.arange(k - 1)); i, j = i.ravel(), j.ravel(); A, B, C, D = j * (sides + 1) + i, j * (sides + 1) + i + 1, (j + 1) * (sides + 1) + i, (j + 1) * (sides + 1) + i + 1; t = np.concatenate([np.stack([A, B, C], 1), np.stack([B, D, C], 1)]); fn = np.cross(v[0].reshape(-1, 3)[t[0, 1]] - v[0].reshape(-1, 3)[t[0, 0]], v[0].reshape(-1, 3)[t[0, 2]] - v[0].reshape(-1, 3)[t[0, 0]])
    if fn @ N[0].reshape(-1, 3)[t[0, 0]] < 0: t = t[:, ::-1]
    return v.reshape(-1, 3), (t[None] + np.arange(n)[:, None, None] * k * (sides + 1)).reshape(-1, 3), uv.reshape(-1, 2), N.reshape(-1, 3), k * (sides + 1)
def cord(m, P, r, sides, lane, w=None, b=None):
    P = np.asarray(P, float)[None]; up = np.zeros_like(P); up[..., 1] = 1; up[..., 0] = .37; v, t, uv, n, k = tubes(P, np.full(P.shape[:2], r), sides, np.array([lane]), np.zeros(1), up); rep = lambda q: None if q is None else np.repeat(q, sides + 1, 0); m.add('NetTwine', v, t, uv, n, rep(w), rep(b))

def bag(lod):
    m = Part(); rng = np.random.RandomState(4)
    if lod == 2:   # far away the mesh is a picture on a thin skin
        s = np.linspace(.004, PS[-1], 15); a = np.linspace(0, TAU, 25); S, A = np.meshgrid(s, a, indexing='ij'); v = bag_point(S, A).reshape(-1, 3); i, j = np.meshgrid(np.arange(24), np.arange(14)); i, j = i.ravel(), j.ravel(); q = [j * 25 + i, j * 25 + i + 1, (j + 1) * 25 + i, (j + 1) * 25 + i + 1]; t = np.concatenate([np.stack([q[0], q[2], q[1]], 1), np.stack([q[1], q[2], q[3]], 1)]); w, b = bag_weights(S.ravel(), A.ravel()); n = norm(v * [1, 0, 1] + [0, -.02, 0]); m.add('NetCard', v, t, np.stack([A.ravel() / TAU, 1 - S.ravel() / PS[-1]], 1), n, w, b); return m
    # Knots: every bar is as long as the next, so the diamonds are wide at the hoop and narrow towards the end, as in a real net.
    s, rows = .013, []
    while s < PS[-1] - .004: rows.append(s); half = np.interp(s, PS, PW) * math.pi / MESHES; s += math.sqrt(max(BAR ** 2 - half ** 2, (.35 * BAR) ** 2)) * .985
    rows.append(PS[-1]); rows = np.array(rows); R = len(rows); r, c = np.meshgrid(np.arange(R), np.arange(MESHES), indexing='ij'); calm = np.where((r == 0) | (r == R - 1), 0, 1); S = rows[:, None] + rng.normal(0, .0011, r.shape) * calm; A = (c + .5 * (r % 2)) * TAU / MESHES + rng.normal(0, .0011, r.shape) * calm / np.maximum(.05, np.interp(S, PS, PW)); K = bag_point(S, A)
    # Kinds of twine: mostly sound, scuffed low down, slimy in places, and one patch mended with new twine.
    kind = np.clip((rng.rand(*r.shape) * 5).astype(int) + np.where(fbm(np.cos(A) * 2, np.sin(A) * 2, S * 5, 3, 5) > .12, 5, 0), 0, 9); kind = np.where((S > .55) & (rng.rand(*r.shape) < .6), 10 + (rng.rand(*r.shape) * 3).astype(int), kind); mend = (np.abs(S - .31) < .035) & (np.abs(np.mod(A - 1.05, TAU)) < .22); kind = np.where(mend, 13, kind)
    sides, pts = ((6, 5), (3, 3))[lod]; g = np.linspace(0, 1, pts)
    for step in (0, -1):   # each knot sends one bar down to the right and one down to the left
        r0 = np.arange(R - 1); c1 = (c[:-1] + (r[:-1] % 2) + step) % MESHES; S1, A1 = S[r[:-1] + 1, c1], A[r[:-1] + 1, c1]; A1 = A1 + TAU * np.round((A[:-1] - A1) / TAU); s0, a0 = S[:-1].ravel(), A[:-1].ravel(); s1, a1 = S1.ravel(), A1.ravel(); n = len(s0)
        bow = (np.sin(math.pi * g)[None] * rng.normal(.0002, .0009, (n, 1))); slack = np.sin(math.pi * g)[None] * rng.normal(0, .0007, (n, 1)); ss = s0[:, None] + (s1 - s0)[:, None] * g + slack; aa = a0[:, None] + (a1 - a0)[:, None] * g; P = bag_point(ss, aa, bow); rad = np.full(P.shape[:2], TWINE) * (1 + .10 * rng.normal(0, 1, (n, 1)).clip(-1, 1)); up = norm(P * [1, 0, 1] + [0, 1e-4, 0]); v, t, uv, nn, k = tubes(P, rad, sides, kind[:-1].ravel(), rng.rand(n) * REPEAT, up); w, b = bag_weights(ss, aa); m.add('NetTwine', v, t, uv, nn, np.repeat(w.reshape(-1, 4), sides + 1, 0), np.repeat(b.reshape(-1, 4), sides + 1, 0))
    # The knots themselves: a sheet bend drawn tight, as a short closed run of twine.
    n = K.reshape(-1, 3).shape[0]; k0 = K.reshape(-1, 3); out = norm(k0 * [1, 0, 1]); down = np.tile([0, -1., 0], (n, 1)); side = np.cross(out, down); u = np.linspace(0, TAU, (15, 5)[lod]); e = TWINE * (1 + .06 * rng.normal(0, 1, (n, 1)).clip(-1.5, 1.5)); turn = rng.normal(0, .25, n); cs, sn = np.cos(turn)[:, None], np.sin(turn)[:, None]; side, down = side * cs + down * sn, down * cs - side * sn
    x = (np.sin(u) + 1.15 * np.sin(2 * u)) * .80; y = (np.cos(u) - 1.15 * np.cos(2 * u)) * .92; h = -np.sin(3 * u) * .85
    if lod: x, y, h = 0 * u, np.linspace(-2.1, 2.1, len(u)), 0 * u
    P = k0[:, None] + (side[:, None] * x[None, :, None] + down[:, None] * y[None, :, None] + out[:, None] * h[None, :, None]) * e[:, :, None] * (1.32 if lod == 0 else 1); rad = np.broadcast_to(e * .93, P.shape[:2]) if lod == 0 else e * np.array([.5, 1.9, 2.2, 1.9, .5]); v, t, uv, nn, k = tubes(P, rad, (5, 4)[lod], kind.ravel(), rng.rand(n) * REPEAT, np.repeat((out + side * .31)[:, None], len(u), 1)); w, b = bag_weights(S.ravel(), A.ravel()); m.add('NetTwine', v, t, uv, nn, np.repeat(w, k, 0), np.repeat(b, k, 0))
    # Loose ends where the net was mended.
    if lod == 0:
        for i in np.argwhere(mend)[::2]:
            p = K[tuple(i)]; o = norm(p * [1, 0, 1]); q = rng.normal(0, .004, 3); g_ = np.linspace(0, 1, 6)[:, None]; w, b = bag_weights(np.full(6, S[tuple(i)]), np.full(6, A[tuple(i)])); cord(m, p + o * (.001 + .008 * g_) + (q + [0, -.005, 0]) * g_ ** 2, TWINE * .95, 5, 13, w, b)
    # Lacing: one cord that takes two turns round the hoop at every mesh and holds the top knots.
    per = (44, 14)[lod]; g = np.linspace(0, 1, per, endpoint=False); turn = np.where(g < .5, g * 4, 2) + smooth(.5, 1, g) * 0; ph = np.concatenate([(j * 2 + turn) for j in range(MESHES)]) * TAU + math.pi / 2; th = np.concatenate([(j + np.where(g < .5, -.055 + g * .22, .055 + (g - .5) * 1.78)) for j in range(MESHES)]) * TAU / MESHES; rr = TUBE + TWINE * 1.05; P = np.stack([(HOOP + rr * np.cos(ph)) * np.sin(th), -rr * np.sin(ph) * 1.04, (HOOP + rr * np.cos(ph)) * np.cos(th)], 1); keep = np.abs(np.mod(th, TAU) - math.pi) > .235
    cut = np.flatnonzero(np.diff(keep.astype(int))); P = np.concatenate([P[cut[1] + 1:], P[:cut[0] + 1]]) if len(cut) == 2 else P; cord(m, P, TWINE * 1.05, (7, 4)[lod], 14)
    top = K[0]; q = np.linspace(0, 1, (9, 4)[lod]); hang = np.stack([bag_point(np.full(MESHES, .0), A[0])[:, None] * 0 + (np.stack([(HOOP + (TUBE + TWINE * 1.4) * np.sin(TAU * q + x)) * np.sin(A[0])[:, None] * 1.0, np.broadcast_to(-(TUBE + TWINE * 1.4) * np.cos(TAU * q + x) - .0014, (MESHES, len(q))), (HOOP + (TUBE + TWINE * 1.4) * np.sin(TAU * q + x)) * np.cos(A[0])[:, None]], -1)) for x in (0,)], 0)[0]
    away = np.abs(np.mod(A[0], TAU) - math.pi) > .235; hang = hang[away]; v, t, uv, nn, k = tubes(hang, np.full(hang.shape[:2], TWINE), (6, 4)[lod], kind[0][away], rng.rand(away.sum()) * REPEAT, np.repeat(np.stack([np.cos(A[0][away]), 0 * A[0][away] + .01, -np.sin(A[0][away])], 1)[:, None], len(q), 1)); m.add('NetTwine', v, t, uv, nn)
    # The end: a drawstring gathers the last meshes, is whipped tight and knotted.
    a = np.linspace(0, TAU * 7, (170, 60)[lod]); g_ = a / a[-1]; P = np.stack([(.0165 + .0014 * np.sin(5 * a)) * np.cos(a), -DOWN[6] - .001 - .010 * g_, (.0165 + .0014 * np.cos(4 * a)) * np.sin(a)], 1); w, b = bag_weights(np.full(len(a), PS[-1]), a); cord(m, P, .0016, (7, 4)[lod], 14, w, b)
    for sg in (-1, 1): g_ = np.linspace(0, 1, 14); P = np.stack([sg * (.012 + .016 * g_ + .006 * np.sin(5 * g_)), -DOWN[6] - .011 - .052 * g_, .010 * np.sin(4 * g_ + sg)], 1); w, b = bag_weights(np.full(14, PS[-1]), np.full(14, 0 if sg > 0 else math.pi)); cord(m, P, .0016, (7, 4)[lod], 14, w, b); u = np.linspace(0, TAU, 17); e = .0016; P = P[-1] + np.stack([(np.sin(u) + 1.15 * np.sin(2 * u)) * .9, (np.cos(u) - 1.15 * np.cos(2 * u)) * 1.1, -np.sin(3 * u)], 1) * e; w, b = bag_weights(np.full(17, PS[-1]), np.full(17, 0 if sg > 0 else math.pi)); cord(m, P, e, (7, 4)[lod], 14, w, b)
    return m

# ---------------------------------------------------------------- maps
F32 = np.float32
class Map:
    """One set of maps. Height is in metres and becomes the normal map; m is metres per texel."""
    def __init__(self): z = lambda v: np.full((SIZE, SIZE), v, F32); self.base = np.full((SIZE, SIZE, 3), .1, F32); self.rough, self.metal, self.ao, self.h, self.mx, self.my = z(.6), z(0), z(1), z(0), z(1e-3), z(1e-3); self.soak = z(0); self.drops = z(0)
    def put(self, x, y, d, mx, my, soak, drops):
        h, w = d['h'].shape; s = np.s_[y:y + h, x:x + w]; self.base[s], self.rough[s], self.metal[s], self.ao[s], self.h[s], self.mx[s], self.my[s], self.soak[s], self.drops[s] = np.clip(np.stack([np.broadcast_to(c, (h, w)) for c in d['base']], -1) if isinstance(d['base'], (list, tuple)) else d['base'], 0, 1), np.clip(d['rough'], .03, 1), d['metal'], d['ao'], d['h'], mx, my, soak, drops

def C(r, g, b): return np.array([r, g, b], F32)
def mix(a, b, t): return a + (b - a) * np.asarray(t)[..., None]
def scratches(u, s, n, seed, along=True, length=(.01, .08), width=.00012, spread=.12):
    """Fine lines on a skin of u metres round and s metres along: 0..1. Drawn straight into the picture, so a thousand cost little."""
    r = np.random.RandomState(seed); out = np.zeros(np.broadcast(u, s).shape, F32); H, W = out.shape; du, ds = float(u[0, 1] - u[0, 0]), float(s[1, 0] - s[0, 0])
    for _ in range(n):
        L = r.uniform(*length); t = r.normal(0, spread) + (0 if along else math.pi / 2); c = (r.uniform(0, W * du), r.uniform(0, H * ds)); d = (math.sin(t), math.cos(t)); wd = width * r.uniform(.5, 1.8); ex, ey = abs(d[0]) * L / 2 + 3 * wd, abs(d[1]) * L / 2 + 3 * wd; x0, x1, y0, y1 = max(0, int((c[0] - ex) / du)), min(W, int((c[0] + ex) / du) + 2), max(0, int((c[1] - ey) / ds)), min(H, int((c[1] + ey) / ds) + 2)
        if x1 <= x0 or y1 <= y0: continue
        X = (np.arange(x0, x1) * du - c[0])[None]; Y = (np.arange(y0, y1) * ds - c[1])[:, None]; a = X * d[0] + Y * d[1]; q = np.abs(X * d[1] - Y * d[0] + .04 * a * a / L * r.uniform(-1, 1)); v = np.clip(1.3 - q / wd, 0, 1) * smooth(L / 2, L / 2 * .6, np.abs(a)) * r.uniform(.3, 1); out[y0:y1, x0:x1] = np.maximum(out[y0:y1, x0:x1], v)
    return out
def around(a, r): return np.cos(a) * r, np.sin(a) * r

def metal_tube(a, s, r, tint, seed, wear, dents=0, ruler=None):
    """Anodised or bare aluminium: brushed skin, colour rubbed off on the high spots, salt spots, scratches."""
    x, y = around(a, r); u = a * r; brush = noise(a * 60, s * 25, 0, seed) * .5 + noise(np.cos(a) * 9, np.sin(a) * 9 + s * 900, 1, seed + 1) * .3; big = fbm(x * 70, y * 70, s * 9, 4, seed + 2); fine = fbm(x * 420, y * 420, s * 120, 4, seed + 3); sc = scratches(u, s, int(240 * wear), seed, True, (.004, .05), .00009) ; cross = scratches(u, s, int(70 * wear), seed + 1, False, (.004, .03), .00010, .5); marks = np.maximum(sc, cross)
    rub = smooth(.18, .42, big * .7 + fine * .5 + .10 * wear); bare = np.clip(np.maximum(rub * wear, marks * .9), 0, 1); base = mix(np.broadcast_to(tint, brush.shape + (3,)) * (1 + .10 * brush + .08 * big)[..., None], C(.80, .81, .82), bare)
    salt = smooth(.38, .55, fbm(x * 260 + 9, y * 260, s * 260, 3, seed + 7)) * smooth(.0, .25, fbm(x * 40, y * 40, s * 20 + 5, 3, seed + 8)); base = mix(base, C(.70, .70, .67), salt * .55); dent = np.minimum(0, fbm(x * 90, y * 90, s * 40, 2, seed + 5) + .30) * .0006 * dents
    d = dict(base=base, rough=.30 + .10 * np.abs(brush) + .10 * big + .22 * bare * rub + .10 * marks + .40 * salt, metal=1 - .85 * salt * .55, ao=np.ones_like(brush), h=brush * 1.2e-6 - marks * 1.6e-5 + salt * 1.5e-5 + dent)
    if ruler is not None: mk = ruler(a, s); d['base'] = mix(d['base'], C(.86, .87, .86), mk * (1 - .6 * bare)); d['rough'] = d['rough'] + .18 * mk; d['h'] = d['h'] - 6e-6 * mk
    return d
def inches(a, s, start=.10):
    """A ruler etched into the handle: a line at each quarter inch, longer at each inch, and the number."""
    from PIL import Image, ImageDraw, ImageFont
    H, W = s.shape; img = Image.new('L', (W, H), 0); dr = ImageDraw.Draw(img); px = 1 / float(s[1, 0] - s[0, 0]); font = ImageFont.load_default(56)
    for q in range(0, 30 * 4 + 1):
        y = (start + q * .0254 / 4) * px; L = .20 if q % 4 == 0 else .13 if q % 2 == 0 else .08; dr.line([(W * .42, y), (W * (.42 + L), y)], fill=255, width=4 if q % 4 == 0 else 3)
        if q % 4 == 0 and q: t = Image.new('L', (90, 70), 0); ImageDraw.Draw(t).text((45, 35), str(q // 4), fill=255, font=font, anchor='mm'); t = t.rotate(90, expand=True); img.paste(t, (int(W * .64), int(y - t.height / 2)))
    return np.asarray(img, F32) / 255

def foam(a, s, r, seed, end):
    """Closed-cell foam: small open pores, dark with hand grease where it is held, nicks, and salt in the pores."""
    x, y = around(a, r); k = 1500; pore = noise(x * k, y * k, s * k, seed); p2 = noise(x * k * 2.3, y * k * 2.3, s * k * 2.3, seed + 1); pit = smooth(.15, .5, pore) + .5 * smooth(.2, .5, p2); big = fbm(x * 40, y * 40, s * 14, 4, seed + 2); grip = smooth(-.15, .35, big) * smooth(0, .06, s) * smooth(end, end - .06, s); nick = smooth(.52, .60, fbm(x * 60 + 5, y * 60, s * 45, 3, seed + 4)); crease = smooth(.86, .98, 1 - np.abs(noise(x * 30, y * 30, s * 160, seed + 6))) * smooth(.1, .4, big); salt = pit * smooth(.12, .5, fbm(x * 25 + 3, y * 25, s * 10, 3, seed + 5))
    base = mix(mix(np.broadcast_to(C(.030, .031, .033), pore.shape + (3,)), C(.055, .052, .048), smooth(-.2, .5, big)), C(.22, .22, .21), salt * .38); return dict(base=base * (1 - .35 * np.clip(pit, 0, 1))[..., None], rough=.86 - .28 * grip + .05 * pore, metal=0 * s + 0 * a, ao=1 - .45 * np.clip(pit, 0, 1), h=-pit * 7e-5 * (1 - .5 * grip) - nick * 5e-4 - crease * 9e-5 + big * 1.5e-4)
def plastic(a, s, r, seed, tone):
    x, y = around(a, r); g = noise(x * 1800, y * 1800, s * 1800, seed); big = fbm(x * 60, y * 60, s * 60, 4, seed + 1); sc = scratches(a * r, s, 90, seed, False, (.003, .02), .00009, .8); return dict(base=np.broadcast_to(tone, g.shape + (3,)) * (1 + .15 * big + .06 * g)[..., None] + (.10 * sc)[..., None], rough=.46 + .10 * big + .05 * g + .2 * sc, metal=0 * g, ao=1 + 0 * g, h=g * 6e-6 - sc * 1.4e-5)

def yoke_side(s):
    """Finds the surface under each texel of one side of the yoke, and wears it where it bulges."""
    a, b = [(2, 1), (0, 2), (0, 1)][s // 2]; k = s // 2; sg = 1 if s % 2 else -1; lo = {0: -.076, 1: -.031, 2: -.436}; W, H = 1480, 590; sc = YOKE_PX * .8; sv = sc * (580 / (.136 * sc) if b == 2 else 1); A = (lo[a] + np.arange(W) / sc)[None]; B = (lo[b] + np.arange(H) / sv)[:, None]; A, B = np.broadcast_to(A, (H, W)), np.broadcast_to(B, (H, W)); p = [None] * 3; p[a], p[b] = A, B; far = {0: .078, 1: .032, 2: 0}[k]; t = np.full((H, W), far * sg if k < 2 else (-.295 if sg > 0 else -.44))
    for _ in range(40): p[k] = t; t = t - sg * np.clip(yoke_field(p), -.001, .02) * .8
    p[k] = t; t = p[k]; x, y, z = p; e = .0012; f0 = yoke_field(p); lap = sum(yoke_field([p[j] + (e if j == i else 0) for j in range(3)]) + yoke_field([p[j] - (e if j == i else 0) for j in range(3)]) for i in range(3)) - 6 * f0; bulge = np.clip(lap / e / e / 350, -1, 1); g = noise(x * 1500, y * 1500, z * 1500, 60); lump = fbm(x * 260, y * 260, z * 260, 4, 61); big = fbm(x * 45, y * 45, z * 45, 4, 62)
    chip = smooth(.34, .62, bulge * 1.0 + lump * .35); grime = smooth(.05, .6, -bulge + big * .5); salt = .6 * smooth(.42, .7, fbm(x * 260 + 4, y * 160, z * 160, 3, 63)) * grime; cut = scratches(A - lo[a], B - lo[b], 130, 64 + s, False, (.004, .025), .0001, .9); bare = np.clip(np.maximum(chip, cut * .8), 0, 1)
    base = mix(np.broadcast_to(C(.045, .048, .052), g.shape + (3,)) * (1 + .2 * big)[..., None], C(.74, .75, .76), bare); base = mix(base, C(.10, .095, .08), grime * .5); base = mix(base, C(.62, .62, .59), salt * .6); return dict(base=base, rough=.52 + .06 * g + .08 * lump - .12 * bare + .2 * grime, metal=np.clip(bare, 0, 1) * (1 - salt), ao=1 - .45 * smooth(0, .8, -bulge), h=g * 5e-6 + lump * 2.5e-5 - chip * 3e-5 - cut * 1.5e-5 + salt * 1.5e-5), 1 / sc, 1 / sv

def twine(kind, W, H):
    """Three twisted strands of fine nylon, seen unrolled. The twist and all wear repeat every 20 cm."""
    u = ((np.arange(W) + .5) / W)[None]; v = (np.arange(H) / H)[:, None]; r = np.random.RandomState(kind + 80); a = u * TAU; Y1, Y2 = np.cos(v * TAU), np.sin(v * TAU)
    loop = lambda k, s, z=0.0: noise(np.cos(a) * k + 3 * z, np.sin(a) * k + Y1 * s, Y2 * s + 7 * z, kind * 7 + int(z * 10)); turns = 18; ph = (u * 3 + v * turns * 3) % 1; ply = np.sqrt(np.clip(1 - (2 * ph - 1) ** 2, 0, 1)); q = u * 3 + v * turns * 3; f = ph * 14 - v * turns * 42; fib = .5 + .5 * np.sin(f * TAU + 1.5 * loop(2, 60)); fib2 = .5 + .5 * np.sin(f * 2 * TAU + .8 + 2 * loop(2, 90, 1)); wobble = loop(1.2, 22, 2); patch = .5 * loop(1, 9, 3) + .35 * loop(1.5, 34, 4) + .45 * loop(5, 150, 6); fuzz = smooth(.25, .6, loop(9, 420, 5)) * smooth(-.1, .5, patch)
    green = C(.030, .105, .070); base = np.broadcast_to(green, (H, W, 3)) * (1 + .30 * wobble + .10 * (kind % 5 - 2))[..., None] * (.62 + .38 * ply)[..., None] * (.80 + .2 * fib)[..., None]; rough = .60 - .10 * fib + .12 * wobble; worn = smooth(-.2, .55, patch) * (.62 if 10 <= kind <= 12 else .22); base = mix(base, C(.26, .33, .27), worn * (.35 + .65 * ply ** 3)); rough = rough + .20 * worn
    if 5 <= kind <= 9: sl = smooth(-.25, .45, patch) * (1.15 - .75 * ply); base = mix(base, C(.115, .110, .045), np.clip(sl, 0, 1) * .75); rough = lerp(rough, .42, sl.clip(0, 1) * .6)
    if kind == 13: base = np.broadcast_to(C(.52, .50, .44), (H, W, 3)) * (.60 + .40 * ply)[..., None] * (.82 + .18 * fib)[..., None] * (1 + .08 * wobble)[..., None]; rough = .55 - .1 * fib
    if kind >= 14: base = np.broadcast_to(C(.035, .037, .042), (H, W, 3)) * (.60 + .40 * ply)[..., None] * (.75 + .25 * fib)[..., None] * (1 + .2 * wobble)[..., None]; base = mix(base, C(.24, .24, .23), smooth(-.1, .6, patch) * .35 * ply ** 2); rough = .66 - .1 * fib
    base = mix(base, base * 1.6 + .02, fuzz * .4); return dict(base=base, rough=rough + .1 * fuzz, metal=np.zeros((H, W), F32), ao=.45 + .55 * ply ** .6, h=(ply * 2.4e-4 + fib * 1.4e-5 + fib2 * 6e-6 + fuzz * 2.0e-5).astype(F32))

def beads(H, W, m, seed):
    """Water beads on a hard skin: heights in metres. Small ones everywhere, a few that have run together."""
    r = np.random.RandomState(seed); out = np.zeros((H, W), F32); area = H * W * m * m
    for lo, hi, per in ((.0002, .0006, 90000), (.0006, .0014, 11000), (.0014, .0026, 1300)):
        for _ in range(int(area * per)):
            q = r.uniform(lo, hi) / m; st = r.uniform(1, 1.5); cx, cy = r.uniform(0, W), r.uniform(0, H); x0, x1, y0, y1 = max(0, int(cx - q)), min(W, int(cx + q) + 2), max(0, int(cy - q * st)), min(H, int(cy + q * st) + 2)
            if x1 <= x0 or y1 <= y0: continue
            d = ((np.arange(x0, x1) - cx) / q)[None] ** 2 + ((np.arange(y0, y1) - cy) / (q * st))[:, None] ** 2; out[y0:y1, x0:x1] = np.maximum(out[y0:y1, x0:x1], np.sqrt(np.clip(1 - d, 0, 1)) * q * m * .42)
    return out

def save_maps(m, name, out, card=False):
    from PIL import Image
    def write(tag, base, rough, h, alpha=None):
        gy, gx = np.gradient(h); nx, ny = -gx / m.mx, -gy / m.my; k = 1 / np.sqrt(nx * nx + ny * ny + 1); n = np.stack([nx * k, ny * k, k], -1) * .5 + .5; enc = lambda q: (np.clip(q, 0, 1) * 255 + .5).astype(np.uint8)
        srgb = np.where(base <= .0031308, base * 12.92, 1.055 * np.maximum(base, 1e-6) ** (1 / 2.4) - .055); srgb = np.concatenate([srgb, (np.ones(h.shape) if alpha is None else alpha)[..., None]], -1) if alpha is not None else srgb; mask = np.stack([m.metal, m.ao, np.zeros_like(rough), 1 - rough], -1)
        for q, a in (('BaseColor', srgb), ('Normal', n), ('Mask', mask)): Image.fromarray(enc(a)[::-1]).save(os.path.join(out, f'{name}{tag}_{q}.png'), compress_level=4)   # row 0 is v = 0, the bottom of the picture
    write('', m.base, m.rough, m.h, m.alpha if card else None)
    d = m.drops > 0; soaked = m.base * (1 - .52 * m.soak)[..., None]; rough = np.where(d, .04, lerp(m.rough, np.minimum(m.rough * .38, .24), m.soak)); keep = m.metal; m.metal = np.where(d & (m.metal < .5), 0, m.metal); write('Wet', soaked, rough, m.h * (1 - .35 * m.soak) + m.drops, m.alpha if card else None); m.metal = keep; print('  maps', name, flush=True)

def strip_maps(m, mat, part, fn, soak, wet, seed):
    x, y, w, length, n = ATLAS[mat][part]; r = {'inner': INNER_R, 'outer': OUTER_R, 'hoop': TUBE, 'bolt': .006, 'rear': .0214, 'front': .0208, 'collar': .0226, 'butt': .0230}[part]
    H = min(SIZE - y, int(length * PXM) + 6); a = ((np.arange(w) - 2) / (w - 4) * TAU)[None].astype(F32); s = (np.arange(H * n if n > 1 else H) / PXM)[:, None].astype(F32) if n == 1 else None
    for k in range(n): sk = (np.arange(H) / PXM + k * length)[:, None].astype(F32); d = fn(np.broadcast_to(a, (H, w)), np.broadcast_to(sk, (H, w)), r, k); mx = TAU * r / (w - 4); m.put(x + k * (w + 10), y, d, mx, 1 / PXM, soak, beads(H, w, 1 / PXM, seed + k) * wet if wet else 0)

def paint(which, out):
    m = Map()
    if which == 'NetHandle':
        def outer(a, s, r, k): return metal_tube(a, s, r, C(.030, .085, .16), 11, .75, .5, (lambda a_, s_: inches(a_, s_ - k * .5, .16 - k * .5)) )
        strip_maps(m, which, 'outer', outer, .25, 1, 31); strip_maps(m, which, 'inner', lambda a, s, r, k: metal_tube(a, s, r, C(.66, .67, .69), 21, 1.0, .3), .25, 1, 41)
    if which == 'NetFrame':
        strip_maps(m, which, 'hoop', lambda a, s, r, k: metal_tube(a, s, r, C(.60, .61, .63), 25, 1.0, 1.0), .25, 1, 51); strip_maps(m, which, 'bolt', lambda a, s, r, k: metal_tube(a, s, r, C(.60, .60, .60), 27, .6), .2, 0, 61)
        for s in range(6): d, mx, my = yoke_side(s); x, y = ATLAS[which]['yoke'][:2]; H, W = d['h'].shape; H = min(H, SIZE - y - s * 600); d = {k: v[:H] for k, v in d.items()}; m.put(x + 4, y + 4 + s * 600 if y + 4 + s * 600 + H <= SIZE else SIZE - H, d, mx, my, .45, beads(H, W, mx, 70 + s))
    if which == 'NetGrip':
        strip_maps(m, which, 'rear', lambda a, s, r, k: foam(a, s, r, 33, .41), .7, .6, 81); strip_maps(m, which, 'front', lambda a, s, r, k: foam(a, s, r, 35, .24), .7, .6, 83); strip_maps(m, which, 'collar', lambda a, s, r, k: plastic(a, s, r, 37, C(.020, .021, .023)), .3, 1, 85); strip_maps(m, which, 'butt', lambda a, s, r, k: plastic(a, s, r, 39, C(.030, .030, .031)), .3, 1, 87)
    if which == 'NetTwine':
        W = SIZE // LANES
        for k in range(LANES): m.put(k * W, 0, twine(k, W, SIZE), TAU * TWINE / W, REPEAT / SIZE, .85, 0)
    if which == 'NetCard':   # the mesh as a picture, drawn from the same rows as the real one
        sc = 2; from PIL import Image, ImageDraw; n = SIZE; img = Image.new('L', (n, n), 0); dr = ImageDraw.Draw(img); s, rows = .013, []
        while s < PS[-1] - .004: rows.append(s); half = np.interp(s, PS, PW) * math.pi / MESHES; s += math.sqrt(max(BAR ** 2 - half ** 2, (.35 * BAR) ** 2)) * .985
        rows.append(PS[-1]); px = n / MESHES
        for i in range(len(rows) - 1):
            wd = max(2, 2 * TWINE * 1.25 / (TAU * float(np.interp(rows[i], PS, PW)) / n))
            for c in range(-1, MESHES + 1):
                x = (c + .5 * (i % 2)) * px; y0, y1 = n * (1 - 0) - 0, 0; ya, yb = rows[i] / PS[-1] * n, rows[i + 1] / PS[-1] * n
                for sg in (-.5, .5): dr.line([(x, ya), (x + sg * px, yb)], fill=255, width=int(wd))
                dr.ellipse([x - wd, ya - wd, x + wd, ya + wd], fill=255)
        al = np.asarray(img, F32)[::-1] / 255; m.alpha = al; g = fbm(np.arange(n)[None] * 6 / n, np.arange(n)[:, None] * 6 / n, 0, 4, 9); m.base[:] = mix(np.broadcast_to(C(.028, .090, .062), (n, n, 3)), C(.13, .17, .12), smooth(-.1, .5, g) * .5); m.rough[:] = .7; m.ao[:] = .8; m.soak[:] = .85; save_maps(m, which, out, True); return
    save_maps(m, which, out)

# ---------------------------------------------------------------- Blender
M = np.array([[-1., 0, 0], [0, 0, -1], [0, 1, 0]])   # net space to Blender, so that Blender's usual FBX axes give net space again in Unity
def bone_names(): return ['Root'] + [f'Bag_{r}_{c}' for r in range(1, ROWS) for c in range(COLS)]
def rest(r, c): a = TAU * c / COLS; return np.array([WIDE[r] * math.sin(a), -DOWN[r], WIDE[r] * math.cos(a)])

def build(bpy, tex, wet=False, lods=(0, 1, 2)):
    names = bone_names(); arm = bpy.data.armatures.new('NetSkeleton'); rig = bpy.data.objects.new('LandingNet', arm); bpy.context.scene.collection.objects.link(rig); bpy.context.view_layer.objects.active = rig; bpy.ops.object.mode_set(mode='EDIT'); root = arm.edit_bones.new('Root'); root.head = (0, 0, 0); root.tail = (0, 0, .1)
    for r in range(1, ROWS):
        for c in range(COLS): b = arm.edit_bones.new(f'Bag_{r}_{c}'); p = M @ rest(r, c); b.head = p; b.tail = p + [0, 0, .03]; b.parent = root
    bpy.ops.object.mode_set(mode='OBJECT'); mats = {}
    def material(n):
        if n in mats: return mats[n]
        m = bpy.data.materials.new(n); m.use_nodes = True; nt = m.node_tree; sh = next(q for q in nt.nodes if q.type == 'BSDF_PRINCIPLED'); L = nt.links.new
        def img(k, colour):
            q = nt.nodes.new('ShaderNodeTexImage'); f = os.path.join(tex, f'{n}{"Wet" if wet else ""}_{k}.png')
            if os.path.exists(f): q.image = bpy.data.images.load(f, check_existing=True); q.image.colorspace_settings.name = 'sRGB' if colour else 'Non-Color'
            return q
        c, nm, ms = img('BaseColor', True), img('Normal', False), img('Mask', False); L(c.outputs['Color'], sh.inputs['Base Color']); k = nt.nodes.new('ShaderNodeNormalMap'); L(nm.outputs['Color'], k.inputs['Color']); L(k.outputs['Normal'], sh.inputs['Normal']); sp = nt.nodes.new('ShaderNodeSeparateColor'); L(ms.outputs['Color'], sp.inputs['Color']); L(sp.outputs['Red'], sh.inputs['Metallic']); inv = nt.nodes.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1; L(ms.outputs['Alpha'], inv.inputs[1]); L(inv.outputs[0], sh.inputs['Roughness'])
        if n == 'NetCard': L(c.outputs['Alpha'], sh.inputs['Alpha'])
        mats[n] = m; return m
    made = []
    for lod in lods:
        for part, fn in (('NetFrame', frame), ('NetBag', bag)):
            mt, (v, t, uv, n, w, b, k) = fn(lod).joined(); me = bpy.data.meshes.new(f'{part}_LOD{lod}'); me.from_pydata((v @ M.T).tolist(), [], t[:, ::-1].tolist()); me.update(); lay = me.uv_layers.new(name='UVMap'); lay.data.foreach_set('uv', uv[t[:, ::-1].ravel()].astype(F32).ravel())
            for q in mt: me.materials.append(material(q))
            me.polygons.foreach_set('material_index', k.astype(np.int32)); me.polygons.foreach_set('use_smooth', np.ones(len(t), bool)); me.normals_split_custom_set_from_vertices((norm(n) @ M.T).tolist()); o = bpy.data.objects.new(f'{part}_LOD{lod}', me); bpy.context.scene.collection.objects.link(o); o.parent = rig; o.modifiers.new('Skin', 'ARMATURE').object = rig
            for i, bn in enumerate(names):
                hit = (b == i) & (w > 1e-4)
                if not hit.any(): continue
                g = o.vertex_groups.new(name=bn); sumw = (w * hit).sum(1); idx = np.flatnonzero(sumw > 0); q = np.round(sumw[idx], 2); 
                for val in np.unique(q): g.add(idx[q == val].tolist(), float(val), 'REPLACE')
            made.append(o); print(f'  {o.name}: {len(v)} verts, {len(t)} tris, {mt}', flush=True)
    return rig, made

def pose(bpy, rig, path):
    """Puts the bag into a pose written by the game's own BagCloth (Tests/Landing/BagTests.cs, NET_POSES)."""
    import mathutils
    rows = np.loadtxt(path); hoop = rows[:COLS, :3].mean(0); bpy.context.view_layer.update()
    q = rows[0, 3:]; toR = lambda q: np.array([[1 - 2 * (q[1] ** 2 + q[2] ** 2), 2 * (q[0] * q[1] - q[2] * q[3]), 2 * (q[0] * q[2] + q[1] * q[3])], [2 * (q[0] * q[1] + q[2] * q[3]), 1 - 2 * (q[0] ** 2 + q[2] ** 2), 2 * (q[1] * q[2] - q[0] * q[3])], [2 * (q[0] * q[2] - q[1] * q[3]), 2 * (q[1] * q[2] + q[0] * q[3]), 1 - 2 * (q[0] ** 2 + q[1] ** 2)]])
    def put(bone, R, p): B = rig.data.bones[bone].matrix_local; X = mathutils.Matrix.Identity(4); RB = M @ R @ M.T; X = mathutils.Matrix([[*RB[i], (M @ p)[i]] for i in range(3)] + [[0, 0, 0, 1]]); rig.pose.bones[bone].matrix = X @ mathutils.Matrix.Translation(-B.translation) @ B
    put('Root', toR(q), hoop); bpy.context.view_layer.update()
    for r in range(1, ROWS):
        for c in range(COLS): k = rows[r * COLS + c]; put(f'Bag_{r}_{c}', toR(k[3:]), k[:3])
    bpy.context.view_layer.update()

MATERIALS = ['NetHandle', 'NetFrame', 'NetGrip', 'NetTwine', 'NetCard']
if __name__ == '__main__':
    a = sys.argv[sys.argv.index('--') + 1:]; out = os.path.abspath(a[0]); jobs = a[1:] or ['textures', 'model']; os.makedirs(out, exist_ok=True)
    for q in MATERIALS:
        if 'textures' in jobs or q in jobs: paint(q, out)
    if 'model' in jobs:
        import bpy
        bpy.ops.wm.read_factory_settings(use_empty=True); rig, made = build(bpy, out); bpy.ops.object.select_all(action='DESELECT'); [o.select_set(True) for o in [rig] + made]
        bpy.ops.export_scene.fbx(filepath=os.path.join(out, 'LandingNet.fbx'), use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False, bake_anim=False, use_armature_deform_only=False, apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE', path_mode='STRIP', use_tspace=False); print('  LandingNet.fbx', flush=True)
