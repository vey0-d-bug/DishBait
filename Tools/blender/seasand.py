"""Textures of the Jersey sea floor: SeaSand, SeaCoarse, SeaShell and SeaSilt. Every ripple, grain, pebble and bit of shell in them is shaped and laid down by the rules below.
Numpy only, no pictures go in. Each set tiles, and has Albedo, Normal, MaskMap (metal, occlusion, detail, smoothness) and Height, which decides what shows where two kinds of bottom meet.
What lies there, how much of it and how big comes from surveys of this coast: docs/SEAFLOOR.md."""
import math, os, struct, zlib
from concurrent.futures import ThreadPoolExecutor
import numpy as np
import lvlib
from lvlib import F, smooth, lerp
from seabed import SWELL, crest

CORES = max(1, min(16, os.cpu_count() or 1))
SETS = {'SeaSand': 3.2, 'SeaCoarse': 3.6, 'SeaShell': 3.2, 'SeaSilt': 4.0}      # metres across one tile
MEAN = {'SeaSand': (.215, .186, .136), 'SeaCoarse': (.205, .166, .114), 'SeaShell': (.295, .267, .217), 'SeaSilt': (.112, .100, .074)}   # average colour, linear: wet sand reflects about half as much as the dry sand on the beach

# ---------------------------------------------------------------- tools
def threads(f, items):
    with ThreadPoolExecutor(CORES) as p: return list(p.map(f, items))

def grow(a, k):
    """A periodic picture k times as large, through smooth curves."""
    for ax in (0, 1):
        o = np.empty((a.shape[0] * k, a.shape[1]) if ax == 0 else (a.shape[0], a.shape[1] * k), a.dtype); p = [np.roll(a, s, ax) for s in (1, 0, -1, -2)]
        for i in range(k):
            t = F(i / k); w = (-.5 * t + t * t - .5 * t ** 3, 1 - 2.5 * t * t + 1.5 * t ** 3, .5 * t + 2 * t * t - 1.5 * t ** 3, -.5 * t * t + .5 * t ** 3); s = sum(F(q) * b for q, b in zip(w, p))
            if ax == 0: o[i::k] = s
            else: o[:, i::k] = s
        a = o
    return a

def blur(a, r):
    """Periodic box blur of radius r texels, twice."""
    r = max(1, int(round(r)))
    for _ in range(2):
        for ax in (0, 1):
            n = a.shape[ax]; p = np.concatenate([np.take(a, range(n - r - 1, n), ax), a, np.take(a, range(r), ax)], ax); c = np.cumsum(p, ax, dtype=np.float64); hi = np.take(c, range(2 * r + 1, n + 2 * r + 1), ax); lo = np.take(c, range(0, n), ax); a = ((hi - lo) / (2 * r + 1)).astype(F)
    return a

class Tile:
    """A square of sea floor that repeats: height in metres, colour (linear) and smoothness."""
    def __init__(self, name, n, seed):
        self.name, self.n, self.size, self.px, self.r = name, n, SETS[name], SETS[name] / n, np.random.RandomState(seed); self.low = 2048 if n >= 4096 else n // 2
        self.h = np.zeros((n, n), F); self.c = None; self.s = np.full((n, n), .28, F); self.solid = np.zeros((n, n), F)   # solid: 1 where a pebble or shell lies

    def wave(self, amount):
        """Noise with the strength amount(k, angle to the swell) for each wavelength; k in waves a metre. Returns complex numbers: real part, or phase and strength."""
        m = self.low; k = np.fft.fftfreq(m, self.size / m).astype(F); kx, kz = np.meshgrid(k, k); w = (self.r.randn(m, m) + 1j * self.r.randn(m, m)).astype(np.complex64)
        w *= amount(np.hypot(kx, kz), np.arctan2(-kx * SWELL[1] + kz * SWELL[0], kx * SWELL[0] + kz * SWELL[1])); z = np.fft.ifft2(w).astype(np.complex64); return z / np.sqrt((np.abs(z) ** 2).mean())

    def cloud(self, longest, shortest, fall=1.6):
        """Cloudy noise from the longest to the shortest wavelength in metres; average 0, spread 1."""
        a = self.wave(lambda k, _: np.where(k > 0, np.maximum(k, 1e-6) ** -fall, 0) * smooth(.6 / longest, 1.2 / longest, k) * np.exp(-(k * shortest) ** 2)).real; a = a - a.mean(); return grow(a / a.std(), self.n // self.low)

    def ripples(self, wavelength, spread, turn):
        z = self.wave(lambda k, a: np.exp(-((k * wavelength - 1) / spread) ** 2 / 2 - (np.angle(np.exp(1j * (a - math.radians(turn)))) / math.radians(80 * spread)) ** 2 / 2)); m = np.abs(z); return grow((z.real / np.maximum(m, 1e-6)).astype(F), self.n // self.low), grow(smooth(.05, .6, m).astype(F), self.n // self.low)

    def pick(self, palette, size=1):
        """A random mineral for every texel, or for every block of size texels."""
        c = np.array([p[1:] for p in palette], F); e = np.cumsum([p[0] for p in palette]); e = e / e[-1]; m = self.n // size; k = np.minimum(np.searchsorted(e, self.r.rand(m * m).astype(F)), len(c) - 1); a = c[k].reshape(m, m, 3) * (1 + .22 * self.r.randn(m, m, 1).astype(F)).clip(.45, 1.7)
        return a if size == 1 else np.roll(a.repeat(size, 0).repeat(size, 1), tuple(self.r.randint(0, size, 2)), (0, 1))

    def grains(self, cell, small, large, flat, palette, parts=1, share=1., loose=.55):
        """Rounded grains side by side. Returns their height in metres, their colour and where they are. parts: repeats that often inside the tile, which nobody can see in bare grains. share: below 1 only that part of them is there, in drifts; loose: the more, the less they gather."""
        n = self.n // parts; m = max(4, int(round(self.size / parts / cell))); u = (np.arange(n, dtype=F) + .5) * m / n; r = self.r; jx, jy = (r.rand(2, m * m) * .8 + .1).astype(F); rad = (r.uniform(small, large, m * m) / 2 / (self.size / parts / m)).astype(F); lift = (r.rand(m * m) * .5).astype(F); turn = r.rand(m * m) * np.pi; cs, sn = np.cos(turn).astype(F), np.sin(turn).astype(F); long_ = r.uniform(.75, 1, m * m).astype(F)
        if share < 1: q = max(4, m // 24); f = grow(r.randn(q, q).astype(F), m // q + 1)[:m, :m]; f = f + .5 * grow(r.randn(q * 3, q * 3).astype(F), m // (q * 3) + 1)[:m, :m]; rad = np.where((f + loose * r.randn(m, m)).ravel() < np.percentile(f, share * 100), rad, F(1e-3))
        c = np.array([p[1:] for p in palette], F); e = np.cumsum([p[0] for p in palette]); e = e / e[-1]; tint = c[np.minimum(np.searchsorted(e, r.rand(m * m)), len(c) - 1)] * (1 + .20 * r.randn(m * m, 1)).clip(.5, 1.6).astype(F)
        wx, wy = (grow(self.r.randn(q, q).astype(F), n // q) * 1.1 for q in (max(8, n // 64),) * 2)      # bends the rows, so that no straight lines show
        def strip(a):
            y = u[a:a + 64, None] + wy[a:a + 64]; x = u[None] + wx[a:a + 64]; j, i = np.floor(y).astype(np.int32), np.floor(x).astype(np.int32); best = np.full((len(y), n), -1, F); who = np.zeros((len(y), n), np.int32)
            for dj in (-1, 0, 1):
                for di in (-1, 0, 1):
                    k = (j + dj) % m * m + (i + di) % m; dx = x - (i + di) - jx.take(k); dy = y - (j + dj) - jy.take(k); q = rad.take(k); p = ((dx * cs.take(k) + dy * sn.take(k)) / q) ** 2 + ((dy * cs.take(k) - dx * sn.take(k)) / (q * long_.take(k))) ** 2; z = np.where(p < 1, np.sqrt(np.maximum(0, 1 - p)) + lift.take(k), -1); on = z > best; best = np.where(on, z, best); who = np.where(on, k, who)
            return best, who
        got = threads(strip, range(0, n, 64)); best = np.concatenate([g[0] for g in got]); who = np.concatenate([g[1] for g in got]); h = np.maximum(best, 0) * F(flat); col = tint[who]; return (np.tile(h, (parts, parts)), np.tile(col, (parts, parts, 1)), np.tile(best > 0, (parts, parts))) if parts > 1 else (h, col, best > 0)

    # ------------------------------------------------------------ things that lie on the sand
    def lay(self, shape, sizes, seed, density=None, sink=(.2, .8), batch=256, **more):
        """
        Lays one thing for each size (metres across). shape(u, v, size, r, **more) gets places in metres round the middle, one sheet for each thing, and returns height, colour and smoothness;
        height below -1 is outside. density: where they gather, 0..1. sink: how deep they sit in the sand, as a share of their height.
        """
        n, px, r = self.n, self.px, np.random.RandomState(seed); sizes = np.sort(np.asarray(sizes, F)); at = r.randint(0, n, (len(sizes), 2))
        if density is not None:
            for _ in range(12): poor = density[at[:, 0], at[:, 1]] < r.rand(len(at)); at[poor] = r.randint(0, n, (int(poor.sum()), 2))
            keep = density[at[:, 0], at[:, 1]] > .02; at, sizes = at[keep], sizes[keep]
        jobs = [(a, r.randint(1 << 30)) for a in range(0, len(sizes), batch)]
        def make(job):
            a, s = job; d = sizes[a:a + batch]; q = np.random.RandomState(s); w = int(math.ceil(d.max() * .62 / px)) + 1; g = np.arange(-w, w + 1, dtype=F) * F(px); u, v = np.meshgrid(g, g); t = q.rand(len(d), 1, 1) * 2 * np.pi; c, k = np.cos(t).astype(F), np.sin(t).astype(F); return a, w, shape(u[None] * c + v[None] * k, v[None] * c - u[None] * k, d[:, None, None], q, **more), q.uniform(*sink, len(d))
        for lo in range(0, len(jobs), CORES * 2):
            for a, w, (z, col, sm), down in threads(make, jobs[lo:lo + CORES * 2]):
                for k in range(len(z)):
                    y, x = at[a + k]; ys, xs = slice(y - w, y + w + 1), slice(x - w, x + w + 1); fits = w <= y < n - w and w <= x < n - w
                    if not fits: ys, xs = (np.arange(y - w, y + w + 1) % n)[:, None], (np.arange(x - w, x + w + 1) % n)[None]
                    zz = z[k]; inside = zz > -1; top = zz[inside].max() if inside.any() else 0; under = self.h[ys, xs]; base = float(under[inside].mean()) if inside.any() else 0; zz = zz + base - F(down[k]) * top; on = inside & (zz > under)
                    if not on.any(): continue
                    self.h[ys, xs] = np.where(on, zz, under); self.c[ys, xs] = np.where(on[..., None], col[k], self.c[ys, xs]); self.s[ys, xs] = np.where(on, sm[k], self.s[ys, xs]); self.solid[ys, xs] = np.where(on, 1, self.solid[ys, xs])

    # ------------------------------------------------------------ writing
    def finish(self, out, relief, shade=1.):
        """relief: the height that counts as white in the height map, metres above the lowest."""
        n, h = self.n, self.h; ao = np.ones((n, n), F)
        for r, k in ((2, .55), (6, .8), (18, .9), (60, .8)):
            r = r * n / 8192
            if r >= 1: ao *= 1 / (1 + shade * k * np.maximum(0, blur(h, r) - h) / F(r * self.px * .5))
        c = self.c * lerp(.72, 1, ao)[..., None]; c = c * (np.array(MEAN[self.name], F) / c.mean((0, 1), dtype=np.float64).astype(F)); e = F(.5 / self.px)
        gx, gy = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * e, (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * e; l = 1 / np.sqrt(gx * gx + gy * gy + 1); os.makedirs(out, exist_ok=True); lo = np.percentile(h[::7, ::7], .2); u8 = lambda a: (np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)
        png(os.path.join(out, f'T_{self.name}_Albedo.png'), srgb(c)); png(os.path.join(out, f'T_{self.name}_Normal.png'), np.stack([u8(.5 - .5 * gx * l), u8(.5 - .5 * gy * l), u8(.5 + .5 * l)], -1)); png(os.path.join(out, f'T_{self.name}_MaskMap.png'), np.stack([np.zeros((n, n), np.uint8), u8(ao), np.full((n, n), 255, np.uint8), u8(self.s)], -1)); png(os.path.join(out, f'T_{self.name}_Height.png'), u8((h - lo) / relief)); print(f'  {self.name}: {n} texels over {self.size} m, height {h.min() * 1000:.1f}..{h.max() * 1000:.1f} mm, lowest counted {lo * 1000:.1f} mm, {100 * self.solid.mean():.0f}% stone and shell, occlusion {ao.mean():.2f}', flush=True)

_LUT = (np.where((x := np.arange(4096) / 4095.) <= .0031308, x * 12.92, 1.055 * np.maximum(x, 1e-9) ** (1 / 2.4) - .055) * 255 + .5).astype(np.uint8)
def srgb(c): return _LUT[(np.clip(c, 0, 1) * 4095 + .5).astype(np.int32)]

def png(path, a):
    """Writes rows from the bottom up, because row 0 of our pictures is the lowest z and the first row of a PNG is the top. Strips are packed side by side on all cores."""
    a = a[::-1]; h, w = a.shape[:2]; ch = 1 if a.ndim == 2 else a.shape[2]; raw = np.empty((h, 1 + w * ch), np.uint8); raw[:, 0] = 1; b = a.reshape(h, w * ch); raw[:, 1:1 + ch] = b[:, :ch]; raw[:, 1 + ch:] = b[:, ch:] - b[:, :-ch]; step = 256; starts = range(0, h, step)
    def pack(i): z = zlib.compressobj(3, zlib.DEFLATED, -15); d = z.compress(raw[i:i + step].tobytes()); return d + z.flush(zlib.Z_FINISH if i + step >= h else zlib.Z_FULL_FLUSH)
    body = b'\x78\x01' + b''.join(threads(pack, starts)) + struct.pack('>I', zlib.adler32(raw)); part = lambda t, d: struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d))
    with open(path, 'wb') as f: f.write(b'\x89PNG\r\n\x1a\n' + part(b'IHDR', struct.pack('>2I5B', w, h, 8, {1: 0, 3: 2, 4: 6}[ch], 0, 0, 0)) + part(b'IDAT', body) + part(b'IEND', b''))

# ---------------------------------------------------------------- what the sea floor is made of: share, then linear red, green, blue
QUARTZ = [(45, .300, .262, .195), (20, .340, .262, .150), (14, .210, .192, .160), (9, .560, .530, .460), (6, .250, .140, .062), (6, .055, .050, .046)]
GRAVEL = [(30, .420, .370, .285), (20, .430, .300, .150), (17, .260, .240, .205), (12, .360, .225, .130), (9, .600, .560, .480), (7, .200, .115, .065), (5, .070, .064, .060)]
SHELL = [(20, .600, .555, .460), (17, .460, .430, .370), (20, .420, .345, .235), (14, .350, .220, .105), (10, .245, .225, .200), (8, .080, .074, .072), (4, .052, .052, .064), (4, .480, .345, .200)]   # surf clam above all: fresh, worn, stained by iron, blackened under the sand; mussel; jingle shell
MUD = [(60, .150, .136, .100), (25, .180, .160, .118), (12, .105, .097, .076), (3, .330, .300, .240)]

def tint(palette, r, count, spread=.16):
    c = np.array([p[1:] for p in palette], F); e = np.cumsum([p[0] for p in palette]); return c[np.minimum(np.searchsorted(e / e[-1], r.rand(count)), len(c) - 1)] * (1 + spread * r.randn(count, 1)).clip(.55, 1.5).astype(F)

def shard(u, v, d, r, palette=SHELL, corners=6, thick=.045):
    """A broken piece of shell: a bent plate with chipped edges, its growth lines running in arcs across it."""
    b = len(d); U = lambda a, c: r.uniform(a, c, (b, 1, 1)).astype(F); turn = U(0, 6.28); sd = np.full(u.shape, -9, F)
    for k in range(corners): a = turn + (k + U(-.34, .34)) * F(2 * np.pi / corners); sd = np.maximum(sd, u * np.cos(a) + v * np.sin(a) - d * U(.24, .50))
    sd = sd + .035 * d * np.sin(u * 9 / d + U(0, 6)) * np.sin(v * 11 / d + U(0, 6)); T = .0005 + thick * d; far = d * U(.9, 2.4); ph = U(0, 6.28); rho = np.hypot(u - far * np.cos(ph), v - far * np.sin(ph)); line = np.sin(rho * 6.283 / U(.0015, .0026))
    z = T * np.sqrt(np.clip(-sd / (.45 * T), 0, 1)) + u * U(-.22, .22) + v * U(-.22, .22) - np.where(U(0, 1) < .7, 1, -1) * (u * u + v * v) / (2 * (d * U(.6, 1.6) + .008)) + .05 * T * line; z = np.where(sd < 0, z, -9)
    c = tint(palette, r, b)[:, None, None]; band = 1 + .10 * np.sin(rho * 6.283 / (d * U(.18, .5)) + ph) + .05 * line + .10 * np.sin(u * 5 / d + ph) * np.sin(v * 4 / d - ph); edge = smooth(-.5 * T, 0, sd) * .35; return z, (lerp(c * band[..., None], np.array((.50, .455, .37), F), edge[..., None])).astype(F), np.broadcast_to(U(.36, .56), u.shape)

def pebble(u, v, d, r, palette=GRAVEL):
    b = len(d); U = lambda a, c: r.uniform(a, c, (b, 1, 1)).astype(F); a = d / 2; w = a * U(.62, .95); q = (u / a) ** 2 + (v / w) ** 2 + .13 * np.sin(u * 4 / d + U(0, 6)) * np.sin(v * 5 / d + U(0, 6)); z = np.where(q < 1, a * U(.45, .75) * np.sqrt(np.clip(1 - q, 0, 1)), -9)
    c = tint(palette, r, b)[:, None, None]; m = 1 + .13 * np.sin(u * 13 / d + U(0, 6)) * np.sin(v * 10 / d + U(0, 6)) + .07 * r.randn(*u.shape); return z, (c * m[..., None]).astype(F), np.broadcast_to(U(.30, .46), u.shape)

def clamlet(u, v, d, r, palette=SHELL):
    """A small whole valve lying hollow side down: rounded wedge, beak at one end, a ring for each season."""
    b = len(d); U = lambda a, c: r.uniform(a, c, (b, 1, 1)).astype(F); y = v / d + .42; w = .50 * np.sqrt(np.clip(y * 1.25, 0, 1)) * np.sqrt(np.clip(1 - np.clip(y / .86, 0, 2) ** 5, 0, 1)); q = np.abs(u / d) / np.maximum(w, 1e-4); inside = (y > 0) & (y < .86) & (q < 1); rho = np.hypot(u, v + .42 * d); ring = np.sin(rho * 6.283 / U(.0011, .0022))
    z = np.where(inside, d * (.24 * np.sqrt(np.clip(1 - q * q, 0, 1)) * np.clip(1 - ((y - .36) / .56) ** 2, 0, 1) ** .6 + .02) + .00018 * ring, -9); c = tint(palette, r, b)[:, None, None]; m = 1 + .16 * np.sin(rho * 6.283 / (d * U(.12, .3))) + .06 * ring; return z, (c * m[..., None]).astype(F), np.broadcast_to(U(.42, .60), u.shape)

def flake(u, v, d, r, palette=((50, .075, .066, .042), (30, .11, .085, .045), (20, .050, .060, .032))):
    """Bits of weed and leaf litter that lie flat."""
    return shard(u, v, d, r, palette, 5, .012)

def dent(t, sizes, seed, depth, rim, density=None, hole=0.):
    """Pits, and the little heaps with a hole on top that worms and shrimps throw up."""
    r = np.random.RandomState(seed); n = t.n
    for d in sizes:
        for _ in range(8):
            y, x = r.randint(0, n, 2)
            if density is None or density[y, x] > r.rand(): break
        w = int(d / t.px) + 2; g = np.arange(-w, w + 1, dtype=F) * t.px / (d / 2); a, b = np.meshgrid(g, g); q = np.hypot(a * r.uniform(.8, 1.2), b * r.uniform(.8, 1.2)) * (1 + .12 * np.sin(3 * np.arctan2(b, a) + r.rand() * 6)); z = d * (depth * np.exp(-q * q * 2.2) + rim * np.exp(-((q - 1.05) / .32) ** 2))
        if hole: k = q * d / 2 / hole; z = z - 2.2 * hole * (k < 1.6) * np.exp(-k ** 4)
        ys, xs = np.ix_(np.arange(y - w, y + w + 1) % n, np.arange(x - w, x + w + 1) % n); t.h[ys, xs] += z.astype(F)
        if hole: t.c[ys, xs] *= (1 - .75 * np.exp(-(q * d / 2 / hole) ** 4))[..., None].astype(F)

def trails(t, count, seed, width, deep):
    """Furrows of moon snails and whelks: they wander, turn and cross, with a low ridge on both sides."""
    r = np.random.RandomState(seed); n = t.n; cut = np.zeros((n, n), F); bank = np.zeros((n, n), F)
    for _ in range(count):
        w = width * r.uniform(.75, 1.3); p = r.rand(2) * t.size; a = r.rand() * 6.28; bend = 0.; k = int(math.ceil(2.6 * w / t.px)); g = np.arange(-k, k + 1, dtype=F) * t.px / w; x, y = np.meshgrid(g, g); q = np.hypot(x, y); c, b = np.exp(-(q / .62) ** 4), np.exp(-((q - 1.15) / .38) ** 2)
        for _ in range(int(r.uniform(1.2, 3.2) / (w * .22))):
            bend = np.clip(bend * .955 + r.randn() * .0085, -.050, .050); a += bend; p = p + np.array((math.cos(a), math.sin(a))) * w * .22; ix = (np.arange(-k, k + 1) + int(p[0] / t.px)) % n; iy = (np.arange(-k, k + 1) + int(p[1] / t.px)) % n; ys, xs = np.ix_(iy, ix); cut[ys, xs] = np.maximum(cut[ys, xs], c); bank[ys, xs] = np.maximum(bank[ys, xs], b)
    t.h += width * (.10 * bank * (1 - cut)) - deep * cut; return cut

def sizes(r, count, middle, spread, lo, hi): return np.clip(r.lognormal(math.log(middle), spread, int(count)), lo, hi)

def sea_sand(n):
    """Fine to medium sand: hand-high ripples, darker fluff and shell crumbs in their troughs, snail trails and worm holes."""
    t = Tile('SeaSand', n, 11); r = t.r; area = t.size ** 2; p, m = t.ripples(.105, .15, 4); rip = crest(p, .35) * m * lerp(.22, 1, smooth(-1.2, .7, t.cloud(1.6, .35))); trough = smooth(.15, -.85, rip); some = t.cloud(.9, .12); t.h += .0054 * rip + .0018 * t.cloud(.35, .035) + .0007 * t.cloud(.045, .006) + .00011 * r.randn(n, n).astype(F)
    t.c = .55 * t.pick(QUARTZ) + .45 * t.pick(QUARTZ, 2); t.c *= (1 + .055 * t.cloud(1.4, .10) + .05 * t.cloud(.12, .010) - .30 * trough * smooth(-.7, 1.2, some) + .07 * smooth(.2, .9, rip) - .12 * smooth(.45, 1, rip) * smooth(.4, 1.7, t.cloud(.7, .06)))[..., None]
    cut = trails(t, 5, 12, .011, .0021); t.c *= (1 + .05 * cut)[..., None]; dent(t, sizes(r, 12 * area, .017, .35, .009, .045), 13, -.20, .05); dent(t, sizes(r, 7 * area, .026, .3, .015, .05), 14, .16, 0, hole=.0012)
    where = np.clip(.10 + .9 * trough * smooth(-.6, .9, some), 0, 1); t.lay(pebble, sizes(r, 60 * area, .0042, .3, .0025, .009), 15, where); t.lay(shard, sizes(r, 1100 * area, .0043, .50, .002, .015), 16, where); t.lay(shard, sizes(r, 9 * area, .017, .3, .012, .032), 17, where, (.3, .9)); t.lay(clamlet, sizes(r, 1.6 * area, .012, .3, .007, .020), 18, where); t.lay(flake, sizes(r, 14 * area, .006, .5, .003, .016), 19, where); return t

def packed(t, big):
    """Coarse sand with drifts of 2 to 4 mm granules, the ground that shell and pebbles lie on. big: share of the granules."""
    t.c = t.pick(QUARTZ); h, c, on = t.grains(.00145, .0009, .0018, .00075, QUARTZ, 2); t.h += h; t.c = np.where(on[..., None], c, t.c * .55); h, c, on = t.grains(.0038, .0018, .0044, .0017, GRAVEL, 2, big); t.h += h; t.c = np.where(on[..., None], c, t.c)

def sea_coarse(n):
    """Coarse sand with pea gravel, the floor of the rippled bands."""
    t = Tile('SeaCoarse', n, 21); r = t.r; area = t.size ** 2; packed(t, .45); some = t.cloud(.7, .06); t.h += .0026 * t.cloud(.5, .06) + .0010 * t.cloud(.07, .012); t.c *= (1 + .07 * t.cloud(1.5, .12) + .05 * t.cloud(.1, .012))[..., None]; where = np.clip(.35 + .4 * some, .05, 1)
    t.lay(pebble, sizes(r, 1100 * area, .0066, .36, .0038, .020), 22, where, (.25, .75)); t.lay(shard, sizes(r, 2000 * area, .0060, .46, .0025, .018), 23, where); t.lay(shard, sizes(r, 34 * area, .021, .28, .015, .038), 24, where, (.3, .9)); t.lay(clamlet, sizes(r, 5 * area, .012, .3, .007, .022), 25, where); return t

def sea_shell(n):
    """Broken shell, mostly surf clam, that the swell has sorted out and left behind, with sand drifted into it."""
    t = Tile('SeaShell', n, 31); r = t.r; area = t.size ** 2; packed(t, .40); some = t.cloud(.8, .08); t.h += .0030 * t.cloud(.6, .08); where = np.clip(.85 + .22 * some, .42, 1)
    t.lay(shard, sizes(r, 9000 * area, .0054, .30, .003, .009), 32, where, (.1, .7)); t.lay(pebble, sizes(r, 240 * area, .0062, .35, .0035, .016), 33, where, (.25, .7)); t.lay(shard, sizes(r, 6200 * area, .0122, .28, .008, .021), 34, where, (.05, .7)); t.lay(shard, sizes(r, 150 * area, .013, .3, .008, .024), 35, where, (.1, .6), palette=[(60, .048, .050, .064), (25, .075, .070, .076), (15, .21, .20, .235)]); t.lay(clamlet, sizes(r, 80 * area, .014, .32, .008, .026), 36, where, (.1, .6)); t.lay(shard, sizes(r, 560 * area, .026, .25, .018, .046), 37, where, (.05, .6)); t.lay(shard, sizes(r, 3500 * area, .0045, .3, .003, .008), 38, where, (.0, .5))
    level = np.percentile(t.h[::9, ::9], 14) + .0010 * (t.cloud(.7, .05) - .35 * some) + .0004 * t.cloud(.03, .006); fill = level > t.h; h, c, on = t.grains(.00145, .0008, .0017, .0006, QUARTZ, 2); t.h = np.where(fill, level + h * .6, t.h); t.c = np.where(fill[..., None], np.where(on[..., None], c, t.pick(QUARTZ) * .7), t.c); t.s = np.where(fill, .28, t.s); t.solid = np.where(fill, 0, t.solid); return t

def sea_silt(n):
    """A film of silt in slack water: soft, dull, full of pellets, worm holes and trails, with flakes of dead weed."""
    t = Tile('SeaSilt', n, 41); r = t.r; area = t.size ** 2; t.h += .0024 * t.cloud(.7, .07) + .0009 * t.cloud(.09, .012) + .00006 * r.randn(n, n).astype(F); film = smooth(-.8, 1.5, t.cloud(.8, .02, 1.2)); t.c = .5 * t.pick(MUD) + .5 * t.pick(MUD, 2); mean = t.c.mean((0, 1)); t.c = lerp(mean, t.c, .55) * (1 + .09 * t.cloud(1.2, .08) + .06 * t.cloud(.06, .008))[..., None]; t.c = lerp(t.c, t.c * np.array((.92, .93, .76), F), film[..., None] * .7); t.s[:] = .22
    h, c, on = t.grains(.0034, .0007, .0024, .0008, MUD, 2, .11, 2.2); t.h += h; t.c = np.where(on[..., None], .5 * c + .5 * t.c * .85, t.c); cut = trails(t, 9, 42, .009, .0015); t.c *= (1 + .10 * cut)[..., None]
    dent(t, sizes(r, 26 * area, .022, .35, .010, .05), 43, .17, 0, hole=.0011); dent(t, sizes(r, 10 * area, .020, .35, .010, .04), 44, -.16, .05); t.lay(flake, sizes(r, 95 * area, .006, .5, .003, .020), 45, None, (.0, .4)); t.lay(shard, sizes(r, 26 * area, .0065, .45, .003, .020), 46, None, (.45, .98)); t.lay(clamlet, sizes(r, .8 * area, .013, .3, .008, .02), 47, None, (.4, .9)); return t

MAKE = {'SeaSand': (sea_sand, .020), 'SeaCoarse': (sea_coarse, .016), 'SeaShell': (sea_shell, .016), 'SeaSilt': (sea_silt, .016)}

def build(n=None, only=None):
    out = os.path.join(lvlib.OUT, 'seabed'); n = n or int(os.environ.get('LVN_SEABED_TEXELS', 8192))
    for name, (make, relief) in MAKE.items():
        if only is None or name in only: make(n).finish(out, relief)
