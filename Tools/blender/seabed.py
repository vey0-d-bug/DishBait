"""The bottom of the Jersey Shore reef: its shape, what lies where, and the ripples. Numpy only.
Everything that needs the bottom asks here (terrain.py for the ground you see, Tools/water/bottom.py for the ground the sinker feels, shells.py for what lies on it), so they can't drift apart.
Sources for the numbers are in docs/SEAFLOOR.md."""
import math, os, struct
from concurrent.futures import ThreadPoolExecutor
from types import SimpleNamespace
import numpy as np
from lvlib import noise, fbm, smooth, lerp, F

# Wrecks on the reef: x, z, yaw, roll, kind, and the height of the sand they rest on. WorldLayout.cs holds the same places.
# With that last number each wreck lies exactly where it lay before the bottom was remade. After a change of shape, seabed_check.py says what they must become.
REEF = [(3, 13, 24, 7, 'loco', -15.2309), (-13, 6, 78, -5, 'car', -14.9560), (15, 24, 112, 12, 'car', -15.3122), (-6, 29, 8, 3, 'car', -15.2207), (24, 4, 64, -14, 'car', -15.3765),
        (-24, 26, 140, 6, 'car', -14.9873), (9, 42, 85, -4, 'car', -15.3388), (-17, -14, 30, 9, 'car', -14.9814), (34, 30, 20, -7, 'car', -14.9722), (13, -16, 155, 4, 'car', -15.3429)]
SHORE = -900.                      # mean line of the beach
SWELL = (-.90, .436)               # the way the summer swell runs (WaveField.cs): west-northwest, so crests lie a little east of north
NEAR = 200.                        # side of the square with full detail, metres
SAND, COARSE, SHELL, SILT = 0, 1, 2, 3   # columns of weights()

# ---------------------------------------------------------------- noise
_T = 512; _a = np.random.RandomState(4096).rand(_T * _T) * 2 * np.pi; _GX, _GY = np.cos(_a).astype(F), np.sin(_a).astype(F)
def n2(x, y, seed):
    """Flat gradient noise, about -1..1, a good deal quicker than lvlib's, which works in 3D."""
    fx, fy = np.floor(x), np.floor(y); dx, dy = (x - fx).astype(F), (y - fy).astype(F); i, j = (fx.astype(np.int32) + seed * 37) & 511, (fy.astype(np.int32) + seed * 101) & 511; i1, j1 = (i + 1) & 511, ((j + 1) & 511) * _T; j = j * _T
    u, v = dx * dx * dx * (dx * (dx * 6 - 15) + 10), dy * dy * dy * (dy * (dy * 6 - 15) + 10)
    def g(k, ex, ey): return _GX.take(k) * ex + _GY.take(k) * ey
    a, b, c, d = g(j + i, dx, dy), g(j + i1, dx - 1, dy), g(j1 + i, dx, dy - 1), g(j1 + i1, dx - 1, dy - 1); a = a + (b - a) * u; c = c + (d - c) * u; return (a + (c - a) * v) * F(1.5)

def f2(x, y, octaves, seed, gain=.5):
    a, s, t = 1., 0, 0
    for o in range(octaves): s = s + n2(x, y, seed + o * 17) * F(a); t += a; a *= gain; x, y = x * F(2.03) + F(13.7), y * F(2.03) - F(7.1)
    return s / F(t)

# ---------------------------------------------------------------- ripples
class Ripples:
    """
    Wave ripples that never repeat inside the detailed square. Real ones run on for metres, fork, end and start again. Noise that holds only one wavelength and
    nearly one direction does exactly that: its phase is the ripple, and where its strength drops to nothing two crests join.
    """
    N, SIZE = 4096, 204.8          # 5 cm steps
    def __init__(self, wavelength, spread, turn, seed):
        r = np.random.RandomState(seed); n = self.N; w = (r.randn(n, n) + 1j * r.randn(n, n)).astype(np.complex64)
        k = np.fft.fftfreq(n, self.SIZE / n).astype(F); kx, kz = np.meshgrid(k, k); a = math.radians(turn); d = (SWELL[0] * math.cos(a) - SWELL[1] * math.sin(a), SWELL[0] * math.sin(a) + SWELL[1] * math.cos(a))
        q = np.hypot(kx, kz) * wavelength; along = (kx * d[0] + kz * d[1]) * wavelength; side = (-kx * d[1] + kz * d[0]) * wavelength
        w *= np.exp(-((q - 1) / spread[0]) ** 2 / 2 - (np.arctan2(side, along) / math.radians(spread[1])) ** 2 / 2); z = np.fft.ifft2(w).astype(np.complex64); self.z = (z / np.sqrt((np.abs(z) ** 2).mean())).ravel()
    def __call__(self, x, z):
        """The cosine of the ripple's phase (1 on a crest) and how sure the pattern is of itself, 0 at a fork."""
        n = self.N; u = (x / F(self.SIZE) + F(.5)) * n; v = (z / F(self.SIZE) + F(.5)) * n; fu, fv = np.floor(u), np.floor(v); i, j = fu.astype(np.int32) % n, fv.astype(np.int32) % n; fu, fv = (u - fu).astype(F), (v - fv).astype(F); i1, j1 = (i + 1) % n, (j + 1) % n * n; j = j * n; a = self.z
        s = (a.take(j + i) * (1 - fu) + a.take(j + i1) * fu) * (1 - fv) + (a.take(j1 + i) * (1 - fu) + a.take(j1 + i1) * fu) * fv; m = np.abs(s); return s.real / np.maximum(m, F(1e-6)), smooth(.05, .55, m)

def crest(c, sharp):
    """Height across one ripple, about -1..1: sharp crests and wide troughs when fresh, rounded when old."""
    return (1 - sharp) * (c * .9 + .1 * (2 * c * c - 1)) + sharp * (1.05 - 2.1 * np.sqrt(np.maximum(0, (1 - c) / 2) + .0015 / max(sharp, .05)))

_made = {}
def ripples(name):
    if name not in _made: _made[name] = {'sand': lambda: Ripples(.52, (.12, 10), 6, 401), 'coarse': lambda: Ripples(.82, (.10, 9), -5, 402), 'scour': lambda: Ripples(.66, (.18, 28), 20, 403)}[name]()
    return _made[name]

# ---------------------------------------------------------------- where the current is slack
_calm = None
def calm(x, z):
    """0 in the open, 1 where the simulated tide hardly moves over the sand. Tools/water/shelter.py takes it from the current map."""
    global _calm
    if _calm is None:
        b = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'jersey_shelter.bin'), 'rb').read(); n, x0, z0 = struct.unpack_from('<iff', b); _calm = (np.frombuffer(b, np.uint8, n * n, 12).reshape(n, n).astype(F) / F(127.5), x0, z0, n)
    a, x0, z0, n = _calm; u = np.clip(x - x0, 0, n - 1.001).astype(F); v = np.clip(z - z0, 0, n - 1.001).astype(F); i, j = u.astype(np.int32), v.astype(np.int32); u, v = u - i, v - j
    s = (a[j, i] * (1 - u) + a[j, i + 1] * u) * (1 - v) + (a[j + 1, i] * (1 - u) + a[j + 1, i + 1] * u) * v
    rim = np.minimum(np.minimum(x - x0, x0 + n - 1 - x), np.minimum(z - z0, z0 + n - 1 - z)); return smooth(.66, .20, lerp(1, s, smooth(0, 6, rim))).astype(F)

# ---------------------------------------------------------------- scour round the wrecks
def outline(x, z, w):
    """Distance along a wreck and across it (to its right), to its outline (negative inside), and its half length and width."""
    a = math.radians(w[2]); u = (x - w[0]) * F(math.sin(a)) + (z - w[1]) * F(math.cos(a)); v = (x - w[0]) * F(math.cos(a)) - (z - w[1]) * F(math.sin(a)); hu, hv = (5.9, 1.25) if w[4] == 'loco' else (7.8, 1.33)
    du, dv = np.abs(u) - hu, np.abs(v) - hv; return u, v, np.hypot(np.maximum(du, 0), np.maximum(dv, 0)) + np.minimum(np.maximum(du, dv), 0), hu, hv

def scour(x, z):
    """
    Hollows measured round New York subway cars on the Redbird reef: moats half a metre to a metre deep that change 1.5 car widths out on one side and one width out on
    the other, deepest where a car lies broadside to the sea. Returns metres dug (minus where sand piled up), how much of a moat floor a place is,
    how much it belongs to the bed under a wreck, and the height of that bed.
    """
    x, z = np.broadcast_arrays(x, z); dig, floor, under, bed = (np.zeros(x.shape, F) for _ in range(4)); near = (np.abs(x - 5) < 75) & (np.abs(z - 13) < 75)
    if not near.any(): return dig, floor, under, bed
    X, Z = x[near], z[near]; d, fl, un, pile, lie = (np.zeros(X.shape, F) for _ in range(5)); wob = .55 * f2(X / 3.1, Z / 3.1, 3, 411); lump = f2(X / 2.3, Z / 2.3, 3, 412)
    for k, w in enumerate(REEF):
        u, v, sd, hu, hv = outline(X, Z, w); a = math.radians(w[2]); wu, wv = SWELL[0] * math.sin(a) + SWELL[1] * math.cos(a), SWELL[0] * math.cos(a) - SWELL[1] * math.sin(a)   # the swell in the wreck's own axes
        broad = abs(wv); facing = -(u / hu * wu * .5 + np.clip(v / (hv + 2), -1, 1) * wv)   # above 0 on the side the swell comes from
        reach = lerp(2.0, 3.1, smooth(-.6, .6, facing)) * (.8 + .3 * broad); s = np.maximum(sd + wob * smooth(.3, 2, sd), 0)
        moat = (.52 + .30 * broad) * np.exp(-(s / reach) ** 1.7) * (1 + .16 * facing)
        for su in (-1, 1):   # water that is squeezed round the corners digs deepest there
            for sv in (-1, 1): q = np.hypot(u - su * (hu + .5), v - sv * (hv + .5)); moat = moat + (.26 if su * wu + sv * wv < 0 else .13) * np.exp(-(q / 1.5) ** 2)
        d = d + np.maximum(moat, 0) ** 5; fl = np.maximum(fl, smooth(.18, .50, moat)); on = smooth(1.5, .1, sd); lie = np.where(on > un, w[5] + rest(k, u, v, lump), lie); un = np.maximum(un, on)
        tail = (X - w[0]) * SWELL[0] + (Z - w[1]) * SWELL[1]; off = np.abs((X - w[0]) * SWELL[1] - (Z - w[1]) * SWELL[0]) / (3 + 5 * broad)   # what was dug out lies in a low bank down-wave
        pile = np.maximum(pile, (.16 + .10 * broad) * np.exp(-((tail - 9 - 3 * (1 - broad)) / 4.5) ** 2 - off ** 2) * smooth(1.5, 4, sd))
    dig[near] = d ** F(.2) - pile * (1 - fl);   # the fifth power joins two moats without a crease
    floor[near] = fl; under[near] = un; bed[near] = lie; return dig, floor, under, bed

def rest(k, u, v, lump):
    """The sand a wreck lies on, above the height it rests at: washed out to that height under one end, heaped against the steel elsewhere, and filled in under the side that rolled up."""
    w = REEF[k]; free = 7. if (k * 7) % 3 else -7.; along = smooth(0, 6, np.abs(u - free)); up = v * math.tan(math.radians(w[3])); up = (up + np.sqrt(up * up + .0009) - .03) / 2
    return along * (.15 + .09 * lump * smooth(0, .5, np.abs(v)) + .02 * np.cos(u * .9 + k)) + .45 * up * (.35 + .65 * along)

# ---------------------------------------------------------------- shape
def coarse_mask(x, z):
    """
    Bands of coarse, shelly sand that lie 20 to 35 cm lower than the fine sand and run out from the shore, as sidescan pictures of this coast show ("sorted bedforms").
    One edge is sharp, the other fades.
    """
    wx, wz = x + 16 * f2(x / 46, z / 46, 3, 421), z + 11 * f2(x / 31, z / 31, 3, 422); b = f2(wx / 120, wz / 34, 2, 423) + .10 * f2(x / 3.4, z / 3.4, 3, 424); return smooth(.145, .235, b), smooth(.09, .34, b)

def depth(x, z, w):
    """Depth of the smooth ground, the same as before the overhaul: 40 to 73 ft over the fishing grounds, about 50 at the wrecks. w: metres to the water's edge."""
    out = x - SHORE; bar = 1.8 * np.exp(-((out - 95) / 26) ** 2); dep = np.minimum(.003 * w, 3.8) + 3.6 * smooth(10, 160, out) + 5 * smooth(140, 560, out) + 3.1 * smooth(520, 850, out) + 6.5 * smooth(1000, 1900, out) + 1.6 * fbm(x / 230, z / 420, 0, 3, 61) * smooth(300, 700, out) - bar; dep = np.minimum(dep, 21.7); return np.where(out < 20, np.minimum(6.5, .10 * w + 1.5), dep).astype(F)

def pits(x, z):
    """Hollows that skates and rays dig for clams, 40 to 80 cm wide, with a little heap on one side. About one in 60 square metres."""
    c = 4.; skew = 1 + .30 * n2(x * 2.6, z * 2.6, 432); i, j = np.floor(x / c), np.floor(z / c); out = np.zeros(np.broadcast(x, z).shape, F); g = lambda ii, jj, s: _PIT[s].take((jj.astype(np.int32) & 255) * 256 + (ii.astype(np.int32) & 255))
    for a in (-1, 0, 1):
        for b in (-1, 0, 1):
            ii, jj = i + a, j + b; on = g(ii, jj, 0) > .72; r = .20 + .20 * g(ii, jj, 3); dx, dz = x - (ii + .2 + .6 * g(ii, jj, 1)) * c, z - (jj + .2 + .6 * g(ii, jj, 2)) * c; t = 6.28 * g(ii, jj, 4); q = np.hypot(dx * (1 + .22 * np.cos(t * 3)), dz * (1 - .22 * np.cos(t * 3))) / r * skew
            out = out + on * r * (-.26 * np.exp(-q ** 2 * 1.3) + .13 * np.exp(-((q - 1.25) / .38) ** 2) * smooth(-.2, 1.1, (dx * np.cos(t) + dz * np.sin(t)) / r))
    return out
_PIT = np.random.RandomState(431).rand(5, 65536).astype(F)

def ground(x, z, fine=True):
    """Everything that decides both the shape and the cover of a place, worked out once."""
    g = SimpleNamespace(x=x, z=z, fine=fine); g.dig, g.moat, g.under, g.bed = scour(x, z); g.sharp, g.wide = coarse_mask(x, z); g.still = calm(x, z); g.trough = np.full(np.broadcast(x, z).shape, .5, F); g.ripple = np.zeros_like(g.trough)
    if fine:   # three sets of ripples, each where it belongs: old rounded storm ripples on the fine sand, tall ones on the coarse bands, short-crested ones in the moats
        wx, wz = x + 1.5 * n2(x / 17, z / 17, 451) + .16 * n2(x / 3.7, z / 3.7, 453), z + 1.5 * n2(x / 17, z / 17, 452); g.worn = smooth(-.50, .45, f2(x / 13, z / 9, 3, 454)); (p, m), (q, n), (o, l) = (ripples(k)(wx, wz) for k in ('sand', 'coarse', 'scour'))
        a = .043 * (.30 + .70 * g.worn) * m * (crest(p, .30) * (1 - g.worn) + crest(p, .62) * g.worn); b = .060 * (.75 + .25 * g.worn) * n * crest(q, .6); c = .036 * l * crest(o, .40); open_ = 1 - g.moat; g.ripple = (lerp(a, b, g.sharp) * open_ + c * g.moat) * (1 - g.under) * (1 - .85 * g.still)
        g.trough = lerp(lerp((1 - p) / 2 * m, (1 - q) / 2 * n, g.sharp), (1 - o) / 2 * l, g.moat)   # 1 in the bottom of a ripple, 0 on its crest: shell bits roll in there and stay
    return g

def surface(g, w):
    """Height of the sea floor (metres, water level 0). w: metres to the water's edge. The ripples and pits are only in it when the ground was made fine: they are too small for the 1.5 m depth map."""
    x, z = g.x, g.z; dep = depth(x, z, w); off = smooth(320, 520, x - SHORE); open_ = 1 - g.moat; h = .9 * fbm(x / 48, z / 48, 0, 4, 58)   # off: full detail only well off the beach
    h = h + off * (open_ * (.17 * f2(x / 11, z / 14, 2, 441) + .07 * f2(x / 4.2, z / 5.5, 2, 442) * (1 - .5 * g.sharp) + .05 * g.still) - .30 * g.wide) - g.dig      # with the low hummocks a storm leaves behind
    if g.fine: h = h + off * ((1 - g.under) * (.030 * f2(x / 1.3, z / 1.3, 3, 443) * (.35 + .65 * g.moat + .4 * g.still) + pits(x, z) * open_) + g.ripple)
    h = -np.maximum(np.minimum(.03 * w, 3), dep) + h * smooth(2, 8, dep); h = lerp(h, g.bed, g.under); return (h + .012 * f2(x / .9, z / .9, 2, 444) * g.under if g.fine else h).astype(F)

# ---------------------------------------------------------------- what the bottom is made of
def weights(g):
    """Shares of fine to medium sand, coarse sand with pea gravel, broken shell, and a film of silt. They add up to 1."""
    x, z, t, moat, still, under, sharp = g.x, g.z, g.trough, g.moat, g.still, g.under, g.sharp; n = f2(x / 7, z / 7, 4, 461); m = f2(x / 1.6, z / 1.6, 3, 462)
    coarse = np.maximum(sharp * (.80 + .2 * t), .60 * moat); bed = smooth(.24, .46, n + .10 * m) * (1 - moat)                        # shell beds here and there on the fine sand
    shell = np.maximum(moat * smooth(-.35, .30, m + .5 * n) * .80, bed * (.20 + .60 * t)); shell = np.maximum(shell, sharp * smooth(.35, .95, t) * smooth(-.30, .25, n + .3 * m) * .75)
    stray = (.55 if g.fine else .30) * smooth(.45, 1, t) * smooth(.02, .30, f2(x / 4.5, z / 3.1, 3, 464) + .15 * m) * (1 - sharp) * (1 - moat); shell = np.maximum(shell, stray)      # bits that rolled into the ripples of the open sand
    silt = still * smooth(-.35, .25, n + .35 * m) * (.45 + .55 * t) * (1 - .55 * moat); lies = f2(x / 21, z / 21, 3, 463) + .12 * m; fluff = .42 * smooth(.15, .45, lies) * smooth(.30, .95, t)      # loose dark fluff settles in the ripples first
    if g.fine: fluff = np.maximum(fluff, .74 * smooth(-.42, .12, lies) * smooth(.52, .93, t))      # seen close, it draws a dark line in most of them. The 1.5 m map leaves those lines out: to a sinker that is still sand
    silt = np.clip(np.maximum(np.maximum(silt, fluff * (1 - sharp) * (1 - moat)), .55 * under), 0, .92) * (1 - .8 * sharp * (1 - still)); shell = shell * (1 - .75 * silt); coarse = coarse * (1 - silt) * (1 - shell)
    w = np.stack([np.maximum(0, 1 - coarse - shell - silt), coarse, shell, silt], -1).astype(F); return w / w.sum(-1, keepdims=True)

def over(f, xs, zs, rows=128):
    """f(x, z) over a grid, in strips on all cores. f may return one array or several."""
    xs, zs = np.asarray(xs, F), np.asarray(zs, F)
    for k in ('sand', 'coarse', 'scour'): ripples(k)
    calm(np.zeros(1, F), np.zeros(1, F))
    with ThreadPoolExecutor(max(1, min(16, os.cpu_count() or 1))) as pool: got = list(pool.map(lambda i: f(*np.meshgrid(xs, zs[i:i + rows])), range(0, len(zs), rows)))
    return tuple(np.concatenate(p) for p in zip(*got)) if isinstance(got[0], tuple) else np.concatenate(got)
