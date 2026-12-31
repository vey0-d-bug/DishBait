"""python3 seabed_check.py [GeneratedRaw]: is the Jersey sea floor still what everything else was built for? Run it after any change of shape or of what lies where.
It checks the depths, that every wreck rests at the height it always had, and that the shares of the four kinds of bottom add up. With a folder it also checks the files made from them."""
import sys, os, math, struct, types
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); sys.modules.setdefault('openvdb', types.ModuleType('openvdb'))
import numpy as np
import seabed, terrain
from lvlib import F

# Where the wrecks have rested since the reef got its real ground. The current map, the sonar's shapes and the fish all count on it.
REST = [-16.469, -16.204, -16.537, -16.421, -16.596, -16.255, -16.516, -16.185, -16.366, -16.544]
bad = 0
def say(ok, text): global bad; bad += not ok; print(('ok   ' if ok else 'BAD  ') + text, flush=True)

n, size = 1601, 2400.; a = np.linspace(-size / 2, size / 2, n, dtype=F); k = np.abs(a) < 135; s = a[k]; H = terrain.height('jersey', *np.meshgrid(s, s))
def sample(h, lo, step, x, z): u, v = (x - lo) / step, (z - lo) / step; i, j = int(u), int(v); u -= i; v -= j; return (h[j, i] * (1 - u) + h[j, i + 1] * u) * (1 - v) + (h[j + 1, i] * (1 - u) + h[j + 1, i + 1] * u) * v
for r, lo, hi, mean in ((60, 49.3, 55, 51.5), (100, 49, 55, 51.4), (130, 49, 55, 51.4)):
    d = -H[np.ix_(np.abs(s) <= r, np.abs(s) <= r)] * 3.28084; say(d.min() > lo and d.max() < hi and abs(d.mean() - mean) < .6, f'depth within {r} m of the middle: {d.min():.1f} to {d.max():.1f} ft, {d.mean():.1f} on average')
rest = [min(sample(H, s[0], 1.5, w[0] + math.sin(math.radians(w[2])) * i, w[1] + math.cos(math.radians(w[2])) * i) for i in range(-7, 8)) for w in seabed.REEF]
say(max(abs(p - q) for p, q in zip(rest, REST)) < .004, 'wrecks rest at ' + ', '.join(f'{p:.3f}' for p in rest)); g = np.arange(-60, 60, .25, dtype=F); W = seabed.over(lambda x, z: seabed.weights(seabed.ground(x, z)), g, g); say(abs(W.sum(-1) - 1).max() < 1e-4 and W.min() >= 0, 'shares add up; round the wrecks: ' + ', '.join(f'{t} {100 * v:.0f}%' for t, v in zip(('fine sand', 'coarse sand', 'shell', 'silt'), W.mean((0, 1)))))

if len(sys.argv) > 1:
    raw = sys.argv[1]
    def field(p): b = open(p, 'rb').read(); m, sz = struct.unpack_from('<if', b, 4); return np.frombuffer(b, '<f4', m * m, 12).reshape(m, m), sz
    h, sz = field(f'{raw}/world/jersey.lvh'); i = np.nonzero(k)[0]; say(abs(h[np.ix_(i, i)] - H).max() < 1e-4, 'jersey.lvh is the shape this code makes'); q, qs = field(f'{raw}/world/jersey_sand.lvh'); e = qs / (len(q) - 1); c = h[::1]; r = np.random.RandomState(1); p = r.uniform(-95, 95, (4000, 2)); d = np.array([sample(q, -qs / 2, e, x, z) - sample(h, -sz / 2, sz / (len(h) - 1), x, z) for x, z in p]); say(abs(d.mean()) < .02 and np.percentile(abs(d), 99) < .30, f'jersey_sand.lvh follows it: {d.mean() * 100:+.1f} cm on average, 99% within {np.percentile(abs(d), 99) * 100:.0f} cm')
    worst = {}; tiles = [f for f in sorted(os.listdir(f'{raw}/meshes/terrain')) if f.startswith('jersey_near_')]
    for f in tiles[::max(1, len(tiles) // 60)]:
        b = open(f'{raw}/meshes/terrain/{f}', 'rb').read(); nv, = struct.unpack_from('<i', b, 4); v = np.frombuffer(b, '<f4', nv * 3, 16).reshape(-1, 3); m = int(math.sqrt(nv)); m = next(m for m in range(m, 0, -1) if m * m + 4 * (m - 1) == nv); v = v[:m * m:7]; x, z = v[:, 0], v[:, 2]; keep = (abs(x) < 99.9) & (abs(z) < 99.9); x, z, y = x[keep], z[keep], v[keep, 1]; u, w = (x + qs / 2) / e, (z + qs / 2) / e; i, j = np.floor(u).astype(int), np.floor(w).astype(int); u -= i; w -= j; y2 = (q[j, i] * (1 - u) + q[j, i + 1] * u) * (1 - w) + (q[j + 1, i] * (1 - u) + q[j + 1, i + 1] * u) * w; l = f[-5]; worst.setdefault(l, []).append(np.percentile(abs(y - y2), 99) * 1000)
    say(len(tiles) == 817 and max(worst['0']) < 20, f'{len(tiles)} tile files; 99% of the points lie within ' + ', '.join(f'{max(v):.0f} mm (version {l})' for l, v in sorted(worst.items())) + ' of the sand that sinkers and fish touch')
    import seasand, zlib
    def colour(p):        # average of a picture that seasand.png wrote, linear, from every 16th row
        b = open(p, 'rb').read(); w, h = struct.unpack_from('>2I', b, 16); d = b''; o = 8
        while o < len(b): l, = struct.unpack_from('>I', b, o); d += b[o + 8:o + 8 + l] if b[o + 4:o + 8] == b'IDAT' else b''; o += 12 + l
        r = np.frombuffer(zlib.decompress(d), np.uint8).reshape(h, 1 + 3 * w)[::16, 1:].reshape(-1, w, 3); c = np.cumsum(r, 1, dtype=np.uint8) / 255.; return w, np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4).mean((0, 1), dtype=np.float64)
    from concurrent.futures import ThreadPoolExecutor
    with ThreadPoolExecutor(4) as pool: got = dict(zip(seasand.MEAN, pool.map(lambda n: colour(f'{raw}/seabed/T_{n}_Albedo.png'), seasand.MEAN)))
    say(all(abs(c / np.array(seasand.MEAN[n]) - 1).max() < .04 for n, (_, c) in got.items()), 'colours as the reports have them: ' + ', '.join(f'{n} {c[0]:.3f} {c[1]:.3f} {c[2]:.3f} ({w} px)' for n, (w, c) in got.items()))
    if os.path.exists(f'{raw}/scatter/jersey_floor.txt'):
        L = [l.split(' ') for l in open(f'{raw}/scatter/jersey_floor.txt')]; total = len(L); names = {t[0] for t in L}; L = L[::9]; o = np.array([float(t[2]) - sample(q, -qs / 2, e, float(t[1]), float(t[3])) for t in L]); say(np.percentile(o, .5) > -.10 and np.percentile(o, 99.5) < .06, f'{total} things of {len(names)} kinds on the sand, from {np.percentile(o, .5) * 100:+.1f} to {np.percentile(o, 99.5) * 100:+.1f} cm'); lost = [t for t in names if not os.path.exists(f'{raw}/meshes/seabed/{t}_LOD1.lvm')]; say(not lost, 'every one of them has a model' + (': not ' + ', '.join(lost) if lost else ''))
print('all right' if not bad else f'{bad} wrong'); sys.exit(1 if bad else 0)
