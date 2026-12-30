"""What the bottom is made of, for the Jersey reef. Reads the same noise that paints the sand (Tools/blender/terrain.py), so a shell patch you see is a shell patch the sinker feels.
Usage: python bottom.py <out.bytes>. Needs numpy only."""
import os, struct, sys, types, zlib
import numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'blender'))
sys.modules.setdefault('openvdb', types.ModuleType('openvdb'))  # lvlib asks for Blender's openvdb, which nothing here uses
import terrain as t

SILT, SAND, GRAVEL, BEDROCK = 1, 2, 3, 5
SIZE, N = 2400.0, 1601  # the grid of jersey.lvh

def rows(x, z):
    h = t.height('jersey', x, z); layer = t.splat('jersey', x, z, h, np.ones_like(h)); out = np.full(h.shape, SAND, np.uint8)
    out[(layer[..., 2] > .069) & (h < -8)] = GRAVEL           # the shell and gravel patches, where they are at least half as strong as they get
    out[(x < t.JERSEY_SHORE - 40) & (h < -.3)] = SILT         # inlet and bay behind the beach
    out[(x > -1005) & (x < -743) & ((np.abs(z - 52) < 5) | (np.abs(z - 188) < 5))] = BEDROCK  # the two jetties
    return out

a = np.linspace(-SIZE / 2, SIZE / 2, N, dtype=np.float32); x, z = np.meshgrid(a, a)
m = np.concatenate([rows(x[i:i + 200], z[i:i + 200]) for i in range(0, N, 200)])
c = zlib.compressobj(9, zlib.DEFLATED, -15); data = c.compress(m.tobytes()) + c.flush()
open(sys.argv[1], 'wb').write(struct.pack('<Iif', 0x3142564C, N, SIZE) + data)
near = m[(np.abs(z) < 80) & (np.abs(x) < 80)]; print('bottom map', len(data), 'bytes. Reef: sand %.0f%%, gravel %.0f%%' % (100 * (near == SAND).mean(), 100 * (near == GRAVEL).mean()))
