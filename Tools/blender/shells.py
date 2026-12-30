"""What lies and lives on the sand of the Jersey reef: surf clam shells, razor clams, sand dollars, moon snails and their sand collars, crabs, sea stars, skate egg cases, tube worms, anemones.
Everything is modelled and painted by the rules below. Two pictures dress them all, so that the card can draw them in bulk: SeaLife, 4 by 4 fields, and SeaLife2, 2 by 2 larger ones for what people look at longest. Every item has a near and a far version.
Which kinds, how many and where: the surveys listed in docs/SEAFLOOR.md."""
import math, os
from concurrent.futures import ThreadPoolExecutor
import numpy as np
import lvlib
from lvlib import *
from seabed import f2, n2
import seasand

MAT = ['SeaLife']; FIELDS = 4; EDGE = .012                       # MAT: the picture the pieces being built are dressed from
CLAM, RUST, DARK, INSIDE, DOLLAR, TEST, SNAIL, COLLAR, STAR, STAR2, CRAB, SPIDER, PURSE, MUSSEL, SLIPPER, STRIPS = range(16)
RAZOR, FLOWER, TUFT, TUBE = ((STRIPS, k) for k in range(4))      # long thin things share a field, a quarter each
HORSE, BEDS, PARTS, WHELK = range(16, 20)                        # SeaLife2. BEDS holds four living sand dollars, PARTS four strips
TAIL, LEG, RIDER, CONE = ((PARTS, k) for k in range(4))          # a horseshoe crab's tail and spines, the slipper shells and barnacles that ride on it

def at(field, u, v):
    """Place in the shared picture. u and v run from 0 to 1 inside a field, or inside a quarter of one."""
    if isinstance(field, tuple):
        field, k = field
        if field == BEDS: u, v = ((k % 2 + EDGE + np.clip(u, 0, 1) * (1 - 2 * EDGE)) / 2, (k // 2 + EDGE + np.clip(v, 0, 1) * (1 - 2 * EDGE)) / 2)
        else: v = (k + .03 + .94 * np.clip(v, 0, 1)) / 4
    n = FIELDS if field < 16 else 2; field %= 16; s = (1 - 2 * EDGE) / n; return np.stack([(field % n + EDGE) / n + np.clip(u, 0, 1) * s, (field // n + EDGE) / n + np.clip(v, 0, 1) * s], -1).astype(F)

def sheet(m, P, uv, wrap=False, out=None):
    """A grid of points (rows, columns, 3) as a surface. out: a point inside, so that the front faces away from it."""
    nv, nu = P.shape[:2]; t = grid_tris(nu, nv); v = P.reshape(-1, 3); a, b, c = v[t[:, 0]], v[t[:, 1]], v[t[:, 2]]; k = np.cross(b - a, c - a); d = (a + b + c) / 3 - (v.mean(0) if out is None else np.asarray(out)); t = t if (k * d).sum() > 0 else t[:, ::-1]; keep = np.linalg.norm(k, axis=1) > 1e-12; t = t[keep]; n = vertex_normals(v, t)
    if wrap: g = n.reshape(nv, nu, 3); s = norm(g[:, 0] + g[:, -1]); g[:, 0] = g[:, -1] = s; n = g.reshape(-1, 3)
    m.add(MAT[0], v, t, uv.reshape(-1, 2), n); return n.reshape(nv, nu, 3)

# ---------------------------------------------------------------- shapes
def plate(m, P, thick, uv_out, uv_in, under):
    """A shell: outer face, inner face and the broken or grown edge between them. under: a point on the hollow side."""
    nv, nu = P.shape[:2]; tmp = Mesh(); n = sheet(tmp, P, uv_out, out=under); m.merge(tmp); Q = P - n * thick[..., None]; t = Mesh(); sheet(t, Q, uv_in, out=P.mean((0, 1)) * 2 - np.asarray(under)); m.merge(t)
    rim = np.concatenate([np.stack([np.zeros(nu - 1, int), np.arange(nu - 1)], 1), np.stack([np.arange(nv - 1), np.full(nv - 1, nu - 1)], 1), np.stack([np.full(nu - 1, nv - 1), np.arange(nu - 1, 0, -1)], 1), np.stack([np.arange(nv - 1, -1, -1), np.zeros(nv, int)], 1)]); a, b = P[rim[:, 0], rim[:, 1]], Q[rim[:, 0], rim[:, 1]]; w = uv_out[rim[:, 0], rim[:, 1]]; sheet(m, np.stack([a, b]), np.stack([w, w]), out=P.mean((0, 1)))

def half(W, L, H, grid, a=(0, 1), t0=None, t1=None, seed=0, skew=0., low=.42):
    """The curved face of a valve, see there: points, place along the edge, growth line."""
    nu, nv = grid; s = np.linspace(a[0], a[1], nu); q = np.linspace(0, 1, nv) ** .8; lo = np.zeros(nu) if t0 is None else t0(s); hi = np.ones(nu) if t1 is None else t1(s); t = np.maximum(.015, lo[None] + (hi - lo)[None] * q[:, None]); s = np.broadcast_to(s, t.shape)
    ay, cy = low * L, (1 - low) * L; g = (2 * s - 1) * math.acos(-ay / cy); x = W / 2 * np.sin(g) * (1 + skew * np.sin(g)); z = cy + ay * np.cos(g); w = 2 * t ** .72 - 1; f = np.clip(1 - np.abs(w) ** 2.3, 0, 1) ** .78 * np.clip(1 - np.abs(2 * s - 1) ** 3.2, 0, 1) ** .55; step = 1 + .035 * np.sin(t * 26 + 2.4 * np.sin(t * 9 + seed)) * smooth(.15, .5, t)
    d = t * z; b = .085 * L; return np.stack([t * x, H * f * step, d + .75 * b * np.exp(-d / b) - L * .5], -1), s, t      # the last term makes the beak blunt

def valve(m, W, L, H, grid, fields, thick=.0024, a=(0, 1), t0=None, t1=None, seed=0, skew=0., low=.42, place=None):
    """
    One half of a clam, hollow side down, beak at the back. The outline is an oval and the two straight lines from the beak that touch it, and since a clam grows
    by adding to its rim, every growth line is a smaller copy of that outline. H: how deep the valve is. low: half the oval's length as a share of L; more makes it rounder, less more of a wedge.
    a: part of the edge it runs over, t0 and t1: from which growth line to which, for broken pieces.
    """
    P, s, t = half(W, L, H, grid, a, t0, t1, seed, skew, low); th = thick * (.35 + .65 * smooth(1, .75, t)); tmp = Mesh(); plate(tmp, P, th, at(fields[0], s, t), at(fields[1], s, t), (0, -L * .4, 0)); m.merge(tmp, place) if place is not None else m.merge(tmp)

def jag(seed, lo, hi, n=5):
    """How a shell breaks: straight stretches between corners, with small chips."""
    r = np.random.RandomState(seed); k = np.concatenate([[0], np.sort(r.rand(n)), [1]]); q = r.rand(n + 2); p = r.rand(2) * 6; return lambda s: lo + (hi - lo) * (np.interp(s, k, q) + .07 * np.sin(s * 41 + p[0]) * np.sin(s * 17 + p[1])).clip(0, 1)

def tube(m, field, pts, rad, sides, v0=0., v1=1., cap=(True, True), along=(0., 1.)):
    """Leg, arm or stalk: a bent tapering tube dressed with a strip of the picture. cap: round off the start, the end. along: the part of the strip it takes."""
    P = np.asarray(pts, float); rad = np.full(len(P), float(rad)) if np.ndim(rad) == 0 else np.interp(np.linspace(0, 1, len(P)), np.linspace(0, 1, len(rad)), rad); d = norm(np.gradient(P, axis=0)); u = np.linspace(0, 1, len(P)); round_ = ((.55, .66), (.80, .02)) if sides > 4 else ((.6, .02),)
    if cap[0]: P, rad, d, u = np.concatenate([[P[0] - d[0] * rad[0] * o for o, _ in round_][::-1], P]), np.concatenate([[rad[0] * k for _, k in round_][::-1], rad]), np.concatenate([[d[0]] * len(round_), d]), np.concatenate([[0] * len(round_), u])
    if cap[1]: P, rad, d, u = np.concatenate([P, [P[-1] + d[-1] * rad[-1] * o for o, _ in round_]]), np.concatenate([rad, [rad[-1] * k for _, k in round_]]), np.concatenate([d, [d[-1]] * len(round_)]), np.concatenate([u, [1] * len(round_)])
    ref = np.array([0, 1., 0]) if abs(d[0][1]) < .9 else np.array([1., 0, 0]); x = norm(np.cross(d, ref)); y = np.cross(x, d); a = np.linspace(0, 2 * np.pi, sides + 1); G = P[:, None] + rad[:, None, None] * (np.cos(a)[None, :, None] * x[:, None] + np.sin(a)[None, :, None] * y[:, None]); u = (along[0] + (along[1] - along[0]) * u)[:, None] * np.ones(sides + 1); uv = at(field, u, v0 + (v1 - v0) * np.broadcast_to(np.linspace(0, 1, sides + 1), u.shape))
    v = G.reshape(-1, 3); t = grid_tris(sides + 1, len(P)); A, B, C = v[t[:, 0]], v[t[:, 1]], v[t[:, 2]]; k = np.cross(B - A, C - A); c = np.repeat(P, sides + 1, 0)[t[:, 0]]; t = t if (k * ((A + B + C) / 3 - c)).sum() > 0 else t[:, ::-1]; t = t[np.linalg.norm(k, axis=1) > 1e-13]
    n = vertex_normals(v, t).reshape(len(P), sides + 1, 3); e = norm(n[:, 0] + n[:, -1]); n[:, 0] = n[:, -1] = e; m.add(MAT[0], v, t, uv.reshape(-1, 2), n.reshape(-1, 3))

def curve(*p, n=6):
    """A smooth bow through the first and the last point, pulled towards those in between."""
    p = np.array(p, float)[:, None] * np.ones((1, n, 1)); q = np.linspace(0, 1, n)[:, None]
    while len(p) > 1: p = p[:-1] * (1 - q) + p[1:] * q
    return p[0]

def disc(m, field, R, H, grid, shape=lambda a: 1., dome=2.2, under=.15, seed=0):
    """Flat round things seen from above: the picture lies on them like a map. Where shape cuts deep into the circle you see the broken edge."""
    nu, nv = grid; a = np.linspace(0, 2 * np.pi, nu + 1); k = shape(a) * np.ones(nu + 1); q = np.linspace(0, 1, nv) ** .75; r = R * k[None] * q[:, None]; x, z = r * np.cos(a), r * np.sin(a); y = H * (1 - np.minimum(r / R, 1) ** dome); uv = at(field, x / R * .48 + .5, z / R * .48 + .5); lo = -under * H * (1 - np.minimum(r / R, 1) ** 3) - .0004
    sheet(m, np.stack([x, y, z], -1), uv, True, (0, -9, 0)); sheet(m, np.stack([x, lo, z], -1)[::-1], uv[::-1], True, (0, 9, 0))
    if k.min() < .9: w = np.stack([np.stack([x[-1], y[-1], z[-1]], -1), np.stack([x[-1], lo[-1], z[-1]], -1)]); sheet(m, w, np.stack([uv[-1], uv[-1]]), out=(0, 0, 0))

def whorl(m, R, grid, turns=3.2, field=SNAIL, mouth=True, high=.62):
    """A globe-shaped snail, grown the way snails grow: a tube that winds on and widens by the same share with every turn."""
    nu, nv = grid; k = math.log(2.15) / (2 * np.pi); th = np.linspace(-turns * 2 * np.pi, 0, nu); r = np.exp(k * th); a = np.linspace(0, 2 * np.pi, nv + 1); c = .52 * r; rad = .50 * r; X = np.stack([(c[:, None] + rad[:, None] * np.cos(a)) * np.cos(th)[:, None], (-high * r[:, None] + high) + rad[:, None] * 1.02 * np.sin(a) - .1, (c[:, None] + rad[:, None] * np.cos(a)) * np.sin(th)[:, None]], -1); P = X * R; u = np.linspace(0, 1, nu)[:, None] * np.ones(nv + 1); uv = at(field, u, np.broadcast_to(np.linspace(0, .86, nv + 1), u.shape)); v = P.reshape(-1, 3); t = grid_tris(nv + 1, nu); ctr = np.stack([c * np.cos(th), -high * r + high - .1, c * np.sin(th)], -1) * R; A, B, C = v[t[:, 0]], v[t[:, 1]], v[t[:, 2]]; kx = np.cross(B - A, C - A); t = t if (kx * ((A + B + C) / 3 - np.repeat(ctr, nv + 1, 0)[t[:, 0]])).sum() > 0 else t[:, ::-1]; m.add(MAT[0], v, t, uv.reshape(-1, 2))
    if mouth: e = P[-1]; mid = e.mean(0); out = np.array([0, 0, .004]); rr = np.linspace(1, 0, 3)[:, None, None]; g = mid + (e - mid)[None] * rr * .96 + out; sheet(m, g, at(field, .5 + .4 * rr[..., 0] * np.cos(a), .93 + .06 * rr[..., 0] * np.sin(a)), out=P[-4].mean(0))
    return P

def ground(m, y=0.):
    """Moves a thing so that it touches y = 0."""
    lo = m.bounds()[0][1]
    for l in m.parts.values():
        for p in l: p[0] = p[0] - np.array([0, lo - y, 0], F)
    return m

def both(name, make, picture='SeaLife'):
    """Near and far version. make(near) builds one."""
    MAT[0] = picture
    for i, near in enumerate((True, False)): make(near).save(f'seabed/{name}_LOD{i}')
    MAT[0] = 'SeaLife'

# ---------------------------------------------------------------- the things themselves
def clams():
    """Surf clams, up to 14 cm: cream and nearly fresh, stained by iron, blackened in the mud. Then pieces of them."""
    for k, (W, L, H, sk, c) in enumerate(((.128, .096, .030, .05, CLAM), (.106, .081, .026, -.06, RUST), (.140, .104, .031, .03, CLAM), (.094, .071, .022, .04, DARK))): both(f'SeaClam{k}', lambda near: ground((lambda m: valve(m, W, L, H, (30, 16) if near else (11, 6), (c, INSIDE), .0032, seed=k, skew=sk) or m)(Mesh())))
    cuts = (((.04, .60), None, jag(1, .78, 1.), CLAM), ((.30, .94), jag(2, .28, .55), None, RUST), ((.36, .72), jag(3, .10, .30), jag(4, .62, .88), DARK), ((.08, .45), jag(5, .35, .62), None, CLAM), ((.45, .82), jag(6, .50, .74), jag(7, .90, 1.), RUST), ((.24, .54), jag(8, .55, .78), None, CLAM))
    for k, (a, t0, t1, c) in enumerate(cuts): both(f'SeaShard{k}', lambda near: ground(centre((lambda m: valve(m, .128, .096, .030, (18, 9) if near else (6, 4), (c, INSIDE), .0032, a, t0, t1, k) or m)(Mesh()))))

def bowls():
    """Valves that lie hollow side up soon fill with sand, as in every photo that shows one. The rim is chipped, and across the beak runs the hinge with the little spoon that held its cushion."""
    for k, (W, L, H, sk, c, full) in enumerate(((.128, .096, .030, .05, CLAM, .72), (.106, .081, .026, -.06, RUST, .84))):
        rim = jag(60 + k, .86, 1.10, 9); worn = lambda s: np.minimum(1, rim(s))
        def make(near):
            g = (44, 16) if near else (13, 6); m = Mesh(); face = T(0, H, 0) @ R('x', 180); valve(m, W, L, H, g, (c, INSIDE), .0040, seed=k, skew=sk, t1=worn, place=face); P, _, _ = half(W, L, H, g, seed=k, skew=sk, t1=worn); x, y, z = P[..., 0], H - P[..., 1], -P[..., 2]
            level = H * full + .0024 * f2(x / .034 + 5 * k, z / .034, 3, 321) + .05 * x + .10 * z; y = np.where(y + .0045 < level, level, np.minimum(level, y - .0012)); sheet(m, np.stack([x, y, z], -1), at(COLLAR, x / .40 + .3 + .35 * k, .30 + z / .17), out=(0, -9, 0))
            q = np.linspace(-1, 1, 9 if near else 3); E, _, t = half(W, L, 0, (2, 5 if near else 2), t0=lambda s: 0 * s + .05, t1=lambda s: 0 * s + .30, seed=k, skew=sk); u = (q + 1) / 2; Q = E[:, :1] * (1 - u)[None, :, None] + E[:, 1:] * u[None, :, None]; Q[..., 2] -= (Q[..., 2] + L * .44) * .45 * (1 - q ** 2)[None]; Q[..., 1] = .0010 + .0042 * np.exp(-(q / .24) ** 2)[None] * smooth(.05, .30, t[:, :1])
            h = Mesh(); sheet(h, Q, at(INSIDE, .5 + .22 * np.broadcast_to(q, t.shape[:1] + q.shape), .97 - .5 * np.broadcast_to(t[:, :1], t.shape[:1] + q.shape) * .5), out=(0, 9, 0)); m.merge(h, face); return ground(m)
        both(f'ClamBowl{k}', make)

def centre(m):
    lo, hi = m.bounds(); c = (lo + hi) / 2
    for l in m.parts.values():
        for p in l: p[0] = p[0] - np.array([c[0], 0, c[2]], F)
    return m

def razor(near, whole=True):
    """Jackknife clam: six times as long as wide, a little curved, open at both ends."""
    m = Mesh(); nu, nv = (20, 8) if near else (8, 4); L = .135 if whole else .058; s = np.linspace(-1, 1, nu); a = np.linspace(.12, np.pi - .12, nv); w = .0118 * (1 - .12 * np.abs(s) ** 6); x = s * L / 2; P = np.stack([x[:, None] * np.ones(nv), (w * .62)[:, None] * np.sin(a), (w[:, None] * np.cos(a)) + (.007 * s ** 2)[:, None]], -1); uv = at(RAZOR, (s[:, None] * .5 + .5) * np.ones(nv), a / np.pi * np.ones((nu, 1)))
    plate(m, P, np.full(P.shape[:2], .0011), uv, at(INSIDE, .5 + .2 * s[:, None] * np.ones(nv), .3 + .2 * a / np.pi * np.ones((nu, 1))), (0, -.05, 0)); return ground(m)

def mussel(m, L, grid, M):
    for side in (-1, 1): valve(m, L * .50, L, L * .185, grid, (MUSSEL, INSIDE), .0011, low=.40, place=M @ R('z', 90 * side))

def mussels(near):
    m = Mesh(); r = np.random.RandomState(8)
    for i in range(9): a = r.rand() * 6.28; d = .010 + .032 * r.rand(); mussel(m, r.uniform(.042, .068), (10, 7) if near else (5, 3), T(d * math.cos(a), r.uniform(.008, .022), d * math.sin(a)) @ R('y', r.rand() * 360) @ R('x', r.uniform(-60, 20)) @ R('z', r.uniform(-50, 50)))
    return m

def slippers(near):
    """Slipper shells live stacked on one another, the oldest at the bottom."""
    m = Mesh(); y = 0.; r = np.random.RandomState(4); L = .036
    for i in range(4): valve(m, L * .72, L, L * .30, (14, 8) if near else (6, 4), (SLIPPER, INSIDE), .0012, low=.47, skew=.10, seed=i, place=T(.002 * i, y, -.003 * i) @ R('y', 14 * i + r.uniform(-8, 8)) @ R('x', -4 * i)); y += L * .20; L *= .86
    return ground(m)

def dollars():
    """The living ones are dressed four ways: sand lies on the side they burrow with, +z."""
    lobed = lambda a: 1 + .012 * np.cos(5 * a) + .008 * np.sin(2 * a); one = lambda near, f, H=.0078: ground((lambda m: disc(m, f, .037, H, (48, 9) if near else (12, 3), lobed, 2.6, .10) or m)(Mesh()))
    for k in range(4): both(f'SandDollar{k}', lambda near: one(near, (BEDS, k), .0088), 'SeaLife2')
    both('DollarShell', lambda near: one(near, TEST))
    crack = lambda a: np.where(np.sin(a) < -.08, np.minimum(1, (.22 + .10 * np.sin(a * 7 + 1) * np.sin(a * 17)) / np.maximum(-np.sin(a), 1e-3)), 1.)
    both('DollarBroken', lambda near: ground((lambda m: disc(m, TEST, .036, .0076, (40, 6) if near else (12, 3), crack, 2.6, .10) or m)(Mesh())))

def snails():
    def empty(near): m = Mesh(); whorl(m, .031, (64, 16) if near else (22, 7)); return ground(m)
    def alive(near):
        """A moon snail on its way: it ploughs through the sand with a foot far longer than its shell and folds it up over the front."""
        m = Mesh(); s = Mesh(); whorl(s, .033, (64, 14) if near else (20, 7), mouth=False); m.merge(s, T(-.016, .014, 0) @ R('y', 150) @ R('x', -10)); nu, nv = (40, 9) if near else (12, 4); a = np.linspace(0, 2 * np.pi, nu + 1); q = np.linspace(0, 1, nv) ** .8
        long_ = np.where(np.cos(a) > 0, .088, .062); x = long_ * np.cos(a) * q[:, None]; z = (.050 + .006 * np.cos(a)) * np.sin(a) * q[:, None] * (1 + .04 * np.sin(5 * a) * q[:, None] ** 3); y = .0225 * (1 - q[:, None] ** 2.4) ** .9 * np.ones(nu + 1) + .010 * np.exp(-((x - .030) / .020) ** 2 - (z / .030) ** 2) + .0016 * q[:, None] ** 4 * (1 + np.sin(9 * a + 1)); sheet(m, np.stack([x, y, z], -1), at(COLLAR, a / (2 * np.pi) * np.ones((nv, 1)), .67 + .33 * q[:, None] * np.ones(nu + 1)), True, (0, -9, 0))
        for k in (-1, 1): tube(m, COLLAR, curve((.074, .004, k * .008), (.088, .008, k * .012), (.100, .003, k * .016), n=5 if near else 3), [.0026, .0018, .0005], 6 if near else 3, .70, .74)
        return m
    def collar(near):
        """Eggs glued into a ribbon of sand, shaped by the foot it was wound round."""
        m = Mesh(); nu, nv = (60, 7) if near else (18, 3); a = np.linspace(0, 6.9, nu); q = np.linspace(0, 1, nv); r = (.034 + .034 * q ** 1.35)[:, None] * (1 + .035 * (a / 6.9)) + .0035 * (q ** 2)[:, None] * np.sin(a * 5) + .002 * np.sin(a * 2.3); y = .036 * (1 - q[:, None] ** 1.1) + .002 * q[:, None] * np.sin(a * 5 + 1) + .001 * a; P = np.stack([r * np.cos(a), y * np.ones(nu), r * np.sin(a)], -1); uv = at(COLLAR, (a / 6.9) * np.ones((nv, 1)), .62 * q[:, None] * np.ones(nu)); plate(m, P, np.full(P.shape[:2], .0022), uv, uv, (0, .01, 0)); return ground(m)
    both('SnailShell', empty); both('MoonSnail', alive); both('SandCollar', collar)

def star(near, seed=0, field=STAR):
    """Common sea star: five blunt arms, each lying a little differently."""
    m = Mesh(); r = np.random.RandomState(seed + 60); nl, nc = (13, 9) if near else (6, 5); A = .078
    for k in range(5):
        a0 = k * 2 * math.pi / 5; bend = r.uniform(-.55, .55); l = np.linspace(0, 1, nl); th = a0 + bend * l ** 1.6 + r.uniform(-.08, .08) * l; step = A / (nl - 1); x = np.concatenate([[0], np.cumsum(np.cos(th[:-1]) * step)]); z = np.concatenate([[0], np.cumsum(np.sin(th[:-1]) * step)]); w = A * (.225 * (1 - l) ** .55 + .035) * np.sqrt(np.clip(1.02 - l ** 8, 0, 1)); h = A * (.175 * (1 - .72 * l)) * np.sqrt(np.clip(1.01 - l ** 10, 0, 1)); c = np.linspace(-1, 1, nc); off = c[None] * w[:, None]; P = np.stack([x[:, None] - np.sin(th)[:, None] * off, h[:, None] * np.sqrt(np.clip(1 - c ** 2, 0, 1)) ** .8, z[:, None] + np.cos(th)[:, None] * off], -1)
        ux = (l * A)[:, None] * math.cos(a0) - math.sin(a0) * off; uz = (l * A)[:, None] * math.sin(a0) + math.cos(a0) * off; sheet(m, P, at(field, ux / A * .48 + .5, uz / A * .48 + .5), out=(0, -9, 0))
    return m

def whelks():
    """The knobbed whelk, New Jersey's state shell, up to a hand and a half long, with a crown of knobs and a long open canal. And the papery string of discs it leaves its eggs in."""
    def shell(near):
        nu, nv = (230, 20) if near else (56, 9); L = .158; turns = 4.6; k = math.log(2.05) / (2 * np.pi); th = -turns * 2 * np.pi * (1 - np.linspace(0, 1, nu)) ** 1.45; r = np.exp(k * th); a = np.linspace(0, 2 * np.pi, nv + 1); R = .046; m = Mesh()
        # the cross-section of the tube: round behind, with a shoulder, and drawn out downwards into the canal, more so towards the mouth
        ca, sa = np.cos(a), np.sin(a); knob = np.maximum(0, np.cos(th * 9 + .5)) ** 3 * (1 if near else .8); shoulder = np.exp(-((a - .92) / .34) ** 2); draw = (.75 + 1.75 * smooth(-1.7 * np.pi, 0, th))[:, None] * np.maximum(0, -sa) ** 1.7
        ax = .46 * r; rad = .54 * r; X = ax[:, None] + rad[:, None] * ca * (1 - .42 * np.maximum(0, -sa) ** 1.5) + (rad * .40 * knob)[:, None] * shoulder; Y = .80 - .84 * r[:, None] + rad[:, None] * (.74 * sa - draw * 1.05) + (rad * .16 * knob)[:, None] * shoulder
        P = np.stack([X * np.cos(th)[:, None], Y, X * np.sin(th)[:, None]], -1) * R; u = np.linspace(0, 1, nu)[:, None] * np.ones(nv + 1); uv = at(WHELK, u, np.broadcast_to(np.linspace(0, 1, nv + 1), u.shape)); v = P.reshape(-1, 3); t = grid_tris(nv + 1, nu); ctr = np.stack([ax * np.cos(th), .80 - .84 * r, ax * np.sin(th)], -1) * R; A, B, C = v[t[:, 0]], v[t[:, 1]], v[t[:, 2]]; kx = np.cross(B - A, C - A)
        t = t if (kx * ((A + B + C) / 3 - np.repeat(ctr, nv + 1, 0)[t[:, 0]])).sum() > 0 else t[:, ::-1]; t = t[np.linalg.norm(kx, axis=1) > 1e-13]; n = vertex_normals(v, t).reshape(nu, nv + 1, 3); e = norm(n[:, 0] + n[:, -1]); n[:, 0] = n[:, -1] = e; m.add(MAT[0], v, t, uv.reshape(-1, 2), n.reshape(-1, 3))
        e = P[-1]; mid = e.mean(0); rr = np.array([1, .80, .45, 0])[:, None, None]; back = np.array([0, 0, -1.]) * R * .55; g = mid + (e - mid)[None] * rr * .985 + back * (1 - rr ** 2) * .9; sheet(m, g, at(CONE, rr[..., 0] * np.ones(nv + 1), .80 + .18 * (a / 6.2832)[None] * np.ones((4, 1))), out=mid + back * 3)
        lo, hi = m.bounds(); q = Mesh(); q.merge(m, S(L / (hi - lo)[1]) @ T(*(-(lo + hi) / 2))); f = Mesh(); f.merge(q, R_('y', 70) @ R_('x', 90)); return ground(f)
    def eggs(near):
        m = Mesh(); n = 62 if near else 20; q = np.linspace(0, 1, n); a = q * 7.4; r = .030 + .085 * q; c = np.stack([r * np.cos(a), .012 + .004 * np.sin(q * 21), r * np.sin(a)], -1); d = norm(np.gradient(c, axis=0)); tube(m, SLIPPER, c, .0016, 5 if near else 3, .3, .4)
        for i in range(n):
            w = .0155 * min(1, .35 + 6 * q[i], .35 + 9 * (1 - q[i])); y = np.array([.25 * math.sin(i * 2.1), 1., .25 * math.cos(i * 1.7)]); y = norm(y - d[i] * (y @ d[i])); x = np.cross(y, d[i]); M = np.eye(4); M[:3, 0], M[:3, 1], M[:3, 2], M[:3, 3] = x, d[i], y, c[i] + y * .004; k = Mesh(); disc(k, SLIPPER, w, .0022 if near else .0040, (13, 2) if near else (7, 2), lambda a: 1 + .05 * np.cos(a * 6), 5, .9); m.merge(k, M)
        return ground(m)
    both('Whelk', shell, 'SeaLife2'); both('EggString', eggs)
R_ = R

HW, HF, HB, HH, AL = .112, .124, .048, .058, .100              # horseshoe crab: half the shield's width, its length before the hinge and of the points behind it, its height; length of the plate behind
SPINES = ((0, .080), (0, .046), (0, .012), (.046, .036))        # on the shield: three along the middle, one above each eye
def shield(X, Z):
    """The shield from above: its height over the rim at a place, and its finer relief: keel, the ridge over each eye, the furrows between, spines and eyes."""
    f, b, a = np.clip(Z / HF, 0, 1), np.clip(-Z / HB, 0, 1.2), np.abs(X); w = HW * (1 - f * f) ** .47 * (1 - .15 * b ** 1.5); e = np.clip(a / np.maximum(w, 1e-5), 0, 1); xr = .048 - .011 * f
    y = HH * (1 - e ** 2.7) ** .60 * (1 - f ** 2.8) ** .55 * (1 - .62 * np.minimum(b, 1) * smooth(.045, .080, a)); r = .0030 * np.exp(-(X / .0030) ** 2) * smooth(.85, .35, f) + .0044 * np.exp(-((a - xr) / .0042) ** 2) * smooth(.66, .28, f) - .0036 * np.exp(-((a - .027 + .006 * f) / .0072) ** 2) * smooth(.75, .10, f)
    for sx, sz in SPINES: r = r + .0046 * np.exp(-(((a - sx) / .0024) ** 2 + ((Z - sz) / .0034) ** 2))
    eye = np.exp(-((a - xr - .0066) / .0040) ** 2 - ((Z - .038) / .0078) ** 2); return y, (r + .0046 * eye) * np.clip(y / .02, 0, 1), eye

def hinged(X, Z):
    """The six-sided plate behind the shield, likewise: a keel with three spines, and two rows of dimples where the muscles hold on inside."""
    t = np.clip((.006 - Z) / (AL + .006), 0, 1); a = np.abs(X); w = .068 - .040 * t ** 1.15; e = np.clip(a / w, 0, 1); y = (.050 - .033 * t ** 1.1) * (1 - e ** 2.4) ** .62; r = .0030 * np.exp(-(X / .0032) ** 2) - .0022 * np.exp(-((a - .017 + .006 * t) / .0045) ** 2)
    for z in (-.016, -.050, -.086): r = r + .0050 * np.exp(-((X / .0028) ** 2 + ((Z - z) / .0040) ** 2))
    for k in range(6): r = r - .0022 * np.exp(-(((a - .024 + .0019 * k) / .0022) ** 2 + ((Z + .014 + .0125 * k) / .0024) ** 2))
    return y, r * np.clip(y / .012, 0, 1), e

def behind(X):
    """Where the shield ends towards the tail: straight along the hinge, then out into a point on each side."""
    q = np.abs(X) / HW; return -HB * np.where(q < .85, smooth(.53, .85, q) ** 1.25, np.clip((1 - q) / .15, 0, 1) ** .667)

def horseshoe(near):
    """A horseshoe crab ploughing along: the domed shield, the plate behind it on a hinge with six loose spines a side, and the long stiff tail. They winter and feed on this shelf by the thousand, and most carry slipper shells and barnacles."""
    m = Mesh(); top = lambda X, Z: at(HORSE, X / .255 + .5, (Z - .006) / .255 + .5); wave = lambda n: np.sin(np.linspace(-1, 1, n) * np.pi / 2)
    X = HW * wave(81 if near else 23)[None] * np.ones((41 if near else 12, 1)); t = np.sin(np.linspace(0, 1, X.shape[0]) * np.pi / 2)[:, None]; zf = HF * np.sqrt(np.clip(1 - np.clip(np.abs(X) / HW, 0, 1) ** (1 / .47), 0, 1)); zb = behind(X); Z = zb + (zf - zb) * t; y, r, _ = shield(X, Z); lift = .004
    sheet(m, np.stack([X, y + r + lift, Z], -1), top(X, Z), out=(0, -9, 0)); k = slice(None, None, 4 if near else 2); q = np.stack([X, np.maximum(0, y - .005) * .92 + .001, Z], -1)[k, k]; sheet(m, q[::-1], at(LEG, np.full(q.shape[:2], .3), np.full(q.shape[:2], .5)), out=(0, 9, 0))
    t = np.linspace(0, 1, 27 if near else 8)[:, None]; w = .068 - .040 * t ** 1.15; X = w * wave(45 if near else 13); Z = .006 - (AL + .006) * t * np.ones_like(X); y, r, _ = hinged(X, Z); back = Z - .011 * t * np.abs(X / w) ** 2; b = Mesh(); sheet(b, np.stack([X, y + r + .003, back], -1), top(X, Z), out=(0, -9, 0)); sheet(b, np.stack([X, np.zeros_like(X) + .001, back], -1)[::-1], at(LEG, np.full(X.shape, .3), np.full(X.shape, .5)), out=(0, 9, 0))
    for sx in (-1, 1):
        for k in range(6 if near else 0): u = .30 + .125 * k; o = np.array([sx * (.0672 - .040 * u ** 1.15), .0045, .006 - .106 * u - .011 * u]); l = .027 - .0024 * k; tube(b, LEG, curve(o - [sx * .003, 0, -.002], o + [sx * l * .40, .001, -l * .45], o + [sx * l * .46, -.001, -l], n=5), [.0024, .0021, .0004], 6, .1, .9, (False, True))
    m.merge(b, T(0, .001, 0) @ R('x', 2)); tube(m, TAIL, curve((0, .017, -.098), (.004, .036, -.190), (.034, .034, -.315), n=15 if near else 6), [.0064, .0050, .0040, .0028, .0007], 7 if near else 4, 0, 1, (False, True))
    def on(x, z, spin, size=1.):
        p = lambda a, b: np.array([a, float(sum(shield(np.array(a), np.array(b))[:2])) + lift, b]); o = p(x, z); ex, ez = p(x + .003, z) - p(x - .003, z), p(x, z + .003) - p(x, z - .003); n = norm(np.cross(ez, ex)); n = n if n[1] > 0 else -n; f = norm(np.array([math.sin(spin), 0, math.cos(spin)]) - n * (np.array([math.sin(spin), 0, math.cos(spin)]) @ n)); M = np.eye(4); M[:3, 0], M[:3, 1], M[:3, 2], M[:3, 3] = np.cross(n, f), n, f, o - n * .0012; return M @ S(size)
    for i, (x, z, spin, L) in enumerate(((.066, .022, .7, .030), (.060, .012, 1.0, .021), (-.030, .079, 2.6, .026), (-.078, -.004, 4.1, .017))): valve(m, L * .74, L, L * .32, (15, 9) if near else (6, 4), (RIDER, RIDER), .0011, low=.47, skew=.12, seed=i, place=on(x, z, spin) @ T(0, .0066 if i == 1 else 0, 0))
    r = np.random.RandomState(14)
    for x, z in ((-.058, .050), (-.066, .044), (-.061, .037), (.018, .098), (.083, .034), (-.020, .030), (.034, .066)) if near else (): h = r.uniform(.0028, .0052); k = Mesh(); tube(k, CONE, [(0, 0, 0), (0, h * .5, 0), (0, h, 0)], [h * 1.05, h * .86, h * .46], 9, .02, .70, (False, False)); a = np.linspace(0, 2 * np.pi, 10); sheet(k, np.array([0, h * .46])[:, None, None] * np.stack([np.cos(a), 0 * a, np.sin(a)], -1)[None] + [0, h * .93, 0], at(CONE, np.full((2, 10), .99), np.full((2, 10), .35)), out=(0, -9, 0)); m.merge(k, on(x, z, r.rand() * 6))
    return ground(m)

def crab(near, field, wide, long_, legs, claw, tall=.30, points=0., stout=1.):
    """Rock crab or spider crab: a domed shield, two claws and four pairs of walking legs. Faces +z. points: 1 gives the spider crab its pear shape and spines."""
    m = Mesh(); n = 40 if near else 10; sd = 7 if near else 4; W, L = wide / 2, long_ / 2; teeth = lambda a: 1 + .030 * np.sin(a * 22) * (np.sin(a) > -.1) * (1 - points) + points * .05 * np.sin(a * 13)
    a = np.linspace(0, 2 * np.pi, n + 1); q = np.linspace(0, 1, 9 if near else 4) ** .7; e = teeth(a); x = W * e * np.sign(np.cos(a)) * np.abs(np.cos(a)) ** .85 * q[:, None] * (1 - points * .35 * np.maximum(0, np.sin(a))); z = L * e * np.sin(a) * q[:, None] * (1 + points * .22 * np.maximum(0, np.sin(a))); H = wide * tall * .55; base = wide * .16
    y = H * (1 - q[:, None] ** 2.6) * np.ones(n + 1) + .10 * H * f2(x / W * 2.2, z / L * 2.2, 2, 71) * (1 - q[:, None]); uv = at(field, x / W * .36 + .5, z / L * .36 + .62); sheet(m, np.stack([x, y + base, z], -1), uv, True, (0, -9, 0)); sheet(m, np.stack([x, base - H * .45 * (1 - q[:, None] ** 2) * np.ones(n + 1), z], -1)[::-1], at(field, x[::-1] / W * .10 + .5, z[::-1] / L * .04 + .07), True, (0, 9, 0))
    if points and near:
        g = np.random.RandomState(5)
        for _ in range(26): c = g.rand() * 6.28; k = g.rand() ** .6 * .86; o = np.array([W * math.cos(c) * k * (1 - .35 * max(0, math.sin(c)) * k), 0, L * math.sin(c) * k * (1 + .22 * max(0, math.sin(c)))]); o[1] = base + H * (1 - k ** 2.6) - .0008; tube(m, field, [o, o + [o[0] * .06, .0042, o[2] * .06]], [.0015, .0004], 5, .02, .08, (False, True))
    r = np.random.RandomState(9); w = wide * stout
    for s in (-1, 1):
        for k in range(4):
            f = .55 - .42 * k; o = np.array([s * W * .72, base * .9, L * f * .8]); d = np.array([s * math.cos(f * .9), 0, math.sin(f * .9)]) * legs * (1 - .06 * k) * r.uniform(.92, 1.08); knee = o + d * .52 + [0, wide * (.20 + .10 * points), 0]; toe = o + d; toe[1] = .001; shin = knee + (toe - knee) * .55 + [0, wide * .035, 0]
            tube(m, field, np.concatenate([curve(o, knee, n=3 if near else 2), curve(shin, toe, n=3 if near else 2)]), [w * .042 * (1 - .3 * points), w * .036 * (1 - .3 * points), w * .024, w * .006], sd, .02, .10)
        o = np.array([s * W * .60, base * .95, L * .72]); elbow = o + [s * claw * .55, wide * .05, claw * .35]; wrist = o + [s * claw * .30, wide * .01, claw * .95]; tip = o + [-s * claw * .12, -base * .45, claw * 1.42]; mid = (wrist + tip) / 2
        tube(m, field, curve(o, elbow, n=3), [w * .040, w * .055], sd, .02, .10); tube(m, field, curve(elbow, wrist, n=3), [w * .055, w * .062], sd, .02, .10); tube(m, field, curve(wrist, mid + [s * claw * .10, .002, 0], tip, n=6 if near else 4), [w * .060, w * .095, w * .085, w * .045, w * .008], sd + 2, .10, .20); tube(m, field, curve(mid + [-s * claw * .02, -.002, 0], tip + [-s * claw * .10, .004, -.002], n=4 if near else 3), [w * .045, w * .030, w * .006], sd, .10, .20)
        if near: tube(m, field, [[s * W * .20, base, L * .95], [s * W * .24, base * 1.22, L * 1.08]], [wide * .012, wide * .016], 6, .005, .015)
    return ground(m)

def pincer(near, field, L, w, flat=.60, gape=.10):
    """A crab's claw along +z: a stout palm, flat from side to side, a fixed finger below and one that opens above it, both with dark tips that meet."""
    k, r = Mesh(), Mesh(); sd = 10 if near else 5; n = 6 if near else 3; tube(k, field, curve((0, 0, 0), (0, .10 * w, L * .26), (0, 0, L * .56), n=n + 1), [w * .26, w * .45, w * .52, w * .48, w * .36], sd, .02, .20, along=(.05, .42))
    tube(k, field, curve((0, -w * .18, L * .46), (0, -w * .34, L * .76), (0, -w * .02, L), n=n), [w * .30, w * .21, w * .13, w * .03], sd, .02, .20, (False, True), (.40, 1)); tube(k, field, curve((0, w * .22, L * .46), (0, w * (.50 + gape), L * .74), (0, w * (.05 + gape), L * .985), n=n), [w * .27, w * .19, w * .11, w * .03], sd, .02, .20, (False, True), (.40, 1)); return r.merge(k, S(flat, 1, 1))

def aim(o, d, roll=0.):
    """Puts +z along d at the place o."""
    f = norm(np.asarray(d, float)); x = norm(np.cross([0, 1., 0], f)); M = np.eye(4); M[:3, 0], M[:3, 1], M[:3, 2], M[:3, 3] = x, np.cross(f, x), f, o; return M @ R('z', roll)

def rockcrab(near):
    """Atlantic rock crab: a broad fan of a shield with nine blunt teeth on either side of the eyes, stout claws folded in front, four pairs of short legs. Faces +z."""
    m = Mesh(); W = .104; half = np.array([(0, .285), (.04, .298), (.085, .305), (.20, .287), (.33, .218), (.44, .108), (.497, -.015), (.47, -.095), (.375, -.21), (.26, -.30), (.15, -.342), (0, -.352)]); o = np.concatenate([half, (half * [-1, 1])[-2:0:-1], half[:1]]); t = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(o, axis=0), axis=1))]); t /= t[-1]
    f = np.linspace(0, 1, 480, endpoint=False); P = np.stack([np.interp(f, t, o[:, k]) for k in (0, 1)], 1); g = np.exp(-(np.fft.fftfreq(480) * 480 / 26.) ** 2); P = np.real(np.fft.ifft(np.fft.fft(P, axis=0) * g[:, None], axis=0)); a, b = t[2], t[6]; e = np.minimum(f, 1 - f); k = np.clip((e - a) / (b - a), 0, 1); P = P * (1 + .050 * (np.abs(np.sin(k * 9 * np.pi)) ** .5 - .6) * (k > 0) * (k < 1))[:, None]
    n = 160 if near else 24; j = np.arange(n + 1) * 480 // n % 480; P = P[j]; q = np.linspace(0, 1, 11 if near else 4) ** .7; x, z = W * P[:, 0] * q[:, None], W * ((P[:, 1] + .02) * q[:, None] - .02); lump = sum(h * np.exp(-((np.abs(x) - W * cx) / (W * sx)) ** 2 - ((z - W * cz) / (W * sz)) ** 2) for cx, cz, sx, sz, h in ((0, .13, .10, .09, .010), (0, -.13, .09, .08, .012), (.24, .06, .13, .12, .012), (.17, -.10, .07, .08, .006))); lift = .010
    y = W * (.185 * np.clip(1 - q[:, None] ** 2.5, 0, 1) ** .72 + lump * np.clip(1.15 - q[:, None], 0, 1)) + lift; uv = at(CRAB, x / (W / 2) * .36 + .5, z / (W * .34) * .33 + .62); sheet(m, np.stack([x, y, z], -1), uv, True, (0, -9, 0)); sheet(m, np.stack([x, lift - W * .055 * np.clip(1 - q[:, None] ** 2, 0, 1) * np.ones(n + 1), z], -1)[::-1], at(CRAB, np.full(x.shape, .12), np.full(x.shape, .12)), True, (0, 9, 0))
    for s in (-1, 1):
        for i, (zz, turn_, l) in enumerate(((.13, .42, .40), (.02, .12, .44), (-.09, -.20, .42), (-.19, -.56, .36))):
            o = W * np.array([s * (.36 - .03 * i), .085, zz]); d = np.array([s * math.cos(turn_), 0, math.sin(turn_)]); knee = o + W * (d * l * .62 + [0, .085, 0]); toe = o + W * d * l * 1.22; toe[1] = .0006; mid = (knee + toe) / 2 + W * (d * .05 + [0, .035, 0]); sd = 7 if near else 4; tube(m, CRAB, curve(o, (o + knee) / 2 + [0, W * .03, 0], knee, n=4 if near else 2), [W * .040, W * .044, W * .032], sd, .02, .20, along=(0, .45)); tube(m, CRAB, curve(knee, mid, toe, n=5 if near else 3), [W * .033, W * .030, W * .020, W * .004], sd, .02, .20, along=(.42, 1))
        o = W * np.array([s * .25, .085, .20]); c = W * np.array([s * .41, .090, .33]); tube(m, CRAB, curve(o, (o + c) / 2 + [s * W * .05, .002, 0], c, n=4 if near else 2), [W * .050, W * .062, W * .066], 8 if near else 4, .02, .20, along=(0, .35)); tip = W * np.array([s * .085, .040, .435]); M = aim(c, tip - c, s * -14); m.merge(pincer(near, CRAB, W * .40, W * .175), M)
        if near: tube(m, CRAB, [W * np.array([s * .050, .10, .285]), W * np.array([s * .062, .135, .315])], [W * .013, W * .017], 6, .005, .015, along=(.9, 1))
    return ground(m)

def hermit(near):
    """A hermit crab in a moon snail's shell, legs and claws out in front."""
    m = Mesh(); s = Mesh(); whorl(s, .024, (52, 12) if near else (18, 6), mouth=False); m.merge(s, T(0, .010, -.012) @ R('x', 24) @ R('y', 200)); sd = 7 if near else 4
    for k, (x, l) in enumerate(((-1, 1.), (1, .92), (-.55, .9), (.55, .86))): o = np.array([x * .007, .012, .010]); toe = np.array([x * .036 * l, .0006, .026 + .016 * (k > 1)]); knee = (o + toe) / 2 + [x * .004, .016, 0]; tube(m, CRAB, curve(o, knee, toe, n=6 if near else 4), [.0036, .0032, .0026, .0008], sd, .02, .10)
    for k, big in ((1, 1.25), (-1, .85)): o = np.array([k * .005, .012, .012]); w = o + [k * .012, .002, .014]; tip = w + [-k * .004, -.007, .022 * big]; tube(m, CRAB, curve(o, w, n=3), [.0035, .0046 * big], sd, .02, .10, along=(0, .4)); m.merge(pincer(near, CRAB, .024 * big, .0135 * big, .72), aim(w, tip - w, k * -12))
    if near: [tube(m, CRAB, [[x * .003, .018, .016], [x * .005, .026, .021]], [.0010, .0014], 5, .005, .015) for x in (-1, 1)]
    return ground(m)

def purse(near):
    """The leathery egg case of a skate, with a horn at every corner."""
    m = Mesh(); nu, nv = (15, 13) if near else (6, 5); u = np.linspace(-1, 1, nu); v = np.linspace(-1, 1, nv); U, V_ = np.meshgrid(u, v); x = .0185 * U * (1 + .10 * V_ ** 4); z = .029 * V_ * (1 + .09 * U ** 4); d = np.clip(1 - U ** 2, 0, 1) ** .6 * np.clip(1 - V_ ** 4, 0, 1) ** .6; uv = at(PURSE, U * .30 + .5, V_ * .30 + .5)
    for k in (1, -1): sheet(m, np.stack([x, k * (.0068 * d + .0005) + .004, z], -1), uv, out=(0, -9 * k, 0))
    for sx in (-1, 1):
        for sz, l in ((-1, .036), (1, .018)): tube(m, PURSE, curve((sx * .0182, .004, sz * .029), (sx * .0235, .005, sz * (.030 + l * .6)), (sx * .0165, .004 + .005 * (sz > 0), sz * (.030 + l)), n=7 if near else 4), [.0027, .0020, .0012, .0004], 6 if near else 4, .02, .12, (False, True))
    return ground(m)

def lid(m, field, c, d, r, v):
    """Dark inside of an open tube."""
    d = norm(np.array(d, float)); x = norm(np.cross(d, [0, 0, 1.])); y = np.cross(x, d); a = np.linspace(0, 2 * np.pi, 9); P = np.array(c) + np.array([0, r * .9])[:, None, None] * (np.cos(a)[None, :, None] * x + np.sin(a)[None, :, None] * y); sheet(m, P, at(field, np.full(P.shape[:2], .995), np.full(P.shape[:2], v)), out=np.array(c) - d)

def anemone(near):
    """Burrowing anemone: a felt tube in the sand and two rings of long thin arms."""
    m = Mesh(); r = np.random.RandomState(21); tube(m, FLOWER, [(0, -.02, 0), (.001, .012, 0), (.002, .030, .001)], [.0085, .0080, .0092], 12 if near else 6, .80, .98, (False, False)); lid(m, FLOWER, (.002, .0285, .001), (0, 1, .02), .0092, .5)
    for ring, n, l, lift, w in ((0, 54 if near else 18, .052, .30, .0011), (1, 26 if near else 8, .022, 1.1, .0009)):
        for i in range(n):
            a = i * 2 * math.pi / n + r.normal(0, .05); L = l * r.uniform(.75, 1.12); o = np.array([.002 + .0062 * math.cos(a), .030, .001 + .0062 * math.sin(a)]); d = np.array([math.cos(a), 0, math.sin(a)]); up = lift * r.uniform(.7, 1.3); p = curve(o, o + d * L * .45 + [0, L * up * .75, 0], o + d * L + [r.normal(0, .003), L * (up * .5 - .42 * (ring == 0)), r.normal(0, .003)], n=7 if near else 4); p[:, 1] = np.maximum(p[:, 1], .0015)
            tube(m, FLOWER, p, [w * (1 if near else 2.2), w * (.9 if near else 2.), w * .25], 4 if near else 3, .03 + .7 * (i % 7) / 7, .10 + .7 * (i % 7) / 7, (False, False))
    return m

def tubeworm(near, seed=0):
    """Plumed worm: a parchment tube that sticks out like a chimney, shingled with bits of shell and weed."""
    m = Mesh(); r = np.random.RandomState(31 + seed); H = r.uniform(.050, .072); p = curve((0, -.015, 0), (.004, H * .8, .002), (.022, H, .010 - .02 * seed), n=9 if near else 5); tube(m, TUBE, p, [.0034, .0037, .0040, .0038], 9 if near else 5, .02, .55, (False, False)); lid(m, TUBE, p[-1] - (p[-1] - p[-2]) * .2, p[-1] - p[-2], .0040, .60)
    for i in range(46 if near else 11):
        k = r.uniform(.22, .98) * (len(p) - 1); j = min(int(k), len(p) - 2); c = p[j] + (p[j + 1] - p[j]) * (k - j); a = r.rand() * 6.28; z = r.uniform(.0040, .0092) * (1 if near else 1.7); M = T(*c) @ R('y', math.degrees(a)) @ T(0, 0, .0042) @ R('x', r.uniform(-35, 35)) @ R('z', r.uniform(-60, 60)); q = Mesh(); u = np.array([[-.5, -.5, 0], [.5, -.4, .06], [.55, .45, .02], [-.3, .5, .05]]) * [z, z * r.uniform(.6, 1.1), z]
        g = np.array([[u[0], u[1]], [u[3], u[2]]]); w = r.uniform(.02, .86); f = at(TUBE, np.array([[w, w + .10], [w, w + .10]]), np.array([[.68, .68], [.98, .98]])); sheet(q, g, f, out=(0, 0, -9)); sheet(q, g[:, ::-1], f[:, ::-1], out=(0, 0, 9)); m.merge(q, M)
    return m

def mat(near, k):
    """A clump of soft tubes glued together from sand and mud by small worms and shrimps. It stands up between the ripples like a piece of worn carpet and catches fluff."""
    m = Mesh(); r = np.random.RandomState(330 + k); R0, H = ((.058, .015), (.080, .020))[k]; edge = lambda a: 1 + .16 * np.sin(2 * a + k) + .10 * np.sin(3 * a + 2) + .07 * np.sin(7 * a + 1); nu, nv = (30, 7) if near else (9, 3); a = np.linspace(0, 2 * np.pi, nu + 1); q = np.linspace(0, 1, nv)[:, None]; x, z = R0 * edge(a) * q * np.cos(a), R0 * edge(a) * q * np.sin(a)
    top = lambda x, z, q: H * (1 - np.clip(q, 0, 1) ** 2.2) * (.70 + .75 * f2(np.asarray(x / .026 + 9 * k), np.asarray(z / .026), 3, 331)) - .003; sheet(m, np.stack([x, top(x, z, q), z], -1), at(PURSE, .5 + x / .20, .5 + z / .20), True, (0, -9, 0))
    for i in range(520 if near else 60):
        b = r.rand() * 6.28; d = math.sqrt(r.rand()) * 1.02; px, pz = R0 * edge(b) * d * math.cos(b), R0 * edge(b) * d * math.sin(b); l = r.uniform(.006, .015); lean = np.array([math.cos(b), 0, math.sin(b)]) * .55 * d ** 3 + r.normal(0, .62, 3) * [1, 0, 1]; y = float(top(np.array([px]), np.array([pz]), min(d, 1))[0]) - .001; w = r.uniform(.0007, .0013) * (1 if near else 3.2)
        tube(m, TUBE if i % 5 < 3 else TUFT, [(px, y, pz), (px + lean[0] * l, y + l * r.uniform(.35, .95), pz + lean[2] * l)], (w, w * .75), 3, .02, .60 if i % 5 < 3 else .22, (False, False))
    return m

def tuft(near, seed=0):
    """Hydroids: stiff little bushes on shell and steel, brown stems with pale tips."""
    m = Mesh(); r = np.random.RandomState(41 + seed); deep = 3 if near else 2
    def grow(o, d, l, w, k):
        e = o + d * l; mid = (o + e) / 2 + r.normal(0, l * .06, 3); tube(m, TUFT, curve(o, mid, e, n=4 if near else 3), [w, w * .6], 4 if near else 3, .02 + .24 * k, .22 + .24 * k, (False, False))
        if k < deep:
            for _ in range(deep): b = norm(d + r.normal(0, .55, 3) + [0, .15, 0]); grow(o + (e - o) * r.uniform(.35, .95), b, l * r.uniform(.45, .72), w * .62, k + 1)
    for _ in range(5 if near else 3): grow(np.array([r.normal(0, .006), -.004, r.normal(0, .006)]), norm(np.array([r.normal(0, .38), 1, r.normal(0, .38)])), r.uniform(.035, .06), .0011 if near else .0019, 0)
    return m

def scrap(k, near):
    """Plates that rusted off the cars, bent and half in the sand."""
    r = np.random.RandomState(81 + k); m = Mesh(); W, L = ((.55, .34), (.90, .28), (.38, .30))[k]; nu, nv = (26, 18) if near else (9, 7); u, v = np.meshgrid(np.linspace(-1, 1, nu), np.linspace(-1, 1, nv)); eat = 1 - .16 * np.abs(f2(u * 2.1 + k, v * 2.1, 3, 82 + k)); x, z = u * W / 2 * eat, v * L / 2 * (1 - .16 * np.abs(f2(v * 2 - k, u * 2.3, 3, 85 + k))); y = .05 * np.sin(u * 1.4 + k) + .03 * u * v + .012 * f2(u * 2.5, v * 2.5, 3, 88 + k); P = np.stack([x, y, z], -1); t = np.full(P.shape[:2], .006) * (1 + .5 * f2(u * 5, v * 5, 2, 90)); tmp = Mesh(); plate(tmp, P, t, np.stack([x, z], -1), np.stack([x, z], -1), (0, -1, 0))
    for v_, n_, uv, t_, w_, b_ in tmp.parts[MAT[0]]: m.add('ReefSteel', v_, t_, uv, n_)
    return centre(m)

def models():
    clams(); bowls(); both('RazorClam', lambda near: razor(near)); both('RazorBit', lambda near: razor(near, False)); both('MusselClump', mussels); both('SlipperStack', slippers); dollars(); snails(); both('SeaStar0', lambda near: star(near, 0, STAR)); both('SeaStar1', lambda near: star(near, 7, STAR2))
    both('RockCrab', rockcrab); both('SpiderCrab', lambda near: crab(near, SPIDER, .074, .078, .150, .060, .42, 1.)); both('HermitCrab', hermit); both('SkatePurse', purse); both('TubeAnemone', anemone); both('HorseshoeCrab', horseshoe, 'SeaLife2'); whelks()
    for k in range(2): both(f'TubeWorm{k}', lambda near: tubeworm(near, k)); both(f'Hydroid{k}', lambda near: tuft(near, k))
    for k in range(2): both(f'TubeMat{k}', lambda near: mat(near, k))
    for k in range(3): both(f'SteelScrap{k}', lambda near: scrap(k, near))

# ---------------------------------------------------------------- the picture that dresses them
def cells(u, v, k, seed, jitter=.8):
    """Scattered points, about k by k: distance to the nearest one in units of their spacing, and its random number."""
    r = np.random.RandomState(seed); m = int(k) + 3; j = r.rand(2, m, m).astype(F) * jitter + (1 - jitter) / 2; w = r.rand(m, m).astype(F); x, y = u * k + 1, v * k + 1; i0, j0 = np.floor(x).astype(np.int32), np.floor(y).astype(np.int32); best = np.full(u.shape, 9, F); who = np.zeros(u.shape, F)
    for a in (-1, 0, 1):
        for b in (-1, 0, 1): i, l = np.clip(i0 + a, 0, m - 1), np.clip(j0 + b, 0, m - 1); d = np.hypot(x - i - j[0][l, i], y - l - j[1][l, i]); on = d < best; best = np.where(on, d, best); who = np.where(on, w[l, i], who)
    return best, who

def C(*c): return np.array(c, F)
def mix(a, b, t): return a + (b - a) * np.clip(t, 0, 1)[..., None]

# Each painter gets places u, v (0 to 1) and returns colour (linear), height in metres, smoothness, and how large the field is on the real thing (metres along u and v).
def p_clam(u, v, tone, seed):
    """Outside of a surf clam. v runs from the beak to the rim, so a growth line is a line of equal v."""
    age = v + .010 * f2(u * 5, v * 6, 3, seed) ; fine = f2(age * 120, u * 2.5, 3, seed + 1); band = f2(age * 13, u * 1.2, 3, seed + 2); cloud = f2(u * 6, v * 6, 5, seed + 3); year = np.zeros_like(u); r = np.random.RandomState(seed)
    for k in (.24, .41, .55, .67, .77, .86, .94): year = np.maximum(year, np.exp(-((age - k - r.normal(0, .012)) / .006) ** 2))
    worn = smooth(.05, .55, cloud + .9 * smooth(.45, .05, v)); pit, _ = cells(u, v * .8, 46, seed + 4); pit = smooth(.20, .10, pit) * smooth(.05, .35, f2(u * 7 + 3, v * 7, 2, seed + 5))
    if tone == CLAM: c = mix(mix(C(.345, .305, .230), C(.450, .418, .342), .5 + .8 * band), C(.530, .508, .448), worn * .85); c = mix(c, C(.270, .185, .080), smooth(.80, .97, v + .10 * cloud) * smooth(-.35, .25, f2(u * 14, v * 5, 4, seed + 6)) * .85); c = mix(c, C(.36, .30, .21), year * .55)
    elif tone == RUST: c = mix(mix(C(.255, .180, .098), C(.350, .268, .165), .5 + .9 * band), C(.415, .378, .308), worn * .75); c = mix(c, C(.165, .092, .042), smooth(.10, .55, f2(u * 4 + 9, v * 5, 4, seed + 6)) * .7); c = mix(c, C(.13, .085, .05), year * .6)
    else: c = mix(mix(C(.062, .062, .066), C(.125, .122, .118), .5 + .9 * band), C(.270, .258, .232), worn * .6); c = mix(c, C(.040, .040, .044), year * .5)
    gc, gh = grit(u, v, 210, seed + 13); dust = smooth(-.38, .26, f2(u * 4 + 3, v * 4, 5, seed + 12) + .10 * fine) * (.88 if tone != DARK else .55); c = mix(c, C(.176, .154, .104), dust * .72); moss = smooth(-.05, .30, f2(u * 7 + 1, v * 7 + 5, 5, seed + 15)); c = mix(c, C(.098, .088, .050), moss * .45); grains = dust * smooth(-.05, .22, f2(u * 15, v * 15, 4, seed + 14)); c = mix(c, gc * .92, grains * .9)      # a film of silt, and sand that sticks in it
    c = c * (1 + .13 * fine + .08 * f2(u * 90, v * 90, 2, seed + 7))[..., None] * (1 - .62 * pit)[..., None]; h = .00024 * gh * grains + .00016 * fine + .00030 * band - .00042 * year - .0007 * pit + .00010 * f2(u * 60, v * 60, 3, seed + 8)
    if tone != DARK:   # barnacles, and the white tubes worms glue on
        d, w = cells(u, v, 15, seed + 9); on = (w > .84) & (v > .12); cone = np.where(on, smooth(.26, .10, d) - .8 * smooth(.09, .04, d), 0); c = mix(c, C(.66, .64, .58) * (1 - .5 * smooth(.09, .04, d))[..., None], (cone != 0) * .9); h = h + .0016 * cone; q = np.abs(f2(u * 5 + 2, v * 5, 2, seed + 10) - .02) * 10; tube_ = smooth(.075, .03, q * .5) * smooth(.12, .3, f2(u * 4, v * 4 + 7, 2, seed + 11)); c = mix(c, C(.68, .66, .60), tube_ * .85); h = h + .0009 * tube_
    return c, h, .30 + .12 * worn - .10 * pit, (.26, .096)

def p_inside(u, v):
    fine = f2(v * 60, u * 2, 3, 201); pal = .82 + .015 * np.sin(u * 9) - .10 * np.exp(-((u - .72) / .09) ** 2); outer = smooth(pal - .008, pal + .008, v); c = mix(C(.600, .580, .515), C(.585, .550, .465), outer); scar = sum(smooth(1.05, .92, np.hypot((u - a) / .055, (v - .56) / .085)) for a in (.18, .82)); c = mix(c, C(.60, .57, .50), scar * .7); c = mix(c, C(.42, .33, .20), smooth(.05, .6, f2(u * 4, v * 4, 4, 202)) * .60); c = mix(c, C(.205, .186, .142), smooth(.05, .55, f2(u * 6 + 5, v * 6, 5, 205)) * .55); c = mix(c, C(.235, .215, .165), smooth(.95, .70, v + .16 * f2(u * 9, v * 5, 4, 206)) * .52)      # silt clings deeper in
    c = mix(c, C(.34, .30, .24), smooth(.10, .02, v) * .7) * (1 + .05 * fine + .05 * f2(u * 60, v * 60, 3, 203))[..., None]; return c, .00005 * fine - .00035 * smooth(pal - .01, pal, v) * smooth(pal + .02, pal, v) - .00025 * scar + .00003 * f2(u * 80, v * 80, 2, 204), .56 - .18 * outer - .10 * scar, (.26, .096)

def round_(u, v): x, y = (u - .5) / .48, (v - .5) / .48; return x, y, np.hypot(x, y), np.arctan2(y, x)

def p_dollar(u, v, live=None):
    """Sand dollar from above: five petals, each a double row of pores, on a disc of small plates. live: which of the four living ones, felted with short spines and dusted with sand on the side they burrow with."""
    x, y, r, a = round_(u, v); k = np.round((a - np.pi / 2) / (2 * np.pi / 5)); b = a - np.pi / 2 - k * 2 * np.pi / 5; along, off = r * np.cos(b), np.abs(r * np.sin(b)); s = np.clip((along - .07) / .60, 0, 1); half = .092 * np.maximum(0, np.sin(np.pi * s ** .85)) ** .8 * (1 - .15 * s); line = np.exp(-((off - half) / .013) ** 2) * (along > .06) * (along < .665); inside = smooth(half, half - .02, off) * (along > .06) * (along < .665); row = .5 + .5 * np.sin(along * 210)
    seam = np.maximum(np.exp(-(off / .006) ** 2) * (along > .67), np.exp(-(np.abs(np.sin((r * 11 + .35 * np.sign(np.sin(b * 25))) * np.pi)) / .10) ** 2) * (r > .3) * .6); spines, w = cells(u, v, 150, 210); spine = smooth(.42, .12, spines); cloud = f2(u * 5, v * 5, 5, 211)
    if live is not None:
        lit, dim, off, spin = ((C(.140, .064, .049), C(.092, .046, .050), .62, .2), (C(.150, .084, .049), C(.100, .054, .040), .30, -.3), (C(.112, .054, .060), C(.072, .038, .048), .80, .5), (C(.165, .077, .051), C(.110, .052, .044), .04, -.1))[live]
        felt = f2(a * 26 / 6.2832 * 3, r * 9, 3, 215 + live); c = mix(lit, dim, .5 + .9 * f2(u * 5, v * 5, 5, 211 + live)); c = c * (1 + .16 * felt)[..., None]; c = mix(c, lit * 1.9 + .03, .60 * spine * w + .45 * smooth(.80, 1., r)); c = mix(c, lit * 1.55 + .02, .38 * inside); c = mix(c, dim * .34, .85 * line * (.45 + .55 * row)); c = c * (1 + .10 * f2(u * 120, v * 120, 2, 212))[..., None]
        gc, gh = grit(u, v, 120, 216 + live); d, w2 = cells(u, v, 95, 217 + live); lean = x * math.sin(spin) + y * math.cos(spin) - off; cover = np.maximum(smooth(-.10, .20, lean + .42 * f2(u * 6, v * 6, 4, 218 + live)), smooth(.42, .30, d) * (w2 > .90 - .22 * smooth(-.8, .2, lean))); cover = cover * smooth(-.1, .25, cover + .5 * f2(u * 60, v * 60, 2, 219)); c = mix(c, gc * .9, cover)
        return c, .00030 * spine * (1 - cover) - .00030 * line + .0005 * gh * cover + .0006 * cover, .26 + .06 * spine * (1 - cover), (.077, .077)
    c = mix(C(.490, .465, .395), C(.385, .355, .280), .5 + 1.1 * cloud); c = mix(c, C(.270, .245, .165), smooth(.2, .7, f2(u * 3 + 4, v * 3, 4, 213)) * .5); c = mix(c, C(.300, .270, .210), .75 * line * (.35 + .65 * row) + .35 * seam); c = c * (1 + .06 * f2(u * 140, v * 140, 2, 214) - .10 * spine * (w > .5))[..., None]; return c, -.00030 * line * (.3 + .7 * row) - .00012 * seam + .00006 * spine, np.full(u.shape, .24, F), (.077, .077)

def p_snail(u, v):
    """Moon snail shell. u runs along the spiral from the tip to the mouth, v round the tube; the last strip is the inside of the mouth."""
    grow = f2(u * 260 + 2.5 * np.sin(v * 5), v * 2, 3, 220); slow = f2(u * 26, v * 2.5, 4, 221); cloud = f2(u * 9, v * 6, 5, 222); c = mix(C(.330, .275, .195), C(.430, .375, .290), .5 + .9 * slow); c = mix(c, C(.250, .160, .085), smooth(-.05, .55, cloud) * .55); c = mix(c, C(.420, .410, .390), smooth(.55, .10, u) * .75); c = mix(c, C(.60, .57, .50), smooth(.25, .6, f2(u * 14, v * 9, 4, 223)) * .5); c = c * (1 + .12 * grow)[..., None]; h = .00010 * grow + .00018 * slow; s = .42 + .10 * cloud
    m = v > .865; c = np.where(m[..., None], mix(C(.260, .150, .085), C(.42, .32, .22), .5 + .9 * f2(u * 5, v * 20, 3, 224)) * (1 - .55 * smooth(.99, .90, v))[..., None], c); return c, np.where(m, 0, h), np.where(m, .55, s), (.36, .11)

def grit(u, v, k, seed):
    """Colour and height of glued sand grains, k across."""
    d, w = cells(u, v, k, seed, .9); pal = np.array([c[1:] for c in seasand.QUARTZ], F); e = np.cumsum([c[0] for c in seasand.QUARTZ]); return pal[np.minimum(np.searchsorted(e / e[-1], w), len(pal) - 1)] * (.75 + .25 * smooth(.7, .2, d))[..., None], smooth(.7, .1, d)

def p_collar(u, v):
    """Below: the sand collar, u along the ribbon. Above: the living foot of the snail, u round it and v from the middle to its edge."""
    c, g = grit(u, v, 260, 230); c = mix(c, C(.222, .203, .160), .55) * (1 + .10 * f2(u * 7, v * 9, 4, 231) - .16 * smooth(.50, .62, v))[..., None]; h = .00022 * g + .0005 * f2(u * 9, v * 3, 3, 232); s = np.full(u.shape, .34, F); q = np.clip((v - .66) / .34, 0, 1); f = v > .645
    ray = f2(u * 60, q * 2.5, 3, 233); d, w = cells(u, v, 90, 234); k = mix(C(.395, .330, .240), C(.300, .235, .165), .5 + .9 * f2(u * 8, q * 4, 4, 235)); k = mix(k, C(.130, .085, .055), smooth(.34, .16, d) * (w > .45) * .5); k = mix(k, C(.520, .465, .370), smooth(.80, 1, q) * .6) * (1 + .10 * ray)[..., None]; return np.where(f[..., None], k, c), np.where(f, .00035 * ray, h), np.where(f, .68, s), (.40, .12)

def p_star(u, v, tone):
    """Common sea star from above: rough skin set with pale blunt spines, thickest along the middle of each arm, and a bright sieve plate off centre."""
    x, y, r, a = round_(u, v); k = np.round(a / (2 * np.pi / 5)); b = a - k * 2 * np.pi / 5; off = np.abs(r * np.sin(b)); d, w = cells(u, v, 66, 240 + tone); spine = smooth(.36, .16, d) * (w > .34); d2, w2 = cells(u, v, 120, 250 + tone); small = smooth(.40, .15, d2) * (w2 > .5); ridge = np.exp(-(off / .030) ** 2) * (r > .12); cloud = f2(u * 6, v * 6, 5, 241 + tone); sieve = smooth(.050, .040, np.hypot(x - .11 * math.cos(.63), y - .11 * math.sin(.63)))
    skin, lit, pale = (C(.300, .130, .042), C(.400, .215, .085), C(.600, .475, .310)) if tone == STAR else (C(.125, .058, .066), C(.200, .105, .100), C(.500, .400, .330)); c = mix(skin, lit, .5 + 1.0 * cloud); c = mix(c, pale, .80 * spine + .35 * small + .22 * ridge); c = mix(c, C(.62, .30, .10), sieve * .9); return c * (1 + .08 * f2(u * 130, v * 130, 2, 242))[..., None], .0011 * spine + .0004 * small + .0006 * ridge + .0006 * sieve, .30 + .08 * spine, (.163, .163)

def limb(u, v, base, tip, joint, seed):
    """Legs and claws, u from the body to the tip."""
    c = mix(base, tip, smooth(.55, 1, u)); c = mix(c, joint, .6 * np.exp(-((u - .5) / .03) ** 2)); d, w = cells(u, v, 120, seed); return mix(c, base * .45, smooth(.4, .2, d) * (w > .55) * .6) * (1 + .12 * f2(u * 20, v * 40, 3, seed + 1))[..., None], .0002 * f2(u * 60, v * 60, 3, seed + 2)

def p_crab(u, v):
    """Rock crab: yellowish shield thickly sprinkled with small purple-brown spots. The strip below is for legs and claws."""
    x, y = (u - .5) / .36, (v - .62) / .36; d, w = cells(u, v, 118, 260); spot = smooth(.56, .24, d) * (w > .14); cloud = f2(u * 5, v * 5, 5, 261); groove = np.exp(-(np.abs(np.abs(x) - .30 - .10 * np.sin(y * 4)) / .035) ** 2) * (np.abs(y) < .6) + np.exp(-((y - .25 - .15 * np.abs(x)) / .035) ** 2) * (np.abs(x) < .6) * .7; c = mix(C(.330, .205, .100), C(.240, .115, .058), .5 + 1.1 * cloud); c = mix(c, C(.125, .040, .030), spot * .80); c = mix(c, C(.170, .080, .050), groove * .5); c = c * (1 + .08 * f2(u * 120, v * 120, 2, 262))[..., None]; h = .00022 * f2(u * 90, v * 90, 3, 263) - .0009 * groove + .0006 * cloud
    lc, lh = limb(u, v, C(.275, .140, .068), C(.030, .021, .019), C(.38, .27, .16), 265); l = v < .225; return np.where(l[..., None], lc, c), np.where(l, lh, h), np.full(u.shape, .46, F), (.136, .089)

def p_spider(u, v):
    """Spider crab: dull brown and furry, with silt and bits of growth caught in the hairs."""
    d, w = cells(u, v, 24, 270); knob = smooth(.30, .10, d) * (w > .5); fur = f2(u * 150, v * 50, 3, 271); cloud = f2(u * 6, v * 6, 5, 272); c = mix(C(.150, .115, .068), C(.215, .170, .105), .5 + cloud); c = mix(c, C(.085, .090, .045), smooth(.12, .5, f2(u * 9, v * 9, 4, 273)) * .7); c = mix(c, C(.34, .27, .17), knob * .7) * (1 + .22 * fur)[..., None]; h = .0011 * knob + .00035 * fur + .0005 * cloud; lc, lh = limb(u, v, C(.200, .150, .090), C(.290, .215, .130), C(.32, .25, .16), 275); l = v < .225; return np.where(l[..., None], lc * (1 + .15 * fur)[..., None], c), np.where(l, lh + .0002 * fur, h), np.full(u.shape, .22, F), (.103, .108)

def p_purse(u, v): fibre = f2(u * 90, v * 5, 3, 280); cloud = f2(u * 4, v * 4, 4, 281); c = mix(C(.048, .036, .020), C(.105, .072, .034), .5 + .9 * cloud); c = mix(c, C(.17, .15, .11), smooth(.2, .6, f2(u * 7, v * 7, 4, 282)) * .45); return c * (1 + .20 * fibre)[..., None], .00016 * fibre + .0002 * cloud, .50 - .16 * smooth(.2, .6, f2(u * 7, v * 7, 4, 282)), (.062, .097)
def p_mussel(u, v): fine = f2(v * 70, u * 2, 3, 290); cloud = f2(u * 5, v * 5, 4, 291); c = mix(C(.018, .021, .038), C(.034, .036, .056), .5 + cloud); c = mix(c, C(.245, .215, .300), smooth(.26, .05, v + .08 * cloud) * .85); c = mix(c, C(.075, .046, .022), smooth(.72, 1, v + .10 * cloud) * .6); return c * (1 + .18 * fine)[..., None], .00012 * fine, .56 - .10 * smooth(.26, .05, v), (.12, .06)
def p_slipper(u, v): fine = f2(v * 60, u * 2, 3, 300); ray = f2(u * 34, v * 3, 3, 301); c = mix(C(.440, .345, .240), C(.540, .470, .370), .5 + f2(u * 4, v * 4, 4, 302)); c = mix(c, C(.230, .095, .045), smooth(.02, .30, ray) * smooth(-.4, .3, f2(u * 5, v * 16, 3, 303)) * .75); return c * (1 + .12 * fine)[..., None], .00016 * fine + .0001 * ray, np.full(u.shape, .40, F), (.075, .036)

def p_beds(u, v):
    """Four living sand dollars, two by two."""
    m = len(u) // 2; q = (np.arange(m, dtype=F) + .5) / m; q = np.clip((q - EDGE) / (1 - 2 * EDGE), 0, 1); a, b = np.meshgrid(q, q); got = [p_dollar(a, b, k) for k in range(4)]; return tuple(np.concatenate([np.concatenate([got[0][i], got[1][i]], 1), np.concatenate([got[2][i], got[3][i]], 1)]) for i in range(3)) + ((.156, .156),)

def p_horse(u, v):
    """Horseshoe crab from above: olive brown, worn pale along the ridges, with black scars, scratches and sand in every furrow."""
    X, Z = (u - .5) * .255, (v - .5) * .255 + .006; ys, rs, eye = shield(X, Z); ya, ra, ea = hinged(X, Z); seam = behind(X); on = Z > seam; rel = np.where(on, rs, ra); rim = np.where(on, smooth(.022, .002, ys), smooth(.80, 1, ea)); cloud = f2(u * 5, v * 5, 5, 401); fine = f2(u * 30, v * 30, 4, 402); skin = f2(u * 170, v * 170, 3, 403)
    c = mix(C(.050, .038, .019), C(.136, .100, .046), .5 + .95 * cloud); c = mix(c, C(.066, .068, .036), smooth(.05, .45, f2(u * 3 + 7, v * 3, 4, 404)) * .55); c = mix(c, C(.232, .176, .090), np.clip(rel / .0032, 0, 1) * (.45 + .5 * smooth(-.3, .3, fine))); c = mix(c, C(.225, .140, .052), rim * .45)
    scar = smooth(.20, .27, f2(u * 9, v * 9, 5, 405)) * smooth(-.05, .22, f2(u * 2.5, v * 2.5, 2, 406)); c = mix(c, C(.017, .014, .011), scar * .85); d, w = cells(u, v, 150, 407); pit = smooth(.26, .10, d) * (w > .62); c = c * (1 - .5 * pit)[..., None]; r = np.random.RandomState(408); cut = np.zeros_like(u)
    for _ in range(46):
        x0, z0 = r.uniform(-.10, .10), r.uniform(-.10, .11); a = r.normal(1.57, .7); l = r.uniform(.006, .032); dx, dz = X - x0, Z - z0; s = dx * math.cos(a) + dz * math.sin(a); o = dz * math.cos(a) - dx * math.sin(a) - r.normal(0, 3) * s * s; cut = np.maximum(cut, np.exp(-(o / .00022) ** 2) * (np.abs(s) < l) * r.uniform(.3, 1))
    c = mix(c, C(.30, .24, .14), cut * .6); joint = np.exp(-((Z - seam) / .0018) ** 2) * (np.abs(X) < .075); c = c * (1 - .65 * joint)[..., None]; low = np.clip(-rel / .0026, 0, 1); gc, gh = grit(u, v, 330, 409); dust = smooth(.38, .66, .62 * low + .55 * joint + .75 * smooth(.02, .50, f2(u * 7 + 2, v * 7, 5, 410)) + .16 * fine) * (1 - rim * .6); c = mix(c, gc * .95, dust * .88)
    c = mix(c, C(.013, .013, .015), smooth(.42, .70, eye)); return c * (1 + .09 * skin + .10 * fine)[..., None], .00007 * skin + .00018 * fine - .00030 * pit - .00016 * cut - .00025 * scar + .00045 * gh * dust, np.clip(.46 + .10 * cloud - .22 * dust - .10 * scar + .2 * smooth(.42, .7, eye), .15, .8), (.255, .255)

def p_parts(u, v):
    """Four strips: tail, spine or leg, slipper shell, and barnacle with the red mouth of a whelk beside it."""
    k = np.minimum(np.floor(v * 4), 3); w = np.clip((v * 4 - k - .03) / .94, 0, 1); cloud = f2(u * 9, w * 3, 4, 421); fine = f2(u * 40, w * 60, 3, 422); tail = mix(C(.120, .088, .042), C(.052, .040, .022), smooth(.05, .8, u + .3 * cloud)) * (1 + .20 * fine)[..., None]; tail = mix(tail, C(.215, .165, .090), np.exp(-((w - .25) / .06) ** 2) * .6); leg = mix(C(.110, .078, .038), C(.040, .030, .018), .5 + .8 * cloud) * (1 + .15 * fine)[..., None]
    ray = f2(u * 30, w * 3, 3, 423); ring = f2(w * 60, u * 2, 3, 424); slip = mix(C(.400, .320, .225), C(.520, .455, .360), .5 + cloud); slip = mix(slip, C(.215, .095, .050), smooth(.02, .30, ray) * smooth(-.4, .3, f2(u * 5, w * 12, 3, 425)) * .7) * (1 + .13 * ring)[..., None]; slip = mix(slip, C(.095, .090, .050), smooth(.10, .5, f2(u * 6 + 3, w * 5, 4, 426)) * .6)
    plate = np.abs(np.sin(w / .70 * np.pi * 3)); cone = mix(C(.360, .340, .290), C(.640, .620, .560), smooth(.0, .5, plate) * (.7 + .3 * u)) * (1 + .12 * f2(u * 12, w * 160, 2, 427))[..., None]; cone = np.where((u > .97)[..., None], C(.030, .026, .022), cone); lip = mix(mix(C(.120, .026, .010), C(.420, .135, .045), smooth(0, .55, u)), C(.520, .400, .280), smooth(.80, 1, u)) * (1 + .10 * fine)[..., None]; cone = np.where((w > .75)[..., None], lip, cone)
    out, h, s = np.zeros(u.shape + (3,), F), np.zeros(u.shape, F), np.zeros(u.shape, F)
    for i, (col, hh, ss) in enumerate(((tail, .00012 * fine, .44), (leg, .00008 * fine, .42), (slip, .00014 * ring + .00008 * ray, .38), (cone, np.where(w < .72, .0003 * smooth(0, .3, plate), 0), .32))): on = k == i; out = np.where(on[..., None], col, out); h = np.where(on, hh, h); s = np.where(on, ss, s)
    return out, h, s, (.21, .14)

def p_whelk(u, v):
    """Outside of a knobbed whelk, u along the spiral and v round the tube: grey ivory, streaked with violet brown along the growth lines, bored, bleached and filmed with weed."""
    grow = f2(u * 420 + 3 * np.sin(v * 5), v * 2.5, 3, 440); slow = f2(u * 40, v * 1.6, 4, 441); cloud = f2(u * 12, v * 4, 5, 442); c = mix(C(.365, .320, .250), C(.540, .500, .420), .5 + .9 * cloud); flame = smooth(-.04, .26, f2(u * 64 + 1.0 * np.sin(v * 6), v * 1.3, 4, 443)) * smooth(-.45, .15, f2(u * 9, v * 3, 3, 444)); c = mix(c, C(.170, .098, .080), flame * .66)
    film = smooth(-.06, .34, f2(u * 30 + 5, v * 5, 5, 445)); c = mix(c, C(.130, .122, .066), film * .62); chalk = smooth(.16, .45, f2(u * 60, v * 8, 4, 446)); c = mix(c, C(.600, .580, .520), chalk * .5); d, w = cells(u, v * .25, 420, 447); hole = smooth(.30, .14, d) * (w > .90) * smooth(-.1, .3, f2(u * 9, v * 3, 3, 448)); c = c * (1 + .13 * grow + .06 * slow)[..., None] * (1 - .6 * hole)[..., None]
    return c, .00013 * grow + .00022 * slow - .0006 * hole + .00012 * chalk, .30 + .08 * cloud - .06 * film, (.60, .15)

def p_strips(u, v):
    """Four strips: razor clam, anemone, hydroid, worm tube."""
    k = np.minimum(np.floor(v * 4), 3); w = np.clip((v * 4 - k - .03) / .94, 0, 1); out = np.zeros(u.shape + (3,), F); h = np.zeros(u.shape, F); s = np.full(u.shape, .3, F); fine = f2((u + .35 * w) * 130, w * 3, 3, 310); cloud = f2(u * 9, w * 4, 4, 311)
    a = mix(C(.200, .165, .062), C(.120, .085, .034), .5 + cloud); a = mix(a, C(.560, .530, .450), smooth(-.04, .04, (w - .15) - u * .75) * .8); a = mix(a, C(.58, .56, .50), smooth(.15, .5, f2(u * 14, w * 6, 4, 312)) * .7) * (1 + .13 * fine)[..., None]
    t = np.floor(w / .1) % 3; b = mix(C(.150, .080, .070), C(.360, .255, .215), u ** 1.3 + .12 * t - .1) * (1 + .15 * np.sin(u * 60))[..., None]; b = np.where((w > .76)[..., None], C(.120, .102, .076) * (1 + .4 * f2(u * 30, w * 30, 4, 313))[..., None], b); b = np.where((u > .985)[..., None], C(.035, .02, .018), b)
    q = np.floor(np.clip(w / .24, 0, 3.99)); c = mix(C(.150, .090, .045), C(.560, .400, .320), (q / 3) * .55 + .45 * u * (q / 3) + .10 * cloud) * (1 + .2 * np.sin(u * 90) * (q < 2))[..., None]
    e = C(.215, .180, .125) * (1 + .30 * f2(u * 40, w * 16, 4, 314))[..., None]; f = np.floor(u / .12); pal = np.array([p[1:] for p in seasand.SHELL], F); e = np.where((w > .64)[..., None], pal[f.astype(int) % len(pal)] * (1 + .25 * f2(u * 60, w * 20, 3, 315))[..., None], e); e = np.where(((u > .985) & (w < .64))[..., None], C(.02, .017, .014), e)
    for i, (col, hh, ss) in enumerate(((a, .00012 * fine, .52), (b, 0 * u, .42), (c, 0 * u, .30), (e, .0005 * f2(u * 40, w * 16, 4, 314), .26))): on = k == i; out = np.where(on[..., None], col, out); h = np.where(on, hh, h); s = np.where(on, ss, s)
    return out, h, s, (.135, .10)

def paint(n=4096, out=None):
    """Both pictures. The gutter round each field repeats its edge, so that colours don't bleed into each other from afar."""
    picture('SeaLife', n, FIELDS, [lambda u, v: p_clam(u, v, CLAM, 101), lambda u, v: p_clam(u, v, RUST, 131), lambda u, v: p_clam(u, v, DARK, 161), p_inside, p_dollar, p_dollar, p_snail, p_collar, lambda u, v: p_star(u, v, STAR), lambda u, v: p_star(u, v, STAR2), p_crab, p_spider, p_purse, p_mussel, p_slipper, p_strips], out)
    picture('SeaLife2', n, 2, [p_horse, p_beds, p_parts, p_whelk], out)

def picture(name, n, across, jobs, out=None):
    m = n // across; g = (np.arange(m, dtype=F) + .5) / m; g = np.clip((g - EDGE) / (1 - 2 * EDGE), 0, 1); u, v = np.meshgrid(g, g); A, N, M = np.zeros((n, n, 3), np.uint8), np.zeros((n, n, 3), np.uint8), np.zeros((n, n, 4), np.uint8); u8 = lambda a: (np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)
    def one(k):
        c, h, s, (sx, sy) = jobs[k](u, v); px = sy / m; ao = np.ones_like(h)
        for r, w in ((2, .9), (7, .9)): ao = ao / (1 + w * np.maximum(0, seasand.blur(h, r * n / 4096) - h) / F(r * 4096 / n * px))
        gy, gx = np.gradient(h); gx, gy = gx * F(m / sx), gy * F(m / sy); l = 1 / np.sqrt(gx * gx + gy * gy + 1); y, x = slice(k // across * m, (k // across + 1) * m), slice(k % across * m, (k % across + 1) * m); A[y, x] = seasand.srgb(c * (.72 + .28 * ao)[..., None]); N[y, x] = np.stack([u8(.5 - .5 * gx * l), u8(.5 - .5 * gy * l), u8(.5 + .5 * l)], -1); M[y, x] = np.stack([np.zeros((m, m), np.uint8), u8(ao), np.full((m, m), 255, np.uint8), u8(np.broadcast_to(s, h.shape))], -1)
    with ThreadPoolExecutor(seasand.CORES) as p: list(p.map(one, range(len(jobs))))
    out = out or os.path.join(lvlib.OUT, 'seabed'); os.makedirs(out, exist_ok=True)
    for what, a in (('Albedo', A), ('Normal', N), ('MaskMap', M)): seasand.png(os.path.join(out, f'T_{name}_{what}.png'), a)
    print(f'  {name}: {n} texels for {across * across} fields', flush=True)

# ---------------------------------------------------------------- where it all lies
def turn(axis, deg): a = np.radians(deg) / 2; q = np.zeros((len(a), 4)); q[:, 'xyz'.index(axis)] = np.sin(a); q[:, 3] = np.cos(a); return q
def after(p, q):
    """Rotation q first, then p (Unity's p * q)."""
    x1, y1, z1, w1 = p.T; x2, y2, z2, w2 = q.T; return np.stack([w1 * x2 + x1 * w2 + y1 * z2 - z1 * y2, w1 * y2 - x1 * z2 + y1 * w2 + z1 * x2, w1 * z2 + x1 * y2 - y1 * x2 + z1 * w2, w1 * w2 - x1 * x2 - y1 * y2 - z1 * z2], 1)

def litter(seed=77):
    """
    Everything lying on or living in the detailed square: name, place, rotation, scale. How many of each per square metre comes from the towed cameras and grabs off this coast
    (docs/SEAFLOOR.md): egg cases .064, collars .006, hermit crabs .006, moon snails .005, sea stars .002; sand dollars in beds; burrowing anemones where it is silty. By the wrecks lies what falls off them.
    """
    import terrain, seabed
    r = np.random.RandomState(seed); half = seabed.NEAR / 2 - 3; step = .5; c = np.arange(-half + step / 2, half, step, dtype=F)
    def field(x, z): g = seabed.ground(x, z); w = seabed.weights(g); return w, g.moat, g.under, g.trough, g.still
    w, moat, under, trough, still = seabed.over(field, c, c, 64); x, z = np.meshgrid(c, c); sand, coarse, shell, silt = np.moveaxis(w, -1, 0); steel = np.full(x.shape, 99., F)
    for k in seabed.REEF: steel = np.minimum(steel, seabed.outline(x, z, k)[2])
    open_ = steel > .25; near = np.exp(-np.maximum(0, steel) / 2.2) * open_; patch = f2(x / 9, z / 9, 3, 501); dollars_ = smooth(.24, .40, f2(x / 17, z / 13, 3, 502) + .10 * f2(x / 2, z / 2, 2, 503)) * sand * (1 - moat); tubes = smooth(.10, .40, f2(x / 12, z / 12, 3, 504)); L = []
    def strew(name, rate, size, tilt=8, sink=(.10, .40), flip=0., sizes=(.7, 1.3), up=None, dip=0., r=r):
        """rate: pieces per square metre, a map. size: height of the model, which decides how deep it sits. flip: share that lies on its back. dip: degrees its front points down."""
        kinds = [name] if isinstance(name, str) else name; n = r.poisson(np.clip(rate, 0, 60) * open_ * step * step); j, i = np.nonzero(n); k = np.repeat(np.arange(len(j)), n[j, i]); X = c[i[k]] + (r.rand(len(k)) - .5) * step; Z = c[j[k]] + (r.rand(len(k)) - .5) * step
        q = np.clip(r.lognormal(0, .18, len(k)), *sizes); L.append((np.array(kinds)[r.randint(len(kinds), size=len(k))], X.astype(F), Z.astype(F), q, size, r.normal(0, tilt, (len(k), 2)) + [dip, 0], r.uniform(*sink, len(k)), r.rand(len(k)) < flip, up))
    # shells: whole and broken surf clams above all, thickest in the shell beds and in the hollows by the wrecks
    beds = .10 * sand + .9 * coarse + 5.5 * shell + .06 * silt + 2.4 * near; lay = lambda a: a * (.35 + 1.3 * smooth(-.4, .5, patch))
    strew(['SeaClam0', 'SeaClam2', 'SeaClam0', 'SeaClam2', 'SeaClam1', 'SeaClam3'], lay(beds * .30), .030, 9, (.22, .74), .36); strew([f'SeaShard{k}' for k in range(6)], lay(beds * .95), .026, 14, (.18, .64), .30, (.45, 1.15)); strew(['RazorClam', 'RazorBit', 'RazorBit'], lay(.030 + .16 * shell + .04 * coarse), .008, 6, (.1, .5), .25, (.7, 1.25)); strew(['SlipperStack'], lay(.004 + .10 * shell + .03 * coarse), .026, 14, (.05, .3)); strew(['SnailShell'], .008 + .05 * shell, .051, 60, (.15, .5), 0, (.4, 1.2))
    # sand dollars live in beds, their front edge dug in; the dead lie about bleached
    strew(['SandDollar'], 9 * dollars_ + .03 * sand, .0088, 4, (.20, .80), 0, (.55, 1.12), dip=7); strew(['DollarShell', 'DollarBroken'], .55 * dollars_ + .035 * sand + .14 * shell, .0085, 8, (.1, .5), .3, (.6, 1.1))
    strew(['SkatePurse'], .064 + .05 * coarse, .013, 7, (.1, .4), .5, (.85, 1.35)); strew(['SandCollar'], .010 * sand, .040, 5, (.05, .25)); strew(['MoonSnail'], .007 * sand, .045, 3, (.10, .35), 0, (.7, 1.3))
    strew(['TubeWorm0', 'TubeWorm1'], (.9 * smooth(.20, .55, tubes * patch + .2) + .02) * (sand + .5 * silt) * tubes, .05, 8, (0, .1)); strew(['TubeAnemone'], .55 * silt * tubes + .003 * sand, .05, 4, (0, .1), 0, (.7, 1.35)); strew(['Hydroid0', 'Hydroid1'], .30 * near + .05 * shell, .06, 9, (0, .08), 0, (.7, 1.5)); strew(['MusselClump'], 1.2 * near, .055, 12, (.1, .4))
    strew(['HermitCrab'], .008 + .020 * shell + .02 * near, .036, 2, (.02, .08), 0, (.6, 1.25)); strew(['SeaStar0', 'SeaStar1', 'SeaStar0'], .003 + .012 * shell + .050 * near, .016, 3, (.05, .2), 0, (.6, 1.25)); strew(['RockCrab'], .001 + .055 * near, .034, 2, (.02, .1), 0, (.7, 1.2)); strew(['SpiderCrab'], .001 + .022 * near, .036, 2, (0, .06), 0, (.8, 1.3)); strew([f'SteelScrap{k}' for k in range(3)], .10 * near * smooth(.4, 1.2, steel), .10, 10, (.35, .65), 0, (.7, 1.3))
    strew(['Whelk'], .003 + .020 * shell + .020 * near, .085, 8, (.12, .40), .45, (.55, 1.2)); strew(['EggString'], .0012 + .010 * shell + .008 * near, .031, 5, (.05, .3), 0, (.7, 1.25)); strew(['HorseshoeCrab'], .0009, .060, 3, (.04, .22), 0, (.75, 1.2))
    # what the USGS photos added. Dice of their own, so that nothing above moves: whole valves crowd in the thick of a shell bed, and tube mats stand in groups on the rippled sand
    more = np.random.RandomState(seed + 2); thick = smooth(.40, .78, shell) * (1 - moat); strew(['SeaClam0', 'SeaClam2', 'SeaClam1', 'SeaClam3', 'SeaClam1'], 10 * thick, .030, 12, (.25, .80), .42, (.45, 1.1), r=more); strew([f'SeaShard{k}' for k in range(6)], 14 * thick, .026, 16, (.20, .68), .35, (.35, 1.0), r=more)
    mats = smooth(.34, .52, f2(x / 13, z / 11, 3, 505)) * sand ** 2 * (1 - moat); strew(['TubeMat0', 'TubeMat1'], 2.4 * mats, .020, 4, (.05, .30), 0, (.55, 1.25), r=more)
    out = []
    for name, X, Z, q, size, lean, sink, back, up in L:
        if not len(X): continue
        if name[0].startswith('SeaClam'): name = np.where(back, np.array(['ClamBowl0', 'ClamBowl1'])[(np.arange(len(X)) * 7 // 4) % 2], name).astype('<U16'); lean = np.where(back[:, None], lean * .45, lean); sink = np.where(back, .42 + .45 * (sink - .22), sink); back = np.zeros(len(X), bool)      # the ones on their backs hold sand, level with the sand outside
        if name[0] == 'SandDollar': name = np.array([f'SandDollar{k}' for k in (0, 1, 2, 3, 0, 1)])[np.random.RandomState(seed + 1).randint(6, size=len(X))]
        e = .06; h = terrain.drawn; y = h(X, Z); nx, nz = (h(X + e, Z) - y) / e, (h(X, Z + e) - y) / e; yaw = r.rand(len(X)) * 360; top = size * q
        rot = after(turn('x', np.degrees(np.arctan(nz)) * -1.), turn('z', np.degrees(np.arctan(nx)))); rot = after(after(rot, turn('y', yaw)), after(turn('x', lean[:, 0]), turn('z', lean[:, 1]))); rot = np.where(back[:, None], after(rot, turn('x', np.full(len(X), 180.))), rot)
        out.append((name, np.stack([X, y - sink * top + np.where(back, top, 0), Z], 1), rot, q))
    return tuple(np.concatenate([o[k] for o in out]) for k in range(4))

def scatter():
    n, p, q, s = litter(); d = os.path.join(lvlib.OUT, 'scatter'); os.makedirs(d, exist_ok=True)
    with open(os.path.join(d, 'jersey_floor.txt'), 'w') as f: f.write('\n'.join('%s %.3f %.4f %.3f %.4f %.4f %.4f %.4f %.3f' % (n[k], *p[k], *q[k], s[k]) for k in range(len(n))))
    k, c = np.unique(n, return_counts=True); print(f'  on the sea floor: {len(n)} things:', ', '.join(f'{a} {b}' for a, b in zip(k, c)), flush=True)

def build(): models(); paint(); scatter()
