"""Center-console sportfisher, pilothouse sportfisher, bass boat, aluminium skiff, wooden rowboat, outboard, radar."""
import numpy as np, math
from lvlib import *

def hull(m, L, B, H, draft, mat, bow=.55, flare=.25, thick=.10, transom=1.0, n=60, inner='GelcoatDeck', floor=.0, gun=None, chine=.72, sheer=.28, pts=False, stripe=None):
    """Hull along +z (bow). y = 0 is the waterline. Returns gunwale curves."""
    s = np.linspace(0, 1, n); z = (s - .5) * L; q = np.clip((s - bow) / (1 - bow), 0, 1); hb = B / 2 * (transom + (1 - transom) * smooth(0, .4, s)) * (1 - q ** 2.4) ** .72 + .015; top = H * (1 + sheer * s ** 2.2); keel = -draft * (1 - q ** 3.2 * 1.0) + q ** 3.2 * H * .62; ch = hb * chine * (1 - .45 * q); cy = keel + (.30 * draft + .16 * H) * (1 + 1.2 * q); cy = np.minimum(cy, top - .15); rake = .10 * L * q ** 2 * 0
    def sect(i, sg): return np.array([[0, keel[i], z[i]], [sg * ch[i] * .5, lerp(keel[i], cy[i], .47), z[i]], [sg * ch[i], cy[i], z[i]], [sg * (ch[i] + .035 * (1 - q[i])), cy[i] + .025, z[i]], [sg * lerp(ch[i] + .035 * (1 - q[i]), hb[i], .45 + flare * .4), lerp(cy[i], top[i], .40), z[i]], [sg * lerp(ch[i], hb[i], .82), lerp(cy[i], top[i], .72), z[i]], [sg * hb[i], top[i] - .03, z[i]], [sg * hb[i], top[i], z[i]]])
    def dense(P): 
        o = []
        for a, b, k in ((0, 2, 4), (2, 3, 2), (3, 7, 10)):
            t = np.linspace(a, b, k + 1); f = np.clip(np.floor(t).astype(int), 0, 6); w = (t - f)[:, None]; o.append(P[f] * (1 - w) + P[f + 1] * w)
        return np.concatenate(o)
    for sg in (-1, 1):
        S_ = np.array([dense(sect(i, sg)) for i in range(n)]); v, t, u = loft(S_, uvscale=1.0); t = orient(v, t, (0, H * .4, 0)); 
        if stripe: vv = v.reshape(n, -1, 3); band = (vv[..., 1] > lerp(cy, top, .62)[:, None]) ; tb = band.reshape(-1)[t].all(1); m.add(mat, v, t[~tb], u); m.add(stripe, v, t[tb], u)
        else: m.add(mat, v, t, u)
    P = np.concatenate([dense(sect(0, -1))[::-1], dense(sect(0, 1))[1:]]); c = np.concatenate([[P.mean(0)], P]); t = np.array([[0, i + 1, i + 2] for i in range(len(P) - 1)]); f = np.cross(c[t[:, 1]] - c[0], c[t[:, 2]] - c[0]).sum(0); t = t if f[2] < 0 else t[:, ::-1]; m.add(mat, c, t, c[:, :2], np.tile([0, 0, -1.], (len(c), 1)))
    g = gun or thick * 1.6; ins = np.maximum(hb - g, .01); fl = np.full(n, floor)
    for sg in (-1, 1):   # gunwale cap and inner liner
        rows = np.array([[[sg * hb[i], top[i] - .035, z[i]], [sg * (hb[i] + .014), top[i] - .01, z[i]], [sg * (hb[i] + .008), top[i] + .012, z[i]], [sg * (hb[i] - .02), top[i] + .02, z[i]], [sg * (ins[i] + .02), top[i] + .02, z[i]], [sg * ins[i], top[i] + .008, z[i]], [sg * ins[i], top[i] - .05, z[i]], [sg * max(ins[i] - .012, .004), lerp(top[i], fl[i], .5), z[i]], [sg * max(ins[i] - .02, .003), fl[i] + .06, z[i]], [sg * max(ins[i] - .07, .002), fl[i], z[i]], [0, fl[i], z[i]]] for i in range(n)]); keep = np.nonzero(top - fl > .1)[0]; rows = rows[keep]; v, t, u = loft(rows, uvscale=1.0); f = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]); t = t if f[:, 1].sum() > 0 else t[:, ::-1]; m.add(inner, v, t, u)
    addbox(m, inner, (2 * hb[0] - .02, top[0] - floor + .02, .10), (0, (top[0] + floor) / 2 + .01, z[0] + .05), bevel=.02, seg=4); return s, z, hb, top, ins

def rail(m, pts, r=.0125, posts=(), mat='StainlessSteel', base=None): addtube(m, mat, pts, r, 14, uvscale=.3); [addtube(m, mat, [a, b], r * .92, 12, uvscale=.3) for a, b in posts]; [addlathe(m, mat, [(0, .008), (.018, .007), (.026, 0)], T(*a), 20) for a, b in posts]

def outboard(m, p, s=1.0, mat='OutboardNavy'):
    o = Mesh(); f = Field((-.24, .1, -.42), (.24, .95, .36), .011); x, y, z = f.p; d = smin(sd_box(f.p, (0, .62, -.02), (.165, .235, .27), .13), sd_ellipsoid(f.p, (0, .74, .02), (.155, .13, .25)), .06); d = smax(d, -(y - .42 + .12 * z), .02); d = d + .006 * np.exp(-((y - .55 - .1 * z) / .008) ** 2); v, t, n = surface(f, d); o.add(mat, v, t, planar_uv(v, n), n)
    f = Field((-.16, -.95, -.42), (.16, .52, .34), .012); x, y, z = f.p; d = sd_box(f.p, (0, .36, 0), (.12, .10, .19), .06); d = smin(d, sd_box(f.p, (0, -.12, .02), (.045, .46, .11), .04), .05); d = smin(d, sd_box(f.p, (0, -.50, -.10), (.125, .010, .22), .009), .02); d = smin(d, sd_ellipsoid(f.p, (0, -.70, -.02), (.055, .06, .25)), .04); d = smin(d, sd_box(f.p, (0, -.84, .0), (.010, .09, .10), .008), .03); v, t, n = surface(f, d); o.add('OutboardGrey', v, t, planar_uv(v, n), n)
    for k in range(3): a = k * 2.094; t_ = np.linspace(0, 1, 8); w = .055 * np.sin(np.pi * (.2 + .75 * t_)); P = np.stack([np.stack([(.04 + .13 * t_) * math.cos(a) - q * w * math.sin(a), -.70 + (.04 + .13 * t_) * math.sin(a) + q * w * math.cos(a), -.27 + q * w * .7], 1) for q in (-1, -.5, 0, .5, 1)], 1).reshape(-1, 3); tt = grid_tris(5, 8); o.add('StainlessSteel', np.concatenate([P, P + [0, 0, .004]]), np.concatenate([tt, tt[:, ::-1] + len(P)]))
    addbox(o, 'OutboardGrey', (.2, .32, .12), (0, .22, .30), bevel=.02); m.merge(o, T(*p) @ S(s))

def seat(m, x, y, z, mat='Vinyl', w=.5): addbox(m, mat, (w, .11, .46), (x, y + .055, z), bevel=.04, seg=5); addbox(m, mat, (w, .46, .10), (x, y + .30, z - .22), R('x', -9), bevel=.04, seg=5)
def rodholder(m, a, b): addtube(m, 'StainlessSteel', [a, b], .026, 20, caps=False, uvscale=.3); addtube(m, 'StainlessSteel', [b, np.array(b) + norm(np.array(b) - np.array(a)) * .012], [.030, .031], 20, uvscale=.3); addtube(m, 'BlackRubber', [np.array(b) + norm(np.array(b) - np.array(a)) * .010, np.array(b) + norm(np.array(b) - np.array(a)) * .013], .024, 16)

def wheel(m, c, tilt=35):
    M = T(*c) @ R('x', -tilt); a = np.linspace(0, 2 * np.pi, 49); P = np.stack([.19 * np.cos(a), .19 * np.sin(a), 0 * a], 1) @ M[:3, :3].T + M[:3, 3]; addtube(m, 'BlackRubber', P, .013, 12, caps=False)
    for k in range(3): b = k * 2.094 + .52; addtube(m, 'StainlessSteel', [M[:3, 3] + M[:3, :3] @ np.array([.03 * math.cos(b), .03 * math.sin(b), .012]), M[:3, 3] + M[:3, :3] @ np.array([.185 * math.cos(b), .185 * math.sin(b), 0])], .008, 10)
    addlathe(m, 'StainlessSteel', [(0, .03), (.03, .025), (.038, 0)], M @ R('x', 90), 28)

def console(pilothouse=False):
    """9.6 m sportfisher. Deck at y = .62; two scupper streams per side are placed by the scene."""
    m = Mesh(); L, B, dk = 9.6, 3.0, .62; s, z, hb, top, ins = hull(m, L, B, 1.28, .52, 'GelcoatGrey', gun=.26, floor=dk, stripe='GelcoatNavy' if pilothouse else None); at = lambda zz, a: float(np.interp(zz, z, a))
    # Non-skid deck panels, hatches with seams, latches and drains.
    addbox(m, 'DeckNonskid', (2.1, .012, 3.1), (0, dk + .004, -2.75), bevel=.004)
    for x, zz, w, d in ((-.55, -3.35, .72, .95), (.55, -3.35, .72, .95), (0, -2.05, 1.5, .8)): addbox(m, 'DeckNonskid', (w, .016, d), (x, dk + .012, zz), bevel=.006); [addtube(m, 'BlackRubber', [(x + sx * (w / 2 + .008), dk + .0115, zz - d / 2), (x + sx * (w / 2 + .008), dk + .0115, zz + d / 2)], .004, 6) for sx in (-1, 1)]; addlathe(m, 'StainlessSteel', [(0, .006), (.012, .005), (.024, .007), (.028, 0)], T(x, dk + .020, zz - d / 2 + .1), 28); [addbox(m, 'StainlessSteel', (.05, .004, .035), (x + sx * w * .33, dk + .021, zz + d / 2 - .02), bevel=.0015) for sx in (-1, 1)]
    for x in (-1.0, 1.0): addlathe(m, 'BlackRubber', [(0, .002), (.03, .003), (.036, 0)], T(x, dk + .008, -1.0), 24)
    # Coaming bolsters, gunwale hardware, toe rails.
    for sg in (-1, 1):
        zz = np.linspace(-4.5, .6, 30); xi = np.interp(zz, z, ins); tp = np.interp(zz, z, top); addtube(m, 'VinylGrey', np.stack([sg * (xi - .035), tp - .10, zz], 1), .055, 16, squash=1.7); addtube(m, 'StainlessSteel', np.stack([sg * (xi - .055), 0 * zz + dk + .16, zz], 1), .014, 12); [addtube(m, 'StainlessSteel', [(sg * (at(q, ins) - .055), dk + .16, q), (sg * (at(q, ins) + .0), dk + .16, q)], .009, 8) for q in (-4, -2.8, -1.6, -.4)]
        for q in (-4.0, -2.7, -1.2): addlathe(m, 'StainlessSteel', [(.020, .0), (.024, .010), (.034, .011), (.042, .008), (.046, 0)], T(sg * (at(q, hb) - .13), at(q, top) + .02, q) @ S(1, 1, 1.5), 32); addlathe(m, 'BlackRubber', [(0, .002), (.022, .004)], T(sg * (at(q, hb) - .13), at(q, top) + .02, q) @ S(1, 1, 1.5), 28)
        for q in (-3.4, -.2, 2.4): addtube(m, 'StainlessSteel', [(sg * (at(q, hb) - .12), at(q, top) + .045, q - .11), (sg * (at(q, hb) - .12), at(q, top) + .052, q), (sg * (at(q, hb) - .12), at(q, top) + .045, q + .11)], [.008, .013, .008], 12); [addtube(m, 'StainlessSteel', [(sg * (at(q, hb) - .12), at(q, top) + .015, q + e), (sg * (at(q, hb) - .12), at(q, top) + .05, q + e)], .010, 10) for e in (-.03, .03)]
        for q in (-3.6, -2.3): addlathe(m, 'BlackRubber', [(0, 0), (.055, 0), (.062, .006), (.066, 0)], T(sg * (at(q, ins) - .012), dk + .36, q) @ R('z', 90 * sg) @ S(1, 1, 1.0), 32)
        for q in (-2.95, -1.45): addbox(m, 'BlackRubber', (.02, .10, .24), (sg * (at(q, ins) - .022), dk + .10, q), bevel=.012)   # scuppers
        zz = np.linspace(.2, 4.42, 40); xo = np.maximum(np.interp(zz, z, hb) - .09, .02); tp = np.interp(zz, z, top); hh = .34 * smooth(0, .12, (zz - .2) / 4.2); R_ = np.stack([sg * xo, tp + .02 + hh, zz], 1); rail(m, R_, .0145, [((sg * (at(q, hb) - .09), at(q, top) + .02, q), (sg * (at(q, hb) - .09), at(q, top) + .02 + .34 * float(smooth(0, .12, (q - .2) / 4.2)), q)) for q in (1.0, 1.9, 2.8, 3.6, 4.2)])
        addlathe(m, 'NavRed' if sg < 0 else 'NavGreen', [(0, .028), (.018, .025), (.026, .01), (.027, 0)], T(sg * (at(.4, hb) - .10), at(.4, top) + .02, .4) @ S(1, 1, 1.7), 28)
    addbox(m, 'GelcoatDeck', (1.5, .34, 1.15), (0, dk + .17, 2.15), bevel=.05, seg=5); addbox(m, 'VinylGrey', (1.4, .08, 1.05), (0, dk + .37, 2.15), bevel=.035, seg=5)
    # Console with dash, screens, wheel and throttle.
    f = Field((-.52, dk - .02, -.42), (.52, 1.95, .62), .009); x, y, zq = f.p; c = sd_box(f.p, (0, dk + .5, .12), (.42, .55, .36), .07); c = smax(c, (y - 1.52) * .85 - (zq - .1) * .52, .04); c = smin(c, sd_box(f.p, (0, 1.50, .22), (.42, .10, .16), .05), .05); v, t, n = surface(f, c); m.add('GelcoatGrey', v, t, planar_uv(v, n), n); D = R('x', -58)
    for sx in (-.17, .17): addbox(m, 'BlackRubber', (.30, .20, .035), (sx, 1.49, -.055 + .02), D @ R('x', 90), bevel=.010); addbox(m, 'ScreenGlow', (.265, .165, .004), (sx, 1.505, -.077 + .02), D @ R('x', 90), bevel=.001, grain=1)
    wheel(m, (0, 1.30, -.30)); addbox(m, 'BlackRubber', (.10, .06, .14), (.33, 1.36, -.12), bevel=.02); addtube(m, 'StainlessSteel', [(.33, 1.38, -.12), (.33, 1.52, -.17)], .009, 10); addlathe(m, 'BlackRubber', [(0, .03), (.018, .02), (.018, -.02), (0, -.03)], T(.33, 1.53, -.17) @ R('z', 90), 20); [cyl_btn(m, (-.34 + .055 * i, 1.355, -.215)) for i in range(4)]
    if not pilothouse:
        g = np.linspace(-1, 1, 21); hh = np.linspace(0, 1, 9); W = np.stack([.44 * g[None] * (1 - .08 * hh[:, None]), 1.52 + .55 * hh[:, None] + 0 * g[None], .44 - .16 * g[None] ** 4 - .20 * hh[:, None]], -1).reshape(-1, 3); m.add('Windscreen', W, orient(W, grid_tris(21, 9), (0, 1.8, -1)), None)
    # Leaning post with cooler seat and rocket launchers.
    addbox(m, 'GelcoatGrey', (.98, .46, .52), (0, dk + .25, -1.05), bevel=.035, seg=5); addbox(m, 'VinylGrey', (1.0, .12, .50), (0, dk + .55, -1.05), bevel=.05, seg=5); addbox(m, 'VinylGrey', (1.0, .20, .09), (0, dk + .82, -.86), R('x', 8), bevel=.04, seg=5)
    for sx in (-.46, .46): addtube(m, 'StainlessSteel', [(sx, dk, -.80), (sx, dk + .75, -.82), (sx, dk + .95, -.95)], .018, 14); addtube(m, 'StainlessSteel', [(sx, dk, -1.32), (sx, dk + .46, -1.32)], .018, 14)
    for i in range(4): rodholder(m, (-.36 + .24 * i, dk + .62, -1.33), (-.36 + .24 * i, dk + .90, -1.38))
    # T-top on welded legs.
    ty = 2.92
    for sx in (-1, 1):
        for a, b, c_ in (((sx * .56, dk, -.52), (sx * .60, 2.2, -.55), (sx * .78, ty - .05, -.72)), ((sx * .50, dk, .60), (sx * .56, 2.1, .45), (sx * .74, ty - .05, .36))): P = np.array([a, b, c_]); t = np.linspace(0, 1, 16)[:, None]; addtube(m, 'StainlessSteel', (1 - t) ** 2 * P[0] + 2 * t * (1 - t) * P[1] + t * t * P[2], .024, 18, uvscale=.3)
        [addtube(m, 'StainlessSteel', [(sx * .58, h, -.52), (sx * .54, h, .54)], .014, 12) for h in (1.25, 2.05)]; addtube(m, 'StainlessSteel', [(sx * .59, 2.05, -.54), (sx * .55, 1.25, .52)], .012, 10)
    f = Field((-1.12, ty - .12, -1.12), (1.12, ty + .16, .92), .012); x, y, zq = f.p; d = sd_box(f.p, (0, ty + .035 - .035 * (x / 1.0) ** 2, -.1), (1.05, .045, .95), .044); d = smax(d, np.sqrt((x / 1.06) ** 4 + ((zq + .1) / .96) ** 4) - 1, .02); v, t, n = surface(f, d); m.add('GelcoatWhite', v, t, planar_uv(v, n), n); a = np.linspace(0, 2 * np.pi, 80); sq = lambda q: np.sign(q) * np.abs(q) ** .5; addtube(m, 'StainlessSteel', np.stack([1.07 * sq(np.cos(a)), 0 * a + ty - .02 - .02 * np.abs(sq(np.cos(a))), -.1 + .97 * sq(np.sin(a))], 1), .020, 14, caps=False, uvscale=.3)
    addbox(m, 'BlackRubber', (.95, .16, .36), (0, ty - .11, -.62), bevel=.03, seg=4)
    for i in range(5): x_ = -.72 + .36 * i; rodholder(m, (x_, ty - .16, -1.10), (x_, ty + .20, -1.17))
    for sx in (-1, 1): addbox(m, 'BlackRubber', (.17, .10, .08), (sx * .78, ty - .10, -1.0), R('x', -25), bevel=.015); addbox(m, 'FloodGlow', (.145, .078, .006), (sx * .78, ty - .118, -1.042), R('x', -25), bevel=.002); addbox(m, 'StainlessSteel', (.05, .05, .05), (sx * 1.02, ty + .04, -.75), bevel=.01); addlathe(m, 'NavRed' if sx < 0 else 'NavGreen', [(0, .032), (.022, .028), (.030, .012), (.031, 0)], T(sx * 1.045, ty + .04, -.75) @ R('z', -90 * sx), 28)
    addlathe(m, 'GelcoatWhite', [(0, .24), (.18, .235), (.28, .21), (.31, .16), (.315, .08), (.29, .03), (.12, 0), (0, 0)], T(0, ty + .08, .05), 64); addtube(m, 'GelcoatWhite', [(.36, ty + .07, -.3), (.36, ty + .85, -.3)], .012, 12); addlathe(m, 'MastGlow', [(0, .09), (.03, .075), (.036, .04), (.030, 0), (0, 0)], T(.36, ty + .85, -.3), 28); addtube(m, 'GelcoatWhite', [(-.55, ty + .07, .35), (-.75, ty + 2.6, .1)], [.012, .004], 10); addtube(m, 'GelcoatWhite', [(.72, ty + .07, .35), (.95, ty + 2.3, .1)], [.012, .004], 10)
    if pilothouse:
        for sg in (-1, 1): P = np.array([[sg * .80, 1.4, -.45], [sg * .74, 1.4, .95], [sg * .72, ty - .06, .55], [sg * .78, ty - .06, -.55]]); m.add('Windscreen', P, orient(P, np.array([[0, 1, 2], [0, 2, 3]]), (0, 2, 0))); beam(m, 'GelcoatWhite', P[0], P[1], .06, .06, bevel=.01); beam(m, 'GelcoatWhite', P[1], P[2], .06, .06, up=(1, 0, 0), bevel=.01); addbox(m, 'GelcoatGrey', (.06, .82, 1.45), (sg * .77, 1.02, .25), bevel=.02)
        P = np.array([[-.74, 1.4, .95], [.74, 1.4, .95], [.72, ty - .06, .55], [-.72, ty - .06, .55]]); m.add('Windscreen', P, orient(P, np.array([[0, 1, 2], [0, 2, 3]]), (0, 2, 0))); addbox(m, 'GelcoatGrey', (1.52, .82, .06), (0, 1.02, .97), bevel=.02); beam(m, 'GelcoatWhite', P[0], P[1], .06, .06, bevel=.01); beam(m, 'GelcoatWhite', (0, 1.4, .95), (0, ty - .06, .55), .05, .05, up=(1, 0, 0), bevel=.01)
    for x in (-.45, .45): outboard(m, (x, .22, -5.02), 1.05)
    for i, (x_, t_) in enumerate(((-.72, .06), (0, -.03), (.36, .05))): boat_rod(m, (x_, ty + .06, -1.145), (t_, 1, .06 - .05 * i))
    m.save('boats/' + ('Pilothouse' if pilothouse else 'CenterConsole'))

def cyl_btn(m, p): addlathe(m, 'BlackRubber', [(0, .008), (.012, .007), (.015, 0)], T(*p) @ R('x', -58), 16)
def boat_rod(m, p, d):
    p, d = np.array(p, float), norm(np.array(d, float)); addtube(m, 'EvaFoam', [p, p + d * .42], [.018, .016], 14); addtube(m, 'CarbonRod', [p + d * .42, p + d * 1.2, p + d * 2.1 + [0, 0, .03]], [.010, .006, .0025], 10); M = look(p + d * .30 + np.array([0, 0, -.04]), d); addlathe(m, 'BoatReelGold', [(0, -.034), (.036, -.034), (.038, -.026), (.034, -.022), (.026, -.022), (.026, .022), (.034, .022), (.038, .026), (.036, .036), (0, .038)], M @ R('z', 90), 36, uvscale=.03); addtube(m, 'Chrome', [M[:3, 3] + M[:3, 0] * .04, M[:3, 3] + M[:3, 0] * .05 - M[:3, 2] * .05], .005, 8); addlathe(m, 'BlackRubber', [(0, 0), (.012, .003), (.012, .022), (0, .028)], T(*(M[:3, 3] + M[:3, 0] * .05 - M[:3, 2] * .05)) @ R('z', -90), 16)
    for k, r in ((.62, .016), (.95, .011), (1.3, .008), (1.65, .006), (2.0, .005)): q = p + d * k; a = np.linspace(0, 2 * np.pi, 20); addtube(m, 'ReelDark', q + np.array([0, 0, -r - .006]) + np.stack([np.cos(a) * r, 0 * a, np.sin(a) * r], 1), .0012, 6, caps=False)

def bass():
    m = Mesh(); L, B = 5.9, 2.25; s, z, hb, top, ins = hull(m, L, B, .52, .2, 'GelcoatNavyFlake', bow=.5, flare=.1, gun=.18, floor=.10, sheer=.18, stripe='GelcoatWhite'); at = lambda q, a: float(np.interp(q, z, a))
    for z0, z1, h in ((.55, 2.5, .44), (-2.75, -1.15, .40)): zz = np.linspace(z0, z1, 16); w = np.maximum(np.interp(zz, z, ins) - .01, .05); P = np.stack([np.stack([-w, 0 * w + h, zz], 1), np.stack([w, 0 * w + h, zz], 1)], 1).reshape(-1, 3); m.add('CarpetGrey', P, orient(P, grid_tris(2, 16), (0, -5, 0)), P[:, [0, 2]]); e = z0 if z0 > 0 else z1; addbox(m, 'CarpetGrey', (2 * at(e, ins) - .02, h - .1, .02), (0, h / 2 + .05, e), bevel=.004)
    for x in (-.42, .42): seat(m, x, .28, -.95, 'VinylGrey', .52); addbox(m, 'VinylGrey', (.5, .2, .42), (x, .2, -.95), bevel=.02)
    f = Field((-.1, .1, -.45), (.98, .98, .42), .010); x, y, zq = f.p; c = sd_box(f.p, (.46, .42, .08), (.36, .34, .24), .07); c = smax(c, (y - .70) * .9 - zq * .5, .03); v, t, n = surface(f, c); m.add('GelcoatNavyFlake', v, t, planar_uv(v, n), n); wheel(m, (.46, .68, -.24), 30); addbox(m, 'BlackRubber', (.26, .17, .035), (.46, .86, .02), R('x', 25), bevel=.01); addbox(m, 'ScreenGlow', (.23, .14, .004), (.46, .858, .001), R('x', 25), bevel=.001)
    g = np.linspace(-1, 1, 13); hh = np.linspace(0, 1, 6); W = np.stack([.46 + .34 * g[None] + 0 * hh[:, None], .74 + .24 * hh[:, None] + 0 * g[None], .30 - .10 * g[None] ** 2 - .14 * hh[:, None]], -1).reshape(-1, 3); m.add('Windscreen', W, orient(W, grid_tris(13, 6), (.46, .8, -2)))
    addlathe(m, 'VinylGrey', [(0, .36), (.18, .35), (.2, .3), (.17, .28), (0, .28)], T(0, .44, 1.7), 32); addtube(m, 'StainlessSteel', [(0, .44, 1.7), (0, .73, 1.7)], .025, 14); addtube(m, 'BlackRubber', [(-.12, .62, 2.75), (-.12, .70, 1.85)], .022, 12); addbox(m, 'BlackRubber', (.13, .10, .26), (-.12, .72, 1.75), bevel=.03, seg=4); outboard(m, (0, -.05, -3.08), .82, 'OutboardBlack')
    [addtube(m, 'CarbonRod', [(.3 + .12 * i, .47, .7), (.28 + .1 * i, .50, 2.3)], [.008, .002], 8) for i in range(3)]; m.save('boats/BassBoat')

def skiff():
    m = Mesh(); L, B = 5.2, 1.95; s, z, hb, top, ins = hull(m, L, B, .56, .16, 'AluPainted', bow=.55, flare=.15, gun=.07, floor=.02, thick=.04, inner='AluPainted'); at = lambda q, a: float(np.interp(q, z, a))
    for q in (-1.7, -.2, 1.25): addbox(m, 'AluPainted', (2 * at(q, ins) - .02, .34, .34), (0, .20, q), bevel=.02); addbox(m, 'BenchWood', (2 * at(q, ins) - .04, .025, .30), (0, .385, q), bevel=.006, grain=0, seed=int(q * 10) % 9)
    for q in np.linspace(-2.3, 1.9, 12): [addtube(m, 'AluPainted', [(sg * (at(q, ins) - .01), .05, q), (sg * (at(q, ins) + .005), at(q, top) - .03, q)], .012, 8) for sg in (-1, 1)]
    outboard(m, (0, -.02, -2.78), .72, 'OutboardBlack'); addbox(m, 'PaintRed', (.22, .28, .36), (.45, .18, -2.1), bevel=.03, seg=4); m.save('boats/Skiff')
    m = Mesh(); L, B = 4.8, 1.55; s, z, hb, top, ins = hull(m, L, B, .46, .12, 'VarnishedWood', bow=.42, flare=.35, gun=.05, floor=.0, transom=.62, sheer=.42, inner='VarnishedWood'); at = lambda q, a: float(np.interp(q, z, a))
    for q in (-1.5, -.1, 1.2): addbox(m, 'BenchWood', (2 * at(q, ins), .03, .24), (0, .28, q), bevel=.006, grain=0, seed=3)
    for q in np.linspace(-2.1, 1.9, 15): [addtube(m, 'VarnishedWood', [(sg * .05, .012, q), (sg * (at(q, ins) * .72), .06, q), (sg * (at(q, ins) - .005), at(q, top) - .02, q)], .011, 6) for sg in (-1, 1)]
    for sg in (-1, 1): addtube(m, 'BenchWood', [(sg * .30, .34, -1.6), (sg * .42, .36, .9)], .021, 12); addbox(m, 'BenchWood', (.13, .014, .55), (sg * .44, .36, 1.15), R('y', 4 * sg), bevel=.006)
    m.save('boats/Rowboat')

def stereo():
    """Boat stereo, in the boat's own space: two speaker cans clamped to the back legs of the T-top, facing the cockpit, and a head unit on the electronics box."""
    m = Mesh(); y = 2.55
    for sx in (-1, 1):
        M = T(sx * .66, y, -.86) @ R('y', 180 + sx * 8) @ R('x', 14)   # +z of the can points aft and a little down
        def on(prof, mat, sides=56, k=M): addlathe(m, mat, prof, k @ R('x', 90), sides)
        # Can: a bullet that closes behind, open in front, with a trim ring. Lathe profiles run radius, height; height is toward the listener.
        a = np.linspace(0, 1, 14); on([(.098 * math.sin(q * math.pi / 2), -.150 + .070 * (1 - math.cos(q * math.pi / 2))) for q in a] + [(.101, -.03), (.102, .045), (.100, .056)], 'GelcoatWhite'); on([(.100, .054), (.106, .056), (.108, .063), (.105, .070), (.097, .072), (.092, .066), (.090, .056)], 'StainlessSteel')
        # Behind the grille: rubber surround, cone, dome tweeter on its bridge.
        on([(.091, .057), (.088, .060), (.082, .064), (.076, .060), (.073, .054)], 'BlackRubber'); on([(.074, .055), (.050, .036), (.030, .022), (.026, .020)], 'EvaFoam'); on([(.027, .020), (.025, .034), (.020, .040), (.015, .046), (.008, .050), (0, .051)], 'StainlessSteel', 36)
        # Grille: rings on six spokes, bowed outward.
        bow = lambda r: .072 + .012 * (1 - (r / .095) ** 2)
        for r in (.018, .034, .050, .066, .082): t = np.linspace(0, 2 * np.pi, 49); P = np.stack([r * np.cos(t), r * np.sin(t), 0 * t + bow(r)], 1) @ M[:3, :3].T + M[:3, 3]; addtube(m, 'StainlessSteel', P, .0014, 6, caps=False)
        for k in range(6): t = k * math.pi / 3 + .26; r = np.linspace(.004, .094, 9); P = np.stack([r * math.cos(t), r * math.sin(t), bow(r) - .0012], 1) @ M[:3, :3].T + M[:3, 3]; addtube(m, 'StainlessSteel', P, .0018, 6)
        on([(.0085, .082), (.0080, .0855), (.0050, .0870), (0, .0875)], 'StainlessSteel', 28)
        # Clamp round the T-top leg, which passes here, with an arm to the can and two cap screws.
        q = min(np.linspace(0, 1, 400), key=lambda t: abs((1 - t) ** 2 * .62 + 2 * t * (1 - t) * 2.2 + t * t * 2.87 - y)); leg = np.array([sx * ((1 - q) ** 2 * .56 + 2 * q * (1 - q) * .60 + q * q * .78), y, -((1 - q) ** 2 * .52 + 2 * q * (1 - q) * .55 + q * q * .72)]); d = norm(2 * (1 - q) * np.array([sx * .04, 1.58, -.03]) + 2 * q * np.array([sx * .18, .67, -.17]))
        K = look(leg, d) @ R('x', 90); addlathe(m, 'BlackRubber', [(.0235, -.034), (.0265, -.034), (.0265, .034), (.0235, .034)], K, 32); addlathe(m, 'StainlessSteel', [(.026, -.028), (.036, -.028), (.038, -.025), (.038, .025), (.036, .028), (.026, .028)], K, 32); back = M[:3, 3] + M[:3, :3] @ np.array([0, 0, -.095]); addtube(m, 'StainlessSteel', [leg, (leg + back) / 2 + [0, .004, 0], back], [.017, .015, .017], 18)
        for e in (-.016, .016): addlathe(m, 'BlackRubber', [(.0055, 0), (.0055, .004), (.004, .006), (0, .006)], T(*(leg + d * e + np.array([sx * .037, 0, 0]))) @ R('z', -90 * sx), 16)
        w = [back + [0, -.02, 0], back + [sx * -.01, -.05, .03], leg + [sx * -.02, .06, .02], leg + d * .16 + [0, 0, .024], leg + d * .30 + [0, 0, .024]]; addtube(m, 'BlackRubber', w, .0032, 8)
    # Lathe profiles run from the bottom up, so that their faces look outward.
    # Head unit, set into the back of the electronics box under the roof.
    z = -.800; h = 2.812; x = .27; addbox(m, 'BlackRubber', (.200, .076, .016), (x, h, z - .004), bevel=.006, seg=4); addbox(m, 'ScreenGlow', (.092, .044, .003), (x - .018, h, z - .0125), bevel=.0008, grain=1)
    N = T(x + .068, h, z - .012) @ R('x', -90); addlathe(m, 'StainlessSteel', [(.0175, 0), (.0175, .002), (.0165, .015), (.0145, .017), (0, .017)], N, 40); addlathe(m, 'BlackRubber', [(.0225, 0), (.0215, .001), (.0175, .001)], N, 40)
    for i in range(3): addbox(m, 'StainlessSteel', (.013, .010, .004), (x - .083, h + .018 - .018 * i, z - .013), bevel=.0015)
    m.save('boats/Stereo')

def build(): stereo(); console(False); console(True); bass(); skiff()
