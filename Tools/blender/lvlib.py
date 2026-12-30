"""Mesh and noise toolkit for the asset forge. Runs on the numpy and openvdb that ship with Blender."""
import numpy as np, struct, os, math
try: import openvdb as vdb
except ImportError: vdb = None  # Blender as a Python module comes without it; only surface() needs it

OUT = None  # set by build.py
F = np.float32
def V(*a): return np.array(a, F)

# ---------------------------------------------------------------- noise
def _hash(ix, iy, iz, seed):
    h = (ix.astype(np.uint32) * np.uint32(374761393)) ^ (iy.astype(np.uint32) * np.uint32(668265263)) ^ (iz.astype(np.uint32) * np.uint32(2147483647 - 5)) ^ np.uint32((seed * 1274126177) & 0xffffffff)
    h ^= h >> np.uint32(13); h *= np.uint32(1274126177); h ^= h >> np.uint32(16); h *= np.uint32(2246822519); h ^= h >> np.uint32(13)
    return h

def noise(x, y, z=0.0, seed=0):
    """Gradient noise, about -1..1."""
    x, y, z = np.broadcast_arrays(np.asarray(x, F), np.asarray(y, F), np.asarray(z, F))
    fx, fy, fz = np.floor(x), np.floor(y), np.floor(z)
    ix, iy, iz = fx.astype(np.int64), fy.astype(np.int64), fz.astype(np.int64)
    dx, dy, dz = x - fx, y - fy, z - fz
    u, v, w = (t * t * t * (t * (t * 6 - 15) + 10) for t in (dx, dy, dz))
    def g(ox, oy, oz):
        h = _hash(ix + ox, iy + oy, iz + oz, seed)
        a = (h & np.uint32(1023)).astype(F) * F(2 * np.pi / 1024); c = ((h >> np.uint32(10)) & np.uint32(1023)).astype(F) / F(511.5) - 1
        s = np.sqrt(np.maximum(0, 1 - c * c))
        return (np.cos(a) * s) * (dx - ox) + (np.sin(a) * s) * (dy - oy) + c * (dz - oz)
    def L(a, b, t): return a + (b - a) * t
    with np.errstate(over='ignore'):
        r = L(L(L(g(0, 0, 0), g(1, 0, 0), u), L(g(0, 1, 0), g(1, 1, 0), u), v), L(L(g(0, 0, 1), g(1, 0, 1), u), L(g(0, 1, 1), g(1, 1, 1), u), v), w)
    return r * F(1.5)

def fbm(x, y, z=0.0, octaves=5, seed=0, gain=0.5, lac=2.03):
    a, s, t = 1.0, 0, 0
    x, y, z = np.asarray(x, F), np.asarray(y, F), np.asarray(z, F)
    for o in range(octaves):
        s = s + noise(x, y, z, seed + o * 17) * a; t += a; a *= gain; x, y, z = x * lac + 13.7, y * lac - 7.1, z * lac + 3.3
    return s / t

def ridged(x, y, octaves=6, seed=0, gain=0.5, lac=2.07):
    a, s, t, prev = 1.0, 0, 0, 1.0
    x, y = np.asarray(x, F), np.asarray(y, F)
    for o in range(octaves):
        n = 1 - np.abs(noise(x, y, 0, seed + o * 31)); n = n * n * prev; prev = np.clip(n * 1.6, 0, 1); s = s + n * a; t += a; a *= gain; x, y = x * lac + 5.2, y * lac + 9.4
    return s / t

def smooth(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def lerp(a, b, t): return a + (b - a) * t
def norm(v, axis=-1): return v / np.maximum(np.linalg.norm(v, axis=axis, keepdims=True), 1e-9)

# ---------------------------------------------------------------- mesh
class Mesh:
    """Triangles grouped by material name. Unity space: y up, z forward, clockwise front faces."""
    def __init__(self): self.parts = {}; self.bones = None
    def add(self, mat, v, t, uv=None, n=None, w=None, bi=None):
        v = np.asarray(v, F).reshape(-1, 3); t = np.asarray(t, np.int32).reshape(-1, 3)
        if n is None: n = vertex_normals(v, t)
        if uv is None: uv = np.zeros((len(v), 2), F)
        self.parts.setdefault(mat, []).append([v, np.asarray(n, F), np.asarray(uv, F).reshape(-1, 2), t, w, bi]); return self
    def merge(self, o, m=None, mats=None):
        for k, l in o.parts.items():
            for v, n, uv, t, w, bi in l:
                if m is not None:
                    v2 = v @ m[:3, :3].T + m[:3, 3]; n2 = norm(n @ np.linalg.inv(m[:3, :3])); t2 = t if np.linalg.det(m[:3, :3]) > 0 else t[:, ::-1]
                else: v2, n2, t2 = v, n, t
                self.parts.setdefault((mats or {}).get(k, k), []).append([v2.astype(F), n2.astype(F), uv, t2, w, bi])
        return self
    def tris(self): return sum(len(p[3]) for l in self.parts.values() for p in l)
    def bounds(self): a = np.concatenate([p[0] for l in self.parts.values() for p in l]); return a.min(0), a.max(0)
    def save(self, name, quiet=False):
        path = os.path.join(OUT, 'meshes', name + '.lvm'); os.makedirs(os.path.dirname(path), exist_ok=True)
        V_, N_, U_, W_, B_, subs, base = [], [], [], [], [], [], 0
        for mat in sorted(self.parts):
            idx = []
            for v, n, uv, t, w, bi in self.parts[mat]:
                V_.append(v); N_.append(n); U_.append(uv); idx.append(t + base); base += len(v)
                if self.bones is not None: W_.append(w if w is not None else np.tile(V(1, 0, 0, 0), (len(v), 1))); B_.append(bi if bi is not None else np.zeros((len(v), 4), np.int32))
            subs.append((mat, np.concatenate(idx).astype(np.int32)))
        v, n, u = np.concatenate(V_), np.concatenate(N_), np.concatenate(U_)
        bad = ~np.isfinite(v).all(1) | ~np.isfinite(n).all(1); assert not bad.any(), name + ' has broken vertices'
        with open(path, 'wb') as f:
            f.write(b'LVM2'); f.write(struct.pack('<iii', len(v), len(subs), len(self.bones) if self.bones else 0))
            f.write(v.astype('<f4').tobytes()); f.write(n.astype('<f4').tobytes()); f.write(u.astype('<f4').tobytes())
            for m, i in subs: b = m.encode(); f.write(struct.pack('<i', len(b))); f.write(b); f.write(struct.pack('<i', i.size)); f.write(i.astype('<i4').tobytes())
            if self.bones:
                for bn, parent, pos in self.bones: b = bn.encode(); f.write(struct.pack('<i', len(b))); f.write(b); f.write(struct.pack('<i3f', parent, *map(float, pos)))
                f.write(np.concatenate(W_).astype('<f4').tobytes()); f.write(np.concatenate(B_).astype('<i4').tobytes())
        if not quiet: print(f'  {name}: {len(v)} verts, {sum(i.size for _, i in subs) // 3} tris, {[m for m, _ in subs]}', flush=True)
        return self

def vertex_normals(v, t):
    a, b, c = v[t[:, 0]], v[t[:, 1]], v[t[:, 2]]; fn = np.cross(b - a, c - a).astype(np.float64); n = np.zeros((len(v), 3))
    for k in range(3):
        for ax in range(3): n[:, ax] += np.bincount(t[:, k], fn[:, ax], len(v))
    l = np.linalg.norm(n, axis=1, keepdims=True); n = np.where(l > 1e-20, n / np.maximum(l, 1e-20), np.array([0, 1, 0])); return n.astype(F)

def T(x=0, y=0, z=0): m = np.eye(4); m[:3, 3] = (x, y, z); return m
def S(x, y=None, z=None): m = np.eye(4); m[0, 0] = x; m[1, 1] = x if y is None else y; m[2, 2] = x if z is None else z; return m
def R(axis, deg):
    """Unity-style rotation: positive angles turn clockwise seen from the axis tip in a left-handed frame."""
    a = math.radians(deg); c, s = math.cos(a), math.sin(a); m = np.eye(4)
    if axis == 'x': m[1:3, 1:3] = [[c, -s], [s, c]]
    elif axis == 'y': m[0, 0], m[0, 2], m[2, 0], m[2, 2] = c, s, -s, c
    else: m[0:2, 0:2] = [[c, -s], [s, c]]
    return m
def look(p, d, up=(0, 1, 0)):
    z = norm(np.array(d, float)); x = np.cross(up, z); x = norm(x) if np.linalg.norm(x) > 1e-4 else np.array([1., 0, 0]); y = np.cross(z, x); m = np.eye(4); m[:3, 0], m[:3, 1], m[:3, 2], m[:3, 3] = x, y, z, p; return m

def grid_tris(nu, nv, flip=False, wrap_u=False):
    i, j = np.meshgrid(np.arange(nu if wrap_u else nu - 1), np.arange(nv - 1)); i, j = i.ravel(), j.ravel(); i2 = (i + 1) % nu
    a, b, c, d = j * nu + i, j * nu + i2, (j + 1) * nu + i, (j + 1) * nu + i2; t = np.concatenate([np.stack([a, c, b], 1), np.stack([b, c, d], 1)]); return t[:, ::-1] if flip else t

def orient(v, t, centre=None):
    """Flips triangles so that a closed or star-shaped surface faces outward in Unity winding."""
    c = v.mean(0) if centre is None else np.asarray(centre); a, b, d = v[t[:, 0]], v[t[:, 1]], v[t[:, 2]]; s = np.einsum('ij,ij->i', np.cross(b - a, d - a), (a + b + d) / 3 - c).sum(); return t if s > 0 else t[:, ::-1]

def box(sx, sy, sz, bevel=0.004, seg=2, uvscale=1.0, grain=2, seed=0, warp=0.0):
    """Rounded box centred on the origin. The texture V axis runs along the grain axis, in metres."""
    bevel = min(bevel, sx * .49, sy * .49, sz * .49); half = np.array([sx, sy, sz]) / 2; vs, ts, us, ns = [], [], [], []; base = 0; r = np.random.RandomState(seed)
    off = r.rand(2) * 7
    ln = [max(2, int(s / 0.35) + 1) if warp > 0 else 2 for s in (sx, sy, sz)]
    def axis_pts(k):
        h = half[k]; e = [-h + bevel * (1 - math.cos(a)) for a in np.linspace(0, math.pi / 2, seg + 1)] if bevel > 0 else [-h]
        inner = list(np.linspace(-h + bevel, h - bevel, ln[k])); return np.array(e[:-1] + inner + [-x for x in e[:-1]][::-1]) if bevel > 0 else np.linspace(-h, h, ln[k])
    for ax in range(3):
        u, w = (ax + 1) % 3, (ax + 2) % 3
        for sgn in (-1, 1):
            pu, pw = axis_pts(u), axis_pts(w); gu, gw = np.meshgrid(pu, pw); p = np.zeros(gu.shape + (3,)); p[..., u], p[..., w], p[..., ax] = gu, gw, sgn * half[ax]
            core = np.clip(p, -half + bevel, half - bevel); d = p - core
            if bevel > 0: n = norm(d); p = core + n * bevel
            else: n = np.zeros_like(p); n[..., ax] = sgn
            t = grid_tris(len(pu), len(pw)); pv = p.reshape(-1, 3); fn = np.cross(pv[t[:, 1]] - pv[t[:, 0]], pv[t[:, 2]] - pv[t[:, 0]]).sum(0)
            if fn[ax] * sgn < 0: t = t[:, ::-1]
            other = u if w == grain else w if u == grain else u
            uv = np.stack([p[..., other], p[..., grain if ax != grain else w]], -1) / uvscale + off + (ax * 0.37)
            vs.append(pv); ns.append(n.reshape(-1, 3)); us.append(uv.reshape(-1, 2)); ts.append(t + base); base += len(pv)
    v = np.concatenate(vs).astype(F)
    if warp > 0:
        o = r.rand(3) * 50; q = v[:, grain] * 1.3
        for k in range(3):
            if k != grain: v[:, k] += warp * noise(q + o[k], np.full_like(q, o[(k + 1) % 3]), seed=seed)
    return v, np.concatenate(ts), np.concatenate(us), np.concatenate(ns)

def addbox(m, mat, size, pos=(0, 0, 0), rot=None, **k):
    v, t, uv, n = box(*size, **k)
    if rot is not None: v = v @ rot[:3, :3].T; n = n @ rot[:3, :3].T
    m.add(mat, v + np.array(pos, F), t, uv, n); return m

def beam(m, mat, a, b, w, h, up=(0, 1, 0), **k):
    a, b = np.array(a, float), np.array(b, float); L = np.linalg.norm(b - a); M = look((a + b) / 2, b - a, up); return addbox(m, mat, (w, h, L), M[:3, 3], M, grain=2, **k)

def tube(path, radius, sides=12, uvscale=1.0, caps=True, squash=None, noise_amp=0, seed=0, uround=None):
    """Sweeps a circle along a path with parallel-transport frames. uv = (around, along) in metres / uvscale."""
    p = np.asarray(path, np.float64); n = len(p); r = np.broadcast_to(np.asarray(radius, np.float64), (n,)); tan = norm(np.gradient(p, axis=0)); up = np.array([0, 1., 0]) if abs(tan[0][1]) < .9 else np.array([1., 0, 0]); x = norm(np.cross(up, tan[0])); X = [x]
    for i in range(1, n): x = x - tan[i] * np.dot(x, tan[i]); x = norm(x); X.append(x)
    X = np.array(X); Y = np.cross(tan, X); a = np.linspace(0, 2 * np.pi, sides + 1); ca, sa = np.cos(a), np.sin(a); rr = np.repeat(r[:, None], sides + 1, 1)
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))])
    if noise_amp: aa = np.arange(sides + 1) % sides; rr = rr * (1 + noise_amp * fbm(np.cos(2 * np.pi * aa / sides)[None] * 2 + seed, np.sin(2 * np.pi * aa / sides)[None] * 2, (L / max(r.max(), 1e-6))[:, None] * .35, 4, seed))
    sq = 1 if squash is None else squash
    v = p[:, None] + (X[:, None] * ca[None, :, None] + Y[:, None] * sa[None, :, None] * sq) * rr[..., None]; circ = 2 * np.pi * r.max() if uround is None else uround
    uv = np.stack([np.broadcast_to(a / (2 * np.pi) * max(1, round(circ / uvscale)) if uround is None else a / (2 * np.pi) * uround, rr.shape), np.broadcast_to((L / uvscale)[:, None], rr.shape)], -1)
    v = v.reshape(-1, 3); t = grid_tris(sides + 1, n); mid = p[:, None].repeat(sides + 1, 1).reshape(-1, 3); fn = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]); 
    if np.einsum('ij,ij->i', fn, v[t[:, 0]] - mid[t[:, 0]]).sum() < 0: t = t[:, ::-1]
    nn = vertex_normals(v, t).reshape(n, sides + 1, 3); s = norm(nn[:, 0] + nn[:, -1]); nn[:, 0] = nn[:, -1] = s; vs, ts, us, ns = [v], [t], [uv.reshape(-1, 2)], [nn.reshape(-1, 3)]; base = len(v)
    if caps:
        for e, sg in ((0, -1), (n - 1, 1)):
            if r[e] < 1e-5: continue
            ring = v[e * (sides + 1):(e + 1) * (sides + 1)]; cv = np.concatenate([[p[e]], ring]); ct = np.array([[0, i + 1, i + 2] for i in range(sides)]); f = np.cross(cv[ct[:, 1]] - cv[0], cv[ct[:, 2]] - cv[0]).sum(0)
            if np.dot(f, tan[e]) * sg < 0: ct = ct[:, ::-1]
            q = np.concatenate([[[0, 0]], np.stack([ca, sa], -1) * r[e]]) / uvscale; vs.append(cv); ts.append(ct + base); us.append(q); ns.append(np.tile(tan[e] * sg, (len(cv), 1))); base += len(cv)
    return np.concatenate(vs).astype(F), np.concatenate(ts), np.concatenate(us).astype(F), np.concatenate(ns).astype(F)
def addtube(m, mat, path, radius, sides=12, **k): v, t, u, n = tube(path, radius, sides, **k); m.add(mat, v, t, u, n); return m

def lathe(profile, sides=48, crease=35, uvscale=0.1):
    """Revolves (r, y) points about y. Splits normals where the profile turns sharply."""
    p = np.asarray(profile, float); vol = (np.diff(p[:, 1]) * (p[:-1, 0] ** 2 + p[:-1, 0] * p[1:, 0] + p[1:, 0] ** 2)).sum()
    if vol < 0: p = p[::-1]   # listed from the top down: the outside would face inward
    seg = np.diff(p, axis=0); ang = np.arctan2(seg[:, 1], seg[:, 0]); rows = [[p[0], 0, None]]
    N = np.stack([seg[:, 1], -seg[:, 0]], 1); N = N / np.maximum(np.linalg.norm(N, axis=1, keepdims=True), 1e-9); L = np.concatenate([[0], np.cumsum(np.linalg.norm(seg, axis=1))]); pts, nrm, ls, breaks = [p[0]], [N[0]], [0], []
    for i in range(1, len(p) - 1):
        d = abs((ang[i] - ang[i - 1] + np.pi) % (2 * np.pi) - np.pi)
        if d > math.radians(crease): pts += [p[i], p[i]]; nrm += [N[i - 1], N[i]]; ls += [L[i], L[i]]; breaks.append(len(pts) - 2)
        else: q = N[i - 1] + N[i]; pts.append(p[i]); nrm.append(q / np.linalg.norm(q)); ls.append(L[i])
    pts.append(p[-1]); nrm.append(N[-1]); ls.append(L[-1]); pts, nrm, ls = np.array(pts), np.array(nrm), np.array(ls)
    a = np.linspace(0, 2 * np.pi, sides + 1); c, s = np.cos(a), np.sin(a); v = np.stack([pts[:, 0:1] * c, np.repeat(pts[:, 1:2], sides + 1, 1), pts[:, 0:1] * s], -1); n = np.stack([nrm[:, 0:1] * c, np.repeat(nrm[:, 1:2], sides + 1, 1), nrm[:, 0:1] * s], -1)
    rm = max(pts[:, 0].max(), 1e-6); uv = np.stack([np.broadcast_to(a / (2 * np.pi) * max(1, round(2 * np.pi * rm / uvscale)), v.shape[:2]), np.broadcast_to(ls[:, None] / uvscale, v.shape[:2])], -1)
    ts = []
    for j in range(len(pts) - 1):
        if j in breaks: continue
        i = np.arange(sides); A, B, C, D = j * (sides + 1) + i, j * (sides + 1) + i + 1, (j + 1) * (sides + 1) + i, (j + 1) * (sides + 1) + i + 1; ts += [np.stack([A, C, B], 1), np.stack([B, C, D], 1)]
    v, n, t = v.reshape(-1, 3), n.reshape(-1, 3), np.concatenate(ts); fn = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]); flip = np.einsum('ij,ij->i', fn, n[t].mean(1)) < 0; t[flip] = t[flip][:, ::-1]
    return v.astype(F), t, uv.reshape(-1, 2).astype(F), n.astype(F)
def addlathe(m, mat, profile, M=None, sides=48, **k):
    v, t, u, n = lathe(profile, sides, **k)
    if M is not None: v = v @ M[:3, :3].T + M[:3, 3]; n = norm(n @ np.linalg.inv(M[:3, :3])); t = t if np.linalg.det(M[:3, :3]) > 0 else t[:, ::-1]
    m.add(mat, v, t, u, n); return m
# lathe turned to run along z instead of y
YZ = np.array([[1, 0, 0, 0], [0, 0, -1, 0], [0, 1, 0, 0], [0, 0, 0, 1.]])

def loft(sections, uv_u=None, uv_v=None, uvscale=1.0, close=False):
    """Skin over equal-length point rows."""
    s = np.asarray(sections, float); n, k = s.shape[:2]
    if uv_u is None: d = np.linalg.norm(np.diff(s, axis=1), axis=2); uv_u = np.concatenate([np.zeros((n, 1)), np.cumsum(d, 1)], 1) / uvscale
    if uv_v is None: d = np.linalg.norm(np.diff(s, axis=0), axis=2).max(1); uv_v = np.repeat((np.concatenate([[0], np.cumsum(d)]) / uvscale)[:, None], k, 1)
    return s.reshape(-1, 3).astype(F), grid_tris(k, n), np.stack([uv_u, uv_v], -1).reshape(-1, 2).astype(F)

# ---------------------------------------------------------------- signed distance modelling
class Field:
    """Regular sample grid. p[0], p[1], p[2] broadcast to the whole block."""
    def __init__(self, lo, hi, h):
        self.lo = np.array(lo, F); self.h = h; self.n = np.ceil((np.array(hi, F) - self.lo) / h).astype(int) + 1
        self.x = (self.lo[0] + np.arange(self.n[0], dtype=F) * h)[:, None, None]; self.y = (self.lo[1] + np.arange(self.n[1], dtype=F) * h)[None, :, None]; self.z = (self.lo[2] + np.arange(self.n[2], dtype=F) * h)[None, None, :]
        self.p = (self.x, self.y, self.z)
def smin(a, b, k): h = np.maximum(k - np.abs(a - b), 0) / k; return np.minimum(a, b) - h * h * k * 0.25
def smax(a, b, k): return -smin(-a, -b, k)
def sd_cone(p, a, b, ra, rb):
    """Capsule whose radius runs from ra to rb."""
    a, b = np.asarray(a, F), np.asarray(b, F); d = b - a; L2 = max(float(d @ d), 1e-12); q = [p[i] - a[i] for i in range(3)]; t = np.clip((q[0] * d[0] + q[1] * d[1] + q[2] * d[2]) / L2, 0, 1); return np.sqrt(sum((q[i] - d[i] * t) ** 2 for i in range(3))) - (ra + (rb - ra) * t)
def sd_ellipsoid(p, c, r, M=None):
    q = [p[i] - c[i] for i in range(3)]
    if M is not None: q = [q[0] * M[0, i] + q[1] * M[1, i] + q[2] * M[2, i] for i in range(3)]
    k = np.sqrt(sum((q[i] / r[i]) ** 2 for i in range(3))); k2 = np.sqrt(sum((q[i] / (r[i] * r[i])) ** 2 for i in range(3))); return k * (k - 1) / np.maximum(k2, 1e-9)
def sd_box(p, c, half, r=0.0, M=None):
    q = [p[i] - c[i] for i in range(3)]
    if M is not None: q = [q[0] * M[0, i] + q[1] * M[1, i] + q[2] * M[2, i] for i in range(3)]
    d = [np.abs(q[i]) - half[i] + r for i in range(3)]; return np.sqrt(sum(np.maximum(d[i], 0) ** 2 for i in range(3))) + np.minimum(np.maximum(d[0], np.maximum(d[1], d[2])), 0) - r
def sd_plane(p, c, n): n = norm(np.array(n, F)); return sum((p[i] - c[i]) * n[i] for i in range(3))
def chain(p, pts, radii, k):
    d = None
    for i in range(len(pts) - 1): e = sd_cone(p, pts[i], pts[i + 1], radii[i], radii[i + 1]); d = e if d is None else smin(d, e, k)
    return d

def surface(field, d, adapt=0.0):
    """Isosurface of a distance block: vertices, outward triangles, normals from the gradient."""
    d = np.ascontiguousarray(np.broadcast_to(d, tuple(field.n)).astype(np.float32)); d = np.pad(d, 1, constant_values=field.h * 3); g = vdb.FloatGrid(field.h * 3); g.copyFromArray(np.clip(d, -field.h * 3, field.h * 3)); 
    pts, tr, qd = g.convertToPolygons(isovalue=0.0, adaptivity=adapt); tr, qd = np.asarray(tr, np.int64).reshape(-1, 3), np.asarray(qd, np.int64).reshape(-1, 4); t = np.concatenate([tr, qd[:, [0, 1, 2]], qd[:, [0, 2, 3]]]).astype(np.int32); pts = np.asarray(pts, F)
    if len(pts) == 0: return pts, t, pts
    def samp(q):
        i = np.clip(np.floor(q).astype(int), 0, np.array(d.shape) - 2); f = np.clip(q - i, 0, 1); r = 0
        for a in (0, 1):
            for b in (0, 1):
                for c in (0, 1): r = r + d[i[:, 0] + a, i[:, 1] + b, i[:, 2] + c] * (f[:, 0] if a else 1 - f[:, 0]) * (f[:, 1] if b else 1 - f[:, 1]) * (f[:, 2] if c else 1 - f[:, 2])
        return r
    e = 0.6; n = norm(np.stack([samp(pts + np.eye(3)[k] * e) - samp(pts - np.eye(3)[k] * e) for k in range(3)], 1)).astype(F); fn = np.cross(pts[t[:, 1]] - pts[t[:, 0]], pts[t[:, 2]] - pts[t[:, 0]])
    if np.einsum('ij,ij->i', fn, n[t[:, 0]]).sum() < 0: t = t[:, ::-1]
    return field.lo + (pts - 1) * field.h, t, n

def planar_uv(v, n, scale=1.0):
    """Box projection by the main normal axis, in metres."""
    a = np.abs(n); k = a.argmax(1); u = np.where(k == 0, v[:, 2], v[:, 0]); w = np.where(k == 1, v[:, 2], v[:, 1]); return np.stack([u, w], 1) / scale
