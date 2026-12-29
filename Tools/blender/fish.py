"""Fish as distance fields: jaws, gill covers, eyes, rayed fins and a spine of eight bones. Unit length, head toward +z."""
import numpy as np, math
from lvlib import *

S0 = [0, .012, .03, .06, .1, .15, .22, .32, .45, .6, .72, .8, .86, .9]
SPECIES = {
 'Trout':    dict(top=[.012, .030, .040, .051, .062, .072, .086, .099, .104, .088, .061, .046, .043, .047], bot=[-.014, -.034, -.045, -.056, -.068, -.077, -.089, -.099, -.102, -.082, -.052, -.040, -.040, -.045], wid=[.011, .025, .032, .038, .044, .049, .054, .057, .055, .043, .027, .016, .010, .006], jaw=.105, gape=19, eye=(.083, .018, .0145), gill=.205, dorsal=(.40, .53, .085, .3), tailfork=.32, spots=1),
 'Grayling': dict(top=[.002, .014, .023, .036, .051, .067, .086, .1, .1, .08, .055, .042, .039, .043], bot=[-.004, -.016, -.025, -.037, -.05, -.062, -.074, -.085, -.086, -.068, -.045, -.036, -.036, -.04], wid=[.004, .013, .02, .028, .036, .043, .048, .051, .048, .036, .022, .014, .009, .006], jaw=.06, gape=7, eye=(.072, .012, .0165), gill=.18, dorsal=(.30, .55, .16, .05), tailfork=.45),
 'Chinook':  dict(top=[.012, .030, .040, .052, .066, .083, .103, .121, .124, .1, .068, .049, .046, .052], bot=[-.020, -.040, -.050, -.060, -.073, -.089, -.105, -.118, -.12, -.096, -.06, -.043, -.042, -.048], wid=[.011, .025, .032, .040, .048, .055, .062, .067, .064, .049, .031, .018, .011, .007], jaw=.125, gape=13, eye=(.108, .012, .0115), gill=.235, dorsal=(.42, .54, .082, .35), tailfork=.2),
 'Char':     dict(top=[.0, .016, .027, .041, .055, .068, .081, .092, .096, .08, .055, .041, .038, .043], bot=[-.004, -.022, -.034, -.048, -.061, -.073, -.084, -.093, -.095, -.076, -.047, -.036, -.036, -.041], wid=[.004, .016, .025, .035, .043, .05, .055, .057, .054, .041, .025, .015, .009, .006], jaw=.125, gape=9, eye=(.08, .017, .0135), gill=.205, dorsal=(.42, .53, .08, .3), tailfork=.42),
 'Cod':      dict(top=[-.004, .014, .027, .045, .066, .087, .103, .106, .092, .064, .040, .028, .024, .026], bot=[-.012, -.036, -.052, -.071, -.092, -.112, -.126, -.128, -.106, -.066, -.038, -.026, -.022, -.024], wid=[.005, .024, .038, .053, .066, .075, .079, .074, .058, .038, .022, .013, .008, .005], jaw=.12, gape=14, eye=(.092, .028, .0165), gill=.25, dorsal=(.29, .41, .10, .1), tailfork=.06),
 'Halibut':  dict(top=[.0, .018, .034, .058, .088, .118, .152, .184, .19, .146, .082, .044, .032, .034], bot=[-.006, -.026, -.042, -.066, -.094, -.122, -.154, -.184, -.19, -.146, -.082, -.044, -.032, -.034], wid=[.004, .013, .02, .027, .033, .037, .041, .043, .04, .031, .02, .012, .008, .005], jaw=.085, gape=8, eye=(.085, .030, .0105), gill=.19, dorsal=(.13, .8, .075, 0), tailfork=.12),
 'Leviathan': dict(top=[.004, .02, .034, .052, .067, .076, .082, .086, .082, .066, .046, .033, .028, .03], bot=[-.02, -.046, -.06, -.076, -.086, -.089, -.092, -.094, -.088, -.068, -.044, -.03, -.026, -.028], wid=[.006, .026, .042, .058, .068, .07, .07, .068, .061, .046, .03, .02, .013, .008], jaw=.17, gape=27, eye=(.125, .034, .0085), gill=.25, dorsal=(.27, .78, .07, .15), tailfork=.5),
}
SPECIES['Flounder'] = dict(top=[.0, .020, .038, .064, .096, .128, .164, .196, .202, .158, .088, .050, .040, .044], bot=[-.008, -.030, -.048, -.074, -.104, -.134, -.168, -.198, -.202, -.158, -.088, -.050, -.040, -.044], wid=[.004, .013, .02, .027, .033, .037, .040, .041, .038, .029, .019, .012, .008, .005], jaw=.105, gape=11, eye=(.092, .030, .0125), gill=.205, dorsal=(.11, .82, .07, 0), tailfork=-.12)
SPECIES['SeaBass'] = dict(top=[.0, .022, .040, .066, .094, .118, .138, .150, .142, .108, .070, .052, .048, .052], bot=[-.010, -.036, -.050, -.070, -.090, -.108, -.122, -.130, -.122, -.090, -.058, -.044, -.042, -.046], wid=[.006, .022, .033, .045, .055, .062, .067, .067, .059, .043, .026, .016, .011, .007], jaw=.115, gape=12, eye=(.115, .040, .0195), gill=.27, dorsal=(.30, .74, .085, .1), tailfork=-.05)

def curve(xs, ys):
    """Smooth monotone interpolation through control points."""
    xs, ys = np.array(xs, F), np.array(ys, F); d = np.diff(ys) / np.diff(xs); m = np.concatenate([[d[0]], np.where(d[:-1] * d[1:] > 0, 2 * d[:-1] * d[1:] / np.where(np.abs(d[:-1] + d[1:]) < 1e-9, 1, d[:-1] + d[1:]), 0), [d[-1]]])
    def f(x): x = np.clip(x, xs[0], xs[-1]); i = np.clip(np.searchsorted(xs, x) - 1, 0, len(xs) - 2); h = xs[i + 1] - xs[i]; t = (x - xs[i]) / h; return ((1 + 2 * t) * (1 - t) ** 2 * ys[i] + t * (1 - t) ** 2 * h * m[i] + t * t * (3 - 2 * t) * ys[i + 1] + t * t * (t - 1) * h * m[i + 1]).astype(F)
    return f

FLAT = ('Halibut', 'Flounder')
EYED = ('Trout', 'Flounder')   # species with eyes that turn
BONES = [('Root', -1, (0, 0, .3))] + [(f'Spine{i}', i, (0, 0, .5 - s)) for i, s in enumerate([.22, .34, .45, .55, .65, .74, .82, .89])]
def spine_weights(z):
    s = .5 - np.asarray(z); k = np.array([.16, .22, .34, .45, .55, .65, .74, .82, .89]); i = np.clip(np.searchsorted(k, s) - 1, 0, 7); t = smooth(0, 1, np.clip((s - k[i]) / (k[i + 1] - k[i]), 0, 1)); w = np.zeros((len(s), 4), F); b = np.zeros((len(s), 4), np.int32); w[:, 0], w[:, 1] = 1 - t, t; b[:, 0], b[:, 1] = i, i + 1; return w, b

def fish(name, h, lod):
    sp = SPECIES[name]; top, bot, wid = (curve(S0, sp[k]) for k in ('top', 'bot', 'wid')); m = Mesh(); m.bones = list(BONES); J = sp['jaw']; lev = name == 'Leviathan'
    hm = max(max(sp['top']), -min(sp['bot'])); f = Field((-max(sp['wid']) - .012, min(sp['bot']) - .012 - J * math.sin(math.radians(sp['gape'])) * .6, .5 - .905), (max(sp['wid']) + .012, max(sp['top']) + .012, .512), h)
    def body(x, y, z, extra=0):
        s = .5 - z; w, t, b = wid(s) * np.sqrt(np.clip(1 - np.clip((s - .82) / .083, 0, 1) ** 2, .02, 1)) + extra, top(s) + extra, bot(s) - extra; cy, hy = (t + b) / 2, np.maximum((t - b) / 2, 1e-4); p = 2.25; k = ((np.abs(x) / w) ** p + (np.abs(y - cy) / hy) ** p) ** (1 / p); d = (k - 1) * np.minimum(w, hy) * 1.0; d = np.where(k > 1e-3, d, -np.minimum(w, hy)); return np.maximum(d, np.maximum(-s - extra, s - .9 + .020 * np.clip(np.abs(y - cy) / hy, 0, 1.2) ** 2))
    ym = lambda s: (bot(np.zeros(1, F))[0] + top(np.zeros(1, F))[0]) / 2 - .10 * s - (.35 * s * s if not lev else 0)   # mouth line
    hz, hy_ = .5 - J, ym(J); a = math.radians(sp['gape']); ca, sa = math.cos(a), math.sin(a); x, y, z = f.p; s = .5 - z
    up = body(x, y, z); up = np.where(s < J * 1.12, smax(up, -(y - ym(s)), .0035), up)
    cav = sd_ellipsoid(f.p, (0, ym(J * .5) + .001, .5 - J * .52), (wid(np.array([J * .4], F))[0] * .8, .016 if not lev else .026, J * .52)); up = smax(up, -cav, .004)
    # The lower jaw is the part under the mouth line. It turns about the hinge, and the turn fades out into the throat.
    zz, yy = z - hz, y - hy_; aw = a * smooth(J * 1.55, J * .7, s); cw, sw = np.cos(aw), np.sin(aw); zj, yj = zz * cw - yy * sw + hz, zz * sw + yy * cw + hy_; sj = .5 - zj; lo = body(x * (1 + .05 * smooth(J * 1.15, J * .85, s)), yj, zj); lo = np.where(sj < J * 1.05, smax(lo, yj - ym(np.minimum(sj, J)) + .0012, .003), smax(lo, yj - ym(np.array([J], F)) + .0012, .003)); lo = smax(lo, -sd_ellipsoid((x, yj, zj), (0, ym(J * .5) + .004, .5 - J * .5), (wid(np.array([J * .4], F))[0] * .74, .011, J * .47)), .004); lo = np.maximum(lo, s - J * 1.7)
    d = smin(up, lo, .006); tong = sd_ellipsoid((x, yj, zj), (0, ym(J * .6) - .006, .5 - J * .62), (wid(np.array([J * .4], F))[0] * .45, .005, J * .33)); d = smin(d, tong, .003)
    # Relief on the head: upper jaw bone, gill cover, cheek plate, eye socket, nostril.
    ym_ = np.where(s < J, ym(s), ym(J)); ax = np.abs(x); side = smooth(.3, .75, ax / np.maximum(wid(s), 1e-4)); mx = np.exp(-(((y - ym(s) - .0065) / .005) ** 2)) * smooth(.012, .03, s) * (1 - smooth(J * 1.12, J * 1.24, s)); d = d - .0024 * mx * side
    G = sp['gill']; cg = (top(np.array([G * .7], F))[0] + bot(np.array([G * .7], F))[0]) / 2 - .004; ry = (top(np.array([G * .75], F))[0] - bot(np.array([G * .75], F))[0]) * .47
    def plate(edge, back): q = np.clip((y - cg) / ry, -1.2, 1.2); e = edge - back * np.abs(q) ** 2.2 + .006 * np.sin(q * 3 + 1); return (e - s)
    pe = plate(G, .05); d = d - .0042 * smooth(-.0012, .0016, pe) * smooth(.095, .02, pe) * side; pp = plate(G * .77, .04); d = d - .0016 * smooth(-.0015, .0015, pp) * smooth(.05, .01, pp) * side; d = d + .0010 * np.exp(-((pe + .0022) / .0016) ** 2) * side
    es, ey, er = sp['eye']; ed = np.sqrt((s - es) ** 2 + (y - ey) ** 2); d = d - .0022 * np.exp(-((ed - er * 1.1) / (er * .28)) ** 2) * side + .004 * smooth(er * 1.02, er * .8, ed) * side; d = d + .0022 * np.exp(-((s - es * .48) ** 2 + (y - ey * 1.0 - .002) ** 2) / .0016 ** 2) * side
    d = d + .0007 * np.exp(-((y - (.006 + (top(s) + bot(s)) * .5)) / .0012) ** 2) * smooth(G, G + .03, s) * side * (1 - smooth(.84, .88, s))   # lateral line
    if lev: d = d - .0035 * np.abs(noise(z * 34, y * 40, x * 40, 3)) * smooth(.05, .3, s) - .003 * smooth(.2, .9, y / np.maximum(top(s), 1e-3)) * np.abs(np.sin(s * 95))
    gz = np.gradient(d.astype(F), h); g = np.sqrt(sum(q * q for q in gz)); d = d / np.clip(g, .35, 3); v, t, n = surface(f, d); sv = .5 - v[:, 2]; cy = (top(sv) + bot(sv)) / 2; hh = (top(sv) - bot(sv)) / 2; ang = np.arctan2(np.abs(v[:, 0]) / np.maximum(wid(sv), 1e-4), (v[:, 1] - cy) / np.maximum(hh, 1e-4)) / np.pi
    uv = np.stack([np.clip(sv, 0, 1), .005 + .73 * ang], 1); w, b = spine_weights(v[:, 2]); inner = body(v[:, 0], v[:, 1], v[:, 2]); zq, yq = v[:, 2] - hz, v[:, 1] - hy_; il = body(v[:, 0] * 1.06, zq * sa + yq * ca + hy_, zq * ca - yq * sa + hz); mouth = (np.minimum(inner, il) < -.0042) & (sv < J * 1.2); tm = mouth[t].all(1); mat = 'Fish' + name
    def sub(tt, mt):
        used = np.unique(tt); r = np.zeros(len(v), np.int32); r[used] = np.arange(len(used)); m.add(mt, v[used], r[tt], uv[used], n[used], w[used], b[used])
    if name in FLAT: blind = (v[t].mean(1)[:, 0] < -.0005) & ~tm; sub(t[~tm & ~blind], mat); sub(t[blind], 'FishHalibutBlind')
    else: sub(t[~tm], mat)
    if tm.any(): sub(t[tm], 'FishMouth')
    def add(mt, vv, tt, uu, nn=None): vv = np.asarray(vv, F); ww, bb = spine_weights(vv[:, 2]); m.add(mt, vv, tt, uu, nn, ww, bb)
    # Eyes: a cornea dome over an iris disc painted by the eye texture.
    eyes = [(1, es, ey, er), (-1, es, ey, er)] if name not in FLAT else [(1, es, ey, er), (1, es * .82, -ey * .35, er)]
    for sg, e_s, e_y, e_r in eyes:
        X = float(wid(np.array([e_s], F))[0]) * math.sqrt(max(.1, 1 - ((e_y - float((top(np.array([e_s], F)) + bot(np.array([e_s], F)))[0]) / 2) / float((top(np.array([e_s], F)) - bot(np.array([e_s], F)))[0] / 2)) ** 2)); 
        if name in EYED:   # a ball that can turn on its own bone, under a clear cornea that stays with the head
            R_ = e_r * 1.427; c = np.array([sg * (X - .0035 + e_r * .45 - R_), e_y, .5 - e_s]); side_ = 'EyeR' if sg > 0 and name not in FLAT or name in FLAT and e_y > 0 else 'EyeL'; k = len(m.bones); m.bones.append((side_, 0, tuple(c))); th = np.linspace(0, 1.75, 30 if lod == 0 else 10); aa = np.linspace(0, 2 * np.pi, 49 if lod == 0 else 17); rr = np.sin(th)[:, None]
            P = np.stack([np.broadcast_to(sg * np.cos(th)[:, None], (len(th), len(aa))), rr * np.sin(aa)[None], rr * np.cos(aa)[None]], -1).reshape(-1, 3) * R_ + c; ur = np.where(th < 1.5, np.minimum(np.sin(th) / math.sin(.817), .985), .985)[:, None] * .5; U = np.stack([.5 + ur * np.cos(aa)[None], .5 + ur * np.sin(aa)[None]], -1).reshape(-1, 2); w1 = np.zeros((len(P), 4), F); w1[:, 0] = 1; b1 = np.zeros((len(P), 4), np.int32); b1[:, 0] = k; m.add('FishEye', P.astype(F), orient(P, grid_tris(len(aa), len(th)), c), U, None, w1, b1)
            q = np.linspace(0, 1, 16); A = q * 1.15; r2 = np.sin(A)[:, None] / math.sin(1.15); hx = (np.cos(A) - math.cos(1.15)) / (1 - math.cos(1.15)); P = np.stack([np.broadcast_to(sg * (X - .0032 + hx[:, None] * e_r * .56), (16, len(aa))), e_y + r2 * e_r * 1.05 * np.sin(aa)[None], .5 - e_s + r2 * e_r * 1.05 * np.cos(aa)[None]], -1).reshape(-1, 3); add('FishCornea', P, orient(P, grid_tris(len(aa), 16), (sg * (X - .03), e_y, .5 - e_s)), np.zeros((len(P), 2))); continue
        q = np.linspace(0, 1, 14); aa = np.linspace(0, 2 * np.pi, 33); A = q * 1.15; rr = np.sin(A) / math.sin(1.15); hx = (np.cos(A) - math.cos(1.15)) / (1 - math.cos(1.15)); P = np.stack([sg * (X - .0035 + hx[:, None] * e_r * .45 + aa[None] * 0), e_y + rr[:, None] * e_r * 1.04 * np.sin(aa)[None], .5 - e_s + rr[:, None] * e_r * 1.04 * np.cos(aa)[None]], -1).reshape(-1, 3); tt = orient(P, grid_tris(33, 14), (sg * (X - .03), e_y, .5 - e_s)); U = np.stack([.5 + .5 * rr[:, None] * np.cos(aa)[None], .5 + .5 * rr[:, None] * np.sin(aa)[None]], -1).reshape(-1, 2); add('FishEye' + ('Lev' if lev else ''), P, tt, U)
    # Fins. Each is a membrane of nu rays by nv steps, with its own strip of the texture.
    nu, nv = (120, 26) if lod == 0 else (30, 7); u, vv = np.linspace(0, 1, nu), np.linspace(0, 1, nv)
    def fin(cell, base, tipdir, length, rays, wave=.003, sidebend=None, rag=.012):
        """base(u) -> point, tipdir(u) -> direction, length(u) -> metres."""
        B, D, L = base(u), norm(tipdir(u)), length(u) * (1 - rag * np.abs(np.sin(u * rays * np.pi)) - rag * .8 * (noise(u * 9, u * 0 + cell) > .25)); P = B[None] + D[None] * (L[None] * vv[:, None])[..., None]; nn = norm(np.cross(np.gradient(B, axis=0) + 1e-9, D)); q = wave * np.sin(u * rays * 2 * np.pi)[None] * (.25 + .75 * vv[:, None]) * .35 + .5 * wave * np.sin(vv[:, None] * 3 + u[None] * 4) * vv[:, None] * 3
        P = P + nn[None] * q[..., None]
        if sidebend is not None: P = P + np.asarray(sidebend)[None, None] * (vv[:, None] ** 2)[..., None]
        tt = grid_tris(nu, nv); U = np.stack([(cell + .03 + .94 * np.broadcast_to(u[None], P.shape[:2])) / 6, np.broadcast_to(.76 + .235 * vv[:, None], P.shape[:2])], -1); add(mat + 'Fin', P.reshape(-1, 3), tt, U.reshape(-1, 2))
    T_ = lambda q: top(q) - .003; B_ = lambda q: bot(q) + .003; st = lambda a, b, c: np.stack(np.broadcast_arrays(a, b, c), -1).astype(np.float64)
    a0, a1, hgt, sweep = sp['dorsal']; H = 0 * u
    shape = (lambda q: hgt * np.clip(smooth(0, .22, q), .05, 1) * (1 - .62 * q ** 1.25)) if name not in ('Grayling', 'Halibut', 'Leviathan', 'Flounder', 'SeaBass') else (lambda q: hgt * (.55 + .5 * np.sin(np.pi * np.clip(q * .9 + .12, 0, 1)))) if name == 'Grayling' else (lambda q: hgt * np.sin(np.pi * np.clip(q, .02, .98)) ** .55)
    fin(0, lambda q: st(H, T_(a0 + (a1 - a0) * q), .5 - (a0 + (a1 - a0) * q)), lambda q: st(H, 1 + H, -(.42 + sweep + .5 * q)), shape, 13 if name not in ('Halibut', 'Leviathan', 'Flounder') else 60)
    an0, an1, ah = (.67, .76, .072) if name not in ('Cod', 'Halibut', 'Leviathan', 'Flounder') else (.47, .6, .06) if name == 'Cod' else (.2, .8, .075) if name in FLAT else (.55, .8, .055)
    fin(1, lambda q: st(H, B_(an0 + (an1 - an0) * q), .5 - (an0 + (an1 - an0) * q)), lambda q: st(H, -1 + H, -(.5 + .45 * q)), (lambda q: ah * np.clip(smooth(0, .2, q), .06, 1) * (1 - .6 * q)) if name not in FLAT else (lambda q: ah * np.sin(np.pi * np.clip(q, .02, .98)) ** .55), 12 if name not in FLAT else 55)
    if name == 'Cod':
        for a_, b_, l_ in ((.45, .59, .062), (.63, .75, .05)): fin(0, lambda q: st(H, T_(a_ + (b_ - a_) * q), .5 - (a_ + (b_ - a_) * q)), lambda q: st(H, 1 + H, -(.5 + .5 * q)), lambda q: l_ * np.clip(smooth(0, .2, q), .06, 1) * (1 - .6 * q), 15)
        fin(1, lambda q: st(H, B_(.63 + .12 * q), .5 - (.63 + .12 * q)), lambda q: st(H, -1 + H, -(.5 + .5 * q)), lambda q: .045 * np.clip(smooth(0, .2, q), .06, 1) * (1 - .6 * q), 13); tq = np.linspace(0, 1, 10); vt, tt, ut, nt = tube(np.stack([0 * tq, ym(.02) - .045 - .05 * tq, .5 - .028 - .012 * tq ** 2], 1), .003 * (1.1 - tq), 8); add(mat, vt, tt, np.full((len(vt), 2), .3), nt)
    if name in ('Trout', 'Grayling', 'Chinook', 'Char'): fin(5, lambda q: st(H, T_(.7 + .025 * q), .5 - (.7 + .025 * q)), lambda q: st(H, .62 + H, -1 + .2 * q), lambda q: .036 * np.sin(np.pi * np.clip(.15 + q * .8, 0, 1)) ** .6, 1, .0006, rag=0)
    fk = sp['tailfork']; th = {'Halibut': .13, 'Cod': .085, 'Leviathan': .16}.get(name, .115); s_t = .885; yt, yb = float(top(np.array([s_t], F))[0]), float(bot(np.array([s_t], F))[0])
    def tdir(q): A = lerp(1, -1, q); return st(H, A * (.98 if name != 'Leviathan' else 1.4) * (.55 + .45 * np.abs(A)), -(1 + H))
    tl = {'Leviathan': .17}.get(name, .118); fin(4, lambda q: st(H, lerp(yt, yb, q) * .95, -.385 - .012 * np.sin(np.pi * q)), tdir, lambda q: tl * (1 - fk * (1 - np.abs(1 - 2 * q) ** 1.5)) * (1 + .22 * np.abs(1 - 2 * q) ** 3) , 22, .0028)
    for sg in (-1, 1):
        ps = G + .012; X = float(wid(np.array([ps], F))[0]); Yp = float(bot(np.array([ps], F))[0]) * (.52 if name not in FLAT else .1); lp = {'Cod': .11, 'Leviathan': .13, 'Halibut': .085}.get(name, .118)
        fin(2, lambda q: st(sg * (X * .80 + H), Yp - .014 * q, .5 - ps - .006 * q), lambda q: st(sg * (.55 + .1 * q), -.42 - .34 * q, -1 + .25 * q), lambda q: lp * (1 - .55 * q ** 1.1) * np.clip(smooth(-.05, .15, q), .3, 1), 12, .0022, (sg * -.006, 0, 0))
        if name in FLAT: continue
        vs = .30 if name == 'Cod' else .52; Xv = float(wid(np.array([vs], F))[0]); Yv = float(bot(np.array([vs], F))[0]); fin(3, lambda q: st(sg * (Xv * .36 + H), Yv * .955 + .002 * q, .5 - vs - .024 * q), lambda q: st(sg * (.35 + H), -.75 + .25 * q, -1 + .1 * q), lambda q: .078 * (1 - .5 * q) * np.clip(smooth(-.05, .15, q), .3, 1), 9, .002)
    if lod == 0:   # teeth
        r = np.random.RandomState(3); nt_ = 30 if lev else 15; k = .011 if lev else .0026
        for sg in (-1, 1):
            for i in range(nt_):
                q = J * (.05 + .85 * (i + .5) / nt_); X = float(wid(np.array([q], F))[0]) * .86; L = k * r.uniform(.6, 1.3) * (1.5 if i % 5 == 0 and lev else 1); p = np.array([sg * X * .93, float(ym(q)) + .0015, .5 - q]); vt, tt, ut, nt = tube(np.array([p, p + [0, -L * .6, -.1 * L], p + [-sg * L * .12, -L, -L * .25]]), np.array([L * .2, L * .13, L * .02]), 7); add('FishTooth', vt, tt, ut, nt)
                yq_, zq_ = float(ym(q)) - .0025 - hy_, .5 - q - hz; p = np.array([sg * X * .87, -zq_ * sa + yq_ * ca + hy_, zq_ * ca + yq_ * sa + hz]); vt, tt, ut, nt = tube(np.array([p, p + [0, L * .6, -.05 * L], p + [0, L, -L * .2]]), np.array([L * .2, L * .13, L * .02]), 7); add('FishTooth', vt, tt, ut, nt)
    if name in FLAT: 
        M = R('z', 90)   # the eyed side turns up
        m.bones = [(n_, p_, tuple(np.array(c_) @ M[:3, :3].T)) for n_, p_, c_ in m.bones]
        for l in m.parts.values():
            for p in l: p[0] = (p[0] @ M[:3, :3].T).astype(F); p[1] = (p[1] @ M[:3, :3].T).astype(F)
    m.save(f'fish/{name}_LOD{lod}')

def build():
    for n in SPECIES: fish(n, .0016 if n in ('Trout', 'Chinook', 'Leviathan') else .002, 0); fish(n, .0052, 1)
