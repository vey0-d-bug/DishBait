"""The ground of Big Falls on the Humber: the river above, the falls, the fish ladder, the pool and the riffle below it, and what the bottom is made of.
The falls have their real size, about 3 m high and 87 m wide. Everything else is laid out for the game (see the map in the plan), not surveyed.
x runs east, z upstream (north), both from the middle of the map. y = 0 is the pool's level at normal water, 70 m3/s.
Usage: python bigfalls.py <heights.lvh> <bottom.bytes>. Needs numpy only."""
import os, struct, sys, types, zlib
import numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'blender'))
sys.modules.setdefault('openvdb', types.ModuleType('openvdb'))  # lvlib asks for Blender's openvdb, which nothing here uses
from lvlib import fbm, noise, F
from terrain import sdf_poly

SIZE, N = 256.0, 1025                      # a point every quarter metre
GRAVEL, COBBLE, BEDROCK = 3, 4, 5
LIP = 46.0                                 # the falls run across the map here
LADDER_X = (44.5, 49.5)                  # inside walls of the ladder, cut into the east bank
LADDER_WEIRS = (53.0, 49.25, 45.5, 41.75, 38.0)  # north edge of each step, all half a metre thick
LADDER_CREST = (2.65, 1.99, 1.33, .67, .01)      # sill of each notch: steps of about 0.7 m
BOULDER = (-5.7, 3.8, 2.4)
CREST = -1.07                              # bed at the head of the riffle. It sets the pool's level, and is tuned so that y = 0 is the level at 70 m3/s
SLOPE = .0105                              # of the riffle

def smooth(a, b, v): t = np.clip((v - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def curve(*p):  # one cubic Bezier of the plan's drawing, in metres
    p = np.array(p, float); t = np.linspace(0, 1, 14)[:, None]; q = (1 - t) ** 3 * p[0] + 3 * t * (1 - t) ** 2 * p[1] + 3 * t * t * (1 - t) * p[2] + t ** 3 * p[3]; return [((x - 360) / 5.287, (113 - y) / 5.287 + LIP) for x, y in q]
EAST = curve((590, 112), (612, 200), (600, 290), (580, 370)) + curve((580, 370), (566, 440), (540, 520), (520, 620))[1:]
WEST = curve((250, 620), (236, 540), (150, 470), (136, 380)) + curve((136, 380), (122, 290), (112, 200), (130, 112))[1:]
POOL = [(43.6, 52)] + EAST + [(31.5, -75), (34, -140), (-17, -140), (-19.5, -75)] + WEST + [(-43.6, 52)]
DEEP = curve((170, 128), (215, 110), (510, 110), (560, 128)) + curve((560, 128), (566, 190), (520, 262), (450, 292)) + curve((450, 292), (380, 318), (270, 300), (215, 256)) + curve((215, 256), (176, 222), (160, 170), (170, 128))
BAR = curve((133, 300), (175, 296), (212, 316), (226, 344)) + curve((226, 344), (234, 384), (206, 414), (158, 424)) + [(-46, -14), (-50, 10)]
ABOVE = [(43.6, 40), (47, 60), (52, 80), (50, 140), (-54, 140), (-52, 80), (-46, 60), (-43.6, 40)]

def clean(poly): return [p for i, p in enumerate(poly) if np.hypot(p[0] - poly[i - 1][0], p[1] - poly[i - 1][1]) > 1e-6]  # no point twice in a row
POOL, DEEP, BAR, ABOVE = map(clean, (POOL, DEEP, BAR, ABOVE))

def lip(x): return LIP + 2.0 * fbm(x / 13, x * 0, 0, 3, 501) + .7 * noise(x / 3.1, x * 0, 0, 502)

def height(x, z):
    x, z = np.asarray(x, F), np.asarray(z, F); up = z - lip(x)                       # metres upstream of the falls
    # ---- the pool and the riffle
    w = sdf_poly(x + .8 * fbm(x / 7, z / 7, 0, 3, 510), z + .8 * fbm(x / 7, z / 7, 0, 3, 511), POOL); deep = sdf_poly(x + 2 * fbm(x / 9, z / 9, 0, 3, 512), z + 2 * fbm(x / 9, z / 9, 0, 3, 513), DEEP)
    along = np.maximum(0, -56 - z); mid = 5.2 + (z + 50) * -.02                     # the riffle starts at z = -56; its deepest line lies right of the middle
    depth = 1.55 + 1.75 * smooth(-7, 9, deep) + .45 * smooth(4, 16, deep)
    tail = -CREST + .16 * np.cos(np.clip((x - mid - 3) / 22, -1.4, 1.4) * np.pi) + SLOPE * along; depth = depth + (tail - depth) * smooth(-14, -56, z)
    west = smooth(-6, -26, x) * smooth(-22, -32, z) * smooth(-56, -44, z); depth = depth - .30 * west   # the shelf where you stand waist deep at the tail
    depth = depth * smooth(-.4, 5.5 - 2.5 * smooth(20, 40, z), w)
    bar = sdf_poly(x + 1.2 * fbm(x / 6, z / 6, 0, 3, 514), z + 1.2 * fbm(x / 6, z / 6, 0, 3, 515), BAR); bed = -depth; bed = np.maximum(bed, np.minimum(.32 + .012 * bar, .32 + .115 * bar))                                 # the gravel bar, with a gentle beach
    ledge = smooth(33.5, 36.5, x + 1.1 * fbm(z / 5, x / 5, 0, 3, 516)) * smooth(12, 18, z) * smooth(33.5, 30, z); shelf = -.35 + .5 * smooth(36.5, 41, x) + .12 * fbm(x / 2.5, z / 2.5, 0, 3, 517); bed = np.where(ledge > 0, bed + (np.maximum(bed, shelf) - bed) * ledge, bed)  # the rock ledge under stand 2
    foot = .9 * smooth(3.5, 0, -up) * smooth(.35, -.25, fbm(x / 5, z / 4, 0, 3, 518)); bed = bed + foot * (up < 0)                                                                     # broken rock at the foot of the falls
    rough = .10 * fbm(x / 2.6, z / 2.6, 0, 3, 520) + .05 * fbm(x / .9, z / .9, 0, 2, 521); bed = bed + rough * smooth(0, 1.5, w)
    land = np.maximum(0, -w); bank = .22 * land + .9 * smooth(1, 7, land) + 1.6 * smooth(20, 44, z) * smooth(0, 3, land) + .5 * np.maximum(0, fbm(x / 8, z / 8, 0, 4, 530)) * smooth(1, 8, land); low = np.where(w > 0, bed, bank + bed * smooth(1, 0, land))
    # ---- the river above, held back by a sill of rock
    v = sdf_poly(x, z, ABOVE); crest = 2.60 + .24 * fbm(x / 8, x * 0, 0, 3, 503) + .09 * noise(x / 1.7, z / 1.7, 0, 504) + .10 * np.cos(x / 43.5 * np.pi / 2 * 2)
    crest = crest - .16 * np.exp(-((x + 14) / 5) ** 2) - .14 * np.exp(-((x - 20) / 4) ** 2) + .55 * np.exp(-((x + 27) / 1.6) ** 2) + .6 * np.exp(-((x - 7.5) / 1.3) ** 2)                # two tongues of stronger water, and two rocks that split the curtain
    river = 1.62 + .004 * np.maximum(0, up - 10) + .25 * fbm(x / 9, z / 9, 0, 3, 505); above = river + (crest - river) * smooth(8, .3, up)
    dry = np.maximum(0, -v); above = above * smooth(-1.5, 3, v) + (1 - smooth(-1.5, 3, v)) * (4.2 + .10 * dry + .6 * np.maximum(0, fbm(x / 8, z / 8, 0, 4, 531)))
    h = np.where(up > 0, above, low)
    # ---- boulders
    big = np.random.RandomState(11); rocks = [(*BOULDER, .95)] + [(big.uniform(-34, 36), big.uniform(-46, 26), big.uniform(.5, 1.25), None) for _ in range(46)] + [(big.uniform(-14, 26), big.uniform(-118, -60), big.uniform(.4, .9), None) for _ in range(40)]
    for cx, cz, r, top in rocks:
        d = np.hypot(x - cx, (z - cz) * 1.12) / (r * (1 + .16 * noise(x / 1.3 + cx, z / 1.3, 0, 540))); m = (d < 1) & (w > 0) & (bar < 0) & (up < -4); base = h[m]
        if m.any(): t = top if top is not None else base + r * .75; h[m] = np.maximum(base, base + (t - base) * np.sqrt(np.maximum(0, 1 - d[m] ** 2)) ** .8)
    # ---- the ladder: pools one below the other, each held by a wall with a notch
    x0, x1 = LADDER_X; inside = (x >= x0) & (x <= x1); wall = (x > x0 - 1.0) & (x < x1 + 1.5) & (z < LADDER_WEIRS[0] + .01) & (z > 36.0); h = np.where(wall, np.maximum(h, 3.75 - .07 * (LADDER_WEIRS[0] - z)), h)
    for k, z1 in enumerate(LADDER_WEIRS):
        south = LADDER_WEIRS[k + 1] if k + 1 < len(LADDER_WEIRS) else 34.0; crest_k = LADDER_CREST[k]; notch = np.abs(x - (x0 + (1.25 if k % 2 else x1 - x0 - 1.25))) < .76
        here = inside & (z <= z1) & (z >= z1 - .5); h = np.where(here, np.where(notch, crest_k, crest_k + .95), h)
        floor = (LADDER_CREST[k + 1] if k + 1 < len(LADDER_CREST) else -.5) - 1.0; h = np.where(inside & (z < z1 - .5) & (z > south), floor, h)
    inlet = (x > 40) & (x <= x1) & (z > 53.01) & (z < 60); h = np.where(inlet, np.minimum(h, 1.8 + 1.6 * smooth(58, 60.5, z) * smooth(46, 49, x)), h)                 # the river's way into it
    out = (x > 38) & (x <= x1) & (z > 34) & (z < 37.5); h = np.where(out, np.minimum(h, -1.5), h)                                                                            # and its mouth into the pool
    return h.astype(F)

def bottom(x, z, h):
    out = np.full(h.shape, COBBLE, np.uint8); up = z - lip(x); g = fbm(x / 8, z / 8, 0, 3, 550)
    bar = sdf_poly(x, z, BAR); out[(bar > -5) | ((z < -20) & (z > -58) & (g > -.1))] = GRAVEL; out[(up > -6 + 3 * g) & (up < 10)] = BEDROCK; out[(x > 33) & (z > 11)] = BEDROCK
    out[np.hypot(x - BOULDER[0], z - BOULDER[1]) < BOULDER[2] + .2] = BEDROCK; return out

def rows(j): a = np.linspace(-SIZE / 2, SIZE / 2, N, dtype=F); x, z = np.meshgrid(a, a[j:j + 65]); h = height(x, z); return h, bottom(x, z, h)

if __name__ == '__main__':
    from multiprocessing import Pool
    with Pool() as pool: h, m = map(np.concatenate, zip(*pool.map(rows, range(0, N, 65))))
    with open(sys.argv[1], 'wb') as f: f.write(struct.pack('<Iif', 0x3148564C, N, SIZE)); f.write(h.astype('<f4').tobytes())
    c = zlib.compressobj(9, zlib.DEFLATED, -15); data = c.compress(m.tobytes()) + c.flush(); open(sys.argv[2], 'wb').write(struct.pack('<Iif', 0x3142564C, N, SIZE) + data)
    print(f'Big Falls ground {h.min():.2f}..{h.max():.2f} m, bottom map {len(data)} bytes')
