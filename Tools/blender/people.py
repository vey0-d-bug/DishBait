"""Hands with nails and creases, fingerless gloves, sleeves, and full anglers with a skeleton."""
import numpy as np, math
from lvlib import *

FING = {'index': ((.027, 0, .092), (.044, .027, .022), .0094), 'middle': ((.007, .002, .096), (.048, .031, .023), .0097), 'ring': ((-.013, .001, .091), (.044, .029, .023), .0092), 'pinky': ((-.031, -.003, .082), (.035, .022, .020), .0080)}

def finger_joints(base, lens, flex, spread):
    """Flex bends toward -y (the palm), spread turns about y."""
    p = np.array(base, float); P = [p]; a = 0; s = math.radians(spread); up = []
    for l, f in zip(lens, flex): a += math.radians(f); d = np.array([math.sin(s) * math.cos(a), -math.sin(a), math.cos(s) * math.cos(a)]); up.append(np.array([math.sin(s) * math.sin(a), math.cos(a), math.cos(s) * math.sin(a)])); p = p + d * l; P.append(p)
    return P, up

def hand(pose, h=.0008, glove=False, wrist_len=.05, seed=0, arm=(0, 0, -1)):
    """Left hand: palm faces -y, fingers +z, thumb +x. pose: finger -> (flex3, spread), 'thumb' -> three directions."""
    J = {k: finger_joints(FING[k][0], FING[k][1], *pose[k]) for k in FING}; tb = np.array(pose.get('thumb_base', (.026, -.012, .024)), float); tl = (.044, .035, .028); TJ = [tb]
    for d, l in zip(pose['thumb'], tl): TJ.append(TJ[-1] + norm(np.array(d, float)) * l)
    A_ = norm(np.array(arm, float)); mid = np.array([.001, -.001, .004]) + norm(np.array([0, 0, -1.]) + A_) * .034; end = mid + A_ * (wrist_len + .045); pts = np.array([p for P, _ in J.values() for p in P] + TJ + [end + .02, end - .02]); f = Field(pts.min(0) - .02, pts.max(0) + .02, h); p = f.p; x, y, z = p
    palm = smin(sd_cone(p, (.002, -.001, .012), mid, .0225, .0215), sd_cone(p, mid, end, .0215, .0255), .012); sq = sd_ellipsoid(p, (.001, -.001, .006), (.029, .0175, .036)); palm = smin(palm, sq, .018)
    for k, r in (('index', .0125), ('middle', .0125), ('ring', .0118), ('pinky', .0108)): b = J[k][0][0]; palm = smin(palm, sd_cone(p, (b[0] * .55, -.003, .012), b + [0, -.0035, -.004], .0142, r), .017)
    palm = smin(palm, sd_ellipsoid(p, (-.026, -.0125, .035), (.0125, .0115, .031)), .014); palm = smin(palm, sd_cone(p, (.012, -.008, .012), TJ[1], .0165, .0128), .016); palm = smin(palm, sd_ellipsoid(p, (.024, -.012, .036), (.0145, .0135, .024)), .012); web = sd_cone(p, TJ[1], J['index'][0][0] + np.array([-.004, -.008, -.018]), .007, .009); palm = smin(palm, web, .018)
    for k in FING: b = J[k][0][0]; palm = smin(palm, sd_cone(p, (b[0] * .35, .0145, .008), b + [0, .0062, -.012], .0016, .0021), .0065); palm = smin(palm, sd_ellipsoid(p, b + [0, .0022, -.003], (.0078, .0072, .0088)), .006)
    d = palm; nails = None; creases = np.zeros(1, F)
    for k in list(FING) + ['thumb']:
        P, ups = (J[k][0], J[k][1]) if k != 'thumb' else (TJ, None); r = FING[k][2] if k != 'thumb' else .0112; fd = None; rs = [r * 1.06, r * .97, r * .88, r * .74] if k != 'thumb' else [r * 1.12, r * 1.0, r * 1.0, r * .82]
        for i in range(3):
            a, b = P[i], P[i + 1]; c = sd_cone(p, a, b, rs[i], rs[i + 1]); fd = c if fd is None else smin(fd, c, .0035)
            ax = norm(b - a); upv = ups[i] if ups else norm(np.cross(np.cross(ax, np.array(pose['thumb_up'], float)), ax)); pad = (a + b) / 2 - upv * rs[i] * .28; fd = smin(fd, sd_cone(p, pad - ax * .006, pad + ax * .007, rs[i + 1] * .9, rs[i + 1] * .82), .005)
            if i > 0: q = (x - a[0]) * ax[0] + (y - a[1]) * ax[1] + (z - a[2]) * ax[2]; rad = (x - a[0]) * upv[0] + (y - a[1]) * upv[1] + (z - a[2]) * upv[2]; g = np.exp(-((x - a[0]) ** 2 + (y - a[1]) ** 2 + (z - a[2]) ** 2) / .0105 ** 2); fd = smin(fd, sd_ellipsoid(p, a + upv * rs[i] * .13, (rs[i] * 1.03, rs[i] * .98, rs[i] * 1.0)), .004); fd = fd + g * (.00042 * np.sin(q * 2 * np.pi / .0021 + 1.4 * np.sin(rad * 420)) * smooth(0, .006, rad) + .0008 * np.exp(-(q / .0011) ** 2) * smooth(-.002, -.007, rad))
            if i == 2:
                e = b + ax * rs[3] * .15; c0 = e - ax * r * .55 + upv * rs[3] * .60; sd = np.cross(upv, ax); M = np.eye(4); M[:3, 0], M[:3, 1], M[:3, 2] = sd, upv, ax; w = rs[3]; nb = sd_box(p, c0, (w * .74, w * .8, w * .92), w * .42, M); shell = np.abs(fd + .0002) - .00085; nail = smax(nb, shell, .0008); nails = nail if nails is None else np.minimum(nails, nail); fd = fd + .0007 * np.exp(-(nb / .0006) ** 2) * smooth(0, .003, (x - b[0]) * upv[0] + (y - b[1]) * upv[1] + (z - b[2]) * upv[2])
        d = smin(d, fd, .0055)
    fine = .00016 * noise(x * 900, y * 900, z * 900, 5) + .0004 * fbm(x * 90, y * 90, z * 90, 3, 6); d = d + fine; m = Mesh()
    if glove:
        gd = palm - .0021
        for k in list(FING) + ['thumb']:
            P = J[k][0] if k != 'thumb' else TJ; r = (FING[k][2] if k != 'thumb' else .0112) * 1.05; i = 0; cut = .8; a, b = P[0], P[1]; e = a + (b - a) * cut
            if k == 'thumb': gg = smin(sd_cone(p, a, b, r * 1.12 + .0022, r + .0022), sd_cone(p, P[1], P[1] + (P[2] - P[1]) * .45, r + .0022, r + .0021), .004); e = P[1] + (P[2] - P[1]) * .42; a = P[1]; b = P[2]
            else: gg = sd_cone(p, a, b, r + .0023, r * .95 + .0022)
            ax = norm(b - a); cutd = (x - e[0]) * ax[0] + (y - e[1]) * ax[1] + (z - e[2]) * ax[2]; near = np.sqrt((x - e[0]) ** 2 + (y - e[1]) ** 2 + (z - e[2]) ** 2) < .035; gg = smax(gg, cutd, .0012); gg = gg - .0006 * np.exp(-((cutd + .003) / .0014) ** 2); gd = smin(gd, gg, .006)
            hole = sd_cone(p, a, a + ax * .09, r * 1.0, r * .9) if False else None
        wr = (x - mid[0]) * -A_[0] + (y - mid[1]) * -A_[1] + (z - mid[2]) * -A_[2] + .010; gd = gd - .0011 * np.exp(-((wr) / .007) ** 2); gd = gd + .0008 * np.exp(-((wr - .012) / .0012) ** 2) + .0008 * np.exp(-((x - .0165) / .0009) ** 2) * (y > 0) + .0008 * np.exp(-((x + .006) / .0009) ** 2) * (y > 0); fold = fbm(x * 46, y * 60, z * 70, 4, 11); gd = gd - .0011 * np.maximum(fold, -.1) - .0008 * np.sin(z * 520 + 5 * fold) * smooth(.02, -.02, z) * .8; gv, gt, gn = surface(f, gd); leather = (gv[:, 1] < -.004) | ((np.abs(gv[:, 0] - .02) < .012) & (gv[:, 1] < .008)); tl_ = leather[gt].all(1)
        for tt, mat in ((gt[~tl_], 'GloveFabric'), (gt[tl_], 'GloveLeather')):
            if len(tt): used = np.unique(tt); r_ = np.zeros(len(gv), np.int32); r_[used] = np.arange(len(used)); m.add(mat, gv[used], r_[tt], planar_uv(gv[used], gn[used]), gn[used])
        d = smax(d, -(gd + .0016), .0008)
    v, t, n = surface(f, d); m.add('Skin', v, t, planar_uv(v, n), n); nv, nt, nn = surface(f, nails); m.add('Nail', nv, nt, planar_uv(nv, nn), nn); return m, J, TJ

def sleeve(m, a, b, ra, rb, mat='JacketOlive', cuff='JacketOlive', seed=0, h=.0016, strap=True):
    """Sleeve from a (at the wrist) to b (toward the elbow)."""
    a, b = np.array(a, float), np.array(b, float); R_ = max(ra, rb) + .022; lo, hi = np.minimum(a, b) - R_, np.maximum(a, b) + R_; f = Field(lo, hi, h); p = f.p; ax = norm(b - a); L = np.linalg.norm(b - a); q = sum((p[i] - a[i]) * ax[i] for i in range(3)); s = np.clip(q / L, 0, 1); ref = norm(np.cross(ax, (0, 1, 0))); r2 = np.cross(ax, ref); u = sum((p[i] - a[i]) * ref[i] for i in range(3)); w = sum((p[i] - a[i]) * r2[i] for i in range(3)); th = np.arctan2(w, u); rad = np.sqrt(u * u + w * w); warp = fbm(np.cos(th) * 1.1 + seed, np.sin(th) * 1.1, q * 13, 3, seed + 2); fold = np.abs(noise(np.cos(th) * 1.5 + seed, np.sin(th) * 1.5, q * 21 + warp * 1.7, seed)); fold2 = 1 - np.abs(noise(np.cos(th + 2) * 1.2, np.sin(th + 2) * 1.2 + seed, q * 34 + warp * 2.2, seed + 7)); tw = np.sin(q * 62 + 2.2 * np.sin(th - .6) + 2.6 * warp); r = ra + (rb - ra) * s ** .7 + .0050 * np.maximum(tw, -.35) * smooth(.05, .22, s) * (.65 + .35 * np.cos(th - 2)) + .0022 * (fold - .25) * smooth(.05, .2, s) + .0022 * warp
    cf = q < .062; r = np.where(cf, ra + .0032 + .0008 * warp, r); r = r - .0012 * np.exp(-((q - .062) / .0016) ** 2) - .0006 * np.exp(-((q - .056) / .0009) ** 2) - .0006 * np.exp(-((q - .006) / .0009) ** 2)
    if strap: sm = (np.abs(q - .032) < .017) & (np.abs(th - .8) < .9); r = np.where(sm, r + .0026, r)
    outer = rad - r; inner = rad - (r - .0035); d = np.maximum(outer, np.maximum(-q, q - L)); d = np.maximum(d, -np.maximum(inner, q - .05)); v, t, n = surface(f, d); m.add(mat, v, t, planar_uv(v, n), n)

GRIP = {'index': ((62, 68, 38), 4), 'middle': ((66, 74, 42), 0), 'ring': ((69, 76, 42), -4), 'pinky': ((72, 74, 40), -9), 'thumb': ((.62, -.45, .62), (-.05, -.42, .92), (-.55, -.22, .8)), 'thumb_up': (.55, .85, .2)}
PINCH = {'index': ((52, 62, 26), 3), 'middle': ((60, 70, 36), 0), 'ring': ((66, 76, 42), -4), 'pinky': ((68, 76, 40), -8), 'thumb': ((.5, -.62, .6), (.0, -.42, .92), (-.15, -.16, .98)), 'thumb_up': (.8, .55, 0)}
CRADLE = {'index': ((18, 22, 14), 7), 'middle': ((16, 24, 16), 1), 'ring': ((20, 26, 16), -5), 'pinky': ((26, 28, 18), -13), 'thumb': ((.86, .12, .5), (.72, .36, .62), (.55, .4, .72)), 'thumb_up': (-.4, .9, 0)}
WRAP = {'index': ((38, 42, 24), 5), 'middle': ((42, 46, 26), 0), 'ring': ((46, 48, 28), -4), 'pinky': ((50, 48, 28), -10), 'thumb': ((.75, -.5, .45), (.42, -.66, .62), (.12, -.6, .8)), 'thumb_up': (.8, .5, .2)}

def save_hand(name, pose, glove, right, arm, mat='JacketOlive', wr=.0345, ro=.050):
    m, J, TJ = hand(pose, glove=glove, arm=arm); d = np.array(arm, float); u = norm(d); st = np.array([.001, -.001, .004]) + norm(np.array([0, 0, -1.]) + u) * .034 + u * .012; sleeve(m, st, st + d, wr, ro, mat, seed=len(name))
    if right: o = Mesh(); o.merge(m, S(-1, 1, 1)); m = o
    m.save('people/' + name)

BN = [('Hips', -1, (0, .95, 0)), ('Spine', 0, (0, 1.12, 0)), ('Chest', 1, (0, 1.30, 0)), ('Head', 2, (0, 1.53, 0)), ('UpperArmL', 2, (-.185, 1.43, 0)), ('LowerArmL', 4, (-.36, 1.205, 0)), ('HandL', 5, (-.525, .985, .02)), ('UpperArmR', 2, (.185, 1.43, 0)), ('LowerArmR', 7, (.36, 1.205, 0)), ('HandR', 8, (.525, .985, .02)), ('ThighL', 0, (-.095, .92, 0)), ('ShinL', 10, (-.11, .5, .012)), ('FootL', 11, (-.12, .085, -.02)), ('ThighR', 0, (.095, .92, 0)), ('ShinR', 13, (.11, .5, .012)), ('FootR', 14, (.12, .085, -.02))]
ENDS = {0: (0, 1.08, 0), 1: (0, 1.28, 0), 2: (0, 1.5, 0), 3: (0, 1.75, .01), 4: (-.36, 1.205, 0), 5: (-.525, .985, .02), 6: (-.60, .885, .03), 7: (.36, 1.205, 0), 8: (.525, .985, .02), 9: (.60, .885, .03), 10: (-.11, .5, .012), 11: (-.12, .085, -.02), 12: (-.125, .03, .16), 13: (.11, .5, .012), 14: (.12, .085, -.02), 15: (.125, .03, .16)}
def weights(v, allow=None):
    D = np.full((len(v), 16), 9., F)
    for i, (_, _, p) in enumerate(BN):
        if allow and i not in allow: continue
        a, b = np.array(p), np.array(ENDS[i]); e = b - a; t = np.clip(((v - a) @ e) / (e @ e), 0, 1); D[:, i] = np.linalg.norm(v - a - t[:, None] * e, axis=1)
    side = v[:, 0]; 
    for i in (4, 5, 6, 10, 11, 12): D[side > .02, i] = 9
    for i in (7, 8, 9, 13, 14, 15): D[side < -.02, i] = 9
    W = 1 / np.maximum(D, .012) ** 5; idx = np.argsort(-W, 1)[:, :4]; w = np.take_along_axis(W, idx, 1); return (w / w.sum(1, keepdims=True)).astype(F), idx.astype(np.int32)

def person(name, storm=False, h=.0062, vest=True, pack=False, beard=False, lod=0):
    m = Mesh(); m.bones = BN; A = np.array; body = Field((-.68, .55, -.24), (.68, 1.62, .28), h); p = body.p; x, y, z = p; bulk = .022 if storm else .010
    def put(f, d, mat, allow=None): v, t, n = surface(f, d); w, b = weights(v, allow); m.add(mat, v, t, planar_uv(v, n), n, w, b)
    f1 = fbm(x * 9, y * 9, z * 9, 4, 3); rid = 1 - np.abs(noise(x * 11 + f1, y * 17 + f1 * 2, z * 11, 8)); rid2 = np.abs(noise(x * 7, y * 26 + 3 * f1, z * 7, 9))
    tor = sd_ellipsoid(p, (0, 1.29, -.005), (.185 + bulk, .235, .122 + bulk)); tor = smin(tor, sd_ellipsoid(p, (0, 1.05, 0), (.168 + bulk, .2, .125 + bulk)), .08); tor = smin(tor, sd_cone(p, (-.15, 1.435, -.01), (.15, 1.435, -.01), .062 + bulk, .062 + bulk), .06); tor = smin(tor, sd_cone(p, (0, 1.45, 0), (0, 1.53, .005), .072, .066 + bulk * .4), .05); tor = smin(tor, sd_cone(p, (0, .97, 0), (0, .86, 0), .155 + bulk, .168 + bulk), .06); tor = np.maximum(tor, (.80 if storm else .855) - y); arms = None
    for s in (-1, 1): a = chain(p, [(s * .185, 1.43, 0), (s * .36, 1.205, 0), (s * .515, 1.0, .018)], [.066 + bulk, .054 + bulk, .042 + bulk], .03); arms = a if arms is None else np.minimum(arms, a)
    jk = smin(tor, arms, .05); el = np.exp(-(np.minimum((x - .36) ** 2, (x + .36) ** 2) + (y - 1.205) ** 2) / .012); amp = .010 if not storm else .014; jk = jk - amp * (rid - .72) * (.6 + 1.4 * el) - .006 * (rid2 - .2) * (.5 + el) + .0025 * np.exp(-(x / .003) ** 2) * (z > 0); put(body, jk, 'OilskinYellow' if storm else 'JacketCloth', None)
    if vest and not storm:
        vd = smin(tor, sd_cone(p, (0, 1.4, 0), (0, 1.0, 0), .1, .12), .05) - .014 - .004 * (rid - .7); vd = np.maximum(vd, -(tor - .004)); vd = np.maximum(vd, np.maximum(.93 - y, np.abs(x) - (.175 - .25 * np.maximum(0, y - 1.33)))); vd = np.maximum(vd, y - 1.475 + .3 * np.abs(np.abs(x) - .1)); vd = np.maximum(vd, .012 - np.abs(x) + 9 * (z < 0)); 
        for s in (-1, 1):
            for yy, hh in ((1.29, .05), (1.06, .062)): bx = sd_box(p, (s * .092, yy, .118 + (.012 if yy < 1.2 else 0)), (.052, hh, .026), .012); fl = sd_box(p, (s * .092, yy + hh * .72, .128 + (.012 if yy < 1.2 else 0)), (.055, .018, .026), .006); vd = smin(vd, np.minimum(bx, fl), .006)
        put(body, vd, 'VestCloth', (0, 1, 2))
    if storm:
        lv = np.maximum(tor - .034 - .003 * (rid - .7), -(tor - .005)); band = np.minimum(np.abs(np.abs(x) - .1 - .02 * (1.3 - y)) - .045, np.maximum(np.abs(y - 1.42) - .05, 9 * (z > .0) - (z < 0) * 0)); lv = smax(lv, np.maximum(band, np.maximum(1.1 - y, y - 1.5)), .012); put(body, lv, 'LifeVest', (0, 1, 2)); bl = np.maximum(tor - .020, -(tor - .008)); st = np.minimum(np.abs(y - 1.09) - .021, np.abs(y - 1.27) - .017); st = np.minimum(st, np.where(z < 0, np.abs(np.abs(x) - .10) - .018, 9)); put(body, np.maximum(np.maximum(bl, st), np.maximum(1.0 - y, y - 1.42)), 'BlackRubber', (0, 1, 2))
    legs = Field((-.26, .06, -.18), (.26, 1.02, .2), h); p = legs.p; x, y, z = p; f1 = fbm(x * 9, y * 9, z * 9, 4, 13); rid = 1 - np.abs(noise(x * 12 + f1, y * 19 + 2 * f1, z * 12, 18)); d = None
    for s in (-1, 1): a = chain(p, [(s * .095, .93, 0), (s * .11, .5, .012), (s * .12, .11, -.018)], [.088 + bulk, .066 + bulk * 1.3, .058 + bulk * 1.3], .04); d = a if d is None else smin(d, a, .02)
    d = smin(d, sd_ellipsoid(p, (0, .93, -.01), (.158 + bulk, .11, .118 + bulk)), .05); kn = np.exp(-((y - .5) ** 2) / .012) + .8 * np.exp(-((y - .2) ** 2) / .01); d = d - .009 * (rid - .7) * (.6 + kn); cutb = .27 if storm else .30; put(legs, np.maximum(d, (cutb - .05) - y), 'OilskinYellow' if storm else 'TrouserCloth', (0, 10, 11, 13, 14)); bt = None
    for s in (-1, 1):
        a = chain(p, [(s * .115, .33, .0), (s * .12, .1, -.02)], [.074 + bulk * .8, .05], .03); bt = a if bt is None else np.minimum(bt, a)
    ft = Field((-.21, -.005, -.13), (.21, .36, .22), h * .8); p = ft.p; x, y, z = p; bt = None
    for s in (-1, 1): a = chain(p, [(s * .115, .33, 0), (s * .12, .1, -.02)], [.076 + bulk * .6, .052], .03); f_ = smin(sd_ellipsoid(p, (s * .125, .055, .05), (.05, .06, .115)), sd_ellipsoid(p, (s * .12, .06, -.03), (.044, .06, .055)), .03); a = smin(a, f_, .04); sole = sd_box(p, (s * .124, .012, .038), (.043, .013, .118), .012); a = smin(a, sole, .006); bt = a if bt is None else np.minimum(bt, a)
    bt = np.maximum(bt, -y + .0); bt = np.maximum(bt, y - .33); bt = bt - .0025 * np.sin(y * 160) * (y < .02) - .004 * (1 - np.abs(noise(x * 20, y * 40, z * 20, 4)) - .7) * smooth(.05, .15, y); put(ft, bt, 'BootRubber', (11, 12, 14, 15))
    # Head
    hh = h * .55; hf = Field((-.15, 1.47, -.17), (.15, 1.83, .2), hh); p = hf.p; x, y, z = p; ax = np.abs(x); q = (ax, y, z); hd = sd_ellipsoid(p, (0, 1.672, -.012), (.0765, .103, .096)); hd = smin(hd, sd_ellipsoid(p, (0, 1.60, .024), (.056, .062, .062)), .045); hd = smin(hd, sd_ellipsoid(p, (0, 1.566, .056), (.024, .018, .022)), .03); hd = smin(hd, sd_cone(p, (0, 1.665, .082), (0, 1.624, .108), .0085, .0125), .014); hd = smin(hd, sd_ellipsoid(q, (.0105, 1.6205, .098), (.0075, .0065, .009)), .006); hd = smin(hd, sd_cone(q, (.012, 1.684, .083), (.045, 1.681, .064), .0075, .006), .012); hd = smin(hd, sd_ellipsoid(q, (.041, 1.634, .058), (.017, .014, .016)), .02); hd = smax(hd, -sd_ellipsoid(q, (.031, 1.659, .092), (.0145, .0085, .0125)), .012); hd = smin(hd, sd_ellipsoid(q, (.031, 1.6585, .0705), (.0125, .0115, .0115)), .003); hd = smin(hd, sd_ellipsoid(p, (0, 1.5925, .088), (.0215, .0058, .0095)), .005); hd = smin(hd, sd_ellipsoid(p, (0, 1.5835, .0865), (.0185, .0062, .009)), .005); hd = hd + .003 * np.exp(-((y - 1.588 - .06 * ax) / .0014) ** 2) * (ax < .026) * (z > .07); hd = smin(hd, sd_ellipsoid(q, (.079, 1.648, -.012), (.0085, .031, .019)), .006); hd = smin(hd, sd_cone(p, (0, 1.47, -.012), (0, 1.60, -.004), .06, .055), .03); eye = sd_ellipsoid(q, (.031, 1.659, .0715), (.0112, .0072, .0118)); put(hf, hd, 'SkinFace', (3,)); put(hf, eye, 'HumanEye', (3,))
    if beard: bd = smax(smax(hd - .009 - .004 * np.abs(noise(x * 90, y * 60, z * 90, 3)), y - 1.612 + .25 * np.maximum(0, .06 - z), .008), -sd_ellipsoid(p, (0, 1.588, .095), (.02, .008, .02)), .004); bd = smax(bd, 1.53 - y, .01); bd = smax(bd, .0 - z, .02); put(hf, bd, 'Hair', (3,))
    hr = smax(smax(hd - .008 - .003 * np.abs(noise(x * 80, y * 50, z * 80, 5)), z - .045 + 1.4 * np.maximum(0, 1.66 - y), .012), 1.585 - y, .012); put(hf, hr, 'Hair', (3,))
    if storm: hf = Field((-.2, 1.42, -.2), (.2, 1.87, .19), h); p = hf.p; x, y, z = p; w = fbm(x * 12, y * 12, z * 12, 4, 7); hoodo = smin(sd_ellipsoid(p, (0, 1.675, -.02), (.118, .148, .138)), sd_cone(p, (0, 1.48, -.02), (0, 1.58, -.02), .125, .1), .06) - .009 * w - .006 * (1 - np.abs(noise(x * 14, y * 22 + w, z * 14, 5)) - .7); hoodi = hoodo + .009; face = sd_ellipsoid(p, (0, 1.65, .13), (.074, .1, .12)); d = np.maximum(hoodo, -hoodi); d = smax(d, -face, .01); br = np.abs(np.sqrt((x / .078) ** 2 + ((y - 1.66) / .1) ** 2) - 1.03) * .08; put(hf, d, 'OilskinYellow', (2, 3))
    else:
        hf = Field((-.15, 1.63, -.16), (.15, 1.83, .23), hh); p = hf.p; x, y, z = p; crown = sd_ellipsoid(p, (0, 1.697, -.012), (.0925, .098, .108)); cap = np.maximum(np.maximum(crown, -(crown + .006)), 1.692 - y - .06 * np.maximum(0, -z)); brim = np.maximum(np.abs(y - (1.703 - .16 * (z - .08) - 5.0 * x * x)) - .0028, np.sqrt((x / .083) ** 2 + ((z - .07) / .115) ** 2) * .09 - .09); brim = np.maximum(brim, .07 - z); cap = smin(cap, brim, .004); cap = cap + .0012 * np.exp(-(np.abs(np.sin(np.arctan2(x, z + .012) * 3)) / .05) ** 2) * (y > 1.71); cap = smin(cap, sd_ellipsoid(p, (0, 1.795, -.012), (.008, .005, .008)), .002); put(hf, cap, 'CapCloth', (3,))
    if pack: f = Field((-.2, .98, -.36), (.2, 1.5, -.08), h); p = f.p; x, y, z = p; w = fbm(x * 9, y * 9, z * 9, 3, 6); d = sd_box(p, (0, 1.235, -.205), (.145, .2, .075), .05) - .006 * w; d = smin(d, sd_box(p, (0, 1.14, -.285), (.105, .085, .035), .025), .01); d = smin(d, sd_ellipsoid(p, (0, 1.42, -.2), (.13, .05, .08)), .03); put(f, d, 'PackCloth', (1, 2))
    # Hands, loosely curled so that they can hold a rod.
    hm, _, _ = hand(GRIP, h=.0022 if lod == 0 else .0045, wrist_len=.03)
    for s in (-1, 1):
        wr = A([s * .525, .985, .02]); dr = norm(A(ENDS[6 if s < 0 else 9]) - wr); M = look(wr - dr * .0, dr, (s * .55, .5, .1)); o = Mesh(); o.merge(hm, M @ (S(1) if s < 0 else S(-1, 1, 1)), {'Skin': 'SkinFace' if not storm else 'GloveNeoprene', 'Nail': 'SkinFace' if not storm else 'GloveNeoprene'})
        for mat, l in o.parts.items():
            for v, n, uv, t, _, _ in l: w = np.zeros((len(v), 4), F); w[:, 0] = 1; b = np.zeros((len(v), 4), np.int32); b[:, 0] = 6 if s < 0 else 9; m.add(mat, v, t, uv, n, w, b)
    m.save(f'people/{name}_LOD{lod}')

def build():
    save_hand('HandRodL', GRIP, True, False, (-.27, .04, -.27)); save_hand('HandReelR', PINCH, True, True, (-.05, -.03, -.40)); save_hand('HandBareR', GRIP, False, True, (.03, -.09, -.30)); save_hand('HandCradleL', CRADLE, False, False, (-.13, .20, -.40)); save_hand('HandTailR', WRAP, False, True, (.02, .05, -.48))
    for l, k in ((0, 1.), (1, 2.3)):
        person('AnglerA', lod=l, h=.0062 * k); person('AnglerB', vest=False, beard=True, lod=l, h=.0062 * k); person('AnglerC', pack=True, lod=l, h=.0062 * k); person('AnglerD', vest=False, lod=l, h=.0062 * k); person('Storm', storm=True, h=.0052 * k, beard=True, lod=l)
