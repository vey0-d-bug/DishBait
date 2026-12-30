"""What the bottom is made of, for the Jersey reef. Asks the same rules that shape and paint the sand (Tools/blender/seabed.py), so a shell bed you see is a shell bed the sinker feels.
Usage: python bottom.py <out.bytes>. Needs numpy only."""
import os, struct, sys, types, zlib
import numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'blender'))
sys.modules.setdefault('openvdb', types.ModuleType('openvdb'))  # lvlib asks for Blender's openvdb, which nothing here uses
import seabed as s
import terrain as t

SILT, SAND, GRAVEL, BEDROCK = 1, 2, 3, 5
SIZE, N = 2400.0, 1601  # the grid of jersey.lvh

def kind(x, z):
    h = t.height('jersey', x, z); w = s.weights(s.ground(x, z, False)); out = np.full(h.shape, SAND, np.uint8); deep = h < -8
    out[deep & (w[..., s.COARSE] + w[..., s.SHELL] > .42)] = GRAVEL      # coarse sand with pea gravel, and beds of broken shell: a sinker ticks over them
    out[deep & (w[..., s.SILT] > .42)] = SILT                            # the film in the slack water behind the wrecks
    out[(x < t.JERSEY_SHORE - 40) & (h < -.3)] = SILT                    # inlet and bay behind the beach
    out[(x > -1005) & (x < -743) & ((np.abs(z - 52) < 5) | (np.abs(z - 188) < 5))] = BEDROCK  # the two jetties
    return out

a = np.linspace(-SIZE / 2, SIZE / 2, N, dtype=np.float32); m = s.over(kind, a, a)
c = zlib.compressobj(9, zlib.DEFLATED, -15); data = c.compress(m.tobytes()) + c.flush()
open(sys.argv[1], 'wb').write(struct.pack('<Iif', 0x3142564C, N, SIZE) + data)
x, z = np.meshgrid(a, a); near = m[(np.abs(z - 13) < 45) & (np.abs(x - 5) < 45)]; far = m[(np.abs(z) < 100) & (np.abs(x) < 100)]
print('bottom map', len(data), 'bytes.', '; '.join('%s: sand %.0f%%, gravel and shell %.0f%%, silt %.0f%%' % (n, *(100 * (q == k).mean() for k in (SAND, GRAVEL, SILT))) for n, q in (('Round the wrecks', near), ('Whole reef', far))))
