"""
What stands on the ground of barnegat.py: the inlet's two jetties, Barnegat Lighthouse, the houses of Barnegat Light on the streets that the survey shows, the shrubs of the dunes and the buoys of the chart.
Also says what covers the land where. Buoys: NOAA's electronic chart; the Coast Guard moves them when the sand moves.
"""
import math, os
import numpy as np
import barnegat as b, lvlib
from lvlib import *

LIGHTHOUSE = (-6806., 775.)
# What boats steer by: east, north, look, number. Red to starboard when coming in from the sea.
BUOYS = [(-4274, -1115, 'BuoyLitGreen', '1'), (-4121, -877, 'BuoyNun', '2'), (-4657, -766, 'BuoyCan', '3'), (-4603, -578, 'BuoyLitRed', '4'), (-5948, 610, 'BuoyLitGreen', '9'), (-5420, 475,
         'BuoyDanger', 'A'), (-5345, 375, 'BuoyDanger', 'B'), (-6357, 953, 'BuoyLitGreen', '11'), (-6452, 1149, 'BuoyLitRed', '12'), (-6942, 845, 'BuoyLitRed', '14'), (-7095, 833, 'BuoyNun', '16'),
         (-7128, 675, 'BuoyCan', '17'), (-7298, 919, 'BuoyNun', '18'), (-7704, 1206, 'BuoyCan', '19'), (-7449, 1108, 'BuoyNun', '20'), (-7733, 1428, 'BuoyCan', '21'), (-7634, 1410, 'BuoyNun', '22'),
         (-7582, 1988, 'BuoyNun', '24'), (-7673, 1904, 'BuoyCan', '25'), (-7711, 2369, 'BuoyLitRed', '26'), (-7796, 2327, 'BuoyCan', '27'), (-7746, 2930, 'BuoyNun', '28'), (-7961, 3225, 'BuoyCan',
         '29'), (-7951, 3317, 'BuoyLitRed', '30'), (-3581, -2027, 'BuoySea', 'BI'), (-7822, 2916, 'BuoyCan', '27A')]
# The town ends at this line of old dunes; between it and the sea nobody may build.
DUNES = [(-6790, 700), (-6700, 420), (-6650, 250), (-6610, 0), (-6620, -300), (-6830, -580), (-7000, -760), (-7180, -960), (-7330, -1200), (-7450, -1500), (-7640, -2000), (-7820, -2400), (-8000, -2790)]
TURN = math.radians(24.5); ALONG, ACROSS = (-math.sin(TURN), -math.cos(TURN)), (math.cos(TURN), -math.sin(TURN)); BOULEVARD = (-6900., 150.)       # the main road runs south by west, the streets cross it
STREETS = [-238, -140, -44, 54, 150, 250, 346, 440, 540, 638, 734, 832] + [832 + 97.3 * i for i in range(1, 26)]
_line = None

def sea(z):
    """Where the beach meets the ocean, by northing: the easternmost land."""
    global _line
    if _line is None:
        near, far = b.grids(); zs = b.FAR_SOUTH + b.FAR_CELL * np.arange(b.FAR_NZ); xs = np.empty(len(zs))
        for k, q in enumerate(zs):
            j = int(round((q - b.SOUTH) / b.CELL)); found = None
            if 0 <= j < b.N: i = np.nonzero(near[j] > .3)[0]; found = b.WEST + b.CELL * i[-1] if len(i) else None
            if found is None: i = np.nonzero(far[k] > .3)[0]; found = b.FAR_WEST + b.FAR_CELL * i[-1] if len(i) else b.FAR_WEST
            xs[k] = found
        (ax, az), (bx, bz) = b.SOUTH_JETTY; k = (zs > bz) & (zs < az); xs[k] = np.interp(zs[k], [bz, az], [bx, ax]); k = (zs >= az) & (zs < 1160); xs[k] = np.interp(zs[k], [az, 1160], [ax, -5985]); _line = zs, xs
    return np.interp(z, *_line).astype(F)

def cover(x, z, h):
    """Shares of sand, green, gravel yards and mud."""
    n1, n2 = fbm(x / 60, z / 60, 0, 4, 501), fbm(x / 13, z / 13, 0, 4, 502); off = sea(z) - x      # metres in from the ocean
    beach = 1 - smooth(95, 150, off + 45 * n1); beach = beach * (1 - smooth(2.6, 3.6, h + .9 * n2)); inlet = smooth(330, 420, z) * smooth(1500, 1350, z) * (1 - smooth(.9, 1.6, h + .5 * n1)); beach = np.maximum(beach, inlet)
    land = smooth(.25, .6, h + .12 * n2); green = land * (1 - beach) * (.45 + .55 * smooth(-.35, .10, n2 + .5 * n1)); yard = town(x, z, h) * (.25 + .6 * smooth(-.1, .25, n2)); mud = smooth(130, 260, off) * smooth(-.1, -.5, h) * smooth(-4.5, -3, h)
    w = np.stack([np.zeros_like(h), green * (1 - yard), land * yard, mud], -1); w[..., 0] = np.maximum(0, 1 - w.sum(-1)); return w.astype(F)

def town(x, z, h):
    """1 where the houses of the island stand."""
    P = np.array(DUNES[::-1], float); edge = np.interp(z, P[:, 1], P[:, 0]); return (smooth(0, 14, edge - x) * smooth(440, 415, z) * (z > -3000) * np.where(z > -850, x > -7330, 1) * (h > .55)).astype(F)

def layout():
    """GeneratedRaw/scatter/jersey_coast.txt: model, x, y, z, yaw, size. SceneForge puts them there."""
    r = np.random.RandomState(12); out = []; at = lambda x, z: float(b.flat(np.array([x], F), np.array([z], F))[0]); put = lambda n, x, y, z, yaw, s=1.: out.append((n, x, y, z, yaw % 360, s))
    for line in (b.NORTH_JETTY, b.SOUTH_JETTY):
        P = np.array(line, float); D = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(P, axis=0).T))]); n = int(round(D[-1] / 28))
        for i in range(n):
            s = (i + .5) * D[-1] / n; x, z = (np.interp(s, D, P[:, c]) for c in (0, 1)); e = [np.interp(min(s + 1, D[-1]), D, P[:, c]) - np.interp(s - 1, D, P[:, c]) for c in (0, 1)]; top = max(at(x + dx, z + dz) for dx in (-4, 0, 4) for dz in (-4, 0, 4)); put(f'Jetty{i % 2}', x, top - .75, z, math.degrees(math.atan2(e[0], e[1])) + 180 * r.randint(2))
    put('Lighthouse', *(lambda x, z: (x, max(at(x, z), 1.6), z))(*LIGHTHOUSE), 40)
    for x, z, look_, _ in BUOYS:
        if at(x, z) > -1.6: q = [(math.hypot(dx, dz), x + dx, z + dz) for dx in range(-300, 301, 12) for dz in range(-300, 301, 12) if at(x + dx, z + dz) < -2.2]; _, x, z = min(q)      # the sand has moved since the chart
        put(look_, x, 0, z, r.uniform(0, 360))
    # Houses in two rows along every street, turned to it.
    count = 0
    for k, u in enumerate(STREETS):
        for v in np.arange(-760, 420, 16.2):
            for s in (-1, 1):
                if abs(v) < 15 or r.rand() < .09: continue
                a, c = u + s * r.uniform(20, 24), v + r.uniform(-1.3, 1.3); x, z = BOULEVARD[0] + ALONG[0] * a + ACROSS[0] * c, BOULEVARD[1] + ALONG[1] * a + ACROSS[1] * c
                if x < b.WEST + 12: continue
                X, Z = np.meshgrid([x - 9, x, x + 9], [z - 9, z, z + 9]); h = b.flat(X.astype(F), Z.astype(F))
                if h.min() < .75 or h.max() > 5.2 or town(np.array([x], F), np.array([z], F), h[1:2, 1])[0] < .5: continue
                put(f'BeachHouse{r.randint(4)}', x, float(h.min()) + .1, z, math.degrees(math.atan2(-ALONG[0] * s, -ALONG[1] * s)) + r.uniform(-2, 2), r.uniform(.92, 1.15)); count += 1
    # Bayberry, beach plum and holly, bent by the wind, in the dunes and in the two parks.
    n = 90000; x, z = r.uniform(-7990, -5600, n).astype(F), r.uniform(-3000, 4790, n).astype(F); h = b.flat(x, z); w = cover(x, z, h); thick = fbm(x / 45, z / 45, 0, 3, 511); ok = (w[:, 1] > .55) & (h > 1.) & (town(x, z, h) < .1) & (thick > -.05 + .25 * (sea(z) - x < 230)); k = 0
    for i in np.nonzero(ok)[0]: put(f'Shrub{r.randint(3)}', x[i], h[i] - .1, z[i], r.uniform(0, 360), float(np.clip(r.normal(1, .25), .5, 1.6) * (.7 + .5 * min(1, max(0, thick[i] * 3))))); k += 1
    p = os.path.join(lvlib.OUT, 'scatter'); os.makedirs(p, exist_ok=True)
    with open(os.path.join(p, 'jersey_coast.txt'), 'w', newline='\n') as f: f.write('\n'.join('%s %.2f %.2f %.2f %.1f %.3f' % t for t in out) + '\n')
    print(f'  coast: {count} houses, {k} shrubs, {len(BUOYS)} buoys, {sum(t[0].startswith("Jetty") for t in out)} pieces of jetty'); return out

# ---------------------------------------------------------------- models
def lighthouse(lod):
    """Barnegat Lighthouse, 1859: a brick cone 50 m high, white below and red above, with a gallery under the lantern."""
    k = 64 if lod == 0 else 20; m = Mesh(); r = lambda y: 4.25 + (2.35 - 4.25) * y / 43.
    addlathe(m, 'FieldStone', [(5.0, -1.5), (5.0, .35), (4.45, .5)], None, k); addlathe(m, 'LightWhite', [(4.45, .5), (4.40, 1.6), (r(1.8), 1.8), (r(21.5), 21.5)], None, k, uvscale=2.); addlathe(m, 'LightRed', [(r(21.5), 21.5), (r(42), 42.), (2.55, 42.6), (3.05, 43.4), (3.05, 43.55)], None, k, uvscale=2.)
    addlathe(m, 'CastIron', [(3.05, 43.55), (3.35, 43.6), (3.35, 43.8), (1.95, 43.85), (1.95, 45.7), (2.5, 45.75), (2.5, 45.9), (1.65, 45.95), (1.65, 46.3)], None, k); addlathe(m, 'LampGlass', [(1.6, 46.3), (1.6, 48.9)], None, k); addlathe(m, 'CastIron', [(1.85, 48.9), (1.8, 49.1), (.45, 50.2), (.3, 50.3), (.34, 50.6), (.2, 50.85), (0, 50.9)], None, k); addlathe(m, 'BulbGlow', [(0, 46.9), (.35, 47.0), (.45, 47.6), (.35, 48.2), (0, 48.3)], None, 20)
    if lod == 0:
        for R_, y, n in ((3.25, 43.8, 32), (2.42, 45.9, 24)): a = np.linspace(0, 2 * np.pi, n + 1); [addtube(m, 'CastIron', [(R_ * math.cos(q), y, R_ * math.sin(q)), (R_ * math.cos(q), y + 1.1, R_ * math.sin(q))], .022, 6) for q in a[:-1]]; [addtube(m, 'CastIron', np.stack([R_ * np.cos(a), 0 * a + y + g, R_ * np.sin(a)], 1), .025, 6, caps=False) for g in (.55, 1.1)]
        for q in np.linspace(0, 6.283, 17)[:-1]: addbox(m, 'CastIron', (.10, .55, .5), (2.85 * math.sin(q), 43.2, 2.85 * math.cos(q)), R('y', math.degrees(q)) @ R('x', 35), bevel=.01); addtube(m, 'CastIron', [(1.62 * math.cos(q), 46.3, 1.62 * math.sin(q)), (1.62 * math.cos(q), 48.9, 1.62 * math.sin(q))], .03, 6)
        for y, q in ((8, 0), (14.5, 1.571), (21, 3.142), (27.5, 4.712), (34, 0), (39.5, 1.571)): addbox(m, 'WindowDark', (.75, 1.5, .5), (r(y) * math.sin(q) * .96, y, r(y) * math.cos(q) * .96), R('y', math.degrees(q)), bevel=.02); addbox(m, 'PaintCream', (1.05, .16, .6), (r(y) * math.sin(q) * .97, y - .85, r(y) * math.cos(q) * .97), R('y', math.degrees(q)), bevel=.03)
        addbox(m, 'LightWhite', (3.4, 3.6, 3.0), (0, 1.8, 5.0), bevel=.05); addbox(m, 'DarkCedar', (1.2, 2.3, .12), (0, 1.5, 6.52), bevel=.02); addbox(m, 'CastIron', (3.8, .14, 3.4), (0, 3.65, 5.1), R('x', 6), bevel=.03)
    m.save(f'reef/Lighthouse_LOD{lod}')

def houses(lod):
    """Shore houses on piles, with a deck to the street."""
    from structures import roof
    for i, (w, d, h, mat) in enumerate(((9, 11, 6.2, 'SidingBlue'), (8, 12, 6.8, 'SidingWhite'), (10, 10, 5.6, 'SidingGrey'), (8.5, 10, 6.4, 'SidingYellow'))):
        m = Mesh(); y0 = 2.2
        if lod == 0: [addbox(m, 'DockPost', (.32, y0 + 1.5, .32), (x, (y0 - 1.5) / 2, z), bevel=.03, grain=1) for x in np.linspace(-w / 2 + .3, w / 2 - .3, 4) for z in np.linspace(-d / 2 + .3, d / 2 - .3, 4)]
        else: addbox(m, 'DockPost', (w - .8, y0 + 1.5, d - .8), (0, (y0 - 1.5) / 2, 0), bevel=0)
        addbox(m, mat, (w, h, d), (0, y0 + h / 2, 0), bevel=.04 if lod == 0 else 0)
        for s in (-1, 1): v = np.array([[-w / 2, y0 + h, s * d / 2], [w / 2, y0 + h, s * d / 2], [0, y0 + h + 2.4, s * d / 2]]); m.add(mat, v, orient(v, np.array([[0, 1, 2]]), (0, y0 + h, 0)), v[:, :2])
        slope, e = 2.4 * (w / 2 + .5) / (w / 2), .5
        if lod == 0: roof(m, (0, y0 + h + 2.4, -d / 2), (0, y0 + h + 2.4, d / 2), w / 2 + e, slope, 90 + i, .5)
        else:
            for s in (-1, 1): v = np.array([[0, y0 + h + 2.5, -d / 2 - e], [0, y0 + h + 2.5, d / 2 + e], [s * (w / 2 + e), y0 + h + 2.5 - slope, d / 2 + e], [s * (w / 2 + e), y0 + h + 2.5 - slope, -d / 2 - e]]); t = np.array([[0, 1, 2], [0, 2, 3]]); m.add('Shingle', v, orient(v, t, (0, y0, 0)), np.array([[0, 0], [d, 0], [d, 5], [0, 5]]) / 2.)
        k = dict(bevel=.01) if lod == 0 else dict(bevel=0)
        for s in (-1, 1): [addbox(m, 'WindowDark', (1.1, 1.5, .08), (x, y, s * (d / 2 + .02)), **k) for x in np.linspace(-w / 2 + 1.4, w / 2 - 1.4, 3) for y in (y0 + 1.7, y0 + 4.5)]; [addbox(m, 'WindowDark', (.08, 1.5, 1.1), (s * (w / 2 + .02), y, z), **k) for z in np.linspace(-d / 2 + 1.5, d / 2 - 1.5, 4) for y in (y0 + 1.7, y0 + 4.5)]
        if lod == 0:       # white trim round the windows and up the corners, as on most of them
            for s in (-1, 1): [addbox(m, 'PaintCream', (1.36, .13, .07), (x, y + g, s * (d / 2 + .02)), bevel=.01) for x in np.linspace(-w / 2 + 1.4, w / 2 - 1.4, 3) for y in (y0 + 1.7, y0 + 4.5) for g in (-.81, .81)]; [addbox(m, 'PaintCream', (.07, .13, 1.36), (s * (w / 2 + .02), y + g, z), bevel=.01) for z in np.linspace(-d / 2 + 1.5, d / 2 - 1.5, 4) for y in (y0 + 1.7, y0 + 4.5) for g in (-.81, .81)]; [addbox(m, 'PaintCream', (.18, h, .18), (s * w / 2, y0 + h / 2, q * d / 2), bevel=.01) for q in (-1, 1)]
            beam(m, 'DeckPlank', (w / 2 - .7, y0, d / 2 + 2.6), (w / 2 - .7, 0, d / 2 + 5.4), 1.1, .1)
        addbox(m, 'DeckPlank', (w, .12, 2.6), (0, y0 + .02, d / 2 + 1.3), bevel=.02 if lod == 0 else 0); [beam(m, 'PaintCream', (x, 0, d / 2 + 2.5), (x, y0 + 2.9, d / 2 + 2.5), .14, .14, up=(1, 0, 0)) for x in np.linspace(-w / 2 + .2, w / 2 - .2, 4 if lod == 0 else 2)]; [beam(m, 'PaintCream', (-w / 2, y0 + g, d / 2 + 2.55), (w / 2, y0 + g, d / 2 + 2.55), .08, .08) for g in (1., 2.9)]; m.save(f'reef/BeachHouse{i}_LOD{lod}')

def jetty(name, seed, lod):
    """30 m of jetty, dark quarry stone of 4 to 9 tons each, flat on top."""
    r = np.random.RandomState(seed); m = Mesh()
    for i in range(300):
        s = r.uniform(1.0, 1.9); lay = min(2, int(r.rand() * 3.2)); wide = (6.2, 4.4, 2.5)[lay]; v, t, u, n = box(2, 2, 2, bevel=.35 if lod == 0 else 0, seg=2 if lod == 0 else 1); turn = (r.rand() * 360, r.uniform(-16, 16) / (1 + lay), r.uniform(-16, 16) / (1 + lay)); p = [r.uniform(-1, 1) * wide, -1.7 + lay * 1.05, r.uniform(-15, 15)]
        if lod == 0: v = v * (1 + .10 * fbm(v[:, 0] * 1.5 + i, v[:, 1] * 1.5, v[:, 2] * 1.5, 3, 5))[:, None]
        elif lay == 0 and i % 2: continue
        M = R('y', turn[0]) @ R('x', turn[1]) @ R('z', turn[2]); m.add('Granite', (v * [s * .62, s * .42, s * .5]) @ M[:3, :3].T + p, t)
    m.save(f'reef/{name}_LOD{lod}')

def buoys():
    """Steel buoys of the inlet: red nuns with a pointed top, green cans, lighted ones with a lantern on a frame, white warning buoys over the sunken end of the north jetty, and the striped one at sea."""
    def body(m, mat): addlathe(m, mat, [(0, -1.1), (.45, -1.05), (.62, -.8), (.62, .42), (.58, .5)], None, 40); addtube(m, 'Steel', [(.0, .5, .0), (.0, .52, .0)], .3, 8)
    def ring(m, y, R_=.625): a = np.linspace(0, 2 * np.pi, 33); addtube(m, 'CastIron', np.stack([R_ * np.cos(a), 0 * a + y, R_ * np.sin(a)], 1), .02, 6, caps=False)
    def eye(m, y): a = np.linspace(0, 2 * np.pi, 17); addtube(m, 'Steel', np.stack([.09 * np.cos(a), y + .09 + .09 * np.sin(a), 0 * a], 1), .018, 8, caps=False)
    m = Mesh(); body(m, 'LightRed'); addlathe(m, 'LightRed', [(.58, .5), (.56, .95), (.30, 1.75), (.24, 1.82), (0, 1.84)], None, 40); ring(m, .46); eye(m, 1.83); m.save('reef/BuoyNun')
    m = Mesh(); body(m, 'BuoyGreen'); addlathe(m, 'BuoyGreen', [(.58, .5), (.58, 1.72), (.55, 1.76), (0, 1.77)], None, 40); ring(m, .46); ring(m, 1.72, .585); eye(m, 1.76); m.save('reef/BuoyCan')
    m = Mesh(); body(m, 'BucketWhite'); addlathe(m, 'BucketWhite', [(.58, .5), (.58, 1.72), (.55, 1.76), (0, 1.77)], None, 40); [addlathe(m, 'BuoyOrange', [(.588, y), (.588, y + .16)], None, 40) for y in (.62, 1.5)]
    for q in (0, 90, 180, 270): v = np.array([[0, .84, .592], [.26, 1.14, .592], [0, 1.44, .592], [-.26, 1.14, .592]]); u = v * [.72, .72, 1] + [0, .3192, .003]; [m.add(c, p @ R('y', q)[:3, :3].T, orient(p @ R('y', q)[:3, :3].T, np.array([[0, 1, 2], [0, 2, 3]]), (0, 1.1, 0))) for c, p in (('BuoyOrange', v), ('BucketWhite', u))]
    eye(m, 1.76); m.save('reef/BuoyDanger')
    for name, mat, glow in (('BuoyLitRed', 'LightRed', 'NavRed'), ('BuoyLitGreen', 'BuoyGreen', 'NavGreen'), ('BuoySea', 'LightRed', 'BulbGlow')):
        m = Mesh(); k = 1.25 if name != 'BuoySea' else 1.9; addlathe(m, mat, [(0, -1.5 * k), (.4 * k, -1.4 * k), (.85 * k, -.45 * k), (.9 * k, -.3 * k), (.9 * k, .32 * k), (.86 * k, .38 * k), (0, .40 * k)], None, 48); top = 2.3 * k
        for q in np.linspace(0, 6.283, 5)[:-1] + .785: addtube(m, mat, [(.62 * k * math.cos(q), .38 * k, .62 * k * math.sin(q)), (.26 * k * math.cos(q), top, .26 * k * math.sin(q))], .035 * k, 8)
        for y in (.95, 1.6): f = .62 - .36 * (y - .38) / 1.92; P = [(f * k * math.cos(q), y * k, f * k * math.sin(q)) for q in np.linspace(0, 6.283, 5) + .785]; addtube(m, mat, P, .024 * k, 6)
        for q in np.linspace(0, 6.283, 5)[:-1]: f = .40; addbox(m, 'BucketWhite' if name == 'BuoySea' and int(q * 2) % 2 else mat, (.62 * k, .7 * k, .02), (f * k * math.sin(q), 1.28 * k, f * k * math.cos(q)), R('y', math.degrees(q)) @ R('x', -10.6), bevel=.004)
        if name == 'BuoySea': [addlathe(m, 'BucketWhite', [(.905 * k, -.2 * k), (.905 * k, .3 * k)], R('y', q), 48) if False else addbox(m, 'BucketWhite', (.62 * k, .5 * k, .03), (.895 * k * math.sin(math.radians(q)), .05 * k, .895 * k * math.cos(math.radians(q))), R('y', q), bevel=.004) for q in (0, 90, 180, 270)]
        addlathe(m, 'CastIron', [(.30 * k, top), (.30 * k, top + .04), (.12, top + .05), (.12, top + .12)], None, 24); addlathe(m, glow, [(.085, top + .12), (.10, top + .2), (.085, top + .30)], None, 20); addlathe(m, 'LampGlass', [(.115, top + .12), (.13, top + .2), (.115, top + .34), (0, top + .36)], None, 20); m.save('reef/' + name)

def shrubs():
    """Wind-cut thickets, 3 to 5 m across."""
    from nature import card
    for i in range(3):
        for lod, n in ((0, 210), (1, 34)):
            r = np.random.RandomState(700 + i); m = Mesh(); W, H = 1.9 + .3 * i, 1.7 + .25 * i
            for q in range(n):
                a, f = r.rand() * 6.283, r.rand() ** .6; x, z = W * f * math.cos(a), W * f * math.sin(a); y = H * math.sqrt(max(.03, 1 - f * f)) * r.uniform(.55, 1.) * (1 + .18 * math.cos(a)); d = norm(np.array([math.cos(a) * f + r.normal(0, .3), r.uniform(.15, .9), math.sin(a) * f + r.normal(0, .3)])); L = r.uniform(.55, .95) * (1 if lod == 0 else 2.1); card(m, 'ShrubLeaf', (x - d[0] * L * .5, max(-.05, y - L * .7), z - d[2] * L * .5), d, (0, 1, 0), L, L * .8, (.5 * r.randint(2), .5 * r.randint(2)), 2 if lod == 0 else 1, .15, .15, (0, H * .25, 0))
            if lod == 0:
                for q in range(9): a = r.rand() * 6.283; f = r.uniform(.3, .8); addtube(m, 'Bark', [(.2 * math.cos(a), -.2, .2 * math.sin(a)), (W * f * .6 * math.cos(a), H * .4, W * f * .6 * math.sin(a)), (W * f * math.cos(a), H * .8, W * f * math.sin(a))], [.05, .035, .012], 6, caps=False)
            m.save(f'reef/Shrub{i}_LOD{lod}')

def build():
    for lod in (0, 1): lighthouse(lod); houses(lod); [jetty(f'Jetty{i}', 3 + i, lod) for i in (0, 1)]
    buoys(); shrubs(); layout()
