"""
The real ground from Barnegat Inlet to Barnegat Light Reef, New Jersey: 10 km square with a height every 4 m, and coarser land beyond it. barnegat_make.py made it from public surveys.
x runs east and z north from the middle of the reef's wrecks, metres; heights are metres above mean sea level.
"""
import os, struct, zlib
import numpy as np

F = np.float32
EAST, NORTH = 583370., 4401190.        # the middle of the wrecks in UTM zone 18 north, NAD83: 39.7553 N, 74.0267 W
WEST, SOUTH, CELL, N = -8000., -5200., 4., 2501; SIZE = CELL * (N - 1); CENTRE = (WEST + SIZE / 2, SOUTH + SIZE / 2)
FAR_WEST, FAR_SOUTH, FAR_CELL, FAR_NX, FAR_NZ = -13800., -15000., 40., 291, 751
LOW = .36                              # low tide lies this far below mean sea level; high tide reaches as far above
# The crests of the two jetties, from land to sea. The last piece of the north one lies under water, and boats have died on it.
NORTH_JETTY, SOUTH_JETTY = ((-6300, 1130), (-5960, 810), (-5650, 475), (-5490, 330)), ((-6600, 790), (-5648, 12))
_got = None

def grids():
    """Heights inside the square, and of the coarse land beyond it. Rows go north."""
    global _got
    if _got is None:
        b = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'barnegat.bin'), 'rb').read(); magic, n, nx, nz = struct.unpack_from('<IiII', b); assert magic == 0x31474E42 and (n, nx, nz) == (N, FAR_NX, FAR_NZ); d = np.frombuffer(zlib.decompress(b[16:]), np.uint8); at = 0; out = []
        for r, c in ((n, n), (nz, nx)): k = r * c; u = d[at:at + k].astype(np.int32) | d[at + k:at + 2 * k].astype(np.int32) << 8; at += 2 * k; out.append((np.cumsum(((u >> 1) ^ -(u & 1)).reshape(r, c), 1).astype(np.int16) / F(100)).astype(F))
        _got = tuple(out)
    return _got

def flat(x, z):
    """Height by straight lines between the survey's points, as Bathymetry.HeightAt has it on the big map."""
    h = grids()[0]; u = np.clip((x - WEST) / CELL, 0, N - 1.001); v = np.clip((z - SOUTH) / CELL, 0, N - 1.001); i, j = u.astype(np.int32), v.astype(np.int32); u, v = u - i, v - j
    return ((h[j, i] * (1 - u) + h[j, i + 1] * u) * (1 - v) + (h[j + 1, i] * (1 - u) + h[j + 1, i + 1] * u) * v).astype(F)

def smooth_(x, z):
    """The same without the creases (Catmull and Rom's curves), for ground that is drawn finer than the survey."""
    h = grids()[0]; u = np.clip((x - WEST) / CELL, 1, N - 2.001); v = np.clip((z - SOUTH) / CELL, 1, N - 2.001); i, j = u.astype(np.int32), v.astype(np.int32); u, v = (u - i).astype(F), (v - j).astype(F)
    w = lambda t: (((2 - t) * t - 1) * t / 2, ((3 * t - 5) * t * t + 2) / 2, ((4 - 3 * t) * t + 1) * t / 2, (t - 1) * t * t / 2); a, b = w(u), w(v); return sum(b[q] * sum(a[p] * h[j + q - 1, i + p - 1] for p in range(4)) for q in range(4)).astype(F)
