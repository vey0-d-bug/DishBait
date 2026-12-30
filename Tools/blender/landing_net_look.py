"""Pictures of the landing net: python landing_net_look.py <maps folder> <poses folder> <out.png> <view> [samples] [width] [flounder .blend]
Views: whole, yoke, grip, knots, fish. The bag hangs in a pose from the game's own BagCloth."""
import sys, os, math; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy, numpy as np, landing_net as N
tex, poses, out, view = [os.path.abspath(q) for q in sys.argv[1:4]] + [sys.argv[4]]; samples = int((sys.argv + ['', '', ''])[5] or 64); W = int((sys.argv + ['', '', ''])[6] or 1600); fish = (sys.argv[7:] + [None])[0]
bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene; LANDED = os.environ.get('LANDED', 'landed3'); wet = view in ('fish', 'yoke'); lod = 0
rig, made = N.build(bpy, tex, wet, (lod,)); N.pose(bpy, rig, os.path.join(poses, (LANDED if view == 'fish' else 'empty') + '.txt'))
P = lambda *p: tuple(N.M @ np.array(p, float))
# eye, target, focal length, focus point
V = {'whole': ((1.9, 2.75, 1.25), (0, 1.60, -.62), 38), 'yoke': ((.20, 2.17, -.20), (0, 1.995, -.345), 60), 'grip': ((.45, 2.32, -1.55), (0, 1.99, -1.42), 40), 'knots': ((.50, 1.86, .28), (.27, 1.82, .05), 85), 'fish': ((1.02, 2.02, -.72), (.02, 1.63, .06), 42)}[view]
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam; import mathutils; cam.location = P(*V[0]); cam.rotation_euler = (mathutils.Vector(P(*V[1])) - cam.location).to_track_quat('-Z', 'Y').to_euler(); cam.data.lens = V[2]; cam.data.clip_start = .01; cam.data.dof.use_dof = True; cam.data.dof.focus_distance = (mathutils.Vector(P(*V[1])) - cam.location).length; cam.data.dof.aperture_fstop = 11
def area(at, to, size, power, colour):
    l = bpy.data.lights.new('l', 'AREA'); l.size = size; l.energy = power; l.color = colour; o = bpy.data.objects.new('l', l); sc.collection.objects.link(o); o.location = P(*at); o.rotation_euler = (mathutils.Vector(P(*to)) - o.location).to_track_quat('-Z', 'Y').to_euler()
area((2.2, 4.2, 1.8), (0, 1.7, -.3), 1.2, 260, (1, .95, .88)); area((-3, 2.6, .5), (0, 1.7, -.4), 2.2, 110, (.80, .90, 1)); area((-.6, 3.2, -3.2), (0, 1.8, -.4), 1.0, 170, (1, 1, 1))
w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; b = next(q for q in w.node_tree.nodes if q.type == 'BACKGROUND'); b.inputs[0].default_value = (.10, .125, .15, 1); b.inputs[1].default_value = 1.0
me = bpy.data.meshes.new('back'); g = [(-300, 0, 300), (300, 0, 300), (300, 0, -300), (-300, 0, -300)]; me.from_pydata([P(*q) for q in g], [], [(0, 1, 2, 3)]); o = bpy.data.objects.new('floor', me); sc.collection.objects.link(o); m = bpy.data.materials.new('floor'); m.use_nodes = True; next(q for q in m.node_tree.nodes if q.type == 'BSDF_PRINCIPLED').inputs['Base Color'].default_value = (.12, .13, .14, 1); me.materials.append(m)
if view == 'fish' and fish:
    with bpy.data.libraries.load(fish) as (a, c): print('in the fish file:', a.objects); c.objects = list(a.objects)
    got = [q for q in c.objects if q]; keep = [q for q in got if q.type in ('MESH', 'ARMATURE') and not any(t in q.name for t in ('LOD1', 'LOD2'))]; [sc.collection.objects.link(q) for q in keep]; bpy.context.view_layer.update(); pts = np.array([q.matrix_world @ mathutils.Vector(k) for q in keep if q.type == 'MESH' for k in q.bound_box]); lo, hi = pts.min(0), pts.max(0); print('fish box', lo, hi)
    # The fish lies where the game's own landing left it: mouth, tail and up, from the middle of the hoop. Its eyes tell which end and which side is which.
    mouth, tail, up = np.loadtxt(os.path.join(poses, LANDED + '_fish.txt')); hoop = np.loadtxt(os.path.join(poses, LANDED + '.txt'))[:N.COLS, :3].mean(0); size = hi - lo; k = int(size.argmax()); flat = int(size.argmin()); mid = 3 - k - flat; hold = bpy.data.objects.new('hold', None); sc.collection.objects.link(hold)
    eyes = np.mean([q.matrix_world @ mathutils.Vector(c) for q in keep if q.name.startswith('Eye') and q.type == 'MESH' for c in q.bound_box], 0) - (lo + hi) / 2; along = N.norm(mouth - tail); up = N.norm(up - along * (up @ along)); R = np.zeros((3, 3)); R[:, k] = N.M @ along * np.sign(eyes[k]); R[:, flat] = N.M @ up * np.sign(eyes[flat]); R[:, mid] = np.cross(R[:, (mid + 1) % 3], R[:, (mid + 2) % 3])
    s = np.linalg.norm(mouth - tail) / .94 / size[k]; T = N.M @ (hoop + (mouth + tail) / 2); m4 = np.eye(4); m4[:3, :3] = R * s; m4[:3, 3] = T - R @ ((lo + hi) / 2) * s; hold.matrix_world = mathutils.Matrix(m4.tolist()); print('fish', np.linalg.norm(mouth - tail) / .94, 'm, eyes', eyes)
    for q in keep:
        if q.parent is None: q.parent = hold
sc.render.engine = 'CYCLES'; sc.cycles.samples = samples; sc.cycles.use_denoising = True; sc.render.resolution_x, sc.render.resolution_y = W, int(W * .75); sc.view_settings.view_transform = 'AgX'; sc.view_settings.look = 'AgX - Medium High Contrast'; sc.render.filepath = out; bpy.ops.render.render(write_still=True); sys.stdout.flush(); os._exit(0)
