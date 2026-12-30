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

def long_sleeve(name, right, cuff=.0355, fore=.060, elbow=.0585, upper=.070, shoulder=.082, L=.68, mat='JacketOlive'):
    """A whole jacket sleeve, straight along -z from the cuff (z = 0) to the shoulder. The game lays it along the arm, so it bends at wrist and elbow. The elbow is 0.33 from the cuff."""
    ring, turn = 260, 96; q = np.linspace(-.016, L, ring)[:, None]; th = np.linspace(0, 2 * np.pi, turn + 1)[None]; q, th = np.broadcast_to(q, (ring, turn + 1)).astype(F), np.broadcast_to(th, (ring, turn + 1)).astype(F); c, s_ = np.cos(th), np.sin(th); seed = 3 if right else 8
    r = np.interp(q, [0, .055, .12, .20, .30, .36, .50, L], [cuff, cuff + .002, (cuff + fore) / 2 + .003, fore, elbow, elbow + .001, upper, shoulder]).astype(F)
    # Under the arm the cloth hangs a little, and over the elbow it bunches up.
    warp = fbm(c * 1.1 + seed, s_ * 1.1, q * 13, 3, seed + 2); fold = np.abs(noise(c * 1.5 + seed, s_ * 1.5, q * 19 + warp * 1.7, seed)); long = noise(c * 2.2 + seed, s_ * 2.2, q * 5, seed + 4); body = smooth(.065, .16, q); bunch = np.exp(-((q - .33) / .075) ** 2)
    r = r + body * (.0046 * (fold - .30) + .0026 * warp + .0022 * long + .0042 * np.maximum(np.sin(q * 58 + 2.0 * np.sin(th - .6) + 2.8 * warp), -.4) * (.45 + .9 * bunch) * (.7 + .3 * np.cos(th - 2)) + .004 * np.maximum(0, -s_) * smooth(.12, .3, q))
    # The cuff: a hem, two seams and a strap with a button.
    r = np.where(q < .058, cuff + .0034 + .0007 * warp, r); r = r - .0016 * np.exp(-((q - .0585) / .0016) ** 2) - .0006 * np.exp(-((q - .052) / .0009) ** 2) - .0006 * np.exp(-((q - .006) / .0009) ** 2); strap = smooth(.0175, .0155, np.abs(q - .031)) * smooth(.95, .88, np.abs(th - 2.2)); r = r + .0030 * strap + .0016 * np.exp(-(((q - .031) / .0055) ** 2 + ((th - 2.75) / .13) ** 2) ** 2)
    r = r + .0009 * np.exp(-(np.abs(th - 4.6) / .025) ** 2) * (q > .06)   # the seam along the back of the arm
    lip = q < 0; r = np.where(lip, cuff + .0034 - .0042 * np.sqrt(np.clip(-q / .016, 0, 1)), r); z = np.where(lip, -np.abs(q), -q)
    v = np.stack([r * c, r * s_, z], -1).reshape(-1, 3).astype(F); i = (np.arange(ring - 1)[:, None] * (turn + 1) + np.arange(turn)[None]).reshape(-1); t = np.concatenate([np.stack([i, i + turn + 1, i + 1], 1), np.stack([i + 1, i + turn + 1, i + turn + 2], 1)]); n = vertex_normals(v, t).reshape(ring, turn + 1, 3); n[:, 0] = n[:, -1] = norm(n[:, 0] + n[:, -1]); n = n.reshape(-1, 3)
    if (n[turn * ring // 2] * v[turn * ring // 2] * [1, 1, 0]).sum() < 0: t = t[:, ::-1]; n = -n
    uv = np.stack([(th / (2 * np.pi) * .40).reshape(-1), q.reshape(-1)], 1).astype(F); m = Mesh(); m.add(mat, v, t, uv, n)
    if right: o = Mesh(); o.merge(m, S(-1, 1, 1)); m = o
    m.save('people/' + name)

def bare_hand(name, pose, glove, right, arm):
    """A hand with a bit of wrist, for a sleeve that is a model of its own. Its forearm points along arm."""
    m, J, TJ = hand(pose, glove=glove, wrist_len=.012, arm=arm)
    if right: o = Mesh(); o.merge(m, S(-1, 1, 1)); m = o
    m.save('people/' + name)

def arms():
    """What the player sees of themselves: hands that hold something, and two sleeves. The angle at the wrist is the one a hand has round a rod, a crank, a net's handle and a fish."""
    bare_hand('FpRodL', GRIP, True, False, (-.27, .03, -.25)); bare_hand('FpReelR', PINCH, True, True, (-.03, -.02, -.40)); bare_hand('FpNetR', GRIP, True, True, (-.17, .05, -.36)); bare_hand('FpCradleL', CRADLE, False, False, (-.06, .05, -.40)); bare_hand('FpTailR', WRAP, False, True, (-.08, .05, -.40)); long_sleeve('SleeveL', False); long_sleeve('SleeveR', True)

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

FACES = {   # width, jaw, nose, brow, age: small changes that make five different people
 'AnglerA': (1.00, 1.00, 1.00, 1.0, .5), 'AnglerB': (1.04, 1.06, 1.12, 1.2, .9), 'AnglerC': (.97, .94, .92, .8, .2), 'AnglerD': (.98, .97, 1.05, 1.0, .7), 'Storm': (1.02, 1.05, 1.08, 1.1, .8)}

def head(put, name, h, beard, seed):
    """Skull, brow, lids, nose, lips, ears, neck muscles and age lines as one distance field, about 1.3 mm fine at full detail."""
    fw, jw, ns, br, age = FACES[name]; f = Field((-.108, 1.452, -.125), (.108, 1.795, .135), h); p = f.p; x, y, z = p; ax = np.abs(x); q = (ax, y, z); E = lambda c, r, M=None: sd_ellipsoid(q, c, r, M); C_ = lambda a, b, ra, rb: sd_cone(q, a, b, ra, rb)
    d = sd_ellipsoid(p, (0, 1.688, -.014), (.0755 * fw, .0935, .0965)); d = smin(d, sd_ellipsoid(p, (0, 1.628, .022), (.0575 * fw, .070, .066)), .04); d = smin(d, C_((.047 * fw * jw, 1.607, .004), (.012, 1.5755, .066), .0145, .0125), .030); d = smin(d, sd_ellipsoid(p, (0, 1.572, .0705), (.0185 * jw, .0135, .0145)), .020)
    d = smin(d, E((.0455 * fw, 1.6425, .0545), (.0165, .0120, .0165)), .020); d = smin(d, E((.030, 1.6200, .066), (.0170, .0165, .0140)), .022); d = smin(d, C_((.010, 1.6830, .0850), (.044 * fw, 1.6810, .0650), .0066 * br, .0052), .013)
    d = smax(d, -E((.0315, 1.6610, .0925), (.0165, .0098, .0150)), .010)   # sockets
    d = smin(d, sd_cone(p, (0, 1.6800, .0815), (0, 1.6390, .1030 * (.92 + .08 * ns)), .0062, .0082 * ns), .010); d = smin(d, sd_ellipsoid(p, (0, 1.6325, .1055 * (.93 + .07 * ns)), (.0092 * ns, .0080, .0088)), .006); d = smin(d, E((.0112 * ns, 1.6300, .0945), (.0058, .0056, .0082)), .0045); d = smax(d, -E((.0060 * ns, 1.6252, .0985), (.0028, .0034, .0052)), .0016); d = d + .0011 * np.exp(-((ax - .0158 * ns) / .0016) ** 2 - ((y - 1.631) / .006) ** 2) * (z > .075)
    lid = np.sqrt((ax - .0315) ** 2 + (y - 1.6605) ** 2 + (z - .0690) ** 2) - .01385; u = (ax - .0315) / .0148; top = 1.6605 + .0052 * (1 - u * u) + .0008 * u; bot = 1.6605 - .0038 * (1 - u * u) + .0008 * u; lid = smax(lid, -np.minimum(np.minimum(top - y, y - bot), .5), .0010) if False else np.maximum(lid, np.minimum(top - y, y - bot)); d = smin(d, np.maximum(lid, .062 - z), .0022); d = d + .0010 * np.exp(-((y - (top + .0030)) / .0009) ** 2) * np.exp(-(u / 1.1) ** 4) * (z > .066); d = smin(d, E((.0168, 1.6592, .0765), (.0028, .0020, .0026)), .002)
    d = d + (.0003 + .0004 * age) * np.exp(-((y - (1.6500 - .10 * (ax - .02) ** 2 / .02)) / .0022) ** 2) * smooth(.016, .024, ax) * smooth(.050, .040, ax) * (z > .055)   # under-eye fold
    ly = 1.5985 - 3.2 * ax ** 2 * 6; upl = sd_ellipsoid(p, (0, 1.6018, .0872), (.0210, .0046, .0088)); upl = smin(upl, E((.0055, 1.6036, .0905), (.0070, .0036, .0070)), .003); lol = sd_ellipsoid(p, (0, 1.5943, .0862), (.0180, .0052, .0088)); d = smin(d, upl, .0042); d = smin(d, lol, .0042); mw = smooth(.027, .021, ax) * (z > .066); d = d + .0016 * np.exp(-((y - (1.5985 + .0003 * np.cos(ax * 420) - 1.6 * ax ** 2)) / .0011) ** 2) * mw; d = d + .0011 * np.exp(-(x / .0028) ** 2 - ((y - 1.6125) / .0055) ** 2) * (z > .08); d = d + .0013 * np.exp(-((y - 1.5835) / .0030) ** 2) * smooth(.022, .010, ax) * (z > .07)
    t = np.clip((1.633 - y) / .040, 0, 1); d = d + (.0010 + .0016 * age) * np.exp(-((ax - (.0175 + .0150 * t)) / .0021) ** 2) * smooth(1.594, 1.603, y) * smooth(1.636, 1.628, y) * (z > .055)   # smile lines
    for k in range(3): d = d + .00055 * age * np.exp(-((y - (1.7070 + .0085 * k + .0016 * np.sin(x * 70 + k))) / .0010) ** 2) * smooth(.05, .03, ax) * (z > .05); d = d + .0006 * age * np.exp(-((y - (1.6605 + (k - 1) * .0042 + (k - 1) * .28 * (ax - .048))) / .0009) ** 2) * smooth(.047, .052, ax) * smooth(.066, .058, ax) * (z > .03)
    Me = R('y', 24) @ R('z', -8); ear = sd_ellipsoid(q, (.0800 * fw, 1.6500, -.0130), (.0060, .0315, .0185), Me); hel = np.abs(np.sqrt(((y - 1.6520) / .0300) ** 2 + ((z + .0140) / .0175) ** 2) - 1) * .020; ear = smin(ear, np.sqrt(hel ** 2 + (ax - .0845 * fw) ** 2) - .0030, .004); ear = smax(ear, -sd_ellipsoid(q, (.0885 * fw, 1.6480, -.0105), (.0070, .0145, .0085)), .004); ear = smin(ear, E((.0790 * fw, 1.6215, -.0040), (.0050, .0080, .0065)), .005); ear = smin(ear, E((.0785 * fw, 1.6465, .0015), (.0038, .0058, .0042)), .003); d = smin(d, ear, .0055)
    d = smin(d, sd_cone(p, (0, 1.455, -.018), (0, 1.590, -.010), .0605, .0540), .024); d = smin(d, C_((.018, 1.468, .030), (.060, 1.615, -.022), .0105, .0110), .014); d = smin(d, sd_ellipsoid(p, (0, 1.5290, .0400), (.0105, .0135, .0120)), .012)
    d = d + .00016 * noise(x * 700, y * 700, z * 700, seed) + .0009 * fbm(x * 45, y * 45, z * 45, 3, seed + 1)
    v, t_, n = surface(f, d); V = v[t_].mean(1); keep = np.ones(len(t_), bool) if name == 'Storm' else V[:, 1] < 1.706 - .10 * np.maximum(0, -V[:, 2] - .02); t_, V = t_[keep], V[keep]; lips = (np.abs(V[:, 0]) < .0225) & (V[:, 2] > .076) & (V[:, 1] > 1.5885 + 9 * V[:, 0] ** 2) & (V[:, 1] < 1.6063 - 12 * V[:, 0] ** 2 - .0012 * np.exp(-(V[:, 0] / .0025) ** 2)); put(None, None, 'SkinFace', (3,), (v, t_[~lips], n)); put(None, None, 'Lips', (3,), (v, t_[lips], n))
    for sg in (-1, 1):   # eyeballs: planar texture, iris 6 mm in radius
        g = np.linspace(0, 1.25, 20); a = np.linspace(0, 2 * np.pi, 41); P = np.stack([np.sin(g)[:, None] * np.cos(a), np.sin(g)[:, None] * np.sin(a), np.cos(g)[:, None] + 0 * a], -1) * .0125; P[..., 2] += .0011 * np.exp(-(np.sin(g)[:, None] / .42) ** 4); U = np.clip(.5 + P[..., :2] / .0150, .004, .996); P = P + [sg * .0315, 1.6605, .0690]; P = P.reshape(-1, 3); put(None, None, 'HumanEye', (3,), (P, orient(P, grid_tris(41, 20), (sg * .0315, 1.6605, .06)), None), U.reshape(-1, 2))
    # Hair: thousands of strands on brows, lashes, sides and, for some, a beard.
    r = np.random.RandomState(seed); H = Mesh(); dens = 1. if h < .002 else .12; ok = lambda c: True
    def strands(mask, count, L, w, flow, jit=.35):
        i = np.nonzero(mask)[0]
        if len(i) == 0: return
        i = r.choice(i, int(count * dens)); b = v[i]; nn = n[i]; g = np.stack([flow(b_) for b_ in b]) + r.normal(0, jit, (len(i), 3)); g = norm(g - nn * np.einsum('ij,ij->i', g, nn)[:, None] + nn * .35); l = L * r.uniform(.6, 1.25, len(i))[:, None] * (1 if h < .002 else 1.3); s_ = norm(np.cross(g, nn)) * w * (1 if h < .002 else 3.); p1 = b + g * l * .5 + nn * l * .10; p2 = b + g * l - nn * l * .06; vs = np.stack([b - s_, b + s_, p1 - s_ * .8, p1 + s_ * .8, p2], 1).reshape(-1, 3); k = np.arange(len(i))[:, None] * 5; ts = np.concatenate([k + [0, 1, 2], k + [1, 3, 2], k + [2, 3, 4]]); H.add('Hair', vs, ts, None, np.repeat(norm(nn * .7 + g * .3), 5, 0))
    X, Y, Zz = v[:, 0], v[:, 1], v[:, 2]; A = np.abs(X); strands((np.abs(Y - (1.6790 + .06 * (A - .018) - 2.6 * np.maximum(0, A - .036) ** 2 * 10)) < .0034) & (A > .012) & (A < .046) & (Zz > .055), 900, .0075, .00011, lambda b: np.array([np.sign(b[0]), .25 - 8 * (abs(b[0]) - .02), -.2])); strands((np.abs(Y - 1.6655 + 14 * (A - .0315) ** 2) < .0012) & (np.abs(A - .0315) < .0135) & (Zz > .076), 260, .0068, .00008, lambda b: np.array([.3 * np.sign(b[0]), .8, 1.]), .15)
    strands((Zz < .030 - 1.3 * np.maximum(0, 1.665 - Y)) & (Y > 1.590) & (Y < 1.700) & ((A > .02) | (Zz < -.04)) & ~((A > .0750 * fw) & (np.abs(Zz + .012) < .036) & (np.abs(Y - 1.65) < .046)), 26000, .024 if name != 'AnglerC' else .040, .00016, lambda b: np.array([.1 * np.sign(b[0]), -1., -.35]), .22)
    bm = (Y < 1.6160 + .55 * np.maximum(0, A - .034)) & (Y > 1.548) & (Zz > .004) & ~((np.abs(Y - 1.5985) < .0085) & (A < .0235) & (Zz > .07)); must = (Y > 1.606) & (Y < 1.6215) & (A < .031) & (Zz > .074)
    if beard: strands(bm | must, 30000, .019, .00015, lambda b: np.array([.25 * np.sign(b[0]), -1., .25]), .28)
    else: strands(bm | must, 15000, .0012, .00004, lambda b: np.array([0, -1., .3]), .3)
    for _, l in H.parts.items():
        for vv, n_, uv, tt, _, _ in l: put(None, None, 'Hair', (3,), (vv, tt, n_))

def person(name, storm=False, h=.0036, vest=True, pack=False, beard=False, lod=0):
    m = Mesh(); m.bones = BN; A = np.array; seed = sum(map(ord, name)); body = Field((-.68, .55, -.24), (.68, 1.62, .28), h); p = body.p; x, y, z = p; bulk = .021 if storm else .009; ax = np.abs(x)
    def put(f, d, mat, allow=None, raw=None, uv=None):
        v, t, n = raw if raw is not None else surface(f, d)
        if len(t) == 0: return
        used = np.unique(t); r_ = np.zeros(len(v), np.int32); r_[used] = np.arange(len(used)); vv = np.asarray(v, F)[used]; nn = None if n is None else n[used]; w, b = weights(vv, allow); m.add(mat, vv, r_[t], planar_uv(vv, nn if nn is not None else vertex_normals(vv, r_[t])) if uv is None else uv[used], nn, w, b)
    f1 = fbm(x * 8, y * 8, z * 8, 4, seed); fine = fbm(x * 60, y * 60, z * 60, 3, seed + 2)
    def folds(c, d, freq, amp, k, sd):   # creases that run across a pull direction d and fade away from the point c
        d = norm(A(d, float)); s = (x - c[0]) * d[0] + (y - c[1]) * d[1] + (z - c[2]) * d[2]; g = np.exp(-((x - c[0]) ** 2 + (y - c[1]) ** 2 + (z - c[2]) ** 2) / (k * k)); wv = s * freq + 2.6 * fbm(x * 9 + sd, y * 9, z * 9, 2, sd); return amp * g * (1 - np.abs(np.sin(wv))) ** 1.6
    tor = sd_ellipsoid(p, (0, 1.30, -.006), (.176 + bulk, .225, .112 + bulk)); tor = smin(tor, sd_ellipsoid(p, (0, 1.05, .002), (.156 + bulk, .2, .114 + bulk)), .08); tor = smin(tor, sd_cone(p, (-.145, 1.440, -.012), (.145, 1.440, -.012), .054 + bulk, .054 + bulk), .055); tor = smin(tor, sd_cone(p, (0, 1.45, -.012), (0, 1.52, -.012), .070, .064 + bulk * .4), .04); tor = smin(tor, sd_cone(p, (0, .97, 0), (0, .86, 0), .148 + bulk, .158 + bulk), .06); tor = smin(tor, sd_cone(p, (-.050, .875, 0), (.050, .875, 0), .150 + bulk, .150 + bulk), .07); hem = .80 if storm else .862; tor = smax(tor, hem - y, .004); arms = None
    for s in (-1, 1): a = chain(p, [(s * .185, 1.43, -.004), (s * .36, 1.205, 0), (s * .508, 1.008, .018)], [.061 + bulk, .049 + bulk, .037 + bulk], .03); arms = a if arms is None else np.minimum(arms, a)
    jk = smin(tor, arms, .045); amp = .013 if storm else .0085; cr = 0
    for s in (-1, 1): cr = cr + folds((s * .36, 1.205, 0), (s * .62, -.78, 0), 150, amp, .085, seed + 3) + folds((s * .47, 1.06, .012), (s * .62, -.78, .05), 190, amp * .7, .07, seed + 4) + folds((s * .165, 1.36, .03), (s * .9, -.25, .1), 95, amp * .9, .085, seed + 5) + folds((s * .12, 1.05, .02), (.15 * s, 1, .2), 80, amp * .8, .11, seed + 6)
    jk = jk - cr - .0035 * f1 - .0005 * fine; seam = lambda dist, w=.0016, a=.0014: a * np.exp(-(dist / w) ** 2); jk = jk + seam(np.abs(y - (hem + .022))) + seam(ax - .137 - .25 * (y - 1.3), .0018, .0012) * (y > 1.0) * (z > 0) + seam(ax - .19 - .10 * (y - 1.44)) * (y > 1.32)
    jk = jk - .0026 * smooth(.014, .012, ax) * (z > 0) * (y < 1.50); zipx = np.abs(np.sin(y * np.pi / .0046)); jk = jk - .0014 * smooth(.0036, .0030, ax) * smooth(.35, .6, zipx) * (z > 0) * (y < 1.49) * (0 if storm else 1)
    col = np.maximum(np.abs(np.sqrt((x / 1.05) ** 2 + (z + .006) ** 2) - (.068 + bulk * .5 + .10 * (y - 1.50))) - .0042, np.maximum(1.465 - y, y - (1.548 - .012 * smooth(.02, .06, z)))); col = np.maximum(col, .008 - ax - 9 * (z < 0)) ; jk = smin(jk, col, .008) if not storm else jk; put(body, jk, 'OilskinYellow' if storm else 'JacketCloth', None)
    if vest and not storm:
        vd = smin(tor, sd_cone(p, (0, 1.4, 0), (0, 1.0, 0), .1, .12), .05) - .013 - cr * .5 - .002 * f1; vd = np.maximum(vd, -(tor - .004)); vd = smax(vd, np.maximum(.925 - y, ax - (.172 - .25 * np.maximum(0, y - 1.33))), .004); vd = smax(vd, y - 1.475 + .3 * np.abs(ax - .1), .004); vd = np.maximum(vd, .011 - ax + 9 * (z < 0)); vd = vd - .0022 * np.exp(-((ax - .0165) / .0040) ** 2) * (z > 0)
        for s in (-1, 1):
            for yy, hh, dz in ((1.300, .044, 0), (1.185, .040, .004), (1.040, .060, .012)):
                bx = sd_box(p, (s * .091, yy, .112 + dz), (.050, hh, .026), .010) - .0018 * f1; bx = bx + seam(np.abs(np.abs(x - s * .091) - .044), .0009, .0008) + seam(np.abs(y - (yy - hh + .006)), .0009, .0008); fl = sd_box(p, (s * .091, yy + hh * .74, .1215 + dz), (.0535, .0165, .0255), .006) - .0012 * f1; fl = fl + seam(np.abs(y - (yy + hh * .74 - .0125)), .0009, .0008); vd = smin(vd, np.minimum(bx, fl), .004); st = sd_ellipsoid(p, (s * .091, yy + hh * .74 - .006, .1485 + dz), (.0055, .0055, .0022)); vd = np.minimum(vd, st)
        put(body, vd, 'VestCloth', (0, 1, 2)); ring_ = np.sqrt((np.sqrt((x - .118) ** 2 + (y - 1.392) ** 2) - .011) ** 2 + (z - .112) ** 2) - .0016; put(body, ring_, 'Steel', (2,))
    if storm:
        lv = np.maximum(tor - .036 - .003 * f1, -(tor - .005)); band = np.where(z > -.02, np.abs(ax - .094 - .03 * (1.3 - y)) - .047, np.maximum(np.abs(y - 1.405) - .070, ax - .165)); lv = smax(lv, np.maximum(band, np.maximum(1.085 - y, y - 1.512)), .012); lv = lv + seam(np.abs(np.abs(band + .010)), .0012, .0014); put(body, lv, 'LifeVest', (0, 1, 2)); bl = np.maximum(tor - .0195, -(tor - .008)); st = np.minimum(np.abs(y - 1.075) - .020, np.abs(y - 1.262) - .014); st = np.minimum(st, np.where(z < 0, np.minimum(np.abs(ax - .095) - .015, np.abs(ax - .5 * np.abs(y - 1.17) - .012) - .012), 9.)); wb = .0004 * np.sin(y * 2400); put(body, np.maximum(np.maximum(bl - wb, st), np.maximum(1.0 - y, y - 1.40)), 'BlackRubber', (0, 1, 2)); put(body, np.minimum(sd_box(p, (0, 1.075, .146 + bulk), (.030, .024, .008), .004), sd_box(p, (0, 1.262, .142 + bulk), (.022, .017, .007), .003)), 'StainlessSteel', (0, 1))
        tape = np.maximum(np.abs(jk) - .0022, np.minimum(np.abs((ax - .36) * .62 - (y - 1.205) * .78 + .055) - .022, 9.)); put(body, np.maximum(tape, ax * -1 + .27), 'ReflectiveTape', (4, 5, 7, 8))
    legs = Field((-.26, .06, -.18), (.26, 1.02, .2), h); p = legs.p; x, y, z = p; ax = np.abs(x); f1 = fbm(x * 9, y * 9, z * 9, 4, seed + 13); d = None
    for s in (-1, 1): a = chain(p, [(s * .092, .93, 0), (s * .108, .5, .012), (s * .12, .11, -.018)], [.082 + bulk, .058 + bulk * 1.3, .050 + bulk * 1.3], .04); d = a if d is None else smin(d, a, .02)
    d = smin(d, sd_ellipsoid(p, (0, .93, -.012), (.150 + bulk, .105, .112 + bulk)), .05); cr = 0
    for s in (-1, 1): cr = cr + folds((s * .11, .50, -.05), (0, 1, .15), 120, amp, .085, seed + 7) + folds((s * .118, .345, .01), (0, 1, 0), 150, amp * 1.15, .075, seed + 8) + folds((s * .06, .85, .07), (s * .7, .7, 0), 85, amp * .8, .09, seed + 9)
    d = d - cr - .003 * f1; d = d + .0012 * np.exp(-((z - .004) / .0016) ** 2) * (ax > .10) * (y < .9); 
    if not storm: pk = np.maximum(np.abs(d + .0) - .005, np.maximum(np.abs(y - .62) - .075, np.abs(z - .005) - .055)); pk = np.maximum(pk, .118 - ax); d = smin(d, pk, .003); d = d - .0045 * smooth(.022, .020, np.abs(y - .985))
    under = np.minimum(sd_cone(p, (0, .97, 0), (0, .86, 0), .140 + bulk, .150 + bulk), sd_cone(p, (-.050, .875, 0), (.050, .875, 0), .142 + bulk, .142 + bulk)); d = smax(d, np.where(y > (.80 if storm else .862) + .012, under, -9.), .004)   # the waist stays inside the jacket
    put(legs, np.maximum(d, (.27 if storm else .30) - .05 - y), 'OilskinYellow' if storm else 'TrouserCloth', (0, 10, 11, 13, 14))
    ft = Field((-.215, -.005, -.135), (.215, .372, .225), h * .8); p = ft.p; x, y, z = p; ax = np.abs(x); q = (ax, y, z); a = chain(q, [(.115, .33, 0), (.12, .1, -.02)], [.070 + bulk * .6, .047], .03); f_ = smin(smin(sd_ellipsoid(q, (.1245, .054, .046), (.0465, .050, .100)), sd_cone(q, (.1235, .034, -.040), (.1255, .034, .092), .0330, .0400), .02), sd_ellipsoid(q, (.12, .060, -.03), (.040, .058, .050)), .03); a = smin(a, f_, .035); f1 = fbm(x * 14, y * 14, z * 14, 3, seed + 21); g = np.exp(-((y - .135) / .05) ** 2); a = a - .0045 * g * (1 - np.abs(np.sin((y + .5 * z) * 170 + 3 * f1))) ** 1.5 - .0015 * f1; zc = np.clip((z + .046) / .134, 0, 1); outline = np.sqrt((ax - .1225 - .004 * zc) ** 2 + (z + .046 - .134 * zc) ** 2) - (.0365 + .0095 * np.sin(zc * 1.45)); outline = outline + .004 * np.exp(-((zc - .42) / .16) ** 2); sole = smax(outline, np.abs(y - .0135) - .0135, .004); tread = .003 * (np.sin(z * 420) > .2) * (y < .008); a = smin(a, sole + tread, .003); a = a + .0014 * np.exp(-((y - .030) / .0014) ** 2); a = a - .0042 * smooth(.010, .008, np.abs(y - .322)); a = smax(np.maximum(a, -y), y - .334, .004); put(ft, a, 'BootRubber', (11, 12, 14, 15))
    head(put, name, .0013 if lod == 0 else .0034 if lod == 1 else .0060, beard, seed)
    hh = (.0019, .0026, .0044)[lod]
    if storm: hf = Field((-.2, 1.42, -.2), (.2, 1.87, .19), h * .6); p = hf.p; x, y, z = p; w = fbm(x * 12, y * 12, z * 12, 4, 7); ho = smin(sd_ellipsoid(p, (0, 1.672, -.024), (.112, .142, .132)), sd_cone(p, (0, 1.48, -.02), (0, 1.58, -.02), .122, .1), .06) - .004 * fbm(x * 7, y * 7, z * 7, 2, 7) - .0045 * (.5 + .5 * np.cos((y * .8 + z * .6) * 95 + 2.2 * fbm(x * 6, y * 6, z * 6, 2, 9))) ** 2 * smooth(.05, -.03, z); hi = ho + .0075; face = sd_ellipsoid(p, (0, 1.648, .13), (.070, .098, .125)); d = smax(np.maximum(ho, -hi), -face, .004); d = d - .0040 * np.exp(-((face - .010) / .0050) ** 2); d = d + .0011 * np.exp(-(x / .0016) ** 2) * (z < .06); put(hf, d, 'OilskinYellow', (2, 3))
    else:
        hf = Field((-.105, 1.655, -.135), (.105, 1.815, .200), hh); p = hf.p; x, y, z = p; crown = sd_ellipsoid(p, (0, 1.692, -.014), (.0835, .0965, .1035)); crown = smin(crown, sd_ellipsoid(p, (0, 1.735, .010), (.066, .055, .075)), .03); th = np.arctan2(x, z + .014); pan = np.abs(np.sin(th * 3)); up = smooth(1.700, 1.715, y); crown = crown + .0011 * np.exp(-(pan / .030) ** 2) * up - .0006 * np.exp(-((pan - .10) / .025) ** 2) * up; base = 1.697 - .10 * np.maximum(0, -z - .02); cap = np.maximum(np.maximum(crown, -(crown + max(.0032, 2.2 * hh))), base - y); cap = cap - .0016 * smooth(.022, .018, y - base) * (crown > -.004); by = 1.7010 - .22 * np.maximum(0, z - .085) - 6.2 * x * x; brim = np.maximum(np.abs(y - by) - max(.0024, 1.1 * hh), (np.sqrt((x / .0790) ** 2 + ((z - .070) / .0980) ** 2) - 1) * .08); rr = np.sqrt((x / .0790) ** 2 + ((z - .070) / .0980) ** 2); brim = brim + .0005 * (np.abs(np.sin(rr * 26)) < .14) * (rr < .96); brim = np.maximum(brim, .064 - z); cap = smin(cap, brim, .0022); cap = smin(cap, sd_ellipsoid(p, (0, 1.7905, -.010), (.0068, .0038, .0068)), .0012)
        for k in range(6): a = k * np.pi / 3 + np.pi / 6; c = (.0565 * np.sin(a), 1.7580, -.014 + .068 * np.cos(a)); cap = np.minimum(cap, np.sqrt((np.sqrt((x - c[0]) ** 2 + (y - c[1]) ** 2 + (z - c[2]) ** 2) - .0036) ** 2 + (crown - .0002) ** 2) - .0009)
        patch = np.maximum(np.abs(crown - .0010) - max(.0014, 1.1 * hh), np.maximum(np.abs(x) - .027, np.abs(y - 1.7330) - .0145)); patch = np.maximum(patch, .03 - z); put(hf, cap, 'CapCloth', (3,)); put(hf, patch, 'Leather', (3,))
    if pack: f = Field((-.2, .98, -.36), (.2, 1.5, -.08), h); p = f.p; x, y, z = p; ax = np.abs(x); w = fbm(x * 9, y * 9, z * 9, 3, 6); d = sd_box(p, (0, 1.235, -.200), (.140, .195, .072), .045) - .005 * w; pk = sd_box(p, (0, 1.14, -.280), (.100, .082, .034), .022) - .003 * w; pk = pk + .0012 * np.exp(-((y - 1.185) / .0016) ** 2); d = smin(d, pk, .006); d = smin(d, sd_ellipsoid(p, (0, 1.42, -.196), (.128, .046, .076)), .02); d = d - .0035 * smooth(.0125, .0105, np.abs(ax - .070)) * (z < -.2); put(f, d, 'PackCloth', (1, 2)); put(f, np.minimum(*[sd_box(p, (s * .07, 1.30, -.279), (.0135, .010, .006), .002) for s in (-1, 1)]), 'BlackRubber', (1, 2))
    hm, _, _ = hand(GRIP, h=(.0013, .0028, .0050)[lod], wrist_len=.03)
    for s in (-1, 1):
        wr = A([s * .525, .985, .02]); dr = norm(A(ENDS[6 if s < 0 else 9]) - wr); M = look(wr - dr * .012, dr, (s * .55, .5, .1)); o = Mesh(); gl = storm or name == 'AnglerC'; o.merge(hm, M @ (S(1) if s < 0 else S(-1, 1, 1)), {'Skin': 'GloveNeoprene', 'Nail': 'GloveNeoprene'} if gl else {'Skin': 'SkinFace'})
        for mat, l in o.parts.items():
            for v, n, uv, t, _, _ in l: w = np.zeros((len(v), 4), F); w[:, 0] = 1; b = np.zeros((len(v), 4), np.int32); b[:, 0] = 6 if s < 0 else 9; m.add(mat, v, t, uv, n, w, b)
    m.save(f'people/{name}_LOD{lod}')

def build():
    arms()
    characters()

def characters(which=None, lods=(0, 1, 2)):
    for l, k in ((0, .0036), (1, .0085), (2, .018)):
        if l not in lods: continue
        for n, o in (('AnglerA', {}), ('AnglerB', dict(vest=False, beard=True)), ('AnglerC', dict(pack=True)), ('AnglerD', dict(vest=False)), ('Storm', dict(storm=True, beard=True))):
            if which is None or n in which: person(n, lod=l, h=k, **o)
