"""Jersey Shore: stripped Redbird subway cars, a sunken ten-wheeler, reef growth, lighthouse, beach houses and jetty."""
import numpy as np, math
from lvlib import *
from tackle import cyl, bez
X90 = R('z', 90)

def car(name, seed, broken=0.):
    """An IRT car as the reef programme sinks them: no glass, doors or trucks. 15.6 m long along z, floor at y = 0."""
    r = np.random.RandomState(seed); m = Mesh(); L, W, H = 15.6, 2.66, 2.75; t = .055; S_ = 'ReefSteel'; doors = [-5.6, 0., 5.6]; dw = 1.28; wins = []
    for a, b in ((-7.35, -6.45), (-4.75, -.85), (.85, 4.75), (6.45, 7.35)): n = max(1, int(round((b - a) / .98))); wins += [(a + (b - a) * (i + .5) / n, min(.74, (b - a) / n - .2)) for i in range(n)]
    for sg in (-1, 1):
        x = sg * W / 2; cut = sorted([(z - dw / 2, z + dw / 2) for z in doors]); z0 = -L / 2
        for a, b in cut + [(L / 2, L / 2)]:   # panels between doors: sill, belt, letterboard, posts
            if a - z0 > .05: addbox(m, S_, (t, .95, a - z0), (x, .475, (a + z0) / 2), bevel=.012, seed=seed + int(z0 * 9) % 70, warp=.012); addbox(m, S_, (t, .55, a - z0), (x, H - .62, (a + z0) / 2), bevel=.012, seed=seed + 3, warp=.012)
            z0 = b
        solid = sorted([(z - w / 2, z + w / 2) for z, w in wins] + cut); z0 = -L / 2
        for a, b in solid + [(L / 2, L / 2)]:
            if a - z0 > .03: addbox(m, S_, (t, 1.0, a - z0), (x, 1.42, (a + z0) / 2), bevel=.010, seed=seed + 5, warp=.008)
            z0 = b
        for z in doors: addbox(m, S_, (t * 1.6, .06, dw + .1), (x, H - .87, z), bevel=.012); addbox(m, S_, (.16, .05, dw), (x + sg * .06, -.02, z), bevel=.012)
        for y in (.98, 1.93, .10): addbox(m, S_, (.03, .035, L), (x + sg * .035, y, 0), bevel=.008, warp=.01, seed=seed)
        for z in np.arange(-L / 2 + .1, L / 2, .24): addlathe(m, S_, [(0, .012), (.012, .008), (.016, 0)], T(x + sg * .03, .86, z) @ R('z', -90 * sg), 8)
    a = np.linspace(-1, 1, 15); z = np.linspace(-L / 2, L / 2, 40); zz, aa = np.meshgrid(z, a, indexing='ij'); y = H - .36 + .40 * (1 - np.abs(aa) ** 2.6); sag = broken * 1.0 * np.exp(-((zz - 2.5) / 2.4) ** 2) * (1 - aa ** 2); hole = fbm(zz * .9 + seed, aa * 1.6, 0, 3, seed)
    P = np.stack([aa * W / 2, y - sag + .02 * hole, zz], -1); v = P.reshape(-1, 3); tr = grid_tris(15, 40); keep = (hole.reshape(-1)[tr].mean(1) < .62 - .25 * broken); tr = orient(v, tr, (0, 0, 0))[keep if len(keep) == len(tr) else slice(None)]; n = vertex_normals(v, tr); m.add(S_, np.concatenate([v, v - n * .05]), np.concatenate([tr, tr[:, ::-1] + len(v)]), None)
    for q in np.linspace(-6, 6, 7): addbox(m, S_, (.62, .16, .95), (0, H + .09 - broken * .9 * math.exp(-((q - 2.5) / 2.4) ** 2), q), bevel=.05, seg=3, seed=int(q * 3) % 50)
    addbox(m, S_, (W - .02, .10, L), (0, -.05, 0), bevel=.02, warp=.01, seed=seed)
    for sg in (-1, 1):   # ends with a storm door and two windows
        e = sg * L / 2
        for x0, x1 in ((-W / 2, -.42), (.42, W / 2)): c, w = (x0 + x1) / 2, x1 - x0; addbox(m, S_, (w, .98, t), (c, .49, e), bevel=.012); addbox(m, S_, (w, .62, t), (c, H - .62, e), bevel=.012); [addbox(m, S_, (.13, .95, t), (q, 1.42, e), bevel=.012) for q in (x0 + .065, x1 - .065)]
        addbox(m, S_, (.84, .30, t), (0, H - .46, e), bevel=.012); addbox(m, S_, (.5, .22, .35), (0, -.12, e + sg * .16), bevel=.04)
    for q in np.linspace(-6.4, 6.4, 9): addtube(m, S_, [(-W / 2 + .05, H - .55, q), (0, H - .42, q), (W / 2 - .05, H - .55, q)], .018, 6); (r.rand() < .7) and addtube(m, S_, [(.5, 0, q), (.52 + r.normal(0, .05), H - .5, q + r.normal(0, .1))], .016, 6)
    for sg in (-1, 1): [addbox(m, S_, (.42, .06, 1.7), (sg * (W / 2 - .28), .44, q), bevel=.02, warp=.01, seed=int(q * 5) % 40) for q in (-3., -1.6, 1.8, 3.4) if r.rand() > .25]
    growth(m, seed, lambda k: (k.uniform(-W / 2, W / 2), H + .02 - broken * .4, k.uniform(-L / 2, L / 2)), 90); growth(m, seed + 1, lambda k: (k.choice([-1, 1]) * (W / 2 + .03), k.choice([.12, .97, 1.95, 2.5]), k.uniform(-L / 2, L / 2)), 150); m.save('reef/' + name)

def growth(m, seed, where, n, up=True):
    """Clumps of mussels, sponges and frilled anemones."""
    r = np.random.RandomState(seed)
    for i in range(n):
        p = np.array(where(r), float); k = r.rand()
        if k < .55:
            for j in range(r.randint(4, 10)): q = p + r.normal(0, .06, 3) * [1, .5, 1]; s = r.uniform(.018, .042); v, t, u, nn = box(2, 2, 2, bevel=.8, seg=2); M = R('y', r.rand() * 360) @ R('x', r.uniform(-60, 60)); m.add('Mussel', (v * [s * .45, s * .5, s]) @ M[:3, :3].T + q, t, None)
        elif k < .80: h = r.uniform(.05, .16); w = h * r.uniform(.28, .5); addlathe(m, 'Anemone', [(0, 0), (w * .8, 0), (w * .55, h * .3), (w * .5, h * .8), (w * 1.1, h), (w * .5, h * 1.02), (0, h * .92)], T(*p), 14); [addtube(m, 'Anemone', [p + [0, h, 0], p + np.array([math.cos(a) * w * 1.2, h * 1.18, math.sin(a) * w * 1.2]), p + np.array([math.cos(a) * w * 1.9, h * 1.12, math.sin(a) * w * 1.9])], [w * .11, w * .07, w * .02], 4, caps=False) for a in np.linspace(0, 6.28, 17)[:-1]]
        else: h = r.uniform(.06, .22); [addtube(m, 'Sponge', bez([p, p + r.normal(0, .02, 3) + [0, h * .5, 0], p + np.array([r.normal(0, .07), h, r.normal(0, .07)])], 6), np.array([.8, 1, 1, .95, .8, .4]) * h * .12, 7) for _ in range(r.randint(3, 6))]

def loco():
    """Ten-wheeler, 11.5 m, nose toward +z. Rails would run at y = 0."""
    m = Mesh(); S_ = 'ReefIron'; Z = np.array([[1, 0, 0, 0], [0, 0, 1, 0], [0, 1, 0, 0], [0, 0, 0, 1.]]); cy = 2.45; lt = lambda pr, z, s=48: addlathe(m, S_, pr, T(0, cy, z) @ Z, s, uvscale=1.)
    lt([(0, 0), (.80, 0), (.80, 1.5), (.78, 1.52), (.78, 5.2), (.82, 5.22), (.82, 6.6), (.70, 6.62), (.68, 6.72), (0, 6.80)], -2.1); [lt([(.79, 0), (.835, .01), (.835, .09), (.79, .10)], z) for z in (-1.9, -.7, .5, 1.7, 2.9, 4.35)]
    addlathe(m, S_, [(.20, 0), (.19, .55), (.27, .75), (.30, .80), (.24, .82), (.20, .70)], T(0, cy + .74, 3.9), 32, uvscale=1.); addlathe(m, S_, [(.36, 0), (.34, .30), (.26, .46), (0, .52)], T(0, cy + .72, 1.9), 32, uvscale=1.); addlathe(m, S_, [(.32, 0), (.30, .26), (.22, .40), (0, .45)], T(0, cy + .72, .2), 32, uvscale=1.); addbox(m, S_, (.34, .42, .34), (0, cy + 1.02, 4.55), bevel=.04); addlathe(m, S_, [(.02, 0), (.10, .02), (.13, .16), (.03, .2)], T(0, cy + .8, 1.1), 20, uvscale=1.)
    [addbox(m, S_, (.16, .42, 9.6), (s * .52, 1.12, .2), bevel=.02, warp=.01, seed=4) for s in (-1, 1)]
    def wheel(x, y, z, rad, sp, sg):
        M = T(x, y, z) @ R('z', -90 * sg); addlathe(m, S_, [(rad * .84, -.06), (rad, -.06), (rad, .05), (rad * 1.05, .06), (rad * 1.05, .085), (rad * .84, .085), (rad * .84, -.06)], M, 44, uvscale=1.); addlathe(m, S_, [(0, -.08), (rad * .2, -.08), (rad * .2, .10), (0, .10)], M, 24, uvscale=1.)
        for i in range(sp): a = i * 2 * math.pi / sp; addtube(m, S_, [(x, y + rad * .17 * math.cos(a), z + rad * .17 * math.sin(a)), (x, y + rad * .87 * math.cos(a), z + rad * .87 * math.sin(a))], [.045, .032], 7)
    for s in (-1, 1):
        for z in (-2.5, -.75, 1.0): wheel(s * .78, .84, z, .82, 14, s)
        for z in (3.5, 4.75): wheel(s * .76, .42, z, .40, 9, s)
        addbox(m, S_, (.07, .16, 3.7), (s * .95, .72, -.7), bevel=.02); addbox(m, S_, (.07, .13, 2.9), (s * 1.02, .70, 2.1), bevel=.02); cyl(m, S_, (s * .98, .78, 3.55), (s * .98, .78, 4.75), .29, 32, .02); addbox(m, S_, (.40, .30, .92), (s * .92, 1.18, 4.15), bevel=.05); addbox(m, S_, (.62, .05, 6.8), (s * 1.02, 1.72, .9), bevel=.01, warp=.015, seed=5); [addtube(m, S_, bez([(s * .82, cy + .25, z), (s * 1.0, cy + .3, z), (s * .95, 1.8, z)], 8), .03, 7) for z in (1.4, 3.4)]; addtube(m, S_, [(s * .88, cy + .45, -1.8), (s * .88, cy + .45, 4.4)], .022, 8)
        addbox(m, S_, (.05, .95, 2.0), (s * 1.38, 2.05, -3.2), bevel=.012); addbox(m, S_, (.05, .40, 2.0), (s * 1.38, 3.55, -3.2), bevel=.012); [addbox(m, S_, (.06, .9, .16), (s * 1.38, 2.95, z), bevel=.012) for z in (-4.12, -3.2, -2.28)]
    addbox(m, S_, (2.8, 1.0, .05), (0, 2.05, -2.2), bevel=.012); addbox(m, S_, (2.75, .10, 2.4), (0, 1.52, -3.2), bevel=.02); a = np.linspace(-1, 1, 13); z = np.linspace(-4.45, -2.0, 6); zz, aa = np.meshgrid(z, a, indexing='ij'); v = np.stack([aa * 1.55, 3.78 + .28 * (1 - aa ** 2), zz], -1).reshape(-1, 3); t = orient(v, grid_tris(13, 6), (0, 0, -3)); m.add(S_, np.concatenate([v, v - [0, .05, 0]]), np.concatenate([t, t[:, ::-1] + len(v)]), None)
    addbox(m, S_, (2.6, .32, .22), (0, 1.02, 5.35), bevel=.03); [addtube(m, S_, [(x, .95, 5.45), (x * .55, .16, 6.25)], .035, 7) for x in np.linspace(-1.1, 1.1, 11)]; addtube(m, S_, [(-.62, .14, 6.27), (0, .14, 6.42), (.62, .14, 6.27)], .045, 8); addlathe(m, S_, [(0, 0), (.16, 0), (.20, .22), (.21, .26), (0, .24)], T(0, cy + 1.02, 4.7) @ Z, 24, uvscale=1.); addtube(m, S_, [(-.9, cy - .5, 4.95), (0, cy - .56, 5.0), (.9, cy - .5, 4.95)], .02, 7)
    def on(k): a = k.uniform(-1.3, 1.3); return (.84 * math.sin(a), cy + .84 * math.cos(a), k.uniform(-2, 4.4))
    growth(m, 71, on, 210); growth(m, 72, lambda k: (k.choice([-1, 1]) * k.uniform(.8, 1.3), 1.76, k.uniform(-2.2, 4.2)), 70); growth(m, 73, lambda k: (k.uniform(-1.4, 1.4), 4.05, k.uniform(-4.4, -2.1)), 40); m.save('reef/Locomotive')

def coast():
    m = Mesh(); addlathe(m, 'LightRed', [(3.9, 0), (3.85, .3), (3.0, 14.5)], None, 48, uvscale=2.); addlathe(m, 'LightWhite', [(3.0, 14.5), (2.05, 29)], None, 48, uvscale=2.); addlathe(m, 'CastIron', [(2.05, 29), (2.9, 29.6), (2.9, 29.9), (1.5, 30.0), (1.5, 30.9), (1.55, 31)], None, 40); addlathe(m, 'LampGlass', [(1.4, 31), (1.4, 33.6)], None, 32); addlathe(m, 'CastIron', [(1.75, 33.6), (1.7, 33.9), (.3, 35.2), (.12, 35.9), (0, 36)], None, 32); addlathe(m, 'BulbGlow', [(0, 31.6), (.5, 31.8), (.6, 32.5), (.4, 33.1), (0, 33.2)], None, 20); [addtube(m, 'CastIron', [(2.8 * math.cos(a), 29.9, 2.8 * math.sin(a)), (2.8 * math.cos(a), 31.1, 2.8 * math.sin(a))], .035, 6) for a in np.linspace(0, 6.28, 25)]; a = np.linspace(0, 2 * np.pi, 49); addtube(m, 'CastIron', np.stack([2.8 * np.cos(a), 0 * a + 31.1, 2.8 * np.sin(a)], 1), .04, 6, caps=False); [addbox(m, 'DarkCedar', (.9, 1.6, .3), (3.55 * math.sin(q) * (1 - y / 110), y, 3.55 * math.cos(q) * (1 - y / 110)), R('y', math.degrees(q)), bevel=.03) for y, q in ((6, 0), (12, 1.6), (18, 3.1), (24, 4.7))]; m.save('reef/Lighthouse')
    from structures import roof
    for i, (w, d, h, mat) in enumerate(((9, 11, 6.2, 'SidingBlue'), (8, 12, 6.8, 'SidingWhite'), (10, 10, 5.6, 'SidingGrey'), (8.5, 10, 6.4, 'SidingYellow'))):
        m = Mesh(); y0 = 2.2; [addbox(m, 'DockPost', (.32, y0 + 1.5, .32), (x, (y0 - 1.5) / 2, z), bevel=.03, grain=1) for x in np.linspace(-w / 2 + .3, w / 2 - .3, 4) for z in np.linspace(-d / 2 + .3, d / 2 - .3, 4)]; addbox(m, mat, (w, h, d), (0, y0 + h / 2, 0), bevel=.04)
        for s in (-1, 1):   # gable ends
            v = np.array([[-w / 2, y0 + h, s * d / 2], [w / 2, y0 + h, s * d / 2], [0, y0 + h + 2.4, s * d / 2]]); m.add(mat, v, orient(v, np.array([[0, 1, 2]]), (0, y0 + h, 0)), v[:, :2])
        roof(m, (0, y0 + h + 2.4, -d / 2), (0, y0 + h + 2.4, d / 2), w / 2 + .5, 2.4 * (w / 2 + .5) / (w / 2), 90 + i, .5)
        for s in (-1, 1): [addbox(m, 'WindowDark', (1.1, 1.5, .08), (x, y, s * (d / 2 + .02)), bevel=.01) for x in np.linspace(-w / 2 + 1.4, w / 2 - 1.4, 3) for y in (y0 + 1.7, y0 + 4.5)]; [addbox(m, 'WindowDark', (.08, 1.5, 1.1), (s * (w / 2 + .02), y, z), bevel=.01) for z in np.linspace(-d / 2 + 1.5, d / 2 - 1.5, 4) for y in (y0 + 1.7, y0 + 4.5)]
        addbox(m, 'DeckPlank', (w, .12, 2.6), (0, y0 + .02, d / 2 + 1.3), bevel=.02); [beam(m, 'PaintCream', (x, y0, d / 2 + 2.5), (x, y0 + 2.9, d / 2 + 2.5), .14, .14, up=(1, 0, 0)) for x in np.linspace(-w / 2 + .2, w / 2 - .2, 4)]; m.save(f'reef/BeachHouse{i}')
    r = np.random.RandomState(3); from nature import rock
    m = Mesh()   # 30 m of jetty: dark quarry stone
    for i in range(170):
        s = r.uniform(.8, 1.7); lay = r.randint(3); v, t, u, n = box(2, 2, 2, bevel=.35, seg=2); q = v * (1 + .10 * fbm(v[:, 0] * 1.5 + i, v[:, 1] * 1.5, v[:, 2] * 1.5, 3, 5))[:, None] * [s * .62, s * .45, s * .5]; M = R('y', r.rand() * 360) @ R('x', r.uniform(-18, 18)) @ R('z', r.uniform(-18, 18)); m.add('Granite', q @ M[:3, :3].T + [r.uniform(-1, 1) * (3.4 - lay), -1.2 + lay * 1.25, r.uniform(-15, 15)], t)
    m.save('reef/Jetty')

def grapnel():
    """Galvanized wreck grapnel: 62 cm shank, five bent tines, a ring and half a metre of chain. Stands upright on its crown."""
    m = Mesh(); addtube(m, 'Steel', [(0, .02, 0), (0, .30, 0), (0, .58, 0)], [.017, .015, .013], 20, uvscale=.3); addlathe(m, 'Steel', [(0, .115), (.024, .11), (.034, .09), (.034, .03), (.024, .008), (0, 0)], None, 28)
    for k in range(5):
        a = k * 2 * math.pi / 5; t = np.linspace(0, 1, 22); r = .02 + .21 * np.sin(t * 1.75) / math.sin(1.571); y = .05 + .012 * t - .05 * np.sin(t * math.pi * .7) + .21 * t ** 2.6; P = np.stack([r * math.cos(a), y, r * math.sin(a)], 1); addtube(m, 'Steel', P, np.where(t < .82, .0095, .0095 * (1 - (t - .82) / .18) + .0014), 14, uvscale=.3)
    a = np.linspace(0, 2 * np.pi, 33); addtube(m, 'Steel', np.stack([.028 * np.cos(a), .60 + .028 * np.sin(a), 0 * a], 1), .006, 12, caps=False); m.save('structures/Grapnel')

def build(): grapnel(); car('SubwayCar0', 1); car('SubwayCar1', 2, .6); car('SubwayCar2', 3, 1.); loco(); coast()
