"""Where the tide hardly moves over the reef's sand, from the current map. The seabed (Tools/blender/seabed.py) lays its silt there and lets the ripples fade.
Usage: python3 shelter.py <jersey.lvh>. Reads Resources/Water/jersey_flow.bytes and writes Tools/blender/jersey_shelter.bin. Needs numpy only.
Run it when wrecks move, after make.sh, and then build the seabed again. Silt and ripples change the current so little that one round is enough."""
import os, struct, sys, zlib
import numpy as np

root = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..')
b = open(sys.argv[1], 'rb').read(); _, n, size = struct.unpack_from('<Iif', b); h = np.frombuffer(b, '<f4', n * n, 12).reshape(n, n)
def bed(x, z):
    u, v = (x / size + .5) * (n - 1), (z / size + .5) * (n - 1); i, j = u.astype(int), v.astype(int); u, v = u - i, v - j; return (h[j, i] * (1 - u) + h[j, i + 1] * u) * (1 - v) + (h[j + 1, i] * (1 - u) + h[j + 1, i + 1] * u) * v

# The box round the wrecks out of the current map. Scripts/Water/FlowField.cs describes the file.
b = open(os.path.join(root, 'Assets/_Project/Resources/Water/jersey_flow.bytes'), 'rb').read(); d = zlib.decompress(b[4:], -15); _, m, ox, oy, oz, sx, sy, sz, nx, ny, nz = struct.unpack_from('<fi6f3i', d); at = 44 + 2 * 4 * m * m; k = nx * ny * nz
def box():
    global at; out = np.empty((k, 4), np.float32)
    for c in range(4): g = np.frombuffer(d, np.uint8, k, at).astype(np.int32) | np.frombuffer(d, np.uint8, k, at + k).astype(np.int32) << 8; out[:, c] = np.cumsum((g >> 1) ^ -(g & 1)).astype(np.int16) / 8000.; at += 2 * k
    return out.reshape(nz, ny, nx, 4)
flood, ebb = box(), box()

# How hard the water rubs on the sand: its speed and swirl 1 to 2 m up, with the usual slowing towards the bottom taken out, against the middle of the reef's square.
xs, zs = ox + (np.arange(nx) + .5) * sx / nx, oz + (np.arange(nz) + .5) * sz / nz; X, Z = np.meshgrid(xs, zs); y0 = bed(X, Z); K, I = np.indices(y0.shape); rub = 0
for f in (flood, ebb):
    t = 0
    for up in (1., 1.5, 2.): y = (y0 + up - oy) / (sy / ny) - .5; j = np.clip(y.astype(int), 0, ny - 2); w = (y - j)[..., None]; v = f[K, j, I] * (1 - w) + f[K, j + 1, I] * w; t = t + (v[..., 0] ** 2 + v[..., 2] ** 2 + 1.35 * v[..., 3] ** 2) / np.log(up / .005) ** 2
    rub = rub + t / np.median(t) / 2
g = np.exp(-np.arange(-5, 6) ** 2 / (2 * 1.2 ** 2)); g /= g.sum(); p = np.pad(rub, 5, 'edge')
for ax in (0, 1): p = np.apply_along_axis(lambda a: np.convolve(a, g, 'same'), ax, p)
s = p[5:-5, 5:-5]; assert nx == nz
open(os.path.join(root, 'Tools/blender/jersey_shelter.bin'), 'wb').write(struct.pack('<iff', nx, xs[0], zs[0]) + np.clip(s / 2 * 255, 0, 255).astype(np.uint8).tobytes()); print('shelter', nx, 'by', nz, 'cells, a tenth of the reef gets less than %.2f of the usual rub' % np.percentile(s, 10))
