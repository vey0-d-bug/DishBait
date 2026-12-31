"""Makes barnegat.bin, the real ground of Barnegat Inlet and Barnegat Light Reef, out of two public surveys. The game never needs this file, only what it writes.
Usage: python barnegat_make.py <survey.npz>. Needs numpy and scipy.

survey.npz holds two grids of 4 m cells in UTM 18N (NAD83), metres above NAVD88, which is mean sea level here to a centimetre or two (NOAA station 8533615, Barnegat Inlet):
  z     NOAA National Bathymetric Source, BlueTopo tiles BH4XB5F4, BH4XB5F5, BH4XC5F2, BH4XC5F4, BH4XC5F5, BH4XD5F4 and BH4XD5F5 of 2026-12-21 (noaa-ocs-nationalbathymetry-pds on Amazon S3)
  c     the survey that each of those depths comes from
  land  USGS lidar NJ_South_Jersey_Lidar_2018_B18_FEMA, tiles x57y440 and x57y441 (prd-tnm on Amazon S3)
"""
import os, struct, sys, zlib
import numpy as np
from scipy.ndimage import binary_dilation, gaussian_filter, label, map_coordinates, zoom
import barnegat as b

W0, N0, R = 569500., 4407500., 4.      # west and north edge of the survey grid, and its cell
g = np.load(sys.argv[1]); z, land, src = (g[k].astype(np.float64) for k in ('z', 'land', 'c')); step = lambda e0, e1, t: (lambda q: q * q * (3 - 2 * q))(np.clip((t - e0) / (e1 - e0), 0, 1))

# Two surveys that don't agree meet in a cliff. Where the step is over 60 cm, the ground is stretched across it instead.
cliff = np.zeros(z.shape, bool)
for ax in (0, 1):
    d = np.abs(np.diff(z, axis=ax)); s = np.diff(src, axis=ax) != 0; m = (d > .6) & s & ~(d != d); p = np.zeros(z.shape, bool); p[tuple(slice(0, n) for n in m.shape)] = m; cliff |= p
east = np.arange(z.shape[1]) * R + W0 - b.EAST; offshore = (east[None] > -6700) & (np.nan_to_num(land, nan=-9) < 0); north = (N0 - (np.arange(z.shape[0]) + .5) * R - b.NORTH)[:, None]; offshore &= ~((north > -250) & (east[None] < -5380))      # round the jetties a step is a jetty
gap = binary_dilation(cliff & offshore, iterations=28) & offshore & np.isfinite(z)
print('cliffs between surveys: %d cells, %d stretched' % ((cliff & offshore).sum(), gap.sum()))
def stretch(a, hole):       # the smoothest ground that joins what lies round the hole: coarse grids first
    a = np.where(hole, np.nan, a); lv = [a]
    while min(lv[-1].shape) > 40: q = lv[-1]; q = np.pad(q, ((0, q.shape[0] % 2), (0, q.shape[1] % 2)), 'edge'); s = np.stack([q[i::2, j::2] for i in (0, 1) for j in (0, 1)]); n = np.isfinite(s).sum(0); lv.append(np.where(n > 0, np.nansum(s, 0) / np.maximum(n, 1), np.nan))
    f = np.nan_to_num(lv[-1], nan=np.nanmean(lv[-1]))
    for q in lv[-2::-1]:
        f = np.kron(f, np.ones((2, 2)))[:q.shape[0], :q.shape[1]]; free = ~np.isfinite(q); f = np.where(free, f, q)
        for _ in range(40): p = np.pad(f, 1, 'edge'); f = np.where(free, (p[2:, 1:-1] + p[:-2, 1:-1] + p[1:-1, 2:] + p[1:-1, :-2]) / 4, f)
    return f
box = np.s_[:, 1600:]; z[box] = np.where(gap[box], stretch(np.where(np.isfinite(z[box]), z[box], land[box]), gap[box]), z[box])

# Offshore the depths are points up to 100 m apart, joined by flat triangles. The sea leaves no such creases.
deep = np.isfinite(z) & (east[None] > -5450); f = np.nan_to_num(np.where(np.isfinite(z), z, land)); soft = gaussian_filter(f, 28 / R); t = step(-5450, -4900, east)[None] * step(-3, -5, f); z = np.where(deep, f + (soft - f) * t, z)
near = step(1400, 700, np.hypot(east[None], (N0 - np.arange(z.shape[0]) * R - b.NORTH)[:, None])); z = np.where(deep, z + (gaussian_filter(np.nan_to_num(z), 44 / R) - z) * near, z)      # the reef's own survey is coarser still
h = np.where(np.isfinite(land), land, -9.); w = np.where(np.isfinite(z), step(0, .5, h), 1.); h = np.where(np.isfinite(land) | np.isfinite(z), np.nan_to_num(z) * (1 - w) + h * w, np.nan)

def sample(e, n): return map_coordinates(np.nan_to_num(h, nan=-1.), [(N0 - n) / R - .5, (e - W0) / R - .5], order=1, mode='nearest')
a = np.arange(b.N) * b.CELL; X, Z = np.meshgrid(b.WEST + a, b.SOUTH + a); H = sample(X + b.EAST, Z + b.NORTH)

lerp = lambda line, c, t: line[0][c] + (line[-1][c] - line[0][c]) * t
# A boat has to get out. The real way through is 10 ft deep at mean tide but has 8 or 9 ft in places at low tide: there a lane 60 m wide is dredged to 10 ft.
from scipy.sparse import coo_matrix; from scipy.sparse.csgraph import dijkstra
at = lambda x, zz: (int(round((zz - b.SOUTH) / b.CELL)), int(round((x - b.WEST) / b.CELL))); need = 3.05 + b.LOW; i0, j0 = at(-7000, -300); i1, j1 = at(-4600, 1200); S = H[i0:i1:2, j0:j1:2]; ny, nx = S.shape; idx = np.arange(ny * nx).reshape(ny, nx); cost = .02 + np.maximum(0, gaussian_filter(S, 2) + need + .5) ** 2 * 8
jx, jz = X[i0:i1:2, j0:j1:2], Z[i0:i1:2, j0:j1:2]; t = np.clip(((jx - b.NORTH_JETTY[0][0]) * (b.NORTH_JETTY[-1][0] - b.NORTH_JETTY[0][0]) + (jz - b.NORTH_JETTY[0][1]) * (b.NORTH_JETTY[-1][1] - b.NORTH_JETTY[0][1])) / sum((p - q) ** 2 for p, q in zip(b.NORTH_JETTY[0], b.NORTH_JETTY[-1])), 0, 1); cost += 1e4 * (np.hypot(jx - lerp(b.NORTH_JETTY, 0, t), jz - lerp(b.NORTH_JETTY, 1, t)) < 45)      # not over the sunken end of the north jetty
E = [(idx[:-1], idx[1:], cost[:-1] + cost[1:]), (idx[:, :-1], idx[:, 1:], cost[:, :-1] + cost[:, 1:]), (idx[:-1, :-1], idx[1:, 1:], 1.414 * (cost[:-1, :-1] + cost[1:, 1:])), (idx[:-1, 1:], idx[1:, :-1], 1.414 * (cost[:-1, 1:] + cost[1:, :-1]))]
p, q, v = (np.concatenate([e[k].ravel() for e in E]) for k in range(3)); go = lambda x, zz: int((at(x, zz)[0] - i0) // 2 * nx + (at(x, zz)[1] - j0) // 2); _, came = dijkstra(coo_matrix((v, (p, q)), (ny * nx, ny * nx)).tocsr(), False, go(-6800, 880), return_predecessors=True); k = go(-4700, 400); way = []
while k >= 0: way.append((b.WEST + (j0 + 2 * (k % nx)) * b.CELL, b.SOUTH + (i0 + 2 * (k // nx)) * b.CELL)); k = came[k]
P = np.array(way); P = np.stack([gaussian_filter(P[:, c], 8, mode='nearest') for c in (0, 1)], 1); far = np.full(H.shape, 1e9); Xs, Zs = X[i0:i1, j0:j1], Z[i0:i1, j0:j1]; d = np.min([np.hypot(Xs - x, Zs - zz) for x, zz in P[::3]], 0); old = H[i0:i1, j0:j1].copy(); new = np.minimum(old, -(need + .25) + 3 * step(30, 90, d) + 20 * step(80, 120, d)); H[i0:i1, j0:j1] = new
low = H < -need; lab, _ = label(low); print('dredged %.0f m3, %.1f m at most' % ((old - new).sum() * 16, (old - new).max()), '; 10 ft of water at low tide from the lighthouse to the reef:', lab[at(-6800, 880)] == lab[at(0, 0)] > 0)

# The same coast much coarser, for what lies beyond the square. Past the last survey the shore goes on as it was, bent the way it runs.
xs = b.FAR_WEST + np.arange(b.FAR_NX) * b.FAR_CELL; zs = b.FAR_SOUTH + np.arange(b.FAR_NZ) * b.FAR_CELL; X, Z = np.meshgrid(xs, zs); lo, hi = -11100., 6200.; over = np.where(Z > hi, Z - hi, np.where(Z < lo, Z - lo, 0)); XX, ZZ = X - over * np.where(Z > hi, .115, .52), np.clip(Z, lo, hi)
f = np.where(np.isfinite(h), h, np.where(east[None] < -9000, -1.2, -12.)); f[-int((-11190 - (4384500 - b.NORTH)) / R):] = np.where(np.isfinite(h[-1375:]), h[-1375:], -12.); h = gaussian_filter(f, 2.5); F = sample(XX + b.EAST, ZZ + b.NORTH)

def pack(a): q = np.round(a * 100).astype(np.int16); d = np.diff(q, axis=1, prepend=np.int16(0)); u = ((d << 1) ^ (d >> 15)).astype(np.uint16); return (u & 255).astype(np.uint8).tobytes() + (u >> 8).astype(np.uint8).tobytes()
out = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'barnegat.bin'); data = zlib.compress(pack(H) + pack(F), 9); open(out, 'wb').write(struct.pack('<IiII', 0x31474E42, b.N, b.FAR_NX, b.FAR_NZ) + data); print('barnegat.bin %.1f MB, %.1f to %.1f m' % (len(data) / 1e6, H.min(), H.max()))
